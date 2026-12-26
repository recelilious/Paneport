// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// One input event, with the members of <c>pp_input_event_t</c> except its struct size and its
/// reserved member. The kind says which members mean something; the factory methods fill them as
/// <c>input.h</c> requires, and leave the others 0.
/// </summary>
public readonly record struct InputEvent
{
    /// <summary>Gets the kind.</summary>
    public InputEventKind Kind { get; init; }

    /// <summary>Gets the player slot of a gamepad or the finger of a touch.</summary>
    public uint Id { get; init; }

    /// <summary>Gets the buttons of a gamepad, the usage of a key, or a mouse button.</summary>
    public uint Code { get; init; }

    /// <summary>Gets 1 for connected or down, 0 for gone or up, or the phase of a touch.</summary>
    public uint State { get; init; }

    /// <summary>Gets the left stick, a motion, a position or the horizontal wheel.</summary>
    public int X { get; init; }

    /// <summary>Gets the left stick, a motion, a position or the wheel.</summary>
    public int Y { get; init; }

    /// <summary>Gets the right stick.</summary>
    public int RightX { get; init; }

    /// <summary>Gets the right stick.</summary>
    public int RightY { get; init; }

    /// <summary>Gets the left trigger.</summary>
    public uint LeftTrigger { get; init; }

    /// <summary>Gets the right trigger.</summary>
    public uint RightTrigger { get; init; }

    /// <summary>Makes the event of a connected gamepad with its whole state.</summary>
    /// <param name="slot">The player slot, 0 to 3.</param>
    /// <param name="state">The state.</param>
    /// <returns>The event.</returns>
    public static InputEvent Gamepad(int slot, PadState state) => new()
    {
        Kind = InputEventKind.Gamepad,
        Id = (uint)slot,
        Code = (uint)state.Buttons,
        State = 1,
        X = state.LeftX,
        Y = state.LeftY,
        RightX = state.RightX,
        RightY = state.RightY,
        LeftTrigger = state.LeftTrigger,
        RightTrigger = state.RightTrigger,
    };

    /// <summary>Makes the event of a gamepad that is gone.</summary>
    /// <param name="slot">The player slot, 0 to 3.</param>
    /// <returns>The event, which carries zeroes as <c>input.h</c> demands.</returns>
    public static InputEvent GamepadGone(int slot) => new() { Kind = InputEventKind.Gamepad, Id = (uint)slot };

    /// <summary>Makes a key event.</summary>
    /// <param name="usage">The usage on the HID page 7, 1 to 65535.</param>
    /// <param name="down">Whether the key went down.</param>
    /// <returns>The event.</returns>
    public static InputEvent Key(int usage, bool down) => new()
    {
        Kind = InputEventKind.Key,
        Code = (uint)usage,
        State = down ? 1u : 0u,
    };

    /// <summary>Makes a mouse motion.</summary>
    /// <param name="dx">The counts to the right.</param>
    /// <param name="dy">The counts down.</param>
    /// <returns>The event.</returns>
    public static InputEvent MouseMove(int dx, int dy) => new() { Kind = InputEventKind.MouseMove, X = dx, Y = dy };

    /// <summary>Makes an absolute pointer position.</summary>
    /// <param name="x">From 0 at the left edge of the game's picture to 65535 at the right edge.</param>
    /// <param name="y">From 0 at the top edge to 65535 at the bottom edge.</param>
    /// <returns>The event.</returns>
    public static InputEvent MousePosition(int x, int y) => new() { Kind = InputEventKind.MousePosition, X = x, Y = y };

    /// <summary>Makes a mouse button event.</summary>
    /// <param name="button">The button.</param>
    /// <param name="down">Whether it went down.</param>
    /// <returns>The event.</returns>
    public static InputEvent MouseButton(MouseButton button, bool down) => new()
    {
        Kind = InputEventKind.MouseButton,
        Code = (uint)button,
        State = down ? 1u : 0u,
    };

    /// <summary>Makes a wheel event.</summary>
    /// <param name="x">The horizontal wheel, 120 for one notch, right positive.</param>
    /// <param name="y">The wheel, 120 for one notch, away from the user positive.</param>
    /// <returns>The event.</returns>
    public static InputEvent MouseWheel(int x, int y) => new() { Kind = InputEventKind.MouseWheel, X = x, Y = y };

    /// <summary>Makes a touch event.</summary>
    /// <param name="id">The number of the finger.</param>
    /// <param name="phase">The phase.</param>
    /// <param name="x">From 0 at the left edge of the game's picture to 65535 at the right edge.</param>
    /// <param name="y">From 0 at the top edge to 65535 at the bottom edge.</param>
    /// <returns>The event.</returns>
    public static InputEvent Touch(uint id, TouchPhase phase, int x, int y) => new()
    {
        Kind = InputEventKind.Touch,
        Id = id,
        State = (uint)phase + 1,
        X = x,
        Y = y,
    };
}
