// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Hosting;
using Paneport.Core.Jit;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.DeviceTest;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests;

// S5.0.1: the run watch of the device test flavor (tests/device/RunWatch.cs) and the status
// line's view model, over a fake scanner, a clock and timers that a test moves by hand, and the
// fake host. The test's own thread stands in for the UI thread: the scans run on the thread pool,
// and their results wait in the fake dispatcher until the test runs it.
public sealed class RunWatchTests : IDisposable
{
    private static readonly TimeSpan s_tenSeconds = TimeSpan.FromSeconds(10);

    private readonly FakeServices _fakes = new();
    private readonly FakeUiDispatcher _dispatcher = new();
    private readonly ManualTime _time = new();
    private readonly FakeScanner _scanner = new();
    private readonly List<RunWatch> _watches = [];
    private DetachClock? _clock;

    public void Dispose()
    {
        foreach (var watch in _watches)
        {
            watch.Dispose();
        }

        _scanner.Gate.Set();
    }

    private static HostEventInfo Event(uint kind, long code = 0) => new(kind, code, 0, 0);

    private static HostLogEntry Out(string text, bool continuation = false, HostLineSource source = HostLineSource.GuestOutput) =>
        new(LogLevel.Information, 1, text, source, 7, continuation);

    private static RegionScan Clean(ulong regions = 120) => new(regions, 0, [], 2, 8192);

    private static RegionScan Found(ulong address = 0x7f0000100000, ulong size = 16384) =>
        new(121, 1, [new RegionRange(address, size, "rwx", "rwx")], 3, 8192 + size);

    private RunWatch Create()
    {
        _clock ??= new DetachClock(_fakes.Jit, _time);
        var watch = new RunWatch(_scanner, _fakes.Jit, _clock, _fakes.Host, _fakes.Memory, _time, _dispatcher, _fakes.Log);
        _watches.Add(watch);
        return watch;
    }

    // The pool is ready, with the debugger gone 30 seconds ago.
    private void Detach(int secondsAgo = 30)
    {
        _fakes.Host.JitStatus = new JitStatus { State = JitState.Ready, InStateMilliseconds = (ulong)secondsAgo * 1000 };
        _fakes.Host.Raise(Event(JitPool.StateChangedEvent, (long)JitState.Ready));
    }

    // Waits for the scans that were asked for and runs their results on the test's thread.
    private async Task Settle(RunWatch watch)
    {
        await watch.WhenIdle();
        _dispatcher.RunPending();
    }

    // ---- the timer ----

    [Fact]
    public async Task ARunScansAtOnceAndThenEveryTenSeconds()
    {
        var watch = Create();

        watch.BeginRun();
        await Settle(watch);
        Assert.Equal(["run began"], watch.Scans.Select(scan => scan.Reason));

        for (var second = 1; second <= 9; second++)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            watch.Tick();
        }

        await Settle(watch);
        Assert.Single(watch.Scans);

        _time.Advance(TimeSpan.FromSeconds(1));
        watch.Tick();
        await Settle(watch);
        Assert.Equal(["run began", "timer"], watch.Scans.Select(scan => scan.Reason));

        for (var second = 1; second <= 20; second++)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            watch.Tick();
            await Settle(watch);
        }

        Assert.Equal(4, watch.Scans.Count);
        Assert.All(watch.Scans.Skip(1), scan => Assert.Equal("timer", scan.Reason));
    }

    [Fact]
    public async Task TheTimerTicksThroughTheDispatcherAndStopsWithTheRun()
    {
        var watch = Create();
        watch.BeginRun();
        await Settle(watch);
        var timer = Assert.Single(_time.Timers);
        Assert.Equal(TimeSpan.FromSeconds(1), timer.Period);

        _time.Advance(s_tenSeconds);
        _time.FireTimers();

        // The callback runs on a timer thread, so it only posts the step.
        Assert.Equal(1, _dispatcher.Pending);
        Assert.Single(watch.Scans);
        _dispatcher.RunPending();
        await Settle(watch);
        Assert.Equal(2, watch.Scans.Count);

        watch.EndRun();
        Assert.True(timer.Disposed);
        Assert.False(watch.IsRunning);
        _time.Advance(s_tenSeconds);
        watch.Tick();
        await Settle(watch);

        // The end of the run asks for one last scan, and the timer makes none after it.
        Assert.Equal(["run began", "timer", "run ended"], watch.Scans.Select(scan => scan.Reason));
    }

    [Fact]
    public async Task NoTimerScanRunsWithoutARun()
    {
        var watch = Create();

        _time.Advance(TimeSpan.FromMinutes(1));
        watch.Tick();
        await Settle(watch);

        Assert.Empty(watch.Scans);
        Assert.Equal(0, _scanner.Calls);
    }

    [Fact]
    public async Task TheHostsEventsBeginAndEndTheRunAndABeginTwiceMakesOneTimer()
    {
        var watch = Create();

        _fakes.Host.Raise(Event(SessionEvents.ProcessStarted));
        watch.BeginRun();
        await Settle(watch);
        Assert.True(watch.IsRunning);
        Assert.Single(_time.Timers);
        Assert.Single(watch.Scans);

        _fakes.Host.Raise(Event(SessionEvents.SessionEnded));
        Assert.False(watch.IsRunning);
        Assert.True(_time.Timers[0].Disposed);

        _fakes.Host.Raise(Event(SessionEvents.ProcessStarted));
        Assert.True(watch.IsRunning);
        Assert.Equal(2, _time.Timers.Count);
    }

    // ---- threads and the queue ----

    [Fact]
    public async Task AScanRunsOffTheCallersThreadAndItsResultWaitsForTheDispatcher()
    {
        var watch = Create();
        _scanner.Gate.Reset();

        // The test's thread waits here, so the scan cannot be running on it.
        watch.NoteLifecycle("entered the background");
        Assert.True(_scanner.Entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.NotEqual(Environment.CurrentManagedThreadId, _scanner.ThreadIds[0]);

        _scanner.Gate.Set();
        await watch.WhenIdle();
        Assert.Empty(watch.Scans);
        Assert.Equal(1, _dispatcher.Pending);

        _dispatcher.RunPending();
        Assert.Single(watch.Scans);
    }

    [Fact]
    public async Task ARequestDuringAScanIsQueuedAndNoneIsLost()
    {
        var watch = Create();
        _scanner.Gate.Reset();
        watch.BeginRun();
        Assert.True(_scanner.Entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        watch.NoteLifecycle("entered the background");
        watch.NoteLifecycle("entered the foreground");
        _fakes.Host.JitStatus = new JitStatus { State = JitState.Requesting };
        _fakes.Host.Raise(Event(JitPool.StateChangedEvent, (long)JitState.Requesting));

        // The first scan has not ended, and no second one runs beside it.
        Assert.Equal(1, _scanner.Calls);
        Assert.Equal(0, _dispatcher.Pending);

        _scanner.Gate.Set();
        await Settle(watch);

        Assert.Equal(4, _scanner.Calls);
        Assert.Equal(1, _scanner.MostAtOnce);
        Assert.Equal(
            ["run began", "entered the background", "entered the foreground", "JIT state Requesting"],
            watch.Scans.Select(scan => scan.Reason));
    }

    [Fact]
    public async Task TimerRequestsDuringAScanAreQueuedOnceButOtherRequestsEachCount()
    {
        var watch = Create();
        watch.BeginRun();
        await Settle(watch);
        _scanner.Gate.Reset();
        _scanner.Entered.Reset();
        watch.NoteLifecycle("first");
        Assert.True(_scanner.Entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        for (var step = 0; step < 3; step++)
        {
            _time.Advance(s_tenSeconds);
            watch.Tick();
        }

        watch.NoteLifecycle("second");
        _scanner.Gate.Set();
        await Settle(watch);

        Assert.Equal(["run began", "first", "timer", "second"], watch.Scans.Select(scan => scan.Reason));
    }

    // ---- the JIT states and the life cycle ----

    [Fact]
    public async Task EachJitStateOfTheTimelineMakesAScanEvenWithoutARun()
    {
        _fakes.Host.JitStatus = new JitStatus { State = JitState.NotDebugged };
        _ = _fakes.Jit;
        var watch = Create();

        _fakes.Host.Raise(Event(JitPool.StateChangedEvent, (long)JitState.DebuggerAttached));
        _fakes.Host.Raise(Event(JitPool.StateChangedEvent, (long)JitState.Requesting));
        _fakes.Host.Raise(Event(JitPool.StateChangedEvent, (long)JitState.Requesting));
        Detach();
        await Settle(watch);

        Assert.Equal(
            ["JIT state DebuggerAttached", "JIT state Requesting", "JIT state Ready"],
            watch.Scans.Select(scan => scan.Reason));
        Assert.False(watch.IsRunning);
    }

    [Fact]
    public async Task ALifecycleNoteMakesAMomentAndAScanWithTheTimeSinceTheDetach()
    {
        var watch = Create();
        Detach(secondsAgo: 30);
        await Settle(watch);
        _time.Advance(TimeSpan.FromSeconds(42));

        watch.NoteLifecycle("entered the background");
        await Settle(watch);

        var moment = Assert.Single(watch.Moments);
        Assert.Equal("entered the background", moment.Text);
        Assert.Equal(TimeSpan.FromSeconds(72), moment.SinceDetach);
        Assert.Equal(_time.GetUtcNow(), moment.Time);
        var scan = watch.Scans[^1];
        Assert.Equal("entered the background", scan.Reason);
        Assert.Equal(TimeSpan.FromSeconds(72), scan.SinceDetach);
        Assert.Contains(_fakes.Log.Lines, line => line.Level == LogLevel.Information && line.Message == "Life cycle: entered the background.");
    }

    [Fact]
    public async Task BeforeTheDetachTheTimesSinceItAreNull()
    {
        var watch = Create();

        watch.NoteLifecycle("entered the background");
        await Settle(watch);

        Assert.Null(watch.Moments[0].SinceDetach);
        Assert.Null(watch.Scans[0].SinceDetach);
    }

    // ---- findings, failures and the status line ----

    [Fact]
    public async Task ACleanScanIsLoggedAtInformationAndShownInTheLine()
    {
        var watch = Create();
        Detach(secondsAgo: 192);
        await Settle(watch);
        _scanner.Results.Enqueue(Clean(77));

        watch.NoteLifecycle("x");
        await Settle(watch);

        Assert.Equal("Detached 03:12.0 ago | scan 2: no W+X mapping", watch.StatusText);
        Assert.Contains(_fakes.Log.Lines, line => line.Level == LogLevel.Information && line.Message == "Scan 2 (x): no W+X mapping in 77 regions.");
    }

    [Fact]
    public async Task AFindingIsWarnedAboutAndStaysInTheLineAfterCleanScans()
    {
        var watch = Create();
        Detach(secondsAgo: 30);
        await Settle(watch);
        _scanner.Results.Enqueue(Found());

        watch.NoteLifecycle("a");
        await Settle(watch);

        Assert.Equal(
            "Detached 00:30.0 ago | scan 2: 1 W+X MAPPING (first 0x7f0000100000 16 KiB), 1 finding so far",
            watch.StatusText);
        Assert.Contains(_fakes.Log.Lines, line => line.Level == LogLevel.Warning && line.Message.StartsWith("Scan 2 (a): 1 W+X mapping(s)", StringComparison.Ordinal));

        watch.NoteLifecycle("b");
        watch.NoteLifecycle("c");
        await Settle(watch);

        Assert.Equal(
            "Detached 00:30.0 ago | scan 4: no W+X mapping now, 1 finding so far (first 0x7f0000100000 16 KiB)",
            watch.StatusText);
        Assert.Equal(4, watch.ScanCount);
        Assert.Equal(1UL, watch.FindingsSoFar);
        Assert.Equal(1UL, watch.Scans[1].Scan?.Findings);
    }

    [Fact]
    public async Task TheSameMappingSeenAgainIsNotCountedAgainButAnotherOneIs()
    {
        var watch = Create();
        _scanner.Results.Enqueue(Found());
        _scanner.Results.Enqueue(Found());
        _scanner.Results.Enqueue(Found(0x7f0000900000, 1024 * 1024));

        watch.NoteLifecycle("a");
        watch.NoteLifecycle("b");
        watch.NoteLifecycle("c");
        await Settle(watch);

        Assert.Equal(2UL, watch.FindingsSoFar);
        Assert.Equal(
            "Not detached yet | scan 3: 1 W+X MAPPING (first 0x7f0000900000 1 MiB), 2 findings so far",
            watch.StatusText);
    }

    [Fact]
    public async Task AFindingWithoutKeptRangesStillCountsAndNamesNoRange()
    {
        var watch = Create();
        _scanner.Results.Enqueue(new RegionScan(200, 40, [], 0, 0));

        watch.NoteLifecycle("a");
        await Settle(watch);

        Assert.Equal("Not detached yet | scan 1: 40 W+X MAPPINGS, 40 findings so far", watch.StatusText);
    }

    [Fact]
    public async Task AScanThatFailsIsKeptWarnedAboutAndTheWatchGoesOn()
    {
        var watch = Create();
        _scanner.Failures.Enqueue(new NativeHostException("Unsupported", "The host has no scanner.", null));
        _scanner.Failures.Enqueue(new InvalidOperationException("/private/var/secret"));

        watch.NoteLifecycle("a");
        watch.NoteLifecycle("b");
        await Settle(watch);

        Assert.Equal("Unsupported", watch.Scans[0].Failure);
        Assert.Null(watch.Scans[0].Scan);
        Assert.Equal(nameof(InvalidOperationException), watch.Scans[1].Failure);
        Assert.Equal("Not detached yet | scan 2 failed (InvalidOperationException), 2 scans failed", watch.StatusText);
        Assert.Contains(_fakes.Log.Lines, line => line.Level == LogLevel.Warning && line.Message == "Scan 1 (a) failed: Unsupported.");
        Assert.DoesNotContain(_fakes.Log.Lines, line => line.Message.Contains("secret", StringComparison.Ordinal));

        watch.NoteLifecycle("c");
        await Settle(watch);
        Assert.Equal("Not detached yet | scan 3: no W+X mapping, 2 scans failed", watch.StatusText);
    }

    [Fact]
    public async Task AFailedScanStaysCountedInEveryLaterLine()
    {
        var watch = Create();
        _scanner.Failures.Enqueue(new IOException());
        watch.NoteLifecycle("a");
        await Settle(watch);
        Assert.Equal("Not detached yet | scan 1 failed (IOException)", watch.StatusText);

        _scanner.Results.Enqueue(Found());
        watch.NoteLifecycle("b");
        await Settle(watch);
        Assert.Equal(
            "Not detached yet | scan 2: 1 W+X MAPPING (first 0x7f0000100000 16 KiB), 1 finding so far, 1 scan failed",
            watch.StatusText);

        watch.NoteLifecycle("c");
        await Settle(watch);
        Assert.Equal(
            "Not detached yet | scan 3: no W+X mapping now, 1 finding so far (first 0x7f0000100000 16 KiB), 1 scan failed",
            watch.StatusText);
        Assert.Equal(1, watch.FailedScans);
    }

    [Fact]
    public void BeforeAnyScanTheLineSaysSo()
    {
        var watch = Create();

        Assert.Equal("Not detached yet | no scan yet", watch.StatusText);
    }

    [Fact]
    public async Task TheLineMovesOncePerSecondWhileTheRunLasts()
    {
        var watch = Create();
        Detach(secondsAgo: 0);
        watch.BeginRun();
        await Settle(watch);
        var changes = 0;
        watch.Changed += (_, _) => changes++;
        var before = watch.StatusText;

        _time.Advance(TimeSpan.FromSeconds(1));
        watch.Tick();
        Assert.Equal(1, changes);
        Assert.NotEqual(before, watch.StatusText);
        Assert.StartsWith("Detached 00:01.0 ago", watch.StatusText, StringComparison.Ordinal);

        _time.Advance(TimeSpan.FromSeconds(1));
        watch.Tick();
        Assert.Equal(2, changes);
        Assert.StartsWith("Detached 00:02.0 ago", watch.StatusText, StringComparison.Ordinal);
    }

    // ---- the frames ----

    [Fact]
    public void HeartbeatLinesGiveTheFrameCount()
    {
        var watch = Create();
        Detach(secondsAgo: 10);
        Assert.Null(watch.Frames);
        Assert.DoesNotContain("frames", watch.StatusText, StringComparison.Ordinal);

        _fakes.Host.RaiseLines(Out("info: heartbeat after 10 seconds, 600 frames"));
        Assert.Equal(600UL, watch.Frames);
        Assert.Equal("Detached 00:10.0 ago | 600 frames | no scan yet", watch.StatusText);

        _fakes.Host.RaiseLines(Out("info: heartbeat after 20 seconds, 11520 frames"));
        Assert.Equal("Detached 00:10.0 ago | 11520 frames | no scan yet", watch.StatusText);

        _fakes.Host.RaiseLines(Out("info: frames = 14400"));
        Assert.Equal(14400UL, watch.Frames);

        _fakes.Host.RaiseLines(Out("d3d11_triangle: frames = 120"));
        Assert.Equal(120UL, watch.Frames);
    }

    [Theory]
    [InlineData("info: heartbeat after 10 seconds, many frames")]
    [InlineData("info: heartbeat after 10 seconds")]
    [InlineData("info: heartbeat after 10 seconds, 600 frames and more")]
    [InlineData("info: median 59.9 fps, 1% low 30.0 fps, 14000 frames timed")]
    [InlineData("info: while active, median 59.9 fps, 1% low 30.0 fps, 13000 frames timed; 1000 frames and 20.0 s hidden in 1 inactive periods")]
    [InlineData("info: frames = lots")]
    [InlineData("a user line: info: frames = 9")]
    public void OtherLinesAreNotFrameReports(string text)
    {
        var watch = Create();

        _fakes.Host.RaiseLines(Out(text));

        Assert.Null(watch.Frames);
    }

    [Fact]
    public void OnlyTheProgramsOutputCountsNotItsErrorsContinuationsOrDrops()
    {
        var watch = Create();

        _fakes.Host.RaiseLines(
            Out("info: heartbeat after 10 seconds, 600 frames", source: HostLineSource.GuestErrors),
            Out("info: heartbeat after 10 seconds, 600 frames", source: HostLineSource.Runtime),
            Out("info: heartbeat after 10 seconds, 600 frames", continuation: true),
            new HostLogEntry(LogLevel.Warning, 0, "info: heartbeat after 10 seconds, 600 frames", HostLineSource.GuestOutput, 7, DroppedLines: 3));

        Assert.Null(watch.Frames);
    }

    // ---- the memory samples ----

    [Fact]
    public void MemoryIsKeptAboutEveryTenSeconds()
    {
        var watch = Create();

        for (var second = 0; second < 25; second++)
        {
            _fakes.Memory.Sample();
            _fakes.Time.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Equal([0.0, 10.0, 20.0], watch.MemorySamples.Select(sample => sample.Elapsed.TotalSeconds));
    }

    [Fact]
    public void ThePeakAndTheHottestStateComeFromEverySampleNotOnlyTheKeptOnes()
    {
        // A sample before the watch exists seeds it.
        _fakes.Host.Budget = new MemoryBudget(4096UL << 20, 3000UL << 20, 1000UL << 20, false);
        _fakes.Memory.Sample();
        _fakes.Time.Advance(TimeSpan.FromSeconds(1));
        var watch = Create();
        Assert.Equal(1000UL << 20, watch.PeakMemory?.Budget.FootprintBytes);
        Assert.Equal(ThermalState.Nominal, watch.HighestThermal);

        // The peak and the heat fall between two kept samples.
        _fakes.Host.Budget = new MemoryBudget(4096UL << 20, 1000UL << 20, 3000UL << 20, false);
        _fakes.Device.Thermal = ThermalState.Serious;
        _fakes.Memory.Sample();
        _fakes.Time.Advance(TimeSpan.FromSeconds(1));
        _fakes.Host.Budget = new MemoryBudget(4096UL << 20, 2000UL << 20, 2000UL << 20, false);
        _fakes.Device.Thermal = ThermalState.Nominal;
        _fakes.Memory.Sample();

        Assert.Single(watch.MemorySamples);
        Assert.Equal(3000UL << 20, watch.PeakMemory?.Budget.FootprintBytes);
        Assert.Equal(ThermalState.Serious, watch.HighestThermal);
    }

    // ---- the lists' bounds ----

    [Fact]
    public async Task AFullListDropsCleanScansAndKeepsTheFindingsAndFailures()
    {
        var watch = Create();
        _scanner.Results.Enqueue(Found());
        _scanner.Failures.Enqueue(null);
        _scanner.Failures.Enqueue(new IOException());
        watch.NoteLifecycle("finding");
        watch.NoteLifecycle("failure");
        for (var index = 0; index < RunWatch.MaxScans + 50; index++)
        {
            watch.NoteLifecycle("clean");
        }

        await Settle(watch);

        Assert.Equal(RunWatch.MaxScans, watch.Scans.Count);
        Assert.Equal(RunWatch.MaxScans + 52, watch.ScanCount);
        Assert.Equal("finding", watch.Scans[0].Reason);
        Assert.Equal("failure", watch.Scans[1].Reason);
        Assert.Equal(1UL, watch.Scans[0].Scan?.Findings);
    }

    [Fact]
    public void TheMomentsAreBoundedAndTheOldestGoFirst()
    {
        var watch = Create();

        for (var index = 0; index < RunWatch.MaxMoments + 5; index++)
        {
            watch.NoteLifecycle($"change {index}");
        }

        Assert.Equal(RunWatch.MaxMoments, watch.Moments.Count);
        Assert.Equal("change 5", watch.Moments[0].Text);
    }

    // ---- the moments and the summary of a run ----

    [Fact]
    public async Task TheRunsBeginAndEndAreMomentsAndNoteMomentMakesAMomentWithoutAScan()
    {
        var watch = Create();

        watch.BeginRun();
        watch.NoteMoment("attaching the display again failed");
        await Settle(watch);
        Assert.Equal(["run began"], watch.Scans.Select(scan => scan.Reason));
        watch.EndRun();
        await Settle(watch);

        Assert.Equal(["run began", "attaching the display again failed", "run ended"], watch.Moments.Select(moment => moment.Text));
        Assert.Equal(["run began", "run ended"], watch.Scans.Select(scan => scan.Reason));
        Assert.Contains(_fakes.Log.Lines, line => line.Level == LogLevel.Information && line.Message == "Moment: attaching the display again failed.");
        Assert.Throws<ArgumentException>(() => watch.NoteMoment(string.Empty));
    }

    [Fact]
    public async Task TheSummaryOfARunComesOnceWhenTheLastScanWasDeliveredAndCountsTheRunsScansOnly()
    {
        var watch = Create();
        Detach(secondsAgo: 30);
        await Settle(watch);
        var summaries = new List<IReadOnlyList<string>>();
        watch.RunSummarized += (_, lines) => summaries.Add(lines);
        _scanner.Results.Enqueue(Found());
        watch.BeginRun();
        await Settle(watch);
        _time.Advance(TimeSpan.FromSeconds(45));
        _fakes.Host.RaiseLines(Out("info: heartbeat after 10 seconds, 600 frames"));
        _time.Advance(TimeSpan.FromSeconds(15));
        _scanner.Failures.Enqueue(new IOException());

        watch.EndRun();
        await watch.WhenIdle();

        // The scan has run and its result waits for the dispatcher.
        Assert.Empty(summaries);
        _dispatcher.RunPending();

        var lines = Assert.Single(summaries);
        Assert.Equal(
            [
                "The run made 2 scans.",
                "The scans found 1 W+X finding in all, at 1 distinct mapping.",
                "1 scan failed.",
                "From the detach to the last heartbeat: 01:15.0.",
                "From the detach to the end of the run: 01:30.0.",
            ],
            lines);

        // The scan of the JIT state before the run does not count; the watch counts all three.
        Assert.Equal(3, watch.ScanCount);
        watch.EndRun();
        await Settle(watch);
        Assert.Single(summaries);
    }

    [Fact]
    public async Task TheSummarySaysNoHeartbeatAndNotKnownAndCountsEachRunByItself()
    {
        var watch = Create();
        var summaries = new List<IReadOnlyList<string>>();
        watch.RunSummarized += (_, lines) => summaries.Add(lines);

        watch.BeginRun();
        await Settle(watch);
        watch.EndRun();
        await Settle(watch);

        Assert.Equal(
            [
                "The run made 2 scans.",
                "The scans found 0 W+X findings in all, at 0 distinct mappings.",
                "No scan failed.",
                "From the detach to the last heartbeat: no heartbeat.",
                "From the detach to the end of the run: not known.",
            ],
            summaries[0]);

        // A heartbeat without a detach has no time since it; the second run starts from nothing.
        _scanner.Results.Enqueue(Found());
        watch.BeginRun();
        await Settle(watch);
        _fakes.Host.RaiseLines(Out("info: heartbeat after 10 seconds, 600 frames"));
        watch.EndRun();
        await Settle(watch);

        Assert.Equal(2, summaries.Count);
        Assert.Equal("The run made 2 scans.", summaries[1][0]);
        Assert.Equal("The scans found 1 W+X finding in all, at 1 distinct mapping.", summaries[1][1]);
        Assert.Equal("From the detach to the last heartbeat: not known.", summaries[1][3]);
    }

    [Fact]
    public async Task TheSameMappingInManyScansIsOneDistinctMappingButEveryFindingCountsInTheSum()
    {
        var watch = Create();
        var summaries = new List<IReadOnlyList<string>>();
        watch.RunSummarized += (_, lines) => summaries.Add(lines);
        _scanner.Results.Enqueue(Found());
        _scanner.Results.Enqueue(Found());
        _scanner.Results.Enqueue(Found());

        watch.BeginRun();
        await Settle(watch);
        _time.Advance(s_tenSeconds);
        watch.Tick();
        await Settle(watch);
        watch.EndRun();
        await Settle(watch);

        Assert.Equal("The scans found 3 W+X findings in all, at 1 distinct mapping.", Assert.Single(summaries)[1]);
        Assert.Equal(1UL, watch.FindingsSoFar);
        Assert.Equal(3UL, watch.FindingsSummed);
    }

    // ---- the end ----

    [Fact]
    public async Task ADisposedWatchIgnoresTheHostAndScansNoMore()
    {
        var watch = Create();
        watch.BeginRun();
        await Settle(watch);
        var timer = Assert.Single(_time.Timers);

        watch.Dispose();
        _fakes.Host.Raise(Event(SessionEvents.ProcessStarted));
        _fakes.Host.RaiseLines(Out("info: frames = 5"));
        watch.NoteLifecycle("late");
        await Settle(watch);

        Assert.True(timer.Disposed);
        Assert.Single(watch.Scans);
        Assert.Null(watch.Frames);
        Assert.Equal(1, _scanner.Calls);
    }

    // ---- the status line's view model ----

    [Fact]
    public async Task TheStatusViewModelFollowsTheWatchAndEndsTheProgramThroughTheConsole()
    {
        var watch = Create();
        var session = new FakeGuestSession();
        _fakes.Host.JitStatus = new JitStatus { State = JitState.Ready };
        session.CompletePrefix();
        var console = new ConsoleViewModel(session, _fakes.ToAppServices(), new FakeNavigator(), _fakes.Time, _dispatcher);
        using var status = new RunStatusViewModel(watch, console);
        var changed = new List<string?>();
        status.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Equal("Not detached yet | no scan yet", status.Text);
        Assert.Same(console.TerminateCommand, status.EndProgramCommand);

        watch.NoteLifecycle("a");
        await Settle(watch);

        Assert.Equal(watch.StatusText, status.Text);
        Assert.Contains(nameof(RunStatusViewModel.Text), changed);

        // The button ends a program that the console started, with the process handle, and no other.
        // The launch is held, so that the session runs and no process is known yet.
        session.LaunchGate = new TaskCompletionSource();
        var launching = console.RunSampleCommand.ExecuteAsync(null);
        Assert.False(status.EndProgramCommand.CanExecute(null));
        _fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessStarted, 0, 7, 0));
        Assert.True(status.EndProgramCommand.CanExecute(null));
        session.LaunchGate.SetResult();
        await launching;
        Assert.True(status.EndProgramCommand.CanExecute(null));
        status.EndProgramCommand.Execute(null);
        Assert.Equal("Terminate(7)", session.Calls[^1]);
        _fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0, 7, 0));
        Assert.False(status.EndProgramCommand.CanExecute(null));

        status.Dispose();
        watch.NoteLifecycle("b");
        await Settle(watch);
        Assert.NotEqual(watch.StatusText, status.Text);
    }

    // A scanner that records its calls and gives what a test queued. Its gate holds a scan until the test lets it go.
    private sealed class FakeScanner : IRegionScanner
    {
        private int _active;
        private int _calls;
        private int _mostAtOnce;

        public Lock Sync { get; } = new();

        public ManualResetEventSlim Gate { get; } = new(initialState: true);

        public ManualResetEventSlim Entered { get; } = new(initialState: false);

        public Queue<RegionScan> Results { get; } = new();

        // What a call throws, one for each call; a null takes the call's turn without a failure.
        public Queue<Exception?> Failures { get; } = new();

        public List<int> ThreadIds { get; } = [];

        public int Calls => Volatile.Read(ref _calls);

        public int MostAtOnce => Volatile.Read(ref _mostAtOnce);

        public RegionScan Scan()
        {
            var active = Interlocked.Increment(ref _active);
            Interlocked.Exchange(ref _mostAtOnce, Math.Max(MostAtOnce, active));
            try
            {
                Interlocked.Increment(ref _calls);
                lock (Sync)
                {
                    ThreadIds.Add(Environment.CurrentManagedThreadId);
                }

                Entered.Set();
                Assert.True(Gate.Wait(TimeSpan.FromSeconds(10)), "The scan was never let go.");
                lock (Sync)
                {
                    if (Failures.TryDequeue(out var failure) && failure is not null)
                    {
                        throw failure;
                    }

                    return Results.TryDequeue(out var result) ? result : Clean();
                }
            }
            finally
            {
                Interlocked.Decrement(ref _active);
            }
        }
    }

    // A clock that moves when a test says, whose timers fire only when the test says too.
    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public List<ManualTimer> Timers { get; } = [];

        public override DateTimeOffset GetUtcNow() => _now;

        public override long GetTimestamp() => _now.UtcTicks;

        public void Advance(TimeSpan time) => _now += time;

        public void FireTimers()
        {
            foreach (var timer in Timers.Where(timer => !timer.Disposed))
            {
                timer.Callback(timer.State);
            }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(callback, state, period);
            Timers.Add(timer);
            return timer;
        }
    }

    private sealed class ManualTimer(TimerCallback callback, object? state, TimeSpan period) : ITimer
    {
        public TimerCallback Callback { get; } = callback;

        public object? State { get; } = state;

        public TimeSpan Period { get; } = period;

        public bool Disposed { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period) => !Disposed;

        public void Dispose() => Disposed = true;

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
