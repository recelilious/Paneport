# L5 One Triangle Acceptance Record

| Part | Written by | Timestamp (UTC) |
|---|---|---|
| Template | Claude (Anthropic), for the Paneport project | 2026-12-13T03:30Z |
| Results | Claude (Anthropic), from the reports of the sitting | 2026-12-20T16:25Z |
| Update | Claude (Anthropic), from the side chat's reading of the three exports of the final package (time of the edit) | 2026-12-20T16:36Z |
| Acceptance | Claude (Anthropic), from recelilious's answer (time of the edit) | 2026-12-21T13:18Z |

Back to the [evidence index](README.md).

This is the record of the phase 1 gate, One triangle, for the [L5 brief](../design/stages/L5-one-triangle.md). recelilious ran the gate on the phone on 2026-12-20 (UTC), from about 15:32 to 16:07, at the end of the sitting that it shares with [L4's acceptance run](2026-12-18-l4-first-program.md). A side chat guided the sitting one step at a time and sent the coordinating session 25 reports, which hold recelilious's words, what recelilious's screenshots showed and what the side chat read in the files of "Export diagnostics". Claude wrote this record from those reports and opened no export (C-0012 section 2: Claude cannot operate the iPhone). A value that the reports do not give reads "Not relayed": the export of that launch holds it, and the reports do not quote it. The update of 16:36 UTC added what the side chat then read in the three exports of the final package, the triangle's, the `window.exe` run's and the `smoke.exe` run's, and closed three of the first version's nine deviations (see the list below).

**What the record keeps apart.** "The device showed" is what Paneport's pages and exports held and what recelilious said. A **lead** is a reading of those facts by the side chat or by a later diagnosis that no measurement on the device confirmed.

**Acceptance.** The verdict below is the gate's by its criteria. Until 2026-12-21 it was provisional in one sense: L5's gate would count only once recelilious had accepted L4 and this record with its deviations, and if recelilious had not accepted, the gate row in the evidence README and the iOS 27.4 entry in `compat/ios-builds.json` would have reverted. On 2026-12-21, at about 13:01 UTC, recelilious accepted L4 and this record with its six deviations, as they stand. The gate counts, its verdict is Pass, and the iOS 27.4 entry stays. The answer does not accept L5 as a stage.

C-0012 section 3, which is authoritative, says that the gate passes when:

> A Direct3D 11 test program renders a rotating triangle full screen on the device. JIT authorization of the default pool succeeds, the debugger detaches, and the pool is then verified (C-0006). A scan of the process's memory regions during the run finds no mapping whose current protection is both writable and executable. Translated code keeps running for at least 10 minutes after the debugger detaches, including after the app goes to the background and returns. The record states the pool size, how long authorization took and the iOS build, which is then added to `compat/ios-builds.json`. The native host framework resolves as C-0009 section 4 describes.

The record and its attachments never hold what C-0012 section 4 forbids: no UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path. **Never send a screenshot of StikDebug or of Settings, a pairing file or a whole `.ips` file.** The exports stay where recelilious put them, and this record holds none of their paths. The two crash reports of the failed attempts reached the side chat whole, because their paths were given as attachments; only the output of a script that prints the exception and the frames left it, and this record keeps the system's frames of one of them.

## The sitting

The sitting followed a plan of 12 steps, with a 13th that was optional, and this record names them "sitting step 1" to "sitting step 13". Sitting steps 8 to 11 and 13 are this record's. The [L4 record](2026-12-18-l4-first-program.md) has the table of the six packages of the sitting, with their builds and fork commits. The gate ran on the last, `Paneport-test-0af1b805e520`, in three launches: the triangle (sitting steps 8 to 10), `window.exe` (11) and, after the launch of sitting step 12, `smoke.exe` (13).

### The failed attempts of the triangle (sitting step 8)

`d3d11_triangle.exe --seconds 720` failed three times, on three packages and for three causes, before it passed. Each time the sitting stopped at the step. The causes are those of the [L4 brief](../design/stages/L4-first-windows-program.md)'s session log.

| Attempt | Package | When (UTC) | The device showed | Cause | Fix |
|---|---|---|---|---|---|
| 1 | `32871ac8`, iOS 27.3 (24C65) | 2026-12-18, export made 15:49:17 | recelilious saw the screen flash black once. Exit code 3221225794 (0xC0000142), 48 ms after the runtime reported the start; run time 172 ms; no frames; no guest fault. `0024:err:opengl:DllMain Failed to load unixlib, status 0xc0000135`, then `0024:err:module:loader_init "opengl32.dll" failed to initialize, aborting` | The iOS build shipped the Windows half of `opengl32.dll` without its Unix library, so the module's start failed and the loader ended the process | [#160](https://github.com/recelilious/Paneport/pull/160), which builds that library for iOS |
| 2 | `c790cb75`, iOS 27.3 (24C65) | 2026-12-19 10:53:27 | The app closed right after the tap; the process had ended 121 ms after its start. Crash record: "The previous run ended with a fatal fault.", SIGTRAP, code 0, thread other. "Previous run": Mono's assertion `(current > *staddr) && (current < *staddr + *stsize)` on guest thread 0024, Wine's `Exception frame is not in stack limits => unable to dispatch exception.`, exit code 2147483905 (0x80000101), Mono's assertion `mono_thread_info_is_live (info)`, and no line `display driver: wineios.drv`. The crash report has a `UIView` laid out on that guest thread (under Logs) | When it loaded, the display driver committed a Core Animation transaction on a guest thread. Core Animation laid out the app's managed game view there, whose backing layer the app had handed over, and Mono, attaching the thread, found its stack pointer outside the stack's bounds (the brief's entry of 2026-12-19) | [#183](https://github.com/recelilious/Paneport/pull/183): the app hands over a stock `CAMetalLayer` sublayer with no delegate. [#184](https://github.com/recelilious/Paneport/pull/184), with the Wine fork's [pull request 7](https://github.com/recelilious/Paneport-wine/pull/7): the driver changes the layer and commits only on the main thread |
| 3 | `a4778c95`, iOS 27.4 (24D5036h) | 2026-12-20 05:10:15 | The app closed again; the process had ended 158 ms after its start, before any frame. The driver's load passed: `display driver: wineios.drv`. Then `info:  Using feature level D3D_FEATURE_LEVEL_11_0`, and 2 ms later `*** Terminating app due to uncaught exception 'NSInvalidArgumentException', reason: '-[AGXG18PDevice setShouldMaximizeConcurrentCompilation:]: unrecognized selector sent to instance 0x112230000'`, followed by the two assertions and the SIGTRAP of attempt 2. The app switcher's last picture was the game screen, all black | DXMT's Unix side sent a Metal hint that only macOS has to the device with no guard. Nothing caught the exception, so the runtime's handler for uncaught exceptions ran managed code on the guest thread (the brief's entry of 2026-12-20) | [#185](https://github.com/recelilious/Paneport/pull/185), with the DXMT fork's [pull request 2](https://github.com/recelilious/Paneport-dxmt/pull/2): the hint and the other selectors that its audit found are sent only when the object answers them, and every Unix call catches Objective-C exceptions. It also adds the witness that counts layouts off the main thread |
| 4 | `0af1b805`, iOS 27.4 (24D5036h) | 2026-12-20, from about 15:32:37 to 15:44:38 | Pass: steps 4 to 8 of the table below | | |

On `a4778c95`, sitting steps 1, 11 and 12 passed on 2026-12-20: `window.exe` with a turn ran to exit code 0 (export made 05:33:48 UTC), and the crash record was that of attempt 3.

## Build and environment

| Field (C-0012 section 4) | Value |
|---|---|
| Gate | Phase 1, One triangle |
| Build: commit | `0af1b805e5200da54d589c28d6ea0f05f73393a2`, from the export's Build section. It is the head of [#185](https://github.com/recelilious/Paneport/pull/185), and its source tree is that of `main` at `59c6bfd6`, the merge of #185 |
| Build: version and CI run | 0.1.0 (1661), device test flavor; Release, Mono, full ahead-of-time compilation, interpreter off, crash chaining off; run [50589108085](https://github.com/recelilious/Paneport/actions/runs/50589108085), with all six jobs green |
| Wine fork's commit | `7afced332e055524a70dae36f9c94dc9ce95a87a`, read from the submodule of the build's commit |
| FEX fork's commit | `7f25c3dc24a83c0ff9acc14822b1af63198dade5`, read from the submodule of the build's commit |
| DXMT fork's commit | `2a3574a41c23cc69fd40fc6d960aec8a437df689`, read from the submodule of the build's commit |
| Test programs | Not recorded: the hashes that the `ios` job printed were not copied. The job passed, and it fails when a bundled test program is not the file that the `runtime` job ran |
| Flavor | The device test flavor, "Paneport Test", artifact `Paneport-test-0af1b805e520`, 162,070,317 bytes |
| Device model identifier | `iPhone18,1` |
| iOS version and build | 27.4 (24D5036h), from the export's Device section. The crash report of attempt 3, on the same day, calls the system "iPhone OS 27.4 beta" |
| Signing route | The free Apple account (D2) |
| Sideloading tool and its version | AltStore 2.3.3, carried over from the [L3 record](2026-12-06-l3-jit.md); not asked again |
| `get-task-allow` | true in the code signature; true in the profile (line 20 of the triangle's export; the other two exports have the same line) |
| `com.apple.developer.kernel.increased-memory-limit` | true in the code signature; true in the profile (line 21) |
| `com.apple.developer.kernel.extended-virtual-addressing` | absent in the code signature; absent in the profile (line 22), as expected with the free account |
| JIT enabler and its version | StikDebug. Its version is Not recorded: it was asked at two earlier sittings and is not asked again |
| LocalDevVPN's version | Not recorded |
| Game Mode | "Game Mode level reached: yes" in the triangle's export; recelilious said at sitting step 12 that Game Mode was on |
| Memory limit read during the run | From 6,144 to 8,192 MB in the triangle's launch: 6,144 MiB only at the launch and around the trips to the background, 8,192 MiB everywhere else. 8,192 MB throughout the other two launches |
| Host's import and load path | From the Native host section of the triangle's export, lines 25 to 28: "Implementation: Native host (paneport_host)", "Interface version: 1.18", "Compatibility: Compatible: the app's bindings use version 1.18" and "Import: Framework: @rpath/paneport_host.framework/paneport_host, loaded from Frameworks/paneport_host.framework/paneport_host". The other two exports have the same lines |
| Metal language version of the shader library | Metal 3.1 for iOS 17, which the build checks ([graphics-dxmt.md](../design/graphics-dxmt.md) section 3) |

## Steps

The steps are those of the brief. Text in quotation marks is what Paneport shows. When the line at the top shows a writable and executable mapping ("W+X mapping") or a scan that failed, let the program run to its end, then export and send the file. **Relaunch** means: close Paneport in the app switcher, open it again, open Settings, "JIT setup", tap "Enable JIT", and wait until State reads "Ready (ready)". Each launch runs one Windows session, so the steps use two launches: one for the triangle and one for `window.exe`.

| Step | Brief | What to do | Expected | Send back | Observed |
|---|---|---|---|---|---|
| 1 | 1 | StikDebug and LocalDevVPN are set up and Paneport Test is installed, as for L4. | StikDebug lists Paneport. | Nothing new when L4's steps ran just before. | Sitting step 1, on `0af1b805`. Pass: after a fresh install from AltStore, StikDebug listed Paneport. |
| 2 | 2 | Open Paneport Test, then Diagnostics. | Import in the Host section reads "Framework: @rpath/paneport_host.framework/paneport_host, loaded from Frameworks/paneport_host.framework/paneport_host", and the ABI version is compatible. | Nothing: the export holds it. | Pass on `0af1b805`, read in the Native host section of each of its three exports (lines 25 to 28 of the triangle's, quoted under Build and environment): Import reads "Framework: @rpath/paneport_host.framework/paneport_host, loaded from Frameworks/paneport_host.framework/paneport_host", with host interface 1.18 and "Compatible: the app's bindings use version 1.18". Sitting step 2 had looked at it first on `951c943c`, on 2026-12-17 or 2026-12-18, in Diagnostics: the same Import line, with host ABI 1.16 and "Compatible: the app's bindings use version 1.16". |
| 3 | 3 | Open Developer, "Console". Do not enable JIT yet. In the list, tap `d3d11_triangle.exe --seconds 720`. | Nothing starts. "Windows programs need JIT. Open JIT setup, enable JIT, and come back." shows, with its button. | Yes or no. | **Not run with the triangle's entry** (deviation 2). Sitting step 2 made the same check with "Run sample program" on `951c943c`: no program started, and the page gave the JIT offer and "Nothing has run yet.". |
| 4 | 4 | Tap "Open JIT setup", then "Enable JIT". Wait until State ends. | State reads "Ready (ready)". The pool granted is 512 MiB, the default, unless the memory limit is below 4,096 MB. | Nothing: the export holds the states, the times and the pool. | Sitting step 8, on `0af1b805`. Pass. Ready, with 512 MiB granted of 512 MiB asked, in 4 of 4 regions. The authorization took 2,154 ms: 2,102 ms in Requesting and 51 ms in Verifying. `the probe passed on 36 pages of 4 regions`. The debugger detached at 15:32:32 UTC. |
| 5 | 5 | Go back to "Console" and tap `d3d11_triangle.exe --seconds 720` again. | Within a minute the whole screen, edge to edge, is dark blue (20, 40, 90), and an orange triangle (230, 120, 20) turns in its middle. The line at the top shows the time since the debugger detached, a frame count that grows every 10 seconds, and the latest scan, without a writable and executable mapping. | A photo or a screenshot without the status bar. | Sitting step 8, on `0af1b805`, after three failed attempts on earlier packages (the table above). Pass. recelilious: "It worked! A very smooth turning triangle! After the turn, it was stretched. Getting to the home screen took a single swipe, and the return was smooth, with no stutter and no crash." The sitting added a turn of the phone and a short trip to the Home screen to this step. recelilious reported no black or frozen picture after either, and none of the failures that the step listed. **Deviations 3 and 4:** recelilious sent words and no photo, and did not name the colors, the edges or the status line; after a turn the picture was stretched. The export has `d3d11_triangle: triangle, 720 seconds, vsync on` and `info: window 1206x2622`, which is the screen's native size, and a frame count at every heartbeat. |
| 6 | 6 | When the line shows at least 3 minutes since the detach, go to the Home screen, wait at least one minute, and come back to Paneport. | Within a few seconds the triangle turns again. The frame count goes on from where it stopped, and the next scan has no finding. | Yes or no, and what you saw if it differs. | Sitting step 9, on `0af1b805`. Pass. recelilious: "Yes, it resumed directly, no crash, no freeze.", in answer to the expected result as a question. The export: the display layer was detached at 07:19.0 since the detach and attached again at 09:36.9; the app was in the background for 137.1 s from 07:19.5. The count was 25,855 frames at 09:36.8 and 26,371 at 09:45.5, so the program was back at 60 frames per second at once. |
| 7 | 7 | Leave the program alone until it ends by itself, 12 minutes after its start. The screen stays on. | At 10:00 since the detach the triangle still turns, and no scan has a finding. Then the console comes back. | Yes or no. | Sitting step 10, on `0af1b805`. Pass. recelilious: the triangle was still turning at 10:00, and the phone was not hot. The program ended by itself: `The Windows process ended with exit code 0, 720357 ms after the runtime reported its start.` |
| 8 | 8, 10 | In the same launch, look at the console, then tap "Export diagnostics" and send the file. | The console shows `console: Process exited with exit code 0.` and `console: Session ended.`, and then the scan summary: the number of scans, no finding, no failed scan, and the times from the detach to the last heartbeat and to the end of the run. The export has the frames with the median and the 1% low, scans without a finding (the first, the last, one for each change of the app's life cycle, and one for every 10 to 11 seconds that the app was in front: at least 65 in 720 seconds, less about 6 for each minute in the background, where iOS suspends the app), a last heartbeat at 10:00 or more since the detach, the trip to the background with its length, the peak footprint and the thermal states. | The file. | Sitting step 10, on `0af1b805`. Pass. Export made at 15:48:50 UTC. `result: pass` and exit code 0. "The run made 65 scans.", "The scans found 0 W+X findings in all, at 0 distinct mappings.", "No scan failed." From the detach to the last heartbeat: 12:05.5; to the end of the run: 12:05.6. The export lists 74 scans in all (2 before the detach, 5 at the JIT states, the 65 of the run and 2 after it), each with 0 findings and none failed. 72 heartbeats and 34,769 frames; median 60.0 fps and 1% low 2.3 fps (deviation 5); peak footprint 865 MB; thermal state serious at 0.0 s, fair from 344.3 s and nominal after the run. |
| 9 | 9 | Relaunch. In "Console", tap `window.exe`. Turn the phone once while a color shows. | The whole screen, edge to edge, is red (200, 30, 60) for five seconds, then blue (20, 120, 220) for five seconds, with no border, stretching or other color. After the turn the window fills the new orientation. Exit code 0. The line `display: monitor` has the screen's native pixels. The modes are 1/1, 3/4, 2/3, 1/2 and 1/3 of them, each at the screen's refresh rate and, above 60 Hz, at 60 Hz too. No scan has a finding. | What you saw, and the exported file of this launch. | Sitting step 11, on `0af1b805`. Pass. recelilious: "Yes, all of it filled the screen.": red and blue each filled the screen, and the picture still filled it after the turn. Export made at 15:57:26 UTC: exit code 0 and `result: pass`; `window: painted 1 with 200 30 60` and `window: painted 2 with 20 120 220`; `display: monitor 1206x2622`, `display: current 1206x2622, 120 Hz, 32 bits` and `display: 10 modes`, which are 1206x2622, 904x1966, 804x1748, 602x1310 and 402x874, each at 120 and 60 Hz; the layer was resized to 2622x1206 at 00:19.3 and back to 1206x2622 at 00:21.1; 3 scans in the run and 10 in the export, 0 findings, none failed. The program prints its display lines only at its two paints, which both came before the turn, so the export shows the host's resizes and not Wine's monitor after the turn. The step had passed before, on `a4778c95` at about 05:33 UTC of the same day, with one turn and the same lines. |
| 10 | 10 | Open both files on Windows. | They open as text and hold none of the items that this record must never hold. | Yes or no. | Pass, as a check of its own, made after the sitting. The side chat read every line of the three exports of `0af1b805` as text (438, 195 and 188 lines) with a pattern for each kind of C-0012 section 4, and looked at every hit itself. It found none of the 16 kinds in any export: UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name and local path. The patterns matched only harmless text: the 40-hex commit hash of the Build section, the blank form label "Signing route (free or paid team):", and two memory byte counts (8053063680 and 8053067776) in the ten-character check. The only paths are app-relative, with no device, user or container part: the two forms of the host's framework path and `Library/Application Support/Paneport/prefixes/shared`. The exports hold load and pool addresses and UTC times, which are not among the items of C-0012 section 4. In the export of `32871ac8` the side chat had found one line that a test build should not hold (the observations of the [L4 record](2026-12-18-l4-first-program.md)); none of the three exports of the final package has a system-log line (the rule came with [#161](https://github.com/recelilious/Paneport/pull/161)): no line has a date-time with fractions, a `name[pid:tid]` shape or the word pid, and every `runtime: stderr:` line is a Wine fixme or error, a DXMT info line or a vkd3d fixme. |
| 11 | 11 | Nothing on the phone: Claude fills in this record and, after a Pass, adds the iOS build to `compat/ios-builds.json`. | | | Done by this record, by `compat/ios-builds.json`, which lists iOS 27.4 (24D5036h) on `iPhone18,1` with this record, and by the gate's row in the [evidence index](README.md). |

## The optional step: `smoke.exe --pixel-constants --seconds 20`

Sitting step 13 is not a step of the brief and no criterion of the gate. It ran last, on `0af1b805`, in a launch of its own (the debugger detached at 16:06:13 UTC; export made at 16:07:21 UTC). It draws with a pixel shader that reads its color from a constant buffer, which the macOS harness of CI loses.

- **Pass.** recelilious: "Yes, the blue background with the orange triangle, as you described", and the tone was heard.
- The program read its last frame back: `smoke: scan: 382607 pixels differ from the clear color, box (132, 769)-(1071, 1583), center 230 120 20, first 230 120 20 at (604, 769)`. The center is the triangle's color, (230, 120, 20), and the corners are the clear color, which is the program's check "the last frame shows the triangle in its color".
- `smoke: window 1206x2622, Direct3D feature level 11_0`; `audio: mix format = 48000 Hz, 2 channels, 32-bit float`; `info: wrote 967680 frames of the tone`, which is 20.16 s at 48 kHz; `input: ready`; `memory: the calls agree on the physical memory: pass`; `result: pass`.
- Exit code 0, 20,402 ms after the runtime reported the start; run time 20,540 ms; 302 ms from the tap to the first output line; peak footprint 841 MB; memory limit 8,192 MB throughout; thermal state nominal; no line dropped.
- JIT: Ready, 512 of 512 MiB in 4 of 4 regions; authorization 2,061 ms (DebuggerAttached 2 ms, Requesting 2,016 ms, WaitingDetach 0 ms, Verifying 45 ms); the probe passed on 36 pages of 4 regions. Pool: `pool_pe_bytes 55443456`, `pool_fex_peak_bytes 16842752`.
- 4 scans in the run and 11 in the export, 0 findings, none failed.

## Criteria

Each result is the criterion's by what the device showed on `0af1b805`. What recelilious has to accept is in the deviations below.

| Criterion | Steps | Result |
|---|---|---|
| G1. A Direct3D 11 test program renders a rotating triangle full screen | 5, 6, 7 | Pass, by recelilious's words. The triangle turned for the whole 720 s, in a window of the screen's native 1206x2622 pixels, by recelilious's words and 34,769 frames. Deviations 3 and 4 |
| G2. Authorization of the default pool succeeds, the debugger detaches, and the pool is verified | 4 | Pass. 512 MiB of 512 MiB in 4 of 4 regions, the detach at 15:32:32 UTC, and the probe passed on 36 pages of 4 regions |
| G3. No mapping whose current protection is both writable and executable during the run | 5, 6, 7, 8 | Pass. 65 scans during the run and 74 in the launch, 0 findings, no failed scan |
| G4. Translated code runs for at least 10 minutes after the detach, including a background trip | 6, 7, 8 | Pass. The last heartbeat came 12:05.5 after the detach, and the run held one trip to the background of 137.1 s and three short ones |
| G5. The record states the pool size, the authorization time and the iOS build, and the build is added to `compat/ios-builds.json` | 2, 4, 11 | Pass. 512 MiB, 2,154 ms, iOS 27.4 (24D5036h) on `iPhone18,1`; the commit of this record adds the build |
| G6. The native host framework resolves as C-0009 section 4 describes | 2 | Pass. C-0009 section 4 has the bindings import the host as `@rpath/paneport_host.framework/paneport_host` and the gate check that this resolves. On `0af1b805` (host interface 1.18) the Import line of each export reads "Framework: @rpath/paneport_host.framework/paneport_host, loaded from Frameworks/paneport_host.framework/paneport_host", with "Compatible: the app's bindings use version 1.18"; every launch started the host. Also seen on `951c943c` (1.16) |

## Deviations

1. **The attempts.** Sitting step 8 failed on three packages before it passed, and each fix changed the build. The gate's steps all ran on the final package but for the one below.
2. **The JIT offer** (step 3) was checked with the sample program on `951c943c`, not with the triangle's entry on `0af1b805`.
3. **No picture.** Step 5 asks for a photo or a screenshot; recelilious gave words. The words do not name the dark blue, the edges or the status line. The `smoke.exe` run of the same package, whose last frame the program read back, had the triangle's exact color at its center and the clear color at its corners.
4. **Stretched after a turn.** recelilious saw the triangle's picture stretched after the phone was turned. Lead, by the side chat: `d3d11_triangle.c` reads its client size once, sizes its swap chain from it and handles neither `WM_SIZE` nor `ResizeBuffers`, so the picture of the launch's size is scaled over the turned view; that is what a program does that never resizes its swap chain, and no fault of the runtime. `window.exe` fills the screen with one color and cannot show a stretch. No test program resizes its swap chain yet, so an undistorted picture after a turn is not verified on device.
5. **The 1% low of 2.3 fps.** The median was 60.0 fps. The program computes the 1% low from the slowest hundredth of its frame times, here 348 of 34,769, and the 137.1 s in the background and the shorter trips fall into them (a lead, computed from the reports, not a measurement). Between the trips every heartbeat shows 600 frames in 10 s (under Logs). C-0012 sets no frame rate for this gate; the phase 2 gate does, and a run that goes to the background needs another measure there.
6. **The system changed during the sitting.** The gate ran on iOS 27.4 (24D5036h); L4's program steps ran two days earlier on 27.3 (24C65).

The first version of this record had nine deviations. Three were closed by the side chat's reading of the three exports of the final package: the host's import (G6), the exports not checked item by item (step 10) and the values not relayed (the entitlements, the times in DebuggerAttached and WaitingDetach, `pool_pe_bytes` and the mappings whose maximum protection allows both). The list above is renumbered.

## Metrics

All on `0af1b805`, from the reports' quotes of the exports.

| Metric | Triangle | `window.exe` |
|---|---|---|
| JIT pool requested and granted | 512 MiB and 512 MiB, 4 of 4 regions | 512 MiB and 512 MiB, 4 of 4 regions |
| Authorization time, from `requesting` to `ready` | 2,154 ms | 2,042 ms |
| Time in each JIT state | DebuggerAttached 2 ms, Requesting 2,102 ms, WaitingDetach 1 ms, Verifying 51 ms | DebuggerAttached 6 ms, Requesting 1,995 ms, WaitingDetach 2 ms, Verifying 45 ms |
| Image regions, image spans and refusals (`pool_pe_regions`, `pool_pe_bytes`, `pool_pe_refusals`) | `pool_pe_images 26`, `pool_pe_regions 1`, `pool_pe_bytes 48431104`, `pool_pe_slot_bytes 48562176`, `pool_pe_refusals 0`, `refusals 0`. The failed run of `a4778c95`, with the same 26 images, had the same three values | `pool_pe_images 20`, `pool_pe_bytes 29556736`, `pool_pe_refusals 0`, `refusals 0`; the regions not relayed |
| Generated code at its largest (`pool_fex_peak_bytes`) | 16,842,752 bytes | 16,842,752 bytes |
| Instruction cache flushes (`icache_flushes`) | 166 | 181 |
| Time from the detach to the last heartbeat | 12:05.5 | Does not apply |
| Time from the detach to the end of the run | 12:05.6 | 00:23.9 |
| Length of the trip to the background | 137.1 s, from 07:19.5 since the detach. Three short trips before it: 3.6 s, 1.3 s and 1.1 s | None during the run; 7.4 s for the JIT enabler, before the detach |
| Scans and findings | 65 in the run, 74 in the export; 0 findings; 0 failed | 3 in the run, 10 in the export; 0 findings; 0 failed |
| Mappings whose maximum protection allows both (a measure, no finding) | A count that ends every scan row of the export, apart from the findings. Inside the run (the rows from the timer scan at +00:15.3 to the run's end at +12:05.6): 5,977 to 5,997 regions and 30,133,223,424 to 30,153,916,416 bytes. The rows before it: 177 regions and 158,662,656 bytes on entering the background before the detach; 187 and 161,464,320 on the return; 8,380 and 295,698,432 at JIT state DebuggerAttached; 8,380 and 295,682,048 at Ready; 6,240 and 30,116,937,728 when the run began. After it: 5,983 and 30,137,253,888 on the return to the foreground at +15:46.3 | Not relayed |
| Frames | 34,769, in 72 heartbeats | Does not apply |
| Median and 1% low frame rate | 60.0 fps and 2.3 fps (deviation 5) | Does not apply |
| Time from the tap to the first output line | 248 ms | 226 ms |
| Run time | 720,480 ms | 10,618 ms |
| Peak memory footprint | 865 MB | 852 MB |
| Thermal states over time | Serious at 0.0 s, fair from 344.3 s, nominal after the run. recelilious: the phone was not hot | Nominal |
| Lines dropped | 0 | 0 |
| Guest faults that reached the guest handler | 3, all handled | 1, handled |
| Layouts off the main thread (the witness of #185) | 0 and 0 in each of seven lines | 0 and 0 in its one line |

## What the gate also answers

| Question | Where | Answer |
|---|---|---|
| Does iOS refuse the GPU work that DXMT submits after the scene went inactive? ([display-driver.md](../design/display-driver.md) section 4) | Lines with `Device error at frame` near the trip to the background, and every other `err:` or `warn:` line there. The export says how many of the console's lines were removed | No sign of a refusal. The reports list every kind of error line of the run and name none at the trips: the `vulkan_init_once` error (Wine has no Vulkan), the `wgl` `internal_context_create` error, six `get_core_id_regs_arm64` fixmes and two vkd3d "Ignoring flags 0x800" fixmes. No line came from winemetal. After 137.1 s in the background the program was back at 60 frames per second at once. How many lines the export removed was not relayed. A lead on what happens while the layer is detached is in the observations |
| How many image regions do Direct3D titles need, and how much is left for generated code? ([runtime-ios.md](../design/runtime-ios.md) section 5.7) | The `jit pool:` lines | One region was enough, with no refusal: 26 images for the triangle, 33 for `smoke.exe` and 20 for `window.exe`. The 26 images took 48,562,176 bytes of slots in the failed run of `a4778c95`, the 36 % of one region that CI measured. Generated code peaked at 16,842,752 bytes, in each run that quotes it |
| What does DXMT log when a program makes its device? ([session-flow.md](../design/session-flow.md) section 9) | The first `info:  ` lines of the triangle | `info:  Failed to set Metal cache path, fallback to system default` first, in both Direct3D runs and not in `window.exe`; then `info:  Maximum supported feature level: D3D_FEATURE_LEVEL_11_1` and `info:  Using feature level D3D_FEATURE_LEVEL_11_0` |

## Observations

None of these failed a step.

- **Guest faults, all handled.** The triangle's run had 3 faults that reached the guest handler, `window.exe` 1 and `smoke.exe` 2, each "handled", with 0 declined and 0 not finished. One SIGBUS (10) with `si_code 1` at the address `0x7fbee83b08`, in no known region, is the first fault of every passing run since `32871ac8` whose faults the reports list, and of the failed run of `a4778c95`, always from the image region at a program counter that ends in `0x490`: `+0x7a0b490` for the triangle, `+0x7a07490` for `window.exe` and `+0x7a03490` for `smoke.exe`. The triangle's two others are equal: SIGBUS at `JIT pool region 0 execute view +0xc118`, address `0x7faee64000`. The second of `smoke.exe` has the first's program counter and the address `0x73b0007708`. Lead, by the side chat: one instruction of one image, placed in steps of 16 KiB by what loads before it; it belongs to a normal start.
- **The thermal state** was serious when the triangle's run began, fair from 344.3 s and nominal after the run, while recelilious found the phone not hot at the end. The two shorter runs after it were nominal throughout. What had heated the phone before the run was not recorded.
- **Each turn adds frames.** The 10 s of the run that hold four turns and no detach have 657 frames, where the quiet ones have 599 to 601: about 14 frames for a turn (lead, by the side chat). The windows are under Logs.
- **Presents while detached.** The display layer was detached for 2.1 s at 00:13.0 without a trip to the background, and the 10 s around it have 601 frames. The windows with a trip to the background fall short by about the time in the background, not by the time detached: 196 frames for 3.6 s, 44 for 1.3 s and 35 for 1.1 s. Lead, by the side chat: frames go on at the usual rate while the layer is detached and the app is still active, and stop only in the background. Why the layer was detached without a trip was not asked; the side chat's guess is Control Center, which the step sent recelilious to for the rotation lock, and the same 2.3 s of detach are in the `window.exe` run of `a4778c95`.
- **A line that the side chat withdrew.** Its report of sitting step 10 said that frames went on "at more than 60 fps in the first window" while the layer was detached. It had placed the detach of 00:13.0 in the window of 657 frames by the console's clock. By the program's clock, which starts at about 00:05.4, that detach lies in the first window, of 601 frames, and the 657 belong to the four turns. The next report withdrew the line, and this record does not use it.
- **Missed heartbeats print in a burst.** After the long trip the program printed 14 heartbeat lines within 0.2 s, all reading "heartbeat after 571 seconds", for the frames 25,842 to 25,855: it moves its next heartbeat on by 10 s once a frame. The count still ended at 72.
- **A return to a turned phone comes through portrait.** Each return from the Home screen while the phone was turned brought the layer back at 1206x2622 first and resized it to 2622x1206 0.3 to 0.4 s later. recelilious saw no flicker.
- **The address-space layout differs between launches** of the one package:

  | Launch | `host_bytes` | `pieces` | Write view of region 3 |
  |---|---|---|---|
  | Triangle | 268435456 | 4 | `0x170be0000` |
  | `window.exe` | 536870912 | 2 | `0x7000000000` |
  | `smoke.exe` | 268435456 | 3 | `0x175b78000` |

- **Wine's monitor after a turn** is not shown by any export: `window.exe` prints its display lines at its two paints, and the turns came after them.
- **The cache path.** `info:  Failed to set Metal cache path, fallback to system default` stands at the start of every Direct3D run of the sitting. Whether the shader cache then lies where C-0004 section 4 puts it was not looked at.
- **Lines that only the test build shows:** `stderr: 0024:err:vulkan:vulkan_init_once Wine was built without Vulkan support.` and `stderr: 0024:err:wgl:internal_context_create Failed to create internal root context ...` in every run with a window, and in `smoke.exe` three more fixmes (`NtQuerySystemInformation info_class SYSTEM_PERFORMANCE_INFORMATION`, `get_thread_times not implemented on this platform` and `set_native_thread_name setting other thread name not supported`).

## Logs

The exports were not copied into this record; these are the lines that the reports quote.

The triangle's first 40 s on `0af1b805`, with the times since the detach. The line about the layout is the witness of #185, written at each detach of the display:

```text
[00:05.3] d3d11_triangle: an x86-64 build
[00:05.3] d3d11_triangle: triangle, 720 seconds, vsync on
[00:05.4] info: window 1206x2622
[00:13.0] console: The display was laid out off the main thread 0 times for the game view and 0 times for the overlay.
[00:13.0] host: The display layer was detached.
[00:15.1] host: The display layer was attached: 1206x2622 pixels at scale 3.00, 120.0 Hz.
[00:15.4] info: heartbeat after 10 seconds, 601 frames
[00:16.2] host: The display layer was resized: 2622x1206 pixels at scale 3.00, 120.0 Hz.
[00:19.2] host: The display layer was resized: 1206x2622 pixels at scale 3.00, 120.0 Hz.
[00:21.5] host: The display layer was resized: 2622x1206 pixels at scale 3.00, 120.0 Hz.
[00:24.1] host: The display layer was resized: 1206x2622 pixels at scale 3.00, 120.0 Hz.
[00:25.4] info: heartbeat after 20 seconds, 1258 frames
[00:35.5] info: heartbeat after 30 seconds, 1857 frames
[00:45.4] info: heartbeat after 40 seconds, 2458 frames
```

The short trips of sitting step 8:

```text
[03:15.5] info: heartbeat after 190 seconds, 11457 frames
[03:16.5] host: The display layer was detached.
[03:17.5] host: Audio is paused.
[03:21.3] host: The display layer was attached: 1206x2622 pixels at scale 3.00, 120.0 Hz.
[03:21.3] host: Audio is active again.
[03:25.5] info: heartbeat after 200 seconds, 11861 frames
[03:26.0] host: The display layer was detached.
[03:27.0] host: The display layer was attached: 1206x2622 pixels at scale 3.00, 120.0 Hz.
[03:28.8] host: The display layer was resized: 2622x1206 pixels at scale 3.00, 120.0 Hz.
[03:29.8] host: The display layer was detached.
[03:30.6] host: Audio is paused.
[03:32.1] host: The display layer was attached: 1206x2622 pixels at scale 3.00, 120.0 Hz.
[03:32.1] host: Audio is active again.
[03:32.4] host: The display layer was resized: 2622x1206 pixels at scale 3.00, 120.0 Hz.
[03:35.5] info: heartbeat after 210 seconds, 12417 frames
[03:35.5] host: The display layer was detached.
[03:36.3] host: Audio is paused.
[03:37.6] host: The display layer was attached: 1206x2622 pixels at scale 3.00, 120.0 Hz.
[03:37.6] host: Audio is active again.
[03:38.0] host: The display layer was resized: 2622x1206 pixels at scale 3.00, 120.0 Hz.
[03:38.1] host: The display layer was resized: 1206x2622 pixels at scale 3.00, 120.0 Hz.
[03:45.5] info: heartbeat after 220 seconds, 12982 frames
[03:55.5] info: heartbeat after 230 seconds, 13582 frames
```

The witness's line stands before each of the four detaches of that block too, and reads 0 and 0 each time.

Frames in each 10 s of the program's clock, from the heartbeats:

| Seconds | Frames | In it |
|---|---|---|
| 0 to 10 | 601 | the detach of 2.1 s, with no trip to the background |
| 10 to 20 | 657 | four turns |
| 20 to 30 | 599 | |
| 30 to 40 | 601 | |
| 170 to 180 | 600 | |
| 180 to 190 | 600 | |
| 190 to 200 | 404 | a detach of 4.8 s, with 3.6 s in the background |
| 200 to 210 | 556 | a detach of 1.0 s with no trip; a detach of 2.3 s, with 1.3 s in the background; two turns |
| 210 to 220 | 565 | a detach of 2.1 s, with 1.1 s in the background; two turns |
| 220 to 230 | 600 | |

The session of `window.exe` on `a4778c95` (2026-12-20, export made 05:33:48 UTC), the first run in which the driver's load passed on the phone:

```text
[00:08.6] host: The display layer was attached: 1206x2622 pixels at scale 3.00, 120.0 Hz.
[00:08.7] runtime: display driver: wineios.drv
[00:08.7] window: client 1206x2622
[00:08.7] window: painted 1 with 200 30 60
[00:12.4] host: The display layer was detached.
[00:13.9] window: client 1206x2622
[00:13.9] window: painted 2 with 20 120 220
[00:14.7] host: The display layer was attached: 1206x2622 pixels at scale 3.00, 120.0 Hz.
[00:15.7] host: The display layer was resized: 2622x1206 pixels at scale 3.00, 120.0 Hz.
[00:18.6] host: The display layer was resized: 1206x2622 pixels at scale 3.00, 120.0 Hz.
[00:19.1] result: pass
[00:19.1] host: The Windows process ended with exit code 0, 10499 ms after the runtime reported its start.
```

Attempt 1 (`32871ac8`, 2026-12-18), from the export:

```text
[00:12.5] host: The display layer was attached: 1206x2622 pixels at scale 3.00, 120.0 Hz.
[00:12.5] console: Process started.
[00:12.5] runtime: stderr: info:  Failed to set Metal cache path, fallback to system default
[00:12.5] runtime: stderr: 0024:err:opengl:DllMain Failed to load unixlib, status 0xc0000135
[00:12.5] runtime: stderr: 0024:err:module:loader_init "opengl32.dll" failed to initialize, aborting
[00:12.5] runtime: jit pool: icache_flushes 1 icache_flush_bytes 10584
[00:12.5] host: The Windows process ended with exit code 3221225794, 48 ms after the runtime reported its start.
[00:12.5] host: Guest faults since the session started: none reached the guest handler.
[00:12.5] console: Process exited with exit code 3221225794 (0xC0000142).
[00:12.5] host: The display layer was detached.
```

Attempt 2 (`c790cb75`, 2026-12-19 10:53:27 UTC), from recelilious's screenshots of "Previous run", which the side chat typed out; the page had replaced a path and two numbers:

```text
.639 stderr: info:  Failed to set Metal cache path, fallback to system default
.652 stderr: error: * Assertion at <path>, condition `(current > *staddr) && (current < *staddr + *stsize)' not met
.652 stderr: 0024:err:seh:report_invalid_frame invalid frame 7fffff90b0 (<number>-<number>)
.652 stderr: 0024:err:seh:NtRaiseException Exception frame is not in stack limits => unable to dispatch exception.
.652 stderr: 0024:err:seh:NtRaiseException Unhandled exception code 80000101 flags 9 addr 0x25f9f21fc, 0 parameters: 0 0
.652 stderr: error: * Assertion at <path>, condition `mono_thread_info_is_live (info)' not met
.652 Warning NativeHost: The Windows process ended with exit code 2147483905, 121 ms after the runtime reported its start.
.652 Warning NativeHost: Guest fault 1: SIGABRT (6), si_code 0, route thread mark, thread mark guest, pc 0x000000025f9f21fc (no known region), address 0x000000025f9f21fc (no known region).
```

The crashed thread of that run's crash report, from its last frame upwards, with the system's frames by name and the frames of the app and of Wine counted:

```text
QuartzCore   CA::Layer::update_if_needed_
QuartzCore   CA::Layer::perform_update_
QuartzCore   -[CALayer layoutSublayers]
UIKitCore    -[UIView(CALayerDelegate) layoutSublayersOfLayer:]
             11 frames of the app's executable
libsystem_c  abort
wine_ntdll   NtRaiseException, then NtTerminateProcess
libsystem_pthread  pthread_exit, _pthread_exit, _pthread_tsd_cleanup
             7 frames of the app's executable
libsystem_c  abort, __abort (EXC_BREAKPOINT, SIGTRAP)
```

Attempt 3 (`a4778c95`, 2026-12-20 05:10:15 UTC), from "Previous run":

```text
05:10:15.442 Warning NativeHost: stderr: info:  Failed to set Metal cache path, fallback to system default
05:10:15.455 Information NativeHost: display driver: wineios.drv
05:10:15.466 Information NativeHost: d3d11_triangle: triangle, 720 seconds, vsync on
05:10:15.488 Warning NativeHost: stderr: info:  Maximum supported feature level: D3D_FEATURE_LEVEL_11_1
05:10:15.488 Warning NativeHost: stderr: info:  Using feature level D3D_FEATURE_LEVEL_11_0
05:10:15.490 Warning NativeHost: stderr: *** Terminating app due to uncaught exception 'NSInvalidArgumentException', reason: '-[AGXG18PDevice setShouldMaximizeConcurrentCompilation:]: unrecognized selector sent to instance 0x112230000'
05:10:15.490 Warning NativeHost: stderr: *** First throw call stack:
05:10:15.491 Warning NativeHost: stderr: ()
05:10:15.491 Warning NativeHost: stderr: error: * Assertion at <path>, condition `(current > *staddr) && (current < *staddr + *stsize)' not met
05:10:15.491 Warning NativeHost: stderr: 0024:err:seh:NtRaiseException Exception frame is not in stack limits => unable to dispatch exception.
05:10:15.491 Warning NativeHost: stderr: error: * Assertion at <path>, condition `mono_thread_info_is_live (info)' not met
05:10:15.491 Warning NativeHost: The Windows process ended with exit code 2147483905, 158 ms after the runtime reported its start.
05:10:15.491 Warning NativeHost: Guest faults since the session started: 2 reached the guest handler (2 handled, 0 declined, 0 not finished); 2 listed below.
```

## Verdict

| Field | Value |
|---|---|
| Verdict | Pass, by the gate's criteria: G1 to G6 on `Paneport-test-0af1b805e520`, with the six deviations above. The verdict was provisional until 2026-12-21, when recelilious accepted L4 and this record with its deviations, as they stand, at about 13:01 UTC; the gate counts from then. Only recelilious can waive a criterion |
| Tester | `recelilious` |
| Date (UTC) | 2026-12-20 |
