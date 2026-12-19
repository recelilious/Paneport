// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;

namespace Paneport.Interop.Tests;

// The interplay suite of S10.1.4 (docs/design/coreclr-signals.md sections 14 and 15): the .NET
// runtime's signals and Mach exception ports beside the signal dispatcher, in one process that
// runs CoreCLR, as the device does. Scenarios 1, 2, 4, 5, 6 and 7 of the L10 brief run at the
// same time for a number of seconds, PANEPORT_INTERPLAY_SECONDS (5 by default); the script
// eng/run-signal-interplay.sh sets it to minutes. Scenario 8, a native fault that ends a
// process, is in InterplayChildTests.cs, and scenario 3, the probe route of the JIT pool, is
// not covered: the pool request happens once per process, and JitBindingTests drives it.
public sealed class InterplayTests(HostFixture host)
{
    private const string SecondsVariable = "PANEPORT_INTERPLAY_SECONDS";
    private const string SummaryVariable = "PANEPORT_INTERPLAY_SUMMARY";
    private const string RuntimeVariable = "PANEPORT_INTERPLAY_EXPECT_RUNTIME";
    private const int DefaultSeconds = 5;
    private const int WaitMilliseconds = 30_000;

    // The hang threshold on macOS, the device's (docs/design/coreclr-signals.md section 13,
    // signals.md section 9): the longest gap between two beats of the heartbeat thread must stay below it.
    private const int HangThresholdMilliseconds = 2000;

    private const int HeartbeatMilliseconds = 10;

    // The kind of the events that the suite posts, and the text of the log lines, among the
    // host's own.
    private const uint EventKind = 0x494E54;
    private const string LogPrefix = "interplay line ";

    // The most posts that wait for delivery, below the capacities of the queues (256 and 512),
    // so that the host drops nothing and the counts can be compared.
    private const long InFlightLimit = 64;

    private const int ManagedFaultThreads = 2;
    private const int MarkedThreads = 4;
    private const int UnmarkedThreads = 4;
    private const int SuspendedThreads = 4;

    [Fact]
    public void TheHostDecidesThatItsRuntimeIsCoreClr()
    {
        var facts = HostTestExports.ReadStartupFacts();

        // The test process runs CoreCLR. A host that counts it as Mono runs on the wrong rules
        // (docs/design/signals.md section 15), so this run fails.
        Assert.True((facts & HostStartupFacts.CoreClr) != 0, $"The start-up facts lack CoreClr: {facts}.");

        // The runtime took SIGUSR1 for its activations before the host started, and the thread that
        // started the host is one that the runtime registered, so it has the runtime's port.
        Assert.True((facts & HostStartupFacts.Sigusr1Handler) != 0, $"The start-up facts lack Sigusr1Handler: {facts}.");
        Assert.True(
            (facts & HostStartupFacts.ThreadBadAccessPort) != 0,
            $"The start-up facts lack ThreadBadAccessPort: {facts}.");
    }

    [Fact]
    public void TheOwnershipCheckPassesWhileTheRuntimeRuns()
    {
        Assert.Equal(0, HostTestExports.CheckSignalOwnership());

        // The managed threads the runtime started since, and a collection, change none of it.
        var worker = new Thread(() => GC.Collect()) { IsBackground = true };
        worker.Start();
        worker.Join();
        Assert.Equal(0, HostTestExports.CheckSignalOwnership());
    }

    [Fact]
    public void TheScenariosRunAtTheSameTime()
    {
        var duration = TimeSpan.FromSeconds(ReadSeconds());
        CheckExpectedRuntime();

        using var run = new Run();
        var summary = run.Execute(host, duration);

        WriteSummary(summary);
        Assert.True(run.Failures.IsEmpty, string.Join(Environment.NewLine, run.Failures));
    }

    private static int ReadSeconds()
    {
        var text = Environment.GetEnvironmentVariable(SecondsVariable);
        return string.IsNullOrEmpty(text)
            ? DefaultSeconds
            : int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
    }

    // The 60-minute run names the major version of .NET that it must run on
    // (docs/design/coreclr-signals.md section 14). The test application targets net11.0, as the app
    // does since M10.2, so the script's DOTNET_ROLL_FORWARD matters only for a run on a newer runtime;
    // a run that got another major version fails here.
    private static void CheckExpectedRuntime()
    {
        var expected = Environment.GetEnvironmentVariable(RuntimeVariable);
        if (!string.IsNullOrEmpty(expected))
        {
            Assert.Equal(
                int.Parse(expected, NumberStyles.None, CultureInfo.InvariantCulture),
                Environment.Version.Major);
        }
    }

    private static void WriteSummary(string summary)
    {
        TestContext.Current.SendDiagnosticMessage(summary);
        var path = Environment.GetEnvironmentVariable(SummaryVariable);
        if (!string.IsNullOrEmpty(path))
        {
            File.WriteAllText(path, summary);
        }
    }

    // One run of the scenarios: its threads, its counts, and what it found wrong.
    private sealed class Run : IDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly ConcurrentDictionary<int, bool> _eventThreads = new();
        private readonly ConcurrentDictionary<int, bool> _logThreads = new();
        private readonly ConcurrentQueue<TimeSpan> _roundTrips = new();
        private readonly ConcurrentQueue<TimeSpan> _pauses = new();
        private readonly ConcurrentQueue<TimeSpan> _suspensions = new();
        private long _nullFaults;
        private long _roundTripFaults;
        private long _collections;
        private long _eventsPosted;
        private long _eventsDelivered;
        private long _logsPosted;
        private long _logsDelivered;
        private long _ownershipChecks;
        private long _longestGapTicks;
        private long _beats;

        public ConcurrentQueue<string> Failures { get; } = new();

        public string Execute(HostFixture host, TimeSpan duration)
        {
            NativeHost.SetCallbackFailureHandler(exception => Fail($"A managed callback threw: {exception}"));
            host.Main.Run(() =>
            {
                NativeHost.SetEventHandler(hostEvent => CountDelivery(hostEvent));
                NativeHost.SetLogHandler(line => CountLine(line));
            });

            var threads = new List<Thread>();
            Counters before;
            Counters after;
            try
            {
                HostTestExports.StartSignalHarness(MarkedThreads, UnmarkedThreads, 200);
                HostTestExports.StartThreadControlLoop(SuspendedThreads, 200);
                before = ReadCounters();

                for (var index = 0; index < ManagedFaultThreads; index++)
                {
                    var offset = 4 + (index * 4088);
                    threads.Add(Start("null reads", () => FaultThroughNull(offset)));
                }

                threads.Add(Start("reservation faults", FaultInReservation));
                threads.Add(Start("collections", Collect));
                threads.Add(Start("events", PostEvents));
                threads.Add(Start("log lines", PostLogLines));
                threads.Add(Start("ownership checks", CheckOwnership));
                threads.Add(Start("heartbeat", Heartbeat));

                _stop.CancelAfter(duration);
                _stop.Token.WaitHandle.WaitOne();
                foreach (var thread in threads)
                {
                    thread.Join();
                }

                // Stopping the loops ends their threads, so the counts are final once it returns.
                HostTestExports.StopSignalHarness();
                HostTestExports.StopThreadControlLoop();
                after = ReadCounters();
            }
            finally
            {
                HostTestExports.StopSignalHarness();
                HostTestExports.StopThreadControlLoop();
                WaitForDeliveries();
                host.Main.Run(() =>
                {
                    NativeHost.SetEventHandler(null);
                    NativeHost.SetLogHandler(null);
                });
                NativeHost.SetCallbackFailureHandler(null);
            }

            Judge(before, after);
            return Summarize(duration, after);
        }

        public void Dispose() => _stop.Dispose();

        private Thread Start(string name, Action body)
        {
            var thread = new Thread(() =>
            {
                try
                {
                    body();
                }
                catch (Exception exception)
                {
                    Fail($"The thread for {name} failed: {exception}");
                    _stop.Cancel();
                }
            })
            {
                Name = "Interplay " + name,
                IsBackground = true,
            };
            thread.Start();
            return thread;
        }

        private void Fail(string message) => Failures.Enqueue(message);

        // The pass criterion of the brief: a thread that does nothing but sleep and note the time. A
        // stall of every managed thread, such as a collection that waits for a faulting thread, shows
        // as one long gap between its beats.
        private void Heartbeat()
        {
            var last = Stopwatch.GetTimestamp();
            while (!_stop.IsCancellationRequested)
            {
                Thread.Sleep(HeartbeatMilliseconds);
                var now = Stopwatch.GetTimestamp();
                var gap = now - last;
                last = now;
                Interlocked.Increment(ref _beats);
                if (gap > Volatile.Read(ref _longestGapTicks))
                {
                    Volatile.Write(ref _longestGapTicks, gap);
                }
            }
        }

        // Scenario 1: managed threads dereference null in a loop and catch every exception.
        private void FaultThroughNull(int offset)
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    _ = ManagedFault.ReadThroughNull(offset);
                    Fail("A read through null returned.");
                    return;
                }
                catch (NullReferenceException)
                {
                    Interlocked.Increment(ref _nullFaults);
                }
            }
        }

        // The brief's addition to scenario 2: a managed thread faults inside a registered guest
        // reservation through a host call. The runtime holds the thread's exception port, so the
        // fault makes a round trip before the dispatcher sees it; each call is timed.
        private void FaultInReservation()
        {
            while (!_stop.IsCancellationRequested)
            {
                var start = Stopwatch.GetTimestamp();
                HostTestExports.PlantFault(HostFaultKind.InReservation);
                _roundTrips.Enqueue(Stopwatch.GetElapsedTime(start));
                Interlocked.Increment(ref _roundTripFaults);
                Thread.Sleep(1);
            }
        }

        // Scenario 4: one thread allocates and forces collections throughout, so that the runtime
        // keeps suspending the managed threads and reading the registers of every thread.
        private void Collect()
        {
            var keep = new List<byte[]>();
            var round = 0;
            while (!_stop.IsCancellationRequested)
            {
                keep.Add(new byte[64 * 1024]);
                if (keep.Count > 32)
                {
                    keep.Clear();
                }

                round++;
                if (round % 8 == 0)
                {
                    var before = GC.GetTotalPauseDuration();
                    var start = Stopwatch.GetTimestamp();
                    GC.Collect(round % 24 == 0 ? 2 : round % 16 == 0 ? 1 : 0, GCCollectionMode.Forced, blocking: true);
                    var call = Stopwatch.GetElapsedTime(start);
                    var pause = GC.GetTotalPauseDuration() - before;
                    _pauses.Enqueue(pause);

                    // The runtime has no call for the time that a collection waits to suspend the
                    // threads, so the suspension time is what the call took beyond the pause: the
                    // suspension, and the restart after it (open question 8 of coreclr-signals.md).
                    _suspensions.Enqueue(call > pause ? call - pause : TimeSpan.Zero);
                    Interlocked.Increment(ref _collections);
                }
            }
        }

        // Scenario 6, events: the host event thread delivers them to a managed callback.
        private void PostEvents()
        {
            while (!_stop.IsCancellationRequested)
            {
                if (Volatile.Read(ref _eventsPosted) - Volatile.Read(ref _eventsDelivered) > InFlightLimit)
                {
                    Thread.Sleep(1);
                    continue;
                }

                Interlocked.Increment(ref _eventsPosted);
                HostTestExports.PostEvent(EventKind, 0);
            }
        }

        // Scenario 6, log lines.
        private void PostLogLines()
        {
            while (!_stop.IsCancellationRequested)
            {
                if (Volatile.Read(ref _logsPosted) - Volatile.Read(ref _logsDelivered) > InFlightLimit)
                {
                    Thread.Sleep(1);
                    continue;
                }

                var number = Interlocked.Increment(ref _logsPosted);
                HostTestExports.Log(HostLogLevel.Debug, LogPrefix + number.ToString(CultureInfo.InvariantCulture));
            }
        }

        // Scenario 7: the check of who owns each signal and port, throughout.
        private void CheckOwnership()
        {
            while (!_stop.IsCancellationRequested)
            {
                var comparison = HostTestExports.CheckSignalOwnership();
                if (comparison != 0)
                {
                    Fail($"The ownership check failed at comparison {comparison}.");
                    return;
                }

                Interlocked.Increment(ref _ownershipChecks);
                Thread.Sleep(20);
            }
        }

        private void CountDelivery(HostEvent hostEvent)
        {
            if (hostEvent.Kind == EventKind)
            {
                _eventThreads[Environment.CurrentManagedThreadId] = true;
                Interlocked.Increment(ref _eventsDelivered);
            }
        }

        private void CountLine(HostLogLine line)
        {
            if (line.Text.StartsWith(LogPrefix, StringComparison.Ordinal))
            {
                _logThreads[Environment.CurrentManagedThreadId] = true;
                Interlocked.Increment(ref _logsDelivered);
            }
        }

        private void WaitForDeliveries()
        {
            var deadline = Stopwatch.StartNew();
            while ((Volatile.Read(ref _eventsDelivered) < Volatile.Read(ref _eventsPosted)
                    || Volatile.Read(ref _logsDelivered) < Volatile.Read(ref _logsPosted))
                && deadline.ElapsedMilliseconds < WaitMilliseconds)
            {
                Thread.Sleep(5);
            }
        }

        private static Counters ReadCounters() =>
            new(HostTestExports.ReadSignalHarness(), HostTestExports.ReadThreadControlLoop());

        private void Judge(Counters before, Counters after)
        {
            var harness = after.Harness;
            Require(Interlocked.Read(ref _nullFaults) > 0, "No managed thread caught a NullReferenceException.");

            // Scenario 2: every fault that the harness planted took the route it was planted for.
            Require(harness.UnexpectedFaults == 0, $"{harness.UnexpectedFaults} faults took an unplanned route.");
            Require(
                harness.GuestFaultsRaisedByMark == harness.GuestFaultsHandledByMark,
                $"Marked threads raised {harness.GuestFaultsRaisedByMark} faults and the handler took {harness.GuestFaultsHandledByMark}.");
            Require(harness.GuestFaultsRaisedByMark > 0, "The marked threads raised no fault.");
            var byAddress = harness.GuestFaultsRaisedByAddress + (ulong)Interlocked.Read(ref _roundTripFaults);
            Require(
                byAddress == harness.GuestFaultsHandledByAddress,
                $"Faults in the reservation: {byAddress} raised, {harness.GuestFaultsHandledByAddress} handled.");
            Require(Interlocked.Read(ref _roundTripFaults) > 0, "No managed thread faulted in the reservation.");

            // The runtime resolves managed faults through its own port on macOS, as on the device,
            // so the dispatcher passes none to the runtime's handler (coreclr-signals.md section 8).
            Require(
                harness.RuntimeFaults == before.Harness.RuntimeFaults,
                $"The dispatcher passed {harness.RuntimeFaults - before.Harness.RuntimeFaults} faults to the runtime.");

            // Scenario 5: no call failed, no read-back differed, and the workers kept counting.
            var loop = after.Loop;
            Require(loop.Failures == 0, $"{loop.Failures} thread control calls failed or read back other registers.");
            Require(loop.Rounds > 0, "The thread control loop finished no round.");
            Require(loop.Progress > before.Loop.Progress, "The suspended threads made no progress.");

            // The brief's pass criterion: no gap of the heartbeat reaches the hang threshold.
            var longest = LongestGap();
            Require(Volatile.Read(ref _beats) > 0, "The heartbeat never beat.");
            Require(
                longest < TimeSpan.FromMilliseconds(HangThresholdMilliseconds),
                string.Create(CultureInfo.InvariantCulture, $"The longest heartbeat gap was {longest.TotalMilliseconds:F0} ms, not below the hang threshold of {HangThresholdMilliseconds} ms."));

            // Scenario 4.
            Require(Interlocked.Read(ref _collections) > 0, "No collection ran.");

            // Scenario 6: every post arrived, on the host event thread alone.
            Require(
                Interlocked.Read(ref _eventsDelivered) == Interlocked.Read(ref _eventsPosted),
                $"{Interlocked.Read(ref _eventsPosted)} events posted, {Interlocked.Read(ref _eventsDelivered)} delivered.");
            Require(
                Interlocked.Read(ref _logsDelivered) == Interlocked.Read(ref _logsPosted),
                $"{Interlocked.Read(ref _logsPosted)} log lines posted, {Interlocked.Read(ref _logsDelivered)} delivered.");
            Require(_eventThreads.Count == 1, $"Events arrived on {_eventThreads.Count} threads.");
            Require(_logThreads.Count == 1, $"Log lines arrived on {_logThreads.Count} threads.");

            // Scenario 7.
            Require(Interlocked.Read(ref _ownershipChecks) > 0, "The ownership check never ran.");
            var comparison = HostTestExports.CheckSignalOwnership();
            Require(comparison == 0, $"The ownership check failed at comparison {comparison} after the run.");
        }

        private TimeSpan LongestGap() => Stopwatch.GetElapsedTime(0, Volatile.Read(ref _longestGapTicks));

        private void Require(bool condition, string message)
        {
            if (!condition)
            {
                Fail(message);
            }
        }

        // The numbers that the script prints, and open question 8 of the survey wants from macOS: each
        // collection's pause and suspension time, where no activation is lost, and the heartbeat's longest gap.
        private string Summarize(TimeSpan duration, Counters after)
        {
            var text = new StringBuilder();
            text.AppendLine(CultureInfo.InvariantCulture, $"Interplay run of {duration.TotalSeconds:F0} seconds");
            text.AppendLine(CultureInfo.InvariantCulture, $"Runtime: {RuntimeInformation.FrameworkDescription}");
            text.AppendLine(CultureInfo.InvariantCulture, $"Start-up facts: {HostTestExports.ReadStartupFacts()}");
            text.AppendLine(CultureInfo.InvariantCulture, $"Managed null reads caught: {Interlocked.Read(ref _nullFaults)}");
            text.AppendLine(
                CultureInfo.InvariantCulture,
                $"Marked-thread faults handled: {after.Harness.GuestFaultsHandledByMark}; reservation faults handled: {after.Harness.GuestFaultsHandledByAddress}");
            text.AppendLine(CultureInfo.InvariantCulture, $"Faults the dispatcher passed to the runtime: {after.Harness.RuntimeFaults}");
            text.AppendLine(CultureInfo.InvariantCulture, $"Round trips of a managed thread's fault in the reservation: {Describe(_roundTrips)}");
            text.AppendLine(CultureInfo.InvariantCulture, $"Thread control rounds: {after.Loop.Rounds}; failures: {after.Loop.Failures}");
            text.AppendLine(CultureInfo.InvariantCulture, $"Collections forced: {Interlocked.Read(ref _collections)}; their pauses: {Describe(_pauses)}");
            text.AppendLine(CultureInfo.InvariantCulture, $"Collection suspension times (call time less pause): {Describe(_suspensions)}");
            text.AppendLine(
                CultureInfo.InvariantCulture,
                $"Longest heartbeat gap: {LongestGap().TotalMilliseconds:F1} ms; hang threshold: {HangThresholdMilliseconds} ms; beats: {Interlocked.Read(ref _beats)}");
            text.AppendLine(CultureInfo.InvariantCulture, $"Events delivered: {Interlocked.Read(ref _eventsDelivered)}; log lines delivered: {Interlocked.Read(ref _logsDelivered)}");
            text.AppendLine(CultureInfo.InvariantCulture, $"Ownership checks: {Interlocked.Read(ref _ownershipChecks)}");
            return text.ToString();
        }

        private static string Describe(ConcurrentQueue<TimeSpan> times)
        {
            var sorted = times.Order().ToArray();
            if (sorted.Length == 0)
            {
                return "none";
            }

            var median = sorted[sorted.Length / 2];
            var p99 = sorted[Math.Min(sorted.Length - 1, sorted.Length * 99 / 100)];
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{sorted.Length} samples, median {median.TotalMicroseconds:F0} us, 99th percentile {p99.TotalMicroseconds:F0} us, longest {sorted[^1].TotalMicroseconds:F0} us");
        }

        private readonly record struct Counters(SignalHarnessCounters Harness, ThreadControlCounters Loop);
    }
}
