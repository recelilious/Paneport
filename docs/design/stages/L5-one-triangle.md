# L5 One triangle

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-21T05:09Z |

Back to the [development plan](../development-plan.md).

## Stage status

| Stage | Title | Level | Status | Branch or PR | Last session |
|---|---|---|---|---|---|
| L5 | One triangle | Large | In progress | [#91](https://github.com/recelilious/Paneport/pull/91) | 2026-12-20 |
| M5.1 | iOS display driver | Medium | Done | [#63](https://github.com/recelilious/Paneport/pull/63) | 2026-12-03 |
| M5.2 | DXMT on the runtime | Medium | Done | [#66](https://github.com/recelilious/Paneport/pull/66) | 2026-12-04 |
| S5.0.1 | W^X region scanner and the 10-minute and background checks | Small | Done | [#91](https://github.com/recelilious/Paneport/pull/91) | 2026-12-13 |
| S5.0.2 | Diagnostics export for evidence | Small | Done | [#91](https://github.com/recelilious/Paneport/pull/91) | 2026-12-13 |
| S5.0.3 | Verified iOS build entry for the phase 1 gate | Small | Done | [#190](https://github.com/recelilious/Paneport/pull/190) | 2026-12-21 |
| S5.1.1 | Driver skeleton and registration | Small | Done | [#63](https://github.com/recelilious/Paneport/pull/63) | 2026-12-03 |
| S5.1.2 | Virtual monitor and display modes | Small | Done | [#63](https://github.com/recelilious/Paneport/pull/63) | 2026-12-03 |
| S5.1.3 | Window to layer mapping | Small | Done | [#63](https://github.com/recelilious/Paneport/pull/63) | 2026-12-03 |
| S5.1.4 | Event processing for display changes | Small | Done | [#63](https://github.com/recelilious/Paneport/pull/63) | 2026-12-03 |
| S5.1.5 | Host display API | Small | Done | [#63](https://github.com/recelilious/Paneport/pull/63) | 2026-12-03 |
| S5.1.6 | Harness layer host and readback | Small | Done | [#63](https://github.com/recelilious/Paneport/pull/63) | 2026-12-03 |
| S5.2.1 | DXMT build integration | Small | Done | [#66](https://github.com/recelilious/Paneport/pull/66) | 2026-12-04 |
| S5.2.2 | Swapchain to layer | Small | Done | [#66](https://github.com/recelilious/Paneport/pull/66) | 2026-12-04 |
| S5.2.3 | Shader library targeting and cache paths | Small | Done | [#66](https://github.com/recelilious/Paneport/pull/66) | 2026-12-04 |
| S5.2.4 | Direct3D 11 triangle program | Small | Done | [#66](https://github.com/recelilious/Paneport/pull/66) | 2026-12-04 |
| S5.2.5 | Harness pixel check | Small | Done | [#66](https://github.com/recelilious/Paneport/pull/66) | 2026-12-04 |

## L5 One triangle

| Field | Value |
|---|---|
| Level | Large |
| Depends on | L4 |
| C-0012 gate | Phase 1, One triangle (C-0012 section 3). |
| Size | M |
| Branch | `feat/l5-one-triangle` |
| Decisions needed | None new. The gate confirms or corrects the pool sizes that recelilious set in C-0006 section 4; a correction is a C-0006 change that recelilious approves. D2 sets the entitlement values the record states. |

**Goal.** Pass the phase 1 gate. A Direct3D 11 triangle from our own test program fills the iPhone's screen through DXMT and the iOS display driver, while the device checks what C-0012 section 3 asks of the JIT pool: authorization of the default pool, no mapping both writable and executable, and translated code that keeps running for 10 minutes and across a trip to the background.

**What recelilious will see.** In the in-app console of L4, the Direct3D 11 triangle program `d3d11_triangle.exe` is in the program list. Run, it fills the screen with a rotating triangle. A status line from the device test flavor shows the time since the debugger detached, the frame count and the latest scan for writable and executable mappings. After a trip to the Home screen the triangle keeps rotating. When the run ends, the console shows the frame-rate summary and the scan summary, and the diagnostics export can be saved and copied to Windows.

**Acceptance steps.** L5 is the phase 1 gate. C-0012 section 3 says it passes when:

> A Direct3D 11 test program renders a rotating triangle full screen on the device. JIT authorization of the default pool succeeds, the debugger detaches, and the pool is then verified (C-0006). A scan of the process's memory regions during the run finds no mapping whose current protection is both writable and executable. Translated code keeps running for at least 10 minutes after the debugger detaches, including after the app goes to the background and returns. The record states the pool size, how long authorization took and the iOS build, which is then added to `compat/ios-builds.json`. The native host framework resolves as C-0009 section 4 describes.

| Criterion | Steps |
|---|---|
| G1. A Direct3D 11 test program renders a rotating triangle full screen | 5, 6, 7 |
| G2. Authorization of the default pool succeeds, the debugger detaches, and the pool is verified | 4 |
| G3. No mapping whose current protection is both writable and executable during the run | 5, 6, 7, 8 |
| G4. Translated code runs for at least 10 minutes after the detach, including a background trip | 6, 7, 8 |
| G5. The record states the pool size, the authorization time and the iOS build, and the build is added to `compat/ios-builds.json` | 2, 4, 11 |
| G6. The native host framework resolves as C-0009 section 4 describes | 2 |

1. **Preconditions.** The device test flavor of this stage's build is installed from a development-signed or re-signed build, so `get-task-allow` is present (C-0009 section 4). StikDebug is paired and LocalDevVPN runs. Expected: StikDebug lists Paneport in its JIT list.
2. **Diagnostics.** Launch the app and open the diagnostics page (L1). Note the device model identifier, the iOS version and build, the build's commit hash and version, the entitlement values, the memory limit, and the native host's load path and import mode. Expected: the host was loaded from `Frameworks/paneport_host.framework/paneport_host` through the `@rpath` import, not through `__Internal`, and its ABI version matches (C-0009 section 4, C-0005 section 1). The path is shown relative to the app bundle.
3. **Start the triangle.** In the in-app console, pick `d3d11_triangle.exe` (the 12-minute entry) and tap Run. Expected: JIT is not ready, so the console offers the JIT setup screen.
4. **Authorize the pool.** Tap Enable JIT. Expected: the state moves through `debugger_attached`, `requesting`, `waiting_detach` and `verifying` to `ready` (C-0006 section 5). The console shows the requested pool size, which is the default of 512 MiB (C-0006 section 4), the time spent in each state, the authorization time from `requesting` to `ready`, the moment the debugger detached, and that verification passed.
5. **Triangle on screen.** The program starts. Expected: the game view covers the whole screen, edge to edge, in the program's clear color, and a solid triangle rotates in its middle. The status line shows the time since the detach, a growing frame count, and scans that report no writable and executable mapping. A scan runs every 10 seconds and at every JIT state change and life-cycle change.
6. **Background trip.** When the status line shows at least 3 minutes since the detach, go to the Home screen, wait at least one minute, and return to Paneport. Expected: within a few seconds the triangle rotates again; the frame count continues from where it stopped; it is the same session, with the JIT state still `ready`; the next scan reports no finding.
7. **Long run.** Leave the program running until the status line shows at least 10:00 since the detach. Expected: the triangle still rotates and every scan reports no finding. The program ends by itself at 12 minutes.
8. **Results.** Expected: the console shows exit code 0; the frames rendered with the median and 1% low frame rate (C-0011 section 1); a second 1% low over the frames shorter than 1 s, with the number and the time of the frames it leaves out, which differs from the first only when a frame took 1 s or more, such as the trip to the background (the first stays the metric, and a heartbeat gap is one line); a third line, "info: while active", with the median and the 1% low over the frames that the program was active for, the number of frames timed, and the frames and the seconds that it leaves out as hidden, in how many inactive periods. A reader of the record takes the three lines as follows: the first is the metric of C-0011 and is read as it is; the second tells whether a stall of a second or more decides the first; the third tells how the program did while the layer was attached, and on a phone before the change of PR #191 the program is never told, and the third line carries the same rates as the first, with 0 hidden frames and 0 inactive periods; after it the third line leaves the hidden period out. A stall frame whose messages arrive in the next pump is hidden too, if it took 1 s or more. The record names which of the two cases it was, and which line the verdict rests on, which recelilious decides; the scan summary with the number of scans and zero findings; the time from detach to the last heartbeat line, at least 10 minutes; and the peak memory footprint and thermal states over time.
9. **The display driver (M5.1).** The harness's readback shows only what the driver handed to the system, so this step checks the rest. Run `window.exe` from the console's program list, without an argument. Expected: the whole screen, edge to edge, is red (200, 30, 60) for five seconds and then blue (20, 120, 220) for five seconds, with no border, stretching or wrong color, and exit code 0. The console's line `display: monitor` equals the device's native pixels in the current orientation. The modes are 1/1, 3/4, 2/3, 1/2 and 1/3 of that size, the scaled ones rounded down to even numbers, each at the screen's refresh rate and, when that is above 60 Hz, also at 60 Hz. Rotate the device once during the run. Expected: the window follows the new size without a crash, and no scan reports a finding.
10. **Export.** Export the diagnostics (S5.0.2) through the share sheet and copy the file to Windows. Expected: it opens as text and contains none of the items the evidence record must never contain.
11. **Record and list.** Fill in the evidence record. On a Pass, add the iOS build to `compat/ios-builds.json` (S5.0.3, C-0006 section 6), and update the phase 1 row of the gate table in `docs/evidence/README.md` (C-0012 section 3).

**Evidence record.** File `docs/evidence/YYYY-MM-DD-l5-one-triangle.md`, date in UTC (C-0012 section 4). The integration session writes the template; recelilious fills in the results or hands over notes and the export. It records:

- the gate (phase 1, One triangle), the build (commit hash and app version) and the submodule commits of the Wine, FEX and DXMT forks;
- the device model identifier, and the iOS version and build;
- the signing route (free or paid team), the sideloading tool and its version, and the values of `get-task-allow`, `com.apple.developer.kernel.increased-memory-limit` and `com.apple.developer.kernel.extended-virtual-addressing` in the installed app (C-0009 section 4);
- the JIT enabler (StikDebug) and its version, whether Game Mode was active, and the memory limit read during the run;
- the steps with expected and observed results, and the criteria table above with a result per criterion;
- these metrics: the pool size, the authorization time and the time in each state, the time from detach to the end of the run, the length of the background trip, the number of scans and findings, the frames, the median and 1% low frame rate (and the line over the frames while the program was active, with the frames it hid), the peak memory footprint and thermal state over time (C-0011 section 1), the host's load path relative to the bundle and its import mode, and the Metal language version of the shader library (M5.2);
- scrubbed logs, normally the diagnostics export;
- the verdict (Pass, Fail or Waived, C-0012 section 3), the tester as a project handle (`recelilious` or `Claude`) and the date.

The record and its attachments never contain personal data or secrets: no UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path (C-0012 section 4). The device model identifier is allowed. Screenshots are cropped so that no status bar or device name shows. No Steam and no Valve binary is involved.

**Integration session.** The L5 session starts once M5.1 and M5.2 are Done. It wires the display path into the device test flavor. When the in-app console runs a window program, the game view of Paneport.iOS, which owns the `CAMetalLayer` (C-0004 section 2), goes full screen. Its layer is handed over with `pp_display_attach`, size changes go through `pp_display_resize`, and the layer is released with `pp_display_detach` when the program ends (C-0005 section 2). The game view exists already ([ios-app-head.md](../ios-app-head.md)). With the design documents of M5.1 and M5.2, it decides how presentation pauses while the app is in the background; whether iOS rejects GPU work submitted in the background is to be confirmed in this stage. It adds the 12-minute entry for `d3d11_triangle.exe` to the console's list and makes sure the JIT flow requests the default pool. It builds S5.0.1 to S5.0.3. It runs the `dotnet`, `native`, `ios`, `runtime` and `checks` jobs, including every earlier harness case and `tools/CheckBundle.cs`, and checks by SHA-256 that the bundled triangle program is the one the `runtime` job ran. It prepares the acceptance steps and the evidence record template (C-0012 section 2). After the gate run it completes the record, adds the iOS build entry and updates the gate table, creating the table if no earlier record has (plan section 7.7).

**Small stages directly under this stage.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S5.0.1 | W^X region scanner and the 10-minute and background checks. The scanner walks the task's memory regions with `mach_vm_region` and reports every mapping whose current protection is both writable and executable, with its address range; it also records, as a measure and no finding, mappings whose maximum protection allows both: the free pages of the pool's image regions are such mappings until an image takes them ([runtime-ios.md](../runtime-ios.md) sections 5.2 and 5.5). It runs every 10 seconds and at every JIT state change and life-cycle change. Guest output lines get timestamps relative to the detach; the status line over the game view shows the time since the detach, the frame count from the program's heartbeat lines and the scan results; entering and leaving the background are logged | scanner in `src/native/host/`, compiled only into test builds and reached by the device test flavor like the conformance table of C-0005 section 5; timers and status line in `tests/device` | CTest on macOS: a clean test process reports no finding, and a planted mapping is reported with its range (how a planted mapping is made on macOS, for example a `MAP_JIT` region, is to be confirmed in this stage). A build check shows that the sources of the shipped framework do not include the scanner. It reads a static library that the test presets build from the same list of sources, not the framework itself |
| S5.0.2 | Diagnostics export for evidence: the console output with timestamps, the JIT state timeline, the scan results, the frame summary, memory and thermal samples, the host's bundle-relative load path and import mode, and the evidence fields the app can read; the diagnostics page shows the load path and import mode if L1 did not add them. Everything C-0012 section 4 forbids is removed, and paths become relative to the app container (C-0004 section 4) | export and scrubber in `src/Paneport.Core`, share sheet in the device test flavor in `tests/device` | xUnit in `tests/Paneport.Core.Tests`: a synthetic export with a planted UDID-shaped value, a device name, an absolute container path, a team identifier and a fake token comes out without any of them, and every other line is unchanged |
| S5.0.3 | Verified iOS build entry for the phase 1 gate, added after a Pass | `compat/ios-builds.json` | The CI compatibility check validates the entry against `compat/schema/ios-builds.schema.json` (C-0011 section 1). If L3 already listed the same build and model, the entry points to the L5 record in the way the schema allows; how is to be confirmed against the schema |

**Notes from earlier stages.**

- L4 (session log of 2026-12-09 to 2026-12-10, pool layout D2; [L4 brief](L4-first-windows-program.md)): the pool's image part is the last K regions of 128 MiB, and the host decides K. **This stage decided that the product keeps K = 1.** With the stripped modules of the app, the images of `d3d11_clear` and `d3d11_triangle` take 48,562,176 bytes of slots, 36 % of one region, without a refusal. The 144 MiB that L4 noted came from modules with their debug sections; `pool_two_image_regions` keeps a case with those and K = 2. K is raised when `pool_pe_refusals` is above 0 or the slots come close to 128 MiB, on the phone or with a real Direct3D 11 game, and the game's peak of generated code must be recorded at the same time, because each image region takes 128 MiB from it. A K of 2 or more is the host's rule in `jit_provider.c` (`image_regions`) and needs a pool of three regions at least; the fork reads it from the views' maxima, and the interface and the bridge keep their versions ([runtime-ios.md](../runtime-ios.md) sections 4.2 and 5.7).
- M3.1 (session log of 2026-11-23): `compat/ios-builds.json` keeps one entry for each build and model, with `evidence` as a list of records, oldest first. When L3 listed the same build and model, S5.0.3 adds the L5 record to that entry's `evidence`; otherwise it adds an entry. `tools/CheckCompat.cs` checks the list in the `checks` job ([jit.md](../jit.md) section 9).

**Session log.**

- **2026-12-13 (UTC), the integration session.** Branch `claude/l5-one-triangle-0cf3e5`, cut from `main` 45addd3c, [#91](https://github.com/recelilious/Paneport/pull/91). recelilious waived the dependency on L4 for the code of this stage on 2026-12-13. The device gate still waits for L4's acceptance.
  - **Done.**
    - S5.0.1: the host's scanner `pp_test_scan_regions` (test builds only), the run watch with its scans every 10 seconds and at each change, the status line over the game view, the console's time prefix and the scan summary at the end of a run.
    - S5.0.2: "Export diagnostics" in the console, which writes the redacted text of `EvidenceReport` and opens the share sheet.
    - The display path in the console: `GameDisplay` serves the game screen and the console, and `d3d11_triangle.exe` has an entry of 12 minutes.
    - Interface 1.15: the scan and `pp_display_driver_loaded`.
    - The evidence template, now the [record](../../evidence/2026-12-20-l5-one-triangle.md).
  - **The background.** The layer is detached while the scene is inactive, and the program is told that it lost the focus and that it has it again, which is all that stops it ([display-driver.md](../display-driver.md) section 4).
  - **Image regions.** The coordinator ruled that the product keeps K = 1, on the numbers of run [49061941804](https://github.com/recelilious/Paneport/actions/runs/49061941804) ([runtime-ios.md](../runtime-ios.md) section 5.7). `d3d11_clear` and `d3d11_triangle` run from the app's layout with stripped modules, and `pool_two_image_regions` keeps the second region covered.
  - **Fix round after the review** of d1b60096. The main finding: a scene that was inactive before the program's first window left the session without a picture for good. The layer now stays attached until the display driver has loaded. The team prefix in front of a re-signed bundle identifier is redacted again, the peak values come from every memory sample, and the status line fits a phone in portrait. Twelve smaller findings stay open and are listed in the pull request.
  - **Not yet verified on device.** All of it: the scans on iOS, the status line, the share sheet, the picture, the return from the background, and whether iOS refuses the work that DXMT submits without a layer.
  - **Left.** The device sitting for L4 and L5, then the record, S5.0.3 and the gate table.
- **2026-12-20 (UTC), the gate's record.** Branch `docs/evidence-l4-l5-sitting`, from `main` at `a66ba228`. Claude Fable 5.2 wrote the records from the 25 reports of the side chat that led the sitting.
  - **The run.** recelilious ran the gate on 2026-12-20, from about 15:32 to 16:07 UTC, on `Paneport-test-0af1b805e520` (the head of [#185](https://github.com/recelilious/Paneport/pull/185), whose source tree is `main` at `59c6bfd6`), on an `iPhone18,1` with iOS 27.4 (24D5036h). The [record](../../evidence/2026-12-20-l5-one-triangle.md) has every step.
    - `d3d11_triangle.exe --seconds 720` ran its 720 s and ended with exit code 0: 34,769 frames, a median of 60.0 fps, 65 scans without a finding, the last heartbeat 12:05.5 after the detach, and a trip to the background of 137.1 s from which it came back at once.
    - The default pool of 512 MiB was authorized in 2,154 ms, and the probe passed on 36 pages of 4 regions. One image region held the 26 images without a refusal, so K = 1 stands.
    - `window.exe` filled the screen in both colors and after a turn, and the optional `smoke.exe --pixel-constants --seconds 20` read the triangle's color back from its last frame.
  - **Before it.** The triangle failed on three packages, on 2026-12-18, 2026-12-19 and 2026-12-20, for three causes: the missing Unix library of `opengl32` ([#160](https://github.com/recelilious/Paneport/pull/160)), a layout of the managed game view on a guest thread ([#183](https://github.com/recelilious/Paneport/pull/183) and [#184](https://github.com/recelilious/Paneport/pull/184)) and a Metal selector that the phone lacks ([#185](https://github.com/recelilious/Paneport/pull/185)). The [L4 brief](L4-first-windows-program.md)'s session log has the diagnoses.
  - **The verdict.** Pass by the gate's criteria, G1 to G6, with six deviations that the record states. The ones that need a look: the picture was stretched after a turn, because the test program never resizes its swap chain; the 1% low of 2.3 fps comes from the time in the background; recelilious gave words and no picture. The first version of the record had nine. The side chat's later reading of the three exports of the final package closed three: the host's import (G6, read on `0af1b805` with interface 1.18), the check of the exports for what C-0012 section 4 forbids (none found) and the values that the reports had not relayed.
  - **Done.** S5.0.3: `compat/ios-builds.json` lists iOS 27.4 (24D5036h) on `iPhone18,1` with the record, as an entry of its own, because L3's entry is for build 24C5049f. The gate's row in the [evidence index](../../evidence/README.md) reads Pass.
  - **Answered for later stages.** No sign that iOS refuses DXMT's work around a trip to the background. Frames go on while the layer is detached and the app is still active (a lead from the heartbeats). Not verified: an undistorted picture after a turn, and what Wine's monitor reads after a turn.
  - **Left.** recelilious's acceptance of L4 and then of L5, which keeps L5 In progress until then; S5.0.3 is Done once this branch is merged.
- **2026-12-21 (UTC), the gate's record accepted, by the coordinating session.** Pull request: [#201](https://github.com/recelilious/Paneport/pull/201).
  - **The decision.** At about 13:01 UTC recelilious accepted L4 and the phase 1 gate in one answer ([L4 brief](L4-first-windows-program.md), entry of 2026-12-21). The [record](../../evidence/2026-12-20-l5-one-triangle.md) with its six deviations is accepted as it stands, so the gate One triangle counts: its verdict is Pass and no longer provisional, and the iOS 27.4 (24D5036h) entry of `compat/ios-builds.json` stays. Nothing is waived, and no criterion, number or deviation of the record changed.
  - **Done.** S5.0.3 is Done: its branch merged as [#190](https://github.com/recelilious/Paneport/pull/190) on 2026-12-21, which the entry of 2026-12-20 named as its only condition.
  - **Not covered.** The answer does not accept L5 as a stage. L5 stays In progress.
  - **Left.** L5's own acceptance, which the coordinating session asks recelilious for later. Also open: pull request [#191](https://github.com/recelilious/Paneport/pull/191), the display activation on detach, and a device sitting after it merges.

- **2026-12-21 (UTC), the focus on a detach and an attach.** recelilious decided on 2026-12-20 that the driver tells the program, when the layer is detached, that it lost the focus, as Windows does when another application comes to the front, and tells it again when the layer is attached. recelilious approved the change on 2026-12-21. Paneport branch `feat/display-activation-on-detach`, Wine fork branch `paneport/M5.1-activation-on-detach` at `505484cd` (commits `dc13dcc` for the activation, `44a642d` for the pacing of `next_drawable` and `505484c` for the fix round).
  - **Done.** The driver posts `WM_IOSDRV_ACTIVATE` to the foreground window on a detach and to the window it took the focus from on an attach, and the window's own thread makes the win32u calls ([display-driver.md](../display-driver.md) section 4). `window.exe` prints `WM_ACTIVATEAPP`, `WM_ACTIVATE`, `WM_SETFOCUS` and `WM_KILLFOCUS`, and the harness waits for them on the success path of the cases that detach mid-run. On an attach, a window that minimised itself on the loss of focus is restored, and the monitor fit is posted for it if it covered the monitor at the detach. The pin of `external/Paneport-wine` moves to `505484cd`.
  - **Not done.** The statistics of `d3d11_triangle` that leave out the hidden frames, which wait for the owner's answer after #188.
  - **No case of its own.** The restore of a window that minimised itself on the loss of focus, the attach at another size and a foreground window on another thread have no case: window.exe never minimises, and CI shows none of them.
  - **Not verified on device.** The messages are inferred from the code and have run nowhere. The device steps are in [display-driver.md](../display-driver.md) section 8.

## M5.1 iOS display driver

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L5 |
| Depends on | M4.4 |
| Decisions needed | None from plan section 4.2. |
| Size | L |
| Branch | `feat/m5-1-ios-display-driver` |
| Design documents | `docs/design/display-driver.md` |

**Goal.** Write `wineios.drv`, a Wine display driver for iOS. It gives Windows programs one full-screen virtual monitor and maps the top-level game window to the single `CAMetalLayer` that the host hands over, so that graphics layers can present into it. It uses only QuartzCore, Metal and the bridge, so the macOS harness can host it with a layer of its own (plan section 7.1).

**Scope.**

In:

- `wineios.drv` in the Wine fork, in C and Objective-C under LGPL-2.1-or-later, kept in separate iOS files where Wine's structure allows (C-0010 section 4). It implements the subset of Wine's user driver interface (`struct user_driver_funcs`, `WINE_GDI_DRIVER_VERSION` 110 in the research, to be confirmed against the D5 Wine version) that a minimal driver needs: window life cycle, window and client surfaces, event processing and display modes (wine_on_ios.md KQ3). Upstream `winemac.drv` may be adapted, since Wine is an upstream component (C-0001 section 6). Juice ships a driver with the same name; its code is never read or copied.
- Registration (S5.1.1): the session loads the driver as its graphics driver, `win32u` selects it when a display is attached (the registry of an installed prefix is never rewritten; [display-driver.md](../display-driver.md) section 2), its Unix side is packaged like the other Wine Unix modules, and `eng/bundle-layout.json` lists it. Its Mach-O links no UIKit and no AppKit.
- One virtual monitor (S5.1.2) with the size, scale and refresh rate the host reports through the bridge (C-0005 section 2). Display modes come from the screen: the native mode plus scaled modes of the same aspect ratio, listed in the design document. A mode change by the program changes the size the graphics layer renders at, while the layer stays full screen.
- Window to layer mapping (S5.1.3). The top-level window that covers the monitor, the game window, is mapped to the layer. Its client surface is the `CAMetalLayer` that DXMT presents into; the client surface itself moved to M5.2 after the review of #63 ([display-driver.md](../display-driver.md) section 6). A minimal window surface copies the game window's GDI content into the layer while no client surface presents, which makes plain windows visible and gives the harness a solid fill to read back; full GDI support is not a goal. The design document says how other top-level windows, such as a message box, are shown.
- The Vulkan entry maps `VK_KHR_win32_surface` to `VK_EXT_metal_surface` on the same layer, following `winemac.drv` (wine_on_ios.md KQ3 and KQ6). No Vulkan implementation is bundled yet, since MoltenVK is optional in C-0003 section 6, so the entry is built and reviewed but not run; a harness case comes with the first Vulkan implementation.
- Event processing (S5.1.4): the driver's event entry point turns the host's display changes (attach, resize, detach) into the window messages a program expects. Input comes with M6.1, which adds the host's input queue and the bridge members that drain it (the L6 brief); the design leaves a place for them.
- The host display API (S5.1.5): `pp_display_attach`, `pp_display_resize` and `pp_display_detach`, all [main] (C-0005 section 2), and the members of `pp_wine_bridge_t` in `src/native/include/paneport/wine_bridge.h` through which the fork reaches the layer and the display values (C-0005 section 3). Bindings in Paneport.Interop and conformance entries for the new structs (C-0005 section 5).
- The harness layer host (S5.1.6) in `tests/runtime/`: the harness creates a `CAMetalLayer` with a given size, scale and refresh rate, passes it through the display API, and reads back the last presented image at given points. The readback stays inside the harness, never in the driver; its mechanism is to be confirmed in this stage.
- `window.exe` in `tests/win32/`: it creates a window covering the primary monitor, prints its client size, the monitor size, the current mode and the mode list, fills its client area with a solid color, prints the new size after a change, and exits after a set time.
- The desktop window. Upstream Wine gives it to an `explorer.exe` process, but the session of M4.3 runs one process, and this stage cannot rely on M8.1. The design document says how the desktop window exists in one process; to be confirmed in this stage.
- `docs/design/display-driver.md`.

Out: keyboard, mouse, gamepad, touch and the cursor image (M6.1); several monitors and external displays (plan section 10); HDR; DXMT (M5.2).

**Read first.** C-0005 sections 1, 2, 3 and 5; C-0004 sections 1 and 2; C-0009 section 4; C-0010 sections 3 and 4; C-0003 sections 4 and 6; C-0001 section 6; C-0011 sections 1 and 4. Research notes wine_on_ios.md (KQ3 and KQ6) and graphics_directx_to_metal.md (KQ8, presentation through `CAMetalLayer`). `docs/design/single-process-wine.md`, `docs/design/runtime-ios.md` and `docs/design/runtime-macos-harness.md`.

**Deliverables.**

- `external/Paneport-wine` on `paneport/M5.1`: the driver; the pointer moves.
- `src/native/host/`: the display group. `src/native/include/paneport/`: its declarations and the new `wine_bridge.h` members. `src/Paneport.Interop/` and `tests/Paneport.Interop.Tests/`: bindings and conformance entries.
- `tests/runtime/`: the layer host, the readback and the display cases. `tests/win32/`: `window.exe`.
- The template prefix build and `eng/bundle-layout.json`, updated for the driver.
- `docs/design/display-driver.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S5.1.1 | Driver skeleton and registration | `external/Paneport-wine`, the template prefix build, `eng/bundle-layout.json` | The driver builds for macOS and iOS, and Xcode's object tools show no UIKit or AppKit among its linked libraries; on the harness a session loads it as the graphics driver, as the host log shows |
| S5.1.2 | Virtual monitor and display modes | `external/Paneport-wine` | Harness: for two different attach sizes, `window.exe` prints the monitor size, current mode and mode list that match the attached values |
| S5.1.3 | Window to layer mapping, window surface and client surface | `external/Paneport-wine` | Harness: the solid fill of `window.exe` reads back as its color at five fixed points of the layer |
| S5.1.4 | Event processing for display changes | `external/Paneport-wine` | Harness: after `pp_display_resize`, `window.exe` prints the new client size; after `pp_display_detach` it keeps running and exits with 0 |
| S5.1.5 | Host display API and bridge members | `src/native/host/`, `src/native/include/paneport/`, `src/Paneport.Interop/` | CTest: attach, resize and detach reach a fake bridge consumer in order with the given values, and calls from a thread other than the main thread are refused; conformance passes |
| S5.1.6 | Harness layer host and readback | `tests/runtime/` | A harness self-test presents a known image into its own layer without Wine and reads back the expected colors at the fixed points |

**Verification.** All of this runs without recelilious's iPhone; the device check is L5's acceptance. This stage creates the layer host and readback, the display cases and `window.exe`.

- `runtime` job: `eng/mac/run-harness.sh` runs the display cases in pool mode (M4.4). Pass: the printed sizes and modes equal the attached values; the readback at the five points equals the fill color within 2 of 255 per channel; the resize and detach cases pass as S5.1.4 states; `window.exe` exits with 0; every earlier case still passes, the trap never fires and the dispatcher check passes.
- `ios` job: the driver builds for iOS, and `tools/CheckBundle.cs` passes with the driver in place.
- `native` job: CTest of the display API under `asan-ubsan` and `tsan`, the header test and interface conformance (C-0005 section 5).
- `checks` job: REUSE, gitleaks, the personal-data check and lychee pass.

**Done when.** The deliverables exist, the verification passes in CI on the last commit, the design document is written, the definition of done in C-0012 section 1 holds, and recelilious has merged the branch. The pull request marks the device path "not yet verified on device" (C-0012 section 1 item 9).

**Risks and fallbacks.**

- `user_driver_funcs` changes between Wine versions. The driver follows the D5 version, and each rebase reviews the interface again.
- Whether a `CAMetalLayer` on a GitHub runner vends drawables and presents was open. In run 47063875326 the runner gave drawables and completed the presents, but showed them on no screen, and a `CARenderer` read an empty layer. The harness therefore reads each presented drawable's image ([display-driver.md](../display-driver.md) section 7). There is no local Mac to fall back on.
- If the readback cannot see the presented image, the fallback is the guest's own back-buffer readback in M5.2's triangle program, and later stages are told that only that check exists.
- If the desktop window needs a second process, the fallback is in-process code that creates it, never a second pseudo-process before M8.1.
- Coordinates in points and pixels can drift apart with the screen scale. The design document fixes which one the monitor reports and how touches will map in M6.1.

**Hands over to.**

- M5.2: the layer that DXMT presents into, with the rules that the client surface must follow ([display-driver.md](../display-driver.md) section 6), and the layer host with its readback. The client surface and the Vulkan entry are not handed over: they were taken out after the review.
- M6.1: the driver for keyboard and mouse, the event entry point and the virtual monitor that touches map to (the L6 brief).
- M6.5 and M6.6: the display path and the readback at fixed points that the render-scale checks use (the L6 brief).
- L5: the display path on the device.

**Notes from earlier stages.**

- M2.1 ([L2 brief](L2-phase-0-gates.md), session log of 2026-12-03): section 3 of `docs/design/game-view-and-overlay.md` is the rule for the layer. Detach the render loop, take the layer with `GameView.TakeLayer`, set every property that the driver relies on, and only then call `pp_display_attach`; after `pp_display_detach` return it with `ReturnLayer`. The game view is visible only while `RootViewController.ShowOverlay` shows an overlay. The gate page's frame statistics come from presented handlers of the drawables, which the driver has to add for its own.

**Session log.**

- **2026-12-03 (UTC), the stage's session.** Branch `feat/m5-1-ios-display-driver`, cut from `main` f486a02, [#63](https://github.com/recelilious/Paneport/pull/63). Wine fork: `paneport/M5.1`.
  - **Permission.** recelilious allowed one depth-1 clone of the Wine fork at 4ab3f3b on 2026-12-03, to be deleted when the fork work ends.
  - **Done.**
    - S5.1.6 first: the layer host and its self-test. `CARenderer` read an empty layer (run [47063875326](https://github.com/recelilious/Paneport/actions/runs/47063875326)), so the harness reads each presented drawable's image in its presented handler. The self-test passed in both sanitizer presets (run [47065704724](https://github.com/recelilious/Paneport/actions/runs/47065704724)).
    - S5.1.5: interface 1.8 (1.7 until the merge of L3, which took that number), bridge version 3, the bindings and CTest cases.
    - S5.1.1 to S5.1.4: `wineios.drv`, its selection in `win32u`, the desktop window that `win32u` has the server create, the display modes and the handling of a resize and a detach. The template prefix is at version 2.
    - `window.exe`, the cases `display_landscape` and `display_tablet`, and the planted case `display_wrong_color`.
    - Packaging of `wineios.so` and `wineios.drv`, with the check against UIKit and AppKit.
    - `docs/design/display-driver.md`.
  - **Fork commits.** Wine `paneport/M5.1` from 4ab3f3b to 0e3ac4d: 7ff108f for `win32u` and `ntdll`, c602580 for the driver, 10db107, which waits for the GPU before a drawable of another size, and 0e3ac4d with the fixes of the review.
  - **Compile rounds.** Three runs on the throwaway branch `ci/m5-1-compile`: [47067303488](https://github.com/recelilious/Paneport/actions/runs/47067303488) compiled the changed modules, and [47069663475](https://github.com/recelilious/Paneport/actions/runs/47069663475) ran the display cases on `main`'s cached Wine with the rebuilt modules in it. The driver compiled and the cases passed without a change to the fork; only test and style findings were fixed. Then M2.1's new rule for layer owners led to 10db107 and to the cases' detach and attach, which passed in [47073679664](https://github.com/recelilious/Paneport/actions/runs/47073679664).
  - **What the checks show.** `presentedTime` was 0.000 in every image on the runner (`Apple Paravirtual device`). The cases rest on the drawable's own image and not on a screen ([display-driver.md](../display-driver.md) section 7). The screen's part is **not yet verified on device** and is step 9 of L5's device steps.
  - **For L5.** The app's side of the layer rules of [game-view-and-overlay.md](../game-view-and-overlay.md) section 3: take the layer, attach, follow `GameView.SizeChanged` with `pp_display_resize`, detach on deactivation and on `RootViewController.Replaced`, attach again when active ([display-driver.md](../display-driver.md) section 4).
  - **For M5.2.** The driver has no client surface and no Vulkan entry any more (fix round below). [display-driver.md](../display-driver.md) section 6 lists what M5.2 adds; the removed code is in the fork's history at 10db107.
  - **For M6.1.** `event.c` has `pProcessEvents` and a pipe to wake each GUI thread, which the input queue can use. The virtual monitor is in pixels, 96 DPI; a touch at a point maps to the point times the scale, times the mode's size, divided by the native size.
  - **For M6.6.** The mode list holds the native size and 3/4, 2/3, 1/2 and 1/3 of it, not 1280x720 and the like.
  - **Fix round after the review** (1 high, 4 medium and 10 low findings on 4a037f3 and fork 10db107).
    - The driver's mutex and its calls of the bridge block the signals of thread control, with the case `display_terminated`.
    - A window that stops being top-level loses its entry.
    - The client surface, `iosdrv_client_surface_acquire_layer` and `vulkan.c` are gone. The coordinator left the choice between a repair and the removal to this session.
    - The cases fail when the driver presents after a detach, and image 3 has a color of its own.
    - The binding tests check the values that reach the host, and the small findings on the documents are fixed.
    - Run [47081639406](https://github.com/recelilious/Paneport/actions/runs/47081639406) passed the display cases with fork 0e3ac4d, in pool mode and, for `display_landscape` and `display_terminated`, in single mode; `display_terminated` ran five times in each. One unit test failed, because the expected output of the new case did not end with the result line; `window.exe` prints it now before it repaints.
    - Run [47084083501](https://github.com/recelilious/Paneport/actions/runs/47084083501) ran the cases, with that change, on the driver before the fix (fork 10db107): `display_terminated` timed out in its first run in both modes, and the other cases passed. All 60 unit tests passed.
    - Run [47076303308](https://github.com/recelilious/Paneport/actions/runs/47076303308) on 4a037f3, with fork 10db107: `dotnet`, `native` and `runtime` passed. The `ios` job built `wineios.so` for iOS, without UIKit or AppKit, and both apps passed the bundle check and the package scan; the job failed because its bootstrap could not resolve api.nuget.org. `checks` failed in the link check.
    - Not done: a retry after a present that failed.
  - **Done.** recelilious merged #63 on 2026-12-03 at 13:18 UTC. The fork's `paneport/integration` is at 0e3ac4d, and `paneport/M5.1` is deleted ([forks.md](../forks.md) section 4.2).

## M5.2 DXMT on the runtime

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L5 |
| Depends on | M5.1 |
| Decisions needed | None from plan section 4.2. The DXMT version was chosen in D5 (M4.1). |
| Size | L |
| Branch | `feat/m5-2-dxmt-runtime` |
| Design documents | `docs/design/graphics-dxmt.md` |

**Goal.** Bring Direct3D 11 to Metal through the DXMT fork, built for the macOS harness and for iOS, presenting into the layer the display driver maps. Our own triangle program proves it on the harness with a pixel check.

**Scope.**

In:

- The DXMT fork (LGPL-2.1-or-later, C-0003 section 6), built by `eng/mac/build-dxmt.sh`: the PE side as ARM64EC for x86-64 guests, since DXMT has an ARM64EC build file (wine_on_ios.md KQ6), and the Mach-O side for macOS and arm64 iOS. On iOS the Mach-O side is a dynamic framework and the PE modules go to `wine/arm64ec-windows/` (C-0009 section 4). The research lists its build needs: Meson 1.3 or later, LLVM 15 with headers and static libraries, Xcode with the Metal toolchain, and Wine headers (graphics_directx_to_metal.md KQ3). They are pinned in `eng/toolchain.json` (C-0009 section 2), reusing M4.1's pins where they fit.
- How DXMT's modules take the place of Wine's own `d3d11`, `dxgi` and `d3d10core`, by their location in the bundle's PE folders or by DLL overrides in the template prefix, is decided in the design document.
- Swapchain to layer (S5.2.2): DXMT's swapchain presents into the `CAMetalLayer` of the driver's client surface (M5.1). DXMT gets the layer from the Wine display driver, never from the host, because C-0004 section 2 gives the DXMT fork no path to the host. How upstream DXMT obtains the layer from `winemac.drv` and what the fork changes for `wineios.drv` is to be confirmed in this stage.
- Shader library targeting (S5.2.3): DXMT's own Metal shader library and the shaders it compiles at run time target a Metal language version that both iOS 26 and iOS 27 support (C-0001 section 2). The research reports an iOS port whose library targeted Metal 4.1, which only iOS 27 supports, and which was retargeted to Metal 3.1 for iOS 26 (graphics_directx_to_metal.md KQ7 and KQ11). The version is chosen and recorded in the design document; that it works on both systems is to be confirmed in this stage.
- Shader and pipeline caches (S5.2.3) under `Library/Caches/Paneport/` (C-0004 section 4). The host sets them through the cache variables the research names, `DXMT_SHADER_CACHE` and `DXMT_SHADER_CACHE_PATH` (graphics_directx_to_metal.md KQ3), never through a title's environment; their values are to be confirmed in this stage. On the harness they point to a temporary folder.
- `d3d11_triangle.exe` in `tests/win32/` (S5.2.4), our own C17 code under MIT, built with llvm-mingw against mingw-w64's headers, never the Windows SDK headers (C-0003 section 5). It creates a window covering the primary monitor and a swapchain, clears to a known color, and draws a solid triangle centered on the screen that rotates with time. The triangle contains the center at every angle and leaves the corners free. It prints a heartbeat with the frame count every 10 seconds, one line for a gap that is longer (moved on past the current time, after the 137 s trip to the background of the sitting of 2026-12-20 gave 14 lines in a burst), and a summary at exit: frames, median and 1% low frame rate over all frames, and a second 1% low over the frames shorter than 1 s with the number and the summed time of the frames it leaves out (added 2026-12-21: that trip was one frame of 137 s and the first 1% low came out at 2.3 fps; the display driver sends no window message on a detach, so the program cannot tell a hidden period from a stall), and a third line over the frames while the program was active (added 2026-12-21, after the decision of 2026-12-20 that the driver tells the program when it loses and regains the focus): the program handles `WM_ACTIVATEAPP`, keeps a flag that is true before the first message, hides the frames in which the program was inactive at the start or the end, in which the flag changed, and the first after a return, and prints `info: while active, median X fps, 1% low Y fps, N frames timed; M frames and S.S s hidden in K inactive periods`, which says "no frame timed" for N of 0. It does not pause and draws as before. The driver sends the message only with the Wine fork change of PR #191; before it the third line carries the same rates as the first. Arguments set a duration in seconds or a frame count, a clear-only mode, and a self-check that reads back the center pixel of its back buffer through a staging texture. It follows the size of its window as a game does (added 2026-12-21, after the device sitting of 2026-12-20 showed a stretched picture when the phone turned): `WM_SIZE` records the new client size, and the next frame resizes the swap chain with `ResizeBuffers` and makes the render target view, the viewport and the readback again; the option `--resize-to WxH` makes the program resize its own window after 10 frames, which the case `d3d11_triangle_resize` runs, so that CI checks DXMT's resize under Wine and a turn at a device sitting checks it on the phone. Its shaders are compiled without any Microsoft compiler or DLL (C-0001 section 7): either by Wine's own `d3dcompiler_47` at run time, or at build time by a compiler registered as a build tool under C-0003. The choice is to be confirmed in this stage.
- The harness pixel check (S5.2.5): with M5.1's layer host, after the last frame the center point reads as the triangle color and the four corner points as the clear color.
- `docs/design/graphics-dxmt.md`, with its sources (C-0001 section 6).

Out: Direct3D 9, 10 and 12 (D11, plan section 10); the i686 triangle (L7); graphics settings such as render scale and frame cap (M6.6); counting presents (M6.5); MetalFX; performance work (M6.6, M8.4).

**Read first.** C-0003 sections 3, 5 and 6; C-0004 sections 2 and 4; C-0009 sections 2, 3 and 4; C-0010 sections 3 and 4; C-0011 sections 1 and 4; C-0001 sections 2, 6 and 7. Research notes graphics_directx_to_metal.md (KQ3, DXMT; KQ7, shaders and caches; KQ8, presentation; KQ11, the iOS precedent's Metal version fix) and wine_on_ios.md (KQ6). `docs/design/display-driver.md`, `docs/design/runtime-ios.md` and `docs/design/forks.md`.

**Deliverables.**

- `eng/mac/build-dxmt.sh`, and any new pins in `eng/toolchain.json`.
- `external/Paneport-dxmt` on `paneport/M5.2`, and `external/Paneport-wine` if the driver side needs changes; the pointers move.
- `src/native/host/`: the cache variables for the session.
- `tests/win32/`: `d3d11_triangle.exe`. `tests/runtime/`: the triangle cases and the pixel check.
- `eng/bundle-layout.json` and `tools/CheckBundle.cs`, updated for DXMT's framework and PE modules.
- `docs/design/graphics-dxmt.md`, and a C-0003 change on a contract branch if a new shipped component needs it.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S5.2.1 | DXMT build integration for macOS and iOS | `eng/mac/build-dxmt.sh`, `external/Paneport-dxmt` | The build produces the PE modules and the Mach-O side for both platforms from a clean tree, and `tools/CheckBundle.cs` finds them in their places |
| S5.2.2 | Swapchain to layer | `external/Paneport-dxmt`, `external/Paneport-wine` | Harness: `d3d11_triangle.exe` in clear-only mode reads back as the clear color at the five fixed points |
| S5.2.3 | Shader library targeting and cache paths | `external/Paneport-dxmt`, `src/native/host/` | A build check that the shader library has the recorded Metal language version (how the version is read from the library is to be confirmed in this stage); harness: the cache folder holds entries after a first run, and a second run finds them |
| S5.2.4 | Direct3D 11 triangle program | `tests/win32/` | Builds for x86-64 with `-Werror`; on Windows 11 it shows the rotating triangle and its self-check passes (an optional local check) |
| S5.2.5 | Harness pixel check | `tests/runtime/` | Planted wrong expected colors make the case fail and name the point; the correct set passes |

**Verification.** All of this runs without recelilious's iPhone; the device check is L5's acceptance. This stage creates `eng/mac/build-dxmt.sh`, the triangle cases, the pixel check and the shader version check.

- `runtime` job: `eng/mac/run-harness.sh` runs `d3d11_triangle.exe` for 1,000 frames in pool mode. Pass: exit code 0; the summary reports 1,000 frames; the center point reads as the triangle color and the four corners as the clear color, within 2 of 255 per channel; the self-check passes; the logs hold no DXMT or Metal error, with Metal's API validation on where the harness can turn it on (to be confirmed in this stage); every earlier case still passes, the trap never fires and the dispatcher check passes.
- `ios` job: DXMT builds for iOS, and `tools/CheckBundle.cs` passes with its framework and PE modules.
- `checks` job: `tools/CheckLicenses.cs` covers every new pin and component, and REUSE, gitleaks, the personal-data check and lychee pass.

**Done when.** The deliverables exist, the verification passes in CI on the last commit, any contract change it needs is accepted, the design document is written, the definition of done in C-0012 section 1 holds, and recelilious has merged the branch. The pull request marks the device path "not yet verified on device" (C-0012 section 1 item 9).

**Risks and fallbacks.**

- If DXMT's Mach-O side links LLVM libraries, they ship in the app and must be registered under C-0003 first. The stage proposes that change on a contract branch and waits (C-0012 section 2).
- DXMT needs exactly LLVM 15 (graphics_directx_to_metal.md KQ3), which may differ from the LLVM in llvm-mingw. The two are pinned and installed side by side.
- DXMT targets macOS. Metal or QuartzCore calls it makes that iOS lacks are to be confirmed in this stage. An existing iOS port shows the work is possible, but its changes are GPL and are never read or used (C-0001 section 6).
- If the chosen Metal version lacks a feature DXMT needs, the design document picks the lowest version that works on iOS 26.
- Whether GitHub's macOS runners give the harness a Metal device that can render is to be confirmed in this stage. M5.1 saw the device `Apple Paravirtual device` complete copies into drawables; rendering with shaders is not tried yet. There is no local Mac to fall back on.
- If the layer readback of M5.1 is not available, the pixel check uses the program's own self-check, and the pull request says so.

**Hands over to.**

- L5: Direct3D 11 on the device path.
- M6.5: `d3d11_triangle.exe` with its frame count, and the present path (the L6 brief).
- M6.6: DXMT for the render-scale and frame-cap settings, the triangle program and the pixel check (the L6 brief).
- M8.4: `docs/design/graphics-dxmt.md` (the L8 brief).
- L7: the pixel check, which S7.0.4 reuses for an i686 triangle if D6 needs one (the L7 brief).

**Notes from earlier stages.**

- M4.1 ([L4 brief](L4-first-windows-program.md), session log of 2026-11-10): DXMT's ARM64EC Meson setup compiles its shader converter for the Mac, which needs LLVM 15 with its headers and static libraries. M4.1 set up only DXMT's 32-bit PE side; this stage pins LLVM 15 with its register row (plan section 8) and sets up the ARM64EC side (`docs/design/forks.md` section 7).
- M4.1 ([L4 brief](L4-first-windows-program.md), session log of 2026-11-10): the DXMT fork marks `external/nvapi` as `update = none`, because DXMT builds NVAPI only with `enable_nvapi`, which Paneport leaves off (forks.md section 5.3).
- S9.1.1 ([L9 brief](L9-first-release.md), M9.1 session log of 2026-11-19): every file that this stage adds to the bundle, such as DXMT's libraries, needs a rule in `eng/release/bundle-components.json`, or the `ios` job warns, and a rule for a new component needs its texts there, such as the fork's license files as `{ "repository": "external/..." }`, or the job fails; a new NuGet package of the app needs a row of `eng/license-map.json` and texts too. `licenses/` at the root of the bundle belongs to the notices generator (`docs/design/release-engineering.md` sections 1 and 5).
- M4.1 ([L4 brief](L4-first-windows-program.md), session log of 2026-11-10): check the linker map of the first DXMT build against the mingw-w64 runtime objects that forks.md section 9 reviewed; DXMT links its PE side with `-static`, like the reviewed C++ DLL.
- M4.2 ([L4 brief](L4-first-windows-program.md), session log of 2026-11-17): Arknights-MacOS-Runtime, a Wine and DXMT runtime for the game Arknights on macOS, is an existing product under C-0001 section 6. recelilious decided on 2026-11-15, and confirmed on 2026-11-17, that Paneport takes no code from it, nor from FEX-darwin or Hadron (C-0003 1.6). This stage does not open any of its patches either; its README and published results may be read as evidence only, and the DXMT fork's changes are written from DXMT's own code and Apple's documentation.
- M9.1 ([L9 brief](L9-first-release.md), session log of 2026-11-23): the `release` job of `.github/workflows/release.yml` builds the main app with the steps of the `ios` job, the Wine runtime of M4.4 included since 2026-12-03. A stage that puts into the bundle files that a build step makes, such as the libraries of a fork or the Dock host, adds that step to both jobs in the same change. Both jobs run the full package scan on what ships: no debug symbols, no path of the job's checkout, no file of a kind that C-0009 section 4 excludes, and a reviewed entry in `eng/release/scan-allowlist.json` for every other hit (`docs/design/release-engineering.md` section 9).

**Session log.**

- **2026-12-03 (UTC), M5.2 session.** Branch `feat/m5-2-dxmt-runtime`, [#66](https://github.com/recelilious/Paneport/pull/66).
  - **Permission.** recelilious allowed one depth-1 clone of the DXMT fork at 03d8683 on 2026-12-03, to be deleted when the fork work ends. The Wine fork was changed through GitHub's API, without a clone.
  - **Done.**
    - S5.2.1: `eng/mac/build-llvm.sh` builds the 34 static libraries of LLVM 15.0.7 that DXMT links, for macOS and iOS, and `eng/mac/build-dxmt.sh` builds DXMT's ARM64X modules and its Unix side for both. The modules link the C++ runtime statically, their sections are aligned to 16 KiB, x18 is left alone, and the objects of mingw-w64's runtime are reviewed ([graphics-dxmt.md](../graphics-dxmt.md), [forks.md](../forks.md) section 9).
    - S5.2.2: `wineios.drv` exports `iosdrv_metal_functions`, through which DXMT's swapchain claims the layer ([display-driver.md](../display-driver.md) section 6).
    - S5.2.3: the shader library names Metal 3.1 and AIR 2.6, which `build-dxmt.sh` checks, and interface 1.9 adds `shader_cache_folder`, from which the host alone sets DXMT's cache variables. The device test flavor's console passes `Library/Caches/Paneport/shaders`.
    - S5.2.4: `d3d11_triangle.exe`, with `--self-check` and `--hold`.
    - S5.2.5: the cases `d3d11_clear` and `d3d11_triangle`, with Metal's API validation and the shader cache check, and the planted case `d3d11_wrong_color`.
  - **Fork commits.** DXMT `paneport/M5.2` from 03d8683 to 048200b: f014d13, e5c9d8a, 59c02c8, 2dbc422, 4f2e160, a5bde11, 4c50ebc, cf7ce7e, 0cd1520 and 048200b, then after the review 46df4ec, the change notice of `Metal.hpp`, bfca96e and 9020b40, the acquire load of the driver's lookup flag. Wine `paneport/M5.2` from 0e3ac4d to fb39d71: 5b4be0b, the swapchain's view, and fb39d71, the desktop window that `get_win_ptr` did not know in single-process mode, so that `GetAncestor` with `GA_ROOT` failed for every top-level window and no swapchain got a view; then after the review 5ffba0e.
  - **The review of 1a6db80.**
    - High: `src/winemetal/Metal.hpp` lacked the change notice of e5c9d8a, which 46df4ec adds without rewriting history. A check of every file that DXMT 03d8683..bfca96e and Wine 0e3ac4d..5ffba0e change found each changed file with its notice, and each new file with its SPDX header (`include/adt.hpp` is a full rewrite with one, and the files of `wineios.drv` are Paneport's own).
    - High: LLVM 15.0.7's source was not among the public sources. `eng/mac/stage-llvm-source.sh` now puts the pinned release into `build/sources/` in the `ios` job, unchanged and checked against the pin, and LLVM's section of the notices says where it is ([release-engineering.md](../release-engineering.md) sections 1 and 6). The `release` workflow must attach the same file ([L9 brief](L9-first-release.md)).
    - Lows taken: the swapchain's presents block SIGUSR1 and SIGUSR2, one thread of a view waits for a drawable at a time, the present number is released and not autoreleased, and the comment above `display_handler` is current (Wine 5ffba0e); the driver's table is looked up once, and the exception slot of `cxa_globals_win32.cpp` is freed on unload and keeps the last error (DXMT bfca96e), and the lookup flag is read with acquire order, to pair with its release store (DXMT 9020b40); the state of [graphics-dxmt.md](../graphics-dxmt.md), the interface's minor version in [native-host.md](../native-host.md), the cold time of DXMT's Unix side in the `ios` job's comment, the wording of the shader cache check in [tests/runtime/README.md](../../../tests/runtime/README.md), and a binding test of `shader_cache_folder`. The `runtime` job's limit went to 120 minutes once D14 was decided on 2026-12-04.
  - **Open questions.**
    - Whether `waitUntilCompleted` waits for completion handlers. `wineios.drv` waits under its mutex only on command buffers of its own queue, which have no handlers; DXMT's buffers, whose handlers take the mutex when a present ends, are on DXMT's queue. Apple does not say whether handlers of two queues share a thread, so a wait under the mutex could in principle hold up a handler of DXMT's queue. If it shows, the present count moves to atomics or a mutex of its own. Not yet verified on device.
    - Whether DXMT's `dlsym(RTLD_DEFAULT, "iosdrv_metal_functions")` finds the driver's table on iOS. Wine's loader opens a unix library with `dlopen(path, RTLD_NOW)` on both platforms, from the framework on iOS, and dyld makes a library global when neither `RTLD_GLOBAL` nor `RTLD_LOCAL` is given, so the symbol is visible. Not yet verified on device; DXMT logs `[winemetal] no Metal functions` if it is not.
  - **After [#37](https://github.com/recelilious/Paneport/pull/37).** On 2026-12-04, with M9.1's release workflow in `main`:
    - `.github/workflows/release.yml` builds DXMT and its Unix side for iOS with the `ios` job's steps, LLVM 15 only when its caches are cold, and puts LLVM's pinned source release beside the release's assets, checked again before the checksums.
    - `eng/release/bundle-components.json` names the LLVM runtime libraries and the mingw-w64 runtime for DXMT's four PE modules, which llvm-mingw links statically, and the note of the mingw-w64 runtime says that only DXMT's modules hold it in the main app.
    - `eng/mac/build-dxmt.sh` maps the checkout and llvm-mingw out of the build with `-ffile-prefix-map`, builds from a copy in `/tmp/paneport-dxmt-source`, because `xcrun metal` records each Metal source's absolute path in the AIR that `winemetal.so` holds, fails on a path of the checkout and prints the paths that are left.
    - `eng/release/scan-allowlist.json` excuses `/Users/runner` in llvm-mingw's prebuilt runtime and the profile patterns of `config.cpp` that the scan reads as network shares, in DXMT's modules; with the register complete, the notices list 53 components in both flavors, so the entries of their texts move to the new numbers, and LLVM 15.0.7's text gets one for the address in `regstrlcpy.c`.
  - **What the runs show.**
    - A cold run of `runtime` took 75 min 44 s (run [47118294588](https://github.com/recelilious/Paneport/actions/runs/47118294588)): Wine 39 min, LLVM 11 and 9 min, DXMT 3 min. C-0011 1.7, accepted on 2026-12-04, gives the job 120 minutes (D14).
    - Run [47149377635](https://github.com/recelilious/Paneport/actions/runs/47149377635) was the first in which DXMT drew: 1,000 frames with a passed self-check, a median of 113 to 121 frames per second with the API validation on, on `Apple Paravirtual device`. The harness read black, because it read the layer after the swapchain was released and the driver had presented the windows again; `--hold` makes it read before.
    - Run [47159853968](https://github.com/recelilious/Paneport/actions/runs/47159853968): `runtime` passed, with both cases in single and pool mode, the second run writing nothing to the shader cache, and the planted case failing with the color it read.
    - Run [47225078910](https://github.com/recelilious/Paneport/actions/runs/47225078910), attempt 2, at 665c9b2: `runtime` passed; `checks` failed only at the dependency licenses and `ios` only at the notices, both for the five components that C-0003 1.12 registers; the full scan found nothing that the allow-list does not excuse, the simulator walk passed, and LLVM's source release was staged.
    - The set-back check of `threads.exe` failed twice, as [runtime-ios.md](../runtime-ios.md) section 10 lists it, and passed when the job ran again. Run [47197406045](https://github.com/recelilious/Paneport/actions/runs/47197406045), attempt 1: single mode, signal 11, with the crash record written. Run 47225078910, attempt 1: single and pool mode, exit 0xc0000005 and no host signal, with Wine's stderr ending in `err:seh:call_seh_handlers invalid frame 7ff4ad230008` and "Exception frame is not in stack limits", at the same address in both modes. Its analysis belongs to the follow-up of M4.4.
  - **Left.**
    - C-0003 1.12, which registers LLVM 15.0.7 and four parts of DXMT, and C-0011 1.7 were accepted on 2026-12-04 and are merged into this branch from [#69](https://github.com/recelilious/Paneport/pull/69). The `ios` job's simulator walk, which failed at a planted page also on `main` (run [47157572431](https://github.com/recelilious/Paneport/actions/runs/47157572431)), passes since [#68](https://github.com/recelilious/Paneport/pull/68).
    - The release notes' list of sources, which `tools/ArchiveSources.cs` writes, does not name LLVM's source release yet, although the release attaches it ([release-engineering.md](../release-engineering.md) section 9.1).
    - Everything on iOS is **not yet verified on device**.
    - After the merge, fast-forward the forks' `paneport/integration` to 9020b40 and 5ffba0e and delete `paneport/M5.2` ([forks.md](../forks.md) section 4.2).
