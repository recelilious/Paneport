// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>The kinds of input events, with the values of the <c>PP_INPUT_</c> constants of <c>input.h</c>.</summary>
public enum InputEventKind : uint
{
    /// <summary>The whole state of one gamepad slot.</summary>
    Gamepad = 1,

    /// <summary>A key, by its usage on the HID keyboard page.</summary>
    Key = 2,

    /// <summary>The mouse moved by a number of counts.</summary>
    MouseMove = 3,

    /// <summary>The pointer is at a position across the game's picture.</summary>
    MousePosition = 4,

    /// <summary>A mouse button went down or up.</summary>
    MouseButton = 5,

    /// <summary>The wheel turned.</summary>
    MouseWheel = 6,

    /// <summary>A touch on the game view. Nothing in the app submits it yet.</summary>
    Touch = 7,
}
