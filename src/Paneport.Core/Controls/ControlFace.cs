// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>
/// How a control looks. A control keeps its face whatever it sends, and the faces say of which kind a preset is.
/// </summary>
public enum ControlFace
{
    /// <summary>The A button.</summary>
    A,

    /// <summary>The B button.</summary>
    B,

    /// <summary>The X button.</summary>
    X,

    /// <summary>The Y button.</summary>
    Y,

    /// <summary>The left bumper.</summary>
    LeftShoulder,

    /// <summary>The right bumper.</summary>
    RightShoulder,

    /// <summary>The left trigger.</summary>
    LeftTrigger,

    /// <summary>The right trigger.</summary>
    RightTrigger,

    /// <summary>The button that presses the left stick.</summary>
    LeftThumb,

    /// <summary>The button that presses the right stick.</summary>
    RightThumb,

    /// <summary>The View button.</summary>
    View,

    /// <summary>The Menu button.</summary>
    Menu,

    /// <summary>The d-pad.</summary>
    DPad,

    /// <summary>The left stick.</summary>
    LeftStick,

    /// <summary>The right stick.</summary>
    RightStick,

    /// <summary>A key of a keyboard.</summary>
    Key,

    /// <summary>A button of a mouse.</summary>
    MouseButton,

    /// <summary>A strip that turns like the wheel of a mouse.</summary>
    Wheel,

    /// <summary>A stick beside keys, for walking.</summary>
    Stick,

    /// <summary>A button of either kind without a sign of its own.</summary>
    Blank,
}
