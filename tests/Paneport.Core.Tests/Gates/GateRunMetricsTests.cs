// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Diagnostics;
using Paneport.Core.Gates;
using Paneport.Core.Hosting;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Gates;

// S2.0.2: the peak, the limits, the Game Mode flag and the thermal state over time of a gate run,
// from synthetic samples and from the app's memory timeline.
public sealed class GateRunMetricsTests
{
    private const ulong Megabyte = 1024 * 1024;

    [Fact]
    public void WithoutASampleTheLinesSaySo()
    {
        var metrics = new GateRunMetrics();

        Assert.Equal(["Memory and thermal state: no sample"], metrics.Lines());
        Assert.Equal(0, metrics.SampleCount);
    }

    [Fact]
    public void TheLinesHoldThePeakTheLimitsAndEachChangeOfTheThermalState()
    {
        var metrics = new GateRunMetrics();

        // The times count from the first sample of the run, which comes after the app's launch.
        metrics.Add(Sample(100, 6_144, 900, ThermalState.Nominal));
        metrics.Add(Sample(101, 6_144, 2_048, ThermalState.Fair));
        metrics.Add(Sample(102, 8_192, 1_500, ThermalState.Fair, gameMode: true));
        metrics.Add(Sample(103, 8_192, 1_000, ThermalState.Serious, gameMode: true));
        metrics.Add(Sample(3_700, 6_000, 1_100, ThermalState.Nominal));

        Assert.Equal(5, metrics.SampleCount);
        Assert.Equal(TimeSpan.FromHours(1), metrics.Span);
        Assert.Equal(2_048 * Megabyte, metrics.PeakFootprintBytes);
        Assert.Equal(ThermalState.Serious, metrics.HighestThermalState);
        Assert.True(metrics.GameModeLevelReached);
        Assert.Equal(
            [
                "Memory limit: lowest 6,000 MB, highest 8,192 MB",
                "Game Mode level reached: yes",
                "Peak memory footprint: 2,048 MB",
                "Highest thermal state: serious",
                "Thermal state over time: nominal at 0:00:00, fair at 0:00:01, serious at 0:00:03, nominal at 1:00:00",
            ],
            metrics.Lines());
    }

    // A footprint is given in whole megabytes, rounded down, as the Diagnostics page gives it.
    [Fact]
    public void AFootprintIsRoundedDownAndTheGameModeLevelCanStayUnreached()
    {
        var metrics = new GateRunMetrics();

        metrics.Add(new MemorySample(TimeSpan.Zero, new MemoryBudget(6_144 * Megabyte, 0, (3 * Megabyte) - 1, false), ThermalState.Nominal));

        Assert.Contains("Peak memory footprint: 2 MB", metrics.Lines());
        Assert.Contains("Game Mode level reached: no", metrics.Lines());
        Assert.Contains("Thermal state over time: nominal at 0:00:00", metrics.Lines());
    }

    [Theory]
    [InlineData(1, ", nominal at 0:01:40")]
    [InlineData(2, ", 1 more, fair at 0:01:41")]
    [InlineData(5, ", 4 more, nominal at 0:01:44")]
    public void ChangesBeyondTheListedOnesAreCountedAndTheLastOneIsKept(int beyond, string ending)
    {
        var metrics = new GateRunMetrics();

        // Every sample changes the state: nominal at even seconds, fair at odd ones.
        for (var second = 0; second < GateRunMetrics.MaxThermalChanges + beyond; second++)
        {
            metrics.Add(Sample(second, 6_144, 100, second % 2 == 0 ? ThermalState.Nominal : ThermalState.Fair));
        }

        var timeline = metrics.Lines()[^1];
        Assert.StartsWith("Thermal state over time: nominal at 0:00:00, fair at 0:00:01, ", timeline, StringComparison.Ordinal);
        Assert.EndsWith("fair at 0:01:39" + ending, timeline, StringComparison.Ordinal);
    }

    [Fact]
    public void FollowingAddsTheLatestSampleAndEveryLaterOneUntilDisposed()
    {
        var services = new FakeServices();
        services.Memory.Sample();
        var metrics = new GateRunMetrics();

        var following = metrics.Follow(services.Memory);
        Assert.Equal(1, metrics.SampleCount);

        services.Time.Advance(TimeSpan.FromSeconds(2));
        services.Device.Thermal = ThermalState.Fair;
        services.Host.Budget = new MemoryBudget(6_144 * Megabyte, 100 * Megabyte, 3_000 * Megabyte, false);
        services.Memory.Sample();
        Assert.Equal(2, metrics.SampleCount);
        following.Dispose();
        following.Dispose();

        services.Host.Budget = new MemoryBudget(6_144 * Megabyte, 100 * Megabyte, 4_000 * Megabyte, false);
        services.Memory.Sample();

        Assert.Equal(2, metrics.SampleCount);
        Assert.Equal(3_000 * Megabyte, metrics.PeakFootprintBytes);
        Assert.Contains("Thermal state over time: nominal at 0:00:00, fair at 0:00:02", metrics.Lines());
    }

    [Fact]
    public void FollowingATimelineWithoutASampleStartsAtTheNextOne()
    {
        var services = new FakeServices();
        var metrics = new GateRunMetrics();

        using var following = metrics.Follow(services.Memory);
        Assert.Equal(0, metrics.SampleCount);
        services.Memory.Sample();

        Assert.Equal(1, metrics.SampleCount);
    }

    private static MemorySample Sample(int seconds, ulong limitMegabytes, ulong footprintMegabytes, ThermalState thermal, bool gameMode = false) =>
        new(
            TimeSpan.FromSeconds(seconds),
            new MemoryBudget(limitMegabytes * Megabyte, 0, footprintMegabytes * Megabyte, gameMode),
            thermal);
}
