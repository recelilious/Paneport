// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Storage;

namespace Paneport.Core.Library;

/// <summary>
/// Gives the compatibility database what Steam said of an installed title, from the facts that lie
/// beside its installed manifests (docs/design/library-and-downloads.md section 6). It only reads.
/// </summary>
public sealed class InstalledSteamFactsSource
{
    private readonly IFileSystem _files;
    private readonly LibraryFolders _folders;

    /// <summary>Creates the source.</summary>
    /// <param name="files">The file system the library uses.</param>
    /// <param name="folders">The library's folders.</param>
    public InstalledSteamFactsSource(IFileSystem files, LibraryFolders folders)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(folders);
        _files = files;
        _folders = folders;
    }

    // Null when there are no facts that belong to the installed manifests.
    internal Task<InstalledSteamFacts?> ReadAsync(uint appId, CancellationToken cancellationToken) =>
        InstalledSteamFactsFile.ReadAsync(_files, _folders.InstalledManifestsOf(appId), cancellationToken);
}
