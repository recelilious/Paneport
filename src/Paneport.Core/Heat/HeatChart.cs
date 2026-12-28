// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Heat;

/// <summary>
/// Where a preset's curve stands on its chart (<c>docs/design/native-pages.md</c> section 25). Heat goes to the right
/// and the frame rate up. Every place is a share of the chart from 0 to 1, so that a view only scales it.
/// </summary>
public static class HeatChart
{
    /// <summary>The place of the normal point, from the left.</summary>
    public const double NormalPlace = 1.0 / States;

    /// <summary>The place of the high point, from the left.</summary>
    public const double HighPlace = 3.0 / States;

    // The chart ends at the critical state, which is 4 on the curve.
    private const int States = 4;
    private const int PartsOfAState = 40;

    // The share of the height for the rates above 120. Its upper end stands for no limit.
    private const double ShareAbove = 0.13;

    /// <summary>Gets the points of the drawn curve, from the left to the right.</summary>
    /// <param name="points">The preset's points, which are valid.</param>
    /// <returns>As many points for every preset, so that one curve can turn into another.</returns>
    public static IReadOnlyList<(double Across, double Up)> CurveOf(HeatPoints points) =>
    [
        .. Enumerable.Range(0, (States * PartsOfAState) + 1).Select(part => (
            (double)part / (States * PartsOfAState),
            HeightOf(HeatCurve.RateAt(points, (double)part / PartsOfAState)))),
    ];

    /// <summary>Gets how high a frame rate stands.</summary>
    /// <param name="rate">The rate in frames per second, or infinity for no limit.</param>
    /// <returns>The height. It grows evenly up to 120, and from there ever more slowly to 1, without a corner.</returns>
    public static double HeightOf(double rate) => rate <= HeatPoints.Maximum
        ? rate / HeatPoints.Maximum * (1 - ShareAbove)
        : 1 - (ShareAbove * Math.Pow(HeatPoints.Maximum / rate, (1 - ShareAbove) / ShareAbove));

    /// <summary>Gets the frame rate that a point has at a height.</summary>
    /// <param name="height">The height, which may lie outside the chart.</param>
    /// <returns>The nearest rate that a point may have.</returns>
    public static int RateAt(double height) => (int)Math.Round(
        Math.Clamp(height / (1 - ShareAbove) * HeatPoints.Maximum, HeatPoints.Minimum, HeatPoints.Maximum));
}
