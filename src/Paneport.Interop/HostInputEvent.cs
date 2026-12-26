// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// One input event, as <c>pp_input_event_t</c> carries it (version 1.16, <c>paneport/input.h</c>).
/// The kind says which members count; a member that the kind does not name must be 0, or the host
/// refuses the batch. The host checks every range, which <c>paneport/input.h</c> lists.
/// </summary>
/// <param name="Kind">What happened.</param>
/// <param name="TimeNs">When it happened, in nanoseconds of the system's uptime clock, or 0 when not known.</param>
/// <param name="Id">The player slot of a gamepad, or the number of a finger.</param>
/// <param name="Code">The buttons of a gamepad, the usage of a key, or a mouse button.</param>
/// <param name="State">1 for connected or down, 0 for gone or up, or the phase of a touch.</param>
/// <param name="X">The left stick, a motion, a position or the horizontal wheel.</param>
/// <param name="Y">The left stick, a motion, a position or the wheel.</param>
/// <param name="RightX">The right stick.</param>
/// <param name="RightY">The right stick.</param>
/// <param name="LeftTrigger">The left trigger, 0 to 255.</param>
/// <param name="RightTrigger">The right trigger, 0 to 255.</param>
public readonly record struct HostInputEvent(
    HostInputKind Kind,
    ulong TimeNs = 0,
    uint Id = 0,
    uint Code = 0,
    uint State = 0,
    int X = 0,
    int Y = 0,
    int RightX = 0,
    int RightY = 0,
    uint LeftTrigger = 0,
    uint RightTrigger = 0)
{
    /// <summary>Makes the state of a connected gamepad.</summary>
    /// <param name="slot">The player slot, 0 to 3.</param>
    /// <param name="buttons">The <c>PP_PAD_</c> buttons that are down.</param>
    /// <param name="leftX">The left stick, -32768 to 32767.</param>
    /// <param name="leftY">The left stick, -32768 to 32767, up positive.</param>
    /// <param name="rightX">The right stick.</param>
    /// <param name="rightY">The right stick.</param>
    /// <param name="leftTrigger">The left trigger, 0 to 255.</param>
    /// <param name="rightTrigger">The right trigger, 0 to 255.</param>
    /// <param name="timeNs">When it happened, or 0.</param>
    /// <returns>The event.</returns>
    public static HostInputEvent Gamepad(
        uint slot, uint buttons, int leftX, int leftY, int rightX, int rightY, uint leftTrigger, uint rightTrigger, ulong timeNs = 0) =>
        new(HostInputKind.Gamepad, timeNs, slot, buttons, 1, leftX, leftY, rightX, rightY, leftTrigger, rightTrigger);

    /// <summary>Makes the event of a gamepad that went away. The host refuses it with any other value.</summary>
    /// <param name="slot">The player slot, 0 to 3.</param>
    /// <param name="timeNs">When it happened, or 0.</param>
    /// <returns>The event.</returns>
    public static HostInputEvent GamepadGone(uint slot, ulong timeNs = 0) => new(HostInputKind.Gamepad, timeNs, slot);

    /// <summary>Makes a key event.</summary>
    /// <param name="usage">The usage on HID page 7, 1 to 65535.</param>
    /// <param name="down">True for a press, false for a release.</param>
    /// <param name="timeNs">When it happened, or 0.</param>
    /// <returns>The event.</returns>
    public static HostInputEvent Key(uint usage, bool down, ulong timeNs = 0) =>
        new(HostInputKind.Key, timeNs, Code: usage, State: down ? 1u : 0u);

    /// <summary>Makes a relative mouse motion.</summary>
    /// <param name="x">Counts to the right.</param>
    /// <param name="y">Counts down.</param>
    /// <param name="timeNs">When it happened, or 0.</param>
    /// <returns>The event.</returns>
    public static HostInputEvent MouseMove(int x, int y, ulong timeNs = 0) => new(HostInputKind.MouseMove, timeNs, X: x, Y: y);

    /// <summary>Makes an absolute pointer position.</summary>
    /// <param name="x">0 at the left edge of the game's picture to 65535 at the right edge.</param>
    /// <param name="y">0 at the top edge to 65535 at the bottom edge.</param>
    /// <param name="timeNs">When it happened, or 0.</param>
    /// <returns>The event.</returns>
    public static HostInputEvent MousePosition(int x, int y, ulong timeNs = 0) =>
        new(HostInputKind.MousePosition, timeNs, X: x, Y: y);

    /// <summary>Makes a mouse button event.</summary>
    /// <param name="button">The button, 1 (left) to 5 (the second extra button).</param>
    /// <param name="down">True for a press, false for a release.</param>
    /// <param name="timeNs">When it happened, or 0.</param>
    /// <returns>The event.</returns>
    public static HostInputEvent MouseButton(uint button, bool down, ulong timeNs = 0) =>
        new(HostInputKind.MouseButton, timeNs, Code: button, State: down ? 1u : 0u);

    /// <summary>Makes a wheel event.</summary>
    /// <param name="horizontal">Horizontal turn, 120 for one notch, right positive.</param>
    /// <param name="vertical">Vertical turn, 120 for one notch, away from the user positive.</param>
    /// <param name="timeNs">When it happened, or 0.</param>
    /// <returns>The event.</returns>
    public static HostInputEvent MouseWheel(int horizontal, int vertical, ulong timeNs = 0) =>
        new(HostInputKind.MouseWheel, timeNs, X: horizontal, Y: vertical);

    /// <summary>Makes a touch event.</summary>
    /// <param name="finger">The number of the finger.</param>
    /// <param name="phase">The phase of the touch.</param>
    /// <param name="x">0 to 65535 across the game's picture.</param>
    /// <param name="y">0 to 65535 down the game's picture.</param>
    /// <param name="timeNs">When it happened, or 0.</param>
    /// <returns>The event.</returns>
    public static HostInputEvent Touch(uint finger, HostTouchPhase phase, int x, int y, ulong timeNs = 0) =>
        new(HostInputKind.Touch, timeNs, finger, State: (uint)phase, X: x, Y: y);
}
