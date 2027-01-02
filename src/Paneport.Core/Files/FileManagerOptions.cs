// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;

namespace Paneport.Core.Files;

/// <summary>What a <see cref="FileManager"/> needs.</summary>
public sealed class FileManagerOptions
{
    /// <summary>Gets the app container's root folder.</summary>
    public required string ContainerRoot { get; init; }

    /// <summary>Gets the storage layout, whose backup marks are renewed after a change.</summary>
    public required StorageBootstrap Storage { get; init; }

    /// <summary>Gets the library of the titles that the user added.</summary>
    public required ILibraryService AddedTitles { get; init; }

    /// <summary>Gets the folder of an added title, as <see cref="GameImporter.InstallFolderOf"/> gives it.</summary>
    public required Func<TitleId, string> AddedFolderOf { get; init; }

    /// <summary>
    /// Gets whether an added title is being removed (<see cref="GameImporter.IsRemoving"/>), or null where none
    /// is. It is asked on a worker thread.
    /// </summary>
    public Func<TitleId, bool>? IsBeingRemoved { get; init; }

    /// <summary>
    /// Gets whether a title's own Windows files are being deleted with it
    /// (<see cref="GameSessionController.IsRemovingWindowsFiles"/>), or null where none are. It is
    /// asked on a worker thread.
    /// </summary>
    public Func<TitleId, bool>? IsDriveBeingDeleted { get; init; }

    /// <summary>Gets the Steam library, whose downloads say which titles are at work; null where there is none.</summary>
    public ISteamLibrary? SteamLibrary { get; init; }

    /// <summary>
    /// Gets whether a Windows session starts or runs (<see cref="FileManager.IsSession"/>). It is asked on a worker
    /// thread.
    /// </summary>
    public required Func<bool> GameRuns { get; init; }

    /// <summary>
    /// Gets what keeps the renames apart from a launch and from the start of the downloads, or null where nothing
    /// else works on the files.
    /// </summary>
    public FileWorkGate? Gate { get; init; }

    /// <summary>
    /// Gets the phone's first language, such as <c>ja-JP</c> or <c>zh-Hans-AU</c>, or null where it is not known.
    /// Its code page reads the old names of an archive when the language of the programs needs none of its own.
    /// </summary>
    public string? PhoneLanguage { get; init; }

    /// <summary>
    /// Gets when each title came onto the phone, or null where nothing keeps it; then what an added title brought
    /// is not known.
    /// </summary>
    public ILastUsedStore? LastUsed { get; init; }

    /// <summary>Gets the clock, against which a kept time of arrival is held.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Gets what keeps the device at work during a run, or null where it needs no such thing.</summary>
    public ICopyHold? CopyHold { get; init; }

    /// <summary>
    /// Gets what classifies a Steam title again after files in its folder changed, or null where
    /// nothing classifies them.
    /// </summary>
    public Func<uint, Task>? ClassifyAgain { get; init; }

    /// <summary>Gets the free space of the volume that holds a path, or null when unknown.</summary>
    public required Func<string, long?> FreeBytes { get; init; }

    /// <summary>Gets the log. No name, path or title is written to it.</summary>
    public required ILog Log { get; init; }
}
