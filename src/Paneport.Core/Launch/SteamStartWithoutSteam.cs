// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Texts;

namespace Paneport.Core.Launch;

/// <summary>
/// What a start without Steam carries once its checks have passed (C-0007 section 5 (b) and (c);
/// docs/design/start-without-steam.md section 5).
/// </summary>
/// <param name="Files">The comparison of the program files, for the log line of the start.</param>
/// <param name="DownloadsHeld">
/// The hold that has kept downloads and updates from the library since before the files were looked
/// at. Whoever starts the title releases it when no session starts.
/// </param>
public sealed record SteamStartWithoutSteam(ProgramFilesComparison Files, IAsyncDisposable DownloadsHeld)
{
    // What is known of a copy protection, and whether the title has another program to choose, for
    // what the player reads when the start ends soon.
    internal SteamProtection Protection { get; init; }

    internal bool HasOtherPrograms { get; init; }
}

/// <summary>Why a start without Steam was refused, when the decision allowed it.</summary>
public enum SteamStartRefusalKind
{
    /// <summary>The latest list of the account's apps does not hold the title.</summary>
    NotInLibrary,

    /// <summary>The program files are not as Steam sent them, or could not be compared.</summary>
    FilesNotAsSent,
}

/// <summary>A refused start without Steam, for the launch and for the title's page.</summary>
/// <param name="Kind">Which check refused it.</param>
/// <param name="FilePath">
/// The file that stands in the way, relative to the title's folder, or empty when none is named. It
/// is for the player's eyes and never goes into a log.
/// </param>
public sealed record SteamStartRefusal(SteamStartRefusalKind Kind, string FilePath)
{
    /// <summary>Gets the line for the player, in the language of the texts.</summary>
    public string Text => Kind switch
    {
        SteamStartRefusalKind.NotInLibrary => LaunchTexts.NotInSteamLibrary,
        _ => FilePath.Length > 0 ? LaunchTexts.FolderNotAsSent(FilePath) : LaunchTexts.FolderNotAsSentUnnamed,
    };
}
