// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Xunit;

namespace Paneport.Interop.Tests;

// The bindings of the signal dispatcher's test exports (M2.2), against the host test library,
// which pp_init gave the dispatcher. The harness runs without threads here: the CTest suite
// plants its faults (tests/native/test_signal_harness.c), and this test checks that the calls
// and the counters cross the interface.
public sealed class SignalBindingTests
{
    [Fact]
    public void TheDispatcherIsInstalledForEverySignal()
    {
        Assert.Equal(0, HostTestExports.CheckSignalsInstalled());
    }

    // Version 1.17: the ownership check holds in the test host, and its facts cross the interface;
    // InterplayTests.cs reads what they say.
    [Fact]
    public void TheOwnershipCheckPassesAndItsFactsCrossTheInterface()
    {
        Assert.Equal(0, HostTestExports.CheckSignalOwnership());
        Assert.Equal(HostStartupFacts.CoreClr, HostTestExports.ReadStartupFacts() & HostStartupFacts.CoreClr);
    }

    // Version 1.18: the thread control loop starts, makes rounds without a failed call, refuses a second
    // start and bad values, and stops; its workers count while it runs.
    [Fact]
    public void TheThreadControlLoopStartsRunsAndStops()
    {
        HostTestExports.StartThreadControlLoop(2, 1000);
        try
        {
            var busy = Assert.Throws<HostException>(() => HostTestExports.StartThreadControlLoop(2, 1000));
            Assert.Equal(HostStatus.Busy, busy.Status);

            var deadline = Environment.TickCount64 + 30_000;
            while (HostTestExports.ReadThreadControlLoop().Rounds < 3 && Environment.TickCount64 < deadline)
            {
                Thread.Sleep(5);
            }
        }
        finally
        {
            HostTestExports.StopThreadControlLoop();
        }

        var counters = HostTestExports.ReadThreadControlLoop();
        Assert.True(counters.Rounds >= 3);
        Assert.Equal(0UL, counters.Failures);
        Assert.True(counters.Progress > 0);
        foreach (var workers in new uint[] { 0, 17 })
        {
            var wrong = Assert.Throws<HostException>(() => HostTestExports.StartThreadControlLoop(workers, 1000));
            Assert.Equal(HostStatus.InvalidArgument, wrong.Status);
        }
    }

    [Fact]
    public void APlantedFaultRefusesWhatItCannotDo()
    {
        // The reservation exists only while the stress harness runs.
        var notRunning = Assert.Throws<HostException>(() => HostTestExports.PlantFault(HostFaultKind.InReservation));
        Assert.Equal(HostStatus.NotInitialized, notRunning.Status);
        var unknown = Assert.Throws<HostException>(() => HostTestExports.PlantFault((HostFaultKind)9));
        Assert.Equal(HostStatus.InvalidArgument, unknown.Status);

        HostTestExports.StartSignalHarness(0, 0, 1000);
        try
        {
            HostTestExports.PlantFault(HostFaultKind.InReservation);
            Assert.Equal(1UL, HostTestExports.ReadSignalHarness().GuestFaultsHandledByAddress);
        }
        finally
        {
            HostTestExports.StopSignalHarness();
        }
    }

    [Fact]
    public void TheHarnessStartsStopsAndReportsItsCounters()
    {
        HostTestExports.StartSignalHarness(0, 0, 1000);
        try
        {
            var running = HostTestExports.ReadSignalHarness();
            Assert.True(running.Running);
            Assert.Equal(0UL, running.GuestFaultsRaisedByMark);
            Assert.Equal(0UL, running.UnexpectedFaults);

            var again = Assert.Throws<HostException>(() => HostTestExports.StartSignalHarness(0, 0, 1000));
            Assert.Equal(HostStatus.Busy, again.Status);
        }
        finally
        {
            HostTestExports.StopSignalHarness();
        }

        Assert.False(HostTestExports.ReadSignalHarness().Running);
        var wrong = Assert.Throws<HostException>(() => HostTestExports.StartSignalHarness(17, 0, 1000));
        Assert.Equal(HostStatus.InvalidArgument, wrong.Status);
    }
}
