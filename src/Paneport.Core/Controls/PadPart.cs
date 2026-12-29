// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>The parts of a gamepad that a control can send.</summary>
/// <remarks>The first fifteen are the faces of <see cref="ControlFace"/> with the same names and numbers.</remarks>
public enum PadPart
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

    /// <summary>The left trigger, all the way.</summary>
    LeftTrigger,

    /// <summary>The right trigger, all the way.</summary>
    RightTrigger,

    /// <summary>The left stick pressed.</summary>
    LeftThumb,

    /// <summary>The right stick pressed.</summary>
    RightThumb,

    /// <summary>The View button.</summary>
    View,

    /// <summary>The Menu button.</summary>
    Menu,

    /// <summary>The whole d-pad.</summary>
    DPad,

    /// <summary>The left stick.</summary>
    LeftStick,

    /// <summary>The right stick.</summary>
    RightStick,

    /// <summary>The d-pad's up alone.</summary>
    DPadUp,

    /// <summary>The d-pad's down alone.</summary>
    DPadDown,

    /// <summary>The d-pad's left alone.</summary>
    DPadLeft,

    /// <summary>The d-pad's right alone.</summary>
    DPadRight,
}
