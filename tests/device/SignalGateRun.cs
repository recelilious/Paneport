// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Runtime.CompilerServices;
using Paneport.Core.Gates;
using Paneport.Interop;

namespace Paneport.DeviceTest;

// One run of the signal gate (L2 steps 12 and 13, docs/design/signals.md section 9): the host's
// native stress harness, a managed null-reference loop that also reads through a null pointer, a
// thread that keeps the garbage collector busy and a heartbeat, from Start until Stop. S10.1.5 adds the
// scenarios of the interplay suite that this test lacked (docs/design/coreclr-signals.md section 14): a
// managed thread that faults inside the harness's guest reservation through a host call, the host's
// thread control loop over guest threads, the ownership check of signals and exception ports, and, on
// CoreCLR, forced collections of every generation with their pause and suspension times. Events and log
// lines are not posted: the app's own handlers carry them, and the host already ends a test build whose
// callback runs on the wrong thread. Start, Stop and MarkLeftForeground run on the UI thread;
// Snapshot runs on any thread.
internal sealed class SignalGateRun
{
    // The harness's threads, and each one's pause between two faults.
    private const uint MarkedThreads = 4;
    private const uint UnmarkedThreads = 4;
    private const uint PauseMicroseconds = 200;

    // The thread control loop's worker threads, which it suspends, reads, writes and resumes in turn.
    private const uint ControlledThreads = 4;

    // How long the ownership check waits between two runs.
    private static readonly TimeSpan s_ownershipInterval = TimeSpan.FromMilliseconds(100);

    // The loop throws this many null-reference exceptions, and makes as many reads through a null
    // pointer, between two pauses of a millisecond.
    private const int ExceptionsPerPause = 64;

    // Where the reads through a null pointer read: where Mono keeps the length of a string. Any address
    // below the first page faults on CoreCLR too.
    private const int NullPointerOffset = 16;

    // The pressure thread allocates blocks of this size, one per millisecond, keeps the last ones
    // alive so that some survive a collection, and asks for a full collection every so often.
    private const int BlockSize = 64 * 1024;
    private const int KeptBlocks = 16;
    private const int BlocksPerFullCollection = 5000;

    // On CoreCLR the pressure thread also forces a collection of generation 0, 1 and 2 in turn this
    // often, and times it (open question 8 of docs/design/coreclr-signals.md).
    private const int BlocksPerTimedCollection = 500;

    private static readonly TimeSpan s_heartbeatInterval = TimeSpan.FromMilliseconds(100);

    private readonly HeartbeatMonitor _heartbeat;
    private readonly Stopwatch _clock = new();
    private readonly List<Thread> _threads = [];
    private readonly long _collectionsAtStart;
    private readonly ulong _runtimeFaultsAtStart;
    private readonly SignalGateRuntime _runtime;
    private readonly TimingHistogram _roundTrips = new();
    private readonly TimingHistogram _pauses = new();
    private readonly TimingHistogram _suspensions = new();
    private ulong _controlProgressAtStart;
    private volatile bool _stopping;
    private volatile bool _leftForeground;
    private long _thrown;
    private long _caught;
    private long _nullPointerReads;
    private long _nullPointerReadsCaught;
    private long _reservationFaults;
    private long _ownershipChecks;
    private long _ownershipFailures;
    private int _ownershipFirstFailure;
    private volatile SignalGateCounters? _final;

    public SignalGateRun(TimeSpan target, SignalGateRuntime runtime, TimeProvider time)
    {
        Target = target;
        _runtime = runtime;
        _heartbeat = new HeartbeatMonitor(time);
        _collectionsAtStart = Collections();
        _runtimeFaultsAtStart = HostTestExports.ReadSignalHarness().RuntimeFaults;
    }

    // How long the run must last to pass.
    public TimeSpan Target { get; }

    public TimeSpan Elapsed => _clock.Elapsed;

    public bool Finished => _final is not null;

    public void Start()
    {
        HostTestExports.StartSignalHarness(MarkedThreads, UnmarkedThreads, PauseMicroseconds);
        try
        {
            HostTestExports.StartThreadControlLoop(ControlledThreads, PauseMicroseconds);
        }
        catch
        {
            HostTestExports.StopSignalHarness();
            throw;
        }

        _controlProgressAtStart = HostTestExports.ReadThreadControlLoop().Progress;
        _clock.Start();
        StartThread("Signal gate: null references", ThrowNullReferences);
        StartThread("Signal gate: reservation faults", FaultInReservation);
        StartThread("Signal gate: ownership", CheckOwnership);
        StartThread("Signal gate: garbage", MakeGarbage);
        StartThread("Signal gate: heartbeat", Beat);
    }

    // The app left the foreground, which makes the run invalid (L2 step 13).
    public void MarkLeftForeground() => _leftForeground = true;

    // Ends the run and keeps its final counters. The heartbeat's gap is read before its thread
    // ends, so that the end of the run does not count as a gap.
    public SignalGateCounters Stop()
    {
        if (_final is { } final)
        {
            return final;
        }

        var gap = _heartbeat.LongestGap;
        _stopping = true;
        foreach (var thread in _threads)
        {
            thread.Join();
        }

        HostTestExports.StopSignalHarness();
        HostTestExports.StopThreadControlLoop();
        _clock.Stop();
        var counters = Read(gap);
        _final = counters;
        return counters;
    }

    public SignalGateCounters Snapshot() => _final ?? Read(_heartbeat.LongestGap);

    private SignalGateCounters Read(TimeSpan longestGap)
    {
        var native = HostTestExports.ReadSignalHarness();
        var control = HostTestExports.ReadThreadControlLoop();
        var reservationFaults = (ulong)Interlocked.Read(ref _reservationFaults);
        var firstFailure = Volatile.Read(ref _ownershipFirstFailure);
        return new SignalGateCounters
        {
            Runtime = _runtime,
            Duration = _clock.Elapsed,
            StayedInForeground = !_leftForeground,
            ExceptionsThrown = (ulong)Interlocked.Read(ref _thrown),
            ExceptionsCaught = (ulong)Interlocked.Read(ref _caught),
            NullPointerReads = (ulong)Interlocked.Read(ref _nullPointerReads),
            NullPointerReadsCaught = (ulong)Interlocked.Read(ref _nullPointerReadsCaught),
            GuestFaultsRaisedByMark = native.GuestFaultsRaisedByMark,
            GuestFaultsHandledByMark = native.GuestFaultsHandledByMark,
            GuestFaultsRaisedByAddress = native.GuestFaultsRaisedByAddress + reservationFaults,
            GuestFaultsHandledByAddress = native.GuestFaultsHandledByAddress,
            UnexpectedFaults = native.UnexpectedFaults,
            RuntimeFaults = native.RuntimeFaults - _runtimeFaultsAtStart,
            GarbageCollections = Collections() - _collectionsAtStart,
            LongestHeartbeatGap = longestGap,
            DispatcherInstalled = HostTestExports.CheckSignalsInstalled() == 0,
            ManagedReservationFaults = reservationFaults,
            ReservationRoundTrips = _roundTrips.Summarize(),
            ThreadControlRounds = control.Rounds,
            ThreadControlFailures = control.Failures,
            ThreadControlProgress = control.Progress - _controlProgressAtStart,
            OwnershipChecks = (ulong)Interlocked.Read(ref _ownershipChecks),
            OwnershipFailures = (ulong)Interlocked.Read(ref _ownershipFailures),
            OwnershipFirstFailure = firstFailure == 0 ? string.Empty : SignalGateStartup.ComparisonName(firstFailure),
            CollectionPauses = _pauses.Summarize(),
            CollectionSuspensions = _suspensions.Summarize(),
        };
    }

    private void StartThread(string name, ThreadStart work)
    {
        var thread = new Thread(work) { IsBackground = true, Name = name };
        _threads.Add(thread);
        thread.Start();
    }

    // Throws a few null-reference exceptions on the calling thread, each with its read through a
    // null pointer. The page calls it on the main thread once a second, because the main thread is
    // the one whose faults the dispatcher handles on its alternate stack (docs/design/signals.md
    // section 7).
    public void ThrowOnCallingThread(int count)
    {
        for (var index = 0; index < count && !_stopping; index++)
        {
            ThrowOne();
            ReadThroughNullPointer();
        }
    }

    private void ThrowNullReferences()
    {
        var round = 0;
        while (!_stopping)
        {
            ThrowOne();
            ReadThroughNullPointer();
            if (++round % ExceptionsPerPause == 0)
            {
                Thread.Sleep(1);
            }
        }
    }

    // Reads the length of a string through a reference that is always null. In the device's build
    // the compiled code checks for null and throws, without a fault (docs/design/signals.md
    // section 5).
    private void ThrowOne()
    {
        Interlocked.Increment(ref _thrown);
        try
        {
            _ = Nothing()!.Length;
        }
        catch (NullReferenceException)
        {
            Interlocked.Increment(ref _caught);
        }
    }

    // The managed fault of the gate, one for each exception of the loop: the dispatcher passes it to
    // the runtime: Mono's handler turns it into a NullReferenceException (docs/design/signals.md
    // section 5), and on CoreCLR the runtime's own exception port does (coreclr-signals.md section 8).
    private void ReadThroughNullPointer()
    {
        Interlocked.Increment(ref _nullPointerReads);
        try
        {
            _ = ManagedFault.ReadThroughNull(NullPointerOffset);
        }
        catch (NullReferenceException)
        {
            Interlocked.Increment(ref _nullPointerReadsCaught);
        }
    }

    // A managed thread faults inside the harness's reservation through a host call. On CoreCLR the
    // runtime holds the thread's exception port, so the fault makes a round trip through it before the
    // dispatcher sees it (open question 2 of docs/design/coreclr-signals.md); each call is timed. The
    // guest path handles it and the call returns. The count is made after the return, so that a count
    // that the page reads is never ahead of the handler's.
    private void FaultInReservation()
    {
        while (!_stopping)
        {
            var start = Stopwatch.GetTimestamp();
            HostTestExports.PlantFault(HostFaultKind.InReservation);
            _roundTrips.Add(Stopwatch.GetElapsedTime(start));
            Interlocked.Increment(ref _reservationFaults);
            Thread.Sleep(1);
        }
    }

    // The check of who owns each signal and port, throughout the run (C-0005 section 4). A failure is
    // counted and the first one named, and the run goes on, so that the record shows how often it failed.
    private void CheckOwnership()
    {
        while (!_stopping)
        {
            int comparison;
            try
            {
                comparison = HostTestExports.CheckSignalOwnership();
            }
            catch (HostException)
            {
                comparison = SignalGateStartup.CouldNotRun;
            }

            Interlocked.Increment(ref _ownershipChecks);
            if (comparison != 0)
            {
                Interlocked.Increment(ref _ownershipFailures);
                Interlocked.CompareExchange(ref _ownershipFirstFailure, comparison, 0);
            }

            Thread.Sleep(s_ownershipInterval);
        }
    }

    // Always null; the compiler cannot see through it, because it is never inlined.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string? Nothing() => null;

    // The collections so far. On Mono, generation 0 counts the nursery collections and generation 1,
    // the highest, the full ones that the pressure thread forces, so neither alone counts them all. On
    // CoreCLR a collection of a generation counts in every lower one too, so generation 0 counts all
    // three, and adding generation 1 would count twice.
    private long Collections() => _runtime == SignalGateRuntime.CoreClr
        ? GC.CollectionCount(0)
        : (long)GC.CollectionCount(0) + GC.CollectionCount(1);

    private void MakeGarbage()
    {
        var kept = new byte[KeptBlocks][];
        var round = 0;
        while (!_stopping)
        {
            kept[round % KeptBlocks] = new byte[BlockSize];
            round++;
            if (round % BlocksPerFullCollection == 0)
            {
                Collect(GC.MaxGeneration);
            }
            else if (_runtime == SignalGateRuntime.CoreClr && round % BlocksPerTimedCollection == 0)
            {
                Collect(round / BlocksPerTimedCollection % (GC.MaxGeneration + 1));
            }

            Thread.Sleep(1);
        }
    }

    // Forces a collection. On CoreCLR it also times it: the pause is the growth of the runtime's total
    // pause time, and the suspension time is what the call took beyond it, which includes the restart
    // after the suspension, as in the interplay suite (the runtime has no call for the suspension
    // alone). Mono reports no pause time, so it measures nothing.
    private void Collect(int generation)
    {
        if (_runtime != SignalGateRuntime.CoreClr)
        {
            GC.Collect(generation, GCCollectionMode.Forced, blocking: true);
            return;
        }

        var before = GC.GetTotalPauseDuration();
        var start = Stopwatch.GetTimestamp();
        GC.Collect(generation, GCCollectionMode.Forced, blocking: true);
        var call = Stopwatch.GetElapsedTime(start);
        var pause = GC.GetTotalPauseDuration() - before;
        _pauses.Add(pause);
        _suspensions.Add(call > pause ? call - pause : TimeSpan.Zero);
    }

    private void Beat()
    {
        while (!_stopping)
        {
            _heartbeat.Beat();
            Thread.Sleep(s_heartbeatInterval);
        }
    }
}
