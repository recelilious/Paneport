// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Memory;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Memory;

// S6.3.4: the launch check with fake budgets and estimates, titles with no estimate among them,
// and its short wait for Game Mode.
public sealed class LaunchMemoryCheckTests
{
    private const ulong Megabyte = 1024 * 1024;

    // 6,144 MB of limit and 400 MB of footprint: with the default pool of 512 MB, 512 MB for the
    // session's start and the margin of 384 MB, 4,336 MB are left for the game.
    private const int LargestEstimate = 4_336;

    [Fact]
    public void ATitleThatFitsStartsWithItsNumbers()
    {
        var result = LaunchMemoryCheck.Evaluate(Status(6_144, 400), 2_000, null);

        Assert.Equal(LaunchMemoryVerdict.Fits, result.Verdict);
        Assert.True(result.Starts);
        Assert.Equal(
            new LaunchMemoryNeeds(400 * Megabyte, 512 * Megabyte, 512 * Megabyte, 2_000 * Megabyte, 384 * Megabyte),
            result.Needs);
        Assert.Equal(3_808 * Megabyte, result.Needs!.Value.TotalBytes);
        Assert.Equal(6_144 * Megabyte, result.LimitBytes);
    }

    [Fact]
    public void ATitleThatExceedsTheLimitIsRefusedWithTheNumbers()
    {
        var result = LaunchMemoryCheck.Evaluate(Status(6_144, 400), 5_000, null);

        Assert.Equal(LaunchMemoryVerdict.DoesNotFit, result.Verdict);
        Assert.False(result.Starts);
        Assert.Equal(
            "This game does not fit in memory. It needs about 6,808 MB: 400 MB that Paneport uses now, 512 MB for "
                + "the JIT pool, 512 MB to start the Windows session, 5,000 MB for the title's programs and a margin of 384 MB. "
                + "The memory limit is 6,144 MB.",
            result.Describe());
    }

    // What the player reads: the two sums in GB, and what they can do about it.
    [Theory]
    [InlineData(6_144, 5_000, false, "it needs about 6.7 GB, and iOS lets Paneport use 6.0 GB", "turn Game Mode on")]
    [InlineData(6_144, 7_000, false, "it needs about 8.7 GB, and iOS lets Paneport use 6.0 GB", "Closing other apps does not change this")]
    [InlineData(8_192, 7_000, true, "it needs about 8.7 GB, and iOS lets Paneport use 8.0 GB", "Closing other apps does not change this")]
    [InlineData(3_300, 5_000, false, "it needs about 6.6 GB, and iOS lets Paneport use 3.2 GB", "Install Paneport again")]
    public void ARefusalTellsThePlayerWhatTheyCanDo(int limitMiB, int estimate, bool gameMode, string numbers, string advice)
    {
        var status = Status((ulong)limitMiB, 400);
        status = status with
        {
            Budget = new MemoryBudget(status.Budget.LimitBytes, status.Budget.AvailableBytes, status.Budget.FootprintBytes, gameMode),
        };

        var message = LaunchMemoryCheck.Evaluate(status, estimate, null).DescribeRefusal();

        Assert.StartsWith("This game does not fit in memory", message, StringComparison.Ordinal);
        Assert.Contains(numbers, message, StringComparison.Ordinal);
        Assert.Contains(advice, message, StringComparison.Ordinal);
    }

    [Fact]
    public void ATitleThatStartsHasNoRefusal() =>
        Assert.Empty(LaunchMemoryCheck.Evaluate(Status(6_144, 400), 2_000, null).DescribeRefusal());

    [Fact]
    public void TheLimitItselfStillFits()
    {
        Assert.True(LaunchMemoryCheck.Evaluate(Status(6_144, 400), LargestEstimate, null).Starts);
        Assert.False(LaunchMemoryCheck.Evaluate(Status(6_144, 400), LargestEstimate + 1, null).Starts);
    }

    [Fact]
    public void ATitleWithNoEstimateStarts()
    {
        var result = LaunchMemoryCheck.Evaluate(Status(1_000, 900), null, null);

        Assert.Equal(LaunchMemoryVerdict.NoEstimate, result.Verdict);
        Assert.True(result.Starts);
        Assert.Null(result.Needs);
        Assert.Contains("no memory estimate", result.Describe(), StringComparison.Ordinal);
    }

    // The simulator reports no available memory, so the limit would be the footprint alone.
    [Fact]
    public void AnUnknownLimitRefusesNothing()
    {
        var status = Status(0, 0) with { Budget = new MemoryBudget(400 * Megabyte, 0, 400 * Megabyte, false) };

        var result = LaunchMemoryCheck.Evaluate(status, 5_000, null);

        Assert.Equal(LaunchMemoryVerdict.LimitUnknown, result.Verdict);
        Assert.True(result.Starts);
        Assert.Contains("unknown", result.Describe(), StringComparison.Ordinal);
    }

    // A pool that is mapped is part of the footprint already.
    [Fact]
    public void AMappedPoolIsNotCountedTwice()
    {
        var result = LaunchMemoryCheck.Evaluate(Status(6_144, 912) with { JitPoolBytes = 512 * Megabyte }, 2_000, 896);

        Assert.Equal(0UL, result.Needs!.Value.JitPoolBytes);
        Assert.DoesNotContain("JIT pool", result.Describe(), StringComparison.Ordinal);
    }

    // C-0006 section 4: the title's size or 512 MB, within 256 and 896 MB, and never more than
    // one eighth of the limit.
    [Theory]
    [InlineData(null, 6_144, 512)]
    [InlineData(640, 6_144, 640)]
    [InlineData(896, 6_144, 768)]
    [InlineData(100, 6_144, 256)]
    [InlineData(2_000, 16_384, 896)]
    [InlineData(null, 1_024, 256)]
    public void ThePoolOfTheRequestIsCounted(int? title, int limit, int pool)
    {
        var result = LaunchMemoryCheck.Evaluate(Status((ulong)limit, 400), 100, title);

        Assert.Equal((ulong)pool * Megabyte, result.Needs!.Value.JitPoolBytes);
    }

    [Fact]
    public async Task ATitleThatFitsInGameModeWaitsForIt()
    {
        var host = new FakeRuntimeHost { Budget = Budget(6_144, 400, false) };
        host.BeforeStatusRead = read =>
        {
            if (read == 4)
            {
                host.Budget = Budget(8_192, 400, true);
            }
        };

        var result = await Check(host, 5_200);

        Assert.Equal(LaunchMemoryVerdict.Fits, result.Verdict);
        Assert.True(result.GameModeLevelReached);
        Assert.Equal(4, host.StatusReads);
    }

    [Fact]
    public async Task TheWaitForGameModeEndsAfterTenSeconds()
    {
        var host = new FakeRuntimeHost { Budget = Budget(6_144, 400, false) };

        var result = await Check(host, 5_200);

        Assert.Equal(LaunchMemoryVerdict.DoesNotFit, result.Verdict);

        // The first read, and one every 500 ms of the 10 s.
        Assert.Equal(21, host.StatusReads);
    }

    // No wait when Game Mode cannot help: the title fits already, it would not fit at the Game
    // Mode level either, the level is reached, or the limit is the one without the entitlement.
    [Theory]
    [InlineData(6_144, false, 2_000, true)]
    [InlineData(6_144, false, 7_000, false)]
    [InlineData(8_000, true, 7_000, false)]
    [InlineData(3_400, false, 3_000, false)]
    public async Task TheCheckAnswersAtOnceWhenGameModeCannotHelp(int limit, bool gameMode, int estimate, bool starts)
    {
        var host = new FakeRuntimeHost { Budget = Budget((ulong)limit, 400, gameMode) };

        var result = await Check(host, estimate);

        Assert.Equal(starts, result.Starts);
        Assert.Equal(1, host.StatusReads);
    }

    [Fact]
    public async Task ACancelledWaitEnds()
    {
        using var cancellation = new CancellationTokenSource();
        var host = new FakeRuntimeHost { Budget = Budget(6_144, 400, false) };
        host.BeforeStatusRead = _ => cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => LaunchMemoryCheck.CheckAsync(host, 5_200, null, new SteppingClock(), cancellation.Token));
        Assert.Equal(1, host.StatusReads);
    }

    private static Task<LaunchMemoryResult> Check(FakeRuntimeHost host, int estimate) =>
        LaunchMemoryCheck.CheckAsync(host, estimate, null, new SteppingClock(), TestContext.Current.CancellationToken);

    private static MemoryBudget Budget(ulong limit, ulong footprint, bool gameMode) =>
        new(limit * Megabyte, (limit - Math.Min(limit, footprint)) * Megabyte, footprint * Megabyte, gameMode);

    private static MemoryStatus Status(ulong limit, ulong footprint) =>
        new(Budget(limit, footprint, false), footprint * Megabyte, limit * Megabyte, 0, 0, MemoryPressure.Normal, ThermalState.Nominal);

    // A clock whose timers fire at once, after moving the clock forward by their due time, so
    // that a wait takes no real time.
    private sealed class SteppingClock : TimeProvider
    {
        private long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _ticks);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Interlocked.Add(ref _ticks, dueTime.Ticks);
            ThreadPool.QueueUserWorkItem(_ => callback(state));
            return new FiredTimer();
        }

        private sealed class FiredTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => false;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
