// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;
using Paneport.Core.Steam;
using Paneport.Core.Storage;

namespace Paneport.Core.Library;

/// <summary>What <see cref="SteamLibrary"/> needs from the head that creates it.</summary>
public sealed class SteamLibraryOptions
{
    /// <summary>Gets the folders of the library and of the downloads, which lie on one volume.</summary>
    public required LibraryFolders Folders { get; init; }

    /// <summary>Gets the file system for the small files: records, app manifests and the cache.</summary>
    public required IFileSystem Files { get; init; }

    /// <summary>Gets the folder of the cache of the library list.</summary>
    public required string CacheFolder { get; init; }

    /// <summary>Gets Steam's library: the owned apps and each app's current content.</summary>
    public required ISteamLibrarySource Source { get; init; }

    /// <summary>Gets Steam's content servers.</summary>
    public required IDepotContentSource Content { get; init; }

    /// <summary>Gets the Steam service, whose session decides when downloads may run.</summary>
    public required ISteamService Steam { get; init; }

    /// <summary>Gets the compatibility database, whose effective settings give the language of an install.</summary>
    public required CompatDatabase Compat { get; init; }

    /// <summary>
    /// Gets the free space of the volume that holds a path, or null when the system gives none. The
    /// path may not exist yet; the function then asks for its nearest folder that does.
    /// </summary>
    public required Func<string, long?> FreeBytes { get; init; }

    /// <summary>Gets the action that renews the backup marks of the library and the downloads.</summary>
    public required Action MarkBackups { get; init; }

    /// <summary>Gets the clock, which every wait of the library goes through.</summary>
    public required TimeProvider Time { get; init; }

    /// <summary>Gets the log.</summary>
    public required ILog Log { get; init; }

    /// <summary>Gets the system's background task, or null where there is none.</summary>
    public IBackgroundDownloadTask? Background { get; init; }

    // A test stops the commit here, which plays an app that was ended at that point.
    internal Func<CommitStep, CancellationToken, Task>? CommitHook { get; init; }
}
