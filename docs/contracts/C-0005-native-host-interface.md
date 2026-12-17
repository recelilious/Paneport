# C-0005 Native Runtime Host Interface

| Field | Value |
|---|---|
| Status | Accepted |
| Version | 1.4 |
| Date | 2026-12-10 |
| Owner | recelilious |

This contract defines the C interface between the .NET side (`Paneport.Interop`) and the native host (`src/native/host`), the bridge between the native host and the Wine fork, and how signals are owned in the process. It fixes conventions and the initial function groups. Exact parameter lists are settled in the headers, and changing them follows the versioning rules in section 1.

## 1. Conventions

| Topic | Rule |
|---|---|
| Language | C17 headers in `src/native/include/paneport/`, usable from C, C++ and Objective-C, wrapped in `extern "C"` guards. |
| Names | Exported functions start with `pp_`, types end in `_t`, macros and enum constants start with `PP_`. |
| Results | Every function returns a `pp_status_t` (`int32_t`), with three exceptions: `pp_abi_version` returns a `uint32_t` (major in the high 16 bits, minor in the low 16 bits), `pp_last_error` returns a `const char *` that the host owns and that stays valid until the calling thread's next call into the host, and `pp_free` returns nothing. `PP_OK` is 0 and every error is negative. |
| Types | Integers use fixed-width types. `float` and `double` are allowed for coordinates, scales and rates. Pointers are allowed for strings, buffers, callbacks, `user_data` and the layer handle. Booleans are `uint8_t` holding 0 or 1. Structs are blittable and start with a `uint32_t struct_size` member so they can grow. |
| Strings | UTF-8 and NUL-terminated. The host copies every input string it keeps. Strings passed to a callback are valid only until the callback returns. |
| Handles | Opaque `uint64_t` values; 0 is never a valid handle. |
| Memory | Whoever allocates frees. Memory the host returns is freed with `pp_free`. |
| Callbacks | Plain C function pointers with a `void *user_data` argument. They run **only on the host event thread**. Events and log lines produced on any other thread are queued and delivered by that thread. A callback must return quickly and must not call back into the host. |
| Threads | Every function is marked `[main]` (main thread only) or `[any]`. |
| Errors | No C++ exception, Objective-C exception, .NET exception or `longjmp` ever crosses the interface. Every .NET callback catches all exceptions and reports failure through its return value or the log. |

**On the .NET side**, bindings use `LibraryImport` (source-generated, compatible with AOT) and the assembly sets `DisableRuntimeMarshalling`. Only blittable structs cross the interface. Callbacks are static methods marked `[UnmanagedCallersOnly]`, passed as function pointers; managed delegates are never marshalled. The library the bindings import is fixed by C-0009 section 4.

**Versioning.** The headers define `PP_ABI_VERSION_MAJOR` and `PP_ABI_VERSION_MINOR`. At startup the .NET side compares the major version and refuses to start on a mismatch. Adding a function or appending a struct member raises the minor version. Changing or removing anything raises the major version and needs a change to this contract.

## 2. Initial function groups

| Group | Functions | Purpose |
|---|---|---|
| Life cycle | `pp_abi_version` [any], `pp_init` [main], `pp_shutdown` [main], `pp_set_event_callback` [main] | Start and stop the host and receive its events. |
| Diagnostics | `pp_set_log_callback` [main], `pp_last_error` [any], `pp_free` [any] | Forward host logs to .NET, read error messages, free host memory. |
| JIT | `pp_jit_get_state` [any], `pp_jit_request_pool` [main] | Read the JIT state, and start the pool request with a size in MiB chosen by .NET (C-0006). |
| Memory | `pp_memory_get_budget` [any] | Report the **memory limit**, available memory, the current footprint, and whether the limit has reached the Game Mode level. |
| Session | `pp_session_start` [main], `pp_session_stop` [main] | Start and stop the Wine session. |
| Process | `pp_process_launch` [any], `pp_process_get_state` [any], `pp_process_terminate` [any] | Launch a Windows program inside the session and follow its state. |
| Steam | `pp_steam_set_token` [any] | Hand the Steam refresh token to the host for the Dock host (C-0007 section 3). |
| Display | `pp_display_attach` [main], `pp_display_resize` [main], `pp_display_detach` [main] | Hand the game view's `CAMetalLayer` (as a `void *`) to the graphics layers, and report size, scale and refresh rate. |
| Input | `pp_input_submit` [any] | Submit batches of fixed-size input events: gamepad state, keys, mouse movement and buttons, touches. |
| Audio | `pp_audio_set_active` [main] | Pause or resume audio when iOS interrupts the session. |

Rules for these groups:

- **Memory limit.** iOS has no public API for the jetsam limit or for Game Mode. The host estimates the limit as `os_proc_available_memory()` plus the current `phys_footprint`, samples it again over time, and reports when it reaches the Game Mode level of about 8,192 MB. Private calls such as `memorystatus_control` are not used. Wherever a contract says "memory limit", it means this reported value.
- **Session start.** `pp_session_start` takes a session configuration. From the title's compatibility entry (C-0008) come the architecture, translator options, environment variables, blocked helper programs and graphics settings. The prefix path is derived from the entry's `prefix` value and the title's identifier, and the locale comes from the app settings. The physical memory size reported to Windows is derived by the host from the memory limit. It fails with `PP_E_JIT_NOT_READY` unless the JIT state is `ready` (C-0006), and with `PP_E_SESSION_EXISTS` if a session has already run in this process (C-0004 section 1).
- **Steam token.** The host keeps the token only in memory, hands it to the Dock host through the bridge (section 3), and overwrites its copy with zeros once the Dock host has read it or the session ends. The token never travels as a command-line argument, an environment variable, a registry value or a log line.

**Events** reach .NET through the event callback: a process started or exited (with its exit code); a guest process ended by an unhandled Windows exception (exception code, address and module name); the session ended; memory pressure (with a level); a thermal state change; and a JIT state change. A fatal fault outside the guest path ends the whole app, so it is never delivered as an event. The host writes it to a crash record in `Library/Caches/Paneport/`, and the app reads that record on its next launch. An unhandled .NET exception ends the app as well. Before the app ends, Paneport's managed code writes a managed exception record of its own in the same folder, apart from the host's crash record, so that a record that the host writes afterwards never replaces it. The app reads both records on its next launch and shows them together. C-0010 section 2 fixes what the managed record may hold.

## 3. Bridge between the host and the Wine fork

- The host passes the Wine fork a table of C function pointers, `pp_wine_bridge_t`, when the session starts. Through it the fork:
  - reaches the game view's layer, polls the input queue and reports events;
  - reads the memory limit, the physical memory size that the host derived from it (section 2) and the memory still available;
  - obtains file-backed memory for large writable, non-executable guest commits, and gives it back;
  - obtains the authorized JIT code pool, as a list of regions each with its executable view, writable alias and size, allocates the translator's code and the native code of PE images from it, and gives the translator the writable address of each of its allocations (C-0006);
  - marks guest and translator threads, and registers guest address reservations;
  - registers its guest fault handler with the signal dispatcher (section 4);
  - reads whether audio is active (`pp_audio_set_active`, section 2), and hears of its changes;
  - lets the Dock host take the Steam token once.
- The table is declared in `paneport/wine_bridge.h`, an MIT header that includes no other Paneport header. The Wine fork's build adds this repository's `src/native/include` to its include path; the header is never copied into the fork.
- The Wine fork declares its entry points (start and stop a session, launch, terminate and query a process) in a header that lives in the fork, under the fork's license. That header contains only declarations, constants, struct layouts and small macros. It is the only Wine header the host includes.

## 4. Signals

- **The dispatcher owns the fault signals.** The host installs the process's single signal dispatcher in `pp_init`, after the .NET runtime has started and before any Wine thread exists. It owns SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT.
- **The forks never install handlers for them.** The Wine fork, the FEX fork and any other translator never call `sigaction` or `signal` for those signals. They register their fault handler through the bridge instead. Test builds check after `pp_session_start` that the dispatcher is still installed for each of them, and fail the session if it is not.
- **Routing.** A fault goes to the guest path when the faulting thread is marked as a guest or translator thread, when the address is inside the JIT code pool, or when it is inside a registered guest reservation. While the JIT state is `verifying`, a fault inside the pool goes to the JIT probe instead (C-0006). Every other fault goes back to the handler the .NET runtime installed.
- **No `SIGUSR1` or `SIGQUIT` for thread control.** Guest threads are suspended, have their context read and written, are woken for system calls the wineserver queues, and are terminated through Mach thread calls (`thread_suspend`, `thread_get_state`, `thread_set_state`, `thread_resume`) and in-process wake-ups. The in-process wineserver never sends `SIGUSR1` or `SIGQUIT`.
- **Mono's crash chaining is off.** After the runtime starts, `Paneport.Interop` calls `mono_set_crash_chaining(FALSE)`. The phase 0 signal gate confirms that this call works on the device (C-0012).
- This design assumes the Mono runtime, which C-0010 section 1 fixes. Mono for iOS ends with .NET 10, whose support ends on 2027-05-11. Moving to CoreCLR, which uses `SIGUSR1` itself, needs a change to this section before then (C-0012 section 3).

## 5. Checks

- A test in `tests/native` compiles every public header as C17 and as C++20.
- In test builds the host exports a table of struct sizes and member offsets. `tests/Paneport.Interop.Tests` compares it with the C# definitions in the macOS CI job (C-0011 section 4) and on the device.

## Proposed changes for 1.5

**Not yet accepted.** Version 1.4 above stays binding until recelilious approves these changes, together with C-0010 1.4, C-0009 1.7 and C-0012 1.2. They come from stage M10.1: from the survey of stage S10.1.1, [coreclr-signals.md](../design/coreclr-signals.md) (pull request #136), whose section 13 gives the nine rules of the coexistence design and whose section 14 hands them to this proposal, and from stage S10.1.2, which words them.

.NET for iOS 10 is the last release with Mono, and its support ends on 2027-05-11. .NET 11 for iOS runs on CoreCLR, which differs from Mono in four ways that section 4 must cover:

- CoreCLR stops its threads for a collection by sending them `SIGUSR1`, where Mono suspended them with Mach calls. Its handler takes every `SIGUSR1` sent from inside the process, so nothing else in the process can use that signal.
- CoreCLR takes the faults of the threads registered with it through thread-level Mach exception ports. A managed fault never reaches the dispatcher, and a native fault on such a thread reaches it only after the runtime has declined it.
- On Apple platforms, CoreCLR's handlers for SIGSEGV, SIGBUS, SIGILL, SIGFPE and SIGABRT always call the action they replaced, so it has no switch like Mono's crash chaining and needs none.
- CoreCLR's own fatal paths end in `abort()` after putting SIGABRT's saved action back, so they go past the dispatcher.

The app keeps running on Mono until the change that moves the build to .NET 11 (C-0010 section 1, as proposed for 1.4). So each rule of the proposed section begins with the builds it holds for, both runtimes, Mono or CoreCLR, and `main` agrees with the section before that change and after it. The dispatcher changes that the section asks for (stage S10.1.3) merge only after it is Accepted. No function of section 2 changes. The ownership check's export for tests is declared in `paneport/testing.h`, with the other exports of test builds, and adding it raises the minor interface version, as section 1 says.

**Section 4 would read:**

- **Which runtime.** C-0010 section 1 fixes the .NET runtime of a build: Mono or CoreCLR. Each rule below begins with the builds it holds for: both runtimes, Mono or CoreCLR. Inside a rule for both runtimes, a sentence that begins "On Mono" or "On CoreCLR" holds only for builds on that runtime; any other mention of a runtime describes that runtime and does not limit the rule. The rules and sentences for Mono stay until the Runtime migration gate has passed (C-0012 section 3); a change to this contract then removes them.
- **The dispatcher owns the fault signals.** *Both runtimes.* The host installs the process's single signal dispatcher in `pp_init`, after the .NET runtime has started and before any Wine thread exists. It owns SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT.
- **The forks never install handlers for them.** *Both runtimes.* The Wine fork, the FEX fork, the DXMT fork and any other translator or graphics layer never call `sigaction` or `signal` for those signals, except as the rule on the DXMT fork's temporal scaler path says. They register their fault handler through the bridge instead.
- **Routing.** *Both runtimes.* A fault goes to the guest path when the faulting thread is marked as a guest or translator thread, when the address is inside the JIT code pool, or when it is inside a registered guest reservation. While the JIT state is `verifying`, a fault inside the pool goes to the JIT probe instead (C-0006). Every other fault goes back to the saved action, which is the action that the signal had when the dispatcher was installed. When the saved action is a handler, the dispatcher calls it: it is the handler of the .NET runtime where the runtime installed one, and otherwise the last-resort handler. When it is the default action, the dispatcher writes the crash record of section 2 and ends the app with the signal's default action. When it is ignore, the dispatcher returns, unless the same fault would come again at once, which it treats as the default action. On CoreCLR the runtime installs no handler for SIGTRAP, and the dispatcher never sees a fault in managed code, because the runtime takes it through its exception port.
- **The last-resort handler.** *Both runtimes.* When the host's library is loaded, the host installs a last-resort handler for each of the six signals that still has the default action. The handler writes the crash record of section 2 and ends the app with the signal's default action. In the app the library is loaded before the runtime starts (C-0009 section 4), so a runtime that saves the action it replaces finds this handler.
- **The runtime owns its signals.** *Both runtimes.* `SIGUSR1`, `SIGINT`, `SIGQUIT`, `SIGTERM` and `SIGPIPE` belong to the .NET runtime. CoreCLR sends `SIGUSR1` to the threads registered with it to stop them for a collection, installs handlers for `SIGINT`, `SIGQUIT` and `SIGTERM`, and sets `SIGPIPE` to ignored. The host, the forks and every translator and graphics layer never install a handler for one of these signals, never change its action, and never send one to a thread of the app or to the app's process, except as the rule on the DXMT fork's temporal scaler path says. No code blocks `SIGUSR1` on a thread that is registered with the runtime while that thread runs managed code. The Wine fork keeps `SIGUSR2` for its own threads.
- **The DXMT fork's temporal scaler path.** *Both runtimes.* This path is the one exception to the two rules that point here, for every signal it touches. On a macOS below 16 it installs handlers that only print, for the length of one call, for the six fault signals, for `SIGUSR1`, `SIGINT`, `SIGQUIT`, `SIGTERM` and `SIGHUP`, and for a few signals more, and then puts the previous actions back. The path never runs on iOS, nor on the macOS that the harness and CI use, and the ownership check makes no allowance for it. The exception stands until a change in the DXMT fork removes those handlers; a change to this contract then strikes this rule and the words that point to it.
- **The runtime owns its exception ports.** *CoreCLR.* The thread-level Mach exception ports of the threads registered with the runtime are the runtime's. Besides the runtime, nothing in the app sets a thread-level or task-level exception port, because a task-level port would receive the faults of guest threads before the dispatcher. The debugger of the JIT broker holds the task's ports only while it is attached, and it has detached before the session starts (C-0006 section 1). Nothing sets the environment variable `PAL_MachExceptionMode`.
- **Guest and translator threads never attach to the runtime** (C-0004 section 1). *Both runtimes.* A thread that the Wine fork, a translator or a graphics layer creates never calls managed code, so the runtime never registers it; managed callbacks run only on the host event thread (section 1). On CoreCLR a registered guest thread would get the runtime's exception port, the runtime would take a fault on the guard page of its stack for a stack overflow and end the app, and every collection would send it `SIGUSR1`. Two checks cover this rule. Test builds of the host check, each time the host calls a managed callback, that the calling thread is the host event thread, and end the app with a crash record if it is not. And review refuses a change that lets a guest or translator thread reach managed code in any other way (C-0011).
- **No `SIGUSR1` or `SIGQUIT` for thread control.** *Both runtimes.* Guest threads are suspended, have their context read and written, are woken for system calls the wineserver queues, and are terminated through Mach thread calls (`thread_suspend`, `thread_get_state`, `thread_set_state`, `thread_resume`) and in-process wake-ups. The in-process wineserver never sends `SIGUSR1` or `SIGQUIT`. The runtime stops only the threads registered with it, so it never suspends or signals a guest thread.
- **Managed code stays out of guest memory.** *CoreCLR.* Managed code never reads or writes guest memory, the JIT code pool or the pages of the JIT probe through a pointer: the runtime turns a fault in managed code into an exception whatever its address, so such a fault would never reach the guest path or the probe. Native code of the host does that work, also when a managed thread calls it. Two checks cover this rule. Review refuses a change in which managed code reads or writes through a pointer into such memory (C-0011); no automatic check finds one. And a scenario of the signal interplay suite on macOS and of the device test shows the second sentence: a managed thread calls a test function of the host that faults inside a registered guest reservation, the guest path handles the fault, and the runtime raises no exception for it.
- **The ownership check.** *Both runtimes.* Test builds check who owns each signal and port at two points: after `pp_session_start` has started the session, and again when the first guest process of the session reports its start, before the host reports that start, because in single mode the Wine fork sets up its signal handling on that process's first thread. Every comparison below runs at both points. The check fails the session at the first comparison that fails, naming it:
  - each of the six fault signals still has the dispatcher's handler;
  - `SIGUSR1` and `SIGTERM` each still have the action that `pp_init` found, compared by handler and flags. `SIGPIPE` is compared by its own rule. On CoreCLR, `SIGPIPE` must be ignored (the action `SIG_IGN`, with any flags) when the ownership check runs, and Wine's call to `sigaction(SIGPIPE, SIG_IGN)` in a guest process's start is that action. On Mono, `SIGPIPE` must be ignored or still have the action that `pp_init` found. A handler on `SIGPIPE` fails the check, and so does the default action when `pp_init` found it ignored;
  - on iOS, `SIGINT` and `SIGQUIT` each still have the action that `pp_init` found, compared in the same way. On macOS these two are not compared, because there the .NET class library may install handlers for them after `pp_init`, on demand, for console support; on iOS it has no such handlers;
  - the exception port for `EXC_MASK_BAD_ACCESS` of the thread that called `pp_init`, which in the app is the main thread, is still the one that `pp_init` found;
  - the task's exception ports for the kinds of exception that CoreCLR takes (bad access, arithmetic, bad instruction, emulation, breakpoint and software) are still the ones that `pp_init` found, which is none unless a debugger was attached then.

  Every comparison is with what `pp_init` found, so the check holds on both runtimes. Test builds also export it, declared in `paneport/testing.h`, so that a test can run it where no session can start.
- **The crash record on the runtime route.** *Both runtimes.* A fault that the dispatcher hands to a saved handler and that ends the app leaves the crash record of section 2. When the saved handler is the last-resort handler, that handler writes the record and the dispatcher writes none. When it is any other handler, the dispatcher writes the record before it calls the handler, for these faults. On Mono, whose crash path writes no record: every SIGILL, every SIGABRT, and every SIGSEGV or SIGBUS that an instruction raised at an address above 4 KiB. On CoreCLR: every fault of a signal for which the last-resort handler was not installed when the host's library was loaded, as in the test host on macOS, where the runtime starts before the library is loaded. For every other signal on CoreCLR the runtime's handler calls the last-resort handler, which writes the record. On CoreCLR the runtime's own fatal paths, a stack overflow on a registered thread among them, end in `abort()` past the dispatcher, and in the app the last-resort handler writes their record.
- **What each runtime needs at start.** *Both runtimes, each as its sentence says.* On Mono, after the runtime starts, `Paneport.Interop` calls `mono_set_crash_chaining(FALSE)`; the phase 0 signal gate confirmed that this call works on the device (C-0012). On CoreCLR nothing replaces that call; instead the device test's start-up check shows four facts, which the evidence record of the signal dispatcher gate states (C-0012 section 3):
  - the runtime is CoreCLR;
  - the main thread has an exception port for `EXC_MASK_BAD_ACCESS`;
  - `SIGUSR1` has a handler, and it is not the dispatcher's;
  - the last-resort handler was installed, when the host's library was loaded, for SIGSEGV, SIGBUS, SIGILL, SIGFPE and SIGABRT, the five signals that the runtime then took over.

The other changes:

1. **Section 4.** Replace the whole section with the text above. Of the present section, the first, third and fourth items stay word for word after the words that say which builds they hold for, except that routing now says what the dispatcher does with each kind of saved action; the check of the second item moves into the ownership check, which keeps both points at which test builds run it today; "Mono's crash chaining is off" becomes "What each runtime needs at start"; and the closing item, which assumes Mono, becomes "Which runtime".
2. **Change log.** On acceptance, set the version to 1.5 and the date to the day of acceptance, change the index row in the same way, and add a row for 1.5 with the notes "Accepted by recelilious, together with C-0010 1.4, C-0009 1.7 and C-0012 1.2. Comes from stage M10.1: the survey of stage S10.1.1, `docs/design/coreclr-signals.md` sections 13 and 14 (pull request #136), and the proposal of stage S10.1.2. Section 4 says for each rule whether it holds on Mono, on CoreCLR or on both. It adds the last-resort handler, the signals and the Mach exception ports that belong to the runtime, the one exception for the DXMT fork's temporal scaler path, the reasons why guest and translator threads never attach to it, the rule that managed code stays out of guest memory on CoreCLR, the ownership check of test builds in place of the check of the six signals alone, and where the crash record of a fault on the runtime route comes from on each runtime. On CoreCLR nothing replaces Mono's crash-chaining call, and a start-up check of four facts takes its place in the gate's record. No function of section 2 changes; the ownership check's export for tests raises the minor interface version."

## Change log

| Version | Date | Notes |
|---|---|---|
| 0.1 | 2026-10-28 | First draft |
| 1.0 | 2026-10-28 | Accepted by recelilious |
| 1.1 | 2026-11-27 | Accepted by recelilious, together with C-0010 1.3. Comes from stage M2.4 and from recelilious's decision of 2026-11-26 that the managed exception record is a stage of its own. Section 2 says that an unhandled .NET exception leaves a managed exception record of its own beside the host's crash record, and that the app reads both on its next launch. The host's interface does not change. |
| 1.2 | 2026-11-30 | Accepted by recelilious, together with C-0006 1.2. Comes from stage M4.4. Section 3: the Wine fork allocates the translator's code and the native code of PE images from the JIT pool, and gives the translator the writable address of each of its allocations. |
| 1.3 | 2026-12-04 | Accepted by recelilious. Comes from stages M6.3 and M6.2. Section 3: through the bridge, the Wine fork also reads the derived physical memory size and the memory still available, obtains file-backed memory for large commits and gives it back, and reads whether audio is active and hears of its changes. |
| 1.4 | 2026-12-10 | Accepted by recelilious, together with C-0006 1.3 and C-0012 1.1. Comes from stage L4 and from recelilious's decision of 2026-12-09 for layout D2. Section 3 calls the view of each region of the JIT pool its executable view, because a region that holds images also holds their data. The host's interface does not change. |
