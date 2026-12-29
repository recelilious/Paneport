// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// Who holds a key or a mouse button down. The game sees it down from the first one who presses it until the last one
/// lets go of it, so that none of them takes it from another.
/// </summary>
[Flags]
public enum InputHolders
{
    /// <summary>Nobody.</summary>
    None = 0,

    /// <summary>A keyboard or a mouse that is connected, or what the app itself types, such as a pasted text.</summary>
    Device = 1,

    /// <summary>
    /// What is on the phone's screen: the controls, the app's keyboard, and the fingers on the game's picture. What a
    /// real controller sends by a preset counts here too. How many of them hold something is counted before it comes
    /// to the router.
    /// </summary>
    Screen = 2,
}
