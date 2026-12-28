// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using Paneport.Core.Covers;
using Paneport.Core.Logging;
using Paneport.Core.Steam;
using Paneport.Core.Storage;

namespace Paneport.Core.Library;

// The cache of the library list (docs/design/library-and-downloads.md section 3), so that the
// page has content before the connection stands. It holds the apps of a sync and the time of the
// sync, and nothing about the account. A file that is damaged, or has another format version,
// counts as missing, and the next sync makes a new one.
internal sealed class SteamLibraryCache
{
    /// <summary>The cache file's name.</summary>
    public const string FileName = "steam-library.json";

    private const int CurrentFormat = 1;
    private const string LogSource = nameof(SteamLibraryCache);

    private readonly IFileSystem _files;
    private readonly ILog _log;
    private readonly string _folder;
    private readonly string _path;
    private readonly string _temporaryPath;

    /// <summary>Opens the cache.</summary>
    /// <param name="folder">The folder of the file, created when a save needs it.</param>
    /// <param name="files">The file system.</param>
    /// <param name="log">The log.</param>
    public SteamLibraryCache(string folder, IFileSystem files, ILog log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(log);
        _folder = folder;
        _files = files;
        _log = log;
        _path = Path.Combine(folder, FileName);
        _temporaryPath = _path + ".tmp";
    }

    /// <summary>Saves a snapshot, replacing the file in one step.</summary>
    /// <param name="snapshot">The snapshot.</param>
    /// <param name="syncedAt">The time of the sync; it is kept as UTC.</param>
    /// <param name="cancellationToken">Cancels the save before the file is replaced.</param>
    /// <returns>A task that completes when the file is in place.</returns>
    /// <exception cref="IOException">The file could not be written. Its message can hold a local path.</exception>
    public async Task SaveAsync(SteamLibrarySnapshot snapshot, DateTimeOffset syncedAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var document = new SteamLibraryCacheDocument
        {
            Format = CurrentFormat,
            SyncedAt = syncedAt.ToUniversalTime(),
            Unreadable = snapshot.Unreadable,
            Apps = [.. snapshot.Apps.Select(ToDocument)],
        };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document, SteamLibraryCacheJsonContext.Default.SteamLibraryCacheDocument);

        _files.CreateDirectory(_folder);
        try
        {
            await _files.WriteAllBytesAsync(_temporaryPath, bytes, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            _files.ReplaceFile(_temporaryPath, _path);
        }
        catch
        {
            RemoveTemporaryFile();
            throw;
        }
    }

    /// <summary>Reads the cache.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The snapshot and the time of its sync, or null when there is no usable file.</returns>
    public async Task<SteamLibraryCacheEntry?> LoadAsync(CancellationToken cancellationToken)
    {
        if (!_files.FileExists(_path))
        {
            return null;
        }

        byte[] bytes;
        try
        {
            bytes = await _files.ReadAllBytesAsync(_path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Reading the library cache failed with {exception.GetType().Name}.");
            return null;
        }

        var entry = Parse(bytes);
        if (entry is null)
        {
            _log.Write(LogLevel.Warning, LogSource, "The library cache could not be read; it counts as missing.");
        }

        return entry;
    }

    /// <summary>Deletes the cache file; a missing file is not an error.</summary>
    /// <exception cref="IOException">The file could not be deleted. Its message can hold a local path.</exception>
    public void Delete()
    {
        // Deleting in a folder that is not there is an error on some file systems.
        if (!_files.DirectoryExists(_folder))
        {
            return;
        }

        _files.DeleteFile(_path);
        RemoveTemporaryFile();
    }

    private static SteamLibraryCacheApp ToDocument(SteamOwnedApp app) => new()
    {
        AppId = app.AppId,
        Name = app.Name,
        Type = app.Type,
        InstallFolder = app.InstallFolder,
        BuildId = app.BuildId,
        Cover = app.Cover,
        Depots = [.. app.Depots.Select(depot => new SteamLibraryCacheDepot
        {
            DepotId = depot.DepotId,
            ContentAppId = depot.ContentAppId,
            ManifestId = depot.ManifestId,
            Size = depot.Size,
            Owned = depot.IsOwned,
            Windows = depot.IsWindows,
            Architecture = depot.Architecture,
            Language = depot.Language,
            DlcAppId = depot.DlcAppId,
            LowViolence = depot.IsLowViolence,
            SharedInstall = depot.IsSharedInstall,
        })],
    };

    private static SteamLibraryCacheEntry? Parse(byte[] bytes)
    {
        SteamLibraryCacheDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(bytes, SteamLibraryCacheJsonContext.Default.SteamLibraryCacheDocument);
        }
        catch (JsonException)
        {
            return null;
        }

        if (document is not { Format: CurrentFormat, Apps: not null, Unreadable: >= 0 })
        {
            return null;
        }

        var apps = new List<SteamOwnedApp>(document.Apps.Count);
        foreach (var app in document.Apps)
        {
            if (app is not { Name: not null, Type: not null, Depots: not null })
            {
                return null;
            }

            var depots = new List<SteamAppDepot>(app.Depots.Count);
            foreach (var depot in app.Depots)
            {
                if (depot is null)
                {
                    return null;
                }

                depots.Add(new SteamAppDepot(depot.DepotId, depot.ContentAppId, depot.ManifestId, depot.Size)
                {
                    IsOwned = depot.Owned,
                    IsWindows = depot.Windows,
                    Architecture = depot.Architecture,
                    Language = depot.Language,
                    DlcAppId = depot.DlcAppId,
                    IsLowViolence = depot.LowViolence,
                    IsSharedInstall = depot.SharedInstall,
                });
            }

            apps.Add(new SteamOwnedApp(app.AppId, app.Name, app.Type, app.InstallFolder, app.BuildId, depots)
            {
                Cover = CoverFile.IsName(app.Cover) ? app.Cover : null,
            });
        }

        return new SteamLibraryCacheEntry(
            new SteamLibrarySnapshot(apps, document.Unreadable),
            document.SyncedAt.ToUniversalTime());
    }

    private void RemoveTemporaryFile()
    {
        try
        {
            _files.DeleteFile(_temporaryPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Removing the temporary library cache failed with {exception.GetType().Name}.");
        }
    }
}
