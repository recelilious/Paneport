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

    /// <summary>
    /// Says where a point of the curve stands on the page's chart, which shows what is pushed across and what the
    /// title gets upwards.
    /// </summary>
    /// <param name="point">The point, 0 for the first one or 1 for the second one.</param>
    /// <returns>Both from 0 to 1.</returns>
    public (double Across, double Up) PointAt(int point)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)point, 1u, nameof(point));
        var (x, y) = point == 0 ? (Curve.X1, Curve.Y1) : (Curve.X2, Curve.Y2);
        return (
            (DeadZone.Inner + ((DeadZone.Outer - DeadZone.Inner) * x / 100.0)) / 100,
            (DeadZone.Start + ((100 - DeadZone.Start) * y / 100.0)) / 100);
    }

    // The reverse of PointAt, in whole percent. The moved point stops at the limits and at the other point.
    internal StickCurve WithPointAt(int point, double across, double up)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)point, 1u, nameof(point));
        var x = whole(((across * 100) - DeadZone.Inner) * 100 / (DeadZone.Outer - DeadZone.Inner));
        var y = whole(((up * 100) - DeadZone.Start) * 100 / (100 - DeadZone.Start));
        return point == 0
            ? Curve with { X1 = Math.Clamp(x, 5, Curve.X2 - 10), Y1 = Math.Clamp(y, 0, Curve.Y2) }
            : Curve with { X2 = Math.Clamp(x, Curve.X1 + 10, 95), Y2 = Math.Clamp(y, Curve.Y1, 100) };

        static int whole(double value) =>
            (int)Math.Round(Math.Clamp(value, -1000, 1000), MidpointRounding.AwayFromZero);
    }

    /// <summary>Gets what the title gets for a push, which is what the curve of the page shows.</summary>
    /// <param name="push">How far the stick is pushed, from 0 to 1.</param>
    /// <returns>What the title gets, from 0 to 1.</returns>
    public double AnswerTo(double push)
    {
        if (push * 100 <= DeadZone.Inner)
        {
            return 0;
        }

        var part = Math.Min(1, ((push * 100) - DeadZone.Inner) / (DeadZone.Outer - DeadZone.Inner));
        return (DeadZone.Start + ((100 - DeadZone.Start) * Curve.At(part))) / 100;
    }
}
