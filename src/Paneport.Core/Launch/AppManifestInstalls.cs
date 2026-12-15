// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text;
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

    /// <summary>Creates the finder.</summary>
    /// <param name="folders">The library's folders.</param>
    /// <param name="files">The file system the library uses.</param>
    /// <param name="log">The log.</param>
    public AppManifestInstalls(LibraryFolders folders, IFileSystem files, ILog log)
    {
        ArgumentNullException.ThrowIfNull(folders);
        _folders = folders;
        _titles = new InstalledTitles(folders, files, log);
    }

    /// <inheritdoc />
    public async Task<SteamInstall?> FindAsync(uint appId, CancellationToken cancellationToken)
    {
        var manifests = await _titles.LoadAllAsync(cancellationToken).ConfigureAwait(false);
        if (manifests.FirstOrDefault(manifest => manifest.AppId == appId) is not { } found)
        {
            return null;
        }

        return new SteamInstall(appId, _folders.InstallFolderOf(found.InstallFolder), ContentOf(found));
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
