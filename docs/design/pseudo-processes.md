# Pseudo-Processes

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-15T04:07Z |

Back to the [design index](README.md).

This document is the design of stage M8.1, written in its first small stage, S8.1.1 ([L8 brief](stages/L8-dock-alpha.md#m81-multiple-pseudo-processes)). M8.1 lets more than one Windows process live at once in the single iOS process, so that a launcher or the Dock host and the game that it starts run together (C-0004 section 1). Before M8.1 a session ran one Windows process ([single-process-wine.md](single-process-wine.md), M4.3 and M4.4). The document holds the inventory of the process-wide state that several processes would share, how each piece becomes per process or stays shared, the POSIX state of a pseudo-process, the path that replaces `fork` and `exec`, what works between pseudo-processes, what the JIT code pool means for several of them, the helper policy, the steps from S8.1.2 to S8.1.7, the contract passages that belong to the stage, and the questions for recelilious. Where this document and a contract differ, the [contracts](../contracts/README.md) win.

The design comes from Wine's, FEX's and DXMT's own source, read through Paneport's forks, and from Apple's public documentation. The research note [process_and_memory_model.md](../research/process_and_memory_model.md) was read for it too, together with the lines that summarize source files of products that C-0001 section 6 names. Such lines are no basis for a design. Section 14.1 says what was read, which parts of this document agree with something in those lines, and which basis of its own each of these parts has or still lacks.

## 1. Scope and state

- **In M8.1:** the per-process state of Wine's Unix side and its re-indexing (S8.1.2); the POSIX state of each pseudo-process (S8.1.3); a `CreateProcess` path that starts a pseudo-process with its own wineserver connection and never forks or execs (S8.1.4); handles, waits, pipes, shared memory and exit codes between pseudo-processes (S8.1.5); the helper policy (S8.1.6); our own multi-process Win32 programs and their harness cases (S8.1.7). The harness's trap of `fork`, `exec` and `posix_spawn` stays on.
- **Not in M8.1:** the Dock host (M8.2); tuning and launcher-service titles (M8.4); any crash isolation between pseudo-processes; a second iOS process or an app extension (C-0004 section 1); 32-bit processes, which M7.3 brings and section 5 only keeps room for.
- **State.** This document is the whole of S8.1.1. recelilious answered its eight questions on 2026-12-21, and the sections that the answers settle say so (section 13). The code of S8.1.2 to S8.1.4 changes the memory layer of the Wine fork, `dlls/ntdll/unix/virtual.c`, which layout D2 of the JIT code pool changed last, so that code was held until D2 had run on recelilious's phone. It has run, as designed: in the device sitting of L4 and L5, from 2026-12-17 to 2026-12-20 ([#190](https://github.com/recelilious/Paneport/pull/190)), the console program and the Direct3D 11 triangle each kept their images in the one image region, and no image was refused (section 9.5). recelilious approved the fork changes of M8.1 on 2026-12-22. S8.1.7's programs and the inventory check of section 3.3 change no fork.
- **What is built.**
  - The first test programs of S8.1.7.
  - The release of each thread's Mach send right at its end (sections 6 and 10.1), in the Wine fork's commits `d6a1ae65` and `05a277f9`.
  - S8.1.2, in the Wine fork from commit `9c07cf0e` to `631266d0`, a range that also holds S8.1.3 and merged work of other stages. Each process has a record in a table (section 4). The locks that a thread holds are counted (section 10.1). Each view has an owner (section 5.1). The reaper joins an ended process's threads and frees its memory (section 5.4). And win32u, `wineios.drv`, `winecoreaudio.drv` and `opengl32.so` keep a state for each process (sections 4.6 and 7.5).
  - S8.1.3, in the same range: a listing goes through the folder's descriptor, the server finds no thread by its Unix pid, a process's memory counters come from its views, and the session logs the limit of descriptors (section 6).
  - S8.1.4, in the Wine fork after `631266d0` up to `3700902e`, with corrections up to `0bbea483`, in the DXMT fork up to `bafcbc29`, with one more in `523fc633`, and in the host's interface 1.23 with version 11 of the bridge. A program of the session starts another one, and the host hears of each (section 7). The roles of the processes decide when the session ends (section 7.4). A thread that has ended leaves only where it holds no lock (section 10.1). Each process has a share of the JIT pool (section 9.2). A program that can run at any base leaves the usual base of 64-bit programs free for one that cannot (section 5.2).
  - S8.1.5: tests of what one process does in another, and of what the screen shows after an end (section 8). They needed one change of the Wine fork, `ad2fdc3b`, so that the server reaches a thread that sleeps.
  - S8.1.6, in the Wine fork's commits `4aa72e15` and `bf084637`, and in the schema of the compatibility entries. A session refuses the programs that it has no use for, and it starts the installers of runtimes as helpers (section 10.2).
- **What came last:**
  - The memory of a thread goes only once the system has ended the thread, in the Wine fork's commits `26d97943` and `0bbea483` ([#258](https://github.com/recelilious/Paneport/pull/258)). Before that the app could end by signal 4 (section 10.1).
  - A suspended thread goes on to the end of its system call, so that it stops without a lock that other processes or the server need (section 10.1), in the Wine fork's commits `d6ac7cd8` to `f45eb3f9` ([#265](https://github.com/recelilious/Paneport/pull/265)).
  - An `abort` or a failed assertion in a system call fails that call alone, and an `abort` of the C library's own ends the app with a crash record (section 10.1), in the Wine fork's commit `577f20bb` ([#270](https://github.com/recelilious/Paneport/pull/270)). recelilious approved this change on 2026-12-24.
- **What has run.** S8.1.2 to S8.1.6 have run on macOS and in the fork's Linux x86-64 build, there with a stand-in for the app's host. **Nothing of S8.1.4 to S8.1.6 has run on an iPhone.**
  - **All of S8.1.2 to S8.1.6 with the repair of `abort`, on macOS,** in CI run 51558977702 of 2026-12-24, with the forks that `main` has since then: Wine at `0ab3a5d3`, FEX at `5dc87156` and DXMT at `30cab1bd`. Every case that ran passed, those of other stages among them: 402 in single mode, 243 with the JIT pool, 3 in a small address map and 25 in multi mode. The planted case in which the C library calls its own `abort` ended the app by signal 6 with a crash record, as it must. In the build for the iPhone, no Unix library but `wineserver.so`, whose threads run no program, takes `abort` from the C library.
  - **All of S8.1.2 to S8.1.6, on macOS,** in CI run 51445595027 of 2026-12-23, with Wine at `efb1ff4b`, FEX at `86ce89bf` and DXMT at `0288a402`. Every case that ran passed, those of other stages among them: 381 in single mode, 222 with the JIT pool, 3 in a small address map and 23 in multi mode.
  - **The stop of a suspended thread, on macOS,** in CI runs 51425153265 and 51450580823 of 2026-12-23, the second one with Wine at `5ca0f29d`. In each of them all 383 cases passed in single mode and all 23 in multi mode. With the JIT pool all 224 passed in the first run and in the second attempt of the second. Its first attempt passed 223, because `process_launches` failed by chance there (section 11).
  - **S8.1.4 to S8.1.6, on macOS,** in CI run 51343864228 of 2026-12-23, with Wine at `9d9178d9`, FEX at `bf53123e` and DXMT at `c0793d2a`. All 182 cases that ran with the JIT pool, as in the app, passed, and all 23 in multi mode. In single mode without the pool 230 of 232 passed. The harness child ended by signal 4 in `compile` and in `kill_matrix`, each time some milliseconds after a process had ended (section 10.1).
  - **S8.1.2 and S8.1.3, on macOS,** in CI run 51229533039 of 2026-12-23, with Wine at `631266d0`, FEX at `221e2450` and DXMT at `1b0d942c`. Every case that ran passed: 66 in single mode, 74 with the JIT pool and 17 in multi mode. The cases with several launched programs in one session are among them.
  - **The cases of S8.1.4 to S8.1.6 on Linux,** at `e90281ca`. 22 of the 23 cases with children that ran passed in single mode, `children_stress`, `remote_alloc` and those of the helper policy among them. `fault_then_start` failed, as it does in this build with upstream's code too. The cases with a display did not run. In multi mode, at `b7bfadbb`, 35 cases passed and `fault_then_start` failed.
  - **Kills.** In 12 rows of tests with 20 to 50 kills each, at `b7bfadbb`, programs were ended while they drew, used OpenGL, looked up names, handled messages or started, and every process went. The last thread had left at most 94 ms after the kill, and in most rows at most 6 ms. Programs that passed bad pointers to system calls could leave a process that never ended, because the OpenGL of the test's system keeps a lock of its own after such a crash; the phone has no OpenGL. The same tests showed a fault of the fork: a reply of the server that could not go to such a pointer ended the thread. The call fails instead since `f55bcc81` (section 10.1). After that 200 such programs without OpenGL were killed, and each went.
  - **Stops.** None of 1,400 stops of a session hung, at `6d5ff175`, while programs drew, looked up names or used OpenGL, with random pauses in the calls of Wine's libraries. The slowest took 294 ms. None of 300 failed at `b7bfadbb`, in which programs started and ended others or had only just started. Nine of 200 earlier stops with programs that draw had left a thread behind: there the test's own pauses had made the start of OpenGL take seconds.
  - **Not covered.** The Linux build has no FEX, no JIT pool, no ARM64EC code map, no sound, no iOS driver, no Metal and no range at `0x140000000`, so S8.1.4's code for these has not run. The shares of the pool (section 9.2) ran there with a stand-in for the pool, by a patch that is not in the fork.
- **What was read.** Main at `6723c254`, which pins Wine `2459c1198987b4b27cc18965dcc088f42cc3839e` (four commits of M6.1 on top of `b9a7cd79`, in `win32u`, `wineios.drv` and `xinput1_3` only), FEX `7f25c3dc24a83c0ff9acc14822b1af63198dade5` and DXMT `9020b40d1a96df3ada17d7025248958c4bd1d4db`. Every line number of this document is at those revisions. Five rows of the Wine fork are the exception: the two counters of the instruction cache's flushes and the flags of `NtFlushInstructionCache`, which L4's fix of that call changed in `virtual.c` at fork commit `6c7ab56d9c9e4552831cf420b3450619cf81aba0` (Paneport-wine `paneport/L4-icache`). Their lines are at that commit, which also moves every line of `virtual.c` after line 1462 by 1 to 194 lines; the other rows keep their lines at `2459c119`. The ten rows of `opengl32.so` were read later and have their lines at `6c7ab56d` too. What sections 5.1 to 5.3 and 9.3 say of S8.1.2's code was checked on 2026-12-22 at fork commit `41e6ba52aeb663bd1a2916e8434be079a73b7674`, and what section 6 says of S8.1.3's at `631266d0ae6adfd5961067815eab48cc758b615b`. What the document says of S8.1.4 was checked on 2026-12-23, for Wine at `3700902e73fb921e09fc2394debde1eab3092b00` and for DXMT at `bafcbc295bcddce88be3e0cd90071794974490b7`, and what it says of the corrections since at `84b9bbd8e48ca9b7b832b95005703a0e44717d4c` and `523fc633185db8d14025c471351deea0787f8f54`. These passages name functions without lines.

## 2. The model

A session holds one wineserver, one address space, one JIT code pool and one copy of each Unix library, and from M8.1 on any number of pseudo-processes.

| One per app or session | One per pseudo-process |
|---|---|
| The iOS process: its descriptor table, its environment, its current folder, its signal handlers, its Mach task, its locale and umask (section 6) | Its Windows identity: process id, PEB, TEBs, command line and startup information, given by the wineserver |
| The wineserver thread and its state, which already keeps every object, handle table, window and message queue per client | Its own connection to the wineserver: a socket pair, as upstream gives a child (section 7) |
| The address space: the session's window, the top-down area, the ARM64EC code map, the reservation at `0x140000000`, the shared user data (section 5) | Its views of that address space: its images, heaps, stacks, TEBs and PEB, each owned by it (section 5) |
| The JIT code pool: its regions, its image part and its code part (section 9) | Its own copy of every PE module it loads, FEX's module among them, in the pool's image part, and FEX's code buffers in the pool's code part, where a share is kept free for it (section 9) |
| The code and the shared state of the Unix libraries: `ntdll.so`, `wineserver.so`, `win32u.so`, `ws2_32.so`, `wineios.so`, `winecoreaudio.so`, `opengl32.so`, `crypt32.so`, `nsiproxy.so`, `secur32.so`, `dwrite.so` and DXMT's `winemetal.so` | A Unix-side record of its own that holds what those libraries keep for one process (sections 3 and 4) |
| The screen, the layer, the input queue and the audio route (section 3) | Its windows, classes, GDI objects, audio streams and other objects, which win32u and the drivers keep per process (section 3) |
| The host's session, its event thread and its crash record | A host handle and a role: the title's program, the Dock host or a helper (section 7.4) |

**Why the PE side needs nothing.** Wine's PE modules are mapped again by each process, so their globals are per process by construction, as on Windows. That holds for FEX too: its ARM64EC module, `libarm64ecfex.dll`, is a PE module that the loader maps into each process, so each pseudo-process runs its own FEX with its own thread states, code buffers, caches and configuration. The price is a copy of each module per process in the pool (section 9). Only the Unix libraries, which dyld loads once, and what the host process holds by itself, are shared; that is what this document is about.

**No crash isolation.** All pseudo-processes are threads of one task. A fault that Wine turns into a Windows exception stays in its process, and an exception that the process does not handle ends that process only, as on Windows. Any other fault ends the whole app (section 10).

## 3. The inventory

### 3.1 How it was made

**What counts.** State that a Unix library keeps in its own globals, at file scope or as a static inside a function, and every call that reads or changes the state of the iOS process as a whole: the environment, the current folder, the umask, the locale, limits, signal handlers and masks, `exit`, `kill`, `fork` and `exec`, the descriptors 0 to 2 and mappings at fixed addresses.

**Which libraries.** The eleven Unix libraries that `eng/mac/build-wine-ios.sh` builds (the list of `eng/mac/ios-unix-libraries.txt`: `ntdll.so`, `wineserver.so`, `win32u.so`, `ws2_32.so`, `wineios.so`, `winecoreaudio.so`, `opengl32.so`, `crypt32.so`, `nsiproxy.so`, `secur32.so` and `dwrite.so`) and DXMT's `winemetal.so` (`eng/mac/build-dxmt.sh`); the iOS build ships no other.

**Added after the inventory.** `opengl32.so` joined the list at L4 step 8, after the four readers had finished, and was audited afterwards by the same method, with one reader and the sources read through `gh api` at fork commit `6c7ab56d9c9e4552831cf420b3450619cf81aba0`, the pin of main when it was read; its rows are at that commit (appendix A.4), and the line check of step 3 was done by hand for its ten rows, not by script. Its `Makefile.in` builds the library from four files, of which two run on the Unix side: `unix_wgl.c`, which holds all its state, and `unix_thunks.c`, which holds the generated thunks, two constant tables of calls that are not state, and one writable table of null entry points that this library only reads. `thunks.c` and `wgl.c` are the PE side (its `wgl_cs`, handle tables for pbuffers and contexts are per process by construction). It has 10 rows: 2 per process, 4 that need change and 4 Shared. Its process attach stores the callback that the client side passes (and, in a WoW64 process, a mask of address bits); its Vulkan instance, function table and tree of Vulkan devices, and a map of buffer storage, are file-scope state that the library's own process detach destroys, and none of it is guarded against two processes (section 3.2 and appendix A.4). The library calls nothing on the host's state: no environment, signal, `exit` or `fork` call.

**Added with S6.6.1.** The lookup cache of the Wine fork's branch `paneport/S6.6.1` is a new file of `ntdll.so`, `dlls/ntdll/unix/lookup_cache.c`, with one file-scope variable, which has one row in appendix A.2 ([file-lookup-cache.md](file-lookup-cache.md) section 3.5). It is Shared, with its own lock: one table for the app, keyed by the folder and not by a process.

**Added with stage L6's generated code.** The Wine fork's branch `paneport/L6` adds two file-scope variables to `virtual.c`, the list of the watches of translated code that a system call ended ([runtime-macos-harness.md](runtime-macos-harness.md) section 2.1). Both are Per process: each process's translator takes its own entries from the list, so one list for the app would hand a watch of one process to the translator of another, and S8.1.2 moved the list into the record. The change also takes the bit 0x80 of the page protections and the bit 0x8000 of a view's, for the watch.

**Added with `crypt32.so`.** The library joined the list in stage L6 ([runtime-ios.md](runtime-ios.md) section 2) and was read at fork commit `0fa4fa2`. Its Unix side is one file, `dlls/crypt32/unixlib.c`, built without GnuTLS, whose handle and function pointers are therefore not compiled. What is left is two variables, which are one row in appendix A.4: the list of the host's root certificates and the flag that says that it was read. Both are in the process's record since the fork's `4310e75`, so each process gets the whole list. On iOS the list stays empty.

**Added with `nsiproxy.so`.** The library joined the list in stage L6 too, and was read at fork commit `82e6bcc`. Its state is five rows in appendix A.4. The cache of the host's interfaces and its lock are Shared: every process sees the same host. The rest belongs to the ICMP echo calls and the notifications of the driver `nsiproxy.sys`, which no process of ours runs. A request that comes from `nsi.dll` inside the process reaches only the tables, and it runs with the signals of thread control blocked, so no thread is ended while it holds the lock. Since the fork's `93b551d` the lock is counted too (section 10.1).

**Added with `secur32.so`.** The library joined the list in stage L8 ([tls.md](tls.md)) and was read at fork commit `2f132fc`. Its Unix side for Apple's systems, `dlls/secur32/schannel_macosx.c`, has no writable variable at file scope: each session is an allocation of its own that the program's handle points to. The question to the host that `a13caa8` adds to `crypt32.so` has none either.

**Added with stage L8's text.** `dwrite.so` joined the list ([fonts.md](fonts.md)), read in full at the fork commit `2e167d61`. Its Unix side is one file, `dlls/dwrite/freetype.c`. In the app's build, with FreeType linked statically, it has no row: it keeps nothing at file scope, each font object owns the FreeType library that it was made with, and the static FreeType has no writable symbol. Until the fork's `1abf8fa`, a process that ended without releasing its font objects left them behind, about 28 KB each for Tahoma. Now its record lists them, and the reaper frees them. The two pointers to the loaded library and its functions exist only in upstream's form, which loads FreeType with `dlopen` and which no build here makes.

**Added with GDI's text.** `win32u.so` takes the same static FreeType as `dwrite.so` ([fonts.md](fonts.md)), so its `freetype.c` is built. It adds no variable that belongs to one process: the lists of fonts and the handles are in the process's record, and what `freetype.c` keeps at file scope, the FreeType library, the mapped font files and values written once, stays one for the app, the first two under `font_lock`. The rows of A.3 say so.

**Added with S8.1.4.** S8.1.4 and S8.1.6 brought variables of their own, all Shared, and S8.1.4 took twelve variables out of win32u. What crypt32, secur32 and dwrite keep for one process is in its record, and the reaper frees what the process leaves of it. Appendix A.5 lists all of this.

**Added by the first run on the libraries of a real build.** At first the list came from objects that the workstation compiled with stand-ins for Apple's headers, and it had nothing of LLVM but the namespaces. On 2026-12-23 the check ran in the `ios` job for the first time (run 51401187685, at Wine `d7e302ad` and DXMT `dd079a2c`) and printed what was missing: 29 variables of LLVM's outside of every namespace, the statics of LLVM that the compiler joins, ten bytes of its parser for regular expressions, the records of ten Objective-C protocols, and `have_pipe2` of ntdll, which the iOS build does not have any more. The small window of M8.4 ([display-driver.md](display-driver.md)) then brought ten names to `wineios.so`. All of these are Shared, and appendix A.5 lists them.

**What it leaves out.** `winemetal.so` also links DXMT's shader converter, airconv, written in C++, and LLVM 15, both statically. Their state is not listed row by row; it is one per app, Shared, once. The design assumes that it is as safe to use from threads of several processes as from several threads of one: that the converter keeps no state between two conversions, and that LLVM's global registries are filled once. The converter was read for this on 2026-12-23, at DXMT `0288a402` with LLVM 15.0.7. Each conversion has an `LLVMContext` of its own, and the one table that the converter makes at run time, the instructions of its DXBC parser, is filled when the library loads. One place sets a global of LLVM's: `llvm_overwrite` in `airconv_context.cpp:67` stands before a `cl::opt`, and a second thread can pass this flag before the value is set. That does no harm, because the value, 1000, is the one that a release build of LLVM starts with. And no process's end runs `llvm_shutdown`, which would destroy LLVM's managed statics under the others: only LLVM's tools and its C interface call it, and the converter uses neither. LLVM's registries themselves were not read. The debug channels of each Wine library (`__wine_dbch_*`, `include/wine/debug.h:505-511`) are writable globals that cache the session's `WINEDEBUG` at first use: one family per library, Shared, once, with no rows of their own. win32u's `dibdrv/` folder was not read; its two statics (`dibdrv/dc.c:589-591`, a dummy bitmap) are Shared, and writing them is harmless.

**The server and FEX.** The wineserver's own state is one per session by design, so of the server only the client's side was read: `server/paneport.c`, the requests of sections 7 and 8, and the server's uses of a process's Unix pid. FEX's ARM64EC module is a PE module, per process by construction; it was read for state that it keeps outside its own image and for the host state that it touches. Its Unix library is not built (`eng/mac/build-fex.sh:112` builds only `arm64ecfex`).

**How.**

1. A mechanical pass over every C and Objective-C file of those libraries at the pinned revisions listed the declarations at file scope and the statics inside functions that are not constant, about 580 of them.
2. Four readers (Sonnet 5.5), one for each group of libraries, read each file through `gh api` at the pin, in memory, and classified every candidate and every declaration that the pass missed, such as `static struct { ... } name;` over several lines and the ARM64EC map's pointer, with where each is written and read.
3. A script fetched each file again and checked that every row's symbol stands within two lines of the line that the row gives. It found nearly all of them. The rest were families of objects that one macro defines, names declared over several lines, rows of the tables of calls, which name a call rather than a symbol, and rows whose file the script could not tell from the heading; those that this document relies on were checked by hand.
4. Every claim that this document relies on was checked in the source at its line, and so were the source claims of the Fable 5.2 analysis behind section 4.

Nothing was saved, cloned or built.

**Classes.** *Per process*: must become one for each pseudo-process. *Shared*: stays one for the app, with the reason. *Needs change*: stays one, but needs an owner, a reap at a process's end, a lock or a guard that makes it run once per session. *Not built*: not compiled for iOS. The re-index of each row is one of `record` (the record of section 4), `thread` (per thread already, or derived from the TEB), `table` (a table keyed by handle or id, for threads that are not the process's own), `shared`, `shared, lock`, `once` (set once per session), and `module copy` (a PE module's state, one copy per process by construction).

### 3.2 What it found

| Library | Rows | Per process | Needs change | Shared | Not built | The main finding |
|---|---|---|---|---|---|---|
| `ntdll.so` | 269 | 66 | 28 | 171 | 4 | The process's identity, wineserver connection, descriptor cache, PE entry points, thread count and TEB allocator are globals; a second start re-runs the session's setup (sections 4 and 5) |
| `win32u.so` | 233 | 79 | 27 | 116 | 9 | Most of its per-process setup runs once per app behind `pthread_once`, and nothing ends a process (sections 4.6 and 7.5) |
| `wineios.so` | 30 | 1 | 5 | 24 | 0 | The swapchain views, the windows and the list of threads carry no process, and a dead process's view can keep the layer (section 7.5) |
| `winecoreaudio.so` | 9 | 2 | 1 | 5 | 1 | Streams are released only by the program (section 7.5) |
| `ws2_32.so` | 2 | 0 | 0 | 2 | 0 | Nothing per process |
| `wineserver.so`, client side | 9 | 0 | 1 | 8 | 0 | The server ends when the last user process is gone, which Q1's answer changes (section 7.4) |
| FEX's module | 41 | 38 | 1 | 2 | 0 | Per process by construction; the code limit that it reads must be the process's (section 9.2) |
| `winemetal.so` | 19 | 5 | 2 | 12 | 0 | Its objects have no owner, so a dead process's stay, except its event listeners, which get a slot in the record (section 7.5) |
| `opengl32.so` | 10 | 2 | 4 | 4 | 0 | One process's detach destroys the Vulkan instance and devices and frees the buffers of every process, and its debug callback is the last attach's (section 7.5, appendix A.4); audited after the others |
| `crypt32.so` | 1 | 0 | 1 | 0 | 0 | The first process takes the host's root certificates, and the next one finds none; the list is empty on iOS (appendix A.4) |
| `nsiproxy.so` | 5 | 0 | 0 | 4 | 1 | Nothing per process: the host's interfaces are the same for all |
| `secur32.so` | 0 | 0 | 0 | 0 | 0 | No state at file scope. A process's sessions and credentials are in its record since (appendix A.5) |
| `dwrite.so` | 0 | 0 | 0 | 0 | 0 | No state at file scope. A process's fonts are in its record since (appendix A.5) |

The table counts the rows of appendix A.1 to A.4, with the classes that they had when they were read. No variable of the list of section 3.3 is `needs-change` any more since S8.1.4: the fork has made each change that these rows ask for in the libraries that the list covers.

Two rows of win32u are not state: hits in headers that are false positives, and externs counted where they are defined. A few externs appear twice, under the file that declares them and under the file that defines them. Appendix A holds every row, with its line, class, re-index and reason. Where sections 4 to 7 decide otherwise than a reader did, the row says what the section decides: `WINEDLLOVERRIDES` and the debug options stay the session's, the process's identity moves into the record, and FEX's sizing of its buffers needs no change.

**The calls on the host's state** are in section 6, one row for each kind, with their lines. FEX reads its settings through its own C library from the process's Windows environment (`Source/Windows/Common/CRT/Misc.cpp:19-74`).

**The long tail.** The brief's risk holds: some per-process state shows only under a real title. Each one found later gets a row in appendix A and a harness case (section 11).

### 3.3 How CI checks the inventory later

A script beside `eng/mac/check-pe-modules.sh`, `eng/mac/check-unix-state.sh`, runs in the `ios` job after the forks' iOS build, before the libraries are packaged, on the Wine libraries and `winemetal.so`, which keep their symbols until then. Its `--self-test` runs first: the check must fail on each planted variable and call and name it. `wineserver.so`, whose about 50 files hold the server's state, one per session by design, is left out of the first part below and kept in the second.

- **Data symbols.** `nm -m` lists every symbol of the sections `__DATA,__data`, `__DATA,__bss` and `__DATA,__common`, external and not, which is every global and every static inside a function (whose name carries the function's). The script compares them with a list in the repository, `eng/mac/unix-state-symbols.txt`, one line for each symbol with its library, the number of symbols of that name (two files can each have a static of one name), its class and the reason, which names the file of appendix A that holds its row; the C++ symbols of LLVM and the converter in `winemetal.so` are listed apart, by their namespaces, as Shared, once, except that a variable outside of every namespace has a row of its own, and so are the debug channels of each library, in one row. The names are those of the source: the script takes off the numbers that the compiler adds, and counts a structure that it splits once. A symbol that the list lacks fails the job with the message that it must be classified in appendix A first; a symbol that the list has and the library lacks is printed, so that the list does not rot.
- **The class in the list** is the one that the fork's code has at the pin. A variable that moves into the record leaves the list. A row of appendix A that says Needs change is `needs-change` until the fork has made the change, and `shared` from then on. What the list lacks is printed in its form, and `--new-list` prints the whole list for the libraries of a new pin, with the classes that still hold and a `?` for each one to decide, which fails the check.
- **Calls on the host's state.** `nm -u` lists what each library imports. The script compares it with a list of calls on the host's state, `eng/mac/unix-state-calls.txt`, among them `chdir`, `fchdir`, `setenv`, `putenv`, `unsetenv`, `sigaction`, `signal`, `umask`, `setlocale`, `setrlimit`, `exit`, `_exit`, `kill`, `fork`, the `exec` family, `posix_spawn`, `system` and `popen`, each allowed in the libraries that section 6 names, with the functions that make the call, and fails on any other. A call that no library may make has a row that says so.
- **Where `abort` comes from.** Every library but `wineserver.so` must take `abort`, and what a failed assertion calls, from `ntdll.so` and not from the C library (section 10.1). The script reads that from the same lines of `nm -m` and fails on any other source.
- **Weak imports.** The script also prints what the libraries import weakly and fails on none of it, so that a function that only newer systems have shows in the log ([runtime-ios.md](runtime-ios.md) section 2).
- **Limits.** It sees symbols, not heap memory behind a pointer, which it sees through the pointer's symbol; and it tells a call's library, not its caller, and knows only the calls that the list names. The harness's trap of `fork`, `exec` and `posix_spawn` stays the check at run time.

It costs seconds of the `ios` job, which builds the forks already. C-0011 section 4 lists the job's steps, so the check is a contract passage (section 12).

## 4. Finding the current pseudo-process (S8.1.2)

Code of a Unix library that reads a global today must find its own process's copy instead, on the hot paths too. This section is the answer to the hardest question of the stage, from a Fable 5.2 analysis whose source claims were checked like the readers' (section 3.1). Its instruction counts come from the source text and the usual AArch64 code for it, not from a disassembly; S8.1.2 measures them (section 11).

### 4.1 What the Unix side has today

No record of a process. Per thread it keeps `struct thread_data`, at the bottom of the thread's signal stack, which holds the TEB pointer, the thread's server pipes and its thread-control record, and which `get_thread_data()` finds with `pthread_getspecific( thread_data_key )` (`unix_private.h:120-147`). On the Unix side `NtCurrentTeb()` is a call that returns `data->teb` (`thread.c:1705-1709`). The TEB's `GdiTebBatch` holds Wine's private `struct teb_data`: the system call table at TEB+0x370, the frame at TEB+0x378 and the trace flag at TEB+0x380 (`unix_private.h:149-162`). From the thread's first PE code on, TSD slot 6 holds the TEB (`set_tsd_teb`, `signal_arm64.c:1859-1870`; single-process-wine.md section 6).

### 4.2 The record and its two pointers

S8.1.2 adds one record for each pseudo-process. ntdll.so allocates it with the C library, outside Wine's views, so that no query of the guest sees it. The record begins with `struct unix_process` (`include/wine/unix_process.h`), the part that every Unix library sees: the record's slot and a pointer for each other library's state. ntdll's own part follows it as `struct ntdll_process` (`unix_private.h`).

A fixed table in `dlls/ntdll/unix/unix_process.c` has 64 slots. Slot 0 is the session's own record, so 63 processes can live at once. The number is 64 because one 64-bit mask then holds a flag for each process: ntdll keeps such a mask for each Unix library, of the processes that have state in it, and an assertion ties its size to the table's. The table is 2 KiB, so a launch or a tick of the reaper can walk all of it. The pool holds fewer processes than that on the phone (section 9.4). A thread that belongs to no process, such as the server's, gets slot 0, and outside single-process mode the one process of upstream's mode has it. A process gets its slot, and the reaper gives it back, under `process_slots_mutex`. The state and the exit code in the slot change without that lock, each in one atomic step. The thread that brings the process to the server sets the first state, the process's first thread then says that it runs, and the server's thread writes the exit code and after it the state of a process that has ended. Readers take no lock. A slot keeps the handle, state and exit code of its process after the record is freed, until another process needs it; the slot that was freed first is used again first.

Every guest thread points to its record twice. Neither pointer changes, because a thread belongs to one process for its life.

- **`thread_data->process`**, the master copy, written when the thread data is made. Thread data lies in the process's memory, which a process's first thread has yet to set up, so that thread starts with a small copy made by the launch and finds its record from its first step on. For this the key of the thread data exists from the session's start.
- **`teb_data->process` at TEB+0x388**, the fast copy, written by `init_teb` beside `teb->Peb` and `teb->ClientId` (`virtual.c:5303-5307`), with a `C_ASSERT` beside the three that exist. `GdiTebBatch` runs to TEB+0x7d8 (`include/winternl.h:547-548`), and FEX keeps its CPU area elsewhere, at TEB+0x1788 (FEX `Source/Windows/ARM64EC/Module.cpp:106`). Only a pointer lies in guest memory, as `syscall_frame` and `syscall_table` do already.

**One accessor for every Unix library**, in a header that they share: it reads TSD slot 6 inline and, when the slot holds a TEB, returns the fast copy (5 instructions, 2 loads, no call); otherwise it calls `get_thread_data()` and returns the master copy, or NULL on a thread without thread data. A function that holds `data` already reads `data->process` (1 load). `eng/mac/check-process-accessor.sh` compiles it with the compiler and the flags of each build and fails when it costs more.

| Rejected way | Cost | Why not |
|---|---|---|
| A pointer in a spare field of the PEB, `SparePointers[2]` | 5 instructions, 3 loads | One load more than the fast copy, and a spare field that is not zero is visible to the guest, where protection code could notice it |
| The record at a fixed offset from the PEB | 5 instructions, 2 loads | The record would lie in a view of the guest, which the guest can query and write |
| A table keyed by the PEB's address | 12 instructions or more | A search on every access |
| A C11 `_Thread_local` in a Mach-O library | about 10 instructions and an indirect call | Its first use on a thread allocates, which thread control forbids while a thread may be stopped holding the allocator's lock (single-process-wine.md section 7) |
| A second pthread key | about 10 instructions | No gain over `get_thread_data()` |

### 4.3 Each kind of thread

| Thread | How it finds its process |
|---|---|
| A guest thread in a system call or a Unix call | The accessor's fast path |
| A guest thread before its first PE code: the loader's work on a first thread, `server_init_thread` on the others | The `data` that those functions take already (`loader.c:1927-1929`), or the accessor's fallback |
| A process's first thread before it has thread data | The starting thread data that its creator hands it as the thread's argument (section 4.2). The thread allocates its real thread data, which takes the place of the starting one (section 7) |
| FEX | FEX runs on guest threads only, and its state is in its own module, a copy per process (section 2) |
| A host thread in the session API | None. It names a process by its host handle, which the table maps to the record. `__wine_paneport_process_query` stays free of locks |
| A host thread in a display, audio or input callback of the bridge | None. The callback is the session's: each driver library keeps a list of its per-process states and serves or wakes each |
| The wineserver's thread, interrupting a thread | By the thread's Mach name in the 4096 slots of thread control (`find_thread` in `paneport.c`). The slots need nothing of a process and find a thread of any process |
| The wineserver's thread, reporting a process's end | By the number of its slot, which the server gets with the process, from a launch or in `new_process` (section 7.3), and which is new for each process. A process can end before it has read its Windows id, and the server gives ids out again, so the id cannot name it. The thread takes no lock for this, since a slot whose end is not reported yet keeps its process |
| The reaper | None. It names each record that it works on, and a reap hook takes the record as its argument (section 5.4). It finds the threads that it interrupts in the record's list |
| A thread without thread data that faults on guest memory | By address: the views tree is one (section 5) |

**The rule that keeps this small:** a host thread never runs code that needs a current process. It names a process, or it wakes a guest thread of each.

### 4.4 The cost on the hot paths

| Path | Today | Added |
|---|---|---|
| The system call dispatcher (`signal_arm64.c:1985`) | about 62 instructions to the call; frame, table and trace flag through the TEB | Nothing: all three are per thread, and the system call table is one for every process (`syscall.c:246`) |
| The Unix call dispatcher (`signal_arm64.c:2160`) | about 24 instructions; the function from the library's table | Nothing: the tables are in the Mach-O libraries, the same for every process |
| The returns of both dispatchers (`signal_arm64.c:2066`, 2200) | restore the frame and return | 5 instructions, 2 of them loads: the TEB, the mark of an ended thread in it, and the test (section 10.1). `eng/mac/check-process-accessor.sh` bounds them |
| The callback's entry (`signal_arm64.c:938`) | the test of `syscall_trace` | 2 instructions, 1 of them a load, since the TEB is in a register already. The same check bounds them |
| Each lock of a Unix library | the lock's own call | An addition and a subtraction of the thread's lock depth and an entry in its list of locks, after finding the thread's data (section 4.2; section 10.1) |
| Each wait that the server does not know (`sync.c:3609-3625`, 2436-2465) | the wait | Two stores and a test (section 10.1) |
| A server request (`server_call_unlocked`, `server.c:308`) | the thread's own request and reply pipes | Nothing: the pipes are per thread, and `server_block_set` is one constant set |
| A hit in the descriptor cache (`get_cached_fd`, `server.c:1133`; `server_get_unix_fd`, `server.c:1179`) | about 25 to 30 instructions on a global table, no lock | About 5 instructions and 2 loads for the accessor. Still no lock |
| A fault that the handler resolves, such as a guard page (`virtual.c:6030-6093`) | found by address and through `data` | Nothing |
| A fault that becomes a guest exception | `pKiUserExceptionDispatcher` from a global (`signal_arm64.c:818`, `887`) | 1 load: the pointer comes from the record |
| `KeUserModeCallback`, every window procedure that win32u calls (`signal_arm64.c:1046`) | `pKiUserCallbackDispatcher` from a global | 1 load |
| A function that reads per-process state | the global's address and a load | The accessor once per function, then one load per member; a library other than ntdll adds one load for its slot in the record |

No lock moves onto a hot path. Beside the small costs of the end of a process in the rows above, the one cost that grows is contention on `virtual_mutex`, which every process's allocations and faults take (section 5.4).

### 4.5 What moves into the record, and what stays one

**Into the record**, for ntdll (rows of appendix A with the re-index `record`):

- the process's identity: `pid`, `peb`, `wow_peb` (`env.c:67-69`), which every exception reads today;
- its wineserver connection: `fd_socket` (`server.c:106`), and the launch's hand-off of it through the one `paneport_server_socket` (`paneport.c:81`), which two overlapping starts would race for;
- its descriptor cache and that cache's mutex (`server.c:1079-1080`, `109`). The mutex must be per process, because `NtClose` holds it across a server call (`server.c:2017-2031`); one mutex would make every `CloseHandle` of the game wait for the launcher's;
- the entry points of its own copy of PE ntdll, `pKiUserExceptionDispatcher` and the others (`loader.c:106-115`);
- its thread count, its exit flag and the previous exiting thread's data (`thread.c:86`, `server.c:101`, `thread.c:1528`). With one static, a thread of one process would free the thread data of another's. In single-process mode the exit flag no longer makes `mutex_lock` and `mutex_unlock` skip. A thread that ends joins the one that ended before it, as upstream; the reaper joins those that were killed, and at the process's end all that remain (sections 5.4 and 10.1);
- its TEB allocator and the list of its threads (`virtual.c:228-232`). One list lets `TlsFree` in one process clear a TLS slot in every thread of every process (`virtual.c:5718`, `5736`);
- its main image and arguments: `main_module`, `main_image_info` (`loader.c:139-140`) and the others of `env.c`;
- `keyed_event` (`sync.c:77`), the process cookie, execute flags and error mode (`process.c:76-79`), the folder-listing cache (`file.c:249-250`), which is indexed by handle, and the two settings whose setters walk every view, `force_exec_prot` and `enable_write_exceptions` (`virtual.c:259-260`, walks at `6439` and `6462`), which then walk the process's own views;
- the registry handles of the load order (`loadorder.c:74-77`);
- the launch's record of `paneport.c` (`paneport.c:87-98`): host handle, state, exit code, standard descriptors and program path;
- its share of the JIT pool's code part (section 9.2), and one slot for each other Unix library's per-process state.

**Stays one:** the views tree, `virtual_mutex`, the page protections and the free areas (one address space, section 5); the pool (section 9); the ARM64EC code map and the shared user data (section 5.3); the session's reservations and window; `thread_data_key`; the system call and Unix call tables; `server_block_set`; thread control's slots, which are keyed by the Mach thread name, unique in the app; paths, locale tables, CPU information and the server's start time; the bridge and the session's flags; the parsed settings of `WINEDEBUG` and `WINEDLLOVERRIDES` (section 6).

**The other libraries** keep their per-process state behind their slot in the record, and a reap hook that the process's end calls (section 7.5). What each has is in section 3.2 and appendix A; the largest part is win32u's.

### 4.6 What runs once per session

Before S8.1.2 the start of the one process did the session's work too. S8.1.2 split each of these into a part that runs once, at the session's first process, and a part per process. The list says how it was, with the lines of that code:

- `paneport_start_process` (`loader.c:2258`) raises the descriptor limit, runs `virtual_init`, which creates `thread_data_key` and the recursive `virtual_mutex`, reserves the areas and starts the views tree anew, so that a second run would wipe the tree (`virtual.c:4891-4987`), and runs `init_environment`, which sets the locale (`env.c:827`, `736-738`, `820`);
- `start_main_thread` maps the shared user data at each start (section 5.3);
- `start_main_thread` also runs `init_files` and `init_cpu_info` at each start (`loader.c:1931-1932`). `init_files` adds the session's ignored files again, and `ignore_file` asserts that there are fewer than `MAX_IGNORED_FILES`, 4 (`file.c:183`, 276); the iOS build keeps assertions, so a second process would have aborted there. Both run once per session, except the process cookie that `init_cpu_info` draws (`system.c:1765`), which is per process and moves into the record;
- the load order's guard `init_done` covers `env_list` and the two registry keys together (`loadorder.c:76`, 283-312), so each process parses and sorts the session's `WINEDLLOVERRIDES` again, under a reader (506). `env_list` gets a guard of its own, and the keys stay per process;
- `server_init_process` rebuilds `server_block_set`, with a moment in which the set is empty, and ignores `SIGPIPE` again (`server.c:1696-1705`, `1731-1734`);
- `signal_init_process` installs the `SIGUSR2` handler again, which saves Wine's own handler as the one to chain to, so that `SIGUSR2` on a host thread then loops (`signal_arm64.c:1746-1766`, `paneport_usr2_previous` at `1513`);
- `dbg_init` moves the debug options into the PEB's page and frees the first copy, so that a second process frees a pointer into the first process's PEB (`debug.c:359-370`). The session keeps the parsed copy, and each process copies it into its own PEB's page;
- ntdll calls a Unix library's `__wine_unix_lib_init` each time a process loads the PE module that owns the library, because it keeps one builtin record per module address (`load_builtin_unixlib`, `virtual.c:784-805`). For win32u.so that creates a new key for the thread records and adds the system call table again (`dlls/win32u/syscall.c:173-186`), which loses every existing thread's record. ntdll calls it once per library and session, keyed by the library's handle, and each library that has per-process state gets a per-process entry point;
- win32u's `init_user` runs once per app behind `pthread_once` (`dlls/win32u/class.c:352`), though most of it is per process: the GDI handle table and its PEB field and the stock objects (`gdiobj.c:568-583`, `1032-1047`), registry handles (`font.c:6744-6745`, `sysparams.c:6015-6020`), the window station and desktop (`winstation.c:994-1053`), the desktop and builtin classes (`class.c:1096-1126`) and the startup flags (`window.c:73-79`). `NtUserInitializeClientPfnArrays` overwrites the client procedures for every process (`class.c:345-350`). S8.1.2 splits `init_user` into the session's part (system information, font cache, user mutex, gamma ramp, system DPI) and the process's part, and keeps the client procedures per process. The display driver's table, `user_driver`, stays one (`driver.c:1385`); the PE half of `wineios.drv` only initializes the Unix half (`dlls/wineios.drv/dllmain.c:28-35`), so a second process needs it only if the driver calls back into it, which S8.1.2 checks.

**The guard of what runs once** is a counted lock with a done flag (`unix_once` in `include/wine/unix_process.h`), not a `pthread_once`: a thread that ends inside a `pthread_once` leaves it taken for good, and its lock is missing from the thread's lock depth (section 10.1). The flag is set only when the work succeeded, so the next caller tries again.

## 5. The address space (S8.1.2)

### 5.1 One views tree, with an owner on each view

`struct file_view` gains an owner, the record's index, after `protect` (`virtual.c:136-142`). Owner 0 is the session. One tree per process, with a shared allocator of free ranges, was the alternative, and it is rejected: the free areas, the page protections and the pool are per address and shared in any case, so a global lock stays on every allocation and fault; the fault handler has an address and, on a thread without thread data, no process; and a fixed address must be checked against every process's views, which one tree does by construction.

| Operation | Rule |
|---|---|
| `NtAllocateVirtualMemory` without an address | The search runs over the whole tree, as today, and leaves out the range at `0x140000000` unless it is the caller's (section 5.2). The new view gets the caller's owner |
| `NtAllocateVirtualMemory` at an address, `NtMapViewOfSection` at an address | A range that overlaps any view, whoever owns it, conflicts (`STATUS_CONFLICTING_ADDRESSES`), as today. Two processes that map one section get two views at two addresses |
| `NtFreeVirtualMemory`, `NtUnmapViewOfSection`, a reset (`MEM_RESET`), the replacement of a placeholder (`MEM_REPLACE_PLACEHOLDER`) | They take a view or its contents away, so they look it up with the test "owner is mine". A view of the session or of another process is no view for them, and they return what upstream returns for an address with nothing there: `STATUS_MEMORY_NOT_ALLOCATED` for a free, `STATUS_NOT_MAPPED_VIEW` for an unmap and a reset, `STATUS_INVALID_PARAMETER` for a replacement |
| `NtProtectVirtualMemory`, a commit inside a view, lock, unlock, flush, write watches, the question whether two views map one file | They only look at pages or change them in place, so the test is "owner is mine or 0" and they reach the session's views too. A view of another process is no view for them either, and each returns the status for an address with nothing there: `STATUS_NOT_MAPPED_VIEW` for a commit, `STATUS_INVALID_PARAMETER` for protect, flush and write watches, `STATUS_ACCESS_DENIED` for lock and unlock, `STATUS_INVALID_ADDRESS` for the files |
| `NtQueryVirtualMemory` | The caller's own views and the session's are reported as they are. A view of another process is reported as reserved and inaccessible, with that view's bounds, as the code reports space outside the reservations of a 32-bit process (`fake_reserved`, `virtual.c:7092-7101`). Reporting it as free would be a lie that an allocation at that address then exposes. In the list of the working set its pages are not valid |
| The fault handler | No rule: it works by address and by the thread's own stack |
| `NtReadVirtualMemory`, `NtWriteVirtualMemory` | Through the server, which reads and writes its own task (section 8). A write first ends the code watch of each page that it goes to (section 5.3) |

**The session's views** are the shared user data, the ARM64EC code map and, on x86 hosts, the copy of the LDT. They stay until the Unix process ends: no request of a program takes one away, and nothing in ntdll frees, unmaps or resets one. The window that the session reserves at its start and the range at `0x140000000` that the host holds for it are no views. They are areas in `mem_areas`, the list by which the search finds free addresses.

**A request for another process** runs on a thread of that process (section 5.4), so the same rules hold with the target as the process. Two functions go by the record instead. `virtual_reap_process` deletes every view that an ended process owns; only the reaper calls it, and the reaper belongs to no process. `virtual_free_thread_data` frees the stack and the thread data of an ended thread and gives its TEB back to its process; the next thread of the process that ends calls it, or a thread whose new thread could not start. The memory of a thread that was killed stays until its process ends, because the other threads can still use what lies on its stack.

### 5.2 Two images that want one base

Linkers give a 64-bit program the base `0x140000000` unless they are told otherwise, so nearly all prefer it, a launcher as much as the game that it starts. The host holds a range there when the addresses are free at the app's start (runtime-ios.md section 6.3). The session has this base only once, so it keeps the range for a program that can run nowhere else.

**A program that can leave its base leaves it** (`can_leave_base` in `virtual.c`, since S8.1.4). In single-process mode an EXE with a base of 4 GiB or more that has relocations and the flag `DYNAMIC_BASE` is mapped where the allocator puts it, and it does not open the range. Windows itself loads an image with this flag at a random address, so a program that works on Windows works there. And a launcher does not take the base from a game without relocations that it starts later. The price is memory: every page that a relocation touches becomes a private copy, which counts against the app's memory limit, also for a program that runs alone. M8.4 measures it with real titles. Another process that asks where the program's entry point lies (`ProcessImageInformation`) gets the address where the program is, not the one in its header (`add_process_view` in `server/mapping.c`).

**The range is for the other programs** whose main image prefers a base in it (`open_session_range` and `close_session_ranges` in `virtual.c`):

- **Closed at first.** Until such an image maps, nobody gets memory in the range, not even at a fixed address.
- **Then one process's.** The image opens the range for its process. From then on only that process gets memory there without naming an address. Another process may still name a free address in the range, and gets it.
- **Closed again.** When the process has ended and its views are gone (section 5.4), the range closes. A view that another process placed there stays until its owner frees it or ends.

An image in the JIT code pool opens nothing, because it lies where its slot is, whatever base it prefers.

**A second program that needs the same base,** while the first one lives:

- **loads where the allocator puts it, when it has relocations** but not the flag. The PE loader relocates it, and the Unix side accepts `STATUS_IMAGE_NOT_AT_BASE` for a main image already (`loader.c`, `load_main_exe`);
- **ends when it has none.** The child's PE loader cannot place it, and the child ends with `STATUS_CONFLICTING_ADDRESSES`, 0xC0000018 (`dlls/ntdll/loader.c:2218-2228`). That happens after the child has told the server that its start is done (`env.c:2060-2065`, `server/process.c:1464`). So the parent's `CreateProcess` succeeds, as upstream's would, and the parent sees the status as the child's exit code. M8.1 keeps that, rather than refusing earlier on the Unix side.

So one instance of a program with a fixed base can live at a time, as the brief says. When the first one has ended, the program runs again. A creation waits for the reaper before it starts anything (section 7.2, step 3), so also a start right after the end finds the base free. The case `fixed_pair_single` shows both.

A DLL is treated alike: two processes that load one DLL get two copies, the second one relocated, and a DLL without relocations lives in one process at a time. The native PE modules in the pool ignore their preferred base already and are relocated into their slot (`virtual.c:4402-4419`). Our own Dock host starts before the game and must not take its base. M8.2 links it at another base, and it can be relocated ([dock-host.md](dock-host.md) section 7.1).

### 5.3 The shared user data, the PEB and the ARM64EC code map

- **The shared user data is one page for the session.** On Apple silicon the kernel keeps the low 4 GiB, so the page cannot lie at `0x7ffe0000` (`virtual.c:217-221`): `virtual_alloc_first_thread_data` lets the system choose its address (`virtual.c:5381-5391`), and `virtual_map_user_shared_data` maps the server's section over it (`virtual.c:5880-5903`). Today each start does both and moves the global pointer under running threads. S8.1.2 maps it once, at the session's first process. Each process's FEX redirects the guest's reads of `0x7ffe0000` to the page that ntdll names (`__wine_get_user_shared_data`, FEX `Source/Windows/ARM64EC/Module.cpp:688-696`), so every process reads the one page, as on Windows.
- **The PEB is per process by construction.** `virtual_alloc_first_teb` maps each process's first block of TEBs with its PEB (`virtual.c:5406-5444`). The globals `peb` and `wow_peb`, which it sets, move into the record (section 4.5).
- **The ARM64EC code map is one for the app.** It is one view of about 4 GiB of addresses, a bit for each page (`alloc_arm64ec_map`, `virtual.c:3553-3567`), and every PEB's `EcCodeBitMap` points at it (`virtual.c:5441`). A bit says what an address holds, and the address space is one, so one map serves every process; FEX reads it on each block lookup through its own PEB (FEX `Source/Windows/ARM64EC/Module.S:29-31`, `FEXCore/Source/Interface/Core/Dispatcher/Dispatcher.cpp:157-159`). A map per process would take 4 GiB of the session's 8 GiB window each. Owner 0 keeps it; `delete_view` clears a dead process's bits (`virtual.c:2204`). S8.1.2 made two fixes. `alloc_arm64ec_map` wrote the base into the global PEB, which could be another process's (`virtual.c:3566`). Now each process's PEB gets the base when it is made, or when the process maps its first ARM64EC image, if the map came later than the PEB. And `is_emulated_code` read the map before it checked that the map exists (`virtual.c:3541-3547`). Now it checks first, and then asks whether the current process is an ARM64EC one. There is no flag for the session, because a native process can live beside an x86-64 one, and its code has no bits in the map either.
- **The window is the session's.** The map takes about half of the default 8 GiB window, and every process's views share the rest. M8.1 does not change the window. At each process's end, before its views go, the fork writes a line `process memory:` with the number and the bytes of its views, so that the log shows what a launcher and its game took (section 11). The line also says how often all processes together took `virtual_mutex` and had to wait for it, and what the process has in the JIT pool: its generated code, its share and its images.
- **Code watches are per process.** FEX has ntdll watch the pages whose code it translated, and drops the translation when such a page is written (stage L6). A process watches its own pages only. A write that cannot raise the exception that FEX waits for, such as one inside a system call or one of another process, ends the watch, and the page goes into a list from which FEX learns of it. That list lies in the record of the process whose page it is, because that process's FEX has to drop the code, whoever wrote. `NtWriteVirtualMemory` leaves the write to the server, which cannot write to a watched page. So it first ends the watch of each page that the program may write to, and it holds `virtual_mutex` until the server has written, so that no FEX watches the old code again in between.

### 5.4 Operations on another process, and the end of a process

**Operations on another process keep upstream's path.** `VirtualAllocEx`, `VirtualProtectEx`, `VirtualFreeEx`, `VirtualQueryEx`, `NtMapViewOfSection` into another process and `CreateRemoteThread` queue a system APC when the handle is not the current process (`virtual.c:6655` and the others), and a thread of the target runs it as itself. So the table of section 5.1 holds with the target as the process: its own views and the session's are what the call reaches. The server delivers the APC through thread control, and asks the thread again every 100 ms until it has taken the APC up (single-process-wine.md section 7).

**The end of a process is explicit work, and it has two ends.** Upstream leaves it to the kernel. Here a thread's stack lies inside a view of Wine's, so the views of a process cannot go while one of its threads still runs.

1. **The end that Windows programs see comes first.** The server keeps upstream's kill. The process's object is signalled, its handles are closed and its end is reported when its last thread object goes. None of this waits for the Unix side, whose threads leave by the rules of section 10.1.
2. **The reaper takes away the rest.** It is a thread of the session (`reaper_main` in `unix_process.c`), which the fork starts beside the server's thread through the bridge's `start_thread`. The server's thread cannot do the work: the work takes `virtual_mutex`, and threads hold that lock while they wait for the server. The reaper is woken by the server's report, by a process that ends itself, by a thread that was ended in a process that lives on, by the last thread of a process, and by the end of the server's thread. While an end is pending it also looks every 250 ms.
3. **First part, from the server's report on,** while threads of the process may still run (`reap_process`):
   - The process's share of the JIT pool goes back (section 9.2).
   - Each library stops what would keep a thread in the host, and takes away what others see of the process, such as its layer and its sound (section 7.5). For a process that ends itself the stopping begins earlier, at its call of `ExitProcess`, because its last thread waits for the others.
   - The threads that have not left are interrupted again on each tick (section 10.1).
   - The descriptors that the process kept for its handles are opened on `/dev/null` in place (`server_drop_process_fds`). So the kernel's objects go at once, while the numbers stay taken: no descriptor of another process can get one that a thread of the ending process still uses. What the process shared with another one goes on, since each kept descriptor is a copy of the server's.
   - After 5 seconds a line in the host's log names the threads that remain.
4. **Second part, after the last thread.** The reaper joins every thread that nobody has joined. That comes before anything goes, because a thread counts as left when it enters `pthread_exit_wrapper`, and still runs on its stack then. On Apple's systems it waits after the join until the system has ended the thread, and comes back on its next tick if that takes long (`paneport_join_thread`, section 10.1). The lines `process memory:` and those of the pool's counters go to the host's log. Each library frees its objects of the process, while the views that hold some of them still exist. Then the views go, 64 at a time (`virtual_reap_process`), so that the threads of other processes wait for `virtual_mutex` for one part at most. The caches of folders and waits follow, then the sockets of the sends that the process left unfinished (section 6), the launch's standard handles, the kept descriptors and the process's socket, and last the record. The slot in the table keeps the host's handle, the state and the exit code until another process needs it (section 4.2), so that the host can still ask.
5. **A thread that was ended in a process that lives on** is joined by the reaper too. Its memory stays until the process ends (section 5.1). Any other thread is joined by the next one of its process that ends, as upstream.
6. **The reaper ends after the server's thread.** At the session's end it waits up to 2 seconds for what has not left. It names the rest in the log, tells the host of each process that is left behind (section 7.4), and returns. It never ends a thread or the app.

**The cost under `virtual_mutex`.** One recursive mutex orders the allocations and faults of every process. More views make the tree about half a level deeper for a launcher beside a game. The line `process memory:` says how often all processes took the mutex and how often they had to wait for it. No launcher beside a game has been measured.

## 6. The POSIX state of a pseudo-process (S8.1.3)

The iOS process has one environment, one current folder, one descriptor table, one set of signal handlers, one task port, one locale and one umask, and a pseudo-process cannot have its own. The model is therefore Windows': what a Windows process owns, Wine keeps per process in the PEB, the TEBs and the server, which already holds it per process; what only the Unix process has stays the session's, is set once before the first process starts, and is never changed after. S8.1.3 makes the code follow that rule and checks it.

| State | One per app | Per pseudo-process | What S8.1.3 does |
|---|---|---|---|
| **Environment** | The host's `environ`, which the session writes at its start, before the server and any process: the session's variables (`apply_environment`, `paneport.c:206`) and `WINEPREFIX` (`paneport.c:2018`). Wine's Unix side reads its own settings from it: `WINEDEBUG` (`debug.c:198`), `WINEDLLOVERRIDES` (`loadorder.c:286`), `WINEARCH` (`loader.c:447`, `server.c:1662-1663`), `LC_ALL` (`env.c:648`), `TZDIR` and `TZ` (`system.c:3037`, `3084`), and the audio driver's `PANEPORT_AUDIO_PERIOD_MS` (`dlls/winecoreaudio.drv/coreaudio.c:2101`) | The Windows environment, in the process's parameters in its PEB, as upstream. The launched program builds its own from the session's (`env.c:884`); a child receives its own from its parent through `new_process` and `get_startup_info` (`env.c:2037-2139`), the upstream path. FEX reads its settings from the process's Windows environment with its own C library, so `FEX_*` variables can differ between processes (FEX `Source/Windows/Common/CRT/Misc.cpp:19-74`) | No `setenv`, `putenv` or `unsetenv` after the session's start. Wine's settings are the same for every process, as upstream's children inherit their parent's Unix environment; the parsed `WINEDEBUG` and `WINEDLLOVERRIDES` are kept once (section 4.6) |
| **Current folder** | The host's, never changed after the start. Single-process mode never asks for it: the launched program's folder is its own (`env.c:1406`), and the server takes its folders as descriptors (`server/paneport.c:266-267`) | The Windows current directory, in the process's parameters, as upstream | Until the fork's commit `26ef95f8`, `NtQueryDirectoryFile` changed the host's folder with `fchdir` around every listing, so any other thread of the app that used a relative path meanwhile got the listed folder, and two processes that listed folders at the same time read each other's files. A listing goes through the folder's descriptor now, in every mode: a new descriptor from `openat` of `.` with `fdopendir`, since a duplicate would share its position with every other handle of the folder, then `fstatat` and `getattrlistat` by name, and the extended attributes by the folder's path, or through the descriptor when the path is too long or the folder has another name by then. No thread changes the current folder. `dir_mutex` guards only the process's own directory cache and is in the record with it (appendix A.2). `getattrlistbulk` could make long listings faster on Apple systems; that waits for a measurement |
| **Descriptors** | One table; numbers are the app's. The session raises the descriptor limit to the maximum once (`set_max_limit` in `init_paneport_session`, `loader.c`). Until S8.1.2 each start did | The process's wineserver socket, its handle-to-descriptor cache (section 4.5), its threads' pipes (five for each thread, `unix_private.h:123-126`) the window driver's two for each thread with a window (`dlls/wineios.drv/event.c:119-131`), and a copy of the socket for each send that goes on in the background (`background_sends` in the record) | At the end the reaper, and no thread of the process, closes the cache's descriptors, those of the unfinished sends and the socket after the last thread (section 5.4), and the reap hooks close what the drivers kept. The other end of a connection sees its end only when the copy that a send keeps is closed too. The server holds the other ends in the same table, so a pseudo-process takes about twice the descriptors of a Wine process of its own; the session logs the limit at its start (section 11) |
| **Standard streams** | The host's descriptors 0, 1 and 2 are never a process's. Wine's debug text of every process goes to the host's `stderr` (`debug.c:190`, `280`, `295`, `311`), which the host logs, and `stdout` and `stderr` are set unbuffered once (`debug.c:205-213`) | The launched program's streams are the descriptors that the launch names, duplicated (`paneport.c:1876-1877`) and closed after the console is set up (`env.c:2010`). A child's standard handles are inherited handles or its parent's console, through the startup information, as upstream | Nothing new |
| **Exit** | `exit` and `_exit` end the app, and so does an `abort`, except for one of a Unix library on a program's thread, which fails one system call, or on a system thread, which ends its process (section 10.1). Single-process mode ends a process without them: `exit_process` and `abort_process` end the calling thread only (`thread.c`) | The process's end (section 7.5) | No new call of `exit` or `_exit`. `exit_process` and `abort_process` leave the descriptors to the reaper, and a thread that holds a lock gives it back before it ends (section 10.1). Wine's fatal errors abort the app, by design (section 10.1) |
| **Kill and termination** | No signal to another process ever exists. `TerminateProcess` is the server's `terminate_process`, which ends each thread through thread control; the server's kill timer is skipped in single-process mode (`server/process.c:584-592`). `raise(SIGUSR2)` signals the calling thread only (`signal_arm64.c:1551`, `1811`, `1816`) | Its own threads | Thread control marks a thread and interrupts it, and the thread leaves by itself where it holds no lock (section 10.1). The trap of the harness refuses SIGUSR1 and SIGQUIT, the signals that upstream sends to threads, from `kill`, `killpg`, `pthread_kill` and `raise` |
| **Signal handlers** | Process-wide by nature. The `SIGUSR2` handler and the guest fault handler (`signal_arm64.c:1746-1766`) and `SIGPIPE` ignored (`server.c:1731-1734`) are installed today at each start | None | Installed once per session (section 4.6). DXMT swaps every signal action of the process around the creation of a MetalFX scaler, a workaround for macOS before version 16 (`src/winemetal/unix/winemetal_unix.c:1480-1494`), which would take the dispatcher's handlers away from every thread for a moment. Its test, `@available(macOS 16, *)`, is true on iOS, so it never runs there. The check of section 3.3 cannot keep it so: it catches a newly imported name, not a new use of one already allowed, so a DXMT update that changes this path needs its review |
| **Signal masks** | `server_block_set` is one constant set, built once (section 4.6) | Masks are per thread, as on any Unix system | Nothing new |
| **Mach ports** | The task port: every process's is the host's own task, in the fork (single-process-wine.md section 4) and in the server (`server/mach.c:156-160`); the exception ports are the host dispatcher's (C-0005 section 4) | A send right on each thread's own port, which thread control takes when the thread starts (`paneport_init_thread` in `paneport.c`). Since the fork's commit `d6a1ae65` it is given back too, today by whoever joins the thread, once the system has ended it (`paneport_join_thread`). The server has one of its own from the thread's first request until it has handled the thread's end (`set_unix_tid` and `release_unix_tid` in `server/thread.c`), so that the name stands for no other port while the server may still use it. The 4096 slots are shared by all processes | Until that commit one right leaked for each thread that ended, which would have grown with every thread of every process. The case `thread_churn` counts the dead names that such a leak leaves ([runtime-macos-harness.md](runtime-macos-harness.md) section 5.9). It also hung at times, in single and in pool mode. The send right was not the cause; the lookup cache of FEX was, and FEX's fork has the fix since its commit `221e2450` ([runtime-macos-harness.md](runtime-macos-harness.md) section 3.1) |
| **Unix process id** | Every process sends the host's `getpid()` to the server (`server.c:1740`). The server's uses: the kill timer, skipped in single-process mode; a field of the process's information; and a lookup of a thread by Unix pid (`server/thread.c:729-738`) for `ptrace` and the Mach task-port exchange, neither of which single-process mode reaches | The Windows process id, which the server gives | The lookup by Unix pid returns nothing in single-process mode since the fork's commit `8692a6e5`, so that no future caller gets another process's thread |
| **umask, locale, limits, time zone** | The umask is read once at the session's start (`paneport.c:2031-2032`); `init_locale` calls `setlocale` at each start today (`env.c:736-738`, `820`), once from now on; the time zone is the C library's, behind `timezone_mutex` | None | Once per session |
| **The process's name** | `set_process_name` would rename the host (`env.c:493-504`) | The image name in the PEB | Skipped in single-process mode |
| **Memory counters** | The working set, which is the app's, and a process's CPU times. `fill_vm_counters` reads the host task (`process.c:1000`), so every process would report the app's memory as its own | The process's views (section 5.1) | A process's virtual size is the sum of its own views. Its private bytes are that sum too, but no more than the memory that the system counts as the app's, since a view counts with the pages that are only reserved. A process gets these numbers for itself, for another process's handle and in the list of all processes |

**The calls that LLVM brings.** `winemetal.so` imports 19 calls of the list of section 3.3, all of them from LLVM. Its libraries also serve LLVM's tools, which start programs, catch signals, and change the folder, the limits, the priority and the umask. For each call the function behind it and that function's callers were looked up in the libraries of LLVM 15.0.7 that `winemetal.so` links, and the list names them. The converter comes to two of the calls:

- **`abort`.** LLVM ends its process when it cannot go on, and a program's shader can lead it there. The pass InstCombine gives up when it still finds something to change in a function after 1000 rounds (`Transforms/InstCombine/InstructionCombining.cpp:4553`). The reader of a DXIL shader gives up when the shader's debug information is broken (`IR/AutoUpgrade.cpp:4209`). The converter runs in a Unix call on the program's thread, so by the sources this call fails and the program gets no shader. The `abort` that `winemetal.so` calls is the one of the Wine fork, which leaves the other threads alone, so the app goes on (section 10.1). No case leads the converter there.
- **`exit`.** LLVM's linker ends the process when it finds an error in one of the three built libraries of DXMT's own that the converter links to a shader. Nothing that a program does changes them.

`sigaction` is also in DXMT's own code, in the function of the row about signal handlers, which never runs on iOS.

**What the checks cover.** The cases of `process_identity.exe` run two programs in one session. Each sets the same environment variable, goes to a folder of its own, opens files under one name and ends, and neither may see what is the other's. `proc_list.exe` lists two folders in two processes at the same time (the case `list_beside`). The list of calls on the host's state in section 3.3 keeps a later change from adding one unnoticed.

## 7. Creating a process (S8.1.4)

This section and sections 9.2, 9.3 and 10.1 describe S8.1.4 as it was built: the Wine fork at commit `3700902e`, the DXMT fork at `bafcbc29` and the host's interface 1.23. They name functions without lines. It has run on macOS, and no iPhone has run it (section 1).

### 7.1 Before S8.1.4

Upstream's `NtCreateUserProcess` (`process.c`) makes a socket pair, gives one end to the server, names it in `new_process`, makes the first thread in the server with `new_thread`, and then starts a Unix process: `spawn_process` forks twice and executes Wine's loader. The fork had no other way for single-process mode, so the harness's trap caught the `fork` (single-process-wine.md section 11), and in the app no program could start another one.

The host launches the session's first program by a path of its own. `__wine_paneport_process_launch` makes the socket pair, gives the server its end through the server library and starts a thread that runs `paneport_start_process`. The host launches one program per session and goes on refusing a second one. The fork's entry point takes more launches, which only the harness uses (section 11). The prefix has one drive for the folder of a launched program, `D:`, so a second launch from another folder is refused as long as a launched program runs.

### 7.2 The order of a creation

In single-process mode `NtCreateUserProcess` takes the steps below. Nothing forks or executes a file. `__wine_unix_spawnvp`, through which Unix code starts a program, fails with `STATUS_NOT_SUPPORTED`. The last column says what the caller gets when a step fails.

| Step | What happens | When it fails |
|---|---|---|
| 1. The request | A request with a debug object is refused (section 8). `get_pe_file_info` opens the program's file and reads its header. No descriptor of the parent's current folder is opened, since only a Unix process has such a folder of its own | `STATUS_NOT_SUPPORTED`; or the status of `get_pe_file_info`, also for a file that is no Windows program, which upstream would start as a Unix program |
| 2. The program | `paneport_check_program` says whether the session lets this program start, and whether it is a helper (sections 7.4 and 10.2) | `STATUS_ACCESS_DENIED`, which a program sees as `ERROR_ACCESS_DENIED` |
| 3. The reaper | `paneport_wait_for_reaper` waits, at most 2 s, until nothing is left of the processes that have ended (section 9.3) | The creation goes on |
| 4. The parameters | The command line, the startup information, the environment and the lists of handles, as upstream | The status of the failed call; `STATUS_NO_MEMORY` for the command line |
| 5. The record | `paneport_new_process` takes a slot of the table and a number for the child (section 4.2), the data of its first thread, and its share of the JIT pool (section 9.2) | `STATUS_INSUFFICIENT_RESOURCES` when 63 processes run already, with a line in the host's log; `STATUS_NO_MEMORY` when the pool has no room |
| 6. The connection | The socket pair, whose one end goes to the server | `STATUS_TOO_MANY_OPENED_FILES` |
| 7. The server | `new_process`, with the child's number and role beside what upstream sends | The server's status; `STATUS_SHUTDOWN_IN_PROGRESS` once the session has begun to end |
| 8. The host | `register_process` of the bridge gets the parent's handle and the child's role, and gives the child's handle (section 7.4) | `STATUS_INSUFFICIENT_RESOURCES`, with a line in the log that has the host's code |
| 9. The thread in the server | `new_thread`, as upstream | The server's status |
| 10. The thread | `paneport_spawn_process` starts the child's first thread, joinable (section 5.4) and with a stack of 8 MiB, as a launch does | `STATUS_NO_MEMORY` |
| 11. The child's start | The parent waits until the child has started and reads the result (`get_new_process_info`), as upstream | The child's exit code, or `STATUS_INTERNAL_ERROR` when that is 0 |

**Why this order.** The checks come first, because then nothing has to be undone. The wait comes before the record, the socket and the server, so a parent that is ended in it leaves nothing of a child behind. The pool is asked before the server, so a child without room never exists for Windows. The host is asked after the server and before the child has a thread. The server reports the end of a process only when it had a thread, so no end can come before the host knows the handle.

**A parent that is ended on the way.** From step 5 until the child's first thread exists, the parent's thread counts as holding a lock (`enter_unix_lock`, section 10.1). When it is ended there, its next server call fails, everything is undone as after any other failure, and only then does the thread leave. When the child's thread exists already, the child lives on. So a parent never leaves half a child behind.

**A creation that fails** in steps 6 to 9 gives the record and its room in the pool back (`paneport_drop_process`). If the host knows the child by then, the fork reports its end with exit code 1 and without a start. A thread that cannot be created closes the child's connection, and the server reports the end.

**The child's start.** `process_main` hands the thread its record and runs `paneport_start_process`, as for a launched program. What runs once per session (section 4.6) does not run again. `start_main_thread` then makes the first TEB and the PEB (section 5.3), connects to the server through the record's socket, reads the startup information from the server (command line, environment, current folder, standard handles), maps the main image (section 5.2) and the child's own copy of PE ntdll, and sends `init_process_done`, which ends the parent's wait. The fork then reports the start to the host (`process_started`) and enters the program. PE ntdll loads the child's DLLs, each a copy of its own (section 9). `paneport_boot` runs only in a process without startup information, which is a launched one. A child created suspended waits before its entry, as every thread created suspended does.

**A program that cannot map its PE ntdll ends alone,** with the status of the failure and a line in the host's log (`load_failed` in `loader.c`). A full image part of the pool is one reason (section 9.3). Before S8.1.4 this ended the app. The rule holds for a launched program too.

### 7.3 The second wineserver connection

Each pseudo-process has its own connection. The server's end belongs to its process object, and the other end lies in its record (`fd_socket`), never in a global. Every thread of the process sends its request, reply and wait pipes over it when it starts, so the server attaches each thread to the right process. The descriptors that the server hands out for the process's handles come back over it into the process's own cache (section 4.5).

All processes have the same Unix process id, and a process can end before it has read its Windows id. So the server knows each process by the number of its slot as well: a launch hands the number over with the socket, and `new_process` has it as a new member (server protocol 965). The server reports the end of a process under this number (`paneport_process_ended`).

### 7.4 What the host gets

- **A table of processes.** The host's session keeps a record of each process (`src/native/host/process_table.h`): its handle, its parent's handle, its state and its exit code. Handles count up from 1 and are never given out twice. The launched program's record stays until the app ends. The table has 128 records. When all are used, a new process takes that of the process whose exit event was posted first, and the old handle names nothing any more.
- **A role for each process.** A process is a program of the title, the Dock host or a helper. The host names the role of the program that it launches (`kind` in the launch: a program of the title or the Dock host, never a helper). A program that another one starts is a helper when the session's list of helpers names it, and a program of the title otherwise. The server gets the role with the process, because the end of the session depends on it. The host gets it in `register_process`, and both events of a process carry it.
- **Two new members of the bridge,** which has version 11 with them. `register_process( parent, role, &process )` gives the host's handle for a process that is about to start. `process_left( process )` names a process that was left behind. A process that `register_process` took always gets an end: `process_exited` with its exit code, or with exit code 1 and without a start when its creation failed.
- **The events.** `PP_EVENT_PROCESS_STARTED` and `PP_EVENT_PROCESS_EXITED` carry the handle of the process that started it, 0 for the launched program, and the role. So the app can tell the title's program from its helpers. A process that never started has an exit event alone. `PP_EVENT_SESSION_ENDED` comes last and carries the number of processes that were left behind.
- **The launched program's output.** Its exit event comes after its last line, for which the reader must see the end of the pipes. A child can inherit the pipes and hold them open, so a launcher that starts the game and ends would get its exit event only when the game ends. So once a program of the session has started another one, the exit event waits only until the reader has taken what the pipes hold at that moment. The reader then reads on, and later lines arrive after the event, under the launched program's handle (Q8 (c), answered on 2026-12-21). The rules of the order are in `src/native/include/paneport/session.h`, [native-host.md](native-host.md) section 5 and [interop.md](interop.md) section 4.
- **Terminate and query** take the handle of any process of the session. The server can end no process that has no thread yet, so the process's slot keeps such a request, and the thread that starts the process passes it on (`end_unstarted_process` and `set_process_starting` in `unix_process.c`). Until the slot has the handle, the fork refuses. The host then asks again for up to 100 ms, and a process that has ended meanwhile counts as done. A query takes no lock.
- **The Steam token** is for the launched program only, as C-0005 section 2 has it for the Dock host. A program that another one started asks in vain and gets `STATUS_ACCESS_DENIED` (`dlls/ntdll/unix/steam_token.c`).
- **The session's configuration** has the folder of the title's files (`install_folder`), the programs that may not start (`blocked_programs`) and the helpers (`helper_programs`), both as paths relative to that folder, and the shares of the JIT pool for the title's program, for a helper and for any other program (`title_share`, `helper_share`, `program_share`; section 9.2). `pp_session_config_t` and the fork's `struct wine_paneport_session` have the same members.

**The end of a session** follows C-0005 1.7 section 2, which took over the answer to Q1. The server decides it (`server/process.c`). Only a program of the title keeps the session, and neither the Dock host nor a helper does. A launcher that starts the game and ends does not end the session, because the game still runs.

1. The session begins to end when its last program of the title has ended; when the Dock host ends and no program of the title runs, as before the game has started; or when the host asks for it.
2. From then on no program starts. `new_process` fails, and so does a launch. A process that was made just before and has no thread yet gets none (`drop_unstarted_processes`).
3. The server sets its shutdown event. When a Dock host runs that has asked for this event, every other process is ended at once, with exit code 1, and the Dock host has 5 s to sign off from Steam (`WINE_PANEPORT_SIGN_OFF_MS`, [dock-host.md](dock-host.md) section 4.4). When it ends by itself, the wait is over. After the 5 s it is ended too. A Dock host asks for the event with `NtSetInformationProcess` and `ProcessWineMakeProcessSystem`, upstream's call for a process that runs only as long as others do.
4. When no Dock host runs, or it has not asked, every process is ended at once.
5. When the last process has ended, the server saves the registry and its thread returns. The reaper then waits up to 2 s for threads that have not left yet (section 5.4). After that the host posts the session-ended event: the session has ended.

The host asks for the end with `pp_session_begin_stop`, on any thread, which returns at once. `pp_session_stop`, on the main thread, asks for it as well if nobody has, waits, and joins the session's threads. Asking twice changes nothing and does not shorten the Dock host's time. A session that fails gives the Dock host no such time, as C-0005 says: either its start failed and nothing runs yet, or the check of the signal dispatcher failed when the launched program started, and that program itself is ended.

**Left behind.** A process was left behind when one of its threads has still not left after that last wait. For Windows the process has ended, but such a thread may still finish a call that it had started, and in rare cases it may still run code of the program. The process's memory, its record and its descriptors stay in use until the app restarts. The reaper names each such process to the host with `process_left`, the session-ended event carries their number, and the app then shows a short notice that restarting Paneport frees the memory (Q8 (c) with the notice of (b), and C-0005 section 2).

### 7.5 What ends with a pseudo-process, and what stays

**Ends with it:**

- its threads, by the rules of section 10.1;
- its descriptors: each thread's pipes, which the thread closes as it leaves; those of the cache and the socket, which the reaper closes after the last thread (section 5.4);
- its views, the images, heaps, stacks, TEBs and PEB, which the reaper deletes (section 5.4), and with them its code buffers in the pool, its image slots, which stay free for the same files, and its bits in the ARM64EC code map. FEX's own end of a process returns nothing (`ProcessTerm` is empty, FEX `Source/Windows/ARM64EC/Module.cpp:733`), so the reaper is what returns FEX's buffers;
- its record. Its slot in the table keeps the handle, the state and the exit code until another process needs the slot (section 4.2);
- what the Unix libraries keep for it, through each library's hook `__wine_unix_process_reap` (`include/wine/unix_process.h`). The reaper calls it in three steps: STOP, when the process ends itself or its end is reported, stops what would keep a thread inside the host; ENDED, at the reported end, takes away what the player sees and hears of the process; FREE, after the last thread, frees its objects while its memory is still there. The hook waits for no lock. It tries, and when a thread holds the lock the reaper calls it again at its next tick, so a thread that stays cannot stall the reaper.
  - win32u (`dlls/win32u/process.c`) frees the process's fonts, windows, DCEs, classes, GDI objects, clipboard and the rest of its state in FREE. Its windows on the screen are the driver's.
  - wineios (`dlls/wineios.drv/iosdrv_main.c`): in ENDED the process's swapchain views leave the layer, its cursor goes, the display mode that it set goes back, and the focus passes on (below). When one of the process's threads was still telling the windows of a new display size, a thread of another process does that again, and so on if that one is ended too (`iosdrv_take_display_change` in `display.c`). FREE frees its views, windows, cursors and its threads' wake pipes. The newest visible view still takes the layer when two processes have one; M8.4 looks for a better rule.
  - winecoreaudio (`dlls/winecoreaudio.drv/coreaudio.c`): in STOP the threads that wait for the next period leave, in ENDED the process's streams stop, and the reaper comes back while the virtual device still pulls from one, because the pull reads a buffer in the process's memory. FREE frees the streams and the outputs.
  - opengl32 (`dlls/opengl32/unix_wgl.c`): FREE frees the process's map of buffer storage. The Vulkan instance and its devices are one set for the session, counted under a lock, and the last process that uses them destroys them. A process that ends does not detach from the library.
  - winemetal (DXMT, `src/winemetal/unix/winemetal_process.c`): each D3D device has a thread that waits for shared events in a run loop, inside a Unix call. STOP ends that wait through a source of the run loop, which also reaches a loop that has not started yet. FREE waits until the GPU has finished the process's command buffers. It then releases the Metal objects that the process left, which the library counts for each process, on a queue of the system, and writes a line with their number and size.

**The focus after an end.** The server destroys the windows of a process that has ended, and the phone has no window manager that picks the next one. So the driver passes the focus to the topmost window that can have it: visible, enabled and not minimized. When the player would see no window at all, it restores the topmost minimized one (`iosdrv_end_focus` in `dlls/wineios.drv/window.c`): a launcher that minimized itself when it started the game comes back when the game ends. The end of any process counts, so the end of a helper can bring a waiting launcher back too. A window that its program minimized also comes back when the player returns to the app.

**Stays:**

- until its last thread has left, its record, its views and the numbers of its descriptors (section 5.4). A process that is left behind keeps them until the app restarts;
- the server's process object, until its last handle is closed, so that the parent reads the exit code;
- the session, its server and every other process;
- the pool's ranges: a slot keeps its range for its file (section 9);
- the Unix libraries' shared state: the screen, the layer, the input queue and the audio route;
- the host's record of the process, until another process takes it (section 7.4).

**Not bounded.** `gethostbyname` and `gethostbyaddr` of `ws2_32` wait in the system's resolver under one lock, and nothing is known to end that wait early. The reaper cuts the system call in which the resolver waits (section 10.1), but whether the resolver gives up then was not measured. A thread that is ended there leaves when the lookup returns. Until then other programs wait too when they call one of the two, and after 5 s the reaper names the thread in the log. The stage accepted this for S8.1.4.

## 8. Handles, waits, pipes, shared memory and exit codes (S8.1.5)

Nearly everything that two Windows processes share lives in the wineserver, which keeps it per client already. The server knows each pseudo-process by its own socket (section 7), so none of the following needs a change of the server's design. What S8.1.4 changed in the server is small: each process has a number and a role, the roles decide when the session ends (section 7.4), a process that never got a thread is freed, and the server keeps its own right on each thread's port (section 10.1). The per-process half on the Unix side came with S8.1.2 (section 4). S8.1.5 added tests. They needed one change of the Wine fork: on Apple systems the server could not reach a thread that sleeps, so a call of another process that needed this thread waited until the sleep was over (single-process-wine.md section 7).

| Between processes | How it works in single-process mode |
|---|---|
| **Handles** | Server objects in per-process handle tables. `DuplicateHandle` across processes is the server's `dup_handle` with a source and a target process (`protocol.def:1424`); inheritance at `CreateProcess` is the handle list and flags of `new_process` (`protocol.def:1127`). Unchanged. |
| **Descriptors behind handles** | A process asks the server for the descriptor of a handle (`get_handle_fd`, `protocol.def:1681`) and receives a copy over its own socket with `SCM_RIGHTS`, which inside one process is a `dup` (single-process-wine.md section 13). The copy goes into that process's handle-to-descriptor cache, which section 4 makes per process, so two processes that hold handles with the same number never see each other's descriptors. |
| **Waits** | `NtWaitForMultipleObjects` sends `select` (`protocol.def:1480`) over the waiting thread's own request pipe and waits on its own wait pipe, both per thread. A wait on another process's object, a process handle among them, is a server wait. Unchanged. The in-process synchronization cache of `sync.c`, which maps handles to local objects, is per process (section 3). |
| **Anonymous and named pipes** | Server objects of the named-pipe device, backed by socket pairs whose descriptors each process obtains through `get_handle_fd`. The ends live in one descriptor table, which is harmless: each process reaches only the ends that the server gave it. |
| **Shared memory** | A section (`create_mapping`, `protocol.def:1848`) is a file that the server owns; an anonymous section is a temporary file in the server's folder `.paneport-server` (single-process-wine.md section 9). Each process maps its own view of it with `mmap(MAP_SHARED)` at an address of its own, so two views of one section share their pages within one address space. Neither view is executable, and an image with a shared writable section is refused in the pool (runtime-ios.md section 5.2). |
| **Exit codes** | The server records a process's exit code and signals the process object when its last thread is gone; in single-process mode a process whose last thread ended is dead at once (single-process-wine.md section 4). `GetExitCodeProcess` and a wait on the child's handle therefore work as upstream. |
| **The start of a child** | The parent waits for the child's start through `get_new_process_info` (`protocol.def:1151`). A child that fails before its first request closes its end of the socket, so that the server ends it and the parent's wait returns with the failure (section 7.2). |
| **Another process's memory** | `ReadProcessMemory` and `WriteProcessMemory` are the server's `read_process_memory` and `write_process_memory` (`protocol.def:2078`, `2087`), which on Apple systems read and write through the process's task port. In single-process mode every process's task port is the host's own task (single-process-wine.md section 4), so the server copies within one address space, which is right because every process's memory is in it. |
| **Virtual memory and threads in another process** | `VirtualAllocEx`, `VirtualProtectEx`, `NtMapViewOfSection` into another process and `CreateRemoteThread` are APCs that the server queues to a thread of the target process (`queue_apc`, `protocol.def:1389`). That thread runs them as itself, so the views that they make are owned by the target, as section 5 needs. |
| **Termination** | `TerminateProcess` of another process is the server's `terminate_process` (`protocol.def:1225`), which kills each of its threads, interrupting through thread control any that is not in a server wait (single-process-wine.md section 7), never by a signal to the host. Each thread leaves by the rules of section 10.1, and the reaper runs the rest of the process's end (section 5.4). |

**The tests.** `cross_process` came with S8.1.7 and S8.1.4: a pipe, a named event, a shared section, and a wait on a child's exit code. S8.1.5 has three cases:

- **`remote_alloc`,** in every mode. The parent works in the memory of a child whose only thread waits in a read, sleeps, or computes. It allocates memory there, writes to it, protects it, asks what it is and reads it back. It maps a section and starts a thread, which uses both, and takes everything away again. The child then goes on as if nothing had happened: its read returns what the parent writes after that.
- **`child_window`,** in single and pool mode with a display. A child shows a window in front of the parent's and ends: by itself, by `TerminateProcess`, and by `TerminateProcess` while it draws. The child's window must be gone, and the parent's must be back with the keys. The harness reads the layer to see it.
- **`launcher_restored`** is the same with a parent that minimizes its window before it starts each child, as a launcher does (section 7.5), and with one child more, which never has a window.

**What does not work, by design.** No debugger attaches: `NtCreateUserProcess` refuses a debug object (section 7.2), and `NtDebugActiveProcess` refuses a process that runs, both with `STATUS_NOT_SUPPORTED`. For each event of a debugged process the server stops all its threads, and when this was decided, a stopped thread could hold a lock that the threads of every process need. Since then a suspended thread goes on to the end of its call before it stops (section 10.1), so that reason is gone. But no program has shown a need, and nobody has tried a debugger here.

## 9. The JIT code pool with several processes

### 9.1 What stays

One pool for the app (C-0006 section 3): regions of 128 MiB that the debugger prepares, 512 MiB by default, of which K regions keep native PE images (K = 1 in the product) and the others FEX's generated code, in granules of 64 KiB under `virtual_mutex` (runtime-ios.md sections 4 and 5). Several processes change nothing of that. They change who takes the pool's room, and how much of it is kept free for each.

### 9.2 The code part: a share for each process

**Why.** FEX reads the limit of generated code once, at its start (FEX `Source/Windows/Common/Allocator.cpp:56-60`), and sizes its buffers from it. Its largest buffer is the largest power of two up to 32 MiB for which three buffers and 4 MiB fit in the limit, and never less than 1 MiB. Its first buffer is 16 MiB or the largest, whichever is smaller (FEX `FEXCore/Source/Interface/Core/SharedCodeBufferManager.cpp:46-58`, `152`). When a buffer is refused, FEX waits 2 seconds for its own older buffers and then stops with an error (`SharedCodeBufferManager.cpp:66-74`). Before S8.1.4 ntdll reported the whole code part to every process and kept nothing free for any, so several processes would have sized their buffers as if each were alone.

**The rule** (C-0006 1.4 section 3 step 8; `virtual.c`). ntdll keeps a share of the code part free for each process, from before the server knows the process until the server has reported its end. FEX does not change.

- **A share is four address ranges,** and not a number of bytes: a small one, and three of the size of FEX's largest buffer. A buffer lies in one piece. If the processes took their buffers in turn from what is free, holes would stay between them that are too small for the next buffer, whatever they add up to. There are three because FEX counts on three buffers at once: the newest, the full one before it, and an older one that a thread keeps until it compiles something again. The small range takes FEX's dispatcher and whatever else is no buffer.
- **The report.** `unixcall_jit_get_code_limit` returns the size of the caller's share, in place of the whole code part.
- **Not a cap.** A process gets memory from its own ranges first and then from what is kept for nobody (`jit_pool_alloc`). A request is refused only when nothing is left but the room of others, or when the end of its process has been reported. So a process alone in the session can use the whole code part, and a buffer beyond the share does not end a game.
- **Admission** (`virtual_admit_process`). The four ranges are looked for in memory that is neither used nor kept. When the wanted share has no place, the process gets the next smaller one, and a line in the host's log says so. When not even the smallest has a place, the process does not start: the program that wants it gets `STATUS_NO_MEMORY` (section 7.2, step 5), and a launch of the host `PP_WINE_E_OUT_OF_MEMORY`.
- **The end** (`virtual_retire_process`). At the server's report the ranges go back. What the process still uses of them stays in use until its views go.

| Share | What ntdll reports | Ranges | FEX's largest buffer | First buffer | Three buffers and the dispatcher |
|---|---|---|---|---|---|
| large | 100 MiB | 4 MiB and 3 x 32 MiB | 32 MiB | 16 MiB | 96.06 MiB |
| medium | 52 MiB | 4 MiB and 3 x 16 MiB | 16 MiB | 16 MiB | 48.06 MiB |
| small | 16 MiB | 4 MiB and 3 x 4 MiB | 4 MiB | 4 MiB | 12.06 MiB |
| tiny | 4 MiB | 1 MiB and 3 x 1 MiB | 1 MiB | 1 MiB | 3.06 MiB |

**Who gets which share** was question Q4, answered (a) on 2026-12-21 (`admit_process` in `unix_process.c`):

| Program | Share | Default |
|---|---|---|
| The program that the host launches for the title | `title_share` | large |
| The first program that the Dock host starts and that is no helper: the game, or the launcher that starts it | `title_share` | large |
| A helper | `helper_share` | small |
| The Dock host, and every other program | `program_share` | medium |

The three names are members of the session's configuration (section 7.4). A 0 stands for the default, and a session with an unknown value does not start. On the Direct path, when the title's program is a launcher, the launcher has the large share and its game a medium one, as C-0006 says. On the Dock path nothing names the game's program, because a title's `executable` serves the Direct path only (C-0008), so the rule takes the first program. When its creation fails, the next program takes its place. A field of the entry that names the game's program, Q4 (b), waits until a title's Dock path starts another program before its game.

**What the rule does not cover.** A request larger than the share's largest buffer, one aligned to more than 64 KiB, and a fourth buffer that lives at the same time have no range of their own: they get memory that is kept for nobody or are refused. Requests that are no buffers can cut a process's own ranges into parts, so the small range takes them first. The image part has no shares (section 9.3).

**How it was tested.** The functions of `virtual.c` ran alone in a test with random processes, requests and ends. No buffer within a share was refused, and an admission was refused exactly when no four ranges were free. The cases with children passed in the Linux build with a stand-in for the pool, except `children_stress`, which needs more room (section 9.4). Neither the test nor the stand-in is in a repository. On macOS every case with the JIT pool has passed with the shares (section 1). `pool_children` shows there that they are kept free: a start is refused although the programs that run use only a part of theirs. Since 2026-12-24 the harness compares the share that each process got with its role, in every case with the pool (section 11). It found every share as it should be in the two complete runs that had it and passed, [51510451136](https://github.com/recelilious/Paneport/actions/runs/51510451136) with 231 cases and [51526959227](https://github.com/recelilious/Paneport/actions/runs/51526959227) with 233. No iPhone has run the shares.

### 9.3 The image part: a copy for each process

Each process maps its own copy of every native PE module that it loads: Wine's own ARM64EC modules, FEX's module and DXMT's. Native code reaches its data relative to the program counter, and the data is per process, so the code cannot be shared. The x86-64 modules of a program are not in the pool: FEX translates them, and they are ordinary memory.

- **Two live processes that map one file already get two slots.** The search for a free slot of the same file skips a slot in use (`virtual.c:1950`) and cuts a new range (`virtual.c:1965-1998`), and a view finds its slot by its base (`virtual.c:1910-1917`).
- **The Unix side's end of a process frees its slots for their files.** `delete_view` calls `jit_pool_release_image`, which makes the data pages inaccessible and marks the slot free (`virtual.c:2196`, `2023-2048`); the next mapping of the same file takes it and clears it. Under D2 a page of an image region is code for good or data for good (runtime-ios.md section 5.2), so a free slot serves its own file only, and the image part keeps, for each file, as many slots as the most instances of it that were alive at once, for the rest of the app's life.
- **A creation waits for the processes that are ending.** A child that maps a file while an earlier process that mapped it is still ending finds the slot in use and cuts a new range, which it keeps for good by the rule above, though the two never lived together for Windows. So `NtCreateUserProcess` waits, up to 2 seconds in all, until nothing is left of the processes whose end has been reported (`paneport_wait_for_reaper`; section 7.2, step 3). A process that the reaper has named in the log after 5 s has a thread that stays (section 5.4). It holds no parent up, and it keeps its slots. The wait comes after `get_pe_file_info`, which is a server call: the server reports an end in the same step in which it wakes those who wait for that end, so the report of a process that the parent saw end is there by then. A parent that is ended in the wait stops waiting, since it would wait for its own process, and leaves at a later step. What it held then is two strings of the C heap, which leak, and the file's handle, which its process's end closes. A launch by the host does not wait, and the app makes only one in a session. The harness makes 71 in the case `process_launches`, whose first program waits instead (section 11).
- **A full image part** refuses the image with `STATUS_NO_MEMORY` (`virtual.c:4497-4508`, runtime-ios.md section 5.7): the child's loader fails, and the child ends with that status. That holds for the child's own PE ntdll too, its first image (section 7.2). So a missing slot ends the child and never the app.
- **Each slot has an owner**, the index of the process that uses it. When the reaper has taken a process's memory away, ntdll checks that none of its slots is still in use. No later process could take such a slot, so ntdll gives it back and says so in the host's log (`jit_pool_check_images`).
- **The image part has no shares.** What a process has there is in the line `process memory:` that its end writes (section 5.3).

### 9.4 The arithmetic, default pool of 512 MiB, K = 1

The image part is 128 MiB and the code part 384 MiB. Measured with the stripped modules that the app carries: the Direct3D 11 triangle takes 46.31 MiB of slots (runtime-ios.md section 5.7), and a console program's six images 11.9 MiB of spans, which are 12.45 MB (the `runtime` job's `session_bundle_layout` case, which runs `console.exe` with the stripped modules). The modules of the harness's own build keep their debug sections. With these the same images take 29 MiB, or 30.4 MB (runtime-ios.md section 5.6), so four such programs would fill the image part. Since S8.1.4 the harness therefore runs every case with children from the app's shape of the runtime in single and pool mode ([runtime-macos-harness.md](runtime-macos-harness.md) section 5.5), and the numbers of this section hold there too. FEX with its defaults holds 16.06 MiB at a process's start. No game, launcher or Dock host has been measured, so their rows assume the triangle's size.

| Case | Image part (128 MiB) | Code part (384 MiB) | Verdict |
|---|---|---|---|
| A game and its launcher | 46.3 + 46.3 = 92.6 MiB with the triangle's size, but runtime-ios.md section 5.7 estimates 150 to 250 MiB of spans for a real game, which alone passes 128 MiB | shares 100 + 52 = 152 MiB: the launcher is the title's program and has the large one | Unknown until a real title is measured. K = 2 gives 256 MiB of images and 256 MiB of code, where both shares fit. K = 3 gives 384 and 128, where the game, which starts second, gets a small share. A smaller share costs headroom, not the app (section 9.2), and K comes from the title's entry by Q7 (a), answered on 2026-12-21 |
| The Dock host and a game | 12 to 46.3 for the Dock host + the game's 150 to 250 MiB | shares 52 + 100 = 152 MiB | Unknown in the same way. K = 2 holds a game of up to about 210 MiB beside the largest Dock host, and both shares. K = 3 leaves 128 MiB of code, where the game, which starts second, gets a medium share in place of the large one |
| A parent and many children of the console's size | about 12 MiB for each process: about ten processes at K = 1, twenty at K = 2, thirty at K = 3 | eleven processes at K = 1, nine at K = 2, four at K = 3 (next table) | At K = 1 the image part is full first, at K = 2 and 3 the code part |

**How many processes the code part holds** follows from the rule of section 9.2, when they start in turn and all live on. A region whose address is no multiple of 64 KiB loses one granule of its 128 MiB (runtime-ios.md section 4.4). In run [51281916171](https://github.com/recelilious/Paneport/actions/runs/51281916171) every region of generated code lost one in 121 of the 153 sessions with the default pool, and none did in 27. The table is for regions that lose one:

| Regions of generated code | The shares, in the order of the starts | Processes |
|---|---|---|
| 1: a pool of 256 MiB, or the default pool at K = 3 | large, small, tiny, tiny | 4 |
| 1, when the Dock host is launched | medium for the Dock host, medium for the game, small, tiny | 4 |
| 2: the default pool at K = 2 | large, 2 medium, 2 small, 4 tiny | 9 |
| 3: the default pool at K = 1 | large, 5 medium, 5 tiny | 11 |
| 4: a pool of 640 MiB at K = 1, for a test | large, 7 medium, 2 small, 3 tiny | 13 |

The next process is refused. When no region loses a granule, the larger shares fill them without a rest, and the numbers differ: 5 processes for one region, 4 for two, 9 for three and 11 for four.

**So the stress test runs in the harness's single mode,** which has no pool. Its children, all alive at once, fit in no pool. Pool mode has two small cases, one for each refusal (Q3 (a), answered on 2026-12-21; section 11), since the phone would show them. `pool_children` takes a pool of 256 MiB: the parent and three children get shares, or four when the region loses no granule, and the next start fails with `STATUS_NO_MEMORY`. `pool_images` takes one of 640 MiB with one image region. There about ten console programs fill the image part, and the code part has room for more than that. In the default pool the two would run out at nearly the same number.

**K comes from the title's entry** (Q7 (a), answered on 2026-12-21): a new optional field of the entry gives the number of image regions, set from measurements of the title, and a title whose entry has none runs with K = 1. An optional field changes the schema only (C-0008 section 5). It is set together with `jitPoolMiB`, because K = 2 needs a pool of at least 384 MiB and K = 3 one of at least 512 MiB, and the pool stays within one eighth of the memory limit (C-0006 section 4). The host must know K before it requests the pool, as it must know the pool's size: today only a test export chooses two image regions, and only before the request (`pp_test_jit_set_layout_plan` in `src/native/include/paneport/testing.h`), so the product needs a way for the app to pass K with its request, a new function or member of the host's interface, which raises its minor version and changes the passages of C-0005 and C-0006 that say the request names a size (section 12). M8.4 measures real pairs and sets the field in their entries; the stage that first runs a title that needs K = 2 or 3 adds the field to the schema and that way to the host, and until then every title runs with K = 1.

### 9.5 What depends on the first device run of D2

D2 has run on the phone, as designed (section 1). In the sitting the pool had four regions, one for images. The console program's images took 12,451,840 bytes of spans, the number of the harness, and in the triangle's passing run, on `0af1b805`, the Direct3D 11 triangle's 26 images took 48,431,104 bytes, each program's in the one image region, with `pool_pe_refusals 0`. The records are [2026-12-18-l4-first-program.md](../evidence/2026-12-18-l4-first-program.md) and [2026-12-20-l5-one-triangle.md](../evidence/2026-12-20-l5-one-triangle.md); the name D2 is this document's, not the records'. So the column "D2 as designed" below is the one that holds; the other columns stay as the record of what each outcome would have meant. Its result decided only the image part; everything else of this document holds under each outcome.

| Answer | D2 as designed | Data pages as ordinary memory (the first layout) | One small region per native module, planned at the app's start | Signed Mach-O carriers |
|---|---|---|---|---|
| The record, the accessor, the owners of views, the descriptor cache, the reaper | Unchanged | Unchanged | Unchanged | Unchanged |
| A share of the code part for each process | As section 9.2 | The same | The same | The same, and the code part is the whole pool |
| Two slots for one file in two processes | As section 9.3 | The same arithmetic. A free slot could serve another file, since no page keeps its kind for good | The plan must name, before any title runs, how many instances of each module it holds, so the number of processes is fixed at the app's start | A carrier gives one instance, because the system's loader maps a file once. A second process needs a second copy of each carrier in the bundle, so the number of processes is fixed when the app is built. M8.1 would then need its own decision |
| As many children as the stress test starts, on the phone | Not possible | Not possible | Not possible | Not possible |

The design is right for every outcome because the image part is behind the pool's allocator, which section 9.3 changes only by an owner's index; what changes with the outcome is the arithmetic of section 9.4 and, for carriers, how many processes can exist at all.

## 10. Faults and the helper policy (S8.1.6)

### 10.1 A fault outside the guest exception path ends the app

There is no crash isolation, and M8.1 does not try to build any. Every pseudo-process is a group of threads in the one task, with one signal dispatcher, one heap of the C library, one copy of each Unix library and one JIT code pool. So two things need rules: which fault stays inside its process, and how a thread that has ended leaves without harm to the others.

- **What stays inside a process.** A guest fault that Wine turns into a Windows exception, through the guest fault handler that the fork registered with the host's dispatcher (C-0005 section 4, single-process-wine.md section 6): an access violation, an illegal instruction, a breakpoint or a division by zero in the program's code. The process's own handlers see it. An exception that the process does not handle ends that process only, with the exception's code as its exit code, and the host reports the end as a guest process ended by an unhandled Windows exception (C-0005 section 2), for a child as for the launched program (section 7). `winedbg.exe`, which the `AeDebug` key would start, is refused (section 10.2).
- **What ends the app.** Every other fault: one that the dispatcher does not route to the guest path, one that Wine's handler declines, a fatal error of Wine's Unix side (`paneport_fatal`, which aborts), an assertion of a Unix library on a host thread, a fault inside the guest fault handler itself, an `abort` that the C library calls itself (below), a stack overflow of a host thread. The dispatcher writes the crash record and the app ends (C-0005 section 2), whichever pseudo-process caused it. The text of a fatal error ends with the number of the process whose thread met it, such as `; process 0020`.
- **A system call that crashes** goes back to its program with the exception's code, as upstream. The usual cause is a bad pointer of the program. A failed assertion on a program's thread takes the same way, and so does an `abort` of a Unix library (the next point). The call's frames are gone then, so ntdll first gives back the locks that the call had taken, and says so in the host's log (`paneport_fault_in_call` in `unix_process.c`). What such a lock guards may be half changed, as upstream after such a crash. A thread that has been ended meanwhile leaves on its way back to the program. ntdll keeps the first eight locks of a thread, and a crash with more ends the app. A thread that runs no program, such as the timer thread of the sound driver, has nothing to go back to: its crash ends its process, or the app when it holds a lock. When the data of a server's reply cannot go to a bad pointer of the program, nothing crashes: the call returns `STATUS_ACCESS_VIOLATION`, and the thread goes on (`read_reply_data` in `server.c`). But when a part of the reply is missing, because the system took it with the failed read or because the reply is larger than what the pipe holds, nobody can tell where the next one starts. The thread then ends, as upstream, and one that holds a lock ends when it gives that back (`lose_server`). A request is the same the other way round. One that is larger than what a pipe takes at once (`PIPE_BUF`) goes out in parts, and with a pointer that is good for the first part only, the server would wait for the rest of it. So the data of such a request is read first, and the call fails with `STATUS_ACCESS_VIOLATION` before anything is sent (`send_request` in `server.c`).
- **The Unix libraries have an `abort` of their own.** Before the one of Apple's C library raises SIGABRT, it blocks every signal on all other threads of the process, and on its own thread every one but SIGABRT, SIGSEGV and SIGBUS. A failed `assert` ends in the same function. Upstream this costs one process, here it would cost the whole app. Wine's handler sends the thread back to its program, and nobody gives the signals back. Another thread that then meets a write watch, a guard page or any other fault would hang at that instruction for ever ([signals.md](signals.md) section 3), and a signal that is to stop a thread would not reach it. The app would stand still without a crash record. This was found by reading, on 2026-12-23, it was as old as single-process mode, and no run has shown it. The repair is of 2026-12-24:
  - **What ntdll exports.** An `abort` and an `__assert_rtn`, the function that a failed `assert` calls (`unix_process.c`). Both write into the host's log what gave up and where, and raise SIGABRT without a change of any other thread's signals. So only the call fails. Paneport's own fatal errors go past that line (`paneport_abort`), because the crash record takes the last error in the log as its message.
  - **Who takes them.** Every Unix library that links `ntdll.so`. The linker looks for a function in the libraries in the order in which it gets them, and `ntdll.so` comes before the C library for those of Wine and for `winemetal.so`, whose LLVM takes the same `abort`. The check of section 3.3 fails when that changes. `wineserver.so` does not link `ntdll.so`, and its threads run no program, so its `abort` ends the app either way.
  - **An `abort` of the C library's own ends the app.** The C library calls its own when it finds its heap corrupted, for one, and the C++ library calls it for an exception that nothing catches. The other threads have lost their signals by then. ntdll's `abort` leaves a mark in the thread's data, and Wine's handler declines a SIGABRT without it, so the dispatcher ends the app with a crash record (C-0005 section 2).
  - **What is left.** The review of the repair found three cases by reading, and no code is known that leads there. When the C library gives up by a trap and not by `abort`, that is a system call that crashes (above): only the call fails, and a lock of the C library's own, such as its heap's, stays held. An `abort` on a worker thread of Apple's Dispatch can reach another thread, so that the crash record names that one or is lost. And an `abort` in Wine's handler of its stop signal (`usr2_handler`) ends that thread alone, without a line in the host's log.

**Why an ended thread cannot simply stop.** The server ends a thread when it closes the thread's pipes (`kill_thread` in `server/thread.c`). The thread's next server call fails, and in upstream's code the thread ends right there, with every lock that it holds. Upstream that can hang the thread's own process at most, which is a Unix process and mostly ending anyway. Here a lock that all processes share would stop every program: `unmap_view_of_section`, for one, calls the server under `virtual_mutex`. And a lock of the process's own would keep its other threads from leaving, and with them its memory from going. So S8.1.4 changed how a thread ends.

**The rule: a thread leaves only where it holds no lock of a Unix library.** Three things carry it.

- **The count.** Each thread counts the locks that it holds and keeps which the first eight are (`lock_depth` and `locks` in `struct thread_data`). Every Unix library takes every lock through the helpers of `include/wine/unix_process.h`, a lock of one process too. Steps that must not stay half done count as a lock as well, such as the start of a thread or of a process. What `pthread_once` guarded stands behind `unix_once`: when its routine fails because the thread has ended, the next caller runs it again. `eng/mac/check-unix-locks.sh` finds a lock that the sources take without the helpers, also in the Unix parts of `crypt32`, `secur32` and `nsiproxy.sys`; the places that need another way, such as a condition's wait, stand in it with their reason. The harness's lock check finds a system call that starts or ends with a lock held ([tests/runtime](../../tests/runtime/README.md)).
- **The mark.** Thread control marks a thread that the server ends, in the thread's slot. The thread copies the mark into its data and into its TEB, at +0x384, when it learns of its end (`is_thread_killed`, `mark_thread_killed`). It learns of it from an interruption, from a failed server call, or when it asks. The dispatchers read the copy in the TEB.
- **The places where it leaves.** A marked thread runs on until it comes to one of them:

| Place | With no lock held | With a lock held |
|---|---|---|
| A server call that fails, or a wait for the server that the end wakes (`server_ended_thread` in `server.c`) | It leaves there, as upstream | The call returns `STATUS_THREAD_IS_TERMINATING` with an empty reply. The code gives its locks back on its path for errors, and the thread leaves when it gives the last one back (`leave_unix_lock_type`) |
| A wait that the server does not know: `NtDelayExecution`, `NtWaitForAlertByThreadId`, a process that waits for its own threads, a timer that stays in its process ([single-process-wine.md](single-process-wine.md) section 7.2), and the frame rate cap of `wineios.drv` (`begin_parked_wait` in `sync.c`) | It leaves before the wait or out of it | The wait does not begin, or it ends. The thread leaves when it gives its last lock back |
| The way back to its program, from a system call or a Unix call, and the way into a callback (`signal_arm64.c`) | It leaves in place of going back | Only code that a callback runs can be here with a lock. The callback returns `STATUS_THREAD_IS_TERMINATING` to the code that holds the lock, and the thread leaves when it gives the last one back (`leave_killed_thread` in `thread.c`) |
| The program's own code, FEX's included, when the interruption finds it there | It goes to its end from there | The same return of the callback |

So a marked thread never goes back to its program, and never ends in the middle of a call to the host or to the C library. When a marked thread is on its way back with a lock and there is no callback, the fork has lost count of a lock. The app then ends with a message that says so, since the lock would stop the others.

**Some waits look for an end themselves** and return, so that the thread leaves on its way back. A synchronous `NtReadFile` or `NtWriteFile` looks for the thread's end before each round of its wait (`file.c`). DXMT's waits for a shared event and for a command buffer look for the process's end every 250 ms (`_MTLSharedEvent_waitUntilSignaledValue` and `_MTLCommandBuffer_waitUntilCompleted` in `winemetal_unix.c`).

**Signal handlers.** A signal can come in the middle of anything, such as the allocator, so a running handler counts as a lock and no thread ends inside one. The host's dispatcher needs that as well: it counts the threads inside the guest fault handler, and a thread that left there would keep the next change of the handler waiting for good. A server call that fails inside a handler only sets the mark. The last step of each handler then decides where the thread goes on (`end_paneport_handler`): to its end, when it would go back to its program, when it stood in the last steps of a dispatcher after their test of the mark, or when it stood in one of the waits of the table with no lock held. Everywhere else it goes on where it was, up to the next place of the table. An exception whose frame has no room on the program's stack ends the thread in the same way (`check_exception_frame` in `virtual.c`), since writing the frame would crash the handler.

**A thread's own exit** follows the rule too (`exit_thread` and `abort_process` in `thread.c`): `ExitThread`, `ExitProcess`, and an exception that nobody handles. A program can reach them under a lock. An example is user32's loader of the system menu, which win32u calls under the user lock when it creates a window with that menu (`NtUserSetSystemMenu` and `copy_sys_popup`, `dlls/win32u/menu.c`). The input drain is no example, because no window procedure runs inside it: `wineios.drv` hands the host's input to the server without a sender, so the server never has it wait for an answer (`send_hardware_message`, `server/queue.c`). The window procedure that says what lies under the pointer runs after the drain, in the same call of `GetMessage` or `PeekMessage`. A thread that ends during the drain leaves the events that the server did not get for the next thread.

**A process that ends itself.** `ExitProcess` has the server end the other threads and then lets the DLLs do their last steps. In between, the calling thread waits until the others have left (`paneport_wait_for_threads`), because a DLL's last steps count on being alone. After 2 seconds, or when the caller holds a lock, the process ends without these steps. A program then loses what they would have done, such as writing out what the C runtime still buffers.

**A thread that starts** has its signals blocked until its first steps are done. It also holds the server's end of its reply pipe until its first request is answered, so it could not see that the server closed the pipe. It looks at the other end of its request pipe every 20 ms instead (`first_server_call` in `server.c`).

**The first thread of a process** has a syscall frame from `signal_init_process` on, but it runs on a stack of its own until `signal_start_thread` takes it to the kernel stack. Its data says when its start is over (`started` in `struct thread_data`, set in `init_syscall_frame`). Until then `end_paneport_handler` does not take it for a thread in its program's code. So a marked thread goes on to the dispatcher and leaves there, as every other new thread does. Before the fork's `a64642e5` it could go to its end in the middle of a call to the host, whose lock it then kept for good ([the log of M8.1](stages/L8-dock-alpha.md)).

**Who interrupts whom.** The server's thread interrupts a thread that it ends, unless the thread waits for the server and wakes by that. It tries for up to 20 rounds of 100 ms, until the thread's state can be read (single-process-wine.md section 7). The reaper interrupts it again on each tick, for one round (`paneport_interrupt_again` in `paneport.c`). In a process that has ended that is every thread that remains, and in any other every thread that the server has ended, by an `ExitProcess` or a `TerminateThread`. Once is not enough: the first interruption can stay pending, come where the thread runs a call, or meet a wait that it does not end. The server aborts the thread's system call safely, and some waits go on through that. The reaper uses `thread_abort`, which ended every such wait that was measured. No other thread interrupts, and one lock keeps the two apart. Both bring the thread to the same handler. Where the thread stands is for that handler to see, so nobody has to read the state of a thread that runs.

**A thread that is suspended goes on to the end of its call.** To suspend a thread, to read its registers and to have it run a system APC, the server interrupts it in the same way (SIGUSR1). Upstream's handler stops the thread wherever it stands. Here that can be inside the C library's allocator, which the server's thread uses too. Then nobody would be left to take the request that lets the thread go on, and every program would stand still for good. So a thread that runs one of Wine's calls stops where Windows stops a thread that is in its kernel:

- **The second mark.** The thread goes on with its call and has a mark for a stop, at +0x385 in its TEB, beside that of its end. The dispatchers test both with the same instructions. Before the thread goes back to its program, or into a callback, it hands its registers to the server, runs its system APCs and waits while it is suspended (`stop_at_return`). It has given back every lock of the call by then. It does the same before a call gives it other registers, for a user APC, an exception or `NtContinue`, and before a callback ends, because what others have set belongs to the registers with which the call began.
- **Its registers are there at once.** They are those with which its program made the call, so nobody waits for the call's end. On Apple's systems the server's thread reads them from the thread's frame while the kernel keeps the thread suspended (`paneport_interrupt_call` in `signal_arm64.c`). It allocates nothing there, takes no lock, and reads what lies in the program's memory through the kernel. On Linux the handler of the signal leaves them in the thread's slot. What another thread sets of the registers meanwhile holds when the call is done. While a call gives the thread other registers, or while the thread takes over what others have set, the frame holds a mixture. The thread says so (`frame_changes`), nobody reads the frame then, and the registers come at the end of the call. It says so too while it tells a debugger of an exception, because the debugger wants the registers of the exception and not those of the call. A program that runs in the emulator of x86-64 code gets them from the emulator, at the end of the call, as before. The emulator takes some steps to bring them. When a system APC comes between these steps, the thread runs it and still waits for the emulator (`suspend_in_emulator`): its own registers are those of the emulator then, and not the program's.
- **Between the two stacks it stops a moment later.** In the last steps of a dispatcher, after the test of the marks, part of the program's registers is loaded already. On Apple's systems the thread goes back to the test, since the frame still has them all. On x86-64 the last steps write over the frame, so the thread goes on, and the server interrupts it again after a millisecond.
- **In its program's code it stops at once.** In a wait of the table's second row it holds no lock but those below a callback, so a system APC can run there, and on Linux it stops there too.
- **A system APC,** such as the `VirtualAllocEx` of another process, goes to a thread that waits for the server, else to one that can take it at once. When all threads of the process are in a call, it waits for the first that is done, or until the last thread that runs a program has ended. A thread that runs none may never look for it. A synchronous `NtReadFile` or `NtWriteFile` counts as such a wait for it, unless the thread has a descriptor of its own to close.
- **A thread that runs no program,** such as the timer thread of the sound driver, is not suspended. It never runs code of the process that is to stand still.

**The time limits** are choices, and no phone has tested them:

| Limit | What waits | What happens after it |
|---|---|---|
| 250 ms | The reaper, between two looks at an end that is pending | It interrupts again and has the libraries try again |
| 2 s | A process that ends itself, for its other threads | It ends without the last steps of its DLLs |
| 2 s | A creation, for the processes that are ending (section 9.3) | It goes on |
| 5 s | Nobody | A line in the log names the threads that remain, and a creation no longer waits for this process |
| 2 s | The reaper at the session's end | What remains is left behind (section 7.4) |

In the Linux tests the last thread had left 94 ms after the kill at the latest (section 1).

**What it costs.** At the return of a system call and at that of a Unix call 5 instructions, 2 of them loads, and on the way into a callback 2 instructions, 1 of them a load. `eng/mac/check-process-accessor.sh` reads them out of the assembly that the compiler of each build makes, for macOS and iOS, and fails when they are more. An addition, a subtraction and an entry in a short list around each lock, and two stores and a test around each wait of the second row, are not measured.

**What was read for it.** S8.1.4 read the code of ntdll, win32u and the drivers that runs under a lock, for loops and assertions on the result of a server call, and changed what it found: such code asks `__wine_unix_thread_killed` now.

**What remains:**

- **A thread that never comes to one of these places** stays, in a host call that does not return or in a wait that nobody marked. Its process has ended for Windows. Its record, its views and the numbers of its descriptors stay, one line is logged, and the others run on. On each tick the reaper cuts the system call in which such a thread waits, but a library that takes its wait up again goes on. A lookup of a host name is such a call (section 7.5). DXMT's event listener was such a wait until its library's hook ended it.
- **A suspended thread's long call.** A thread in a call that lasts goes on with it while it is suspended, as on Windows. A system APC waits as long when no thread of the process comes back earlier.
- **The marks in the TEB** lie in memory that the program can write. A thread that clears the mark of its end runs until the next interruption. One that writes that of a stop loses the stop, or stops once for nothing.
- **What a failed or crashed call leaves.** A thread that ends at such a call leaks what its frames held: memory, a descriptor, a reference. And data that a lock guards can stay half changed. Upstream has the same for one process. Here some of that data is every program's.
- **The first end comes before the second.** A parent can see that its child has ended while a thread of the child still finishes a write or a host call that it had begun.
- **FEX's own locks.** A thread can end in FEX's code while it holds one of them. FEX is a copy for each process, so no other process is touched. But the last steps of the DLLs can wait for such a lock, and no limit bounds them. FEX's `fa02839` therefore takes its three outer locks, `ThreadCreationMutex`, `CodeInvalidationMutex` and that of the overcommit tracker, right before `NtTerminateProcess` ends the other threads, and gives them back after. So no thread ends with one of them, or while it changes what they guard. It waits up to half a second for each, because the caller holds the loader lock, and goes on without one that does not come. The cases `exit_busy` and `x86_exit_busy` hang without this. While the last thread waits for the locks, another thread may suspend it. That is only held back, and the thread that would have resumed it then ends. Since `5fa84df` the last thread therefore ends its own suspension once the others are gone, and the cases `exit_suspended` and `x86_exit_suspended` hang without that. Windows 11 hangs in the same place, with the last thread still suspended, so no program can rely on it. A thread that ends itself takes two more locks while it frees its state, those of the pool of the translator's buffers and of the overcommit tracker. Since `282197f` it keeps `ThreadCreationMutex` until that is done, so the last thread waits for it. The cases `exit_ending` and `x86_exit_ending` end processes in that moment. Three locks stay open: those of FEX's memory allocator, one that did not come in time, and the spin lock in the last bytes of a block. A thread takes that one to patch an atomic access that turned out to be misaligned, with or without the cache. If it ends in the few instructions before it gives the lock back, and the last thread then meets such an access in the same block, that one waits for good. This was found by reading, and nothing has shown it. FEX's cache of translated blocks ([runtime-ios.md](runtime-ios.md) section 4.7), which no session of the released app turns on, has locks of its own: that of its index, that of the blocks it keeps in memory and that of its queue. Its own thread takes them for a moment each when it writes a block, and it can end with one. Since `d9ffe5f` the last thread therefore leaves the cache alone once the others are gone, and compiles what it still needs. The cache's reads need nothing more, because a thread reads under `CodeInvalidationMutex`, so the last thread waits for it. The gap was found by reading the source. On the ARM64 Linux build under qemu, `proc_exit_busy.exe work` with an empty cache then hung in 7 of 140 runs without this change and in none of 140 with it. The cases `exit_busy_block_cache` and `x86_exit_busy_block_cache` run the same children with the cache on, which is empty when the program starts. Each child runs code that no other ran, and ends only after its own blocks have reached the cache's index. With them the FEX without this change hung in 2 of 80 runs there and the one with it in none, so a single run would nearly always miss a return of the fault. One run on a Mac may have shown the fault: in run [51510451136](https://github.com/recelilious/Paneport/actions/runs/51510451136) of 2026-12-24 the first child of `self_exit_stragglers` had not ended 30 s after its start, and the log named no thread that had not left. The complete runs before it, 14 since the case exists, all passed it. The cause is not proven. The case now says how far such a child came.
- **Two ends by signal 4 on macOS** (section 1). The host's handler wrote no crash record, and both came some milliseconds after the last thread of a process had been joined. A thread ends on the kernel stack in its thread data, where its signal stack lies too, and the reaper freed both right after `pthread_join`. The first thread of a process was created with a stack of its own, and for such a thread the join can return while it still runs its last steps on the other one. Then it faults, and the system, which finds no stack for the handler, ends the app with that signal.
  - **Shown by a program of its own on a Mac** (CI run 51395711597 of 2026-12-23). It joined a thread and unmapped at once the memory in which the thread ended. With a stack from `pthread_create`, the end on another one and a join that waited already when the thread ended, none of 5 processes lived. In the seven other combinations all did, and so did all 40 processes that waited for the thread's end first.
  - **The repair.** A thread's data keeps the right to the thread, and `paneport_join_thread` waits until the system has turned it into a dead name. In that run it took 4.5 ms at most, over some 193,000 threads on 3 processors, more than half of them beside 3 busy threads. If it takes longer than 100 ms in the reaper, or 2 s in a thread that joins the one before it, the memory stays, and the reaper comes back to a process's last threads on its next tick. A line in the log says for how many threads of a process there was a wait.
  - **It has held since.** The three complete runs with the repair that section 1 names, 51425153265, 51445595027 and 51450580823, passed `compile` and `kill_matrix`, and no case ended by a signal.
- **Thread control's own open cases** stay (single-process-wine.md section 7).
- **Not proven on the phone.** The marks, the places and the reaper's interruptions have passed their cases on Linux x86-64, where a plain signal takes the place of thread control's interruption, and on macOS (section 1). No iPhone has run them.

The helper policy lowers the risk: a helper program that a title can do without does not run, so a fault in it cannot end the app.

### 10.2 The helper policy

One function decides which programs a session refuses and which ones are helpers: `paneport_check_program` in `dlls/ntdll/unix/unix_process.c`. It gets the program's resolved name, the path of its file and, for a child, its command line. The first rule that names the program decides.

| Rule | Which programs | Outcome |
|---|---|---|
| Steam's client | `steam.exe` and `steamwebhelper.exe`, in whatever folder the file lies. A link counts under its own name and under the name of its file. The rule holds in every session, for the program that the host launches and for each that another one starts (C-0007 section 6, since version 1.4; Q5 (a), answered on 2026-12-21) | Refused |
| The title's list | Those that the entry's `helperPolicy.blockedExecutables` names (C-0008 section 2), by their paths below the folder of the title's files | Refused |
| Crash reporters | The reporters of Unity, the Unreal Engine, Crashpad, Sentry, BugSplat, CrashRpt and Doctor Dump, by the exact names of their files, in whatever folder. Section 14.2 lists the names, each with a page of its maker. The list is never taken from another product's (C-0001 section 6, C-0008 section 5) | Refused |
| Wine's own programs | In the Windows folder only: `conhost.exe`, `plugplay.exe`, `rpcss.exe`, `services.exe`, `wineboot.exe`, `winedbg.exe`, `winedevice.exe` and `winemenubuilder.exe`, and for a child also `explorer.exe` with `/desktop` and `start.exe` with `/exec`. The template, the session's start and the drivers do their work, or no stage needs it yet ([single-process-wine.md](single-process-wine.md) section 10). Nobody could close the window of `winedbg.exe` on a phone. M6.1's Option A, a HID bus in `winedevice.exe`, would take that program off the list later ([input.md](input.md) section 5) | Refused |
| Helpers | Those that the entry's `helperPolicy.helperExecutables` names, in the form of the title's list, and the installers of runtimes on Paneport's own list (section 14.2) | Started as a helper |
| Everything else | | Started as a program of the title |

**Where it is asked.** In two places, because a session has two ways to start a program:

- **A child:** `NtCreateUserProcess` asks after the image is resolved and before the server's `new_process`, so a refused program never becomes a process. The caller gets `STATUS_ACCESS_DENIED`, and its `CreateProcess` fails with `ERROR_ACCESS_DENIED`.
- **The program that the host launches:** its own first thread asks before it maps the program (`load_main_exe` in `loader.c`). A process exists by then. It ends with the exit code 0xC0000022 and without a start, and `pp_process_launch` returns `PP_E_SYSTEM`. The command line is not looked at here, so `explorer.exe` and `start.exe` always start. Steam's client is refused earlier: `__wine_paneport_process_launch` looks at the name in the launch and at the name of the file, makes no process and fails, and the app gets `PP_E_UNSUPPORTED` from `pp_process_launch`.

**How a program is compared.** The case of letters never counts. For the title's two lists the real path of the file counts, so a program is the same one through another drive, a link or a short name. The session's configuration names the folder of the title's files as a Windows path (`install_folder`, section 7.4), because it is not always the same: on the Direct path the session maps it as `D:` (single-process-wine.md section 9), and on the Dock path it lies under `L:` and `D:` is the Dock host's own folder ([dock-host.md](dock-host.md) section 4.2). When that folder is not found, which the log says, the two lists go by the name of the file alone. They do so too for a program whose real path is not known. A program of that name in another folder is then refused as well, or is a helper. Paneport's own lists go by the name of the file alone. A name in them can hold a version, which stands for any digits, with dots between them.

**Updaters** have no rule of their own (Q2 (b), answered on 2026-12-21). The brief asked for updaters to be refused as a class. An updater is refused only when the title's list names it, because a launcher may need its updater to start, and an updater may perform a license check, which C-0008 section 5 forbids blocking.

**Helpers.** C-0005 section 2 says what a helper is, by the answers to Q1 and Q4.

- **The installers** are those that games carry for Visual C++, DirectX, the .NET Framework and .NET, the Unreal Engine, PhysX and Windows Media Format. An installer in the form of an `.msi` file runs in `msiexec.exe`, which counts as a program of the title.
- **`helperExecutables`** is an optional field of the entry, so it changes the schema only (C-0008 section 5, [compat-db.md](compat-db.md)). It is for a program that runs beside the game and stays after it, such as an updater or a program in the tray. The game and its launcher do not belong there, because the session would end under them.
- **What a helper gets:** a small share of the JIT pool (section 9.2). It does not keep the session (section 7.4).
- **What is no helper:** a program that a rule refuses, also when `helperExecutables` names it; the program that the host launches, so an installer can be the one task of a session; and the Dock host, whose share is medium, but which does not keep the session either.

**A refusal** leaves one line in the host's log, with the name of the file and the reason, and never the path (C-0012 section 4). The reasons are "a program of Steam's client", "blocked by the title's entry", "a crash reporter" and "of no use in single-process mode". When a process has ended, the log also says how many programs each rule has refused since the session's start, if any was: `refused programs: steam %d entry %d crash_reporter %d wine %d` (`paneport_log_refusals`). The host gets no event for a refused child, because no process was made.

**The two rules on Chromium are not built.** Earlier versions of this section had two more rules. One refused a program with Chromium's `--type=` switch, which marks a child process such as a renderer. The other added `--single-process` to the command line of a program beside `libcef.dll`, the library of the Chromium Embedded Framework, so that its children run as its threads. Both were to be off until M8.4 has measured a real launcher. A way to turn them on needs a contract change of its own ([#242](https://github.com/recelilious/Paneport/pull/242)), and nothing shows yet that a title needs it. So such programs and their children start like any others, with their command lines unchanged. If M8.4 finds a launcher that works only with the two rules, that change comes first (section 14.1). They belong together: without `--single-process` the page runs in a child process, so refusing the children alone would leave the launcher without its page.

**Limits.** The policy refuses no program that performs a license or DRM check, with one named exception: Steam's own client, `steam.exe` with `steamwebhelper.exe`, which takes part in the check of games that use Valve's library. Refusing it is no way around that check. The check is not skipped, answered or changed: the game's own code still runs it, against the genuine client library that the Dock host has loaded for the player's account (C-0007), and where there is no Dock host it finds no Steam and fails, as on a PC without Steam. The policy changes no program file, no environment variable and no argument (C-0008 section 5, C-0007 section 5).

**What is not supported because of it.** A title that starts its game through a `steam://` address, or through `steam.exe` with `-applaunch`, needs the client that the policy refuses, and is not supported.

**Not known yet.** How real programs go on after a refusal. Whether a launcher on the Chromium Embedded Framework works here as it is, or with `--single-process`, and whether one on Electron or Qt WebEngine honours that switch: Qt's manual lists it for debugging, and Electron's list of supported switches does not have it (section 14). Nothing of ours has tried any of them. M8.4 runs a real launcher (section 14.1). The cases `launcher_*` of section 11 run a launcher of our own, which has no web engine. Section 10.3 lists what such a launcher asks for, and what it meets here.

### 10.3 What a launcher on a web engine asks for

Many launchers draw their pages with Chromium: through the Chromium Embedded Framework (CEF), Electron or Qt WebEngine. This is the list for the first real launcher that M8.4 runs. An agent of the stage read the public pages of section 14.3 and the forks at Wine `5ca0f29d` and DXMT `0288a402` on 2026-12-23. **No such launcher has run here,** so the first column of the table is what the makers' pages say, the second is what our source does, and what follows from the two is a conclusion and not a measurement. The most dangerous comes first.

| What it asks for | What it meets here | What probably follows |
|---|---|---|
| **Addresses for its allocator.** PartitionAlloc, which serves all of `malloc` in 64-bit Windows builds of Chromium since version 89, reserves 16 or 32 GiB in every process and ends the process when it gets none (added on 2027-01-01, [web_engine_games_2027-01.md](../research/web_engine_games_2027-01.md) section 2) | About 64 GiB are free in the whole app, and the session's window takes 24 of them (section 3 of that note) | By calculation even the first process of Chromium 113 and later is refused. 32-bit builds and versions before 89 reserve nothing like it |
| **Addresses for JavaScript.** With its sandbox, V8 reserves 1 TiB when a process starts it, halves the request while it is refused, and ends the process when not even 8 GiB are free. Without the sandbox it reserves 4 GiB at a multiple of 4 GiB and ends the process when it gets none. Electron has had the sandbox on since version 21; for CEF and Qt WebEngine we found no statement | All processes share the addresses of one app: 512 GiB on the phone of L4's run, and possibly only 63 GiB ([runtime-ios.md](runtime-ios.md) section 6.3). A program reads 128 TiB as the end of its addresses (`user_space_limit` in `virtual.c`), so V8 does not start with less. What the session's window has no room for comes from the rest of the app's addresses (`map_view`) | The first process with V8 may take half of what is free, or more, the next one again a large part of the rest, until one finds no 8 GiB and ends. The game that starts last needs addresses too |
| **Several processes:** the browser, at least one renderer, and usually one for the GPU and one for the network, each a program with `--type=` on its command line, in CEF and Qt WebEngine often a file of its own | They start like any child (section 7). Each needs native images in the pool's image part and a share of its code part (sections 9.3 and 9.4) | The third or fourth may find no room, and the game beside them may not either. K = 2 or 3 and a larger pool are the levers |
| **Memory for the engine's library,** which is large (we measured none) | Every process after the first gets a copy of its own, moved to another address (section 5.2), and FEX's translation of it | The app's memory limit |
| **DirectComposition** for the window's picture | `DCompositionCreateDevice` and its two successors return `E_NOTIMPL`, and so does DXMT's `CreateSwapChainForComposition` | Chromium is made to go on with an ordinary swap chain. Whether it does here is not known |
| **Textures shared between processes** (the GPU process, and CEF's drawing without a window when it is accelerated) | DXMT's shared textures are stubs on iOS ([graphics-dxmt.md](graphics-dxmt.md) section 4) | A black page, or a GPU process that ends. After several such ends Chromium falls back to software, and at the end of its list it ends itself |
| **A picture for a window of another process:** the GPU process presents into the browser's window | The driver would show a swap chain whose window belongs to another process, but DXMT does not get that far: its `CreateSwapChain` compares the window's process with its own and returns `E_FAIL`, with `cross-process swapchain not supported yet` in the log (`d3d11_swapchain.cpp`). A window that the GPU process makes for itself inside the browser's window passes this check. No case covers either | For a window of the browser's own, the creation fails. For a child window of the GPU process, not known |
| **The sandbox:** restricted tokens, integrity levels, job objects, a desktop of its own, mitigation policies, and hooks in the child before it runs | Tokens and policies say yes and restrict nothing. Jobs work, but for their limits on the user interface, which say yes. A suspended child whose memory is written works (`child_suspended`, `remote_alloc`). Desktops are upstream's and have no case | Children run without a sandbox. All three frameworks document `--no-sandbox`, the first thing to try when a child ends at once |
| **App containers** for some of the service processes | `CreateAppContainerProfile` returns `E_NOTIMPL`, and a creation that asks for one fails with `ERROR_NOT_SUPPORTED` | That child does not start |
| **Windows services and COM objects in other processes** | There is no service manager and no `rpcss.exe` (section 10.2) | The calls fail. Chromium's own work between processes does not need them |
| **A crash handler:** `crashpad_handler.exe`, or the launcher's own program with a `--type=` for it | The first is refused by its name. The second starts, because its name is the launcher's | No fault is known |
| **Pipes, sections, handles passed on, completion ports, waits on addresses** | Work, with cases for most (section 8) | None |
| **The version of Windows:** 10 for the three | The template reports Windows 10, build 19045 ([single-process-wine.md](single-process-wine.md)) | None |

**The addresses are the first thing to measure,** because no switch of the launcher makes them fewer: `--jitless` takes the generated code away, not the reservation. Until 2027-01-01 this section named a repair in the fork: a program could read an end of its addresses that fits the app's. **That is no repair.** PartitionAlloc does not ask for that end, and V8 with its sandbox ends the process unless 1 TiB lies below it ([web_engine_games_2027-01.md](../research/web_engine_games_2027-01.md) section 2). What helps is the 32-bit build of the same engine, which reserves none of this. Section 6 of that note lists the steps that would prove it. The program `engine_addresses.exe` ([tests/win32](../../tests/win32/README.md)) makes these requests in one process and then in its child, which runs while the first holds a pair of pools if it got one, and its row of the test programs on the phone will show which of them are given there. On a Mac, in a map that ends where the phone's does and has about 40 GiB free before a session in place of the phone's 64, a process got one pool of 8 GiB and not two, and none of 16 or 32 GiB (run [53103810801](https://github.com/recelilious/Paneport/actions/runs/53103810801), 2027-01-01).

**What to read in the log of a first run,** in this order:

1. the line `address space:` of the session's start, and the line `process memory:` of each process that ended;
2. the lines on the pool's shares, and an end with `0xC0000017` (no memory);
3. which `--type=` ended first, and with what code;
4. `DCompositionCreateDevice`, and DXMT's `Not implemented`;
5. `TokenIntegrityLevel stub`, `restricting sids` and `Unhandled attribute`, which are expected and harmless by themselves;
6. the refusals of the policy (section 10.2).

Chromium's own log helps with the rest: `--enable-logging --v=1` on the command line.

## 11. The small stages

Sizes are the plan's: XS part of a session, S one session, M one or two, L two to four, XL four or more. The Level column of the brief's status table names a stage's tier in the plan, Small for every S stage, not its size. The fork's stages change `virtual.c`; they waited for D2's run on the phone, which has happened (section 1), and recelilious approved them on 2026-12-22. S8.1.7 and the check of section 3.3 change no fork.

| Order | Stage | Size | What it does | Interfaces | Harness cases |
|---|---|---|---|---|---|
| 1 | S8.1.7 Multi-process test programs | M | Our own programs in `tests/win32`, built with llvm-mingw: a parent with children, pipes, named events, shared memory, many children at once, a child that sets environment, folder and files, two programs with one fixed base, and the programs of the end-of-process cases below. Their cases ran first in the harness's multi mode, where Wine runs as upstream, so their expected outputs existed before the fork changed. With them, the check of section 3.3 and its list | None | The cases below, in multi mode |
| 2 | S8.1.2 PEB and TEB re-indexing | L | The record, its accessor and the table (section 4); the owners of views and the range at `0x140000000` (section 5); the reaper (section 5.4); the split of the session's work in ntdll and win32u (section 4.6); the state of the Unix libraries in slots of the record, with their reap hooks (section 4.5); every lock of `ntdll.so`, `win32u.so` and the drivers counted, and `unix_once` (section 10.1). A line in the log gives a process's memory at its end, and how often a thread had to wait for `virtual_mutex`. Three checks came with it: `eng/mac/check-process-accessor.sh` bounds what the accessor costs (section 4.2), and since S8.1.4 the test of an ended thread too (section 10.1), `eng/mac/check-unix-locks.sh` finds a lock that is taken without the helpers, and the harness's lock check finds a system call that starts or ends with a lock held | None of the host's | `process_identity`, `process_first_ends`, `process_second_ends` and `process_launches` run two programs in one session, or one beside 70 others that follow each other. The harness starts the second one through the fork's own entry point, so they needed nothing of S8.1.4. The older cases of single mode are unchanged |
| 3 | S8.1.4 CreateProcess path | L | A program starts another one (sections 7.1 to 7.3); what the host hears of it, the roles, the end of a session and what is left behind (section 7.4); the reap hooks with their two steps, `winemetal.so`'s among them, which is a change of the DXMT fork (section 7.5); the shares of the JIT pool (section 9.2); how an ended thread leaves (section 10.1); the programs that leave the usual base to others (section 5.2); and the first two rules of the helper policy (section 10.2) | The host's interface 1.23 (configuration, events, `pp_session_begin_stop`), version 11 of the bridge (`register_process`, `process_left`), and a new version of the fork's entry header | `child_start`, `child_suspended`, `cross_process`, `posix_child`, `children_stress`, `fixed_pair_single`, `list_beside`, `create_process_blocked`, `thread_waits` and `x86_thread_waits`, the two pool cases and the end-of-process cases below, all but the pool cases in single mode and most in pool mode too |
| 4 | S8.1.3 POSIX state emulation | M | Section 6: a listing without `fchdir`, the limit of descriptors and its line in the log, the session's signal handlers once, no lookup by Unix pid, the memory counters. It came in the same change as S8.1.2 | None | `process_identity`; `posix_child` (environment, folder and files of a child do not reach its parent) and `list_beside` (two processes list folders at the same time), which could run in single mode only from S8.1.4 on |
| 5 | S8.1.5 Cross-process handles and waits | M | Tests for section 8, and for what the drivers do at an end (section 7.5). The per-process halves came with S8.1.2 and S8.1.4. The Wine fork needed one change (section 8) | None | `remote_alloc`, `child_window` and `launcher_restored` (section 8). `cross_process` came with S8.1.7 and S8.1.4 |
| 6 | S8.1.6 Helper policy | S | Section 10.2 in the fork, its counters, the built-in list of helpers and the entry's optional field that names a title's own (Q1 (b)). C-0007 section 6 has the refusal of `steam.exe` and `steamwebhelper.exe` in every session since version 1.4 (Q5 (a), section 12) | `helperPolicy.helperExecutables` in the schema of the entries; the configuration's members of S8.1.4 | The ten `policy_*` cases below, in single and pool mode. The title's list, with an updater or any other program that the entry names (Q2 (b)), is `policy_launch_blocked` for the launched program and `create_process_blocked`, of S8.1.4, for a child. That program starts a copy of itself under the listed name, so the list names the child alone, and the start fails with error 5 |

**How a case with children is checked.** A case names the modes of the harness that it runs in. In multi mode Wine runs as upstream and every program is a Unix process. In single and pool mode all of them run in one, and pool mode also has a JIT pool. In these two modes the case runs from the app's shape of the runtime, because the images of all its processes share the image part of the pool ([runtime-macos-harness.md](runtime-macos-harness.md) section 5.5). Where a mode needs fewer rounds or prints something else, a second case serves it, whose name ends in `_short` or `_single`. In single and pool mode the harness also judges the host's events: as many processes start and end as the case says, each at most once; each has the role that the case expects (section 7.4); a child's events name the process that started it; and the session's end comes last, with no process left behind (`tests/runtime/harness/event_log.c`, [tests/runtime](../../tests/runtime/README.md)). In pool mode it judges the processes' shares of the pool too (below). The lock check and the trap of section 6 are on in every such run.

**The cases of the helper policy** run one program, `proc_policy.exe`, which copies itself under the names, so no real program of such a name takes part. A refused start must fail with `ERROR_ACCESS_DENIED`, and the program goes on:

| Case | What it does |
|---|---|
| `policy_steam` | Copies with the names of Steam's client are refused, in other letter cases and in a folder below too. `mysteam.exe` runs |
| `policy_reporter` | Copies with the names of five crash reporters are refused, one of them with a version in its name. Two names that are only like one of them run |
| `policy_wine` | Seven of Wine's own programs are refused in the Windows folder. `cmd.exe` runs there, and a copy named `winedbg.exe` runs in another folder |
| `policy_console` | A child with `CREATE_NO_WINDOW`, one with `CREATE_NEW_CONSOLE` and one without a console run to their ends and return their exit codes, although `conhost.exe` is refused |
| `policy_chromium` | Children with Chromium's `--type=` switch, beside a file `libcef.dll`, start with their command lines unchanged |
| `policy_helper` | Two copies with the names of installers start as helpers and are left running. The session ends with the program all the same. In pool mode each must have had the small share of the pool (see below) |
| `policy_helper_named` | The same with a program that only the session's `helper_programs` names, beside one that no list names, which counts as a program of the title |
| `policy_launch_steam` | The harness launches the program itself under the name `steam.exe`. `pp_process_launch` returns `PP_E_UNSUPPORTED`, the host reports one end with exit code 1 and no start, and the session can still be stopped |
| `policy_launch_blocked` | The harness launches the program itself, and the session's `blocked_programs` names it. `pp_process_launch` returns `PP_E_SYSTEM`, the host reports one end with exit code 0xC0000022 and no start, and the log names the title's entry as the reason |
| `policy_launch_reporter` | The same with a copy named `CrashReportClient.exe`, which the built-in list names. The log says that it is a crash reporter |

No case launches one of Wine's own programs, which the fourth rule refuses.

**The end-of-process cases:**

| Case | Modes | What it does | Passes when |
|---|---|---|---|
| `kill_parked` | All | A child has eleven threads, each in a wait of another kind: a critical section, an SRW lock, a condition variable, `WaitOnAddress`, `Sleep` without an end and a long one, `WaitForSingleObject`, an alertable `SleepEx`, `GetMessage`, a window whose thread takes no messages, and a `SendMessage` to that window. The parent terminates it. A second such child calls `ExitProcess` | The parent's wait returns, with the right exit code |
| `kill_suspended` | All | The parent terminates a child in which one thread is suspended in its own code, one in a loop of system calls, and one was created suspended. Then it terminates a child that it created suspended, in place of resuming it. Only x86-64 programs: the build of our test programs has no ARM64 target | As `kill_parked` |
| `kill_at_start`, `kill_at_start_short` | Multi with 100 children; single and pool with 52 | The parent terminates children 0 to 50 ms after it started them, in steps of 2 ms, then three that create threads in a loop. The last child creates a window and ends by itself | Every child ends with the code that the parent gave, and the last one with its own |
| `kill_in_exception`, `kill_in_exception_short` | Multi with 100 children; single and pool with 20 | Six threads of a child raise and handle exceptions, loop on `NtContinue`, set their own context, take the slow way back from a system call and fault on guard pages. The parent terminates the child at a moment that differs each time | Each thread counts its rounds in shared memory. After the child's handle is signalled no counter moves for 300 ms |
| `kill_in_input_drain`, `kill_in_input_drain_posted` | Single; all | The parent terminates a child in the window procedure that runs right after the input drain, where it is blocked on a critical section that another of its threads holds. Then it terminates five children while they take mouse moves out of their queue without a pause. In the first case the harness sends the input through the host, and in the second the parent posts the messages itself | After each end the parent still gets its own keys |
| `kill_d3d_device` | Single | The parent presents all the time with a Direct3D 11 device of its own. It terminates a child that draws without a window, children in the middle of a device's creation or release, five of each, and three times one that presents. Five more children end themselves with a live device | After each end the parent presents on, and at the end the screen shows its picture. Three of the five that end themselves reach the last steps of their DLLs in less than the 2 s of section 10.1 |
| `kill_audio` | Single | The parent plays a tone beside three children that play too, and terminates them one after another | The tone has its length and no gap, and the children that are left play on |
| `exit_under_lock` | All | Ten children, of which five end themselves and the parent terminates five, while five threads of each create and destroy windows, ask for the display devices, map and unmap a section, open and close files, and allocate | The parent makes the same calls all the time, and none takes longer than 10 s |
| `fault_then_start` | All | A child whose stack overflows past its last page, then one that runs normally | The first ends with 0xC00000FD, and the second runs |
| `fd_reuse`, `fd_reuse_short` | Multi with 80 children; single and pool with 20 | A child has 128 open files, and its four threads loop on `ReadFile`, `WriteFile`, `CloseHandle` and `DuplicateHandle` with `DUPLICATE_CLOSE_SOURCE`. The parent ends it at a moment that differs each time, and opens, writes and checks 16 files of its own throughout | No file of the parent's was touched |
| `relaunch_slots` | All | Ten children, one after another, that end themselves, then ten that the parent terminates while a thread of theirs waits in `ReadFile` on a pipe | Each starts and ends with its code |
| `launcher_exit_event`, `launcher_exit_event_single` | Multi; single and pool | The launched program starts a child that keeps its standard handles, and ends first. The child writes a line 2 s later | In single and pool mode the program's exit event comes before the child's line, which still arrives, under the program's handle (Q8 (c)). Multi mode has no such event, so its case checks the program's own lines only |
| `launcher_game_first`, `x86_launcher_game_first` | Single and pool | `proc_launcher.exe` shows a window drawn with GDI, starts a helper that stays and `proc_launcher_game.exe`, and answers it. The game gets a ticket over a named pipe, hands a wrong one and then the right one in at a loopback port, draws with Direct3D 11 in front of the launcher, and ends. The launcher tries a crash reporter and a blocked program, the game a crash reporter (S8.4.5) | The three starts are refused and both go on. The launcher answers while the game draws, and its window has lost the activation. The layer shows the game's last frame. The launcher's window gets the focus back. The helper does not keep the session |
| `launcher_game_back` | Single and pool | The same, and the last frame is the launcher's | The layer shows the launcher's window after a process with a Direct3D 11 device has ended |
| `launcher_first_ends`, `x86_launcher_first_ends` | Single and pool | The same, and the launcher ends while the game draws | The game sees the launcher's exit code, draws on, and its picture shows. Its lines arrive after the launcher's exit event, and the session ends with it |

In the two cases that begin with `x86_launcher`, the launcher is a 32-bit program and the game a 64-bit one.

**Eight more cases need a call that exists only for tests.** It is class 1003 of `NtSetInformationProcess` (`paneport_harness_call` in `unix_process.c`), and no build for iOS has it. It takes a counted lock of its own, calls back into the program, and works for as long as it is told without coming to a place where a thread leaves (section 10.1). It also returns what no other call of Windows tells: how many ended processes are not gone yet, how often a callback under the lock was turned back, how often the log named threads that had not left in time, and how much memory the app uses without what its allocator keeps free. The first of these numbers serves `process_launches` too (below). The programs are `proc_stragglers.exe`, for the four cases in which a thread does not leave in time, and `proc_states.exe`:

| Case | What it does | Passes when |
|---|---|---|
| `kill_in_callback` | The parent terminates children with a thread in a window procedure, in a hook, or in a callback that is made under the lock, where it computes, waits or makes system calls | The callback under the lock returns with the error, and the lock is free afterwards |
| `exit_in_callback` | Children end themselves from a callback under the lock, by `ExitProcess` and by `TerminateProcess`. In a third one a thread ends itself there by `ExitThread` | The lock is free, and only the third child runs the last steps of its DLLs |
| `kill_long_call` | The parent terminates a child with a thread in a call that goes on for a second after the end, and one whose call goes on until the log names its thread, 5 s after the end. A third child counts on meanwhile | The parent's wait returns at once, the thread runs no code of the program after its call, and the log names it once |
| `output_exit` | The launched program ends while a thread of its own is in a call that lasts longer than the case may | The host reports the end all the same, and at the session's end it hears of one process that was left behind |
| `self_exit_stragglers` | Children end themselves by `ExitProcess`: one with a thread in each kind of place, one beside a call of half a second, and one beside a call that does not end | The last steps of the DLLs run after the short call has ended. The last child ends after 2 s without them |
| `exit_busy`, `x86_exit_busy` | Ten children, one after another, end themselves by `ExitProcess` while their threads start threads, run new code and change memory | Each child ends with its exit code, and its callback at the end has run new code and changed memory |
| `exit_ending`, `x86_exit_ending` | The same, with twelve threads that only start threads, so that some are always in their last steps | The same |
| `exit_suspended`, `x86_exit_suspended` | The children of `exit_busy`, while one more thread suspends the main thread, reads its registers and resumes it, again and again | The same as there, although the thread that suspended the main thread has ended |
| `exit_busy_block_cache`, `x86_exit_busy_block_cache` (L6) | The children of `exit_busy` with FEX's cache of translated blocks, whose own thread writes each new block meanwhile | The same as there, and the cache has filled its index |
| `terminate_thread_lock` | A program ends threads of its own by `TerminateThread`, one in each kind of place that leaves no lock of its own DLLs behind | The program goes on with its heap, windows and files, and the reaper has joined every thread |
| `session_end_stragglers` | The session is stopped while a thread is in a call that does not end | The stop returns in its time, and the host hears of one process that was left behind |
| `kill_matrix` | Many children, four at a time, have threads that go to all these places over and over. The parent terminates them at moments that differ each time | Every child ends in its time, and the log names no thread that stayed. At the end no process is left, the lock is free, and the open descriptors and the memory are near what they were after the first children |

**The same call can give up** (section 10.1): by an `abort`, by a failed assertion, or by the `abort` of the C library itself. The case `abort_in_call` (`unix_abort.exe`), in single and pool mode, makes calls that end in the first two, each with the lock held and without it. Each call must return the code of Wine's failed assertions, and the lock must be free after it. The thread that made the call must then meet a guard page and a page whose writes are watched, and go on, and so must a thread that was there before, which must also let itself be stopped. Then a child makes the same calls, and all of that must still hold in its parent. The planted case `abort_of_c_library` makes the third. The app must end there, which no case that passes can show, so CI looks for signal 6 and the crash record in the harness's report.

A fault that nobody handles is no end in `exit_in_callback`: Wine returns the exception's code as the callback's result, as upstream.

**No case asks for a wake after `TerminateThread` of a thread that waited for a critical section, an SRW lock, a condition variable or `WaitOnAddress`.** Windows keeps the list of such waiters on their stacks and frees the stack of a terminated thread, so the next wake crashes there too: the stage saw it on Windows 11. `ended_waiters` (`proc_waiters.exe`), in single and pool mode, ends threads that wait for an event, a semaphore, a mutex or two objects at once, and the threads that are left must get every signal.

**`thread_waits`,** and `x86_thread_waits` with the i686 build, are about a stop and not an end. In every mode they do what a garbage collector does to the threads of its program ([tests/win32](../../tests/win32/README.md)). A thread waits in each of ten ways: for an event, for two events at once, alertably, for a critical section, an SRW lock and a condition variable, on an address, for a message, for a pipe, and in a sleep of 9 s. The main thread stops it there with `SuspendThread`, reads its registers with `GetThreadContext` and lets it go on, 20 times. Then it stops it once more and ends the wait while the thread stands still. The registers must come within 5 s, the thread must stand still while it is stopped, and the wait must end with its own result. Which waits thread control ends is in single-process-wine.md section 7.

**`thread_calls`,** and `x86_thread_calls` with the i686 build, stop threads in the middle of their calls, where they hold locks of the Unix side ([tests/win32](../../tests/win32/README.md)). A collector stops four threads for ten seconds while each of their calls allocates memory. A thread is stopped again before its call is over. Another one gets a new value for a register during a call and must find it afterwards. One that sleeps until an APC comes gets the APC while it is stopped, and must run it. One stops itself, one is stopped on its way to a window procedure and back, and a process whose only thread reads from an empty pipe gets memory from its parent. The cases run in single and pool mode. Multi mode stops threads as upstream does, and there a stop in the last steps of the x86-64 dispatcher returns a stack pointer of the host.

**The shares of the JIT pool** are judged in every case with the pool that leaves no process behind (`tests/runtime/harness/code_shares.c`). A process's end writes its share into the log, as `code_budget` in the line `process memory:` (section 5.3). The harness compares these lines with the roles in the host's events: the title's program must have had the large share, a Dock host the medium one, the first program that it starts the large one, each helper the small one, and every other program that a program of the session starts the medium one (section 9.2). A program that the harness launches itself beside the case's own (`second_process`) has no events, and must have had the large share, since the fork takes it for a title's program. `policy_helper` and `policy_helper_named` show the share of a helper that way. The line has the number that Windows gives the process, and the event has the host's handle, so the harness compares how many processes had each share, and not which. Where the log says that a process got a smaller share for want of room, that one counts. Three cases with a Dock host run in pool mode (`dockhost_end_by_harness`, `dockhost_product_token` and `dockhost_session_token`), and none of them starts a program, so only the harness's unit test covers the share of such a program.

**What no case sees:** that the reaper is done within a second, that the slots of the image part do not grow when a program starts again, and the moments inside a child's start that a delay hits only by luck.

**`process_launches` waits for the reaper.** The harness starts 70 programs in this case beside one that stays, each once the last one has ended. It uses the fork's own entry point, which does not wait until nothing is left of the last one, as `NtCreateUserProcess` does (section 9.3). While the last ones are not gone, each new program takes new room in the pool's image part. The harness's own modules keep their debug sections, so four programs fill that part (section 9.4), and the next launch fails with `STATUS_NO_MEMORY`.

- **What happened.** The case failed that way in 2 of the 10 runs with the JIT pool that were looked at, one of them without the stop of a suspended thread. In the 8 others the reaper was in time for each of the launches. In the 2 it did nothing for at least 0.2 s, and the logs do not say why.
- **The repair is the case's.** The app cannot meet this, because its host launches one program in a session. The case judges what a new process finds, and not how fast the reaper is. So the program that stays lets another one end only when nothing is left of those before it, which the call for tests tells it. The reaper then has at most one of them to clear away when the next one starts, and at most three programs share the pool. The program waits 30 s for that at most, then fails and says how many are left. With this wait the case has passed in all four runs with the JIT pool that had it, in [51497094419](https://github.com/recelilious/Paneport/actions/runs/51497094419), both attempts of [51510451136](https://github.com/recelilious/Paneport/actions/runs/51510451136) and [51526959227](https://github.com/recelilious/Paneport/actions/runs/51526959227), in 5.6 to 6.4 s.

**What S8.1.2 settled before its code, and what became of it.** These were open items of the stage and no questions for recelilious. The stage decided them on 2026-12-22:

- **The locks of win32u.** S8.1.2 kept the user lock, the display cache, the list of surfaces and the session blocks as one for the session, behind counted locks. S8.1.4 gave each process its own of all four (`struct win32u_process`), as S8.1.2 had with the lists of fonts. All that these locks guard is the process's own. While they were shared, a thread that was slow, suspended or in a callback under the user lock stopped the message loops of every process, and the lock of the display cache was held over waits without a bound. The gamma ramp stays the session's, with a lock of its own.
- **The session's part of `init_user`** bears a second run. Its steps stand behind `unix_once`, which sets its flag only on success (section 4.6).
- **The 4096 slots of thread control** stay, in one table for every process, since the slots are keyed by the Mach thread name and no program that Paneport ran has come near the limit. A thread that finds no slot gets no thread control, and the log says so.
- **A suspension waits until the thread's lock depth is 0.** It became more than that: a thread in a system call goes on to the call's end, whatever it holds, and only then stops (section 10.1). The count would not have been enough, because it does not know the locks of the C library.
  - **What showed it.** The fork's review found on 2026-12-23, on Linux with one pool of the allocator for all threads, that a program which stops four threads again and again, as a garbage collector does, stood still within the first second. `main`'s fork did the same. With the change the same program ran its 30 seconds, with more than 20,000 stops. With a pool for each thread, as Linux has it otherwise, 8,793 stops had gone well before it. How often Apple's allocator comes to it is not known.

**The stress test with many children** runs in single mode, which has no pool (Q3 (a)), and in multi mode: `children_stress` keeps more children alive at once than any pool has room for (section 9.4). **Pool mode** has two cases, one for each refusal, with one program, `proc_pool.exe`. It starts children that wait, until one finds no room. The others must go on. Then it ends the oldest and starts another in its place, until a fixed number was started in all, because how many fit can differ by one from run to run (section 9.4).

- **`pool_children`,** with a pool of 256 MiB: at least three children get ready beside the parent, and the next start fails with `ERROR_NOT_ENOUGH_MEMORY`, the program's view of `STATUS_NO_MEMORY`.
- **`pool_images`,** with one of 640 MiB: at least eight children get ready, and the next one starts, cannot map its modules and ends by itself with a status of the loader (section 9.3). The case has `pool_check` as `images`, with which the harness wants at least one refused image. In every other pool case a refused image fails the run (`tests/runtime/harness/single_child.c`).

Both passed on macOS (section 1).

**Sanitizers.** The brief's verification also asks for clean builds under AddressSanitizer with UndefinedBehaviorSanitizer and under ThreadSanitizer. C-0011 section 1 runs those on the native unit tests only, so they cover the host's part of M8.1, the table of processes, the bridge's members and the events (`test_process_table.c`, `test_processes.c` and `test_session.c` in `tests/native`), and not the harness's runs of Wine.

**Why this order.** The programs and their expected outputs came first, because they do not depend on the fork and give every later stage its check. S8.1.2 came before S8.1.4, because a second process needs per-process state before it can start. Its own check needed a second process, so the harness launches one into the session. S8.1.3, S8.1.5 and S8.1.6 build on these two. S8.1.2 and S8.1.4 were each an L, the first at its upper end, because the counted locks touch every place in win32u that takes a lock. Altogether M8.1 stays XL, as the brief sizes it.

## 12. Contract passages that M8.1 needs

These are the passages that M8.1 needs, not their text. Each is a `contract` commit of its own, made by the stage that needs it, after recelilious's approval. The passage of C-0007 section 6 and the two of C-0011 section 4 are in force since 2026-12-22 ([#216](https://github.com/recelilious/Paneport/pull/216)). Those that S8.1.4 needed are in force since 2026-12-23, as C-0004 1.7, C-0005 1.7 and C-0006 1.4 ([#242](https://github.com/recelilious/Paneport/pull/242)).

**In force:**

| Contract | Passage | Why, and which stage |
|---|---|---|
| C-0004 section 1, version 1.7 | The programs that a title starts, and the Dock host | They run in the title's session. The contract used to call them helper programs, a word that has a narrower meaning now. S8.1.4 |
| C-0005 section 2, version 1.7 | Several processes, the helper policy and the helper, the end of a session, a process left behind | The answers to Q1, Q2 and Q8: which programs a session refuses, which ones do not keep it, when it begins to end and when it has ended (sections 7.4 and 10.2). S8.1.4 and S8.1.6 |
| C-0005 section 2, version 1.7 | The Dock host's sign-off | Its short time to sign off from Steam, also when the player stops the session. This comes from [dock-host.md](dock-host.md) section 4.4 and not from an answer. S8.1.4, for M8.2 |
| C-0005 section 2, version 1.7 | The session's configuration and the events | The title's part of the helper policy and the sizes of the shares; the process that started another one, and the number of processes left behind (section 7.4). S8.1.4 |
| C-0005 section 3, version 1.7 | The bridge registers each process that a process of the session starts | The host's handle for it (section 7.4). S8.1.4 |
| C-0006 section 3 step 8, version 1.4 | How the processes of a session use the one pool | The shares, their sizes, no room, and the part for images (sections 9.2 and 9.3). S8.1.4 |
| C-0007 section 6, version 1.4 | No session starts `steam.exe` or `steamwebhelper.exe` | The answer to Q5 (section 10.2). S8.1.6 |
| C-0011 section 4, version 1.10 | The `ios` job runs the check of the Unix libraries' state | Section 3.3. S8.1.7 |
| C-0011 section 4, version 1.10 | The `runtime` job runs the harness in multi mode too | Section 11. S8.1.7 |

C-0007 sections 3 and 4 tie two steps to the end of a Dock session: the login cache is deleted, and the host connects again. Their text stays, because C-0005 section 2 now says which moment every contract means by the end of a session. M8.2 builds on that.

**Not decided yet:**

| Contract | Passage | What is open, and which stage |
|---|---|---|
| C-0008 section 2 | `memoryEstimateMiB` | Answered, yes (C-0008 1.3, 2026-12-24): the estimate is for every program of the title's session, which all run in the app's one iOS process |
| C-0005 section 2, the JIT group, and C-0006 sections 3 and 4 | The pool's request, which names a size in MiB | It also names K, from the entry's field (Q7 (a), section 9.4). The stage that first runs a title that needs K = 2 or 3 |
| C-0005 section 2 and C-0008 section 2 | A switch for the two rules on Chromium, which are not built | Only if M8.4's measurement asks for the rules (section 10.2) |

That a fault outside the guest exception path ends the app, whichever process caused it (section 10.1), stands in C-0005 section 2 already.

Other documents change with S8.1.4: [native-host.md](native-host.md) section 5 and [interop.md](interop.md) section 4 for the order of a program's lines and its exit event (Q8 (c), section 7.4), [dock-host.md](dock-host.md) section 4.4 and [session-flow.md](session-flow.md) section 3 for the end of a session, and [single-process-wine.md](single-process-wine.md) section 8 for both and for who closes a process's descriptors. The new optional fields that the answers bring change the schema only (C-0008 section 5), so they need no passage: the title's helper programs (Q1 (b), section 10.2) and K (Q7 (a), section 9.4). The field of Q4 (b), the game's program for the Dock path, is not added.

## 13. Questions for recelilious

**The answers.** recelilious answered the eight questions on 2026-12-21, all as recommended. Q5's answer accepted the direction and not a text. The text of C-0007 section 6 then went through the contract process and is in force since version 1.4 (2026-12-22). Q6 needed no answer any more, because D2 had run on the phone by then (section 1). Each answer is recorded where it applies.

| # | Answer of 2026-12-21 | Where it applies |
|---|---|---|
| Q1 | (b): the session ends when its last process that is neither a helper nor the Dock host ends, once such a process has run; the set of helpers is created | Sections 7.4 and 10.2; S8.1.4 built the end, S8.1.6 the set; C-0005 section 2 since version 1.7; M8.2 builds on it |
| Q2 | (b): an updater is refused only when the title's `blockedExecutables` names it; crash reporters are refused by exact names | Section 10.2; C-0005 section 2 since version 1.7; S8.1.6 |
| Q3 | (a): the stress test with many children runs in single mode, with the two pool cases `pool_children` and `pool_images` | Sections 9.4 and 11; S8.1.4 and S8.1.7 |
| Q4 | (a): the host sets the classes, large for the title's program, medium for the Dock host and any other child, small for a helper; on the Dock path the first program that the Dock host starts that is not a helper gets the large class | Sections 7.4 and 9.2, where a class is now called a share; C-0006 section 3 step 8 since version 1.4; S8.1.4 |
| Q5 | (a): `steam.exe` and `steamwebhelper.exe` are refused by base name in every session. C-0007 section 6 says so since version 1.4 | Sections 10.2 and 12; S8.1.6 built the refusal |
| Q6 | No answer needed: D2 has run on the phone, and recelilious approved the fork changes on 2026-12-22 | Sections 1, 9.5 and 11 |
| Q7 | (a): K comes from a new optional field of the title's entry, set from measurements, with K = 1 by default | Sections 9.4 and 12; the stage that first runs a title that needs K = 2 or 3; M8.4 measures |
| Q8 | (c): in a session that has registered a child, the host posts the exit event at the server's report without waiting for the end of file, and a session that ends with a process left behind shows a notice; the order rule of the host's output changes for such a session | Sections 5.4, 7.4 and 12; C-0005 section 2 since version 1.7; S8.1.4 |

**What was asked**, as the questions stood when recelilious answered them:

| # | Question | Options | Recommendation |
|---|---|---|---|
| Q1 | When does a session with several processes end? | (a) when its last process ends, as the server already does in single-process mode; (b) when its last process that is neither a helper nor the Dock host ends, once such a process has run: the Dock host and the helpers do not keep the session and end with it, and a Dock host that ends before any game has started ends the session too; this needs the set of helpers that section 10.2 proposes; (c) only when the user stops it from the app | (b), with the set of helpers created. Under (a) the Dock host or a helper that outlives the game keeps the session, the pool and its memory after the game, and nothing in M8.1 or the brief of M8.2 makes the Dock host end when the game ends. Under (b) a launcher that starts the game and ends does not end the session, because the game still runs. The steps that C-0007 sections 3 and 4 tie to the end of a Dock session, deleting the login cache and connecting again, then come when the game and its own programs are gone (section 12); M8.2 depends on this answer |
| Q2 | Are updaters refused as a class, as the brief says? | (a) refuse every program that looks like an updater, by a list of names; (b) refuse an updater only when the title's `blockedExecutables` names it, and refuse crash reporters by exact names as a class | (b). A launcher may need its updater to start, an updater may carry a license check that no field may skip (C-0008 section 5), and a list of updater names would be a guess; crash reporters have a few well-known names and are safe to refuse |
| Q3 | How does the 25-child stress test run? | (a) in the harness's single mode without the pool, plus two small pool-mode cases that check each refusal (section 11); (b) in pool mode, with a layout made for the test, with more image regions and every child in the tiny class, which the product does not use | (a). The pool of section 9.4 cannot hold 25 children, and (a) tests what it does hold and how it refuses the rest |
| Q4 | Who sets each process's budget of generated code, and how is the game's program found on the Dock path? | (a) the host names a class for the launched program and a default for children, the policy can name a child's class by its program, and on the Dock path the first program that the Dock host starts that is not a helper (section 10.2) gets the large class; (b) as (a), but a new optional field of the title's entry, a change of the schema only (C-0008 section 5), names the game's program for the Dock path; (c) the fork splits the code part evenly among the live processes; (d) one budget for every process | (a), with large for the title's program, medium for the Dock host and any other child, and small for a helper; (b) only if titles turn up whose Dock path starts another program before the game. (c) does not fit FEX, which sizes its buffers once, at a process's start, and (d) gives a helper as much as the game. Because a budget is kept free but is not a cap (section 9.2), a wrong class costs headroom, not the app |
| Q5 | Is `steam.exe` with `steamwebhelper.exe` refused in every session, not only in the Dock host? | (a) yes, by base name, in every session; (b) only in Dock sessions; today C-0007 section 6 says only that the Dock host never loads them | (a). Paneport does not run Steam's own client, and refusing it everywhere keeps a game or its launcher from starting it; it needs the C-0007 passage of section 12 |
| Q6 | What of M8.1 may start before D2 has run on the phone? | (a) S8.1.7's programs and cases, and the check of section 3.3, now, with the fork's stages after D2; (b) nothing until D2 has run | (a). Neither touches the fork's memory layer, and both make the fork's stages faster to check |
| Q7 | Who decides K, the number of image regions of the pool, for a title? | (a) the host, from a new optional field of the title's entry, set from measurements, with K = 1 as the default; (b) the host, from `memoryEstimateMiB` and the title's path, for example K = 2 for every Dock title; (c) one K for every title, set from the first measurements of real titles | (a). A real game's images are estimated at 150 to 250 MiB of spans (runtime-ios.md section 5.7), which K = 1 cannot hold beside anything else, and only a measurement of the title says which titles need K = 2 or 3 (section 9.4); D2's first run measures no game (section 9.5). K also needs a pool large enough: `jitPoolMiB` runs from 256 to 896 MiB, and C-0006 caps the pool at one eighth of the app's memory limit (C-0006 section 4, C-0008), and K = 2 needs at least 384 MiB, K = 3 at least 512 MiB, so the field and `jitPoolMiB` are set together. (a) needs a new optional field, a change of the schema only (C-0008 section 5) |
| Q8 | When does the host report a process's end, and what does the app show when a session ends with a thread that never left? | (a) as today: with captured output the host posts `process_exited` for the launched program after the server's report, the end that Windows programs see, once its reader of the program's output reaches end of file (`src/native/host/session.c:279-286`), and at a session's end after a bounded wait (1116-1128). That needs every holder of the pipe's write end gone, and by default a child gets its parent's standard handles (`server/process.c:1335-1342`), so a launcher that starts the game and ends gets its exit event only when the game ends; a thread that stays inside a call on the pipe holds the event back until the call returns. A child has no reader, so its event waits for nothing. A session that ends with a thread that never left logs it and keeps that process's record until the app restarts, and the app shows nothing more; (b) as (a), and the app also shows a short notice that a program did not end cleanly and that restarting Paneport frees its memory; (c) as (b), but in a session with several processes the host does not wait for the end of file: at the server's report the reader drains what the pipe holds, the event is posted, and the reader keeps reading. Lines that the game writes on the inherited pipe after the launcher's exit event then arrive after that event, under the launcher's handle, because the one reader tags every line with the launched program's handle (`session.c:1260`). That changes the order rule of `src/native/include/paneport/session.h` (27-32) and native-host.md section 5, that a program's lines arrive before its exit event, and the reader must drain when the event asks for it and then keep reading; (d) `process_exited` waits for the Unix side's end, so a thread that never leaves delays it for ever | (c), with its cost. The event then means what Windows programs see, and a launcher's end is not hidden behind its game's; the price is the changed order rule and the game's later lines under the launcher's handle. When the session ends is Q1's question, not this event's. A thread that never leaves costs memory until a restart, which only the user can do (section 10.1) |

## 14. Sources

- Paneport's Wine fork at `2459c1198987b4b27cc18965dcc088f42cc3839e`: `dlls/ntdll/unix/`, `dlls/ntdll/loader.c`, `dlls/win32u/`, `dlls/wineios.drv/`, `dlls/winecoreaudio.drv/`, `dlls/ws2_32/unixlib.c`, `server/paneport.c`, `server/process.c`, `server/thread.c`, `server/mach.c`, `server/protocol.def`, `include/winternl.h` and `include/wine/paneport.h`.
- Paneport's Wine fork at `6c7ab56d9c9e4552831cf420b3450619cf81aba0`, for the rows of `opengl32.so` only: `dlls/opengl32/Makefile.in`, `unix_wgl.c`, `unix_thunks.c` and `wgl.c`.
- Paneport's Wine fork at `41e6ba52aeb663bd1a2916e8434be079a73b7674`, for what S8.1.2 built: `virtual.c`, `unix_process.c` and `paneport.c` in `dlls/ntdll/unix/`; for the input drain and the example beside it in section 10.1: `dlls/wineios.drv/input.c`, `dlls/win32u/menu.c`, `dlls/win32u/message.c` and `server/queue.c`.
- Paneport's Wine fork at `3700902e73fb921e09fc2394debde1eab3092b00`, for what S8.1.4 built: `unix_process.c`, `process.c`, `thread.c`, `server.c`, `loader.c`, `virtual.c`, `sync.c`, `signal_arm64.c`, `paneport.c` and `steam_token.c` in `dlls/ntdll/unix/`, `dlls/win32u/`, `dlls/wineios.drv/`, `server/process.c`, `server/thread.c`, `server/paneport.c`, `server/protocol.def`, `include/wine/paneport.h`, `include/wine/unix_process.h` and `include/wine/server_paneport.h`.
- Paneport's Wine fork at `38ac0fc3fdeee4384c90afd906fe87a88e861103`, for what S8.1.6 built: `unix_process.c`, `process.c` and `loader.c` in `dlls/ntdll/unix/`; and `server/mapping.c` for section 5.2. For the last corrections of S8.1.4, `dlls/ntdll/unix/server.c` at `e90281cacb551ee84bde19fd48b0dda624a0e225`.
- Paneport's Wine fork at `5ca0f29d5fdfe73a40455815cdeeacdae9c50a46`, for what came last (section 1): `file.c`, `paneport.c`, `process.c`, `server.c`, `signal_arm64.c`, `signal_x86_64.c`, `sync.c`, `thread.c`, `unix_private.h` and `unix_process.c` in `dlls/ntdll/unix/`, `include/wine/server_paneport.h`, and `mach.c`, `paneport.c`, `paneport.h`, `process.c`, `process.h` and `thread.c` in `server/`.
- Paneport's FEX fork at `7f25c3dc24a83c0ff9acc14822b1af63198dade5`: `Source/Windows/ARM64EC/`, `Source/Windows/Common/` and `FEXCore/Source/Interface/Core/`; for the lookup cache's mark (section 6), `FEXCore/Source/Interface/Core/LookupCache.cpp` at `221e2450279a6e6e28a133057ef724368670a39d`.
- Paneport's DXMT fork at `9020b40d1a96df3ada17d7025248958c4bd1d4db`: `src/winemetal/unix/`. The same at `bafcbc295bcddce88be3e0cd90071794974490b7`, for the reap hooks of S8.1.4. At `0288a402a827d599e50c977a08dbb0bf0a899a8f`, for what the shader converter keeps (section 3.1): `src/airconv/` and `libs/DXBCParser/`.
- This repository at `6723c254`: `src/native/host/session.c`, `src/native/include/paneport/session.h` and `wine_bridge.h`, `eng/mac/build-wine-ios.sh`, `eng/mac/build-fex.sh`, `eng/mac/check-pe-modules.sh`, `tests/runtime/`. With the change of S8.1.4: the same files of the host and its headers, `src/native/host/process_table.h`, `tests/runtime/` and `tests/win32/programs/`.
- Design documents: [single-process-wine.md](single-process-wine.md), [runtime-ios.md](runtime-ios.md), [memory.md](memory.md), [audio.md](audio.md), [input.md](input.md), [runtime-macos-harness.md](runtime-macos-harness.md).
- Contracts C-0001, C-0004, C-0005, C-0006, C-0007, C-0008, C-0011 and C-0012 ([index](../contracts/README.md)); for S8.1.4 C-0004 in version 1.7, C-0005 in 1.7 and C-0006 in 1.4.
- Research: [process_and_memory_model.md](../research/process_and_memory_model.md), read for the first version of this document. Its marked lines are no source (section 14.1).
- Public pages, opened on 2026-12-22 for section 14.1:
  - Apple: [thread 747499 of the Apple Developer Forums](https://developer.apple.com/forums/thread/747499) (an Apple engineer, February 2024) and [Understand How an App Extension Works](https://developer.apple.com/library/archive/documentation/General/Conceptual/ExtensibilityPG/ExtensionOverview.html).
  - POSIX, Issue 8: [fork](https://pubs.opengroup.org/onlinepubs/9799919799/functions/fork.html), [exec](https://pubs.opengroup.org/onlinepubs/9799919799/functions/exec.html), [_exit](https://pubs.opengroup.org/onlinepubs/9799919799/functions/_exit.html), [exit](https://pubs.opengroup.org/onlinepubs/9799919799/functions/exit.html), [kill](https://pubs.opengroup.org/onlinepubs/9799919799/functions/kill.html), [chdir](https://pubs.opengroup.org/onlinepubs/9799919799/functions/chdir.html), [setenv](https://pubs.opengroup.org/onlinepubs/9799919799/functions/setenv.html), [pthread_join](https://pubs.opengroup.org/onlinepubs/9799919799/functions/pthread_join.html) and [Signal Concepts](https://pubs.opengroup.org/onlinepubs/9799919799/functions/V2_chap02.html) (section 2.4).
  - Microsoft: [CreateProcessW](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-createprocessw), [UpdateProcThreadAttribute](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-updateprocthreadattribute), [Terminating a Process](https://learn.microsoft.com/en-us/windows/win32/procthread/terminating-a-process), [/BASE](https://learn.microsoft.com/en-us/cpp/build/reference/base-base-address) and [/FIXED](https://learn.microsoft.com/en-us/cpp/build/reference/fixed-fixed-base-address).
  - Chromium: [Process Models](https://chromium.googlesource.com/playground/chromium-org-site/+/refs/heads/main/developers/design-documents/process-models.md), [Debugging Chromium on Windows](https://www.chromium.org/developers/how-tos/debugging-on-windows/), [crashpad_handler](https://chromium.googlesource.com/crashpad/crashpad/+/refs/heads/main/handler/crashpad_handler.md) and [Crashpad's client class](https://crashpad.chromium.org/doxygen/classcrashpad_1_1CrashpadClient.html). CEF: [General Usage](https://chromiumembedded.github.io/cef/general_usage). Qt: [Qt WebEngine Debugging and Profiling](https://doc.qt.io/qt-6/qtwebengine-debugging.html). Electron: [Supported Command Line Switches](https://www.electronjs.org/docs/latest/api/command-line-switches).
  - Unity: [Windows Player: IL2CPP build files](https://docs.unity3d.com/2019.1/Documentation/Manual/WindowsPlayerIL2CPPBuildProducedFiles.html). Epic: [Crash Reporting in Unreal Engine](https://dev.epicgames.com/documentation/unreal-engine/crash-reporting-in-unreal-engine) and, for the file name, [a forum thread that Epic's staff answered](https://forums.unrealengine.com/t/adding-crashreportclient-exe-to-shipping-win64-build/2716509).
  - Wine: [wineserver(1)](https://man.archlinux.org/man/wineserver.1.en).
- Apple's open-source Libc, tag `Libc-1752.120.2`, read on 2026-12-23 for facts only, with no code taken, for section 10.1: `stdlib/FreeBSD/abort.c`, which signals `abort` blocks and on which threads, and `gen/FreeBSD/assert.c`, which calls it: <https://github.com/apple-oss-distributions/Libc/tree/Libc-1752.120.2>.
- LLVM's source, tag [`llvmorg-15.0.7`](https://github.com/llvm/llvm-project/tree/llvmorg-15.0.7), read on 2026-12-23 for facts only, with no code taken, for sections 3.1 and 6 and appendix A.5. Below `llvm/lib/`: the files that the table of A.5 names, `AsmParser/LLParser.cpp`, `Bitcode/Reader/BitcodeReader.cpp`, `IR/AutoUpgrade.cpp`, `IR/DataLayout.cpp`, `IR/LLVMContext.cpp`, `IR/Verifier.cpp`, `IRReader/IRReader.cpp`, `Support/Debug.cpp`, `Support/ErrorHandling.cpp`, `Support/PrettyStackTrace.cpp`, `Support/SmallVector.cpp`, `Support/Unix/Path.inc`, `Support/Unix/Process.inc`, `Support/Unix/Signals.inc` and `Transforms/InstCombine/InstructionCombining.cpp`.
- Apple's documentation on Metal, opened on 2026-12-22 for what `winemetal.so` does when a program ends (section 7.5): MTLSharedEvent's [`wait`](https://developer.apple.com/documentation/metal/mtlsharedevent/wait(untilsignaledvalue:timeoutms:)) and [`signaledValue`](https://developer.apple.com/documentation/metal/mtlsharedevent/signaledvalue), MTLCommandBuffer's [`addCompletedHandler`](https://developer.apple.com/documentation/metal/mtlcommandbuffer/addcompletedhandler(_:)), [MTLCommandQueue](https://developer.apple.com/documentation/metal/mtlcommandqueue) and its [`makeCommandBuffer`](https://developer.apple.com/documentation/metal/mtlcommandqueue/makecommandbuffer()), MTLCommandEncoder's [`endEncoding`](https://developer.apple.com/documentation/metal/mtlcommandencoder/endencoding()), MTLResource's [`allocatedSize`](https://developer.apple.com/documentation/metal/mtlresource/allocatedsize), MTLHeap's [`currentAllocatedSize`](https://developer.apple.com/documentation/metal/mtlheap/currentallocatedsize), [Setting up a command structure](https://developer.apple.com/documentation/metal/setting-up-a-command-structure), the [chapter on commands](https://developer.apple.com/library/archive/documentation/Miscellaneous/Conceptual/MetalProgrammingGuide/Cmd-Submiss/Cmd-Submiss.html) of the Metal Programming Guide, and Foundation's [NSAutoreleasePool](https://developer.apple.com/documentation/foundation/nsautoreleasepool).
- macOS's manual page [recv(2)](https://keith.github.io/xcode-man-pages/recv.2.html), opened on 2026-12-23 for the Wine fork's commits `6b7479e6` and `1d9cce0b`: what a call does that is to receive a descriptor when the table of descriptors is full. The page does not say it. Neither do the comments of [`src/transport.rs`](https://docs.rs/crate/jsonrpc-fdpass/0.1.1/source/src/transport.rs) in the crate jsonrpc-fdpass 0.1.1, which was opened with it. So the commits take an error like a message without the descriptor.
- The pages of the programs that the helper policy names, read on 2026-12-23: section 14.2.

### 14.1 The reading statement

**What was read.** The Claude session that wrote sections 1 to 14, in December 2026, read [process_and_memory_model.md](../research/process_and_memory_model.md) with its lines that summarize source files of products that C-0001 section 6 names. The stage's brief sent its reader to that note; since 2026-12-22 it leaves the marked lines out. The lines said the same then as now, but nothing told them apart: some carried the tag `[source]`, which also stood for documents and for Apple's pages, and the tag `[product source]` came with [#212](https://github.com/recelilious/Paneport/pull/212) on 2026-12-22. The first opening of this document said that only the note's reports of public documents and evidence records had been used, and only to learn what is feasible. That was not accurate.

As far as the commits and pull requests of this document show, [#98](https://github.com/recelilious/Paneport/pull/98), [#195](https://github.com/recelilious/Paneport/pull/195) and [#209](https://github.com/recelilious/Paneport/pull/209) among them, no source file of those products was opened for it. Nor does that record show that anybody compared the design with such files, which would have meant opening them. The brief also names [wine_on_ios.md](../research/wine_on_ios.md). Nothing on record says whether it was read for this document. Its few marked lines agree with row 1 below and with nothing else here.

**What agrees.** On 2026-12-22 an agent that writes none of M8.1's code compared sections 1 to 13 with the marked lines of the note. The parts below agree with something in those lines, some of them only in part. The right column was written after that comparison: it says why a part can stay, not how it was first found. A contract or a decision binds the design but proves nothing, so where a row names one, it also names a fact or a reason, or says that the part is a choice. The public pages are listed in section 14.

The same agent then wrote this section, and the corrections that came with it in the opening and in sections 1, 4.2, 5, 6 and 9 to 13. So it wrote them after it had read the marked lines. The corrections take their facts from the forks' code, our own runs, the contracts and the public pages of section 14. They were compared with the marked lines too, and none of them adds a part to this table.

On 2026-12-23 the same agent wrote the text on S8.1.4, S8.1.5 and S8.1.6, in sections 1, 2, 4.3 to 13 and 14.2, and changed the rows below that these stages made untrue. It had read the marked lines the day before and did not open them again. What it wrote comes from the forks' code, from the host's, from the stage's own runs and decisions, from the contracts, and for the names of programs from their makers' pages (section 14.2). Since the lines are closed, nobody compared this text with them.

**What came after.** The session that builds M8.1 wrote the rest: on 2026-12-22 what S8.1.2 and S8.1.3 had built, and since 2026-12-23 the two ends by signal 4, the stop of a suspended thread at the end of its system call and the cost of an `abort` (section 10.1), what LLVM brings (sections 3.1 and 6, appendix A.5), and what has run, and on 2026-12-24 the repair of that `abort`. One of its agents wrote the text on the check of section 3.3. All of this comes from the forks' code, from the stage's own runs and test programs, and from the published sources that section 14 names for it. Two parts of it are new in the design, and section 10.1 gives the basis of both. The memory of a thread waits until the system has ended the thread, because a program of the stage's own showed on a Mac that the join can come too early (row 17). And a suspended thread goes on to the end of its call, because in one process a thread that is stopped inside a call can hold the allocator's lock, which the server's thread needs too. Nobody compared this text with the marked lines either. Other stages added rows to the inventory, for network adapters, TLS and text, and S8.4.5 of M8.4 wrote section 10.3 with its sources in section 14.3, and the rows `launcher_*` of section 11. This statement does not cover what their sessions read.

**Who was shown marked lines.** On 2026-12-24 the transcripts of the session that builds M8.1 and of its 30 agents were searched for each run of seven words that stands in a marked line of the research notes and in no other text of this repository. Beside the agent that made the comparison, three searches had shown such words:

- On 2026-12-21 at 12:12 UTC, before the tag `[product source]` existed, the session searched the repository for the name of Wine's function `spawn_process`, to see whether the harness's trap names it in its reports. The result had two lines of the note, one of them nearly whole and the beginning of the other. How a child starts had been written down before, in section 7.2 of this document's first version of 2026-12-15.
- On 2026-12-22 at 11:33 UTC the session searched the note for the tags and was shown the beginnings of 80 tagged lines, each at most 60 characters long.
- On 2026-12-22 at 16:34 UTC an agent that reviewed a step of CI searched for durations and was shown half of a marked line of another note, the roadmap of October. It wrote neither code nor text.

The session has used none of these lines, and all three searches are older than the rule at the end of this section. The search of the transcripts has a limit: 19 of the 236 marked lines have no such run of words, and of any line a shorter piece does not count. The transcripts show nobody who opened a file, a page or a repository of the products that C-0001 section 6 names.

| # | Part of the design | Basis of its own |
|---|---|---|
| 1 | A Windows process is a group of threads of the app's one iOS process, and a child gets a new thread where upstream forks and executes the loader. No second iOS process, no app extension (sections 1, 2 and 7.2) | An iOS app cannot start child processes (Apple's forum, thread 747499), and the system starts and ends an app extension, not the app (Apple's extension guide). C-0001 section 3 and C-0004 section 1 fix both. With one process, a thread is what is left for a child (reasoning). Its work follows from Wine's `spawn_process` (`dlls/ntdll/unix/process.c`) and `exec_wineloader` (`dlls/ntdll/unix/loader.c`) |
| 2 | The wineserver is a thread of the app, one for the session (section 2) | C-0004 section 1. Wine's server is one loop (`main_loop`, `server/fd.c`), so one thread can run it. M4.3 runs it so, and all 14 cases passed in run [45453104970](https://github.com/recelilious/Paneport/actions/runs/45453104970) |
| 3 | Each process has a wineserver connection of its own, a socket pair, and a child takes its end from the record, not as an inherited descriptor (sections 2, 7.2 and 7.3) | Wine's `NtCreateUserProcess` makes a socket pair for each child and sends the server one end. Upstream the child reads the number of the other end from `WINESERVERSOCKET` (`exec_wineloader`, `server_init_process`). Threads share one table of descriptors, so here only the number has to be handed on (reasoning) |
| 4 | A child that fails before its first request closes its end of the socket, so that the parent's wait returns (sections 7.2 and 8) | Wine's server ends a process when its socket is closed (`process_poll_event`, `server/process.c`), and the end marks its start as aborted, which answers the parent (`process_killed`). Upstream the kernel closes the socket with the Unix process; the end of a thread closes nothing (reasoning) |
| 5 | There is no crash isolation, and a fault outside the guest exception path ends the app (sections 2 and 10.1) | POSIX, "Signal Concepts": a signal's action belongs to the whole process, and an action that terminates ends the entire process. C-0004 section 1 puts every Windows process into that one process |
| 6 | A guest thread finds its record through its thread data and a copy in its TEB, and the TEB through a TSD slot (sections 4.1 to 4.3) | Wine keeps a thread's data and TEB that way already: `get_thread_data` and `struct teb_data` (`dlls/ntdll/unix/unix_private.h`), and in our fork `set_tsd_teb` (`dlls/ntdll/unix/signal_arm64.c`). The choice between the ways is our own count of instructions in section 4.2 |
| 7 | What moves into the record: the process's id and PEB, its wineserver connection, exit flag and descriptor cache, and what win32u, the drivers and `winemetal.so` keep for one process, with the window classes and win32u's start for each process (sections 3.2, 4.5, 4.6 and 7.5) | The inventory of appendix A, read in the forks' source with file and line. A library that is loaded once has one copy of each global (reasoning). For the window classes: the server keeps them per process (`struct window_class`, `server/class.c`), win32u in one list (`class_list`, `dlls/win32u/class.c`) |
| 8 | Some per-process state shows only under a real title (section 3.2, the long tail) | Our own case so far: `opengl32.so` came later, with ten rows that the first inventory did not have. Beyond that it is an expectation |
| 9 | The list of what only the Unix process has (section 6) | POSIX, `fork` and `exec`, name what a process owns and what a new one takes over. M4.3 listed what Wine changes of it, from Wine's source ([single-process-wine.md](single-process-wine.md) section 11) |
| 10 | The app's environment is written once and never changed after, and each Windows process has its own in its PEB (section 6) | POSIX, `setenv`: it changes the environment of the calling process and need not be thread-safe. Microsoft, `CreateProcessW`: a child gets an environment block of its own. Wine passes it through the server (`init_startup_info`, `dlls/ntdll/unix/env.c`) |
| 11 | The app's current folder never changes, and a folder is listed through its descriptor (section 6) | POSIX, `chdir`: the current folder is the process's. Wine's listing enters the folder with `fchdir` (`dlls/ntdll/unix/file.c`), which every other thread of the app would see |
| 12 | One table of descriptors, and the end of a process closes only its own (sections 5.4 and 6) | POSIX, `_exit`: the end of a Unix process closes all its descriptors, here the app's. Wine's source shows which belong to a Windows process: `fd_socket` and `fd_cache` (`dlls/ntdll/unix/server.c`) and a thread's pipes (`pthread_exit_wrapper`, `dlls/ntdll/unix/thread.c`) |
| 13 | A process ends by ending its threads, never by `exit`, `_exit` or `abort` (sections 6 and 10.1) | POSIX, `exit`: it ends the process, here the app. Wine's `abort_process` and `exit_process` (`dlls/ntdll/unix/thread.c`) are where upstream does that |
| 14 | No signal goes to another process, and the server's kill timer is skipped (section 6) | POSIX, `kill`: it reaches a process, and all Windows processes of the app give the server the app's own process id. Wine's `process_sigkill` (`server/process.c`) would end the app |
| 15 | The signal handlers are the session's, installed once (sections 4.6 and 6) | POSIX, "Signal Concepts": a process has one action for each signal. Wine's `signal_init_process` (`dlls/ntdll/unix/signal_arm64.c`) installs its handlers at each process's start |
| 16 | Thread control stops a thread, and brings one that has ended to its end, without a signal (sections 4.3 and 10.1) | C-0005 section 4: `SIGUSR1` and `SIGQUIT`, which Wine uses for it, belong to the .NET runtime in this app, so Mach thread calls of Apple's SDK take their place. How a thread goes to its end follows Wine's `quit_handler` and `user_mode_abort_thread` (`dlls/ntdll/unix/signal_arm64.c`). That it leaves only where it holds no lock follows from the one process, whose locks all programs share (reasoning, section 10.1) |
| 17 | A process's views go only after its last thread has left, and the creation of another process waits for that (sections 5.2, 5.4 and 9.3) | Wine puts a thread's stack into a view (`spawn_thread`, `virtual_alloc_thread_data`) and joins the thread before it frees that view (`exit_thread`). POSIX, `pthread_join`, gives the same moment for a stack that the program provided. For a thread that ends on another stack than its own the join is too early on macOS, as our own program showed (section 10.1). The 2 s of that wait are a choice |
| 18 | Each view and each slot of the pool has an owner, so that an ended process's memory goes back while the app runs (sections 5.1, 5.4 and 9.3) | Upstream the kernel takes the memory back with the Unix process. Here that process goes on, so something must say what to give back (reasoning). Wine's `struct file_view` (`dlls/ntdll/unix/virtual.c`) names no process |
| 19 | Each process has its own copy of every PE module and its own FEX, and the pool's room limits how many fit (sections 2 and 9.2 to 9.4) | Wine's loader maps the modules for each process, FEX's among them (`load_arm64ec_module`, `dlls/ntdll/loader.c`), so each has its own data. The sizes are our measurements (the case `session_bundle_layout` and the [L5 record](../evidence/2026-12-20-l5-one-triangle.md)) and FEX's own rule for its buffers (section 9.2) |
| 20 | The range at `0x140000000` is held for a main image that can run nowhere else. One live image has the base at a time, a second one of that kind fails with `STATUS_CONFLICTING_ADDRESSES`, and the base is free again after its holder's end. A program that can be relocated leaves the base alone (section 5.2) | Microsoft, `/BASE`: the default base of a 64-bit program is 0x140000000, and a program is relocated when there is no room at its base. So most programs ask for the same base, and those that can move make room for those that cannot (reasoning). `/FIXED`: a program without a relocation section loads only at its base. Wine's `perform_relocations` (`dlls/ntdll/loader.c`) returns that status. One address space holds one image at an address (reasoning) |
| 21 | The shared user data is one page that does not lie at its Windows address (section 5.3) | Wine's merge request 11638, which our fork carries: the address lies in the low 4 GB, which the system keeps on Apple silicon ([runtime-macos-harness.md](runtime-macos-harness.md) section 2.1; `user_shared_data`, `dlls/ntdll/unix/virtual.c`). The harness case `shared_data` checks the reads |
| 22 | The pool's default of 512 MiB and a title's range of 256 to 896 MiB (sections 9.1 and 13) | C-0006 section 4 and C-0008 section 2, set by recelilious; this document only uses them. The phone granted the 512 MiB, and the programs of [L4](../evidence/2026-12-18-l4-first-program.md) and [L5](../evidence/2026-12-20-l5-one-triangle.md) ran in it |
| 23 | A fixed table of 64 slots for processes (section 4.2) | Fixed, because readers take it without a lock (reasoning). 64, because one 64-bit mask then holds a flag for each process: ntdll keeps such a mask for each Unix library (`struct unix_library`, `dlls/ntdll/unix/unix_process.c`). The table is 2 KiB, so walking all of it costs next to nothing. By section 9.4 the pool holds about ten processes, so the table is not what limits the phone |
| 24 | The session ends with its last process that is neither a helper nor the Dock host, so a launcher can start the game and end (section 7.4, Q1) | recelilious's decision of 2026-12-21, on a recommendation of the session that had read those lines; C-0005 section 2 has it since version 1.7. Microsoft, "Terminating a Process": the children of a process go on after its end. Wine's server already has processes that do not keep it alive (`make_process_system`, `server/process.c`) |
| 25 | The server's time-out is 0 in single-process mode, so that it ends with the last process (section 7.4) | Wine's `master_socket_timeout` (`server/main.c`), 3 s by default and set with `wineserver -p`, starts in `process_died` (`server/process.c`). M4.3 chose 0 ([single-process-wine.md](single-process-wine.md) section 4), and the session cases of run 45453104970 cover it |
| 26 | The 25 children of the stress test, in this document until 2026-12-22 (sections 9.4, 9.5 and 11, Q3) | Outside Q3, which stands as it was asked, the document no longer names a number. The test needs more children than the pool has room for, about ten processes, and that comes from our own measurements (section 9.4). The number stands in the case `children_stress` |
| 27 | The helper policy decides about a child in `NtCreateUserProcess`, before the server's `new_process`. A refusal returns `STATUS_ACCESS_DENIED` and leaves a line in the log (sections 7.2 and 10.2) | In Wine every start of a child passes there. After `get_pe_file_info` the path is known, and before `new_process` the server knows nothing of the child. Microsoft: `CreateProcessW` can fail, and a process can be barred from creating children (`UpdateProcThreadAttribute`). The status is a choice. Without the line nobody could tell a refusal from another failure (reasoning). A program of our own sees the failed `CreateProcessW` and goes on (the `policy_*` cases). How real programs take a refusal: none yet |
| 28 | Crash reporters are refused by the exact names of their files (section 10.2) | The names: a page of each one's maker (section 14.2). They are not needed to play, and each process takes room in the pool (reasoning, section 9.4). Epic's manual says that the engine starts its reporter only if it is available and that packaged games lack it by default. Crashpad's client returns false and logs a message when its handler does not start. That a game goes on without Unity's or Crashpad's: none yet |
| 29 | The title's list, `helperPolicy.blockedExecutables` (section 10.2) | C-0008 sections 2 and 5. Which programs of a title are optional is known only title by title (reasoning) |
| 30 | A set of helpers that does not keep the session (section 10.2) | The set is recelilious's answer to Q1. Its names: a page of each runtime's maker (section 14.2). That they are the ones that titles start: none yet |
| 31 | Wine's own programs that single-process mode has no use for are refused by name (section 10.2) | Wine starts each of them itself: `run_wineboot` and `build_initial_params` (`dlls/ntdll/unix/env.c`), `get_desktop_window` (`dlls/win32u/winstation.c`), `alloc_console` (`dlls/kernelbase/console.c`), `run_winemenubuilder` (`dlls/shell32/shelllink.c`), `programs/wineboot/wineboot.c`, `programs/services/services.c` and `loader/wine.inf.in`. What does their work: [single-process-wine.md](single-process-wine.md) sections 9 and 10. For `conhost.exe` that covers only the program that the host launches. A console child of a program without a console, such as a game, or one started with `CREATE_NO_WINDOW` or `CREATE_NEW_CONSOLE`, starts it too (`create_process_params` and `init_console`, `dlls/kernelbase`). It goes on when `conhost.exe` is refused, because `init_console` ignores the failure; the case `policy_console` shows it |
| 32 | Chromium's child processes could be refused by `--type=`. This is not built (section 10.2) | Chromium's page on debugging on Windows tells child processes by the value of `--type`. CEF, "General Usage": a program is started once for each of its processes, and command-line flags tell them apart. That a real launcher works with them refused: none yet, so there is no such rule |
| 33 | A program beside `libcef.dll` could get `--single-process`. This is not built (section 10.2) | What it does: Chromium's "Process Models", browser and renderer in one process. CEF, "General Usage": `libcef.dll` lies beside the program. The Chromium page calls the mode a baseline for measurements, for testing and development, and not robust, and the CEF page does not mention it. That a real launcher works with it: none yet, so there is no such rule |
| 34 | `steam.exe` and `steamwebhelper.exe` are refused in every session (section 10.2, Q5) | recelilious's answer of 2026-12-21, and C-0007 section 6 since version 1.4. The reason is Q5's: Paneport does not run Steam's own client. The names are general knowledge of Steam on a PC |

**What is still open.** Rows 27, 28, 30, 32 and 33 hold something without a basis of its own. Each is a choice, or not built, until this has been shown:

| Row | Open point | What settles it | Stage |
|---|---|---|---|
| 27 | How real programs take a refused start | A title whose log holds the line of a refusal reaches its menu and plays on | M8.4 |
| 28 | That a game goes on without Unity's or Crashpad's reporter, or one of the others of section 14.2 | For Unity's and Crashpad's each, a title that ships it reaches its menu and plays for 10 minutes while the reporter does not run. Before S8.1.4 every start of a program failed in the app, so a run of such a title from before counts too | The first stage that runs such a title. If none of the gates' titles ships one, the point stays open |
| 30 | Whether the built-in list has the installers that titles start | A title that runs an installer at its start: the session ends with the game, and no program outside the list keeps it open | M8.4 |
| 32 and 33 | Whether a launcher on the Chromium Embedded Framework works as it is, or only with the two rules | One real launcher on the phone, as it is. The run records whether its window and its sign-in page appear, how many processes live, the pool's counters and the footprint, and whether it runs for 10 minutes. If it works, the rules stay unbuilt. If not, a second run in a build for the test that has the rules shows whether they help. If they do, a title needs a way to turn them on, which is a change of a contract. If it works with neither, the title is not supported | M8.4 |

What sections 5 and 8 say of operations on another process agrees with lines of the note that rest on Wine's own source. That source is open to this design, and those sections name it. The appendix lists the forks' own source and was not compared row by row.

**From now on.** From the next change of this document on, the lines marked `[product source]` are closed to everyone who writes it or the code of M8.1, in this repository and in the forks. They are not a source. A line without the mark is not proven free of such content. So whoever needs a fact takes it from Wine's source, from the documentation of Apple, Microsoft or POSIX, or from another source that C-0001 section 6 allows, or measures it. A new choice names its basis in the section that makes it.

### 14.2 The programs that the helper policy names

Paneport's own lists hold a name only when a page of the program's maker has it (section 10.2). An agent of the stage read these pages on 2026-12-23. "Index" marks a name that it saw only in the text that a search engine keeps of the page. A `#` stands for a version. No installer or other file was downloaded, and no name comes from another product's list.

**Crash reporters:**

| Maker | Names | Pages |
|---|---|---|
| Unity | `UnityCrashHandler64.exe`, `UnityCrashHandler32.exe` (index) | The manual page of section 14, and for the second a thread of Unity's forum, "UnityCrashHandler32.exe explanation needed", in which Unity's staff explain it |
| Epic Games | `CrashReportClient.exe` | The manual page and the forum thread of section 14 |
| Crashpad | `crashpad_handler.exe` | Its manual page of section 14, and for the full name [Sentry's page on native crashes in Unity](https://docs.sentry.io/platforms/unity/native-support/) |
| Sentry | `sentry-crash.exe`, `Sentry.CrashReporter.exe` | [The native backend](https://docs.sentry.io/platforms/native/configuration/backends/native/) and [the reporter for the Unreal Engine](https://docs.sentry.io/platforms/unreal/configuration/crash-reporter/sentry-crash-reporter/) |
| BugSplat | `BsSndRpt.exe`, `BsSndRpt64.exe`, `BugSplatMonitor.exe`, `BugSplatReporter.exe` | [The upgrade guide for Windows](https://docs.bugsplat.com/sdks/desktop/windows/bugsplat-for-windows-upgrade-guide) and, for the second, [the changelog of 2022](https://changelog.bugsplat.com/changelog/archive-2022) |
| CrashRpt | `CrashSender#.exe` | [Getting started](https://crashrpt.sourceforge.net/docs/html/getting_started.html) and [the FAQ](https://github.com/CrashRpt/crashrpt2/wiki/FAQ) |
| Doctor Dump | `sendrpt.exe` | Its guide for C++ programs on Windows. There is no link, because the site refuses the link check |

**Installers of runtimes:**

| Runtime | Names | Pages |
|---|---|---|
| Visual C++ | `vc_redist.x64.exe`, `vc_redist.x86.exe`, `vcredist_x64.exe`, `vcredist_x86.exe` | [Redistributing Visual C++ files](https://learn.microsoft.com/en-us/cpp/windows/redistributing-visual-cpp-files?view=msvc-170) |
| DirectX | `dxsetup.exe`, `dxwebsetup.exe`, `D3D11Install.exe` | [DirectX setup for game developers](https://learn.microsoft.com/en-us/windows/win32/dxtecharts/directx-setup-for-game-developers), [the web installer](https://www.microsoft.com/en-us/download/details.aspx?id=35) and [Direct3D 11 deployment](https://learn.microsoft.com/en-us/windows/win32/direct3darticles/direct3d11-deployment) |
| .NET Framework up to 3.5 | `dotnetfx.exe`, `NetFx20SP1_x64.exe`, `NetFx20SP1_x86.exe`, `dotnetfx3.exe`, `dotnetfx3_x64.exe`, `dotnetfx3setup.exe`, `dotnetfx30SP1setup.exe`, `dotnetfx35.exe`, `dotnetfx35setup.exe` | [The packages of the first versions](https://learn.microsoft.com/en-us/previous-versions/aspnet/a99txfy5%28v=vs.100%29), and the Download Center's pages [16614](https://www.microsoft.com/en-us/download/details.aspx?id=16614), [6041](https://www.microsoft.com/en-us/download/details.aspx?id=6041), [10217](https://www.microsoft.com/en-us/download/details.aspx?id=10217), [3005](https://www.microsoft.com/en-us/download/details.aspx?id=3005), [25150](https://www.microsoft.com/en-us/download/details.aspx?id=25150) and [22](https://www.microsoft.com/en-us/download/details.aspx?id=22) |
| .NET Framework 4 and later | `dotNetFx40_Full_setup.exe`, `dotNetFx40_Full_x86.exe`, `dotNetFx40_Full_x86_x64.exe`, `dotNetFx40_Full_x86_x64_SC.exe`, `dotNetFx40_Client_setup.exe`, `dotNetFx40_Client_x86.exe`, `dotNetFx40_Client_x86_x64.exe`, `dotNetFx45_Full_setup.exe`, `dotNetFx45_Full_x86_x64.exe`, `NDP#-KB#-Web.exe`, `NDP#-KB#-x86-x64-AllOS-ENU.exe`, `NDP#-x86-x64-AllOS-ENU.exe` | [The packages of version 4](https://learn.microsoft.com/en-us/previous-versions/dotnet/netframework-4.0/ee942965%28v=vs.100%29), [the deployment guide](https://learn.microsoft.com/en-us/dotnet/framework/deployment/deployment-guide-for-developers), [a web installer](https://www.microsoft.com/en-us/download/details.aspx?id=40773) and [the page of the repair tool](https://support.microsoft.com/en-us/topic/microsoft-net-framework-repair-tool-is-available-942a01e3-5b8b-7abb-c166-c34a2f4b612a), which names the packages up to 4.8 |
| .NET | `dotnet-runtime-#-win-x64.exe`, `dotnet-runtime-#-win-x86.exe`, `windowsdesktop-runtime-#-win-x64.exe`, `windowsdesktop-runtime-#-win-x86.exe` | [The release notes of 8.0.11](https://github.com/dotnet/core/blob/main/release-notes/8.0/8.0.11/8.0.11.md) |
| The Unreal Engine | `UEPrereqSetup_x64.exe`, `UE4PrereqSetup_x64.exe` (index), `UE3Redist.exe` (index) | [Unreal Game Sync troubleshooting](https://dev.epicgames.com/documentation/en-us/unreal-engine/unreal-game-sync-troubleshooting), the older page of the same subject, and Epic's page on the prerequisites of a game in its store |
| PhysX | `PhysX-#-SystemSoftware.exe`, `PhysX_#_SystemSoftware.exe` | NVIDIA's pages of [9.19.0218](https://www.nvidia.com/en-us/drivers/physx/physx-9-19-0218-driver/) and [9.23.1019](https://www.nvidia.com/en-us/drivers/physx/physx-9-23-1019-driver/) |
| Windows Media Format | `wmfdist#.exe` | [Software redistribution](https://learn.microsoft.com/en-us/windows/win32/wmformat/software-redistribution) |

### 14.3 Launchers on a web engine

For section 10.3, read by an agent of the stage on 2026-12-23:

- V8: [Pointer compression](https://chromium.googlesource.com/v8/v8.git/+/main/docs/heap/pointer-compression.md), [The V8 sandbox](https://v8.dev/blog/sandbox) and [JIT-less V8](https://v8.dev/blog/jitless). The sizes and what follows a refusal are in V8's public source under a BSD license: `src/sandbox/sandbox.cc`, `src/init/isolate-group.cc` and `include/v8-internal.h`. Nothing was copied from it.
- Chromium: [Process model and site isolation](https://chromium.googlesource.com/chromium/src/+/main/docs/process_model_and_site_isolation.md), [Sandbox](https://chromium.googlesource.com/chromium/src/+/main/docs/design/sandbox.md) and [GPU fallback](https://chromium.googlesource.com/chromium/src/+/refs/heads/main/content/browser/gpu/fallback.md).
- CEF: [General usage](https://chromiumembedded.github.io/cef/general_usage), [Sandbox setup](https://chromiumembedded.github.io/cef/sandbox_setup) and [Branches and building](https://chromiumembedded.github.io/cef/branches_and_building).
- Electron: [V8 memory cage](https://www.electronjs.org/blog/v8-memory-cage), [Process sandboxing](https://www.electronjs.org/docs/latest/tutorial/sandbox), [Command-line switches](https://www.electronjs.org/docs/latest/api/command-line-switches) and the [README](https://github.com/electron/electron/blob/main/README.md) for the version of Windows.
- Qt WebEngine: [Platform notes](https://doc.qt.io/qt-6/qtwebengine-platform-notes.html), [Debugging](https://doc-snapshots.qt.io/qtwebengine/qtwebengine-debugging.html), [Deploying](https://doc-snapshots.qt.io/qtwebengine/qtwebengine-deploying.html) and [Qt for Windows](https://doc.qt.io/qt-6/windows.html).

## Appendix A. The inventory

Every row of the four readers' tables, checked as section 3.1 says; section A.5 has the variables that came after them, and those that are gone since. **Class** and **Re-index** use the words of section 3.1. **Hot** marks state that a hot path reads (section 4.4). **Line** is the line at the pinned revision; a row whose symbol names a file in brackets lies in that file. The text is the reader's, shortened, or what this document decides where they differ.

### A.1 `ntdll.so`, first part

Files in `dlls/ntdll/unix/` of the Wine fork. The table of `unix_private.h` lists externs whose definitions lie in other files, some of them again under A.2.

**loader.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| pDbgUiRemoteBreakin | 106 | Per process | record |  | Points into the process's own PE ntdll mapping |
| pKiRaiseUserExceptionDispatcher | 107 | Per process | record |  | Rare path (invalid handle under a debugger) |
| pKiUserExceptionDispatcher | 108 | Per process | record | yes | Wrong value would run another process's code on the exception |
| pKiUserApcDispatcher | 109 | Per process | record | yes | Written :1642. Read signal_arm64.c:856 (call_user_apc_dispatcher) |
| pKiUserCallbackDispatcher | 110 | Per process | record | yes | Most frequent of the group |
| pKiUserEmulationDispatcher | 111 | Per process | record | yes | ARM64EC only. Written :1654. Read signal_arm64.c:367, 1634 |
| pLdrInitializeThunk | 112 | Per process | record | yes | Written :1644. Read signal_arm64.c:1934 (signal_start_thread frame) |
| pRtlUserThreadStart | 113 | Per process | record | yes | Written :1646. Read signal_arm64.c:1891 (thread start context) |
| p__wine_ctrl_routine | 114 | Per process | record |  | SIGINT handler is not installed in single-process mode (signal_arm64.c:1757-1766) |
| pLdrSystemDllInitBlock | 115 | Per process | record | yes | The block is writable PE data; |
| bin_dir | 121 | Shared | once |  | Install bin folder. Written init_paths:429, paneport_init_paths:2235 (NULL). Read exec_wineserver:548, paneport_server_library_path:2280 |
| dll_dir | 122 | Shared | once |  | Module-load path, not per call |
| ntdll_dir | 123 | Shared | once |  | Folder of ntdll's library, from dladdr |
| alt_build_dir | 124 | Shared | once |  | Written init_paths:424, paneport_init_paths:2234 (NULL) |
| dll_path_maxlen | 125 | Shared | once |  | Longest dll_paths entry. Written set_dll_path:345. Read 1207, 1393 |
| unix_folder | 128 | Shared | once |  | Framework layout: folder of Unix libraries |
| nls_folder | 129 | Shared | once |  | Written paneport_init_paths:2238 |
| home_dir | 131 | Shared | once |  | Written set_home_dir:389 |
| data_dir | 132 | Shared | once |  | Written init_paths:430, paneport_init_paths:2239 |
| build_dir | 133 | Shared | once |  | Written init_paths:421, paneport_init_paths:2233 (NULL) |
| config_dir | 134 | Shared | once |  | One prefix, one wineserver |
| wineloader | 135 | Shared | once |  | Written init_paths:423/431, paneport_init_paths:2241 |
| dll_paths | 136 | Shared | once |  | WINEDLLPATH list. Written set_dll_path:333-346. Read 1256-1271, 1427-1433, env.c:1046-1050 |
| system_dll_paths | 137 | Shared | once |  | Written set_system_dll_path:357-367 |
| user_name | 138 | Shared | once |  | Written set_home_dir:390 |
| main_module | 139 | Per process | record |  | peb->ImageBaseAddress already holds it |
| main_image_info | 140 | Per process | record | yes | Machine field decides WOW64 handling on every context call |
| current_teb_ptr | 1031 | Per process | record |  | No reader found in loader, signal_arm64, thread, server, process, virtual.c, signal_x86_64.c, sync.c |
| noexec | 492 | Shared | once |  | Never written; exec path only, unused in single-process mode |
| started | 567 | Shared | once |  | Unused in single-process mode (server is a library) |
| debug_flag | 569 | Shared | once |  | "-d" argument string for wineserver |
| path | 1760 | Shared | once |  | Read only. Runs per process |
| path | 1799 | Shared | once |  | Read only. Runs per process |

**loadorder.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| env_list | 49 | Shared | once |  | The entries of `WINEDLLOVERRIDES`, parsed once from the session's environment; the same for every process, as upstream's children inherit their parent's Unix environment (section 6) |
| std_key | 74 | Per process | record |  | A server handle: valid only in the process's own handle table |
| app_key | 75 | Per process | record |  | Same: a handle of one process |
| init_done | 76 | Needs change | once |  | Guards `env_list` and the two keys together, so each process parses and sorts `env_list` again (`loadorder.c:283-312`, 506); `env_list` gets a guard of its own, a `pthread_once`, and the keys stay per process (section 4.6) |
| main_exe_loaded | 77 | Per process | record |  | Must be FALSE again while the next main exe loads |

**env.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| pid | 67 | Per process | record |  | Moves into the record (section 4.5); a guest thread also finds it in `TEB->ClientId` |
| peb | 68 | Per process | record | yes | Moves into the record (section 4.5); a guest thread also finds it through `TEB->Peb` |
| wow_peb | 69 | Per process | record |  | Moves into the record with `peb` |
| uctable | 70 | Needs change | once | yes | Re-read and re-assigned (old block leaked) on every process start while other threads read |
| lctable | 70 | Needs change | once | yes | Lower-case table. Written init_environment:837 |
| startup_info_size | 71 | Per process | record |  | 0 selects build_initial_params (first process of a session); |
| is_prefix_bootstrap | 72 | Per process | record |  | Written env.c:1906, 1915, 2055 |
| session_id | 73 | Per process | record |  | Server value; PEB already holds it |
| main_argc | 77 | Per process | record |  | Written loader.c:2175, 2260; |
| main_argv | 78 | Per process | record |  | debug.c:218 takes the app name for WINEDEBUG filters from it, once |
| main_wargv | 79 | Per process | record |  | Written env.c:1969, 2137 |
| user_lcid | 81 | Needs change | record |  | Default is app-wide; a process that calls NtSetDefaultLocale would change all of them |
| system_lcid | 81 | Needs change | shared, lock |  | Machine-wide on Windows; the setter needs a lock or a rule |
| user_ui_language | 82 | Needs change | record |  | Written init_locale:818, NtSetDefaultUILanguage:2318 |
| nt_build_dir | 83 | Needs change | once |  | Same value each time; rewrite races with readers |
| nt_data_dir | 84 | Needs change | once |  | Written add_dynamic_environment:1039 |
| system_locale | 86 | Needs change | once |  | Rewritten by every init_locale |
| user_locale | 87 | Needs change | once |  | Written init_locale:738, 786 |
| unix_cp | 93 | Shared | once | yes | On Apple stays UTF-8, never written |
| nfc_table | 206 | Needs change | once | yes | Re-read and re-assigned per process (old table leaked) while other threads read |
| args | 1955 | Shared | once |  | Static const char *[] for start.exe fallback in build_initial_params |

**process.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| execute_flags | 76 | Per process | record |  | Bookkeeping only; not applied elsewhere in my files |
| process_error_mode | 78 | Per process | record |  | Written :1691. Read :1348 |
| process_cookie | 79 | Per process | record |  | Windows gives a random value per process, and `init_cpu_info` draws it at every start (`system.c:1765`); it moves into the record (section 4.6) |

**server.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| server_dir | 96 | Shared | once |  | Not reached in single-process mode |
| supported_machines_count | 98 | Needs change | once |  | Rewritten from every init_first_thread reply |
| supported_machines | 99 | Needs change | once | yes | Raw reply write while other threads read; |
| native_machine | 100 | Needs change | once | yes | Written :1772. Read thread.c:1080-1111, 1897-1956; process.c:1438; loader.c:518, 1521 |
| process_exiting | 101 | Per process | record |  | Never reset: a second process in the same host would exit on its first NtTerminateProcess. In single-process mode it no longer makes `mutex_lock` and `mutex_unlock` skip (section 10.1) |
| server_start_time | 103 | Needs change | once |  | Written :1754. Declared extern unix_private.h:239 |
| server_block_set | 105 | Needs change | once | yes | Rewritten per process: another thread can see the empty set between sigemptyset and the last sigaddset |
| fd_socket | 106 | Per process | record | yes | Used by every thread of the process, never by the server thread |
| initial_cwd | 107 | Shared | n/a |  | Set only by `setup_config_dir` inside `server_connect` (`server.c:1431`), which single-process mode does not run, so it stays -1; no record field is needed |
| server_pid | 108 | Shared | once |  | Always -1 in single-process mode |
| fd_cache_mutex | 109 | Per process | record | yes | NtClose holds it across a close_handle server call (:2017-2031) |
| fd_cache | 1079 | Per process | record | yes | Handle values are per server process, so the cache must be too |
| fd_cache_initial_block | 1080 | Per process | record | yes | Static storage: needs one block per process |
| have_pipe2 | 1307 | Shared | once | yes | server_pipe: "pipe2 works" probe flag. Not in the iOS build since (A.5) |

**thread.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| nb_threads | 86 | Per process | record | yes | Reaching 0 ends the process (abort_process / exit_process); the record's own count of threads, lowered in `pthread_exit_wrapper`, is what wakes the reaper (section 10.1) |
| prev_data | 1528 | Per process | record | yes | Across processes it frees another process's thread data |
| once | 2065 | Shared | once |  | Non-atomic `once++`, harmless |
| once | 2095 | Shared | once |  | Same, Linux: cross-process thread naming |
| once | 2117 | Shared | once |  | Same, Apple: cross-process thread naming |
| once | 2124 | Shared | once |  | Same, Apple: other thread's name |
| once | 2154 | Shared | once |  | Same, FreeBSD |
| once | 2163 | Shared | once |  | Same, other platforms |

**signal_arm64.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| paneport_usr2_previous | 1513 | Needs change | once | yes | signal_init_process runs once per process (server_init_process_done:1821) |

**paneport.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| paneport_mode | 80 | Shared | once | yes | Single-process flag. Written session_start:2002. Read everywhere |
| paneport_server_socket | 81 | Per process | record |  | A single mailbox between launcher and first thread: needs to travel with the thread's start argument |
| paneport_umask | 82 | Shared | once |  | umask() is host state; read by setting it (2031-2032) |
| bridge | 84 | Shared | once | yes | Host bridge pointer. Written session_start:2001. Read paneport_log, paneport_init_thread:630 (mark_thread), paneport_exit_thread:640, paneport_tier_map:397, paneport_available_memory:363 .. |
| paneport_mutex | 85 | Shared | shared, lock |  | Guards session_started, process_launched |
| session_started | 86 | Shared | once |  | Written session_start:2000 |
| process_launched | 87 | Per process | table |  | A second launch is refused at :2114-2118 |
| server_library | 88 | Shared | once |  | dlopen handle of the wineserver library |
| server_lib_connect | 89 | Shared | once |  | Entry point. Written :2058. Used launch:2141 |
| server_lib_stop | 90 | Shared | once |  | Written :2064. Used session_stop:2094 |
| server_lib_terminate | 91 | Shared | once |  | Written :2059. Used terminate:2179 |
| process_handle | 93 | Per process | table |  | Host API threads read it |
| process_id | 94 | Per process | table |  | Windows id. Written paneport_process_started:1130. Read server_process_ended:549 (server thread), terminate:2179 (host thread) |
| process_state | 95 | Per process | table |  | Lock-free via Interlocked |
| process_exit_code | 96 | Per process | table |  | Written server_process_ended:555 |
| std_fds | 97 | Per process | record |  | Carry in the launch record to the first thread |
| program_path | 98 | Per process | record |  | Never freed. make_program_path also writes the `d:` link in config_dir/dosdevices (:1895-1896): prefix-wide |
| paneport_physical_memory | 305 | Shared | once |  | Reported physical memory |
| last_available_memory | 309 | Shared | shared |  | Last available-memory value |
| tier_commits | 315 | Shared | shared | yes | Logged when "the process" ends (server_process_ended:551): app-wide totals under one process's end |
| tier_bytes | 316 | Shared | shared | yes | Same |
| tier_refused | 317 | Shared | shared | yes | Same |
| tier_off | 318 | Shared | shared | yes | Same |
| logged | 365 | Shared | once |  | Local static: once-only warning in paneport_available_memory |
| paneport_boundary_timeouts | 504 | Shared | shared |  | Atomic counter. Written paneport_interrupt_thread:864. Read server_process_ended:552-554 |
| paneport_threads | 595 | Shared | table | yes | Keyed by Unix tid; 4096 slots for all processes together. See section 4 |
| logged (`paneport_set_thread_class`) | 1231 | Shared | once |  | At `1667b66` (S6.6.4). Local static: which classes a line of the log has named, for all processes together |

**debug.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| initial_info | 59 | Shared | thread | yes | Several host threads share it: racy already today |
| default_flags | 60 | Shared | once |  | Read when a channel is first used; |
| nb_debug_options | 61 | Shared | once |  | The -1 test makes later processes skip WINEDEBUG parsing: they inherit the first process's filters |
| options_size | 62 | Shared | once |  | Written add_option:113 |
| debug_options | 63 | Needs change | once |  | Parsed once from the session's `WINEDEBUG` and kept; each process copies it into its own PEB's page, and `dbg_init` no longer frees the first copy (`debug.c:359-370`) |

**syscall.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| KeServiceDescriptorTable | 246 | Shared | once | yes | Same function pointers from one Mach-O each time |
| syscall_args | 239 | Shared | once | yes | Argument sizes per call. Never written |
| ntsyscall_names | 251 | Shared | once |  | Names, for trace only. Never written |
| syscall_names | 258 | Shared | once |  | Written ntdll_add_syscall_debug_info:263 |
| usercall_names | 259 | Shared | once |  | Written :264. Read trace_usercall:310 |

**unix_private.h**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| keyed_event | 237 | Per process | record | yes | A server handle of one process |
| inproc_device_fd | 238 | Per process | record | yes | Defined sync.c:78. Written server.c:1758 per process |
| thread_data_key | 142 | Shared | once | yes | pthread key, defined virtual.c:184 |
| user_shared_data | 242 | Shared | once | yes | One map for all pseudo-processes is unlikely to be right |
| cpu_count | 61 | Shared | once |  | system.c:313 |
| user_space_wow_limit | 84 | Per process | record |  | Extern; its row at the definition, `virtual.c:215`, says why |

### A.2 `ntdll.so`, second part

Files in `dlls/ntdll/unix/` of the Wine fork.

**virtual.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| builtin_modules | 134 | Needs change | shared, lock |  | Keyed by module address, no owner |
| views_tree | 182 | Needs change | shared, lock | yes | struct file_view (136-142) has no owner field |
| virtual_mutex | 183 | Shared | shared, lock | yes | One lock for one address space |
| thread_data_key | 184 | Shared | thread | yes | Key is shared, value is per thread |
| host_page_size | 191 | Shared | once | yes | Only under __aarch64__ (a const on other targets, 194) |
| host_page_mask | 192 | Shared | once | yes | Same, mask form; written 4906 |
| dos_space_start | 199 | Shared | once |  | Only a 32-bit process uses it; |
| address_space_start | 200 | Per process | record | yes | Depends on the main image's machine |
| address_space_limit | 202 (206) | Shared | once | yes | Top of the whole address space; |
| user_space_limit | 203 (207) | Shared | once | yes | Written only for non-64-bit main images, and in a _WIN64 build it is rewritten to the same value |
| working_set_limit | 204 (208) | Shared | once |  | Same value every time in a 64-bit build |
| host_addr_space_limit | 211 | Shared | once | yes | Top of the host's address space (the session's limit with a session, 3506); |
| arm64ec_view | 213 | Needs change | shared | yes | One map for the one address space is right |
| user_space_wow_limit | 215 | Per process | record | yes | Extern in unix_private.h 84 |
| user_shared_data | 222 (224) | Needs change | once | yes | The pointer is re-picked by every virtual_alloc_first_thread_data call |
| teb_block | 228 | Per process | record |  | New process overwrites it |
| next_free_teb | 229 | Per process | record |  | Slot size teb_block_size differs between WoW and non-WoW processes; |
| teb_block_pos | 230 | Per process | record |  | Next unused slot in the block, set 5427 and 5481, decremented 5483 |
| teb_block_size | 231 | Per process | record |  | Size of one TEB slot; written 5416-5418 (depends on is_wow64() of the main image) |
| teb_list | 232 | Per process | record |  | Today one list holds every process's threads, so TlsFree in one process zeroes the slot in all processes |
| pages_vprot_size | 246 | Shared | once | yes | Number of second-level tables; |
| pages_vprot | 247 (249) | Shared | shared, lock | yes | Indexed by address, so it partitions itself across processes |
| use_kernel_writewatch | 252 | Shared | once | yes | Linux userfaultfd only; 0 on iOS. Version at 532 is a stub |
| uffd_fd | 254 | Shared | once |  | userfaultfd descriptor; opened 400 |
| pagemap_fd | 254 | Shared | once |  | Linux only (USE_UFFD_WRITEWATCH) |
| view_block_start | 257 | Shared | shared, lock | yes | Bump pointer in the current block of file_view structs; |
| view_block_end | 257 | Shared | shared, lock | yes | End of the block; written 2094 and 4983 |
| next_free_view | 257 | Shared | shared, lock | yes | Free list of view structs; |
| force_exec_prot | 259 | Per process | record | yes | The setter loops over every view of every process (6439-6445) |
| enable_write_exceptions | 260 | Per process | record | yes | The setter loops over every view (6462-6464) |
| mem_areas | 262 | Shared | shared, lock | yes | Describes the one address space |
| mem_areas_size | 264 | Shared | shared, lock | yes | Capacity of mem_areas |
| mem_areas_count | 265 | Shared | shared, lock | yes | Entries of mem_areas |
| states | 387 | Shared | once |  | Local table of state names in a debug dump |
| buffer | 1096 | Shared | shared |  | Debug output only; not thread safe |
| jit_pool | 1508 | Needs change | shared, lock | yes | State bytes carry no owner |
| jit_pool_count | 1509 | Shared | once | yes | Number of regions, 0 without a pool; |
| jit_pool_code_regions | 1510 | Shared | once | yes | Number of regions serving generated code; |
| jit_pool_image_regions | 1512 | Shared | once |  | Number of regions kept for images; |
| jit_image_slots | 1514 | Needs change | shared, lock |  | Never freed, no owner. See question 1 |
| jit_image_slot_count | 1515 | Needs change | shared, lock |  | Number of slots; incremented 1987 |
| jit_image_slot_capacity | 1516 | Shared | shared, lock |  | Allocated slots; grows by 64 (1958-1963) |
| jit_pool_stats | 1517 | Needs change | shared, lock | yes | One set of counters and one code_limit for the app |
| jit_pool_icache_flushes | 1526 (at `6c7ab56`) | Shared | shared | yes | Calls of NtFlushInstructionCache that invalidated the instruction cache for some memory. Atomic, with no lock, since FEX flushes for every block; the pool's line reports one count for the app, which is what it should report |
| jit_pool_icache_flush_bytes | 1527 (at `6c7ab56`) | Shared | shared | yes | The bytes that those calls covered. Atomic, as the count is |
| session_ranges | 3310 | Shared | once |  | Ranges the session reserved (up to 32); |
| session_range_count | 3311 | Shared | once |  | Number of ranges |
| session_address_limit | 3312 | Shared | once |  | Guard at 3361 refuses a second call |
| lost_code_watches | 2779 (at `16aba4d`) | Per process | record |  | The host pages whose watch a write of the Unix side ended, up to 32, after which the translator is told to drop everything; guarded by `virtual_mutex`. A translator takes them all with `__wine_get_lost_code_watch`, so they must be its own process's |
| lost_code_watch_count | 2780 (at `16aba4d`) | Per process | record | yes | Entries of lost_code_watches. `__wine_watch_code` with a size of 0 gives its address to the translator, which reads it without the lock before each translation and each time native code enters translated code; in the record the address must be the calling process's own and stay valid for the process's life |
| session_address_stats | 3313 | Shared | once |  | Counters of the window; written 3382, 3429-3430, 3448-3450; read 3470 |
| ldt_copy | 5581 | Not built | n/a |  | x86 only, not built for ARM64 |
| ldt_bitmap | 5583 | Not built | n/a |  | x86 only, not built for ARM64 |
| pagemap_fd | 7313 | Shared | once |  | Open fails on iOS; unlocked lazy init. A different variable from the one at 254 |
| once | 8292 | Shared | once |  | FIXME flag in prefetch_memory |
| once | 8578 (at `6c7ab56`) | Shared | once |  | FIXME flag in NtFlushInstructionCache (other process), in the branch for Apple silicon, which the iOS build compiles |
| once | 8588 (at `6c7ab56`; 8394 at `2459c119`) | Not built | n/a |  | FIXME flag in NtFlushInstructionCache (other process), in the HAVE___CLEAR_CACHE branch. The iOS build has no HAVE___CLEAR_CACHE, and the Apple branch comes first on Apple silicon |
| once | 8594 (at `6c7ab56`; 8398 at `2459c119`) | Not built | n/a |  | FIXME flag in NtFlushInstructionCache (no clear-cache), which an aarch64 build can no longer reach: it fails to compile with `#error`. The flag that the iOS build did reach is the reason for the change |
| p_thread_get_register_pointer_values | 8407 | Shared | once |  | dlsym result for NtFlushProcessWriteBuffers; |
| tgrpvs_init_once | 8408 | Shared | once |  | pthread_once of that lookup |
| membarrier_init_once | 8451 | Shared | once |  | pthread_once for membarrier registration |
| once | 8481 | Shared | once |  | FIXME flag for the stub NtFlushProcessWriteBuffers |

**file.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| ignored_files | 203 | Needs change | once | yes | `init_files` runs at every start (`loader.c:1931-1932`) and appends again, and `ignore_file` asserts below `MAX_IGNORED_FILES`, 4 (`file.c:183`, 276), so the second process aborts today; it runs once per session (section 4.6) |
| ignored_files_count | 204 | Needs change | once | yes | Number of entries, incremented at 281; see `ignored_files` |
| dir_data_cache | 249 | Per process | record | yes | The entry numbers and the freed-entry list come from a per-process table on the server side; |
| dir_data_cache_size | 250 | Per process | record | yes | Capacity; grown 2553-2561 |
| show_dot_files | 252 | Shared | once | yes | Same for all processes of one prefix |
| start_umask | 253 | Shared | once |  | Umask at start; from paneport_umask in paneport mode (2995), else umask() 2998-2999; read 1466 |
| dir_mutex | 263 | Per process | record | yes | Guards the host's current folder around a listing today; once S8.1.3 lists without `fchdir`, only the process's own cache (section 6) |
| entry | 692 | Shared | shared, lock |  | Android only; guarded by mnt_mutex |
| buf | 693 | Shared | shared, lock |  | Static line buffer of getmntent_replacement |
| mnt_mutex | 733 | Shared | shared, lock |  | Lock for getmntent / getfsstat use; |
| warned | 814 | Shared | once |  | FIXME flag in get_device_mount_point (platforms without support) |
| fs_cache_mutex | 820 | Shared | shared, lock | yes | Lock of the filesystem case-sensitivity cache |
| fs_cache | 834 | Shared | shared, lock | yes | Facts about volumes. Not static (extern linkage) |
| once | 865 | Shared | once |  | Out-of-space warning flag in add_fs_cache |
| once | 1366 | Shared | once |  | FIXME flag in get_file_attributes xattr |
| cache_mutex | 2015 | Shared | shared, lock | yes | Lock of the drive identity cache in get_drives_info |
| cache | 2016 | Shared | shared, lock | yes | Identities of drives a: to z:, refreshed once per second (2023-2050) from config_dir |
| last_update | 2017 | Shared | shared, lock | yes | Time of last refresh |
| nb_drives | 2018 | Shared | shared, lock | yes | Count of drives found |
| windir | 2844 | Shared | once |  | 32-bit builds with old WoW64 only (2985) |
| sysdir | 2844 | Shared | once |  | Identity of system32; written 2895-2896, read 2939 |
| showdotfilesW | 3004 | Shared | once |  | Static non-const wide name of the registry value |
| diskutil | 4270 | Shared | once |  | argv string, non-const only to fit the exec call (Apple) |
| unmount | 4271 | Shared | once |  | argv string |
| umount | 4274 | Shared | once |  | argv string (non-Apple) |
| once | 4437 | Shared | once |  | Error message flag, too many open files |
| fileio_freelist | 5266 | Shared | shared | yes | Records hold no process data once released |
| warn | 6694 | Shared | once |  | FIXME flag in NtLockFile |
| warned | 7096 | Shared | once |  | FIXME flag for device info |

**lookup_cache.c** (new with S6.6.1; the line is that of the revision `5689fac3`)

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| lookup_cache_table | 122 | Shared | shared, lock | yes | `static struct lookup_cache lookup_cache_table`, the one variable of the file and not exported: the table of the listings of folders that `find_file_in_dir` uses to find a name by another case, about 6 KB. It holds `pthread_mutex_t mutex`, `pthread_once_t once`, `BOOL enabled`, `ULONGLONG tick`, `size_t bytes` and `struct lookup_slot slots[64]` (a slot is about 90 bytes: the folder's version, its counts of misses, the flags `building` and `answered`, `need`, the listing and the last use). `mutex` (`lookup_cache_table.mutex`) guards every field but `enabled`, and is taken with `mutex_lock` and `mutex_unlock` of `unix_private.h`; it is never held across a system call, a read of a folder or an allocation. `enabled` is written once, inside `pthread_once` (`lookup_cache_table.once`, `init_cache`, which reads `PANEPORT_LOOKUP_CACHE` from the session's environment), and read after it. Keyed by the folder's device and inode, so one listing is right for every pseudo-process. The initializer of the mutex is not all zeros on Apple systems, so the symbol sits in `__DATA,__data` there, and in `.bss` on Linux; the check reads both. No other symbol of `ntdll.so` has this name |

**sync.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| keyed_event | 77 | Per process | record | yes | A handle value is only valid in its own process |
| inproc_device_fd | 78 | Per process | record | yes | Linux ntsync only; always -1 on iOS, where all inproc calls return STATUS_NOT_IMPLEMENTED |
| timebase | 93 | Shared | once | yes | Mach timebase, filled on first use (95) |
| inproc_sync_cache | 548 | Per process | record | yes | Indexed by handle value (551-556), and handle values repeat across processes |
| inproc_sync_cache_initial_block | 549 | Per process | record | yes | First block of that cache, static |
| clock_id | 2489 | Shared | once | yes | Clock chosen on first NtQuerySystemTime (2491-2502) |
| has_request | 2554 | Per process | record |  | Comment at 2566 says "this process" |
| tid_alert_blocks | 3416 | Shared | shared | yes | Server thread ids are unique across processes, so the index does not collide |

**system.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| cpu_count | 313 | Shared | once |  | Extern. Same value every time |
| cpu_name | 315 | Shared | once |  | CPU brand text; written 706-707 |
| cpu_vendor | 316 | Shared | once |  | CPU vendor text; written 438-440 and 716-727 |
| cpu_level | 317 | Shared | once |  | CPU family; written 444 and 711 |
| cpu_revision | 317 | Shared | once |  | CPU revision; written 445 and 712 |
| cpu_id | 318 | Shared | once |  | CPUID signature; written 443 and 713 |
| cpu_features_bitmap | 319 | Shared | once |  | Feature bits; used by init_shared_data_cpuinfo 555 and 768 |
| performance_cores | 320 | Shared | once |  | Built inside the pthread_once at 1659 |
| performance_cores_capacity | 321 | Shared | once |  | Capacity of that array |
| logical_proc_info | 322 | Shared | once |  | Logical processor records, built once by init_logical_proc_info 1661-1684 |
| logical_proc_info_len | 323 | Shared | once |  | Length of those records |
| logical_proc_info_alloc_len | 323 | Shared | once |  | Allocated length |
| logical_proc_info_ex | 324 | Shared | once |  | Extended records |
| logical_proc_info_ex_size | 325 | Shared | once |  | Size of the extended records |
| logical_proc_info_ex_alloc_size | 325 | Shared | once |  | Allocated size |
| numa_info | 326 | Shared | once |  | NUMA information; written 1694-1706 |
| system_cpu_mask | 327 | Shared | once |  | Mask of usable CPUs; read 1644 and 1704 |
| timezone_mutex | 329 | Shared | shared, lock |  | Does not cover other host threads that call localtime |
| tsc_from_jiffies | 1632 | Shared | once |  | Per-CPU TSC factor from sysfs |
| logical_proc_init_once | 1659 | Shared | once |  | pthread_once for the processor tables; |
| vendor | 2491 | Shared | once |  | Local of create_smbios_data (Linux variant, 2489) |
| product | 2492 | Shared | once |  | SMBIOS product text pointer |
| version | 2493 | Shared | once |  | SMBIOS version text pointer |
| serial | 2494 | Shared | once |  | SMBIOS serial text pointer |
| smbios_data | 2534 | Shared | once |  | Cached SMBIOS table; set by compare-and-swap 2540-2544 |
| clockrate_name | 2580 | Shared | once |  | sysctl name vector for the clock rate, read only |
| idle | 2606 | Shared | shared |  | Used only where the host gives no idle time; |
| once | 2771 | Shared | once |  | FIXME flag, idle cycle times |
| cached_tzi | 3113 | Shared | shared, lock |  | Guarded by timezone_mutex |
| current_year | 3114 | Shared | shared, lock |  | Year the cache is valid for; |
| current_bias | 3114 | Shared | shared, lock |  | Bias the cache is valid for; |
| fixme_written | 3408 | Shared | once |  | FIXME flag |
| clockrate_name | 3527 | Shared | once |  | Second copy in the processor performance code |
| i | 3556 | Shared | shared |  | Counter that makes fake processor times change |
| fake_modules | 3585 | Shared | once |  | Non-const array of string constants |
| fake_modules | 3941 | Shared | once |  | Second such table |
| current | 4877 | Per process | record |  | A stub. The state is what the app asked for |

**socket.c, registry.c, security.c, serial.c, tape.c, alpc.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| once | 2162 | Shared | once |  | FIXME flag (socket.c) |
| once | 2192 | Shared | once |  | FIXME flag (socket.c) |
| once | 2379 | Shared | once |  | FIXME flag (socket.c) |
| once | 2409 | Shared | once |  | FIXME flag (socket.c) |

### A.3 `win32u.so`

Files in `dlls/win32u/` of the Wine fork. Only `main.c` is the PE side; every other file is in `win32u.so`. A family of objects that one macro defines is one row.

**class.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| system_info | 38 | Shared | once |  | Basic system info; written once in init_user (324); read for AllocationGranularity (dc.c:103, dib.c:1545, winstation.c:115) |
| builtin_classes | 65 | Per process | record |  | `if (descr->atom) return` (1084) makes a second process skip registering its classes |
| winproc_array | 171 | Per process | record | yes | Holds PE addresses of this process's user32 and app code |
| winproc_used | 172 | Per process | record | yes | Count of used winproc slots; |
| winproc_lock | 173 | Per process | record |  | Mutex guarding winproc allocation (220-237) |
| class_list | 175 | Per process | record |  | Window creation and class queries only |
| user32_module | 177 | Per process | record |  | Overwritten by a second process today |
| init_once (NtUserInitializeClientPfnArrays) | 342 | Needs change | once |  | Must split into once-per-app and once-per-process steps |
| init_once (register_builtin_classes) | 1115 | Per process | record |  | Builtin classes must be registered by every process |

**clipboard.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| clipboard_mutex | 43 | Per process | record |  | Guards the two format lists (184, 240, 570, 597, 640) |
| cached_formats | 53 | Per process | record |  | Holds this process's GDI handles |
| formats_to_free | 54 | Per process | record |  | Formats queued to free after EmptyClipboard (250, 678) |

**cursoricon.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| icon_cache | 64 | Per process | record |  | Entries are client objects of this process, keyed by its module |
| has_set_cursor | 66 | Per process | record | yes | Set to 1 by NtUserSetCursor (126); |

**d3dkmt.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| d3dkmt_lock | 184 | Needs change | shared, lock |  | Table becomes per process; |
| d3dkmt_vidpn_sources | 185 | Needs change | shared, lock |  | Needs a process tag so owners are released when a process ends |
| objects | 187 | Per process | record |  | Local handles are per process in Windows |
| objects_end | 187 | Per process | record |  | End of the table; set 209, 227 |
| objects_next | 187 | Per process | record |  | Next-free hint; set 210, 228, 249 |
| d3dkmt_vulkan_instance | 598 | Shared | once |  | Built, dormant (Vulkan unavailable) |
| once | 614 | Shared | once |  | pthread_once guard for the instance (615) |

**dc.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| dc_attr_lock | 45 | Per process | record |  | Guards the DC_ATTR pool (92, 137) |
| dc_attr_buckets | 55 | Per process | record |  | DC create/delete only. Memory is in the shared address space; process teardown must free only its own buckets |

**dce.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| dce_list | 48 | Per process | record | yes | Entries own HDCs of this process's GDI table |
| window_surfaces | 52 | Needs change | shared, lock | yes | Needs an owner tag; a flush from one process's thread touches the other's surfaces |
| surfaces_lock | 53 | Shared | shared, lock | yes | Guards window_surfaces (745, 762) |
| dummy_surface | 85 | Shared | shared | yes | Placeholder surface for windows that are never painted; |
| header | 540 | Shared | once |  | Local static 1x1 BITMAPINFOHEADER for the dummy surface lock |
| dummy_data | 542 | Shared | shared |  | Writes by several processes are harmless |
| last_idle | 758 | Shared | shared, lock | yes | Tick of last idle flush; written 764 under lock |
| locked_hwnd | 2016 | Shared | shared |  | System-wide in Windows (one per desktop) |

**defwnd.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| f10_key | 41 | Per process | thread | yes | Per thread in meaning; a shared copy mixes key sequences of two processes |
| menu_sys_key | 42 | Per process | thread | yes | Same tracking, Alt flag (2619, 2759-2793) |
| mesh | 1173 | Shared | once |  | Local static triangle index list for the caption gradient; |
| virtual_rect | 3054 | Shared | shared |  | Runs on whichever thread owns the desktop window |

**driver.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| null_user_driver | 44 | Shared | once |  | Function table of the null driver; |
| driver_load_error | 45 | Shared | shared |  | Error text for failed driver load; |
| warned | 766 | Shared | shared |  | Warn-once counter in nodrv_CreateWindow (771) |
| user_driver | 1385 | Shared | once | yes | Loaded by the first process through KeUserModeCallback(NtUserLoadDriver) (990, 1046); |

**font.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| wine_fonts_key | 49 | Per process | record |  | NT handle, valid only in the process that opened it |
| wine_fonts_cache_key | 50 | Per process | record |  | Set by each process that loads fonts |
| hkcu_key | 51 | Per process | record |  | Process 2 would use process 1's handle value |
| font_funcs | 97 | Shared | once | yes | NULL only when the backend fails to start; |
| font_smoothing | 194 | Shared | once | yes | Smoothing mode from registry, written 4750-4752 in init_font_options; |
| subpixel_orientation | 195 | Shared | once | yes | Subpixel order, written 4740-4743; |
| antialias_fakes | 196 | Shared | once | yes | Antialias fake bold/italic flag, written 4729; |
| font_gamma_ramp | 197 | Shared | once | yes | DC_ATTR clients hold a pointer into win32u.so; |
| utf8_cp | 202 | Shared | once |  | UTF-8 code page table (3048); |
| oem_cp | 203 | Per process | record |  | OEM code page from PEB OemCodePageData (3053-3056); |
| ansi_cp | 204 | Per process | record | yes | Exported to other files (ntuser) |
| ff_roman_default | 330 | Shared | once |  | Default family name, set 1051 |
| ff_modern_default | 331 | Shared | once |  | Same, 1052 |
| ff_swiss_default | 332 | Shared | once |  | Same, 1053 |
| font_lock | 463 | Shared | shared, lock | yes | Mutex over font lists, trees, cache (1079, 2888, 3455, 3839...) |
| font_subst_list | 680 | Shared | once |  | Built, empty at run time |
| family_name_tree | 811 | Shared | shared, lock |  | Built, empty at run time |
| family_second_name_tree | 812 | Shared | shared, lock |  | By second name (835, 861) |
| face_full_name_tree | 813 | Shared | shared, lock |  | Faces by full name (1162, 1175, 868) |
| font_links | 1452 | Shared | once |  | Font link chains (1458-1501) |
| default_system_link | 1929 | Shared | once |  | Static table of default link names (2994-2996); |
| font_handles | 2329 | Needs change | shared, lock | yes | One table for all processes; |
| next_free | 2330 | Needs change | shared, lock |  | Free list head of font_handles (2359, 2381) |
| next_unused | 2331 | Needs change | shared, lock |  | High-water mark of font_handles (2363) |
| feature_tag | 2619 | Shared | once |  | Local static array of two GSUB tag strings; |
| gdi_font_list | 2810 | Shared | shared, lock |  | Sharing fonts between processes is fine; |
| unused_gdi_font_list | 2811 | Shared | shared, lock |  | Fonts with refcount 0 kept for reuse (2891) |
| unused_font_count | 2812 | Shared | shared, lock |  | Count for the above (2874, 2892) |
| cache_num | 2852 | Shared | shared, lock |  | Local static counter of cache entries (2854) |
| tables | 3525 | Needs change | shared, lock |  | Views are mapped for the calling process; |
| locale_table | 3548 | Needs change | once |  | View mapping must outlive the first process |
| lcids_index | 3549 | Needs change | once |  | Pointer into the same view (3581) |
| header | 3558 | Needs change | once |  | Local static pointer to the mapped NLS file, set with compare-exchange (3577); |
| associated_charset | 4964 | Shared | once |  | Lazily read registry flag (4966-4974) |
| quietfixme | 5813 | Shared | shared |  | Local static int to print a FIXME once |
| wine_font_mutexW | 6737 | Shared | once |  | Never written; the mutex handle is local (6762) |

**freetype.c (built with the static FreeType of [fonts.md](fonts.md); what only `dlopen` or fontconfig needs is not)**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| library | 84 | Shared | shared, lock |  | FT_Library, made once; its faces are opened, used and closed under font_lock |
| FT_Version | 91 | Shared | once |  | FreeType version triple, written as the backend starts |
| FT_SimpleVersion | 92 | Shared | once |  | Packed version number, written as the backend starts |
| ft_handle | 98 | Not built | once |  | dlopen handle of libfreetype, which the static build does not have |
| mappings_list | 238 | Shared | shared, lock |  | The mapped font files, one mapping for all processes that use a file, under font_lock |
| default_aa_flags | 240 | Shared | once |  | Default AA flags, written by fontconfig only, so never in the static build |
| system_lcid | 241 | Shared | once |  | System LCID for face names, written as the backend starts |
| enabled (is_hinting_enabled) | 299 | Not built | once |  | Local static lazy flag |
| enabled (is_subpixel_rendering_enabled) | 311 | Shared | once |  | Local static lazy flag |
| fontconfig_enabled | 1159 | Not built | once |  | Fontconfig present flag (1291) |
| pattern_serif | 1160 | Not built | once |  | Fontconfig pattern |
| pattern_fixed | 1161 | Not built | once |  | Fontconfig pattern |
| pattern_sans | 1162 | Not built | once |  | Fontconfig pattern |

**gdiobj.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| gdi_shared | 47 | Per process | record | yes | Second process would have no table and a NULL PEB field |
| next_free | 48 | Per process | record |  | Free list head of the table (726, 771) |
| next_unused | 49 | Per process | record |  | High-water mark (571, 699, 730) |
| debug_count | 50 | Shared | shared |  | Trace counter (749, 768) |
| gdi_lock | 90 | Per process | record | yes | Re-initialising a held lock is a bug if gdi_init ran again |

**imm.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| thread_data_list | 63 | Per process | record |  | Per-thread IME data of this process's threads (264); |
| imm_mutex | 64 | Per process | record |  | Guards lists (263, 347, 383, 482, 565, 678) |
| ime_updates | 65 | Needs change | shared, lock |  | Keys are global; entries need an owner tag so a dead process's updates are dropped |
| disable_ime | 66 | Per process | record |  | Process-wide IME disable (345); |
| ime_update_count | 444 | Shared | shared, lock |  | Local static counter for update ids (483) |

**input.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| clipping_cursor | 410 | Shared | shared |  | Only compared with the per-thread flag |
| enable_mouse_in_pointer | 411 | Per process | record | yes | One-shot -1/0/1 state of EnableMouseInPointer (2749); |
| last_frame | 412 | Shared | shared | yes | Pointer frame id counter (3007) |
| grab_pointer | 422 | Needs change | once |  | Comes from the first process's AppDefaults key |
| grab_fullscreen | 423 | Needs change | once |  | Option "GrabFullscreen" (sysparams.c:6083); |
| caret | 2375 | Per process | record |  | Caret bitmap (HBITMAP) and blink time (2393) |

**main.c (PE side)**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| __wine_syscall_dispatcher | 33 | Per process | record | yes | PE image data, already one copy per Windows process; |
| dummy | 2587 | Shared | once |  | Forced import pointer; never changes |

**menu.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| top_popup | 154 | Per process | thread |  | Windows allows one tracked menu per desktop |
| top_popup_hmenu | 155 | Per process | thread |  | Its menu handle (3126, 3195, 4396) |
| exit_menu | 158 | Per process | thread |  | Flag set by EndMenu (4685) and the loop (4140-4399) |
| menucharsize | 160 | Per process | record |  | Depends on the process's DC and DPI |
| od_item_height | 161 | Per process | record |  | Default owner-draw item height (2031) |
| menu_font | 1913 | Per process | record |  | Cached HFONT, written with compare-exchange (1932) |
| menu_font_bold | 1913 | Per process | record |  | Cached bold HFONT |
| arrow_bitmap | 1946 | Per process | record |  | Cached HBITMAP (1949); read 2021, 2247, 2407 |
| sys_menu_bmp | 2285 | Per process | record |  | Cached HBITMAP of the close button (2288) |

**message.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| user_shared_data | 55 / 57 | Shared | once | yes | Never written here. iOS most likely uses the extern (comment at 51-54) |
| clk_msg | 2609 | Per process | thread | yes | Per input thread in meaning |

**palette.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| SystemPaletteUse | 58 | Shared | shared |  | Static/non-static system palette mode (310); |
| hPrimaryPalette | 60 | Per process | record |  | Primary palette handle (537); |
| hLastRealizedPalette | 61 | Per process | record |  | Last realised palette handle (484, 563) |

**rawinput.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| registered_devices | 64 | Per process | record |  | Server copy is already keyed by process (731) |
| registered_device_count | 65 | Per process | record |  | Its count |
| devices | 66 | Per process | record |  | NT handles are per process |
| rawinput_mutex | 67 | Per process | record |  | Guards both (346, 400, 577, 698, 763) |
| last_check | 287 | Per process | record |  | Local static tick of last device refresh (293) |

**scroll.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| g_tracking_info | 67 | Per process | thread | yes | Scrollbar tracking state (605-744); |
| scroll_moving_thumb | 70 | Per process | thread | yes | Moving-thumb flag (326, 720-722) |
| scroll_timer_running | 73 | Per process | thread |  | Scroll repeat timer flag (520-530) |
| prev_pt | 545 | Per process | thread |  | Local static point of the tracking loop (577-678) |
| track_thumb_pos | 547 | Per process | thread |  | Local static thumb start (609, 717) |
| last_click_pos | 549 | Per process | thread |  | Local static click position (607, 734) |
| last_mouse_pos | 551 | Per process | thread |  | Local static mouse position (608, 742) |

**spy.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| spy_exclude | 2012 | Shared | once |  | Read on every message only with the +message trace channel |

**syscall.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| zero_bits | 37 | Shared | once |  | Address-bits mask for allocations; |
| syscalls | 143 | Shared | once |  | Never written after build |
| arguments | 150 | Shared | once |  | Argument-size table for the same (184) |
| syscall_names | 157 | Shared | once |  | Debug names (185) |
| usercall_names | 164 | Shared | once |  | Debug names of user32 callbacks (185) |
| user_thread_info_key | 171 | Needs change | once | yes | Created inside __wine_unix_lib_init (173); |

**sysparams.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| dpi_context | 45 | Per process | record | yes | First process to set it wins for everyone today; |
| video_key | 47 | Per process | record |  | HKEY of DEVICEMAP\VIDEO (892, 2596) |
| enum_key | 47 | Per process | record |  | HKEY of Enum (695, 890, 1757, 2594) |
| control_key | 47 | Per process | record |  | HKEY of Control (891) |
| config_key | 47 | Per process | record |  | HKEY of Hardware Profiles (6020); |
| volatile_base_key | 47 | Per process | record |  | HKEY of Temporary System Parameters (6015); |
| gpus | 163 | Shared | shared, lock |  | GPU list from the display device manager |
| sources | 164 | Shared | shared, lock |  | Display sources list (2291) |
| monitors | 165 | Shared | shared, lock | yes | Monitor list; walked 3071, 850 |
| last_query_display_time | 166 | Shared | shared, lock |  | Registry time of last display refresh (2604, 2663) |
| monitor_update_serial | 167 | Shared | shared, lock | yes | Serial of the display cache (2488, 2606, 2873, 2896) |
| display_lock | 168 | Shared | shared, lock | yes | Mutex over display lists and gamma |
| emulate_modeset | 170 | Needs change | once |  | First process's exe decides |
| decorated_mode | 171 | Needs change | once | yes | Driver option "Decorated" (6084); |
| thunk_lock_callback | 172 | Per process | record | yes | A PE address of one user32 |
| virtual_monitor | 175 | Shared | shared, lock |  | Placeholder monitor used when none exists (850, 2903) |
| parameter_key_names | 199 | Shared | once |  | Static table of registry key names; |
| system_dpi | 298 | Shared | once | yes | Written by sysparams_init only |
| work_area | 299 | Shared | shared |  | Cached SPI_GETWORKAREA (6447, 6470, 6477) |
| process_layout | 300 | Per process | record |  | Process default layout (7521, 7530) |
| display_dc | 302 | Per process | record | yes | GDI handle of the first caller |
| display_dc_lock | 303 | Per process | record | yes | Guards display_dc and hbitmap (3017-3050) |
| user_mutex | 305 | Needs change | shared, lock | yes | One lock for all processes; |
| user_lock_thread | 306 | Needs change | shared, lock | yes | Owner thread id (339, 344, 350) |
| user_lock_rec | 306 | Needs change | shared, lock | yes | Recursion count (339, 344) |
| default_sizes | 2080 | Shared | once |  | Local static list of default screen sizes; |
| gamma_ramp_i | 2942 | Shared | shared, lock |  | Integer gamma ramp (2976-3011) |
| gamma_ramp | 2943 | Shared | shared, lock |  | Float gamma ramp (2986-3011) |
| gamma_serial | 2944 | Shared | shared, lock |  | Ramp serial (2961, 2991) |
| old_virtual_rect | 3035 | Per process | record |  | Local static rect of the display bitmap (3042-3047) |
| hbitmap | 3036 | Per process | record |  | Display-size HBITMAP (3045) |
| base_keys | 4961 | Per process | record |  | Local static HKEY cache per parameter key (4965-4971) |
| volatile_keys | 4962 | Per process | record |  | Same for the volatile branch (4972-4978) |
| cx | 5502 | Needs change | once |  | Measured with the first caller's DC; |
| cy | 5502 | Needs change | once |  | Dialog base unit height |
| desk_pattern_path | 5771 | Shared | shared |  | WCHAR buffer of the desktop pattern entry (5773) |
| desk_wallpaper_path | 5772 | Shared | shared |  | WCHAR buffer of the wallpaper entry (5774, 6102) |
| user_prefs | 5776 | Shared | shared |  | Backing of the 22 USERPREF entries |
| spi_loaded | 5817 | Shared | shared |  | Loaded flag per SPI index (6448, 6460, 6475) |
| system_colors | 5819 | Needs change | shared | yes | Colours are session data; |
| entry_* UINT, INT, TWIPS (38 objects) | 5699-5751 | Shared | shared | yes | Registry-backed cache; loader uses per-process HKEYs (4959). Idempotent races |
| entry_* BOOL, YESNO (14 objects) | 5727-5754 | Shared | shared | yes | Boolean parameters, same scheme |
| entry_* DWORD (14 objects) | 5756-5769 | Shared | shared | yes | DWORD parameters (LOGPIXELS read at 6022) |
| entry_* PATH (2 objects) | 5773-5774 | Shared | shared |  | String parameters pointing at the two path buffers |
| entry_* FONT (6 objects) | 5779-5784 | Shared | shared |  | LOGFONT parameters (caption, menu, ...) |
| entry_USERPREFERENCESMASK + USERPREF (1 + 22 objects) | 5777, 5786-5807 | Shared | shared |  | Bitmask entry plus 22 entries with no storage of their own |
| brush_55aa | 7387 | Per process | record |  | Local static HBRUSH of the 55AA pattern, made a system object (7391-7399) |
| exiting_thread_id | 7555 | Needs change | thread | yes | One slot for the whole host: two exiting threads overwrite each other |

**vulkan.c (built, dormant: no SONAME_LIBVULKAN, init fails at 3136)**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| p_vkGetDeviceProcAddr | 37 | Shared | once |  | Host Vulkan entry (3141) |
| p_vkGetInstanceProcAddr | 38 | Shared | once |  | Host Vulkan entry (3150) |
| p_vkCreateInstance | 39 | Shared | once |  | Host Vulkan entry (3157) |
| p_vkEnumerateInstanceExtensionProperties | 40 | Shared | once |  | Host Vulkan entry (3166) |
| vulkan_handle | 42 | Shared | once |  | dlopen handle (3133) |
| vulkan_funcs | 43, 2980 | Shared | once |  | Table handed to the Vulkan consumers (3154-3191) |
| driver_funcs | 47 | Shared | once |  | Driver table from pVulkanInit (3077-3084, 3153) |
| once | 204 | Shared | shared |  | Local static to log once (208) |
| frames | 2081 | Shared | shared |  | Local static frame counter, only with the fps trace channel |
| frames_total | 2081 | Shared | shared |  | Same, total |
| prev_time | 2082 | Shared | shared |  | Same, last report |
| start_time | 2082 | Shared | shared |  | Same, start |
| init_once (vulkan_driver_init) | 3089 | Shared | once |  | pthread_once guard (3090) |
| init_once (__wine_get_vulkan_driver) | 3205 | Shared | once |  | pthread_once guard (3213) |

**opengl.c (compiled; EGL items NOT BUILT; all used only after __wine_get_opengl_driver)**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| driver_funcs | 79 | Shared | once |  | Active OpenGL driver table; |
| devices_egl | 80 | Shared | once |  | Built, empty without EGL |
| display_egl | 81 | Shared | once |  | Built, zeroed without EGL |
| display_funcs | 82 | Shared | once |  | GL function table for opengl32 (3453-3560) |
| root_context_lock | 84 | Shared | shared, lock |  | Guards root contexts (291-294) |
| root_core | 85 | Shared | shared, lock |  | Internal root context (286-287) |
| root_noerror | 85 | Shared | shared, lock |  | Internal root context |
| root_compat | 85 | Shared | shared, lock |  | Internal root context (973) |
| enabled_extensions | 87 | Shared | once |  | Extension mask (206-216) |
| pixel_formats | 88 | Shared | once |  | Pixel format list (3469-3470) |
| formats_count | 89 | Shared | once |  | Count of pixel formats (3468) |
| onscreen_count | 89 | Shared | once |  | Count of on-screen formats |
| vertex_shader_compat | 528 | Shared | once |  | Local static GLSL string pointer, never written |
| vertex_shader | 542 | Shared | once |  | Same |
| fragment_shader_compat | 556 | Shared | once |  | Same |
| fragment_shader | 579 | Shared | once |  | Same |
| libegl_extensions | 1208 | Not built | once |  | EGL extension mask (1655) |
| extension_names | 1618 | Not built | once |  | Extension name list |
| procs (egl_init) | 1629 | Not built | once |  | Local static EGL function table |
| procs (display_funcs_init) | 3454 | Shared | once |  | Local static GL function table (3472-3476) |
| init_once | 3575 | Shared | once |  | pthread_once guard (3584) |

**window.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| client_objects | 43 | Needs change | shared, lock | yes | Slots are checked against entry.pid (224, 245), so it works today; |
| startup_info_flags | 58 | Per process | record |  | Copy of STARTUPINFO dwFlags of the first process (78); |
| startup_show_window | 59 | Per process | record |  | Copy of wShowWindow (77); |
| surfaces_lock | 295 | Per process | table |  | Guards both client surface lists (326-538) |
| client_surfaces | 296 | Per process | table | yes | Keyed by hwnd today; cleanup from other threads needs a per-process lookup |
| unused_surfaces | 297 | Per process | table |  | Owning cache of unused client surfaces (501, 514) |

**winstation.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| session_lock | 73 | Shared | shared, lock | yes | Guards session_blocks (154-172) |
| session_blocks | 74 | Needs change | shared, lock | yes | Views mapped with NtMapViewOfSection(GetCurrentProcess()) (130); |
| shared_session | 75 | Needs change | once | yes | Same view-ownership concern |

**ntgdi_private.h, ntuser_private.h, win32u_private.h (no variables)**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| ttc_sfnt_v1, tt_name_v0 | ntgdi_private.h 353-354 | n/a | n/a |  | False positives. The other header hits (null_driver, dib_driver, path_driver, font_driver at 228-231) are extern const tables |
| extern declarations | ntuser_private.h 177; win32u_private.h 47, 95-96, 162-165, 271, 346, 370, 373, 375, 388 | n/a | n/a |  | Counted at their definitions above |

### A.4 The drivers, winsock, the server's client side, FEX and DXMT

Paths of the Wine fork (`dlls/`, `server/`), of the FEX fork (`Source/`, `FEXCore/`) and of the DXMT fork (`src/`). FEX's rows are state of its PE module, so `module copy` means one copy for each process by construction.

**dlls/wineios.drv/cursor.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| cursors | 54 | Shared | shared, lock |  | HCURSOR is server-wide, so no clash; |
| position_serial | 58 | Shared | shared | yes | atomic ticket for cursor moves; |
| applied_serial | 59 | Shared | shared, lock | yes | last ticket applied; written in move_cursor 308-316 under iosdrv_mutex |

**dlls/wineios.drv/cursor_ios.m**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| cursor_layer, parent | 47-48 | Shared | shared, lock |  | the pointer's CALayer and the host's layer it hangs on; |
| image, hot_x, hot_y, image_width, image_height | 49-51 | Needs change | table |  | last SetCursor from any process wins, also a background one; |
| pos_x, pos_y, mode_width, mode_height, revealed, shown, shown_size | 52-56 | Shared | shared, lock | yes | server holds one cursor per desktop (cursor.c:341 NtUserGetCursorPos) |

**dlls/wineios.drv/display.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| bridge | 40 | Shared | once |  | host bridge table; set once in iosdrv_init_display 137 |
| display | 43 | Shared | shared, lock |  | host's display values (size, layer, attached, serial); |
| display_changed | 44 | Shared | shared, lock |  | any thread of any process takes it (event.c:238); |
| current_ratio, current_frequency | 45-46 | Needs change | shared, lock |  | one process's mode change outlives it; since S8.4.9 current_ratio is current_mode, and current_depth is beside it |
| mode_pixels | 50 | Shared | shared | yes | read for absolute mouse (input.c:208) and cursor scaling |

**dlls/wineios.drv/event.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| threads | 57 | Needs change | table | yes | holds threads of all processes; |
| threads_mutex, threads_set | 58-59 | Shared | shared, lock | yes | own lock, not iosdrv_mutex |
| thread_data_key | 60 | Per process | thread | yes | TSD is per Unix thread, so per process by construction |
| thread_data_once | 61 | Shared | once |  | once flag that makes the key |
| repeat_set | 113 (local static) | Shared | once |  | the server keeps repeat per desktop (sysparams.c:7586-7592), so once is enough |

**dlls/wineios.drv/input.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| bridge | 44 | Shared | once |  | host bridge table; set in iosdrv_init_input 349-370 |
| input_mutex | 45 | Shared | shared, lock | yes | one drainer at a time (trylock in iosdrv_process_input 321-339) |
| drain_wanted | 46 | Shared | shared | yes | atomic note that a thread wants the queue looked at |
| keys_down, buttons_down | 49-50 | Shared | shared, lock | yes | releases go to the foreground process; |

**dlls/wineios.drv/iosdrv_main.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| iosdrv_mutex | 31 | Shared | shared, lock | yes | held by present; every process's surface flush waits on it |
| lock_set | 33 | Shared | shared, lock | yes | signal mask of the holder |

**dlls/wineios.drv/layer_ios.m**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| layer | 49 | Shared | shared, lock | yes | the host's CAMetalLayer; set in iosdrv_layer_set 61-81 on the host main thread |
| queue, last_present, last_width, last_height | 50-52 | Shared | shared, lock | yes | the compositor's Metal queue and last command buffer; |
| state | 53 | Shared | shared, lock | yes | two processes' views with other sizes make each next_drawable reset the layer |

**dlls/wineios.drv/metal_ios.m**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| views | 76 | Needs change | table | yes | no process id; owner is "newest visible", not foreground; a killed process never calls release_view, so its view stays and can keep the layer or block compose (iosdrv_view_has_layer 96-99) |
| pending_presents, generation | 81 | Shared | shared, lock | yes | a thread killed between next_drawable and present_drawable stalls the next layer change by up to 2 s |
| presents_done | 82 | Shared | shared, lock | yes | condition variable for the wait |

**dlls/wineios.drv/window.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| windows | 54 | Needs change | table | yes | no process id; when the server destroys a killed process's windows the driver's DestroyWindow does not run, so ghost windows stay in the list and keep being composed |
| screen, screen_size | 55-56 | Shared | shared, lock | yes | the composed monitor image; |

**dlls/winecoreaudio.drv (iOS build; coremidi.c and output_capture.c are compiled out on iOS: coremidi.c:34-1639, output_capture.c:42-226 are inside `#if !TARGET_OS_IPHONE`)**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| zero_bits (coreaudio.c) | 126 | Per process | record |  | the bound of the addresses of a stream's buffers, given to NtAllocateVirtualMemory. A constant 0 at `2459c119`. A WoW64 process now writes it when it attaches, from the system's highest user address, and a 64-bit process needs 0, so it is in the driver's record of the process since the fork's commit `48980e2` (`audio_process.h`) |
| struct coreaudio_stream objects (coreaudio.c) | 92-124 | Per process | table | yes | no owner id; a process that ends without releasing leaves stream, unit and buffer (audio.md:90) |
| struct output objects (output.h) | 58-69 | Per process | table | yes | `id` "counts the outputs of the process" is really per host; |
| outputs, output_count (output.c) | 48-49 | Needs change | table |  | add owner id; reap a dead process's outputs (stop_device + free) |
| output_mutex (output.c) | 45 | Shared | shared, lock |  | list lock; also taken by audio_handler 119-130 on the host main thread |
| bridge_once, bridge (output.c) | 46-47 | Shared | once |  | the host keeps one audio handler; |
| next_check (output.c) | 191 (local static) | Shared | shared | yes | rate-limited by a CAS, cheap |
| file_mutex, capture_file (output_capture.c) | 78-79 | Shared | shared, lock |  | macOS only, not built on iOS; |
| midi_client ... notify_write (coremidi.c) | 128-141, 220, 852, 876 | Not built | shared, lock |  | CoreMIDI state |

**dlls/ws2_32/unixlib.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| host_mutex | 108 | Shared | shared, lock |  | one lock across processes is fine |
| hash_init_once, byte_hash | 173-174 | Shared | once |  | same permutation for all processes, harmless |

**dlls/opengl32/unix_wgl.c and unix_thunks.c** (the Unix side of `opengl32.so`; lines at fork commit `6c7ab56d`, not `2459c119`; the PE side, `thunks.c` and `wgl.c`, is a module copy, and the constant tables of calls, `__wine_unix_call_funcs` and `__wine_unix_call_wow64_funcs`, are not state)

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| call_gl_debug_message_callback | 55; written 1158; read 758 | Per process | record |  | the address of a PE function in the process's own `opengl32.dll`, which every process's attach overwrites; a debug message of one process's context then calls the address of the last process to attach, and the modules are mapped at other addresses |
| zero_bits | 91; written 1164; read 1320 | Shared | shared |  | written only by a WoW64 process's attach, from the system's highest user address, which is one for the one address space; read only in the WoW64 buffer path |
| vk_funcs, vk_instance, p_vkDestroyInstance | 93-95; set 321-339; cleared 1194-1199 | Needs change | shared, lock |  | one Vulkan instance for the app is enough, but `process_detach` destroys it and clears the table while other processes' contexts use it, and the creation in `initialize_vk_device`, reached only from a WoW64 process's context creation (479), runs under no lock; needs a count of attached processes, destroyed at the last, or kept to the session's end, and a guard |
| vk_devices | 103; written 349-361; destroyed 1188-1193 | Needs change | shared, lock |  | the tree of Vulkan devices by GPU uuid, shared by the processes that use the GPU; `process_detach` destroys every device under the others, and the tree is changed with no lock; same owner and guard as the instance |
| buffers (the map member) | 147-151; set 1271-1272 under `wgl_lock`; destroyed 1183-1187 | Per process | record | yes | storage of mapped GL buffers keyed by the GL buffer name, which is a name in one process's context share group, so two processes use the same name and the second replaces the first's entry, and `process_detach` frees every process's buffers as leaked; one map for each process |
| buffers (the vk_device member) | 147-151; set 354; read 293, 1390, 1501 | Needs change | shared, lock |  | points into the tree of Vulkan devices, is set without a lock and is not cleared when `process_detach` frees the device, so it dangles for the next user |
| p_vkCreateDevice, p_vkEnumeratePhysicalDevices, p_vkGetPhysicalDeviceFeatures2KHR, p_vkGetPhysicalDeviceMemoryProperties, p_vkGetPhysicalDeviceProperties2KHR | 287-291 (locals of `initialize_vk_device`, static) | Shared | once |  | entry points of the instance, loaded with it, and the same value each time after a re-creation |
| wgl_lock | 1215; taken 1279, 1288, 1600 | Needs change | shared, lock | yes | a plain `pthread_mutex_t` that guards the buffer map only; it moves to the counting helpers of S8.1.2, so that a thread is not ended while holding it, and it does not cover the Vulkan state above |
| once (static in `wow64_map_buffer`) | 1562 | Shared | shared |  | counter that logs one FIXME at the first copy of a mapped buffer; written without a lock, harmless |
| null_opengl_funcs (`unix_thunks.c`) | 86045 | Shared | shared |  | table of null entry points that a thread's `glTable` points to before a context is current; this library only reads it, and it holds no process's data |

**dlls/crypt32/unixlib.c** (lines at fork commit `0fa4fa2`)

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| root_cert_list, loaded (static in `enum_root_certs`) | 712; 1008 | Needs change | shared, lock |  | the host's root certificates, read once for the app and then handed out one by one, each taken from the list, with no lock; so the first process that opens the store `ROOT` gets all of them, and the next one gets none and deletes from the registry those that the first imported (`sync_trusted_roots_from_known_locations`, `rootstore.c`). On iOS the list is always empty and nothing was imported, so nothing is lost; on the Mac, and once the app has a list, each process needs the whole list |

**dlls/nsiproxy.sys/ndis.c, nsi.c and icmp_echo.c** (lines at fork commit `82e6bcc`; the module tables of `ip.c`, `tcp.c` and `udp.c` and the multicast addresses of `ip.c:1192` are never written)

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| if_list, if_list_lock (ndis.c) | 107-108 | Shared | shared, lock |  | the host's interfaces with the identifier that each got when it was first seen; every process must see the same ones, and every reader takes the lock |
| queued_notifications, queued_notification_count, sock (nsi.c) | 171-178, 262 | Not built | shared |  | news of changed addresses for the driver's thread; left out on iOS, and on the Mac no request of single-process mode reaches it |
| icmp_sequence (icmp_echo.c) | 68 | Shared | shared |  | counter of the echo requests, changed atomically; only the driver sends them |
| listen_lock, socket_list, socket_list_update_pipe, init_once (icmp_echo.c) | 172-175 | Shared | shared, lock |  | the sockets that wait for an echo; only the driver uses them |
| handle_table, handle_lock, next_free, next_unused (icmp_echo.c) | 178-180 | Shared | shared, lock |  | the echo requests under way; only the driver uses them |

**server/paneport.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| paneport_mode | 58 | Shared | once |  | mode flag; set in __wine_paneport_server_init 263 |
| server_args | 110 | Shared | once |  | process_ended is called per process (process.c:970) |
| server_stage | 111 | Shared | shared |  | init/run/done state machine |
| server_control | 112 | Shared | shared |  | server side of the control pipe |
| listening | 113 | Shared | shared |  | see master_socket_timeout |
| registry_saved | 114 | Shared | once |  | registry flushed at end |
| control_mutex, control_state, control_write_fd | 117-119 | Shared | shared, lock |  | terminate takes one process id (357-366): per process kill already exists |
| logged (server/thread.c:253, `apply_paneport_priority`) | 253 | Shared | once |  | At `1667b66` (S6.6.4). Local static: which importances a line of the log has named, for all processes together |
| master_socket_timeout (server/main.c:47, set paneport.c:265 to 0) | 265 | Needs change | shared |  | a launcher that ends before the next process connects ends the whole session; |

**Source/Windows/ARM64EC/Module.cpp**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| X64ReturnInstr | 81, made 709-712 | Per process | module copy | yes | VirtualAlloc, bookkeeping only in pool mode |
| NtDllBase, NtDllRedirectionLUT, NtDllRedirectionLUTSize | 82, 85-86; filled 186-202 | Per process | module copy | yes | ntdll.dll is also mapped per process |
| WineSyscallDispatcher, Wine*SyscallId | 89-93; set 321-351 | Per process | module copy |  | pointer to the Unix dispatcher and four syscall numbers, read from this process's ntdll.dll |
| AppConfigName | 99; set 653 | Per process | module copy |  | exe base name for config layers |
| CTX, SignalDelegator, SyscallHandler, StatAllocHandler, InvalidationTracker, CPUFeatures, OvercommitTracker, ImageTracker | 146-153; made 645-715 | Per process | module copy | yes | one JIT context per pseudo-process |
| SharedUserDataAddress | 156; set 688-696 | Per process | module copy |  | the page is one for all (virtual.c:5880) and read only; |
| ThreadCreationMutex, Threads | 158-160 | Per process | module copy |  | thread table of this process; |
| Exception::HandlerConfig, KiUserExceptionDispatcher | 367-368; set 698, 714-715 | Per process | module copy |  | exception glue of this process |
| ThreadCPUArea (CHPE_V2_CPU_AREA_INFO) | 105-139, 168-170 | Per process | thread | yes | made in ThreadInit 1034-1103, freed in ThreadTerm 1105-1160 |
| HostTEB | CoreState.h:437; set Module.cpp:1067; read Dispatcher.cpp:157-159, 266, 276 | Per process | thread | yes | reaches PEB->EcCodeBitMap |
| Emulator stack, CallRetStack | 1039-1043; CallRetStack.h:25-39 | Per process | thread | yes | memory of this pseudo-process |
| ProcessInit / ProcessTerm | 645-731 / 733 | Per process | module copy |  | nothing returns code buffers or memory at process end (see Shared rows below) |

**Source/Windows/ARM64EC/Module.S**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| LOAD_TEB | 5-9 | Per process | thread | yes | TSD slot is per Unix thread |
| EC bitmap check in DispatchJump/RetToEntryThunk | 27-35 | Shared | record | yes | one bitmap for the one address space (virtual.c:3553-3566); |
| CPU area loads | 46-77 | Per process | thread | yes | TEB+0x1788 for context and stacks |

**Source/Windows/Common (Allocator, CPUFeatures, EnvironmentVariablesHandling, FEXUnixLib, ImageTracker, InvalidationTracker, SharedUserData, Threads, Logging, OvercommitTracker, JITGuardPage, CallRetStack, SHMStats, CRT)**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| WineJITWriteProtect, WineJITGetWriteAddress (Allocator.cpp) | 18, 26; set 49-61 | Per process | module copy | yes | with a pool `__wine_jit_write_protect` answers NOT_SUPPORTED, so no per-thread switch (runtime-ios.md:101) |
| JITCodeLimit (FEXCore/Source/Utils/Allocator.cpp) | 337; set Allocator.cpp (Common):60 | Per process | module copy |  | The limit that ntdll reports, read once at the process's start; section 9.2 makes it the process's budget |
| JITAllocations table | FEXCore Allocator.cpp:348-354, 368-426 | Per process | module copy | yes | dies with "More than 256 executable allocations" (389); |
| EnvLoader / CRT env snapshot (CRT/Misc.cpp) | 14-15, 19-48, 58-74 | Per process | record |  | this is how FEX_* variables and LOCALAPPDATA reach FEX; |
| SetupEnvironmentVariableValues (EnvironmentVariablesHandling.cpp) | 8-31 | Per process | module copy |  | the export is absent from the fork's ntdll.spec, so `Sym` is null and nothing runs; |
| FEXUnixLib state (FEXUnixLib.cpp) | 23-35 | Per process | module copy |  | stays empty, UnixLib is not built |
| CPUFeatures registry read (CPUFeatures.cpp) | 15-22, 45-76 | Shared | shared |  | read only; ERROR_AND_DIE if key 0 is missing (62) |
| Logging (Logging.cpp) | 13-14, 42-55 | Per process | module copy |  | lines carry the thread id only (17), no process id; |
| ImageTracker (ImageTracker.cpp) | 120-274 | Per process | module copy |  | image map, volatile metadata; |
| InvalidationTracker (InvalidationTracker.cpp) | 33-372; Module.cpp:621-623 | Per process | module copy | yes | uses NtCurrentProcess() everywhere |
| OvercommitTracker.h | 13-52 | Per process | module copy |  | reserved ranges committed on fault |
| JITGuardPage.h | 6-25 | Per process | module copy | yes | guard page is set as bookkeeping only in pool mode (runtime-ios.md:99) |
| Threads.cpp | 12-119 | Per process | module copy |  | FEXCore threads are made with NtCreateThreadEx(GetCurrentProcess()), so they are Windows threads of this process |
| SHMStats.cpp | 15-43 | Per process | module copy |  | off (needs UnixLib and ProfileStats, Module.cpp:721) |
| SharedUserData.cpp | 18+ | Per process | module copy |  | the page is the host's single page |

**FEXCore**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| LiveCodeBuffers, LiveCodeBufferBytes (SharedCodeBufferManager.cpp) | 27-28 | Per process | module copy |  | counts only this process, though the message talks about "the host's limit" (71-73) |
| Sizing constants and MaxCodeSize() (SharedCodeBufferManager.cpp) | 20-24, 34, 39, 46-58 | Per process | module copy |  | Sizes FEX's buffers from the limit that ntdll reports; with the budget of section 9.2 that limit is the process's own, so FEX needs no change |
| CodeBuffer::CodeBuffer (SharedCodeBufferManager.cpp) | 60-99 | Per process | module copy |  | Takes a buffer from the pool; a refusal past the process's budget (section 9.2) is retried for 2 seconds, as a full pool's is today |
| CodeBuffer::AtomicAllocateBuffer, CodeBufferOffset (SharedCodeBufferManager.h) | 41-67, 100 | Per process | module copy | yes | lock-free bump allocator in the buffer |
| SharedCodeBufferManager::Latest (SharedCodeBufferManager.h) | 132 | Per process | module copy | yes | the active buffer of this context; |
| Dispatcher code (Dispatcher.cpp) | 38-54 | Per process | module copy |  | 64 KiB of the pool for each process, which the reaper returns with the process's views (section 5.4) |
| GuestToHostMap per CodeBuffer; L1/L2 pages (LookupCache.h, LookupCache.cpp) | 95 (buffer); LookupCache.cpp:41 | Per process | module copy | yes | block lookup tables; data memory by VirtualAlloc, not pool |
| ContextImpl, CodeInvalidationMutex (Core.cpp) | 355-480, 870-1175 | Per process | module copy | yes | no static state in Core.cpp; |
| FEXCore::Config statics (Config.cpp) | 62, 131, 133 | Per process | module copy |  | Paths, ConfigLayers, Meta |
| rpmalloc config (AllocatorHooks.cpp) | 54, 179-198 | Per process | module copy |  | rpmalloc runs inside the module (CRT.cpp:43), on VirtualAlloc memory |
| Disk caches, only if enabled | DiskCache.cpp:405-462; CodeCache.cpp (header 303, 665); ImageTracker.cpp:158-164, 225, 238-259 | Needs change | shared, lock |  | all default off (Config.json.in:31-34 EnableCodeCachingWIP false, 171-173 DiskCache false) |

**src/winemetal/unix/winemetal_unix.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| execute_on_main | 46-53 | Shared | shared |  | stateless; not used on the iOS path with wineios.drv |
| iosdrv_metal() `cached`, `looked_up` | iosdrv_metal.h:44-45 (function 42-54) | Shared | once | yes | read-mostly; two copies (winemetal_unix.c, winemetal_ios.c) |
| Metal objects behind handles (devices from _MTLCopyAllDevices 82-86, queues 119-123, shared events 161-165, textures, pipelines, libraries, scalers) | 82-3000 | Per process | table | yes | the system device is one per app; |
| MTLCommandBuffer presentDrawable | 1332-1353 | Shared | shared | yes | goes through iosdrv_mutex-guarded completion handler |
| _MetalLayer_nextDrawable | 1644-1652 | Shared | shared | yes | owner policy is in wineios (Part 1) |
| _MetalLayer_setProps, colorspace | 1669-1693, 2362-2376 | Shared | shared |  | view properties go to the driver; |
| temp_handler, SIGNALS, signal swap in _MTLDevice_newTemporalScaler | 1417-1455, 1480-1494 | Shared | shared |  | Swaps signal handlers around a MetalFX scaler's creation, but only on macOS before 16: its test, `@available(macOS 16, *)`, is true on iOS, so it never runs there (section 6) |
| g_display_settings[2] | 2512 | Shared | shared |  | HDR display settings; only macOS functions use it (2566-2636); iOS stubs in winemetal_ios.c:108-128 |
| _SharedEventListener objects (shared_event_listener_t) | 2654-2724 (inside `#ifndef DXMT_NATIVE`) | Per process | table |  | the run loop thread is a thread of the creating process; |
| __wine_unix_call_funcs, __wine_unix_call_wow64_funcs | 3312, 3463 | Shared | shared |  | const tables |

**src/winemetal/unix/winemetal_ios.c and winemetal_ios.h**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| _CreateMetalViewFromHWND, _ReleaseMetalView | 49-67 | Per process | table |  | the view handle is the driver's `struct view*`; |
| PRIMARY_DISPLAY and the display functions | 21, 70-128 | Shared | shared |  | the file header says "nothing is shared with other processes" (6-8): true for Metal sharing, stale for M8.1 |
| _MTLDevice_newSharedTexture, _WMTBootstrapRegister/LookUp, _MTLSharedEvent_createMachPort, _MTLDevice_newSharedEventWithMachPort | 132-163 | Needs change | shared |  | two pseudo-processes cannot share a D3D11 shared resource; |
| winemetal_ios.h | 13-30 | Shared | shared |  | declarations only |

**src/winemetal/unix/cache.c**

| Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| CacheReader objects | 6-92, 185-202 | Per process | table |  | the PE side creates them; |
| CacheWriter objects | 94-182, 204-222 | Per process | table |  | leaked connection and WAL at kill |
| shader cache database file | path from the PE side (env `DXMT_SHADER_CACHE_PATH`, set by the host, graphics-dxmt.md:71): `shaders_<Metal version>.db` | Shared | shared, lock |  | flock plus WAL make two writers safe; |
| resolve_cache_dir | 22-40 | Shared | shared |  | relative path to the app's user cache dir by confstr; |
| _WMTSetMetalShaderCachePath | 226-236 (macro `DXMT_NO_PRIVATE_API` not set by the iOS meson) | Needs change | shared |  | graphics-dxmt.md:71 says DXMT does not place Metal's cache, so probably never called; |

### A.5 What the check of section 3.3 added

These variables had no row when the check first read the libraries, on 2026-12-22, or came later. In a table without the column **Class** all of them are Shared. The lines of the first two tables are at Wine `41e6ba52aeb663bd1a2916e8434be079a73b7674` and DXMT `391350dc208b485c922d07c8487f2ff9790e03ce`, and those of the other two at Wine `278bcb35a5ba69c983200e87c743da0b0d4d6d6e` and DXMT `28ac1bc249d25343e68b3c9be2fa1dec49d02703`, not at the revisions of section 1. The later tables name their own.

**Missed by the readers.** They were there before S8.1.2.

| File | Symbol | Line | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| `signal_arm64.c` | __wine_syscall_dispatcher_kernel_stack_ptr, __wine_syscall_dispatcher_user_stack, __wine_unix_call_dispatcher_kernel_stack_ptr, __wine_unix_call_dispatcher_user_stack, call_user_mode_callback_user_stack_ptr | 2237-2247 | once |  | Addresses inside the dispatchers' code, which the signal handler compares with the pc (1457-1483). Made in assembly, never written |
| `dibdrv/dc.c` | dibdrv_set_window_surface: `info`, `bits` | 590, 592 | shared |  | A bitmap of one pixel that stands in when a surface's bitmap is gone. Drawing into it from two processes is harmless |
| `sysparams.c` | NtUserSystemParametersInfo: `warn` (20 statics of one macro) | 6211 | once |  | One warning for each action that is not implemented |
| `wineios.drv/cursor_ios.m` | dirty, new_picture | 65-66 | shared, lock | yes | What the main thread has yet to take of the one cursor; under iosdrv_mutex |
| `wineios.drv/cursor_ios.m` | cursor_parent | 70 | shared |  | The layer that cursor_layer is in; the main thread alone uses it |
| `wineios.drv/cursor_ios.m` | taken | 84 | shared | yes | The main thread's copy of the cursor, with references; it alone uses it |
| `wineios.drv/display.c` | active_wanted, activation_changed | 48-49 | shared, lock |  | Whether the program should have the focus, which follows the one display, and whether a thread has yet to post it |
| `wineios.drv/layer_ios.m` | windows_request | 88 | shared, lock | yes | What the image of the windows asked of the one layer |
| `wineios.drv/layer_ios.m` | wanted, taken, taken_layer | 92-94 | shared, lock | yes | What the last presenter asked of the layer, and what the main thread is setting; the last one wins, whichever process it is of |
| `wineios.drv/layer_ios.m` | applied_request, applied_layer | 95-96 | shared, lock | yes | What the layer has. applied_layer is only compared |
| `wineios.drv/layer_ios.m` | scheduled | 98 | shared | yes | Atomic: the main thread has a job for the layer |
| `wineios.drv/layer_ios.m` | committing | 99 | shared |  | The main thread alone uses it |
| `wineios.drv/layer_ios.m` | iosdrv_layer_request: `last_request` | 265 | shared, lock |  | Numbers the requests of all processes |
| `wineios.drv/window.c` | inactive_window, inactive_covered | 59-60 | shared, lock |  | The window that lost the focus with the display, and whether it covered the monitor |
| `opengl32/unix_wgl.c` | find_vk_device: `instance_extensions`, `device_extensions` | 356, 433 | shared |  | Names of extensions, never written |
| `src/winemetal/unix/winemetal_unix.c` | set_logic_operation: `reported`; _MTLRenderCommandEncoder_encodeCommands: `reported` | 575, 1151 | once |  | One message each about something that the device's Metal lacks |
| `src/winemetal/unix/winemetal_unix.c` | dxmt_command, dxmt_command_len | dxmt_command.h, generated | once |  | DXMT's own Metal functions, built, and their length. Never written |

airconv has arrays of the last kind too, `air_msad`, `air_samplepos` and `air_tessellation`, each with its length. Section 3.1 covers them with the rest of the converter.

**New with S8.1.2.** The records of the processes, the guards of the steps that a session makes once, and the locks and counters that go with both.

| File | Symbol | Line | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| `loader.c` | start_main_thread: `system_once` | 1934 | once |  | Guard of what the first process sets up for all |
| `loader.c` | paneport_start_process: `session_once` | 2294 | once |  | Guard of init_paneport_session, the session's part of a start |
| `loadorder.c` | init_load_order: `env_once` | 315 | once |  | Guard of env_list |
| `env.c` | default_user_lcid | 72 | once |  | The machine's user locale, set once. Each process starts from it and keeps its own in the record (823) |
| `server.c` | server_init_process: `signals_once` | 1693 | once |  | Guard of init_server_signals |
| `signal_arm64.c` | signal_init_process: `signals_once` | 1788 | once |  | Guard of init_paneport_signals |
| `paneport.c` | paneport_check_locks | 82 | once |  | The test switch PANEPORT_CHECK_LOCKS, read at the session's start |
| `paneport.c` | server_lib_run | 89 | once |  | A function of the server's library, set once |
| `paneport.c` | paneport_set_thread_class: `logged` (one for each class) | 1182 | once |  | One warning for each class of threads |
| `paneport.c` | paneport_boot: `boot_once` | 1937 | once |  | Guard of the prefix's boot |
| `unix_process.c` | first_process | 55 | once |  | The record of the session's first process, which has slot 0. A thread without data of its own gets it |
| `unix_process.c` | thread_data_key_valid | 63 | once | yes | Whether thread_data_key was made; get_process reads it |
| `unix_process.c` | unix_libraries, unix_library_mutex | 77-78 | shared, lock |  | The Unix libraries with their hooks, and the slots of the processes that use each |
| `unix_process.c` | process_slots, process_slots_mutex | 209, 216 | table |  | The table of the records. Those who only read a slot take no lock |
| `unix_process.c` | reaper_pipe | 220 | shared |  | A byte in it wakes the one reaper |
| `unix_process.c` | server_gone | 221 | shared |  | Atomic: the server's thread has left its main loop |
| `unix_process.c` | alloc_process: `last_client` | 276 | shared, lock |  | The number of the newest process; under process_slots_mutex |
| `unix_process.c` | free_process: `reaped` | 328 | shared, lock |  | Counts the processes that were reaped, so that a new one takes the oldest slot; under process_slots_mutex |
| `virtual.c` | virtual_mutex_locks, virtual_mutex_waits | 190-191 | shared, lock | yes | Count how often virtual_mutex was taken and was held by another thread; under itself |
| `virtual.c` | owner_stats | 266 | table |  | Number and bytes of each process's views, by its slot; under virtual_mutex |
| `virtual.c` | virtual_alloc_first_thread_data: `shared_data_once` | 6016 | once |  | Guard of the shared user data |
| `class.c` | init_user: `once` | 327 | once |  | Guard of init_system_info, the session's part of the step that the row `init_once` asks to split |
| `driver.c` | load_driver: `ended_driver` | 1096 | shared |  | The functions that a thread calls while its process ends. Every process writes the same pointers |
| `font.c` | options_dpi | 6748 | once |  | The DPI that the session's font options gave |
| `font.c` | font_init: `options_once`, `backend_once` | 6768 | once |  | Guards of the font options and of the font backend |
| `sysparams.c` | sysparams_init: `gamma_once`, `dpi_once` | 6022 | once |  | Guards of the default gamma ramp and of system_dpi |
| `wineios.drv/cursor.c` | shown_process | 55 | shared, lock |  | Whose cursor the one layer shows |
| `wineios.drv/display.c` | modes | 47 | shared, lock |  | The processes that set a mode, the last one first |
| `wineios.drv/iosdrv_main.c` | iosdrv_init: `start_once` | 219 | once |  | The driver starts once for the session |
| `wineios.drv/metal_ios.m` | start_present: `last_number` | 131 | shared, lock | yes | Numbers the presents of all processes |
| `winecoreaudio.drv/coreaudio.c` | streams_mutex | 135 | shared, lock |  | Guards every process's list of streams; the lists are in the record's slot |
| `opengl32/unix_wgl.c` | vk_lock, vk_users | 113-114 | shared, lock |  | Guards the one Vulkan instance and its devices, and counts the processes that use them; the last one destroys them |
| `src/winemetal/unix/winemetal_unix.c` | listeners_mutex | 2739 | shared, lock |  | Guards every process's list of event listeners; the lists are in the record's slot |
| `src/winemetal/unix/cache.c` | _WMTSetMetalShaderCachePath: `placed` | 243 | once |  | The first program places Metal's shader cache, and the others use that place |

**New with S8.1.4 and S8.1.6.** What the session's configuration gives, and what the end of a process under other processes needs.

| File | Symbol | Line | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| `unix_process.c` | program_folder, blocked_programs, helper_programs | 495-497 | once |  | The title's folder and the two lists of programs of the session's configuration (section 10.2). The session's start copies them before the first process, and nothing changes them after that |
| `unix_process.c` | refusals | 602 | shared |  | Atomic: how many programs each rule has refused |
| `unix_process.c` | title_class, program_class, helper_class | 1801-1803 | once |  | The three shares of the JIT pool that the session's configuration names (section 9.2) |
| `unix_process.c` | paneport_spawn_process: `loader_name` | 1947 | once |  | The first argument of every child. Nobody changes it |
| `virtual.c` | init_virtual_mutex: `done` | 293 | once |  | Guard of virtual_mutex, which the JIT pool needs before the first process starts |
| `paneport.c` | interrupt_mutex | 640 | shared, lock |  | The server's thread or the reaper holds it to interrupt a thread (section 10.1). No thread of a program takes it |
| `server.c` | server_drop_process_fds: `null_fd` | 1748 | once |  | The descriptor of `/dev/null` that takes the place of an ended process's descriptors. Only the reaper uses it |
| `signal_arm64.c` | call_user_mode_callback_tested_ptr, __wine_syscall_dispatcher_tested_ptr, __wine_unix_call_dispatcher_tested_ptr | 2345-2349 | once |  | Addresses in the dispatchers' code, right after their test of an ended thread. is_user_context compares them with the pc (1460-1476). Made in assembly, never written |
| `sysparams.c` | user_check_not_lock: `reported` | 347 | once |  | One message for the session |
| `sysparams.c` | gamma_lock | 2971 | shared, lock |  | Guards the gamma ramp of the one display, which display_lock did before |
| `wineios.drv/input.c` | events, events_pos, events_count, events_lost | 50-52 | shared, lock | yes | What the host's one queue gave last. A thread that is ended before it has sent all of it leaves the rest to the next one; under input_mutex |
| `wineios.drv/input.c` | cursor_late | 53 | shared, lock | yes | The cursor's layer has yet to follow the mouse; under input_mutex |
| `wineios.drv/display.c` | unfinished_size | 45 | shared, lock |  | The size before a change that a thread was ended too early to tell every window of, or 0 |
| `wineios.drv/window.c` | focus_open | 61 | shared, lock |  | A process ended, and no thread has looked yet whether the focus went with it |
| `src/winemetal/unix/cache.c` | _WMTSetMetalShaderCachePath: `once` | 250 | once |  | Guard of `placed`, which every later program reads now |

The stops of suspended threads (section 10.1) brought one more of the kind that is made in assembly: `__wine_syscall_dispatcher_return_ptr` (`signal_arm64.c`, line 2633 at Wine `5ca0f29d5fdfe73a40455815cdeeacdae9c50a46`). It is the address in the dispatcher's code from where the dispatcher takes a program's registers once more, set once and never written.

Builds for the harness have three more in `unix_process.c`, for the call that only tests make (section 11): `harness_mutex`, `harness_turned_back` and `harness_late_ends`. Builds for iOS have neither the call nor the three.

**New with the small window of M8.4.** While a swapchain has the layer, the layer shows the swapchain's window in its own shape, and the windows above it as one image. The lines are at Wine `efb1ff4b693967d57bf00e95b45d642427227bef`.

| File | Symbol | Line | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| `wineios.drv/display.c` | picture, picture_mutex | 60-61 | shared, lock | yes | What the one layer shows of the monitor. It changes under iosdrv_mutex and picture_mutex and is read under either; picture_mutex is the last lock that a thread takes |
| `wineios.drv/display.c` | picture_frame | 56 | shared |  | The part of the layer that a swapchain's picture may take: all of it. Nothing writes it |
| `wineios.drv/display.c` | iosdrv_update_picture: `last_mode`, `last_screen` | 100 | shared, lock |  | The mode and the screen at the last look. The picture keeps its scale while a button is held, unless one of them changed |
| `wineios.drv/input.c` | picture_late | 54 | shared, lock | yes | A button came up, and the picture has yet to follow the windows above the swapchain's; under input_mutex |
| `wineios.drv/metal_ios.m` | iosdrv_update_views: `last_serial` | 312 | shared, lock |  | Numbers the looks for the places of the swapchains' windows, in all processes, so that an old one overwrites no newer one |
| `wineios.drv/overlay_ios.m` | parent, image, rect, picture, dirty | 52-56 | shared, lock |  | The image of the windows above the swapchain's, whichever processes they are of, with its place, and whether the main thread has yet to take it |
| `wineios.drv/overlay_ios.m` | overlay_layer, overlay_parent, taken | 59-69 | shared |  | The layer of that image, the layer that it is in, and the main thread's copy of the row above; the main thread alone uses them |
| `wineios.drv/cursor_ios.m` | picture | 66 | shared, lock | yes | What the layer shows of the monitor, for the cursor's place and size |

`buttons_down` of `input.c` (A.4) is read without its mutex too since then, so its changes are atomic.

**LLVM and the compiler in `winemetal.so`.** What the first run on the libraries of a real build showed (section 3.1). The files and lines are those of LLVM 15.0.7, below `llvm/lib/`. An option (`cl::opt`) is an object that a static constructor makes when the library loads, and a command line sets it, which no session has. One pass writes some of the options itself, `SampleProfile.cpp`, which is for builds with a profile, and the converter does not run it.

| File | Symbol | Line | Re-index | Hot | What and why |
|---|---|---|---|---|---|
| `Analysis/BranchProbabilityInfo.cpp` | PrintBranchProbFuncName | 57 | once |  | Option |
| `Analysis/ImportedFunctionsInliningStatistics.cpp` | InlinerFunctionImportStats | 26 | once |  | Option |
| `Analysis/ModuleSummaryAnalysis.cpp` | ForceSummaryEdgesCold, FSEC, ModuleSummaryDotFile | 64-74 | once |  | Two options, and the value that FSEC sets |
| `Analysis/ProfileSummaryInfo.cpp` | ScalePartialSampleProfileWorkingSetSize | 37 | once |  | Option |
| `MC/MCParser/MCAsmParser.cpp` | AsmMacroMaxNestingDepth | 24 | once |  | Option |
| `Object/IRSymtab.cpp` | DisableBitcodeVersionUpgrade | 44 | once |  | Option |
| `ProfileData/ProfileSummaryBuilder.cpp` | UseContextLessSummary, ProfileSummaryCutoffHot, ProfileSummaryCutoffCold, ProfileSummaryHugeWorkingSetSizeThreshold, ProfileSummaryLargeWorkingSetSizeThreshold, ProfileSummaryHotCount, ProfileSummaryColdCount | 21-63 | once |  | Options |
| `ProfileData/SampleProf.cpp` | GenerateMergedBaseProfiles | 35 | once |  | Option |
| `Support/Path.cpp` | IsLLVMDriver | 1205 | once |  | Whether LLVM's tools are one program. Nothing in the libraries writes it |
| `Support/regcomp.c` | nuls | 244 | shared |  | Ten zeros, where the parser of a regular expression reads on after an error. Never written |
| `Transforms/IPO/SampleProfile.cpp` | SortProfiledSCC, ProfileInlineGrowthLimit, ProfileInlineLimitMin, ProfileInlineLimitMax, SampleHotCallSiteThreshold, SampleColdCallSiteThreshold | 166-203 | once |  | Options |
| `Transforms/Instrumentation/PGOMemOPSizeOpt.cpp` | MemOPOptMemcmpBcmp | 88 | once |  | Option |
| `Transforms/Utils/CodeLayout.cpp` | EnableExtTspBlockPlacement, ApplyExtTspWithoutProfile | 47-52 | once |  | Options |
| `Transforms/Vectorize/LoopVectorize.cpp` | EnableVPlanNativePath, PrintVPlansInDotFormat | 342-365 | once |  | Options |
| `Transforms/Vectorize/SLPVectorizer.cpp` | RunSLPVectorization | 112 | once |  | Option |
| LLVM's files | _MergedGlobals (240) | made by the compiler | once |  | At -O3 the compiler joins the statics of a file into one variable. DXMT's own files are built without that, so these are LLVM's. The number changes with LLVM and with what the linker takes of it |
| DXMT's Objective-C files | _OBJC_PROTOCOL_$_* (MTLAllocation, MTLBuffer, MTLCommandQueue, MTLDevice, MTLEvent, MTLHeap, MTLResource, MTLSharedEvent, MTLTexture, NSObject) | made by the compiler | once |  | The records of the protocols that the code names. The runtime keeps one of each name for the app |

**New in the process's record, for what other stages brought.** The window of a 32-bit program ([wow64.md](wow64.md) section 2), and what three libraries keep for one process. None of it is a variable of its own, so the list of section 3.3 does not have it.

| File | Symbol | Line | Class | Re-index | Hot | What and why |
|---|---|---|---|---|---|---|
| `unix_private.h`, `wow64_window.c` | wow_base, wow_reservation (`struct ntdll_process`) | 206-207 | Per process | record | yes | Where the window lies, and its handle in the host's table of reservations. The window goes back when the process has ended |
| `crypt32/unixlib.c` | root_certs, root_certs_loaded (`struct crypt32_process`) | 717-718 | Per process | record |  | What A.4 calls root_cert_list and `loaded`. The reaper frees what the process did not take |
| `secur32/schannel_macosx.c` | mutex, sessions, credentials (`struct schannel_process`) | 78-80 | Per process | record |  | Each session is a TLS context with its keys. The reaper frees those that the process leaves |
| `dwrite/freetype.c` | mutex, fonts (`struct dwrite_process`) | 106-107 | Per process | record |  | Each font has a FreeType library of its own, which the reaper frees with it |

**Gone since the readers' tables.** These rows of A.3 name variables that `win32u.so` does not have any more. In S8.1.4 all but the last moved into the process's record (`struct win32u_process`), so that a thread that stops under one of the locks stops no other process:

- `display_lock`, `gpus`, `sources`, `monitors`, `last_query_display_time` and `monitor_update_serial`: each process reads the display's devices from the registry for itself, and again when the serial of its window station has changed;
- `user_mutex`, with `user_lock_thread` and `user_lock_rec`;
- `surfaces_lock` of `dce.c`, and `session_lock`;
- `virtual_monitor`, which is a constant now.

The small window took two of A.4 from `wineios.so`, `mode_width` and `mode_height` of `cursor_ios.m`. The cursor's `picture` has what they said.

`have_pipe2` of A.2 left the iOS build of `ntdll.so` with `pipe2` itself, which iOS has only since version 27 ([runtime-ios.md](runtime-ios.md) section 2).

**Changed since the readers' tables.** The fork has made the change that these rows of A.1 to A.4 ask for, so the list of section 3.3 has the variables as shared:

- `ntdll.so`: `debug_options`, `uctable`, `lctable`, `nfc_table`, `system_locale`, `user_locale`, `system_lcid`, `ignored_files`, `ignored_files_count`, `server_block_set`, `server_start_time`, `supported_machines`, `supported_machines_count`, `native_machine`, `nt_build_dir`, `nt_data_dir`, `paneport_usr2_previous`, `arm64ec_view`, `builtin_modules`, `jit_image_slots`, `jit_image_slot_count`, `jit_pool`, `jit_pool_stats`, `user_shared_data`, `views_tree`;
- `win32u.so`: `user_thread_info_key`, `system_colors`;
- `opengl32.so`: `vk_funcs`, `vk_instance`, `p_vkDestroyInstance`, `vk_devices`, `wgl_lock`.
