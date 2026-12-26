// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>Where the preparation before a game stands, as the sheet shows it.</summary>
public enum PreparationStep
{
    /// <summary>The player is told what will happen.</summary>
    Asks,

    /// <summary>The helper app was asked for and has not attached.</summary>
    Waits,

    /// <summary>The helper app attached; the preparation runs, or the game is being made ready.</summary>
    Works,

    /// <summary>iOS did not open the helper app.</summary>
    NotOpened,

    /// <summary>The helper app did not attach in time.</summary>
    NotConnected,

    /// <summary>The preparation failed for the life of the app.</summary>
    Failed,
}
