# L2 Phase 0 gates

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-10-29T00:46Z |

Back to the [development plan](../development-plan.md).

## Stage status

| Stage | Title | Level | Status | Branch or PR | Last session |
|---|---|---|---|---|---|
| L2 | Phase 0 gates | Large | Accepted | [#80](https://github.com/recelilious/Paneport/pull/80), [#84](https://github.com/recelilious/Paneport/pull/84), [#85](https://github.com/recelilious/Paneport/pull/85) | 2026-12-06 |
| S2.0.1 | Evidence index and record template | Small | Done | [#80](https://github.com/recelilious/Paneport/pull/80) | 2026-12-05 |
| S2.0.2 | Gate metrics and results summary | Small | Done | [#80](https://github.com/recelilious/Paneport/pull/80) | 2026-12-05 |
| M2.1 | Overlay gate | Medium | Done | [#59](https://github.com/recelilious/Paneport/pull/59) | 2026-12-03 |
| S2.1.1 | Metal test pattern and frame pacing | Small | Done | [#59](https://github.com/recelilious/Paneport/pull/59) | 2026-12-03 |
| S2.1.2 | Transparent overlay style | Small | Done | [#59](https://github.com/recelilious/Paneport/pull/59) | 2026-12-03 |
| S2.1.3 | Pass-through hit testing | Small | Done | [#59](https://github.com/recelilious/Paneport/pull/59) | 2026-12-03 |
| S2.1.4 | Touch routing and logger | Small | Done | [#59](https://github.com/recelilious/Paneport/pull/59) | 2026-12-03 |
| S2.1.5 | Game view and overlay design document | Small | Done | [#59](https://github.com/recelilious/Paneport/pull/59) | 2026-12-03 |
| S2.1.6 | Overlay gate page | Small | Done | [#59](https://github.com/recelilious/Paneport/pull/59) | 2026-12-03 |
| S2.1.7 | Screenshot blend check | Small | Done | [#59](https://github.com/recelilious/Paneport/pull/59) | 2026-12-03 |
| M2.2 | Signal dispatcher | Medium | Done | [#27](https://github.com/recelilious/Paneport/pull/27) | 2026-11-17 |
| S2.2.1 | Install, save and chain | Small | Done | [#27](https://github.com/recelilious/Paneport/pull/27) | 2026-11-17 |
| S2.2.2 | Routing registries | Small | Done | [#27](https://github.com/recelilious/Paneport/pull/27) | 2026-11-17 |
| S2.2.3 | Guest handler registration API | Small | Done | [#27](https://github.com/recelilious/Paneport/pull/27) | 2026-11-17 |
| S2.2.4 | Mach thread control helpers | Small | Done | [#27](https://github.com/recelilious/Paneport/pull/27) | 2026-11-17 |
| S2.2.5 | Crash-chaining call and installed check | Small | Done | [#27](https://github.com/recelilious/Paneport/pull/27) | 2026-11-17 |
| S2.2.6 | Stress harness and screen | Small | Done | [#27](https://github.com/recelilious/Paneport/pull/27) | 2026-11-17 |
| S2.2.7 | Signals design document | Small | Done | [#27](https://github.com/recelilious/Paneport/pull/27) | 2026-11-17 |
| M2.3 | SteamKit2 on the device | Medium | Done | [#33](https://github.com/recelilious/Paneport/pull/33) | 2026-12-03 |
| S2.3.1 | Connection | Small | Done | [#33](https://github.com/recelilious/Paneport/pull/33) | 2026-12-03 |
| S2.3.2 | Sign-in flows | Small | Done | [#33](https://github.com/recelilious/Paneport/pull/33) | 2026-12-03 |
| S2.3.3 | Token store integration | Small | Done | [#33](https://github.com/recelilious/Paneport/pull/33) | 2026-12-03 |
| S2.3.4 | Licenses and app information | Small | Done | [#33](https://github.com/recelilious/Paneport/pull/33) | 2026-12-03 |
| S2.3.5 | Depot key, manifest request code and manifest | Small | Done | [#33](https://github.com/recelilious/Paneport/pull/33) | 2026-12-03 |
| S2.3.6 | Chunk download and verification | Small | Done | [#33](https://github.com/recelilious/Paneport/pull/33) | 2026-12-03 |
| S2.3.7 | iOS networking | Small | Done | [#33](https://github.com/recelilious/Paneport/pull/33) | 2026-12-03 |
| S2.3.8 | AOT and interpreter measurement | Small | Done | [#33](https://github.com/recelilious/Paneport/pull/33) | 2026-12-03 |
| S2.3.9 | Developer test screen | Small | Done | [#33](https://github.com/recelilious/Paneport/pull/33) | 2026-12-03 |
| S2.3.10 | QR code rendering | Small | Done | [#33](https://github.com/recelilious/Paneport/pull/33) | 2026-12-03 |
| S2.3.11 | Secret-free logging | Small | Done | [#33](https://github.com/recelilious/Paneport/pull/33) | 2026-12-03 |
| S2.3.12 | Steam service design document | Small | Done | [#33](https://github.com/recelilious/Paneport/pull/33) | 2026-12-03 |
| M2.4 | Managed exception record | Medium | Done; the device check passed on 2026-12-05, on recelilious's report, except the last probe's log line, which was not read | [#51](https://github.com/recelilious/Paneport/pull/51), [#52](https://github.com/recelilious/Paneport/pull/52), [#55](https://github.com/recelilious/Paneport/pull/55), [#76](https://github.com/recelilious/Paneport/pull/76) | 2026-12-06 |
| S2.4.1 | The record, its writer and its store | Small | Done | [#76](https://github.com/recelilious/Paneport/pull/76) | 2026-12-04 |
| S2.4.2 | Dispatcher and thread entry points | Small | Done | [#76](https://github.com/recelilious/Paneport/pull/76) | 2026-12-04 |
| S2.4.3 | Entry point at the native boundary, and startup | Small | Done | [#76](https://github.com/recelilious/Paneport/pull/76) | 2026-12-04 |
| S2.4.4 | The host's record of an abort | Small | Done | [#76](https://github.com/recelilious/Paneport/pull/76) | 2026-12-04 |
| S2.4.5 | The record on Diagnostics | Small | Done | [#76](https://github.com/recelilious/Paneport/pull/76) | 2026-12-04 |
| S2.4.6 | Developer page of exception probes | Small | Done | [#76](https://github.com/recelilious/Paneport/pull/76) | 2026-12-04 |
| S2.4.7 | Managed exception record design document | Small | Done | [#52](https://github.com/recelilious/Paneport/pull/52) | 2026-11-27 |
| M2.5 | Simulator walk | Medium | Done | [#64](https://github.com/recelilious/Paneport/pull/64) | 2026-12-03 |
| S2.5.1 | Simulator builds of the host and the test flavor | Small | Done | [#64](https://github.com/recelilious/Paneport/pull/64) | 2026-12-03 |
| S2.5.2 | The page walk | Small | Done | [#64](https://github.com/recelilious/Paneport/pull/64) | 2026-12-03 |
| S2.5.3 | The runner and the steps of the `ios` job | Small | Done | [#64](https://github.com/recelilious/Paneport/pull/64) | 2026-12-03 |

## L2 Phase 0 gates

| Field | Value |
|---|---|
| Level | Large |
| Depends on | L1 |
| C-0012 gate | Phase 0: Transparent overlay, Signal dispatcher, and SteamKit2 on the device (C-0012 section 3) |
| Size | S, for the integration session. Plan section 5.1 gives Large stages no size; the Medium stages carry their own. |
| Branch | `feat/l2-phase-0-gates` |
| Decisions needed | None before the session starts. If a gate fails, recelilious chooses the fallback (C-0012 section 3). |

**Goal.** Prove on the iPhone the three assumptions that could change the architecture, before any runtime work on the device (plan section 9). Each gate ends as Pass, Fail or Waived (C-0012 section 3). The criteria below are quoted from C-0012 section 3, which is authoritative.

| Gate | Passes when (C-0012 section 3) | Built by |
|---|---|---|
| Transparent overlay | A transparent Avalonia view over the game view blends correctly pixel for pixel, lets touches outside its controls fall through to the game view, and routes multi-touch correctly. | M2.1 |
| Signal dispatcher | Over at least 4 hours of continuous running on the device, managed null-reference faults are caught as exceptions, guest faults take the guest path, and there are no native crashes and no garbage-collector hangs. The record confirms the call that turns off Mono's crash chaining (C-0005 section 4). | M2.2 |
| SteamKit2 on the device | A Release device build on Mono with full ahead-of-time compilation completes sign-in with Steam Guard and with a QR code, reads the license list and app information, gets depot keys and manifest request codes, and downloads a manifest and some chunks. The record states the interpreter setting it needed and the time for sign-in and for the manifest download. | M2.3 |

**What recelilious will see.**

- On the iPhone, the device test flavor of Paneport (plan section 7.3) with a developer screen that opens three gate pages.
- The overlay page: a moving full-screen test pattern drawn with Metal, transparent Avalonia controls on top, and a live touch log that names the owner of every touch.
- The signal page: a stress run with live counters, a four-hour timer and a result screen with a verdict.
- The Steam page: sign-in by approval in the Steam mobile app, by a Steam Guard code and by a QR code, then the license count, app information, a depot key and a manifest request code (shown only as "obtained"), a manifest and a few verified chunks, with timings.
- On Windows, the blend check tool's verdict on a screenshot of the overlay page.
- Afterwards, three evidence records in `docs/evidence/` and their verdicts in the gate table of `docs/evidence/README.md`.

**Acceptance steps.**

Before you start:

- Install a Release build of the device test flavor, built from the head of the integration branch on Mono with full AOT (C-0009 section 3): the `Paneport-test-<commit>` artifact of the CI run of the integration pull request. Use the install route recorded for L1 (C-0009 section 5). The test flavor replaces the main app, because both share one bundle identifier (D12).
- Put the iPhone on a charger and turn Low Power Mode off. Start the app from the home screen only. No debugger may be attached, because an attached debugger intercepts exceptions (C-0006 section 1).
- For the Steam gate you need your own Steam account with the Steam mobile app on the iPhone, a second device with the Steam mobile app signed in to the same account (to scan the QR code, C-0007 section 3), and an app you own whose Windows depot has a public manifest. A second such app helps, though it is not a must: steps 23 and 25 go on with it when the first gives no information or its depots have fewer than 10 chunks. You type the credentials yourself; they never go to Claude or into a record.
- On Windows you need a clone of the repository at the build's commit and the .NET 10 SDK, to run the blend check tool.

Build and device:

1. Open the app and tap Developer. **Expected:** above the developer pages, under "Build", "Commit" is the hash of the integration branch head, "Version" the version with its build number, then "Configuration: Release", "Runtime: Mono", "Compilation: Full ahead-of-time" and "Interpreter: Off", or the assembly list from `eng/toolchain.json`.
2. Read on under "Device" and "Entitlements". **Expected:** "Model identifier", "iOS version" and "iOS build", "Memory limit: N MB", "Game Mode level: Reached" or "Not reached" (C-0005 section 2), and the three entitlement values with their sources, read the way the L1 evidence record did. Tap "Copy build and device" and paste the text into the record template, and write beside it what the app does not know: the signing route, the sideloading tool and its version, and whether iOS said that Game Mode was on (C-0012 section 4).

Overlay gate (steps 3 to 10 are one run of the page, from opening it to the copy of the summary in step 10, with the app kept in front: a second run replaces the summary and the counters, and the page does not measure a pause):

3. In Developer, tap "Overlay gate"; opening it starts the run. **Expected:** a full-screen test pattern that moves smoothly; overlay buttons, a stick and semi-transparent probe panels on top; a frame-rate readout; an empty touch log.
4. Look closely at the screen. **Expected:** outside the controls the pattern shows with no white, grey or tinted layer over it; the probe panels, which lie over the static solid patches of the board and not over the moving pattern, show those patches through them; control edges have no white fringe.
5. Set the iPhone's screenshot format to SDR in Settings, under General, Screen Capture (SDR saves PNG, HDR saves HEIC). Take a screenshot with the iPhone's buttons before you touch the pattern, since touch markers stay on screen until Reset and a marker over a probe region can fail the check, and copy it to the Windows machine. Check that the copied file is still a `.png`: some ways of copying convert it. Run `dotnet run tools/CheckOverlayBlend.cs -- <screenshot file>` from the repository root. **Expected:** every probe region is reported as PASS and the tool exits with code 0. Keep the tool's output for the record, without the file path.
6. Tap the pattern 20 times at spread-out points outside the controls, including the gaps between controls and points just outside their edges. **Expected:** each tap draws a marker on the game view under the finger; the log shows the newest touches, as many as fit, each with the owner "game view"; Began and Ended each go up by 20 in total; the swallowed counter stays at 0.
7. Tap A, B, C and D once each, then press the stick and move it. Leave Reset and Done for step 10: Reset clears the counts, the log and the frame statistics, and Done ends the run. **Expected:** the counter on each of A to D goes up by one; the stick follows the finger; the log shows the owner "overlay"; no marker appears on the game view.
8. Hold the stick with one finger and draw on the pattern with a second finger, then lift both. **Expected:** two touches with different identifiers; the stick follows the first finger while the game view draws a trail under the second; each touch keeps its owner from start to end; the lost counter stays at 0.
9. Repeat step 8 with the fingers in the opposite order. Then put four fingers down at once, two on controls and two on the pattern, move them and lift them in any order. **Expected:** the same as in step 8, for every finger.
10. Tap Done, which ends the run and returns to the page, and read the summary below the Start button. **Expected:** "Gate: Transparent overlay", the build and the device, "Median from presented times" and "1% low from presented times", the touch counts, and the memory and thermal lines, with "Peak memory footprint: N MB" and "Thermal state over time" (C-0011 section 1). Tap Copy summary and paste it into the record. Only then tap Start, which begins a new run and replaces the summary, tap A and then Reset. **Expected:** the counter on A goes back to 0, and the log holds no touch older than the tap on Reset. Tap Done.

Signal dispatcher gate:

11. In Developer, tap "Signal gate". **Expected:** the startup check reads "Crash chaining: Off: mono_set_crash_chaining(FALSE) resolved and returned", so the call resolved and returned during startup (C-0005 section 4), and "Dispatcher: installed for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT".
12. Tap "Start 4-hour run" and check that the status line reads "Running: leave the app in the foreground for 4:00:00." before you leave the phone. If it reads "FAIL: the run did not start (...)" instead, copy that line into the record and stop here. Leave the app in the foreground without touching it. The page keeps the screen on. **Expected:** the counters rise: managed NullReferenceExceptions thrown and caught, reads through a null pointer made and caught, guest faults raised and handled by the guest path (by thread mark and by address), faults passed to the runtime handler, and garbage collections; the elapsed time advances.
13. After at least 4 hours, read the page's result, which is the run's record. **Expected:** "Verdict: PASS" and every criterion below it met: the run is valid (the app never left the foreground); the duration is at least 4:00:00; exceptions thrown equal exceptions caught; reads through a null pointer made equal those caught; the faults passed to the runtime handler are at least the exceptions thrown, and at least the reads made, one for each exception of the loop, whose own null references the compiled code may check for null without a fault (`docs/design/signals.md` section 5); guest faults raised equal guest faults handled by the guest path; unexpected faults are 0; garbage collections are above 0; the longest heartbeat gap is below the hang threshold that `docs/design/signals.md` sets; the dispatcher is still installed for all six signals. **If the app ended during the run,** relaunch it, open Diagnostics, and type its Crash record section into the record from the screen, since Diagnostics has no copy button, before tapping Dismiss; leave out the Message row, which is not redacted yet and can hold a path or an account name; the run has failed. Then open the signal gate page and tap Copy summary too: it gives the counters and the time of the last write before the app ended. If its text says "No end was recorded, so there is no verdict", either the app ended during the run or only the write at the end did not complete, and the crash record shows which. **If the app ended after the run,** for example because the phone locked, relaunch it and open the signal gate page before starting another run: it shows the record of the earlier launch, with the verdict and every criterion, to copy into the evidence (`docs/design/signals.md` section 9). Before any run it reads "No run yet.", and when the file cannot be read it reads "The signal gate record of an earlier launch is damaged or cannot be read, so it is not shown.": note either reading in the record.
14. In the iPhone's Settings, open Privacy & Security, then Analytics & Improvements, then Analytics Data. **Expected:** no crash report of Paneport, whose name starts with `Paneport.DeviceTest`, dated during the run. The device test flavor's reports carry that prefix: recelilious confirmed it on the device on 2026-12-06, from the earlier reports in the list. An empty list proves nothing, so the check means something only when the list holds earlier reports, which shows that reports are kept.
15. Tap Copy summary on the signal gate page and paste it into the record: it holds the build, the device, the counters, the criteria, "Peak memory footprint" and "Thermal state over time".

SteamKit2 gate (in steps 16 to 28, text in quotation marks is what Paneport shows, word for word; N stands for a number, and a word in angle brackets for a value that the step names):

16. Open Developer and tap "Steam gate". **Expected:** Build reads "Release, Mono, Full ahead-of-time, interpreter: Off": Release, Mono, full AOT and the interpreter setting. In Session, State reads "Signed out", Token stored "no" and Token kept "in the keychain". If Token stored reads "yes", tap Sign out first. If a page with "This page could not be made." opens instead, copy its text, which starts with "FAIL:", into the record and stop here.
17. If a third-party keyboard is installed, check the boxes before you type anything, and type nothing real with it: credentials go only to Valve, and a third-party keyboard with full access could send what is typed to its vendor. With the third-party keyboard selected, tap Account name, then Password, then Account name again; Apple's keyboard must appear for Password, and the third-party keyboard must come back for Account name. Then switch to Apple's keyboard. Apple's own keyboards, such as other languages or emoji, are not third-party keyboards for this check. If Account name also gets Apple's keyboard, the check shows nothing: note it. With no third-party keyboard installed, the record says so. Then enter your account name and password, leave "Enter a code instead of approving in the Steam mobile app" unticked and tap Sign in. When the Steam mobile app asks, switch to it, approve the sign-in and return to Paneport. If the page asks for a code when you come back, enter the code as step 19 says and tap Send the code; the sign-in times then read "Logged on with a code: total N s, waiting for you N s." Note in the record that the page asked for a code, with the sign-in times line that the page then shows, since step 19's code sign-in replaces it in the summary. **Expected:** while you typed the password, the box showed only asterisks (*), and the keyboard offered no suggestions above its keys; State reads "Logged on" and Token stored "yes", and the token is never shown; the sign-in times read "Logged on with an approval: total N s, waiting for you N s.", the total time and the time spent waiting for your approval. This step checks the mask and the keyboard without suggestions. The page's headless test and Avalonia.iOS's sources show the secure field, and so does the check with a third-party keyboard, since iOS gives a secure text field its own keyboard in place of a third-party one. The Passwords (key) bar above either box offers saved credentials and is no suggestion: note whether it appeared and above which box, and whether AutoFill Passwords is on in Settings.
18. Tap Sign out. **Expected:** State reads "Signed out" and Token stored "no".
19. Sign in again and choose to enter a code instead: tick "Enter a code instead of approving in the Steam mobile app" before you tap Sign in, or tap Enter a code instead while the page waits for your approval. Enter the Steam Guard code from the Steam mobile app, or from email if your account uses email codes, and tap Send the code. Keep Paneport in the foreground while it waits for the code, since iOS may close its connection while another app is in front: if the Steam Guard authenticator is on the second device, read the code there; if it is on this iPhone, read the code in the Steam mobile app and come back at once. The code changes every 30 seconds; if it changed before Steam got it, the page reads "Steam refused the code. Enter the new one.": enter the new one. If the page reads "The sign-in failed. The connection to Steam ended during the sign-in. Start it again." after you send the code, note that in the record and sign in again. **Expected:** the password box showed only asterisks (*), and Apple's keyboard offered no suggestions for the password or the code; State reads "Logged on", and the sign-in times read "Logged on with a code: total N s, waiting for you N s." A third-party keyboard stays for the Account name and Code boxes: only the Password box gets Apple's keyboard.
20. Tap Sign out, then Sign in with a QR code. Scan the code with the Steam mobile app on the second device and approve, and note in the record whether the code changed while it was shown. **Expected:** State reads "Logged on", and the sign-in times read "Logged on with a QR code: total N s, waiting for you N s." If the code changed while it was shown, the page drew the new one at once. Then tap Copy summary, above the summary, and paste it into the record: it holds the sign-in times of steps 17, 19 and 20, or after step 17's fallback those of steps 19 and 20, which the relaunch of step 21 clears. If Copy summary fails and you cannot select the text either, type its lines into the record from the screen. You may take a screenshot to read from only while iCloud Photos is off; delete it afterwards, from Recently Deleted too, and do not attach it to the record or give it to anyone: the page around the summary shows your account name and, from step 23 on, your test app's name, ID and depots. With iCloud Photos on, type the lines from the screen without a screenshot. Note in the record that the summary was typed from the screen. Note too whether a system permission prompt appeared so far: the box that step 27 reads is cleared by the relaunch of step 21.
21. Close the app in the app switcher, open it again, open Developer and tap "Steam gate". **Expected:** it logs on with the stored token and asks for no password: State reads "Logged on", and the sign-in times read "Logged on with the saved sign-in: total N s, waiting for you N s." This is not a gate criterion; it checks the token store. If State does not read "Logged on" within about a minute, note State, Token stored, the sign-in times line (or that there is none) and any problem text. Then sign in as in step 17 and repeat step 21 once. If that relaunch resumes, the token store works, and the QR token's life was the cause, since a QR sign-in asks for no persistence. If it does not resume either, note it as a failure of the token store or of the resume, and sign in again as in step 17. Then go on with step 22.
22. Tap Licenses, in the launch that step 21 began and before the summary of step 27: the summary adds its "Licenses: N" line only after a Licenses step in that launch. **Expected:** "N licenses", with N above 0.
23. Enter the app ID of your test app in the box App ID and tap App info. **Expected:** "<name>, N Windows depots.", with the app's name, and the depot box below lists the Windows depots, each as "N: <name>, N bytes", with its architecture after it where Steam gives one, such as ", 64-bit". Where Steam's information leaves something out, the line goes on with " Missing: <problems>", such as "Depot N names no public manifest." or "Depot N gives no size.", and the depot's row ends with ", no public manifest", or reads "size unknown" for its size or "no name" for its name. None of these is a failure; step 24 uses a depot with a public manifest. If the line reads "an app without a name, 0 Windows depots. Missing: Steam returned no information for the app.", Steam may have offered the app's information over HTTP, which the page does not fetch yet (`steam-service.md` section 15), or the ID names no app of yours: note the line in the record and try the ID of another app you own. If no app gives its information, note that; steps 24 to 26 cannot run then.
24. Keep the depot that the page chose, the smallest one with a public manifest, then tap Depot key and Manifest code. **Expected:** "depot key: obtained" and "manifest request code: obtained". Neither value is ever shown.
25. Tap Manifest. **Expected:** the manifest is downloaded and parsed: "N files, N chunks, N bytes, downloaded in N s". If it has fewer than 10 chunks, choose the next larger depot with a public manifest, tap Depot key and Manifest code, then Manifest, because step 26 needs 10. After you choose another depot, the earlier depot's "obtained" lines stay on screen, so tap Depot key and Manifest code again for it even though they still read "obtained". If no depot with a public manifest has 10, enter another app's ID and go on from step 23.
26. Tap Chunks. **Expected:** 10 chunks, the seven smallest of the manifest and its three largest, are downloaded and each one is checked against the hash in the manifest (C-0007 section 4): "10 verified, 0 rejected, 0 failed of 10; N bytes downloaded, N bytes verified, in N s".
27. If iOS showed a system permission prompt during the run, such as Local Network, tick "A system permission prompt appeared, such as Local Network"; the relaunch of step 21 cleared the box, so tick it for this launch, and note in the record any prompt from before the relaunch. Read the page summary. **Expected:** the interpreter setting in "Build: Release, Mono, Full ahead-of-time, interpreter: Off"; the connection transport used at the end of "Session: Logged on; sign-in saved: yes; kept: in the keychain; transport: <transport>", where the transport is "WebSocket" or "TCP"; the time of the sign-in with the saved token in "Sign-in with the saved sign-in: LoggedOn, total N s, waiting for you N s", or, after step 21's fallback, "Sign-in with the saved sign-in: Failed, total N s, waiting for you 0.0 s" (or no such line) followed by the new sign-in's line, while the record still takes the other sign-in times from step 20's copy; the license count in "Licenses: N", with N above 0, which the page shows only after a Licenses step in this launch; the manifest download time in "Manifest: N files, N chunks, N bytes, downloaded in N s"; the chunk results in "Chunks: 10 verified, 0 rejected, 0 failed of 10; N bytes downloaded, N bytes verified, in N s"; "System permission prompt seen: yes" or "System permission prompt seen: no"; "Peak memory footprint: N MB"; and the thermal state in "Highest thermal state: <state>", where the state is "nominal", "fair", "serious" or "critical"; and the time that these two cover in "Memory and thermal state since the page opened: <time>". Tap Copy summary and paste it into the record beside the copy of step 20, or type it from the screen as in step 20. The record takes the sign-in times of steps 17, 19 and 20 from step 20's copy, or after step 17's fallback step 17's from its note, and the higher peak memory footprint and thermal state of the two copies.
28. Tap Delete test data, then Sign out. **Expected:** the downloaded test files are gone, and the chunk results read "The test data was deleted."; State reads "Signed out" and Token stored "no". Keychain items survive the switch between the test flavor and the main app (plan section 7.3), so no token may be left behind.

Records:

29. Write the three evidence records from the copied summaries, with the record template of `docs/evidence/README.md`, or give the summaries to the next L2 session to write them. **Expected:** each record has every field of C-0012 section 4, contains nothing that section forbids, and passes the `checks` job (C-0011 section 2).
30. Set each gate's verdict in the gate table of `docs/evidence/README.md`. **Expected:** three rows for phase 0, each linking its record.

| Gate | Criterion | Checked in steps |
|---|---|---|
| Transparent overlay | Blends correctly pixel for pixel | 4, 5 |
| Transparent overlay | Touches outside its controls fall through to the game view | 6, 7 |
| Transparent overlay | Routes multi-touch correctly | 8, 9 |
| Signal dispatcher | At least 4 hours of continuous running on the device | 12, 13 |
| Signal dispatcher | Managed null-reference faults are caught as exceptions | 12, 13 |
| Signal dispatcher | Guest faults take the guest path | 12, 13 |
| Signal dispatcher | No native crashes | 13, 14 |
| Signal dispatcher | No garbage-collector hangs | 13 |
| Signal dispatcher | The record confirms the call that turns off Mono's crash chaining | 11 |
| SteamKit2 on the device | A Release device build on Mono with full AOT | 1, 16 |
| SteamKit2 on the device | Sign-in with Steam Guard | 17, 19 |
| SteamKit2 on the device | Sign-in with a QR code | 20 |
| SteamKit2 on the device | Reads the license list and app information | 22, 23 |
| SteamKit2 on the device | Gets depot keys and manifest request codes | 24 |
| SteamKit2 on the device | Downloads a manifest and some chunks | 25, 26 |
| SteamKit2 on the device | The record states the interpreter setting it needed | 1, 27 |
| SteamKit2 on the device | The record states the time for sign-in and for the manifest download | 17, 19, 20, 25, 27 |

If a gate fails, its record says Fail and what failed, and L2 becomes Blocked. When the app's end cut a signal gate run short, the record gives what Diagnostics shows after the next launch, typed from the screen without its Message row (step 13). When M2.4's managed exception record was written, that tells a native crash from an unhandled managed exception; an abort without one reads "ended with an abort", and a kill by the system leaves no record at all. recelilious decides what to adopt; the fallbacks the research proposes are in the table of C-0012 section 3: drawing the on-screen gamepad in the game's own Metal pass (C-0004), moving the shell to Swift (C-0001 section 4, C-0003 section 3, C-0004, C-0007, C-0010), or writing our own Steam protocol client (C-0003, C-0004, C-0007). The decision is recorded through contract changes first, and then new stages in the plan. Only recelilious can waive a gate, with a new evidence record that states the reason (C-0012 section 3).

**Evidence record.**

- One record per gate, because each gate has its own verdict row (C-0012 section 3): `docs/evidence/YYYY-MM-DD-l2-overlay.md`, `docs/evidence/YYYY-MM-DD-l2-signal-dispatcher.md` and `docs/evidence/YYYY-MM-DD-l2-steamkit2.md`, with the date in UTC. A repeated run gets a new record.
- Each record holds the fields of C-0012 section 4:
  - the gate, and the build (commit hash and version);
  - the device model identifier, and the iOS version and build;
  - the signing route (free or paid team, D2), the sideloading tool and its version, and the values of `get-task-allow`, `increased-memory-limit` and `extended-virtual-addressing` in the installed app (C-0009 section 4);
  - the JIT enabler and its version (none: phase 0 does not use JIT), whether Game Mode was active, and the memory limit read during the run;
  - the steps, the expected and observed results, the metrics and scrubbed logs;
  - the verdict, the tester as a project handle (`recelilious` or `Claude`), and the date.
- Gate metrics: for the overlay, the median and 1% low frame rates, the blend check output and the touch counters; for the signal dispatcher, the duration, every counter, the longest heartbeat gap, the crash-chaining confirmation and the installed check; for SteamKit2, the interpreter setting, the sign-in and manifest download times, the chunk results and the transport. Every record adds the peak memory footprint and the thermal state over time (C-0011 section 1).
- A record and its attachments never contain a UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path (C-0012 section 4). Attach the blend check output, not the screenshot. Name the Steam test app only if recelilious agrees.

**Integration session.** It starts when M2.1, M2.2, M2.3 and M2.4 are Done, from `main` with all four merged.

1. Do S2.0.1 and S2.0.2.
2. Make sure the developer screen opens all three gate pages and shows the build and device information of steps 1 and 2.
3. Run the checks that need everything together: the `dotnet`, `native`, `ios` and `checks` jobs on the branch, and one Release build of the test flavor from one commit that contains all three pages.
4. Ask recelilious for a short smoke run before the full acceptance: each page opens, and the signal run passes 10 minutes. Record it in the pull request as a device check. The integration session added to this run, as M2.4's note proposes: tap each button of the page "Exception probes" once, one per launch, and read Diagnostics after each.
5. Confirm the menu path of step 14 and adjust the acceptance steps to the final pages.
6. Commit, push and open the pull request. Give recelilious a summary in Chinese with the acceptance steps (plan section 3.3).
7. After the runs, a continuation session writes the three records from recelilious's summaries, updates the gate table, and sets L2 to Accepted when all three gates have passed or been waived. Otherwise L2 stays Blocked with the reason until recelilious decides the fallback.

**Small stages directly under this stage.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S2.0.1 | Evidence index and record template: the gate table with one row per gate of C-0012 section 3 (phases 0 to 4 and the runtime migration), each with its verdict (Pass, Fail, Waived or Not run) and a link to its latest record; a record template inside the README that lists every field of C-0012 section 4 and what must never appear. Plan section 7.7 creates the table here. | `docs/evidence/README.md` | Review checklist: one row per gate, every field present; the `checks` job passes, including links and the personal-data check (C-0011 section 2). |
| S2.0.2 | Gate metrics and results summary: samples the memory budget (`pp_memory_get_budget`, C-0005 section 2) and the thermal state for every gate run, and produces a text summary with build, device and gate results for copying into a record, with the personal data of C-0012 section 4 removed (C-0004 section 4). | `tests/device` for the pages; the sampling logic and the scrubber in `src/Paneport.Core` | Unit tests in `tests/Paneport.Core.Tests`: the scrubber removes every kind of item C-0012 section 4 lists from sample text, and the peak and timeline logic works on synthetic samples. The sample values are generated at run time, so the personal-data check finds nothing in the source. |

**Notes from earlier stages.**

- L0 ([L0 brief](L0-foundation.md), session log of 2026-10-30): S0.0.1 created `docs/evidence/README.md` with the gate table, every gate at "No record yet" where S2.0.1 names "Not run", and with the fields and forbidden items of C-0012 section 4 as a list. S2.0.1 builds its record template on that file; the verdicts still come from step 30 and integration step 7.
- M2.2 (session log of 2026-11-17): the signal gate page is "Signal gate" in the device test flavor's developer menu. Its startup check is step 11; its ten-minute run serves the smoke run of integration step 4; its result screen and counters can be selected and copied into the record. The hang threshold of step 13 is 2 seconds ([signals.md](../signals.md) section 9).
- M2.2 (session log of 2026-12-03): the page keeps the last run in a file and shows it in a later launch until a run starts, so the formal run does not depend on the app staying alive after it. The smoke run of integration step 4 can check this: after the ten minutes, close the app in the app switcher, open it again and look at the page. A new run replaces the record, so copy the four-hour result before any other run.
- M2.2 (session log of 2026-11-17, fix check): the signal gate raises no fault that Mono chains or ends in its crash path, so a passing gate does not show that Mono chains a native SIGSEGV or SIGBUS to the last-resort handler, nor that it ends a SIGILL or a managed fault above 4 KiB in its crash path with the dispatcher's record still in place. A device check is proposed for the integration session, which decides whether to add it to the steps: in the test flavor, raise one such fault per launch on an unmarked thread, a native load from an unmapped address, a SIGILL and a managed load above 4 KiB, and read the record that the next launch shows on Diagnostics ([signals.md](../signals.md) section 5).
- M2.3 (session log of 2026-12-03): the run of steps 16 to 28 takes the times of all three sign-ins, since S2.3.8 recorded only the approval's and C-0012 section 3 asks for them; step 20's summary must be copied before the relaunch of step 21. Before that run, let the gate page also take some of the manifest's largest chunks: it takes the ten smallest, so S2.3.8 shows no full-size chunk decompressed under full ahead-of-time compilation.
- M2.4 (session log of 2026-11-26, review round 1 of #51 and #52; recelilious accepted the page of exception probes on 2026-11-27): integration step 4 can tap each probe once, one per launch, and read Diagnostics after each. The native boundary's entry point then has run on the device before the signal gate relies on its record. Whether to add this to step 4 is the integration session's decision.
- M2.1 (session log of 2026-12-03): the overlay gate page is "Overlay gate" in the device test flavor's developer menu. Opening it starts the run, and Done shows the result as selectable text. S2.0.2 adds the memory and thermal samples and the copyable summary to `OverlayGateSession`. Only A to D have counters. The log shows only the newest touches, so Began and Ended give the totals. Reset and Done wait until step 10. The summary gives the time over which frames were measured next to the run's time: a pause, such as the Control Center, is not measured. Before step 3, turn Low Power Mode off. Step 5 needs the SDR screenshot format, which gives PNG; which color profile the screenshot embeds is not documented, and `tools/CheckOverlayBlend.cs` reports an unexpected one with exit code 2.

**Session log.**

- **2026-12-05 (UTC), integration session.** Pull request: [#80](https://github.com/recelilious/Paneport/pull/80), from `main` at `1f535f3`, with M2.1 to M2.4 merged.
  - **Done.**
    - S2.0.1. Every gate in `docs/evidence/README.md` reads "Not run" until a record decides it, and the README holds a record template with every field of C-0012 section 4 and what a record must never contain. `tools/ReleaseVersion.cs` reads the gate table, so its header, columns and gate names stay.
    - S2.0.2. The overlay, signal and Steam pages give a summary with the build, the device, the results, the memory limit with the Game Mode level, the peak footprint and the thermal state over time, behind a Copy summary button. The signal gate's record keeps these lines, so a later launch shows them. On the Steam page the memory and thermal lines cover the time since the page was made, which one line gives.
    - Personal data. Once [#77](https://github.com/recelilious/Paneport/pull/77) was in `main`, every summary, the signal gate's record when it is written and when it is read, and the developer menu's build and device lines went through its `PersonalDataRedactor`, line by line, with the names that only the head knows; the Steam summary also takes out every account name typed on its page. A line stays as it is only when it holds nothing but the commit or what Steam granted. The redactor now ignores the names that iOS gives every device of a kind, such as "iPhone": given as a known value, such a name was taken out first, so a name of the form "Name's iPhone" kept the person's name. This fixes the same gap in M6.5's session export.
    - Integration step 2. The developer menu already opened all three gate pages. It now shows the build and the device of acceptance steps 1 and 2, with a button that copies them.
    - Integration step 3. The pull request's CI run 47458222346 on `544ecf81` passed all six jobs, among them the Release build of the test flavor with all three pages.
    - Integration step 5. The acceptance steps name the final entries, buttons and lines, and the two Settings paths, taken from Apple's pages.
    - An incidental fix: L5's status table gives M5.2 and S5.2.1 to S5.2.5 as Done, with #66.
  - **Decided on the notes of earlier stages.**
    - M2.3: the Steam gate's chunk step takes the seven smallest and the three largest chunks of the manifest, so the run decompresses full-size chunks.
    - M2.4: integration step 4 also taps each exception probe once, one per launch.
    - M2.2, the check of native faults: not added. The gate's criteria do not need it, and its SIGILL needs a new test export of the host, which is outside this stage. Proposed follow-up: add the three faults to the page "Exception probes".
  - **Checked.** On Windows, `eng/ci.slnf` builds without warnings and its 1583 tests pass, and `dotnet format` and the personal-data scan report nothing. The changed files of the device test flavor and of the iOS head were type-checked and analyzed without the iOS types; their build is the `ios` job's, in the pull request's CI runs.
  - **Review.** The one independent review, at `544ecf81`, found no high, no medium and four low findings. Fixed: the developer menu reads its text again at each copy, a test now catches a chunk taken twice, and the Steam summary gives the time that its memory lines cover. The fourth, that the redactor be applied where the texts are made, since selectable text can be copied without the button, was done after #77's merge, as above.
  - **Not yet verified on device** (C-0012 section 1 item 9): what the three pages and the developer menu gained here, and the start of a crash report's name in step 14.
  - **Left.**
    - Integration step 4's smoke run, which goes to recelilious through the coordinating session.
    - The acceptance run of steps 1 to 28, then the records and verdicts of steps 29 and 30 (integration step 7, a continuation session).
- **2026-12-06 (UTC), the device run and the records of the three gates, a continuation session.** Pull request: [#84](https://github.com/recelilious/Paneport/pull/84), from `main` at `b669651`. recelilious ran the acceptance steps on 2026-12-05 on the package `Paneport-test-4724145f49da` of the merge of [#80](https://github.com/recelilious/Paneport/pull/80), which a side chat guided. The coordinating session passed their reports on, and Claude wrote the records from them (C-0012 section 2: Claude cannot operate the iPhone). The figures that could name the Steam test app are rounded, as in S2.3.8.
  - **The smoke run (integration step 4).** It passed on 2026-12-05. The three pages opened, and the Steam page opened without a sign-in, a permission prompt or a failure. The 10-minute run of the signal page ended with "Verdict: PASS": 29,324,160 null-reference exceptions thrown and as many caught, no unexpected fault, and a longest heartbeat gap of 0.102 s. After the app was closed and opened again, the page still showed that record as one from an earlier launch (`docs/design/signals.md` section 9). Each of the six probes of "Exception probes" that end the app left a record that the next launch's Diagnostics showed with the exception's type, its entry point and the host's record of the abort, and with no message; the last probe left the app running, and nobody read the log line that it should leave. That is the device check of M2.4, except that line. It rests on recelilious's report alone: the records were dismissed, and no screenshot exists.
  - **Done.**
    - The records of the [transparent overlay](../../evidence/2026-12-05-l2-overlay.md), of the [signal dispatcher](../../evidence/2026-12-05-l2-signal-dispatcher.md) and of [SteamKit2 on the device](../../evidence/2026-12-05-l2-steamkit2.md), with their rows in the gate table and in the Records table of `docs/evidence/README.md`. The overlay and signal dispatcher records read Pass and leave recelilious's acceptance to recelilious (C-0012 section 2). The SteamKit2 record reads Waived, as the entry below says.
    - The overlay record's two deviations. Steps 6 to 9 ran over two runs of the page, so its counters are those of the last run. The app was left during that run, so the page measured frames over 54.4 s of its 97.3 s, and the memory limit read 6,144 MB at its lowest. The blend check passed in all 20 regions. The side chat's offer of a rerun of steps 6 to 10 in one run, about 5 minutes, is open.
    - The SteamKit2 record's gap: the times of the approval, the code and the QR sign-in are not recorded. recelilious decided at 13:32 UTC on 2026-12-05 not to record them, since all three methods had been confirmed to work before, and the record gives their words. It has the saved sign-in's 5.5 s and the manifest's 3.4 s, and about 300 licenses on recelilious's word, since the tap fell outside the launch that the summary covers. C-0012 section 3 asks the record for the time for sign-in, and a decision not to record it is not a waiver; the entry below has the waiver.
    - The acceptance steps now say what the run showed. Overlay: steps 3 to 10 are one run of the page with the app kept in front; the probe panels lie over the board's static patches, not the moving pattern; the screenshot comes before the pattern is touched. Signal: step 12 checks the status line before the phone is left; step 13 has the tester type the crash record from the screen, without its unredacted Message row, and names the page's other readings. Steam: only the Password box gets Apple's keyboard (step 19); a permission prompt from before the relaunch is noted (steps 20 and 27); Licenses is tapped in the launch that the summary of step 27 covers (step 22); the depot key and the manifest code are tapped again after another depot is chosen (step 25).
    - Step 14's prefix. recelilious confirmed on 2026-12-06, from the earlier reports in Analytics Data, that the device test flavor's crash reports are named with `Paneport.DeviceTest`. That settles the open point of the entry above, and step 14 says so.
    - The two low findings of the check of the later commits of [#80](https://github.com/recelilious/Paneport/pull/80). A test shows that an account name equal to a word of the build line, such as "Release", leaves the gate, build and device lines whole; it fails when the names are taken out of the whole summary. The README of the tests lists what the redaction tests cover, and `Gates/PlantedPersonalData.cs` as not a test.
    - The signal dispatcher record, from the 4-hour run of 2026-12-05, 16:44:06 to 20:44:07 UTC. It ended at its target with "Verdict: PASS": 662,965,440 null-reference exceptions thrown and as many caught, every guest fault handled on the guest path (by mark and by address), no unexpected fault, 801,082 garbage collections and a longest heartbeat gap of 0.146 s against the 2 s threshold. The call that turns off Mono's crash chaining resolved and returned, and the dispatcher was installed for all six signals. Analytics Data held earlier reports and none from the run window. The thermal state was fair at the start and serious from 0:17:09, on the charger; it is not a criterion, and the record states it.
    - The earlier 4-hour attempt, before the run of 16:44 UTC. recelilious voided it: "并不是出错，就是单纯的作废测试。没有崩溃。" ("It was not an error, just a voided test. No crash."), relayed at about 04:15 UTC on 2026-12-06. Its times and how it ended are not known, and it does not count toward the gate. The signal dispatcher record says so in one paragraph.
- **2026-12-06 (UTC), the waiver of the SteamKit2 gate's sign-in times.**
  - **The decision.** C-0012 section 3 asks the SteamKit2 record for the time for sign-in, and only recelilious can waive a gate, through a new record that states the reason. At about 04:07 UTC the coordinating session asked recelilious: "SteamKit2 门缺批准、验证码、二维码三种登录的用时，记为豁免还是算通过？" ("The SteamKit2 gate lacks the times of the approval, code and QR sign-ins: record it as waived, or count it as a pass?"). They answered: "记为豁免" ("Record it as waived").
  - **Done.** [`2026-12-06-l2-steamkit2-waiver.md`](../../evidence/2026-12-06-l2-steamkit2-waiver.md) waives only the time for sign-in of the sign-ins with Steam Guard (approval and code) and with a QR code, with their words of 13:32 UTC on 2026-12-05 as the reason. Everything else stands in the run record: the sign-ins completed, the saved sign-in's 5.5 s, the manifest's 3.4 s and the interpreter setting, Off. The run record's verdict now reads Waived and links the waiver record. The gate table's row for SteamKit2 on the device reads Waived and links the waiver record, and the Records table has a row for each of the two records.
  - **Left.** The acceptance of L2 stays recelilious's.
- **2026-12-06 (UTC), the statuses before the merge of [#84](https://github.com/recelilious/Paneport/pull/84).**
  - **Verification.** On Windows, `eng/ci.slnf` builds without warnings and its 1584 tests pass, and `dotnet format` and the personal-data scan report nothing. Nothing in the pull request's code runs on the device, and the records are the device evidence.
  - **Statuses.** L2 stays In progress: it becomes Accepted once recelilious accepts the three gates' records and they are merged (plan section 2.4). The gate table reads Pass for the transparent overlay and the signal dispatcher, and Waived for SteamKit2 on the device. S2.0.1, S2.0.2 and M2.1 to M2.3 stay Done. M2.4 reads "Done; the device check passed on 2026-12-05, on recelilious's report, except the last probe's log line, which was not read", since the smoke run did its check but for that line.
  - **For the next session.** recelilious's acceptance of the stage, which the coordinating session asks for after the merge: L2 becomes Accepted once they accept it and the records are merged (plan section 2.4). The overlay record's two deviations stand, and the SteamKit2 gate is waived for the three sign-in times. Also later: an exception's message is still shown unredacted in the Message row of the crash record (`DiagnosticsViewModel.cs`) and in the text after "FAIL:" on a developer tool's page (`tests/device/DeveloperToolViewModel.cs`); step 13 tells the tester to leave out the Message row.
- **2026-12-06 (UTC), L2 accepted, by the coordinating session.** Pull request: [#85](https://github.com/recelilious/Paneport/pull/85).
  - **The decision.** After [#84](https://github.com/recelilious/Paneport/pull/84) merged, the coordinating session asked recelilious at about 05:20 UTC: "L2 的三个门记录已在 main 上，你验收 L2 吗？" ("The records of L2's three gates are on main: do you accept L2?"). At about 06:32 UTC they answered: "验收 L2" ("Accept L2").
  - **Done.** L2 is Accepted (plan section 2.4): recelilious accepted it, and its evidence records are merged. The acceptance takes the records as they stand: the transparent overlay's Pass with its two deviations, without the rerun of steps 6 to 10 that the side chat had offered; the signal dispatcher's Pass; and SteamKit2 on the device Waived for the times of the three sign-ins. The Records table of `docs/evidence/README.md` says so in the overlay and signal dispatcher rows, and section 10 of `docs/design/game-view-and-overlay.md` now gives what the overlay run confirmed on the device.
  - **Left for later.** An exception's message is still shown unredacted in the Message row of the crash record (`DiagnosticsViewModel.cs`) and in the text after "FAIL:" on a developer tool's page (`tests/device/DeveloperToolViewModel.cs`); step 13 tells the tester to leave out the Message row.

## M2.1 Overlay gate

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L2 |
| Depends on | M1.3 |
| Decisions needed | None before the session starts. If the gate fails in L2, recelilious decides on the fallback of C-0012 section 3. |
| Size | M |
| Branch | `feat/m2-1-overlay-gate` |
| Design documents | `docs/design/game-view-and-overlay.md` (new). Reads `docs/design/ios-app-head.md` (M1.3) and `docs/design/app-shell.md` (M0.3). |

**Goal.** Build what the transparent overlay gate needs (C-0012 section 3): a game view that draws with Metal at up to 120 Hz, a transparent AvaloniaView over it that lets touches outside its controls reach the game view, correct multi-touch routing, the overlay gate page in the device test flavor, and a tool that checks the blend on a screenshot.

**Scope.**

In:

- A render loop for the GameView of M1.3: a `CADisplayLink` asking for up to 120 Hz, which `CADisableMinimumFrameDurationOnPhone` allows (C-0009 section 4). It pauses when hidden or in the background, and stops when its renderer detaches, so that the display driver can own the layer later (M5.1). Frame statistics give the median and 1% low (C-0011 section 1); which timestamps they use is to be confirmed in this stage.
- A test pattern for the test flavor: moving gradients, a checkerboard and fine lines that show blending errors, reference patches under the probe panels, and corner markers for the blend tool. How its shaders are built is to be confirmed in this stage.
- Transparency: a style for `EmbeddableControlRoot` that sets `Background` and `TransparencyBackgroundFallback` to `Transparent`, loaded before the AvaloniaView is constructed, because later changes are ignored (`avalonia_ui_layer.md` sections 2.1 and 3.1). The one AvaloniaView switches between the opaque shell and transparent overlay content.
- Pass-through: an AvaloniaView subclass overrides `HitTest` and `PointInside` and asks `InputHitTest` on its top level. For an empty hit or the transparent root it returns no view, so UIKit gives the touch to the GameView (section 3.1). The decision is a pure function in Paneport.UI.
- Multi-touch: UIKit fixes a touch's owner when it begins, as the research infers and the gate confirms. A touch ledger in Paneport.Core records each owner from began to ended or cancelled, and counts swallowed touches (the transparent root got one) and lost ones (no end, or a changed owner). The GameView draws a marker and a trail under each of its touches.
- The overlay gate page in `tests/device/`, in the developer menu of M1.3: the pattern, buttons with counters, a virtual stick, semi-transparent probe panels that take no touches, a frame-rate readout, the touch log with identifier, owner and phase, the counters, and the frame statistics. S2.0.2 adds the memory and thermal samples and the copyable summary.
- `tools/CheckOverlayBlend.cs`: finds the corner markers in a PNG screenshot, compares each probe region with the blend expected from its reference patch and the panel's color and alpha, prints PASS or FAIL per region, and exits 0 only if all pass. It reads PNG with the .NET libraries alone or with a library registered first (C-0003 section 5). The screenshot's color space and the tolerance are to be confirmed in this stage.
- `docs/design/game-view-and-overlay.md`.

Out: the on-screen gamepad, touch-to-mouse and GameController (M6.1); the menu and HUD (M6.5); the display driver's use of the layer (M5.1); touch drags faster than Avalonia 12.1.4 delivers, which this stage only measures.

**Read first.**

- C-0012 section 3; C-0004 sections 1 and 2; C-0009 section 4; C-0010 section 2; C-0011 section 1; C-0001 section 6.
- `avalonia_ui_layer.md` sections 2.1, 3.1 and 4 (the transparency correction, the display link, the view tree, experiments E1 to E3).
- `docs/design/ios-app-head.md` and `docs/design/app-shell.md`.

**Deliverables.**

- `src/Paneport.iOS/`, `src/Paneport.UI/` and `src/Paneport.Core/`: the modules above.
- `tests/device/`, `tests/Paneport.Core.Tests/` and `tests/Paneport.UI.Tests/`.
- `tools/CheckOverlayBlend.cs`, and `docs/design/game-view-and-overlay.md` with its row in `docs/design/README.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S2.1.1 | Metal test pattern and frame pacing | loop in `src/Paneport.iOS/`, statistics in `src/Paneport.Core/`, pattern in `tests/device/` | xUnit on synthetic frame times: the median and 1% low equal hand-computed values. The `ios` job builds the loop and the pattern. |
| S2.1.2 | Transparent overlay style | `src/Paneport.UI/`, startup order in `src/Paneport.iOS/` | Headless UI test: with the style loaded first, the root's background and fallback are transparent, and the shell pages stay opaque. |
| S2.1.3 | Pass-through hit testing | decision in `src/Paneport.UI/`, subclass in `src/Paneport.iOS/` | Headless UI tests: points on controls are kept; points in gaps, one pixel outside edges and on probe panels pass through; an opaque shell page keeps every point. |
| S2.1.4 | Touch routing and logger | ledger in `src/Paneport.Core/`, GameView touches in `src/Paneport.iOS/`, log in `tests/device/` | xUnit on synthetic sequences: up to five touches with interleaved phases and any lift order keep their owners; a touch that reaches the transparent root counts as swallowed, one without an end as lost. |
| S2.1.5 | Game view and overlay design document | `docs/design/game-view-and-overlay.md` | Review: the view tree, startup order, hit-test rule, touch ownership, pacing, metrics, fallback and public sources (C-0001 section 6). lychee passes. |
| S2.1.6 | Overlay gate page | `tests/device/` | The `ios` job builds the test flavor with it; its device behavior is the gate. |
| S2.1.7 | Screenshot blend check | `tools/CheckOverlayBlend.cs` | Self-test on synthetic PNG files made at run time: a correct blend passes; a grey veil, a tint, a white fringe and a shifted region each fail, naming the region. |

**Verification.** All of it runs without recelilious's iPhone.

| Check | Passes when |
|---|---|
| `dotnet` job | The tests of S2.1.1 to S2.1.4 pass on Windows and Ubuntu. |
| The blend tool's self-test, in `checks` with the other tools' self-tests (M0.2) | It exits 0 and reports every planted failure. |
| `ios` job | Both flavors build with the style, the subclass and the page; `check-app.sh` and `tools/ScanPackage.cs` pass. |

Scripts this stage creates: `tools/CheckOverlayBlend.cs`. The device gate is L2 steps 3 to 10; the pull request marks the overlay's device behavior "not yet verified on device" (C-0012 section 1 item 9).

**Done when.** The verification passes, `game-view-and-overlay.md` is merged with the stage, recelilious has merged the branch, the status is Done and the session log is updated.

**Risks and fallbacks.**

- The style override is checked against the source, not at run time (experiment E1). If the blend is still wrong on the device, the gate fails, and recelilious decides on the fallback of drawing the on-screen gamepad in the game's own Metal pass, which changes C-0004 first (C-0012 section 3).
- Avalonia 12.1.4 delivers touch drags at about 60 Hz on ProMotion, and its display link never idles (`avalonia_ui_layer.md` section 3.1). Neither is a gate criterion; the page records both, and M6.1 chooses the stick's path.
- Above 60 Hz needs Low Power Mode off. Whether Avalonia itself exceeds 60 Hz is unknown (E3); the gate measures the game view.
- A screenshot may lose fidelity on its way to Windows, so the tool accepts only PNG and reports an unexpected color space.

**Hands over to.**

- L2: the gate page and the blend tool (steps 3 to 10).
- M6.1: the overlay for on-screen controls, pass-through for touch-to-mouse, and the GameView's touches.
- M6.5: the overlay for the menu and HUD, and the frame statistics.
- M5.1: the GameView's layer, and the render loop that stops when the display driver attaches.
- M10.2: the style and the hit-test overrides with their tests, which must pass after the Avalonia upgrade.

**Notes from earlier stages.**

- M0.3 ([L0 brief](L0-foundation.md), session log of 2026-10-30): `docs/design/app-shell.md` section 10 leaves the shell's safe areas, the on-screen keyboard and the overlay on the phone to device checks from M1.3 and this stage.
- M1.3 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-15): `RootViewController` in `src/Paneport.iOS` holds a full-screen `GameView`, whose layer is an opaque, idle `CAMetalLayer`, under one full-screen `AvaloniaView` whose content is a `Border` around `MainView`, padded by the safe area. The Avalonia view is still opaque, because the Fluent theme paints its background and `TopLevel` its fallback; the style override and the hit-test of this stage go there. The device test flavor's developer menu takes this stage's pages (`docs/design/ios-app-head.md` sections 2 and 10).

**Session log.**

- **2026-12-03 (UTC), first session.** Pull request: [#59](https://github.com/recelilious/Paneport/pull/59). The session paused for the usage window and resumed after rebasing onto `main` at `f486a02` (#61).
  - **Done.** S2.1.1 to S2.1.7, with the design in `docs/design/game-view-and-overlay.md`. The dependency row names M1.3 instead of L1, because nothing in this stage needs L1's open device step.
  - The brief's open questions:
    - The frame statistics use the presented times of the drawables, not the display link's timestamps.
    - The pattern has no shaders: its pixels are computed on the CPU and copied by blits, because C-0010 does not list the Metal Shading Language.
    - The blend tool accepts sRGB and Display P3 with a tolerance of 6 levels, and reads PNG with the .NET libraries alone. Which profile an iPhone's screenshot embeds is for the device run.
  - **Verified.** The pull_request run #828 on `12337e5`: `dotnet` on Windows and Ubuntu, `native`, `runtime` and `ios` passed, and so did the blend tool's self-test in `checks`. The `checks` job itself failed, only in the link check: patchew.org, which C-0003 links, answered 502 three times.
  - **Not yet verified on device** (C-0012 section 1 item 9): transparency, blending, pass-through, touch ownership, 120 Hz and the screenshot's profile. No real screenshot has gone through the blend tool. L2 steps 3 to 10 are the check.
  - **Visible to a user.** Both Metal layers have an explicit sRGB color space, so the shell's colors may look slightly less saturated.
  - **Notes left** in the briefs of L2, L5 (M5.1), L6 (M6.1 and M6.5) and L10 (M10.2).
  - **Review.** The one independent review, at `d15e785`, found no high, one medium and seven low findings. Fixed: steps 5, 6, 7 and 10 of this brief, the duties of every layer owner in section 3 of the design, the measured time in the result, a limit on frames without a drawable, the CI README and this log. No unit test runs the limit, because `RenderLoop` needs UIKit. Left for later: the readout summarizes the whole frame history twice a second, and its live rate reads 0 after 2^18 frames, about 36 minutes at 120 Hz.
  - **Left.** The merge, and the device run of L2.
  - **Correction to M2.2's entry of 2026-12-03, which comes with [#60](https://github.com/recelilious/Paneport/pull/60).** It says that recelilious reruns L1's step 13 "and then the four-hour gate" on #60's package. A four-hour run on that package is an early check only. The gate's run is the one on the integration branch, after M2.1 to M2.4 are Done, as this brief's acceptance steps and its integration session ask.

## M2.2 Signal dispatcher

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L2 |
| Depends on | M1.2, M1.3 |
| Decisions needed | None before the session starts. If the gate fails in L2, recelilious decides on the fallback of C-0012 section 3. |
| Size | L |
| Branch | `feat/m2-2-signal-dispatcher` |
| Design documents | `docs/design/signals.md` (new). Reads `docs/design/native-host.md` and `docs/design/interop.md` (M1.2) and `docs/design/ios-app-head.md` (M1.3). |

**Goal.** Implement the single signal dispatcher of C-0005 section 4 in the native host. It owns the six fault signals, sends guest faults to the guest path and every other fault to the runtime's saved handler, offers the registrations that later stages need, and is checked in test builds. Turn off Mono's crash chaining, and give the device test flavor a stress harness for the four-hour gate.

**Scope.**

In:

- Installation in `pp_init`, after the runtime has started and before any Wine thread exists, for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT (C-0005 section 4), with `SA_SIGINFO` and an alternate signal stack, saving the runtime's previous action for each (`avalonia_ui_layer.md` section 3.3). Apple delivers SIGBUS for a null dereference (section 2.2), so SIGSEGV and SIGBUS route alike.
- Chaining: a fault outside the guest path calls the saved action with the original arguments, honoring a `SA_SIGINFO` handler, a plain handler, the default action and ignore.
- Routing (C-0005 section 4): the guest path for a thread with the guest or translator mark, or for an address in a registered JIT pool range or guest reservation. While the probe mode is on, a fault inside the pool goes to the JIT probe route (C-0006 section 3). Everything else goes to the runtime. The handler reads the marks, ranges, reservations and probe route without locks or allocation; writers serialize outside signal context and publish atomically, with fixed, documented capacities.
- The guest handler registration API: one handler that returns handled or declined, where a declined guest fault ends the app with a crash record. It is internal to the host and shaped so that the Wine bridge can expose it unchanged (C-0005 section 3); `paneport/wine_bridge.h` comes with M4.3.
- Crash records through M1.2's writer for faults that end the app. How the dispatcher tells a fault the runtime resolves, such as a managed null reference, from one that ends the app is to be confirmed in this stage.
- Mach helpers for later guest work: `thread_suspend`, `thread_get_state`, `thread_set_state` and `thread_resume` on ARM64 (C-0005 section 4). `SIGUSR1` and `SIGQUIT` are never used for thread control.
- The `mono_set_crash_chaining(FALSE)` binding in Paneport.Interop, called by Paneport.iOS at startup after the runtime starts and before `pp_init` (C-0005 section 4). Whether it resolved and returned is kept for the signal page and Diagnostics. Which library the import names is to be confirmed in this stage. The desktop head and the macOS tests never call it.
- The test-build installed check that each of the six signals still has the dispatcher's handler, run at the end of `pp_init` in test builds and on request; M4.3 runs it after `pp_session_start` (C-0005 section 4).
- The stress harness: test-build exports in `src/native/host/` with bindings in `src/Paneport.Interop/`, verdict logic in `src/Paneport.Core/`, and the signal gate page in `tests/device/`. It runs a managed null-reference loop; native threads marked as guest that fault on guard and read-only pages; unmarked native threads that fault inside a registered reservation; a test guest handler that counts each fault and skips the faulting instruction; a garbage-collection pressure thread; a heartbeat that records the longest gap; a four-hour timer that keeps the screen on; the foreground check; and the result screen with the verdict of L2 step 13.
- `docs/design/signals.md`, which also sets the hang threshold for the heartbeat gap that L2 and L10 use.

Out: the Wine fork's handler and the bridge table (M4.3); the JIT provider (M3.1); CoreCLR (M10.1).

**Read first.**

- C-0005 sections 1 to 4; C-0004 section 1; C-0006 sections 3 and 5; C-0010 sections 1 and 3; C-0011 sections 1 and 4; C-0012 sections 3 and 4; C-0001 section 6.
- `avalonia_ui_layer.md` sections 2.2, 3.3 and 4 (Mono's handlers and crash chaining, the dispatcher design, experiments E5 and E16).
- `docs/design/native-host.md`, `docs/design/interop.md` and `docs/design/ios-app-head.md`.

**Deliverables.**

- `src/native/host/signals/`, and the harness exports in `src/native/host/`, built only with `ios-device-test` and `macos-test`.
- `src/Paneport.Interop/`, `src/Paneport.iOS/`, `src/Paneport.Core/` and `tests/device/`: the modules above.
- `tests/native/` and `tests/Paneport.Core.Tests/`.
- `docs/design/signals.md` with its row in `docs/design/README.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S2.2.1 | Install, save and chain | `src/native/host/signals/` | CTest: with a stand-in runtime handler installed before `pp_init`, a fault on an unmarked thread reaches it exactly once with its original `siginfo`, for each of the six signals. |
| S2.2.2 | Routing registries | `src/native/host/signals/` | CTest under `tsan`: writers change ranges while threads fault; every fault takes the path its mark or address calls for; a pool fault goes to the probe only while the probe mode is on. |
| S2.2.3 | Guest handler registration API | `src/native/host/signals/` | CTest: the test handler sees only guest-path faults. A case expected to end by the signal declines a fault, and the next case finds its crash record. |
| S2.2.4 | Mach thread control helpers | `src/native/host/signals/` | CTest: a suspended test thread has one register changed and, once resumed, sees the new value; a finished thread gives an error. |
| S2.2.5 | Crash-chaining call and installed check | `src/Paneport.Interop/`, `src/Paneport.iOS/`, `src/native/host/signals/` | CTest: the check passes after `pp_init`, and fails naming the signal when a test replaces a handler. The binding builds in the `dotnet` job; the call is checked on the device. |
| S2.2.6 | Stress harness and screen | `src/native/host/` (test builds), `src/Paneport.Interop/`, `src/Paneport.Core/`, `tests/device/` | xUnit: on synthetic counters the verdict is PASS only when every criterion of L2 step 13 holds. CTest runs the native part for 60 seconds with the stand-in: every planted fault is handled and none is unexpected. |
| S2.2.7 | Signals design document | `docs/design/signals.md` | Review: routing, registries and limits, reservations, the probe route, declined faults and crash records, Mono, alternate stacks, the hang threshold, sanitizer settings, notes for M10.1 and sources. lychee passes. |

**Verification.** All of it runs in CI unless marked as a device check.

| Check | Passes when |
|---|---|
| `native` job: CTest with `asan-ubsan` and `tsan` | The cases of S2.2.1 to S2.2.6 pass with no sanitizer report. The sanitizer options the tests need, such as leaving the fault signals to the dispatcher, are set by the presets and recorded in `signals.md`. |
| `dotnet` job | The verdict tests pass, and Paneport.Interop builds with the new bindings. |
| `ios` job | Both flavors build; `check-framework.sh` shows the harness exports in the test build only. |
| Device check, optional, by recelilious | A 10-minute run on the signal page ends with PASS. It does not gate the merge; the pull request marks the device behavior "not yet verified on device". |

Scripts this stage creates: the CTest cases and the native harness runner in `tests/native/`, and the signal gate page.

**Done when.** The verification passes, `signals.md` is merged with the stage, recelilious has merged the branch, the status is Done and the session log is updated.

**Risks and fallbacks.**

- The interplay with Mono can only be checked on the device. Whether Mono's handler returns, resets the action or aborts on a fault it does not own decides how crash records are written; the CTest stand-in models the documented behavior.
- Darwin may allocate thread-local storage on first use, which is unsafe inside a handler on a thread that never set its mark; `signals.md` records a safe choice.
- Without an alternate signal stack, a stack overflow ends the app with no record.
- The sanitizers handle signals themselves. If a case cannot run under one of them, the session asks recelilious, because C-0011 section 1 requires both builds.
- An attached debugger intercepts faults, so device runs start from the home screen (L2).
- If the crash-chaining import does not resolve on the device, the gate's record criterion fails. If the gate fails, the proposed fallback is a Swift shell (C-0012 section 3); recelilious decides, with contract changes first.

**Hands over to.**

- L2: the signal gate page, with the record of its last run, and the startup check of step 11.
- M3.1 and L3: the JIT pool range registration, the probe route and its mode.
- M4.3: guest handler registration, thread marks, reservations, the Mach helpers and the installed check after `pp_session_start`.
- M6.3: guest reservations for the file-backed tier.
- M10.1: the dispatcher, the routing tests that must keep passing, the harness and `signals.md`.

**Notes from earlier stages.**

- M1.2 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-10): the crash record writer is `pp_crash_record_write`, declared in `src/native/host/crash_record.h` and alone in `crash_record_writer.c`, whose object a CTest test checks with `nm` against an allowlist of async-signal-safe calls (`tests/native/check_writer_calls.cmake`); a call that the dispatcher adds there goes on the list only when POSIX lists it as async-signal-safe. It is async-signal-safe; the dispatcher passes the signal, `si_code`, `si_addr`, the program counter from the context and the thread role, which `pp_host_thread_role()` gives as main, event thread or other. Guest and translator threads become new role values, added to the table of `docs/design/native-host.md` section 8 and to the reader of M1.3.
- M1.2 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-10): posting an event or a log line is not async-signal-safe, because waking the event thread may take a lock, so a signal handler never logs (`docs/design/native-host.md` section 5).
- M1.2 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-10): a CTest program runs one case per process through `tests/native/pp_check.h` and is registered with `paneport_native_test()` in `tests/native/CMakeLists.txt`. Test-build exports are `pp_test_` functions in `paneport/testing.h`, compiled from `src/native/host/test_exports.c` under `PANEPORT_TEST_BUILD`; `eng/mac/check-framework.sh` expects them in `ios-device-test` and refuses them in `ios-device`.
- M1.3 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-15): the startup is `CompositionRoot.Compose` in `src/Paneport.iOS`, on the main thread: log, storage, the crash record, Avalonia's platform, then `HostStartup.Start` with the version check and `pp_init`; the crash-chaining call joins it after the runtime starts and before any guest thread. `CrashRecordReader` and `CrashRecordStore` in Paneport.Core read the record at launch and show it on Diagnostics until dismissed, and the test flavor in `tests/device` embeds the `ios-device-test` host (`docs/design/ios-app-head.md` sections 3, 9 and 10).

**Session log.**

- **2026-11-17 (UTC), first session.** Pull request: [#27](https://github.com/recelilious/Paneport/pull/27). The session set the status on 2026-11-16, paused for usage pacing, and resumed after rebasing onto `main` at `4d883e6` (#25).
  - **Done.** S2.2.1 to S2.2.7, with the design in `docs/design/signals.md`.
    - The signal dispatcher in `src/native/host/signals/`: installed by `pp_init` after the crash record folder and before the event thread, with each signal's previous action saved and an alternate stack for the main thread; chaining with the original arguments, honoring a `SA_SIGINFO` handler, a plain handler with its mask, the default action and ignore; routing by thread mark, JIT pool range (by address or program counter), guest reservation and probe mode, with lock-free reads and fixed capacities of 1,024 marked threads, 64 pool ranges and 256 reservations; guest and probe handler registration shaped for the bridge of M4.3, whose replacement waits for faults still inside the old handler; crash records for a declined guest fault, the default action and a stack overflow, with the roles guest (3) and translator (4), which Diagnostics names; the Mach thread control helpers on arm64; and the installed check, at the end of `pp_init` in test builds and on request.
    - The brief's question of how the dispatcher tells a fault that the runtime resolves from one that ends the app: it hands every fault outside the guest path to the runtime. With crash chaining off, Mono chains a fault in native code, or on a thread it does not know, to a last-resort handler, which the host installs when its library is loaded and so before Mono saves the handlers it finds; that handler writes the record. A SIGILL, and a fault in managed code above 4 KiB, a stack overflow among them, end in Mono's crash path and `abort()` without chaining, so the dispatcher writes their record before it hands them on (corrected after the review of [#27](https://github.com/recelilious/Paneport/pull/27), from Mono's `release/10.0` sources). The coordinating session confirmed that this needs no contract change.
    - The brief's question of the library that the crash-chaining import names: `__Internal`, the main program, into which Mono is linked on the device. `check-app.sh` checks that both flavors' executables export `mono_set_crash_chaining`; whether the import resolves at run time is a device check.
    - Test-build exports for the installed check and the stress harness, so the interface is 1.2; their bindings, with the two structs in the layout conformance list; `MonoRuntime.TurnOffCrashChaining`, called by the iOS head before `pp_init`, with its outcome on Diagnostics; the verdict of L2 step 13 and the heartbeat in Paneport.Core, with the hang threshold of 2 seconds; and the signal gate page in `tests/device`, with runs of four hours and of ten minutes, null references on a background thread and on the main thread, garbage collection pressure, live counters and the result.
    - CTest programs for S2.2.1 to S2.2.6, whose death cases run in child processes; the `nm` check of the handler's calls beside the crash record writer's (`tests/native/check_signal_safe_calls.cmake`, renamed from `check_writer_calls.cmake`); the presets' sanitizer options, which leave the six signals to the host; and `portability-no-assembler` off in `.clang-tidy`, with its reason.
  - **Verification.** On the workstation: 486 tests of `tests/Paneport.Core.Tests` pass (27 new), `tests/Paneport.Interop.Tests` builds, and the format checks pass; in the workstation's Linux environment, with local stand-ins for the Darwin parts that were never committed, the signal cases that do not depend on Darwin passed under AddressSanitizer with UndefinedBehaviorSanitizer and under ThreadSanitizer, the 60-second harness included, and clang-tidy 22 reported nothing. In CI the `native` job passed: 57 CTest tests under `asan-ubsan` (69.7 s) and under `tsan` (110.3 s), with the 60-second harness in 63.3 s and 66.6 s, clang-tidy 23 with nothing to report, and 20 tests of `tests/Paneport.Interop.Tests`; `dotnet` and `checks` passed; and `ios` built both flavors, `check-framework.sh` found the four new test exports in the test build only, and `check-app.sh` found `mono_set_crash_chaining` exported from both executables, before signing, packaging and the scan passed too. These runs were on `d9db245`; the pull request records the run on its head.
  - **Found in CI.** The first run on macOS found three behaviors of Darwin that the Linux runs could not show. `exec` keeps `SA_SIGINFO` on a signal whose handler it reset to the default action, so the death cases' children, started with `posix_spawn`, had no last-resort handler: the dispatcher and the load-time check now tell the default action and ignore by the handler alone. The SIGTRAP of a breakpoint instruction carries the code of a sent signal, so the stand-in, which skipped only faults with an instruction's code, made the six-signal case time out: the stand-in now goes by the signal, and the dispatcher counts an ignored SIGILL or SIGTRAP as the default action. AddressSanitizer keeps locals on a stack of its own, so the stack overflow case takes the frame address. clang-tidy 23 asked for unsigned flag tests, trailing commas and no inline assembly. The `lychee` step of one `checks` run failed on HTTP/2 errors of GitHub for links that this branch does not change; the next run passed.
  - **Not yet verified on device.** Everything that needs Mono on the iPhone: that Mono, with crash chaining off, calls the last-resort handler for a fault it does not take; that the `__Internal` import resolves; how the garbage collector's stop of the world meets a thread inside the dispatcher on its alternate stack; whether the null-reference loop faults under full AOT; and the optional ten-minute run of the signal page, which does not gate the merge.
  - **Left.** recelilious reviews and merges #27.
  - **For later sessions.** Notes left in the briefs of L2, M3.1, M4.3, M6.3 and M10.1.
- **2026-11-17 (UTC), review fixes.** The coordinating session reviewed [#27](https://github.com/recelilious/Paneport/pull/27) (19 findings, 17 distinct, none refuted) and decided each one; this session fixed all of them on the same branch.
  - **Done.**
    - With crash chaining off, Mono ends every SIGILL, and a SIGSEGV or SIGBUS in managed code above its 4 KiB null-check limit, in its own crash path and `abort()` without chaining, so those faults left no record. The dispatcher now writes the record before it hands such a fault on, and the last-resort handler writes it again when Mono chains. Mono's `release/10.0` sources show no such fault that Mono resolves in a normal run on arm64; `MONO_DEBUG=collect-pagefault-stats` is the one known source of a stale record (`docs/design/signals.md` section 5).
    - A stack overflow on the runtime route goes to the runtime, as C-0005 section 4 says, with a record that names it; Mono's crash path needs a few KiB of the 256 KiB alternate stack, so no contract change is needed.
    - A fault that finds the crash record writer busy waits for the record in progress, at most 2 seconds. The dispatcher and the last-resort handler have `SA_NODEFER`, a fault inside the guest or the probe handler on a marked thread ends the app with a record, and the chain blocks the signal for a saved action without `SA_NODEFER`.
    - The tests run on the dispatcher's own alternate stacks (`use_sigaltstack=0`), with real stack overflows on the main thread and on a marked thread. The new stack cases found on macOS that the release of an alternate stack unmapped it without disabling it, so the next signal on that thread ended the process by SIGILL; the release now disables it first. A failed `pp_init` frees the main thread's stack.
    - The thread role and the stack bounds moved to `thread_role.c`, which the `nm` check reads with the handler; the harness's guest fault handler has an object and a check of its own.
    - Cases for routing by program counter and for the two ignore-branch fixes of `21d6679`; the harness's two structs follow `struct_size`; `check-app.sh` reads the whole export list; one signal gate page for the app's life; the criterion "Faults passed to the runtime" in step 13; both GC generations counted; the heartbeat stores the gap before the beat; the notes for M4.3, now in its own section with the limits of the Mach helpers, and for M6.3.
  - **Verification.** On the workstation: 488 tests of `tests/Paneport.Core.Tests` pass, and the format checks pass; in the workstation's Linux environment, with local stand-ins for the Darwin parts that were never committed, every case that does not depend on Darwin passed under both sanitizers, and a mutation that undid each code fix made its new case fail. In CI on macOS, the runs during the round confirmed the new cases one by one, and found the stack release bug and two clang-tidy 23 findings, all fixed; the pull request records the run on the head.
  - **Without a test that fails without the fix.** The single signal gate page and the GC count, code of the device test flavor, which only the `ios` job builds; the `check-app.sh` change, whose old pipe failed once enough symbols followed the match, which only a stub `nm` planted in the `ios` job could test; the documentation items. The heartbeat's write order, also listed here at first, got a stress test in the fix check.
  - **Not yet verified on device.** Whether Mono, with crash chaining off, does what its sources say: it chains a fault in native code to the last-resort handler, and ends a SIGILL and a managed fault above 4 KiB in its crash path after the dispatcher's record. Whether the `__Internal` import resolves. Whether the null-reference loop faults under full AOT, which the sources say it does and the new criterion checks. How the garbage collector's stop of the world meets a thread on the alternate stack: SGen does not scan a stopped thread whose saved stack pointer lies outside its stack, which under hybrid suspend matters only for a thread stopped preemptively inside a handler. The optional ten-minute run of the signal page.
  - **Left.** The coordinating session reviews the fixes, and recelilious merges [#27](https://github.com/recelilious/Paneport/pull/27).
  - **For later sessions.** Notes moved to M4.3's own section and corrected for M6.3; step 13 gained its new criterion.
- **2026-11-17 (UTC), fix check.** The coordinating session checked the review fixes of [#27](https://github.com/recelilious/Paneport/pull/27) (24 of 27 items fixed, 3 partly, 13 new findings, all low) and decided 14 items; this session fixed them on the same branch.
  - **Done.**
    - The `nm` check reads the handler's group and the crash record writer a second time, on the objects of the shipped build, so that the shipped builds' main-thread test is read too.
    - CTest reports the two cases that skip under ThreadSanitizer as skipped. C-0011 section 1 asks for both builds, so the coordinating session put the exclusion to recelilious, as this brief's risks say, and recelilious accepted it on 2026-11-18: the two cases run only under `asan-ubsan`.
    - `first_page_fault_needs_no_record` pins Mono's 4 KiB limit with addresses written out, the stuck writer's wait must end within 8 seconds, and the harness's managed loop faults in the first page, as the device's null references do.
    - A stress test of the heartbeat's write order, which failed in six runs of six with the old order.
    - The signal gate page's view follows the page only while it is shown, so the views of earlier openings are not kept alive.
    - Corrected in `docs/design/signals.md`: when Mono chains to the last-resort handler, the signal stays blocked (section 3); Darwin on arm64 gives a sent SIGSEGV, SIGBUS or SIGILL a fault code and a stale fault address (section 3); the gate shows the import and the null references, not Mono's chaining or its crash path (section 5). The READMEs list the singletons that the review round added.
    - The commits of the review round carry their `Stage: M2.2` line, by a rewrite of their messages only, and a body line of 73 characters was rewrapped.
  - **Verification.** On the workstation: 489 tests of `tests/Paneport.Core.Tests` pass, and the format checks pass. In the workstation's Linux environment, the signal cases that do not depend on Darwin passed under both sanitizers, and mutations confirmed the new checks: a limit of 16 KiB, or `>=` in place of `>`, fails the first-page case; a wait of 10 seconds fails the stuck writer's case; an unsafe call in the shipped branch of the main-thread test fails only the new `nm` check; and the harness passes with the record-first branch replaced by a SIGKILL. The pull request records the CI run on the head.
  - **Without a test that fails without the fix.** The signal gate page's view, code of the device test flavor; the documentation items.
  - **Left.** recelilious merges [#27](https://github.com/recelilious/Paneport/pull/27). recelilious accepted the ThreadSanitizer exclusion on 2026-11-18: the two cases of a fault inside a handler run only under `asan-ubsan`, and CTest reports them as skipped under `tsan`.
  - **For later sessions.** Notes left in this brief's L2 section, which proposes a device check of Mono's chaining and crash path; in M3.1's, on a fault inside the probe handler and the routing of its `brk`; in M4.3's, never to send SIGSEGV, SIGBUS or SIGILL to a guest thread; and in M10.1's, on the record written before the runtime's crash path.
- **2026-11-17 (UTC), docs after the fix check.** The three open points of the fix check are documented, as the coordinating session decided, with no change of behavior: `docs/design/signals.md` section 7 names the cause of the macOS stack bug, the `sigaltstack` of Apple's C library, which refuses a new stack smaller than `MINSIGSTKSZ`, a disabling one included; section 3 says that the record left after two faults may describe the second, and that one fault can wait twice, up to about 4 seconds; the comments of `write_record` and of the stack release say the same.
- **2026-11-21 (UTC), flaky test fix after the merge.** Pull request: [#31](https://github.com/recelilious/Paneport/pull/31). The first attempt of CI push run 44518213133, on a commit of #30 that touches no native code, failed `test_thread_control.ended_thread_fails` under ThreadSanitizer: `thread_suspend` on the port of a thread just joined returned `MIG_SERVER_DIED`, -308, which the helpers reported as `PP_E_SYSTEM`.
  - **Done.** Apple's sources confirmed the cause (`docs/design/signals.md` sections 8 and 14): the kernel destroys a thread's port when it frees the thread, which can be after `pthread_join` returns, and a request that finds its port dead after its copyin is destroyed unanswered, which MIG's stub reports as `MIG_SERVER_DIED`. The helpers now count it as an ended thread. The sources also showed that `pthread_join` can return while the thread is still in libpthread, so a call right after it can succeed; `ended_thread_fails` now resumes such a thread and calls until the port has died, in 500 rounds, then checks each call on the dead name. `destroyed_request_fails_as_ended` gives each call that sends a request `MIG_SERVER_DIED`, through a port whose server thread destroys every request, and fails without the fix.
  - **Verification.** On the workstation: clang-format and the personal-data check. In CI, a throwaway branch ran the cases verbosely with 2,000 rounds, three times per preset: a call met the port's death in 73 to 164 rounds under `asan-ubsan` and in 20 to 56 under `tsan`, a call found the thread still running after the join 1 to 3 times, and no other result appeared, so at 500 rounds nearly every CI run meets the race. The pull request records the CI run on the head.
  - **Left.** The coordinating session reviews [#31](https://github.com/recelilious/Paneport/pull/31), and recelilious merges it.
- **2026-11-21 (UTC), review fixes of #31.** The coordinating session's review of [#31](https://github.com/recelilious/Paneport/pull/31) confirmed the cause and the mapping. It found that `destroyed_request_fails_as_ended` works only with System Integrity Protection disabled (R31V1), that `ended_thread_fails` drove only `suspend` through the teardown (R31D1), that a wrong result did not name its call (R31D2), and that an extra request would hang the destroying server's case until CTest's timeout (R31D3). It also found that `thread_control.h` gave close's results wrongly, which predates #31.
  - **Done.** MIG's stubs send their requests as kernel-object calls, which XNU lets reach a port that is not a kernel object only with SIP disabled; elsewhere a fatal guard ends the process by SIGKILL. `destroyed_request_fails_as_ended` therefore makes one such call in a child process first. Where the kernel ends the child, the case reports itself skipped, but with `PANEPORT_EXPECT_SIP_DISABLED=1`, which the `native` job now sets, it fails, so that an image with SIP enabled is noticed. Its server destroys requests until a stop request, and the case checks one request per call. `ended_thread_fails` follows each suspend that fails with `get_state`, `set_state` and `resume`, in an order that turns with each round, and counts each call's results. Every check names its call and prints the helper's message. `thread_control.h` says that close can return `PP_E_INVALID_ARGUMENT`, and `signals.md` sections 10 and 14 record the SIP rule and its sources. Main, with #30, was merged into the branch.
  - **Verification.** On the workstation: clang-format, clang-tidy 22 on a Linux copy, and the personal-data and toolchain checks. A Linux stand-in of the Mach calls, which was never committed, ran the head's test and the new one under both sanitizers:
    - With a kernel that ends a kernel-object call to a port of the test's own, the head's case died by SIGKILL. CTest reported the new one as skipped, and with `PANEPORT_EXPECT_SIP_DISABLED=1` it failed, naming the setting.
    - A suspend that retried once on `MIG_SERVER_DIED` hung the head's case until the 30-second limit. It failed the new one at once, naming `pp_thread_control_suspend`.
    - `KERN_INVALID_NAME` on the dead name failed both, but only the new one named `pp_thread_control_get_state`.
    - A wrong mapping was planted in each helper at `KERN_TERMINATED`, `KERN_INVALID_ARGUMENT` and `MIG_SERVER_DIED`. It failed the new `ended_thread_fails` for every helper and step, in 2 to 5 of 5 runs. The head's case missed every plant in `get_state` and `set_state`.
    - The pull request records the CI runs on the head, and a throwaway branch that ran the planted paths on macOS.
  - **Left.** The coordinating session checks the fixes, and recelilious merges [#31](https://github.com/recelilious/Paneport/pull/31).
- **2026-12-03 (UTC), the gate's managed faults.** Pull request: [#60](https://github.com/recelilious/Paneport/pull/60). L1's ten-minute run on the device, reported on 2026-11-30 (L1's record is on the branch of [#24](https://github.com/recelilious/Paneport/pull/24)), failed the signal gate on "Faults passed to the runtime": 0 passed, 33,858,624 thrown. Every other criterion held. The entry of 2026-11-17 on the review fixes expected from the sources that the null-reference loop faults under full AOT; that expectation is superseded.
  - **Cause.** The iOS SDK compiles a Release build for the device through LLVM, and there Mono compares references with null in code, so the loop threw without a fault (`docs/design/signals.md` section 5).
  - **Done.** `ManagedFault.ReadThroughNull` in Paneport.Interop loads 4 bytes at a small offset from null. The gate makes one such read beside each exception of the loop, on the loop's thread and on the main thread, and counts the reads made and caught; the loop and its counts stay as they were. "Faults passed to the runtime" still needs as many faults as exceptions thrown, and now also as many as reads made, and the new criterion "Reads through a null pointer" needs every read caught. Both additions only make the verdict stricter. Steps 12 and 13 and sections 5, 9, 10, 13 and 14 of `signals.md` say so. Main, with #53, was merged into the branch.
  - **Verification.** On the workstation: 566 tests of `tests/Paneport.Core.Tests` pass, and the format and personal-data checks pass. On a throwaway CI branch, the compiler's arguments and the machine code of a device build show the cause and the read's load, and on macOS under Mono's JIT every read went through the dispatcher to Mono and came back as an exception (`signals.md` section 13). CI has no permanent check of the machine code; the gate's live counters would show a read that no longer faults within seconds. The pull request records the CI run on the head.
  - **Review.** The one review found one medium, this missing entry, and two lows, on wording in `signals.md` and in the remark on `ManagedFault`; all three are fixed.
  - **Not yet verified on device.** That `ReadThroughNull` faults in the LLVM-compiled code, and that Mono throws its exception to the caller's `catch`.
  - **Left.** The coordinating session merges [#60](https://github.com/recelilious/Paneport/pull/60). recelilious reruns L1's step 13 and then the four-hour gate on the device test package of its run.
- **2026-12-03 (UTC), the record of a signal gate run.** Branch `fix/signal-gate-result`. The page kept its result only in memory, so it was lost when iOS ended the app after a run, and nothing said how far a run came that the app did not survive.
  - **Done.** `SignalGateRecord`, `SignalGateRecordReading` and `SignalGateRecordStore` in Paneport.Core write and read one text record in `Library/Caches/Paneport/`, at the start of a run, once a minute and at its end, replaced atomically and off the UI thread. The page shows the record of an earlier launch until a run starts. The criteria, the thresholds and the run itself are unchanged; the texts of the counters and of the result moved from the page to Paneport.Core with their wording. The simulator walk opens the page with and without a record. Step 13, the notes for the integration session and sections 9 and 10 of `signals.md` say so.
  - **Verification.** On the workstation: the build of `eng/ci.slnf` without a warning, the tests of `tests/Paneport.Core.Tests` and `tests/Paneport.UI.Tests`, and the format check. The page, its run and the walk also compile against stand-ins of the iOS types, which were never committed. The pull request records the CI run on the head.
  - **Not yet verified on device.** That the record outlives an app that iOS ended, and that the writes leave the longest heartbeat gap as it was.
  - **Review.** The one review found six lows. Five are fixed: the write at the end has a background task, the sentence for a record without an end names no cause, the walk marks its planted record and only logs a failed delete, a record that is gone leaves the page, and the order test checks that a write starts after the one before it ended. Known limits: no size limit for the file that is read, no test for a stale temporary file and none for a culture other than the invariant one.
  - **Left.** The coordinating session merges the pull request.

## M2.3 SteamKit2 on the device

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L2 |
| Depends on | M1.3, M0.3. It merges only after S9.1.1, the notices generator of the [L9 brief](L9-first-release.md), is merged: recelilious brought S9.1.1 forward on 2026-11-17 so that the public artifacts of the `ios` job carry the notices of what they ship. |
| Decisions needed | A C-0003 change that registers SteamKit2's dependencies without a register row, such as ZstdSharp.Port (`avalonia_ui_layer.md` section 2.3), approved before they are added. D13, the QR code route for S2.3.10: a library registered through a C-0003 change or a small encoder of our own, decided by recelilious before S2.3.10 starts. recelilious uses an account and a test app of their own for the desktop run; neither is named in the repository. |
| Size | L |
| Branch | `feat/m2-3-steamkit2-device` |
| Design documents | `docs/design/steam-service.md` (new). Reads `docs/design/app-shell.md` (M0.3) and `docs/design/ios-app-head.md` (M1.3). |

**Goal.** Build the Steam service of C-0007 sections 2 to 4 in Paneport.Steam on SteamKit2, with every step the SteamKit2 gate needs: the connection; sign-in by approval, by code and by QR code; the token in the keychain; licenses; app information; depot keys; manifest request codes; a manifest; and verified chunks. Prove it on Windows with fakes and a desktop run, and give the device test flavor the page that L2 runs in a Release build on Mono with full AOT.

**Scope.**

In:

- SteamKit2 through `Directory.Packages.props` with lock files and protobuf-net pinned explicitly (`avalonia_ui_layer.md` section 3.4), behind small internal interfaces for the connection, authentication, apps and content, so that the state machines run against fakes (C-0011 section 1).
- The connection: SteamKit2's client and callback loop on a managed worker thread (C-0004 section 1); connect, reconnect with backoff, retry on another server when asked, and sign off on request. On return to the foreground it logs on again with the stored token, because iOS may close a suspended app's sockets (`avalonia_ui_layer.md` section 2.3).
- Sign-in (C-0007 section 3): the account name and password confirmed in the Steam mobile app by default, a Steam Guard code from the authenticator or email as the fallback, and QR sign-in that redraws when its challenge changes, with cancellation and clear errors. The password is cleared after use and never stored or logged. The device friendly name is fixed text, never the phone's name.
- A refresh token for the platform type that Valve's client accepts (C-0007 section 3). SteamKit2's default is SteamClient (`avalonia_ui_layer.md` section 2.3); that Valve's client accepts it is to be confirmed in this stage, and M8.2 confirms it in use. The token and the account name go into M1.3's keychain token store on iOS and stay in memory on the desktop head. The token is dropped on logon results that mean it is invalid and deleted at sign-out; no other sign-in value is kept.
- Licenses, app information with the Windows depots and their sizes, depot keys, manifest request codes, content servers, the manifest, and chunks, each checked against its manifest entry before use (C-0007 section 4) with SteamKit2's public chunk processing (`avalonia_ui_layer.md` section 2.3). Test downloads go to a test folder under `Library/Application Support/Paneport/downloads/` (C-0004 section 4), which the page deletes.
- iOS networking as the research recommends: a `SocketsHttpHandler` client for the WebSocket connection, or TCP only, because the default iOS handler cannot upgrade to WebSocket, and a separate client for content (`avalonia_ui_layer.md` sections 2.3 and 3.4, experiment E11). The page reports the transport and any permission prompt.
- AOT: Release on Mono with full AOT and the interpreter off first (C-0009 section 3). If a step fails, the smallest assembly list that makes it pass, such as `-all,protobuf-net`, goes into `eng/toolchain.json`. SteamKit2, protobuf-net and protobuf-net.Core are rooted for trimming if the device needs it (experiment E10). Suppressions stay in Paneport.Steam (C-0010 section 2). The warnings from inside protobuf-net and protobuf-net.Core are excused by the allow list under `eng/trimming/` that recelilious approved on 2026-11-21 and 2026-11-23 ([repository-checks.md](../repository-checks.md) section 7).
- The Steam page: its view model in Paneport.Core and its view in Paneport.UI, opened only from the test flavor's developer menu and from a developer entry in Paneport.Desktop, so that the desktop head can sign in on Windows. It shows what L2 steps 16 to 28 name, and never a token, key, code or Steam ID.
- Logs never hold a password, token, depot key, manifest request code, Steam ID or account name (C-0004 section 4, C-0010 section 2). SteamKit2's own debug output stays off unless it passes the same filter.
- DepotDownloader's source is never opened; the research summary serves only for observable behavior (C-0007 section 2).
- `docs/design/steam-service.md`: the flows, the platform type, the token handling, networking, threading, the interpreter setting, and what M7.1 extends.

Out: the library manager, downloads, resume and background work (M7.1); classification and launch (M7.2); the token hand-off to the Dock host (M8.2); the sign-in pages for users (M7.1).

**Read first.**

- C-0007 sections 1 to 4; C-0003 sections 3, 5 and 6; C-0004 sections 1, 2 and 4; C-0009 section 3; C-0010 section 2; C-0011 sections 1 and 2; C-0012 sections 3 and 4; C-0001 section 6.
- `avalonia_ui_layer.md` sections 2.3, 3.4 and 4 (SteamKit2, authentication, PICS, content, iOS networking, experiments E10, E11 and E14); `steam_integration.md` (sign-in confirmation).
- `docs/design/app-shell.md` and `docs/design/ios-app-head.md`.

**Deliverables.**

- `src/Paneport.Steam/`, `src/Paneport.iOS/`, `src/Paneport.Core/`, `src/Paneport.UI/`, `src/Paneport.Desktop/` and `tests/device/`: the modules above.
- `tests/Paneport.Steam.Tests/` and `tests/Paneport.UI.Tests/`.
- `Directory.Packages.props`, the lock files, `eng/toolchain.json` and `eng/license-map.json`.
- `docs/design/steam-service.md` with its row in `docs/design/README.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S2.3.1 | Connection, with SteamKit2 and its registered dependencies | `src/Paneport.Steam/` | xUnit with a fake connection: it reconnects after a drop, honors a sign-off request, logs on with the token after a foreground return, and stops retrying at the documented limit. |
| S2.3.2 | Sign-in flows | `src/Paneport.Steam/` | xUnit with a fake authentication service: each flow reaches Logged on; a wrong code asks again; a declined approval falls back to a code; a QR challenge change updates the code; the password is cleared after use. |
| S2.3.3 | Token store integration | `src/Paneport.Steam/`, `src/Paneport.Desktop/` | xUnit with a fake store: the token is stored, reused, dropped on each invalid-token result and deleted at sign-out, and nothing else is kept. |
| S2.3.4 | Licenses and app information | `src/Paneport.Steam/` | xUnit on synthetic data: the Windows depots and their sizes are found, and missing sections are reported, not thrown. |
| S2.3.5 | Depot key, manifest request code and manifest | `src/Paneport.Steam/` | xUnit: a missing key or a code of 0 gives "not granted"; a synthetic manifest gives the right file count, chunk count and size. |
| S2.3.6 | Chunk download and verification | `src/Paneport.Steam/` | xUnit: a chunk that does not match its manifest entry is rejected and never written; a matching synthetic chunk passes. How the test builds one is to be confirmed in this stage. |
| S2.3.7 | iOS networking | `src/Paneport.Steam/`, `src/Paneport.iOS/` | The `ios` job builds it. As a device check, the page reports the transport and any prompt. |
| S2.3.8 | AOT and interpreter measurement | `eng/toolchain.json`, `src/Paneport.iOS/` | Device check by recelilious on a Release build: every step passes with the interpreter off, or the smallest list that makes them pass is recorded. |
| S2.3.9 | Developer test screen | view model in `src/Paneport.Core/`, view in `src/Paneport.UI/`, entries in `tests/device/` and `src/Paneport.Desktop/` | Headless UI test with a fake service: the expected state of each of L2 steps 16 to 28 shows, and no token, key or code appears. The states that only a step's fallback reaches, such as a code after an approval wait, a failed resume or missing app information, are left to the device check. |
| S2.3.10 | QR code rendering | `src/Paneport.UI/`, plus `src/Paneport.Core/` for an encoder of our own | Headless UI test: the code is drawn and redrawn on a challenge change. An encoder of our own also matches a worked example of the QR code standard; which one is to be confirmed in this stage. |
| S2.3.11 | Secret-free logging | `src/Paneport.Steam/` | xUnit: a full fake run through a capturing logger shows no password, token, depot key, manifest request code, Steam ID or account name. |
| S2.3.12 | Steam service design document | `docs/design/steam-service.md` | Review: the flows, platform type and device name, tokens, networking, threading, AOT and trimming, tests and sources, and that DepotDownloader's source was not read (C-0007 section 2). lychee passes. |

**Verification.**

| Check | Passes when |
|---|---|
| `dotnet` job | The tests of S2.3.1 to S2.3.6 and S2.3.9 to S2.3.11 pass on Windows and Ubuntu, with no connection to Steam and only synthetic inputs (C-0011 section 1). The trimmed publish shows no warning from our code and only allowed suppressions, each justified (C-0010 section 2). |
| `checks` job | After the C-0003 change, the license checker accepts SteamKit2 and its dependencies; the personal-data check finds nothing in `tests/`. |
| `ios` job | Both flavors build in Release with full AOT and the interpreter setting from `eng/toolchain.json`, and their bundles hold the notices of S9.1.1, SteamKit2 and its dependencies included. |
| Desktop run, manual, by recelilious on Windows | With `dotnet run --project src/Paneport.Desktop`, Developer opens the Steam gate page, which signs in by approval, reads the licenses and app information, gets a depot key and a manifest request code, and downloads a manifest and 10 chunks, none rejected: "10 verified, 0 rejected, 0 failed of 10". Token kept reads "in memory only, for this run" (C-0007 section 3). |
| Device check, by recelilious (S2.3.8) | A Release build of the test flavor runs every step on the iPhone; the interpreter setting it needed goes into `eng/toolchain.json` and `steam-service.md`. |

Scripts this stage creates: `eng/mac/make-source-archives.sh` (C-0003 1.8, C-0009 1.2), besides its tests. The full gate run is L2 steps 16 to 28.

**Done when.** The verification passes, `steam-service.md` is merged with the stage, the C-0003 change was accepted before the packages were added, recelilious has merged the branch, the status is Done and the session log is updated.

**Risks and fallbacks.**

- No public report shows SteamKit2 on an iOS device (`avalonia_ui_layer.md` section 2.3). protobuf-net's reflection may fail under full AOT, and trimming can break its deserialization without an error (section 3.4). The interpreter list and the trimming roots are the planned answers, checked on the device.
- The WebSocket path may fail or bring up the Local Network prompt (E11); TCP only is the alternative.
- Repeated sign-ins may bring Steam Guard checks or new-device notices to the account (E14), so tests use fakes and only recelilious signs in, as rarely as possible. Token renewal reportedly works for one platform type only (E14).
- SteamKit2 is LGPL-2.1-only and compiled statically by AOT; the public source of this repository satisfies relinking (C-0003 section 3).
- If the gate fails, the proposed fallback is a Steam protocol client of our own (C-0012 section 3, C-0007 section 2); recelilious decides.

**Hands over to.**

- L2: the Steam page for steps 16 to 28.
- M7.1: the sign-in service and its flows, the token handling, the platform type, the interpreter setting, the QR rendering, the networking setup and chunk verification.
- M8.2: a refresh token that Valve's client can use, and the sign-off and reconnect calls around a Dock session (C-0007 section 4).
- M9.1: SteamKit2 and its dependencies for the notices, which the `ios` job already generates through S9.1.1.
- M10.2: the WebSocket setup, the interpreter list and the suppressions, which change on .NET 11.

**Notes from earlier stages.**

- M0.3 ([L0 brief](L0-foundation.md), session log of 2026-10-30): `docs/design/app-shell.md` section 10 asks this stage whether the managed side keeps the refresh token as bytes that it can clear.
- M1.3 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-15): `ITokenStore` keeps a `SavedSignIn`, the account name with the refresh token as a `Secret`; on the device `SecureTokenStore` keeps it as one keychain item, service `Paneport`, account `steam-sign-in`, a JSON document with a version, and removes an unreadable one. The settings file is `FileSettingsStore`, and the developer menu of `tests/device` takes the gate's pages (`docs/design/ios-app-head.md` sections 5 and 10).
- S9.1.1 ([L9 brief](L9-first-release.md), M9.1 session log of 2026-11-19): the `ios` job's notices step maps the main executable to the component of every package in the app's lock file, so SteamKit2 and each dependency need a row of `eng/license-map.json` and texts in `components` of `eng/release/bundle-components.json`, and their assemblies and ahead-of-time data at the bundle's root need rules there, or the job warns. A missing text fails the job, and so does a component under LGPL-2.1 or Apache-2.0 whose texts hold only a notice and not the license's full terms. Corrected after the review of #30: SteamKit2 4.0.0-beta.2 ships `license.txt`, which is a 15-line LGPL notice and not the LGPL-2.1 text, and `3rd party.txt`, so its texts need the LGPL-2.1 text besides them: `{ "repository": "external/Paneport-wine/COPYING.LIB" }`, the text at the commit that this repository records, which the `ios` job fetches before the notices step. protobuf-net and protobuf-net.Core 3.4.40 declare Apache-2.0 and ship neither a license file nor a NOTICE file, and their description's copyright is only a pointer: they need the Apache-2.0 terms and the copyright notice of upstream's `Licence.txt` at `3aa672e`, both as pinned downloads, which recelilious decided on 2026-11-19 for texts that no package ships, with the mapping's `upstream` source (`docs/design/release-engineering.md` sections 1, 4 and 10). ZstdSharp.Port declares MIT with the porter's copyright line, from which the generator builds a text, but it is a port of zstd, under BSD-3-Clause or GPL-2.0; whether zstd's notice must ship is for this stage's register change.

**Session log.**

- 2026-11-21 (first session). C-0003 1.7, which registers ZstdSharp and the QR code generator and names protobuf-net.Core and the LZMA SDK part of SteamKit2, was proposed and accepted by recelilious the same day, with decision D13 (Net.Codecrete.QrCodeGenerator) and the download of six packages; it waits in #32 on #29's branch. Built on the stage branch, PR #33: the state machines of the session, the sign-in flows, the saved sign-in, the gate's steps, chunk verification and the log filter behind internal ports, with fakes and tests (S2.3.1 to S2.3.6, S2.3.11); SteamKit2 4.0.0-Beta.2 with its adapters, the factory, SocketsHttpHandler for every HTTP client and the installation's machine identity (S2.3.1, S2.3.7); the gate page's view model and view with the QR code control (S2.3.9, S2.3.10); the desktop head's Developer section and the device test flavor's Steam gate entry with the app's foreground returns; and [steam-service.md](../steam-service.md) (S2.3.12). recelilious approved an allow list for the trimming warnings of protobuf-net and protobuf-net.Core, which failed the trimmed test app and the iOS build. `eng/trimming/` excuses every warning that the two assemblies give when they are kept whole, as on iOS, in 127 entries by code and method ([repository-checks.md](../repository-checks.md) section 7). The first `ios` run with the list failed on two causes that the trimmed test app does not show, both now fixed. .NET for iOS removes every instance of `ObsoleteAttribute` and of five descriptive attributes of an assembly, which protobuf-net's Reflection.Emit code refers to: two IL2045 entries, which the approval covers. And .NET for iOS sets `PublishTrimmed` only in a target, so the SDK's default that turns off the runtime's switch for `DefaultValueAttribute` never applied, and SteamKit2's 64-bit defaults brought IL2026 inside System.Private.CoreLib; `AppHead.props` now turns the switch off ([ios-app-head.md](../ios-app-head.md) section 12). After #30 merged, the branch was rebased onto `main`, and `eng/release/bundle-components.json` got the texts and file rules of SteamKit2, protobuf-net, ZstdSharp and the QR code generator ([release-engineering.md](../release-engineering.md) section 4). Left: recelilious's decision on the LGPL source offer for SteamKit2; the desktop run and the device check (S2.3.8) by recelilious. Notes for M7.1 and M8.2 are in their briefs. The next session starts from steam-service.md section 15 and the pull request's body.
- 2026-11-22. recelilious decided how the app offers SteamKit2's source. Releases and the public artifacts of the `ios` job will carry its exact corresponding source, which CI makes from a pinned upstream commit. That needs a change of C-0003 and C-0009, which waits for recelilious's review, and then a CI step. The first `ios` run with both trimming fixes built the main app. The device test flavor failed in the native link instead, on DiskArbitration: SteamKit2's machine-information provider for macOS names that framework, which iOS lacks, and the trimmer keeps the provider. `AppHead.props` now drops the framework from the link ([ios-app-head.md](../ios-app-head.md) section 12). A push run's Ubuntu job failed `ADeclinedApprovalFallsBackToACode` once. The fake authenticator offered its approval only after the flow showed the wait, so a test could answer before the approval existed. It now offers the approval when the session begins, as Steam does. Left: the CI step for SteamKit2's source, then the desktop run and the device check (S2.3.8) by recelilious.
- 2026-11-23. recelilious accepted C-0003 1.8 and C-0009 1.2 as drafted (#34). The `ios` job now makes the archive of SteamKit2's exact corresponding source with `eng/mac/make-source-archives.sh`. The script checks the pin in `eng/release/bundle-components.json` against the restored package's nuspec and against the release tag 4.0.0-Beta.2. It archives the library, its generators and definitions, and the files of the submodule `Resources/Protobufs` with `git archive`, and the job uploads the archive beside the apps. The notices name the commit and say where the archive is ([release-engineering.md](../release-engineering.md) sections 1, 5 and 6). The `release` workflow of M9.1 attaches it (L9 brief, notes for M9.1). Left: the desktop run and the device check (S2.3.8) by recelilious.
- 2026-11-23 (fix round 1 of #33). An independent review of #33 (three checkers, three skeptics) found 78 of 106 claims to hold, 25 to hold in part and 2 not to hold, and found defects; this round fixes every one that a skeptic confirmed or found, each with a test that fails without its fix where a test can show it. The Steam password box is now a secure text field on iOS, which steps 17 and 19 check. The session's reconnect limit also holds for connections that drop before the logon's answer and for logoffs by Steam; a sign-out just after a logon can no longer leave the token in the store; a dropped connection during the approval wait falls back to a code on a new connection; chunks are downloaded and processed apart, which also makes a flaky chunk test deterministic; and each logon sends a login ID instead of the device's private IP address. Step 20 now copies the summary before the relaunch of step 21, which clears the sign-in times. recelilious excused the two IL2045 entries of `eng/trimming/` ("Excuse both", 2026-11-23), and kept the `steam-machine-identity` keychain item across sign-outs ("Keep it"), for which a clarification of C-0007 follows before this stage merges. The source archive now holds what SteamKit2's generators need to build, and each of its files exactly as the pinned commit stores it.
- 2026-11-24. Rebased onto main at `078bbfa`, after #42, which keeps every view template from matching null. The gate page needs that rule: its depot box looks up a template for null when the page first shows, and a probe on the workstation showed that the developer views' templates before #42 would have ended the test flavor there, at step 16. The page joined #42's test of the templates of every page. SteamKit2's generators, SteamLanguageParser and ProtobufGen, built with 0 warnings from the source archive of the `ios` job; the library's own build needs packages that are not on the workstation and was not run.
- 2026-11-26. recelilious accepted C-0007 1.2 (#50), whose section 3 names the installation's identity in the keychain. Rebased onto main at `bb29223`, after #39, #49 and #50, with one conflict: both sides added a row to `docs/design/README.md`. For the device test package that recelilious asked for, steps 16 to 28 and the desktop run now quote the gate page word for word, as its sources give it. Step 25 says what to do when a manifest has fewer than 10 chunks, since the page downloads at most 10, and step 27 has the tester tick the page's box for a system permission prompt, which the summary reports.
- 2026-11-27 (fix round 2 of #33). The fix check of round 1 (three checkers, three skeptics) found no high finding and two mediums; this round fixes them and every low, each code fix with a test that fails without it. A sign-in cancelled before its save could still write when the store's gate reached it after the cancel, which made a test fail in about one run in ten under load; the save now checks the cancel once it holds the gate, and the test's steps end cancelled with no write in 300 of 300 runs. A drop that SteamKit2 sees between two polls, a code submitted after a drop and a begin without a connection now end in `NoConnection` like a drop during a poll, so the approval falls back to a code, and QR and a code end with plain words; a job that Steam fails while connected says that Steam could not complete the sign-in, and a sign-out no longer waits for a pending poll. The session trusts a connection only while the client still has it and logs on only on a live one, so a code round right after a drop waits for the new connection, and the gate steps say in plain words when the connection ended. SteamKit2 tasks that a cancel leaves behind are observed, and the chunk download's buffer is its own. The 2026-11-23 entry says that a dropped connection during the approval wait falls back to a code; that held then only for a drop that cancels a pending poll, and since this round it holds for each drop that `steam-service.md` section 15 names. The log filter counts each value's registrations, and the attempt, the token store and the gate's steps each take theirs out when they drop a value, so the saved sign-in leaves the filter at sign-out. A sign-in that replaces one waiting to reconnect connects after the wait, and a chunked body that overruns SteamKit2's buffer is a download failure too, while what no server causes still fails the step with its type. The source archive keeps files in the encoding that the commit stores, and each guard of its self-test fails a planted case. Steps 17 to 27 now say what the page shows and what to record: asterisks in the password box, a third-party keyboard as the device's check of the secure field, the Passwords bar, a code after an approval that did not come, the forms of a depot without a public manifest or a size, the page's own choice of depot, one more relaunch when the first does not resume, and the summary typed from the screen when it cannot be copied, with no screenshot in the record. Two notes for M7.1 say how the log filter's registrations work and that a long session reaches the logoff limit. Left: recelilious's device check S2.3.8 and the desktop run. The next session must know that the steps in #33's body are the brief's, copied word for word.
- 2026-11-27 (fix round 3 of #33). The fix check of round 2 (three checkers, three skeptics) found no medium or high finding. At recelilious's request for a lighter process, this round fixes the real defects, each with a test that fails without its fix, the device steps and the statements that were false; #33's body lists the rest under Left for later. A gate step whose job SteamKit2 cancels, because the connection ended while the job was out or Steam did not answer within 10 seconds, read "cancelled."; it now says that the connection ended or that Steam did not answer in time. A sign-in that starts during a sign-off, once SteamKit2 has dropped the client, now gets a connection when the sign-off ends instead of waiting until it is cancelled. After a failed save, the attempt's registration of the account name and the token no longer stays in the log filter after sign-out, and a sign-in cancelled before its begin no longer reaches SteamKit2. Round 2's entry says too much in three places: not every code fix of round 2 has a test that fails without it, since #33's Not pinned names those that have none; each attribute guard of the archive's self-test fails a planted case, while `core.autocrlf=false` fails none; and a job that Steam fails while connected ends a QR sign-in or a code round with words that say Steam could not complete the sign-in, while a wait for an approval falls back to a code instead, which comes on a new connection after a drop and on the same one after a timeout. Steps 17, 19, 20, 23 and 27 and the prerequisites now say what to note: the sign-in times of step 17's fallback, which step 19 replaces in the summary; a code that ends with the connection, and how to keep Paneport in the foreground while reading the code; whether the QR code changed while it was shown; a screenshot only with iCloud Photos off; app information that Steam does not give; and a second app as a help. The page's tests show the expected state of each of steps 16 to 28, not the states that only a fallback reaches. Every run of round 2's pushes from `e3ed2e7` to `6629adf` failed the checks job on an address literal in a test, which the personal-data scan finds; the scan now runs before every push. Left: recelilious's device check S2.3.8 and the desktop run.
- 2026-12-03 (device check S2.3.8, stopped at step 16). Opening the Steam gate page ended the app every time, with run #695's package. SteamKit2's `SteamClient` reads `Process.StartTime` in its constructor, and .NET for iOS throws `PlatformNotSupportedException` there, as both sources show; the device gave no exception text to confirm it. The iOS heads' trimmer now stubs that getter, and the build fails when it did not (`eng/trimming/README.md`). A test compares the stubs with every call of Paneport.Steam and its packages into an API that .NET marks as unsupported on iOS; this was the only one. A developer page that cannot be made now shows the exception's type and frames instead of ending the app. Neither finds code that ahead-of-time compilation misses, which the rerun of S2.3.8 shows. Rebased onto main at `413d34e`. Left: a new package, S2.3.8 from step 16, and the desktop run.
- 2026-12-03 (desktop run and device check, both by recelilious). **Desktop run**, in two runs on a Debug build: a QR sign-in, then licenses, app information, depot key, manifest code, a manifest of about 200 MB and 10 of 10 chunks verified, probably from `454ae19` (not confirmed; its `src` is that of `ee10e90`); and a sign-in by approval from `9ce045d`, which recelilious reports succeeded, without times. **S2.3.8** with run #805's package of `9ce045d`: recelilious reports every step fine. The page's summary shows Release, Mono, full ahead-of-time compilation with the interpreter off; WebSocket, the sign-in in the keychain; the approval in 11.0 s, 6.8 s of it waiting for the user; about 250 licenses; one Windows depot, no problems; key and code obtained; a manifest of about 2,200 files and 500 MB in 2.4 s; 10 chunks verified, none rejected or failed; no permission prompt, a peak of 210 MB and the thermal state nominal. The rest of steps 16 and 17, steps 18 to 21 with the code, the QR code and the saved sign-in, and step 28 rest on recelilious's report alone. Not recorded: the times of those three sign-ins, step 20's summary, whether the QR code changed, the notes of steps 17 and 19, and Diagnostics' Commit and Version. Figures that could identify a title are rounded. The ten chunks are the smallest of the manifest, so neither run shows a full-size chunk. L2's acceptance runs steps 16 to 28 again and takes the times. Left: nothing in this stage but the rebase, CI and the merge.

## M2.4 Managed exception record

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L2 |
| Depends on | M2.2, M1.3. Its implementation starts after #24, #33, #37 and #44, an order of work (Decisions needed). |
| Decisions needed | recelilious decided on 2026-11-26 that the record is a stage of its own, added to the plan after the pull requests then open, with its contract changes drafted first. On 2026-11-27 recelilious accepted the drafts, C-0005 1.1 and C-0010 1.3 ([#55](https://github.com/recelilious/Paneport/pull/55)), and answered the seven questions of their review as recommended: the record's own file, C-0010's new rule for the record only, nothing going on after an unhandled exception, the host's changes for a SIGABRT, one section on Diagnostics (layout A of the design), the page of exception probes, and a log line only for `UnobservedTaskException`. The implementation starts after the pull requests that were open on 2026-11-26, #24, #33, #37 and #44. That is an order of work that recelilious chose, not a dependency. |
| Size | M |
| Branch | `feat/m2-4-managed-exception-record` |
| Design documents | `docs/design/managed-exception-record.md` (new, written in the first session). Updates `docs/design/ios-app-head.md` sections 3, 8, 9 and 13, and `docs/design/signals.md` sections 3 and 5. |

**Goal.** Record a .NET exception that goes unhandled before it ends the app, and show it on Diagnostics at the next launch, beside the host's crash record of the abort that follows.
- **Why.** Neither flavor has a managed hook for unhandled exceptions. An exception that escapes the UI thread or a managed thread ends the app through `abort()`, and Paneport's only trace is the host's last-resort record, "A fault that the runtime did not handle.", with no exception type and no frame. On Diagnostics a managed exception therefore looks like a native fault, and the phase 0 signal gate asks for no native crashes (C-0012 section 3).
- **What the record holds.** The exception's type and the type and method names of its frames, with those of its inner exceptions, but never its message (C-0010 section 2).
- **The app still ends.** No entry point marks an exception handled: after a handled layout or render exception, Avalonia 12.1.4 leaves the screen frozen.

**Scope.**

In:

- **The record (S2.4.1),** in Paneport.Core:
  - its model;
  - a writer that never throws. It writes the record synchronously, on the thread that saw the exception, to a file of its own in `Library/Caches/Paneport/`, through a temporary file that is flushed to disk and renamed. Its size stays within 64 KiB, because the writer drops frames when it must;
  - the rule that an exception which reaches two or three entry points is recorded once. Exceptions are compared by a key that the iOS head gives the recorder, so that the new `ObjCException` objects of an Objective-C exception's round trip count as the first one. A call that finds another thread writing waits for that write, at most 2 seconds;
  - a flush of the log after the record, bounded in time;
  - the reader, and the store, which reads the record at launch with the host's record and dismisses both together.
- **The entry points (S2.4.2, S2.4.3).**
  - Avalonia's `Dispatcher.UIThread.UnhandledExceptionFilter`, in Paneport.UI, for posted work, layout and rendering on the UI thread, async continuations and input. It leaves `RequestCatch` as it finds it, and nothing subscribes to `UnhandledException`.
  - `ObjCRuntime.Runtime.MarshalManagedException`, in Paneport.iOS, for exceptions that leave managed code into native code: the head's UIKit overrides, and layout passes that UIKit starts, which never reach the dispatcher's events. It leaves the event's `ExceptionMode` as it is, so the build keeps the default `MarshalManagedExceptionMode`, and C-0009 section 3 does not change.
  - `AppDomain.CurrentDomain.UnhandledException`, in Paneport.Core, for an exception that ends a managed thread other than the UI thread. It also sees a UI-thread exception after the native boundary, when its Objective-C exception reaches the catch around `UIApplicationMain` or goes uncaught. The record-once rule then skips it, so one UI-thread exception can reach three entry points.
  - `TaskScheduler.UnobservedTaskException`, for a log line only, with the types of the task's inner exceptions and never their messages. A faulted task that nothing observed is not an unhandled exception, and it does not end the app.
  - `CompositionRoot.Compose` installs them once the previous run's records are read.
- **The host's record of an abort (S2.4.4).** A SIGABRT gets a message of its own, in place of "A fault that the runtime did not handle." and "A fault outside the guest path that nothing handled.". Its record is written before the runtime's handler gets the signal, as for the faults that Mono's crash path may end (`signals.md` section 5), and that first record carries the abort's message too. The host does not learn whether a managed exception caused the abort; Diagnostics pairs the two records by their times.
- **Diagnostics (S2.4.5).** The crash record section shows the managed record together with the host's record of the abort, in one section, layout A of the design, with one Dismiss for both records and the newer record first.
- **The test flavor (S2.4.6).** A developer page, "Exception probes", for the device check. Each probe but the last ends the app through one entry point, one per tap. The last faults a task that nothing observes, and the app goes on.
- **Tests.** The sweep's headless probes become UI tests, the record gets unit tests, and the host's record of an abort gets CTest cases (C-0011 section 1).

Out:

- The sweep's other findings, which are not about the record: the app's `DispatcherTimer` ticks that stop silently when they throw, the head's unguarded UIKit overrides, and the signal gate's worker threads.
- Changing `MarshalManagedExceptionMode` (C-0009 section 3).
- A record in the desktop head, which has no crash record folder (`ios-app-head.md` section 8).
- Exporting the record, which comes with the export of the log (C-0004 section 4).
- CoreCLR (M10.1).

**Read first.**

- C-0001 section 6; C-0005 sections 1, 2 and 4; C-0004 sections 1 and 4; C-0009 section 3; C-0010 section 2; C-0011 section 1; C-0012 sections 3 and 4.
- `docs/design/managed-exception-record.md`; `docs/design/signals.md` sections 3 and 5; `docs/design/native-host.md` section 8; `docs/design/ios-app-head.md` sections 3, 8 and 9; `docs/design/single-process-wine.md` section 6.
- The notes below, from the coordinating session's sweep of the Settings crash.

**Deliverables.**

- `src/Paneport.Core/Diagnostics/`, `src/Paneport.Core/Logging/` and `src/Paneport.Core/Storage/`: the record, its writer, reader and store, the log's bounded flush, and the synchronous flushed write of `IFileSystem`. `src/Paneport.Core/ViewModels/DiagnosticsViewModel.cs`.
- `src/Paneport.UI/`: the dispatcher's entry point and the Diagnostics view.
- `src/Paneport.iOS/`: the entry point at the native boundary, and the startup.
- `src/native/host/signals/signal_handler.c`: the abort's message and its first record.
- `tests/Paneport.Core.Tests/`, `tests/Paneport.UI.Tests/`, `tests/Shared/` (the fake file system's new write) and `tests/native/`.
- `tests/device/`: the probe page.
- `docs/design/managed-exception-record.md` with its row in `docs/design/README.md`, and the updates of `ios-app-head.md` and `signals.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S2.4.1 | The record, its writer and its store | `src/Paneport.Core/Diagnostics/`, `src/Paneport.Core/Logging/`, `src/Paneport.Core/Storage/` | xUnit: a round trip; the limits, also a record at the size bound; a generic exception type without assembly names; the file holds none of a planted message, path or token; malformed files of each kind; an exception that reaches two or three entry points is written once, and two objects with one key give one record; a call that finds the gate held by another thread returns only after the rename or the bound; a file system that fails lets no exception out; the store dismisses both records |
| S2.4.2 | Dispatcher and thread entry points | `src/Paneport.UI/`, `src/Paneport.Core/` | Headless UI tests: each of the sweep's probes (a posted job, an `async void` event handler, an async command, a queued layout pass, rendering on the UI thread, a tap) writes one record and still escapes; a direct layout pass outside any dispatcher operation and the render thread write none. xUnit: in a child process, a worker thread that throws leaves one record with the entry `thread`; after a collection, a faulted task that nothing observes leaves one log line with the inner exceptions' types and no record |
| S2.4.3 | Entry point at the native boundary, and startup | `src/Paneport.iOS/`, `tests/Paneport.UI.Tests/` | A source test in the `dotnet` job, as `ViewTemplatesTests` does: it fails, under `src/` and `tests/device/`, on an assignment to `ExceptionMode` or to `RequestCatch`, a call to `SetObserved`, or a subscription to `Dispatcher.UnhandledException`. The `ios` job builds both flavors; the device check |
| S2.4.4 | The host's record of an abort | `src/native/host/signals/` | CTest: a SIGABRT on an unmarked thread leaves the abort's message, through the last-resort handler and through the default action; with a stand-in runtime handler that does not chain, the first record stays and carries the abort's message; the signal-safe calls check passes unchanged |
| S2.4.5 | The record on Diagnostics | `src/Paneport.Core/ViewModels/`, `src/Paneport.UI/Views/` | xUnit and headless: the text of each state, the pairing by time, one Dismiss for both records, the newer first |
| S2.4.6 | Developer page of exception probes | `tests/device/` | The `ios` job builds the test flavor; the device check |
| S2.4.7 | Managed exception record design document | `docs/design/managed-exception-record.md` | Review: the entry points, the record-once rule, the file and its limits, the abort's record, the pairing, the tests, what stays unverified, and the sources; lychee passes |

**Verification.** All of it runs in CI unless marked as a device check.

| Check | Passes when |
|---|---|
| `dotnet` job | The tests of S2.4.1, S2.4.2 and S2.4.5 and the source test of S2.4.3 pass on Windows and Linux, and the format check and the trimmed test app pass. |
| `native` job | The cases of S2.4.4 pass with `asan-ubsan` and `tsan`. |
| `runtime` job | Every case passes, and the planted cases fail with their names. Since M4.3 the harness's single mode links the host, so every single-mode case runs the dispatcher's SIGABRT path. |
| `ios` job | Both flavors build, with the entry point at the native boundary and the probe page; `check-app.sh` passes. |
| `checks` job | It passes, with the personal-data check over the new tests. |
| Device check, optional, by recelilious | In the test flavor, each probe but the last ends the app, and the next launch's Diagnostics shows the exception's type, its entry point and the host's record of the abort, and never the probe's message. The last probe leaves a log line and the app goes on. It does not gate the merge; the pull request marks the device behavior "not yet verified on device". |

Scripts this stage creates: none besides the tests and the page of exception probes.

**Done when.** The verification passes, the contract changes were accepted before the code that needs them, `managed-exception-record.md` is merged with the stage, recelilious has merged the branch, the status is Done and the session log is updated.

**Risks and fallbacks.**

- **The native boundary is unverified offline.** The workstation has no iOS packs and no device. If .NET for iOS does not raise `MarshalManagedException` on a path, an exception there most likely still reaches `AppDomain.UnhandledException`, which records it with the entry `thread`; only if neither is raised does it leave only the host's record. The device check shows which path, and the fallback is a catch-all in the head's own UIKit overrides that writes the record.
- **Frame names under full AOT.** If Mono's full ahead-of-time build gives no method names for the frames, the record keeps the exception's type and counts the unnamed frames. The device check shows it.
- **A record without an abort.** An exception that crossed into native code and was caught there leaves a record although the app went on. Diagnostics then says that the run recorded the exception, not that the exception ended the run, and a later exception replaces the record. When Mono's handler does not chain, the first record of S2.4.4 still pairs with the managed record, and Diagnostics says that the run ended after the exception.
- **A dying process.** Out of memory, the record is not written, and neither is it when the system kills the app during the write. The write's cost is not measured; it is expected to take milliseconds before the app ends, and the log's flush takes at most one second.

**Hands over to.**

- L2: when the managed record was written, the record of a signal gate run that the app's end cut short tells a native crash from an unhandled managed exception (C-0012 section 3).
- The stage that exports the log (C-0004 section 4): the record goes with it.
- M10.1: CoreCLR handles unhandled exceptions without Mono's chain to the last-resort handler, so the entry points and the abort's record are checked again on CoreCLR.

**Notes from earlier stages.**

The design's section 2 records the sweep's findings on exceptions that these notes rely on.

- M1.3 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-24, review of #42; the coordinating session's sweep of `main` at `24908f0`): in Avalonia 12.1.4, `Dispatcher.UnhandledExceptionFilter` runs before the stack unwinds only for `Dispatcher.Send`, which carries input. For posted work, layout and UI-thread rendering through `MediaContext` and async continuations among it, `DispatcherOperation.InvokeCore` raises it from its catch block, after the throwing frames have unwound. The exception's own stack trace keeps the throw site's methods either way.
- M1.3 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-24, review of #42): a layout pass outside any dispatcher operation never raises the dispatcher's events. Examples are the platform's resize pass (`TopLevel.HandleResized`, which `LayoutSubviews` starts) and a test's direct `UpdateLayout`. A direct pass inside a posted job, or inside input, reaches the filter through that job. On iOS such an exception surfaces only at the UIKit boundary, as one from the head's UIKit overrides does, so the entry point at the native boundary is required.
- M1.3 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-24, review of #42): an input exception reaches the filter during `Dispatcher.Send` and then the UIKit boundary, so the same exception must be recorded once. `FileLog.Write` only queues its line, so the record is written synchronously.
- M1.3 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-24, review of #42): Avalonia catches exceptions on its render thread and logs them ("Exception in render loop", "Exception when rendering"), so they reach the log through `AvaloniaLogForwarder` and never a hook; the sweep's skeptic probed this. `InvokeAsync` callbacks and `DispatcherTimer` ticks fault their task and never reach the hook, and the exception of every dispatcher operation also reaches `TaskScheduler.UnobservedTaskException` after a collection.
- M1.3 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-24, review of #42): after one handled measure exception, queued layout stops, and with the single top level of the iOS shell the whole screen freezes. After one handled render exception, nothing renders again in any top level.
- M1.3 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-24, review of #42): today the record of a managed abort is the host's last-resort record: SIGABRT, code 0 or `SI_USER`, address 0, "A fault that the runtime did not handle.". An `AppDomain.UnhandledException` handler is only notified, with `IsTerminating` true, and cannot keep the process alive (a probe on CoreCLR). That the app ends in `abort()`, and that Mono chains the SIGABRT to the last-resort handler, are reasoned from sources, not run.

**Session log.**

- **2026-11-26 (UTC), first session (phase A).** The session wrote the stage's plan, its design and its contract drafts. Both dependencies, M2.2 (#27) and M1.3 (#21), are Done.
  - **Where the work is.**
    - This plan change: branch `docs/m2-4-managed-exception-record`, pull request [#51](https://github.com/recelilious/Paneport/pull/51).
    - The design: `docs/m2-4-managed-exception-design`, pull request [#52](https://github.com/recelilious/Paneport/pull/52).
    - The contract drafts: the local branch `contract/m2-4-managed-exception-record`, not pushed (C-0012 section 2).
  - **The parent.** L2, as the coordinating session proposed, because its signal gate must tell a native crash from a managed abort. The session found no stronger reason for another parent: L1's pull request was open with its scope set, and no other Large stage needs the record first.
  - **The design** is `managed-exception-record.md`, in #52.
    - Four entry points: Avalonia's dispatcher filter, `MarshalManagedException`, `AppDomain.UnhandledException`, and `UnobservedTaskException` for a log line only.
    - One recorder, which writes each exception once.
    - The record's own file, `managed-exception.json`, beside `crash-record.bin`. It was chosen over a host function with a flag, because it survives whatever the signal chain does, and leaves the host's interface and record as they are.
    - Type and method names only, through `DiagnosticMethodInfo`.
    - In the host, a message of its own for a SIGABRT, whose record is written first.
    - At the next launch, the two records pair when the host's comes within 10 seconds after the managed one.
  - **The contract drafts.**
    - C-0005 1.1, section 2: an unhandled .NET exception leaves a managed exception record of its own beside the host's crash record, and the app reads both at the next launch.
    - C-0010 1.3, section 2: what that record may hold, and that nothing goes on after an unhandled exception.
    - C-0004, C-0011 and C-0012 need no change. The record is a crash record in the folder that C-0004 section 4 names. Its tests fit the levels of C-0011 section 1. The signal gate's criteria stay as they are, and its evidence tells a managed abort from a native crash.
    - The build keeps the default `MarshalManagedExceptionMode`, so C-0009 section 3 does not change either.
  - **Checked.**
    - The personal-data scan found nothing.
    - Microsoft's guide to exception marshaling confirms the default mode, `ThrowObjectiveCException`, and that a handler may change the mode. This design does not change it.
    - The rest of the native boundary stays unverified until the device check (the design's section 12).
  - **Left.**
    - recelilious reviews the drafts and chooses the layout on Diagnostics (the design's section 9), through the coordinating session. recelilious also answers the questions that the drafts do not settle: the host's changes for a SIGABRT, the page of exception probes, and a log line only for `UnobservedTaskException`.
    - Then the drafts are accepted and pushed, and the design takes in the answers.
    - Phase B, the implementation, starts after the pull requests that were open on 2026-11-26, #24, #33, #37 and #44. This entry first named the pull requests of M4.3, M8.3 and M2.3; review round 1 corrected it (next entry).
- **2026-11-26 (UTC), second session (review round 1 of #51 and #52).** The coordinating session's review found one medium and twenty-six lows. The session fixed each of them, and rebased both pull requests onto `main` at `bb29223`.
  - **The medium,** in the design: the record-once rule lost the first cause when an Objective-C exception makes a round trip through managed code. The recorder now compares exceptions by a key that the iOS head gives it: the native handle of an `ObjCException`'s `NSException`.
  - **The design** (#52) also takes in the lows:
    - a bounded wait for a call that finds another thread writing;
    - the main thread's routes to `AppDomain.UnhandledException`, and what each handler may do;
    - the term "unhandled exception", which a faulted task is not;
    - generic types named without assembly names, and a size bound that drops frames;
    - the first record of a SIGABRT with the abort's message, and Wine's fatal aborts since M4.3;
    - one Dismiss and the newer record first in every layout, with texts for the unpaired case and for the main thread's unhandled-exception event;
    - the inner exceptions' types in the line of `UnobservedTaskException`;
    - the sweep's findings in its section 2, the sections that wait for recelilious's answers, and its sources.
  - **This brief** takes in these lows:
    - the questions that the drafts do not settle, in Decisions needed and in the status;
    - the wait for the pull requests open on 2026-11-26, an order of work, which no longer names M4.3, whose #39 merged on 2026-11-26;
    - a source test of the rules of the design's section 4 in the `dotnet` job, the cases of the thread and task entry points, and the `runtime` job;
    - the folders `Storage/` and `tests/Shared/`, and the notes cited to M1.3 without the sweep's finding IDs;
    - for L2, step 13's relaunch before Dismiss, and a proposed tap of each probe in integration step 4.
  - **The drafts,** still local: C-0010 1.3 defines "unhandled exception" and says what "file name" means. C-0005 1.1 is unchanged. Both are rebased onto `bb29223`.
  - **Not read.** This session did not read the sources of .NET for iOS or Mono. The design takes the native paths from the review, and its section 12 keeps them unverified.
  - **Left.** The coordinating session checks the round and puts the drafts and the seven questions to recelilious.
- **2026-11-27 (UTC), third session (the answers).** Through the coordinating session, recelilious accepted C-0005 1.1 and C-0010 1.3 and answered the seven questions of their review as recommended.
  - **Where the work is.** The contract pull request is [#55](https://github.com/recelilious/Paneport/pull/55). The design (#52) now states the seven choices and keeps only layout A on Diagnostics. This brief records the answers, drops the marks of scope that waited for them, and sets the status.
  - **Left.** Phase B, the implementation, starts after #24, #33 and #37 have merged; #44 has merged. Its first session sets S2.4.7 to Done once #52 has merged.
- **2026-12-04 (UTC), fourth session (phase B, the implementation).** All four pull requests had merged, so the implementation started from `main` at `795414f`, in [#76](https://github.com/recelilious/Paneport/pull/76). S2.4.7 is Done with #52.
  - **What it holds.** S2.4.1 to S2.4.6 as the design describes them. The type names that the design leaves open: `ManagedExceptionRecorder`, `ManagedExceptionRecordFile` and `ManagedExceptionEvents` in Paneport.Core, `DispatcherExceptionFilter` in Paneport.UI and `NativeBoundaryExceptions` in Paneport.iOS.
  - **Checked here.** The Core and UI tests pass on Windows, among them a child process whose worker thread throws, and the trimmed test app publishes without warnings. The native cases, the iOS builds and the simulator walk run in CI.
  - **What the headless platform showed.** It has no render thread: a visual's render runs on the UI thread inside the render timer's tick, and Avalonia catches its exception and logs it, so it reaches no entry point, as on the device's render thread.
  - **Left.** The device check, optional and by recelilious: **not yet verified on device**.

## M2.5 Simulator walk

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L2 |
| Depends on | M1.3 |
| Decisions needed | None. recelilious agreed to the walk on 2026-12-03 and accepted C-0011 1.6 for it (#61). |
| Size | S |
| Branch | `feat/m2-5-simulator-walk` |
| Design documents | Updates `docs/design/ios-app-head.md` section 10, `docs/design/native-host.md` section 10 and `docs/design/repository-checks.md` section 6. |

**Goal.** Find in CI, before a device run, a page of the device test flavor that does not open (C-0011 section 4).

**Scope.**

In: a simulator build of the host and of the test flavor; the walk inside the test flavor; its runner with planted pages; the steps of the `ios` job.

Out: the main app, which has the same pages but no walk; pages that only another page opens, such as a title's details; starting a gate, except the Overlay gate, whose page starts it when it opens; anything that needs ahead-of-time compilation, signing with entitlements, or the Wine and FEX runtime.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S2.5.1 | Simulator builds of the host and the test flavor | `eng/cmake/ios.cmake`, `src/native/CMakePresets.json`, `tests/device/`, `src/Paneport.iOS/AppHead.props` | The `ios` job builds both after its other steps, and one locked restore covers both runtime identifiers. |
| S2.5.2 | The page walk | `tests/device/` | The walk's lines in the `ios` job's log. |
| S2.5.3 | The runner and the steps of the `ios` job | `eng/mac/walk-pages.sh`, `.github/workflows/ci.yml` | Six planted pages each fail the walk and are named: a load error, a page whose creation throws, a missing view template, an exception in a layout pass, an early end with exit status 0, and a blocked UI thread. |

**Verification.** The `ios` job passes with the walk's lines in its log and the planted pages' outcomes before them.

**Done when.** The verification passes, the documents are updated, the branch is merged, the status is Done and the session log is updated.

**Notes for later stages.** A page added to `ShellViewModel.Sections` or to the developer menu is walked without a change to the walk. A page that fails in the walk is a finding for the stage that owns the page.

**Session log.**

- **2026-12-03 (UTC), first session.** The session built the stage on a throwaway branch, `ci/m2-5-probe`, and then moved it to the stage branch.
  - **The runner.** Under Xcode 27.1 the image has the iOS runtimes 27.0 and 27.2 with an iPhone 18 Pro, and 27.1 with an iPhone Duo only. The runner takes the newest runtime that is not newer than the SDK and has an iPhone that Paneport supports: today an iPhone 18 Pro with iOS 27.0. It downloads none.
  - **No ahead-of-time compilation.** .NET for iOS compiles a Release build for `iossimulator-arm64` ahead of time by default, which took 7.5 minutes. With Mono's interpreter and without IL stripping the build takes one minute.
  - **Signatures.** The first app was ended at its launch with an invalid code signature, because the build strips the runtime's libraries after their linker signed them. The runner signs the app ad hoc, and no signature holds entitlements.
  - **The probe run** [47069829920](https://github.com/recelilious/Paneport/actions/runs/47069829920): the five planted pages failed as they must, and the nine pages of the flavor passed in 26 seconds. Booting took 92 seconds, installing 172 and the planted pages 138, of which the first launch took 82.
  - **The keychain.** The Steam gate page reads the keychain when it is made. Without entitlements the simulator's keychain answered `MissingEntitlement` to a read and to a write. The build now puts `tests/device/Simulator.entitlements.plist` into the section `__TEXT,__entitlements` of its executable, where the simulator reads what an app declares, and no signature holds it. In the probe run [47075247089](https://github.com/recelilious/Paneport/actions/runs/47075247089) a read and a write then worked with iOS 27.0 and 27.2.
  - **An early boot does not pay.** In one job of the probe run 47075247089 the simulated iPhone was booted at the job's start. Its first boot then took seconds of the walk's step, which needed 1.5 minutes instead of 6 to 7.5, but the bootstrap step of that job took 5 minutes instead of half a minute, probably because of the load of that first boot. In this one measurement the whole job took 8 minutes 16 seconds, against 7 minutes 48 without the early boot, so the runner boots the device at the walk.
  - **The stack.** The stage was first built on #33 and then moved onto L3's branch (#62), so that the walk opens the Steam gate, Overlay gate, JIT setup and JIT self-test pages.
  - **The first run of the pull request** [47080097182](https://github.com/recelilious/Paneport/actions/runs/47080097182) (#877): six planted pages failed as they must, 12 of 13 pages passed, among them the Steam gate, JIT setup and JIT self-test pages, and the Overlay gate's page failed with "its view was not laid out". Opening that page starts its run, which hides the shell, so the walk could never see the page. The walk now lets that run start, judges the overlay and its status, and ends it with Done.
  - **The review** at 0feb70f had two medium and two low findings. The fixes are the Overlay gate's run, a limit for the page that blocks the UI thread that counts from its opening, a failure of the Signal gate page whose dispatcher was not checked, and a failure of a walk that opened no page of the developer menu.
  - **Left.** The merge, which needs the `ios` job with this walk green.
- **2026-12-03 (UTC), the walk's lines in a file.** Branch `fix/page-walk-early-end`. After #67, the planted early-end check failed on `main` in run [47157572431](https://github.com/recelilious/Paneport/actions/runs/47157572431) (#929, `ios` job 144444941339) and in run 47159853968 (#934). Both said "the app ended before the final line; the last page opened: none" instead of "Planted early-end".
  - **The cause.** The walk prints `opening <page>` to standard output, without a buffer, before it opens the page. The shell logs "Opened PlantedPageViewModel." after that, and only then does the page's load call `Environment.Exit(0)`. Run #929's log has that line, but the app's output that `simctl launch --console` passed on held only simctl's own line with the process id. So the line reached the app's standard output and was lost between the app and simctl when the app ended quickly with status 0. A crash, as in the layout-throw plant, takes long enough for the line to get through. #67 did not change the planted path. All four runs from #917 to #934 ran on the same image (`xcode-27-arm64` 20261123.0387.2, iOS 27.0), and the two that failed were slower: layout-throw took 24 and 14 seconds instead of 7 and 8, and the next app took about 9 seconds to start. The crash report printed with the failure was most likely layout-throw's, which came after the early-end launch began.
  - **The fix.** The walk also writes each line to `Library/Caches/Paneport/page-walk.txt` before it prints it, through a `FileStream` without a buffer, so the line is in the kernel when the call returns. `eng/mac/walk-pages.sh` deletes the file before each launch, takes its verdict from it, and reads a missing file as a walk that wrote no line. When the walk cannot write the file, it prints why, and the runner fails the launch with that reason. The review of #68 replaced a first version, which called `open` and `write` of `/usr/lib/libc.dylib` through P/Invoke, because nothing showed that the path resolves in the simulator. The end of simctl still means that the app ended. It also prints the launch's time and each crash report's time.
