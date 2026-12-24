// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Sessions;

namespace Paneport.Core.Heat;

/// <summary>
/// The curve of a preset and the caps that it gives (docs/design/memory.md section 4). The curve is
/// linear in frame time between the states, with nominal, fair, serious and critical at 1, 2, 3 and 4 and
/// the preset's two points at nominal and serious. Its value is taken to the nearest step, measured in
/// frames per second, and a tie takes the lower step.
/// </summary>
public static class HeatCurve
{
    // The caps that the curve's values are taken to, the highest first. The lowest is also the floor.
    private static readonly int[] s_steps = [120, 80, 60, 40, 30, HeatPoints.Minimum];

    /// <summary>Gets the points of a preset.</summary>
    /// <param name="preset">The preset; a value that is none of the four counts as Balanced.</param>
    /// <param name="custom">The user's points, which only Custom uses.</param>
    /// <returns>The points.</returns>
    public static HeatPoints PointsOf(HeatPreset preset, HeatPoints custom) => preset switch
    {
        HeatPreset.Saving => new HeatPoints(60, 30),
        HeatPreset.Performance => new HeatPoints(120, 60),
        HeatPreset.Custom => custom,
        _ => HeatPoints.Default,
    };

    /// <summary>Gets the caps of the four thermal states on a screen.</summary>
    /// <param name="preset">The preset.</param>
    /// <param name="custom">The user's points, which only Custom uses.</param>
    /// <param name="refreshRate">The highest refresh rate of the screen in Hz, or 0 when it is not known.</param>
    /// <returns>
    /// The caps. A step at or above the screen's rate is no cap, 0; with an unknown rate only the step of
    /// 120 is. A screen of 60 Hz paces only 30 evenly of the steps below it, so the steps of 40 and 24 are
    /// 30 there.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">Custom's points are not valid.</exception>
    public static HeatCaps CapsFor(HeatPreset preset, HeatPoints custom, double refreshRate)
    {
        var points = PointsOf(preset, custom);
        if (!points.IsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(custom), custom, "The points are from 24 to 120, the high one not above the normal one.");
        }

        return new HeatCaps(
            CapAt(points, 1, refreshRate),
            CapAt(points, 2, refreshRate),
            CapAt(points, 3, refreshRate),
            CapAt(points, 4, refreshRate));
    }

    private static int CapAt(HeatPoints points, int x, double refreshRate)
    {
        var step = Nearest(points, x);
        if (Math.Round(refreshRate) == 60 && step < 60)
        {
            step = 30;
        }

        var unlimited = GameGraphics.RateIsKnown(refreshRate) ? step >= refreshRate : step >= HeatPoints.Maximum;
        return unlimited ? 0 : step;
    }

    // With t(x) = 1/normal + (1/high - 1/normal) (x - 1) / 2, the curve's rate at x is the fraction below.
    // It is compared in whole numbers, so that a tie is a tie.
    private static int Nearest(HeatPoints points, int x)
    {
        long numerator = 2L * points.Normal * points.High;
        long denominator = ((3L - x) * points.High) + ((x - 1L) * points.Normal);
        var best = s_steps[0];
        foreach (var step in s_steps)
        {
            // The steps go down, so that the later of two equally near ones is the lower.
            if (Math.Abs(numerator - (step * denominator)) <= Math.Abs(numerator - (best * denominator)))
            {
                best = step;
            }
        }

        return best;
    }
}
