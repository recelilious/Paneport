// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Texts;

namespace Paneport.Core.Files;

/// <summary>Why the file manager does not do something.</summary>
public enum FileProblem
{
    /// <summary>The file or folder is not there.</summary>
    NotThere,

    /// <summary>A game session starts or runs.</summary>
    GameRuns,

    /// <summary>The Steam title is being installed, updated, checked or removed.</summary>
    TitleBusy,

    /// <summary>A place as a whole.</summary>
    PlaceItself,

    /// <summary>A program file that Steam installed.</summary>
    SteamProgram,

    /// <summary>A folder that holds program files that Steam installed.</summary>
    HoldsSteamProgram,

    /// <summary>Files that Steam installed, into Imported or Exported.</summary>
    SteamStays,

    /// <summary>Sharing files that Steam installed.</summary>
    SteamNotShared,

    /// <summary>A folder that Windows needs.</summary>
    SystemFolder,

    /// <summary>A place that Paneport keeps for itself.</summary>
    Reserved,

    /// <summary>A file that decides how a game connects to Steam, into the folder of a Steam title.</summary>
    SteamConnection,

    /// <summary>A name that Windows does not allow.</summary>
    BadName,

    /// <summary>The name is taken.</summary>
    NameTaken,

    /// <summary>Two names of one folder differ only in case.</summary>
    SameNames,

    /// <summary>A folder into itself.</summary>
    IntoItself,

    /// <summary>A move to where the entry is.</summary>
    AlreadyHere,

    /// <summary>Names are there, and no answer says what to do.</summary>
    NeedsAnswer,

    /// <summary>A file and a folder with one name.</summary>
    FileAndFolder,

    /// <summary>A replacement of program files that Steam installed; <see cref="FileRefusal.Count"/> says of how many.</summary>
    ReplacesSteamProgram,

    /// <summary>Not enough free space.</summary>
    NoSpace,

    /// <summary>Something changed between the plan and the run.</summary>
    Changed,

    /// <summary>Nothing is left to share.</summary>
    NothingToShare,

    /// <summary>An import of something that lies in the app already.</summary>
    InsideApp,

    /// <summary>An import of something that is only in the cloud, in whole or in part.</summary>
    NotDownloaded,

    /// <summary>A move of a folder that holds links into Imported or Exported, which other apps see.</summary>
    LinksStay,

    /// <summary>A file that is no readable zip archive.</summary>
    NotArchive,

    /// <summary>An archive with a path that leaves its folder.</summary>
    ArchivePath,

    /// <summary>An archive with a link.</summary>
    ArchiveLink,

    /// <summary>An archive with a password.</summary>
    ArchivePassword,

    /// <summary>An archive with a method that cannot be read.</summary>
    ArchiveMethod,

    /// <summary>An archive with too many entries.</summary>
    ArchiveTooMany,

    /// <summary>An archive whose data is not what it states.</summary>
    ArchiveDamaged,

    /// <summary>The system failed; <see cref="FileRefusal.ErrorType"/> says how.</summary>
    Failed,
}

/// <summary>A refusal with its sentence.</summary>
/// <param name="Problem">Why.</param>
/// <param name="Count">How many files, for <see cref="FileProblem.ReplacesSteamProgram"/>.</param>
/// <param name="ErrorType">The exception's type, for <see cref="FileProblem.Failed"/>.</param>
public sealed record FileRefusal(FileProblem Problem, int Count = 0, string? ErrorType = null)
{
    /// <summary>
    /// Gets the app ID of the Steam title whose unfinished download is why, for <see cref="FileProblem.TitleBusy"/>. Its
    /// page is where the download goes on or is cancelled. Null for a removal, which ends by itself.
    /// </summary>
    public uint? AppId { get; init; }

    /// <summary>Gets the sentence for the user.</summary>
    public string Text => Problem switch
    {
        FileProblem.ReplacesSteamProgram => FileTexts.ReplacesPrograms(Count),
        FileProblem.Failed when ErrorType is not null => FileTexts.FailedWithType(ErrorType),
        FileProblem.TitleBusy when AppId is not null => FileTexts.DownloadNotFinished,
        _ => FileTexts.Refusal(Problem),
    };
}

// Ends a plan or a run with a refusal. It never leaves the file manager.
internal sealed class FileRefusedException(FileRefusal refusal) : Exception("The file manager refused a work.")
{
    internal FileRefusedException(FileProblem problem)
        : this(new FileRefusal(problem))
    {
    }

    internal FileRefusal Refusal { get; } = refusal;
}
