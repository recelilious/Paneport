// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>What the main button of a title's page does.</summary>
public enum TitleAction
{
    /// <summary>The page has no button.</summary>
    None,

    /// <summary>Starts the title.</summary>
    Start,

    /// <summary>Downloads the title.</summary>
    Download,

    /// <summary>Updates the title.</summary>
    Update,

    /// <summary>Resumes the paused download.</summary>
    Resume,

    /// <summary>Tries the failed download again.</summary>
    Retry,

    /// <summary>The button shows the percentage and opens the Downloads tab.</summary>
    ShowDownload,

    /// <summary>The files of a finished download are checked, and a tap does nothing.</summary>
    Finish,

    /// <summary>Downloads Steam's own software, which the title needs to run.</summary>
    GetSteamSoftware,

    /// <summary>Opens the sign-in to Steam.</summary>
    SignIn,

    /// <summary>Checks the title's files once more.</summary>
    CheckAgain,

    /// <summary>Opens the menu from which the player chooses the program that starts.</summary>
    ChooseProgram,

    /// <summary>Connects to Steam again, or reads the player's list of games again.</summary>
    AskSteamAgain,
}
