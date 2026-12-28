// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Heat;
using Xunit;

namespace Paneport.Core.Tests.Heat;

/// <summary>The curve as the player sees it (<c>docs/design/native-pages.md</c> section 25).</summary>
public sealed class HeatChartTests
{
    private const double Near = 1e-9;

    private static readonly int[] s_steps = [120, 80, 60, 40, 30, 24];

    // The presets, and what Custom allows at its ends.
    public static TheoryData<int, int> Points { get; } = new()
    {
        { 60, 30 }, { 80, 40 }, { 120, 60 }, { 120, 24 }, { 120, 120 }, { 24, 24 }, { 100, 45 }, { 31, 30 },
    };

    [Theory]
    [MemberData(nameof(Points))]
    public void TheCurveStartsWithoutALimitAndGoesThroughBothPoints(int normal, int high)
    {
        var points = new HeatPoints(normal, high);

        Assert.Equal(double.PositiveInfinity, HeatCurve.RateAt(points, 0));
        Assert.Equal(normal, HeatCurve.RateAt(points, 1), Near);
        Assert.Equal(high, HeatCurve.RateAt(points, 3), Near);

        var curve = HeatChart.CurveOf(points);
        Assert.Equal((0, 1), curve[0]);
        Assert.Equal(1, curve[^1].Across);
        Assert.Equal(HeatChart.HeightOf(normal), curve.Single(place => place.Across == HeatChart.NormalPlace).Up, Near);
        Assert.Equal(HeatChart.HeightOf(high), curve.Single(place => place.Across == HeatChart.HighPlace).Up, Near);
    }

    [Theory]
    [MemberData(nameof(Points))]
    public void TheCurveNeverRisesAndNeverGoesBelowTheLowestCap(int normal, int high)
    {
        var curve = HeatChart.CurveOf(new HeatPoints(normal, high));

        Assert.All(curve.Zip(curve.Skip(1)), pair => Assert.True(pair.Second.Up <= pair.First.Up + Near, $"{pair}"));
        Assert.True(curve[^1].Up >= HeatChart.HeightOf(HeatPoints.Minimum) - Near);
        Assert.Equal(HeatChart.CurveOf(HeatPoints.Default).Count, curve.Count);
    }

    // The part before the first point runs into the straight one without a corner.
    [Theory]
    [MemberData(nameof(Points))]
    public void TheCurveBendsAtItsFirstPointWithoutACorner(int normal, int high)
    {
        const double Step = 1e-6;
        double timeAt(double x) => 1000 / HeatCurve.RateAt(new HeatPoints(normal, high), x);

        var before = (timeAt(1) - timeAt(1 - Step)) / Step;
        var after = (timeAt(1 + Step) - timeAt(1)) / Step;

        Assert.Equal(before, after, 1e-3);
    }

    // The caps are worked out in whole numbers and the drawn curve is not, so all of Custom's points are compared.
    [Fact]
    public void TheCapsAreTheDrawnCurveTakenToTheNearestStep()
    {
        for (var normal = HeatPoints.Minimum; normal <= HeatPoints.Maximum; normal++)
        {
            for (var high = HeatPoints.Minimum; high <= normal; high++)
            {
                var points = new HeatPoints(normal, high);
                var caps = HeatCurve.CapsFor(HeatPreset.Custom, points, 240);

                Assert.Equal(
                    (NearestTo(points, 1), NearestTo(points, 2), NearestTo(points, 3), NearestTo(points, 4)),
                    (caps.Nominal, caps.Fair, caps.Serious, caps.Critical));
            }
        }
    }

    [Fact]
    public void TheHeightGrowsEvenlyTo120AndEndsAtNoLimit()
    {
        const double Step = 1e-6;

        Assert.Equal(0, HeatChart.HeightOf(0));
        Assert.Equal(HeatChart.HeightOf(120), 2 * HeatChart.HeightOf(60), Near);
        Assert.Equal(1, HeatChart.HeightOf(double.PositiveInfinity));
        Assert.InRange(HeatChart.HeightOf(200), HeatChart.HeightOf(150), 1);

        // Without a corner at 120, where the two parts meet.
        var below = (HeatChart.HeightOf(120) - HeatChart.HeightOf(120 - Step)) / Step;
        var above = (HeatChart.HeightOf(120 + Step) - HeatChart.HeightOf(120)) / Step;
        Assert.Equal(below, above, 1e-6);
    }

    [Fact]
    public void AHeightGivesTheRateThatStandsThere()
    {
        for (var rate = HeatPoints.Minimum; rate <= HeatPoints.Maximum; rate++)
        {
            Assert.Equal(rate, HeatChart.RateAt(HeatChart.HeightOf(rate)));
        }

        Assert.Equal((24, 24, 120, 120), (HeatChart.RateAt(-3), HeatChart.RateAt(0.1), HeatChart.RateAt(1), HeatChart.RateAt(7)));
    }

    [Theory]
    [InlineData(80, 40, 30, 30, 30)]
    [InlineData(80, 40, 40, 40, 40)]
    [InlineData(80, 40, 500, 120, 40)]
    [InlineData(80, 40, -5, 24, 24)]
    public void TheHighPointGivesWayToTheNormalOne(int normal, int high, int rate, int newNormal, int newHigh) =>
        Assert.Equal(new HeatPoints(newNormal, newHigh), new HeatPoints(normal, high).WithNormal(rate));

    [Theory]
    [InlineData(80, 40, 90, 90, 90)]
    [InlineData(80, 40, 80, 80, 80)]
    [InlineData(80, 40, 500, 120, 120)]
    [InlineData(80, 40, -5, 80, 24)]
    public void TheNormalPointGivesWayToTheHighOne(int normal, int high, int rate, int newNormal, int newHigh) =>
        Assert.Equal(new HeatPoints(newNormal, newHigh), new HeatPoints(normal, high).WithHigh(rate));

    [Theory]
    [InlineData(81, 80, true)]
    [InlineData(80, 79, false)]
    [InlineData(79, 80, true)]
    [InlineData(80, 81, false)]
    [InlineData(100, 50, true)]
    [InlineData(100, 90, false)]
    [InlineData(119, 120, true)]
    [InlineData(25, 24, true)]
    [InlineData(60, 60, false)]
    public void AMoveMeetsAStepWhenItComesToOneOrPassesIt(int from, int to, bool meets) =>
        Assert.Equal(meets, HeatCurve.MeetsAStep(from, to));

    // Of two steps that are equally near, the lower.
    private static int NearestTo(HeatPoints points, double x)
    {
        var rate = HeatCurve.RateAt(points, x);
        return s_steps.OrderBy(step => Math.Round(Math.Abs(step - rate), 6)).ThenBy(step => step).First();
    }
}
