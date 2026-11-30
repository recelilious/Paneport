# L1 Paneport on the iPhone Acceptance Record

| Part | Written by | Timestamp (UTC) |
|---|---|---|
| Template | Claude (Anthropic), for the Paneport project | 2026-11-16T19:43Z |
| Results | Claude (Anthropic), from recelilious's report, which the coordinating session relayed; fields that are still to come are marked _pending_ | 2026-11-30T19:50Z |

Back to the [evidence index](README.md).

This record holds the acceptance run of the [L1 brief](../design/stages/L1-app-on-iphone.md), which recelilious reported on 2026-11-30 (UTC). Claude filled it in from that report, and marked _pending_ each field that the report does not give yet. Steps 1 to 10 use the main app, steps 11 to 18 the device test flavor, step 19 the main app again, and step 20 is this record. Both `.ipa` files come from the `ios` job of one CI run of the L1 pull request, triggered by `pull_request`, and the steps install them by the route of [dev-environment.md](../design/dev-environment.md) section 6 (S1.0.2); the section "The acceptance run" says how this run installed them. Text in quotation marks is what Paneport shows, word for word.

The commit that fills in this record also updates these places:

- If the run happened on another UTC date than the one in the file name, the file is renamed to that date (C-0012 section 4), and its link in the Records table of the [evidence index](README.md) changes with it. A broken link there fails lychee in the `checks` job.
- The record's row in that Records table gets the verdict in place of "Template; the acceptance run is pending".
- Section 6 of [dev-environment.md](../design/dev-environment.md) records the install path that worked and the versions of the tools, which completes S1.0.2.
- With a Pass that recelilious accepts, L1's row in the status table of the [L1 brief](../design/stages/L1-app-on-iphone.md) becomes Accepted, and L1's session log records the run (plan section 3.3). With a Fail, L1 stays In progress or becomes Blocked, the session log says which step failed, and the fix goes to the stage that owns the part.

The commit that filled in the report of 2026-11-30 renamed nothing, because the run's UTC date is pending. It gave the record's row in the Records table the state "Pending", and it left section 6 of dev-environment.md, and with it S1.0.2, for the tools' versions. L1 stays In progress, as the Verdict section says.

The record and its attachments never hold what C-0012 section 4 forbids: no UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path. On this run the likely leaks are what AltStore, AltServer, iTunes, iCloud and Settings show: the Apple ID, the developer's name under VPN & Device Management, the device's name, its UDID or serial number, the re-signed bundle identifier, and the download path of an `.ipa`. Copy values only from Paneport's own pages, which show none of these (M1.3), and never attach a screenshot of another app or of Settings. A screenshot, if one helps, shows only a Paneport page. The tester appears as a project handle.

## The first run

On 2026-11-24 (UTC), recelilious ran the steps once on an iPhone 17 Pro, with the `.ipa` files of a CI run of [#24](https://github.com/recelilious/Paneport/pull/24): run 43958444476 on `6e3718a` or run 43989942154 on `250fc08`. The Commit line of Diagnostics was not noted, so which run it was is open; both builds predate the signal dispatcher, and their code is the same. The run stopped in the device test flavor, so no field below holds its values. It found two things.

- **The install route.** AltServer's Sideload .ipa installed the main app without `increased-memory-limit`. The Entitlements row read "absent in the code signature; absent in the profile", the Memory limit read somewhat over 3,000 MB, with no exact value noted, and Diagnostics showed its warning. Installed again from AltStore's My Apps, the same `.ipa` kept the entitlement, and with Game Mode the limit rose above 8,000 MB. recelilious keeps this route during development. Section 6 of [dev-environment.md](../design/dev-environment.md) records it, and steps 1 and 5 use it.
- **A crash in the device test flavor.** The flavor ended each time Settings was opened, while the main app did not. Its developer views were added to the application's templates with Avalonia's generic `FuncDataTemplate<T>`, which matches null. While the Settings page's locale box has no selected locale, it looks up a template for null, so the developer menu's view was built for null and threw during layout. The flavor shares the main app's container (D12), so once `settings.json` existed, every visit started without a selection. M1.3 fixed it on `main` in [#42](https://github.com/recelilious/Paneport/pull/42), and its session log of 2026-11-24 gives the details. Diagnostics showed no record of the crash, because that build had no host signal handlers. Steps 13, 14 and 19 check the fix with a build of the rebased pull request.

Two values of that run come with the acceptance run:

- The Commit line in the Build section of that build's Diagnostics, read before step 1 deletes it: _pending: whether a Paneport was still on the iPhone before step 1, and its Commit line_
- The exception, termination and application-specific lines of the iOS crash report of that run, if it was kept, without the bundle identifier, any path or any identifier: _pending: the report of 2026-11-30 does not say_

## The acceptance run

recelilious reported the run on 2026-11-30 at about 19:40 (UTC), through the coordinating session; the run took place on or before that time. Its own UTC date is _pending_, and the file keeps the template's date until it is known.

- **The build.** `Paneport-main-eb9f1dde4473` and `Paneport-test-eb9f1dde4473`, the artifacts of [run #607](https://github.com/recelilious/Paneport/actions/runs/45839739906) of #24 on `eb9f1dd`, from the run's first attempt. A second attempt reran only the `checks` job.
- **Two passes.** AltStore could not be installed on the iPhone at first, so the first pass ran Paneport inside LiveContainer, which SideStore had installed. The Steps table below gives that pass, unless a row says otherwise. Later AltServer and AltStore worked, and recelilious ran the steps again with Paneport installed from AltStore's My Apps, the route of section 6 of [dev-environment.md](../design/dev-environment.md). recelilious reports that this second pass differed in one thing only: Game Mode engaged, with a limit of 8,192 MB. Step 13 ended with "Verdict: FAIL" in both passes.
- **Step 13.** The signal gate's ten-minute run ended at its target with "Verdict: FAIL", on one criterion, "Faults passed to the runtime": 33,858,624 managed null-reference exceptions were thrown and caught, and the dispatcher passed no fault to the runtime's handler. The guest faults all took the guest path, every other criterion was met, and nothing crashed. Section 5 of [signals.md](../design/signals.md) expected the managed null-reference loop to fault, from its reading of Mono's sources, and named this criterion as the check on the device. On the device no fault reached the dispatcher. The coordinating session reads this as Mono checking for null in code, a premise of the design to correct rather than a failure of the app, and it decides the follow-up. This record states what the device showed; the commit that filled it in changes no code and no design document.
- **Still to come from recelilious:** the second pass's Entitlements rows (step 7) and whether it covered step 18; the versions of AltStore and AltServer, and of LiveContainer and SideStore for the first pass, and any entitlement warning at install; step 6's values, or a screenshot of Paneport's page; whether a Paneport was still on the iPhone before step 1, and its Commit line; the first run's crash report, if it was kept; and the run's UTC date.

## Build and environment

| Field (C-0012 section 4) | Value |
|---|---|
| Feature | L1 Paneport on the iPhone. No C-0012 gate: the phase 1 gate at L5 checks the framework import on a device (C-0012 section 3), and this record states the import that L1's build uses. |
| Build: commit | `eb9f1dde447316f09d4a6dee16a1482c76f71928`: Commit in the Build section of Diagnostics read as expected in both flavors (steps 4 and 12). |
| Build: version | "0.1.0 (607), main app" and "0.1.0 (607), device test flavor" (steps 4 and 12, as expected). |
| Build: CI run | [Run #607](https://github.com/recelilious/Paneport/actions/runs/45839739906) of #24, triggered by `pull_request`, its first attempt: the artifacts `Paneport-main-eb9f1dde4473` and `Paneport-test-eb9f1dde4473`. |
| Device model identifier | `iPhone18,1` (step 4) |
| iOS version and build | iOS 27.3, build 24C5049f (step 4) |
| Signing route | A free Apple account, which signs as a Personal Team (D2, plan section 4.2); CI holds no Apple identity (C-0009 section 5). First pass: SideStore installed LiveContainer, and Paneport ran inside LiveContainer, without a profile of its own (step 7). Second pass: AltStore's My Apps re-signed the ad-hoc-signed build with a development certificate and profile of the user's own Apple ID. |
| Sideloading tool and its version | First pass: LiveContainer, installed by SideStore; their versions are _pending_. Second pass: AltStore's My Apps on the iPhone, with AltServer for Windows, the route of section 6; their versions are _pending_. |
| Entitlement values (C-0009 section 4) | First pass, each as Diagnostics showed it, with its sources: get-task-allow, increased-memory-limit and extended-virtual-addressing each read "the code signature holds no XML entitlements; no profile, as in an ad-hoc-signed build". Second pass: _pending_. |
| Warnings of the sideloading tool | _pending_ |
| Install order and settings | First pass: the main app (step 1), then the test flavor (step 11), which LiveContainer installed beside the main app, as an option, not in its place; the main app's install of step 18 could not be checked under LiveContainer. The test flavor saved `settings.json` (step 14). Second pass: _pending_. |
| JIT enabler and its version | None. JIT comes with L3 (C-0006). |
| Game Mode | First pass: not reached; recelilious reports no Game Mode under LiveContainer. Second pass: reached, with a limit of 8,192 MB. After how long, from "Game Mode level first reached": _pending_. |
| Memory limit read during the run | First pass: 6,144 MB at step 5. Second pass: 8,192 MB with Game Mode. First limit and Highest limit (step 6): _pending_. |
| Host import (C-0009 section 4) | As expected: Import "Framework: @rpath/paneport_host.framework/paneport_host" (step 3), and Host import "Framework, the ios-device build" (step 4) and "Framework, the ios-device-test build" (step 12). |

## Steps

The Observed column gives the first pass, in LiveContainer, unless it says otherwise.

| Step | Expected | Observed |
|---|---|---|
| 1. If either flavor of Paneport is on the iPhone, note the Commit line of its Diagnostics for the section "The first run", then delete it. Install the main app's `.ipa` by the route of [dev-environment.md](../design/dev-environment.md) section 6, from AltStore's My Apps, which re-signs it with the user's Apple ID; or with Xcode or `devicectl` on a Mac, after re-signing it there with the user's own development certificate and profile, because the CI build carries no profile. | The tool reports success and Paneport is on the home screen. Note any entitlement warning the tool shows, without account or device details. | Installed. First pass: in LiveContainer, which SideStore had installed, because AltStore could not be installed at first. Second pass: from AltStore's My Apps. Any entitlement warning of the tools: _pending_. Whether a Paneport was on the iPhone before, and its Commit line: _pending_. |
| 2. Open Paneport from the home screen. If iOS asks you to trust the developer first, do so in Settings. | Within a few seconds the shell fills the screen on an empty Library page, with navigation to Library, Settings and Diagnostics. The app does not close. If a message that starts with "Paneport cannot start" or "Paneport could not start" shows instead, record it word for word and stop: the native host did not load or did not start, or a step of the startup or the building of the shell's view threw an exception, whose type the message then names. | iOS asked for no trust: the app ran inside LiveContainer, which was already trusted. The steps after it went on from the shell. |
| 3. Open Diagnostics. | In the Host section, Host reads "Native host (paneport_host)". Host ABI version reads "1.3", and Compatibility reads "Compatible: the app's bindings use version 1.3" (C-0005 section 1). Import reads "Framework: @rpath/paneport_host.framework/paneport_host" (C-0009 section 4). Host events reads "None yet". | As expected. |
| 4. Read the Build and Device sections. | In Build, Commit is the full hash of the commit whose CI run built the `.ipa`; Version reads "0.1.0 (N), main app", where N is the number of the CI run; Configuration reads "Release", Runtime "Mono", Compilation "Full ahead-of-time" and Interpreter "Off" (C-0009 section 3); Host import reads "Framework, the ios-device build"; Crash chaining reads "Off: mono_set_crash_chaining(FALSE) resolved and returned" (C-0005 section 4). In Device, Model identifier shows a device model identifier such as `iPhone18,1`, and iOS version and iOS build show the system's version and build. No device name appears. | As expected. Model identifier `iPhone18,1`, iOS version 27.3, iOS build 24C5049f. |
| 5. Read the Memory section. | Memory limit reads about 6,144 MB, or about 8,192 MB when Game Mode has already engaged. Available memory plus Current footprint agrees with the Memory limit to within 1 MB, because each value is rounded down to whole MB. No warning shows. A limit far below that means the install dropped the entitlement: below 5,632 MB the page shows a warning that names `increased-memory-limit`. Record the value, and stop if the warning shows. | As expected: Memory limit 6,144 MB and Available memory 5,997 MB, with no warning; Current footprint was not reported. Second pass: 8,192 MB, with Game Mode. |
| 6. Keep Diagnostics in the foreground for 60 seconds. | Samples grows by one a second, and the list under "Timeline, newest first" gets a new line at the top every second and keeps the latest twelve, each with the limit, the footprint and the thermal state. Peak footprint shows the run's highest footprint, and Thermal state the current and the highest state. If Game Mode engages, the limit rises to about 8,192 MB a few seconds after the app came to the front, Game Mode level reads "Reached", and "Game Mode level first reached" gives the time since the first sample (C-0009 section 4, C-0005 section 2). L1 does not require the rise. Diagnostics' values cannot be selected, so write them down for the Metrics section below, or take a screenshot of Paneport's page. | As expected, without Game Mode; recelilious reports no Game Mode under LiveContainer. Second pass: Game Mode engaged, with a limit of 8,192 MB. The timeline and the rows from First limit to Samples: _pending_. |
| 7. Read the Entitlements section. | get-task-allow reads "true in the code signature; true in the profile"; increased-memory-limit reads "true in the code signature; true in the profile"; extended-virtual-addressing reads "absent" for both sources, so it is not granted (C-0009 section 4). Each value names its source. No team identifier, application-identifier prefix or bundle identifier appears. The get-task-allow row may instead read "absent in the code signature; true in the profile" when the sideloading tool does not add it to the new signature, since the CI build's signature carries only `increased-memory-limit`: record it as it reads, which alone is not a failure. If a row starts with "the code signature holds no XML entitlements" instead, the re-signing tool wrote no XML form of the entitlements, for example only their DER form, which the page does not read: record the rows as they read, with the profile's values. | All three rows read "the code signature holds no XML entitlements; no profile, as in an ad-hoc-signed build". Step 5's limit, without the warning, shows that the process got the larger limit all the same. Second pass: _pending_. |
| 8. Read the Crash record section. | "No crash record from a previous run." | As expected. |
| 9. Read the Storage section, then open the Files app at On My iPhone. | Every folder of C-0004 section 4 has a row, and none reads "Missing". The rows that end in `prefixes/`, `library/`, `downloads/` and `runtime/` read "Excluded from backup"; those that end in `compat/` and `settings/` read "Backed up"; `Library/Caches/Paneport/` reads "Excluded from backup by iOS; marked as excluded from backup"; and `Documents/Import/` reads "The user's choice; shown in the Files app; not marked". The Files app shows a Paneport folder with an Import folder. | As expected. |
| 10. Send the app to the background for 30 seconds and back. Then close it in the app switcher and reopen it. | The shell returns each time. After the relaunch, Samples in Diagnostics counts again from the first seconds, and the Crash record section still reads "No crash record from a previous run." | As expected. |
| 11. Install the test flavor's `.ipa` the same way. | It replaces the main app, since both share one bundle identifier (D12, plan section 7.3). There is one icon, named Paneport Test, which the home screen may shorten, and no extra app slot is used. | Not shown in the first pass: LiveContainer installs the test flavor beside the main app, as an option, so the replacement does not show there. recelilious reports that it matched before. |
| 12. Open it, then its Developer entry. | The navigation shows Library, Settings, Diagnostics and Developer, and the Developer page lists Interface conformance, Token store, Crash record and Signal gate. In Diagnostics, Build shows the commit and N of step 4, with Version "0.1.0 (N), device test flavor", Host import "Framework, the ios-device-test build" and Crash chaining as in step 4. | As expected. |
| 13. Open Signal gate. Tap "Start 10-minute run" and leave the app in the foreground, untouched, until the run ends. | The startup check reads "Crash chaining: Off: mono_set_crash_chaining(FALSE) resolved and returned" and "Dispatcher: installed for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT" (L2 step 11). The run ends with "The run ended at its target.", and its result starts with "Verdict: PASS", with every criterion "met". Copy the counters and the result into the Metrics section. | **Not as expected.** The run ended with "The run ended at its target." and its result starts with "Verdict: FAIL". Every criterion was "met" except one: "NOT MET: Faults passed to the runtime: 0 passed, 33,858,624 thrown". The startup check's lines were not reported; the result's criterion "Dispatcher installed" was met, and Crash chaining read as expected (step 12). The counters and the result are in the Metrics section. The second pass ended with "Verdict: FAIL" too. |
| 14. Open Settings and choose a locale other than the one shown. Leave Settings for Library; open it again, open and close the locale drop-down without choosing, and leave it for Diagnostics; open it again and leave it for Developer. Open it once more, tap Settings while it is shown, press Home and return. Turn the phone to landscape, open the drop-down, scroll to the end of its list, and turn the phone back while it is open. Optionally, swipe up and down on the locale box with VoiceOver on. | The app never closes; each section's page shows at once and never stays blank; every visit to Settings shows the chosen locale once it has loaded. This flavor saved `settings.json`. | As expected: recelilious reports no problem. |
| 15. Open Interface conformance and tap Run. | "PASS: every struct size and member offset matches (9 structs)." (C-0005 section 5, C-0011 section 1) | As expected: PASS. |
| 16. Open Token store. Tap Write test item, then Read; then Delete, then Read. | "Written: 32 bytes.", then "match, 32 bytes; accessible after first unlock, this device only; not synchronizable." (C-0004 section 4); then "Deleted.", then "No item." | As expected. |
| 17. Open Crash record and tap Write test record. Close the app in the app switcher, reopen it and open Diagnostics. Tap Dismiss and relaunch. | First "Written. Close the app in the app switcher, reopen it and open Diagnostics." After reopening, the Crash record section reads "A test record from the previous run.", with Time in UTC, Signal "none (test record), code 0", Thread "main thread", Fault address and Program counter 0x0000000000000000, Test record "Yes" and Message "Test record from the developer menu". After Dismiss and the relaunch, "No crash record from a previous run." | As expected. |
| 18. Install the main app's `.ipa` again. | It replaces the test flavor, with one icon named Paneport. Diagnostics shows "No crash record from a previous run." and every storage folder, none "Missing". | Not checkable under LiveContainer, as step 11 shows. Whether the second pass covered it: _pending_. |
| 19. Walk Settings as in step 14, without Developer and without choosing a locale. | As in step 14, and Settings shows the locale chosen in step 14, from the `settings.json` that the test flavor saved. | As expected: recelilious reports no problem. |
| 20. Fill in this record, or give your notes to the next L1 session. | Every field is present, nothing forbidden appears, and the `checks` job passes on it. | recelilious reported the results, and Claude filled in this record from them; the fields marked _pending_ wait for the rest of the report. The personal-data scan finds nothing in it, and `checks` runs on the commit that fills it in. |

## Metrics

From steps 3, 5, 6 and 13, as the Host and Memory sections of Diagnostics and the Signal gate page show them (C-0011 section 1). Sizes are whole MB of 1,048,576 bytes. The values are the first pass's; the second pass reached Game Mode, with a limit of 8,192 MB, and its other values are not reported.

- The memory limit over time: the twelve lines under "Timeline, newest first" at the end of step 6, each with its time since the first sample, the limit, the footprint, "Game Mode level" when the limit has reached it, and the thermal state.

  ```text
  pending: step 6's values, or a screenshot of Paneport's page
  ```

- The values of steps 5 and 6:

  | Row of the Memory section | Step 5 | End of step 6 |
  |---|---|---|
  | Memory limit | 6,144 MB | _pending_ |
  | Available memory | 5,997 MB | _pending_ |
  | Current footprint | Not reported | _pending_ |
  | Game Mode level | Not reported; no Game Mode under LiveContainer | _pending_ |
  | First limit | | _pending_ |
  | Highest limit | | _pending_ |
  | Game Mode level first reached | | _pending_ |
  | Peak footprint | | _pending_ |
  | Thermal state | | _pending_ |
  | Samples | | _pending_ |

- The import used: "Framework: @rpath/paneport_host.framework/paneport_host" (step 3).
- The signal gate of step 13: the startup check, the counters, among them "Null-reference exceptions: N thrown, N caught" and "Faults passed to the runtime's handler: N", and the result, as the page shows them. The startup check's lines were not reported. The counters and the result, as recelilious copied them from the page:

  ```text
  The run ended at its target.
  Elapsed: 0:10:00 of 0:10:00
  Null-reference exceptions: 33,858,624 thrown, 33,858,624 caught
  Guest faults by mark: 9,292,994 raised, 9,292,994 handled
  Guest faults by address: 9,292,935 raised, 9,292,935 handled
  Faults passed to the runtime's handler: 0
  Unexpected faults: 0
  Garbage collections: 17,672
  Longest heartbeat gap: 0.108 s
  Foreground: never left
  Verdict: FAIL
  Run of 0:10:00
  met: Valid run: the app never left the foreground
  met: Duration: 0:10:00 of at least 0:10:00
  met: Managed null references: 33,858,624 thrown, 33,858,624 caught
  NOT MET: Faults passed to the runtime: 0 passed, 33,858,624 thrown
  met: Guest faults by mark: 9,292,994 raised, 9,292,994 handled by the guest path
  met: Guest faults by address: 9,292,935 raised, 9,292,935 handled by the guest path
  met: Unexpected faults: 0
  met: Garbage collections: 17,672
  met: Longest heartbeat gap: 0.108 s, below 2 s to pass
  met: Dispatcher installed: for SIGSEGV, SIGBUS, SIGILL, SIGFPE, SIGTRAP and SIGABRT
  ```

## Logs

Only for a step that failed: the text that Paneport showed, word for word, such as the message of step 2 or a line of a developer page that starts with "FAIL". Paneport's own log file stays on the device, because exporting it needs the scrubbing of C-0004 section 4, which comes later ([ios-app-head.md](../design/ios-app-head.md) section 9).

- Step 13, the lines of its result that did not pass, from the Metrics section:

  ```text
  Verdict: FAIL
  NOT MET: Faults passed to the runtime: 0 passed, 33,858,624 thrown
  ```

No other step failed. Steps 11 and 18 could not be shown under LiveContainer.

## Verdict

| Field | Value |
|---|---|
| Verdict | _pending_: step 13 ended with "Verdict: FAIL" on one criterion, and some fields are still to come. The coordinating session decides on step 13, as the section "The acceptance run" says. |
| Tester | `recelilious` |
| Date (UTC) | _pending_: reported on 2026-11-30 at about 19:40 |
