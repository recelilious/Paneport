// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The kind of an input event: the <c>PP_INPUT_</c> values of <c>paneport/input.h</c>. The kind says
/// which members of <see cref="HostInputEvent"/> it uses; the others must be 0.
/// </summary>
public enum HostInputKind : uint
{
    /// <summary>
    /// The whole state of one gamepad (<c>PP_INPUT_GAMEPAD</c>): <c>Id</c> is the slot from 0 to 3,
    /// <c>State</c> is 1 while connected, <c>Code</c> holds the buttons, <c>X</c> and <c>Y</c> the left
    /// stick, <c>RightX</c> and <c>RightY</c> the right stick, and the two triggers go from 0 to 255.
    /// </summary>
    Gamepad = 1,

    /// <summary>A key (<c>PP_INPUT_KEY</c>): <c>Code</c> is its usage on HID page 7, <c>State</c> 1 for down.</summary>
    Key = 2,

    /// <summary>The mouse moved by <c>X</c> and <c>Y</c> counts (<c>PP_INPUT_MOUSE_MOVE</c>), right and down positive.</summary>
    MouseMove = 3,

    /// <summary>The pointer is at <c>X</c> and <c>Y</c>, from 0 to 65535 across the game's picture (<c>PP_INPUT_MOUSE_POSITION</c>).</summary>
    MousePosition = 4,

    /// <summary>A mouse button (<c>PP_INPUT_MOUSE_BUTTON</c>): <c>Code</c> is 1 to 5, <c>State</c> 1 for down.</summary>
    MouseButton = 5,

    /// <summary>The wheel turned (<c>PP_INPUT_MOUSE_WHEEL</c>): 120 for one notch, <c>Y</c> vertical and <c>X</c> horizontal.</summary>
    MouseWheel = 6,

    /// <summary>A touch on the game view (<c>PP_INPUT_TOUCH</c>): <c>Id</c> is the finger, <c>State</c> a <see cref="HostTouchPhase"/>.</summary>
    Touch = 7,
}
