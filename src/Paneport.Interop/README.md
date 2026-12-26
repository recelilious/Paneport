<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# Paneport.Interop

Source-generated bindings to the native host interface (C-0004 section 2, C-0005). It is the only project allowed to use unsafe code (C-0010 section 2).

- **Depends on:** nothing else in the solution.
- **Build:** a library with `IsAotCompatible`, `AllowUnsafeBlocks`, `DisableRuntimeMarshalling` and an XML documentation file (C-0010 sections 2 and 5).
- **Tests:** [tests/Paneport.Interop.Tests](../../tests/Paneport.Interop.Tests/README.md), which run on macOS against the host's test library, so they stay out of `eng/ci.slnf` (C-0011 section 4).
- **Design:** [interop.md](../../docs/design/interop.md), and [signals.md](../../docs/design/signals.md) for the signal dispatcher's bindings and the crash-chaining call.

| File | What it holds |
|---|---|
| `NativeHost.cs` | The safe API: the interface version, `Initialize` and `Shutdown`, the event and log handlers, the failure handler for exceptions in them, the memory budget, the governor's status and timeline of version 1.10 (`GetMemoryStatus`, `GetMemoryTimeline`), the device's model identifier (`ReadDeviceModel`, version 1.1), and the JIT group of version 1.3: `GetJitStatus`, `SetJitEnablerOpened`, `NoteJitForeground` and `RequestJitPool` |
| `HostTestExports.cs` | The exports of the host's test builds: the layout table, a test crash record, the memory stub, the thermal and memory pressure stubs of version 1.10, helpers for the binding tests, among them a line with a source and a process, the JIT stand-in of the session, and the signal dispatcher's installed check and stress harness; since version 1.14 the choice of the JIT pool's layout plan and the probes of the layout suite (`SetJitLayoutPlan`, `RunJitLayoutSuiteProbe`); since version 1.16 the stand-in consumer of the input queue and the reader of a gamepad slot (`ConsumeInput`, `ReadInput`, `ReadGamepad`); since versions 1.17 and 1.18 the signal ownership check, the start-up facts, the thread control loop and the planted fault (`CheckSignalOwnership`, `ReadStartupFacts`, `StartThreadControlLoop`, `StopThreadControlLoop`, `ReadThreadControlLoop`, `PlantFault`); since version 1.21 the stand-in for the Dock host and the check of the token's storage (`TakeSteamToken`, `IsSteamTokenZeroed`) |
| `MonoRuntime.cs` | The one call into Mono: `mono_set_crash_chaining(FALSE)`, imported from `__Internal` |
| `ManagedFault.cs` | The signal gate's fault in managed code: a read through a null pointer, which the runtime turns into a `NullReferenceException` |
| `LayoutConformance.cs` | The interface conformance test of C-0005 section 5, with `StructLayoutBuilder.cs`, `FieldAccessor.cs`, `StructLayoutRecord.cs` and `MemberLayoutRecord.cs` |
| `HostAbi.cs`, `HostStatus.cs`, `HostException.cs`, `HostAbiMismatchException.cs` | The interface version these bindings know, the host's status codes, and the two exceptions |
| `HostEvent.cs`, `HostLogLine.cs`, `HostLogLevel.cs`, `HostLogSource.cs`, `HostMemoryBudget.cs`, `SignalHarnessCounters.cs` | What the host reports, as records, an event's parent process, number of processes left behind and role of its process, which version 1.23 added, a log line's level, and its source, which version 1.4 added |
| `HostFaultKind.cs`, `HostStartupFacts.cs`, `ThreadControlCounters.cs` | What the interplay suite's hooks use: the kinds of fault that `PlantFault` plants, the flags of the start-up facts (the runtime's handlers and ports that the host found), and the thread control loop's counters |
| `HostFrameRead.cs` | What `NativeHost.ReadFrames` gives, the frame group of version 1.12 |
| `HostThreadTime.cs`, `HostThreadGroup.cs` | What `NativeHost.ReadThreadTimes` gives since version 1.24: the processor time of each thread of the process and the group that the thread belongs to, and since version 1.26 the name of a thread of Wine, its bundled libraries or DXMT |
| `HostMemory.cs`, `HostMemoryStatus.cs`, `HostMemorySample.cs`, `HostMemoryPressure.cs`, `HostThermalState.cs` | The memory group of version 1.10: the kinds of its two events, the governor's status and timeline entries as records, the pressure levels and the thermal states |
| `HostJit.cs`, `HostJitState.cs`, `HostJitFailure.cs`, `HostJitStatus.cs` | The JIT group's constants (the event kind, the pool sizes and the timeouts), its states and failure reasons, and its status as a record (C-0006) |
| `HostAudio.cs` | The audio group of version 1.13: `HostAudio.SetActive`, which pauses and resumes the session's audio, on the main thread |
| `HostInput.cs`, `HostInputEvent.cs`, `HostInputKind.cs`, `HostTouchPhase.cs`, `NativeInputEvent.cs` | The input group of version 1.16: `HostInput.Submit` takes a batch of `HostInputEvent` and returns how many the full queue dropped; the struct is internal |
| `HostSteam.cs` | The Steam group of version 1.21: `HostSteam.SetToken` and `ClearToken`, the way of the saved Steam sign-in, the account's name with the refresh token, to the Dock host |
| `HostDisplay.cs`, `HostDisplaySize.cs` | The display group of version 1.8: `HostDisplay.Attach`, `Resize` and `Detach`, which take the game view's `CAMetalLayer` as a `nint` and the size of the game's picture as a record, and since version 1.15 `DriverLoaded`, which says whether the fork's display driver has loaded; on the main thread |
| `HostRegionScan.cs` | What `HostTestExports.ScanRegions` gives since version 1.15: the counts of a scan of the task's memory for writable and executable mappings, and the ranges that it kept |
| `NativeMethods.cs`, `HostCalls.cs` | The `LibraryImport` declarations, and turning a status into an exception |
| `HostSession.cs`, `HostSessionOptions.cs`, `HostProcessOptions.cs`, `HostProcessStatus.cs`, `HostProcessState.cs`, `HostArchitecture.cs`, `HostProgramKind.cs` | The safe API of the session and process groups of version 1.4: the launch's one session, the program that the host launches in it, their settings and states, and the kinds of their events; since version 1.22 the folder that a program starts in, and since version 1.23 the programs that a program starts, which the events name with their parent and their role, the title's folder with its blocked and helper programs, what the launched program is to the session, and `HostSession.BeginStop`, which begins the session's end without waiting for it |
| `SessionCalls.cs`, `StringBlock.cs` | The calls behind `HostSession`, without pointers for their callers, and the blocks of the environment, the arguments and the two lists of programs as bytes; both are internal, and the project file makes the internals visible to the binding tests |
| `Native*.cs` | The blittable structs that cross the interface, member by member as the C headers declare them |
