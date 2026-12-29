// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Controls;

/// <summary>
/// How much the title gets for how far a stick is pushed: a curve from nothing to all through two points, in percent.
/// </summary>
/// <param name="X1">How far the first point is pushed.</param>
/// <param name="Y1">What the title gets there.</param>
/// <param name="X2">How far the second point is pushed.</param>
/// <param name="Y2">What the title gets there.</param>
public readonly record struct StickCurve(int X1, int Y1, int X2, int Y2)
{
    /// <summary>Gets the curve that gives what is pushed.</summary>
    public static StickCurve Line { get; } = new(33, 33, 67, 67);

    /// <summary>Gets the curve that is finer in the middle.</summary>
    public static StickCurve Soft { get; } = new(35, 20, 70, 52);

    /// <summary>Gets the curve that is very fine in the middle, for aiming.</summary>
    public static StickCurve Fine { get; } = new(40, 12, 75, 42);

    /// <summary>Gets the curve that gives much for a small push.</summary>
    public static StickCurve Fast { get; } = new(25, 45, 60, 82);
}
