// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Steam;
using Paneport.Core.Storage;

namespace Paneport.Core.Downloads;

// What every download run needs from outside, gathered once by the library: the folders, the
// sources of content, the clock and the few questions that only the library can answer.
internal sealed class RunEnvironment
{
    internal required LibraryFolders Folders { get; init; }

    internal required IFileSystem Files { get; init; }

    internal required IDepotContentSource Content { get; init; }

    internal required ISteamService Steam { get; init; }

    internal required TimeProvider Time { get; init; }

    internal required ILog Log { get; init; }

    // The free space of the volume that holds a path, or null when the system gives none.
    internal required Func<string, long?> FreeBytes { get; init; }

    // Renews the backup marks after an install or an update.
    internal required Action MarkBackups { get; init; }

    // The app manifest of an installed title, or null.
    internal required Func<uint, AppManifest?> InstalledOf { get; init; }

    // Writes the app manifest, which marks the title as installed.
    internal required Func<AppManifest, CancellationToken, Task> SaveAppManifest { get; init; }

    // True when no app manifest of another title names the folder (ignoring letter case), so that
    // an existing folder of that name is the rest of an interrupted removal.
    internal required Func<uint, string, bool> FolderIsLeftover { get; init; }

    // True when the folder belongs to another installed title, so that an install into it is
    // refused. A folder that no title owns is moved aside instead.
    internal required Func<uint, string, bool> FolderUsedByOther { get; init; }

    // Reads the app again from Steam and returns its depots now, or null when that is not possible.
    internal required Func<DownloadRecord, CancellationToken, Task<RefreshedDepots?>> RefreshDepots { get; init; }

    // Deletes the files of a cancelled install that its commit had moved to the library. It is called
    // before the download's folder goes and does not throw.
    internal Func<DownloadRecord, Task>? DiscardInstall { get; init; }

    // Called before each step of the commit; a test that stops here plays an app that was ended.
    internal Func<CommitStep, CancellationToken, Task>? CommitHook { get; init; }

    // Cancelled when the instance is dropped without saving anything.
    internal CancellationToken AbandonToken { get; init; }
}
