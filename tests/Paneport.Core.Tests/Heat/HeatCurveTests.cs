// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Heat;
using Xunit;

namespace Paneport.Core.Tests.Heat;

public sealed class HeatCurveTests
{
    // The caps of the confirmed design on a screen of 120 Hz, where 120 is no cap.
    [Theory]
    [InlineData(HeatPreset.Saving, 60, 40, 30, 24)]
    [InlineData(HeatPreset.Balanced, 80, 60, 40, 30)]
    [InlineData(HeatPreset.Performance, 0, 80, 60, 40)]
    public void EachPresetHasItsFourCaps(HeatPreset preset, int nominal, int fair, int serious, int critical) =>
        Assert.Equal(
            new HeatCaps(nominal, fair, serious, critical),
            HeatCurve.CapsFor(preset, HeatPoints.Default, 120));

    [Fact]
    public void CustomStartsAsBalanced() =>
        Assert.Equal(
            HeatCurve.CapsFor(HeatPreset.Balanced, default, 120),
            HeatCurve.CapsFor(HeatPreset.Custom, HeatPoints.Default, 120));

    // 100 is exactly between 80 and 120, and takes the lower.
    [Fact]
    public void AnExactTieTakesTheLowerStep() =>
        Assert.Equal(80, HeatCurve.CapsFor(HeatPreset.Custom, new HeatPoints(100, 40), 120).Nominal);

    [Theory]
    [InlineData(101, 0)]
    [InlineData(110, 0)]
    [InlineData(99, 80)]
    public void APointBetweenTwoStepsTakesTheNearer(int normal, int cap) =>
        Assert.Equal(cap, HeatCurve.CapsFor(HeatPreset.Custom, new HeatPoints(normal, 40), 120).Nominal);

    [Fact]
    public void TheBoundsOfThePointsGiveTheirCaps()
    {
        Assert.Equal(new HeatCaps(24, 24, 24, 24), HeatCurve.CapsFor(HeatPreset.Custom, new HeatPoints(24, 24), 120));
        Assert.Equal(new HeatCaps(0, 0, 0, 0), HeatCurve.CapsFor(HeatPreset.Custom, new HeatPoints(120, 120), 120));

        // The curve goes below 24 here, and the cap does not: 120 and 24 give 17.1 at critical.
        Assert.Equal(new HeatCaps(0, 40, 24, 24), HeatCurve.CapsFor(HeatPreset.Custom, new HeatPoints(120, 24), 120));
    }

    [Theory]
    [InlineData(23, 23)]
    [InlineData(121, 40)]
    [InlineData(80, 23)]
    [InlineData(40, 41)]
    [InlineData(0, 0)]
    public void InvalidPointsAreRefused(int normal, int high)
    {
        Assert.False(new HeatPoints(normal, high).IsValid);
        _ = Assert.Throws<ArgumentOutOfRangeException>(
            () => HeatCurve.CapsFor(HeatPreset.Custom, new HeatPoints(normal, high), 120));
    }

    // A step at or above the screen's rate is no cap; without a rate only 120 is.
    [Theory]
    [InlineData(60, 0, 0, 30, 0)]
    [InlineData(80, 0, 60, 40, 0)]
    [InlineData(0, 80, 60, 40, 0)]
    public void TheScreensRateDecidesWhatIsNoCap(double refreshRate, int balancedNominal, int balancedFair, int balancedSerious, int performanceNominal)
    {
        var balanced = HeatCurve.CapsFor(HeatPreset.Balanced, default, refreshRate);

        Assert.Equal((balancedNominal, balancedFair, balancedSerious), (balanced.Nominal, balanced.Fair, balanced.Serious));
        Assert.Equal(performanceNominal, HeatCurve.CapsFor(HeatPreset.Performance, default, refreshRate).Nominal);
    }

    // A screen of 60 Hz paces 30 alone of the steps below it: 40 and 24 are 30 there.
    [Theory]
    [InlineData(120, 120, 0)]
    [InlineData(80, 80, 0)]
    [InlineData(60, 60, 0)]
    [InlineData(40, 40, 30)]
    [InlineData(30, 30, 30)]
    [InlineData(24, 24, 30)]
    public void AScreenOf60HertzHasThirtyAlone(int normal, int high, int cap) =>
        Assert.Equal(cap, HeatCurve.CapsFor(HeatPreset.Custom, new HeatPoints(normal, high), 60).Nominal);

    // On another screen the steps are used as they are.
    [Fact]
    public void AnotherScreenKeepsTheSteps() =>
        Assert.Equal(new HeatCaps(80, 60, 40, 30), HeatCurve.CapsFor(HeatPreset.Balanced, default, 90));

    [Theory]
    [InlineData(HeatPreset.Saving, "saving")]
    [InlineData(HeatPreset.Balanced, "balanced")]
    [InlineData(HeatPreset.Performance, "performance")]
    [InlineData(HeatPreset.Custom, "custom")]
    public void EachPresetHasAName(HeatPreset preset, string name)
    {
        Assert.Equal(name, HeatPresetNames.NameOf(preset));
        Assert.Equal(preset, HeatPresetNames.Find(name));
        Assert.Null(HeatPresetNames.Find(name.ToUpperInvariant()));
    }
}
