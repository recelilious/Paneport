// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.DeviceTest;
using Xunit;

namespace Paneport.Core.Tests.OverlayGate;

// docs/design/game-view-and-overlay.md section 8: the rate of moved events while a finger moves,
// from the events' own timestamps.
public sealed class MoveRateMeterTests
{
    [Fact]
    public void ADragAtSixtyHertzReadsSixty()
    {
        var meter = new MoveRateMeter();
        for (var i = 0; i < 61; i++)
        {
            meter.Add(1, 100 + (i / 60.0));
        }

        Assert.Equal(60, meter.Rate!.Value, 6);
        Assert.Equal(61, meter.Events);
    }

    [Fact]
    public void NoRateBeforeTwoEvents()
    {
        var meter = new MoveRateMeter();
        Assert.Null(meter.Rate);

        meter.Add(1, 5);
        Assert.Null(meter.Rate);
    }

    [Fact]
    public void ThePauseBetweenTwoDragsIsNoTime()
    {
        var meter = new MoveRateMeter();
        for (var i = 0; i < 11; i++)
        {
            meter.Add(1, i / 120.0);
        }

        meter.End(1);
        for (var i = 0; i < 11; i++)
        {
            meter.Add(2, 50 + (i / 120.0));
        }

        Assert.Equal(120, meter.Rate!.Value, 6);
    }

    [Fact]
    public void ALongGapStartsANewRunOfTheSameKey()
    {
        var meter = new MoveRateMeter(0.25);
        meter.Add(1, 0);
        meter.Add(1, 0.1);
        meter.Add(1, 10);
        meter.Add(1, 10.1);

        Assert.Equal(10, meter.Rate!.Value, 6);
    }

    [Fact]
    public void TwoFingersAreMeasuredEachOnItsOwn()
    {
        var meter = new MoveRateMeter();
        for (var i = 0; i < 31; i++)
        {
            meter.Add(1, i / 60.0);
            meter.Add(2, (i / 60.0) + 0.004);
        }

        Assert.Equal(60, meter.Rate!.Value, 6);
    }

    [Fact]
    public void AResetForgetsEverything()
    {
        var meter = new MoveRateMeter();
        meter.Add(1, 0);
        meter.Add(1, 0.5);
        meter.Reset();

        Assert.Null(meter.Rate);
        Assert.Equal(0, meter.Events);
    }
}
