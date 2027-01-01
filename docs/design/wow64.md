# 32-bit Programs

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-22T12:15Z |

Back to the [design index](README.md).

This document describes how a 32-bit x86 program runs on Apple silicon, where nothing can be mapped below 4 GiB, and how a program without relocations gets its base. It belongs to M7.3 ([L7 brief](stages/L7-steam-library.md)). The decision that 32-bit programs run through FEX's WoW64 module is C-0004 section 2.

## 1. The parts

| Part | Where | What it does |
|---|---|---|
| `wow64.dll`, `wow64win.dll` | Wine fork, ARM64 PE | Turn the system calls of 32-bit code into 64-bit ones, with their pointers |
| `libwow64fex.dll` | FEX fork, ARM64 PE | Translates the 32-bit code. Wine names it in `HKLM\Software\Microsoft\Wow64\x86`, whose value comes from `loader/wine.inf.in` |
| `ntdll.so` and the other Unix libraries | Wine fork | Reserve the window, map the program into it, and serve the 32-bit Unix calls |
| The i386 modules | `lib/wine/i386-windows` of the Wine build, `wine/i386-windows` of the app | The DLLs that the program loads. DXMT's `d3d11.dll`, `dxgi.dll` and `d3d10core.dll` take the place of Wine's, and `winemetal.dll` joins them ([graphics-dxmt.md](graphics-dxmt.md) section 6) |

`wow64.dll` loads the emulator by the registry value and calls 22 of its exports. `eng/mac/build-fex.sh` holds that list and fails when one is missing.

## 2. The window

Wine's WoW64 layer takes a 32-bit pointer for a host address whose upper half is zero. Apple systems keep the low 4 GiB of every process unmapped, so that rule cannot hold there. Each 32-bit process gets a **window** instead: 4 GiB of host addresses that start at a multiple of 4 GiB, the base `B`. The address `a` of the program lies at the host address `B + a`.

- **Both directions are cheap.** Host to program is a truncation to 32 bits, as before, because the low half of `B` is zero. Program to host adds `B`.
- **The edges.** 64 KiB on each side of the window stay inaccessible, and so do the lowest and the highest 64 KiB inside it. An access that runs over an end faults and reaches nothing of the host.
- **When.** Wine reserves the window right before it maps the first image, when that image turns out to be a 32-bit one (`map_image_view`). A 64-bit program never has one. A .NET program for any CPU, whose header is 32-bit but whose process is 64-bit, drops its window again.
- **Where.** `virtual_take_window` tries the multiples of 4 GiB from the lowest. In a session it tries free addresses first and then the addresses that Wine reserved for itself; the session's budget of [single-process-wine.md](single-process-wine.md) section 4 stays for the rest.
- **No room.** The program does not start. The host's log says `wow64 window: no room` with the reason, and the exit code is `STATUS_NO_MEMORY`.
- **The host knows it.** In a session the window is registered as a guest reservation through the bridge (C-0005 sections 3 and 4), so a fault inside it takes the guest path of [signals.md](signals.md). Wine's threads carry the thread mark already.
- **Nothing in it is executable.** Wine drops the execute permission of every page of the window. The program's code is only data for the translator.

## 3. Pointers in Wine

`include/wine/wow64window.h` of the fork gives `ULongToPtr` a new meaning in the code that includes it: `wow64.dll`, `wow64win.dll` and the Unix libraries. It adds `B`, except in two ranges that Windows code uses for numbers: below `0x10000` (NULL, atoms, resource names) and from `0xffff0000` (`-1` and its neighbors, and the handles of window procedures).

- **Where `B` comes from.** The 64-bit TEB of a 32-bit process lies in the window beside the 32-bit one, so the upper half of its address is `B`. No global variable is needed on the PE side, and the rule holds for several Windows processes in one host process (M8.1).
- **Handles are not pointers.** A handle is sign-extended and never moved. The places that widened a handle with `ULongToPtr` use `LongToHandle` or `UlongToHandle` now.
- **Messages.** `dlls/wow64win/window32.c` knows which parameters of a window message and of the one- and two-parameter window calls are pointers, and moves only those.
- **The memory manager.** In a process with a window, an address or a limit below 4 GiB that reaches the memory manager is one of the program, because the host has nothing there. That covers the image bases, which are read from files, and the limits that the graphics libraries pass.
- **Pointers in 64-bit fields.** Winsock passes the addresses of its buffers to the Unix side in fields of 64 bits (`include/wine/afd.h`), so they go past `wow64.dll`. `socket.c` moves a value below 4 GiB, which can only come from a 32-bit program. `nsi.dll` does the same in single-process mode, where it calls the Unix library of `nsiproxy.sys` in place of the driver, and that library's entry for 32-bit programs moves the two addresses.
- **The 64-bit PEB.** The 32-bit `ntdll` writes the addresses of the code page tables into it, for `win32u` on the Unix side, and adds `B` itself (`dlls/ntdll/locale.c`). Without that, a 32-bit process had no window station and could make no window.
- **Shared user data.** 32-bit code reads `KUSER_SHARED_DATA` at `0x7ffe0000`. The page has a second, read-only view at `B + 0x7ffe0000`, so those reads need no help from FEX, unlike those of 64-bit programs ([runtime-macos-harness.md](runtime-macos-harness.md) section 3).
- **The display driver.** `wineios.drv` has one Unix call, which takes no argument, and never calls back into the PE side. Its i386 module needs no conversion.
- **DXMT** has its own rule for the pointers in its Unix calls ([graphics-dxmt.md](graphics-dxmt.md) section 6).

**The memory of another process.** The address that a 32-bit program gives for it reaches the server as one of the caller's own window, like every pointer that the program passes. Since S8.1.4 a session runs several processes, so the server moves the address into the window of the other one (`get_process_address` in `server/process.c`). The case `x86_child_code` writes into a child that way.

**Known limits.** The generated thunks of OpenGL and Vulkan take some numbers for pointers: OpenGL the offsets into a bound buffer, Vulkan its handles. In a window those numbers would be moved, so neither works for 32-bit programs. The app has neither of them: Wine is configured without OpenGL, and `winevulkan` is not among the modules built for iOS. A build that adds one has to change its thunks first.

## 4. Memory in FEX

FEX's 32-bit mode computes an address in 32 bits and used it as a host address. With a window, one host register holds `B`, and every access to the program's memory adds it. The addresses that FEX keeps for its own use, such as the block lookup and the call stack, are the program's; those that Wine passes to it, in the memory notifications and in faults, are the host's, and the WoW64 module converts them at that border.

FEX's other memory, such as its heaps and lookup caches, lies outside the window: the module asks Wine for addresses above those of the program (`ReserveAligned` and `VirtualAlloc` in `Source/Windows/Common/WinAPI/Alloc.cpp`). Its first requests come before it has read where the program's addresses end, and name no limit; Wine puts a request of 64-bit code without a limit outside the window too.

The memory of the generated code comes from Wine with the attribute `MEM_EXTENDED_PARAMETER_EC_CODE`, as that of the ARM64EC module does: from the JIT code pool in a session with one, else from `MAP_JIT`. The fork accepts the attribute in a 32-bit process on ARM64 only for a request that names no address and no limit, and `wow64.dll` refuses it in every request of the program, for its own process or another one, with `ERROR_INVALID_PARAMETER`. So no program gets memory that it cannot reach.

**Code that the program changes.** The WoW64 module watches the program's code as the ARM64EC module does ([runtime-macos-harness.md](runtime-macos-harness.md) sections 2.1 and 3.1): Wine takes the write permission from the 16 KB host page that holds translated code. A write by the program faults, and FEX drops the translations of the page and lets the write run again. A write by a system call, such as a `ReadFile` into code, ends the watch in Wine. FEX then drops the translations when the call returns, and also when 32-bit code runs inside the call, as a completion routine, a window procedure or an exception handler does. The watch works with host addresses, so FEX moves them out of the window before it looks for its translations. The case `x86_jit` checks writes by the program, a write by a system call (`syscall-write`) and a completion routine that runs code which arrived inside its own call (`apc-write`). FEX also looks for ended watches each time it enters its compiler: with that look alone `apc-write` still passes, and with neither it fails. No case checks a window procedure or an exception handler there.

**Code that another process changes.** An emulator keeps its translation of code, so Wine leaves a note in shared memory for the emulator of the process whose memory another one changed. The note holds the program's own address, and the reader adds the base of its own window.

Two gaps are the same for 64-bit programs, come from the sources that the forks started from, and are open:

- **A view of a section that is mapped with the right to run.** Wine tells the emulator of views of images only, so code in a view of data faults until the program calls `VirtualProtect` on it. Runtimes that keep one writable and one runnable view of their code need this.
- **When a note is read.** The emulator reads the notes when a system call begins and before it translates new code. A program that waits for the one that changes its code runs the old translation until its next system call.

**Threads that another thread suspends.** FEX guards its list of threads and its records of code with one lock. A thread holds it from before to after each system call that allocates, frees, protects or unmaps memory, while it handles lost watches, and while it prepares itself at its start. A garbage collector suspends threads and then allocates memory itself, and `TerminateThread` suspends its thread first. When the thread stopped with the lock, the other one waited for it for good. Since the fork's `d8e0c45`, a thread of a 32-bit program counts as being in a callback (`InSyscallCallback`) while it holds the lock or waits for it. Wine then only sets its doorbell, and it stops at its next block, without the lock. For 64-bit programs ntdll marks the calls itself, but Wine heeds the mark only when the thread has a doorbell, which it got at the end of its start. Since `5dc8715` it has one from the beginning. The cases `x86_suspend_alloc` and `suspend_alloc` hang without these two changes.

One path keeps the fault. For `P5R.exe` alone, a read of a file into memory that is writable and runnable at once holds the lock from before the read to after it (`BTCpu64NotifyReadFile`), and ntdll marks only the two calls around the read. A thread that is suspended during such a read stops with the lock.

**Threads that are suspended in their last steps.** A thread that ends frees what FEX kept for it, and takes two more locks for that: those of the pool of the translator's buffers and of the overcommit tracker. Any thread that translates new code needs the first one. Up to the fork's `5fa84df` a thread of a 32-bit program had no mark any more at that point, so it stopped with the lock. A thread of a 64-bit program had its doorbell in the memory that it had just freed. Wine wrote to it, faulted in its signal handler and ended the thread there. Since `282197f` a thread has a mark or a doorbell on its stack for its last steps, and keeps FEX's outer lock until all is freed. A suspension that comes then ends with the thread. The cases `x86_thread_ends` and `thread_ends` hang without this. The WoW64 module also reads the notes of other processes before it looks at the doorbell, not after: a suspension that came during that work was held back, and the thread then went into a system call that can wait for good.

**Two waits with one alert.** Each thread has one alert, which ends its wait in ntdll. In a 32-bit program two ntdlls wait with it: the 32-bit one for the program, and the 64-bit one for FEX's own locks. The 32-bit ntdll puts the thread on a list and then makes the system call that waits. If FEX waits for a lock in between, to find or translate the next block, it can take the alert that was meant for the program. The thread is off the list by then, so nobody wakes it again. A critical section goes on after its limit of 5 seconds, and an SRW lock or a condition variable without a limit never does. Since the fork's `d7212ab` a thread notes that it waited for FEX, and alerts itself before its next system call. At worst a wait of the program then ends early, which every user of these waits must expect. 64-bit programs need none of this: their ntdll is ARM64EC code, so FEX does not run in the middle of its waits. The case `x86_lock_wake` fails without this.

**The cache of translated blocks** ([runtime-ios.md](runtime-ios.md) section 4.7), which no session of the released app turns on, adds one system call under a lock of FEX. A thread that needs a block reads it from the cache's file while it holds `CodeInvalidationMutex`, which threads that compile share. It does not hold the lock on FEX's list of threads (`ThreadCreationMutex`). A suspension cannot stop it there. In a 64-bit program the dispatcher marks the whole call of the compiler as a callback (`InSyscallCallback`), so ntdll sends no notice of the read either, and a thread of a 32-bit program counts as running translated code (`InSimulation`) until its next system call. Under the same lock a hit changes the protection of the program's pages and takes room in the code buffer, as the compiler does without the cache. The cache maps no file, because that needs FEX's Unix library, which the app does not have.

New blocks are written by a thread of the cache's own. It holds no outer lock of FEX, and none of the cache's locks while it reads or writes, only the locks on the two files. FEX has no state for this thread, so the notices of its own system calls return at once and take no lock. It has no doorbell either. A program that suspends every thread that it finds in its process therefore stops this one at once, perhaps with the lock of the cache's index or of its queue, and a thread that compiles then waits until the writer is resumed. A garbage collector suspends only the threads that it knows.

**Threads that are suspended while another process changes their memory.** `VirtualAllocEx`, `VirtualProtectEx` and `VirtualFreeEx` leave two notes, one from before the change and one from after it. The first took FEX's lock and the second gave it back, as in the program's own calls. But any thread may read either note, and only one may come, because the other process can end in between, or because the list is full. The lock, or the mark of the 32-bit module, then stayed with a thread that had long gone on, and the program hung when that thread was suspended. Since `c778457` the first note takes no lock, and the second takes it for its own work only.

Nothing is lost by that. In a call of the program itself, the lock keeps other threads from handling a write to code between the change and its record. Another process does not wait until its notes are read, so its change can be long done when the first one is, and the lock never covered it. The gap between the change and the reading of the notes is the one described above. The cases `remote_suspend` and `x86_remote_suspend` check this.

**When a 32-bit game is slow, look at its copies through x87 first.** A pair such as `fld qword [a]` and `fstp qword [b]` was a plain load and store until the FEX fork's `c61e91b`. Since then FEX converts the number to 80 bits before the store, as a handler of a fault there must find it. On the Linux build under qemu each pair takes about 24 ns more, 8 times as long as before. The way to make it fast again, not built yet: leave the conversion out when the pair stands back to back and has one size, and note in the table from host to guest addresses which host register holds the number. FEX then converts it only after a fault, so the pair costs what it did before, and handlers still see the right state. `X87ReducedPrecision` avoids the cost too, but gives up the repair for x87.

## 5. Programs without relocations

A program that was linked without relocations runs only at its preferred base.

- **64-bit.** The usual base is `0x140000000`. `pp_init` reserves up to 320 MiB there before anything else can take it, and Wine hands the range to the program ([native-host.md](native-host.md) section 3).
- **32-bit.** The usual base is `0x400000`, in the program's own new window, where nothing else has been mapped.
- **When the base is taken.** Upstream starts such a program in another process, which a session cannot do. The fork refuses it: the log says `main image: the program has no relocations, and its base 0x… is taken`, and the exit code is `STATUS_CONFLICTING_ADDRESSES`. A program with relocations is moved, as before. For a 64-bit program, closing the app and opening it again usually helps ([runtime-ios.md](runtime-ios.md) section 6.3).

**What a tester reads.** Every start in a session logs one line with the address of the program, the base that it wants, and whether it has relocations: `main image: mapped at 0x…, wants 0x…, with relocations`. A 32-bit program logs its window before it: `wow64 window: base 0x… size 0x100000000`. Both are lines of information, so they are in the in-app console, in the session record and in its export ([session-flow.md](session-flow.md) section 8), and neither holds a path.

## 6. The prefix and the app

`wineboot` starts a 32-bit process that fills `C:\windows\syswow64` and the 32-bit half of the registry. It needs the emulator, so `eng/mac/make-template-prefix.sh` puts `libwow64fex.dll` beside Wine's modules first, and fails when `syswow64` stays empty. The template lists the i386 modules in its marker instead of holding them, as it does the ARM64 ones, and the app's installer copies them from `wine/i386-windows` ([runtime-ios.md](runtime-ios.md) section 7).

`libwow64fex.dll` is an ARM64 module, so it lies in `wine/aarch64-windows`. `eng/bundle-layout.json` requires both folders.

A prefix that an earlier version of the app installed names an emulator that the app lacks, and has no 32-bit half of the registry. The update adds both, by the marker's `registry` list ([runtime-ios.md](runtime-ios.md) section 7).

## 7. The session

`pp_session_start` takes `PP_ARCHITECTURE_I686`, and the app passes it for a title whose program is 32-bit. The image decides what runs, so the value names the first program and changes nothing else in the fork. No function and no member was added, so the interface's version stays (C-0005 section 1).

## 8. Tests

The harness's cases carry the member `architecture`, and the i686 builds of the test programs run in cases whose names start with `x86_`. `taken_addresses` makes the harness's child take addresses before the host starts ([tests/runtime/README.md](../../tests/runtime/README.md)).

| What | Case |
|---|---|
| Memory across the program's addresses, also above 2 GiB | `x86_loader_report`, `x86_loader_report_fixed` |
| Exceptions, with faults in the program's own memory | `x86_vectored` |
| Generated and changed code, and no executable page outside the pool | `x86_pool_requests`, `x86_pool_evict` |
| Winsock over the loopback address, with each kind of pointer that it passes on | `sockets`, `x86_sockets` |
| The modules that Unity, large C++ and GameMaker games import, and `crypt32`'s Unix library, from the app's shape of the runtime | `x86_crypto`, `x86_modules_unity`, `x86_modules_unreal`, `x86_modules_gamemaker` |
| The network adapters and TLS, whose Unix libraries convert the program's pointers | `x86_adapters`, `x86_tls`, `x86_tls_host_roots` |
| Aligned memory beside small gaps, from both ends of the window | `x86_aligned` |
| FEX's cache of translated blocks, each compared with a new translation | `x86_block_cache_validation` |
| Sections of 4 KiB, as games have them, so that code, constants and data share a page of 16 KiB | `x86_sections` |
| A program with megabytes of code, and 80 threads of one, each with a heap of FEX's | `x86_compile`, `x86_compile_threads` |
| The display driver: the monitor, its modes, a window, its messages and its image | `x86_window` |
| The picture of a Direct3D 11 program after the swap chain changes its size | `x86_d3d11_triangle_resize` |
| The Direct3D 11 calls that few games make, and Direct3D 12 refused | `x86_d3d11_calls`, `x86_d3d11_calls_d3d12_first` |
| Picture, sound, gamepad and the answers about memory in one program, as in a small game | `x86_smoke` |
| Keyboard, mouse and raw input, whose structures `wow64win` converts | `x86_input` |
| Gamepads through XInput | `x86_input`, `x86_input_xinput1_3`, `x86_input_xinput9_1_0`, `x86_smoke` |
| Sound through WASAPI and through XAudio2 | `x86_audio_wasapi`, `x86_audio_xaudio2` |
| The x87 unit, in both precisions of FEX | `x86_x87`, `x86_x87_reduced` |
| 512 threads that start and end | `x86_thread_churn` |
| Values in x87 and MMX registers over a fault that a handler repairs | `x86_x87_fault`, not with `X87ReducedPrecision` |
| The carry and the direction flag over such a fault | `x86_flags_fault` |
| Suspending and ending threads that allocate memory, and suspending threads during their start | `x86_suspend_alloc`, and `suspend_alloc` for 64-bit programs |
| Suspending threads in their last steps, while others translate new code | `x86_thread_ends`, and `thread_ends` for 64-bit programs |
| Waking a thread that waits for an SRW lock, a critical section or a condition variable, while FEX waits for its own locks | `x86_lock_wake` |
| Suspending threads after and during another process's changes to the program's memory, in single and in pool mode | `x86_remote_suspend`, and `remote_suspend` for 64-bit programs |
| DirectWrite, whose Unix library has 32-bit entries of its own | `x86_text_directwrite` |
| Text drawn with GDI, also by processes of which one ends while another draws | `x86_text_gdi`, `x86_text_gdi_pair` |
| A dialog with the system's controls, whose state and window procedures are pointers that go to `win32u` as numbers | `controls`, `x86_controls` |
| Code that the program, a second thread or a system call writes over, and faults and suspensions in generated code | `x86_jit`, `x86_jit_multiblock_off` |
| No room for a window | `x86_no_window` |
| Direct3D 11 through DXMT's i386 modules, with the layer's pixels read back | `x86_d3d11_triangle` |
| What a 2D game draws, compared pixel by pixel, and what one of its draws costs | `x86_d3d11_draws`, `x86_d3d11_load`, `x86_d3d11_load_tso_off` |
| What the engine of a 3D game draws, computes and presents, and the pipelines that Metal refuses | `x86_d3d11_scenes`, `x86_d3d11_scenes_linear`, `x86_d3d11_scenes_msaa`, `x86_d3d11_compute`, `x86_d3d11_compute_refused`, `x86_swap_chains`, `x86_swap_chains_fullscreen`, `x86_swap_chains_borderless` |
| Stream output from a vertex shader | `x86_d3d11_stages` |
| What a shader reads and writes at the edges of Direct3D's rules | `x86_d3d11_rules` |
| Direct3D 10, its state block and effects, its swap chain, and Direct2D with text | `x86_d3d10_draws`, `x86_d3d10_block`, `x86_d3d10_gaps`, `x86_d3d10_window`, `x86_direct2d`, `x86_direct2d_text`, `x86_direct2d_gaps` |
| Saves and the registry over two sessions, and the region | `x86_saves_device`, `x86_region_japanese` |
| A game that is asked to close with Alt+F4 | `x86_closing` |
| A game that cannot run: a DLL or a function is missing, address 0 is read, or the .NET Framework is needed | `x86_missing_dll`, `x86_missing_function`, `x86_null_read`, `x86_dotnet_entry` |
| A 32-bit program that starts 32-bit programs, in every mode since S8.1.4 | `x86_child_start`, `x86_cross_process`, `x86_child_suspended` |
| A program that changes code which its 32-bit child has already run, in single and in pool mode. In multi mode the server cannot write to a page whose write permission the watch of the child's translator took | `x86_child_code`, and `child_code` for 64-bit programs |
| The lines of the host's log about the program's address and its window | `main_image_line`, `x86_main_image_line` |
| A 64-bit program at its fixed base, and with the base taken | `loader_report_fixed`, `loader_report_fixed_taken` |

The device test flavor carries fifteen of the i686 programs, as `x86_<name>.exe`, and its console starts them like the others. `x86_smoke.exe` passed on the iPhone on 2026-12-26, the first 32-bit program there ([L7 brief](stages/L7-steam-library.md), session log); the others have not run on it yet.

**32-bit exceptions.** clang cannot compile `__try` for `i686-w64-mingw32`, and we write no exception frames by hand. `vectored.exe` uses a vectored handler, and reaches frame-based handling through Windows' own functions: `IsBadReadPtr` and the unhandled exception filter.

**Off Apple systems**, where the low 4 GiB are usable, a 32-bit process has no window. `PANEPORT_WOW64_WINDOW=1` asks for one, so that the code can be tested on ARM64 Linux.

## 9. Sources

- The Wine fork from `5689fac` and the FEX fork from `52cc730` to the commits that the submodules name: `dlls/ntdll`, `dlls/wow64`, `dlls/wow64win`, `dlls/ntdll/unix`, `server/mapping.c`; `Source/Windows/WOW64`, `FEXCore/Source/Interface/Core`.
- [process_and_memory_model.md](../research/process_and_memory_model.md) Q3 and Q4, [wine_on_ios.md](../research/wine_on_ios.md) KQ2, [x86_to_arm_translation.md](../research/x86_to_arm_translation.md) KQ2 and KQ5, with the public sources that they list.
- LLVM bug 25379, for the `__try` of i686 targets.
