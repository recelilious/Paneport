// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>The whole state of a gamepad, in XInput's units.</summary>
/// <param name="Buttons">The buttons that are down.</param>
/// <param name="LeftTrigger">The left trigger, 0 to 255.</param>
/// <param name="RightTrigger">The right trigger, 0 to 255.</param>
/// <param name="LeftX">The left stick, -32768 to 32767, right positive.</param>
/// <param name="LeftY">The left stick, up positive.</param>
/// <param name="RightX">The right stick, right positive.</param>
/// <param name="RightY">The right stick, up positive.</param>
public readonly record struct PadState(
    PadButtons Buttons = PadButtons.None,
    byte LeftTrigger = 0,
    byte RightTrigger = 0,
    short LeftX = 0,
    short LeftY = 0,
    short RightX = 0,
    short RightY = 0)
{
    /// <summary>Gets the state of a gamepad that nothing touches.</summary>
    public static PadState Neutral => default;
}
