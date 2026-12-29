// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Xunit;

namespace Paneport.Core.Tests.Controls;

public sealed class StickFeelTests
{
    // It goes through its two points, from nothing to all, never falls and never jumps.
    [Theory]
    [InlineData(33, 33, 67, 67)]
    [InlineData(35, 20, 70, 52)]
    [InlineData(40, 12, 75, 42)]
    [InlineData(25, 45, 60, 82)]
    [InlineData(5, 0, 15, 100)]
    [InlineData(85, 0, 95, 0)]
    [InlineData(5, 100, 95, 100)]
    [InlineData(50, 50, 60, 50)]
    public void ACurveGoesThroughItsPointsAndNeverFalls(int x1, int y1, int x2, int y2)
    {
        var curve = new StickCurve(x1, y1, x2, y2);
        var feel = new StickFeel { Curve = curve, DeadZone = StickDeadZone.None };

        Assert.Equal(0, feel.AnswerTo(0));
        Assert.Equal(1, feel.AnswerTo(1), 9);
        Assert.Equal(curve.Y1 / 100.0, feel.AnswerTo(curve.X1 / 100.0), 9);
        Assert.Equal(curve.Y2 / 100.0, feel.AnswerTo(curve.X2 / 100.0), 9);
        for (var push = 0.0; push < 1; push += 0.001)
        {
            var step = feel.AnswerTo(push + 0.001) - feel.AnswerTo(push);
            Assert.InRange(step, -1e-12, 0.05);
        }
    }

    [Fact]
    public void TheStraightCurveGivesWhatIsPushed()
    {
        var feel = new StickFeel { DeadZone = StickDeadZone.None };

        Assert.All(Enumerable.Range(0, 101), push => Assert.Equal(push / 100.0, feel.AnswerTo(push / 100.0), 9));
    }

    [Theory]
    [InlineData(0.10, 0)]
    [InlineData(0.1001, 0.2)]
    [InlineData(0.50, 0.6)]
    [InlineData(0.8999, 1)]
    [InlineData(0.90, 1)]
    [InlineData(1.00, 1)]
    public void TheDeadZoneLeavesOutBothEndsAndGivesItsFirstValueAtOnce(double push, double answer) =>
        Assert.Equal(answer, new StickFeel { DeadZone = new(10, 90, 20) }.AnswerTo(push), 3);

    // A stick that nobody touches gives nothing, whatever the numbers are.
    [Fact]
    public void AStickInItsMiddleGivesNothing() =>
        Assert.Equal(0, new StickFeel { DeadZone = new(0, 100, 40) }.AnswerTo(0));

    // What the page draws is what it takes back.
    [Fact]
    public void APointSetWhereItStandsOnTheChartStaysAsItIs()
    {
        foreach (var curve in new[] { StickCurve.Line, StickCurve.Soft, StickCurve.Fine, StickCurve.Fast })
        {
            foreach (var zone in new[]
                { StickDeadZone.None, StickDeadZone.Small, StickDeadZone.Normal, StickDeadZone.Large })
            {
                var feel = new StickFeel { Curve = curve, DeadZone = zone };
                for (var point = 0; point < 2; point++)
                {
                    var (across, up) = feel.PointAt(point);

                    Assert.Equal(curve, feel.WithPointAt(point, across, up));
                    Assert.Equal(up, feel.AnswerTo(across), 9);
                }
            }
        }
    }

    [Theory]
    [InlineData(0, -1, -1, 5, 0, 67, 67)]
    [InlineData(0, 2, 2, 57, 67, 67, 67)]
    [InlineData(1, -1, -1, 33, 33, 43, 33)]
    [InlineData(1, 2, 2, 33, 33, 95, 100)]
    public void APointStopsAtTheLimitsAndAtTheOtherOne(
        int point, double across, double up, int x1, int y1, int x2, int y2)
    {
        var feel = new StickFeel { DeadZone = StickDeadZone.None };

        Assert.Equal(new StickCurve(x1, y1, x2, y2), feel.WithPointAt(point, across, up));
    }
}
