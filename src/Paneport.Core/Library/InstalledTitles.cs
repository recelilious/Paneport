// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Library;

// The store of the app manifests in the steamapps folder of the library
// (docs/design/library-and-downloads.md sections 6 and 14). A manifest is written to a temporary
// file and then moved over the real one, so that a stop in between leaves the old file.
// The file names carry the app ID, and a file whose content names another app counts as missing.
// One writer per title at a time: the temporary file of a title has a fixed name.
internal sealed class InstalledTitles
{
    private const string Prefix = "appmanifest_";
    private const string Extension = ".acf";
    private const string TemporaryExtension = ".tmp";
    private const string LogSource = nameof(InstalledTitles);

    private readonly LibraryFolders _folders;
    private readonly IFileSystem _files;
    private readonly ILog _log;

    /// <summary>Opens the store.</summary>
    /// <param name="folders">The folders of the library.</param>
    /// <param name="files">The file system, for reading, writing and replacing files.</param>
    /// <param name="log">The log.</param>
    public InstalledTitles(LibraryFolders folders, IFileSystem files, ILog log)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(log);
        _folders = folders;
        _files = files;
        _log = log;
    }

    /// <summary>Reads every app manifest in the library.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The manifests that could be read, in the order of their app IDs.</returns>
    public Task<IReadOnlyList<AppManifest>> LoadAllAsync(CancellationToken cancellationToken) =>
        LoadAllAsync(null, cancellationToken);

    /// <summary>Reads every app manifest in the library, and says which could not be read.</summary>
    /// <param name="unreadable">Receives the app ID of each manifest that cannot be used, or null where nothing asks.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The manifests that could be read, in the order of their app IDs.</returns>
    public async Task<IReadOnlyList<AppManifest>> LoadAllAsync(
        ICollection<uint>? unreadable, CancellationToken cancellationToken)
    {
        var found = new SortedDictionary<uint, string>();
        try
        {
            if (Directory.Exists(_folders.SteamApps))
            {
                foreach (var path in Directory.EnumerateFiles(_folders.SteamApps, Prefix + "*"))
                {
                    if (TryAppIdOf(Path.GetFileName(path), out var appId))
                    {
                        found[appId] = path;
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Listing the app manifests failed with {exception.GetType().Name}.");
        }

        var manifests = new List<AppManifest>();
        foreach (var (appId, path) in found)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await TryLoadAsync(appId, path, cancellationToken).ConfigureAwait(false) is { } manifest)
            {
                manifests.Add(manifest);
            }
            else
            {
                unreadable?.Add(appId);
            }
        }

        return manifests;
    }

    /// <summary>Reads the app manifest of one app, and no other.</summary>
    /// <param name="appId">The app ID.</param>
    /// <param name="logProblems">Whether a manifest that is there but cannot be used is logged.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The manifest, or null when there is none or it cannot be used.</returns>
    public async Task<AppManifest?> LoadAsync(uint appId, bool logProblems, CancellationToken cancellationToken)
    {
        var path = _folders.AppManifestOf(appId);
        if (!_files.FileExists(path))
        {
            return null;
        }

        return await TryLoadAsync(appId, path, cancellationToken, logProblems).ConfigureAwait(false);
    }

    /// <summary>Writes an app manifest, replacing the one of the same app.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <param name="cancellationToken">Cancels the write before the file is replaced.</param>
    /// <returns>A task that completes when the file is in place.</returns>
    /// <exception cref="IOException">The file could not be written. Its message can hold a local path.</exception>
    public async Task SaveAsync(AppManifest manifest, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(AppManifestText.Write(manifest));
        var path = _folders.AppManifestOf(manifest.AppId);
        var temporary = path + TemporaryExtension;
        _files.CreateDirectory(_folders.SteamApps);
        try
        {
            await _files.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);

            // The last point at which a cancel can still stop the save.
            cancellationToken.ThrowIfCancellationRequested();
            _files.ReplaceFile(temporary, path);
        }
        catch
        {
            RemoveTemporaryFile(temporary);
            throw;
        }
    }

    /// <summary>Deletes the app manifest of a title; a title without one is not an error.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <exception cref="IOException">The file could not be deleted. Its message can hold a local path.</exception>
    public void Delete(uint appId)
    {
        // Deleting in a folder that is not there is an error on some file systems.
        if (!_files.DirectoryExists(_folders.SteamApps))
        {
            return;
        }

        var path = _folders.AppManifestOf(appId);
        _files.DeleteFile(path);
        RemoveTemporaryFile(path + TemporaryExtension);
    }

    // The ID in a name such as appmanifest_4100000100.acf. Only the exact spelling that this
    // store writes counts, so that a temporary file or a name with other digits never does.
    private static bool TryAppIdOf(string fileName, out uint appId)
    {
        appId = 0;
        if (!fileName.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
            || !fileName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var digits = fileName.AsSpan(Prefix.Length, fileName.Length - Prefix.Length - Extension.Length);
        return digits is [>= '1' and <= '9', ..] or ['0']
            && uint.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out appId)
            && appId != 0;
    }

    private async Task<AppManifest?> TryLoadAsync(uint appId, string path, CancellationToken cancellationToken, bool logProblems = true)
    {
        string text;
        try
        {
            var bytes = await _files.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            if (bytes.Length > AppManifestText.MaxLength * 4L)
            {
                return Missing(appId, "is too large", logProblems);
            }

            text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(bytes);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Missing(appId, $"cannot be read ({exception.GetType().Name})", logProblems);
        }

        if (!AppManifestText.TryRead(text, out var manifest))
        {
            return Missing(appId, "is not an app manifest", logProblems);
        }

        return manifest.AppId == appId ? manifest : Missing(appId, "names another app", logProblems);
    }

    // The log names the app ID taken from the file's name, and never the path.
    private AppManifest? Missing(uint appId, string reason, bool logProblems)
    {
        if (!logProblems)
        {
            return null;
        }

        _log.Write(LogLevel.Warning, LogSource, string.Create(CultureInfo.InvariantCulture, $"The app manifest of app {appId} {reason}; it counts as missing."));
        return null;
    }

    private void RemoveTemporaryFile(string path)
    {
        try
        {
            _files.DeleteFile(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Removing a temporary app manifest failed with {exception.GetType().Name}.");
        }
    }
}
