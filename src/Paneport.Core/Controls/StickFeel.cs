// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>How a stick answers, on the screen and on a real controller.</summary>
public sealed record StickFeel
{
    /// <summary>Gets whether the stick's middle is where the finger lands, and not always at the same place.</summary>
    public bool FollowsFinger { get; init; }

    /// <summary>Gets whether a double tap presses the stick, while it sends one of the gamepad's.</summary>
    public bool DoubleTapPresses { get; init; } = true;

    /// <summary>Gets how much the title gets for how far the stick is pushed.</summary>
    public StickCurve Curve { get; init; } = StickCurve.Line;

    /// <summary>Gets which part of the stick's way counts.</summary>
    public StickDeadZone DeadZone { get; init; } = StickDeadZone.Normal;
}
