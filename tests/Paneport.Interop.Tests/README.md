<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# Paneport.Interop.Tests

Tests of [Paneport.Interop](../../src/Paneport.Interop/README.md), which run on macOS against the host test library that the CMake preset `macos-test` builds (C-0011 section 4). They are in `Paneport.slnx` but not in `eng/ci.slnf`; the `native` CI job runs them.

| File | What it tests |
|---|---|
| `HostFixture.cs` | Not a test: loads the library that `PANEPORT_HOST_LIBRARY` names, without which every test fails, and starts the host once for all tests |
| `HostThread.cs` | Not a test: the thread that stands in for the main thread, because the test runner runs tests on worker threads |
| `AssemblySettings.cs` | Not a test: the fixture for the whole assembly, and one test at a time, because the tests share the host |
| `DependencyDirectionTests.cs` | Paneport.Interop references no other project, and this project only Paneport.Interop (C-0004 section 2) |
| `AbiVersionTests.cs` | The host implements the version of the bindings, and versions decode as major and minor |
| `LayoutConformanceTests.cs` | The interface conformance test of C-0005 section 5, with the planted wrong definition of `WrongMemoryBudget.cs`, which it reports by struct and member, and a check that the hand-written list of `ManagedLayouts` holds every `Native*` struct and field of the bindings |
| `BindingTests.cs` | Every binding against the library: the memory budget, errors with their status and message, the main-thread rule, events and log lines on the event thread, not on the test's thread or the stand-in main thread, an exception in a handler caught and reported, host memory freed with `pp_free`, and a test crash record |
| `FrameBindingTests.cs` | The frame group of version 1.12: presents recorded through a test export and read from a cursor. The session's cap of version 1.19 and the heat caps of version 1.25: taken and refused |
| `RegionScanBindingTests.cs` | The scan for writable and executable mappings (`HostTestExports.ScanRegions`) against the host test library: the counts agree with each other, and a repeated scan finds about as many regions. The test process has no such mapping as a rule, so the copy of a kept range and its protection text are not covered; `tests/native/test_region_scan.c` plants a mapping and checks the host's side |
| `MemoryBindingTests.cs` | The memory group of version 1.10 against the stubs of the host test library: the status of a reading, the timeline, and a pressure or thermal change that arrives at the event handler |
| `ThreadBindingTests.cs` | The thread group of version 1.24: each thread of the test process read once, with a main thread and one of the host's, times that do not fall between two readings, a group from a newer host that counts as `Other`, and the name of version 1.26, which no thread of the test process has and which ends at its first NUL |
| `SteamBindingTests.cs` | The Steam group of version 1.21 with synthetic tokens: a token crosses and is taken once, clearing works with and without one, the bounds, a start that fails drops the token, and no log line and no exception tells of it |
| `JitBindingTests.cs` | The JIT group against the macOS backend's simulated broker: one test drives the whole request of the process to `ready` with its events, and another reads the planted statuses of `pp_test_jit_plant_status`, which tell every member of the status apart; the request test also runs the self-test of version 1.7, which the host refuses before `ready` and which passes twice in the four regions after it |
| `SignalBindingTests.cs` | The signal dispatcher's bindings: the dispatcher holds all six signals in the test host, and the stress harness starts, reports its counters, refuses a second start and a bad configuration, and stops, without threads; the CTest suite plants the faults |
| `DisplayBindingTests.cs` | The display group of versions 1.8 and 1.15 against the host test library, on the stand-in main thread: attach, resize and detach, a second attach that is busy, a resize or a detach without a layer that has no display, sizes outside the limits, the answer that no driver has loaded, and another thread, which each arrive as a `HostException` with the host's status; a made-up address stands in for the layer, which the host never touches |
| `ManagedFaultTests.cs` | The signal gate's read through a null pointer throws a `NullReferenceException` on CoreCLR, at the smallest and the largest offset that it allows and at the gate's |
| `InterplayTests.cs` | The interplay suite of S10.1.4 on CoreCLR, the runtime of these tests: the host decides that its runtime is CoreCLR, the ownership check passes, and one test runs scenarios 1, 2, 4, 5, 6 and 7 of the L10 brief at the same time for `PANEPORT_INTERPLAY_SECONDS` seconds (5 by default): managed threads catch null reads, guard-page, read-only and reservation faults are handled on the guest path, a managed thread faults inside the reservation through a host call, a thread forces collections, guest-marked threads are suspended, read, written and resumed with Mach calls, events and log lines reach managed callbacks on one thread, and the ownership check runs throughout. A heartbeat thread records its longest gap, and the run fails at the hang threshold of 2 seconds. It writes a summary with the round trip, each collection's pause and suspension time, and the longest gap to `PANEPORT_INTERPLAY_SUMMARY`. Scenario 3 is not covered (see the L10 brief) |
| `InterplayChildTests.cs` | Scenario 8: a native fault inside a host call from a managed thread, an unregistered page and `abort()`, ends a child process of this program, which leaves the crash record of C-0005 section 2 in a folder that `PANEPORT_INTERPLAY_CRASH_FOLDER` names |
| `SessionBindingTests.cs` | The session and process groups, of version 1.4 and since version 1.23 with the call that begins the session's end, without a session, which the host test library never runs: the six bindings answer `PP_E_NO_SESSION`, `PP_E_INVALID_ARGUMENT` or `PP_E_JIT_NOT_READY`, the JIT stand-in crosses, and a line's source and process reach the log handler |
| `SessionOptionsTests.cs`, `StringBlockTests.cs` | The public session API: its values against `session.h`, its defaults, what it refuses before a call, the handle of a failed launch, what crosses to `pp_session_start` and `pp_process_launch`, which a stand-in of each call reads, and the blocks of the environment, the arguments and the lists of programs byte by byte |
| `HostEventTests.cs` | An event as its handler gets it, from this host's struct and from the shorter ones of older hosts, which hold neither the parent nor the number of processes left behind |

Run them on a Mac from the repository root, once the library is built:

```bash
PANEPORT_HOST_LIBRARY="$PWD/build/native/macos-test/libpaneport_host.dylib" dotnet test tests/Paneport.Interop.Tests/Paneport.Interop.Tests.csproj
```

The interplay suite for a longer time, with the summary, from the repository root (S10.1.4; `--runtime 11` needs .NET 11 installed beside the pinned SDK):

```bash
eng/run-signal-interplay.sh --minutes 60 --runtime 11
```
