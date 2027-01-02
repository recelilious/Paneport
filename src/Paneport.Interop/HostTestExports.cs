// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The exports of the host's test builds (<c>paneport/testing.h</c>): the macOS test library
/// and the framework of the device test flavor. The framework of the main app exports none
/// of them, so a call there fails with <see cref="EntryPointNotFoundException"/>.
/// </summary>
public static unsafe class HostTestExports
{
    // The size of the buffer that the layout suite writes its text into: 4096 bytes, the NUL included.
    private const uint LayoutSuiteTextSize = 4096;

    // The size of the buffer for a row of the Vulkan probe: 4096 bytes, the NUL included.
    private const uint VulkanProbeTextSize = 4096;

    /// <summary>
    /// Reads the size and member offsets of every struct of the interface, as the host was
    /// compiled (<c>pp_test_get_layout_table</c>, C-0005 section 5). Any thread.
    /// </summary>
    /// <remarks>
    /// Each entry and each member of the table starts with its <c>struct_size</c> in the host,
    /// and the reader steps from one to the next by it, so a host whose table structs gained
    /// members at their end is read too.
    /// </remarks>
    /// <returns>One record per struct, with its members in declaration order.</returns>
    /// <exception cref="HostException">The host's table entries are smaller than these bindings read.</exception>
    public static IReadOnlyList<StructLayoutRecord> ReadLayoutTable()
    {
        NativeLayoutStruct* table = null;
        uint count = 0;
        HostCalls.Check(NativeMethods.TestGetLayoutTable(&table, &count));

        var structs = new List<StructLayoutRecord>((int)count);
        var entry = (byte*)table;
        for (var index = 0; index < count; index++)
        {
            var header = (NativeLayoutStruct*)entry;
            var entrySize = CheckedSize(header->StructSize, sizeof(NativeLayoutStruct), "pp_test_layout_struct_t");
            var records = new List<MemberLayoutRecord>((int)header->MemberCount);
            var member = (byte*)header->Members;
            for (var position = 0; position < header->MemberCount; position++)
            {
                var item = (NativeLayoutMember*)member;
                var memberSize = CheckedSize(item->StructSize, sizeof(NativeLayoutMember), "pp_test_layout_member_t");
                records.Add(new MemberLayoutRecord(HostCalls.Text(item->Name), (int)item->Offset, (int)item->Size));
                member += memberSize;
            }

            structs.Add(new StructLayoutRecord(HostCalls.Text(header->Name), (int)header->Size, records));
            entry += entrySize;
        }

        return structs;
    }

    // The host's struct_size of a table struct, which must hold at least what these bindings read.
    private static uint CheckedSize(uint hostSize, int knownSize, string name) => hostSize >= knownSize
        ? hostSize
        : throw new HostException(
            $"The host's {name} has {hostSize} bytes, fewer than the {knownSize} that Paneport.Interop reads.");

    /// <summary>
    /// Writes a crash record marked as a test, through the writer that a fatal fault uses
    /// (<c>pp_test_write_crash_record</c>). It needs a host started with a crash record folder.
    /// </summary>
    /// <param name="message">A short message; the host cuts it to 63 bytes of UTF-8.</param>
    public static void WriteTestCrashRecord(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        HostCalls.Check(NativeMethods.TestWriteCrashRecord(message));
    }

    /// <summary>
    /// Sets the readings of the memory stub that the host uses on macOS
    /// (<c>pp_test_set_memory_stub</c>). On iOS the host reads the system and refuses.
    /// </summary>
    /// <param name="availableBytes">The available memory to report.</param>
    /// <param name="footprintBytes">The footprint to report.</param>
    public static void SetMemoryStub(ulong availableBytes, ulong footprintBytes) =>
        HostCalls.Check(NativeMethods.TestSetMemoryStub(availableBytes, footprintBytes));

    /// <summary>
    /// Sets the thermal state that the host reads on macOS (<c>pp_test_set_thermal_stub</c>),
    /// which version 1.10 added. On iOS the host reads the system and refuses.
    /// </summary>
    /// <param name="state">The state to report.</param>
    public static void SetThermalStub(HostThermalState state) =>
        HostCalls.Check(NativeMethods.TestSetThermalStub((uint)state));

    /// <summary>
    /// Reports the system's memory pressure to the host's governor on macOS
    /// (<c>pp_test_report_system_pressure</c>), which version 1.10 added. On iOS the system
    /// reports it and the host refuses.
    /// </summary>
    /// <param name="level">The level to report.</param>
    public static void ReportSystemPressure(HostMemoryPressure level) =>
        HostCalls.Check(NativeMethods.TestReportSystemPressure((uint)level));

    /// <summary>
    /// Records a present with a given time (<c>pp_test_record_present</c>), which version 1.12
    /// added. Any thread.
    /// </summary>
    /// <param name="timeNs">The time to record.</param>
    public static void RecordPresent(ulong timeNs) => HostCalls.Check(NativeMethods.TestRecordPresent(timeNs));

    /// <summary>
    /// Installs or removes a stand-in for the Wine fork's input driver (<c>pp_test_input_consume</c>),
    /// which version 1.16 added. While it is installed, key, mouse and touch events are kept for
    /// <see cref="ReadInput"/>; without it the host discards them. Any thread.
    /// </summary>
    /// <param name="on">True to install the stand-in, false to remove it, which drops the events that wait.</param>
    /// <exception cref="HostException">A Wine session is active (<see cref="HostStatus.Busy"/>).</exception>
    public static void ConsumeInput(bool on) => HostCalls.Check(NativeMethods.TestInputConsume(on ? (byte)1 : (byte)0));

    /// <summary>
    /// Takes input events out of the queue in the driver's place, the oldest first
    /// (<c>pp_test_input_read</c>), which version 1.16 added. One call at a time.
    /// </summary>
    /// <param name="events">Receives the events.</param>
    /// <returns>
    /// How many events were written, and how many the full queue dropped. The second is 0 until the reads
    /// have given out every event that was queued before the newest dropped one.
    /// </returns>
    /// <exception cref="HostException">A Wine session is active (<see cref="HostStatus.Busy"/>), or the host is not running.</exception>
    public static (int Count, uint Lost) ReadInput(Span<HostInputEvent> events)
    {
        var native = new NativeInputEvent[events.Length];
        uint count;
        uint lost;
        fixed (NativeInputEvent* first = native)
        {
            HostCalls.Check(NativeMethods.TestInputRead(first, (uint)native.Length, &count, &lost));
        }

        for (var index = 0; index < count; index++)
        {
            events[index] = HostInput.FromNative(native[index]);
        }

        return ((int)count, lost);
    }

    /// <summary>
    /// Reads the newest state of a gamepad slot (<c>pp_test_input_read_gamepad</c>), which version 1.16
    /// added, as the fork's XInput does. Any thread.
    /// </summary>
    /// <param name="slot">The slot, 0 to 3.</param>
    /// <returns>The slot's packet number, which grows with each change, and its state as a gamepad event.</returns>
    /// <exception cref="HostException">The slot is above 3 (<see cref="HostStatus.InvalidArgument"/>), or the host is not running.</exception>
    public static (uint Packet, HostInputEvent State) ReadGamepad(uint slot)
    {
        uint packet;
        NativeInputEvent state;
        HostCalls.Check(NativeMethods.TestInputReadGamepad(slot, &packet, &state));
        return (packet, HostInput.FromNative(state));
    }

    /// <summary>
    /// Takes the Steam token in the Dock host's place (<c>pp_test_steam_take_token</c>), which version
    /// 1.21 added. Any thread.
    /// </summary>
    /// <param name="buffer">Receives the token's bytes.</param>
    /// <returns>How many bytes the token has, 0 without one.</returns>
    /// <exception cref="HostException">
    /// The buffer is too small, which leaves the token in place (<see cref="HostStatus.InvalidArgument"/>),
    /// a Wine session is active (<see cref="HostStatus.Busy"/>), or the host is not running.
    /// </exception>
    public static int TakeSteamToken(Span<byte> buffer)
    {
        uint size;
        fixed (byte* first = buffer)
        {
            HostCalls.Check(NativeMethods.TestSteamTakeToken(first, (uint)buffer.Length, &size));
        }

        return (int)size;
    }

    /// <summary>
    /// Tells whether the host's storage for the Steam token is zero in every byte
    /// (<c>pp_test_steam_token_is_zeroed</c>), which version 1.21 added. Any thread.
    /// </summary>
    /// <returns>True when every byte is zero.</returns>
    public static bool IsSteamTokenZeroed()
    {
        byte zeroed;
        HostCalls.Check(NativeMethods.TestSteamTokenIsZeroed(&zeroed));
        return zeroed != 0;
    }

    /// <summary>
    /// Makes <see cref="NativeHost.GetJitStatus"/> report one of the three planted statuses that
    /// <c>paneport/testing.h</c> lists, in which the members can be told apart, or the provider's
    /// own status again (<c>pp_test_jit_plant_status</c>, version 1.3). The JIT state does not
    /// change. Any thread.
    /// </summary>
    /// <param name="pattern">1 to 3, the pattern to report; 0 for the provider's own status.</param>
    public static void PlantJitStatus(uint pattern) =>
        HostCalls.Check(NativeMethods.TestJitPlantStatus(pattern));

    /// <summary>Posts an event from the calling thread, as the host's components do (<c>pp_test_post_event</c>).</summary>
    /// <param name="kind">The event's kind; any value.</param>
    /// <param name="code">The event's code.</param>
    public static void PostEvent(uint kind, long code) => HostCalls.Check(NativeMethods.TestPostEvent(kind, code));

    /// <summary>Logs a line through the host's log pipeline, from the calling thread (<c>pp_test_log</c>).</summary>
    /// <param name="level">How important the line is.</param>
    /// <param name="text">The line; the host cuts a line that is too long.</param>
    public static void Log(HostLogLevel level, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        HostCalls.Check(NativeMethods.TestLog((int)level, text));
    }

    /// <summary>
    /// Logs a line through the host's log pipeline with a source and a process's handle, as the
    /// reader of a Windows program's output and the runtime queue theirs, from the calling thread
    /// (<c>pp_test_log_with_source</c>, version 1.4).
    /// </summary>
    /// <param name="level">How important the line is.</param>
    /// <param name="source">Where the line comes from.</param>
    /// <param name="process">The handle of the process that the line names, or 0.</param>
    /// <param name="text">The line; the host cuts a line that is too long.</param>
    public static void LogWithSource(HostLogLevel level, HostLogSource source, ulong process, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        HostCalls.Check(NativeMethods.TestLogWithSource((int)level, (uint)source, process, text));
    }

    /// <summary>
    /// Logs a line with a source, a process and the flags and dropped-line count that version 1.5 appended
    /// (<c>pp_test_log_with_flags</c>, version 1.5).
    /// </summary>
    /// <param name="level">How important the line is.</param>
    /// <param name="source">Where the line comes from.</param>
    /// <param name="process">The handle of the process that the line names, or 0.</param>
    /// <param name="flags">What more the line says.</param>
    /// <param name="droppedLines">The count that a <see cref="HostLogMarks.Dropped"/> line carries.</param>
    /// <param name="text">The line; the host cuts a line that is too long.</param>
    public static void LogWithFlags(
        HostLogLevel level, HostLogSource source, ulong process, HostLogMarks flags, ulong droppedLines, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        HostCalls.Check(NativeMethods.TestLogWithFlags((int)level, (uint)source, process, (uint)flags, droppedLines, text));
    }

    /// <summary>
    /// Copies a text into host memory and back, freeing the host's copy with <c>pp_free</c>
    /// (<c>pp_test_duplicate_text</c>).
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text, as it came back from host memory.</returns>
    public static string DuplicateText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        byte* copy = null;
        HostCalls.Check(NativeMethods.TestDuplicateText(text, &copy));
        try
        {
            return HostCalls.Text(copy);
        }
        finally
        {
            NativeMethods.Free(copy);
        }
    }

    /// <summary>
    /// Checks that each of SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT still has the
    /// signal dispatcher's handler (<c>pp_test_signals_check_installed</c>, C-0005 section 4).
    /// Any thread.
    /// </summary>
    /// <returns>0 when all six have it, or the number of the first signal whose handler was replaced.</returns>
    /// <exception cref="HostException">The host has not started, so the dispatcher is not installed.</exception>
    public static int CheckSignalsInstalled()
    {
        var replaced = 0;
        var status = NativeMethods.TestSignalsCheckInstalled(&replaced);
        if (replaced != 0)
        {
            return replaced;
        }

        HostCalls.Check(status);
        return 0;
    }

    /// <summary>
    /// Starts the signal gate's native stress harness (<c>pp_test_signal_harness_start</c>,
    /// docs/design/signals.md section 9). It needs a started host and no other guest fault handler.
    /// Any thread.
    /// </summary>
    /// <param name="markedThreads">Threads marked as guest threads, which fault on a guard page and a read-only page; 0 to 16.</param>
    /// <param name="unmarkedThreads">Unmarked threads, which fault inside a registered guest reservation; 0 to 16.</param>
    /// <param name="pauseMicroseconds">Each thread's pause between two faults; at most one second.</param>
    public static void StartSignalHarness(uint markedThreads, uint unmarkedThreads, uint pauseMicroseconds)
    {
        var config = new NativeSignalHarnessConfig
        {
            StructSize = (uint)sizeof(NativeSignalHarnessConfig),
            MarkedThreads = markedThreads,
            UnmarkedThreads = unmarkedThreads,
            PauseMicroseconds = pauseMicroseconds,
        };
        HostCalls.Check(NativeMethods.TestSignalHarnessStart(&config));
    }

    /// <summary>
    /// Stops the stress harness; its counters keep their final values until the next start
    /// (<c>pp_test_signal_harness_stop</c>). Any thread.
    /// </summary>
    public static void StopSignalHarness() => HostCalls.Check(NativeMethods.TestSignalHarnessStop());

    /// <summary>The comparison of <see cref="CheckSignalOwnership"/> that names the exception port of the thread that called <c>pp_init</c>.</summary>
    public const int OwnershipThreadPort = 1000;

    /// <summary>The comparison of <see cref="CheckSignalOwnership"/> that names the task's exception ports.</summary>
    public const int OwnershipTaskPorts = 1001;

    /// <summary>
    /// Runs the ownership check of C-0005 section 4 (<c>pp_test_signals_check_ownership</c>, version 1.17):
    /// the six fault signals still have the dispatcher's handler, the runtime's signals still have
    /// the actions that <c>pp_init</c> found, and the exception ports are still the ones it found.
    /// Any thread.
    /// </summary>
    /// <returns>
    /// 0 when every comparison holds, or the first that fails: the number of a signal,
    /// <see cref="OwnershipThreadPort"/> or <see cref="OwnershipTaskPorts"/>.
    /// </returns>
    /// <exception cref="HostException">The host has not started.</exception>
    public static int CheckSignalOwnership()
    {
        var comparison = 0;
        var status = NativeMethods.TestSignalsCheckOwnership(&comparison);
        if (comparison != 0)
        {
            return comparison;
        }

        HostCalls.Check(status);
        return 0;
    }

    /// <summary>
    /// Reads the facts of the start-up check that the device test shows
    /// (<c>pp_test_signals_startup_facts</c>, version 1.17). Any thread.
    /// </summary>
    /// <returns>The facts that hold.</returns>
    public static HostStartupFacts ReadStartupFacts()
    {
        uint facts;
        HostCalls.Check(NativeMethods.TestSignalsStartupFacts(&facts));
        return (HostStartupFacts)facts;
    }

    /// <summary>
    /// Starts the thread control loop of the interplay suite (<c>pp_test_thread_control_loop_start</c>,
    /// version 1.18): worker threads, marked as guest threads, count in user code while one more
    /// thread suspends, reads, writes and resumes each of them in turn. Any thread.
    /// </summary>
    /// <param name="workers">The threads to suspend; 1 to 16.</param>
    /// <param name="pauseMicroseconds">The pause after each round over the workers; at most one second.</param>
    /// <exception cref="HostException">A value is out of range, or the loop runs already (<see cref="HostStatus.Busy"/>).</exception>
    public static void StartThreadControlLoop(uint workers, uint pauseMicroseconds) =>
        HostCalls.Check(NativeMethods.TestThreadControlLoopStart(workers, pauseMicroseconds));

    /// <summary>
    /// Stops the thread control loop, leaving no worker suspended; its counters keep their final
    /// values until the next start (<c>pp_test_thread_control_loop_stop</c>). Any thread.
    /// </summary>
    public static void StopThreadControlLoop() => HostCalls.Check(NativeMethods.TestThreadControlLoopStop());

    /// <summary>Reads the counters of the thread control loop (<c>pp_test_thread_control_loop_read</c>). Any thread.</summary>
    /// <returns>The counters.</returns>
    public static ThreadControlCounters ReadThreadControlLoop()
    {
        ulong rounds;
        ulong failures;
        ulong progress;
        HostCalls.Check(NativeMethods.TestThreadControlLoopRead(&rounds, &failures, &progress));
        return new ThreadControlCounters(rounds, failures, progress);
    }

    /// <summary>
    /// Plants a fault on the calling thread (<c>pp_test_signals_fault</c>, version 1.18), as a host call
    /// made from a managed thread does. <see cref="HostFaultKind.InReservation"/> returns once the
    /// stress harness's handler has taken it; the other kinds end the process. Any thread.
    /// </summary>
    /// <param name="kind">The fault.</param>
    /// <exception cref="HostException">The kind is unknown, or the harness does not run for the first kind.</exception>
    public static void PlantFault(HostFaultKind kind) => HostCalls.Check(NativeMethods.TestSignalsFault((uint)kind));

    /// <summary>
    /// Reads the counters of the stress harness and of the signal dispatcher
    /// (<c>pp_test_signal_harness_read</c>). Any thread.
    /// </summary>
    /// <returns>The counters.</returns>
    public static SignalHarnessCounters ReadSignalHarness()
    {
        var counters = new NativeSignalCounters { StructSize = (uint)sizeof(NativeSignalCounters) };
        HostCalls.Check(NativeMethods.TestSignalHarnessRead(&counters));
        return new SignalHarnessCounters(
            counters.Running != 0,
            counters.GuestFaultsRaisedByMark,
            counters.GuestFaultsHandledByMark,
            counters.GuestFaultsRaisedByAddress,
            counters.GuestFaultsHandledByAddress,
            counters.UnexpectedFaults,
            counters.RuntimeFaults);
    }

    /// <summary>
    /// Sets whether the JIT state counts as ready for a session to start besides the JIT
    /// provider's own state, which the macOS harness needs, where no pool exists
    /// (<c>pp_test_jit_set_ready</c>, version 1.4). Any thread.
    /// </summary>
    /// <param name="ready">True for ready.</param>
    public static void SetJitReady(bool ready) => HostCalls.Check(NativeMethods.TestJitSetReady(ready ? (byte)1 : (byte)0));

    /// <summary>
    /// Runs one layout probe on the last region of the JIT code pool
    /// (<c>pp_test_jit_layout_probe</c>, version 1.6): 1 replaces a range in the middle of the region
    /// by ordinary memory, 2 maps a prepared page a second time, 3 makes a prepared page writable
    /// and executable again. A probe changes the pool for good. Any thread, one call at a time.
    /// </summary>
    /// <param name="probe">The probe, 1 to 3.</param>
    /// <returns>
    /// The outcome, 0 for passed, 1 for a step that the system refused, 2 for a fault and 3 for a
    /// wrong value; and its detail, the system's result, the signal or the value.
    /// </returns>
    public static (uint Outcome, long Detail) RunJitLayoutProbe(uint probe)
    {
        uint outcome = 0;
        long detail = 0;
        HostCalls.Check(NativeMethods.TestJitLayoutProbe(probe, &outcome, &detail));
        return (outcome, detail);
    }

    /// <summary>
    /// Chooses how the JIT code pool is laid out at the next enable, for the layout suite
    /// (<c>pp_test_jit_set_layout_plan</c>, version 1.14): 0 the product's plan, 1 the standard pool with
    /// a region that keeps its view's maximum protection, 2 many small regions, 3 the product's pool
    /// with two image regions instead of one, which the harness uses and a session may start under.
    /// The call must come before JIT is enabled in the launch. Main thread.
    /// </summary>
    /// <param name="plan">The plan, 0 to 3.</param>
    public static void SetJitLayoutPlan(uint plan) => HostCalls.Check(NativeMethods.TestJitSetLayoutPlan(plan));

    /// <summary>
    /// Runs one probe of the layout suite on the ready JIT code pool (<c>pp_test_jit_layout_suite</c>,
    /// version 1.14): E0 is 1, E1 2, E2 3, A0 4, A1 5, B1 to B7 6 to 12, U1 13, U2 14, P2b 15, S1 16, S2 17,
    /// S3 18, S4 19, Z 20 and U3 21. A probe changes the pool for good. Any thread, one call at a time.
    /// </summary>
    /// <param name="probe">The probe, 1 to 21.</param>
    /// <returns>The probe's result text, one line or one per region.</returns>
    public static string RunJitLayoutSuiteProbe(uint probe)
    {
        var buffer = new byte[LayoutSuiteTextSize];
        fixed (byte* text = buffer)
        {
            HostCalls.Check(NativeMethods.TestJitLayoutSuite(probe, text, LayoutSuiteTextSize));
        }

        var length = Array.IndexOf(buffer, (byte)0);
        return System.Text.Encoding.UTF8.GetString(buffer, 0, length < 0 ? buffer.Length : length);
    }

    /// <summary>
    /// Runs one row of the Vulkan probe (<c>pp_test_vulkan_probe</c>, not in a numbered version): 1 to 3
    /// for M1 to M3, 10 to 21 for K0 to K11. A row may block for minutes: never call it on the UI thread.
    /// </summary>
    /// <param name="library">The path of the driver's library, used from K0 on.</param>
    /// <param name="messages">A file to which descriptor 2 appends while the row runs, or null.</param>
    /// <param name="row">The row.</param>
    /// <param name="flags">1: read memory through imported pages, no plain map. 2: start with a new device.</param>
    /// <returns>One line that starts with PASS, FAIL or SKIP.</returns>
    public static string RunVulkanProbe(string library, string? messages, uint row, uint flags)
    {
        ArgumentNullException.ThrowIfNull(library);
        var buffer = new byte[VulkanProbeTextSize];
        fixed (byte* text = buffer)
        {
            HostCalls.Check(NativeMethods.TestVulkanProbe(library, messages, row, flags, text, VulkanProbeTextSize));
        }

        var length = Array.IndexOf(buffer, (byte)0);
        return System.Text.Encoding.UTF8.GetString(buffer, 0, length < 0 ? buffer.Length : length);
    }

    /// <summary>
    /// Runs the self-test of the JIT code pool (<c>pp_test_jit_self_test</c>, version 1.7): on the
    /// first page of every region it checks the protections of both views, writes a small routine
    /// through the alias, runs it from the executable view, checks its result and wipes it. A fault
    /// is reported and never ends the app. Any thread, one call at a time.
    /// </summary>
    /// <returns>
    /// The outcome, 0 for passed, 1 for a fault, 2 for a wrong value and 3 for a view with the wrong
    /// protection; its detail, the signal, the value or the region's index; and the number of regions
    /// that passed.
    /// </returns>
    public static (uint Outcome, long Detail, uint Regions) RunJitSelfTest()
    {
        uint outcome = 0;
        long detail = 0;
        uint regions = 0;
        HostCalls.Check(NativeMethods.TestJitSelfTest(&outcome, &detail, &regions));
        return (outcome, detail, regions);
    }

    /// <summary>
    /// Walks the address map of the process and logs it through the host's log
    /// (<c>pp_test_log_address_map</c>, version 1.6). Any thread.
    /// </summary>
    /// <param name="limit">Where the count of free addresses ends, or 0 for the end of the map.</param>
    /// <returns>
    /// The free addresses from 4 GiB up to the limit, in bytes, and the executable pages that lie
    /// neither in the JIT code pool nor in an image nor in the system's shared memory.
    /// </returns>
    public static (ulong FreeBytes, ulong OtherExecutablePages) LogAddressMap(ulong limit)
    {
        ulong freeBytes = 0;
        ulong otherExecutablePages = 0;
        HostCalls.Check(NativeMethods.TestLogAddressMap(limit, &freeBytes, &otherExecutablePages));
        return (freeBytes, otherExecutablePages);
    }

    /// <summary>The number of findings that <see cref="ScanRegions"/> keeps the ranges of.</summary>
    public const int ScanRangeCapacity = 16;

    /// <summary>
    /// Walks every region of the process and reports those that are writable and executable by
    /// their current protection (<c>pp_test_scan_regions</c>). It needs no running host, logs
    /// nothing and allocates nothing in the host, so it may run beside a session. Any thread; it
    /// blocks for the walk.
    /// </summary>
    /// <returns>
    /// The counts, and the ranges of the first <see cref="ScanRangeCapacity"/> findings; the
    /// finding count is the true one even when it is larger.
    /// </returns>
    public static HostRegionScan ScanRegions()
    {
        var result = new NativeRegionScan { StructSize = (uint)sizeof(NativeRegionScan) };
        var ranges = stackalloc NativeRegionRange[ScanRangeCapacity];
        HostCalls.Check(NativeMethods.TestScanRegions(&result, ranges, ScanRangeCapacity));
        var kept = new List<HostRegionRange>((int)result.Kept);
        for (var index = 0; index < result.Kept && index < ScanRangeCapacity; index++)
        {
            kept.Add(new HostRegionRange(
                ranges[index].Start,
                ranges[index].Size,
                ProtectionText(ranges[index].Protection),
                ProtectionText(ranges[index].MaxProtection)));
        }

        return new HostRegionScan(result.Regions, result.Findings, kept, result.MaxBothRegions, result.MaxBothBytes);
    }

    private static string ProtectionText(uint bits) =>
        string.Create(3, bits, static (text, value) =>
        {
            text[0] = (value & 1) != 0 ? 'r' : '-';
            text[1] = (value & 2) != 0 ? 'w' : '-';
            text[2] = (value & 4) != 0 ? 'x' : '-';
        });

    /// <summary>
    /// Runs the canary of the memory tier (<c>pp_test_memory_tier_canary</c>, version 1.11): opens
    /// the tier with its file in <paramref name="directory"/>, writes <paramref name="bytes"/>
    /// through it, reads them back, gives every page back and closes the tier, and reports the
    /// footprint on the way. It blocks for a while: never call it on the UI thread.
    /// </summary>
    /// <param name="directory">The folder of the tier's file.</param>
    /// <param name="bytes">A multiple of 1 MiB from 1 MiB to 4 GiB.</param>
    /// <returns>What the canary saw.</returns>
    public static TierCanaryResult RunMemoryTierCanary(string directory, ulong bytes)
    {
        ArgumentNullException.ThrowIfNull(directory);
        var result = new NativeTierCanary { StructSize = (uint)sizeof(NativeTierCanary) };
        HostCalls.Check(NativeMethods.TestMemoryTierCanary(directory, bytes, &result));
        return new TierCanaryResult(
            result.Commits,
            result.Bytes,
            result.MismatchedPages,
            result.FootprintBeforeBytes,
            result.FootprintFilledBytes,
            result.FootprintAfterBytes,
            result.AllocatedBytes,
            result.MappedAfterBytes);
    }
}
