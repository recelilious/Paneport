<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# Memory governor

This document describes the memory and thermal governor of the host (C-0004 section 2) and the shell's side of it, as stage M6.3 is building them (see the [L6 brief](stages/L6-2d-game.md)). Where this document and a contract differ, the [contracts](../contracts/README.md) win.

## 1. Scope and state

| Part | Stage | State |
|---|---|---|
| Limit sampler, with the peak and a timeline | S6.3.1 | Built |
| Derivation of the physical memory size reported to Windows | S6.3.2 | Built in the host |
| The fork's report of that size | S6.3.2 | Built; checked by the harness case `memory_report` (section 3) |
| File-backed tier in the host | S6.3.3 | Built, and not opened by the app (section 9) |
| The fork's hook into the tier | S6.3.3 | Built, for single-process mode with the JIT code pool; checked by the harness cases `tier_on`, `tier_refused` and `tier_off` (section 9) |
| Pressure levels in the host, launch check in Paneport.Core | S6.3.4 | Built |
| Pressure and thermal events, and the data of the HUD | S6.3.5 | Built |
| Memory developer screen with the tier canary | M6.3 | Built; the canary is not yet verified on device (section 9) |
| The frame rate limit of a hot device, the player's notices and the refusal in plain words | S8.4.4 | Built (sections 4, 6 and 7) |

Nothing here is verified on a device yet (section 11). The fork's part is in the Wine fork's `dlls/ntdll/unix/` (`paneport.c`, `virtual.c` and `system.c`), through the bridge of [single-process-wine.md](single-process-wine.md).

The host's code is in [src/native/host/governor/](../../src/native/host/governor/README.md), and the shell's in `src/Paneport.Core/Memory/`.

## 2. The sampler

`memory_sampler.c` takes readings that its caller makes with its own clock. It holds no lock and reads nothing, so the tests drive it with a fake clock and fake readings. `governor.c` guards the one sampler of the process with a mutex.

- **A reading** is the budget of [native-host.md](native-host.md) section 7: the footprint, the available memory, their sum as the limit, and the Game Mode flag (a limit of at least 7,936 MiB). No private call is used.
- **Who reads.** The thread `paneport.governor`, from `pp_init` to `pp_shutdown`, and every call of `pp_memory_get_budget` or `pp_memory_get_status` from any thread. All of them are recorded, and each is taken and recorded under the mutex, so their order is the order in which they were taken. `pp_memory_get_budget` still returns a reading made during the call.
- **Cadence.** The thread reads every 2 s. Below 1,229 MiB of headroom (about 1.2 GB, `process_and_memory_model.md` Q7) it reads every 250 ms, until the headroom is 1,357 MiB or more again. A reading by another caller that switches to the fast cadence wakes the thread.
- **Peak and highest limit.** The largest footprint and the largest limit of any reading.
- **Timeline.** One entry covers the readings of 2 s, so the fast cadence does not fill it: the largest footprint, the smallest available memory, the last limit, the highest pressure level and thermal state, and the Game Mode flag of any of them. The newest 1,800 entries are kept, which is one hour.
- **Readings without headroom.** `os_proc_available_memory` returns 0 for a process that is not an app, as in the simulator (`process_and_memory_model.md` Q5), and for an app that is already over its limit. Such a reading counts towards the peak only, and changes no level. An app over its limit is about to be ended, and the readings before it have raised the level.
- **The JIT pool** is part of the footprint once it is authorized (C-0006 section 4). The status shows its size separately: the sum of the regions of the pool registry once the JIT state is ready.

## 3. The physical memory size for Windows

`pp_session_start` derives the size once, from a reading taken then, before the runtime loads (C-0005 section 2). It never uses the device's installed memory (`hw.memsize`).

```
rounded  = limit, rounded to the nearest 256 MiB
reported = max(rounded - 512 MiB, 1024 MiB), and never more than the limit
```

A limit of 0 gives 0, which means that the host has nothing to report. So does a reading with no available memory (section 2): its limit would be the footprint alone.

| Limit | Reported |
|---|---|
| 8,192 MiB (Game Mode; also 8,191 MiB) | 7,680 MiB |
| 6,144 MiB | 5,632 MiB |
| 3,400 MiB (no `increased-memory-limit`) | 2,816 MiB |

- The rounding keeps the value the same when two readings of one limit differ by a few MiB.
- The 512 MiB left out is the upper end of the safety margin of `process_and_memory_model.md` Q7. Engines size their pools from this value, so M6.6 tunes it with the test title: too high makes games allocate too much, and too low makes some refuse to run.
- **No wait for Game Mode in the host.** `pp_session_start` runs on the main thread, which must not block for seconds. The launch check waits instead, when Game Mode decides whether the title fits at all (section 6). A session that starts before Game Mode engaged reports the lower value for its whole life.

The status carries the value (`physical_memory_bytes`), and the host logs it with the limit.

**What Windows sees.** The fork reads the memory through the bridge's `get_memory` (bridge version 4, C-0005 1.3): the size once, when the session starts, and the part of it that is available at each query of the system's performance. The memory manager therefore never calls the host. A later read that fails gives the last available part that a read gave, not none (M6.5). No test reaches that: the host fails the read only when the system does not report the memory budget, which the harness cannot plant without a new test export. The available part is the size less the app's footprint, and never more than the memory still available (`pp_physical_memory_available`). In single-process mode the fork reports:

| Where | Value |
|---|---|
| `NtQuerySystemInformation`, the basic class and its native and emulation forms | `MmNumberOfPhysicalPages`, the size in pages of 4 KiB |
| `NtQuerySystemInformation`, the performance class | `AvailablePages`, the available part in pages; no swap, so the commit limit is the size and the one page that Wine adds so that the page file is larger than the memory |
| `GlobalMemoryStatusEx`, `GlobalMemoryStatus`, `GetPhysicallyInstalledSystemMemory`, `GetPerformanceInfo` | From those two classes, as Wine computes them |
| The shared user data (`KUSER_SHARED_DATA`), `NumberOfPhysicalPages` | `MmNumberOfPhysicalPages`, written once by `paneport_boot`, which runs after the session's start has read the size |

- **An example.** A limit of 6,144 MiB with a footprint of 1,144 MiB gives 5,632 MiB, of which 4,488 MiB are available, and a memory load of 20 %. The harness case `memory_report` plants that reading and checks the values that `memory.exe` prints from the calls it reads (section 8).
- **No size.** When the host had no limit at the session's start, as on a Mac without a planted reading, the size is 0, and the fork reports what upstream Wine reports of the host.
- **No swap.** iOS has none, and a fixed answer keeps the values the same from run to run.

## 4. Pressure levels and thermal state

`pressure.c` derives a level from the headroom, which is the available memory, with hysteresis:

| Level | Entered below | Left from |
|---|---|---|
| Warning | 1,024 MiB | 1,280 MiB |
| Critical | 512 MiB | 768 MiB |

- **iOS's own warnings are used too.** `governor_platform_ios.m` listens to a libdispatch memory pressure source (`DISPATCH_SOURCE_TYPE_MEMORYPRESSURE`), and the level is the higher of the headroom's and the system's. The system can be short of memory while the app is far from its own limit, because RAM is shared (`process_and_memory_model.md` Q6). Which values a device sends, and when, is not yet verified on device.
- **Events.** `PP_EVENT_MEMORY_PRESSURE` (kind 5) carries the new level, and `PP_EVENT_THERMAL_STATE_CHANGED` (kind 6) the new state. Both go through the event queue, so they reach the callback on the host event thread only. An event is posted only for a change from the last one that the queue took; the first reports a departure from normal or nominal. When the queue is full, the next reading tries again.
- **Changes before the app listens** are not repeated. The app reads `pp_memory_get_status` once instead.
- **Thermal state.** The host reads `NSProcessInfo`'s `thermalState` with each reading, so a change is reported within 2 s. Its values are nominal, fair, serious and critical (`ios_platform_constraints.md` section 8).

**What the governor does when the device is hot** (S8.4.4, `thermal_limit.c`). It limits the frame rate, the one lever that works for every game while it runs: fewer frames are less work for the GPU and, in most games, for the CPU and the translator too. The resolution is not touched, because a game reads its monitor when it starts and many do not follow a change.

| Thermal state | The most frames per second |
|---|---|
| Nominal, fair | The title's own cap, or none |
| Serious | 30 |
| Critical | 20 |

- **Why 30 and 20.** Both divide 120 and 60 Hz. The app reports 120 Hz for a ProMotion screen, and a hot phone may run that screen at 60 Hz without telling the app ([game-view-and-overlay.md](game-view-and-overlay.md) section 4), where 40 frames per second would be uneven. A title that already holds itself to 30 gets no relief in the serious state, so the critical state goes lower. On a screen of another rate the limit is the largest divisor of its rate that is not above the number, and the number itself when that divisor is less than two thirds of it.
- **A lower limit at once, a higher one after a minute.** A hotter state counts at the next reading. A cooler one counts when the device has stayed cooler for 60 s, and the limit then answers the hottest state of that minute, so that the rate does not go up and down with a device that hovers between two states.
- **It never raises a cap.** The governor's cap stands beside the session's (`pp_frames_set_cap`), and the pacer takes the lower one ([display-driver.md](display-driver.md) section 6). The overlay blames the heat only when the title's own cap is higher or missing. `pp_frames_get_cap`, version 1.20, gives the cap that counts and the governor's. The host logs each change of its cap, so the session's record holds it.
- **What it does about memory.** iOS ends an app that passes its limit, and the host cannot take memory back from a game. The pool and the game's own memory are not caches. So the governor warns: the event reaches the shell, which asks the caches to let go and tells the player to save (section 7).
- The two rates, the minute and the choice of the lever are choices of this stage, not measurements. A device run with a heavy title shows whether 30 holds the phone out of the critical state (section 11).

## 5. The platform seam

`governor_platform.h` is all that the governor asks of the system besides the memory budget: the thermal state, and the system's reports of pressure. `governor_platform_ios.m` reads iOS. `governor_platform_stub.c`, of the macOS builds, holds what `pp_test_set_thermal_stub` and `pp_test_report_system_pressure` set, so that no test depends on the state of the machine that runs it.

The interface additions raise the minor ABI version to 10: `pp_memory_get_status`, `pp_memory_get_timeline`, their structs, the two event kinds and the two test exports. Version 9 belongs to stage M5.2.

## 6. The launch check

`LaunchMemoryCheck` in Paneport.Core runs before JIT is set up. It refuses a title when what the launch needs exceeds the memory limit:

| Part | Value |
|---|---|
| The app's footprint | From the reading |
| The JIT pool that the launch will request | The title's `jitPoolMiB` or 512 MiB, within C-0006 section 4; 0 when the pool is mapped and so in the footprint |
| The session's own start-up cost | 512 MiB, **not yet measured** |
| The game | The title's `memoryEstimateMiB` (C-0008 section 2) |
| Safety margin | 384 MiB, inside the 300 to 500 MB of `process_and_memory_model.md` Q7 |

- The message of a refusal is for the player (S8.4.4): what the game needs and what iOS allows, in GB, and what they can do. When the game would fit at the Game Mode level, that is to turn Game Mode on; when the limit is far below the expected one, it is to look at Diagnostics; otherwise it says that closing other apps does not help. The need is rounded up and the limit down, so that the two never read as the same number. The log gets every part of the sum.
- **Free space** is not checked at a launch. The file-backed tier needs free space (section 9), but the app does not open it, so a full volume takes nothing from a game today. The stage that opens the tier adds the check.
- A title with no estimate starts, and the governor watches it. So does every title when the limit is unknown (no available memory).
- **Game Mode.** When a title does not fit but would at 8,192 MiB, the check reads again every 500 ms for up to 10 s. It does not wait when the level is reached already, or when the limit is below 5,632 MiB (`MemoryLimitCheck`), which points to a missing entitlement.
- The start-up cost is a placeholder. The brief asks this document to give a measured value, which needs a session on a device; M6.6 measures it and corrects the constant.

M6.5's launch flow calls the check; connecting it is for M6.5 or M6.6.

## 7. The shell's reaction and the HUD's data

`MemoryWatch` in Paneport.Core follows the two events. Its first reading gives the level and the thermal state; after that they come from the events only, and a refresh updates the numbers. It keeps the level, the thermal state and the latest `MemoryStatus` (limit, available memory, footprint, peak, highest limit, JIT pool, reported physical memory, Game Mode flag), which is the data that the performance HUD of M6.5 shows. It logs each change and raises `ReleaseRequested` when the pressure rises.

**What the player sees while they play** (S8.4.4). `GameOverlayViewModel.NoticeText` is a line at the top of the game, above the HUD's lines and shown with or without the HUD. While the memory pressure is critical it says that memory is nearly full and to save the game now, because iOS may close Paneport. When the governor begins or tightens a limit for heat, it says so for about ten seconds, and the HUD names the limit and its reason for as long as it holds. `SessionMonitor.Limit` reads the limit once a second (`IFrameSource.ReadLimit`); with a host older than interface 1.20 it stays empty, with one warning in the log.

Paneport.Core owns no cache yet that is large enough to matter, so nothing subscribes to `ReleaseRequested`. A stage that adds one subscribes there. The research's target for the shell while a game runs is 150 MB or less (roadmap, risk 4), which M6.6 measures.

Both app heads create the watch at startup. The iOS head maps `pp_memory_get_status` through `HostExports`, so that a host older than interface 1.10 gives a failed call.

The timeline is bound in Paneport.Interop (`NativeHost.GetMemoryTimeline`) but not yet part of Paneport.Core's host interface, because nothing there reads it. The stage that exports a measurement adds it.

## 8. Tests

| Test | What it shows |
|---|---|
| `test_memory_sampler` | Fake clock and readings: the cadence switches to 250 ms and back, the Game Mode flag only at the level, the peak, readings without headroom, merged and dropped timeline entries |
| `test_memory_pressure` | The thresholds with hysteresis, a footprint series under a limit, the higher of headroom and system |
| `test_thermal_limit` | The cap of each thermal state on screens of several rates; a hotter state at once, a cooler one after a minute, a device that hovers, and the hottest state of the minute, with injected readings and times (S8.4.4) |
| `test_governor.heat_limits_the_frame_rate`, `limit_ends_with_the_governor` | An injected thermal state sets the pacer's cap at the next reading, beside the session's cap, and the limit ends when the governor stops |
| `test_frames.lower_of_the_two_caps_counts` | The lower of the two caps paces the presents, and neither replaces the other |
| `GameOverlayViewModelTests` in `Paneport.UI.Tests` | The notices for heat and for critical memory, from injected events, and the HUD's line |
| `test_physical_memory` | The formula, jitter, small, unknown and huge limits |
| `test_memory_tier` | The unlinked file, commits that read back and free, split commits, freed blocks, a released page's fault on the guest path, refusals and commits from many threads. The punched blocks are checked on the macOS volume of CI, not on iOS |
| `test_governor` | Events from readings of many threads and from the governor's own thread arrive on the event thread; thermal and system changes; the status and the timeline with smaller and larger `struct_size`; invalid arguments; the fast cadence after another caller reads near the limit; no event or platform report after `pp_shutdown`; no memory size from a reading without available memory. Runs under `asan-ubsan` and `tsan` |
| `test_session.session_fixes_the_memory_it_reports` | A session fixes the size at its start, and the status shows it beside the pool's |
| `test_session.fork_reads_the_memory_it_reports`, `test_physical_memory.available_follows_the_footprint` | The bridge's `get_memory` through the fake fork: the fixed size, the available part as the footprint changes, and its invalid arguments |
| `test_memory_tier`, its export cases | The test exports of version 1.11: open, read and close, the canary's read-back and release, and its refusals |
| `Paneport.Interop.Tests` | The layout of the three structs, the status, the timeline and the events through the bindings, and the tier's canary and its verdict |
| Harness case `memory_report` | With a planted reading of 5,000 MiB available and 1,144 MiB of footprint, `memory.exe` prints 5,632 MiB, 4,488 MiB of it available, in single and pool mode. It reads `GlobalMemoryStatusEx`, `GlobalMemoryStatus`, `GetPhysicallyInstalledSystemMemory`, `GetPerformanceInfo` and the basic and performance classes of `NtQuerySystemInformation`; it does not read the basic class's native and emulation forms or the shared user data |
| Harness case `smoke` | `smoke.exe` prints the same eight memory lines as `memory.exe`, with the same planted reading, in one session with an image, a tone and a gamepad script (S6.0.1) |
| Harness cases `tier_on`, `tier_refused`, `tier_off` | `tier.exe` commits 256 MiB in blocks of 16 MiB, fills, reads back, protects, decommits and frees them. With the tier open, the tier backs the 256 MiB, gives back the reservation's 128 MiB when they are decommitted, and the rest when they are freed; with a tier that refuses every commit, it backs nothing and counts the refusals; with the tier closed, nothing changes. The program's output is the same in all three, and none of them faults. The first two run in pool mode only |
| `Paneport.Core.Tests` (`Memory/`) | The launch check with fake budgets and estimates and its wait, and events that become the HUD's data |

## 9. The file-backed tier

`host/tier/` puts large writable guest commits into a shared mapping of a file. iOS is reported to write the dirty pages of such a mapping back to the file and not to charge them to `phys_footprint` (`process_and_memory_model.md` Q6). That is not yet verified on device, so **nothing in the app opens the tier**: it is off by default. The runtime harness opens it for its tier cases, and the memory developer screen's canary opens one of its own and closes it again.

- **Backing file.** `pp_tier_open` creates a file in the directory it is given, `Library/Caches/Paneport/` in the app (C-0004 section 4, version 1.4), and unlinks it at once, so that nothing remains after the process ends. The file is sparse. Its offsets are never used twice, so a new commit reads zeros whether or not the blocks of an old one could be freed.
- **Which commits.** The fork decides (below). The tier takes those of at least 1 MiB, aligned to the host's page (16 KiB on the iPhone), and maps them readable and writable.
- **Mapping.** The caller owns the address space. `pp_tier_map` replaces a range that the caller reserved with pages of the file. After any failure the caller commits the range as anonymous memory instead.
- **Release.** `pp_tier_unmap` replaces the tier's pages inside a range with inaccessible anonymous memory, which stays reserved, then frees their blocks with `fcntl`'s `F_PUNCHHOLE`. A part of a commit may be given back, and pages of the range that are not the tier's stay as they are.
- **Accounting.** The mapped bytes and their peak, the commits and runs of pages, what the file takes on the volume, refused commits and failed hole punches.
- **Limits.** At most 512 commits at once. A commit is refused unless the volume's free space covers it, what earlier commits have not written yet, and a reserve of 1 GiB, because a write that finds the volume full would fault.
- **Faults.** Each commit registers one guest reservation ([signals.md](signals.md) section 4), which goes when the last of its pages is given back.

**The fork's hook.** `dlls/ntdll/unix/virtual.c` of the Wine fork offers the tier a commit through the bridge's `tier_map` (bridge version 4) when all of these hold:

- The session runs in single-process mode with the JIT code pool, as every session on a device does. Nothing outside the pool is executable there, so the pages of a commit never need to run, and a later change of their protection, an executable one included, works on the file's mapping as on any other. The harness's single mode without a pool, where FEX maps its own executable memory, never offers the tier anything.
- The commit is private memory of `NtAllocateVirtualMemory`, in a view that is not a system view, the pool, an image in the pool, ARM64EC memory, a placeholder or write-watched memory. Images, sections and thread stacks never come this way.
- Its protection is readable and writable and nothing else: not executable, not copy-on-write, not a guard page.
- It is fresh: the view was reserved and committed at once, or none of the commit's whole host pages was committed before. A commit into a range that holds committed pages stays ordinary memory, so a page is never moved while it holds data.
- Its whole host pages, inward from its ends, come to at least `PP_WINE_TIER_MIN_COMMIT_BYTES`, 1 MiB. Only those pages go to the tier; the parts of host pages at the ends stay ordinary memory.

A view with pages in the tier is marked, and gives the tier its whole host pages back through `tier_unmap` before Wine decommits, frees or unmaps them itself, so that the tier's records always match the address space. When the tier is off or refuses the commit, the commit stays the ordinary memory that Wine had already mapped. When the system refused the tier's mapping, the fork maps ordinary memory over the range again, and ends the session if it cannot. At the end of a process the fork logs how many commits went to the tier, their bytes, and how many the tier refused or found off.

**When it is turned on.** Only after the device check has passed (L6 brief, M6.3: a canary writes 512 MiB through the tier and the footprint grows by less than 64 MiB) and recelilious has decided to switch the default on. Until then nothing in the app opens the tier; the stage that turns it on opens it at session start.

**The canary.** The device test flavor's developer page Memory shows the governor's status (limit, available memory, footprint, peak, highest limit, Game Mode flag, thermal state, pressure, JIT pool and the size reported to Windows) and runs `pp_test_memory_tier_canary` with 512 MiB in `Library/Caches/Paneport/tier-canary/`. The canary opens the tier there, reserves a range, commits it through the tier in pieces of at most 64 MiB, writes every word, reads every page back, gives every page back and closes the tier, and reports the footprint before, filled and after, what the file took on the volume, the pages that did not read back and what the tier still backed. The page says PASS when the footprint was read before and with every byte written, it grew by less than an eighth of what was written, every page read back and nothing stayed in the tier. A footprint that the system did not report reads as 0 and fails the canary.

**Canary result:** not yet verified on device.

## 10. Interface

See `paneport/memory.h`. `pp_memory_get_status` takes a reading and returns the governor's whole view. `pp_memory_get_timeline` copies the newest entries that fit, the oldest first, stepping through the caller's array by the `struct_size` of its first entry. Both work without `pp_init`, as `pp_memory_get_budget` does; only the thread and the events need it.

The fork's side is in `paneport/wine_bridge.h`, version 4: `get_memory` with `pp_wine_memory_t`, and `tier_map` and `tier_unmap`. The test builds' tier exports of version 1.11 are in `paneport/testing.h` ([native-host.md](native-host.md) section 9).

## 11. Not yet verified

- The file-backed tier on a device: how its pages are charged, whether `F_PUNCHHOLE` frees blocks there, and how it performs. The canary of section 9 answers the first.
- The fork's report and its hook on a device. Both run in the harness on macOS only; how games size their pools from the reported memory is M6.6's question.
- On a device: the readings under real pressure, when Game Mode raises the limit, the values of the libdispatch memory pressure source, the thermal state, and the start-up cost of a session.
- The pressure thresholds, the margin and the reserve are choices from the research, not from measurements of Paneport.
- The governor's limit on a device: whether 30 and 20 frames per second let a hot phone cool down, whether a minute is long enough, and how the change feels in a game.

## 12. Sources

- Research note [process_and_memory_model.md](../research/process_and_memory_model.md), Q5 (processes that are not apps), Q6 (limits, Game Mode, the file-backed tier) and Q7 (sampling near the limit, the safety margin, the memory to report to Windows).
- Research note [ios_platform_constraints.md](../research/ios_platform_constraints.md), sections 4 and 8 (the memory entitlement, the thermal state).
- The names of Apple's APIs come from those notes and from Apple's SDK: `os_proc_available_memory`, `task_info` with `TASK_VM_INFO`, `NSProcessInfo`'s `thermalState` and libdispatch's memory pressure source. Their behaviour on a device was not checked in this stage.

- `F_PUNCHHOLE` and `fpunchhole_t`: the `fcntl(2)` manual page of macOS, read in a mirror of it (<https://leancrew.com/all-this/man/man2/fcntl.html>, dated 2021), because Apple's own copy could not be loaded. It says that offset and length are multiples of the file system's block size, that the region reads zeros afterwards and that the file keeps its length. The 16 KiB pages of the tier satisfy the alignment.

No code of any other product was read or used for the governor (C-0001 section 6).
