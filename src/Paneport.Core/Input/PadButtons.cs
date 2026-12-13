// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>The buttons of a gamepad, with the values of XInput's masks and of <c>PP_PAD_</c>.</summary>
[Flags]
public enum PadButtons : ushort
{
    /// <summary>No button.</summary>
    None = 0,

    /// <summary>The d-pad's up.</summary>
    DPadUp = 0x0001,

    /// <summary>The d-pad's down.</summary>
    DPadDown = 0x0002,

    /// <summary>The d-pad's left.</summary>
    DPadLeft = 0x0004,

    /// <summary>The d-pad's right.</summary>
    DPadRight = 0x0008,

    /// <summary>The Menu button, which XInput calls Start.</summary>
    Menu = 0x0010,

    /// <summary>The View button, which XInput calls Back.</summary>
    View = 0x0020,

    /// <summary>The left stick pressed.</summary>
    LeftThumb = 0x0040,

    /// <summary>The right stick pressed.</summary>
    RightThumb = 0x0080,

    /// <summary>The left bumper.</summary>
    LeftShoulder = 0x0100,

    /// <summary>The right bumper.</summary>
    RightShoulder = 0x0200,

    /// <summary>The A button.</summary>
    A = 0x1000,

    /// <summary>The B button.</summary>
    B = 0x2000,

    /// <summary>The X button.</summary>
    X = 0x4000,

    /// <summary>The Y button.</summary>
    Y = 0x8000,
}
