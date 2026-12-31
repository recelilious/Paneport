// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.ViewModels;

/// <summary>A group of what a control can send.</summary>
public enum ControlChoiceGroup
{
    /// <summary>The parts of a gamepad.</summary>
    Gamepad,

    /// <summary>The keys of the main page of the app's keyboard.</summary>
    Keys,

    /// <summary>The keys of its second page.</summary>
    MoreKeys,

    /// <summary>The mouse, what the app does itself, and the rest.</summary>
    Others,

    /// <summary>The preset's macros.</summary>
    Macros,
}
