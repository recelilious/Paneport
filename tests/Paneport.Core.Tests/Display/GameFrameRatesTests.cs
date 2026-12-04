// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Display;
using Xunit;

namespace Paneport.Core.Tests.Display;

// S6.5.7: the median and the 1% low of synthetic series of frame times, against values worked out
// by hand.
public sealed class GameFrameRatesTests
{
    [Fact]
    public void ASeriesWithoutFrameTimesHasNoRates()
    {
        var rates = GameFrameRates.Compute([]);

        Assert.Equal(GameFrameRates.None, rates);
        Assert.Null(rates.LowOnePercentFramesPerSecond);
    }

    [Fact]
    public void AHundredFrameTimesTakeThe99thOfThemForTheOnePercentLow()
    {
        // In rising order: 98 times 20 ms, then 30 ms, then 50 ms. The median is 20 ms, the 99th
        // value 30 ms and the slowest 1% the one value of 50 ms.
        var times = Enumerable.Repeat(0.020, 98).Prepend(0.050).Append(0.030).ToArray();

        var rates = GameFrameRates.Compute(times);

        Assert.Equal(100, rates.Frames);
        Assert.Equal(50, rates.MedianFramesPerSecond, 9);
        Assert.Equal(1 / 0.030, rates.LowOnePercentFramesPerSecond!.Value, 9);
        Assert.Equal(20, rates.SlowestOnePercentFramesPerSecond!.Value, 9);
        Assert.Equal((98 * 0.020) + 0.080, rates.Seconds, 9);
    }

    [Fact]
    public void AnEvenCountTakesTheMeanOfTheTwoMiddleTimesForTheMedian()
    {
        // The middle times are 20 ms and 30 ms; position ceil(0.99 * 4) = 4 is 40 ms.
        var rates = GameFrameRates.Compute([0.040, 0.010, 0.030, 0.020]);

        Assert.Equal(40, rates.MedianFramesPerSecond, 9);
        Assert.Equal(25, rates.LowOnePercentFramesPerSecond!.Value, 9);
        Assert.Equal(25, rates.SlowestOnePercentFramesPerSecond!.Value, 9);
    }

    [Fact]
    public void TwoHundredFrameTimesTakeThe198thAndTheSlowestTwo()
    {
        // 196 times 10 ms and 4 times 40 ms: position 198 is 40 ms.
        var times = Enumerable.Repeat(0.010, 196).Concat(Enumerable.Repeat(0.040, 4)).ToArray();

        var rates = GameFrameRates.Compute(times);

        Assert.Equal(100, rates.MedianFramesPerSecond, 9);
        Assert.Equal(25, rates.LowOnePercentFramesPerSecond!.Value, 9);
        Assert.Equal(25, rates.SlowestOnePercentFramesPerSecond!.Value, 9);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(99)]
    [InlineData(100)]
    [InlineData(101)]
    [InlineData(1234)]
    public void TheToolsRatesAreTheAppsRates(int count)
    {
        // A fixed sequence without an order, between 4 and 53 ms.
        var times = Enumerable.Range(0, count).Select(index => (4 + ((index * 37) % 50)) / 1000.0).ToArray();

        var app = GameFrameRates.Compute(times);
        var tool = FrameRates.Of(times);

        Assert.Equal(app.Frames, tool.Frames);
        Assert.Equal(app.MedianFramesPerSecond, tool.Median, 9);
        Assert.Equal(app.LowOnePercentFramesPerSecond!.Value, tool.LowOnePercent!.Value, 9);
        Assert.Equal(app.SlowestOnePercentFramesPerSecond!.Value, tool.SlowestOnePercent!.Value, 9);
    }

    [Fact]
    public void ASingleFrameTimeIsEveryRate()
    {
        var rates = GameFrameRates.Compute([0.0125]);

        Assert.Equal(80, rates.MedianFramesPerSecond, 9);
        Assert.Equal(80, rates.LowOnePercentFramesPerSecond!.Value, 9);
        Assert.Equal(80, rates.SlowestOnePercentFramesPerSecond!.Value, 9);
    }
}
