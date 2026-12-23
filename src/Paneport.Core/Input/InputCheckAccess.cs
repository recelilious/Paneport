// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>Whether the Input check page may read the controllers, the keyboard and the mouse now.</summary>
public enum InputCheckAccess
{
    /// <summary>Nothing else reads them.</summary>
    Free,

    /// <summary>The app is in the background.</summary>
    Background,

    /// <summary>A game's screen, or a test program's, has them.</summary>
    Game,
}
