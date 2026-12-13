# L5 One Triangle Acceptance Record

| Part | Written by | Timestamp (UTC) |
|---|---|---|
| Template | Claude (Anthropic), for the Paneport project | 2026-12-13T03:30Z |

Back to the [evidence index](README.md).

This is the template of the record of the phase 1 gate, One triangle, for the [L5 brief](../design/stages/L5-one-triangle.md). **The gate has not run yet, and nothing in it is verified on a device.** Every field marked _pending_ comes from recelilious's run, most of them from the file that "Export diagnostics" writes. The run shares its sitting and its package with [L4's acceptance run](2026-12-03-l4-first-program.md), whose steps come first; L5's gate counts only once L4 is accepted. The commit that fills the record in also renames the file to the UTC date of the run and changes its link in the [evidence index](README.md), gives its row there and the gate's row the verdict, and updates the brief.

C-0012 section 3, which is authoritative, says that the gate passes when:

> A Direct3D 11 test program renders a rotating triangle full screen on the device. JIT authorization of the default pool succeeds, the debugger detaches, and the pool is then verified (C-0006). A scan of the process's memory regions during the run finds no mapping whose current protection is both writable and executable. Translated code keeps running for at least 10 minutes after the debugger detaches, including after the app goes to the background and returns. The record states the pool size, how long authorization took and the iOS build, which is then added to `compat/ios-builds.json`. The native host framework resolves as C-0009 section 4 describes.

The record and its attachments never hold what C-0012 section 4 forbids: no UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path. **Never send a screenshot of StikDebug or of Settings, a pairing file or a whole `.ips` file.** The export leaves out what it recognizes. Read it all the same before you send it, because no such filter is certain.

## Build and environment

| Field (C-0012 section 4) | Value |
|---|---|
| Gate | Phase 1, One triangle |
| Build: commit | _pending_: the export's Build section |
| Build: version and CI run | _pending_: the export's Build section, and the run that Claude names |
| Wine fork's commit | _pending_: Claude reads it from the submodule of the build's commit |
| FEX fork's commit | _pending_: Claude reads it from the submodule of the build's commit |
| DXMT fork's commit | _pending_: Claude reads it from the submodule of the build's commit |
| Test programs | _pending_: Claude copies the hashes that the `ios` job's step "Check that the test programs are the files that the runtime job ran" printed |
| Flavor | The device test flavor, "Paneport Test", artifact `Paneport-test-<commit>` |
| Device model identifier | _pending_: the export's Device section |
| iOS version and build | _pending_: the export's Device section |
| Signing route | The free Apple account (D2) |
| Sideloading tool and its version | AltStore 2.3.3, carried over from the [L3 record](2026-12-06-l3-jit.md); not asked again |
| `get-task-allow` | _pending_: the export's Entitlements section |
| `com.apple.developer.kernel.increased-memory-limit` | _pending_: the export's Entitlements section |
| `com.apple.developer.kernel.extended-virtual-addressing` | _pending_: the export's Entitlements section. Absent is expected with the free account |
| JIT enabler and its version | StikDebug. Its version is Not recorded: it was asked at two earlier sittings and is not asked again |
| LocalDevVPN's version | Not recorded |
| Game Mode | _pending_ |
| Memory limit read during the run | _pending_: the export's Run summary |
| Host's import and load path | _pending_: the export's Native host section |
| Metal language version of the shader library | Metal 3.1 for iOS 17, which the build checks ([graphics-dxmt.md](../design/graphics-dxmt.md) section 3) |

## Steps

The steps are those of the brief. Text in quotation marks is what Paneport shows. When the line at the top shows a writable and executable mapping ("W+X mapping") or a scan that failed, let the program run to its end, then export and send the file. **Relaunch** means: close Paneport in the app switcher, open it again, open Settings, "JIT setup", tap "Enable JIT", and wait until State reads "Ready (ready)". Each launch runs one Windows session, so the steps use two launches: one for the triangle and one for `window.exe`.

| Step | Brief | What to do | Expected | Send back | Observed |
|---|---|---|---|---|---|
| 1 | 1 | StikDebug and LocalDevVPN are set up and Paneport Test is installed, as for L4. | StikDebug lists Paneport. | Nothing new when L4's steps ran just before. | _pending_ |
| 2 | 2 | Open Paneport Test, then Diagnostics. | Import in the Host section reads "Framework: @rpath/paneport_host.framework/paneport_host, loaded from Frameworks/paneport_host.framework/paneport_host", and the ABI version is compatible. | Nothing: the export holds it. | _pending_ |
| 3 | 3 | Open Developer, "Console". Do not enable JIT yet. In the list, tap `d3d11_triangle.exe --seconds 720`. | Nothing starts. "Windows programs need JIT. Open JIT setup, enable JIT, and come back." shows, with its button. | Yes or no. | _pending_ |
| 4 | 4 | Tap "Open JIT setup", then "Enable JIT". Wait until State ends. | State reads "Ready (ready)". The pool granted is 512 MiB, the default, unless the memory limit is below 4,096 MB. | Nothing: the export holds the states, the times and the pool. | _pending_ |
| 5 | 5 | Go back to "Console" and tap `d3d11_triangle.exe --seconds 720` again. | Within a minute the whole screen, edge to edge, is dark blue (20, 40, 90), and an orange triangle (230, 120, 20) turns in its middle. The line at the top shows the time since the debugger detached, a frame count that grows every 10 seconds, and the latest scan, without a writable and executable mapping. | A photo or a screenshot without the status bar. | _pending_ |
| 6 | 6 | When the line shows at least 3 minutes since the detach, go to the Home screen, wait at least one minute, and come back to Paneport. | Within a few seconds the triangle turns again. The frame count goes on from where it stopped, and the next scan has no finding. | Yes or no, and what you saw if it differs. | _pending_ |
| 7 | 7 | Leave the program alone until it ends by itself, 12 minutes after its start. The screen stays on. | At 10:00 since the detach the triangle still turns, and no scan has a finding. Then the console comes back. | Yes or no. | _pending_ |
| 8 | 8, 10 | In the same launch, look at the console, then tap "Export diagnostics" and send the file. | The console shows `console: Process exited with exit code 0.` and `console: Session ended.`, and then the scan summary: the number of scans, no finding, no failed scan, and the times from the detach to the last heartbeat and to the end of the run. The export has the frames with the median and the 1% low, scans without a finding (the first, the last, one for each change of the app's life cycle, and one for every 10 to 11 seconds that the app was in front: at least 65 in 720 seconds, less about 6 for each minute in the background, where iOS suspends the app), a last heartbeat at 10:00 or more since the detach, the trip to the background with its length, the peak footprint and the thermal states. | The file. | _pending_ |
| 9 | 9 | Relaunch. In "Console", tap `window.exe`. Turn the phone once while a color shows. | The whole screen, edge to edge, is red (200, 30, 60) for five seconds, then blue (20, 120, 220) for five seconds, with no border, stretching or other color. After the turn the window fills the new orientation. Exit code 0. The line `display: monitor` has the screen's native pixels. The modes are 1/1, 3/4, 2/3, 1/2 and 1/3 of them, each at the screen's refresh rate and, above 60 Hz, at 60 Hz too. No scan has a finding. | What you saw, and the exported file of this launch. | _pending_ |
| 10 | 10 | Open both files on Windows. | They open as text and hold none of the items that this record must never hold. | Yes or no. | _pending_ |
| 11 | 11 | Nothing on the phone: Claude fills in this record and, after a Pass, adds the iOS build to `compat/ios-builds.json`. | | | _pending_ |

## Criteria

| Criterion | Steps | Result |
|---|---|---|
| G1. A Direct3D 11 test program renders a rotating triangle full screen | 5, 6, 7 | _pending_ |
| G2. Authorization of the default pool succeeds, the debugger detaches, and the pool is verified | 4 | _pending_ |
| G3. No mapping whose current protection is both writable and executable during the run | 5, 6, 7, 8 | _pending_ |
| G4. Translated code runs for at least 10 minutes after the detach, including a background trip | 6, 7, 8 | _pending_ |
| G5. The record states the pool size, the authorization time and the iOS build, and the build is added to `compat/ios-builds.json` | 2, 4, 11 | _pending_ |
| G6. The native host framework resolves as C-0009 section 4 describes | 2 | _pending_ |

## Metrics

| Metric | Triangle | `window.exe` |
|---|---|---|
| JIT pool requested and granted | _pending_ | _pending_ |
| Authorization time, from `requesting` to `ready` | _pending_ | _pending_ |
| Time in each JIT state | _pending_ | _pending_ |
| Image regions, image spans and refusals (`pool_pe_regions`, `pool_pe_bytes`, `pool_pe_refusals`) | _pending_ | _pending_ |
| Generated code at its largest (`pool_fex_peak_bytes`) | _pending_ | _pending_ |
| Time from the detach to the last heartbeat | _pending_ | Does not apply |
| Time from the detach to the end of the run | _pending_ | _pending_ |
| Length of the trip to the background | _pending_ | Does not apply |
| Scans and findings | _pending_ | _pending_ |
| Mappings whose maximum protection allows both (a measure, no finding) | _pending_ | _pending_ |
| Frames | _pending_ | Does not apply |
| Median and 1% low frame rate | _pending_ | Does not apply |
| Peak memory footprint | _pending_ | _pending_ |
| Thermal states over time | _pending_ | _pending_ |

## What the gate also answers

| Question | Where | Answer |
|---|---|---|
| Does iOS refuse the GPU work that DXMT submits after the scene went inactive? ([display-driver.md](../design/display-driver.md) section 4) | Lines with `Device error at frame` near the trip to the background, and every other `err:` or `warn:` line there. The export says how many of the console's lines were removed | _pending_ |
| How many image regions do Direct3D titles need, and how much is left for generated code? ([runtime-ios.md](../design/runtime-ios.md) section 5.7) | The `jit pool:` lines | _pending_ |
| What does DXMT log when a program makes its device? ([session-flow.md](../design/session-flow.md) section 9) | The first `info:  ` lines of the triangle | _pending_ |

## Logs

_pending_: the exported files, or the parts of them that the verdict needs.

```text
pending
```

## Verdict

| Field | Value |
|---|---|
| Verdict | _pending_: Pass, Fail or Waived; only recelilious waives |
| Tester | `recelilious` |
| Date (UTC) | _pending_ |
