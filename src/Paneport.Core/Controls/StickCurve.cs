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

    // What the curve gives, both from 0 to 1. Between two points it is a cubic whose slope at a point is the harmonic
    // mean of the slopes on both sides, so that it never falls and has no corner.
    internal double At(double part)
    {
        ReadOnlySpan<double> xs = [0, X1 / 100.0, X2 / 100.0, 1];
        ReadOnlySpan<double> ys = [0, Y1 / 100.0, Y2 / 100.0, 1];
        var at = part < xs[1] ? 0 : part < xs[2] ? 1 : 2;
        var width = xs[at + 1] - xs[at];
        var slope = (ys[at + 1] - ys[at]) / width;
        var before = at == 0 ? slope : mean((ys[at] - ys[at - 1]) / (xs[at] - xs[at - 1]), slope);
        var after = at == 2 ? slope : mean(slope, (ys[at + 2] - ys[at + 1]) / (xs[at + 2] - xs[at + 1]));
        var u = (part - xs[at]) / width;
        return ys[at] + (width * u * (before + (u * ((3 * slope) - (2 * before) - after + (u * (before + after - (2 * slope)))))));

        static double mean(double one, double other) => one * other <= 0 ? 0 : 2 * one * other / (one + other);
    }
}
