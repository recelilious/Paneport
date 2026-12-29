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

    /// <summary>A keyboard or a mouse that is connected, or the phone's keyboard.</summary>
    Device = 1,

    /// <summary>
    /// What is on the phone's screen: the controls, and the fingers on the game's picture. How many of them hold
    /// something is counted before it comes to the router.
    /// </summary>
    Screen = 2,
}
