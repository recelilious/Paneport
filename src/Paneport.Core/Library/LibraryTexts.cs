// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Library;

// The plain words with which a request to install is refused. None names a path, key or account.
internal static class LibraryTexts
{
    internal const string AlreadyInstalled = "The title is installed and up to date.";
    internal const string NotListed = "Steam does not list this title for the account.";
    internal const string SteamUnavailable = "Steam could not be asked.";
    internal const string FolderTaken = "Another title already uses the folder of this one.";
    internal const string NoFolder = "Steam gives this title no install folder, so it cannot be installed.";
    internal const string FolderNotPlain = "The install folder of this title has a name that is not allowed.";
    internal const string NoDepot = "This title has no content for Windows that this account owns.";
    internal const string NoDownload = "The title has no download to resume.";
    internal const string SyncFailed = "The library could not be read.";
    internal const string NotAllDeleted = "Some files of the title could not be deleted.";
    internal const string NotSignedIn = "Paneport is signed out of Steam. Sign in first.";
    internal const string SignInNotDeleted = "Paneport could not delete the saved sign-in. Sign out again.";
    internal const string ListNotDeleted = "Paneport could not delete the saved game list. Sign out again.";

    // Whether the text is one of those that a sign-out gives of its own. An exception of the file
    // system has other texts, which can hold a path.
    internal static bool IsOfSignOut(string text) => text is SignInNotDeleted or ListNotDeleted;

    internal static string Of(DepotChoiceProblem problem) => problem switch
    {
        DepotChoiceProblem.NoFolderName => NoFolder,
        DepotChoiceProblem.FolderNameNotPlain => FolderNotPlain,
        _ => NoDepot,
    };
}
