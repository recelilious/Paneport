# L4 First Windows Program Acceptance Record

| Part | Written by | Timestamp (UTC) |
|---|---|---|
| Template | Claude (Anthropic), for the Paneport project | 2026-12-03T12:32Z |

Back to the [evidence index](README.md).

This is the template of the acceptance record of the [L4 brief](../design/stages/L4-first-windows-program.md). **The acceptance run has not happened yet, and nothing in it is verified on a device.** The sample program's first runs, on 2026-12-06 and on 2026-12-09, ended at step 6 with `failed to load ntdll.dll error c0000017`; the [diagnostic record](2026-12-09-l4-pool-diagnostics.md) holds the sitting that found why, and the steps below are those for the build with pool layout D2. Every field marked _pending_ comes from recelilious's run. L4 is not a C-0012 gate. Which of L2's gates this run waits for is recelilious's decision. The commit that fills the record in also renames the file to the UTC date of the run and changes its link in the Records table of the [evidence index](README.md), gives its row there the verdict, and updates the brief.

The record and its attachments never hold what C-0012 section 4 forbids. On this run the likely leaks are what StikDebug, AltStore and Settings show: the Apple ID, the developer's name, the device's name and the re-signed bundle identifier, and the pairing file. **Never send a screenshot of StikDebug, a pairing file or a whole `.ips` file.** Paneport's Console, JIT setup and JIT pool layout pages are made to show none of these. Crop the console's screenshots to its text all the same, and look at a line that starts with `runtime:` before you send it: it may hold a path, whose long part you cover.

## Build and environment

| Field (C-0012 section 4) | Value |
|---|---|
| Feature | L4 First Windows program on the iPhone |
| Build: commit | _pending_: Commit in the Build section of Diagnostics |
| Build: version and CI run | _pending_: Version in the Build section of Diagnostics |
| Wine fork's commit | _pending_: Claude reads it from the submodule of the build's commit |
| FEX fork's commit | _pending_: Claude reads it from the submodule of the build's commit |
| Test programs | _pending_: Claude copies the hashes that the `ios` job's step "Check that the test programs are the files that the runtime job ran" printed |
| Flavor | The device test flavor, "Paneport Test", artifact `Paneport-test-<commit>` |
| Device model identifier | _pending_: Device section of Diagnostics |
| iOS version and build | _pending_: Device section of Diagnostics |
| Signing route | The free Apple account (D2) |
| Sideloading tool and its version | AltStore 2.3.3, carried over from the [L3 record](2026-12-06-l3-jit.md); not asked again |
| `get-task-allow` | _pending_: Entitlements section of Diagnostics |
| `com.apple.developer.kernel.increased-memory-limit` | _pending_: Entitlements section of Diagnostics |
| `com.apple.developer.kernel.extended-virtual-addressing` | _pending_: Entitlements section of Diagnostics. Absent is expected with the free account |
| JIT enabler and its version | StikDebug. Its version is Not recorded: it was asked at two earlier sittings and is not asked again |
| LocalDevVPN's version | Not recorded |
| Game Mode | _pending_: Game Mode level in the Memory section of Diagnostics |
| Memory limit read during the run | _pending_: Memory limit in the Console page's Summary |

## Steps

The steps are those of the brief, in plain words for someone who holds the phone, with the checks that M4.4 left to the device. Text in quotation marks is what Paneport shows, word for word. After each step, note "as expected", or what you saw instead. When a step fails, send its number and a screenshot of Paneport's page, and stop unless the step says to go on.

**Relaunch** below means: close Paneport in the app switcher, open it again, open Settings, "JIT setup", tap "Enable JIT", and wait until State reads "Ready (ready)", as in L3. Each launch of the app can run one Windows session only, so most steps begin with a relaunch. The steps use five or six launches.

**If JIT setup fails** (State reads "Failed (failed)", with a reason and the advice), a relaunch of Paneport alone may not help, as in the sitting of 2026-12-18. Close LocalDevVPN, StikDebug and Paneport in the app switcher, wait a moment, then redo the whole flow from the start: turn LocalDevVPN on, open Paneport, open Settings, "JIT setup" and tap "Enable JIT". Write in the Observed column of the step that a full restart was needed, and the reason that the page gave.

Since L5, the console's lines that come after the debugger detached start with the time since then, such as `[01:23.4]`, and "Export diagnostics" at the top of the page writes a file that holds the output, the Summary, the build, the device, the entitlements and the JIT states. One exported file for each launch replaces the screenshots of the console that the steps ask for.

| Step | What to do | Expected | Send back | Observed |
|---|---|---|---|---|
| 1 | Before you start: StikDebug is installed, with its pairing file imported, and LocalDevVPN is installed and turned on, as in L3. Install Paneport Test from AltStore's My Apps. If an older Paneport is installed, delete it first, so that the first launch installs the prefix. **Deleting it removes everything that the app holds, such as its settings, its crash records and the downloads of the Steam gate. First note the results of earlier gates that only the app shows.** Open StikDebug and look for Paneport in its list of apps. Then close StikDebug. | StikDebug lists Paneport. | Yes or no. No screenshot, and no version numbers. | _pending_ |
| 2 | Open Paneport Test. Open Developer, then "Console". Scroll the page while it works. | The page first says "The template prefix is being installed." and then "The template prefix was installed into ...", with a folder that starts with `Library/`, and with how many files were materialized and how long that took. The page scrolls without sticking. The list shows `console.exe` first. | The sentence, word for word, and whether the app stuck. | _pending_ |
| 3 | Do not enable JIT yet. Tap "Run sample program". | No program starts. "Windows programs need JIT. Open JIT setup, enable JIT, and come back." shows, with the button "Open JIT setup". | A screenshot. | _pending_ |
| 4 | Tap "Open JIT setup", then "Enable JIT", as in L3. Wait until State ends. If StikDebug says that the device connection or the developer disk image is not ready, re-download the developer disk image in StikDebug's settings and tap Enable JIT again, as in the L3 run of 2026-12-06. | State reads "Ready (ready)". "Pool granted" in Details says 512 MiB, or less when the memory limit is below 4,096 MB. The log has the line `JIT: region 3 keeps its view's maximum for the images (layout D2).` and no warning that a maximum "could not be lowered"; the Previous run page of the next launch shows the last 40 lines of the log. | A screenshot of Details and the timeline. | _pending_ |
| 5 | Go back, open Developer, then "JIT pool layout". **Tap only "Log the address map", and none of the three buttons P1 to P3.** Wait up to ten seconds. | "Logged." with the free addresses and the number of other executable pages (19 on 2026-12-09, small runs that nothing explains and that the page lists). Then a line about `0x140000000`, and a line that starts with `address map: max_address`, which ends in `wx 0 pool_max_writable 8192 pool_kept_max_writable 8192 pool_kept_data_max_exec 0`: 8192 is the image region's 128 MiB in 16 KiB pages, an inference from the 8192 that the suite's A0 gave for region U on 2026-12-09. "0x140000000: reserved, as it should be before a session." is the good case. If a line says "Tap again.", tap "Log the address map" once more. Anything else is a finding, not a failure of the run: go on. | A screenshot of the whole text. | _pending_ |
| 6 | Go back to "Console" and tap "Run sample program". Wait until the status says that the session ended. This may take a minute. Then, in the same launch, open Developer, "JIT pool layout" and tap "Log the address map" once more. | In this order: `console: Session started.`, `console: Process started.`, the greeting `console: hello from an x86-64 build`, a line `cpu: vendor ...` with `sse` and `sse2`, a line `checksum: 0x5e75a40f80343ce2 (expected 0x5e75a40f80343ce2), ... MiB/s`, a line `seh: ... pass`, a line `threads: ... pass`, `result: pass`, `console: Process exited with exit code 0.` and `console: Session ended.` Lines that start with `host:` or `runtime:` can stand between them. One `runtime:` line starts with `address space:`, and another, which is expected to show as a `runtime:` line too (an inference), starts with `jit pool:`: it has `pool_vm_failures 0`, `pool_vm_calls` above 0, `refusals 0`, `exec_pages_outside_pool 0`, `image_exec_pages_outside_pool 0`, `pool_pe_regions 1`, `pool_pe_refusals 0`, `pool_pe_code_bytes` above 0 and `pool_pe_bytes` within the image region's 134217728 bytes. A line `jit pool: 4 regions, 1 for images` comes first, when the fork takes the pool over. No line has both `jit pool:` and `failed at` (a refused call of the pool reads like `jit pool: ... failed at ... (kern 2)`). The second address map has `wx 0` and `pool_kept_data_max_exec 0`, `pool_max_writable` equal to `pool_kept_max_writable`, and the latter below 8192 by the pages that the images took. | Screenshots of the whole output, the `address space:` and `jit pool:` lines among it, the Summary, and the text of the second address map. | _pending_ |
| 7 | Open Settings, then go back to Developer, "Console". | The app answers, and the console still shows the output. A Windows program that ends does not end the app. | Yes or no. | _pending_ |
| 8 | Tap "Run sample program" again, in the same launch. | "A session has already run in this launch. Close Paneport in the app switcher, open it again, enable JIT and run the program again." shows. The earlier output and Summary stay. Nothing crashes. | A screenshot. | _pending_ |
| 9 | Close Paneport in the app switcher and open it again. Do not enable JIT yet. Open Settings, "JIT setup", and look at State. Then enable JIT, wait for "Ready (ready)", open "Console" and tap "Run sample program". | State first reads "Not enabled (not_debugged)". The console says "The template prefix in ... is up to date; nothing was installed." The program's lines are the same as in step 6, except for the figure before MiB/s. | Screenshots of the output and of the Summary. | _pending_ |
| 10 | Relaunch. In "Console", tap `threads.exe` in the list. | The last line of the program is `result: pass`, then `console: Process exited with exit code 0.` This is the check of the thread data that Wine and FEX rely on. A known rare failure is the set-back check, which the [runtime document](../design/runtime-ios.md) describes: if a `threads:` line fails, relaunch, run it once more, and send both. | Screenshots of the output. | _pending_ |
| 11 | Optional. Relaunch. In "Console", tap `file_io.exe`. | Every file operation passes, drive `C:` is seen, and the exit code is 0. | A screenshot. | _pending_ |
| 12 | Relaunch. **Run no program in this launch, before or after this step.** Open "JIT pool layout" and tap "P1: replace a range", then "P2: map a page twice", then "P3: writable and back", one after the other. | Each button gives one line that starts with `PASS:`, `REFUSED:`, `FAULT:` or `WRONG VALUE:`. The layout suite answered these questions on 2026-12-09 (the [diagnostic record](2026-12-09-l4-pool-diagnostics.md)), and under layout D2 none of the three decides anything, so this step is optional and only informative: any of the four lines is a result. If the app closes at one of them, note which one, and relaunch before the next. | The three lines, word for word. | _pending_ |
| 13 | Close Paneport in the app switcher, open it again, and open Diagnostics. | The Crash record section shows no record, unless a step above said that the app closed. | Screenshots of the Memory, Entitlements, Build, Device and Storage sections, and of the Crash record section. | _pending_ |
| 14 | Open the iPhone's Settings, General, iPhone Storage, Paneport Test, and read "Documents & Data". | A figure. The prefix holds about 696 MiB of copied files. If the figure is far below that, the copies share their space with the app. | The figure only. No screenshot. | _pending_ |
| 15 | Nothing on the phone: Claude fills in this record. | | | _pending_ |

## Metrics

From the Summary of the Console page, unless another place is named. The peak footprint is the highest reading, taken once a second and at each session event, so a short peak between two readings can be missed.

| Metric | Step 6 | Step 9 | Step 10 |
|---|---|---|---|
| Time from tap to first output line | _pending_ | _pending_ | _pending_ |
| Run time | _pending_ | _pending_ | _pending_ |
| Peak memory footprint | _pending_ | _pending_ | _pending_ |
| Memory limit | _pending_ | _pending_ | _pending_ |
| Thermal states | _pending_ | _pending_ | _pending_ |
| JIT pool granted | _pending_ | _pending_ | _pending_ |
| Lines dropped | _pending_ | _pending_ | _pending_ |
| Checksum value and throughput (the output's `checksum:` line) | _pending_ | _pending_ | Does not apply |
| Authorization time (Details of the JIT setup page) | _pending_ | _pending_ | _pending_ |

- **Prefix install** (step 2): how many files were materialized, and in how many milliseconds: _pending_
- **Documents & Data** (step 14): _pending_

## What M4.4 left to the device

| Check ([runtime-ios.md](../design/runtime-ios.md)) | Step | Result |
|---|---|---|
| Probe P1: a range of a prepared region is replaced (section 5.4) | 12 | _pending_ |
| Probe P2: a prepared page is mapped a second time (section 5.4) | 12 | _pending_ |
| Probe P3: a prepared page is made writable and executable again (section 5.4) | 12 | _pending_ |
| The address map, with `max_address` (section 6.3) | 5 | _pending_ |
| What lies at `0x140000000` before a session (section 6.3) | 5 | _pending_ |
| The session's window: the `address space:` line (section 6.3) | 6 | _pending_ |
| Executable pages outside the pool and the system's images (section 5.5) | 5 | _pending_ |
| The pool's counters in the `jit pool:` line, with no refused call (section 4.4) | 6 | _pending_ |
| The address map after the session: `wx`, and the image region's pages apart (section 5.5) | 6 | _pending_ |
| The self-check of the thread data (TSD): the session starts (section 6.1) | 6 | _pending_ |
| `threads.exe` under iOS's x18 rule (section 6.1) | 10 | _pending_ |
| The copy of the materialized files: count, time and storage (section 7) | 2, 14 | _pending_ |
| A printing program's output: lines dropped (section 8) | 6, 10 | _pending_ |

## Console output of step 6

_pending_: the complete output of step 6, scrubbed, so that L10's rerun can be compared with it.

```text
pending
```

## Logs

_pending_: scrubbed lines, if a step fails. Paneport has no log export yet, so the pages' texts stand in for it.

## Verdict

| Field | Value |
|---|---|
| Verdict | _pending_: Pass or Fail |
| Tester | `recelilious` |
| Date (UTC) | _pending_ |
