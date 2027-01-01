// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>What the button at the end of a row of the shelf does.</summary>
public enum ShelfAction
{
    /// <summary>The row has no button.</summary>
    None,

    /// <summary>Starts the title.</summary>
    Start,

    /// <summary>Updates the title.</summary>
    Update,

    /// <summary>Downloads the title.</summary>
    Download,

    /// <summary>Resumes the paused download.</summary>
    Resume,

    /// <summary>Tries the failed download again.</summary>
    Retry,

    /// <summary>The button shows the percentage and opens the Downloads tab.</summary>
    ShowDownload,

    /// <summary>Pauses the download.</summary>
    Pause,

    /// <summary>Opens the sign-in that the waiting download needs, after which it goes on.</summary>
    SignIn,
}
