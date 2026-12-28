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
- **Cadence.** The thread reads every 2 s. Below 1,639 MiB of headroom it reads every 250 ms, until the headroom is 1,767 MiB or more again ("The basis of the cadence" below). A reading by another caller that switches to the fast cadence wakes the thread.
- **Peak and highest limit.** The largest footprint and the largest limit of any reading.
- **Timeline.** One entry covers the readings of 2 s, so the fast cadence does not fill it: the largest footprint, the smallest available memory, the last limit, the highest pressure level and thermal state, and the Game Mode flag of any of them. The newest 1,800 entries are kept, which is one hour.
- **Readings without headroom.** `os_proc_available_memory` returns 0 for a process that is not an app, as in the simulator (`process_and_memory_model.md` Q5), and for an app that is already over its limit. Such a reading counts towards the peak only, and changes no level. An app over its limit is about to be ended, and the readings before it have raised the level.
- **The JIT pool** is part of the footprint once it is authorized (C-0006 section 4). The status shows its size separately: the sum of the regions of the pool registry once the JIT state is ready.

**The basis of the cadence.** The first version of this section read every 250 ms below 1,229 MiB. Both numbers came from Q7 of the research note, and that line was read when the section was written. Since 2026-12-22 the note marks it as resting on source files of an existing product, so it is no basis for a design (C-0001 section 6). The numbers were therefore worked out again on 2026-12-22, from Apple's documentation, Apple's open source and our own records (section 12).

What Apple says:

- `os_proc_available_memory` returns the current limit less the footprint at the time of the call. The limit can change while the app runs, the value is not to be cached, and it is 0 once the app is over its limit. So the value has to be read again and again, and a reading over the limit comes too late.
- An app that exceeds its limit is terminated.
- In XNU the limit is a limit on the task's `phys_footprint` ledger. A process over a hard limit is killed at once, on the thread whose new page crossed it. No cadence can come between a fast allocation and the kill; the sampler only shows an approach that lasts longer than one wait.
- XNU warns a process when its footprint reaches 80 % of the limit, so when 20 % of the limit is left.

What our runs on the iPhone show:

- The limit is 6,144 MB before Game Mode and 8,192 MB with it, and it was 8,192 MB while the programs of L5 ran in front ([L1](../evidence/2026-11-30-l1-app-on-iphone.md), [L4](../evidence/2026-12-18-l4-first-program.md), [L5](../evidence/2026-12-20-l5-one-triangle.md)).
- The largest rise on record is in launch 3 of `951c943c` (L4): from 178 MiB to 674 MiB at the session's start, so 496 MiB. The launch's peak was 711 MB, at a time that the record does not give. If the peak belongs to the same rise, the rise was 533 MiB. This section uses 533 MiB, the cautious upper bound. The record does not say how long the rise took.
- No run came near the limit. The largest footprint on record is 865 MB (L5), and no record has a memory warning or a kill.

The threshold follows from two conditions:

| Condition | Calculation | Headroom |
|---|---|---|
| The fast cadence is on when the kernel itself calls the app close to its limit | 20 % of 8,192 MiB, the largest limit on record (at 6,144 MiB it is 1,228.8 MiB) | 1,638.4 MiB |
| A rise as large as the upper bound above, if it fell into one slow wait of 2 s, does not pass the warning level of section 4 unseen | 1,024 + 533 MiB | 1,557 MiB |

The larger one, rounded up, is 1,639 MiB. It meets both conditions at either limit. The old 1,229 MiB met the first only at 6,144 MiB, and never the second: 1,229 - 533 = 696 MiB, which is below the warning level, and with the 496 MiB of the session's start it is 733 MiB, which is below it too. The fast cadence ends 128 MiB higher, at 1,767 MiB, so that a footprint that moves around the threshold does not switch it each time. The 128 MiB are a choice.

Both conditions cover a footprint that grows under a fixed limit. They do not cover a change of the limit. The L5 record has 6,144 MiB around the trips to the background and 8,192 MiB otherwise, so the headroom can fall by 2,048 MiB at once while the footprint stays the same: from 2,900 MiB, for example, to 852 MiB. Such a drop can pass the warning level within one slow wait, and the next reading, up to 2 s later, is the first to show it.

**What has no basis yet.** No record has the rate at which a footprint grows near the limit. The three numbers below are therefore choices, and this is the growth up to which each of them holds:

| Number | Holds up to | Calculation |
|---|---|---|
| 2 s between slow readings | 307 MiB/s: a slow wait that starts at the threshold ends above the warning level | (1,639 - 1,024) / 2 |
| 250 ms between fast readings | 2,048 MiB/s: at least one reading falls between the critical level and the limit | 512 / 0.25 |
| The levels of section 4 | Not known | The time that a release of caches takes was not measured |

The 250 ms stay because nothing measured supports another value, not because something supports them. The rise on record does not settle it. At the upper bound of 533 MiB it is 267 MiB/s when spread over 2 s, but it would be 2,434 MiB/s within the 219 ms of that launch's run, which is too fast for 250 ms. With 496 MiB the two rates are 248 and 2,265 MiB/s, and the answer is the same. Section 11 names the measurement that would settle all three.

## 3. The physical memory size for Windows

`pp_session_start` derives the size once, from a reading taken then, before the runtime loads (C-0005 section 2). It never uses the device's installed memory (`hw.memsize`).

**The basis of that rule.** The first version of this section took it from a line of Q7 of the research note, which the note now marks as resting on source files of an existing product. Its basis is C-0005 section 2, which has the host derive the size from the memory limit, and Apple's documentation (section 12): the limit does not necessarily correspond to the device's physical memory, and an app over its limit is terminated. A guest's memory is the app's memory, so a program that used all of a larger reported size would end the app. How much a real game allocates because of this value is on no record of ours; M6.6 looks at it.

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
- The 512 MiB left out are a choice without a basis yet (section 11). M6.6 tunes them with the test title: a reported size that is too high can make a game allocate too much, and one that is too low can make it refuse to run.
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

- **iOS's own warnings are used too.** `governor_platform_ios.m` listens to a libdispatch memory pressure source (`DISPATCH_SOURCE_TYPE_MEMORYPRESSURE`), and the level is the higher of the headroom's and the system's. The system can be short of memory while the app is far from its own limit, because RAM is shared (`process_and_memory_model.md` Q6). The system's part counts for a minute at most ("What counts as the system's pressure" below). Which values a device sends, and when, is not yet verified on device.
- **iOS's warning about the app's own limit does not count.** The kernel sends it as a critical report too, at 80 % of the limit. The headroom already gives the level that this warning is about.
- **Events.** `PP_EVENT_MEMORY_PRESSURE` (kind 5) carries the new level, and `PP_EVENT_THERMAL_STATE_CHANGED` (kind 6) the new state. Both go through the event queue, so they reach the callback on the host event thread only. An event is posted only for a change from the last one that the queue took; the first reports a departure from normal or nominal. When the queue is full, the next reading tries again.
- **Changes before the app listens** are not repeated. The app reads `pp_memory_get_status` once instead.
- **Thermal state.** The host reads `NSProcessInfo`'s `thermalState` with each reading, so a change is reported within 2 s. Its values are nominal, fair, serious and critical (`ios_platform_constraints.md` section 8).

**What counts as the system's pressure.** A critical report can mean two things. By XNU's and libdispatch's public source (section 12):

- **The app's own limit.** The kernel warns an app each time its footprint passes 80 % of its limit, "the mark" below. On iOS it sends a source that asked for critical reports a critical one, and ours asks for them. It sends nothing when the footprint falls again. It warns again after each new passing, and after each change of the limit when the footprint is above 80 % of the new one.
- **The whole system.** The kernel reports a level of the system's pressure to an app once. It leaves at least 25 s between two reports of the same level, unless a normal report came between them, and repeats a level that does not change only after 30 minutes. When the pressure ends, an app that was told of it gets a normal report.
- libdispatch passes the kernel's value on. It has a value that means the app's limit alone, but not in its public header, so we do not ask for it.

The first version of the governor took every report for the system's. Under a limit of 8,192 MiB the level then became critical at 1,638 MiB of headroom and stayed so for the rest of the session, and the notice of section 7 would have stood on the screen all that time.

`pp_pressure_report` in `pressure.c` now tells the two apart. The governor takes a reading when a report arrives, and the rule uses that reading and the ones before it:

| Report | Footprint | What happens |
|---|---|---|
| Critical | Within 256 MiB of the mark | The app's own warning, however often it comes |
| Critical | Further above the mark, and the warning of this passing has not come yet | The app's own warning |
| Critical | Fallen again, less than 2 s after a reading for which one of the rows above held | The app's own warning |
| Critical | Anything else, or no known headroom | The system's level |
| Warning or normal | Any | The system's level: the kernel never sends the app's own warning with these values to a source that asks for critical reports |

- **The app's own warning changes nothing** but the reading that comes with it. The level stays the headroom's.
- **A report of the system lapses after 60 s** unless another one follows, and a normal report ends it at once. The normal report is the regular end. The minute is for a report that gets none, such as an own warning that the rule did not recognize.
- **The level follows each report of the system at once.** A warning or a normal report replaces a critical one when it comes. A system that goes in and out of critical therefore makes the level do the same, and the notice of section 7 comes and goes with it. A shortest time for a critical level would prevent that. It would be a decision of its own, and no record shows a need for it yet.
- **Why 60 s.** The minute only ends a report that nothing follows. What the level asks for is done by then: the caches are asked to let go when it rises, and the player was told to save. It is longer than the 25 s above, so critical reports at that pace, with nothing between them, keep the level without a gap. The price is that the level falls while a pressure that lasts longer is still there. The minute is a choice.
- **Why 256 MiB.** A footprint that moves around the mark raises a warning each time, and readings do not see each passing. Further above the mark, the warning of a passing that no reading sees counts as the system's. For that, the footprint must fall below the mark and rise to more than 256 MiB above it within one wait of 250 ms, so by 1,024 MiB/s or more. What is on record does not rule that out (section 2). The level is then critical for a minute at most.
- **A warning that finds the footprint below the mark again** belongs to a passing that is over. The kernel warns again at the next passing, so the rule goes on expecting that warning.
- **A drop of the limit needs no rule of its own.** On the way to the background the limit falls from 8,192 to 6,144 MiB. A footprint that survives this was at 75 % of the old limit at most, so its next warning is still to come, and it is the app's own. When the limit is back, the same footprint is below the mark again.
- **Without a known headroom**, or when the reading fails, a critical report counts, and lapses like any other. An app that is over its limit reads 0 too, and keeps the level of the readings before.
- **What the rule cannot tell.** Near the mark, a critical report about the system looks like the app's own and is left out. So is the first one further above the mark, if the app's own never came. The other way round, an own warning that the app receives more than 2 s late, for example because iOS suspended it in between, counts as the system's for a minute. In every case the headroom goes on giving its own level.

**Which frame rate cap applies in each thermal state** (S8.4.6, which replaced the governor's two rates of S8.4.4). Capping the frame rate is the one lever that works for every game while it runs: fewer frames are less work for the GPU and, in most games, for the CPU and the translator too. The resolution is not touched, because a game reads its monitor when it starts and many do not follow a change. The user chooses a preset for all titles, which the user's defaults keep, and the preset says which cap applies in each thermal state, a cool phone's too. The page of a title's graphics settings can give that title a preset of its own (`graphics.heatPreset`, C-0008 1.3), which only the device layer and the user's defaults hold; a title with Custom takes the app's two points. The presets are:

| Preset | Points | Nominal | Fair | Serious | Critical |
|---|---|---|---|---|---|
| Power saving | 60, 30 | 60 | 40 | 30 | 24 |
| Balanced, the default | 80, 40 | 80 | 60 | 40 | 30 |
| Performance | 120, 60 | 120 | 80 | 60 | 40 |
| Custom | Two rates from 24 to 120 that the user sets, the hot one not above the cool one; 80 and 40 at first | | | | |

- **A screen of 60 Hz** gets only no cap and 30, the one rate below its own that it paces evenly, so the steps of 40 and 24 are 30 there.
- **The curve.** A preset has two points, the rate of a cool phone and of a hot one. Nominal is x = 1, fair 2, serious 3 and critical 4, and the frame time is linear in x: at the first point it is that of the cool rate, at x = 3 that of the hot rate. The cap is the nearest of 120, 80, 60, 40, 30 and 24 to the curve's rate, in frames per second, and a tie takes the lower; none lies below 24. A step at or above the screen's refresh rate means no cap, and so does 120 while that rate is unknown (`HeatCurve`).
- **The title's own "Frame rate limit" goes first.** A session with a cap of its own keeps it in every state, so that heat never slows a game below the rate set for it. A limit at the screen's refresh rate or above it, such as "No limit" chosen over a reviewed limit, is none. The heat cap paces a session without one. The host takes the four caps from `pp_frames_set_heat_caps`, version 1.25, and uses them as given ([display-driver.md](display-driver.md) section 6). Until it is called they are none, none, 40 and 30. They count only while the governor runs, from `pp_init` to `pp_shutdown`; set outside that, they are kept for the next start.
- **Who sets them.** `SessionMonitor` sets the preset's caps before the session starts, again once the screen's rate is known, and when a measurement starts and ends. A gate measurement always runs under Balanced. The session's record names the preset.
- **The game's own rate** (`OwnRateRecognizer`, `HeatSession`). A cap never slows a game's action: a rate that a title without a "Frame rate limit" holds by itself raises each cap to it, and no cap stays no cap. The frame times that the session collects are looked at in windows of 10 s, without the time away from the app. A window is steady when its mean rate is within 1 % of 24, 25, 30, 50 or 60 and at least 95 % of its frames are within 2 ms of that rate's frame time, and it counts only while the cap in force is above that rate, or there is none, so that Paneport's own cap is never taken for the game's. Three steady windows in a row make the rate the game's own; of several the highest counts, so that a cutscene at 30 does not lower a game at 60. A rate equal to the screen's is none. The rate is kept in `own-rates.json` beside the app's settings, with the title's identity and nothing else, so the next session has it from its start; a higher rate replaces it and a lower one never does. Removing an imported title forgets it. A Steam title keeps it through a removal, as it keeps its other device settings.
- **The trial.** On a warm phone our own cap of 60 hides whether the game holds 60, and a menu at 30 can be recognised before the game's 60 has shown. So before a cap below 60 applies to a title without a limit whose rate is unknown, or known below 60, also a remembered one, the caps are lifted for 30 s of play, three windows, once in a session. Only a game that has presented for 30 s gets it, so that loading does not use it up, and until it has ended no cap below 60 applies. Only frames that the host paced with no cap below 60 count in it: the host keeps the cap of a critical phone for a minute after it has cooled, and the three windows start once that cap is gone. A rate recognised in it counts, and a higher one replaces the known rate; otherwise the known rate, if any, raises the preset's caps as above. At critical there is no trial: the preset's cap, raised to a known rate, applies and the trial stays for later. None runs while a measurement does, and a running one ends without counting when a measurement starts or the phone becomes critical; during a measurement no cap is held at 60.
- **A lower cap at once, a higher one after a minute.** A hotter state counts at the next reading. A cooler one counts when the device has stayed cooler for 60 s, and the cap then answers the hottest state of that minute, so that the rate does not go up and down with a device that hovers between two states (`thermal_limit.c`).
- **What the player is told** is in section 7. `pp_frames_get_cap` gives the cap that paces and the heat cap of the state. The host logs each change of the heat cap that paces, so the session's record holds it.
- **80 frames per second** does not divide 120 Hz evenly, so while the cap is 80 the game screen asks iOS for 80 Hz ([display-driver.md](display-driver.md) section 6).
- **What it does about memory.** iOS ends an app that passes its limit, and the host cannot take memory back from a game. The pool and the game's own memory are not caches. So the governor warns: the event reaches the shell, which asks the caches to let go and tells the player to save (section 7).
- The presets, the steps, the minute and the choice of the lever are recelilious's choices of 2026-12-24, not measurements. A device run with a heavy title shows whether they keep the phone out of the critical state (section 11).
- **What the first game on a device showed** ([L6 record](../evidence/2026-12-24-l6-2d-game.md) of 2026-12-24). It ran with the governor's first limit, 30 frames per second at serious (S8.4.4). The state became serious after six minutes, and the limit came at once. In the next 5:19 at 30 frames per second it stayed serious, and never became critical. It fell to fair while the app was in the background. This game's speed follows its frame rate, so with the limit it ran at about half its speed. Therefore a cap now never goes below a rate that is known to be the game's own.

## 5. The platform seam

`governor_platform.h` is all that the governor asks of the system besides the memory budget: the thermal state, and the system's reports of pressure. `governor_platform_ios.m` reads iOS. `governor_platform_stub.c`, of the macOS builds, holds what `pp_test_set_thermal_stub` and `pp_test_report_system_pressure` set, and passes a report on without saying what it is about, as iOS does, so that no test depends on the state of the machine that runs it.

The interface additions raise the minor ABI version to 10: `pp_memory_get_status`, `pp_memory_get_timeline`, their structs, the two event kinds and the two test exports. Version 9 belongs to stage M5.2.

## 6. The launch check

`LaunchMemoryCheck` in Paneport.Core runs before JIT is set up. It refuses a title when what the launch needs exceeds the memory limit:

| Part | Value |
|---|---|
| The app's footprint | From the reading |
| The JIT pool that the launch will request | The title's `jitPoolMiB` or 512 MiB, within C-0006 section 4; 0 when the pool is mapped and so in the footprint |
| The session's own start-up cost | 512 MiB, **not yet measured** |
| The title's session | The title's `memoryEstimateMiB`, which covers every program of the session: the game, its helpers and, on the Dock path, the Dock host (C-0008 section 2). |
| Safety margin | 384 MiB, a choice without a basis yet (section 11) |

- The message of a refusal is for the player (S8.4.4): what the game needs and what iOS allows, in GB, and what they can do. When the game would fit at the Game Mode level, that is to turn Game Mode on; when the limit is far below the expected one, it is to look at Diagnostics; otherwise it says that closing other apps does not help. The need is rounded up and the limit down, so that the two never read as the same number. The log gets every part of the sum.
- **Free space** is not checked at a launch. The file-backed tier needs free space (section 9), but the app does not open it, so a full volume takes nothing from a game today. The stage that opens the tier adds the check.
- A title with no estimate starts, and the governor watches it. So does every title when the limit is unknown (no available memory).
- **Game Mode.** When a title does not fit but would at 8,192 MiB, the check reads again every 500 ms for up to 10 s. It does not wait when the level is reached already, or when the limit is below 5,632 MiB (`MemoryLimitCheck`), which points to a missing entitlement.
- The start-up cost is a placeholder. The brief asks this document to give a measured value, which needs a session on a device; M6.6 measures it and corrects the constant.

M6.5's launch flow calls the check; connecting it is for M6.5 or M6.6.

## 7. The shell's reaction and the HUD's data

`MemoryWatch` in Paneport.Core follows the two events. Its first reading gives the level and the thermal state; after that they come from the events only, and a refresh updates the numbers. It keeps the level, the thermal state and the latest `MemoryStatus` (limit, available memory, footprint, peak, highest limit, JIT pool, reported physical memory, Game Mode flag), which is the data that the performance HUD of M6.5 shows. It logs each change and raises `ReleaseRequested` when the pressure rises.

**What the player sees while they play** (S8.4.4). `GameOverlayViewModel.NoticeText` is a line at the top of the game, above the HUD's lines and shown with or without the HUD. While the memory pressure is critical it says that memory is nearly full and to save the game now, because iOS may close Paneport. That is so while the headroom is at the critical level of section 4, and for at most a minute after a critical report about the system. Passing 80 % of the limit alone does not show it. When a heat cap that paces begins or tightens while the phone is serious or critical, it says so for about ten seconds; a preset's cap for a cool phone is not announced, and neither is a cap that only meets the game's own rate. Each time the phone becomes critical, whether or not a cap applies, it says for as long "The phone is very hot. Take a break, or lower the game's resolution."; that notice goes before the one of a limit, and the two never show together. With the developer mode on, the HUD names the limit for as long as it holds: the title's own as it is, a heat cap that the game's own rate holds up with "the game's own rate", another heat cap with "by the heat preset", or with "because the phone is hot" in the serious and critical states and while the host still holds their cap. `SessionMonitor.Limit` reads the limit once a second (`IFrameSource.ReadLimit`); with a host older than interface 1.20 it stays empty, with one warning in the log.

Paneport.Core owns no cache yet that is large enough to matter, so nothing subscribes to `ReleaseRequested`. A stage that adds one subscribes there. The target for the shell while a game runs is 150 MB or less. It is a choice without a basis yet (section 11), and M6.6 measures the shell against it.

Both app heads create the watch at startup. The iOS head maps `pp_memory_get_status` through `HostExports`, so that a host older than interface 1.10 gives a failed call.

The timeline is bound in Paneport.Interop (`NativeHost.GetMemoryTimeline`) but not yet part of Paneport.Core's host interface, because nothing there reads it. The stage that exports a measurement adds it.

## 8. Tests

| Test | What it shows |
|---|---|
| `test_memory_sampler` | Fake clock and readings: the cadence switches to 250 ms and back, the Game Mode flag only at the level, the peak, readings without headroom, merged and dropped timeline entries |
| `test_memory_pressure` | The thresholds with hysteresis, a footprint series under a limit, the higher of headroom and system. With injected readings, reports and times, the rule of section 4: the app's own warning before, at and after the mark under both limits; a report that comes after many readings, or after the footprint has fallen; a footprint that passes the mark again and again, or moves around it; two reports in a row; the limit's drop in the background; reports of the system, their end after a minute and one every 25 s; and no known headroom |
| `test_thermal_limit` | The cap of each thermal state and the tables that are refused (S8.4.6); a hotter state at once, a cooler one after a minute, a device that hovers, and the hottest state of the minute, with injected readings and times (S8.4.4) |
| `test_governor.heat_limits_the_frame_rate`, `limit_ends_with_the_governor` | An injected thermal state sets the heat cap at the next reading, new heat caps take effect at once, the session's own cap goes first, and the heat cap ends when the governor stops |
| `test_frames.own_cap_goes_before_the_heat_cap` | The session's own cap paces the presents; without one the heat cap does |
| `HeatCurveTests`, `HeatChartTests`, `SessionMonitorTests` in `Paneport.Core.Tests` | The twelve caps of the presets, ties, Custom's points and refresh rates; the curve that the page of the frame rate by heat draws ([native-pages.md](native-pages.md) section 25), against the caps of every pair of points; the caps given to the host before the session, during a measurement and after it, and what the limit says about the heat |
| `HeatSessionTests`, `FileOwnRateStoreTests` | The own rate and the trial on made-up times: a cutscene, our own cap, loading, a warm first start with a game at 60 and at 90, a menu at 30 before a game at 60, a trial right after the critical state, a remembered rate, a trip out of the app, a measurement, and a broken file |
| `GameOverlayViewModelTests` in `Paneport.UI.Tests` | The notices for heat and for critical memory, from injected events, and the HUD's line |
| `test_physical_memory` | The formula, jitter, small, unknown and huge limits |
| `test_memory_tier` | The unlinked file, commits that read back and free, split commits, freed blocks, a released page's fault on the guest path, refusals and commits from many threads. The punched blocks are checked on the macOS volume of CI, not on iOS |
| `test_governor` | Events from readings of many threads and from the governor's own thread arrive on the event thread; thermal and system changes; no event when the footprint passes 80 % of the limit and iOS reports it, whatever the order of reports and readings; the status and the timeline with smaller and larger `struct_size`; invalid arguments; the fast cadence after another caller reads near the limit; no event or platform report after `pp_shutdown`; no memory size from a reading without available memory. Runs under `asan-ubsan` and `tsan` |
| `test_session.session_fixes_the_memory_it_reports` | A session fixes the size at its start, and the status shows it beside the pool's |
| `test_session.fork_reads_the_memory_it_reports`, `test_physical_memory.available_follows_the_footprint` | The bridge's `get_memory` through the fake fork: the fixed size, the available part as the footprint changes, and its invalid arguments |
| `test_memory_tier`, its export cases | The test exports of version 1.11: open, read and close, the canary's read-back and release, and its refusals |
| `Paneport.Interop.Tests` | The layout of the three structs, the status, the timeline and the events through the bindings, and the tier's canary and its verdict |
| Harness case `memory_report` | With a planted reading of 5,000 MiB available and 1,144 MiB of footprint, `memory.exe` prints 5,632 MiB, 4,488 MiB of it available, in single and pool mode. It reads `GlobalMemoryStatusEx`, `GlobalMemoryStatus`, `GetPhysicallyInstalledSystemMemory`, `GetPerformanceInfo` and the basic and performance classes of `NtQuerySystemInformation`; it does not read the basic class's native and emulation forms or the shared user data |
| Harness case `smoke` | `smoke.exe` prints the same eight memory lines as `memory.exe`, with the same planted reading, in one session with an image, a tone and a gamepad script (S6.0.1) |
| Harness cases `tier_on`, `tier_refused`, `tier_off` | `tier.exe` commits 256 MiB in blocks of 16 MiB, fills, reads back, protects, decommits and frees them. With the tier open, the tier backs the 256 MiB, gives back the reservation's 128 MiB when they are decommitted, and the rest when they are freed; with a tier that refuses every commit, it backs nothing and counts the refusals; with the tier closed, nothing changes. The program's output is the same in all three, and none of them faults. The first two run in pool mode only |
| `Paneport.Core.Tests` (`Memory/`) | The launch check with fake budgets and estimates and its wait, and events that become the HUD's data |

## 9. The file-backed tier

`host/tier/` puts large writable guest commits into a shared mapping of a file. By XNU's public source, the pages of such a mapping do not count towards `phys_footprint`, the figure that the limit applies to ("The basis of the tier" below). That is not yet verified on device, so **nothing in the app opens the tier**: it is off by default. The runtime harness opens it for its tier cases, and the memory developer screen's canary opens one of its own and closes it again.

**The basis of the tier.** The first version of this section took the accounting from Q6 of the research note. The tier's shape agrees with lines of Q6 too: large writable commits that are not executable, mapped from one sparse file, blocks freed with `F_PUNCHHOLE`, and a canary that writes 512 MiB through a shared mapping of an unlinked file. Those lines were read when the section was written, and the note now marks them as resting on source files of an existing product. So both the accounting and the shape need a basis of their own.

The accounting has Apple's, checked on 2026-12-22 at XNU's tag `xnu-12377.121.6`:

- **What the footprint is.** `osfmk/kern/task.c` defines it as the sum of the task's anonymous memory, resident or compressed, its IOKit mappings, its non-volatile purgeable memory and its page tables. File-backed pages are not in the sum.
- **How a page is counted.** `osfmk/arm64/sptm/pmap/pmap.c` credits a new mapping of a page to `phys_footprint` only when the page's object is internal, which means anonymous. The page of a file goes to a ledger of its own, `external`, which has no part in the footprint.
- **Apple tests it.** The case `phys_footprint_file` of `tests/vm_phys_footprint.c` maps a file readable, writable and shared, writes half of it, and expects the footprint to grow by nothing but the page tables. That is the tier's use.
- **Purgeable memory is no alternative.** The case `phys_footprint_purgeable` expects non-volatile purgeable memory to count like any anonymous memory. It stops counting only as volatile memory, which the system may discard, and a guest's data must not be lost.
- **What it costs.** A dirty page of a file must be written to the file before its memory can be used again (`doc/vm/pageout_scan.md`), so the tier trades memory for writes to the storage. Apple also documents `fc-thrashing`: when a process reads and writes scattered parts of mapped files too often, the system may end apps in the background, also apps that did not cause it, so that it need not end the frontmost one. Our inference is that a small footprint does not protect an app from that. Nothing of ours has measured either cost.

The source is that of iOS 26's kernel, and the iPhone runs iOS 27. Apple documents the footprint only as memory that must stay in RAM or its equivalent, and promises nothing about mapped files. So the source is a good reason to build the tier and test it, and no reason to turn it on.

The parts of the shape were looked at again on the same day. These reasons were written down afterwards; they say why each part can stay, not where it came from:

| Part | Reason |
|---|---|
| A shared, writable mapping of a file | The accounting above: it is the case that Apple's test covers |
| One file for all commits | A choice: one descriptor to keep open, and one sum to compare with the volume's free space |
| Sparse | The file takes space only for what the guest has written, so a large commit that stays mostly empty costs little storage |
| Unlinked at once | Nothing remains after the process ends, also when iOS ends it and no code of ours runs |
| Writable commits that are not executable | Executable memory comes from the JIT pool alone (C-0006), and the fork's rules below keep out every commit that may hold code |
| Commits of at least 1 MiB | A choice: each commit takes one entry of a table of fixed size ("Limits" and "Faults" below). Nothing measured supports 1 MiB over another size |
| Blocks freed with `F_PUNCHHOLE` | The `fcntl(2)` manual page (section 12): it frees a region of a file and keeps the file's length |
| A canary of 512 MiB | A choice: it only has to be far above the bound of 64 MiB, so that the two ways of counting cannot be confused. Any size of that order would do |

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

**When it is turned on.** Only after the device check has passed (L6 brief, M6.3: a canary writes 512 MiB through the tier and the footprint grows by less than 64 MiB). By the basis above the growth should be the page tables alone, 32,768 entries of 8 bytes or 256 KiB, and by ordinary accounting it would be 512 MiB; 64 MiB tells the two apart and leaves room for what the app allocates meanwhile. The tier also needs recelilious's decision to switch the default on. Until then nothing in the app opens the tier; the stage that turns it on opens it at session start.

**The canary.** The device test flavor's developer page Memory shows the governor's status (limit, available memory, footprint, peak, highest limit, Game Mode flag, thermal state, pressure, JIT pool and the size reported to Windows) and runs `pp_test_memory_tier_canary` with 512 MiB in `Library/Caches/Paneport/tier-canary/`. The canary opens the tier there, reserves a range, commits it through the tier in pieces of at most 64 MiB, writes every word, reads every page back, gives every page back and closes the tier, and reports the footprint before, filled and after, what the file took on the volume, the pages that did not read back and what the tier still backed. The page says PASS when the footprint was read before and with every byte written, it grew by less than an eighth of what was written, every page read back and nothing stayed in the tier. A footprint that the system did not report reads as 0 and fails the canary. The page's other runs are the measurements of section 11.

**Canary result:** not yet verified on device.

## 10. Interface

See `paneport/memory.h`. `pp_memory_get_status` takes a reading and returns the governor's whole view. `pp_memory_get_timeline` copies the newest entries that fit, the oldest first, stepping through the caller's array by the `struct_size` of its first entry. Both work without `pp_init`, as `pp_memory_get_budget` does; only the thread and the events need it.

The fork's side is in `paneport/wine_bridge.h`, version 4: `get_memory` with `pp_wine_memory_t`, and `tier_map` and `tier_unmap`. The test builds' tier exports of version 1.11 are in `paneport/testing.h` ([native-host.md](native-host.md) section 9).

## 11. Not yet verified

- The file-backed tier on a device: how its pages are charged, whether `F_PUNCHHOLE` frees blocks there, and how it performs. The canary of section 9 answers the first.
- The fork's report and its hook on a device. Both run in the harness on macOS only; how games size their pools from the reported memory is M6.6's question.
- On a device: the readings under real pressure, the values of the libdispatch memory pressure source, and the start-up cost of a session. Also when Game Mode raises the limit: with a first game it was 8,192 MiB, and 6,144 MiB only around trips to the background ([L6 record](../evidence/2026-12-24-l6-2d-game.md)), but how soon it rises after a launch is open.
- **The growth near the limit, and the time from the warning to the kill.** No record has either (section 2). The measurement: on the iPhone with Game Mode, a test page writes fresh anonymous memory at set rates, for example 100, 500 and 2,000 MiB/s, until iOS ends the app. It writes each reading, each pressure report with its value, and the time that one reading takes to a file at once, because the app does not live to report them. The record then gives the times at which the headroom passed 1,639, 1,024 and 512 MiB, the last reading before the kill, and which value the kernel's warning at 80 % arrives as (section 4). A second run passes 80 % of the limit, stops short of the limit, for example at 90 %, frees the memory and logs the pressure reports and the level for some minutes, once in front and once with a trip to the background. A third run logs the largest growth between two readings in a game. The first and the third settle the 2 s, the 250 ms, 1,639 MiB and the levels of section 4. The developer page Memory has these runs since [#223](https://github.com/recelilious/Paneport/pull/223) (`tests/device/MemoryRuns/`): a fill at each of the three rates, a fill to 90 % that frees its memory and reads on for five minutes, and a watch beside a game. The record is a file, which the page shows and exports after the next launch ([tests/device/README.md](../../tests/device/README.md)). None has run on a device yet.
- **The two meanings of a critical report** (section 4). The rule rests on the public source of iOS 26's kernel, and the iPhone runs iOS 27. The second run above shows whether the warning at 80 % comes as critical, how long after the passing it comes, whether it comes again after the limit has dropped and returned, and that the level stays the headroom's. The 256 MiB, the 2 s and the 60 s are choices until then. When iOS reports the whole system's pressure to the app in front, and whether a normal report follows, is on no record either; a long session with a heavy game would show it.
- The pressure thresholds and the reserve are choices, not measurements of Paneport.
- **Numbers without a basis of their own.** The 512 MiB left out in section 3 and the margin of 384 MiB in section 6 came from a range in Q7 of the research note, and the shell's target of 150 MB in section 7 from risk 4 of the roadmap. Both lines are now marked too, so all three numbers are choices. M6.6 sets the first two from the peak of the test title against its estimate and from the footprint outside the guest during play, and the third from the shell's share of the footprint.
- The heat caps on a device: whether they let a hot phone cool down, which 30 frames per second did not do in the 5:19 of section 4, whether a minute is long enough, how the change feels in a game, whether iOS runs the screen at 80 Hz when asked while the phone is hot, and whether a hot phone runs it at 60 Hz. On a cool phone it ran at 80 Hz, and a game that holds 60 by itself was recognised there after 63 s (2026-12-26, [L8 log](stages/L8-dock-alpha.md)).

## 12. Sources

- Research note [process_and_memory_model.md](../research/process_and_memory_model.md), Q5 (processes that are not apps) and Q6 (limits, Game Mode), in their lines without the tag. Its lines on the sampling near the limit, the safety margin and the memory to report to Windows (Q7) and on the file-backed tier (Q6) were read for the first version of this document, and so was risk 4 of the [roadmap](../research/roadmap-2026-10.md) (the shell's target). They are marked as resting on source files of an existing product and are no longer a basis here (sections 2, 3, 6, 7, 9 and 11).
- Research note [ios_platform_constraints.md](../research/ios_platform_constraints.md), sections 4 and 8 (the memory entitlement, the thermal state).
- The names of Apple's APIs come from those notes and from Apple's SDK: `os_proc_available_memory`, `task_info` with `TASK_VM_INFO`, `NSProcessInfo`'s `thermalState` and libdispatch's memory pressure source. Their behaviour on a device was not checked in this stage.
- Apple's documentation, read on 2026-12-22: [os_proc_available_memory](https://developer.apple.com/documentation/os/os_proc_available_memory) (what the value is, 0 over the limit, limits that change and that need not match the device's physical memory), [Reducing your app's memory use](https://developer.apple.com/documentation/xcode/reducing-your-app-s-memory-use) (an app over its limit is terminated) and [Identifying high-memory use with jetsam event reports](https://developer.apple.com/documentation/xcode/identifying-high-memory-use-with-jetsam-event-reports) (`per-process-limit`, `fc-thrashing`).
- Apple's open-source XNU, tag `xnu-12377.121.6`, read on 2026-12-22 at <https://github.com/apple-oss-distributions/xnu/tree/xnu-12377.121.6>, for facts only, with no code taken:
  - `osfmk/kern/task.c`: the sum that makes `phys_footprint`, the warning level of 80 % (`PHYS_FOOTPRINT_WARNING_LEVEL`) and what happens at the limit.
  - `bsd/kern/kern_memorystatus.c`: the available memory as the limit less the footprint, and the kill of a process over a hard limit. `doc/vm/memorystatus_kills.md`: that the kill is immediate and on the thread that went over.
  - `bsd/kern/kern_memorystatus_notify.c` and `doc/vm/memorystatus_notify.md`: the warning at 80 %, the value it is sent as on iOS, and the reports about the system with the 25 s between them.
  - `osfmk/kern/ledger.c`: that the warning is sent once for each passing, and again after a change of the limit. `osfmk/vm/vm_pageout.c`: the 30 minutes after which an unchanged level is reported again.
  - `osfmk/arm64/sptm/pmap/pmap.c`, `osfmk/vm/vm_fault.c`, `tests/vm_phys_footprint.c` and `doc/vm/pageout_scan.md`: how file-backed and purgeable pages are counted and written back.
- Apple's open-source libdispatch, tag `libdispatch-1542.100.32`, read on 2026-12-22 at <https://github.com/apple-oss-distributions/libdispatch/tree/libdispatch-1542.100.32>, for facts only, with no code taken: `src/event/event_kevent.c` and `src/source.c` (a source gets the kernel's value, and values that arrive before its handler runs are combined) and `dispatch/source.h` (the public values).
- Our evidence records of [L1](../evidence/2026-11-30-l1-app-on-iphone.md), [L4](../evidence/2026-12-18-l4-first-program.md) and [L5](../evidence/2026-12-20-l5-one-triangle.md), for the limits and the footprints of section 2.
- `F_PUNCHHOLE` and `fpunchhole_t`: the `fcntl(2)` manual page of macOS, read in a mirror of it (<https://leancrew.com/all-this/man/man2/fcntl.html>, dated 2021), because Apple's own copy could not be loaded. It says that offset and length are multiples of the file system's block size, that the region reads zeros afterwards and that the file keeps its length. The 16 KiB pages of the tier satisfy the alignment.

No code of any other product was opened or used for the governor (C-0001 section 6). The lines of the research note and of the roadmap named above, which rest on such code, were read.
