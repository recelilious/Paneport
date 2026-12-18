# CoreCLR signals and threads

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-17T14:00Z |

Back to the [design index](README.md).

This document is the survey of stage S10.1.1 (see the [L10 brief](stages/L10-coreclr-migration.md), M10.1). It records how CoreCLR, the runtime that .NET 11 for iOS uses by default, handles signals, Mach exceptions and thread suspension on iOS, and on macOS, where the tests run; how that meets the signal dispatcher of C-0005 section 4 ([signals.md](signals.md)), Wine's single-process mode and FEX in one process; and the coexistence design that S10.1.2 turned into contract text and S10.1.3 into dispatcher changes. It changes no contract. recelilious accepted the contract text on 2026-12-18 as C-0005 1.5, C-0010 1.4, C-0009 1.7 and C-0012 1.2, and where this document and a contract differ, the contract wins. Until M10.2 merges, the app runs on Mono, and C-0005 section 4 holds its rules for Mono and for CoreCLR side by side.

Each fact cites a file and line at a release tag, or a page; section 16 lists every source. **Inference** marks a conclusion drawn from the source but not stated in it. **Open (device)** marks what only a run on the phone can settle, and section 15 names that run, with a macOS run where one helps.

## 1. The release and what was read

**.NET 11 for iOS is released**, which M10.1 needs before it starts:

- .NET 11.0.0 shipped on 2026-11-10 as a general-availability release, with SDK 11.0.100, and .NET 11.0.1 followed on 2026-12-08 with SDK 11.0.101 (dotnet/core's release `v11.0.0` and `release-notes/11.0/releases.json`; dotnet/dotnet's release `v11.0.100`).
- The iOS workload shipped the same day: dotnet/macios's release `dotnet-11.0.1xx-xcode27.2.11039`, not a prerelease, with the pack `Microsoft.iOS.Sdk.net11.0_27.2` 27.2.11039 and the workload set 11.0.100.1, for Xcode 27.2. NuGet lists that pack as stable at 27.2.11039 and at 27.2.11078 of 2026-12-08. The release notes include making CoreCLR the default runtime (dotnet/macios#25050) and the `EnableCrashReport` property (dotnet/macios#26134).
- Microsoft's pages say the same: CoreCLR is the runtime of .NET for iOS in .NET 11, and asking for Mono there is an error (section 16).

**The source read.**

- dotnet/runtime at `v11.0.0`, commit `deae2e32bf0e018e09d64597b7c59b62b73bb3ce`. The files of the signal path are the same at `v11.0.1`: `signal.cpp`, `machexception.cpp`, the PAL's `thread.cpp` and `process.cpp`, `exceptionhandling.cpp` and `gcenv.unix.cpp` keep their blobs, and `threadsuspend.cpp` changes only in `RestartEE`, which now cleans up only after a suspension that succeeded.
- dotnet/macios at `dotnet-11.0.1xx-xcode27.2.11039`.
- Apple's XNU at `xnu-12377.121.6`, for what the kernel does with exception ports and signals, and LLVM's debugserver at `llvmorg-20.1.0`, for how a debugger attaches.
- Paneport's Wine fork at `2459c1198987b4b27cc18965dcc088f42cc3839e`, FEX fork at `7f25c3dc24a83c0ff9acc14822b1af63198dade5` and DXMT fork at `76a7819cadb51f10ddc6dadd1385145f9bf28a6e`: the commits that `main` pins, which on 2026-12-17 are also the heads of the three forks' `paneport/integration` branches.

Nothing was cloned or downloaded: each file was read through GitHub's API or as a web page, and no code was copied (C-0001 section 6). A short file name stands for one file, and section 16 gives its full path.

**What .NET 11 kept from .NET 10.** Between `v10.0.16` and `v11.0.0`, `signal.cpp` gained the option that runs the runtime's crash steps before it chains (section 3), passes the context to the abort path, and logs the managed call stack for a signal. The functions that install the handlers, chain, receive and send the activation signal, and restore the handlers did not change. `machexception.cpp` changed only a page-size helper, and the PAL's `thread.cpp` no alternate-stack or signal-mask code. The research's statement that .NET 10 and .NET 11 share the signal code therefore holds, and the macOS suite means something before M10.2.

## 2. Answers at a glance

| Question of the brief | Answer | Settled by |
|---|---|---|
| Which signals the runtime installs, when, and whether each chains | In `coreclr_initialize`: `SIGILL`, `SIGFPE`, `SIGBUS`, `SIGABRT`, `SIGSEGV`, `SIGINT`, `SIGQUIT`, `SIGTERM` and `SIGUSR1`. `SIGPIPE` is ignored, and there is no `SIGTRAP` on Apple. Each saves the action it replaces, and on Apple the fault handlers and `SIGABRT`'s call it for every signal they receive (section 3) | Source |
| How the runtime uses `SIGUSR1` | The activation signal of collections, the managed debugger, thread abort and every other stop of the runtime, sent with `pthread_kill` only to threads the runtime registered. Its handler acts on a `SIGUSR1` only once the runtime has registered its activation function, and only when the sender's process ID is the process's own, or 0 on macOS alone; it drops one that finds the thread away from a safe point. On iOS the kernel can deliver an activation with the ID 0, which is then lost until the next pass sends it again (section 4) | Source, XNU; how often, Open (device) #8 |
| Per-thread Mach exception ports on iOS | Yes, by strong inference: the code is compiled wherever `thread_set_exception_ports` builds, and the history of the iOS port shows that iOS has them and tvOS has not (section 5) | Source; start-up check, Open (device) #1 |
| Which threads the runtime registers, and inherited ports | Its own threads, the thread that starts it, and each native thread that calls managed code, the host event thread among them, from its first callback. A new thread inherits no thread-level port (sections 5 and 6) | Source, XNU |
| A native fault on a registered thread; the crash record; the JIT probe | It goes to the runtime's port first, comes back and reaches the dispatcher as a signal, so the record and the probe work as now. A stack overflow on such a thread is the exception: the runtime ends the app itself, and the record then comes from the last-resort handler (sections 8 and 9) | Source; Open (device) #2 and #5 |
| Threads the runtime did not create or register | It reads their registers through a Mach call four times per collection on arm64, to force a memory barrier, and never suspends or signals them (section 7) | Source; cost Open (device) #3 |
| The mask a native thread inherits from a registered thread | Its creator's. The runtime leaves nothing blocked on its threads and unblocks `SIGUSR1` when it registers one (section 6) | Source, POSIX |
| The JIT broker's debugger | A traced process hands each signal to the debugger's task port first, `SIGUSR1` included, while hardware faults on registered threads reach the runtime's port before the debugger's (section 10) | Source, XNU; Open (device) #4 |
| Settings and their costs | None is needed. `DOTNET_INTERNAL_ThreadSuspendInjection=0` would leave each collection waiting for polls without a limit, and `PAL_MachExceptionMode` must never be set (section 11) | Source |
| How NativeAOT differs | Only `SIGSEGV`, `SIGFPE` and the same activation signal, and no Mach exception ports (section 12) | Source |

## 3. What CoreCLR installs, and when

**When.** On the device, `main` runs `xamarin_vm_initialize` (`runtime.m:2644-2716`), which calls `xamarin_bridge_vm_initialize` (`coreclr-bridge.m:400-443`), which calls `coreclr_initialize` (`coreclr-bridge.m:419-427`) with properties built into the app (`coreclr-bridge.m:373-397`). `coreclr_initialize` first calls `PAL_InitializeCoreCLR` (`exports.cpp:307`, `pal.cpp:633`), whose flags ask for the signal handlers, the `SIGTERM` handler, the debugger's exceptions, the activation signal, the process-wide barrier and the executable allocator (`pal.h:168-175`). `Initialize` (`pal.cpp:531`) calls `SEHInitialize` (`seh.cpp:81-83`), which installs the handlers in `SEHInitializeSignals` (`signal.cpp:158`), and starts the Mach exception thread (`pal.cpp:389-398`). dyld runs the constructors of the frameworks that the executable links before `main`, so the host's last-resort handler is in place by then (section 9). dotnet/macios installs no handler and sets no exception port for CoreCLR; only its Mono bridge turns Mono's chaining flags on (`monovm-bridge.m:74-75`).

**Which.** `HAVE_MACH_EXCEPTIONS` (section 5) is set on iOS and macOS, so:

| Signal | Installed | What the handler does on Apple |
|---|---|---|
| `SIGILL`, `SIGFPE`, `SIGBUS` | Always (`signal.cpp:191-194`) | Calls the saved action (`signal.cpp:514-525`, `538-549`, `802-816`): `common_signal_handler`, the part that would handle the fault, is compiled out with Mach exceptions and returns false (`signal.cpp:1107-1175`) |
| `SIGSEGV` | Always, with no extra flag (`signal.cpp:201-202`) | Calls the saved action; its own handling is compiled out (`signal.cpp:676-764`) |
| `SIGABRT` | Always (`signal.cpp:191-194`) | Calls the saved action, always (`signal.cpp:829-832`) |
| `SIGTRAP` | Only without Mach exceptions (`signal.cpp:204-211`) | Not installed |
| `SIGINT`, `SIGQUIT` | Unless ignored at start (`signal.cpp:198-199`, `1213-1224`) | Puts the saved action back and sends the signal to the process again (`signal.cpp:845-868`, `1266-1270`) |
| `SIGTERM` | Always (`signal.cpp:256-260`) | The same, after a dump when `DOTNET_EnableDumpOnSigTerm` is 1 (`signal.cpp:881-895`) |
| `SIGPIPE` | Set to ignored with `signal()`, keeping nothing (`signal.cpp:254`) | Nothing |
| `SIGUSR1` | Always, as the activation signal (`signal.cpp:262-289`) | Section 4 |

`handle_signal` (`signal.cpp:1193-1231`) installs each with `SA_RESTART | SA_SIGINFO` and an empty mask, and saves the action it replaces. Without Mach exceptions the runtime would also give its threads alternate stacks and install `SIGTRAP` and `SIGSEGV` with `SA_ONSTACK` (`signal.cpp:204-242`); on Apple it does neither.

**How it chains.** `invoke_previous_action` (`signal.cpp:434-501`) treats three kinds of saved action:

- A handler: it calls it directly with the signal's `siginfo_t` and context (`signal.cpp:481-492`). When that returns, it runs the runtime's shutdown notification, logs the managed call stack and creates a dump if one is enabled, and returns (`signal.cpp:494-500`). `System.Runtime.CrashReportBeforeSignalChaining`, 0 by default (`exports.cpp:370-372`), moves those steps before the call (`signal.cpp:473-479`).
- The default action: the same steps, then it installs the saved default again, over whatever handler is installed by then, and returns so that the fault happens again (`signal.cpp:447-462`). It also recognizes a default action saved with `SA_SIGINFO` (`signal.cpp:404-411`).
- Ignored: it aborts when the signal would only come again (`signal.cpp:438-445`).

**When it restores.** `SEHCleanupSignals` (`signal.cpp:310-347`) puts every saved action back only in a child process; otherwise it puts back only `SIGABRT`'s, so that the `abort()` that follows can end the process. `PROCAbort`, where every fatal path of the runtime ends, notifies the shutdown, creates a dump if one is enabled, calls `SEHCleanupSignals` and then `abort()` (`process.cpp:2073-2086`). `PAL_Shutdown` restores nothing (`pal.cpp:672-676`).

**The class library.** `System.Native`, which Mono uses too, installs handlers only on demand: for `PosixSignalRegistration` (`pal_signal.c:640-648`) and for console and child-process support (`pal_signal.c:497-535`). Its console signals, `SIGINT`, `SIGQUIT` and `SIGCONT`, are compiled out on Apple's mobile platforms (`pal_signal.c:627-633`; `HAS_CONSOLE_SIGNALS` in System.Native's `CMakeLists.txt:3-5`). None of these is one of the six or a runtime signal of section 4 unless the app registers it, and the move to CoreCLR changes nothing here.

## 4. SIGUSR1, the activation signal

**The signal.** The activation signal is `SIGRTMIN` where it exists and `SIGUSR1` otherwise (`signal.cpp:50-54`). Darwin has 31 signals and no real-time ones (`signal.h:76-79`, `123`), so on iOS and macOS it is `SIGUSR1`. On Apple the runtime first lets dispatch-queue threads receive it, through `dispatch_allow_send_signals`, which it looks up at run time (`signal.cpp:265-275`).

**Who sends it.** Every send goes through `Thread::InjectActivation` (`threadsuspend.cpp:5906-5966`), `PAL_InjectActivation` (`thread.cpp:2542-2580`) and `InjectActivationInternal`, which calls `pthread_kill` (`signal.cpp:1007-1045`). The callers are:

- the suspension for a collection, `Thread::Hijack` (`threadsuspend.cpp:3353-3372`), which every `SuspendEE` uses: collections, and the other stops of the runtime, such as the EventPipe sample profiler (`ep-rt-coreclr.cpp:157-178`), a profiler, tiered compilation's call counting and the in-process crash report (`crashreportstackwalker.cpp:534`);
- the managed debugger's suspension (`threadsuspend.cpp:4044`, `4180`);
- thread abort (`threadsuspend.cpp:1385-1387`), which on Unix requires the signal (`threadsuspend.cpp:1392-1394`).

**Which threads receive it.** Only threads in the runtime's thread store. `SuspendAllThreads` walks that list, skips its own thread and the threads special to the collector, and hijacks each thread in cooperative mode on every second pass, waiting between passes with no limit on the total wait (`threadsuspend.cpp:3262-3339`, `3347-3351`). A thread in preemptive mode, such as a managed thread inside a call into the host, receives nothing. On Unix the runtime suspends a managed thread in no other way: `DISABLE_THREADSUSPEND` is defined (`threads.h:186-192`), so context redirection and Mach suspension are compiled out (`threads.h:3726-3735`, `threadsuspend.cpp:3375`). Mono suspended threads with Mach calls (C-0005 section 4); CoreCLR sends a signal at every collection instead.

**What its handler takes.** `inject_activation_handler` (`signal.cpp:933-992`) acts on a signal when the runtime has registered its activation function and the sender's process ID is the process's own. On macOS it also accepts 0, on iOS not: that test is for the macOS host only (`signal.cpp:936-942`, `configurecompiler.cmake:484-490`, `498-500`). It then interrupts the thread only at a safe point: a registered thread in cooperative mode, interrupted in managed code and not single-stepping (`threadsuspend.cpp:5721-5739`). Otherwise it returns, and the signal is gone. A signal that fails either test goes to the saved action, and only when that action is a handler (`signal.cpp:975-991`): one from another process, one that arrives before the runtime registered its function, and on iOS one whose sender ID reads 0. **So no install order lets anything else in the process use `SIGUSR1`**: a handler installed before the runtime's would receive only the runtime's stray activations, and one installed over it would leave each collection waiting for threads to reach a poll.

**A sender ID of 0 on iOS.** XNU keeps the sender's process ID per process, not per signal: a send stores it (`kern_sig.c:2342`), and the delivery to a handler of any signal but `SIGILL`, `SIGFPE`, `SIGBUS` and `SIGSEGV` reads it and clears it (`unix_signal.c:524-539`). When two signals are in flight in the process at once, as when a collection hijacks several threads, or while Wine raises `SIGUSR2`, a handler can therefore read 0. The runtime's comment at that test says that this is expected on macOS, which is why macOS accepts 0. On iOS such an activation goes to the saved action, the default for `SIGUSR1`, which the handler does not call, so the activation is lost and the process goes on; the collection's next hijacking pass sends it again (`threadsuspend.cpp:3275-3290`). Each loss costs one more pass: a wait of 5 microseconds to see whether the threads moved on, then one that starts at 8 microseconds and doubles up to 128 while none does (`threadsuspend.cpp:3272`, `3292-3330`). That lengthens a collection's pause by tens of microseconds and never crashes the app, far below what the heartbeat's 100-millisecond beat can show. Open (device) #8 names the measure that can see it.

**Errors.** When `pthread_kill` fails with `ENOTSUP`, the send reports that activation is not supported; `EAGAIN` and `ESRCH` cancel it; any other error aborts the process (`signal.cpp:1015-1045`).

**Who else uses `SIGUSR1` in Paneport's process: nobody on iOS.**

- The Wine fork's single mode installs only `SIGUSR2`, with `SA_SIGINFO | SA_RESTART | SA_ONSTACK` and the mask `server_block_set`, saving the previous action and calling it for host threads (`signal_arm64.c:1746-1766`, `1568-1576`). Upstream's handlers of `SIGUSR1`, `SIGQUIT`, `SIGINT` and the fault signals are installed only outside single mode (`signal_arm64.c:1769-1789`), and in single mode the work of `SIGUSR1` and `SIGQUIT` runs only inside the `SIGUSR2` handler (`signal_arm64.c:1603-1611`).
- The in-process server asks for `SIGUSR1` and `SIGQUIT` (`server/thread.c:925`, `1425`, `1442`, `1602`), but in single mode `send_thread_signal` hands the request to the host's interrupt callback instead of sending a signal (`server/mach.c:401-430`, `server/paneport.c:203-206`). The fork's interrupt (`unix/paneport.c:829`, `955`) ends with the thread raising `SIGUSR2` itself (`unix/paneport.c:762-764`).
- The fork blocks `server_block_set`, which holds `SIGUSR1` (`server.c:1697-1704`), only around its server calls and on its own threads (`server.c:329-363`, `763-797`), and its server thread blocks every signal except the six (`server/paneport.c:316-324`). None of these is a registered thread running managed code.
- The FEX fork's ARM64EC sources install no handler and send no signal (`Module.cpp`, `Threads.cpp`, `FEXUnixLib.cpp`). FEX suspends a thread through `NtSuspendThread` (`Module.cpp:1122`), which Wine's server carries out through the same interrupt.
- The DXMT fork has one path that installs handlers: `_MTLDevice_newTemporalScaler` (`winemetal_unix.c:1416-1498`) installs a handler that only prints a line for each of `SIGUSR1`, `SIGUSR2`, `SIGINT`, `SIGQUIT`, `SIGTERM`, `SIGHUP`, the six fault signals and a few more while one call runs, and then puts the previous actions back. It does so wherever `@available(macOS 16, *)` fails, which is every macOS below 16, the macOS 14 and 15 that DXMT builds for among them ([graphics-dxmt.md](graphics-dxmt.md) section 3), and never on iOS. The harness and CI run macOS 27 ([runtime-macos-harness.md](runtime-macos-harness.md) section 9), so the path runs neither on the device nor there. A small fix on `paneport/M10.1` in that fork can remove it, so that rule 2 of section 13 holds without that condition (section 14).
- The host installs only the six signals and uses Mach calls for thread control (C-0005 section 4).

## 5. Mach exception ports

**Built on iOS.** `machexception.cpp` is compiled on every Apple target, with its body under `HAVE_MACH_EXCEPTIONS` (the PAL's `CMakeLists.txt:77-84`). That macro comes from a compile check of a call to `thread_set_exception_ports` on the current thread with `EXC_MASK_BAD_ACCESS` (`configure.cmake:126-132`, `config.h.in:47`). The pull request that brought CoreCLR to the iOS simulator and Mac Catalyst left tvOS out because tvOS does not expose Mach exceptions to the runtime (dotnet/runtime#109928), and the one that then enabled tvOS replaced a link check with this compile check and added a path without them (dotnet/runtime#111804). **Inference:** the check passes for iOS and macOS and fails for tvOS, so iOS takes faults through Mach exceptions, as macOS does. Open (device) #1: a start-up check reads the main thread's exception ports.

**One port per thread.** Each thread the PAL knows makes the runtime's port its thread-level port: `EnableMachExceptions` calls `thread_swap_exception_ports` with `EXCEPTION_DEFAULT | MACH_EXCEPTION_CODES` and saves the ports it replaces (`machexception.cpp:231-300`, `270`). It runs from `SEHEnable` (`seh.cpp:302-309`) in `RunPostCreateInitializers` (`thread.cpp:2071`), which runs for the first thread, for each thread the PAL creates (`thread.cpp:1489`) and for each native thread it learns about (`thread.cpp:1608`). When the thread ends, `DisableMachExceptions` puts the saved ports back (`machexception.cpp:316-354`, `thread.cpp:737`). The runtime never sets task-level ports; it only reads them for a trace (`machexception.cpp:1429-1436`).

**The exceptions it takes.** `GetExceptionMask` (`machexception.cpp:166-216`) combines three groups (`machexception.h:29-32`): illegal instructions (`EXC_MASK_BAD_INSTRUCTION | EXC_MASK_EMULATION`), the debugger's (`EXC_MASK_BREAKPOINT | EXC_MASK_SOFTWARE`) and managed faults (`EXC_MASK_BAD_ACCESS | EXC_MASK_ARITHMETIC`). It computes the mask once (`machexception.cpp:170`). The environment variable `PAL_MachExceptionMode` (`machexception.cpp:54`, `176`) leaves groups out: 1 the illegal group, 2 the debugger's, 4 the managed one (`machexception.cpp:124-148`). Without the variable, the debugger's group is left out when a native debugger is present at that first call (`machexception.cpp:182-188`), which `minipal_is_native_debugger_present` learns from `P_TRACED` through `sysctl` (`debugger.c:59`, `90-97`).

**What happens to an exception.** One thread receives the runtime's exception messages. It is created with `pthread_create` and default attributes, and it is not a PAL thread (`machexception.cpp:992-1000`, `1390-1424`).

1. For a new exception, it rewrites the faulting thread's state so that the thread runs `PAL_DispatchException` on its own stack (`machexception.cpp:671-944`, called at `1191-1192`), and replies that the exception is handled (`machexception.cpp:1195-1197`). For a stack overflow it maps a fresh stack instead: 15 times 4,096 bytes rounded up to whole pages, 64 KiB on iOS's 16 KiB pages, with one guard page below it (`machexception.cpp:850-866`).
2. On the faulting thread, `SEHProcessException` (`seh.cpp:249-286`) asks `IsSafeToHandleHardwareException` (`exceptionhandling.cpp:1419-1449`) and then `HandleHardwareException` (`exceptionhandling.cpp:1474`). When the fault is the runtime's, the thread throws the managed exception.
3. When it is not, the thread asks the exception thread to forward the exception (`machexception.cpp:417-441`). The exception thread suspends it with `thread_suspend` and `thread_abort_safely` (`machexception.cpp:958-989`), puts its original state back, records it, and resumes it, so that the instruction runs and faults again (`machexception.cpp:1200-1231`).
4. The repeated exception goes to a saved port of the same kind, if the thread had one, and otherwise the reply is `KERN_FAILURE` (`machexception.cpp:1143-1168`). The kernel then tries the task's port and the host's (`exception.c:743-801`: the thread's at 775, the task's at 788, the host's at 801), and when none takes it, the fault becomes the signal, as for every runtime on Darwin.

**Which faults are the runtime's.** `IsSafeToHandleHardwareException` returns true only when the runtime has started and the exception is a breakpoint, a single step or a stack overflow, or the program counter lies in code that the runtime manages, in a virtual stub or in a marked JIT helper (`exceptionhandling.cpp:1442-1448`). A fault in managed code below the null area becomes a `NullReferenceException` (`exceptionhandling.cpp:1546-1551`); the null area is one page on Unix (`excep.h:43-48`), 16 KiB on Apple's arm64, and a fault above it becomes an access violation (`excep.cpp:2326-2338`). A stack overflow is the runtime's wherever the program counter is. The exception thread takes a fault for a stack overflow when its page is the stack pointer's or the one below, or lies below the stack pointer in the stack's region (`machexception.cpp:749-817`), and `HandleHardwareException` then ends the process (`exceptionhandling.cpp:1478-1484`, section 8).

**What a new thread inherits: nothing at thread level.** XNU gives a new thread's IPC state no exception actions (`ipc_tt.c:794-826`) and allocates them, zeroed, only when a port is set (`ipc_tt.c:833-848`, `4061-4062`); only a new task copies its parent's task-level actions (`ipc_tt.c:265-268`). So a thread that a registered thread creates has no port of the runtime's until it calls managed code itself.

## 6. Threads: registration, ports, alternate stacks and masks

**Registration.** A native thread becomes a managed `Thread` in `SetupThread` (`threads.cpp:595`, `659-674`). The reverse P/Invoke entry calls it for a thread that has none and fails fast if it cannot (`jithelpers.cpp:2210-2216`), so an `[UnmanagedCallersOnly]` callback registers the thread that calls it ([interop.md](interop.md)). `SetThread` also enters the thread in a map that the activation handler can read safely (`threads.cpp:384-399`). `InitThread` makes the PAL create its own data for the thread (`threads.cpp:1512-1513`, `thread.hpp:637-643`, `sxs.cpp:39-53`), which unblocks the activation signal on the thread (`sxs.cpp:92-93`) and installs the Mach port (`thread.cpp:1608`). A thread leaves the runtime when it ends, through a `thread_local` destructor (`ceemain.cpp:1799-1824`) and the PAL's key destructor, which puts its saved ports back (`thread.cpp:123-147`, `737`). The runtime's own threads are the finalizer (`finalizerthread.cpp:771`), tiered compilation (`tieredcompilation.cpp:399-401`), the collector's threads (`gcenv.ee.cpp:1540-1580`, `1637`), the managed debugger's helper (`rcthread.cpp:1272`, `1325`), EventPipe's (`ep-rt-coreclr.h:1032`, `1111`) and the exception thread of section 5.

**Paneport's threads** (C-0004 section 1) under CoreCLR:

| Thread | Registered | The runtime's Mach port | The dispatcher's alternate stack | `SIGUSR1` at a collection |
|---|---|---|---|---|
| Main thread | Yes: `coreclr_initialize` runs on it | Yes | Yes, from `pp_init` | While in managed code |
| Avalonia's render thread, the thread pool, other managed threads | Yes | Yes | No | While in managed code |
| Host event thread | From its first callback | From then on | No | During a callback |
| JIT supervisor `paneport.jit` and request thread `paneport.jit-pool` ([jit.md](jit.md) section 8) | No | No | No | Never |
| Wine's server thread, the pseudo-processes' threads, render threads | No | No | No | Never |
| Guest and translator threads, which are marked | Never (C-0004 section 1) | No | Yes: the dispatcher's 256 KiB, or Wine's own | Never |
| The runtime's exception thread | No | No | No | Never |

**Alternate stacks.** With Mach exceptions the runtime sets none: the per-thread stack and its check are compiled out (`signal.cpp:366-367`, `thread.cpp:139-141`, `1468-1474`, `sxs.cpp:67-76`), and the exception thread runs a stack overflow on a stack that it maps for it (section 5). The only alternate stacks in the process stay the dispatcher's, on the main thread and the marked threads, and Wine's on its threads ([signals.md](signals.md) section 7). The activation handler is installed without `SA_ONSTACK` (`signal.cpp:286`), so it runs on the thread's own stack.

**Masks.** A new thread inherits its creator's signal mask (POSIX, `pthread_create`). The PAL sets no mask when it creates a thread (`thread.cpp:508-589`), and a registered thread has the activation signal unblocked (`sxs.cpp:92-93`; the functions that block and unblock it are at `signal.cpp:551-575`). So a native thread that a registered thread creates starts with what that thread had, normally nothing blocked. Wine then blocks what it needs on its own threads (section 4).

## 7. Suspension, and threads the runtime did not create

**It never suspends or signals them.** Collections, the managed debugger and thread abort reach only registered threads, through `SIGUSR1` (section 4). The exception thread suspends only a thread that faulted on its port (`machexception.cpp:958-989`) and a thread whose context the managed debugger sets (`machexception.cpp:1041-1056`). `MachMessage::GetThreadFromState` walks every thread of the task with `thread_get_state` (`machmessage.cpp:769-870`), but only for a forwarded message that carries no thread port. The runtime's own ports carry one (`machexception.cpp:270`), and nothing sets a thread-level port before the runtime's, so that walk does not happen.

**It reads every thread's registers.** `FlushProcessWriteBuffers` is `minipal_memory_barrier_process_wide` (`memorybarrierprocesswide.c:151`), which the PAL sets up at start (`pal.cpp:519-528`). On Apple it lists every thread of the task with `task_threads` and calls `thread_get_register_pointer_values` on each; the call is what forces the barrier (`memorybarrierprocesswide.c:160-176`). It suspends nothing, ignores a failed read, and aborts when it cannot get the list. It runs once in every `SuspendEE`, in `SuspendAllThreads` (`threadsuspend.cpp:3268`), and on arm64 three more times: again in `SuspendAllThreads` (`threadsuspend.cpp:3339`), in `ResumeAllThreads` (`threadsuspend.cpp:3564`) and in `RestartEE` (`threadsuspend.cpp:5394`), and also when the write barrier changes (`gcenv.ee.cpp:1039`, `1091`), when call counting stops (`callcounting.cpp:895`), when a profiler attaches (`profilinghelper.cpp:212`), for `Interlocked.MemoryBarrierProcessWide` (`MiscNativeHelpers.cpp:16-18`), and in the collector's card table and write watch (`card_table.cpp:818`, `softwarewritewatch.cpp:135`, `237`). So on arm64 every collection touches every guest, translator, Wine and render thread with one Mach call each, four times. Open (device) #3: the cost with a game's threads, and the call on a thread that Wine's server holds suspended.

## 8. Faults: what reaches the dispatcher

| Fault | On a registered thread | On any other thread |
|---|---|---|
| A null reference in managed code | The runtime throws a `NullReferenceException` through its port; the dispatcher never sees it | Cannot happen |
| Another fault in managed code | The runtime throws an access violation, even for an address in a guest reservation or the JIT pool, and nothing reaches the dispatcher | Cannot happen |
| A fault in native code: `SIGSEGV`, `SIGBUS`, `SIGILL`, `SIGFPE`, or `SIGTRAP` from a `brk` | The round trip of section 5, then the signal reaches the dispatcher, whose routes work as now | The signal reaches the dispatcher directly, as under Mono |
| A stack overflow | The runtime ends the app, in native code too: it prints "Stack overflow.", logs the stack on a thread of its own and ends the process through `PROCAbort` (`eepolicy.cpp:682-687`, `696-861`) | The dispatcher, as now |
| `abort()` in native code | `SIGABRT` reaches the dispatcher, whose runtime route hands it to the runtime's handler, which calls its saved action | The same |
| A fatal path of the runtime: an unhandled managed exception, `FailFast`, a fatal error or a stack overflow | `PROCAbort` puts `SIGABRT`'s saved action back over the dispatcher's and calls `abort()` (`exceptionhandling.cpp:4065-4067`, `4243-4254`, `excep.cpp:3500`, `process.cpp:454-465`, `eepolicy.cpp:936-943`) | The same, when the runtime is in that path |

So the dispatcher's runtime route sees native faults and aborts only, and every managed fault stays inside the runtime. Three consequences follow:

- **The JIT probe works where M3.1 put it.** The verification probe runs on `paneport.jit` ([jit.md](jit.md) section 7), which the runtime never registers, so its faults reach the probe route directly. `pp_test_jit_self_test` and the layout probes run from managed threads on the device test pages; their faults are native, so they reach the dispatcher after the round trip. S10.1.3 need not move the probe.
- **Managed code must not touch guest memory, the JIT pool or the probe's pages.** Under Mono the dispatcher saw such a fault first and routed it by its address; under CoreCLR the runtime takes it as an access violation. Only Paneport.Interop may use unsafe code (C-0010 section 2).
- **The round trip costs time** for a native fault on a registered thread: two exception messages, a suspension and two changes of state before the signal. It matters only for faults that come often; S10.1.4 measures it (section 14).

## 9. The crash record and the last-resort handler

**The order at start on the device.**

1. dyld runs the host framework's constructor, because the executable links the framework (C-0009 section 4). It installs the last-resort handler for each of the six signals that still has the default action, all six at that point ([signals.md](signals.md) section 5).
2. `coreclr_initialize` installs the runtime's handlers. For `SIGILL`, `SIGFPE`, `SIGBUS`, `SIGABRT` and `SIGSEGV` it saves the last-resort handler, and `SIGTRAP` keeps it.
3. `pp_init` installs the dispatcher, which saves the runtime's five handlers and, for `SIGTRAP`, the last-resort handler.

**How a fault ends the app.** The dispatcher's runtime route calls the runtime's handler, which on Apple always calls its saved action, the last-resort handler (section 3). That handler writes its record, puts the default action back and raises the signal again. The record says "A fault that the runtime did not handle." for a fault, "A stack overflow outside the guest path." for an overflow, and for `SIGABRT` "An abort: abort() was called, or SIGABRT was sent.", or instead the fatal text that the aborting thread logged in the last 10 seconds (`signal_handler.c:409-445`, `527-537`; [signals.md](signals.md) section 3). The signal stays blocked while the runtime's handler runs, as the runtime's action asks, so the runtime then runs its crash steps (section 3) and returns, the dispatcher returns, and the default action ends the app ([signals.md](signals.md) section 3). The record is complete before any of the runtime's crash steps run, as long as `System.Runtime.CrashReportBeforeSignalChaining` stays 0. M2.2 left M10.1 to confirm that the runtime saves a previous handler and calls it ([signals.md](signals.md) section 12), and the source confirms it.

**The runtime's own aborts.** `PROCAbort` puts back `SIGABRT`'s saved action, the last-resort handler, and calls `abort()`, so the last-resort handler writes the record and the dispatcher takes no part. The record is the abort's, "An abort: abort() was called, or SIGABRT was sent.", unless the aborting thread logged a fatal text in the last 10 seconds, which only an error line of the Wine fork writes, through the host's bridge (`session.c:308-313`; [signals.md](signals.md) section 3). A stack overflow on a registered thread therefore leaves that abort record, not "A stack overflow outside the guest path.".

**Mono's record-first rules.** Under Mono the dispatcher writes the record before it hands on every `SIGILL`, every `SIGSEGV` or `SIGBUS` above 4 KiB and every `SIGABRT`, because Mono's crash path writes none ([signals.md](signals.md) section 5). Under CoreCLR each of those reaches the last-resort handler, which writes the record again and replaces the first, after a second wait of up to 2 seconds in a cascade. The 4 KiB limit is Mono's and means nothing to CoreCLR, whose null area is a page. The record first still matters where the runtime saved something other than the last-resort handler. In the macOS test host the runtime installs its handlers before the host library is loaded, so it saved the default action, and its chain installs the default again and lets the fault repeat (section 3), leaving no record of Paneport's unless the dispatcher wrote one first. **C-0005 1.5 section 4** ("The crash record on the runtime route") adopts this, and S10.1.3 built it: under CoreCLR, the dispatcher writes the record before the runtime's handler only for a signal for which the constructor did not install the last-resort handler. Mono's rules stay until the Runtime migration gate has passed.

**The in-process crash report.** `EnableCrashReport`, off by default (`build-properties.md:611-627`), sets `DOTNET_EnableCrashReport=1` (`Xamarin.Shared.targets:2452`), and dotnet/macios then points the report's directory at the app's caches (`runtime.m:2595-2642`). The report runs inside the fatal path: it suspends the managed threads with `SuspendEE`, which sends `SIGUSR1`, and starts a watchdog thread (`crashreportstackwalker.cpp:513-535`, `752-763`, `779-780`). Microsoft's page on crash dumps says that dumps are not supported on iOS, which disagrees with dotnet/macios. Paneport's record does not need the report, so it stays off until M10.2 decides.

## 10. The JIT broker's debugger

**What the kernel does while it is attached.** debugserver attaches to a running process with `PT_ATTACHEXC` (LLVM's `MachProcess.mm:2832-2841`), which marks the process to receive its signals as exceptions (`mach_process.c:258`, `283`). XNU then delivers each signal of the traced process to the debugger as an `EXC_SOFTWARE` exception with the code `EXC_SOFT_SIGNAL` (`kern_sig.c:2722-2739`), and sends it through `bsd_exception`, which tries only the task's ports (`kern_sig.c:3495-3505`, `exception.c:964-987`). So the runtime's thread-level port for the debugger's group never sees a signal. debugserver, which holds the task's port, sees every signal first, each `SIGUSR1` of a collection included, and the thread waits until debugserver resumes it, with the signal or without it. **Inference:** the broker's debugserver, Apple's build of LLVM's (C-0006 section 1), attaches in the same way.

**Hardware faults.** On a registered thread a fault reaches the runtime's port first: a managed null reference is resolved without the debugger, and a native fault reaches the debugger's task port only after the runtime replies `KERN_FAILURE`. On other threads it reaches the task port directly. The broker's `brk #0xf00d` runs on `paneport.jit-pool` ([jit.md](jit.md) section 8), which the runtime never registers, so it reaches debugserver as it does now. The runtime computed its mask at start, with no debugger present, so its threads keep the debugger's group while the broker is attached (section 5); that changes nothing for the broker.

**Compared with Mono.** Mono suspended threads with Mach calls, which a debugger does not see, and took null references as signals, which reached the debugger first. CoreCLR does the reverse. The broker detaches before the Wine session starts (C-0006 section 1), so the window is the JIT request alone.

**Open (device) #4.** Whether the broker's script resumes a thread with its `SIGUSR1`. If it drops the signal, a collection during the request waits until each managed thread reaches a poll; if it stops the process, the request hangs. StikDebug's source is off limits, so a device run settles it: force collections while a managed thread computes, during the request. Every collection must complete, and the request must succeed.

## 11. Settings and what they cost

| Setting | Default | What it does | Recommendation |
|---|---|---|---|
| `DOTNET_INTERNAL_ThreadSuspendInjection` | 1 (`clrconfigvalues.h:457`) | 0 stops the runtime from sending `SIGUSR1`: `Hijack` only logs, and a collection waits until each cooperative thread reaches a poll (`threadsuspend.cpp:3363-3370`), with no limit on the wait (`threadsuspend.cpp:3297-3329`). Thread abort asserts that the signal is on (`threadsuspend.cpp:1392-1394`). Read once (`threadsuspend.cpp:5945-5946`), with the prefix `DOTNET_` or `COMPlus_` (`clrconfig.cpp:145-195`) | Keep 1: nothing else needs `SIGUSR1`. Measure 0 only if Open (device) #4 fails |
| `PAL_MachExceptionMode` | Unset | Leaves groups of section 5 out. With 4, managed faults go to the signal handlers, which on Apple hand every one on, so every null reference would end the app | Never set it |
| `System.Runtime.CrashReportBeforeSignalChaining` | 0 (`exports.cpp:370-372`) | 1 runs the runtime's crash steps before it calls the saved action (`signal.cpp:473-479`) | Keep 0, so that the record comes first. C-0005 1.5 section 4 ("The crash record on the runtime route") keeps it at its default of 0 on CoreCLR, as recelilious decided on 2026-12-18 |
| `DOTNET_EnableDumpOnSigTerm` | Unset | 1 writes a dump before the runtime ends the process on `SIGTERM` (`signal.cpp:881-895`) | Leave unset |
| `EnableCrashReport`, a build property | false | Section 9 | Keep false until M10.2 decides |
| `DOTNET_EnableDiagnostics`, `DOTNET_EnableDiagnostics_Debugger` | 1 (`clrconfigvalues.h:150-152`) | 1 starts the managed debugger's helper thread `.NET Debugger` and its transport at start; a failure of the transport is harmless (`debugger.cpp:1869-1915`) | M10.2 decides; 0 saves a registered thread |

**How to set one on iOS.** The app has no command line. dotnet/macios turns its `_BundlerEnvironmentVariables` items into variables that the generated `main` sets before the runtime loads (`Xamarin.Shared.Sdk.targets:934`; an example at `Xamarin.Shared.Sdk.props:315-317`), but that item is internal. The `-setenv` launch argument does the same for a launch from a development tool (`monotouch-main.m:310`, `381-392`). `System.Runtime.*` settings are runtime properties, which dotnet/macios builds into the app from `runtimeconfig.json` (`coreclr-bridge.m:373-397`). None is needed today, and M10.2 chooses the way if one ever is.

## 12. NativeAOT, for reference

NativeAOT on Unix installs handlers only for `SIGSEGV` and `SIGFPE` (`HardwareExceptions.cpp:591-599`), plus the activation signal, `SIGUSR1` on Apple (`PalUnix.cpp:1140`, `UnixSignals.h:9-12`), and ignores `SIGPIPE` (`PalUnix.cpp:442`). Its handlers chain (`UnixSignals.cpp:13-41`, `HardwareExceptions.cpp:553-583`). Its activation handler checks the sender's process ID but accepts 0 on every Apple target (`PalUnix.cpp:1084-1114`), and it calls `dispatch_allow_send_signals` too (`PalUnix.cpp:1119-1138`). It has no Mach exception handling. At start it sets the task's ports for `EXC_BAD_ACCESS` and `EXC_ARITHMETIC` to a null port, as a workaround for LLDB, except on tvOS (`HardwareExceptions.cpp:601-619`), which would also clear a debugger's task port for those exceptions at that moment. NativeAOT is not the app's runtime (the L10 brief, M10.1, Out).

## 13. The coexistence design

The brief's direction holds, with the additions that the survey shows. These are the rules that S10.1.2 proposed for C-0005 section 4 under CoreCLR. recelilious accepted them on 2026-12-18 as C-0005 1.5 section 4, which states each rule for the builds it holds for (Mono, CoreCLR or both) and wins where its words differ from this list. The list keeps the survey's reasons; each rule below names the contract's rule that carries it:

1. **The dispatcher keeps the six fault signals** ("The dispatcher owns the fault signals" and "Routing"), installed in `pp_init` after the runtime, and hands every fault outside the guest and probe routes to the action it saved: the runtime's handler for `SIGSEGV`, `SIGBUS`, `SIGILL`, `SIGFPE` and `SIGABRT`, and the last-resort handler for `SIGTRAP`. It never sees a managed fault (section 8).
2. **The runtime's signals are `SIGUSR1`, `SIGINT`, `SIGQUIT` and `SIGTERM`, and `SIGPIPE` stays ignored** ("The runtime owns its signals", "The forks never install handlers for them"). The host, the forks and the translator never install handlers for them and never send them inside the process, and no code blocks `SIGUSR1` on a registered thread while that thread runs managed code. Wine keeps `SIGUSR2`. DXMT's temporary handlers, which run on any macOS below 16 and never on iOS, are the one exception (section 4). C-0005 section 4 keeps it as its own rule, "The DXMT fork's temporal scaler path", until a change in the DXMT fork removes those handlers, and the ownership check makes no allowance for it.
3. **The runtime's Mach ports** ("The runtime owns its exception ports"). The thread-level exception ports of registered threads are the runtime's. Nothing else in the app sets a thread-level or task-level exception port, except the broker's debugger, which is gone before the session starts (C-0006 section 1): a task-level port would see the guest threads' faults before the dispatcher. Nothing sets `PAL_MachExceptionMode`.
4. **Guest and translator threads never attach to the runtime** (C-0004 section 1; the rule of that name in C-0005 section 4), now a requirement with reasons. An attached guest thread would get the runtime's port, and the runtime would take a fault on the guard page of its stack, which Wine handles to grow a Windows stack (`virtual.c:6030`, `6129`), for a stack overflow and end the app; its other faults would make the round trip; and every collection would send it `SIGUSR1`.
5. **Thread control stays on Mach calls** ("No `SIGUSR1` or `SIGQUIT` for thread control"), and the runtime suspends no guest thread (section 7).
6. **Managed code never touches guest memory, the JIT pool or the probe's pages** (section 8; "Managed code stays out of guest memory", which checks it by review and by a scenario of the interplay suite and of the device test).
7. **The ownership check of test builds** ("The ownership check") confirms who owns each signal and port. The contract's check is narrower than the survey's draft in two places and wider in one. It compares `SIGUSR1` and `SIGTERM` on both runtimes, and `SIGINT` and `SIGQUIT` only on iOS, because on macOS the class library may install handlers for them later. `SIGPIPE` has its own rule, because Wine ignores it in the first guest process: ignored on CoreCLR, ignored or as `pp_init` found it on Mono. And it runs twice, after `pp_session_start` and again when the first guest process reports its start. The fault signals, the main thread's exception port for `EXC_MASK_BAD_ACCESS` and the task's ports are compared as the survey said, each with what `pp_init` found, so the check holds on both runtimes. [signals.md](signals.md) section 15 shows what S10.1.3 built.
8. **The record before the runtime's handler**, under CoreCLR, only for a signal for which the constructor did not install the last-resort handler (section 9; "The crash record on the runtime route", which also keeps `System.Runtime.CrashReportBeforeSignalChaining` at 0, section 11).
9. **Nothing replaces Mono's crash-chaining call** ("What each runtime needs at start"). CoreCLR has no such switch and needs none, because on Apple its handlers always call the saved action (section 3). Instead, the device's start-up check shows that the runtime is CoreCLR, that the main thread has an exception port for `EXC_MASK_BAD_ACCESS`, that `SIGUSR1` has a handler that is not the dispatcher's, and that the constructor installed the last-resort handler for the five signals that the runtime then took over.

**What changes from Mono, in short.** The dispatcher no longer sees managed faults. A collection sends signals instead of suspending threads through Mach. Registered threads get the runtime's exception port, so their native faults reach the dispatcher after a round trip and their stack overflows never do. And the runtime's own aborts go past the dispatcher to the last-resort handler.

**The hang threshold on macOS is 2 seconds**, the device's ([signals.md](signals.md) section 9), so that macOS and the device are judged by the same number. If CI shows stalls of the runner that come near it, S10.1.4 changes it through the brief, with the reason.

## 14. Hand-over

**To S10.1.2, the contract proposal.** S10.1.2 did this, and recelilious accepted it on 2026-12-18 (C-0005 1.5, C-0010 1.4, C-0009 1.7, C-0012 1.2). Two bullets below changed in that review: DXMT's handlers stay as a named exception of C-0005 section 4, and the .NET 11 runtime for the 60-minute run was dropped from C-0009 section 2, because there is no local Mac (D1). That run moves to the verification of M10.2, which has the .NET 11 SDK in CI. What follows is the brief it worked from.

- C-0005 section 4: rules 1 to 9 of section 13. Rule 9 replaces "Mono's crash chaining is off", and the transition, Mono's rules until M10.2 merges and these after it, replaces the closing paragraph that assumes Mono. "No `SIGUSR1` or `SIGQUIT` for thread control" stays true.
- C-0010 section 1: CoreCLR is the default runtime of .NET for iOS in .NET 11 (`Xamarin.Shared.Sdk.props:47`), and asking for Mono there fails with `NETSDK1242` (`build-properties.md:14-20`). The interpreter properties are Mono's, and a CoreCLR build warns about them (`Xamarin.Shared.Sdk.targets:1674-1680`).
- C-0012 section 3: the signal dispatcher gate's row asks for null references caught as exceptions, guest faults on the guest path, no native crashes and no collector hangs, which still apply under CoreCLR, and for a record that confirms the call that turns off Mono's crash chaining. Only that last sentence names Mono; the start-up check of rule 9 can replace it. The criterion "Faults passed to the runtime" is not in the contract: it is in `SignalGate.Evaluate` (`SignalGate.cs:52-60`) and in L2 step 13 ([signals.md](signals.md) section 9), and S10.1.5 changes it (below).
- C-0005 section 4 and the forks: DXMT's temporary handlers (section 4) break rule 2 only on a macOS below 16: never on the device, and not in the harness or CI, which run macOS 27. The proposal offered to state rule 2 without exception if a small fix in the DXMT fork removed them first, or else to name that path; C-0005 section 4 names it.
- C-0009 section 4: the executable still links the host framework, which section 9 relies on. The runtime is a framework too, not linked statically as the L10 brief's risks say: dotnet/macios's size test of an iOS ReadyToRun build lists `Frameworks/libcoreclr.framework/libcoreclr` (`iOS-CoreCLR-R2R-size.txt:9-11`, `AppSizeTest.cs:66-77`, `ProcessRuntimeLibraries.cs:124-163`). How the host's import resolves under CoreCLR is for S10.2.4 to confirm.
- C-0009 section 3 and C-0003 section 3: a Release build for the device uses composite ReadyToRun by default (`Xamarin.Shared.Sdk.props:307-313`), with the compiled code in `Frameworks/<app>.r2r.framework` and the assemblies beside it (`iOS-CoreCLR-R2R-size.txt:33-53`), so "compiled statically into the executable" may no longer describe SteamKit2; S10.2.3 confirms it on Paneport's build.
- C-0009 section 2, for M10.1's 60-minute run before M10.2 (dropped, see above; M10.2 runs it with the .NET 11 SDK): a framework-dependent app such as the test application moves to the highest installed major version of the runtime with `DOTNET_ROLL_FORWARD=LatestMajor`, even when its own major version is installed, while `Major` moves only when it is not (Microsoft's runtime selection page, "Framework-dependent apps roll-forward"). The run therefore needs the .NET 11 runtime installed beside the pinned .NET 10 SDK, which C-0009 section 2 does not list. Whether `dotnet test` hands the variable to the test application is for S10.1.4 to confirm.

**To S10.1.3, the dispatcher.** The record-first rule of section 9; the check of rule 7, with its test hooks; the start-up facts of rule 9, which are which signals the constructor took and the main thread's exception port; and no move of the probe.

**To S10.1.4, the macOS suite.** macOS takes faults through Mach exceptions too, so it is a close model of the device: scenario 1's faults stay inside the runtime, and the dispatcher's runtime count stays 0 for them. Two things differ. The activation handler accepts a sender ID of 0 only on macOS (section 4). And in the test host the runtime saved the default action, not the last-resort handler, so scenario 8's record comes from the dispatcher's record first (section 9). Worth adding: a managed thread that faults through a host test hook inside a registered guest reservation, which shows the round trip of section 5 and measures it, and scenarios 2, 4 and 5 at once, which exercise the reads of section 7 on suspended threads. Open question 8 needs the same log of each collection's pause and suspension time as S10.1.5 keeps, from macOS, where no activation is lost. The hang threshold is in section 13.

**S10.1.5 did this** (verdict in `src/Paneport.Core/Gates/`, run in `tests/device/`; signals.md section 9): "Faults passed to the runtime" is a criterion on Mono only, and on CoreCLR the count is shown as no criterion; the start-up check of rule 9 is shown and is part of the verdict; the run adds a managed thread's fault in the reservation, the thread control loop, the ownership check and, on CoreCLR, timed collections of every generation. No native export is new, so the interface stays at minor 18. Events and log lines are not posted on the device, because the app's handlers carry them. What follows is the brief it worked from.

**To S10.1.5, the device test.** The verdict's criterion "Faults passed to the runtime" (`SignalGate.cs:52-60`) cannot hold under CoreCLR, where the runtime resolves every managed fault through its port and the dispatcher's count of faults passed to the runtime stays 0: keep it on Mono and drop or replace it on CoreCLR, or L10's device run fails although the dispatcher is right. The start-up check of rule 9 replaces "Crash chaining". The activations lost to a sender ID of 0 (section 4) cost tens of microseconds each, far below the heartbeat's beat of 100 milliseconds, so the run logs each collection's pause and suspension time instead (open question 8). Under CoreCLR the main thread's rounds no longer run on the dispatcher's alternate stack, because the runtime resolves them through its port. The gate counts Mono's generations 0 and 1 ([signals.md](signals.md) section 9), but CoreCLR has three, and its threshold for the large object heap is 85,000 bytes, so the pressure thread's 64 KiB blocks stay in the small object heap (Microsoft's page on the large object heap).

## 15. Open questions and how they get settled

| # | Question | Why the source cannot settle it | Settled by |
|---|---|---|---|
| 1 | Mach exceptions on the device | The compile check runs only in Microsoft's iOS build | Rule 9's start-up check, in S10.1.5's test on L10's device run; macOS in S10.1.4 |
| 2 | The round trip of a native fault on a registered thread, on the device | The iOS kernel's policy on exception ports and the cost on the phone | A scenario of S10.1.5: a managed thread faults through a host test hook inside a registered reservation, the guest path handles it and the run goes on; on L10's device run |
| 3 | The cost of reading every thread's registers at each collection, and the read of a suspended thread | It depends on the number of threads and on the kernel | S10.1.4's scenarios 2, 4 and 5 at once, on macOS; L10's device run with a game |
| 4 | `SIGUSR1` while the broker's debugger is attached | StikDebug's script decides, and its source is off limits | A device check during the JIT request (section 10), in M10.2's smoke run or in L10 |
| 5 | The runtime's stack-overflow path on iOS, with its 64 KiB stack | It is the device's behavior | A test-flavor action that overflows a managed thread's stack; the next launch shows the abort record of section 9 (L10) |
| 6 | The managed debugger's helper thread and transport in the sandbox | It is the device's behavior | M10.2's smoke run, which decides `EnableDiagnostics` |
| 7 | The host framework's constructor running before `coreclr_initialize` in the CoreCLR app | It depends on how M10.2's build links the executable | Rule 9's start-up check |
| 8 | How often an activation arrives with a sender ID of 0 on iOS, and what that adds to a collection (section 4) | It depends on how many signals are in flight at once, and each loss costs only tens of microseconds | S10.1.5 logs each collection's pause (`GCMemoryInfo.PauseDurations`) and, if the test flavor turns `EventSourceSupport` back on (an optimized build turns it off, `Xamarin.Shared.Sdk.targets:142`), its suspension time, from the runtime's `GCSuspendEEBegin_V1` to its `GCSuspendEEEnd_V1` event, read in process (`ClrEtwAll.man:3326`, `3336`). L10's device run compares them with S10.1.4's numbers on macOS, where no activation is lost. If no difference stands out from the spread between the two machines, the question is below what the device run can see, and accepted |

## 16. Sources

Public material consulted (C-0001 section 6):

**Microsoft's documentation.**

- .NET for iOS build properties, on `UseMonoRuntime` and `EnableCrashReport`: <https://learn.microsoft.com/en-us/dotnet/ios/building-apps/build-properties>
- What's new in .NET MAUI for .NET 11, on CoreCLR as the mobile runtime, composite ReadyToRun and the interpreter: <https://learn.microsoft.com/en-us/dotnet/maui/whats-new/dotnet-11>
- The breaking change that replaces Mono with CoreCLR on mobile: <https://learn.microsoft.com/en-us/dotnet/core/compatibility/maui/11/mobile-runtime-replacement>
- Collecting dumps on crash, which says dumps are not supported on iOS: <https://learn.microsoft.com/en-us/dotnet/core/diagnostics/collect-dumps-crash>
- Runtime configuration options for debugging and profiling: <https://learn.microsoft.com/en-us/dotnet/core/runtime-config/debugging-profiling>
- Runtime configuration options, on how settings take precedence: <https://learn.microsoft.com/en-us/dotnet/core/runtime-config/>
- Selecting the .NET version, "Framework-dependent apps roll-forward": <https://learn.microsoft.com/en-us/dotnet/core/versions/selection>
- The large object heap: <https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/large-object-heap>

**Releases.**

- dotnet/core, release `v11.0.0`: <https://github.com/dotnet/core/releases/tag/v11.0.0>, and the 11.0 release list: <https://github.com/dotnet/core/blob/main/release-notes/11.0/releases.json>
- dotnet/dotnet, release `v11.0.100`: <https://github.com/dotnet/dotnet/releases/tag/v11.0.100>
- dotnet/macios, release `dotnet-11.0.1xx-xcode27.2.11039`: <https://github.com/dotnet/macios/releases/tag/dotnet-11.0.1xx-xcode27.2.11039>
- NuGet, the iOS SDK pack and the workload set: <https://www.nuget.org/packages/Microsoft.iOS.Sdk.net11.0_27.2>, <https://www.nuget.org/packages/Microsoft.NET.Workloads.11.0.100>
- Pull requests: dotnet/runtime#109928 <https://github.com/dotnet/runtime/pull/109928>, dotnet/runtime#111804 <https://github.com/dotnet/runtime/pull/111804>, dotnet/macios#25050 <https://github.com/dotnet/macios/pull/25050>, dotnet/macios#26134 <https://github.com/dotnet/macios/pull/26134>

**dotnet/runtime, tag `v11.0.0`**, compared with `v11.0.1` and `v10.0.16`: <https://github.com/dotnet/runtime/tree/v11.0.0>. The short names above stand for these files:

- `src/coreclr/pal/src/exception/`: `signal.cpp`, `machexception.cpp`, `machexception.h`, `machmessage.cpp`, `seh.cpp`
- `src/coreclr/pal/src/thread/`: `thread.cpp`, `process.cpp`
- `src/coreclr/pal/src/init/`: `pal.cpp`, `sxs.cpp`
- `src/coreclr/pal/src/`: `configure.cmake`, `config.h.in`, `CMakeLists.txt`, and `include/pal/thread.hpp`
- `src/coreclr/pal/inc/pal.h`
- `src/coreclr/vm/`: `ClrEtwAll.man`, `threadsuspend.cpp`, `threads.cpp`, `threads.h`, `exceptionhandling.cpp`, `excep.cpp`, `excep.h`, `eepolicy.cpp`, `ceemain.cpp`, `jithelpers.cpp`, `gcenv.ee.cpp`, `callcounting.cpp`, `profilinghelper.cpp`, `crashreportstackwalker.cpp`, `finalizerthread.cpp`, `tieredcompilation.cpp`, and `eventing/eventpipe/ep-rt-coreclr.cpp` and `ep-rt-coreclr.h`
- `src/coreclr/debug/ee/`: `debugger.cpp`, `rcthread.cpp`
- `src/coreclr/gc/`: `card_table.cpp`, `softwarewritewatch.cpp`, `unix/gcenv.unix.cpp`
- `src/coreclr/runtime/MiscNativeHelpers.cpp`
- `src/coreclr/dlls/mscoree/exports.cpp`
- `src/coreclr/inc/clrconfigvalues.h`, `src/coreclr/utilcode/clrconfig.cpp`
- `src/coreclr/clrdefinitions.cmake`, `src/coreclr/clrfeatures.cmake`, `eng/native/configureplatform.cmake`, `eng/native/configurecompiler.cmake`
- `src/native/minipal/`: `memorybarrierprocesswide.c`, `debugger.c`
- `src/native/libs/System.Native/`: `pal_signal.c`, `CMakeLists.txt`
- `src/coreclr/nativeaot/Runtime/unix/`: `HardwareExceptions.cpp`, `PalUnix.cpp`, `UnixSignals.cpp`, `UnixSignals.h`

**dotnet/macios, tag `dotnet-11.0.1xx-xcode27.2.11039`**: <https://github.com/dotnet/macios/tree/dotnet-11.0.1xx-xcode27.2.11039>

- `runtime/`: `runtime.m`, `coreclr-bridge.m`, `monovm-bridge.m`, `monotouch-main.m`
- `dotnet/targets/`: `Xamarin.Shared.Sdk.props`, `Xamarin.Shared.Sdk.targets`
- `msbuild/Xamarin.Shared/Xamarin.Shared.targets`, `msbuild/Xamarin.MacDev.Tasks/Tasks/ProcessRuntimeLibraries.cs`
- `docs/building-apps/build-properties.md`
- `tests/dotnet/UnitTests/AppSizeTest.cs`, `tests/dotnet/UnitTests/expected/iOS-CoreCLR-R2R-size.txt`

**Apple's open-source XNU, tag `xnu-12377.121.6`**: <https://github.com/apple-oss-distributions/xnu/tree/xnu-12377.121.6>

- `osfmk/kern/exception.c`: `exception_triage_thread` and `bsd_exception`
- `osfmk/kern/ipc_tt.c`: a thread's and a task's exception actions
- `bsd/kern/kern_sig.c`: the sender's process ID stored per process, delivery of a traced process's signals, and `do_bsdexception`
- `bsd/dev/arm/unix_signal.c`: `sendsig`, which reads that ID and clears it
- `bsd/kern/mach_process.c`: `PT_ATTACHEXC`
- `bsd/sys/signal.h`: the signal numbers

**LLVM's debugserver, tag `llvmorg-20.1.0`**: `lldb/tools/debugserver/source/MacOSX/MachProcess.mm`, `MachProcess::AttachForDebug`: <https://github.com/llvm/llvm-project/tree/llvmorg-20.1.0/lldb/tools/debugserver>

**POSIX** `pthread_create`, on the new thread's signal mask: <https://pubs.opengroup.org/onlinepubs/9799919799/functions/pthread_create.html>

**Paneport's forks**, at the pins of section 1: the Wine fork's `dlls/ntdll/unix/signal_arm64.c`, `dlls/ntdll/unix/server.c` (`server.c` above), `dlls/ntdll/unix/paneport.c` (`unix/paneport.c`), `dlls/ntdll/unix/virtual.c`, `server/mach.c`, `server/thread.c` and `server/paneport.c`, <https://github.com/recelilious/Paneport-wine>; and the FEX fork's `Source/Windows/ARM64EC/Module.cpp`, `Source/Windows/Common/Threads.cpp` and `Source/Windows/Common/FEXUnixLib.cpp`, <https://github.com/recelilious/Paneport-FEX>; and the DXMT fork's `src/winemetal/unix/winemetal_unix.c`, <https://github.com/recelilious/Paneport-dxmt>.

**Paneport's own sources**, at `main`'s `e2e65ea`: `src/native/host/signals/signal_handler.c`, `src/native/host/session.c` and `src/Paneport.Core/Gates/SignalGate.cs`.

**Paneport's own documents**: C-0001, C-0004, C-0005, C-0006, C-0009, C-0010 and C-0012; [signals.md](signals.md), [interop.md](interop.md), [jit.md](jit.md), [single-process-wine.md](single-process-wine.md); and the L2 evidence record of the signal dispatcher gate, [2026-12-05-l2-signal-dispatcher.md](../evidence/2026-12-05-l2-signal-dispatcher.md).
