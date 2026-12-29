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

    /// <summary>A finger on the game's picture.</summary>
    Picture = 2,

    /// <summary>The controls on the screen.</summary>
    Controls = 4,
}
