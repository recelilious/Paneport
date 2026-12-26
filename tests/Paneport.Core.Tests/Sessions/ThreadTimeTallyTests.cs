// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// What each group of threads used between two readings (docs/design/session-flow.md section 8).
public sealed class ThreadTimeTallyTests
{
    [Fact]
    public void TheFirstReadingIsTheBaselineAndTheNextGivesEachGroupItsTime()
    {
        var tally = new ThreadTimeTally();
        var groups = Enum.GetValues<ThreadTimeGroup>();

        Assert.Null(tally.Add([.. groups.Select((group, index) => new ThreadTime(group, (ulong)index, 1000))]));
        var use = tally.Add([.. groups.Select((group, index) => new ThreadTime(group, (ulong)index, 1000 + (ulong)index + 1))]);

        // In the order of the enum, the rest first.
        // The times are too short to list a thread.
        Assert.Empty(use!.Value.Top);
        Assert.Equal(new ThreadTimeUse(Server: 2, Encode: 3, Finish: 4, GuestHighest: 5, Guest: 6, Busiest: 6, Main: 7, Host: 8, Other: 1, use.Value.Top), use);
    }

    [Fact]
    public void ANewThreadCountsWithAllItsTimeAndOneThatEndedCountsNothing()
    {
        var tally = new ThreadTimeTally();
        tally.Add([new(ThreadTimeGroup.Guest, 1, 500), new(ThreadTimeGroup.Main, 2, 100)]);

        var use = tally.Add([new(ThreadTimeGroup.Main, 2, 130), new(ThreadTimeGroup.Wineserver, 3, 70)])!.Value;

        Assert.Equal(new ThreadTimeUse(Server: 70, 0, 0, 0, Guest: 0, 0, Main: 30, 0, 0, use.Top), use);

        // The reading with the ended thread gone is the one that counts from here on.
        Assert.Equal(5ul, tally.Add([new(ThreadTimeGroup.Main, 2, 135)])!.Value.Main);
    }

    [Fact]
    public void ATimeThatFallsCountsNothing()
    {
        var tally = new ThreadTimeTally();
        tally.Add([new(ThreadTimeGroup.Guest, 1, 500), new(ThreadTimeGroup.Guest, 2, 500)]);

        var use = tally.Add([new(ThreadTimeGroup.Guest, 1, 200), new(ThreadTimeGroup.Guest, 2, 540)])!.Value;

        Assert.Equal(40ul, use.Guest);
        Assert.Equal(40ul, use.Busiest);
        Assert.Equal(10ul, tally.Add([new(ThreadTimeGroup.Guest, 1, 210), new(ThreadTimeGroup.Guest, 2, 540)])!.Value.Guest);
    }

    // The busiest is one thread of the two guest groups, in each interval its own, and no other group's.
    [Fact]
    public void TheBusiestGuestThreadIsFoundAnewInEachInterval()
    {
        var tally = new ThreadTimeTally();
        tally.Add([]);

        var first = tally.Add(
        [
            new(ThreadTimeGroup.GuestHighest, 1, 90),
            new(ThreadTimeGroup.Guest, 2, 40),
            new(ThreadTimeGroup.Guest, 3, 30),
            new(ThreadTimeGroup.DxmtEncode, 4, 900),
        ])!.Value;
        var second = tally.Add(
        [
            new(ThreadTimeGroup.GuestHighest, 1, 100),
            new(ThreadTimeGroup.Guest, 2, 100),
            new(ThreadTimeGroup.Guest, 3, 50),
            new(ThreadTimeGroup.DxmtEncode, 4, 1900),
        ])!.Value;

        Assert.Equal((90ul, 70ul, 90ul), (first.GuestHighest, first.Guest, first.Busiest));
        Assert.Equal((10ul, 80ul, 60ul), (second.GuestHighest, second.Guest, second.Busiest));
    }

    [Fact]
    public void TheFiveBusiestGuestThreadsAreListedMostFirstAndTheOlderFirstAmongEquals()
    {
        var tally = new ThreadTimeTally();
        tally.Add([]);

        var use = tally.Add(
        [
            Guest(16, 0.04),
            Guest(15, 1),
            Guest(14, 2),
            Guest(13, 3),
            Guest(12, 2),
            new(ThreadTimeGroup.GuestHighest, 11, 9_000_000, "wine_dsound_mixer"),
            Guest(10, 0.5),
            new(ThreadTimeGroup.Main, 1, 50_000_000),
            new(ThreadTimeGroup.DxmtEncode, 2, 50_000_000, "dxmt-encode-thr"),
        ])!.Value;

        Assert.Equal(
            [
                new BusyThread(1, "wine_dsound_mixer", 9_000_000),
                new BusyThread(2, string.Empty, 3_000_000),
                new BusyThread(3, string.Empty, 2_000_000),
                new BusyThread(4, string.Empty, 2_000_000),
                new BusyThread(5, string.Empty, 1_000_000),
            ],
            use.Top);
    }

    // A thread keeps the number that it got when it was first listed, also over a reset, and one under
    // 0.05 ms is not listed and gets none.
    [Fact]
    public void AThreadKeepsItsNumber()
    {
        var tally = new ThreadTimeTally();
        tally.Add([]);

        Assert.Equal([1], tally.Add([Guest(7, 1), Guest(8, 0.049)])!.Value.Top.Select(thread => thread.Number));
        var second = tally.Add([Guest(7, 2), Guest(8, 5)])!.Value;
        Assert.Equal([(2, 4_951_000ul), (1, 1_000_000ul)], second.Top.Select(thread => (thread.Number, thread.CpuNs)));

        tally.Reset();
        Assert.Null(tally.Add([Guest(8, 5)]));
        Assert.Equal([2, 3], tally.Add([Guest(8, 8), Guest(9, 1)])!.Value.Top.Select(thread => thread.Number));
    }

    [Fact]
    public void AGroupThatIsNotKnownCountsAsTheRest()
    {
        var tally = new ThreadTimeTally();
        tally.Add([]);

        Assert.Equal(25ul, tally.Add([new((ThreadTimeGroup)99, 1, 25)])!.Value.Other);
    }

    [Fact]
    public void AfterAResetTheNextReadingIsABaseline()
    {
        var tally = new ThreadTimeTally();
        tally.Add([new(ThreadTimeGroup.Guest, 1, 10)]);
        tally.Reset();

        Assert.Null(tally.Add([new(ThreadTimeGroup.Guest, 1, 900)]));
        Assert.Equal(1ul, tally.Add([new(ThreadTimeGroup.Guest, 1, 901)])!.Value.Guest);
    }

    private static ThreadTime Guest(ulong thread, double milliseconds) =>
        new(ThreadTimeGroup.Guest, thread, (ulong)Math.Round(milliseconds * 1e6));
}
