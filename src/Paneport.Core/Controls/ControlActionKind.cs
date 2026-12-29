// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>The sorts of a <see cref="ControlAction"/>. C-0008 section 7 allows no other.</summary>
public enum ControlActionKind
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>A <see cref="PadPart"/> of the gamepad.</summary>
    Pad,

    /// <summary>A key of the keyboard, by its usage on the HID page 7.</summary>
    Key,

    /// <summary>A <see cref="MousePart"/>.</summary>
    Mouse,

    /// <summary>The four keys of a <see cref="Controls.DirectionKeys"/> set.</summary>
    DirectionKeys,

    /// <summary>An <see cref="AppControl"/>, which the title does not see.</summary>
    App,

    /// <summary>A macro of the same preset, by its place in the list.</summary>
    Macro,
}
