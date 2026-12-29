// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>
/// The two kinds of control presets, by the buttons that the player operates and never by what these send
/// (C-0008 section 7).
/// </summary>
public enum ControlPresetKind
{
    /// <summary>The buttons and sticks of a gamepad.</summary>
    Gamepad,

    /// <summary>The keys of a keyboard, and a mouse.</summary>
    KeyboardMouse,
}
