// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Input;

/// <summary>
/// What a controller reports, as GameController does: a flag for each button, triggers from 0 to 1
/// and sticks from -1 to 1 with up positive. <see cref="PadMapping.ToState"/> converts it.
/// </summary>
public readonly record struct PadReading
{
    /// <summary>Gets the d-pad's up.</summary>
    public bool DPadUp { get; init; }

    /// <summary>Gets the d-pad's down.</summary>
    public bool DPadDown { get; init; }

    /// <summary>Gets the d-pad's left.</summary>
    public bool DPadLeft { get; init; }

    /// <summary>Gets the d-pad's right.</summary>
    public bool DPadRight { get; init; }

    /// <summary>Gets the Menu button.</summary>
    public bool Menu { get; init; }

    /// <summary>Gets the View button.</summary>
    public bool View { get; init; }

    /// <summary>Gets the left stick's button.</summary>
    public bool LeftThumb { get; init; }

    /// <summary>Gets the right stick's button.</summary>
    public bool RightThumb { get; init; }

    /// <summary>Gets the left bumper.</summary>
    public bool LeftShoulder { get; init; }

    /// <summary>Gets the right bumper.</summary>
    public bool RightShoulder { get; init; }

    /// <summary>Gets the A button.</summary>
    public bool A { get; init; }

    /// <summary>Gets the B button.</summary>
    public bool B { get; init; }

    /// <summary>Gets the X button.</summary>
    public bool X { get; init; }

    /// <summary>Gets the Y button.</summary>
    public bool Y { get; init; }

    /// <summary>Gets the left trigger, 0 to 1.</summary>
    public float LeftTrigger { get; init; }

    /// <summary>Gets the right trigger, 0 to 1.</summary>
    public float RightTrigger { get; init; }

    /// <summary>Gets the left stick, -1 to 1 with right positive.</summary>
    public float LeftX { get; init; }

    /// <summary>Gets the left stick, -1 to 1 with up positive.</summary>
    public float LeftY { get; init; }

    /// <summary>Gets the right stick, -1 to 1 with right positive.</summary>
    public float RightX { get; init; }

    /// <summary>Gets the right stick, -1 to 1 with up positive.</summary>
    public float RightY { get; init; }
}
