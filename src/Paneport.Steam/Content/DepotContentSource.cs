// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;
using Paneport.Core.Steam;
using Paneport.Steam.Logging;
using Paneport.Steam.Ports;
using Paneport.Steam.Session;
using Paneport.Steam.SteamKit;
using static System.FormattableString;

namespace Paneport.Steam.Content;

// Manifests and chunks from Steam's content servers (S7.1.3, library-and-downloads.md section 10).
// It keeps depot keys, request codes and server tokens to itself: a key is asked for once for each
// depot and kept in memory until sign-out, and every download works on a copy that it wipes; codes
// and tokens are asked for again when a server refuses them. A request tries at most four servers;
// one that fails goes to the end of the list for everyone, and the list is fetched again after ten
// minutes and when a request has used it up; a refresh that failed is not tried again for a minute.
// A chunk or manifest that SteamKit2 rejects also sends its server to the end. It never waits or retries after a delay: the download
// run does that. Every failure but the caller's cancel is a DepotContentException, whose message
// names no key, code, token, server or path.
internal sealed class DepotContentSource : IDepotContentSource, IDisposable
{
    // How many different content servers a request tries.
    public const int MaxServers = 4;

    // How long a list of content servers is used before it is fetched again.
    public static readonly TimeSpan ServerListLifetime = TimeSpan.FromMinutes(10);

    // How long a failed refresh of the list is not tried again, while the old list serves.
    public static readonly TimeSpan ServerListRetryDelay = TimeSpan.FromMinutes(1);

    private const string LogSource = "SteamContent";

    private readonly SteamSession _session;
    private readonly ISteamApps _apps;
    private readonly ISteamContent _content;
    private readonly TimeProvider _time;
    private readonly RedactingLog _log;
    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly EventHandler _statusChanged;
    private readonly EventHandler _accountChanged;
    private readonly Dictionary<uint, KeyEntry> _keys = [];
    private readonly Dictionary<string, string> _serverTokens = new(StringComparer.OrdinalIgnoreCase);
    private List<ContentServer> _servers = [];
    private long _serversAt;
    private long? _serversFailedAt;
    private int _epoch;
    private TaskCompletionSource? _serversFetch;
    private bool _disposed;

    public DepotContentSource(SteamSession session, ISteamApps apps, ISteamContent content, TimeProvider time, RedactingLog log)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(apps);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _session = session;
        _apps = apps;
        _content = content;
        _time = time;
        _log = log;
        _statusChanged = (_, _) =>
        {
            if (session.Status.State is SteamSessionState.SignedOut or SteamSessionState.SigningOut)
            {
                Forget();
            }
        };
        _accountChanged = (_, _) => Forget();
        session.StatusChanged += _statusChanged;
        session.AccountChanged += _accountChanged;
    }

    public async Task<DepotManifestData> GetManifestAsync(DepotVersion depot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(depot);
        cancellationToken.ThrowIfCancellationRequested();
        byte[]? key = null;
        string? codeText = null;
        try
        {
            key = await KeyCopyAsync(depot, cancellationToken).ConfigureAwait(false);
            var code = await AskCodeAsync(depot, cancellationToken).ConfigureAwait(false);
            codeText = code.ToString(CultureInfo.InvariantCulture);
            var manifest = await OnServersAsync(
                depot,
                (server, token) => _content.DownloadManifestAsync(depot.DepotId, depot.ManifestId, code, server, key, token, cancellationToken),
                async () =>
                {
                    var renewed = await AskCodeAsync(depot, cancellationToken).ConfigureAwait(false);
                    var renewedText = renewed.ToString(CultureInfo.InvariantCulture);
                    _log.Unprotect(codeText);
                    codeText = renewedText;
                    code = renewed;
                },
                cancellationToken).ConfigureAwait(false);
            _log.Write(LogLevel.Information, LogSource, Invariant($"Read a manifest of depot {depot.DepotId}: {manifest.Files.Count} entries."));
            return manifest;
        }
        catch (SteamStepException exception)
        {
            // Only the adapter's reading of a downloaded manifest throws it here: SteamKit2 read the
            // manifest and it is damaged. Every request to Steam converts its own failures.
            _log.Write(LogLevel.Warning, LogSource, "A manifest arrived damaged.");
            throw new DepotContentException(DepotContentFailure.Rejected, exception);
        }
        catch (Exception exception) when (Translate(exception, cancellationToken) is { } failure)
        {
            throw failure;
        }
        finally
        {
            if (key is not null)
            {
                CryptographicOperations.ZeroMemory(key);
            }

            _log.Unprotect(codeText);
        }
    }

    public async Task<ReadOnlyMemory<byte>> GetChunkAsync(DepotVersion depot, ManifestChunk chunk, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(depot);
        ArgumentNullException.ThrowIfNull(chunk);
        cancellationToken.ThrowIfCancellationRequested();
        byte[]? key = null;
        try
        {
            key = await KeyCopyAsync(depot, cancellationToken).ConfigureAwait(false);
            // A buffer of the chunk's own, which then belongs to the caller.
            var buffer = new byte[chunk.UncompressedLength];
            var written = await OnServersAsync(
                depot,
                (server, token) => _content.DownloadChunkAsync(depot.DepotId, chunk, server, key, buffer, token, cancellationToken),
                renewCode: null,
                cancellationToken).ConfigureAwait(false);
            return written == buffer.Length ? buffer : buffer.AsMemory(0, Math.Clamp(written, 0, buffer.Length)).ToArray();
        }
        catch (ChunkRejectedException exception)
        {
            _log.Write(LogLevel.Warning, LogSource, "SteamKit2 rejected a chunk.");
            throw new DepotContentException(DepotContentFailure.Rejected, exception);
        }
        catch (Exception exception) when (Translate(exception, cancellationToken) is { } failure)
        {
            throw failure;
        }
        finally
        {
            if (key is not null)
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }
    }

    // Wipes every kept key and forgets the tokens and the server list; ends what is still asked.
    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _session.StatusChanged -= _statusChanged;
        _session.AccountChanged -= _accountChanged;
        _stop.Cancel();
        Forget();
        _stop.Dispose();
    }

    // The caller's cancel and our own exceptions stay as they are; anything else becomes a content
    // failure, and only its type is logged.
    private DepotContentException? Translate(Exception exception, CancellationToken cancellationToken)
    {
        if (exception is DepotContentException or ArgumentException || (exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            return null;
        }

        _log.Write(LogLevel.Warning, LogSource, $"A content request failed with {exception.GetType().Name}.");
        return new DepotContentException(
            exception is OperationCanceledException or ObjectDisposedException ? DepotContentFailure.Offline : DepotContentFailure.ServersFailed,
            exception);
    }

    // Forgets what a sign-out or another account ends: wipes the kept keys and takes them, and the
    // tokens, out of the log filter. A key that is still being asked for is wiped when it arrives,
    // and a token or a list that is still being asked for is dropped when it arrives, which the
    // epoch tells.
    private void Forget()
    {
        lock (_lock)
        {
            _epoch++;
            foreach (var entry in _keys.Values)
            {
                if (entry.Key is { } key)
                {
                    _log.Unprotect(key);
                    CryptographicOperations.ZeroMemory(key);
                    entry.Key = null;
                }
            }

            _keys.Clear();
            foreach (var token in _serverTokens.Values)
            {
                _log.Unprotect(token);
            }

            _serverTokens.Clear();
            _servers = [];
            _serversFailedAt = null;
        }
    }

    private void RequireSession()
    {
        if (!_session.IsLoggedOn)
        {
            throw new DepotContentException(DepotContentFailure.Offline);
        }
    }

    // A failed request to Steam: no connection is "offline"; any other failure is worth a retry.
    private DepotContentFailure FailureOf(SteamStepException exception) =>
        exception.Message == SteamKitJobs.ConnectionEnded || !_session.IsLoggedOn
            ? DepotContentFailure.Offline
            : DepotContentFailure.ServersFailed;

    // The depot's key as a copy of the caller's own, asked for once for each depot however many
    // requests ask at the same time. A kept key needs no session.
    private async Task<byte[]> KeyCopyAsync(DepotVersion depot, CancellationToken cancellationToken)
    {
        while (true)
        {
            KeyEntry entry;
            var owner = false;
            lock (_lock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (!_keys.TryGetValue(depot.DepotId, out entry!))
                {
                    RequireSession();
                    entry = new KeyEntry();
                    _keys[depot.DepotId] = entry;
                    owner = true;
                }
            }

            if (owner)
            {
                _ = FillAsync(entry, depot);
            }

            await entry.Ready.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            lock (_lock)
            {
                if (_keys.TryGetValue(depot.DepotId, out var current) && ReferenceEquals(current, entry) && entry.Key is { } key)
                {
                    return (byte[])key.Clone();
                }
            }

            // A sign-out wiped the key between its arrival and now. The next lap asks again, which
            // needs the session.
        }
    }

    // Asks Steam for a depot's key on behalf of every request that waits for it. Never throws.
    private async Task FillAsync(KeyEntry entry, DepotVersion depot)
    {
        try
        {
            DepotKeyResult result;
            try
            {
                RequireSession();
                result = await _apps.GetDepotKeyAsync(depot.DepotId, depot.AppId, _stop.Token).ConfigureAwait(false);
            }
            catch (SteamStepException exception)
            {
                throw new DepotContentException(FailureOf(exception), exception);
            }

            if (!result.IsGranted)
            {
                _log.Write(LogLevel.Warning, LogSource, $"Steam granted no depot key: {SteamResults.Describe(result.Result)}.");
                throw new DepotContentException(DepotContentFailure.NotGranted);
            }

            var key = result.Key!;
            _log.Protect(key);
            var kept = false;
            lock (_lock)
            {
                if (_keys.TryGetValue(depot.DepotId, out var current) && ReferenceEquals(current, entry))
                {
                    entry.Key = key;
                    kept = true;
                }
            }

            if (!kept)
            {
                // A sign-out came first.
                _log.Unprotect(key);
                CryptographicOperations.ZeroMemory(key);
                throw new DepotContentException(DepotContentFailure.Offline);
            }

            _log.Write(LogLevel.Information, LogSource, "Steam granted a depot key.");
            entry.Ready.TrySetResult();
        }
        catch (Exception exception)
        {
            lock (_lock)
            {
                if (_keys.TryGetValue(depot.DepotId, out var current) && ReferenceEquals(current, entry))
                {
                    _keys.Remove(depot.DepotId);
                }
            }

            entry.Ready.TrySetException(
                exception is DepotContentException ? exception : new DepotContentException(DepotContentFailure.Offline, exception));
        }
    }

    // A manifest request code, registered with the log filter. The caller takes it out again.
    private async Task<ulong> AskCodeAsync(DepotVersion depot, CancellationToken cancellationToken)
    {
        RequireSession();
        ulong code;
        try
        {
            code = await _content.GetManifestRequestCodeAsync(depot.DepotId, depot.AppId, depot.ManifestId, cancellationToken).ConfigureAwait(false);
        }
        catch (SteamStepException exception)
        {
            throw new DepotContentException(FailureOf(exception), exception);
        }

        if (code == 0)
        {
            _log.Write(LogLevel.Warning, LogSource, "Steam granted no manifest request code.");
            throw new DepotContentException(DepotContentFailure.NotGranted);
        }

        _log.Protect(code.ToString(CultureInfo.InvariantCulture));
        return code;
    }

    // Runs an attempt on up to four different servers. A server that refuses with 403 and has no
    // token gets one token request and a second try; a token that is refused is asked for again
    // once; and when renewCode is given, a refusal with 401 or 403 asks for a new request code once
    // for the whole request. A server that fails, or whose chunk or manifest SteamKit2 rejects, moves
    // to the end of the list for everyone. When every server that was asked refused for good, the
    // failure is Refused: a 404, or a 401 or 403 that stayed although the token or the request code
    // was fresh. Any other mix of failures is ServersFailed.
    private async Task<T> OnServersAsync<T>(
        DepotVersion depot,
        Func<ContentServer, string?, Task<T>> attempt,
        Func<Task>? renewCode,
        CancellationToken cancellationToken)
    {
        var tried = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var refetched = false;
        var codeRenewed = false;
        var refusedForGood = 0;
        IReadOnlyList<ContentServer> servers = await ServersAsync(refetch: false, cancellationToken).ConfigureAwait(false) ?? [];
        while (tried.Count < MaxServers)
        {
            var server = servers.FirstOrDefault(candidate => !tried.Contains(candidate.Host));
            if (server is null)
            {
                if (refetched)
                {
                    break;
                }

                // The request has used up the list, so Steam is asked for a new one.
                refetched = true;
                if (await ServersAsync(refetch: true, cancellationToken).ConfigureAwait(false) is not { } fresh)
                {
                    break;
                }

                servers = fresh;
                continue;
            }

            tried.Add(server.Host);
            var token = TokenOf(server, depot);
            var tokenAsked = false;
            var freshToken = false;
            while (true)
            {
                try
                {
                    return await attempt(server, token).ConfigureAwait(false);
                }
                catch (ContentDownloadException exception) when (exception.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    if (exception.Status == HttpStatusCode.Forbidden && !tokenAsked)
                    {
                        tokenAsked = true;
                        token = await AskTokenAsync(server, depot, cancellationToken).ConfigureAwait(false);
                        if (token is not null)
                        {
                            freshToken = true;
                            continue;
                        }
                    }

                    if (renewCode is not null && !codeRenewed)
                    {
                        codeRenewed = true;
                        await renewCode().ConfigureAwait(false);
                        continue;
                    }

                    // A manifest is refused for good after its code was renewed, a chunk after a
                    // token that was asked for in this request.
                    if (renewCode is not null ? codeRenewed : freshToken)
                    {
                        refusedForGood++;
                    }

                    LogServerFailure(exception);
                    break;
                }
                catch (ContentDownloadException exception)
                {
                    if (exception.Status == HttpStatusCode.NotFound)
                    {
                        refusedForGood++;
                    }

                    LogServerFailure(exception);
                    break;
                }
                catch (Exception exception) when (exception is ChunkRejectedException or SteamStepException)
                {
                    // The server sent content that does not match, and the next try of this chunk
                    // meets another server. This request does not ask another: it is Rejected.
                    MoveToEnd(server);
                    throw;
                }
            }

            MoveToEnd(server);
            servers = SnapshotServers();
        }

        throw new DepotContentException(tried.Count > 0 && refusedForGood == tried.Count ? DepotContentFailure.Refused : DepotContentFailure.ServersFailed);
    }

    private void LogServerFailure(ContentDownloadException exception) =>
        _log.Write(
            LogLevel.Warning,
            LogSource,
            exception.Status is { } status
                ? Invariant($"A content server failed a request (HTTP {(int)status}).")
                : $"A content server failed a request ({exception.InnerException?.GetType().Name ?? nameof(ContentDownloadException)}).");

    // The content servers in their shared order. A list that is still fresh, or that cannot be
    // fetched again without a session, is used as it is; the first list needs the session. With
    // refetch the list is fetched again, and null says that this was not possible.
    private async Task<IReadOnlyList<ContentServer>?> ServersAsync(bool refetch, CancellationToken cancellationToken)
    {
        TaskCompletionSource fetch;
        var owner = false;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var known = _servers.Count > 0;
            if (known && !refetch && _time.GetElapsedTime(_serversAt) < ServerListLifetime)
            {
                return [.. _servers];
            }

            if (known && _serversFailedAt is { } failedAt && _time.GetElapsedTime(failedAt) < ServerListRetryDelay)
            {
                // The last refresh failed a moment ago; the old list serves meanwhile, so that Steam
                // is not asked once for each chunk.
                return refetch ? null : [.. _servers];
            }

            if (!_session.IsLoggedOn)
            {
                // A stale list still serves chunks; the first one, or a new one, needs Steam.
                return known && !refetch ? [.. _servers] : refetch ? null : throw new DepotContentException(DepotContentFailure.Offline);
            }

            if (_serversFetch is null)
            {
                _serversFetch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                owner = true;
            }

            fetch = _serversFetch;
        }

        if (owner)
        {
            _ = FetchServersAsync(fetch);
        }

        try
        {
            await fetch.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DepotContentException) when (refetch || HasServers())
        {
            // A list that cannot be refreshed is not the end of a request that has servers left.
            return refetch ? null : SnapshotServers();
        }

        return SnapshotServers();
    }

    private bool HasServers()
    {
        lock (_lock)
        {
            return _servers.Count > 0;
        }
    }

    // Fetches the list on behalf of every request that waits for it. Never throws.
    private async Task FetchServersAsync(TaskCompletionSource done)
    {
        int epoch;
        lock (_lock)
        {
            epoch = _epoch;
        }

        try
        {
            IReadOnlyList<ContentServer> list;
            try
            {
                list = await _content.GetServersAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (SteamStepException exception)
            {
                throw new DepotContentException(FailureOf(exception), exception);
            }

            if (list.Count == 0)
            {
                _log.Write(LogLevel.Warning, LogSource, "Steam named no content server.");
                throw new DepotContentException(DepotContentFailure.ServersFailed);
            }

            lock (_lock)
            {
                if (_epoch != epoch)
                {
                    // A sign-out or another account came first; the list belongs to the old session.
                    throw new DepotContentException(DepotContentFailure.Offline);
                }

                _servers = [.. list];
                _serversAt = _time.GetTimestamp();
                _serversFailedAt = null;
            }

            _log.Write(LogLevel.Information, LogSource, Invariant($"Steam named {list.Count} content servers."));
            Finish(done, exception: null);
        }
        catch (Exception exception)
        {
            lock (_lock)
            {
                if (_epoch == epoch)
                {
                    _serversFailedAt = _time.GetTimestamp();
                }
            }

            Finish(done, exception is DepotContentException ? exception : new DepotContentException(DepotContentFailure.Offline, exception));
        }
    }

    // Ends a fetch: the next request that needs a list starts a new one.
    private void Finish(TaskCompletionSource done, Exception? exception)
    {
        lock (_lock)
        {
            _serversFetch = null;
        }

        if (exception is null)
        {
            done.TrySetResult();
        }
        else
        {
            done.TrySetException(exception);
        }
    }

    private List<ContentServer> SnapshotServers()
    {
        lock (_lock)
        {
            return [.. _servers];
        }
    }

    private void MoveToEnd(ContentServer server)
    {
        lock (_lock)
        {
            var index = _servers.FindIndex(candidate => string.Equals(candidate.Host, server.Host, StringComparison.OrdinalIgnoreCase));
            if (index >= 0 && index < _servers.Count - 1)
            {
                var moved = _servers[index];
                _servers.RemoveAt(index);
                _servers.Add(moved);
            }
        }
    }

    private static string TokenKey(ContentServer server, DepotVersion depot) =>
        string.Create(CultureInfo.InvariantCulture, $"{server.Host}/{depot.DepotId}");

    private string? TokenOf(ContentServer server, DepotVersion depot)
    {
        lock (_lock)
        {
            return _serverTokens.TryGetValue(TokenKey(server, depot), out var token) ? token : null;
        }
    }

    // Asks Steam for a token of this server and depot, keeps it and replaces a refused one. Null
    // when Steam grants none.
    private async Task<string?> AskTokenAsync(ContentServer server, DepotVersion depot, CancellationToken cancellationToken)
    {
        RequireSession();
        int epoch;
        lock (_lock)
        {
            epoch = _epoch;
        }

        string? fresh;
        try
        {
            fresh = await _content.GetServerTokenAsync(depot.AppId, depot.DepotId, server, cancellationToken).ConfigureAwait(false);
        }
        catch (SteamStepException exception)
        {
            throw new DepotContentException(FailureOf(exception), exception);
        }

        var name = TokenKey(server, depot);
        if (fresh is null)
        {
            return null;
        }

        _log.Protect(fresh);
        string? old = null;
        var kept = false;
        lock (_lock)
        {
            if (_epoch == epoch)
            {
                _serverTokens.TryGetValue(name, out old);
                _serverTokens[name] = fresh;
                kept = true;
            }
        }

        if (!kept)
        {
            // A sign-out or another account came first; the token must not outlive it.
            _log.Unprotect(fresh);
            throw new DepotContentException(DepotContentFailure.Offline);
        }

        // The new token's registration came first, so a token with the same text is never out of
        // the filter.
        _log.Unprotect(old);
        return fresh;
    }

    private sealed class KeyEntry
    {
        // Completes when the key is kept, or with the failure.
        public TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // The kept key; touched under the source's lock.
        public byte[]? Key { get; set; }
    }
}
