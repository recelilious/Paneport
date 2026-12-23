// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Prefixes;

/// <summary>
/// The files and links that a prefix held at one moment (<see cref="PrefixFileLister"/>). The names are
/// the real ones, so they can be seen only through <see cref="PrefixFileReport"/>, which masks them.
/// </summary>
public sealed class PrefixFileList
{
    internal PrefixFileList(
        DateTimeOffset takenAt,
        PrefixFolderState state,
        IReadOnlyList<PrefixFile> files,
        IReadOnlyList<string> folders,
        int unreadable,
        int? limit,
        IReadOnlySet<string>? template = null)
    {
        TakenAt = takenAt;
        State = state;
        Files = files;
        Folders = folders;
        Unreadable = unreadable;
        Limit = limit;
        Template = template;
    }

    /// <summary>Gets when the walk began, in UTC.</summary>
    public DateTimeOffset TakenAt { get; }

    /// <summary>Gets what stood where the prefix's folder should be.</summary>
    public PrefixFolderState State { get; }

    /// <summary>Gets the number of files and links.</summary>
    public int Count => Files.Count;

    /// <summary>
    /// Gets how many entries could not be read: a file or a folder that was locked, or that went away
    /// during the walk.
    /// </summary>
    public int Unreadable { get; }

    /// <summary>Gets the limit at which the walk stopped, or null when it saw everything.</summary>
    public int? Limit { get; }

    /// <summary>Gets whether the list holds everything that was there.</summary>
    public bool IsWhole => State == PrefixFolderState.Listed && Unreadable == 0 && Limit is null;

    // In ordinal order of the paths.
    internal IReadOnlyList<PrefixFile> Files { get; }

    // The folders that were seen, whose names the mask needs: a Wine user's folder can be empty.
    internal IReadOnlyList<string> Folders { get; }

    // The paths that the installer put into the prefix, a folder with a slash at its end, or null when the
    // prefix has no valid list of them.
    internal IReadOnlySet<string>? Template { get; }
}
