# L4 First Windows Program Acceptance Record

| Part | Written by | Timestamp (UTC) |
|---|---|---|
| Template | Claude (Anthropic), for the Paneport project | 2026-12-03T12:32Z |
| Results | Claude (Anthropic), from the reports of the sitting | 2026-12-20T16:25Z |
| Acceptance | Claude (Anthropic), from recelilious's answer (time of the edit) | 2026-12-21T13:18Z |

Back to the [evidence index](README.md).

This record holds the acceptance run of the [L4 brief](../design/stages/L4-first-windows-program.md). recelilious ran it on the phone, in one sitting with the phase 1 gate of [L5](2026-12-20-l5-one-triangle.md), between 2026-12-17 and 2026-12-20 (UTC). A side chat guided the sitting one step at a time and sent the coordinating session 25 reports, which hold recelilious's words, what recelilious's screenshots showed and what the side chat read in the files of "Export diagnostics". Claude wrote this record from those reports and opened no export (C-0012 section 2: Claude cannot operate the iPhone). A value that the reports do not give reads "Not relayed": the export of that launch holds it, and the reports do not quote it. L4 is not a C-0012 gate.

**The date.** The file has the date of 2026-12-18, the day on which the sample program first ran on the phone and steps 6 to 10 passed. The steps before them began on 2026-12-17 after 12:11 UTC, and the last two steps ran on 2026-12-20.

**What the record keeps apart.** "The device showed" is what Paneport's pages and exports held and what recelilious said. A **lead** is a reading of those facts by the side chat or by a later diagnosis that no measurement on the device confirmed. The causes of the failed attempts are those of the [L4 brief](../design/stages/L4-first-windows-program.md)'s session log, which says for each how certain it is.

The record and its attachments never hold what C-0012 section 4 forbids. On this run the likely leaks are what StikDebug, AltStore and Settings show: the Apple ID, the developer's name, the device's name and the re-signed bundle identifier, and the pairing file. **Never send a screenshot of StikDebug, a pairing file or a whole `.ips` file.** Paneport's Console, JIT setup and JIT pool layout pages are made to show none of these. The exports stay where recelilious put them, and this record holds none of their paths.

## The sitting

The sitting followed a plan of 12 steps, with a 13th that was optional, and this record names them "sitting step 1" to "sitting step 13". Sitting steps 1 to 7 and 12 are this record's; 8 to 11 and 13 are in the [L5 record](2026-12-20-l5-one-triangle.md). The steps table below keeps the template's own numbers and says for each which sitting step covered it.

It ran across six packages of the device test flavor, because sitting steps 4 and 8 each failed before they passed.

| Package | Build | Forks (Wine, FEX, DXMT) | iOS on the phone | Sitting steps | Result |
|---|---|---|---|---|---|
| `Paneport-test-951c943ccdcd` | `main` at `951c943c`, 0.1.0 (1272), run [49695573533](https://github.com/recelilious/Paneport/actions/runs/49695573533), host interface 1.16 | `2459c119`, `7f25c3dc`, `9020b40d` | 27.3 (24C65) | 1 to 4, from 2026-12-17 after 12:11 UTC to 2026-12-18 04:28 UTC | 1 to 3 passed; 4 failed in three launches |
| `Paneport-test-b164f02bf7f5` | branch `test/host-stderr-capture` ([#152](https://github.com/recelilious/Paneport/pull/152)), 0.1.0 (1449), run [50231688623](https://github.com/recelilious/Paneport/actions/runs/50231688623), host interface 1.18 | `2459c119`, `7f25c3dc`, `76a7819c` | 27.3 (24C65) | 4, on 2026-12-18 before 07:56 UTC | 4 failed, and Wine's own output named the fault |
| `Paneport-test-32871ac8b26e` | branch `fix/l4-icache-flush` ([#156](https://github.com/recelilious/Paneport/pull/156)), 0.1.0 (1470), run [50278915942](https://github.com/recelilious/Paneport/actions/runs/50278915942), host interface 1.18 | `6c7ab56d`, `7f25c3dc`, `76a7819c` | 27.3 (24C65) | 4 to 8, on 2026-12-18 from about 15:22 to 15:49 UTC | 4 to 7 passed; 8 failed |
| `Paneport-test-c790cb755f82` | `main` at `c790cb75`, 0.1.0 (1533), run [50427320716](https://github.com/recelilious/Paneport/actions/runs/50427320716) | `6c7ab56d`, `7f25c3dc`, `76a7819c` | 27.3 (24C65) | 1 and 8, on 2026-12-19; the crash at 10:53:27 UTC | 1 passed; 8 failed |
| `Paneport-test-a4778c95657d` | branch `fix/wineios-main-thread-layer` ([#184](https://github.com/recelilious/Paneport/pull/184)), 0.1.0 (1652), run [50495894854](https://github.com/recelilious/Paneport/actions/runs/50495894854) | `7afced33`, `7f25c3dc`, `76a7819c` | 27.4 (24D5036h) | 1, 8, 11 and 12, on 2026-12-20; the crash at 05:10:15 UTC | 1, 11 and 12 passed; 8 failed |
| `Paneport-test-0af1b805e520` | head of [#185](https://github.com/recelilious/Paneport/pull/185), 0.1.0 (1661), run [50589108085](https://github.com/recelilious/Paneport/actions/runs/50589108085), host interface 1.18. Its source tree is that of `main` at `59c6bfd6` | `7afced33`, `7f25c3dc`, `2a3574a4` | 27.4 (24D5036h) | 1 and 8 to 13, on 2026-12-20 from about 15:32 to 16:07 UTC | all passed |

Every package was installed after the app before it was deleted, so each started with an empty container. The phone moved from iOS 27.3 (24C65) to 27.4 (24D5036h), which the crash report of 2026-12-20 calls a beta, between the sittings of 2026-12-19 and 2026-12-20.

### The failed attempts of the sample program (sitting step 4)

| Attempt | Package | When (UTC) | The device showed | Cause | Fix |
|---|---|---|---|---|---|
| 1 | `951c943c`, launch 1 | 2026-12-17 or 2026-12-18; not recorded | recelilious tapped "Run sample program" and found no result lines. The log of this launch is gone | See attempt 4 | |
| 2 | `951c943c`, launch 2 | 2026-12-18, session start at about 04:20:19 | `console: Process exited with exit code 1.` about 0.1 s after `console: Process started.`, with no line of the program. No crash, no W+X finding, `pool_vm_failures 0`. "Previous run" in the next launch: "No crash record.", and no Warning or Error line | See attempt 4 | |
| 3 | `951c943c`, launch 3 | 2026-12-18 04:28:12, export made 04:28:28 | The same: exit code 1, run time 219 ms, "Time from tap to first output line: Not yet", peak footprint 711 MB | See attempt 4 | |
| 4 | `b164f02b`, which shows Wine's own error output as `runtime: stderr:` lines | 2026-12-18, export made 07:56:04 | Exit code 1, 68 ms after the runtime reported the start. `0024:fixme:virtual:NtFlushInstructionCache 0xffffffffffffffff 0x11cd00000 10584`, then `0024:err:virtual:virtual_setup_exception stack overflow 1280 bytes addr 0x17d1308c8 stack 0x140163b00 (0x140160000-0x140164000-0x140260000)`, the only `err` line | The iOS build of the Wine fork had no way to flush the instruction cache, so `NtFlushInstructionCache` printed the fixme and flushed nothing, while FEX calls it for its dispatcher and for every block. That the stale code caused the stack overflow is the most likely reading and no measurement (the brief's entry of 2026-12-18) | [#156](https://github.com/recelilious/Paneport/pull/156), with the fork's commit `6c7ab56d`: an Apple silicon branch that calls `sys_icache_invalidate`, and counters of the flushes |
| 5 | `32871ac8` | 2026-12-18, export made 15:22:57 | Pass: step 6 of the table below. `runtime: jit pool: icache_flushes 281 icache_flush_bytes 65628`, and no `NtFlushInstructionCache` line | | |

**A relay that was withdrawn.** The side chat's second report said that sitting step 4 had passed on `951c943c`, from recelilious's word "成功" ("success"). Its third report withdrew that: recelilious's word did not come from the result lines, which were not there. Nothing in this record rests on the withdrawn report, but the address maps of steps 5 and 6 come from that launch and stand as data.

## Build and environment

The values are those of `Paneport-test-32871ac8b26e`, on which steps 6 to 10 passed, unless a row names another package.

| Field (C-0012 section 4) | Value |
|---|---|
| Feature | L4 First Windows program on the iPhone |
| Build: commit | `32871ac8b26e1cd3032602583f4bf65bf52fa58e`, from the export's Build section. The other packages are in the table above |
| Build: version and CI run | 0.1.0 (1470), device test flavor; run [50278915942](https://github.com/recelilious/Paneport/actions/runs/50278915942). The export of `951c943c` reads: Release, Mono, full ahead-of-time compilation, interpreter off, crash chaining off (`mono_set_crash_chaining(FALSE)` resolved and returned) |
| Wine fork's commit | `6c7ab56d9c9e4552831cf420b3450619cf81aba0`, read from the submodule of the build's commit |
| FEX fork's commit | `7f25c3dc24a83c0ff9acc14822b1af63198dade5`, read from the submodule of the build's commit |
| Test programs | Not recorded: the hashes that the `ios` job printed were not copied. The job passed, and it fails when a bundled test program is not the file that the `runtime` job ran |
| Flavor | The device test flavor, "Paneport Test", artifact `Paneport-test-<commit>` |
| Device model identifier | `iPhone18,1` |
| iOS version and build | 27.3 (24C65) for steps 1 to 10; 27.4 (24D5036h) for steps 13 and 14 |
| Signing route | The free Apple account (D2) |
| Sideloading tool and its version | AltStore 2.3.3, carried over from the [L3 record](2026-12-06-l3-jit.md); not asked again |
| `get-task-allow` | true in the code signature; true in the profile (export of `951c943c`) |
| `com.apple.developer.kernel.increased-memory-limit` | true in the code signature; true in the profile (export of `951c943c`) |
| `com.apple.developer.kernel.extended-virtual-addressing` | absent in the code signature; absent in the profile (export of `951c943c`), as expected with the free account |
| JIT enabler and its version | StikDebug. Its version is Not recorded: it was asked at two earlier sittings and is not asked again |
| LocalDevVPN's version | Not recorded |
| Game Mode | "Game Mode level" Reached, first reached "After 00:01", in Diagnostics at step 2 on `951c943c`; "Game Mode level reached: yes" in the exports; recelilious said that Game Mode was on at step 13 |
| Memory limit read during the run | 8,192 MB in Diagnostics at step 2 on `951c943c`, with a first limit of 6,144 MB and a highest of 8,192 MB; 8,192 MiB in the session lines of `951c943c` and `b164f02b`. Not relayed for `32871ac8` |

## Steps

The steps are those of the brief, in plain words for someone who holds the phone, with the checks that M4.4 left to the device. Text in quotation marks is what Paneport shows, word for word. After each step, note "as expected", or what you saw instead. When a step fails, send its number and a screenshot of Paneport's page, and stop unless the step says to go on.

**Relaunch** below means: close Paneport in the app switcher, open it again, open Settings, "JIT setup", tap "Enable JIT", and wait until State reads "Ready (ready)", as in L3. Each launch of the app can run one Windows session only, so most steps begin with a relaunch. The steps use five or six launches.

**If JIT setup fails** (State reads "Failed (failed)", with a reason and the advice), a relaunch of Paneport alone may not help, as in the sitting of 2026-12-18. Close LocalDevVPN, StikDebug and Paneport in the app switcher, wait a moment, then redo the whole flow from the start: turn LocalDevVPN on, open Paneport, open Settings, "JIT setup" and tap "Enable JIT". Write in the Observed column of the step that a full restart was needed, and the reason that the page gave. (Note of 2026-12-26: the place of the pool's last region decided this, not the other two apps, and it is repaired. See [jit.md](../design/jit.md) section 6.)

Since L5, the console's lines that come after the debugger detached start with the time since then, such as `[01:23.4]`, and "Export diagnostics" at the top of the page writes a file that holds the output, the Summary, the build, the device, the entitlements and the JIT states. One exported file for each launch replaces the screenshots of the console that the steps ask for.

| Step | What to do | Expected | Send back | Observed |
|---|---|---|---|---|
| 1 | Before you start: StikDebug is installed, with its pairing file imported, and LocalDevVPN is installed and turned on, as in L3. Install Paneport Test from AltStore's My Apps. If an older Paneport is installed, delete it first, so that the first launch installs the prefix. **Deleting it removes everything that the app holds, such as its settings, its crash records and the downloads of the Steam gate. First note the results of earlier gates that only the app shows.** Open StikDebug and look for Paneport in its list of apps. Then close StikDebug. | StikDebug lists Paneport. | Yes or no. No screenshot, and no version numbers. | Sitting step 1. Pass. On `951c943c`, after the old app was deleted and the package installed, StikDebug listed Paneport. The same held after the installs of `c790cb75` (2026-12-19), `a4778c95` and `0af1b805` (2026-12-20). Not reported apart for `b164f02b` and `32871ac8`, on which StikDebug attached. |
| 2 | Open Paneport Test. Open Developer, then "Console". Scroll the page while it works. | The page first says "The template prefix is being installed." and then "The template prefix was installed into ...", with a folder that starts with `Library/`, and with how many files were materialized and how long that took. The page scrolls without sticking. The list shows `console.exe` first. | The sentence, word for word, and whether the app stuck. | Sitting step 2, on `951c943c`. Pass. "The template prefix was installed into Library/Application Support/Paneport/prefixes/shared. 749 files were materialized in 1,349 ms." Whether the page stuck: recelilious sent screenshots and did not mention it, which the side chat recorded as no stutter. Not reported: the sentence "The template prefix is being installed.", and that the list shows `console.exe` first. |
| 3 | Do not enable JIT yet. Tap "Run sample program". | No program starts. "Windows programs need JIT. Open JIT setup, enable JIT, and come back." shows, with the button "Open JIT setup". | A screenshot. | Sitting step 2, on `951c943c`. Pass. No program started: the page gave the JIT offer and "Nothing has run yet.". |
| 4 | Tap "Open JIT setup", then "Enable JIT", as in L3. Wait until State ends. If StikDebug says that the device connection or the developer disk image is not ready, re-download the developer disk image in StikDebug's settings and tap Enable JIT again, as in the L3 run of 2026-12-06. | State reads "Ready (ready)". "Pool granted" in Details says 512 MiB, or less when the memory limit is below 4,096 MB. The log has the line `JIT: region 3 keeps its view's maximum for the images (layout D2).` and no warning that a maximum "could not be lowered"; the Previous run page of the next launch shows the last 40 lines of the log. | A screenshot of Details and the timeline. | Sitting step 3, on `951c943c`. Pass. State read "Ready (ready)". The logs of that package's launches 2 and 3 have `JIT: a pool of 512 MiB, of 512 MiB asked, is requested in 4 regions.`, `JIT: region 3 keeps its view's maximum for the images (layout D2).` and `JIT: the probe passed on 36 pages of 4 regions.`, and "Previous run" for launch 2 had no Warning or Error line. The screenshot of Details and the timeline was not relayed. |
| 5 | Go back, open Developer, then "JIT pool layout". **Tap only "Log the address map", and none of the three buttons P1 to P3.** Wait up to ten seconds. | "Logged." with the free addresses and the number of other executable pages (19 on 2026-12-09, small runs that nothing explains and that the page lists). Then a line about `0x140000000`, and a line that starts with `address map: max_address`, which ends in `wx 0 pool_max_writable 8192 pool_kept_max_writable 8192 pool_kept_data_max_exec 0`: 8192 is the image region's 128 MiB in 16 KiB pages, an inference from the 8192 that the suite's A0 gave for region U on 2026-12-09. "0x140000000: reserved, as it should be before a session." is the good case. If a line says "Tap again.", tap "Log the address map" once more. Anything else is a finding, not a failure of the run: go on. | A screenshot of the whole text. | Sitting step 3, on `951c943c`. As expected. "0x140000000: reserved, as it should be before a session.", with the range 000140000000-000160000000 of 524288 KiB. "Logged. 65662 MiB of addresses are free; 19 executable pages lie outside the pool and the system's images." The totals line: `address map: max_address 8000000000 highest_end 7008000000 regions 66250 free_below_limit 68852285440 largest_free 68585259008 exec_pages 332455 pool 32768 images 3631 shared 296037 other 19 wx 0 pool_max_writable 8192 pool_kept_max_writable 8192 pool_kept_data_max_exec 0`. The page listed 16 "other" runs, all with tag 0 and no image: 15 of 16 KiB with r-x and a maximum of r-x, and one of 48 KiB with r-x and a maximum of rwx. They hold 18 pages; the walk keeps 16 runs and counts the rest. |
| 6 | Go back to "Console" and tap "Run sample program". Wait until the status says that the session ended. This may take a minute. Then, in the same launch, open Developer, "JIT pool layout" and tap "Log the address map" once more. | In this order: `console: Session started.`, `console: Process started.`, the greeting `console: hello from an x86-64 build`, a line `cpu: vendor ...` with `sse` and `sse2`, a line `checksum: 0x5e75a40f80343ce2 (expected 0x5e75a40f80343ce2), ... MiB/s`, a line `seh: ... pass`, a line `threads: ... pass`, `result: pass`, `console: Process exited with exit code 0.` and `console: Session ended.` Lines that start with `host:` or `runtime:` can stand between them. One `runtime:` line starts with `address space:`, and another, which is expected to show as a `runtime:` line too (an inference), starts with `jit pool:`: it has `pool_vm_failures 0`, `pool_vm_calls` above 0, `refusals 0`, `exec_pages_outside_pool 0`, `image_exec_pages_outside_pool 0`, `pool_pe_regions 1`, `pool_pe_refusals 0`, `pool_pe_code_bytes` above 0 and `pool_pe_bytes` within the image region's 134217728 bytes. A line `jit pool: 4 regions, 1 for images` comes first, when the fork takes the pool over. No line has both `jit pool:` and `failed at` (a refused call of the pool reads like `jit pool: ... failed at ... (kern 2)`). The second address map has `wx 0` and `pool_kept_data_max_exec 0`, `pool_max_writable` equal to `pool_kept_max_writable`, and the latter below 8192 by the pages that the images took. | Screenshots of the whole output, the `address space:` and `jit pool:` lines among it, the Summary, and the text of the second address map. | Sitting step 4. **Failed** on `951c943c` (three launches) and on `b164f02b`, then **passed** on `32871ac8`; the table of failed attempts above has the four failures. On `32871ac8` (2026-12-18, export made 15:22:57 UTC): JIT Ready with 4 of 4 regions and the probe passed on 36 pages; the program's six lines match `tests/runtime/expected/console.txt` of that commit line by line, the `cpu:` and `checksum:` lines by their patterns; then `console: Process exited with exit code 0.` and `console: Session ended.`. The `jit pool:` line has `pool_vm_failures 0`, `pool_vm_calls 157`, `refusals 0`, `exec_pages_outside_pool 0`, `image_exec_pages_outside_pool 0`, `pool_pe_regions 1`, `pool_pe_refusals 0`, `pool_pe_code_bytes 6111232` and `pool_pe_bytes 12451840`. No `:err:` line, so no refused pool call. The line `jit pool: 4 regions, 1 for images` is in the logs of `951c943c` and `b164f02b` and was not quoted for `32871ac8`. **Deviation:** the second address map was not logged on `32871ac8`. The one at hand comes from launch 1 of `951c943c`, after the run that failed: "0x140000000: taken by something else before pp_init.", with 000140000000-000140014000 r-- of 80 KiB, which is the program's own image; "Logged. 37471 MiB of addresses are free; 19 executable pages ..."; and totals that end in `other 19 wx 0 pool_max_writable 7433 pool_kept_max_writable 7433 pool_kept_data_max_exec 0`. |
| 7 | Open Settings, then go back to Developer, "Console". | The app answers, and the console still shows the output. A Windows program that ends does not end the app. | Yes or no. | Sitting step 5, on `32871ac8`, in the launch of step 6's pass. Pass, by recelilious's report: the app answered and the earlier output was still there. |
| 8 | Tap "Run sample program" again, in the same launch. | "A session has already run in this launch. Close Paneport in the app switcher, open it again, enable JIT and run the program again." shows. The earlier output and Summary stay. Nothing crashes. | A screenshot. | Sitting step 5, same launch. Pass, by recelilious's report: the second run was refused with "A session has already run in this launch. ...", and nothing crashed. The export of that launch, made at 15:31:11 UTC, holds no second run; the refusal is not a console line. |
| 9 | Close Paneport in the app switcher and open it again. Do not enable JIT yet. Open Settings, "JIT setup", and look at State. Then enable JIT, wait for "Ready (ready)", open "Console" and tap "Run sample program". | State first reads "Not enabled (not_debugged)". The console says "The template prefix in ... is up to date; nothing was installed." The program's lines are the same as in step 6, except for the figure before MiB/s. | Screenshots of the output and of the Summary. | Sitting step 6, on `32871ac8`. Pass, on the run of the second launch. **First launch:** the timeline started at NotDebugged (15:32:08.2 UTC) and the console said "The template prefix in Library/Application Support/Paneport/prefixes/shared is up to date; nothing was installed.", as expected, but JIT setup ended in Failed, Failure: Verification: `JIT: the probed page at offset 0 of region 3 faulted with signal 10.`, with "Debugger detached: no detach was seen". Relaunching Paneport alone did not help. recelilious closed LocalDevVPN, StikDebug and Paneport, waited a moment and redid the whole flow. **Second launch:** JIT reached Ready at the first try (detach at 15:38:05 UTC, the probe passed on 36 pages). The program's six lines match the expected file line by line, with exit code 0, 379 ms after the start; `icache_flushes 281 icache_flush_bytes 65628`; 359 guest faults, all handled; no `err` line. Export made at 15:41:36 UTC. |
| 10 | Relaunch. In "Console", tap `threads.exe` in the list. | The last line of the program is `result: pass`, then `console: Process exited with exit code 0.` This is the check of the thread data that Wine and FEX rely on. A known rare failure is the set-back check, which the [runtime document](../design/runtime-ios.md) describes: if a `threads:` line fails, relaunch, run it once more, and send both. | Screenshots of the output. | Sitting step 7, on `32871ac8`. Pass. JIT reached Ready at the first try. The nine lines of `threads.exe` match `tests/runtime/expected/threads.txt` line by line, with exit code 0, 320 ms after the start; `icache_flushes 228 icache_flush_bytes 51120`; 371 guest faults, all handled; no `err` line. The set-back check did not fail. Export made at 15:45:46 UTC. |
| 11 | Optional. Relaunch. In "Console", tap `file_io.exe`. | Every file operation passes, drive `C:` is seen, and the exit code is 0. | A screenshot. | Not run. The step is optional, and the sitting's plan left it out, because it costs a launch of its own. |
| 12 | Relaunch. **Run no program in this launch, before or after this step.** Open "JIT pool layout" and tap "P1: replace a range", then "P2: map a page twice", then "P3: writable and back", one after the other. | Each button gives one line that starts with `PASS:`, `REFUSED:`, `FAULT:` or `WRONG VALUE:`. The layout suite answered these questions on 2026-12-09 (the [diagnostic record](2026-12-09-l4-pool-diagnostics.md)), and under layout D2 none of the three decides anything, so this step is optional and only informative: any of the four lines is a result. If the app closes at one of them, note which one, and relaunch before the next. | The three lines, word for word. | Not run. The step is optional and decides nothing under layout D2, and the sitting's plan left it out. |
| 13 | Close Paneport in the app switcher, open it again, and open Diagnostics. | The Crash record section shows no record, unless a step above said that the app closed. | Screenshots of the Memory, Entitlements, Build, Device and Storage sections, and of the Crash record section. | Sitting step 12, twice, both on 2026-12-20. On `a4778c95`, after its sitting step 8 had ended the app: the crash record of 2026-12-20 05:10:15 UTC, which is that crash, and no newer one; no "Missing" row in the Storage section. On `0af1b805`, between 15:57 and 16:07 UTC, after a sitting in which no step failed: "No crash record"; no "Missing" row. Both as expected. No screenshots were taken: the sitting's plan asked for words. The Entitlements, Build and Device sections are in the exports, from which the table of Build and environment is filled. |
| 14 | Open the iPhone's Settings, General, iPhone Storage, Paneport Test, and read "Documents & Data". | A figure. The prefix holds about 696 MiB of copied files. If the figure is far below that, the copies share their space with the app. | The figure only. No screenshot. | Sitting step 12. On `a4778c95`: Documents & Data 786.3 MB, the app itself 898.7 MB. On `0af1b805`: Documents & Data 786.4 MB, the app 898.8 MB, 1.69 GB in all. The figure is above the 696 MiB of the prefix's copied files, so the copies seem to take space of their own (an inference). |
| 15 | Nothing on the phone: Claude fills in this record. | | | Done by this record. |

## Deviations

1. **The steps ran on different packages.** Steps 1 to 5 ran on `951c943c`, steps 6 to 10 on `32871ac8`, and steps 13 and 14 on `a4778c95` and on `0af1b805`. The packages differ by more than the fixes: `b164f02b` and `32871ac8` are branch builds from a later `main`, with host interface 1.18 where `951c943c` has 1.16.
2. **Nothing of L4 was repeated on the final package.** `console.exe` and `threads.exe` did not run on `0af1b805`, nor on iOS 27.4. On that package and system the three programs of the [L5 record](2026-12-20-l5-one-triangle.md) ran through the same session path, each with exit code 0.
3. **The second address map** of step 6 comes from a launch of `951c943c` in which the program failed, and was not logged again on `32871ac8`.
4. **Step 9 needed a second launch**, after a full restart of LocalDevVPN, StikDebug and Paneport (see the observations).
5. **Steps 11 and 12**, both optional, were not run.
6. **Metrics not relayed.** For the passing runs, the reports quote the times and counters below and leave out the memory limit, the thermal states and, for steps 9 and 10, the Summary's own figures. The exports hold them.

## Metrics

From the reports' quotes of the exports of `32871ac8`. The peak footprint is the highest reading, taken once a second and at each session event, so a short peak between two readings can be missed.

| Metric | Step 6 | Step 9 | Step 10 |
|---|---|---|---|
| Time from tap to first output line | 178 ms | Not relayed | Not relayed |
| Run time | 559 ms | Not relayed | Not relayed |
| From the runtime's report of the start to the exit | 407 ms | 379 ms | 320 ms |
| Peak memory footprint | 737 MB | Not relayed | Not relayed |
| Memory limit | Not relayed | Not relayed | Not relayed |
| Thermal states | Not relayed | Not relayed | Not relayed |
| JIT pool granted | 512 MiB, in 4 of 4 regions | Ready at the first try of the second launch | Ready at the first try |
| Lines dropped | 0 | Not relayed | Not relayed |
| Checksum value and throughput (the output's `checksum:` line) | `0x5e75a40f80343ce2`, as expected; 7086 MiB/s | The line matched its pattern; the throughput was not relayed | Does not apply |
| Authorization time (Details of the JIT setup page) | Not relayed | Not relayed | Not relayed |
| Instruction cache flushes and their bytes | 281 and 65,628 | 281 and 65,628 | 228 and 51,120 |
| Scans and findings | 11 scans in the export, 0 findings, 0 failed | Not relayed | Not relayed |
| Guest faults that reached the guest handler | 377, all handled | 359, all handled | 371, all handled |

- **Authorization time on the other packages:** 2,085 ms in launch 3 of `951c943c` (1,008 ms in DebuggerAttached, 2,027 ms in Requesting, 1 ms in WaitingDetach, 57 ms in Verifying); 2,065 ms on `a4778c95`; 2,154, 2,042 and 2,061 ms in the three launches of `0af1b805`.
- **Prefix install** (step 2): 749 files were materialized in 1,349 ms.
- **Documents & Data** (step 14): 786.3 MB on `a4778c95` and 786.4 MB on `0af1b805`.
- **The failed runs** of `951c943c` and `b164f02b`: run times of 219 and 218 ms, peak footprints of 711 and 731 MB, no line dropped; the thermal state was nominal on `951c943c` and was not relayed for `b164f02b`.

## What M4.4 left to the device

| Check ([runtime-ios.md](../design/runtime-ios.md)) | Step | Result |
|---|---|---|
| Probe P1: a range of a prepared region is replaced (section 5.4) | 12 | Not run |
| Probe P2: a prepared page is mapped a second time (section 5.4) | 12 | Not run |
| Probe P3: a prepared page is made writable and executable again (section 5.4) | 12 | Not run |
| The address map, with `max_address` (section 6.3) | 5 | `max_address 8000000000`, `highest_end 7008000000`, 66250 regions, 65662 MiB of addresses free, on `951c943c` |
| What lies at `0x140000000` before a session (section 6.3) | 5 | Reserved: 000140000000-000160000000, 524288 KiB |
| The session's window: the `address space:` line (section 6.3) | 6 | `address space: limit 549755813888 budget 25769803776 host_bytes 134217728 window_bytes 25635586048 pieces 2 free_bytes 43458215936`, on `32871ac8`. `host_bytes` and `pieces` differ from launch to launch (see the observations) |
| Executable pages outside the pool and the system's images (section 5.5) | 5 | 19, before and after a session, as on 2026-12-09; `wx 0` both times |
| The pool's counters in the `jit pool:` line, with no refused call (section 4.4) | 6 | No refused call. The line is under Console output of step 6 |
| The address map after the session: `wx`, and the image region's pages apart (section 5.5) | 6 | From the failed run on `951c943c` (deviation 3): `wx 0`, `pool_kept_data_max_exec 0`, `pool_max_writable 7433` equal to `pool_kept_max_writable 7433`, which is 759 below 8192; pool pages 32382, which is 386 below 32768; images 3700, which is 69 above 3631; 37471 MiB of addresses free, which is 28,191 MiB less |
| The self-check of the thread data (TSD): the session starts (section 6.1) | 6 | The session started in every launch of the sitting |
| `threads.exe` under iOS's x18 rule (section 6.1) | 10 | Pass: nine lines as expected, exit code 0 |
| The copy of the materialized files: count, time and storage (section 7) | 2, 14 | 749 files in 1,349 ms; 786.3 to 786.4 MB of Documents & Data |
| A printing program's output: lines dropped (section 8) | 6, 10 | 0 at step 6; not relayed for step 10 |

## Observations

None of these failed a step.

- **Guest faults, all handled.** Every passing run had faults that reached the guest handler, and the host's count was always "handled", with 0 declined and 0 not finished: 377 at step 6, 359 at step 9 and 371 at step 10. The eight that the host listed at step 6 were six SIGBUS (10) with `si_code 1` at one program counter in the image region (`JIT pool region 3 (images) execute view +0x7a0b490`) against high addresses in no known region, and two SIGSEGV (11) with `si_code 2` from generated code in region 0, at the addresses 0x10 and 0x0. Lead, by the side chat: the two SIGSEGV are the access violations that the program's `seh` check raises on purpose; the program counter of the SIGBUS was not placed in a module.
- **JIT Failed at verification, and the full restart** (step 9, first launch). The device showed the failure lines of the step's row. recelilious's report, taken as fact: relaunching Paneport alone did not help, and closing LocalDevVPN, StikDebug and Paneport and redoing the whole flow did. Lead, by the side chat: in the failed launch the scans counted 49818 regions and 195 regions whose maximum allows both, against 66202 and 8390 in the good launch of step 6; the differences, 16384 and 8195, are close to the 8192 pages of region 3, so the debugger did not prepare that region page by page, which with "no detach was seen" points to the debugger's side and not to the package. The steps above tell the tester to restart all three since this sitting.
- **The line about `0x140000000` after a session** reads "taken by something else before pp_init.", which sounds like a fault and is the program's own image. The test page has only two wordings for the line.
- **`exec_pages_denied`** was 5 in launch 2 of `951c943c` and 3 or 4 in every other launch, the passing ones included.
- **The address-space layout differs between launches** of one package: on `951c943c`, `host_bytes 0` with `pieces 4` in launch 2 and `host_bytes 536870912` with `pieces 2` in launch 3; on `32871ac8`, `host_bytes 134217728` with `pieces 2` at step 6. The write view of region 3 was at `0x000000015f800000` at step 6 and at `0x0000007000000000` in the launch of sitting step 8. The [L5 record](2026-12-20-l5-one-triangle.md) has three more launches.
- **Memory.** In launch 3 of `951c943c` the footprint rose from 178 MiB to 674 MiB at the session's start and stayed between 650 and 695 MiB after the run had ended.
- **The export of test builds** also captured a line that UIKit logged when the share sheet closed, after the session, under the prefix `runtime: stderr:`. The line carries the system log's local timestamp, which gives the device's time zone away, the process name and the process identifier, and the export does not strip them. The line is not in this record.

## Console output of step 6

The export of step 6 was not copied into this record. The side chat compared the program's lines with `tests/runtime/expected/console.txt` at `32871ac8` and found them equal line by line, the `cpu:` and `checksum:` lines by their patterns. That file reads, with `=` for a line that must be equal and `~` for a pattern:

```text
= console: hello from an x86-64 build
~ cpu: vendor [!-~]{12}, features sse sse2( [a-z0-9.]+)*
~ checksum: 0x5e75a40f80343ce2 \(expected 0x5e75a40f80343ce2\), [0-9]+ MiB/s
= seh: access violation, divide by zero and RaiseException caught: pass
= threads: interlocked, critical section, events, clocks, unaligned access, suspend with context and suspend in a syscall loop: pass
= result: pass
```

The lines of that session that the reports quote word for word. The `cpu:` line was not quoted, so L10's rerun can compare the checksum and the counters, and not the feature list:

```text
[01:33.7] host: JIT pool region 0: execute 0x0000000116e1c000, write 0x000000011ee1c000, size 0x8000000.
[01:33.7] host: JIT pool region 1: execute 0x0000000126e1c000, write 0x000000012ee9c000, size 0x8000000.
[01:33.7] host: JIT pool region 2: execute 0x0000000137b08000, write 0x000000014f800000, size 0x8000000.
[01:33.7] host: JIT pool region 3: execute 0x0000000157800000, write 0x000000015f800000, size 0x8000000, for images.
[01:33.7] runtime: address space: limit 549755813888 budget 25769803776 host_bytes 134217728 window_bytes 25635586048 pieces 2 free_bytes 43458215936
[01:33.7] runtime: stderr: 0024:fixme:ntdll:get_core_id_regs_arm64 stub
[01:33.8] checksum: 0x5e75a40f80343ce2 (expected 0x5e75a40f80343ce2), 7086 MiB/s
[01:34.1] runtime: jit pool: regions 4 pool_bytes 536674304 code_limit 402456576 pool_fex_bytes 16842752 pool_fex_peak_bytes 16842752 pool_pe_bytes 12451840 allocations 2 frees 0 refusals 0 exec_pages_outside_pool 0 exec_pages_denied 3 image_exec_pages_outside_pool 0 pool_pe_code_bytes 6111232 pool_pe_images 6 pool_pe_slot_bytes 12451840 pool_pe_reuses 1 pool_pe_regions 1 pool_pe_refusals 0 pool_pe_data_pages 394 pool_pe_maxima_lowered 767 pool_vm_calls 157 pool_vm_failures 0
[01:34.1] runtime: jit pool: icache_flushes 281 icache_flush_bytes 65628
[01:34.1] runtime: memory tier: commits 0 bytes 0 refused 0 off 70
[01:34.1] host: The Windows process ended with exit code 0, 407 ms after the runtime reported its start.
[01:34.1] host: Guest faults since the session started: 377 reached the guest handler (377 handled, 0 declined, 0 not finished); 8 listed below.
```

The `get_core_id_regs_arm64` line stands six times.

## Logs

The session of attempt 3 (`951c943c`, launch 3, 2026-12-18 04:28:12 UTC), from the export, without the lines of the JIT setup:

```text
[00:33.2] console: Session started.
[00:33.2] host: The session's physical memory size for Windows is 7680 MiB, from a memory limit of 8192 MiB.
[00:33.2] runtime: jit pool: 4 regions, 1 for images
[00:33.2] runtime: memory report: physical_bytes 8053063680 available_bytes 7321499064 limit_bytes 8589934592
[00:33.2] runtime: address space: limit 549755813888 budget 25769803776 host_bytes 536870912 window_bytes 25232932864 pieces 2 free_bytes 43531894784
[00:33.2] host: The Wine session started.
[00:33.2] console: Process started.
[00:33.2] runtime: jit pool: regions 4 pool_bytes 536805376 code_limit 402653184 pool_fex_bytes 16842752 pool_fex_peak_bytes 16842752 pool_pe_bytes 12451840 allocations 2 frees 0 refusals 0 exec_pages_outside_pool 0 exec_pages_denied 3 image_exec_pages_outside_pool 0 pool_pe_code_bytes 6111232 pool_pe_images 6 pool_pe_slot_bytes 12451840 pool_pe_reuses 1 pool_pe_regions 1 pool_pe_refusals 0 pool_pe_data_pages 394 pool_pe_maxima_lowered 767 pool_vm_calls 157 pool_vm_failures 0
[00:33.2] runtime: memory tier: commits 0 bytes 0 refused 0 off 10
[00:33.2] console: Process exited with exit code 1.
[00:33.2] console: Session ended.
[00:33.3] console: The run made 2 scans.
[00:33.3] console: The scans found 0 W+X findings in all, at 0 distinct mappings.
[00:33.3] console: No scan failed.
```

The session of attempt 4 (`b164f02b`), the lines that the earlier package could not show:

```text
[05:46.7] host: Descriptor 2 was /dev/null; this test build captures it as runtime lines with the prefix "stderr: ".
[05:46.7] host: The thread class of the wineserver is user-interactive.
[05:46.7] host: The Wine session started.
[05:46.7] host: The thread class of the guest threads is user-initiated.
[05:46.7] console: Process started.
[05:46.7] runtime: stderr: 0024:fixme:virtual:NtFlushInstructionCache 0xffffffffffffffff 0x11cd00000 10584
[05:46.8] runtime: stderr: 0024:err:virtual:virtual_setup_exception stack overflow 1280 bytes addr 0x17d1308c8 stack 0x140163b00 (0x140160000-0x140164000-0x140260000)
[05:46.8] host: The Windows process ended with exit code 1, 68 ms after the runtime reported its start.
[05:46.8] console: Process exited with exit code 1.
[05:46.8] console: Session ended.
```

The JIT setup of step 9's first launch (`32871ac8`, 2026-12-18 15:32 UTC):

```text
host: JIT: requesting -> waiting_detach, after 1928 ms in requesting in all.
host: JIT: waiting_detach -> verifying, after 2 ms in waiting_detach in all.
host: JIT: the probed page at offset 0 of region 3 faulted with signal 10.
host: JIT: verifying -> failed. A probed page of the pool did not run its test routine. Relaunch the app to enable JIT again.
```

## Verdict

L4 is not a C-0012 gate, so the verdict is that of its steps, and the acceptance of the stage is recelilious's.

| Field | Value |
|---|---|
| Verdict | Pass by the steps, with the six deviations above. Every step that the brief requires passed: 1 to 5 on `951c943c`, 6 to 10 on `32871ac8` after four failed attempts of step 6 and the fix of [#156](https://github.com/recelilious/Paneport/pull/156), and 13 and 14 on `a4778c95` and `0af1b805`. The optional steps 11 and 12 were not run. On 2026-12-21, at about 13:01 UTC, recelilious accepted L4, with this record and its six deviations as they stand; until then the acceptance was still to come |
| Tester | `recelilious` |
| Date (UTC) | 2026-12-18 for steps 6 to 10; 2026-12-17 or 2026-12-18 for steps 1 to 5; 2026-12-20 for steps 13 and 14 |
