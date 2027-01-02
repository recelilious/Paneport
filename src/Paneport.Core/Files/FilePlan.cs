// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Files;

/// <summary>A kind of work of the file manager.</summary>
public enum FileWork
{
    /// <summary>Making a new folder.</summary>
    NewFolder,

    /// <summary>Renaming an entry.</summary>
    Rename,

    /// <summary>Copying entries into a folder.</summary>
    Copy,

    /// <summary>Moving entries into a folder.</summary>
    Move,

    /// <summary>Deleting entries for good.</summary>
    Delete,

    /// <summary>Copying files from outside the app into a folder.</summary>
    Import,

    /// <summary>Handing entries to another app.</summary>
    Share,

    /// <summary>Unpacking a zip archive into a new folder.</summary>
    Unzip,
}

/// <summary>What to do with names that are there already.</summary>
public enum FileAnswer
{
    /// <summary>No answer: a work that finds a name there is refused.</summary>
    None,

    /// <summary>Replace the files of the same name, and join the folders.</summary>
    Replace,

    /// <summary>Give what comes in a name of its own.</summary>
    KeepBoth,
}

/// <summary>How far a run is.</summary>
/// <param name="Done">The bytes written, or the entries moved.</param>
/// <param name="Total">The bytes to write, or the entries to move.</param>
public sealed record FileProgress(long Done, long Total)
{
    /// <summary>
    /// Gets whether a cancel is still taken. It is not any more once the run renames into place, and stays so
    /// until the run has ended.
    /// </summary>
    public bool CanCancel { get; init; } = true;
}

/// <summary>What a work would do. Making it changes nothing.</summary>
public sealed class FilePlan
{
    internal FilePlan(FileRequest request, FileRefusal? refusal, Layout? replace, Layout? keep)
    {
        Request = request;
        Refusal = refusal;
        ReplaceLayout = replace;
        KeepLayout = keep;
    }

    /// <summary>Gets the kind of work.</summary>
    public FileWork Work => Request.Work;

    /// <summary>Gets why the work is refused, or null when it can run.</summary>
    public FileRefusal? Refusal { get; }

    /// <summary>Gets the number of files that the work takes along.</summary>
    public int Files => Either?.Files ?? 0;

    /// <summary>Gets their size in bytes.</summary>
    public long Bytes => Either?.Bytes ?? 0;

    /// <summary>Gets the names that are there already in the target folder, so that the page can ask.</summary>
    public IReadOnlyList<string> NamesThere => Either?.NamesThere ?? [];

    /// <summary>Gets how many files <see cref="FileAnswer.Replace"/> would replace.</summary>
    public int FilesReplaced => ReplaceLayout?.Replaced.Count ?? 0;

    /// <summary>Gets whether <see cref="FileAnswer.Replace"/> would join a folder into one that is there.</summary>
    public bool JoinsFolders => ReplaceLayout?.Joins ?? false;

    /// <summary>Gets why <see cref="FileAnswer.Replace"/> is refused, or null when it is not.</summary>
    public FileRefusal? ReplaceRefusal { get; internal init; }

    /// <summary>Gets why <see cref="FileAnswer.KeepBoth"/> is refused, or null when it is not.</summary>
    public FileRefusal? KeepBothRefusal { get; internal init; }

    /// <summary>Gets whether the work changes, moves or deletes something that Steam installed.</summary>
    public bool BelongsToSteam => (ReplaceLayout?.Steam ?? false) || (KeepLayout?.Steam ?? false);

    /// <summary>Gets whether it changes, moves or deletes something that belongs to Windows.</summary>
    public bool BelongsToWindows => (ReplaceLayout?.Windows ?? false) || (KeepLayout?.Windows ?? false);

    /// <summary>Gets how many files of its folders a share leaves out because Steam installed them.</summary>
    public int StaysOut => Either?.StaysOut ?? 0;

    internal FileRequest Request { get; }

    internal Layout? ReplaceLayout { get; }

    internal Layout? KeepLayout { get; }

    private Layout? Either => ReplaceLayout ?? KeepLayout;
}

/// <summary>How a run ended.</summary>
/// <param name="Refusal">Why nothing was done, or null when the work is done.</param>
/// <param name="Files">The files that the work took along.</param>
/// <param name="Bytes">Their size in bytes.</param>
public sealed record FileResult(FileRefusal? Refusal, int Files, long Bytes)
{
    /// <summary>Gets the paths of a share, to hand to iOS until <see cref="FileManager.ReleaseShareAsync"/>.</summary>
    public IReadOnlyList<string> Paths { get; init; } = [];

    /// <summary>Gets the full path of the folder that an unpacking made, or null for another work.</summary>
    public string? Folder { get; init; }

    // The staging folder that holds copies among the paths, or null.
    internal string? SharedFolder { get; init; }
}

// What was asked for, which a run looks at again.
internal sealed record FileRequest(FileWork Work, IReadOnlyList<FileLocation> Items, FileLocation? Target, string? Name)
{
    // The paths outside the app that an import brings.
    public IReadOnlyList<string> Outside { get; init; } = [];

    // The language of the user's programs, whose code page reads the old names of an archive.
    public string? Language { get; init; }
}

// An entry that a share hands over: itself, or a copy without what has to stay.
internal sealed record Shared(FileNode Node, PlaceRules Rules, bool Copy);

// One rename into place. Top and Below say where the entry lies in the staging folder, for a work that
// writes there first; From is where it lies now. Replaced is what has to make way.
internal sealed record Step(int Top, string Below, string From, string To, string? Replaced);

// What a work does with one answer, as the disk is now.
internal sealed class Layout
{
    internal List<Step> Steps { get; } = [];

    // The entries that are copied into the staging folder first, by their number.
    internal List<FileNode> Staged { get; } = [];

    // The places in which the work changes something.
    internal List<FilePlace> Changed { get; } = [];

    internal List<string> NamesThere { get; } = [];

    // The files that are replaced, and the files that a delete takes: what the user was asked about.
    internal HashSet<string> Replaced { get; } = new(StringComparer.Ordinal);

    internal HashSet<string> Gone { get; } = new(StringComparer.Ordinal);

    // The folders that a move joined into others, the deepest first, which go when they are empty.
    internal List<string> Emptied { get; } = [];

    internal List<Shared> Shares { get; } = [];

    // The files of the shared folders that Steam installed, which no share hands over.
    internal int StaysOut { get; set; }

    // The folder that a new folder makes.
    internal string? NewFolder { get; set; }

    internal int Files { get; set; }

    internal long Bytes { get; set; }

    internal bool Steam { get; set; }

    internal bool Windows { get; set; }

    // Whether a folder goes into one of the same name.
    internal bool Joins { get; set; }

    internal int ProgramsInTheWay { get; set; }
}
