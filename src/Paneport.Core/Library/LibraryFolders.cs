// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace Paneport.Core.Library;

/// <summary>
/// Where the Steam titles lie on the disk (<c>docs/design/library-and-downloads.md</c> section 6).
/// The library folder has the layout of a Steam library folder, so that Valve's client can be
/// pointed at it.
/// </summary>
public sealed class LibraryFolders
{
    /// <summary>Creates the folders' names. Nothing is created on the disk.</summary>
    /// <param name="library">The full path of the library folder of C-0004 section 4.</param>
    /// <param name="downloads">The full path of the downloads folder, on the same volume.</param>
    public LibraryFolders(string library, string downloads)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(library);
        ArgumentException.ThrowIfNullOrWhiteSpace(downloads);
        Library = library;
        Downloads = downloads;
        SteamApps = Path.Combine(library, "steamapps");
        Common = Path.Combine(SteamApps, "common");
    }

    /// <summary>Gets the library folder.</summary>
    public string Library { get; }

    /// <summary>Gets the downloads folder.</summary>
    public string Downloads { get; }

    /// <summary>Gets the folder of the app manifests.</summary>
    public string SteamApps { get; }

    /// <summary>Gets the folder that holds one folder for each installed title.</summary>
    public string Common { get; }

    /// <summary>Gets the path of a title's app manifest.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <returns>The full path.</returns>
    public string AppManifestOf(uint appId) =>
        Path.Combine(SteamApps, string.Create(CultureInfo.InvariantCulture, $"appmanifest_{appId}.acf"));

    /// <summary>Gets a title's install folder.</summary>
    /// <param name="folderName">The folder's name, which was checked to be one plain name.</param>
    /// <returns>The full path.</returns>
    public string InstallFolderOf(string folderName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderName);
        return Path.Combine(Common, folderName);
    }

    /// <summary>Gets the folder of the depot manifests of an installed title.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <returns>The full path.</returns>
    public string InstalledManifestsOf(uint appId) => Path.Combine(Library, ".paneport", NameOf(appId));

    /// <summary>
    /// Gets the folder of files that Paneport found in a title's place and did not put there. They
    /// may be the user's, so they are moved here instead of being deleted.
    /// </summary>
    /// <param name="appId">The title's app ID.</param>
    /// <returns>The full path.</returns>
    public string KeptOf(uint appId) => Path.Combine(Library, ".paneport", "kept", NameOf(appId));

    /// <summary>
    /// Gets the path of the mark that a removal writes before it deletes anything. It holds the name
    /// of the install folder, and goes when the folder is gone.
    /// </summary>
    /// <param name="appId">The title's app ID.</param>
    /// <returns>The full path.</returns>
    public string RemovalMarkOf(uint appId) => Path.Combine(Library, ".paneport", "removing", NameOf(appId));

    /// <summary>Gets the folder of a title's download.</summary>
    /// <param name="appId">The title's app ID.</param>
    /// <returns>The full path.</returns>
    public string DownloadOf(uint appId) => Path.Combine(Downloads, NameOf(appId));

    private static string NameOf(uint appId) => string.Create(CultureInfo.InvariantCulture, $"steam-{appId}");
}
