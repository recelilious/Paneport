// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Paneport.Core.Logging;
using Paneport.Steam.Logging;
using SteamKit2;
using static System.FormattableString;

namespace Paneport.Steam.SteamKit;

// Fetches the app information that Steam gives as an address instead of sending it (steam-service.md
// section 11). The address and the hash come over the signed-in session, the content over plain HTTP,
// so nothing of it is read before the hash matches. The request carries no token, cookie or name. An app
// that cannot be fetched is left out; the caller counts it. Logs hold counts only, never an address.
internal sealed class AppInfoDownload : IDisposable
{
    // The most that one app's information may have, as sent and unpacked. The largest games have some
    // hundred kilobytes; the bounds keep a wrong answer from filling the memory.
    internal const int MaxPacked = 4 * 1024 * 1024;
    internal const int MaxLength = 8 * 1024 * 1024;

    // How many requests run at once, and how many may go unanswered in a row before the rest are not
    // sent until the pause ends, so that a server that is down does not hold a sync up for each app.
    internal const int MaxAtOnce = 4;
    internal const int MaxUnanswered = 3;

    internal static readonly TimeSpan s_limit = TimeSpan.FromSeconds(10);
    internal static readonly TimeSpan s_pause = TimeSpan.FromMinutes(1);

    private const string LogSource = "SteamAppInfo";

    private static readonly TimeSpan s_connectTimeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _client;
    private readonly TimeProvider _time;
    private readonly RedactingLog _log;
    private readonly Lock _lock = new();
    private int _unanswered;
    private DateTimeOffset? _pausedUntil;

    public AppInfoDownload(TimeProvider time, RedactingLog log)
        : this(
            new SocketsHttpHandler
            {
                ConnectTimeout = s_connectTimeout,
                AllowAutoRedirect = false,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.None,
            },
            time,
            log)
    {
    }

    // The handler belongs to the new object, which disposes it.
    internal AppInfoDownload(HttpMessageHandler handler, TimeProvider time, RedactingLog log)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        _client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _time = time;
        _log = log;
    }

    private enum Outcome
    {
        Fetched,
        Unanswered,
        Refused,
        TooLarge,
        WrongHash,
        NoHash,
        NotReadable,
        NotAsked,
    }

    public void Dispose() => _client.Dispose();

    // The information of the apps that could be fetched, by app ID. Only the caller's cancel throws.
    public async Task<IReadOnlyDictionary<uint, KeyValue>> FetchAsync(IReadOnlyList<Request> requests, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requests);
        var fetched = new ConcurrentDictionary<uint, KeyValue>();
        if (requests.Count == 0)
        {
            return fetched;
        }

        var outcomes = new ConcurrentBag<Outcome>();
        var options = new ParallelOptions { MaxDegreeOfParallelism = MaxAtOnce, CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(requests, options, async (request, token) =>
        {
            var (outcome, tree) = await FetchAsync(request, token).ConfigureAwait(false);
            if (tree is not null)
            {
                fetched[request.AppId] = tree;
            }

            outcomes.Add(outcome);
        }).ConfigureAwait(false);

        var failures = outcomes
            .Where(outcome => outcome != Outcome.Fetched)
            .GroupBy(outcome => outcome)
            .OrderBy(group => group.Key)
            .Select(group => Invariant($"{group.Key} {group.Count()}"))
            .ToList();
        _log.Write(
            failures.Count == 0 ? LogLevel.Information : LogLevel.Warning,
            LogSource,
            Invariant($"Fetched the information of {fetched.Count} of {requests.Count} apps over HTTP{(failures.Count == 0 ? string.Empty : ": " + string.Join(", ", failures))}."));
        return fetched;
    }

    private async Task<(Outcome Outcome, KeyValue? Tree)> FetchAsync(Request request, CancellationToken cancellationToken)
    {
        // Without a hash nothing says that the content is Steam's.
        if (request.Hash is not { Length: SHA1.HashSizeInBytes } hash)
        {
            return (Outcome.NoHash, null);
        }

        if (request.Address is not { IsAbsoluteUri: true } address
            || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps)
            || IsPaused())
        {
            return (Outcome.NotAsked, null);
        }

        var (outcome, sent) = await ReadAsync(address, cancellationToken).ConfigureAwait(false);
        Note(outcome == Outcome.Unanswered);
        if (sent is null)
        {
            return (outcome, null);
        }

        (outcome, var content) = Unpack(sent);
        if (content is null)
        {
            return (outcome, null);
        }

        // Steam ends the text that it sends itself with a NUL, which the hash may or may not cover.
        var text = content.AsMemory();
        if (text.Length > 0 && text.Span[^1] == 0)
        {
            text = text[..^1];
        }

        if (!Matches(content, hash) && !Matches(text.Span, hash))
        {
            return (Outcome.WrongHash, null);
        }

        return Parse(text.Span) is { } tree ? (Outcome.Fetched, tree) : (Outcome.NotReadable, null);
    }

    // The body as it was sent, or why there is none.
    private async Task<(Outcome Outcome, byte[]? Sent)> ReadAsync(Uri address, CancellationToken cancellationToken)
    {
        using var limit = new CancellationTokenSource(s_limit, _time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        try
        {
            using var response = await _client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, either.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return ((int)response.StatusCode >= 500 ? Outcome.Unanswered : Outcome.Refused, null);
            }

            if (response.Content.Headers.ContentLength > MaxPacked)
            {
                return (Outcome.TooLarge, null);
            }

            var body = await response.Content.ReadAsStreamAsync(either.Token).ConfigureAwait(false);
            await using (body.ConfigureAwait(false))
            {
                using var sent = new MemoryStream();
                var buffer = new byte[16 * 1024];
                int read;
                while ((read = await body.ReadAsync(buffer, either.Token).ConfigureAwait(false)) > 0)
                {
                    if (sent.Length + read > MaxPacked)
                    {
                        return (Outcome.TooLarge, null);
                    }

                    sent.Write(buffer, 0, read);
                }

                return (Outcome.Fetched, sent.ToArray());
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return (Outcome.Unanswered, null);
        }
    }

    // The content of a gzip file, or the bytes themselves when they are not one.
    private static (Outcome Outcome, byte[]? Content) Unpack(byte[] sent)
    {
        if (sent is not [0x1F, 0x8B, ..])
        {
            return (Outcome.Fetched, sent);
        }

        try
        {
            using var packed = new GZipStream(new MemoryStream(sent), CompressionMode.Decompress);
            using var content = new MemoryStream();
            var buffer = new byte[16 * 1024];
            int read;
            while ((read = packed.Read(buffer)) > 0)
            {
                if (content.Length + read > MaxLength)
                {
                    return (Outcome.TooLarge, null);
                }

                content.Write(buffer, 0, read);
            }

            return (Outcome.Fetched, content.ToArray());
        }
        catch (InvalidDataException)
        {
            return (Outcome.NotReadable, null);
        }
    }

    [SuppressMessage(
        "Security",
        "CA5350:Do Not Use Weak Cryptographic Algorithms",
        Justification = "Steam names an app's information by its SHA-1 hash, so the check must compute SHA-1.")]
    private static bool Matches(ReadOnlySpan<byte> content, ReadOnlySpan<byte> hash)
    {
        Span<byte> actual = stackalloc byte[SHA1.HashSizeInBytes];
        SHA1.HashData(content, actual);
        return actual.SequenceEqual(hash);
    }

    private static KeyValue? Parse(ReadOnlySpan<byte> text)
    {
        try
        {
            return KeyValue.LoadFromString(Encoding.UTF8.GetString(text)) is { Children.Count: > 0 } tree ? tree : null;
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or FormatException)
        {
            return null;
        }
    }

    private bool IsPaused()
    {
        lock (_lock)
        {
            if (_pausedUntil is { } until && _time.GetUtcNow() >= until)
            {
                _pausedUntil = null;
            }

            return _pausedUntil is not null;
        }
    }

    private void Note(bool unanswered)
    {
        lock (_lock)
        {
            _unanswered = unanswered ? _unanswered + 1 : 0;
            if (_unanswered >= MaxUnanswered)
            {
                _unanswered = 0;
                _pausedUntil = _time.GetUtcNow() + s_pause;
            }
        }
    }

    // One app's address and the SHA-1 hash of its information, both as Steam gave them.
    internal sealed record Request(uint AppId, Uri? Address, byte[]? Hash);
}
