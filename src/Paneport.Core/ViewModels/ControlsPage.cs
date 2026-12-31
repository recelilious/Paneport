// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels;

/// <summary>The pages of the panel that adjusts the on-screen controls.</summary>
public enum ControlsPage
{
    /// <summary>What belongs to all controls.</summary>
    All,

    /// <summary>What belongs to the chosen control.</summary>
    One,

    /// <summary>The feel of the chosen stick.</summary>
    Stick,

    /// <summary>The controls that can be added.</summary>
    Add,

    /// <summary>Where the game's picture stands.</summary>
    Picture,

    /// <summary>What a finger on the picture does as the mouse.</summary>
    Mouse,

    /// <summary>What the chosen control sends.</summary>
    Sends,

    /// <summary>The macro that the chosen control sends.</summary>
    Macro,

    /// <summary>The keys that fill that macro.</summary>
    MacroKeys,

    /// <summary>What belongs to the button of the menu, which is chosen like a control.</summary>
    MenuButton,
}
