// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Display;
using Xunit;

namespace Paneport.Core.Tests.Display;

// The formulas of docs/design/game-view-and-overlay.md section 4, on frame times worked out by hand.
public sealed class FrameStatisticsTests
{
    private const int Precision = 6;

    [Fact]
    public void NoFrameTimesGiveNoLowAndAZeroMedian()
    {
        var summary = new FrameStatistics().Summarize();

        Assert.Equal(0, summary.Frames);
        Assert.Equal(0, summary.MedianFramesPerSecond);
        Assert.Null(summary.OnePercentLowFramesPerSecond);
        Assert.Equal(0, summary.MeasuredSeconds);
    }

    [Fact]
    public void AnOddCountTakesTheMiddleTimeAsTheMedian()
    {
        // The middle of 0.01, 0.02 and 0.04 is 0.02, which is 50 per second; the slowest 1% is
        // the one time of 0.04, which is 25 per second.
        var summary = FrameStatisticsSummary.Compute([0.04, 0.01, 0.02], 0);

        Assert.Equal(3, summary.Frames);
        Assert.Equal(50, summary.MedianFramesPerSecond, Precision);
        Assert.Equal(25, summary.OnePercentLowFramesPerSecond!.Value, Precision);
    }

    [Fact]
    public void AnEvenCountTakesTheMeanOfTheTwoMiddleTimes()
    {
        // The mean of 0.02 and 0.04 is 0.03, which is 33.33 per second.
        var summary = FrameStatisticsSummary.Compute([0.04, 0.01, 0.02, 0.05], 0);

        Assert.Equal(1 / 0.03, summary.MedianFramesPerSecond, Precision);
        Assert.Equal(20, summary.OnePercentLowFramesPerSecond!.Value, Precision);
    }

    [Theory]
    [InlineData(99, 25.0)]
    [InlineData(100, 25.0)]
    [InlineData(101, 1 / 0.03)]
    public void TheOnePercentLowRoundsItsCountUpAndKeepsOne(int count, double expected)
    {
        // Every time is 0.01 except the slowest, 0.02 and 0.04: up to 100 times, one frame makes
        // the 1% and it is 0.04; with 101 times, two do and their mean is 0.03.
        var times = Enumerable.Repeat(0.01, count - 2).Append(0.02).Append(0.04).ToList();

        var summary = FrameStatisticsSummary.Compute(times, 0);

        Assert.Equal(expected, summary.OnePercentLowFramesPerSecond!.Value, Precision);
        Assert.Equal(100, summary.MedianFramesPerSecond, Precision);
    }

    [Fact]
    public void FrameTimesAreTheDifferencesBetweenPresentedTimes()
    {
        var statistics = new FrameStatistics();
        foreach (var time in new[] { 10.0, 10.25, 10.75, 11.0 })
        {
            statistics.Add(time);
        }

        // 0.25, 0.5 and 0.25: the median is 0.25, which is 4 per second; the slowest is 0.5.
        var summary = statistics.Summarize();

        Assert.Equal(3, summary.Frames);
        Assert.Equal(4, summary.MedianFramesPerSecond, Precision);
        Assert.Equal(2, summary.OnePercentLowFramesPerSecond!.Value, Precision);
    }

    [Fact]
    public void ASkippedFrameCountsAndDoesNotBreakTheSequence()
    {
        var statistics = new FrameStatistics();
        statistics.Add(1);
        statistics.Add(0);
        statistics.Add(-1);
        statistics.Add(1.5);

        var summary = statistics.Summarize();

        Assert.Equal(1, summary.Frames);
        Assert.Equal(2, summary.Skipped);
        Assert.Equal(2, summary.MedianFramesPerSecond, Precision);
    }

    [Fact]
    public void ATimeThatIsNotLaterThanThePreviousOneIsIgnored()
    {
        var statistics = new FrameStatistics();
        statistics.Add(1);
        statistics.Add(2);
        statistics.Add(2);
        statistics.Add(1.5);
        statistics.Add(3);

        var summary = statistics.Summarize();

        Assert.Equal(2, summary.Frames);
        Assert.Equal(0, summary.Skipped);
        Assert.Equal(1, summary.MedianFramesPerSecond, Precision);
    }

    [Fact]
    public void APauseEndsTheSequence()
    {
        var statistics = new FrameStatistics();
        statistics.Add(1);
        statistics.Add(2);
        statistics.Pause();
        statistics.Add(100);
        statistics.Add(101);

        var summary = statistics.Summarize();

        // The hundred seconds in the background are no frame time and were not measured.
        Assert.Equal(2, summary.Frames);
        Assert.Equal(2, summary.MeasuredSeconds, Precision);
        Assert.Equal(1, summary.OnePercentLowFramesPerSecond!.Value, Precision);
    }

    [Fact]
    public void ResetForgetsEverything()
    {
        var statistics = new FrameStatistics();
        statistics.Add(1);
        statistics.Add(2);
        statistics.Add(0);
        statistics.Reset();
        statistics.Add(5);
        statistics.Add(5.5);

        var summary = statistics.Summarize();

        Assert.Equal(1, summary.Frames);
        Assert.Equal(0, summary.Skipped);
        Assert.Equal(2, summary.MedianFramesPerSecond, Precision);
    }

    [Fact]
    public void OnlyTheNewestFrameTimesAreKept()
    {
        const int Capacity = 1 << 18;
        var statistics = new FrameStatistics();

        // Ten slow frames of a second, then more fast ones than the ring holds. Times are
        // multiples of 0.25 and 0.0078125, so each difference is exact.
        double time = 1;
        statistics.Add(time);
        for (var i = 0; i < 10; i++)
        {
            time += 1;
            statistics.Add(time);
        }

        for (var i = 0; i < Capacity; i++)
        {
            time += 0.0078125;
            statistics.Add(time);
        }

        var summary = statistics.Summarize();

        Assert.Equal(Capacity, summary.Frames);
        Assert.Equal(128, summary.MedianFramesPerSecond, Precision);
        Assert.Equal(128, summary.OnePercentLowFramesPerSecond!.Value, Precision);
    }
}
