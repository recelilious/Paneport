// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.InteropServices;

namespace Paneport.Interop;

// The source-generated bindings of every export of paneport/display.h, paneport/frames.h,
// paneport/host.h, paneport/input.h, paneport/jit.h, paneport/memory.h, paneport/session.h and paneport/testing.h
// (C-0005 section 1). Only blittable types cross: integers, pointers, function pointers and the
// structs of this assembly; strings go in as UTF-8 through the generated code. A test export exists
// only in the host's test builds, and the runtime looks it up when it is first called, so binding it
// costs the main app nothing.
internal static unsafe partial class NativeMethods
{
    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_abi_version")]
    internal static partial uint AbiVersion();

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_last_error")]
    internal static partial byte* LastError();

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_free")]
    internal static partial void Free(void* memory);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_init")]
    internal static partial int Init(NativeInitConfig* config);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_shutdown")]
    internal static partial int Shutdown();

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_set_event_callback")]
    internal static partial int SetEventCallback(
        delegate* unmanaged[Cdecl]<NativeEvent*, void*, void> callback, void* userData);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_set_log_callback")]
    internal static partial int SetLogCallback(
        delegate* unmanaged[Cdecl]<NativeLogLine*, void*, void> callback, void* userData);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_memory_get_budget")]
    internal static partial int MemoryGetBudget(NativeMemoryBudget* budget);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_memory_get_status")]
    internal static partial int MemoryGetStatus(NativeMemoryStatus* status);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_memory_get_timeline")]
    internal static partial int MemoryGetTimeline(NativeMemorySample* samples, uint capacity, uint* count);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_threads_read_times")]
    internal static partial int ThreadsReadTimes(NativeThreadTime* threads, uint capacity, uint* count);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_frames_read")]
    internal static partial int FramesRead(ulong from, ulong* timesNs, uint capacity, uint* count, ulong* first, ulong* total);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_frames_set_cap")]
    internal static partial int FramesSetCap(uint framesPerSecond);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_frames_get_cap")]
    internal static partial int FramesGetCap(uint* effective, uint* thermal);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_frames_set_heat_caps")]
    internal static partial int FramesSetHeatCaps(uint nominal, uint fair, uint serious, uint critical);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_device_get_model")]
    internal static partial int DeviceGetModel(byte* buffer, uint bufferSize);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_jit_get_state")]
    internal static partial int JitGetState(NativeJitStatus* status);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_jit_set_enabler_opened")]
    internal static partial int JitSetEnablerOpened(byte opened);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_jit_note_foreground")]
    internal static partial int JitNoteForeground();

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_jit_request_pool")]
    internal static partial int JitRequestPool(uint sizeMiB);
    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_session_start")]
    internal static partial int SessionStart(NativeSessionConfig* config);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_session_begin_stop")]
    internal static partial int SessionBeginStop();

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_session_stop")]
    internal static partial int SessionStop();

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_process_launch")]
    internal static partial int ProcessLaunch(NativeProcessConfig* config, ulong* process);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_process_get_state")]
    internal static partial int ProcessGetState(ulong process, NativeProcessState* state);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_process_terminate")]
    internal static partial int ProcessTerminate(ulong process, uint exitCode);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_display_attach")]
    internal static partial int DisplayAttach(void* layer, NativeDisplaySize* size);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_display_resize")]
    internal static partial int DisplayResize(NativeDisplaySize* size);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_display_detach")]
    internal static partial int DisplayDetach();

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_display_driver_loaded")]
    internal static partial int DisplayDriverLoaded(uint* loaded);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_audio_set_active")]
    internal static partial int AudioSetActive(byte active);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_input_submit")]
    internal static partial int InputSubmit(NativeInputEvent* events, uint count, uint* dropped);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_steam_set_token")]
    internal static partial int SteamSetToken(byte* token, uint size);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_get_layout_table")]
    internal static partial int TestGetLayoutTable(NativeLayoutStruct** table, uint* count);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_write_crash_record", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int TestWriteCrashRecord(string message);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_set_memory_stub")]
    internal static partial int TestSetMemoryStub(ulong availableBytes, ulong footprintBytes);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_set_thermal_stub")]
    internal static partial int TestSetThermalStub(uint state);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_report_system_pressure")]
    internal static partial int TestReportSystemPressure(uint level);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_record_present")]
    internal static partial int TestRecordPresent(ulong timeNs);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_input_consume")]
    internal static partial int TestInputConsume(byte on);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_input_read")]
    internal static partial int TestInputRead(NativeInputEvent* events, uint capacity, uint* count, uint* lost);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_input_read_gamepad")]
    internal static partial int TestInputReadGamepad(uint slot, uint* packet, NativeInputEvent* state);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_steam_take_token")]
    internal static partial int TestSteamTakeToken(byte* buffer, uint capacity, uint* size);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_steam_token_is_zeroed")]
    internal static partial int TestSteamTokenIsZeroed(byte* zeroed);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_jit_plant_status")]
    internal static partial int TestJitPlantStatus(uint pattern);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_post_event")]
    internal static partial int TestPostEvent(uint kind, long code);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_log", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int TestLog(int level, string text);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_log_with_source", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int TestLogWithSource(int level, uint source, ulong process, string text);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_log_with_flags", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int TestLogWithFlags(int level, uint source, ulong process, uint flags, ulong dropped, string text);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_duplicate_text", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int TestDuplicateText(string text, byte** copy);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_signals_check_installed")]
    internal static partial int TestSignalsCheckInstalled(int* replacedSignal);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_signals_check_ownership")]
    internal static partial int TestSignalsCheckOwnership(int* comparison);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_signals_startup_facts")]
    internal static partial int TestSignalsStartupFacts(uint* facts);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_thread_control_loop_start")]
    internal static partial int TestThreadControlLoopStart(uint workers, uint pauseMicroseconds);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_thread_control_loop_stop")]
    internal static partial int TestThreadControlLoopStop();

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_thread_control_loop_read")]
    internal static partial int TestThreadControlLoopRead(ulong* rounds, ulong* failures, ulong* progress);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_signals_fault")]
    internal static partial int TestSignalsFault(uint kind);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_signal_harness_start")]
    internal static partial int TestSignalHarnessStart(NativeSignalHarnessConfig* config);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_signal_harness_stop")]
    internal static partial int TestSignalHarnessStop();

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_signal_harness_read")]
    internal static partial int TestSignalHarnessRead(NativeSignalCounters* counters);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_jit_set_ready")]
    internal static partial int TestJitSetReady(byte ready);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_jit_layout_probe")]
    internal static partial int TestJitLayoutProbe(uint probe, uint* outcome, long* detail);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_jit_set_layout_plan")]
    internal static partial int TestJitSetLayoutPlan(uint plan);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_jit_layout_suite")]
    internal static partial int TestJitLayoutSuite(uint probe, byte* text, uint textSize);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_vulkan_probe", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int TestVulkanProbe(string library, string? messages, uint row, uint flags, byte* text, uint textSize);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_jit_self_test")]
    internal static partial int TestJitSelfTest(uint* outcome, long* detail, uint* regions);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_log_address_map")]
    internal static partial int TestLogAddressMap(ulong limit, ulong* freeBytes, ulong* otherExecutablePages);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_scan_regions")]
    internal static partial int TestScanRegions(NativeRegionScan* result, NativeRegionRange* ranges, uint capacity);

    [LibraryImport(NativeHost.LibraryName, EntryPoint = "pp_test_memory_tier_canary", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int TestMemoryTierCanary(string directory, ulong bytes, NativeTierCanary* result);
}
