// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>
/// How a game that the player quit on the Direct path ended (docs/design/session-flow.md section 3).
/// The session record names it.
/// </summary>
public enum GameQuit
{
    /// <summary>The game ended by itself after it was asked to close.</summary>
    Closed,

    /// <summary>The game was still running when the wait was over, and Paneport ended it.</summary>
    Timeout,

    /// <summary>The player quit a second time during the wait.</summary>
    Again,

    /// <summary>The game could not be asked, and Paneport ended it at once.</summary>
    Direct,
}
