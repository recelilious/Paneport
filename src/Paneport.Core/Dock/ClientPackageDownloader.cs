// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Security.Cryptography;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Dock;

/// <summary>
/// Fetches the package files of a pinned Valve client build to
/// <c>runtime/steam-client/&lt;build id&gt;/</c> and verifies each against its pin (C-0007
/// section 6). It fails closed: a build or file that is not pinned is refused before any request,
/// and a file that is on storage under its final name has passed its pin. A package is fetched
/// whole each time, with no resume. The folder lies below the runtime folder, which the storage
/// bootstrap marks as excluded from backup.
/// </summary>
public sealed class ClientPackageDownloader
{
    private const string LogSource = "ClientPackages";
    private const string PartialSuffix = ".partial";
    private const int BufferSize = 81920;

    private readonly ClientPinTable _table;
    private readonly ClientPackageVerifier _verifier;
    private readonly IClientPackageSource _source;
    private readonly IClientPackageFiles _files;
    private readonly string _root;
    private readonly ILog _log;

    /// <summary>Creates the downloader.</summary>
    /// <param name="table">The pin table.</param>
    /// <param name="source">Where the packages come from.</param>
    /// <param name="files">The package files.</param>
    /// <param name="containerRoot">The app container's root folder.</param>
    /// <param name="log">The log.</param>
    public ClientPackageDownloader(
        ClientPinTable table,
        IClientPackageSource source,
        IClientPackageFiles files,
        string containerRoot,
        ILog log)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentException.ThrowIfNullOrWhiteSpace(containerRoot);
        ArgumentNullException.ThrowIfNull(log);
        _table = table;
        _verifier = new ClientPackageVerifier(table);
        _source = source;
        _files = files;
        _root = FolderOf(containerRoot);
        _log = log;
    }

    // The folder that holds a folder for each build.
    internal static string FolderOf(string containerRoot) =>
        Path.Combine(StorageLayout.PathOf(containerRoot, StorageLayout.Runtime), "steam-client");

    /// <summary>
    /// Finds the packages of a build that are not on storage. A file under its final name counts as there,
    /// because it has passed its pin, and the unpacking checks it once more.
    /// </summary>
    /// <param name="buildId">The build's identifier.</param>
    /// <returns>The pins of the missing packages; none when the build is not pinned.</returns>
    public IReadOnlyList<ClientPackagePin> FindMissing(string buildId)
    {
        ArgumentNullException.ThrowIfNull(buildId);
        return _table.FindBuild(buildId) is { } build
            ? [.. build.Packages.Where(package => !_files.FileExists(Path.Combine(_root, buildId, package.File)))]
            : [];
    }

    /// <summary>Deletes the packages of a build that are on storage and do not match their pins.</summary>
    /// <param name="buildId">The build's identifier.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>A task that completes when every package was checked.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public async Task DiscardMismatchesAsync(string buildId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(buildId);
        foreach (var package in _table.FindBuild(buildId)?.Packages ?? [])
        {
            var path = Path.Combine(_root, buildId, package.File);
            if (_files.FileExists(path)
                && !await IsVerifiedAsync(buildId, package.File, path, cancellationToken).ConfigureAwait(false))
            {
                DeleteQuietly(path);
                Log(LogLevel.Warning, buildId, package.File, "A file that does not match its pin was discarded.");
            }
        }
    }

    /// <summary>Fetches every package of a build, and stops at the first that is refused.</summary>
    /// <param name="buildId">The build's identifier.</param>
    /// <param name="cancellationToken">Cancels the download; no partial file is left behind.</param>
    /// <returns>One result for each package that was tried, in the build's order; or one result alone when the build is not pinned.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public Task<IReadOnlyList<ClientPackageResult>> DownloadBuildAsync(string buildId, CancellationToken cancellationToken) =>
        DownloadBuildAsync(buildId, null, cancellationToken);

    /// <summary>Fetches every package of a build, reports its progress, and stops at the first that is refused.</summary>
    /// <param name="buildId">The build's identifier.</param>
    /// <param name="progress">Receives the bytes that have arrived in all, after each read, on any thread; or null.</param>
    /// <param name="cancellationToken">Cancels the download; no partial file is left behind.</param>
    /// <returns>One result for each package that was tried, in the build's order; or one result alone when the build is not pinned.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public async Task<IReadOnlyList<ClientPackageResult>> DownloadBuildAsync(
        string buildId, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(buildId);
        if (_table.Builds.Count == 0)
        {
            return [Refuse(buildId, "-", ClientPackageRefusal.NoSupportedBuild)];
        }

        if (_table.FindBuild(buildId) is not { } build)
        {
            return [Refuse(buildId, "-", ClientPackageRefusal.UnknownBuild)];
        }

        long arrived = 0;
        Action<int>? onRead = progress is null ? null : count => progress.Report(arrived += count);
        var results = new List<ClientPackageResult>(build.Packages.Count);
        foreach (var package in build.Packages)
        {
            var result = await DownloadAsync(buildId, package.File, onRead, cancellationToken).ConfigureAwait(false);
            results.Add(result);
            if (!result.IsAccepted)
            {
                break;
            }
        }

        return results;
    }

    /// <summary>Fetches one package, unless a verified file is already there.</summary>
    /// <param name="buildId">The build's identifier.</param>
    /// <param name="file">The served file name.</param>
    /// <param name="cancellationToken">Cancels the download; no partial file is left behind.</param>
    /// <returns>The result.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public Task<ClientPackageResult> DownloadAsync(string buildId, string file, CancellationToken cancellationToken) =>
        DownloadAsync(buildId, file, null, cancellationToken);

    private async Task<ClientPackageResult> DownloadAsync(
        string buildId, string file, Action<int>? onRead, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(buildId);
        ArgumentNullException.ThrowIfNull(file);
        if (_table.Find(buildId, file, out var pin) is { } unpinned)
        {
            return Refuse(buildId, file, unpinned);
        }

        // The names passed the reader's rules when the table was read, so they are one path segment each.
        var folder = Path.Combine(_root, buildId);
        var finalPath = Path.Combine(folder, file);
        var partialPath = finalPath + PartialSuffix;
        try
        {
            _files.CreateDirectory(folder);
            if (_files.FileExists(finalPath))
            {
                if (await IsVerifiedAsync(buildId, file, finalPath, cancellationToken).ConfigureAwait(false))
                {
                    Log(LogLevel.Information, buildId, file, "A verified file is already there.");
                    return new ClientPackageResult(null, false, "The package was already on storage and matches its pin.");
                }

                _files.Delete(finalPath);
                Log(LogLevel.Warning, buildId, file, "A file that does not match its pin was deleted.");
            }

            var address = new Uri(_table.UpdateServer, file);
            return await FetchAsync(buildId, pin!, address, finalPath, partialPath, onRead, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            DeleteQuietly(partialPath);
            Log(LogLevel.Error, buildId, file, $"Storing the package failed with {exception.GetType().Name}.");
            return Refuse(buildId, file, ClientPackageRefusal.TransferFailed);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // A time-out of the client, which nobody asked for.
            DeleteQuietly(partialPath);
            Log(LogLevel.Error, buildId, file, "The request timed out.");
            return Refuse(buildId, file, ClientPackageRefusal.TransferFailed);
        }
    }

    private async Task<ClientPackageResult> FetchAsync(
        string buildId,
        ClientPackagePin pin,
        Uri address,
        string finalPath,
        string partialPath,
        Action<int>? onRead,
        CancellationToken cancellationToken)
    {
        var file = pin.File;
        ClientPackageRefusal? refusal = null;
        var moved = false;
        try
        {
            Log(LogLevel.Information, buildId, file, string.Create(CultureInfo.InvariantCulture, $"Fetching {pin.Size} bytes."));
            long received = 0;
            string hash;
            using (var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                Stream input;
                try
                {
                    input = await _source.OpenAsync(address, cancellationToken).ConfigureAwait(false);
                }
                catch (ClientPackageNotServedException)
                {
                    return Refuse(buildId, file, ClientPackageRefusal.NotServed);
                }
                catch (Exception exception) when (exception is IOException or HttpRequestException or InvalidOperationException)
                {
                    Log(LogLevel.Error, buildId, file, $"The request failed with {exception.GetType().Name}.");
                    return Refuse(buildId, file, ClientPackageRefusal.TransferFailed);
                }

                await using (input.ConfigureAwait(false))
                {
                    var output = _files.Create(partialPath);
                    await using (output.ConfigureAwait(false))
                    {
                        var buffer = new byte[BufferSize];
                        while (true)
                        {
                            int read;
                            try
                            {
                                read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                            }
                            catch (Exception exception) when (exception is IOException or HttpRequestException)
                            {
                                Log(LogLevel.Error, buildId, file, $"The transfer failed with {exception.GetType().Name}.");
                                return Refuse(buildId, file, ClientPackageRefusal.TransferFailed);
                            }

                            if (read == 0)
                            {
                                break;
                            }

                            received += read;
                            if (received > pin.Size)
                            {
                                // More than the pin says: stop at once, whatever the hash would be.
                                Log(LogLevel.Error, buildId, file, string.Create(CultureInfo.InvariantCulture, $"More than the pinned {pin.Size} bytes arrived."));
                                return Refuse(buildId, file, ClientPackageRefusal.SizeMismatch);
                            }

                            hasher.AppendData(buffer, 0, read);
                            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                            onRead?.Invoke(read);
                        }

                        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
                    }
                }

                hash = Convert.ToHexStringLower(hasher.GetHashAndReset());
            }

            refusal = _verifier.Check(buildId, file, received, hash);
            if (refusal is not null)
            {
                Log(LogLevel.Error, buildId, file, string.Create(CultureInfo.InvariantCulture, $"Received {received} bytes, which do not match the pin: {ClientPackageTexts.Describe(refusal.Value)}"));
                return Refuse(buildId, file, refusal.Value);
            }

            _files.Move(partialPath, finalPath);
            moved = true;
            Log(LogLevel.Information, buildId, file, string.Create(CultureInfo.InvariantCulture, $"Stored {received} bytes."));
            return new ClientPackageResult(null, true, "The package was fetched and matches its pin.");
        }
        finally
        {
            // Cancelled, failed or refused: no partial file stays.
            if (!moved)
            {
                DeleteQuietly(partialPath);
            }
        }
    }

    private async Task<bool> IsVerifiedAsync(string buildId, string file, string path, CancellationToken cancellationToken)
    {
        try
        {
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long size = 0;
            var stream = _files.OpenRead(path);
            await using (stream.ConfigureAwait(false))
            {
                var buffer = new byte[BufferSize];
                int read;
                while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    size += read;
                    hasher.AppendData(buffer, 0, read);
                }
            }

            return _verifier.Check(buildId, file, size, Convert.ToHexStringLower(hasher.GetHashAndReset())) is null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log(LogLevel.Warning, buildId, file, $"Reading the stored file failed with {exception.GetType().Name}.");
            return false;
        }
    }

    private void DeleteQuietly(string path)
    {
        try
        {
            _files.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Deleting a partial file failed with {exception.GetType().Name}.");
        }
    }

    private ClientPackageResult Refuse(string buildId, string file, ClientPackageRefusal refusal)
    {
        var reason = ClientPackageTexts.Describe(refusal);
        Log(LogLevel.Warning, buildId, file, $"Refused: {reason}");
        return new ClientPackageResult(refusal, false, reason);
    }

    private void Log(LogLevel level, string buildId, string file, string message) =>
        _log.Write(level, LogSource, $"Build {Safe(buildId)}, file {Safe(file)}: {message}");

    // A name the caller passed may not have passed the reader's rules, so it is cut before it is logged.
    private static string Safe(string name) => ClientPinReader.IsSafeName(name) ? name : "(not a valid name)";
}
