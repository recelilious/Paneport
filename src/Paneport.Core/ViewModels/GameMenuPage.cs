// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels;

/// <summary>The pages of the menu over a running game.</summary>
public enum GameMenuPage
{
    /// <summary>The buttons and the settings that a player wants at hand.</summary>
    Main,

    /// <summary>The control presets with their pictures, of which one is chosen.</summary>
    Presets,

    /// <summary>What the player pasted: a preset that can be taken in, or why there is none.</summary>
    Pasted,
}
