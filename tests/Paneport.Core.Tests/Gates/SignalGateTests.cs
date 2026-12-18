// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Gates;
using Xunit;

namespace Paneport.Core.Tests.Gates;

// S2.2.6: on synthetic counters, the verdict is PASS only when every criterion of L2 step 13
// holds; each criterion alone that fails turns it to FAIL and is named.
public sealed class SignalGateTests
{
    // What the host reports on CoreCLR when everything holds.
    private static readonly SignalGateStartup s_coreClrStartup = new()
    {
        Runtime = SignalGateRuntime.CoreClr,
        LastResort = SignalGateStartup.RequiredLastResort,
        ThreadBadAccessPort = true,
        Sigusr1Handler = true,
    };

    // A run that meets every criterion of the four-hour gate.
    private static readonly SignalGateCounters s_passing = new()
    {
        Duration = TimeSpan.FromHours(4) + TimeSpan.FromSeconds(12),
        StayedInForeground = true,
        ExceptionsThrown = 1_000_000,
        ExceptionsCaught = 1_000_000,
        NullPointerReads = 1_000_000,
        NullPointerReadsCaught = 1_000_000,
        GuestFaultsRaisedByMark = 500_000,
        GuestFaultsHandledByMark = 500_000,
        GuestFaultsRaisedByAddress = 400_000,
        GuestFaultsHandledByAddress = 400_000,
        UnexpectedFaults = 0,
        ManagedReservationFaults = 200_000,
        ReservationRoundTrips = new TimingSummary(200_000, TimeSpan.FromMicroseconds(300), TimeSpan.FromMicroseconds(900), TimeSpan.FromMicroseconds(1204)),
        ThreadControlRounds = 90_000,
        ThreadControlProgress = 5_000_000,
        OwnershipChecks = 40_000,
        RuntimeFaults = 1_000_000,
        GarbageCollections = 3_000,
        LongestHeartbeatGap = TimeSpan.FromMilliseconds(350),
        DispatcherInstalled = true,
    };

    public static TheoryData<string, SignalGateCounters> SingleFailures => new()
    {
        { "Valid run", s_passing with { StayedInForeground = false } },
        { "Duration", s_passing with { Duration = TimeSpan.FromHours(4) - TimeSpan.FromSeconds(1) } },
        { "Managed null references", s_passing with { ExceptionsCaught = 999_999 } },
        { "Managed null references", s_passing with { ExceptionsThrown = 0, ExceptionsCaught = 0 } },
        { "Reads through a null pointer", s_passing with { NullPointerReadsCaught = 999_999 } },
        { "Reads through a null pointer", s_passing with { NullPointerReads = 0, NullPointerReadsCaught = 0 } },
        { "Faults passed to the runtime", s_passing with { RuntimeFaults = 999_999 } },
        { "Faults passed to the runtime", s_passing with { RuntimeFaults = 0 } },

        // More reads than exceptions, and the other way round: the faults must match the higher count.
        {
            "Faults passed to the runtime",
            s_passing with { NullPointerReads = 1_000_001, NullPointerReadsCaught = 1_000_001 }
        },
        {
            "Faults passed to the runtime",
            s_passing with { ExceptionsThrown = 1_000_001, ExceptionsCaught = 1_000_001 }
        },
        { "Guest faults by mark", s_passing with { GuestFaultsHandledByMark = 499_999 } },
        { "Guest faults by mark", s_passing with { GuestFaultsRaisedByMark = 0, GuestFaultsHandledByMark = 0 } },
        { "Guest faults by address", s_passing with { GuestFaultsHandledByAddress = 399_999 } },
        { "Guest faults by address", s_passing with { GuestFaultsRaisedByAddress = 0, GuestFaultsHandledByAddress = 0 } },
        { "Faults of managed threads in the reservation", s_passing with { ManagedReservationFaults = 0 } },
        { "Unexpected faults", s_passing with { UnexpectedFaults = 1 } },
        { "Thread control", s_passing with { ThreadControlRounds = 0 } },
        { "Thread control", s_passing with { ThreadControlFailures = 1 } },
        { "Thread control", s_passing with { ThreadControlProgress = 0 } },
        { "Ownership checks", s_passing with { OwnershipChecks = 0 } },
        { "Ownership checks", s_passing with { OwnershipFailures = 1, OwnershipFirstFailure = "SIGSEGV" } },
        { "Garbage collections", s_passing with { GarbageCollections = 0 } },
        { "Longest heartbeat gap", s_passing with { LongestHeartbeatGap = SignalGate.HangThreshold } },
        { "Dispatcher installed", s_passing with { DispatcherInstalled = false } },
    };

    [Fact]
    public void ARunThatMeetsEveryCriterionPasses()
    {
        var result = SignalGate.Evaluate(s_passing, SignalGate.GateDuration);

        Assert.True(result.Passed);
        Assert.Equal("PASS", result.Verdict);
        Assert.All(result.Criteria, criterion => Assert.True(criterion.Met, criterion.Name));
        Assert.Equal(
            [
                "Valid run", "Duration", "Managed null references", "Reads through a null pointer",
                "Faults passed to the runtime", "Guest faults by mark", "Guest faults by address",
                "Faults of managed threads in the reservation", "Unexpected faults", "Thread control",
                "Ownership checks", "Garbage collections", "Longest heartbeat gap", "Dispatcher installed",
            ],
            result.Criteria.Select(criterion => criterion.Name));
    }

    [Theory]
    [MemberData(nameof(SingleFailures))]
    public void ARunThatMissesOneCriterionFailsOnIt(string criterion, SignalGateCounters counters)
    {
        var result = SignalGate.Evaluate(counters, SignalGate.GateDuration);

        Assert.False(result.Passed);
        Assert.Equal("FAIL", result.Verdict);
        Assert.Equal(criterion, Assert.Single(result.Criteria, item => !item.Met).Name);
    }

    // S10.1.5: CoreCLR resolves every managed fault through its own port, so the dispatcher passes
    // none to the runtime's handler. The criterion stays on Mono and is gone on CoreCLR.
    [Fact]
    public void ACoreClrRunThatPassedNoFaultToTheRuntimePasses()
    {
        var counters = s_passing with { Runtime = SignalGateRuntime.CoreClr, RuntimeFaults = 0 };

        var result = SignalGate.Evaluate(counters, SignalGate.GateDuration, s_coreClrStartup);

        Assert.True(result.Passed, string.Join("; ", result.Criteria.Where(item => !item.Met).Select(item => item.Name)));
        Assert.DoesNotContain(result.Criteria, criterion => criterion.Name == "Faults passed to the runtime");
        Assert.Contains(result.Criteria, criterion => criterion.Name == "Faults of managed threads in the reservation");
    }

    [Fact]
    public void AMonoRunThatPassedNoFaultToTheRuntimeStillFails()
    {
        var counters = s_passing with { Runtime = SignalGateRuntime.Mono, RuntimeFaults = 0 };

        var result = SignalGate.Evaluate(counters, SignalGate.GateDuration);

        Assert.Equal("Faults passed to the runtime", Assert.Single(result.Criteria, item => !item.Met).Name);
    }

    [Fact]
    public void ACoreClrRunStillFailsOnTheCriteriaThatHoldOnBothRuntimes()
    {
        var counters = s_passing with { Runtime = SignalGateRuntime.CoreClr, RuntimeFaults = 0, UnexpectedFaults = 1 };

        var result = SignalGate.Evaluate(counters, SignalGate.GateDuration, s_coreClrStartup);

        Assert.Equal("Unexpected faults", Assert.Single(result.Criteria, item => !item.Met).Name);
    }

    public static TheoryData<string, SignalGateStartup> StartupFailures => new()
    {
        { "Start-up: Exception port of the thread that started the host", s_coreClrStartup with { ThreadBadAccessPort = false } },
        { "Start-up: SIGUSR1", s_coreClrStartup with { Sigusr1Handler = false } },
        {
            "Start-up: Last-resort handler at load",
            s_coreClrStartup with { LastResort = ["SIGSEGV", "SIGBUS", "SIGILL", "SIGFPE"] }
        },
        { "Start-up: Dispatcher at start", s_coreClrStartup with { ReplacedSignal = 10 } },
        { "Start-up: Signal and port ownership at start", s_coreClrStartup with { OwnershipFailure = 1000 } },
        { "Start-up: Start-up facts", s_coreClrStartup with { FactsNotRead = "EntryPointNotFoundException" } },
    };

    [Theory]
    [MemberData(nameof(StartupFailures))]
    public void AStartupCheckThatFailsFailsTheRun(string criterion, SignalGateStartup startup)
    {
        var counters = s_passing with { Runtime = SignalGateRuntime.CoreClr, RuntimeFaults = 0 };

        var result = SignalGate.Evaluate(counters, SignalGate.GateDuration, startup);

        Assert.False(result.Passed);
        Assert.Equal(criterion, Assert.Single(result.Criteria, item => !item.Met).Name);
    }

    [Fact]
    public void AMonoRunNeedsTheCrashChainingCallAndNoCoreClrFacts()
    {
        var startup = new SignalGateStartup { Runtime = SignalGateRuntime.Mono, CrashChaining = "Off", CrashChainingOff = true };

        Assert.True(SignalGate.Evaluate(s_passing, SignalGate.GateDuration, startup).Passed);

        var notCalled = SignalGate.Evaluate(
            s_passing, SignalGate.GateDuration, startup with { CrashChaining = null, CrashChainingOff = false });
        Assert.Equal("Start-up: Crash chaining", Assert.Single(notCalled.Criteria, item => !item.Met).Name);
        Assert.Equal(
            ["Runtime", "Crash chaining", "Dispatcher at start", "Signal and port ownership at start"],
            startup.Checks().Select(check => check.Name));
    }

    [Fact]
    public void ARunWhoseRuntimeDiffersFromTheHostsFacts()
    {
        var result = SignalGate.Evaluate(s_passing, SignalGate.GateDuration, s_coreClrStartup);

        Assert.Equal("Start-up: Runtime of the run", Assert.Single(result.Criteria, item => !item.Met).Name);
    }

    [Fact]
    public void ComparisonsAreNamedForTheEvidence()
    {
        Assert.Equal("SIGBUS", SignalGateStartup.ComparisonName(10));
        Assert.Equal("the exception port of the thread that started the host", SignalGateStartup.ComparisonName(1000));
        Assert.Equal("the task's exception ports", SignalGateStartup.ComparisonName(1001));
        Assert.Equal("the check could not run", SignalGateStartup.ComparisonName(SignalGateStartup.CouldNotRun));
        Assert.Equal("signal 99", SignalGateStartup.ComparisonName(99));
    }

    [Fact]
    public void TimingsAreSummarizedToTheWidthOfABucket()
    {
        var histogram = new TimingHistogram();
        Assert.Same(TimingSummary.None, histogram.Summarize());
        Assert.Equal("none", TimingSummary.None.Text());

        for (var microseconds = 1; microseconds <= 1000; microseconds++)
        {
            histogram.Add(TimeSpan.FromMicroseconds(microseconds));
        }

        histogram.Add(TimeSpan.FromMilliseconds(250));
        var summary = histogram.Summarize();

        Assert.Equal(1001, summary.Samples);
        Assert.Equal(TimeSpan.FromMilliseconds(250), summary.Longest);
        Assert.InRange(summary.Median.TotalMicroseconds, 500, 500 * 1.1);
        Assert.InRange(summary.Percentile99.TotalMicroseconds, 990, 990 * 1.1);
        Assert.StartsWith("1,001 samples, median ", summary.Text(), StringComparison.Ordinal);
        Assert.EndsWith(", longest 250,000 us", summary.Text(), StringComparison.Ordinal);
    }

    [Fact]
    public void ATimingNeverExceedsTheLongestOneSeen()
    {
        var histogram = new TimingHistogram();
        histogram.Add(TimeSpan.FromMicroseconds(1000));

        var summary = histogram.Summarize();

        Assert.Equal(TimeSpan.FromMicroseconds(1000), summary.Median);
        Assert.Equal(TimeSpan.FromMicroseconds(1000), summary.Percentile99);
    }

    [Fact]
    public void TimingsAddedFromManyThreadsAreAllCounted()
    {
        var histogram = new TimingHistogram();

        Parallel.For(0, 8, _ =>
        {
            for (var index = 0; index < 10_000; index++)
            {
                histogram.Add(TimeSpan.FromMicroseconds(index % 500));
            }
        });

        Assert.Equal(80_000, histogram.Summarize().Samples);
    }

    [Fact]
    public void TheRequiredDurationIsTheCallers()
    {
        var shortRun = s_passing with { Duration = TimeSpan.FromMinutes(10) };

        Assert.True(SignalGate.Evaluate(shortRun, SignalGate.ShortDuration).Passed);
        Assert.False(SignalGate.Evaluate(shortRun, SignalGate.GateDuration).Passed);
    }

    [Fact]
    public void TheResultScreenShowsWhatTheRunObserved()
    {
        var criteria = SignalGate.Evaluate(s_passing, SignalGate.GateDuration).Criteria;

        Assert.Equal("4:00:12 of at least 4:00:00", criteria.Single(item => item.Name == "Duration").Observed);
        Assert.Equal(
            "1,000,000 thrown, 1,000,000 caught",
            criteria.Single(item => item.Name == "Managed null references").Observed);
        Assert.Equal(
            "1,000,000 made, 1,000,000 caught",
            criteria.Single(item => item.Name == "Reads through a null pointer").Observed);
        Assert.Equal(
            "1,000,000 passed, 1,000,000 thrown, 1,000,000 reads made",
            criteria.Single(item => item.Name == "Faults passed to the runtime").Observed);
        Assert.Equal(
            "0.350 s, below 2 s to pass",
            criteria.Single(item => item.Name == "Longest heartbeat gap").Observed);
        Assert.Equal("26:03:04", SignalGate.Clock(new TimeSpan(1, 2, 3, 4)));
    }
}
