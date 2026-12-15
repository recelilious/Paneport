// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
using Paneport.Core.Downloads;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Storage;

namespace Paneport.Core.Launch;

/// <summary>
/// Finds installed Steam titles through their app manifests in the library's <c>steamapps</c>
/// folder (docs/design/library-and-downloads.md sections 6 and 14). It only reads.
/// </summary>
public sealed class AppManifestInstalls : ISteamInstalls
{
    private readonly LibraryFolders _folders;
    private readonly InstalledTitles _titles;
    private readonly ILog _log;
    private readonly IFileSystem _files;
    private readonly object _lock = new();

    // The apps whose manifest was reported as bad in this run, so that a bad one is logged once.
    private readonly HashSet<uint> _reported = [];

    /// <summary>Creates the finder.</summary>
    /// <param name="folders">The library's folders.</param>
    /// <param name="files">The file system the library uses.</param>
    /// <param name="log">The log.</param>
    public AppManifestInstalls(LibraryFolders folders, IFileSystem files, ILog log)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(log);
        _folders = folders;
        _log = log;
        _files = files;
        _titles = new InstalledTitles(folders, files, log);
    }

    /// <inheritdoc />
    public async Task<SteamInstall?> FindAsync(uint appId, CancellationToken cancellationToken)
    {
        // Only the manifest of this app is read (appmanifest_<appid>.acf), never the others, and a
        // bad one is logged once per run: a scan asks for the same title again and again.
        bool firstReport;
        lock (_lock)
        {
            firstReport = !_reported.Contains(appId);
        }

        var found = await _titles.LoadAsync(appId, firstReport, cancellationToken).ConfigureAwait(false);
        if (found is null)
        {
            if (firstReport && _files.FileExists(_folders.AppManifestOf(appId)))
            {
                lock (_lock)
                {
                    _reported.Add(appId);
                }
            }

            return null;
        }

        // The install folder is one plain folder name below steamapps/common, as the library manager
        // checks it (library-and-downloads.md section 6): a name such as ".." or a rooted path would
        // let the scan and the session see more than the title's own files.
        if (!InstallPath.IsFolderName(found.InstallFolder))
        {
            bool report;
            lock (_lock)
            {
                report = _reported.Add(appId);
            }

            if (report)
            {
                _log.Write(LogLevel.Warning, nameof(AppManifestInstalls), string.Create(
                    CultureInfo.InvariantCulture, $"The app manifest of app {appId} names no plain install folder."));
            }

            return null;
        }

        lock (_lock)
        {
            // A good manifest again: a later bad one is news and is logged.
            _reported.Remove(appId);
        }

        return new SteamInstall(appId, _folders.InstallFolderOf(found.InstallFolder), ContentOf(found))
        {
            BuildId = found.BuildId,
        };
    }

    // The build and the manifest of each depot, in the order of the depot IDs, so that two app
    // manifests of the same content give the same text.
    private static string ContentOf(AppManifest manifest)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"build {manifest.BuildId}");
        foreach (var depot in manifest.Depots.OrderBy(depot => depot.DepotId))
        {
            text.Append(CultureInfo.InvariantCulture, $"; {depot.DepotId}={depot.ManifestId}");
        }

        return text.ToString();
    }
}
