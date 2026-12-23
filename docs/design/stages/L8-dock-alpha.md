# L8 Dock alpha

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-10-29T00:46Z |

Back to the [development plan](../development-plan.md).

## Stage status

| Stage | Title | Level | Status | Branch or PR | Last session |
|---|---|---|---|---|---|
| L8 | Dock alpha | Large | Planned | | |
| M8.1 | Multiple pseudo-processes | Medium | In progress | [#98](https://github.com/recelilious/Paneport/pull/98), [#195](https://github.com/recelilious/Paneport/pull/195) | 2026-12-21 |
| S8.1.1 | State inventory and design | Small | Done | [#98](https://github.com/recelilious/Paneport/pull/98) | 2026-12-15 |
| S8.1.2 | PEB and TEB re-indexing | Small | Planned | | |
| S8.1.3 | POSIX state emulation | Small | Planned | | |
| S8.1.4 | CreateProcess path | Small | Planned | | |
| S8.1.5 | Cross-process handles and waits | Small | Planned | | |
| S8.1.6 | Helper policy | Small | Planned | | |
| S8.1.7 | Multi-process test programs | Small | Planned | | |
| M8.2 | Dock host | Medium | In progress | `feat/s8-2-6-dock-steam-handoff` | 2026-12-21 |
| S8.2.1 | Design document and interface records | Small | In progress: the design is written; the interface record, [dock-interfaces.md](../dock-interfaces.md), holds candidates (C-0007 section 6) that wait for their confirmation on the device | `docs/s8-2-1-dock-host-design`, `docs/s8-2-1-dock-interfaces` | 2026-12-22 |
| S8.2.2 | Package downloader and pin verifier | Small | Done | `feat/s8-2-2-client-pins` | 2026-12-21 |
| S8.2.3 | Dock host core | Small | In progress | `feat/s8-2-3-client-unpack`, `feat/s8-2-3-dockhost-core` | 2026-12-22 |
| S8.2.4 | Token channel | Small | Done | `feat/s8-2-4-token-channel` | 2026-12-22 |
| S8.2.5 | Cache cleanup | Small | Done | `feat/s8-2-5-valve-cache-cleanup` | 2026-12-21 |
| S8.2.6 | Steam service coordination | Small | Done | `feat/s8-2-6-dock-steam-handoff` | 2026-12-21 |
| S8.2.7 | CEG preparation | Small | In progress: the first part is done; the second needs a record that the device has confirmed | `feat/s8-2-3-dockhost-core` | 2026-12-22 |
| M8.3 | Compatibility checks and reports | Medium | Done | [#44](https://github.com/recelilious/Paneport/pull/44) | 2026-11-27 |
| S8.3.1 | Validator | Small | Done | [#44](https://github.com/recelilious/Paneport/pull/44) | 2026-11-27 |
| S8.3.2 | Rule checks | Small | Done | [#44](https://github.com/recelilious/Paneport/pull/44) | 2026-11-27 |
| S8.3.3 | Rating computation | Small | Done | [#44](https://github.com/recelilious/Paneport/pull/44) | 2026-11-27 |
| S8.3.4 | Failing fixtures | Small | Done | [#44](https://github.com/recelilious/Paneport/pull/44) | 2026-11-27 |
| S8.3.5 | First entries | Small | Done: no title has been tested on the device yet, so there is no entry; M6.6 and S7.0.3 add the first ones | [#44](https://github.com/recelilious/Paneport/pull/44) | 2026-11-24 |
| M8.4 | AAA performance and launcher-service titles | Medium | In progress | `feat/m8-4-graphics` | 2026-12-22 |
| S8.4.1 | MetalFX spatial upscaling and render scale | Small | Done | `feat/m8-4-graphics` | 2026-12-22 |
| S8.4.2 | Frame rate cap | Small | Done | `feat/m8-4-graphics` | 2026-12-22 |
| S8.4.3 | Per-title translator tuning | Small | Done | `feat/m8-4-governor` | 2026-12-22 |
| S8.4.4 | Thermal governor and memory-limit use | Small | Done | `feat/m8-4-governor` | 2026-12-22 |
| S8.4.5 | Launcher-service session under the helper policy | Small | Planned | | |
| S8.0.1 | Dock session launch wiring | Small | In progress | `feat/s8-0-1-dock-launch` | 2026-12-22 |
| S8.0.2 | L8 evidence template and gate update | Small | Done; the list of the prefix's files is in review | `docs/s8-2-1-dock-host-design`, `feat/s8-0-2-prefix-file-list` | 2026-12-22 |

## L8 Dock alpha

| Field | Value |
|---|---|
| Level | Large |
| Depends on | L7 |
| C-0012 gate | Phase 4, "Alpha with Dock" (C-0012 section 3) |
| Size | L (the integration session's own work; the Medium stages carry their own sizes) |
| Branch | `feat/l8-dock-alpha` (for the integration session) |
| Decisions needed | D6 (the SteamStub AAA title and the launcher-service title, from recelilious's own library) |

**Goal.** Reach the phase 4 gate of C-0012 section 3. A SteamStub-protected AAA game from the 2010s starts through the Dock host, which loads Valve's genuine `steamclient64.dll` so that Valve's own code performs the sign-in, the ownership check and the launch, and the game plays at 720p. A game that needs a resident launcher service gets in-game, with the launcher and the game running as pseudo-processes under the helper policy. Nothing in Paneport bypasses, removes or emulates any DRM (C-0001 section 7, C-0007 section 1): the DRM runs unchanged inside Valve's own client.

**What recelilious will see.** On the iPhone, a SteamStub-protected AAA game from the 2010s launched through the Dock host and playable at 720p, and a second title that needs a launcher service reaching gameplay with its launcher running beside it.

**Acceptance steps.** recelilious performs these on the iPhone. They check every criterion of the phase 4 gate in C-0012 section 3.

1. Install the L8 device build (the test app in `tests/device`, which shares the main bundle identifier under D12, plan section 7.3). Launch it and open the diagnostics screen. Expected result: the app installs and launches, and the diagnostics screen shows the native host and the memory limit from `pp_memory_get_budget` (C-0005 section 2). Record the fields C-0012 section 4 requires (build commit and version, device model identifier, iOS version and build, signing route, sideloading tool and version, the three entitlement values, the JIT enabler and version).
2. Enable JIT through StikDebug and wait for the JIT state to become `ready` (C-0006 section 5). Expected result: the state reaches `ready`, so a session may start (C-0005 section 2 rejects a session start with `PP_E_JIT_NOT_READY` otherwise).
3. Sign in to Steam with your own account and open the library. Expected result: the library lists the D6 SteamStub AAA title and the D6 launcher-service title, and both show the launch path `dock` (C-0008 section 2, C-0007 section 5).
4. Launch the SteamStub-protected AAA game. Expected result: Paneport.Steam pauses its downloads and signs off before the Dock host signs in (C-0007 section 4); the Dock host starts inside the Wine session, loads Valve's `steamclient64.dll`, signs in with the refresh token, Valve's client checks the license, and Valve's own launch function starts the title; the game reaches gameplay. This is criterion 1 (starts through the Dock host).
5. Play the AAA title at 720p for a sustained run and read the median frame rate from the in-app counter and the native host's frame-time counters (C-0011 section 1). Expected result: the median is at least 30 fps at 720p. This completes criterion 1.
6. Launch the game that needs a launcher service. Expected result: the launcher and the game run as pseudo-processes under the helper policy (M8.1, M8.4), and the title reaches gameplay. This is criterion 2 (a launcher-service title gets in-game).
7. During each session, watch the peak memory footprint against the memory limit the host read during that session (`pp_memory_get_budget`), and note whether Game Mode was active (C-0009 section 4, C-0005 section 2). Expected result: the peak footprint stays below the limit; record the limit value and the Game Mode state. This is criterion 3.
8. After each session ends, and again after signing out, confirm that Paneport deleted Valve's cached login state from the prefix, and record the list of files Valve's client wrote into the prefix, taken from the enumeration in the Dock host design document (M8.2) and confirmed on the device. Expected result: the recorded file list matches the design document, and the cached files are gone after the session ends and after sign-out (C-0007 section 3, C-0001 section 7 item 3). The page "Prefix files" of the test app takes the lists; arm it before the game starts ([dock-host.md](../dock-host.md) section 1.8). This is criterion 4.
9. Fill in the evidence record for each criterion and give the gate a verdict of Pass, Fail or Waived (C-0012 section 3). Only recelilious can waive it.

**Evidence record.** `docs/evidence/YYYY-MM-DD-l8-dock-alpha.md`, with the UTC date of the run in the file name (C-0012 section 4). It records: the gate (phase 4) and the build (commit hash and version); the device model identifier and the iOS version and build; the signing route (free or paid team), the sideloading tool and its version, and the installed values of `get-task-allow`, `com.apple.developer.kernel.increased-memory-limit` and `com.apple.developer.kernel.extended-virtual-addressing` (C-0009 section 4); the JIT enabler and its version, whether Game Mode was active, and the memory limit read during the run; for each criterion the steps, the expected and observed results, the metrics (median and 1% low frame rate, peak footprint, thermal state over time) and scrubbed logs; the list of files Valve's client wrote into the prefix; and the verdict, the tester as a project handle (`recelilious` or `Claude`, never a real name), and the date. It must never contain any personal data or secret listed in C-0012 section 4: no UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path. No Valve binary and no game file are ever attached (C-0001 section 7, C-0007 section 6).

**Integration session.** Once M8.1 to M8.4 are done, the L8 session wires their results together: it makes the library manager start a Dock session for a `dock` title (S8.0.1), connects the token channel (M8.2) and the helper policy (M8.1) to the session that M8.4 tunes, prepares the acceptance steps above and the evidence template (S8.0.2), and runs the checks that need everything together on the macOS harness (the Dock host against our stub DLL, plus the multi-process and launcher-service regressions). The full real-client path is verified only on recelilious's device, because Valve binaries never enter CI (plan section 7.6, C-0007 section 6). The session updates `docs/evidence/README.md` so the phase 4 row points at the new record (plan section 7.7).

**Small stages directly under this stage.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S8.0.1 | Dock session launch wiring | `src/Paneport.Core`, `src/Paneport.UI`, `src/native/host` | Logic and UI tests: a `dock` title starts a session that launches the Dock host first; a `direct` title still takes the direct path (C-0007 section 5) |
| S8.0.2 | L8 evidence template and gate update | `docs/evidence/` | Review checklist: the template carries every C-0012 section 4 field and the "never record" list, and the phase 4 row in `docs/evidence/README.md` is updated |

**Notes from earlier stages.**

- M8.3 (session log of 2026-11-23): the first title entries come with M6.6 and S7.0.3 rather than with M8.3, because no title had been tested on the device yet. The entries of the D6 titles that the gate uses pass `tools/CheckCompat.cs` in the `checks` job: a report names the gate's evidence record in the same change, and the rating counts only the reports of a release tag on a target device (`compat-db.md` sections 2.2 and 8.1).

**Session log.**

- **2026-12-22 (UTC), branch `docs/s8-2-1-dock-host-design`: S8.0.2, L8 evidence template and gate update.**
  - **Order.** The stage belongs to the integration session, after M8.1 to M8.4. It was written ahead, since it needs no code. The integration session checks the template's steps against the package before the run.
  - **Done.** The template [2026-12-22-l8-dock-alpha.md](../../evidence/2026-12-22-l8-dock-alpha.md), with every field of C-0012 section 4, the "never record" list, a part for each of the nine acceptance steps, a verdict for each of the four criteria, the metrics, and the table of the files that Valve's client wrote, with what to do when a file appears that the design does not list. In the [evidence index](../../evidence/README.md), the phase 4 row links the template and stays at "Not run", and the template has its row under Records.
  - **Left for the integration session.**
    - A way to list the prefix's files on the phone, by place and name and never by content. No page of Paneport does so yet, and the log holds counts only. Step 8 needs a list while the session runs, because a list from after the session cannot show what the cleanup deleted.
    - Step 8 expects the files to match the design document, whose table ([dock-host.md](../dock-host.md) section 1.2) holds login state only. The template lists every file and marks which are in that table; only those must be gone.
    - The brief gives no length for the "sustained run" of step 5 and does not say whether 720p is the game's setting or the size after upscaling. The template uses the 10-minute measurement and records the game's resolution, the render scale and the MetalFX setting.
  - **Verification.** Read against the check of S8.0.2: the fields and forbidden items of C-0012 section 4, and the phase 4 row. The personal-data scan passes, with `git diff --check` and the link check.
  - **Not yet verified on device.** Everything: the gate has not run.

- **2026-12-22 (UTC), branch `feat/s8-0-1-dock-launch`: S8.0.1, Dock session launch wiring, first part.**
  - **Done.** The app's side of [dock-host.md](../dock-host.md) sections 4 and 6: the exit codes and messages, the session's library folder with the drive `L:`, the Dock path of the launch flow with every way out, the offer of the client packages on the title page, and the wiring in the iOS head. The pin table is empty, so a Dock title says that this version does not support it yet, and nothing else changes for the player. session-flow.md section 3.4 is new.
  - **Decided under the delegation of 2026-12-22, not approved by recelilious.**
    - An old link `l:` that cannot be removed stops every launch in that prefix, a Direct one too, because the game would be shown another title's files.
    - The supported build is checked before the sign-in, which the design had the other way round.
    - Any launch stops a running download of the packages.
    - Quit on the Dock path stops the session and does not end the Dock host first.
    - Messages for failures that the design had none for (dock-host.md section 6).
  - **Corrected in the design.** The downloads do not go on after a Dock session: `GameDownloadHold` holds them until the app closes, as after every game.
  - **Open.**
    - `DockServices.IsTitleProcess` answers no until S8.1.4 reports the parent of a process.
    - The second part: a real launch, which needs S8.1.4, S8.1.5, an interface record and a pin.
  - **Verification.** Core, UI and Steam tests on Windows, where the drive's tests use junctions and another link name; only CI's Linux run uses the name `l:`. The iOS head compiles only in CI.
  - **Not yet verified on device.** Everything.

- **2026-12-22 (UTC), branch `feat/s8-0-1-dock-launch`: S8.0.1, page for the first tries.**
  - **Done.** The token branch of S8.2.4 is merged in, and one `HostDockTokenChannel` serves the hand-off and the launch flow. The developer menu of the device test flavor has the page "Dock first try" ([dock-host.md](../dock-host.md) section 10), over `DockTry` in Paneport.Core.
  - **Decided under the delegation of 2026-12-22, not approved by recelilious.**
    - Paneport.Core holds the flow and not the arguments `--try` and `--library`, which `tests/device` gives it; a test reads the assembly for them.
    - A try that ends before its session starts can be repeated without a relaunch.
    - C-0007 1.5 ([#216](https://github.com/recelilious/Paneport/pull/216)) says that no token is in the process in the first round. This is taken literally, decided under the delegation of 2026-12-22: the page starts nothing in a run of the app that ever had a secret of a Steam sign-in, and no sign-in can begin during the try. `SecureTokenStore` keeps the flag.
    - The names of the files that the library left are taken before the cleanup, which deletes some of them.
  - **Open.**
    - No candidate is set, and no build has the test version of `dockhost.exe` yet.
  - **Verification.** Core tests with made-up packages and a session that only records its calls. The page and its wiring compile only in CI, and the simulator walk opens the page without a candidate.
  - **Not yet verified on device.** Everything.

- **2026-12-22 (UTC), branch `feat/s8-0-1-dock-launch`: S8.0.1, the unpacking joined.**
  - **Done.** The unpacking of S8.2.3 is merged in. `DockClientPreparer` makes the client ready before each Dock session, and `DockTryUnpacker` does the same for the candidate of the first tries, both over `ClientInstaller` ([dock-host.md](../dock-host.md) section 7.2). They replace the two stand-ins.
  - **Joined by meaning.** The size of the screen, which MetalFX needs since S8.4.1, goes into a Dock launch too.
  - **Verification.** Core tests over zip files made in the tests. The wiring in the iOS head and in the test flavor compiles only in CI.
  - **Not yet verified on device.** Everything.
- **2026-12-22 (UTC), branch `feat/s8-0-1-dock-launch`: S8.0.1, the review's findings.**
  - **Done.** A password counts from its first character, also when it is never sent, and the password boxes are off while a try runs. Once a session has started, no fault and no cancellation leaves it running without a stop, in the try and in the launch flow. The games, the first try and the Console page share one `LaunchSession`. A package that is gone, one that does not match, and pinned content that this version cannot use have a message each. The redactor finds Steam IDs beside an underscore.
  - **Found.** `ClientCandidateTests.ACandidateGivesTheValuesThatItsPinsNeed` failed now and then because the test's zip files held the present time. They hold a fixed one now.
  - **Not verified.** The device flavor's wiring compiles only in CI, and nothing here ran on a device.

- **2026-12-22 (UTC), branch `feat/s8-0-2-prefix-file-list`, stacked on `feat/s8-0-1-dock-launch`: S8.0.2, the list of the prefix's files.**
  - **Done.** The device test flavor has the page "Prefix files" ([dock-host.md](../dock-host.md) section 1.8), with which step 8 can be recorded. The walk, the masking and the text are in `Paneport.Core/Prefixes`, and the first try's list of files uses the same walk and mask. The table of the login state moved from `ValveClientCache` to `ValveCacheTable` in Paneport.Core, because the text marks its files. The evidence template names the page in place of its pending note.
  - **Decided while building.**
    - No page can be reached while a game runs or after it, so the page is armed before the game and takes both lists by itself: the first a chosen number of seconds after the session began, the second once the launch flow's phase is Ended.
    - A masked name is a kind and a number that holds for one text, and never a hash.
    - The first try's list shows each file with its number, such as `ssfn<digits 1>`, where it showed `ssfn<digits> (2 files)`.
  - **Changed after a review (2026-12-22).** Eleven points in three groups.
    - The text says "Gone" only when the list could have named the file, tells an unreadable prefix from a missing one, and prints what became of the cleanup, which `GameSessionController` now keeps for every session.
    - The mask got the saved account's name and more forms of names, numbers and keys. `SecureTokenStore` got a method that gives the account's name alone and does not count as a secret of a sign-in.
    - A login file's own name stays readable in any place and is marked there, and names of the prefix template stay readable in theirs. For the second the page opens one file, Paneport's own list of the template's files.
  - **Open.**
    - The list after the sign-out follows a relaunch, which cleans too, so it cannot tell which cleanup deleted a file. The account's name is not known then and is not masked, which the text says at its top.
  - **Verification.** Core tests on made-up prefixes, one of which lists while files are written and deleted, and with the launch flow over fakes; a headless test of the page's view; a test that compares the table of section 1.2 with the code's. None of them can be skipped. The page's entry in the developer menu compiles only in CI.
  - **Not yet verified on device.** Everything: how long a list takes there beside a running game, and whether the ten seconds after the game are enough.
- **2026-12-22 (UTC), branch `feat/s8-0-2-prefix-file-list`: S8.0.1, the report of the first try.**
  - **Done.** The page "Dock first try" shows what the test build of `dockhost.exe` reports about its steps, in a fixed order, with the exit code of the report under that of the process. The first try captures the program's output for this; a normal Dock session still does not. `DockTryReportReader` takes only whole lines of the grammar in the Dock host design and counts the others.
  - **Decided while building.**
    - The host adapter writes captured lines to the app's log and hands them to the Console page and the run's record. So `IRuntimeHost.TakeProgramLines` gives them to one receiver before either, for the rest of the launch of the app, because a program that could not be stopped can still write. The native host itself writes none of them anywhere, so nothing native changed.
    - A report that breaks a rule as a whole is not shown. One that lacks its last line is shown with its last step.
  - **Open.** The host takes a carriage return before a line feed away and hands out an unfinished last line like a whole one, so the reader cannot refuse either.
  - **Checked against the program.** With `feat/s8-2-3-dockhost-core` merged, a test compares the reader with the expression of [dock-host.md](../dock-host.md) section 7.5 in both directions, and reads the expected output of every case of `--try` in `tests/runtime` with it. That is the output that the program is held to in CI, not a run on the phone.
  - **Not yet verified on device.** Everything: no `dockhost.exe` with the report has run under this page.

## M8.1 Multiple pseudo-processes

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L8 |
| Depends on | M4.3 |
| Size | XL |
| Branch | `feat/m8-1-multiple-pseudo-processes` |
| Decisions needed | None left of the eight questions of `docs/design/pseudo-processes.md` section 13, which recelilious answered on 2026-12-21. The text of the change of C-0007 section 6 (Q5) and each fork change still need recelilious's approval |
| Design documents | `docs/design/pseudo-processes.md` (written in this stage) |

**Goal.** Let more than one Windows process live at once in the single iOS process, so that a title and the helper programs it starts run together as pseudo-processes (C-0004 section 1). M4.3 brought up one Windows process in single-process Wine; this stage makes `CreateProcess` build a second pseudo-process with its own wineserver connection, and makes cross-process handles, waits, pipes, shared memory and exit codes work between them. There is no crash isolation, and the stage documents that.

**Scope.**

- In: an inventory of the per-process state in Wine's Unix-side libraries and a re-indexing of that state by PEB or TEB; emulated POSIX state for environment, working directory, file descriptors, `exit` and `kill`, held per pseudo-process; a `CreateProcess` path that creates a pseudo-process with its own wineserver connection; the classes of generated code that the host sets for each process, large for the title's program, medium for the Dock host and other children and small for helpers (Q4 (a)); the session's end when its last process that is neither a helper nor the Dock host ends (Q1 (b)); once a child is registered, the launched program's exit event at the server's report, and the report of a process left behind at the session's end, which the app shows as a notice (Q8 (c)); cross-process handles, waits, pipes, shared memory and exit codes; the helper policy layer that reads `blockedExecutables` from the title's compatibility entry (C-0008 section 2), refuses crash reporters by their exact names, the updaters that the entry names and, in every session, `steam.exe` and `steamwebhelper.exe` (once a change of C-0007 section 6 says so), forces Chromium-based helpers into single-process mode, and holds a built-in list of helper programs with an optional field of the entry that names a title's own (Q1 (b)); our own multi-process Win32 test programs, with the 25-child stress test in the harness's single mode and two small cases in pool mode (Q3 (a)); the fork and exec trap kept on.
- Out: the Dock host itself (M8.2); performance tuning and launcher-service titles (M8.4); any crash isolation between pseudo-processes; running a second iOS process or app extension (C-0004 section 1 forbids child processes and reserves extensions for research).

**Read first.**

- C-0004 section 1 (one iOS process, pseudo-processes, one session per launch) and section 2 (the Wine fork owns the single-process wineserver and pseudo-processes, and the dependency directions).
- C-0005 section 3 (the host and Wine fork bridge) and section 4 (the dispatcher owns the fault signals; the fork registers its fault handler through the bridge and never installs its own).
- C-0001 section 6 (originality: no code copied from Madeira, Playport or the other named products) and section 7 (compliance).
- C-0010 section 4 (code style inside the forks) and C-0003 section 4 (fork changes stay LGPL in `external/Paneport-wine`).
- Research: `docs/research/process_and_memory_model.md` (per-process state, address-space conflicts, the helper classes) and `docs/research/wine_on_ios.md`.
- Design document: `docs/design/pseudo-processes.md`, written in this stage.

**Deliverables.**

- `docs/design/pseudo-processes.md`: the inventory of per-process Unix-side state, the re-indexing plan, the POSIX state model, the `CreateProcess` design, and a statement that a fault outside the guest exception path ends the whole app, with the helper policy as the mitigation.
- `external/Paneport-wine` (fork changes on `paneport/M8.1`, with the submodule pointer moved on the stage branch, plan section 3.3): per-process re-indexing of Unix-side globals, POSIX state emulation, the `CreateProcess` path with a per-process wineserver connection, cross-process handles, waits, pipes, shared memory and exit codes, and the helper policy layer.
- `external/Paneport-dxmt` (fork changes on `paneport/M8.1`, with the submodule pointer moved on the stage branch): winemetal's event listeners get a slot in the process's record, a stop flag and a reap hook, so that a process with a D3D device can end (S8.1.4, [pseudo-processes.md](../pseudo-processes.md) section 7.5).
- `tests/win32/`: multi-process test programs that we write and build with llvm-mingw for x86-64 (a parent and children, pipes, named events, shared memory, and a 25-child stress test), plan section 7.2.
- `tests/runtime/`: harness cases that run the multi-process programs and assert that no `fork`, `exec` or `posix_spawn` was called (plan section 7.1).

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S8.1.1 | State inventory and design | `docs/design/pseudo-processes.md` | Review checklist: every per-process Unix-side global is listed with its re-indexing plan and its owning library |
| S8.1.2 | PEB and TEB re-indexing | `external/Paneport-wine` | Harness unit: two pseudo-processes report distinct PEB and TEB identity and distinct process ids |
| S8.1.3 | POSIX state emulation | `external/Paneport-wine` | Harness: environment, working directory, file descriptor table, `exit` and `kill` behave per pseudo-process, not process-wide |
| S8.1.4 | CreateProcess path | `external/Paneport-wine`, `external/Paneport-dxmt` | Harness: a parent starts a child pseudo-process with its own wineserver connection, with no `fork` or `exec`; each process gets its class of generated code by Q4 (a); the session ends when its last process that is neither a helper nor the Dock host ends (Q1 (b)); once a child is registered, the launched program's exit event comes at the server's report, and a process left behind at the session's end is reported for the app's notice (Q8 (c)); the pool cases `pool_children` and `pool_images` pass (Q3 (a)). [pseudo-processes.md](../pseudo-processes.md) section 11 lists every case of each small stage |
| S8.1.5 | Cross-process handles and waits | `external/Paneport-wine` | A `tests/win32` program shows a pipe, a named event, a shared-memory mapping and a wait on the child's exit code working across pseudo-processes |
| S8.1.6 | Helper policy | `external/Paneport-wine` | Unit: a program named in `blockedExecutables`, an updater among them, is refused, a crash reporter is refused by its exact name, `steam.exe` and `steamwebhelper.exe` are refused (the rule holds in every session; the unit check uses a session that is not a Dock session, because the Dock host comes with M8.2), a Chromium-based helper is forced into single-process mode, and a program on the built-in list of helpers or in the entry's field gets the small class and does not keep the session open (Q1 (b)) |
| S8.1.7 | Multi-process test programs | `tests/win32` | The programs build with llvm-mingw and run under the harness; the 25-child stress test completes in the harness's single mode (Q3 (a)) |

**Verification.** All automated and runnable without the iPhone, on the macOS `runtime` CI job (C-0011 section 4, added to C-0011 in M4.2 per plan section 8). This stage creates the `tests/runtime` multi-process harness cases and the `tests/win32` multi-process programs. Pass criteria: every multi-process program exits with code 0 and the expected output; the 25-child stress test holds 25 live child pseudo-processes in the harness's single mode, which has no pool, and each reaches its expected exit code, while pool mode gets the two smaller cases `pool_children` and `pool_images` (Q3 (a), [pseudo-processes.md](../pseudo-processes.md) section 11); the harness fails if any `fork`, `exec` or `posix_spawn` is observed (plan section 7.1); the AddressSanitizer-with-UndefinedBehaviorSanitizer and ThreadSanitizer builds are clean (C-0011 section 1).

**Done when.** The deliverables are merged, the verification passes in CI, `docs/design/pseudo-processes.md` exists (C-0012 section 1 item 8), and the change meets the definition of done in C-0012 section 1.

**Risks and fallbacks.** The list of per-process Unix-side globals is a long tail and some of it surfaces only under a real title; the design document keeps the inventory and the harness grows a case for each one found. There is no crash isolation, so one faulting pseudo-process ends the app; the helper policy removes the common crash sources (crash reporters, and the updaters that a title's entry names), and this is documented, not solved, here. A fixed-base x64 image can have only one live instance at a time; this stage records the limit, and M8.4 keeps launcher-service titles within it.

**Hands over to.** M8.2 (the Dock host runs as a pseudo-process and starts the game as another), M8.4 (launcher-service titles run a launcher and the game as pseudo-processes under the helper policy), and the L8 integration session.

**Notes from earlier stages.**

- M4.3 ([L4 brief](L4-first-windows-program.md), session logs of 2026-11-24 and 2026-11-25): [single-process-wine.md](../single-process-wine.md) section 11 lists the process-wide state of ntdll's Unix side, of the fork's `paneport.c`, which holds one launch, and what Wine sets in the host's process, among it the current folder, which each listing of a folder changes, and the scheduling policies of the guest's threads. `NtCreateUserProcess` still forks, which the harness's trap refuses and names, as in `fork from ntdll.so!spawn_process+0xd4`; the wineserver's own descriptors, those that it opens and those that it receives from clients, lack close-on-exec, while the copies that ntdll receives have it; each guest thread keeps a send right on its own Mach port for the life of the app; and a process runs one wineserver and one session (sections 4, 10 and 11).
- M6.1 ([L6 brief](L6-2d-game.md), session log of 2026-12-13): gamepads reach programs through XInput only, because the general path, a HID bus backend, needs `winedevice.exe` as a second process. Once this stage runs pseudo-processes, that path (Option A in `docs/design/input.md` section 5) becomes possible and would also serve DirectInput and RawInput.

**Session log.**

- **2026-12-15 (UTC), branch `docs/m8-1-pseudo-processes`, based on `main`: S8.1.1, the design ([#98](https://github.com/recelilious/Paneport/pull/98)).**
  - **Decisions.** None of recelilious's yet: the document asks eight questions (`docs/design/pseudo-processes.md` section 13). Its own choices: one record for each pseudo-process, which a guest thread finds through its thread data and a copy in its TEB, with no cost on the system call path beyond the test at its return that the end of a process needs (section 10.1); one views tree with an owner on each view and a reaper at a process's end; a budget of generated code for each process, in four classes, kept free but not a cap, with no change to FEX; first come, first served for the fixed base of `0x140000000`.
  - **Done.** `docs/design/pseudo-processes.md`, with an inventory of 604 rows of the seven Unix libraries and FEX's module (appendix A); its row in the design index; the status rows of M8.1 and S8.1.1.
  - **Verification.** Four readers (Sonnet 5.5) made the inventory through `gh api` at the pinned revisions, in memory; a script checked every row's symbol at its line, and every line that the document cites was checked in the source. A Fable 5.2 analysis answered how per-process state is found on the hot paths; its source claims were checked the same way. The personal-data scan, the check for non-ASCII text and the check of relative links passed locally.
  - **The review.** One high finding and eleven medium ones. A thread terminated inside a lock that stays shared would hang the other processes, so a thread of an ending process now leaves only at a safe point, with a lock depth, a sticky mark that every way back to guest code tests, and a reaper that never ends a thread; the Windows-visible end comes at once and the Unix side's end after the last thread (sections 5.4 and 10.1). It is a judge's synthesis of three designs from a design panel. Two checks of that version confirmed its core and found gaps, among them DXMT's event listener, which never leaves, the order of the reaper's steps and the exits that a thread makes itself under a lock; the document closes them and widens the gate of S8.1.4. `init_files` aborts a second start, and the load order's guard parses `env_list` again (section 4.6). The C++ and LLVM code linked into `winemetal.so` is named and left out of the rows. Budgets are kept free instead of capped. A stripped fixed-base image's process starts and then exits. The Dock host must not take `0x140000000`. The verification uses the sanitizer and harness steps that CI has. Mach send rights leak today. The pool's verdicts wait for a real game's size, and Q7 asks who decides K.
  - **Left.** The code of S8.1.2 to S8.1.6 waits for layout D2's run on the phone. S8.1.7's programs and the check of the Unix libraries' state could start before (question Q6).
- **2026-12-21 (UTC), branch `docs/m8-1-answers`, based on `main`: recelilious's answers to the eight questions ([#195](https://github.com/recelilious/Paneport/pull/195)).** Claude Opus 5.5 wrote the changes.
  - **Decisions.** recelilious answered the eight questions of `docs/design/pseudo-processes.md` section 13 on 2026-12-21, all as recommended ("all as suggested"). Q1 (b): a session ends when its last process that is neither a helper nor the Dock host ends, once such a process has run, and a set of helper programs is made. Q2 (b): an updater is refused only when the title's `blockedExecutables` names it, and crash reporters are refused by their exact names. Q3 (a): the 25-child stress test runs in the harness's single mode, with two small pool cases. Q4 (a): the host sets the classes of generated code, large for the title's program, medium for the Dock host and other children, small for helpers. Q5 (a): `steam.exe` and `steamwebhelper.exe` are refused by name in every session; recelilious accepted the direction, not a text, so the change of C-0007 section 6 goes through the contract process and is proposed separately (C-0012 section 2). Q6 needed no answer: the device sitting of L4 and L5, from 2026-12-17 to 2026-12-20, ran layout D2 as designed, so the fork's stages wait only for recelilious's approval of each fork change. Q7 (a): K comes from a new optional field of the title's entry, set from measurements, with K = 1 by default. Q8 (c): in a session that has registered a child the host posts the exit event at the server's report without waiting for the end of file, a session that ends with a process left behind shows a notice, and the order rule of the host's output changes for such a session.
  - **Done.** The answers are recorded where the design left them open: `pseudo-processes.md` sections 1, 5.4, 7.4, 9.2, 9.4, 9.5, 10.2, 11, 12 and 13, with a table of the answers in section 13 above the questions as they were asked. In this brief: M8.1's decisions, its scope, the checks of S8.1.4, S8.1.6 and S8.1.7, its verification and its risks, M8.4's risks, and notes for M8.2 and M8.4. [native-host.md](../native-host.md) section 5 and [interop.md](../interop.md) section 4 note the change of their order rule that S8.1.4 brings. No status changed.
  - **Verification.** The personal-data scan, the check for non-ASCII text and the check of relative links passed locally.
  - **The review.** One review (Sonnet 5.5): no high finding and two medium ones, both fixed. The brief now carries Q3's mode in S8.1.7's check and in the verification, and the commitments that the answers give S8.1.4 and S8.1.6 in its scope and checks. The six low findings are fixed too: why the unit check of the Steam refusal uses a session that is not a Dock session, the decision still pending on the text of C-0007's change, the path of the notice left to S8.1.4, the leftover open references to Q4 and Q7 in section 9.4, the device records of D2 named with the regions and the run, and `interop.md` among the passages of the order rule.
  - **Left.** The change of C-0007 section 6 for Q5, for recelilious's review. S8.1.7's programs and the check of the Unix libraries' state, which need no fork change. The fork changes of S8.1.2 to S8.1.6, each after recelilious's approval.

## M8.2 Dock host

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L8 |
| Depends on | M8.1, M7.1, M7.2 |
| Size | XL |
| Branch | `feat/m8-2-dock-host` |
| Decisions needed | None (the device check uses the D6 titles) |
| Design documents | `docs/design/dock-host.md` (written in this stage) |

**Goal.** Build the headless Dock host so that games needing a running Steam client can start while Valve's own code performs every ownership and DRM check (C-0007 sections 3, 5 and 6, C-0001 section 7). The Dock host loads Valve's genuine `steamclient64.dll`, signs in with the refresh token taken once through the bridge, checks the license, prepares CEG executables through Valve's client, and calls Valve's own launch function. Paneport touches neither the game files nor the DRM.

**Scope.**

- In: a design document that records the interface basis for each client build, written from permitted public sources only, with no disassembly and no decompiled code; a package downloader that fetches Valve's client packages on the device from Valve's official client update servers; the pin table `src/guest/dockhost/client-pins.json` keyed by SHA-256 and size, failing closed on an unknown build; `dockhost.exe`, a C17 x86-64 program built with llvm-mingw, that loads `steamclient64.dll` with `LoadLibraryExW`, signs in, checks the license, prepares CEG executables and calls Valve's launch function; the token channel through `pp_steam_set_token`, the bridge take-once entry and a Wine Unix call, with the host's copy zeroed after it is read or the session ends; deletion of Valve's cached login state at every app launch, at the end of a Dock session and at sign-out, with the file list enumerated; Paneport.Steam pausing its downloads and signing off while the Dock host is signed in, and reconnecting at session end.
- Out: loading `steam.exe` or the Steam web helper (never, C-0007 section 6); 32-bit titles that use the Steam API (unsupported at first, C-0007 section 6); the Steam overlay, Workshop and family sharing (C-0007 section 7); any Valve binary in CI (plan section 7.6); downloading or writing game content (the Dock host never does, C-0007 section 4).

**Read first.**

- C-0007 section 3 (sign-in, the refresh token, the token path through `pp_steam_set_token` and the bridge, deletion of Valve's cached login state), section 5 (classification and the Dock launch path, including CEG preparation) and section 6 (Dock host rules: pins, fail closed, interface definitions written by us, the reading ban on the named reference products, never `steam.exe` or the web helper, 32-bit Steam API unsupported).
- C-0005 section 2 (`pp_steam_set_token`, the in-memory token and its zeroing) and section 3 (the bridge take-once entry).
- C-0004 section 2 (the Dock host component and its dependency rule: it reaches the native host only through a call the Wine fork forwards over the bridge) and section 4 (the prefix path and the `runtime/` folder for downloaded client packages).
- C-0003 section 5 (vendor SDK headers and decompiled code forbidden), section 7 (reference-only products, including madeira-dock, Madeira and SteamRE/open-steamworks) and section 8 (Valve client components downloaded at run time, never committed).
- C-0001 section 6 (originality) and section 7 (compliance red lines).
- C-0009 section 4 (the `dockhost/` folder in the app bundle).
- Research: `docs/research/steam_integration.md` and `docs/research/steam_launch_single_process.md`, without the lines marked `[product source]`. Those lines summarize source files of existing products, in these two notes and in others, and whoever writes the Dock host, its design or an interface record skips every one of them (C-0007 section 6; [dock-host.md](../dock-host.md) section 9.4).
- Design document: `docs/design/dock-host.md`, written in this stage.

**Deliverables.**

- `docs/design/dock-host.md`: the interface basis for each supported client build (every interface slot and signature, and how it was established from permitted public sources), the sign-in, license, CEG and launch call sequence, the enumerated list of files Valve's client writes into the prefix, and the statement that nobody who wrote it read the source of madeira-dock, Madeira or their forks, SteamRE/open-steamworks or the Steamworks SDK headers (C-0007 section 6, C-0003 sections 5 and 7). It contains no disassembly.
- `src/guest/dockhost/`: the `dockhost.exe` source in C17, and `client-pins.json` with the SHA-256 and size of each supported client build.
- `src/native/host/` and `src/native/include/paneport/wine_bridge.h`: the host side of the token channel (the in-memory token, the bridge take-once entry, zeroing) and the session-end cache cleanup hook.
- `src/Paneport.Interop/`: the `pp_steam_set_token` binding.
- `src/Paneport.Steam/`: pausing downloads and signing off before the Dock host signs in and reconnecting afterward, and the cache deletion at app launch and at sign-out.
- `src/Paneport.Core/`: the on-device package download and pin verification for the client packages placed in `Library/Application Support/Paneport/runtime/` (C-0004 section 4).

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S8.2.1 | Design document and interface records | `docs/design/dock-host.md` | Review checklist: the interface basis per build is recorded from permitted sources only, with no disassembly and no code from the reference products (C-0007 section 6, C-0003 sections 5 and 7) |
| S8.2.2 | Package downloader and pin verifier | `src/Paneport.Core`, `src/guest/dockhost/client-pins.json` | Unit with fake packages: a package matching the pinned SHA-256 and size is accepted, any mismatch or unknown build is refused (fail closed) |
| S8.2.3 | Dock host core | `src/guest/dockhost` | Harness: `dockhost.exe`, built with llvm-mingw, loads a stub DLL we write that exports only test entry points, runs the sign-in, license and launch sequence against it, and refuses an unknown pin |
| S8.2.4 | Token channel | `src/native/host`, `src/native/include/paneport/wine_bridge.h`, `src/Paneport.Interop` | Unit: the take-once entry yields the token exactly once, the host copy reads as zero afterward, and the token never appears in a log line, a command-line argument, an environment variable or a registry value (C-0005 section 2) |
| S8.2.5 | Cache cleanup | `src/Paneport.Steam`, `src/native/host` | Unit on a fake prefix: planted login-cache files are deleted at app launch, at session end and at sign-out (C-0007 section 3) |
| S8.2.6 | Steam service coordination | `src/Paneport.Steam` | Unit with fakes: downloads pause and the service signs off before the Dock host signs in, and reconnect when the session ends (C-0007 section 4) |
| S8.2.7 | CEG preparation | `src/guest/dockhost` | Harness against the stub: the CEG-preparation request is issued through the client interface and the stub records it; real CEG is a device check |

**Verification.** Automated and runnable without the iPhone. The `dotnet` job runs the Paneport.Core, Paneport.Steam and Paneport.Interop unit tests with hand-written fakes (C-0011 section 1). The `runtime` job builds `dockhost.exe` with llvm-mingw and runs it against a stub `steamclient64`-shaped DLL that we write, which exports only test entry points and carries no Valve interface definitions copied from anywhere (C-0001 section 6, C-0003 section 5). This stage creates: the fake client packages and the pin-verifier tests, the token-zeroing tests, the cache-cleanup tests on a fake prefix, the Steam-coordination tests, and the stub DLL and its harness case. Pass criteria: the pin verifier accepts the matching fake package and fails closed on any mismatch or unknown build; the token is readable once and then zero; the planted cache files are removed at launch, session end and sign-out; `dockhost.exe` loads the stub, runs the call sequence and refuses an unknown pin; and no Valve binary is present anywhere in CI (plan section 7.6). The real `steamclient64.dll` runs only on recelilious's device (a device check), recorded in the L8 evidence, together with the confirmed list of files Valve's client wrote into the prefix. Adding a client build to `client-pins.json` is a reviewed change with its own evidence record of a Dock launch on that build (C-0007 section 6).

**Done when.** The deliverables are merged, the automated verification passes in CI, `docs/design/dock-host.md` exists and meets C-0007 section 6, and the change meets the definition of done in C-0012 section 1. The real-client path is marked "not yet verified on device" in the pull request until the L8 evidence record exists (C-0012 section 1 item 9).

**Risks and fallbacks.** The client interface layout is undocumented and Valve can change it on any client update, so the Dock host is pinned per build and fails closed on an unknown one; the design document must establish each build's interface basis from permitted public sources only. The exact client-update download endpoint and package file names, the exact set of files Valve's client writes into the prefix, and the session-root arrangement that launches `dockhost.exe` are to be confirmed in this stage and recorded in `docs/design/dock-host.md`. Whether Paneport.Steam and the Dock host can both stay signed in at once is to be confirmed by a device test and then by a change to C-0007 (C-0007 section 4); the default remains pause and sign-off. If the Dock approach fails on the device, recelilious decides on a fallback and C-0007 and C-0004 change first (C-0007 section 2).

**Hands over to.** M8.4 (performance tuning and launcher-service titles run through the Dock session) and the L8 integration session and its phase 4 gate.

**Notes from earlier stages.**

- S9.1.1 ([L9 brief](L9-first-release.md), M9.1 session log of 2026-11-19): every file that this stage adds to the bundle needs a rule in `eng/release/bundle-components.json`, or the `ios` job warns, and a rule for a new component needs its texts there, such as a fork's license files as `{ "repository": "external/..." }`, or the job fails; a new NuGet package of the app needs a row of `eng/license-map.json` and texts too. `licenses/` at the root of the bundle belongs to the notices generator (`docs/design/release-engineering.md` sections 1 and 5).
- M9.1 ([L9 brief](L9-first-release.md), session log of 2026-11-23): the `release` job of `.github/workflows/release.yml` builds the main app with the steps of the `ios` job, the Wine runtime of M4.4 included since 2026-12-03. A stage that puts into the bundle files that a build step makes, such as the libraries of a fork or the Dock host, adds that step to both jobs in the same change. Both jobs run the full package scan on what ships: no debug symbols, no path of the job's checkout, no file of a kind that C-0009 section 4 excludes, and a reviewed entry in `eng/release/scan-allowlist.json` for every other hit (`docs/design/release-engineering.md` section 9).
- M2.3 ([L2 brief](L2-phase-0-gates.md#m23-steamkit2-on-the-device), session log of 2026-11-21): Paneport.Steam signs in for a refresh token of the SteamClient platform type, and whether Valve's client accepts it is for this stage to confirm. The session's sign-off keeps the saved sign-in when the service does not delete it, a resume logs on again, and a logoff with `LoggedInElsewhere` ends the session without taking it back. Steam allows one session per logon ID and public address, so both clients signed in at once may need a logon ID of their own ([steam-service.md](../steam-service.md) sections 4, 5 and 14).
- M6.5 ([L6 brief](L6-2d-game.md#m65-game-import-and-session-flow), session log of 2026-12-04): the launch flow is `GameSessionController` with its configuration in `GameSessionConfig`; it takes the Direct path only (`docs/design/session-flow.md` sections 3 and 4).
- M7.1 ([L7 brief](L7-steam-library.md#m71-sign-in-library-and-downloads), session log of 2026-12-13): `ISteamLibrary.HoldAsync` stops the active download and returns once it has stopped, for the time that the Dock host needs Paneport signed off; `AddSignOutStep` registers the step that deletes the cached state of Valve's client, which runs after the downloads stopped and before the token is deleted (`library-and-downloads.md` sections 12 and 15).
- M7.1 ([L7 brief](L7-steam-library.md#m71-sign-in-library-and-downloads), session log of 2026-12-13): the library folder has the layout of a Steam library folder, with `steamapps/appmanifest_<appid>.acf` and `steamapps/common/`; Paneport's own files lie in `.paneport/` beside `steamapps/`. The manifest's fields and flags were written without a check against Valve's client, which this stage makes (sections 6, 14 and 17).
- M7.2 ([L7 brief](L7-steam-library.md#m72-classification-and-direct-launch-of-steam-titles), session log of 2026-12-16): `GameSessionController` starts a Steam title only when `SteamLaunchDecision` gives Direct, and refuses any other with the decision's reasons through `LaunchRefusal`; the title page shows a Dock title with its reasons and no Play button. The Dock path takes over at that refusal (`docs/design/steam-classification.md` sections 8, 9 and 11).
- M8.1 ([pseudo-processes.md](../pseudo-processes.md), recelilious's answers of 2026-12-21, section 13): a session ends when its last process that is neither a helper nor the Dock host ends, once such a process has run. So the Dock host does not keep a session after the game and is ended with it, and a Dock host that ends before any game has started ends the session; the steps of C-0007 sections 3 and 4 at the end of a Dock session come then (sections 7.4 and 12). On the Dock path the first program that the Dock host starts that is not a helper gets the large class of generated code, and the Dock host the medium one (section 9.2). `steam.exe` and `steamwebhelper.exe` are refused in every session once a change of C-0007 section 6 is accepted (section 10.2). The design also asks this stage to link the Dock host at a base other than `0x140000000`, lld's default, so that the game keeps that range (section 5.2).

**Session log.**

- **2026-12-21 (UTC), branch `feat/s8-2-6-dock-steam-handoff`, based on `main` at `bd13e5ae`: S8.2.6, Steam service coordination.**
  - **Decision.** recelilious answered "do them in parallel" on 2026-12-21, which allowed S8.2.2, S8.2.5 and S8.2.6 to start before M8.1 is done. The stage needs nothing of the Dock host itself.
  - **Done.** `IDockSteamHandoff` and its stub `NoDockSteamHandoff` in `Paneport.Core/Steam`, and `DockSteamHandoff` with `SteamService.SignOffKeepingSignInAsync` in `Paneport.Steam`, created by `SteamServices.CreateDockHandoff` and reachable as `AppServices.DockSteam` for the Dock launch wiring of S8.0.1. The hand-off holds the downloads ("A game is using Steam."), signs the session off and keeps the saved sign-in, and the lease's disposal resumes and releases the hold right after the resume has started. While a lease is active, `ResumeAsync` logs on to nothing and answers `NothingSaved`; a return to the foreground does nothing; a second lease is refused. The reasons are in [steam-service.md](../steam-service.md) section 4 and [library-and-downloads.md](../library-and-downloads.md) section 12.
  - **Verification.** Locally, on Windows: the Steam and Core test projects pass, over fakes, with no network and no clock wait. The new tests cover the order of hold and sign-off, the kept saved sign-in, the resume and the release at disposal, a failed and a cancelled sign-off, a sign-out by the user during the lease, the blocked resume and foreground return, the single lease and a log with no secret.
  - **Not yet verified on device.** How Valve's client signing in beside Paneport's session behaves, and LoggedInElsewhere. A sign-in that the user starts during a lease is not blocked, which is an open item (steam-service.md section 15).

- **2026-12-21 (UTC), branch `feat/s8-2-5-valve-cache-cleanup`, stacked on `feat/s8-2-6-dock-steam-handoff`: S8.2.5, Cache cleanup.** The branch is stacked on S8.2.6, which is not merged; it merges after it.
  - **Decision.** The coordinator relayed an agreement of 2026-12-21 that the deletion runs from .NET and not from `src/native/host`, which the brief names. It runs when the session ends and at the next app launch, which covers a crash. No host ABI, bridge member or fork number is taken, and no contract changes. A second condition: the table holds login state only. A file enters it only if a public source says that it can hold a credential, a token or a secret derived from one, and each entry names its source; no registry value enters, so no registry edit happens.
  - **Done.** `ValveClientCache` in `Paneport.Steam/Dock` holds the table (`ssfn*` directly in the client folder, `config/config.vdf`, `config/loginusers.vdf` and `local.vdf` in the client folder, and `AppData/Local/Steam/local.vdf` under each Wine user folder) and the deleter, with the client folder as a parameter whose default `drive_c/Program Files (x86)/Steam` is a placeholder until S8.2.1 and S8.2.3 choose it. It deletes only regular files, follows no link or reparse point at any step, never deletes a folder, never touches `userdata/` or `steamapps/`, counts what it deleted, skipped and could not delete, and logs counts and exception types only. `IValveClientCacheCleaner`, `ValveCacheCleanResult` and the stub `NoValveClientCacheCleaner` are in `Paneport.Core/Steam`. The triggers: `AppStart.TryStart` cleans every prefix before the shell starts; `GameSessionController` cleans the session's prefix after the stop call returned, never after a failed stop; the iOS head registers `RegisterSignOutStep` with `AddSignOutStep` where it creates the library. `AppServices.ValveCache` carries the cleaner. The design is [dock-host.md](../dock-host.md) section 1, with the open items kept out of the table.
  - **Verification.** Locally, on Windows: the Steam and Core test projects pass, over temporary prefixes of synthetic files, with no network and no clock wait. The new tests cover each of the three triggers, files under `userdata/` and `steamapps/` and an unlisted `config/DialogConfig.vdf` that survive, the non-recursive `ssfn*` match, folder links and a prefix link that are not followed, a missing client or users folder, several prefixes at launch and sign-out against one at session end, a file that fails to delete without stopping the others, and a log with counts and no path. The iOS head's change could not be built on this workstation (no iOS workload) and is checked by the `ios` job.
  - **Not yet verified on device.** Whether Valve's client under Wine writes these files, in these places, and whether the Windows `local.vdf` is in the client folder, under the user folder, or both; whether other files hold login state. The file list and the deletion are unconfirmed until the L8 device run (step 8 of the acceptance steps).

- **2026-12-21 (UTC), branch `feat/s8-2-2-client-pins`, stacked on `feat/s8-2-5-valve-cache-cleanup`: S8.2.2, Package downloader and pin verifier.** The branch is stacked on S8.2.5, which is stacked on S8.2.6; none is merged, and they merge in that order.
  - **Done.** `src/guest/dockhost/client-pins.json` (schema 1, `updateServer`, and no build) ships as an embedded resource of `Paneport.Core` with the name `Paneport.ClientPins.json`, so it needs no bundle file or rule; `REUSE.toml` covers its license. In `Paneport.Core/Dock`: `ClientPinReader`, which refuses the whole table for a bad schema or update server, build id, file name, size (1 byte to 1 GiB), hash, or for an unknown, repeated or missing property; `ClientPinTable` and `ClientPins.LoadShipped`; `ClientPackageVerifier`, which refuses with no supported build, unknown build, unknown file, size mismatch or hash mismatch; and `ClientPackageDownloader` over the ports `IClientPackageSource` and `IClientPackageFiles`, with `HttpClientPackageSource` and `PhysicalClientPackageFiles`. Packages go to `runtime/steam-client/<build id>/`, are streamed to a partial file with an incremental SHA-256, cut off once more than the pinned size arrives, and renamed only after the check; there is no resume. Nothing is wired into the UI or the launch path. The design is [dock-host.md](../dock-host.md) section 2.
  - **Sources and open facts.** Public write-ups only, listed with their status in dock-host.md section 2.4. The update host and the Windows package names are unconfirmed, the `.vz` format is unknown (so unpacking and pinning the unpacked `steamclient64.dll` come later), and it is unknown whether old packages stay downloadable. Line 49 of `docs/research/steam_launch_single_process.md` is not used as a source, because it came from a reference-only product's source code. Reading Valve's public manifest awaits recelilious's decision, asked on 2026-12-21. No request was sent to a Valve server and nothing was downloaded.
  - **Verification.** Locally, on Windows: the Paneport.Core.Tests project passes, over fake packages of random bytes with pins computed in the test, with no network and no clock wait. The new tests cover each rule of the reader, the verifier's five refusals, a matching package, a shorter and a longer stream (the longer one cut off early), a changed byte, an unknown build and file refused before any request, the partial file after a failed transfer, a failed move and a cancellation, a verified file skipped and a corrupt one fetched again, the URL, the shipped table loading empty and failing closed, and the `HttpClient` adapter over a fake handler.
  - **Not yet verified on device.** A real download from Valve's servers, and a real pin. The table stays empty until S8.2.1's interface record and an evidence record bring the first build (C-0007 section 6).

- **2026-12-22 (UTC), branch `docs/s8-2-1-dock-host-design`, stacked on `feat/s8-2-2-client-pins`: S8.2.1, the design without interface records.**
  - **Done.** `dock-host.md` sections 3 to 10: who does what, a Dock session from start to end with its time limits, where things are inside Windows, the token's path, the exit codes with the messages for the player, the parts and which stage builds them, CEG, what an interface record holds, what the permitted sources give, the reading statement, and what only the iPhone shows. Section 2.4 now rests on Valve's public manifest, read once in memory on 2026-12-22 at 06:33 UTC with a generic client name; no package was requested and no copy kept.
  - **Decided under the delegation of 2026-12-22, not approved by recelilious.** The coordinator allowed the one read of the manifest. The stage chose: pins name the plain zip, never the `.vz` form; a build pins `steamclient64.dll` as well as its packages; `dockhost.exe` reports only by its exit code; its record table is compiled in and starts empty; the drive `L:` is a library folder that the app makes for each Dock session and that shows this title only; a title whose `ceg` is unknown is launched without a CEG preparation, as C-0007 section 5 is worded; the end of the session, not of the launched program, ends a Dock launch in the app.
  - **Open.** The permitted sources give no position or signature of the client's own interfaces (`dock-host.md` section 9.3), so S8.2.1 has no interface record and the Dock path refuses every start. Whether the sources get wider is recelilious's decision and a change of C-0007 section 6 first. The design asks three things of M8.1 (`dock-host.md` section 7.3): the parent's handle in process events, a short bounded wait before the Dock host is ended, and the install folder's Windows path for the helper policy.
  - **Not yet verified on device.** Everything in `dock-host.md` section 10.

- **2026-12-22 (UTC), branch `feat/s8-2-4-token-channel`, based on `main` at `d2a74f01`: S8.2.4, Token channel.** It holds #206 and #215, after which it merges.
  - **Decision.** The coordinator gave the design: a host copy that the Dock host takes once through the bridge, an export of the fork's ntdll, and a managed port. Its design review added that every failed `pp_session_start` zeroes the token, that a session that has begun takes no further token, and that the managed port has a clear that never throws. No contract changes.
  - **Done.** `pp_steam_set_token` in `paneport/steam.h` (interface 1.21) and `take_steam_token` (bridge version 9), both over `steam_token.c` ([native-host.md](../native-host.md) section 7.3); `__wine_paneport_take_steam_token` in ntdll, on the Wine fork's branch `paneport/S8.2.4` at `f8a2be69`, which holds L6's `16aba4d` too ([single-process-wine.md](../single-process-wine.md) section 7.1), with the entry header still at version 4; `HostSteam.SetToken` and `HostSteam.ClearToken`; and `IDockTokenChannel` with `IDockSteamHandoff.HandTokenOverAsync`, which hands the saved token over while a Dock lease is active ([steam-service.md](../steam-service.md) section 5). Nothing calls the hand-over yet: the launch wiring of S8.0.1 does, after it took the lease and before it starts the session.
  - **Verification.** Locally: the Steam tests and the stubs' tests pass on Windows. The 17 cases of `test_steam_token.c` pass on Linux against stand-ins for the host's Apple parts, also with the address, undefined behavior and thread sanitizers. The fork's PE file compiles for ARM64, ARM64EC and x86-64, and its Unix file for Linux, where a driver of its own checked the answers and the zeroed buffer. `steam_token.exe` builds with the pinned llvm-mingw. Only CI builds the host, the binding tests, the fork and the iOS head, and only the `runtime` job runs the harness case `steam_token`, in which an x86-64 program takes the token.
  - **Not yet verified on device.** The whole way on an iPhone, and that Valve's client accepts the token.
- **2026-12-22 (UTC), branch `feat/s8-2-3-client-unpack`, on top of the design branch: S8.2.3, the unpacking of the client.** The other part of the stage, `dockhost.exe`, is built on a branch of its own.
  - **Done.** `ClientInstaller` in `Paneport.Core/Dock` unpacks the verified packages of a pinned build into a prefix through a staging folder, writes the marker last, keeps the client's own files, and checks the unpacked programs before each session ([dock-host.md](../dock-host.md) section 7.2). A build in `client-pins.json` now also pins its library (`library`) and the SHA-256 of the list of its unpacked files (`unpackedListSha256`, section 2.5). The file still lists no build, and nothing calls the installer yet; S8.0.1 does.
  - **The review.** It found four high, four medium and five low problems, and all are fixed. The check had let pass a link in the form in which Wine keeps one, a link without a program's name, a second folder on the way that differs only in case, and a forged list. A blocked client folder had no way out, programs under other names were not repaired, a folder could not become a file, and a changed prefix marker threw. The rest were the order of the list and the moves, limits, missing tests, and folders that the tests left behind: on Windows a recursive delete fails on a folder that holds a junction.
  - **Decided under the delegation of 2026-12-22, not approved by recelilious.** The coordinator chose the pin of the list and the refusal of every link. The stage chose: the list is text of its own form; the client's `userdata/` and `steamapps/` are left alone also when they are links; the list of a build that is no longer pinned still names files to delete, and nothing else; a prefix whose `dosdevices/c:` leads elsewhere is refused.
  - **For the first round on the iPhone.** A candidate build, which only code can make, is unpacked without the two values that nobody knows yet, and the result states them.
  - **Verification.** Locally, on Windows, over zip files made in the tests: a stop and a cancel at every step, damaged zip files, every refusal, and the client tests once more in a folder that tells names apart by case. Tests with a link to a file and with a real `dosdevices/c:` are skipped here, because this machine cannot make either.
  - **Not yet verified.** The two kinds of skipped tests, until a system runs them that can make such links. On the device: how Valve's packages name their entries, and whether the client writes programs of its own into its folder, which the check would delete.

- **2026-12-22 (UTC), branch `feat/s8-2-3-dockhost-core`, stacked on `feat/s8-2-4-token-channel`: S8.2.3 and S8.2.7, the first part of each.**
  - **Decision.** The coordinator relayed on 2026-12-22 that recelilious has decided on the sources of an interface record (option C, [#216](https://github.com/recelilious/Paneport/pull/216)), and asked for the mode `--try` for its first tries, in the device test flavor's build of the program alone.
  - **Done.** `dockhost.exe` in `src/guest/dockhost`: all steps of `dock-host.md` section 4.3 through a port to the client's library, `--prepare` between license and launch among them, the exit codes of section 6 and a watchdog thread that keeps the limits. Its record table is empty, so it refuses every library. The test build and a stub client of our own are in `tests/win32/dockhost`; `eng/mac/build-dockhost.sh` builds everything and checks that the program that ships holds neither a test implementation nor that mode, keeps off the game's base and prints nothing. A mode `--try` for the first tries on the iPhone (section 10) checks the library against a size and hash from the app, loads it, gets a client object and shuts it down, without a token. The `runtime` job runs 56 cases, and the `ios` job compares the two programs that it bundles with those that the cases ran. The main app bundles the program that ships as `dockhost/dockhost.exe`, and the device test flavor the variant with `--try`; the `ios` job builds both, the release workflow the first, and `tools/CheckBundle.cs` tells them apart. The design is [dock-host.md](../dock-host.md) section 7.4.
  - **Found.** A new thread waits for the loader's lock before its first line, so a watchdog that starts just before a library that blocks in its load never runs. The program waits until the watchdog runs. The folders of `AddDllDirectory` count only when the default search order includes them, so that order is `system32` and those folders.
  - **After the review.** Once a library may have been loaded, the program ends only through `TerminateProcess` from the thread that decided the code, because a library that blocks or ends the process at its detach could hang the session or replace the code. An exception filter, a value in fiber-local storage and a TLS callback overwrite the token when the library faults or calls `ExitProcess` during the sign-in call, as a best effort (`dock-host.md` section 7.4). Our Wine does not call a program's TLS callbacks at the end of a process, so there the storage does that work.
  - **Verification.** Locally, on Windows without Wine: 53 of the 56 cases and six more pass with `tools/RunDockHostCases.cs`; clang-format and clang-tidy 23 report nothing. Defects planted on purpose, such as an ignored hash, a load before the check, a token that is kept, a library that is unloaded at the end, a missing callback, a wrong order of the steps and four kinds of text output, each fail a case or a check. The other three cases, which take the token from the native host through S8.2.4's export, the cases under Wine and FEX, and the build of the app run only in CI.
  - **Open.** The second part of both stages needs an interface record that the device has confirmed, so the unpacking of the packages, the pin of the library and a real client are still to come.
  - **Not yet verified on device.** The time limits in translated code, and everything about Valve's library.

## M8.3 Compatibility checks and reports

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L8 |
| Depends on | M6.4; D8 |
| Size | M |
| Branch | `feat/m8-3-compatibility-checks` |
| Decisions needed | D8 (whether the JsonSchema.Net license terms are acceptable; if not, another validator is chosen, C-0011 section 5). D8, decided 2026-11-23: a validator of our own; C-0003 1.10 and C-0011 1.5 record it ([#49](https://github.com/recelilious/Paneport/pull/49)) |
| Design documents | None new; extends the compatibility database core from M6.4 |

**Goal.** Add the CI compatibility check that enforces C-0008 and the reports that link evidence records, so that every title file in `compat/titles/` is validated and the launch, allow-list and rating rules hold before a change merges (C-0008 section 5, C-0011 section 1).

**Scope.**

- In: the validator, built on JsonSchema.Net or an alternative chosen under D8 (C-0011 section 5; D8 chose a validator of our own, in `tools/CheckCompat.cs`), that validates every `compat/titles/*.json` against the title schema; the rule checks of C-0008 section 5 (file names match the `id`, and the launch and allow-list rules); the rating computation of C-0008 section 3 using `targetDevices`; failing fixtures that each break exactly one rule; reports that link evidence records; adding the check to the `checks` CI job; and the first title entries for the titles tested so far.
- Out: changing the title schema or adding fields (that belongs with M6.4 or a schema change under C-0008 section 5); device testing of titles (that is the L8 gate and M8.4); the `ios-builds.json` schema check (M6.4 and C-0006 section 6).

**Read first.**

- C-0008 section 2 (the fields), section 3 (ratings and the `targetDevices` computation) and section 5 (the launch, allow-list, file-name and CI rules).
- C-0011 section 1 (the compatibility-data test level), section 4 (the `checks` job on Ubuntu) and section 5 (JsonSchema.Net registered as under review until D8). Since C-0011 1.5 ([#49](https://github.com/recelilious/Paneport/pull/49)), section 5 says that the compatibility check uses no schema library.
- C-0003 section 6 (the register entry for JsonSchema.Net and its license terms). C-0003 1.10 ([#49](https://github.com/recelilious/Paneport/pull/49)) dropped that entry, since Paneport does not use the package.
- C-0007 section 5 (the classification the `drm` and `launch` fields record).
- Research: none specific; the schema and loader from M6.4 are the basis.

**Deliverables.**

- `tools/`: the C# file-based compatibility validator that implements C-0008 section 5 and the rating rule of C-0008 section 3, run with `dotnet run`.
- `tests/`: failing fixtures, each breaking exactly one rule (a bad schema value, a file name that does not match its `id`, an illegal `launch` value, a forbidden allow-list entry, a `rating` that differs from the computed one).
- `.github/workflows/`: the compatibility check added to the `checks` job (C-0011 section 4).
- `compat/titles/`: the first entries for the titles tested so far, each linking its evidence record.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S8.3.1 | Validator | `tools/` | Unit: a valid title file passes schema validation against `compat/schema/title.schema.json` |
| S8.3.2 | Rule checks | `tools/` | Unit: the file-name, launch and allow-list rules of C-0008 section 5 are enforced, including refusing a `local-` file that shows a Steam marker |
| S8.3.3 | Rating computation | `tools/` | Unit: the rating is computed from the reports using `targetDevices` (C-0008 section 3), and a file whose `rating` differs is rejected |
| S8.3.4 | Failing fixtures | `tests/` | Each fixture fails the check for exactly one rule and for no other |
| S8.3.5 | First entries | `compat/titles/` | The entries validate, the file names match their `id`, and each report links an evidence record |

**Verification.** Automated and runnable without the iPhone, on the `checks` CI job (Ubuntu, C-0011 section 4). This stage creates the validator and the failing fixtures. Pass criteria: the job passes on the valid set (every `compat/titles/*.json` is schema-valid, each file name matches its `id`, the launch and allow-list rules hold, and each `rating` equals the computed result) and fails on each failing fixture, with the failure naming the one rule that fixture breaks. The check uses only synthetic data; no game file or Valve binary is committed (C-0011 section 1, plan section 7.6).

**Done when.** The validator and fixtures are merged, the `checks` job runs the compatibility check and passes on the valid set and fails on every fixture, D8 is recorded (and the chosen validator's license is registered under C-0003), and the change meets the definition of done in C-0012 section 1.

**Risks and fallbacks.** D8 may rule the JsonSchema.Net NuGet terms unacceptable; then the validator uses a library whose package is under an allowed license, chosen under C-0011 section 5, and C-0003 is updated (plan section 8). D8 chose a validator of our own instead, on 2026-11-23, and C-0003 1.10 and C-0011 1.5 record it ([#49](https://github.com/recelilious/Paneport/pull/49)). The rating rule in C-0008 section 3 is precise about ties (the lower rating wins when target devices disagree on the highest release); the fixtures must cover that case.

**Hands over to.** The L8 integration session (the first title entries back the gate) and every later title entry and report.

**Notes from earlier stages.**

- M6.4 ([L6 brief](L6-2d-game.md#m64-compatibility-database-core), session log of 2026-10-31): `compat-db.md` section 9 lists where the schema and the app's loader differ: `512.0` is an integer to JSON Schema, `format: date` asserts only in validators that assert formats, and `$` in .NET patterns also matches before a final line break. The models in Paneport.Core and `$defs/targetDevices` are ready for the rating check.

**Session log.**

- **2026-11-23 (session 1).** The title check, on #40's head `9f4d3e4`, before #40 merged.
  - **Done.**
    - D8: asked "For D8, use our own small JSON Schema validator instead of JsonSchema.Net?", recelilious answered "Use our own" on 2026-11-23. Plan section 4.2 records it, and plan section 8 the contract changes it brings.
    - `tools/CheckCompat.cs`, which M3.1 wrote for `compat/ios-builds.json`, also checks every title file of `compat/titles/` (S8.3.1 to S8.3.3). It reads each file as the app's reader does, validates it against the title schema with the validator, which gains the keywords that the title schema uses and gives each pattern its ECMA-262 meaning, and checks in code the file name, the launch and allow-list rules, the rating and the evidence records ([compat-db.md](../compat-db.md) sections 2.2, 8.1 and 9).
    - `tests/compat/` (S8.3.4): 9 valid title files and 36 fixtures that each fail exactly one rule.
    - S8.3.5: no title has been tested on the device yet, so `compat/titles/` holds no entry. M6.6 and S7.0.3 add the first ones; the L6 and L7 briefs and this brief's notes for L8 say what the check asks of them.
    - compat-db.md sections 2.2, 8.1 and 9, the READMEs of `compat/titles/`, `tests/` and `tests/compat/`, and two test comments of M6.4 that waited for M8.3.
  - **Verification.** On the workstation: the self-test, 379 cases after the review's fixes; the check of the repository; `dotnet format whitespace tools`; the personal-data scan; and the license check. Each of 25 mutants of the check fails a case. An independent review of the tool found no serious defect and seven small ones. Six are fixed in `97ed608`, which 12 more mutants pin; the seventh, R40IV1, is in the reading of `compat/ios-builds.json`, which #40 owned.
  - **Decisions.**
    - The rating ([compat-db.md](../compat-db.md) section 2.2): for each target device its latest report on the highest release counts, the one with the latest date and, of two on one date, the later in the list; the lowest of those wins. A pre-release tag counts as a release tag, ordered by Semantic Versioning 2.0.0. Each model identifier counts as a device, so the two identifiers of the iPhone 18 Pro Max count as two, and where they disagree the lower rating wins.
    - The check does not use Paneport.Core, though C-0004 section 2 would allow it, so that it and the app's reader check each other ([compat-db.md](../compat-db.md) section 8.1).
  - **Left.** The contract draft for D8 and `tests/compat/`, on the local branch `contract/m8-3-own-validator`, which recelilious reviews: C-0003 1.10, C-0011 1.4 and C-0004 1.3.
- **2026-11-24 (session 2).** Pull request [#44](https://github.com/recelilious/Paneport/pull/44), rebased onto main `301471e`, which holds [#40](https://github.com/recelilious/Paneport/pull/40) and [#43](https://github.com/recelilious/Paneport/pull/43).
  - **Done.**
    - The rebase keeps #40's rules of the validator and its 60 cases. Each schema has a vocabulary, the keywords and annotations that it uses now, and may use no other: the list's schema still refuses `enum` and `$comment`, which the title schema uses. A case checks that each schema uses all of its vocabulary and that the validator implements nothing that no schema uses. The title schema loads through #40's loader, and `$comment` must be a string. The rebase merged #40's two fix rounds into the first and third commits, so no commit drops one of its rules.
    - R40IV1, which the coordinator gave this stage: `compat/ios-builds.json` is read through `JsonText.Read`, as the title files are, so half a surrogate pair no longer crashes the tool, and a syntax error is named by its line and byte, never by the file's text (`3577c5c`).
    - The documents that #40 wrote for the check: tools/README.md, [repository-checks.md](../repository-checks.md), [jit.md](../jit.md) section 9, the READMEs of `compat/`, `compat/schema/` and `.github/workflows/`, and the comments of ci.yml. [compat-db.md](../compat-db.md) section 8.1 says that the validator is #40's, with a vocabulary for each schema.
    - S8.3.1, S8.3.2, S8.3.3 and S8.3.5 are Done.
  - **Verification.** On the workstation, the self-test passes 427 cases, the check of the repository passes, and `dotnet format whitespace tools`, the personal-data scan and the license check are clean. Each of 7 mutants of the merge with #40's rules and 2 of R40IV1's fix fails a case. The runs of CI on the final head are in [#44](https://github.com/recelilious/Paneport/pull/44).
  - **Decisions.** The coordinator decided that R40IV1 goes in this pull request, and that counting each model identifier as a device stays as documented, for recelilious to see.
  - **Left.**
    - The contract draft of session 1. The merge needs the whole draft: it records D8 in C-0003 and C-0011, as plan section 8 and the Done-when list expect, and adds `tests/compat/` to C-0004's tree. S8.3.4 is Blocked and M8.3 In progress until it is accepted.
    - The `paneportVersion` pattern of the title schema accepts `v1.0.0-01`, which is no release tag; the check does not count such a report. A later change of the schema can close it.
  - **For later sessions.** The notes for M6.6, S7.0.3 and L8 from session 1 stand.
- **2026-11-25 (session 3).** Fix round 1 of the independent review of [#44](https://github.com/recelilious/Paneport/pull/44), on the same base `301471e`. Main has moved on to `4ad40c8` with [#38](https://github.com/recelilious/Paneport/pull/38), which touches neither the tool nor `compat/`, and the pull request does not conflict with it.
  - **Done.**
    - The rating counts the four target devices of C-0001 section 2, as C-0008 section 3 does, not model identifiers. The check names a report's device through a map of the table of [compat-db.md](../compat-db.md) section 2.1, so `iPhone19,3` and `iPhone19,7` are one device, the iPhone 18 Pro Max, whose latest report on the release counts. This replaces the counting in session 1's Decisions. Two cases compare the map with the table and with the schema.
    - Valid fixtures that tell the rating rule apart: the lower device reporting first, a later report listed first, both identifiers of the iPhone 18 Pro Max, and a device written in another letter case, which does not count.
    - The launch rule: two invalid fixtures, a Direct title with `steamApi` true and a local title with `steamStub` true, and four valid Dock titles, three whose `drm` closes the Direct path in each way and one without `drm`.
    - The validator:
      - An exclusive minimum is compared also against the double that the reader reads, so `1e-400` fails it.
      - An escaped hyphen in a class may start a range, as in ECMA-262.
      - The exponent of a number is clamped, so that a huge one cannot overflow.
      - A pattern that does not finish within 1 s fails `pattern` with its file and pointer.
      - `uniqueItems` compares numbers, `true`, `false` and `null` through sets.
      - A schema that escapes half of a surrogate pair, or whose reference leads back to itself without a step into the value, is refused with exit 2.
      - Patterns are read by UTF-16 code units, as ECMA-262 reads them without the `u` flag, and the documents say so.
    - The rules in code test the type of each value that they read. A schema that drops a type then makes the rule fail the value instead of throwing, an allow-list of `true` fails `allow-list`, and a target device that is not a text is refused.
    - More cases:
      - each Steam variable of C-0008 section 5, and `steamappid`, in the environment allow-list;
      - the release tags `v1.0.0-0a`, `v1.0.0-RC.1`, `v2.1.0` and `v2.1.1`;
      - the missing record in a second report;
      - a `readme.md`, and a file of neither name form;
      - the size limit at 1 MiB, and two byte-order marks;
      - the 64 characters of a plain name;
      - the refusals of the loader below `anyOf`, `oneOf`, `if`, `then` and `else`, and the forms of keywords that no schema uses.
    - The documents:
      - [compat-db.md](../compat-db.md) sections 2.2, 8.1, 9 and 11;
      - [repository-checks.md](../repository-checks.md) sections 6 and 9;
      - [jit.md](../jit.md) section 13 and the design index;
      - the READMEs of `compat/titles/` and `tests/compat/`, the L7 note and a comment of ci.yml;
      - why the merge waits for the whole contract draft.
  - **Verification.** On the workstation:
    - The self-test passes 572 cases, and the check of the repository passes.
    - `dotnet format whitespace tools`, the personal-data scan and the license check are clean.
    - Each of 63 mutants of this round fails a case or crashes the self-test. The pull request lists them.
    - The 25 and 12 mutants of session 1 were not kept, so they are not listed.
  - **Decisions.** The coordinator decided fix round 1:
    - The rating counts the four devices, as the contract does, so how devices count is no longer a question for recelilious.
    - The reading that a device's latest report on the release replaces its earlier ones goes to recelilious, with the recommendation to accept it.
  - **Left.** The contract draft of session 1 and the latest-report reading wait for recelilious.
- **2026-11-26 (session 4).** Fix round 2 of [#44](https://github.com/recelilious/Paneport/pull/44), after the fix check of round 1, which found no medium or high defect and 18 low ones. Rebased from `301471e` onto main `bb29223`, which adds [#38](https://github.com/recelilious/Paneport/pull/38), [#45](https://github.com/recelilious/Paneport/pull/45), [#46](https://github.com/recelilious/Paneport/pull/46), [#47](https://github.com/recelilious/Paneport/pull/47), [#49](https://github.com/recelilious/Paneport/pull/49), [#50](https://github.com/recelilious/Paneport/pull/50) and [#39](https://github.com/recelilious/Paneport/pull/39).
  - **Done.**
    - recelilious approved the contract draft on 2026-11-26; it merged as [#49](https://github.com/recelilious/Paneport/pull/49) (`17aec4d`), so C-0003 1.10, C-0004 1.3 and C-0011 1.5 are in force. recelilious accepted the reading on 2026-11-26: on the highest release, a device's newer report replaces its older ones ([compat-db.md](../compat-db.md) section 2.2).
    - The rebase conflicted only in `.github/workflows/README.md`, which keeps #39's rows of `native`, `ios` and `runtime` and this pull request's row of `checks`. [repository-checks.md](../repository-checks.md) section 6 still matches the `checks` job step by step.
    - The validator:
      - `uniqueItems`, `const` and `enum` compare through a key of each value. A nested number whose exponent is beyond an int no longer crashes the check, and a 1 MiB list of 128,841 distinct one-item lists takes 1.5 s instead of 327 s.
      - A schema of `true` or `false` loads again.
      - A pattern that times out below `not`, `anyOf`, `oneOf` or `if` names the value's pointer and its place in the schema.
      - Half of a surrogate pair in a schema names its place in full.
      - `\-` outside a class is refused, as the `u` flag refuses it.
    - The launch rule also tests the type of `executable`.
    - Fixtures: three invalid Direct titles, with `ceg` `unknown`, without `steamApi` and without `steamStub`; and four valid titles: Dock titles with `ceg` `yes` and without `ceg`, a local title with `ceg` `unknown` and no `launch`, and a Direct title with `steamAppIdFile` true. The app's reader loads the four and rejects each of the three with `Launch` alone.
    - More cases:
      - cycles through `anyOf`, `oneOf`, `if`, `then` and `else`, and definitions shared without a cycle;
      - a timeout below `not`, `anyOf`, `oneOf` and `if`, in `properties` and `items`, and a problem found before a timeout;
      - `true` and `false`, numbers by their exact value, and nested values under `uniqueItems`;
      - an escaped hyphen inside a class, and the year 0000;
      - each type test of the rules in code;
      - a walk of both schemas that finds none of the validator's stricter readings below `not`, in an `if` or in a `oneOf` branch, and finds those planted in a copy of each.
    - The documents: [compat-db.md](../compat-db.md) sections 2.2, 8.1 and 9, [repository-checks.md](../repository-checks.md) section 9, [jit.md](../jit.md) section 9, the READMEs of `tools/` and `tests/compat/`, and M8.3's section of this brief, which #49 made stale.
    - S8.3.4 and M8.3 are Done: only the merge is left.
  - **Verification.** On the workstation:
    - The self-test passes 621 cases, and the check of the repository passes.
    - `dotnet format whitespace tools`, the personal-data scan and the license check are clean.
    - Every mutant of fix rounds 1 and 2, 98 in all, was run in a copy that keeps `Directory.Build.props` and `.editorconfig`, so that each builds as CI builds the tool. 96 fail a case and 2 crash the self-test; none survives or fails to build. 11 of round 1's 63 were written again for the same fault, because this round changed their code or because they did not build so. The pull request lists them.
    - The runs of CI on the final head are in [#44](https://github.com/recelilious/Paneport/pull/44).
  - **Decisions.** The coordinator decided fix round 2, taking each skeptic's fix of the fix check.
  - **Left.** The merge.
- **2026-11-27 (session 5).** Fix round 3 of [#44](https://github.com/recelilious/Paneport/pull/44), after the fix check of round 2, which found no medium or high defect and 12 low ones, and three items that held only in part: R44CDV-2, the pull request's body and session 4's entry. Main is still `bb29223`, so there was no rebase.
  - **Done.**
    - The pattern translation refuses what the `u` flag refuses and ECMA-262 takes without it: a `]` outside a class, a `{` or `}` that is no part of a quantifier, and a quantifier after a lookahead. It also refuses a quantifier after `^` or `$`, which .NET takes and ECMA-262 refuses. [compat-db.md](../compat-db.md) section 9's sentence on the `u` flag and the validator's comment then hold as written. Neither schema has such a pattern: both load in the self-test.
    - More cases:
      - each part of a value's key under `uniqueItems`: the count of a list's items and of an object's members, the letter case of a member name, a number's sign, `null` apart from `false`, and the ordinal sort of the members;
      - the walk of the stricter readings through `additionalProperties`, `then`, `else`, `allOf` and `anyOf`, planted in the title schema's copy;
      - the segment rule of `JsonText.Scan`: half a pair in a `$comment` below `properties` and below `allOf`, named in full, and a member twice whose name is not plain, read as the data is, named `/<name not shown>`;
      - a timeout below `allOf`, `then` and `else`, so that the cases place it directly, in `properties` and `items`, and below `not`, `anyOf`, `oneOf`, `allOf`, `if`, `then` and `else`;
      - a report whose date is a number, in a title without a rating;
      - each refusal of the translation, and the quantifiers `{n,}` and `{n,m}`;
      - an empty class before another class, and a property escape inside a class, which only the refusal of an empty class and of `\p` now refuse.
    - A valid local title, `local-fixture-shoal`, whose `drm` has no `ceg` and sets `steamAppIdFile` true, with no `launch`. The app's reader loads it, and without its `executable` rejects it.
    - The documents: [compat-db.md](../compat-db.md) section 8.1, [repository-checks.md](../repository-checks.md) section 9, the README of `tests/compat/`, and session 4's entry above, whose timeout cases it names exactly.
  - **Verification.** On the workstation:
    - The self-test passes 648 cases, and the check of the repository passes.
    - `dotnet format whitespace tools`, the personal-data scan and the license check are clean.
    - A fuzz of the translation against node 24.19.0: of 150,000 random patterns, each that the translation takes compiles with the `u` flag and matches as node matches it without the flag on 60 texts. Its comparison with the flag was meant for the texts without half of a surrogate pair, but its filter of those texts held two U+FFFD characters in place of the range of halves, so it ran on all 60 texts; it found no difference. Session 6 fixes the filter and says what holds with the flag.
    - Every mutant of fix rounds 1 to 3, 138 in all, was run in a copy that keeps `Directory.Build.props` and `.editorconfig`, so that each builds as CI builds the tool. 133 fail a case, 2 crash the self-test, and 3 stop it with exit 2 at a pattern that they refuse wrongly; none survives or fails to build. Round 1's mutant that drops the refusal of an empty class survived the first run, since its case `[]a]` is now refused by the refusal of a `]` outside a class, and its case `[]` by .NET; the case `[][a]` kills it. The pull request lists them.
    - The refusal of a `[` inside a class is redundant for meaning since this round: .NET reads a `[` in a class otherwise than ECMA-262 only in a subtraction, which ends in `]]`, and the second `]` is now refused. The fuzz, with that refusal dropped, finds no difference in meaning in 270,000 patterns. A case can still catch its removal, which lets through patterns that both read alike, such as `[[]`, and changes the message of a subtraction; session 6 narrows the refusal to a subtraction and adds those cases.
    - The runs of CI on the final head are in [#44](https://github.com/recelilious/Paneport/pull/44).
  - **Decisions.** The coordinator decided fix round 3, refusing the patterns that the `u` flag refuses, as round 2 refused `\-`. The refusal of a quantifier after `^` or `$`, which the fuzz found, goes beyond the decisions, and the coordinator checks it with the round.
  - **Left.** The merge.
- **2026-11-27 (session 6).** Fix round 4 of [#44](https://github.com/recelilious/Paneport/pull/44), after the fix check of round 3, which found no medium or high defect and 12 low ones, and five survivors of rounds 1 and 2 that a case can kill. Main is still `bb29223`, so there was no rebase.
  - **Done.**
    - The pattern translation refuses an empty branch: a `|` at the start or end of the pattern or of a group, or next to another `|`, an empty group, and a quantifier `{0}` or `{0,0}`. .NET reads such a branch otherwise only in a counted group: it fails `"a"` with `^(?:a+|){2}$`, which ECMA-262 matches. The refusal is broader on purpose, since such branches have no use in a schema and a rule for counted groups alone is harder to get right. It also refuses `(?!()+? *?)a`, on which .NET's interpreter failed with an `IndexOutOfRangeException`. Both schemas' 17 distinct patterns still load.
    - It refuses a lazy quantifier too, such as `*?`, for the same reasons: whether a text matches does not depend on it, and the fuzz below found that with one .NET misreads some patterns, such as `^(?:^|(a))*?x$`, which it fails on `aaax`, fails with an `IndexOutOfRangeException` on others, such as `(?!(a?)+? *?)$`, and times out on short texts with still others, such as `^(?:a?|a?)*?$`. No schema uses one.
    - Any other fault of .NET's regular expressions while they match stops the check with exit 2, naming the pattern and the exception's type, where it ended the check unhandled before.
    - The refusal of a `[` inside a class is narrowed to a `[` after a `-` that is not the first part of the class, the form that .NET reads as a subtraction: `[[]`, `[a[]` and `[-[a]` read alike in both readings and are taken. A case pins the message that names a subtraction, which the refusal of a `]` outside a class would otherwise give.
    - More cases: a refused schema for each form of an empty branch; `[^][a]`; `(?=(a))*a` and `^((?=a)a)*$`, for the stack of open groups; `^+a`, `a${1}` and `a${1,2}`; `[true, null]` under `uniqueItems`; and a lazy `*`, `+`, `?` and quantifier in braces.
    - Cases that kill the survivors of rounds 1 and 2: a key on the environment allow-list (A23), an earlier report whose record is missing (E21), the release tag `v1.0.0-1-` (V37), a `drm` marker that is null (X3 of round 2's fix check), and a marker of another type reported at its own place (X4 of that check).
    - The documents: [compat-db.md](../compat-db.md) section 9, [repository-checks.md](../repository-checks.md) section 9, the comment on `Member`, which now leaves out the root and the id as section 8.1 does, and session 5's entry above, which takes the fix check's wording.
  - **Verification.** On the workstation:
    - The self-test passes 707 cases, and the check of the repository passes.
    - `dotnet format whitespace tools`, the personal-data scan and the license check are clean.
    - A fuzz of the translation against node 24.19.0, whose filter of the texts without half of a surrogate pair is now built from the code points: 100,000 random patterns in the base mode (seed 20261127) and 100,000 in the wide mode (seed 20261128), whose parts now include capitals, `_`, a space, every escape, lazy quantifiers, counts of zero and two, and empty branches and groups; 70,700 patterns of counted groups with empty and empty-matching branches; and 35,200 of the shape that made .NET fail. Each pattern that the translation takes, 12,945, 12,614, 15,960 and 3,456 of them, compiles with and without the `u` flag, matches as node matches it without the flag on 80 texts, and makes .NET neither fail nor time out. With the flag, it matches alike on each of those texts without such a half, 76 of the 80 in the wide mode, if it holds no character outside the Basic Multilingual Plane; one that holds such a character can differ even there, as `[\s]` followed by U+1F600 and `*` does on a space. Before the refusal of a lazy quantifier, on `1da39be`, the third set found 8 patterns that .NET misread and 264 that timed out, and the fourth 538 on which it failed. As controls on the base seed: with the refusal of an empty class dropped, 2 patterns match otherwise and 1 that node refuses is taken; with the refusal of a subtraction dropped, none differs, nor on the wide seed.
    - Every mutant of fix rounds 1 to 4, 174 in all, was run in a copy that keeps `Directory.Build.props` and `.editorconfig`, so that each builds as CI builds the tool. 158 fail a case, 2 crash the self-test, and 13 stop it with exit 2; none fails to build. One survives: G1, which drops the stop on a fault of .NET's regular expressions. No case can reach that stop, since no pattern that the translation takes makes .NET fail, by the fuzz, and a case that relied on a fault of .NET would break once .NET fixes it. The pull request lists them.
    - The runs of CI on the final head are in [#44](https://github.com/recelilious/Paneport/pull/44).
  - **Decisions.** The coordinator decided fix round 4. Three parts go beyond the decisions, and the coordinator checks them with the round: the refusal of a lazy quantifier, which the fuzz showed was needed, since with only the empty branch refused .NET still failed on 538 patterns that the translation took; the narrow refusal of a `[`, which leaves out a `-` that is the first part of a class, since .NET does not read it as a subtraction either; and a case of a `)` at the start of a pattern, which .NET refuses.
  - **Left.** The merge.

## M8.4 AAA performance and launcher-service titles

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L8 |
| Depends on | M8.1, M8.2, M6.3; D6 |
| Size | L |
| Branch | `feat/m8-4-aaa-performance` |
| Decisions needed | D6 (the SteamStub AAA title and the launcher-service title) |
| Design documents | None new; uses the graphics, governor and pseudo-process designs from M5.2, M6.3 and M8.1 |

**Goal.** Make a SteamStub AAA game from the 2010s playable at 720p through the Dock host, and make a launcher-service title reach gameplay. This stage adds MetalFX spatial upscaling, render scale and frame caps through DXMT, per-title translator tuning, the thermal governor's use of the memory limit, and launcher-service sessions that run a launcher and the game as pseudo-processes under the helper policy, then measures the result.

**Scope.**

- In: applying `graphics.renderScale`, `graphics.metalFx` and `graphics.frameRateCap` from the title's compatibility entry through DXMT and the display bridge (C-0008 section 2); per-title translator options from the entry's `translator` allow-list (C-0008 section 2) passed into the session configuration; the thermal and memory governor using `pp_memory_get_budget` and the thermal state events (C-0005 section 2, C-0004 section 2); launcher-service titles running a launcher and the game as pseudo-processes under the helper policy (M8.1); and the measurements that feed the L8 evidence.
- Out: the gate run itself and its verdict (the L8 integration session and recelilious); new graphics features beyond what DXMT and MetalFX already provide; MetalFX frame interpolation unless its availability is confirmed in this stage (the baseline is spatial upscaling); any Valve binary in CI (plan section 7.6).

**Read first.**

- C-0008 section 2 (the `graphics`, `translator`, `memoryEstimateMiB` and `helperPolicy` fields and their allow-lists).
- C-0005 section 2 (the memory limit and the Game Mode level from `pp_memory_get_budget`, and the thermal-state and memory-pressure events).
- C-0004 section 1 (pseudo-processes and one session per launch) and section 2 (the native host's memory and thermal governor).
- C-0001 section 7 and C-0007 section 1 (no DRM is touched; the governor and the graphics settings never change game files).
- Research: `docs/research/graphics_directx_to_metal.md` (DXMT and MetalFX, spatial upscaling from iOS 16, frame interpolation from iOS 26), `docs/research/precedents_and_ux_layer.md` (MetalFX at present time on the final image), `docs/research/process_and_memory_model.md` (launcher-service classes, the memory budget and the file-backed tier), and `docs/research/x86_to_arm_translation.md` (translator tuning and the memory-ordering cost on iOS).

**Deliverables.**

- `external/Paneport-dxmt` (fork changes on `paneport/M8.4`, submodule pointer moved on the stage branch) and `src/native/host/`: applying render scale, MetalFX spatial upscaling and the frame-rate cap from the compatibility entry.
- `src/native/host/`: the translator-option plumbing from the session configuration (the `translator` allow-list), and the thermal and memory governor's use of the memory limit, including refusing a title whose `memoryEstimateMiB` exceeds the current budget.
- `external/Paneport-wine` and `src/Paneport.Core/`: launcher-service sessions that run a launcher and the game as pseudo-processes under the helper policy (built on M8.1).
- `tests/runtime/` and `tests/win32/`: harness cases for the graphics settings, the translator options, the governor logic and the launcher-service session, plus the regression runs of the earlier Win32 and triangle tests.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S8.4.1 | MetalFX spatial upscaling and render scale | `external/Paneport-dxmt`, `src/native/host` | Harness: with `metalFx` set to `spatial` and a `renderScale` below 1, the internal render size equals `renderScale` times the output and the final image is upscaled (C-0008 section 2) |
| S8.4.2 | Frame rate cap | `external/Paneport-dxmt`, `src/native/host` | Harness or logic test: `frameRateCap` must divide the display refresh rate, and the present rate is limited to it |
| S8.4.3 | Per-title translator tuning | `src/native/host` | Config test: the `translator` options from the compatibility entry reach the session configuration, and a key outside the schema allow-list is rejected |
| S8.4.4 | Thermal governor and memory-limit use | `src/native/host` | Policy tests on macOS: the governor reacts to injected thermal and memory-pressure events, reads the limit from `pp_memory_get_budget`, and refuses a title whose `memoryEstimateMiB` exceeds the current budget |
| S8.4.5 | Launcher-service session under the helper policy | `external/Paneport-wine`, `src/Paneport.Core` | Harness: a launcher and a game run as two pseudo-processes, the helper policy is applied, and both reach the running state |

**Verification.** The automated parts run without the iPhone. The `runtime` job runs the graphics-settings cases (render scale, spatial upscaling and the frame cap), the translator-option config tests, and the launcher-service harness case; the `native` job runs the governor policy tests on macOS; and the earlier Win32 and triangle regression tests run again. This stage creates those harness and policy tests. Pass criteria: the internal resolution and present cap match the compatibility entry; an out-of-allow-list translator key is rejected; the governor refuses an over-budget title and reacts to the injected events; the launcher-service case runs both pseudo-processes under the helper policy; and the earlier regressions still pass. The frame-rate, 720p playability, launcher-service in-game result, peak footprint against the limit, and Game Mode state are device checks, measured on recelilious's device and recorded in the L8 evidence record (C-0011 section 1, plan section 7.6); they are not run in CI.

**Done when.** The deliverables are merged, the automated verification passes in CI, and the change meets the definition of done in C-0012 section 1. The device results are marked "not yet verified on device" in the pull request until the L8 evidence record exists (C-0012 section 1 item 9).

**Risks and fallbacks.** The CPU side (translation and JIT) is more likely than graphics to limit AAA frame rate on the device, so the per-title translator options and the render-scale and MetalFX settings are the main levers; the exact translator option keys are bounded by the schema allow-list and their concrete names are to be confirmed in this stage. MetalFX frame interpolation's GPU-family requirement is not established in the research; the baseline is spatial upscaling, and frame interpolation is used only if its availability is confirmed in this stage. A launcher-service title with no crash isolation can bring down the app if a helper faults; the helper policy from M8.1 refuses crash reporters, and the updaters that a title's entry names, and a title that exceeds the memory budget is refused rather than started.

**Hands over to.** The L8 integration session and its phase 4 gate, and L9 (the first release).

**Notes from earlier stages.**

- M6.5 ([L6 brief](L6-2d-game.md#m65-game-import-and-session-flow), session log of 2026-12-04): the session record, its export and `tools/SessionMetrics.cs` give the median, the 1% low, the peak footprint and the thermal states (`docs/design/session-flow.md` sections 7 to 9).
- M7.1 ([L7 brief](L7-steam-library.md#m71-sign-in-library-and-downloads), design of 2026-12-13): the launch check `LaunchMemoryCheck` looks at memory only. A download leaves at least 2 GiB free, but nothing tells the player later that the volume has become too full for the file-backed tier, which refuses a commit that would leave less than 1 GiB (`docs/design/memory.md` section 9). Whether a launch checks this, and what it says, is for this stage to decide, if M6.6 has not.
- M6.6 ([L6 brief](L6-2d-game.md#m66-performance-pass-for-the-test-game), session log of 2026-12-17): the translator options, the frame rate cap and the render scale already reach the session, so S8.4.2 and S8.4.3 start from there and S8.4.1 adds MetalFX only.
  - The `translator` allow-list is three options, `TSOEnabled`, `VectorTSOEnabled` and `MemcpySetTSOEnabled`, each `"0"` or `"1"` (`TranslatorOptions`); `GameSessionConfig.Create` makes `FEX_<KEY>` variables of them, and a key or value outside the table is refused there and in the loader. The test of S8.4.3 exists as xUnit tests in `GameSessionConfigTests`; what is left is any option beyond the three, each of which is a schema change, a row of the table and a harness case.
  - The frame rate cap is `DXMT_CONFIG=d3d11.preferredMaxFrameRate=<N>` in the session's environment, set only when the cap divides the screen's refresh rate (`GameGraphics.CapDivides`), and a cap that does not is dropped with one warning. It covers Direct3D 10 and 11 titles, which run on DXMT. The case `d3d11_triangle_cap` reports the times of the presents on the harness, where the runner's layer does not pace them at the cap, so the cap's effect is a device check.
  - The render scale reaches the host as the display's scale, the screen's scale times `renderScale` limited to the host's 0.5 to 8 (`GameGraphics.HostScale`), and the layer stretches the smaller picture. `metalFx` is carried in `GameGraphics` and read by nothing.
- M8.1 ([pseudo-processes.md](../pseudo-processes.md), recelilious's answers of 2026-12-21, section 13): K, the number of the pool's image regions, comes for a title from a new optional field of its entry, set from this stage's measurements of real launcher and Dock pairs and together with `jitPoolMiB`, with K = 1 by default; the stage that first runs a title that needs K = 2 or 3 adds the field and a way to pass K with the pool's request (section 9.4). The helper policy refuses an updater only when the title's `blockedExecutables` names it, and crash reporters by their exact names (section 10.2). The budgets of generated code are classes that are kept free, not caps: large for the title's program, medium for the Dock host and other children, small for helpers (section 9.2).

**Session log.**

- **2026-12-22 (UTC), branch `feat/m8-4-graphics`, based on `main` at `0a6c690d`: S8.4.1 and S8.4.2, the graphics settings.** Claude Opus 5.6 wrote the changes.
  - **Why before M8.1 and M8.2.** This stage depends on both, but only through S8.4.5, which runs a launcher and a game as pseudo-processes, and through the measurements of a title that runs through the Dock host. S8.4.1 to S8.4.4 touch the present, the host's pacing, the title's settings and the governor, which one process has as well as several, so they can be built and checked first. S8.4.5 waits for M8.1.
  - **What was there.** M6.6 (S6.6.2 and S6.6.3) had the render scale as the monitor's size, the cap as DXMT's option when it divides the screen's rate, and three translator options with their harness cases. M6.3 had the thermal and memory events of the host and the launch check of the memory limit. `metalFx` was read by nothing, and the runner's layer ignored the cap.
  - **Decisions**, under the delegation of 2026-12-22 and not recelilious's own. DXMT upscales at the present, to the screen's own pixels, so that the game sees the small monitor only and a low resolution that the game chose itself is upscaled too ([graphics-dxmt.md](../graphics-dxmt.md) section 5). Without MetalFX, DXMT stretches the frame to the same size, and the launch is never refused for it. The host paces the presents to the cap, because Metal's least time is only a hint and only DXMT gives it ([display-driver.md](../display-driver.md) section 6). The player changes the resolution, the upscaling and the frame rate limit on a plain page of the title, which writes the device layer and offers only limits that divide the screen's rate ([session-flow.md](../session-flow.md) section 4).
  - **Done.** The DXMT fork at `eae459f5` on `paneport/M8.4`: `d3d11.metalSpatialUpscaleSize`, the choice of the scaler while the program runs, the linear stretch and a log line for each. `pp_frames_set_cap` and the pacer, version 1.19 of the host interface. The harness member `drawable`, the case `d3d11_triangle_upscaled`, and a cap case that now fails when the presents come too fast. MetalFX and the host's cap in the session, and the page of the graphics settings.
  - **Verification.** On the workstation: the pacer's cases under `asan-ubsan` and `tsan` flags on Linux, the unit tests of the case reader and the log reader, and the Core and UI test suites. The fork's PE side was compiled for ARM64EC. CI's `runtime` job is the first build of the fork's Unix side and of its shader, and the first run of the two cases.
  - **Not verified on a device.** How the upscaled picture looks and what it costs, how even the frames are under a cap, and what the settings save in heat.
  - **Left.** S8.4.3 and S8.4.4 follow in a pull request of their own; S8.4.5 waits for M8.1.
- **2026-12-22 (UTC), branch `feat/m8-4-governor`, based on `feat/m8-4-graphics`: S8.4.3 and S8.4.4, the translator options and the governor.** Claude Opus 5.6 wrote the changes.
  - **What was there.** The three memory-ordering options with their plumbing and tests (S6.6.2), and M6.3's thermal and memory events, pressure levels and launch check of the memory limit.
  - **Decisions**, under the delegation of 2026-12-22 and not recelilious's own. Three more options, `HalfBarrierTSOEnabled`, `Multiblock` and `X87ReducedPrecision`, each for one kind of trouble ([compat-db.md](../compat-db.md) section 2). A hot phone limits a game to 30 frames per second and a very hot one to 20, at once, and the limit is relaxed after a minute at a cooler state; it never raises the title's cap ([memory.md](../memory.md) section 4). At critical memory pressure the player is told to save, since the host has nothing to take back from a game. A launch does not check the free space of the volume, because the app does not open the file-backed tier; the stage that opens it adds the check.
  - **Done.** The policy in `thermal_limit.c` and its use in the governor, `pp_frames_get_cap` (version 1.20 of the host interface), the notices and the HUD's line in the overlay, a refusal in plain words with what the player can do, the three options in the schema and the table, `x87.exe` and the four cases `checksum_half_barrier_off`, `checksum_multiblock_off`, `x87` and `x87_reduced`.
  - **Verification.** On the workstation: the tests of the policy, the pacer and the governor under `asan-ubsan` flags on Linux, the governor with stand-ins for its Apple parts, `x87.exe` on Windows, and the Core and UI test suites. The four cases run first in the `runtime` job of CI. One adversarial review found five errors in tests, one wrong notice (a cap of the title itself blamed on the heat) and three low findings; all are fixed.
  - **Not verified on a device.** Whether the two rates let a hot phone cool down, what each option does for a real title, and the memory notices under real pressure.
  - **Left.** S8.4.5, which waits for M8.1, and the measurements of the stage's titles, which wait for the Dock host.
- **2026-12-22 (UTC), branch `fix/m8-4-pace-before-drawable`, based on `feat/m8-4-governor`: S8.4.2, the stall when a capped game is quit.** Claude Opus 5.6 wrote the changes.
  - **Why.** The review of the first pull request found that a game with a frame rate cap that is ended in the host's wait leaves a drawable pending, so that the detach stood still for two seconds on the main thread. It was to be fixed with M8.1's change of the bridge; the coordinating session gave it to this stage.
  - **Done.** Bridge version 10 with `wait_for_present`; `next_drawable` of the display driver calls it before it counts a drawable, and `report_present` only records ([display-driver.md](../display-driver.md) section 6). The driver also gives a drawable back when the thread is about to end after the layer made it wait. The Wine fork at `01321215` on `paneport/M8.4`, which stands on L6's two commits and S8.2.4's. `--until-ended` of `d3d11_triangle.exe` and the case `d3d11_triangle_cap_ended`, which ends a capped program in its wait and measures the detach. Neither the contract nor the host interface's version changes, because C-0005 section 3 leaves the bridge's members to its header.
  - **Verification.** On the workstation: the pacer's cases under `asan-ubsan` and `tsan` flags on Linux, with one for a thread that ends in the wait. The driver and the case run in CI's `runtime` job only. One adversarial review found one medium error, the drawable that a thread kept when it was ended while the layer made it wait, and six low ones; all are fixed. No case covers an end during the layer's own wait.
  - **Not verified on a device.** That "Quit game" on a capped game goes at once.
- **2026-12-22 (UTC), branch `feat/l8-directwrite-text`, based on `fix/m8-4-pace-before-drawable`: text that programs draw with DirectWrite.** Claude Opus 5.6 wrote the changes. The work is no Small stage of its own; criterion 2 of L8 needs a launcher whose words a player can read, and the coordinating session gave it to this one.
  - **What was there.** Both Wine builds were made without FreeType, so neither DirectWrite nor GDI drew a letter, and the app carried no font. The calls of a program succeeded all the same.
  - **Decisions**, under the delegation of 2026-12-22 and not recelilious's own. FreeType 2.15.0, linked statically into `dwrite.so`, because C-0009 section 2 lists no such framework. Only the drivers and renderers that Windows fonts need, with no automatic hinter and no decompressor. A FreeType library for each font object, so that the end of one Windows process does not take the fonts of another. The six fonts of Wine that have outlines in the registry's list, and none of the bitmap-only ones. FreeType's source release beside the builds, as C-0003 section 3 asks of an LGPL library that has other code linked into it.
  - **Done.** The Wine fork at `2e167d61` on `paneport/L8-text`, joined with the thread priorities at `3ed09250`, `eng/mac/build-freetype.sh` with its pin, `dwrite.so` as a framework of the app, Wine's fonts in the bundle and through the marker in the prefix, template version 4, the notices, `text.exe` and the case `text_directwrite`. The design is in [fonts.md](../fonts.md).
  - **Verification.** On the workstation: `text.exe` on Windows for x86-64 and i686; the fork's `freetype.c` on Linux with Wine's Tahoma, under the address, undefined-behavior and thread sanitizers, with 8 threads and with fonts that outlive another process's detach; the fork's configure with the library, without it and with `--without-freetype`; the self-tests of the changed tools. The builds for macOS and iOS and the case run in CI only.
  - **Not verified on a device.** All of it, and how the letters look.
  - **Left.** GDI: `win32u` with the same library, after M8.1's change of `font.c`. Fonts for Chinese, Japanese and Korean. The registry values of the fonts in a prefix that is already installed.
- **2026-12-22 (UTC), branch `feat/s8-2-3-dockhost-core`, with `ci/joined-2026-12-22` merged: S8.2.3, the first round on a candidate port and the name in the token's payload.** Claude Opus 5.6 wrote the changes.
  - **Why.** The interface record ([dock-interfaces.md](../dock-interfaces.md)) is written, so the harmless first round of C-0007 section 6 can be made. Valve's client also needs the account's name beside the token, and the exit code alone cannot say what a round showed.
  - **Decisions**, decided under the delegation of 2026-12-22 and not recelilious's own. The name and the token take the token's way as one secret, so no interface of the host or the bridge changes. The object's table is checked before the one call through it. The report of the device test build is lines of a fixed form on its standard output. The second round of the record, a session without an account, may follow once the first has passed; recelilious decides about its contact with Valve's servers by running it. The third needs their explicit yes ([dock-host.md](../dock-host.md) section 10).
  - **Done.** The candidate port, the guard and the report ([dock-host.md](../dock-host.md) section 7.5), in the device test build and the test program alone; `eng/mac/build-dockhost.sh` proves that the program that ships holds none of them. `dock_run` refuses a record whose port lacks a function. The payload is built in `DockSteamHandoff` and taken apart in `payload.c`, and both tests read the same bytes; a damaged one ends with code 77 before a library is loaded. The words of `steam.h` and `wine_bridge.h` follow. Seven cases are new, 63 in all.
  - **Found.** An output that nobody reads could keep the process alive past every limit, because the end of a run waited for the report. A second watch that writes nothing now ends it.
  - **Verification.** On Windows without Wine: 60 of the 63 cases and ten more pass with `tools/RunDockHostCases.cs`, clang-format and clang-tidy 23 report nothing, and the test suites of the solution pass. Defects planted on purpose in the guard, the order and arguments of the calls, the wait, the payload and the end of the process each fail a case. The three cases with the host's own token, all cases under Wine and FEX, and the build of the app run only in CI.
  - **Not verified on a device.** Everything about Valve's library, and whether an iPhone ends a process that hangs in a write as Windows does.
  - **Left.** The page of the first round needs a candidate build. It reads the report since `feat/s8-0-2-prefix-file-list` (see the entry "the report of the first try" in the session log of S8.0.1). The second round is not built. New registry values and open connections are recorded by nobody.
- **2026-12-22 (UTC), branch `feat/l8-tls`, based on `fix/l6-crypt32-on-ios`: HTTPS and the certificates of servers.** Claude Opus 5.6 wrote the changes. The work is no Small stage of its own; launchers and games with online parts need it, and the coordinating session gave it to this stage.
  - **Done.** [tls.md](../tls.md): the options, with one recommendation. The Wine fork's branch `paneport/L8-tls`: `95df7b5` brings back upstream's Secure Transport back end for Schannel, and `da8f87e` makes `crypt32` ask the host about a chain whose root it does not know. `2f132fc` and `a13caa8` settle the review. `secur32` in the lists of the app's Unix libraries. `tls.exe` with the cases `tls` and `tls_host_roots`, and a row of the device page.
  - **Decided under the delegation of 2026-12-22, not approved by recelilious.**
    - Secure Transport and not Mbed TLS or GnuTLS: it needs no new dependency and no new row in C-0003. The newest version is TLS 1.2.
    - iOS names the root and Wine judges the chain. No list of roots ships.
    - The answer of iOS holds for the one chain that was asked about, and nothing of it is kept.
  - **Verification.** `tls.exe` passed on Windows 11 for x86-64 and i686. The fork's changes compile here only against stand-ins for Apple's headers; the macOS and iOS builds and the two cases run in CI. One adversarial review found two high errors, a server's application protocols, which Secure Transport cannot do, and a race of two first connections, and one medium one, a root that was trusted for every later chain; all are fixed. Open and low: Schannel in Wine never frees a server's credentials (upstream's `schan_FreeCredentialsHandle`), and an application protocol with a name over 31 bytes is dropped without a warning.
  - **Not verified on a device.** Everything. A real site needs a program that opens one.
- **2026-12-23 (UTC), branch `feat/l8-tls`: one lane for four pull requests.** Claude Opus 5.6 made the merges, so that one run on the Macs answers for all of them.
  - **Joined.** `ci/joined-2026-12-22` ([#235](https://github.com/recelilious/Paneport/pull/235)), `feat/l6-network-adapters` ([#240](https://github.com/recelilious/Paneport/pull/240)) and `feat/s8-0-2-prefix-file-list` ([#241](https://github.com/recelilious/Paneport/pull/241), with [#238](https://github.com/recelilious/Paneport/pull/238)); [#225](https://github.com/recelilious/Paneport/pull/225) was in the branch already. The Wine fork is at `914fd09`, which merges `paneport/L6-network` (`82e6bcc`) into `paneport/L8-tls` (`a13caa8`).
  - **Decided under the delegation of 2026-12-22, not approved by recelilious.** `eng/template-version.txt` is 5. The prefix holds copies of `crypt32`, `secur32` and `nsi`, and an installed one keeps its old copies unless the number rises. 3 and 4 are taken by [#217](https://github.com/recelilious/Paneport/pull/217) and [#233](https://github.com/recelilious/Paneport/pull/233); each needs a higher number than 5 when it merges after this.
  - **Verification.** A fresh reader compared the first three merges with each parent and found no row lost or doubled. The builds and cases run in CI.
- **2026-12-23 (UTC), branch `feat/l8-directwrite-text`: joined with the TLS lane.** Claude Opus 5.6 made the merges, so that one run on the Macs answers for all of them.
  - **Joined.** `feat/l8-tls` ([#237](https://github.com/recelilious/Paneport/pull/237), with [#225](https://github.com/recelilious/Paneport/pull/225), [#235](https://github.com/recelilious/Paneport/pull/235), [#238](https://github.com/recelilious/Paneport/pull/238), [#240](https://github.com/recelilious/Paneport/pull/240) and [#241](https://github.com/recelilious/Paneport/pull/241)), the accepted contracts ([#242](https://github.com/recelilious/Paneport/pull/242)) and `feat/record-gaps` ([#244](https://github.com/recelilious/Paneport/pull/244)). The Wine fork is at `9be11f1`, which merges `3ed0925` (`paneport/L8-text`) and `914fd09` (`paneport/L8-tls`).
  - **Template version.** `eng/template-version.txt` is 6, above the 4 and 5 of the two sides. A later change of the template needs a higher number.
  - **Verification.** The build and the tests of `eng/ci.slnf` and the checks of the repository pass on the workstation. The builds for macOS and iOS and the harness cases run in CI only.
- **2026-12-23 (UTC), branch `fix/m8-4-legal-d3d11-calls`, based on `feat/l8-directwrite-text`: legal calls that ended the app.** Claude Opus 5.6 wrote the changes. The work is no Small stage of its own; the coordinating session gave it to this stage.
  - **Why.** DXMT ends the process at a call that it does not implement. Several of them are calls that a game may make, one because the device claimed a feature that is not there.
  - **Done.** The DXMT fork at `d0158f24` on `paneport/M8.4-legal-calls`, two commits on `eae459f5` ([graphics-dxmt.md](../graphics-dxmt.md) section 4). The message of the first, `86a83bae`, names the stage S8.4.5 by mistake. `d3d11_calls.exe` with the cases `d3d11_calls` and `d3d11_calls_d3d12_first`, and two rows of the device page.
  - **Decided under the delegation of 2026-12-22, not approved by recelilious.**
    - An update of a staging resource is ignored and not written, as the plan had it, because Windows ignores it.
    - A command list in a deferred context is executed and not dropped with a line in the log, which the plan allowed too: it took about 60 lines.
    - `eng/template-version.txt` is 7, because the prefix holds a copy of `d3d11.dll`. The second join, on the branch of [#233](https://github.com/recelilious/Paneport/pull/233), takes 6; [#217](https://github.com/recelilious/Paneport/pull/217) needs a higher number than 7 when it merges after this.
  - **Verification.** `d3d11_calls.exe` passed on Windows 11 for x86-64 and i686, on Microsoft's software device ([tests/win32/README.md](../../../tests/win32/README.md)). The changed files of the fork compile for ARM64EC and i686 without a warning. The build of DXMT and the two cases run in CI. One adversarial review found one high and three medium errors: a partial update of a constant buffer in a command list that still ended the process, a dynamic texture that a list wrote, a map of a subresource that is not there, and hand-overs that no check covered. All are fixed, and so are its low findings but one, the limit in graphics-dxmt.md section 4.
  - **Not verified on a device.** Everything.
  - **First run on a Mac.** Run 51239740456 built DXMT and judged neither case: the lines of the two expected files had no `= ` in front, so the harness refused them and a native test failed. They have it now. The Wine fork is at `0a3096e` on its branch `paneport/M8.4-legal-calls`, which merges `paneport/L8-text` (`1395690`) into `paneport/L6-cpu` (`5153ca7`).
  - **Left.** The calls of tiled resources. No check draws, so the numbers of two queries that count something different are not compared.
- **2026-12-23 (UTC), branch `feat/l8-directwrite-text`: two faults that the first run of `tls` on a Mac found.** Claude Opus 5.6 wrote the changes.
  - **Found.** Run 51234885965: 132 cases passed in single mode and 87 in pool mode, and `tls` failed in both. Its line 4 failed because `crypt32` read `hExclusiveRoot` only from a structure of the newest size. Its next line failed because `rsaenh` stored a new key only when its container was closed, so Schannel found no key for the server's certificate. The program ended there, so the lines after it have not run on a Mac.
  - **Done.** The Wine fork's branch `paneport/L8-text`: `b8196fd` and `1395690`. The test stays as it was, because Windows passes it.
  - **Not covered.** The message of `secur32` that it cannot open the service manager stays in the log. It concerns NTLM and Kerberos, which need Windows' `lsass` service, and no session runs services. Schannel does not need it.
  - **Verification.** Both faults follow from the code and the log. The fix is built and run in CI only.
- **2026-12-23 (UTC), branch `fix/m8-4-cap-cases`: two cases of the frame rate cap that failed on the runner.** Claude Opus 5.6 wrote the changes.
  - **The detach of two seconds.** `d3d11_triangle_cap_ended` failed in run 51276258014 with 2,140 ms in single mode and 2,124 ms in pool mode. The driver waited for a drawable whose thread had ended. It now knows whose each drawable is: one that an ended thread had not presented is off the count at once, and once all the threads have ended the wait for the GPU is half a second at most ([display-driver.md](../display-driver.md) section 6). The case keeps its limit of 1.5 seconds. The Wine fork's branch `paneport/M8.4-cap-cases`, on `0a3096e`.
  - **The slow presents.** `d3d11_triangle_cap` failed once, in pool mode of run 51276723734, with a mean of 67.57 ms. The mean was near its bound in every run that was read, because of a few stalls, while the median was at the cap. The case now judges the median, at 1.4 times the cap's interval, so a cap that halves the rate still fails ([runtime-macos-harness.md](../runtime-macos-harness.md) section 5.7).
  - **Decided under the delegation of 2026-12-22, not approved by recelilious.** Both changes, and the half second.
  - **Verification.** One adversarial review found nothing high or medium and three low points, which are fixed. The driver's accounting ran outside Wine, under the thread sanitizer, in seven orders of a thread's end, a completion and a wait. The median ran on made-up times: an even pace and one with stalls pass, half the rate fails. The driver is built, and both cases run, in CI only.
  - **Not known.** Why the runner's command buffer did not complete, and what stalls the presents for about 200 ms. The error output of the cases now says more about both.
- **2026-12-23 (UTC), branch `docs/l8-font-sizes`: what text costs the app, and the first passes on a Mac.** Claude Opus 5.6 read the results.
  - **Passed in single and pool mode.** `tls` with all its lines, `tls_host_roots` and `text_directwrite` in run 51276327220, and these with `d3d11_calls` and `d3d11_calls_d3d12_first` in run 51282530157.
  - **Size.** 1.3 MB installed and 0.6 MB in the .ipa ([fonts.md](../fonts.md) sections 2 and 4). The .ipa grew by 0.7 MB between the builds of 7584c60 and cb1ff33, other work included.
  - **Not measured.** The memory of a running game with text.
- **2026-12-23 (UTC), branch `feat/m8-4-small-window`: a game whose window is smaller than the screen.** Claude Opus 5.6 wrote the changes.
  - **Found.** Gunbrella, the game of L6, starts in a window of 640x360. The layer stretched its image over the whole screen, and touches and the cursor used another scale than the image. A message box above a game was invisible.
  - **Done.** The picture of a small window shows whole, in its own shape and centered, and touches, the cursor and the windows above the game's use the same mapping ([display-driver.md](../display-driver.md) section 6). The Wine and DXMT forks' branches `paneport/M8.4-small-window`; the two move together, because the table between them has version 2. No host interface changed.
  - **Review.** One adversarial review found nothing high and two medium points, which are fixed. An image of another shape than its window, in a window that nearly has the screen's shape, filled only a part of the drawable. A message box, which Wine centers on the monitor, could lie outside the screen; now the picture gets smaller until both fit. Of the low points, the place of a window above after a change of the picture alone is fixed, and four are written down as limits.
  - **Template version.** `eng/template-version.txt` is 12, because the prefix holds copies of `d3d11.dll` and `winemetal.dll`, and an old `winemetal.dll` does not fit the new Unix library. 11 is taken by [#249](https://github.com/recelilious/Paneport/pull/249).
  - **Decided under the delegation of 2026-12-22, not approved by recelilious.** The changes of both forks; that a touch beside the picture goes to its edge; that a message box shows over the picture, which gets smaller when the box would lie outside.
  - **Verification.** The mapping ran outside Wine under the address sanitizer, with the numbers of the harness's script and with every position of a window that covers the monitor, which maps as before. The driver's files passed a syntax check against stand-ins of Apple's headers, and DXMT's Windows side one with llvm-mingw. `small_window.exe` passed on Windows. The driver runs in CI only.
  - **Not covered.** How the picture looks on the phone. Programs that draw with GDI alone still take the whole layer when a later layout gives the game a smaller part.
