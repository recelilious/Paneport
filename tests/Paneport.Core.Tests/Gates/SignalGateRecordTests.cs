// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Gates;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Gates;

// The file that keeps a run of the signal gate past the end of the app: what it holds, what a later
// launch reads from it, and that no read or write ever throws into the page.
public sealed class SignalGateRecordTests
{
    private const string Folder = "/container/Library/Caches/Paneport";
    private const string File = Folder + "/" + SignalGateRecordStore.FileName;

    private static readonly DateTimeOffset s_started = new(2026, 12, 3, 20, 0, 0, TimeSpan.FromHours(11));

    private static readonly SignalGateCounters s_counters = new()
    {
        Duration = TimeSpan.FromHours(4) + TimeSpan.FromSeconds(1),
        StayedInForeground = true,
        ExceptionsThrown = 1_000,
        ExceptionsCaught = 1_000,
        NullPointerReads = 1_000,
        NullPointerReadsCaught = 1_000,
        GuestFaultsRaisedByMark = 500,
        GuestFaultsHandledByMark = 500,
        GuestFaultsRaisedByAddress = 400,
        GuestFaultsHandledByAddress = 400,
        ManagedReservationFaults = 100,
        ReservationRoundTrips = new TimingSummary(100, TimeSpan.FromMicroseconds(300), TimeSpan.FromMicroseconds(900), TimeSpan.FromMicroseconds(1204)),
        ThreadControlRounds = 50,
        ThreadControlProgress = 1_000,
        OwnershipChecks = 40,
        RuntimeFaults = 1_000,
        GarbageCollections = 30,
        LongestHeartbeatGap = TimeSpan.FromMilliseconds(350),
        DispatcherInstalled = true,
    };

    private readonly FakeFileSystem _files = new();
    private readonly RecordingLog _log = new();
    private readonly PersonalDataRedactor _redactor = PlantedPersonalData.Redactor();
    private readonly SignalGateRecordStore _store;

    public SignalGateRecordTests() => _store = new SignalGateRecordStore(Folder, _files, _log, _redactor);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RunThatEndedKeepsItsVerdictAndEveryCriterion()
    {
        await _store.SaveAsync(Record(SignalGateRunStatus.Ended, s_counters));

        var reading = await _store.ReadAsync(Cancel);

        Assert.Equal(
            "This record comes from an earlier launch of the app. Its run ended at its target. A new run replaces it.",
            reading.Message);
        Assert.Equal(
            """
            Paneport signal gate record, format 1
            Status: Ended
            Version: 0.1.0 (12), device test
            Commit: 0123456789abcdef
            Started (UTC): 2026-12-03T09:00:00Z
            Written (UTC): 2026-12-03T13:00:01Z
            Target: 4:00:00
            Runtime: Mono
            Elapsed: 4:00:01 of 4:00:00
            Null-reference exceptions: 1,000 thrown, 1,000 caught
            Reads through a null pointer: 1,000 made, 1,000 caught
            Guest faults by mark: 500 raised, 500 handled
            Guest faults by address: 400 raised, 400 handled
            Faults of managed threads in the reservation: 100, round trips: 100 samples, median 300 us, 99th percentile 900 us, longest 1,204 us
            Thread control: 50 rounds, 0 failures, 1,000 counted by the suspended threads
            Ownership checks: 40 run, none failed
            Faults passed to the runtime's handler: 1,000
            Unexpected faults: 0
            Garbage collections: 30
            Collection pauses: none
            Collection suspension times (call time less pause): none
            Longest heartbeat gap: 0.350 s
            Foreground: never left
            Verdict: PASS
            Run of 4:00:00
            met: Valid run: the app never left the foreground
            met: Duration: 4:00:01 of at least 4:00:00
            met: Managed null references: 1,000 thrown, 1,000 caught
            met: Reads through a null pointer: 1,000 made, 1,000 caught
            met: Faults passed to the runtime: 1,000 passed, 1,000 thrown, 1,000 reads made
            met: Guest faults by mark: 500 raised, 500 handled by the guest path
            met: Guest faults by address: 400 raised, 400 handled by the guest path
            met: Faults of managed threads in the reservation: 100 planted, round trips: 100 samples, median 300 us, 99th percentile 900 us, longest 1,204 us
            met: Unexpected faults: 0
            met: Thread control: 50 rounds, 0 failures, 1,000 counted by the suspended threads
            met: Ownership checks: 40 run, none failed
            met: Garbage collections: 30
            met: Longest heartbeat gap: 0.350 s, below 2 s to pass
            met: Dispatcher installed: for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT
            End of record
            """.ReplaceLineEndings("\n"),
            reading.Text);
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public async Task RunStoppedEarlySaysSoAndKeepsItsFail()
    {
        await _store.SaveAsync(Record(SignalGateRunStatus.Stopped, s_counters with { Duration = TimeSpan.FromMinutes(90) }));

        var reading = await _store.ReadAsync(Cancel);

        Assert.Contains("was stopped before its target", reading.Message, StringComparison.Ordinal);
        Assert.Contains("\nVerdict: FAIL\n", reading.Text, StringComparison.Ordinal);
        Assert.Contains("\nNOT MET: Duration: 1:30:00 of at least 4:00:00\n", reading.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RecordStillRunningSaysThatNoEndWasRecordedAndGivesTheLastWrite()
    {
        await _store.SaveAsync(Record(SignalGateRunStatus.Running, s_counters with { Duration = TimeSpan.FromMinutes(61) }));

        var reading = await _store.ReadAsync(Cancel);

        Assert.Equal(
            "This record comes from an earlier launch of the app. The last write was at 2026-12-03 10:01:00 UTC, with the "
                + "counters below. No end was recorded, so there is no verdict: either the app ended during the run, or the "
                + "write at the end did not complete. See the Crash record section of Diagnostics and the log. "
                + "A new run replaces it.",
            reading.Message);
        Assert.Contains("\nElapsed: 1:01:00 of 4:00:00\n", reading.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Verdict", reading.Text, StringComparison.Ordinal);
    }

    // S2.0.2: the build and the device follow the commit, the memory and the thermal state the
    // verdict, and a later launch reads them with the rest.
    [Fact]
    public async Task TheRecordKeepsTheBuildTheDeviceAndTheMemoryOfTheRun()
    {
        var record = Record(SignalGateRunStatus.Ended, s_counters) with
        {
            BuildAndDevice = ["Build: Release, Mono", "Device: iPhone18,1, iOS 26.1 (23B85)"],
            MemoryAndThermal = ["Peak memory footprint: 100 MB", "Thermal state over time: nominal at 0:00:00"],
        };

        await _store.SaveAsync(record);

        var text = (await _store.ReadAsync(Cancel)).Text;
        Assert.Contains(
            "\nCommit: 0123456789abcdef\nBuild: Release, Mono\nDevice: iPhone18,1, iOS 26.1 (23B85)\nStarted (UTC): ",
            text,
            StringComparison.Ordinal);
        Assert.EndsWith(
            "for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT\nPeak memory footprint: 100 MB\nThermal state over time: nominal at 0:00:00\nEnd of record",
            text,
            StringComparison.Ordinal);
    }

    // A record that an earlier build wrote, or that was changed in its file, is shown without the
    // personal data in it, and with the commit and the model identifier.
    [Fact]
    public async Task NoPlantedPersonalDataOfAnyKindStaysInARecordThatIsRead()
    {
        var commit = string.Concat(Enumerable.Repeat("0a1b2c3d", 5));
        var record = Record(SignalGateRunStatus.Ended, s_counters) with
        {
            Commit = commit,
            BuildAndDevice = ["Device: iPhone18,1, iOS 26.1 (23B85)"],
        };
        var planted = string.Concat(PlantedPersonalData.Lines.Select(line => line.Line + "\n"));
        var text = record.ToText(new PersonalDataRedactor([])).Replace("End of record", planted + "End of record", StringComparison.Ordinal);
        _files.SetContent(File, Encoding.UTF8.GetBytes(text));

        var reading = await _store.ReadAsync(Cancel);

        Assert.Contains("ended at its target", reading.Message, StringComparison.Ordinal);
        PlantedPersonalData.AssertNoneIn(reading.Text);
        Assert.Contains($"\nCommit: {commit}\nDevice: iPhone18,1, iOS 26.1 (23B85)\n", reading.Text, StringComparison.Ordinal);
        Assert.EndsWith("\nEnd of record", reading.Text, StringComparison.Ordinal);
    }

    // What the page keeps of a run holds no personal data either.
    [Fact]
    public async Task NoPlantedPersonalDataOfAnyKindIsWritten()
    {
        var record = Record(SignalGateRunStatus.Ended, s_counters) with
        {
            MemoryAndThermal = [.. PlantedPersonalData.Lines.Select(line => line.Line)],
        };

        await _store.SaveAsync(record);

        PlantedPersonalData.AssertNoneIn(Encoding.UTF8.GetString(_files.Content(File)!));
        Assert.Contains("ended at its target", (await _store.ReadAsync(Cancel)).Message, StringComparison.Ordinal);
    }

    // S10.1.5: the start-up checks are part of the record, with the verdict that holds them.
    [Fact]
    public async Task TheRecordKeepsTheStartupChecksOfACoreClrRun()
    {
        var counters = s_counters with { Runtime = SignalGateRuntime.CoreClr, RuntimeFaults = 0 };
        var startup = CoreClrStartup();
        var record = Record(SignalGateRunStatus.Ended, counters, startup) with { Startup = startup };

        await _store.SaveAsync(record);

        var text = (await _store.ReadAsync(Cancel)).Text;
        Assert.Contains("\nRuntime: CoreCLR\n", text, StringComparison.Ordinal);
        Assert.Contains(
            "\nFaults passed to the runtime's handler: 0 (CoreCLR resolves managed faults through its own port, so this is no criterion)\n",
            text,
            StringComparison.Ordinal);
        Assert.Contains(
            "\nStart-up checks:\nmet: Runtime: CoreCLR, as the host decided\n"
                + "met: Exception port of the thread that started the host: it has one for bad access\n"
                + "met: SIGUSR1: it has a handler other than the dispatcher's\n"
                + "met: Last-resort handler at load: installed for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGABRT\n"
                + "met: Dispatcher at start: installed for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT\n"
                + "met: Signal and port ownership at start: every comparison holds\n",
            text,
            StringComparison.Ordinal);
        Assert.Contains("\nVerdict: PASS\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Faults passed to the runtime:", text, StringComparison.Ordinal);
    }

    // The words that a start-up check takes from the app, an exception's type or the crash-chaining call's
    // outcome, and the failure of an ownership check, go through the redactor with the rest.
    [Fact]
    public async Task NoPlantedPersonalDataOfAnyKindIsWrittenInTheStartupChecks()
    {
        var planted = string.Join(" ", PlantedPersonalData.Lines.Select(line => line.Line));
        var startup = new SignalGateStartup { Runtime = SignalGateRuntime.Mono, CrashChaining = planted, CrashChainingOff = false };
        var counters = s_counters with { OwnershipFailures = 1, OwnershipFirstFailure = planted };

        await _store.SaveAsync(Record(SignalGateRunStatus.Ended, counters, startup) with { Startup = startup });

        var text = Encoding.UTF8.GetString(_files.Content(File)!);
        PlantedPersonalData.AssertNoneIn(text);
        Assert.Contains("\nNOT MET: Start-up: Crash chaining: ", text, StringComparison.Ordinal);
    }

    // The text is shown as it was written, also when its counters would give another verdict.
    [Fact]
    public async Task ReadingComputesNoVerdict()
    {
        var text = Record(SignalGateRunStatus.Ended, s_counters).ToText(_redactor)
            .Replace("Unexpected faults: 0", "Unexpected faults: 7", StringComparison.Ordinal);
        _files.SetContent(File, Encoding.UTF8.GetBytes(text));

        var reading = await _store.ReadAsync(Cancel);

        Assert.Equal(text.TrimEnd('\n'), reading.Text);
        Assert.Contains("\nVerdict: PASS\n", reading.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EveryCutOfARecordIsDamaged()
    {
        var bytes = Encoding.UTF8.GetBytes(Record(SignalGateRunStatus.Ended, s_counters).ToText(_redactor));
        for (var length = 0; length < bytes.Length; length++)
        {
            _files.SetContent(File, bytes[..length]);
            Assert.Same(SignalGateRecordReading.Damaged, await _store.ReadAsync(Cancel));
        }
    }

    [Theory]
    [InlineData("format 1", "format 2")]
    [InlineData("Status: Ended", "Status: 1")]
    [InlineData("Written (UTC): 2026", "Written (UTC): then")]
    [InlineData("Written (UTC)", "Saved (UTC)")]
    public async Task ChangedRecordIsDamaged(string from, string to)
    {
        var text = Record(SignalGateRunStatus.Ended, s_counters).ToText(_redactor);
        Assert.Contains(from, text, StringComparison.Ordinal);
        _files.SetContent(File, Encoding.UTF8.GetBytes(text.Replace(from, to, StringComparison.Ordinal)));

        Assert.Same(SignalGateRecordReading.Damaged, await _store.ReadAsync(Cancel));
    }

    [Fact]
    public async Task BytesThatAreNoTextAreDamaged()
    {
        _files.SetContent(File, [0xff, 0xfe, 0x00, 0x80]);

        Assert.Same(SignalGateRecordReading.Damaged, await _store.ReadAsync(Cancel));
    }

    [Fact]
    public async Task NoFileGivesNoReading()
    {
        Assert.Same(SignalGateRecordReading.None, await _store.ReadAsync(Cancel));
        Assert.Empty(_log.Lines);
    }

    [Fact]
    public async Task DeletedRecordGivesNoReading()
    {
        await _store.SaveAsync(Record(SignalGateRunStatus.Ended, s_counters));

        _store.Delete();

        Assert.Same(SignalGateRecordReading.None, await _store.ReadAsync(Cancel));
    }

    [Fact]
    public async Task FailedReadIsLoggedWithoutItsMessage()
    {
        _files.SetContent(File, [1]);
        _files.FailReads = true;

        Assert.Same(SignalGateRecordReading.Damaged, await _store.ReadAsync(Cancel));

        var line = Assert.Single(_log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal("Reading the signal gate record failed with IOException.", line.Message);
    }

    [Fact]
    public async Task FailedWriteIsLoggedKeepsTheLastRecordAndLetsTheNextWriteThrough()
    {
        await _store.SaveAsync(Record(SignalGateRunStatus.Running, s_counters));
        var first = _files.Content(File);
        _files.FailNextWrite = true;

        await _store.SaveAsync(Record(SignalGateRunStatus.Stopped, s_counters));

        Assert.Equal(first, _files.Content(File));
        var line = Assert.Single(_log.Lines);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal("Writing the signal gate record failed with IOException.", line.Message);

        await _store.SaveAsync(Record(SignalGateRunStatus.Ended, s_counters));
        Assert.Contains("ended at its target", (await _store.ReadAsync(Cancel)).Message, StringComparison.Ordinal);
    }

    // The caller is the page's timer tick: a storage that hangs must not hold it, and the record of the
    // run's end must not be overtaken by one of the run.
    [Fact]
    public async Task SaveReturnsWhileTheStorageHangsAndTheWritesKeepTheirOrder()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _files.HoldWrites = hold;

        var running = _store.SaveAsync(Record(SignalGateRunStatus.Running, s_counters));
        var ended = _store.SaveAsync(Record(SignalGateRunStatus.Ended, s_counters));

        // The first write has started and hangs. A store that did not wait for it would start the second now.
        Assert.True(SpinWait.SpinUntil(() => _files.WriteSteps.Count > 0, TimeSpan.FromSeconds(30)));
        await Task.Delay(100, Cancel);
        Assert.Equal([$"start {File}.tmp"], _files.WriteSteps);
        Assert.False(running.IsCompleted);
        Assert.False(ended.IsCompleted);
        Assert.Null(_files.Content(File));

        hold.SetResult();
        await ended.WaitAsync(TimeSpan.FromSeconds(30), Cancel);

        Assert.True(running.IsCompletedSuccessfully);
        Assert.Equal(
            [
                $"start {File}.tmp", $"end {File}.tmp", $"replace {File}",
                $"start {File}.tmp", $"end {File}.tmp", $"replace {File}",
            ],
            _files.WriteSteps);
        Assert.Contains("ended at its target", (await _store.ReadAsync(Cancel)).Message, StringComparison.Ordinal);
    }

    private static SignalGateStartup CoreClrStartup() => new()
    {
        Runtime = SignalGateRuntime.CoreClr,
        LastResort = SignalGateStartup.RequiredLastResort,
        ThreadBadAccessPort = true,
        Sigusr1Handler = true,
    };

    private static SignalGateRecord Record(
        SignalGateRunStatus status, SignalGateCounters counters, SignalGateStartup? startup = null) => new(
        "0.1.0 (12), device test",
        "0123456789abcdef",
        s_started,
        s_started + counters.Duration,
        SignalGate.GateDuration,
        status,
        counters,
        status == SignalGateRunStatus.Running ? null : SignalGate.Evaluate(counters, SignalGate.GateDuration, startup));
}
