// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.DeviceTest;
using Xunit;

namespace Paneport.Core.Tests;

// The line and the ping of the simulator walk's heartbeat (tests/device/WalkHeartbeat.cs), and the
// breadcrumbs of the walk (tests/device/WalkTrace.cs).
public sealed class WalkHeartbeatTests
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 18, 1, 58, 51, 120, TimeSpan.Zero);

    private static readonly WalkHeartbeatReading s_reading = new(12, 3, 1, 45L * 1024 * 1024 + 5, 312L * 1024 * 1024);

    [Fact]
    public void TheLineHasTheTimeToTheMillisecondTheAgeTheCollectionsAndTheMemory()
    {
        var line = WalkHeartbeat.Format(s_start.ToOffset(TimeSpan.FromHours(11)), TimeSpan.FromMilliseconds(1250), s_reading, 0);

        Assert.Equal("2026-12-18T01:58:51.120Z ui-age=1.2s gc=12/3/1 managed=45MB ws=312MB", line);
    }

    [Fact]
    public void AWorkingSetThatIosDoesNotReportIsPrintedAsZero()
    {
        var line = WalkHeartbeat.Format(s_start, TimeSpan.Zero, s_reading with { WorkingSetBytes = 0 }, 0);

        Assert.EndsWith("ws=0MB", line, StringComparison.Ordinal);
    }

    [Fact]
    public void FailedWritesAreCountedInTheLine()
    {
        var line = WalkHeartbeat.Format(s_start, TimeSpan.Zero, s_reading, 3);

        Assert.EndsWith(" write-failures=3", line, StringComparison.Ordinal);
    }

    private static readonly TimeSpan s_second = TimeSpan.FromSeconds(1);

    [Fact]
    public void ABeatOnTimeWaitsForTheNextOneOnTheClock()
    {
        var (next, wait, skipped) = WalkHeartbeat.NextBeat(4, s_second, TimeSpan.FromSeconds(4));

        Assert.Equal(5, next);
        Assert.Equal(s_second, wait);
        Assert.False(skipped);
    }

    [Fact]
    public void ABeatALittleLateWaitsOnlyForTheRestOfTheInterval()
    {
        var (next, wait, skipped) = WalkHeartbeat.NextBeat(4, s_second, TimeSpan.FromMilliseconds(4300));

        Assert.Equal(5, next);
        Assert.Equal(TimeSpan.FromMilliseconds(700), wait);
        Assert.False(skipped);
    }

    [Fact]
    public void ABeatThatIsExactlyOneIntervalLateIsNotYetASkip()
    {
        var (next, wait, skipped) = WalkHeartbeat.NextBeat(4, s_second, TimeSpan.FromSeconds(6));

        Assert.Equal(5, next);
        Assert.Equal(TimeSpan.Zero, wait);
        Assert.False(skipped);
    }

    [Fact]
    public void AStallOfSeveralIntervalsSkipsToTheBeatLastDueAndNeverBursts()
    {
        var (next, wait, skipped) = WalkHeartbeat.NextBeat(4, s_second, TimeSpan.FromMilliseconds(12400));

        Assert.Equal(12, next);
        Assert.Equal(TimeSpan.Zero, wait);
        Assert.True(skipped);

        // The beat after it is due on the clock again, not at once.
        var (after, afterWait, afterSkipped) = WalkHeartbeat.NextBeat(next, s_second, TimeSpan.FromMilliseconds(12401));
        Assert.Equal(13, after);
        Assert.Equal(TimeSpan.FromMilliseconds(599), afterWait);
        Assert.False(afterSkipped);
    }

    [Fact]
    public void AClockThatStandsStillOrRunsBackNeverSkips()
    {
        var (next, wait, skipped) = WalkHeartbeat.NextBeat(4, s_second, TimeSpan.FromSeconds(4));
        var (again, againWait, againSkipped) = WalkHeartbeat.NextBeat(next, s_second, TimeSpan.FromSeconds(4));
        var (back, backWait, backSkipped) = WalkHeartbeat.NextBeat(again, s_second, TimeSpan.FromSeconds(1));

        Assert.False(skipped);
        Assert.Equal(6, again);
        Assert.Equal(TimeSpan.FromSeconds(2), againWait);
        Assert.False(againSkipped);
        Assert.Equal(7, back);
        Assert.Equal(TimeSpan.FromSeconds(6), backWait);
        Assert.False(backSkipped);
    }

    [Fact]
    public void ANegativeElapsedTimeWaitsAndDoesNotThrow()
    {
        var (next, wait, skipped) = WalkHeartbeat.NextBeat(0, s_second, TimeSpan.FromSeconds(-5));

        Assert.Equal(1, next);
        Assert.Equal(TimeSpan.FromSeconds(6), wait);
        Assert.False(skipped);
    }

    [Fact]
    public void AnIntervalOfZeroOrLessNeverWaitsAndNeverSkips()
    {
        var (next, wait, skipped) = WalkHeartbeat.NextBeat(3, TimeSpan.Zero, TimeSpan.FromHours(1));
        var (nextBack, waitBack, skippedBack) = WalkHeartbeat.NextBeat(3, TimeSpan.FromSeconds(-1), TimeSpan.FromHours(1));

        Assert.Equal((3L, TimeSpan.Zero, false), (next, wait, skipped));
        Assert.Equal((3L, TimeSpan.Zero, false), (nextBack, waitBack, skippedBack));
    }

    [Fact]
    public void LargeValuesDoNotOverflowOrThrow()
    {
        // A run of a year at one second a beat.
        var year = TimeSpan.FromDays(365);
        var (next, wait, skipped) = WalkHeartbeat.NextBeat(31_535_999, s_second, year);
        Assert.Equal(31_536_000, next);
        Assert.Equal(TimeSpan.Zero, wait);
        Assert.False(skipped);

        // The ends of the ranges: no exception, a wait that is never negative, a counter that never falls.
        foreach (var beat in new[] { 0L, long.MaxValue - 1, long.MaxValue })
        {
            foreach (var elapsed in new[] { TimeSpan.MinValue, TimeSpan.Zero, year, TimeSpan.MaxValue })
            {
                foreach (var interval in new[] { TimeSpan.FromTicks(1), s_second, TimeSpan.MaxValue })
                {
                    var (n, w, _) = WalkHeartbeat.NextBeat(beat, interval, elapsed);
                    Assert.True(w >= TimeSpan.Zero);
                    Assert.True(n >= beat);
                }
            }
        }
    }

    [Fact]
    public void AgeCountsFromTheStartUntilTheUiThreadRunsAPing()
    {
        var test = new Rig();

        test.Tick();
        test.Now += TimeSpan.FromSeconds(1);
        test.Tick();

        Assert.Contains("ui-age=0.0s", test.Lines[0], StringComparison.Ordinal);
        Assert.Contains("ui-age=1.0s", test.Lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void ABlockedUiThreadGetsOnePingNotOnePerBeat()
    {
        var test = new Rig();

        for (var beat = 0; beat < 5; beat++)
        {
            test.Tick();
            test.Now += TimeSpan.FromSeconds(1);
        }

        Assert.Single(test.Pings);
        Assert.Contains("ui-age=4.0s", test.Lines[4], StringComparison.Ordinal);
    }

    [Fact]
    public void ThePingThatRunsResetsTheAgeAndFreesTheNextPing()
    {
        var test = new Rig();
        test.Tick();
        test.Now += TimeSpan.FromSeconds(3);

        test.Pings[0]();
        test.Now += TimeSpan.FromMilliseconds(400);
        test.Tick();

        Assert.Contains("ui-age=0.4s", test.Lines[1], StringComparison.Ordinal);
        Assert.Equal(2, test.Pings.Count);
    }

    [Fact]
    public void AFailedWriteDoesNotEndTheBeatAndShowsInTheNextLine()
    {
        var test = new Rig { SinkFails = true };

        test.Tick();
        test.SinkFails = false;
        test.Tick();

        Assert.Equal(1, test.Heartbeat.WriteFailures);
        Assert.Single(test.Lines);
        Assert.EndsWith(" write-failures=1", test.Lines[0], StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedPostIsTriedAgainAtTheNextBeatAndTheLineIsStillWritten()
    {
        var test = new Rig { PostFails = true };

        test.Tick();
        test.PostFails = false;
        test.Tick();

        Assert.Single(test.Pings);
        Assert.Equal(2, test.Lines.Count);
        Assert.Contains("heartbeat-error=InvalidOperationException", test.Lines[0], StringComparison.Ordinal);
        Assert.Contains(" ui-age=", test.Lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedReadingStillWritesALine()
    {
        var lines = new List<string>();
        var heartbeat = new WalkHeartbeat(() => s_start, lines.Add, () => throw new InvalidOperationException("no"), _ => { });

        heartbeat.Tick();

        Assert.Equal("2026-12-18T01:58:51.120Z heartbeat-error=InvalidOperationException", Assert.Single(lines));
    }

    [Fact]
    public void ATraceStepWritesNothingWithoutASink()
    {
        var lines = new List<string>();
        WalkTrace.SetSink(lines.Add);
        WalkTrace.SetSink(null);

        var result = WalkTrace.Step("menu: a step", () => 7);

        Assert.Equal(7, result);
        Assert.Empty(lines);
    }

    [Fact]
    public void ATraceStepWritesALineBeforeAndOneAfterWithTheMilliseconds()
    {
        var lines = new List<string>();
        WalkTrace.SetSink(lines.Add);
        try
        {
            var result = WalkTrace.Step("menu: a step", () =>
            {
                lines.Add("inside");
                return 7;
            });

            Assert.Equal(7, result);
        }
        finally
        {
            WalkTrace.SetSink(null);
        }

        Assert.Equal(3, lines.Count);
        Assert.Equal("menu: a step: begin", lines[0]);
        Assert.Equal("inside", lines[1]);
        Assert.Matches(@"^menu: a step: done in \d+ ms$", lines[2]);
    }

    [Fact]
    public void ATraceStepNamesTheTypeOfAnExceptionAndLetsItGo()
    {
        var lines = new List<string>();
        WalkTrace.SetSink(lines.Add);
        try
        {
            _ = Assert.Throws<InvalidOperationException>(() => WalkTrace.Step<int>("menu: a step", () => throw new InvalidOperationException("secret text")));
        }
        finally
        {
            WalkTrace.SetSink(null);
        }

        Assert.Matches(@"^menu: a step: failed after \d+ ms with InvalidOperationException$", lines[1]);
    }

    [Fact]
    public void TheLineHasNoStepAndNoQuestionWhenNoneIsMarked()
    {
        var line = WalkHeartbeat.Format(s_start, TimeSpan.Zero, s_reading, 0);

        Assert.DoesNotContain("ui-step", line, StringComparison.Ordinal);
        Assert.DoesNotContain("input-prepare", line, StringComparison.Ordinal);
    }

    [Fact]
    public void EachStepHasAFixedLowerCaseAsciiName()
    {
        var names = new List<string>();
        foreach (var step in Enum.GetValues<WalkStep>().Where(step => step != WalkStep.None))
        {
            var name = WalkMarks.Name(step);
            names.Add(name);
            Assert.Matches("^[a-z]+(-[a-z]+)*$", name);
        }

        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(string.Empty, WalkMarks.Name(WalkStep.None));
    }

    [Fact]
    public void TheStepAndTheAgeOfTheQuestionComeAfterTheWorkingSetAndBeforeTheWriteFailures()
    {
        var line = WalkHeartbeat.Format(s_start, TimeSpan.FromSeconds(9), s_reading, 2, WalkStep.CaptureEnable, TimeSpan.FromMilliseconds(3250));

        Assert.Equal(
            "2026-12-18T01:58:51.120Z ui-age=9.0s gc=12/3/1 managed=45MB ws=312MB ui-step=capture-enable input-prepare=3.2s write-failures=2",
            line);
    }

    [Fact]
    public void AMarkedStepShowsInTheLineAndIsGoneAfterTheCall()
    {
        var test = new Rig();

        test.Marks.Run(WalkStep.ConsumeInput, () => test.Tick());
        test.Tick();

        Assert.EndsWith(" ui-step=consume-input", test.Lines[0], StringComparison.Ordinal);
        Assert.DoesNotContain("ui-step", test.Lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void AStepThatThrowsIsClearedToo()
    {
        var marks = new WalkMarks();

        _ = Assert.Throws<InvalidOperationException>(() => marks.Run(WalkStep.RouterOn, () => throw new InvalidOperationException("no")));

        Assert.Equal(WalkStep.None, marks.Step);
    }

    [Fact]
    public void AStepThatReturnsAValueIsClearedAndGivesTheValueBack()
    {
        var marks = new WalkMarks();
        var during = WalkStep.None;

        var value = marks.Run(WalkStep.CaptureEnable, () =>
        {
            during = marks.Step;
            return 7;
        });

        Assert.Equal(7, value);
        Assert.Equal(WalkStep.CaptureEnable, during);
        Assert.Equal(WalkStep.None, marks.Step);
    }

    [Fact]
    public void TheQuestionShowsItsAgeFromTheMomentItWentOutUntilItIsDone()
    {
        var test = new Rig();
        test.Marks.PrepareOut(s_start);

        test.Now += TimeSpan.FromSeconds(4);
        test.Tick();
        test.Marks.PrepareDone();
        test.Tick();

        Assert.EndsWith(" input-prepare=4.0s", test.Lines[0], StringComparison.Ordinal);
        Assert.DoesNotContain("input-prepare", test.Lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void AStepAndAQuestionCanBeInTheSameLineAndTheAgeStaysFirst()
    {
        var test = new Rig();
        test.Marks.PrepareOut(s_start);

        test.Marks.Run(WalkStep.CaptureStop, () => test.Tick());

        Assert.Matches(@"^\S+ ui-age=0\.0s gc=\S+ managed=\d+MB ws=\d+MB ui-step=capture-stop input-prepare=0\.0s$", test.Lines[0]);
    }

    [Fact]
    public void AHeartbeatWithoutMarksWritesTheLineAsBefore()
    {
        var lines = new List<string>();
        var heartbeat = new WalkHeartbeat(() => s_start, lines.Add, () => s_reading, _ => { });

        heartbeat.Tick();

        Assert.Equal("2026-12-18T01:58:51.120Z ui-age=0.0s gc=12/3/1 managed=45MB ws=312MB", lines[0]);
    }

    [Fact]
    public async Task ReadingTheMarksDoesNotWaitForTheUiThread()
    {
        // The marks hold no lock: a UI thread that is blocked inside a marked call, here a call that
        // does not return until the heartbeat has written its line, cannot hold the line up.
        var test = new Rig();
        using var written = new ManualResetEventSlim();
        var worker = Task.Run(() => test.Marks.Run(WalkStep.ConsumeInput, () => written.Wait(TimeSpan.FromSeconds(30))));
        while (test.Marks.Step != WalkStep.ConsumeInput)
        {
            Thread.Yield();
        }

        test.Tick();
        written.Set();
        await worker;

        Assert.EndsWith(" ui-step=consume-input", test.Lines[0], StringComparison.Ordinal);
    }

    private sealed class Rig
    {
        public Rig()
        {
            Now = s_start;
            Heartbeat = new WalkHeartbeat(
                () => Now,
                line =>
                {
                    if (SinkFails)
                    {
                        throw new IOException("disk");
                    }

                    Lines.Add(line);
                },
                () => s_reading,
                ping =>
                {
                    if (PostFails)
                    {
                        throw new InvalidOperationException("no dispatcher");
                    }

                    Pings.Add(ping);
                },
                Marks);
        }

        public WalkMarks Marks { get; } = new();

        public DateTimeOffset Now { get; set; }

        public bool SinkFails { get; set; }

        public bool PostFails { get; set; }

        public List<string> Lines { get; } = [];

        public List<Action> Pings { get; } = [];

        public WalkHeartbeat Heartbeat { get; }

        public void Tick() => Heartbeat.Tick();
    }
}
