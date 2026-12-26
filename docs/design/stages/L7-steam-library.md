# L7 Steam library and downloads

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-10-29T00:46Z |

Back to the [development plan](../development-plan.md).

## Stage status

| Stage | Title | Level | Status | Branch or PR | Last session |
|---|---|---|---|---|---|
| L7 | Steam library and downloads | Large | Accepted | [#278](https://github.com/recelilious/Paneport/pull/278) | 2026-12-26 |
| S7.0.1 | Desktop download check | Small | Done | `fix/steam-own-licenses` | 2026-12-24 |
| S7.0.2 | Save backup notice and export | Small | Done | `feat/s7-0-2-save-export` | 2026-12-17 |
| S7.0.3 | Compatibility entries for the test titles | Small | Done | `feat/l7-titles`, `feat/l7-title-b`, `docs/l7-second-title` | 2026-12-26 |
| S7.0.4 | 32-bit Direct3D 11 path | Small | Done | [#236](https://github.com/recelilious/Paneport/pull/236), `test/suspended-threads`, `fix/exit-locks` | 2026-12-24 |
| M7.1 | Sign-in, library and downloads | Medium | Done | `feat/m7-1-library-and-downloads`, `feat/m7-1-pages` | 2026-12-17 |
| S7.1.1 | Library sync | Small | Done | | |
| S7.1.2 | Download queue, free-space check and resume state | Small | Done | | |
| S7.1.3 | Chunk writer and file assembly | Small | Done | | |
| S7.1.4 | Background task integration | Small | Done | | |
| S7.1.5 | App manifest writer | Small | Done | | |
| S7.1.6 | Updates | Small | Done | | |
| S7.1.7 | Sign-in UI | Small | Done | | |
| S7.1.8 | Library and downloads UI | Small | Done | | |
| S7.1.9 | Token store and sign-out | Small | Done | | |
| M7.2 | Classification and direct launch of Steam titles | Medium | Done | [#97](https://github.com/recelilious/Paneport/pull/97) | 2026-12-16 |
| S7.2.1 | Classifier on Steam install folders | Small | Done | [#97](https://github.com/recelilious/Paneport/pull/97) | 2026-12-16 |
| S7.2.2 | SteamStub detector reuse | Small | Done | [#97](https://github.com/recelilious/Paneport/pull/97) | 2026-12-16 |
| S7.2.3 | Launch decision | Small | Done | [#97](https://github.com/recelilious/Paneport/pull/97) | 2026-12-16 |
| S7.2.4 | Direct launch wiring | Small | Done | [#97](https://github.com/recelilious/Paneport/pull/97) | 2026-12-16 |
| M7.3 | 32-bit and fixed-base programs | Medium | Done | [#128](https://github.com/recelilious/Paneport/pull/128), [#135](https://github.com/recelilious/Paneport/pull/135), [#211](https://github.com/recelilious/Paneport/pull/211), [#217](https://github.com/recelilious/Paneport/pull/217) | 2026-12-23 |
| S7.3.1 | i686 and fixed-base test programs | Small | Done | [#135](https://github.com/recelilious/Paneport/pull/135), [#211](https://github.com/recelilious/Paneport/pull/211) | 2026-12-22 |
| S7.3.2 | WoW64 module build | Small | Done | [#211](https://github.com/recelilious/Paneport/pull/211), [#217](https://github.com/recelilious/Paneport/pull/217) | 2026-12-23 |
| S7.3.3 | 32-bit address window | Small | Done | [#217](https://github.com/recelilious/Paneport/pull/217) | 2026-12-23 |
| S7.3.4 | Fixed-base mapping | Small | Done | [#217](https://github.com/recelilious/Paneport/pull/217) | 2026-12-23 |
| S7.3.5 | C-0004 change proposal for D11 | Small | Done | [#128](https://github.com/recelilious/Paneport/pull/128) | 2026-12-17 |
| S7.3.6 | 32-bit pieces in the template prefix and the app bundle | Small | Done | [#217](https://github.com/recelilious/Paneport/pull/217) | 2026-12-23 |

## L7 Steam library and downloads

| Field | Value |
|---|---|
| Level | Large |
| Depends on | L6, M2.3 |
| C-0012 gate | Phase 3, "Steam download" (C-0012 section 3) |
| Size | M |
| Branch | `feat/l7-steam-library` |
| Decisions needed | D6 (the two test titles, with the conditions listed under the acceptance steps): title A is Dusk City (Steam app 2973120), chosen by recelilious on 2026-12-24, and title B is the free demo of Disjunction from GOG, chosen on 2026-12-26. D10 (whether exporting saves to `Documents/` is enough): enough (2026-12-17). |

**Goal.** recelilious signs in to Steam on the iPhone with their own account, browses the library, downloads a DRM-free game they own and plays it, and starts a fixed-base or 32-bit game that loads correctly. That is the phase 3 gate (C-0012 section 3). The stage also leaves L8 a library with verified installs, Steam app manifests and a launch decision that already sends protected titles to the Dock path.

**What recelilious will see.**

- A sign-in page that takes the account name and password and then asks for approval in the Steam mobile app on the same iPhone. It also offers a Steam Guard code instead, and a QR code for a Steam app on another device (C-0007 section 3).
- A library page with the owned titles that have Windows depots, each with its size and install state.
- A title details page that says whether the title starts directly. A title that needs the Dock path says so and cannot start until L8.
- A downloads page with progress, pause, resume and cancel. While Paneport is in the background, iOS shows the download's progress in a Live Activity.
- The DRM-free game, installed through Paneport, running full screen.
- The fixed-base or 32-bit game reaching its main menu.
- A notice that saves inside the prefix are not backed up, with the export that D10 settles (C-0004 section 4). Settings has a Game saves section with both ([save-export.md](../save-export.md)).

**Acceptance steps.**

Before the run:

- M7.1, M7.2 and M7.3 are Done. S7.0.2 and S7.0.3 are done, and S7.0.4 is done or Dropped. Step 1 runs S7.0.1.
- D6 names two titles from recelilious's own library. Both must take the Direct path: no `steam_api.dll` or `steam_api64.dll` anywhere in the install folder or in any program's imports, no SteamStub, and `ceg` set to `no` in a reviewed entry (C-0007 section 5, C-0008 section 5). Both should use Direct3D 10 or 11, which DXMT covers (C-0004 section 2), because the Direct3D 9 path may still be open (plan section 8). Both should fit the memory limit.
  - Title A is a DRM-free Steam game, ideally a small download. It is Dusk City (Steam app 2973120, D6, 2026-12-24), a 64-bit Unity game of about 0.3 GB. Its download is probably over within the two minutes of step 7, so steps 7 and 8, the background and the resume, are done with a second, bigger download of recelilious's choice, which is not named here. They come after step 12, because step 8 closes Paneport, and the export of step 12 holds the times of title A's download only when Paneport stays open from its end to the session (step 9). recelilious decides whether this counts.
  - Title B is a fixed-base x86-64 game or a 32-bit game. It may come from Steam or be a copy the user imports, which makes it a `local-` title (C-0008 section 1). A 32-bit Direct3D game also needs S7.0.4. The fixed-base examples in the research are large commercial titles (`process_and_memory_model.md` Q3), which often need the Dock path, so a suitable title B may be hard to find. A list of files without a Steam file does not settle it, because SteamStub sits inside the program and adds no file: before a title is chosen, recelilious starts it on Windows with the Steam client closed. It is the free demo of Disjunction from GOG (D6, 2026-12-26), a GameMaker game that comes only as a 32-bit program and draws with Direct3D 11.
- D10 is recorded.
- The build under test comes from the L7 branch, its bundled `compat/` snapshot holds the entries of S7.0.3, and it is installed through a supported route (C-0009 section 5). StikDebug and its pairing setup work as they did for L3 (C-0006).
- Paneport starts signed out. A token left in the keychain by an earlier gate survives the switch from the device test app (plan section 7.3), so sign out first if needed.

Steps:

1. On Windows, run S7.0.1 with the same commit. Expected: the install completes and verifies, the resumed download did not start from zero, the app manifest appeared only at the end, and after a restart the desktop app asks for sign-in again.
2. On the iPhone, open Paneport and Diagnostics. Expected: the native host and the memory limit show. Note the values the evidence record needs, read the same way as in earlier records. If the JIT setup page warns that JIT has not been verified on this iOS build (C-0006 section 6), note that too.
3. On Library, tap "Sign in to Steam", type your account name and password and tap "Sign in", then approve the sign-in in the Steam mobile app on the same iPhone. Expected: Settings reads "Signed in" under "Steam account", and Library loads. If approval is not offered, tap "Enter a code instead", use a Steam Guard code, and note which way you used.
4. Close Paneport in the app switcher and open it again. Expected: still signed in, with no password prompt.
5. Open Library. Expected: owned titles with Windows depots are listed with their sizes. Title A, and title B if it comes from Steam, read "Not installed".
6. Open title A's page and tap "Install", and note the time. Expected: the download starts, and its progress shows on the Downloads page. The page names the space the title needs and the free space only when there is too little.
7. During the download, go to the Home Screen for at least two minutes. Expected: Downloads does not say "Downloads stop when you leave Paneport. iOS did not allow them in the background.", and a Live Activity shows the progress. Back in Paneport, the progress has moved on.
8. During the download, swipe Paneport away in the app switcher, then open it again. Expected: the download continues by itself once Steam is connected, from about where it stopped, not from zero. One that iOS paused in the background waits for a tap on "Resume" (C-0007 section 4).
9. Wait for the download to finish, note the time, and open title A's page. Do not close Paneport before step 10: the export of step 12 holds the start and the end of the download only when the session follows it in the same run of the app (library-and-downloads.md section 8), and otherwise the noted times count. Expected: it reads "Installed", "Launch path" reads "Direct", which takes no Steam API, no SteamStub and `ceg` `no`, and "Starts directly." stands above "Play". The page has no row for these markers and does not say whether the game ships a `steam_appid.txt`. Note the launch path, and the reasons if there are any, for the record (C-0007 section 5). The scan logs its cost without a path, as a line that starts "Classified a Steam title in" with the time, the number of files and the bytes read (steam-classification.md section 6). That line is in the app's own log, of which an export holds only the last lines, 300 of this run and 100 of each of the three runs before it (session-flow.md section 8), so it may be missing there. The export of a session holds the same three numbers for its own title. Take them from there for the largest Steam title of the run.
10. Tap "Play" on title A's page, and "Set up JIT" when it asks for JIT. Expected: State on the JIT setup page reads "Ready (ready)" (C-0006 section 5), and the game starts full screen and reaches gameplay.
11. Tap "Menu", then "Start the 10-minute measurement" (M6.5), and play until it ends. Expected: no crash and no memory kill. Take from the export of step 12 the median and 1% low frame rates, the peak footprint, the thermal state over time, the memory limit and whether Game Mode was active (C-0011 section 1). C-0012 sets no frame-rate threshold for this gate.
12. Tap "Menu", then "Quit game", then "Close Paneport" on the relaunch prompt (D9). Open Paneport again and tap "Export the last session" on Library, because the next session replaces it. Expected: title A still reads "Installed".
13. Install title B, or bring it in with "Add a game". Open its page, check it, and start it, enabling JIT as in step 10. For an imported title, give the declaration of L6 step 6 first if it is true of the title. Expected: "Launch path" reads "Direct". It reaches its main menu or first interactive screen and stays responsive for at least two minutes. The export of the session shows the main image at its preferred base for a fixed-base title, or a 32-bit guest window set up for a 32-bit title: the lines `main image: mapped at …, wants …` and `wow64 window: base …` ([wow64.md](../wow64.md) section 5), which a build from before M7.3 lacks. Note which case you tested. Then quit the game, relaunch Paneport and export the session as in step 12.
14. Open Settings and read the "Game saves" section, then tap "Export saves". Expected: the notice says that the saves are not backed up, and a progress bar runs and ends in a line with the number of folders and files and where to look. The Files app shows, in Paneport's Saves folder on the iPhone, a folder for each prefix that has a user folder, named for the prefix and the UTC time, such as `shared-20261217T083000Z`. It holds the prefix's user folders (`Desktop`, `Documents`, `AppData` and the like), among them a save file of title A where the game wrote one. Tap Export saves again. Expected: a second folder, with a later time or a `-2` in its name, and the first is unchanged. Details: [save-export.md](../save-export.md).
15. Optional, if you own a small title that uses the Steam API: install it and open its page. Expected: "Launch path" does not read "Direct", and the page gives the reasons. While the build pins no build of Valve's client, it says "This game needs Steam's own software to run, and this version of Paneport does not support it yet." and offers no "Play".
16. Optional: sign out, then sign in again once with a Steam Guard code ("Enter a code instead") and once with "Use a QR code instead", scanned by the Steam app on another device. Expected: both work.
17. Optional, if one of the titles gets an update during the stage: open its page. Expected: it reads "Update pending", and the title starts only after "Update" has finished (C-0007 section 4).
18. Leave a download unfinished, if you can. In Settings, tap "Sign out of Steam", then "Sign out". Expected: Settings reads "Signed out", Library offers "Sign in to Steam", and Paneport is still signed out after you close and reopen it. As `docs/design/library-and-downloads.md` section 15 says, the installed titles stay in the list and can be removed, and their updates wait for the next sign-in. The titles that are not installed leave the list. The unfinished download stays on Downloads as "Paused" and can be cancelled; it goes on after a sign-in and a tap on "Resume".
19. Read the exports of steps 12 and 13. Expected: they contain none of the items that C-0012 section 4 forbids, such as the account name, the Steam ID or a token. Attach them to the record.

How the steps check the gate. The criteria are quoted from C-0012 section 3: "The user signs in with their own account, downloads a DRM-free game they own and plays it, and a fixed-base or 32-bit game loads correctly."

| Gate criterion (C-0012 section 3) | Checked by |
|---|---|
| The user signs in with their own account | Step 3 |
| Downloads a DRM-free game they own | Steps 5 to 9: the library lists title A as owned, and its classification shows no Steam API, no SteamStub and `ceg` `no` |
| And plays it | Steps 10 and 11 |
| A fixed-base or 32-bit game loads correctly | Step 13 |

The gate passes when the steps in the table meet their expected results. The other steps check the rest of the stage: the token store, background progress and resume, the save notice and export, sign-out and the scrubbed export. A failure there is recorded and fixed, and recelilious decides whether L7 is accepted.

**Evidence record.**

- File: `docs/evidence/YYYY-MM-DD-l7-steam.md`, with the date in UTC (C-0012 section 4). The [record](../../evidence/2026-12-26-l7-steam.md) says where each field is read. recelilious fills in the observed results or attaches the logs (C-0012 section 2 item 3).
- Fields that C-0012 section 4 requires:
  - the gate (phase 3, Steam download) and the build, as commit hash and version;
  - the device model identifier, and the iOS version and build;
  - the signing route (free or paid team), the sideloading tool and its version, and the values of `get-task-allow`, `increased-memory-limit` and `extended-virtual-addressing` in the installed app;
  - the JIT enabler and its version, whether Game Mode was active, and the memory limit read during the run;
  - the steps, the expected and observed results, the metrics, and scrubbed logs;
  - the verdict (Pass, Fail or Waived), the tester as a project handle, and the date.
- For this gate the record also holds: each test title's name, Steam app ID or local slug, and Steam build ID; the classification results of both titles (C-0007 section 5); the download size and time; how background progress and resume behaved; the sign-in method used; frame rates, peak footprint and thermal states (C-0011 section 1); which of fixed-base or 32-bit was tested and what showed it; and the outcome of S7.0.1.
- It never contains a UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path (C-0012 section 4). Screenshots show no account name, no avatar and no other titles of the library.
- Once the record is merged, the phase 3 row of `docs/evidence/README.md` links to it (C-0012 section 3), and the entries of S7.0.3 gain test reports that name it (C-0008 section 4). Reports with a commit hash as `paneportVersion` do not count toward the rating until a release (C-0008 section 3).

**Integration session.**

The L7 session starts when M7.1, M7.2 and M7.3 are Done and D6 and D10 are recorded. Besides the files the kickoff prompt names, it reads C-0004 section 4, C-0007 sections 3 to 5, C-0008 sections 1, 4 and 5, and C-0012 sections 3 and 4. Then it:

1. Wires the stages together in both app heads. Sign-in and the library (M7.1) feed classification and the launch decision (M7.2), and Direct titles start through the session flow of M6.5 with the 32-bit and fixed-base support of M7.3. It checks the flow on Paneport.Desktop with fake services up to the launch request, which the fake host receives but cannot run.
2. Does S7.0.3 with recelilious, and S7.0.4 if D6 picks a 32-bit Direct3D title. S7.0.2 is built already (session log of 2026-12-17); this session checks that its Settings section is in the app that step 3 inspects.
3. Confirms that the app from the `ios` job carries the 32-bit pieces of M7.3, the entries of S7.0.3 in its `compat/` snapshot, and the entry `io.github.recelilious.paneport.*` for the download task in its Info.plist.
4. Runs the `dotnet`, `native`, `ios` and `checks` jobs (C-0011 section 3), checks the evidence record template and the names in the acceptance steps against the build, writes the acceptance checklist, and opens the pull request with device behavior marked "not yet verified on device" (C-0012 section 1 item 9).
5. Hands S7.0.1 and the acceptance steps to recelilious. Small fixes found on the device go on this branch. Larger problems become new stages (plan section 2.3) once recelilious agrees.
6. After the run, completes the record with recelilious's results, updates the phase 3 row of `docs/evidence/README.md`, adds the test reports to the entries of S7.0.3, and sets L7 to Accepted once recelilious has merged the record.

**Small stages directly under this stage.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S7.0.1 | Desktop download check | `src/Paneport.Desktop` on recelilious's Windows workstation; downloads go to a folder outside the repository, so no game file can be committed (C-0002 section 6) | recelilious signs in (Claude never handles the account name, the password or the codes), downloads a small owned title, closes the app halfway and finishes the download after reopening it. Pass: the app reports the install as complete and verified, the resumed download does not start from zero, the app manifest appears only at the end, and after a restart the app asks for sign-in again because no token was written to disk (C-0007 section 3). The desktop head does not classify the real files, because C-0007 section 5 checks real game files only on the device. The result goes into the evidence record without account data or paths. |
| S7.0.2 | Save backup notice and export | `src/Paneport.Core`, `src/Paneport.UI`, `src/Paneport.iOS` | Applies D10 to the open item of C-0004 section 4. A Core test exports a synthetic prefix user folder into a temporary folder that stands in for `Documents/` and compares the copy file by file. A headless UI test shows the notice. If an earlier stage already built the notice and the export, this stage only checks them against D10. Work beyond the notice and the export becomes a new stage. Built on 2026-12-17, after D10 and before the L7 session ([save-export.md](../save-export.md), session log below). |
| S7.0.3 | Compatibility entries for the test titles | `compat/titles/` | Entries for both D6 titles (`steam-<appid>.json`, or `local-<slug>.json` for an imported copy) validate against `compat/schema/title.schema.json` with M6.4's loader, and each file name matches its `id`. `executable`, `architecture` and `ceg` come from recelilious's own checks and nothing else (C-0008 section 5). Whether the schema lets an entry set `ceg` while the other `drm` values come from the device classification is to be confirmed against M6.4's schema; if it does not, the other values come from the classification the device showed (C-0007 section 5). The `checks` job passes. |
| S7.0.4 | 32-bit Direct3D 11 path | `external/Paneport-dxmt` on `paneport/L7`, `tests/win32/`, `tests/runtime/` | Runs only if D6 picks a 32-bit Direct3D title. The i686 build of the Direct3D 11 triangle passes the same pixel check on the macOS harness as the x86-64 build (M5.2), with DXMT's 32-bit PE modules in `wine/i386-windows/` (C-0009 section 4). DXMT builds for i386 (session log of 2026-12-22). If the work outgrows part of a session, it becomes a new stage and D6 picks a fixed-base title instead. If D6 picks a fixed-base title, this stage is Dropped with that reason. |

**Notes from earlier stages.**

- M6.4 ([L6 brief](L6-2d-game.md#m64-compatibility-database-core), session log of 2026-10-31): the schema lets an entry set only `ceg` while the device's classification fills in the other `drm` members (`compat-db.md` section 4, exception 1), which answers the question in S7.0.3.
- M6.4 ([L6 brief](L6-2d-game.md#m64-compatibility-database-core), session log of 2026-11-10): an entry's reviewed `drm` counts only while the device runs the reviewed program (C-0008 1.1 section 1). For an entry of S7.0.3:
  - a `local-` entry lists in `exeSha256`, a field that S7.0.3 does not name, the hash of the copy on the device; otherwise the title gets `UnreviewedBuild` and is refused once classified;
  - a `steam-` entry names `executable`, because without a program the title takes the Dock path even when its classification allows the Direct path, and a device `executable` where the entry names none is another program;
  - a `steam-` entry sets only `ceg`, unless it has a reason to set another member, because a reviewed `steamApi` or `steamStub` would also cover a program that an update puts at the same path (`compat-db.md` sections 4 and 5).
- M8.3 ([L8 brief](L8-dock-alpha.md#m83-compatibility-checks-and-reports), session log of 2026-11-23): `tools/CheckCompat.cs` in the `checks` job checks the entries of S7.0.3 against the schema, and checks their file names, the launch and allow-list rules, the rating and the evidence records. A report names a record that the same change adds or that is merged already. The entry's `rating` is the computed one: `untested` while the reports name commit hashes, and after a release the lowest of what the target devices report on the highest release, each device's latest report replacing its earlier ones (`compat-db.md` sections 2.2 and 8.1).
- M7.1 (session log of 2026-12-13): acceptance step 18, after a sign-out: installed titles stay in the list and can be removed; their updates wait for the next sign-in; titles that are not installed leave the list; unfinished downloads stay as paused on the Downloads page and can be cancelled, and after a sign-in they go on after a tap on Resume (`library-and-downloads.md` section 15).
- M7.1 (session log of 2026-12-13): step 1 runs `dotnet run --project src/Paneport.Desktop -c Release -- --folder <path>`, with a folder outside any git working tree. Step 8: a download that was running when the app was swiped away goes on by itself once Steam is connected; one that iOS ended in the background waits for a tap on Resume. Step 6: the page shows the space needed and the free space only when there is not enough (sections 7, 12 and 13).
- M7.1 (session log of 2026-12-13): nothing of the background task is verified on a device. The task's identifier is the installed app's bundle identifier and `.download`, and Info.plist permits it with `io.github.recelilious.paneport.*`. Step 7 settles whether iOS accepts that after a sideloading tool changed the bundle identifier: start a download, open the Downloads page and look for the sentence that downloads stop when the user leaves Paneport. It must not be there, and the Live Activity must appear after Home. If the sentence is there, the app's own log (Developer, "Previous run", in the device test app; an export holds its last lines too, session-flow.md section 8) says whether Info.plist did not permit the identifier, or iOS refused the registration or the request (section 13). The step also covers two returns to the app, one while the download still runs, where it must go on without a pause, and, with L7's game, that no Live Activity stays while the game runs.
- M7.2 (session log of 2026-12-16): each scan logs one line with its time, the files it met and the bytes it read, with no path, for example "Classified a Steam title in 840 ms, 2113 files, 1572864 bytes read: no marker." The line therefore gives the scan time that M7.2's risks ask L7 to note on the device. It is in the app's own log, of which an export holds the last lines (session-flow.md section 8), and since `feat/record-gaps` the export of the title's session holds the numbers as well (step 9). A scan runs after an install or an update, at start for a title that is not classified yet, and before a launch unless this run already scanned the same content; the title page shows "Checking the game's files." while it waits or runs (`steam-classification.md` sections 6 and 11).

**Session log.**

- **2026-12-26 (UTC), branch `feat/contracts-and-save-export`, based on `main` at `554d2d65`: the save export leaves out the data of Valve's client (S7.0.2).** Claude Opus 5.6 wrote it. The session that builds the interface had found the fault while it wrote the file manager.
  - **The fault.** An export copied the whole user folder of a prefix into `Documents/Saves/`, and with it `AppData/Local/Steam`, where the client can keep a sign-in. The cleanup of C-0007 section 3 deletes what it knows at each start, so it took a failed cleanup. No device has had the client in a prefix yet.
  - **The repair.** `ValveCacheTable.UserDataFolders` names the three folders, and the export neither copies nor counts them ([save-export.md](../save-export.md) section 3).
  - **In the same pull request.** C-0007 1.6, C-0008 1.4 and C-0004 1.9 and 1.10, which recelilious accepted on 2026-12-26, and `x86_lock_wake` alone on the runner ([runtime-macos-harness.md](../runtime-macos-harness.md) section 6).
  - **Review.** Three agents, one of them only to refute the others. No fault in the code. The texts that the accepted contracts had left behind are repaired here.
  - **The first run** ([51998191460](https://github.com/recelilious/Paneport/actions/runs/51998191460)) failed in two places, neither of them by this change:
    - **The package scan** took six bytes of two instructions in the app's executable for an e-mail address. In machine code it counts only a text of 16 characters or more now, or one that a zero byte ends ([release-engineering.md](../release-engineering.md) section 9.4). Three more agents reviewed that.
    - **`kill_at_start_short`** hung in pool mode, as once before. The cause is found and needs a change of the Wine fork ([the log of M8.1](L8-dock-alpha.md)). This pull request does not repair it.
  - **Left.** Six sentences of C-0004, C-0005, C-0007 and C-0008 do not fit the accepted texts yet, among them the one on this export. They need recelilious's approval, before S8.5.6 and S8.5.9 join `main`.
- **2026-12-26 (UTC), branch `docs/l7-second-title` ([#278](https://github.com/recelilious/Paneport/pull/278)): the gate passed, and recelilious accepted L7.**
  - **Plan edit.** None.
  - **The gate.** recelilious signed in with their own account, downloaded Dusk City on the phone and played it, and the free demo of Disjunction, a 32-bit game without relocations, loaded and ran ([record](../../evidence/2026-12-26-l7-steam.md)). So the phase 3 gate is Pass.
  - **The acceptance.** With the four results before them, recelilious was asked whether the third phase counts as passed, and answered that it does. So L7 is Accepted (plan section 2.4).
  - **What the acceptance leaves open.** They were told of both parts. The picture of Disjunction is stretched, and a setting for the shape of the picture is being designed. These steps are outside the gate and have not run on the phone: a bigger download in the background and after a forced close (7 and 8), the export of saves (14), the optional steps (15 to 17) and the sign-out (18). A failure in one is recorded and fixed.
- **2026-12-26 (UTC), branch `docs/l7-second-title`: title B on the phone, and its entry.** recelilious ran step 13 with the package of `f57d8a37`, which holds no entry for the title. The [record](../../evidence/2026-12-26-l7-steam.md) has the values.
  - **Result.** The demo of Disjunction, imported, read "Direct". It reached its main menu after a few seconds, with sound and working buttons, and did not freeze in a session of 2:55. It ran as a 32-bit program at its preferred base in the guest window. The median was 60.0 fps, the 1% low 54.6, and the peak footprint 2,155 MiB. G4 is met by these readings, and with it all four criteria. S7.0.3 is Done: `compat/titles/local-disjunction-demo.json` has the hash, a memory estimate of 1,403 MiB and the report. The verdict of the gate and the acceptance of L7 stayed with recelilious, who gave both that day (entry above).
  - **Learned.** A 32-bit game runs on the phone, not only the test program. The picture was stretched sideways, while Gunbrella, of the same engine, showed in its own shape. The export shows a layer of 2622x1206 pixels, a swap chain that the game changed itself and, at 2:19, DXMT asking for a display mode of that size. The cause is not known.
  - **Left.** The shape of the picture; recelilious suggests a setting. Steps 7 and 8 with a bigger download, and steps 14 to 18. The new entry is not yet in a package: not yet verified on device.
- **2026-12-26 (UTC), branch `docs/l7-second-title`: S7.0.3, title B is chosen.**
  - **Decision** (recelilious, 2026-12-26): the free demo of Disjunction from GOG, version 1.0.2, brought in as a copy.
  - **Known before the test.** GOG's public list names 13 files, about 376 MB, and no Steam file among them. PCGamingWiki lists the game as a 32-bit program only, with Direct3D 11. It is made with GameMaker, like Gunbrella, so the engine is known and the 32-bit path is what is new.
  - **Left.** The check of the installed copy on Windows, step 13 on the phone, and the entry with its report. Not yet verified on device.
- **2026-12-26 (UTC), branch `feat/l7-title-b`: S7.0.3, title B stays open.**
  - **Tried.** recelilious picked a 32-bit Unity game of their Steam library whose list of files names no Steam file, and started it on Windows the same day. It opens the Steam client, so it has no Direct path and is not title B. Which protection does that was not looked at.
  - **Tried next.** Samorost 1 (Steam app 1580970), a free 32-bit game that recelilious chose, opens on Windows with the Steam client closed. But its folder holds `steam_api.dll`, and so does the edition on GOG by GOG's public list of files. A title with that file belongs to the Dock path (C-0007 section 5), whether it comes from Steam or is imported, so it is not title B either.
  - **Found.** No 32-bit program had run on the phone: M7.3 and S7.0.4 passed on the Macs only. So `x86_smoke.exe` of the device test flavor ran there first, on 2026-12-26 (`iPhone18,1`, iOS 27.4, package `f57d8a3799c7`). Picture and sound were right, and after its 60 s it ended with `result: pass`. The window of 4 GiB lay at `0x7600000000`, and the program at its own base in it, `0x7600400000`.
  - **Done.** The eight cases of `d3d11_scenes.exe`, `d3d11_compute.exe` and `swap_chains.exe` have `x86_` forms. A Unity game makes such calls, and DXMT's 32-bit modules had seen only those of a 2D game. A trial on a Mac passed all eight in single and pool mode, beside their x86-64 forms ([51919130995](https://github.com/recelilious/Paneport/actions/runs/51919130995)).
  - **Learned.** That a game starts without Steam says nothing about the files it brings. GOG publishes the file lists of its games, so for a copy from there the names are read before the title is proposed. Steam shows them only to an account that owns the game.
  - **Left.** Another title B, now a copy from outside Steam that recelilious imports. It starts on their declaration (C-0008 section 5), so step 13 can run before its entry is in a package. The entry follows with the report.

- **2026-12-26 (UTC), branch `feat/l7-causes`: the record names the graphics memory, and the log what fails on the way to Steam.** For the two findings of title A on the phone that the record and the log could not explain. The app behaves as before.
  - **Done.** A `memory` line of the session record has `graphicsMiB`, what Metal has allocated for the app, and `tools/SessionMetrics.cs` prints it for the line with the highest footprint ([session-flow.md](../session-flow.md) section 8). A lookup or a TCP connection of an HTTP client that fails is logged with its step, its seconds and its error. A failure after them, as of TLS or of the WebSocket upgrade, has no such line. "Finding a server failed" names the inner exception's type too. The iOS head logs the network path at its start and at each change ([steam-service.md](../steam-service.md) sections 8 and 11). No line holds a host name or an address. Both parts have tests.
  - **Not yet verified on device.** The reading of Metal and `NetworkWatch` are in the iOS head, which only CI builds. The next session's record and log should answer both questions.

- **2026-12-26 (UTC), branch `docs/l7-dusk-city`: title A on the phone.** recelilious ran steps 2 to 6 and 9 to 12 with the package of `864320c3`. The [record](../../evidence/2026-12-26-l7-steam.md), renamed to the date of the run, has the values.
  - **Result.** Criteria G1 to G3 pass. The sign-in by approval in the Steam app was still there after a restart, and the library was complete. Dusk City came down in 32 s, read "Direct" and started at the first tap. Its measurement of ten minutes had a median of 80.0 fps, the cap of that thermal state, and a 1% low of 75.9. A save in the game worked, and the game was quit after 35 minutes. G4 waits for title B.
  - **Found: 48 s at about 6,800 MiB.** From 4:23 to 4:28 of the session the footprint rose from 1,607 to 6,753 MiB. It stayed between 6,720 and 6,874 MiB until 5:15 and fell to 2,675 MiB within a second. At the highest reading 1,317 MiB were still available; the peak between the readings was 6,941 MiB. The rest of the session stayed below 4,540 MiB. No log line falls into that time, so what the game showed then is not recorded. DXMT gives the blocks through which it uploads textures back step by step, so they would not show as a level line. Whether the game needs this memory or Paneport takes part of it is open, because the record does not tell graphics memory apart. The entry has no `memoryEstimateMiB` until this is known.
  - **Found: Steam out of reach.** From 06:20 to 06:23 UTC the app found no Steam server: each attempt ended at the limit of 10 s for a connection. The download at 06:27 ran to its end in 32 s. Five other starts of that day reached Steam in 2 to 7 s and two in 33 and 68 s; three more began with a failed search, and their logs end before a result. In a game at 05:43 UTC the connection ended and came back after 30 s; there each attempt ended after about 5 s, and no search for a server failed. The log gives only the type of the exception, not whether the name or the connection failed. An IPv6 address that does not answer is an unlikely cause: `api.steampowered.com` and two of Steam's connection servers had only IPv4 addresses when Claude looked them up on the workstation at 07:29 UTC. recelilious signed out in Settings at 06:23 UTC and in again before the download.
  - **Found: long frames.** 32 frames of the 35 minutes took more than 100 ms, two of them in the measurement; the longest took 727 ms. 19 of them come within 2 s of a line of DXMT about an upload of more than 32 MB, which points to loading for those.
  - **Left.** Title B with step 13; steps 7 and 8 with a bigger download; steps 14 to 18. The record's memory lines should name the share of the graphics, and the log what failed on the way to Steam.

- **2026-12-23 (UTC), branch `feat/record-gaps`: the values that the record needs from the app.** The export of a Steam title's session holds the cost of its scan, and the start and the end of its download when both fall into the same run of the app; a later run does not know them. `tools/SessionMetrics.cs` prints both. An imported title's page brings "Launch path" up to date, so step 13 no longer goes through Library. The record's template and steps 9 and 13 say so. **Left:** still nothing logs the base of the main image or the 32-bit window (M7.3).
- **2026-12-22 (UTC), branch `docs/evidence-templates`: the record's template and the names in the acceptance steps.** The [template](../../evidence/2026-12-26-l7-steam.md) says where each field is read, and lists the values that the app does not show. The acceptance steps name the pages and buttons of that day's code, and step 18 has the behavior after a sign-out. Three expectations were wrong and are corrected: the title's page shows no marker values and no `steam_appid.txt` (step 9), the line with the cost of a scan is in no export (steps 9 and 19), and the space is shown only when there is too little (step 6). **Left:** nothing logs the base of the main image or the 32-bit window, which step 13 needs from M7.3.
- **2026-12-17 (UTC), branch `feat/s7-0-2-save-export`, based on `main`: S7.0.2, the save backup notice and export.**
  - **Plan edit.** This brief did S7.0.2 in the integration session, after D10. recelilious answered D10 on 2026-12-17: until cloud saves work, the notice and an export to `Documents/` are enough. The stage needs nothing of M7.1 to M7.3, so it was built ahead, on its own, as S6.0.1 was for L6, and step 2 of the integration session now only checks it. The coordinating session proposed the edit on the same day. The rule went in first, in its own pull request ([#128](https://github.com/recelilious/Paneport/pull/128)): C-0004 1.5, which also records D11 for 32-bit guests (S7.3.5, see the session log of M7.3), and the folder `Documents/Saves/` in `StorageLayout`. The review of this stage's pull request then moved the staging out of `Documents/Saves/`, which C-0004 1.6 records, in a `contract` commit of its own ([#131](https://github.com/recelilious/Paneport/pull/131)).
  - **Done.** Settings has a Game saves section. It says that the saves in the prefixes are not backed up, and, where the head has an exporter, it offers Export saves, with a progress bar, Cancel and a line that says what was made and where to look. `SaveExporter` (`src/Paneport.Core/Saves/`) copies the user folder of each prefix (`drive_c/users/paneport`) into a new folder of `Documents/Saves/`, named for the prefix and the UTC time. It copies into a staging folder of `Library/Caches/Paneport/save-export/`, new for each run, and renames each copy into the Saves folder when every copy is whole, so that a failed or cancelled export adds nothing there. It leaves symbolic links out without following them, refuses before it writes when the free space is short, never changes a prefix, and deletes nothing in `Documents/Saves/`: the only things that it deletes are staging folders of the caches folder. Its messages and its log hold counts and exception types, no path. For it, `PrefixEntry` holds a file's size and `IPrefixFiles` lists the folders of a folder. The iOS head makes the exporter in its composition root. Info.plist needed no change: `UIFileSharingEnabled` and `LSSupportsOpeningDocumentsInPlace` are there already, and the storage bootstrap makes `Documents/Saves/` at launch, so the Files app shows it from the start. [save-export.md](../save-export.md) has the rules and the tests that check them.
  - **Open choices.** Where the notice shows (Settings, between JIT and About), its words and the button's are built as the stage recommends, and recelilious has not chosen yet. A different choice changes `SavesSection` and `SettingsPage.axaml` only.
  - **Verification.** Locally:
    - 36 new Core tests and 4 new headless UI tests: the export over a temporary folder for `Documents/` and the staging folder, compared with the user folder file by file; nothing changing inside a prefix; a cancel, a failed copy and a failed rename leaving nothing behind; the space check to the byte; the staging (a new folder for each run, the leftovers swept before the space is checked, nothing in the Saves folder deleted, whatever its name); links; and the section's words, states and cancel, also for a failure of any type. Deliberate faults made tests fail, one at a time, and were taken out again: two in the first round (the cleanup of the staging folders and the handling of links, which made four tests fail) and nine in the review round (the old deletion of `.staging-` names in the Saves folder, the sweep after the space check, a staging folder that is reused, a clean-up that catches only the file system's exceptions, a wrap of only the file system's exceptions, a failed run and a finished run that keep their staging folder, a section without its last catch, and one staging name for every run), each of which made at least one test fail;
    - the whole test run of `eng/ci.slnf` in Release, 3,621 tests, none failed and 2 skipped, as on `main`. One earlier run of the UI project failed `SteamTitleLaunchPageTests.ATitleThatIsNotClassifiedShowsCheckAgainAndTappingItAsksTheClassifier` four times in a row, right after a build. The test of M7.2 passes on the base commit and on a copy of this branch in another folder, and on every later run here. It asserts right after `Flush()`, while the page still reads the compatibility entries from files, so it depended on timing. [#127](https://github.com/recelilious/Paneport/pull/127) made it wait for the page's reload, and this branch has that fix with the merge of `main`;
    - the format check of `eng/ci.slnf`, the personal-data scan and the check for non-ASCII text.

    `Paneport.iOS` cannot be built on Windows, so the `ios` job of CI is the first to compile `CompositionRoot.cs`. gitleaks was not run locally.
  - **Review round.** The review of the pull request found that each export deleted every folder of `Documents/Saves/` whose name started with `.staging-`, whoever had made it, which C-0004's rule that an export deletes nothing there does not allow. The fix is in new commits of the stage branch and in a `contract` commit of its own ([#131](https://github.com/recelilious/Paneport/pull/131)): C-0004 1.6 puts the staging in `Library/Caches/Paneport/`. The export copies there, into a new folder for each run, and renames each finished copy into `Documents/Saves/`; it sweeps the leftovers of earlier runs from the staging folder, and from nowhere else, before it checks the space; and it deletes nothing in `Documents/Saves/`. The round also made `ExportAsync` wrap a failure of any type in `SaveExportException` and `SavesSection` catch whatever its exporter throws, and brought `app-shell.md` (the Game saves section), `ios-app-head.md` (the Files app shows `Import` and `Saves`) and `save-export.md` (the staging, the times that a copy does not keep, and a prefix that is in use) into line.
  - **Left.**
    - Acceptance step 14 on the phone: the Files app shows the export, and how long it takes with real saves.
    - recelilious's choices of place, words and button, and whether one button for all prefixes will do.
    - What is not built: restoring an export, an export of one game, `Public` and `ProgramData`, a button that opens the Files app, and cloud saves (save-export.md section 8).

- **2026-12-22 (UTC), branch `feat/s7-0-4-32-bit-d3d11`, based on [#217](https://github.com/recelilious/Paneport/pull/217): S7.0.4, Direct3D 11 for 32-bit programs.** The design is in [graphics-dxmt.md](../graphics-dxmt.md) section 6 and [wow64.md](../wow64.md).
  - **Plan edit.** The stage was to run only if D6 picks a 32-bit Direct3D title, and D6 is open. The coordinating session started it ahead of the decision, on top of M7.3, because it needs no title. If D6 picks a fixed-base title, the work stays: it is part of the 32-bit runtime then.
  - **DXMT fork**, `paneport/L7`, four commits on `88a7887` and a merge of the upscaler (`eae459f`), whose new call gets the same treatment: the Unix side finds the memory of a 32-bit caller through its window (`192b0f0`), the memory that 32-bit code shares with Metal fills whole pages of 16 KiB (`d804c71`), a 32-bit build writes linker maps (`71944c2`), and the log says when Metal refuses the memory of a caller (`8bfce89`).
  - **Wine fork:** the one fix that this stage needed, `a88ae08`, is on `paneport/M7.3` and came with [#217](https://github.com/recelilious/Paneport/pull/217), and so did the case `x86_window`.
  - **Build and packaging.** `eng/mac/build-dxmt.sh` builds the four modules for i386 as well and checks them as it checks the ARM64X ones, the runtime objects in their linker maps among the checks ([forks.md](../forks.md) section 9). The template prefix, the harness and the app take them from `i386-windows` beside `aarch64-windows`, and each script fails when they are missing. The bundle check requires them, the display driver among them; the notices and the package scan know them. The template's version stays 3, which has not shipped.
  - **Cases.** `x86_d3d11_triangle` is the pixel check of `d3d11_triangle` with the i686 build of the program. `x86_window` checks the display driver alone, so when only the triangle fails, the driver is not the cause.
  - **Verification.** Locally, on Windows and on ARM64 Linux under an emulator:
    - DXMT's PE side for i386, built with the pinned llvm-mingw: four modules, with no error. The checks of `build-dxmt.sh` passed on them, and failed on a wrong machine type, a missing import and an object that is not reviewed. The package scan found in them the texts that it finds in the ARM64X modules.
    - The PE side as ARM64X: every file compiles. The link was not done, because the test build of Wine has no ARM64EC libraries.
    - `window.exe` as an i686 program, in a forced window with pages of 16 KiB. It hung before the change in Wine and passes with it, on the null display driver.
    - `d3d11_triangle.exe` as an i686 program with DXMT's i386 modules, in the same window, against a stand-in for `winemetal.so` that has no Metal: it uses the fork's `caller_pointer.h` and its 32-bit entries of the shader converter, and reads what the calls point to. 30 frames, 2,398 commands, no bad pointer. The same run without a window passes too. No pixel was drawn, so this says nothing of the picture.
    - The Objective-C changes were compared for syntax with stand-in headers, since no Apple SDK is here.
  - **The run on a Mac** ([51183381223](https://github.com/recelilious/Paneport/actions/runs/51183381223), at `077de50b`): both halves of DXMT built with Apple's SDK, and `x86_d3d11_triangle` passed in single and in pool mode, twice in each, with the pixels, the cache and the count of presents that the x86-64 program must have. So did `x86_window`. The job as a whole failed in three cases of [#217](https://github.com/recelilious/Paneport/pull/217) whose setup was wrong (session log of M7.3 below), so the `ios` job has not packed the i386 modules yet.
  - **The joined lane** (2026-12-23). [#246](https://github.com/recelilious/Paneport/pull/246), with M8.4's fixes of Direct3D 11 calls and L6's and L8's work on text, TLS, the network and the processor's features, is merged here, and with it the forks: Wine `563ca33d` and DXMT `9f1ac27e`. The new Unix libraries convert the pointers of 32-bit callers with `ULongToPtr`, which adds the window's base, so they needed no change. The template is version 8.
  - **What the first `ios` job found** ([51233067567](https://github.com/recelilious/Paneport/actions/runs/51233067567)). Everything passed but the package scan, with 855 texts in the i386 modules that have the form of an e-mail address. They are names in the modules' symbol tables: clang calls a variable of a 32-bit stdcall function `_Function@8.variable`. The scan's rules and its allow-list stay as they are. The packaging and the template step now take the symbol table off the i386 modules with their debug sections, since nothing reads it at run time. Five of the texts were in the template's `Program Files (x86)`, whose programs the scrub had never stripped; it does now, so they come from the bundle like the others.
  - **The joined lane on a Mac** ([51282327906](https://github.com/recelilious/Paneport/actions/runs/51282327906), at `f1d5a091`). The `runtime` job passed: 168 cases in single and 125 in pool mode, those of M7.3 and S7.0.4 among them. It took 96 of its 120 minutes with Wine built from nothing. In the `ios` job the package scan passed too, so taking the symbol table off was enough.
  - **The second join** (2026-12-23). `main` with [#248](https://github.com/recelilious/Paneport/pull/248), L6's [#250](https://github.com/recelilious/Paneport/pull/250) and M8.4's branch `fix/m8-4-cap-cases`. Wine is `cea769ef` and FEX `bf53123e`, each a merge; DXMT stays. One place of the forks needed thought: the search for free addresses in Wine (`map_reserved_area`) keeps to the window of a 32-bit program and, since L6's fix, takes no gap without an aligned address. The merged search does both.
  - **New cases.** `x86_adapters` (which L6's log asks for), `x86_tls` and `x86_tls_host_roots` send a 32-bit program through the Unix libraries that L6 and L8 added. `x86_aligned` covers the merged search. `x86_modules_gamemaker` loads the modules of a GameMaker game, since many older ones are 32-bit programs. `x86_compile` and `x86_compile_threads` time FEX's compiler for a 32-bit program and give 80 threads of one a heap of FEX's each.
  - **Checked before CI.** On Windows the i686 builds print the expected lines, but for `tls_host_roots`, which runs only under Wine. On the ARM64 Linux build of the merged forks, in a forced window with pages of 16 KiB, the 18 usual programs pass, and so do `controls`, `aligned`, `modules gamemaker`, and `compile` with 80 threads, which use FEX's smaller heaps. A trace of `compile` with 8 threads shows all 85 requests of FEX answered outside the program's window, 41 of them for 16 MiB or more. That build has no single-process mode, no TLS library and no IPv6 name server, so `tls` cannot run there, and `adapters` passes in all checks but the one that asks for IPv6 addresses. The 32-bit entries of `secur32.so`, `crypt32.so` and `nsiproxy.so` were compared with their structures by reading.
  - **The second join on a Mac** ([51335308328](https://github.com/recelilious/Paneport/actions/runs/51335308328), at `bf790ad0`). All six jobs passed: 178 cases in single and 138 in pool mode, the seven new ones in both. [#236](https://github.com/recelilious/Paneport/pull/236) was merged with that head on 2026-12-23, and [#217](https://github.com/recelilious/Paneport/pull/217) and [#243](https://github.com/recelilious/Paneport/pull/243) with it.
  - **Left.** A 32-bit game on the iPhone (not yet verified on device).

- **2026-12-23 (UTC), branch `test/32-bit-game-programs`, based on `main` after [#236](https://github.com/recelilious/Paneport/pull/236): more of S7.0.4's cases.**
  - **Why.** One Direct3D program ran as a 32-bit program, and none used picture, sound and input together, which is what a 32-bit game does.
  - **Cases.** `x86_smoke`, `x86_input`, `x86_input_xinput1_3`, `x86_d3d11_triangle_resize`, `x86_d3d11_calls`, `x86_d3d11_calls_d3d12_first` and `x86_text_directwrite`: the i686 builds of programs that exist, with the checks of the 64-bit cases, and without a change of the programs. The branch holds the lane of [#258](https://github.com/recelilious/Paneport/pull/258), and with it that lane's Wine, FEX and DXMT.
  - **Sections of 4 KiB.** No 32-bit program with them had run here, although games have them: our build aligns sections to 16 KiB. `sections.exe` (L6) now has an i686 build without its exceptions, and the case `x86_sections`. On the ARM64 Linux build with pages of 16 KiB and a window, the program is refused by Wine `cea769ef`, for its shared sections, and passes with the lane's Wine `5eba0201`, which has L6's repair `c925b8f`.
  - **Sound, x87, XInput 9.1.0 and threads.** `x86_audio_wasapi`, `x86_audio_xaudio2`, `x86_x87`, `x86_x87_reduced`, `x86_input_xinput9_1_0` and `x86_thread_churn` are twins of the same kind.
  - **x87 against Windows.** A scratch program compared the unit with an x86 processor under Windows 11: precision control, rounding, comparisons and the functions for usual arguments give the same bits. Three differences remain, all rare: `fsin` of 2^63 and more gives 0 and leaves C2 clear, the status word never shows a division by zero or an inexact result, and the tag word calls a zero a normal number. One mattered: values held in x87 and MMX registers were lost over a fault that a handler repaired. The review of the repair then found the same for the carry after an addition, for the direction flag, and for loads from a fixed address, which made the instructions before them run twice. The FEX fork's `8fd8447` to `86ce89b` repair all of it, and `x86_x87_fault` and `x86_flags_fault` fail without them. Two cases stay: x87 with `X87ReducedPrecision`, and `adc`, `sbb`, `rcl` and `rcr` to a read-only page whose own carry is used afterwards.
  - **The phone.** The device test flavor offers `x86_smoke.exe`, so one step there shows picture, sound and controller in a 32-bit program.
  - **Read before CI**, in Wine `cea769ef`. The 32-bit entries of `winecoreaudio.so` and `dwrite.so`, and the conversion of the gamepad call and of raw input in `wow64win`. The sound buffer that the Unix side allocates for the program has a limit below 4 GiB, so Wine puts it into the program's window. No fault was found.
  - **Checked before CI.** `d3d11_calls` and `text directwrite` print the expected lines as i686 programs on Windows. The others need a display, a sound device or a gamepad, or answer as Wine does, so only the Mac runs them.
  - **Left.** The cases on a Mac, and all of it on the iPhone (not yet verified on device).
- **2026-12-24 (UTC), branch `test/suspended-threads`, based on [#266](https://github.com/recelilious/Paneport/pull/266): threads that are suspended while they allocate memory (S7.0.4).**
  - **The cases of 2026-12-23 on a Mac.** All of them passed in single and in pool mode, among them `x86_x87_fault` and `x86_flags_fault` with FEX `86ce89b` (run [51445595027](https://github.com/recelilious/Paneport/actions/runs/51445595027)).
  - **The fault.** A review of M8.1 found by reading that FEX holds a lock of its own over the system calls for memory, so that a 32-bit program hangs when a thread is suspended there and another one needs the lock. `suspend_alloc.exe` shows it: the i686 build hung with FEX `86ce89b` in each of its three parts.
  - **The repair, in three commits of the FEX fork.** [wow64.md](../wow64.md) section 4 describes them, and the pin moves in the last commit of the branch.
    - `d8e0c45`: a thread of a 32-bit program never stops while it holds the lock.
    - `c778457`, for both modules: the notes about another process's changes leave no lock behind. `d8e0c45` made this case worse. When the changes came first and the suspensions after them, a scratch program hung in 6 of 6 runs, and in none of 6 with `86ce89b`.
    - `5dc8715`: a 64-bit thread that is suspended during its start does not stop with the lock. The fault is older than the fork's changes.
  - **The cases.** `suspend_alloc` and `x86_suspend_alloc` suspend and end threads that allocate memory. `remote_suspend` and `x86_remote_suspend` suspend threads after and during the changes of another process, in single and in pool mode.
  - **Checked.** On the ARM64 Linux build under qemu with Wine `5ca0f29` and FEX `5dc8715`, each of the four cases passed 20 runs with pages of 4 KiB and 20 with pages of 16 KiB. All pass on Windows. This was the first time that the Linux build ran x86-64 programs.

    | Case | FEX `86ce89b` | FEX `d8e0c45` | FEX `5dc8715` |
    |---|---|---|---|
    | `x86_suspend_alloc` | hangs in each run | passes | passes |
    | `suspend_alloc` | hangs in 20 of 20 runs | the module is the same | passes |
    | `x86_remote_suspend` | hangs in 1 of 3 runs | hangs in 3 of 3 | passes |
    | `remote_suspend` | hangs in 3 of 3 runs | the module is the same | passes |

  - **What the Linux build had to change for this.** The notes between processes arrive there only when its server reads the other process through `/proc`, because qemu has no `ptrace`. Without that the two `remote_suspend` cases pass with every FEX. With a Wine that also loses every third note, so that only half of a pair comes, both passed 10 of 10 runs with `5dc8715`, and `x86_remote_suspend` hung in each run with the other two.
  - **Threads that are ended at their start.** A scratch program ended 200 new threads in each run and allocated memory after each. With `5dc8715` all 12 runs of the x86-64 build came through, where the older module hung. One of 12 i686 runs stopped at the lock of the process heap in ntdll, which `TerminateThread` leaves behind when it meets it. So no case does this.
  - **Not checked.** The Linux build has no single-process mode, and only there does the server mark a thread in a system call, which then stops at the end of the call (M8.1). That way was read against the repair, not run.
  - **Left.** The four cases on a Mac, and all of it on the iPhone (not yet verified on device).
- **2026-12-24 (UTC), branch `fix/exit-locks`, based on `fix/approved-fork-repairs`: programs that end while their threads are busy (S7.0.4).**
  - **The fault.** `ExitProcess` ends the other threads wherever they are. One that ended in FEX kept its lock, and the last thread then waited for good when the DLLs' last steps freed memory or ran new code. It is older than the repairs of suspended threads.
  - **The repair.** The FEX fork's `fa02839` takes three locks before the others end and gives them back after. [pseudo-processes.md](../pseudo-processes.md) section 10 describes it, and the pin moves in the last commit of the branch.
  - **Checked** on the ARM64 Linux build under qemu with Wine `5ca0f29`. A scratch program counted the children that had not ended after 11 s:

    | The child's threads | FEX `5dc8715`, x86-64 | i686 | FEX `fa02839`, x86-64 | i686 |
    |---|---|---|---|---|
    | Start threads | 4 of 100 | 29 of 80 | 0 of 240 | 0 of 180 |
    | Also run new code and change memory | 33 of 40 | 23 of 24 | 0 of 240 | 0 of 180 |
    | The same, pages of 16 KiB | not run | not run | 0 of 150 | 0 of 120 |
    | The same, suspended right before the end | not run | not run | 0 of 60 | 0 of 60 |

  - **The cases.** `exit_busy` and `x86_exit_busy` came through 11 and 8 runs with `fa02839`, 3 and 2 of them with pages of 16 KiB, and hung in 2 of 2 runs each with `5dc8715`. Both pass on Windows.
  - **Not explained.** With a version of the repair without the third lock, one x86-64 child of 480 hung and waited for no lock that the trace knew. It did not come again.
  - **After the review.** A thread could suspend the last one while that one took the locks or ended the others. The process then never ended, because nobody was left to resume it. In the FEX fork's `5fa84df` the last thread resumes itself once the others are gone. The cases `exit_suspended` and `x86_exit_suspended` came through 6 runs each with it, 2 of them with pages of 16 KiB, and hung in 2 of 2 runs each with `fa02839` and with `5dc8715`. The table's four rows with `5fa84df`: 0 of 690 ends hung for x86-64 and 0 of 540 for i686. Windows 11 hangs in these two cases itself, in 6 of 6 runs.
  - **On a Mac**, runs [51550585242](https://github.com/recelilious/Paneport/actions/runs/51550585242) and [51557868349](https://github.com/recelilious/Paneport/actions/runs/51557868349), which ran the cases many times (hung of all runs):

    | Case | FEX `5dc8715`, single | `fa02839`, single and pool | `5fa84df`, single and pool |
    |---|---|---|---|
    | `exit_busy` | 3 of 3 | 0 of 40 | 0 of 20 |
    | `x86_exit_busy` | 3 of 3 | 0 of 40 | 0 of 20 |
    | `self_exit_stragglers`, single mode only | 3 of 60 | 0 of 100 | 0 of 60 |
    | `exit_suspended`, `x86_exit_suspended` | not run | not run | 0 of 80 |
    | `remote_suspend`, `x86_remote_suspend` | not run | not run | 0 of 8 |

    With FEX `86ce89b`, from before the repairs of suspended threads, `remote_suspend` failed in 2 of 2 runs and `x86_remote_suspend` in 1 of 2. So the notes between processes arrive on macOS too.
  - **A lost wake-up in 32-bit programs.** On the Mac too, a few ends of the 32-bit child had taken 5 s. Each thread has one alert that ends its wait, and two waits use it: that of the 32-bit `ntdll` and that of FEX's own locks. FEX could take the alert that was meant for the program ([wow64.md](../wow64.md) section 4). On the Linux build that happened at about one in 2700 starts of a thread while others started and ran new code, also with `86ce89b`. An SRW lock and a condition variable have no limit, so there the thread would stand for good.
  - **Two more repairs in the FEX fork**, which the review and the lost wake-up led to. The pin moves to `d7212ab` in the last commit of the branch.
    - `282197f`: a thread that ends frees its state under `ThreadCreationMutex`, with a mark or a doorbell of its own for that time, so neither the end of the process nor a suspension stops it with a lock. The WoW64 module also reads the notes of other processes before it looks for a suspension.
    - `d7212ab`: a thread of a 32-bit program that waited for FEX alerts itself before its next system call.
  - **Their cases on the Linux build** (failed of all runs):

    | Case | FEX `5fa84df` | `d7212ab` | `d7212ab`, pages of 16 KiB |
    |---|---|---|---|
    | `thread_ends` | 3 of 3 | 0 of 3 | 0 of 1 |
    | `x86_thread_ends` | 4 of 4 | 0 of 3 | 0 of 1 |
    | `x86_lock_wake`, all three kinds of lock | 2 of 2 | 0 of 7 | 0 of 2 |
    | `x86_lock_wake`, one kind alone | 9 of 9, 3 for each kind | not run | not run |
    | `exit_ending`, `x86_exit_ending` | 0 of 6 | 0 of 12 | 0 of 4 |

    `exit_ending` does not show the fault that `282197f` repairs: the thread must end within a few steps, and 400 s of such ends in a row, for each architecture, did not meet it. With `5dc8715`, from before `fa02839`, the cases failed in 8 of 8 runs. The cases for busy, suspended and churning threads, faults, x87 and windows pass as before. All new cases pass on Windows 11 for both architectures.
  - **On a Mac**, run [51574921985](https://github.com/recelilious/Paneport/actions/runs/51574921985) (failed of all runs):

    | Case | FEX `5fa84df`, single | `d7212ab`, single and pool |
    |---|---|---|
    | `thread_ends` | 4 of 4 | 0 of 12 |
    | `x86_thread_ends` | 4 of 4 | 0 of 12 |
    | `x86_lock_wake` | 6 of 6 | 0 of 16 |
    | `exit_ending`, `x86_exit_ending` | 0 of 12 | 0 of 40 |
    | `exit_busy`, `exit_suspended`, `suspend_alloc`, `remote_suspend` and their `x86_` twins | not run | 0 of 80 |
    | `self_exit_stragglers`, single mode only | not run | 0 of 20 |

    No wait for a critical section ran into its 5 s with `d7212ab`.
  - **Left.** All of it on the iPhone (not yet verified on device).
- **2026-12-24 (UTC), branch `fix/steam-own-licenses`, based on `main` at `462b2e8b`: S7.0.1, the desktop check, run by recelilious on Windows.**
  - **The defect it found.** On `main`, Library listed only a handful of the account's games. The log of a changed build gave the cause: nearly every license carried SteamKit2's flag `RegionRestrictionExpired`, which the adapter had taken for an ended license since its first version. The flag says that a restriction to a region has ended. It no longer rules a license out, and the log now says as numbers why licenses do not count and why owned apps are left out ([library-and-downloads.md](../library-and-downloads.md) section 3). recelilious then confirmed that the list is complete.
  - **Results.**
    1. After the sign-in the page showed the whole library.
    2. An install of a title with two depots, 3,474 MB, was running when the window was closed after two minutes, at 1,730 MB. The journal held 1,607 chunks. There was no app manifest and nothing in `steamapps/common`.
    3. After the next start the app asked for the sign-in. The download then went on by itself, from chunk 1,607 and not from zero, and ended after two minutes and twenty seconds. The finished files and the app manifest appeared together.
    4. The title's page read "Installed". A small program outside the app read the two depot manifests and checked the files: all 70 files and 32 folders were there with the right sizes, the SHA-1 of each of the 3,378 chunks was right, and there was no other file. A search of the cache, the app manifest, the download's state and the log found no token and no account name field.
    5. Remove left "Not installed", and Sign out of Steam left "Signed out". Only empty folders were left then: no game file, no manifest and no cached list.
  - **Verdict.** The pass rule of S7.0.1 is met, and the stage is Done with the merge. Step 1 of the acceptance steps asks for the gate's commit; if the Steam code or the desktop head changes until then, recelilious says whether the check runs again.
  - **Also repaired.** Each logon read the whole library twice, because the license list that comes with a logon counted as a change ([steam-service.md](../steam-service.md) section 4). This repair came after the run. With `--folder` the desktop head no longer shows the sample title among the account's own.
  - **Not covered.** An update, a pause, the Steam Guard code path, a title with shared depots, and too little space. Which sign-in path was used is not recorded. Four apps gave no information that could be read; why is not known, and the page counts them. Nothing here is verified on the device.
- **2026-12-24 (UTC), branch `feat/l7-titles`: S7.0.3, title A's entry.**
  - **Decision** (recelilious, 2026-12-24): title A is Dusk City (Steam app 2973120). Title B is still open.
  - **Done.** `compat/titles/steam-2973120.json` names the program `Dusk City.exe`, x86-64, with `ceg` `no`; the device's classification fills in the other `drm` members. The plan's row of D6, this brief and the record's template name the title. Corrected in the brief and the template: an export does hold the last lines of the app's own log, and step 13's log lines exist.
  - **Review.** The app's own loader, classifier and launch decision read the entry over made-up install folders. The path is Direct with the entry's program at the top of the folder, and Dock with another letter case, name or folder, or with a `steam_api64.dll`. Steps 7 and 8 now come after step 12, so that step 8 does not cost the export of step 12 the times of title A's download.
  - **recelilious's check** of what the entry rests on (S7.0.3, C-0008 section 5), on Windows on 2026-12-24, with the copy that our own desktop program had installed: `Dusk City.exe` lies at the top of the install folder with `UnityCrashHandler64.exe` beside it, and the game opens while the Steam client is closed completely. So the path, `x86_64` and `ceg` `no` stand. The game's own log of that start names Unity 2022.3.16f1 and Direct3D 11.
  - **Left.** Title B and its entry. Test reports, once the evidence record exists. Not yet verified on device.

## M7.1 Sign-in, library and downloads

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L7 |
| Depends on | M2.3, M6.4 |
| Size | L |
| Branch | `feat/m7-1-library-and-downloads` |
| Decisions needed | None new. The download task identifier builds on the bundle identifier chosen in D3. |
| Design documents | `docs/design/library-and-downloads.md` (new); M2.3's Steam service document, updated where this stage extends the service |

**Goal.** A signed-in user sees the owned titles that have Windows depots and can install, update and remove them. Downloads are verified chunk by chunk, resume after any interruption, and continue in the background when the user started them (C-0007 sections 3 and 4). The library manager lives in Paneport.Core, the Steam-facing parts in Paneport.Steam, and the platform glue in Paneport.iOS behind interfaces declared in Paneport.Core (C-0007 section 2).

**Scope.**

In:

- Library sync (S7.1.1): the owned apps that have Windows depots, built from the user's licenses and Steam's app information (C-0007 section 4). Titles available only through family sharing are left out (C-0007 section 7). Title details show the effective compatibility entry, such as its rating, through M6.4's loader.
- Install state for each title: not installed, queued, downloading, paused, installed, update pending or failed.
- The free-space check (S7.1.2): a download starts only when the free space covers the install size plus a safety margin (C-0007 section 4). The design document sets the margin, for example as a fixed amount plus a share of the install size, for recelilious to review.
- The download queue (S7.1.2): start, pause, resume, cancel and order. Downloads the user did not start, such as automatic updates, run only while the app is open (C-0007 section 4). The design document decides whether downloads pause while a game session runs; pausing is the safe default under the memory limit.
- Resume state (S7.1.2), saved continuously in `downloads/` as chunks complete (C-0004 section 4, C-0007 section 4), and used to resume on the next run.
- Chunk verification and file assembly (S7.1.3): every chunk is checked against the hash its manifest records before it is written (C-0007 sections 1 and 4). Files are assembled in `downloads/` and moved into the title's install folder in `library/` once they verify. Paths that differ only in letter case share one folder, as on Windows, because APFS on iOS is case-sensitive (`precedents_and_ux_layer.md` KQ5).
- Background continuation (S7.1.4) of downloads the user starts, through `BGContinuedProcessingTask` (iOS 26 and later). It reports progress, and its expiration handler stops work and keeps the saved resume state (C-0007 section 4). Info.plist lists the task identifier under `BGTaskSchedulerPermittedIdentifiers` (C-0009 section 4). The identifier's exact form, including whether it uses a wildcard, is to be confirmed in this stage.
- App manifests (S7.1.5): `appmanifest_<appid>.acf` in the library folder, written after every file has verified, in a layout that Valve's client recognizes (C-0007 section 4). The layout of `library/`, the install folder's name and the manifest's fields are to be confirmed in this stage. No app manifest copied from a real Steam install is committed; tests use files our own code generates (C-0011 section 1).
- Updates (S7.1.6) from the current depot manifests, fetching only content that changed. A title with a pending update reports it, and M7.2's launch decision blocks its launch until the update finishes (C-0007 section 4).
- Removing an installed title: its files, its app manifest and any resume state.
- Backup exclusion: `library/` and `downloads/` are marked as excluded from backup, and marked again after files in them are replaced (C-0004 section 4).
- Sign-in pages (S7.1.7) on M2.3's sign-in service: account name and password with approval in the Steam mobile app by default, a Steam Guard code from the authenticator or from email as the fallback, and a QR code for a Steam app on another device (C-0007 section 3).
- Library, title details and downloads pages (S7.1.8), with their view models in Paneport.Core (C-0004 section 2).
- The token store and sign-out (S7.1.9). Only the refresh token is kept, in the keychain with the attributes of C-0004 section 4, and passwords are never stored. Other values that sign-in returns, such as new Steam Guard data, are not kept, because C-0007 section 3 allows only the token. The account name the service needs to sign in again is not a secret; the design document proposes keeping it in the same keychain item so it never enters backups. Sign-out deletes the token and stops the downloads. If M2.3 already built the store, this stage uses it unchanged.
- Privacy: Paneport sends no telemetry about the account or the library (C-0007 section 3), and logs and crash records never contain the password, the token or the account name (C-0004 section 4, C-0010 section 2). Any cache of the library list stays on the device in `Library/Caches/Paneport/`; anything else needs a change to C-0004 section 4 first.
- Paneport.Desktop runs the same flows, keeps the token in memory for one run only (C-0007 section 3) and downloads into a folder chosen in its settings.
- `docs/design/library-and-downloads.md`, listing the public sources it consulted (C-0001 section 6).

Out:

- Classification, the launch decision and launching (M7.2).
- The Dock host, deleting Valve's cached login state at sign-out, pausing downloads and signing off while the Dock host signs in, and telling Valve's client where the library is (M8.2; C-0007 sections 3 and 4).
- Cloud saves (C-0007 section 7, plan section 10), DLC selection, beta branches, Workshop and family sharing (C-0007 section 7).
- A background `NSURLSession` transport. C-0007 section 4 names only `BGContinuedProcessingTask`, so adding one needs a change to that section first.
- Checking an installed title's files on demand. It is proposed as a follow-up if L7 shows a need.

**Read first.**

- Contracts: C-0001 sections 6 and 7; C-0003 sections 5 to 7 (SteamKit2 is LGPL-2.1-only; DepotDownloader is GPL-2.0 and reference-only); C-0004 sections 1, 2 and 4; C-0007 sections 1 to 4 and 8; C-0008 sections 1 and 3; C-0009 sections 3 and 4; C-0010 section 2; C-0011 sections 1 to 4; C-0012 sections 1 and 4.
- Research: `steam_integration.md` (Key Questions 2 and 6); `avalonia_ui_layer.md` section 2.3, parts 3 to 5 (SteamKit2's sign-in, library, depot and CDN calls, and background execution on iOS); `precedents_and_ux_layer.md` KQ5 (storage, backup exclusion and case sensitivity); `roadmap-2026-10.md` (phase 3). Parts of the research describe DepotDownloader's behavior. Under C-0007 section 2 they may inform observable behavior only, never the structure of our code, and nobody working on this stage opens DepotDownloader's source.
- Design documents: M2.3's Steam service document (its sign-in flow, the token's platform type and the interpreter setting), M6.4's compatibility database document, and the shell documents of M0.3 and M1.3.

**Deliverables.**

- `src/Paneport.Core/`: the library manager, the download engine, the view models, and the interfaces that Paneport.Steam and the app heads implement (library source, depot content source, token store, background task, free space).
- `src/Paneport.Steam/`: implementations of the library and content interfaces on M2.3's SteamKit2 service.
- `src/Paneport.UI/`: the sign-in, library, title details and downloads pages.
- `src/Paneport.iOS/`: the background download task, the free-space provider, the keychain token store if M2.3 did not build it, and the `BGTaskSchedulerPermittedIdentifiers` entry in Info.plist.
- `src/Paneport.Desktop/`: the in-memory token store and the desktop download folder setting.
- `tests/Paneport.Core.Tests/`: library manager tests with a fake Steam service and a fake content server. The fakes serve synthetic licenses, apps, manifests and chunks that our own code generates, and can stop after a set number of chunks, corrupt a chunk, refuse a manifest or expire a token.
- `tests/Paneport.Steam.Tests/`: tests of the mapping from SteamKit2's results to the Core interfaces and of the retry and refresh rules, with fakes at our own seams. The real transport is checked by the desktop download.
- `tests/Paneport.UI.Tests/`: headless tests of the new pages.
- `docs/design/library-and-downloads.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S7.1.1 | Library sync | `src/Paneport.Core/`, `src/Paneport.Steam/` | Unit tests with the fake Steam service: a synthetic set of licenses and apps yields exactly the apps that have Windows depots, and a license change updates the list. |
| S7.1.2 | Download queue, free-space check and resume state | `src/Paneport.Core/` | Unit tests: queue order, pause, resume and cancel; the resume state on disk matches the last completed chunk; a new engine instance resumes from it; a fake free-space value below the install size plus the margin refuses the download. |
| S7.1.3 | Chunk writer and file assembly | `src/Paneport.Core/` | Unit tests in a temporary folder: chunks land at their offsets, a corrupted chunk is rejected and never written, verified files move into the install folder, and paths that differ only in letter case share one folder. |
| S7.1.4 | Background task integration | `src/Paneport.iOS/`, interface in `src/Paneport.Core/` | Core unit tests with a fake background task: begin, progress and expiration, with work stopped and the resume state kept. The behavior on the iPhone is a device check that L7 verifies. |
| S7.1.5 | App manifest writer | `src/Paneport.Core/` | Unit tests: the manifest appears only after every file has verified, and it round-trips through our own reader with the fields the design document lists. |
| S7.1.6 | Updates | `src/Paneport.Core/` | Unit tests with a second synthetic manifest: only changed chunks are fetched, the title stays update pending until done, and automatic checks never begin a background task. |
| S7.1.7 | Sign-in UI | `src/Paneport.UI/`, view models in `src/Paneport.Core/` | Headless UI tests with a fake sign-in service: waiting for approval, the code fallback, the QR code and the error messages. No password remains in a view model after sign-in. |
| S7.1.8 | Library and downloads UI | `src/Paneport.UI/`, view models in `src/Paneport.Core/` | Headless UI tests over fake data: the library list, every install state on the title details page, and the actions of the downloads page. |
| S7.1.9 | Token store and sign-out | `src/Paneport.iOS/`, `src/Paneport.Desktop/`, interface in `src/Paneport.Core/` | Core tests with a fake store: only the refresh token, and the account name if the design keeps it there, reach the store, and sign-out removes them. A test of the desktop store finds no file written in a temporary profile folder. |

**Verification.**

Everything here runs without recelilious's iPhone, except the item marked as a device check.

1. Run `dotnet test tests/Paneport.Core.Tests`, `dotnet test tests/Paneport.Steam.Tests` and `dotnet test tests/Paneport.UI.Tests`. Pass: no failures and no skipped tests in the new groups, and the groups include these scenarios:
   - Resume: the fake content server stops after a set number of chunks. A new engine instance fetches only the chunks not yet recorded, and the assembled files match the synthetic manifest.
   - Interrupted write: a failure between writing a chunk and recording it makes only that chunk be fetched again.
   - Corrupted chunk: a chunk that arrives with wrong bytes once is rejected, fetched again, and the install completes. A chunk that is always wrong stops the download in the failed state with a message, and nothing reaches `library/`.
   - No space: free space below the install size plus the margin keeps the download from starting, shows both numbers and creates no file.
   - App manifest: stopping at any chunk leaves no app manifest, and a completed install has one.
   - Update: only changed chunks are fetched, and the title reports a pending update until it is done.
   - Background expiration: work stops within the time the design document sets, measured on a fake clock, and the resume state matches the last completed chunk.
   - Privacy: a capturing fake logger sees no password, token or account name in any test.
2. The `dotnet` job (C-0011 section 4) passes: locked restore, build, tests, the format check (`dotnet format --verify-no-changes`) and the trimmed test app, with no new trimming or AOT warnings from our code. Suppressions for SteamKit2 or protobuf-net follow C-0010 section 2.
3. The `ios` job builds the app, and the built Info.plist lists the download task identifier under `BGTaskSchedulerPermittedIdentifiers`. The pull request shows how this was read; the method is to be confirmed in this stage.
4. The `checks` job passes. Synthetic test data contains nothing that looks like a Steam ID, token, depot key or manifest request code, so the personal-data check stays green (C-0011 section 2). Claude runs the personal-data, secrets and format checks locally before every push (C-0011 section 2).
5. Desktop download, manual, by recelilious on Windows before merging: the steps of S7.0.1 on this branch. The result goes into the pull request without account data or local paths.
6. Device check, optional before merging: start a download on the iPhone, go to the Home Screen and come back. Until L7 verifies it, the pull request marks background behavior "not yet verified on device" (C-0012 section 1 item 9).

Scripts this stage creates: the fakes and the synthetic data builders in the test projects. It adds no CI job.

**Done when.**

- The verification above passes, and the desktop download is recorded in the pull request.
- `docs/design/library-and-downloads.md` is merged, and M2.3's design document reflects any change to the Steam service.
- recelilious has merged the branch, and M7.1's status is Done with its session log updated.

**Risks and fallbacks.**

- SteamKit2 under Mono with full ahead-of-time compilation: this stage relies on the interpreter setting the phase 0 gate recorded (C-0009 section 3, C-0012 section 3). New SteamKit2 calls are checked on the device in L7. If that gate failed and recelilious adopted our own protocol client instead (C-0012 section 3), this brief applies to that client through the same Core interfaces.
- iOS can expire or cancel the background task, and closing the app in the app switcher always cancels it (C-0007 section 4). The continuous resume state is the answer. A background `NSURLSession` fallback would need a change to C-0007 section 4, and the research says it drains only low hundreds of chunks per wake (`avalonia_ui_layer.md` section 2.3).
- Manifest request codes and CDN tokens can expire, and the research found no documented validity window. The content source asks for them again when a request is refused, and the tests cover this with the fake.
- The connection to Steam drops while the app is suspended, so the service signs in again with the stored token when the app returns. Approval in the Steam mobile app also puts Paneport in the background during sign-in, so the wait for approval must pick up again when Paneport returns.
- The research does not document the app manifest's fields or the folder layout Valve's client expects. A wrong guess shows up when Valve's client reads them in M8.2, so the writer is kept separate and easy to correct there.
- Large titles: the margin and an honest size estimate keep the device from filling up, and D6 picks a small title for the first run.
- New dependencies, such as a QR code library, need registration under C-0003 first, which is a contract change. Reuse whatever M2.3 used for the phase 0 gate.
- Valve may treat Paneport as a new kind of client. C-0007 section 8 records the accepted legal tier.

**Hands over to.**

- M7.2: install states, install folders, the pending-update flag, and the "install finished" and "update finished" events that start classification.
- M8.2: the token store for `pp_steam_set_token` (C-0005 section 2), the sign-out hook where Valve's cached state gets deleted, the hooks that pause downloads and sign off before the Dock host signs in, and the app manifests in the library folder (C-0007 sections 3 and 4).
- L7: the pages and flows that the acceptance steps use, and the desktop download procedure.
- M8.4: downloads of large titles.

**Notes from earlier stages.**

- M0.3 ([L0 brief](L0-foundation.md), session log of 2026-10-30): `docs/design/app-shell.md` section 10 holds open questions for this stage: the token store's layout, whether leaving a page cancels its load, and a virtualizing Library whose download progress raises change notifications.
- M6.4 ([L6 brief](L6-2d-game.md#m64-compatibility-database-core), session log of 2026-10-31): Title details read the rating through `CompatDatabase.LoadAsync`. No head adds the database to `AppServices` yet, so this stage or M6.5, whichever comes first, adds it with the shape its pages need (`compat-db.md` section 7).
- M6.4 ([L6 brief](L6-2d-game.md#m64-compatibility-database-core), session log of 2026-11-10): where the device runs another program than the reviewed one, `EffectiveTitleSettings.ReviewedClassification` is `OtherProgram` and only `drm` stops counting; the rating, the reports and the other reviewed settings still come from the bundled entry (C-0008 1.1 section 1). This stage decides whether Title details say that they belong to another program (`compat-db.md` section 10).
- M1.3 ([L1 brief](L1-app-on-iphone.md), session log of 2026-11-15): the keychain layout that this stage proposes is in place: one generic-password item, service `Paneport`, account `steam-sign-in`, holding the account name and the refresh token as JSON with a version, accessible after first unlock on this device only and not synchronizable (`SecureTokenStore`, `KeychainItemStore`). Info.plist has no `BGTaskSchedulerPermittedIdentifiers` yet, and `eng/mac/check-app.sh` needs the key with it (`docs/design/ios-app-head.md` sections 5 and 7).
- M2.3 ([L2 brief](L2-phase-0-gates.md#m23-steamkit2-on-the-device), session log of 2026-11-21): the Steam service is in Paneport.Steam behind `ISteamService` and its ports: the session with its reconnect policy and foreground return, the three sign-in flows, the saved sign-in, the content port and chunk verification by SHA-1, and the log filter ([steam-service.md](../steam-service.md) sections 3 to 8 and 14). The main app still uses `SignedOutSteamService`; only the device test flavor and the desktop head create `SteamServices`. The QR code control is Paneport.UI's `QrCodeView`.
- M2.3 ([L2 brief](L2-phase-0-gates.md#m23-steamkit2-on-the-device), session log of 2026-11-27): the log filter counts each value's registrations. Whatever registers a value with `Protect` takes it out once with `Unprotect` when it drops it, so pages that start a sign-in while another runs keep each other's password registered (`docs/design/steam-service.md` section 8).
- M2.3 ([L2 brief](L2-phase-0-gates.md#m23-steamkit2-on-the-device), session log of 2026-11-27): only a new sign-in, a resume or a foreground return resets the count of logoffs by Steam, so a long session that Steam logs off now and then reaches the limit of `docs/design/steam-service.md` section 4.

**Session log.**

- **2026-12-13 (UTC), branches `feat/m7-1-library-and-downloads` (the engine) and `feat/m7-1-pages` (the pages and the app heads), based on `main` at `57414c2`.**
  - **Decisions** (recelilious, 2026-12-13): a download leaves a fixed 2 GiB free, and the page shows both numbers; Paneport marks updates by itself, and nothing downloads before the user's tap. Downloads pause while a game runs, the brief's safe default.
  - **Done.** The design, `docs/design/library-and-downloads.md`. The sync, the depot choice, the queue, the resume state, the chunk writer, the commit, updates, removal, sign-out, the app manifest (S7.1.1 to S7.1.3, S7.1.5, S7.1.6, S7.1.9), the background task over a port of its own (S7.1.4), the sign-in, library, title and downloads pages (S7.1.7, S7.1.8), one Steam service for the whole app on iOS, and `--folder` on the desktop.
  - **Verification.** Checks 1 and 2 pass on Windows: the build without a warning, the Core, Steam and UI tests, the format checks, and the personal-data and license checks. The pull requests record the CI jobs, which also cover checks 3 and 4.
  - **Not yet verified.** Background behavior and everything else on the device, and the desktop download against real Steam (check 5), which is recelilious's.
  - **After the review of the engine.** Files that an install or update did not put in a title's folder are kept aside and never deleted; a removal marks its folder first and the next start finishes it; a sign-out closes a gate for syncs and downloads; content that every server refuses ends the download instead of waiting for ever.
  - **After the review of the pages.** The background task's identifier follows the installed bundle identifier and Info.plist permits it with a wildcard; no task is open while a game holds the downloads; a return to the foreground leaves a connection alone that the task kept alive; the cancel question has a command of its own, so a double tap deletes nothing; an empty list asks only a signed-out user to sign in.
  - **Left.** The status rows stay In progress until the desktop download (check 5) is recorded in the pull request.
  - **Notes left** for L7, M7.2, M8.2, M6.6 and M8.4.
- **2026-12-17 (UTC), the desktop download (check 5), run by recelilious on Windows at `f67a56d4` (`fix/m7-1-lows`, merged as [#119](https://github.com/recelilious/Paneport/pull/119)).**
  - **Run.** recelilious ran the nine steps of the desktop procedure in a side chat that relayed the results, and finished at about 12:10. The desktop head ran in Release with `--folder` set to a folder outside the repository. The build downloaded nothing, because every package was already in the local package cache.
  - **Results.**
    1. The window opened, and Library said "Sign in to Steam to install your games."
    2. recelilious signed in, and the phone showed the device name "Paneport (desktop head)". Library then showed "Reading your library from Steam", then "Updated just now" with the list.
    3. An install of a 685.4 MB title showed "Downloading, N%" with the size and the speed.
    4. The window was closed at 56%. No app manifest (`appmanifest_*.acf`) was in the library's `steamapps` folder.
    5. After reopening, not signed in, Library asked for the sign-in again. Downloads showed "Waiting in the queue", "387.9 MB of 685.4 MB", the note "Waiting for Steam", and Pause and Cancel.
    6. After the second sign-in, the download went on by itself from that point and ended "Installed".
    7. The app manifest was there, with one folder in `steamapps/common`.
    8. Remove left "Not installed", with no app manifest and no folder in `steamapps/common`.
    9. Sign out of Steam left the "Steam account" row showing "Signed out".
  - **Verdict.** Check 5 passes, and with it the pass rule of S7.0.1:
    - the app reported the install as complete ("Installed"), and only chunks that pass their length and SHA-1 check are written ([library-and-downloads.md](../library-and-downloads.md), Verification);
    - the resumed download did not start from zero;
    - the app manifest appeared only at the end;
    - after a restart the app asked for the sign-in again, as the pass rule expects when no token is written to disk (C-0007 section 3).
  - **Not covered.**
    - Only one sign-in path ran, and which one was not recorded. The Steam Guard code path did not run.
    - The run used `f67a56d4`. The desktop head of the current `main` did not run: M7.2's title page, S9.0 and S7.0.2 came later.
    - Background behavior is not yet verified on the device; L7 verifies it.
    - This record holds no account data, no title name and no local path.
  - **Statuses before the merge.** M7.1 and S7.1.1 to S7.1.9 were In progress, and this record makes them Done. S7.0.1 stays Planned, because the integration session runs it again with the gate's commit (step 1 of the acceptance steps).

## M7.2 Classification and direct launch of Steam titles

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L7 |
| Depends on | M7.1, M6.5 |
| Size | M |
| Branch | `feat/m7-2-steam-classification` |
| Decisions needed | None new. The relaunch prompt follows D9, settled for M6.5. |
| Design documents | `docs/design/steam-classification.md` (new), which refers to M6.5's classifier document for the PE reader and the SteamStub detector |

**Goal.** Before a Steam title first starts, Paneport classifies it by reading its install folder without changing anything, stores the result in the device's compatibility layer, and decides its launch path (C-0007 section 5, C-0008 sections 1 and 5). A title on the Direct path starts with the program its compatibility entry names. A title that needs the Dock path says so and waits for L8.

**Scope.**

In:

- The install-folder scan (S7.2.1): whether `steam_api.dll` or `steam_api64.dll` is present anywhere in the folder, in any letter case, or is imported by any program file in it (C-0007 section 5). The design document defines which files count as program files and which import tables count, at least the normal and the delay-load imports. A program file that cannot be parsed leaves the Steam API marker uncertain, so the title takes the Dock path and the reason shows.
- SteamStub (S7.2.2): M6.5's detector, run on the main program that the effective entry names. When no entry names one, the marker stays unknown (recorded as true with a not-ruled-out finding, because C-0008's `steamStub` has no unknown value; steam-classification.md section 4) and the title takes the Dock path.
- `steam_appid.txt`: recorded when the game ships one, never created (C-0007 section 5).
- CEG: it cannot be read from files and is set by hand in the reviewed entry (C-0007 section 5). The computed classification leaves it `unknown`.
- When the scan runs: after an install finishes, after every update, and before a launch when no current result exists.
- Storing the result (S7.2.3) in the device layer through M6.4's store, one file per title in `Library/Application Support/Paneport/compat/` (C-0008 section 1). A `drm` value set in the bundled entry wins over a computed one while the device runs the reviewed program, and the device layer never turns `launch` into `direct` for a title whose `drm` requires the Dock path (C-0008 section 1).
- The launch decision (S7.2.3): Direct only when `steamApi` and `steamStub` are false and `ceg` is `no`; otherwise Dock (C-0008 section 5). A title with a pending update does not start (C-0007 section 4). The decision carries its reasons for the UI.
- Direct launch (S7.2.4): the effective entry's `executable.path`, `workingDirectory` and `arguments` (C-0008 section 2), handed to M6.5's session flow. How the library folder appears inside the Wine session is to be confirmed in this stage, building on M6.5's mapping for imported titles.
- Dock-path titles say that they need Steam's own software, which this version does not support yet, and offer no Play button until L8. The title details page shows the classification and its reasons.
- Guarantees, each covered by a test: no `steam_appid.txt` is created; no `SteamAppId`, `SteamGameId`, `SteamAppPath` or other variable that `steam_api` or a DRM wrapper reads is set; no `steam_api` library is replaced; and no file in the install folder is written or patched (C-0007 section 5, C-0008 section 5).
- On Paneport.Desktop the scan does not run on real downloads, because C-0007 section 5 checks real game files only on the device. The desktop shows such titles as not classified.

Out:

- The Dock path itself (M8.2).
- Classification of imported titles, which M6.5 already covers.
- New SteamStub logic. A fix to M6.5's detector updates M6.5's design document, and the source of DRM-removal tools such as Steamless is never read (C-0007 section 5).
- The CI compatibility check (M8.3).

**Read first.**

- Contracts: C-0001 sections 5 to 7; C-0004 section 1; C-0005 section 2 (the session configuration); C-0007 sections 1, 5 and 8; C-0008 sections 1, 2 and 5; C-0011 section 1; C-0012 section 1.
- Research: `steam_launch_single_process.md` (Key Question 6: detection signals that only read files, and the warning that the publicly reported SteamStub signature is unverified); `steam_integration.md` (Key Question 3: how `steam_api` finds the client and what `steam_appid.txt` changes).
- Design documents: M6.5's classifier and session flow documents, M6.4's compatibility database document, and `docs/design/library-and-downloads.md` from M7.1.

**Deliverables.**

- `src/Paneport.Core/`: the install-folder scanner, the launch decision and the builder of Direct launch requests.
- `src/Paneport.UI/`: the classification and launch states on the title details page.
- `tests/Paneport.Core.Tests/` and `tests/Paneport.UI.Tests/`: the tests below. Synthetic folders and PE files are generated at test time by our own code, extending M6.5's generator (C-0011 section 1). Nothing generated is committed.
- `docs/design/steam-classification.md`.

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S7.2.1 | Install-folder scanner | `src/Paneport.Core/` | Unit tests on synthetic folders: a `steam_api64.dll` in a nested folder, a program that imports `STEAM_API.DLL` through its normal or its delay-load imports, a shipped `steam_appid.txt`, an unparseable program file, and a clean folder each give the expected markers. A snapshot of names, sizes, hashes and timestamps is the same before and after the scan. |
| S7.2.2 | SteamStub detector reuse | `src/Paneport.Core/` | Unit tests with M6.5's synthetic wrapped and unwrapped programs: the marker follows the main program the entry names, and stays unknown without one (recorded as true with a not-ruled-out finding, because C-0008's `steamStub` has no unknown value; steam-classification.md section 4). |
| S7.2.3 | Launch decision | `src/Paneport.Core/` | Table-driven unit tests over every combination of computed markers, the reviewed `ceg` value, entry presence, device-layer overrides and a pending update, checked against C-0008 sections 1 and 5. |
| S7.2.4 | Direct launch wiring | `src/Paneport.Core/`, `src/Paneport.UI/` | Unit tests with a fake host: the launch request carries the entry's program, working directory and arguments, its environment holds no Steam variable, and no file appears in the install folder. A headless UI test shows a Dock-path title without a Launch button. |

**Verification.**

1. Run `dotnet test tests/Paneport.Core.Tests` and `dotnet test tests/Paneport.UI.Tests`. Pass: no failures and no skipped tests in the new groups, and the groups include at least:
   - every marker case of S7.2.1, and the read-only snapshot test;
   - a clean folder with a reviewed `ceg` of `no` gives Direct, and the same folder with no entry, or with `ceg` `unknown`, gives Dock;
   - a bundled `drm` value that overrides a computed one, and a device-layer override that tries to make a Dock title Direct and is refused (C-0008 section 1);
   - a pending update that refuses the launch;
   - classification that runs again after an update adds `steam_api.dll`, which moves a title whose reviewed entry sets only `ceg` to Dock; a reviewed `steamApi` of false would still win at the same path (`compat-db.md` section 4);
   - a Direct launch request with the entry's program and arguments and none of the forbidden environment variables (C-0008 section 5).
2. The `dotnet`, `ios` and `checks` jobs pass on the last commit (C-0011 section 3).

All of it runs without the iPhone. Real titles are classified only on the device, in L7's acceptance steps (C-0007 section 5). Scripts this stage creates: the synthetic folder builder and the additions to M6.5's PE generator.

**Done when.**

- The verification above passes.
- `docs/design/steam-classification.md` is merged.
- recelilious has merged the branch, and M7.2's status is Done with its session log updated.

**Risks and fallbacks.**

- Direct launch needs a reviewed entry with `ceg` set to `no`, because CEG cannot be read from files (C-0007 section 5). Until M8.2, a Steam title without such an entry cannot start at all. Widening this needs changes to C-0007 section 5 and C-0008 section 5, so this stage does not try.
- M6.5's SteamStub detector is tested only with synthetic files, and the research says the publicly reported signature is unverified. Any misreading errs toward the Dock path or shows up in L7's device run, and a reviewed `drm` value then wins over the computed one while the device runs the reviewed program (C-0008 section 1). Such a value also wins after an update that really adds SteamStub to the program at that path, so the entry sets it only with the device run as its reason, and only for the member that was misread (`compat-db.md` section 4).
- Large install folders: the scan reads only headers and import tables. L7 notes its time on the device.
- A game may need a working directory other than its program's folder. The host started a program only in its own folder; since version 1.22 of its interface an entry may name any folder of the title (S6.5.4, session log of 2026-12-22 in the [L6 brief](L6-2d-game.md)).

**Hands over to.**

- L7: Direct launch for the acceptance steps.
- M8.2: Dock-path titles and their classification, including `ceg` for titles whose executables Valve's client prepares (C-0007 section 5), and the launch entry point that M8.2 connects to the Dock host.
- M8.3: the same launch rules in the CI compatibility check, since tools may depend on Paneport.Core (C-0004 section 2).

**Notes from earlier stages.**

- M6.4 ([L6 brief](L6-2d-game.md#m64-compatibility-database-core), session log of 2026-11-01): the scan stores true for a marker it cannot rule out, such as the Steam API in a program file it cannot parse, or SteamStub when no entry names a main program, because `drm` holds only booleans and a missing member means not yet classified. The title then takes the Dock path, and the decision's reasons can still say that the marker was not ruled out (`compat-db.md` sections 3 and 5).
- M6.4 ([L6 brief](L6-2d-game.md#m64-compatibility-database-core), session log of 2026-11-01): a reviewed `drm` counts only while the device runs the reviewed program (C-0008 1.1 section 1). A device `executable` whose path differs from the bundled entry's, or that names a program where the bundled entry names none, drops the reviewed classification, so once classified the title takes the Dock path; overriding the program never leads to the Direct path. The decision's reasons include it, which `EffectiveTitleSettings.ReviewedClassification` gives as `OtherProgram` (`compat-db.md` section 4).
- M6.4 ([L6 brief](L6-2d-game.md#m64-compatibility-database-core), session log of 2026-11-10): the Direct path starts the program that an entry names (C-0007 section 5), so where no layer names an `executable`, the merge gives the Dock path even when the classification allows the Direct path. `ReviewedClassification` can still be `Used` then; the decision's reasons tell this case by the missing `EffectiveTitleSettings.Executable` (`compat-db.md` section 5).
- M6.4 ([L6 brief](L6-2d-game.md#m64-compatibility-database-core), session log of 2026-11-10): C-0008 section 5 forbids `arguments` that skip a launcher or an ownership check, and review checks that only in `compat/titles/`, never in a device file. A device `executable` with the reviewed path and other arguments keeps the reviewed classification (C-0008 1.1 section 1). The app therefore takes no device `arguments` from free text without a check; if this stage lets the user set arguments, its design document says how that check works (`compat-db.md` section 8).
- M6.4 ([L6 brief](L6-2d-game.md#m64-compatibility-database-core), session log of 2026-11-10): a Steam title is judged by its path, so a reviewed `steamApi` or `steamStub` of false also wins after an update that adds that marker to the program at the same path, and only an entry that sets just `ceg` lets the scan after the update move the title to Dock (`compat-db.md` section 4). The tests of the update case use such an entry.
- M6.5 ([L6 brief](L6-2d-game.md#m65-game-import-and-session-flow), session log of 2026-12-04): `Paneport.Core`'s `Classification` reads PE files and a folder (`docs/design/pe-classifier.md`), and `GameSessionController` runs a title's launch with its refusals (`docs/design/session-flow.md` section 3).
- M7.1 (session log of 2026-12-13): installed titles come from `ISteamLibrary.State`, and `Changed` tells of every change: there is no event of its own for a finished install or update. A title that is installed, has no download and no pending update is ready for a scan; its app manifest's depots and build tell whether a kept result is still current. The install folder is `LibraryFolders.InstallFolderOf` with the manifest's folder name (`library-and-downloads.md` sections 5, 6 and 14).
- M7.1 (session log of 2026-12-13): `ISteamLibrary.IsUpdatePending` is the flag that blocks a launch, also while an update is unfinished or was cancelled. `GameDownloadHold` already holds the downloads from `Preparing` on. No hold keeps the user from removing a title or tapping Update while its own game runs, so the launch of Steam titles adds that check.
- M7.1 (session log of 2026-12-13): `TitleLibrary` lists imported and Steam titles together with their launch path from the compatibility database. The Library page does not use it, because it reads one entry per title; the Title details page of a Steam title is `SteamTitleDetailsViewModel`, which says "It cannot start them yet" where Play goes.

**Session log.**

- **2026-12-15 to 2026-12-16 (UTC), branch `feat/m7-2-steam-classification`, based on `main`, with M7.1's pages ([#96](https://github.com/recelilious/Paneport/pull/96)) merged in: all of M7.2 ([#97](https://github.com/recelilious/Paneport/pull/97)).**
  - **Done.** `docs/design/steam-classification.md`. The install-folder scan on M6.5's `FolderClassifier`, which counts files and bytes read and neither enters nor opens a link (`LinkNotFollowed`) (S7.2.1). SteamStub on the main program that the entry names, and `NoMainProgram` without one (S7.2.2). `SteamTitleClassifier` with the device-layer file `steam-<appid>.json`, and `SteamLaunchDecision` with its reasons (S7.2.3). `DirectLaunchRequest`, the Steam side of `GameSessionController` and `SteamLaunchSource`; the title page's launch states with Play, the reasons, Check again and Checking; and the iOS head's wiring (S7.2.4). The working directory of a session is now the program's own folder, for imported titles too.
  - **Verification.** Every group that the verification above lists is in `tests/Paneport.Core.Tests` (Classification, Launch, Sessions and the title page's view model) and `tests/Paneport.UI.Tests`, with the headless test that a Dock title has no Play button. At the merged head, locally on Windows, the Core tests passed with two skipped: the tests of file links, which need developer mode there. CI run 49746256699 passed all six jobs at `7a1400fb`, which recelilious merged on 2026-12-16. Nothing is verified on a device.
  - **Left.** The review's lows that [#97](https://github.com/recelilious/Paneport/pull/97) lists: a folder or file that is swapped for a link after its entry was checked can still be followed; a launch hands on the install that it read before the scan; no scan is planned after the third failed one in a row, so Check again or a launch scans then; a removed title's device entry stays; no tests yet for the IOException branch of `UpdateAsync`, a Classified event while another scan waits, overlapping reads of the compatibility entries, or the page with the real `SteamLaunchSource`; and the disabled Play in the light theme differs from an enabled button only by its label's colour.
  - **Notes left** in the L7 section of this brief and in M8.2's section of the [L8 brief](L8-dock-alpha.md#m82-dock-host).

## M7.3 32-bit and fixed-base programs

| Field | Value |
|---|---|
| Level | Medium |
| Parent | L7 |
| Depends on | M4.4; D11 |
| Size | L |
| Branch | `feat/m7-3-wow64-and-fixed-base`; fork changes on `paneport/M7.3` in `Paneport-FEX` and `Paneport-wine`; S7.3.5, built ahead with S7.0.2, in [#128](https://github.com/recelilious/Paneport/pull/128); S7.3.1, built ahead on `feat/s7-3-1-test-programs`, in [#135](https://github.com/recelilious/Paneport/pull/135) |
| Decisions needed | D11 for 32-bit guests: decided on 2026-12-17, FEX's WoW64 module, and recorded in C-0004 1.5 (S7.3.5). The Direct3D 9 and Direct3D 12 parts of D11 wait until after L6 (plan section 8). |
| Design documents | `docs/design/wow64.md` (new); M4.3's design document where it plans the address space |

**Goal.** 32-bit x86 programs and fixed-base x86-64 programs load and run in the single-process runtime, first on the macOS harness and then on iOS. Each 32-bit process gets its own 4 GB-aligned host window, and a fixed-base program is mapped at its preferred base when that range is free.

**Scope.**

In:

- S7.3.5, built ahead on 2026-12-17 (session log below): the C-0004 change that records D11 for 32-bit guests. recelilious decided that they run through FEX's WoW64 module, before the phase 1 gate's verdict that C-0004 section 2 had waited for, and C-0004 1.5 records it together with D10. The research favored the module. Box64 has no Darwin port (`x86_to_arm_translation.md` KQ2 and KQ5), the FEX fork already owns the WoW64 module (C-0004 section 2), and the iOS precedents run 32-bit guests in FEX with a guest window (`process_and_memory_model.md` Q4). Box64 stays the fallback that C-0001 section 4 names. S7.3.1 and S7.3.4 do not depend on the choice.
- The WoW64 module (S7.3.2): FEX built for the `aarch64-w64-mingw32` target, which emulates x86 (`wine_on_ios.md` KQ2), for the macOS harness and for iOS, with the same host hooks as the ARM64EC module. It allocates executable memory only from the JIT pool (C-0006 section 3 item 7) and registers its fault handler through the bridge, never with `sigaction` or `signal` (C-0005 sections 3 and 4).
- Wine's i386 PE side, built as C-0009 section 3 stage 2 lists and shipped in `wine/i386-windows/` (C-0009 section 4).
- The 32-bit address window (S7.3.3): one 4 GB-aligned host range per 32-bit pseudo-process, with guest address `a` at host address `B + a`. The research describes FEX's 32-bit mode pinning one register to `B`, and Wine's WoW64 thunks adding or removing `B` (`process_and_memory_model.md` Q4). The window is registered as a guest reservation through the bridge, so faults inside it take the guest path (C-0005 sections 3 and 4). Nothing inside it is mapped executable. When the address map has no room for a window, the session stops with a clear message.
- The `x86` value of the entry's `architecture` field (C-0008 section 2) selects the 32-bit path in the session configuration (C-0005 section 2).
- Fixed-base mapping (S7.3.4): a main image without relocations is mapped at its preferred base when that range is free, and the load fails with a clear message when it is not. The default 64-bit image base lies above XNU's 4 GB page zero (`process_and_memory_model.md` Q3), but early mappings could still take it, such as the JIT pool regions that the debugger places (C-0006 section 1). How the range is kept free until the loader needs it is to be confirmed in this stage. A host function added for it raises the ABI minor version (C-0005 section 1). A 32-bit fixed-base image loads at its base inside its own window.
- The session log states the main image's base and, for a 32-bit process, that its window was set up, so L7 can show either case.
- Test programs (S7.3.1) in `tests/win32/`, harness cases in `tests/runtime/`, and the template prefix and bundle pieces (S7.3.6).
- `docs/design/wow64.md`, listing the public sources it consulted (C-0001 section 6).

Out:

- Several 32-bit pseudo-processes at once, 64-bit programs that start 32-bit ones, and two live fixed-base images that need the same base (M8.1).
- 32-bit titles through the Dock host (C-0007 section 6).
- Graphics for 32-bit games (S7.0.4 in L7).
- Relocating images that cannot get their preferred base. The research rates rebuilt relocations as high-risk.
- 16-bit programs, and Wine Mono for 32-bit .NET games (plan section 10).
- Box64. D11 picked FEX's WoW64 module on 2026-12-17, and Box64 stays the fallback (see the risks below).

**Read first.**

- Contracts: C-0001 sections 4 and 6; C-0003 sections 1, 4, 6, 7 and 10 (our FEX changes stay in our fork and are never proposed upstream); C-0004 sections 1 to 3; C-0005 sections 1 to 4; C-0006 sections 1, 3 and 4; C-0008 section 2; C-0009 sections 2 to 4; C-0010 sections 1, 3 and 4; C-0011 sections 1 and 4; C-0012 section 2.
- Research: `process_and_memory_model.md` Q3 (address-space conflicts, default image bases, fixed-base examples) and Q4 (guest windows); `x86_to_arm_translation.md` KQ1 to KQ3 and KQ5; `wine_on_ios.md` KQ2 (the new WoW64, the emulator registry keys and the toolchain); `ios_platform_constraints.md` sections 4 and 5 (address map sizes and extended virtual addressing); the roadmap's paragraph on 32-bit guests. The research quotes Madeira's documentation and code comments. Use them only to learn what is feasible; implementations follow upstream Wine and FEX documentation and our own design document (C-0001 section 6 item 3). FEX-darwin, Hadron and Arknights-MacOS-Runtime are reference-only (C-0003 section 7, from version 1.6): their READMEs and published results are read as evidence, and none of their patches is opened.
- Design documents: those of M4.2, M4.3 and M4.4, and M3.1's JIT provider document.

**Deliverables.**

- `external/Paneport-FEX` on `paneport/M7.3`: the WoW64 module for Darwin and iOS, with the guest window addressing. The stage branch moves the submodule pointer.
- `external/Paneport-wine` on `paneport/M7.3`: the i386 PE side in the build, window allocation and address conversion at the WoW64 boundary, fixed-base mapping, and registration of windows as guest reservations. iOS-specific code goes in separate files where upstream allows (C-0010 section 4).
- `src/native/host/`: keeping the preferred base free, if the design needs the host for that.
- `eng/`: build steps for the WoW64 target and the i386 PE side, in Bash where they run only on macOS (C-0010 section 1).
- `tests/win32/`: i686 builds of the existing programs and the new programs of S7.3.1.
- `tests/runtime/`: harness cases for them.
- The template prefix build (plan section 7.4) and M4.4's bundle check, both extended by S7.3.6.
- `docs/design/wow64.md`.
- Outside the stage branch: the C-0004 change (S7.3.5), built ahead with D10's in [#128](https://github.com/recelilious/Paneport/pull/128) (plan section 3.3).

**Small stages.**

| ID | Module | Location | Independent check |
|---|---|---|---|
| S7.3.1 | i686 and fixed-base test programs | `tests/win32/` in [#135](https://github.com/recelilious/Paneport/pull/135) | The existing programs gain i686 builds with the pinned llvm-mingw (C-0009 section 2), except `pool.exe` and `shared_data.exe`, whose checks are for 64-bit programs, and `seh.exe` and `console.exe`, which run a check that clang cannot compile for `i686-w64-mingw32`: its `__try`, `__except` and `__finally` stop the backend with `assembler label 'L__ehtable$<function>' can not be undefined`. How 32-bit programs are tested for exception handling is for S7.3.3 or S7.3.4 to decide, and S7.3.1 writes no exception frames by hand. A new loader-report program, built for i686, for x86-64 and as a fixed-base x86-64 variant without relocations (linker options to be confirmed in this stage), reads its own headers at run time and prints its machine type, its image base, whether it has a relocation directory and whether it loaded at its preferred base. An i686 program also uses addresses above 2 GB (the PE flag that allows this is to be confirmed). On Windows 11 the programs print the expected lines natively. Built on 2026-12-17, ahead of this module (session log below): the options and the flag are in `tests/win32/README.md`, and the fixed-base variant is built for i686 as well. |
| S7.3.2 | WoW64 module build | `external/Paneport-FEX`, `eng/` | The module builds for the macOS harness and for iOS. Its exports match what Wine's WoW64 layer loads, to be confirmed in this stage from Wine's source. A harness case shows that executable memory outside the JIT pool is refused. |
| S7.3.3 | 32-bit address window | `external/Paneport-wine`, `external/Paneport-FEX`, `src/native/host/` | Harness cases: an i686 program writes and reads memory across its address range; the i686 structured exception handling program catches an access violation it causes in its own memory, which shows the fault reached the guest path; with no room for a window, the session stops with a clear message. How the harness limits the address map is to be confirmed in this stage. |
| S7.3.4 | Fixed-base mapping | `external/Paneport-wine`, `src/native/host/` | Harness cases: the fixed-base program reports that it loaded at its preferred base, and with that range taken on purpose the load fails with a clear message and no crash. |
| S7.3.5 | C-0004 change proposal for D11 | `docs/contracts/C-0004-architecture-and-layout.md` in [#128](https://github.com/recelilious/Paneport/pull/128) | Review checklist: the 32-bit open item of section 2 is replaced by the decision, the change log has a new row, the change is one commit of type `contract`, and it is pushed only after recelilious has reviewed it (C-0012 section 2). Built on 2026-12-17, ahead of this module and with S7.0.2: one `contract` commit carries D10 and D11, and row 1.5 of the change log covers both. |
| S7.3.6 | 32-bit pieces in the template prefix and the app bundle | the template prefix build (plan section 7.4), `eng/`, M4.4's bundle check | The template prefix names the WoW64 module as the x86 emulator, which Wine reads from `HKLM\Software\Microsoft\Wow64\x86` (`wine_on_ios.md` KQ2), and holds the 32-bit files programs need (to be confirmed in this stage). The app from the `ios` job has `wine/i386-windows/` with Wine's i386 modules and the WoW64 module (C-0009 section 4). |

**Verification.**

1. Fork builds: the Wine PE side for ARM64EC, AArch64 and i386, and the FEX WoW64 module for macOS and iOS, build with the pinned toolchain from a clean checkout.
2. The macOS harness, run from `tests/runtime/` as M4.2 documents it, in single-process mode (M4.3). Pass: every i686 case and every fixed-base case prints its expected lines and exits with code 0; every x86-64 case that passed before still passes; no `fork`, `exec` or `posix_spawn` trap fires (plan section 7.1); and the dispatcher check after `pp_session_start` passes (C-0005 section 4). This runs in the `runtime` CI job if C-0011 has it by then (plan section 8); otherwise it runs on the local Mac (D1), with the output in the pull request.
3. The `native` job passes, with CTest under the `asan-ubsan` and `tsan` presets for any host change (C-0011 section 4).
4. The `ios` job builds the app, and M4.4's bundle check, extended by S7.3.6, passes.
5. Windows check, local: the S7.3.1 programs, taken from the harness build, run natively on the Windows 11 workstation and print the same lines as on the harness.
6. Device check, optional: an i686 console program runs in the app's console on the iPhone. Note the signing route, because a free team may lack extended virtual addressing and a smaller address map may leave no room for a window (`ios_platform_constraints.md` sections 4 and 5). Otherwise L7 verifies the device side.

Scripts this stage creates: the i686 build steps and the new programs in `tests/win32/`, the harness cases in `tests/runtime/`, the build steps in `eng/`, and the additions to M4.4's bundle check.

**Done when.**

- recelilious has accepted the C-0004 change that records D11.
- The verification above passes. The fork branches are pushed, and the stage branch points the submodules at them.
- `docs/design/wow64.md` is merged, recelilious has merged the stage branch, and M7.3's status is Done with its session log updated.

**Risks and fallbacks.**

- Address space on iOS: a window needs a free, 4 GB-aligned range. The roadmap reports a 63 GB map for free installs on iOS 26, and `process_and_memory_model.md` Q4 cites a 32-bit title that got no window on an iPhone 17 with a free Apple ID and extended virtual addressing off. The design document plans where windows go. The fallback is to require the paid account route of D2 for 32-bit titles, with `extended-virtual-addressing` declared through `PaneportExtendedVirtualAddressing` (C-0009 section 4).
- FEX's 32-bit mode on Darwin and iOS exists only in forks, and upstream FEX has no macOS plans (`x86_to_arm_translation.md` KQ2). Our changes stay in our fork (C-0003 section 10).
- Thread control for 32-bit threads goes through Mach thread calls (C-0005 section 4). The research reports that suspending a thread does not stop it at once on iOS, so thread context cases belong in the harness.
- Fixed-base images larger than the space kept free fail to load. The research cites a 441 MB image that failed to load and a 183 MB image that loaded only after the kept space was enlarged (`process_and_memory_model.md` Q3). The design document sets the size and the error message.
- If FEX's module cannot be made to work, Box64 is the fallback (C-0001 section 4). It needs a new fork and a change to C-0004 first.

**Hands over to.**

- L7: the fixed-base or 32-bit acceptance step, and the base for S7.0.4.
- M8.1: one window per 32-bit pseudo-process when several run at once, and fixed-base conflicts between processes.
- M8.4: large fixed-base titles.
- A later stage that brings 32-bit titles using the Steam API to the Dock host, which first needs a design document and a change to C-0007 (C-0007 section 6).

**Notes from earlier stages.**

- M4.1 ([L4 brief](L4-first-windows-program.md), session log of 2026-11-11): fork branches, pointer moves and the fast-forward of `paneport/integration` after a merge are in `docs/design/forks.md` section 4.2. FEX's `CLAUDE.md` and `AGENTS.md` are upstream's contribution policy, which this stage's work in the fork leaves untouched (forks.md section 4.3).
- M4.2 ([L4 brief](L4-first-windows-program.md), session log of 2026-11-15): the checks of `tests/win32/` carry i686 code paths that no build had compiled before S7.3.1: a `fastcall` target for the context change of threads.exe, and `cltd` with `idivl` for the divide of seh.exe. `eng/mac/build-win32-tests.sh` refused `i686` until S7.3.1 (session log of 2026-12-17) added it. It now builds every program but `pool.exe`, `shared_data.exe`, `seh.exe` and `console.exe` for i686 and checks the machine type of each program for its target (`tests/win32/README.md`). The `seh.exe` divide is not among the code paths that it builds: `seh_check.c` does not compile for i686, because clang stops on its `__try` blocks, so no i686 program tests exception handling until S7.3.3 or S7.3.4 decide how. Whether the other code paths run right is still open: no i686 build of an existing program has run, on the harness or on Windows.
- M4.2 ([L4 brief](L4-first-windows-program.md), fix round of 2026-11-22): guest code that reads `KUSER_SHARED_DATA` at its fixed address, `0x7ffe0000`, faults, because macOS keeps the low 4 GB as the loader's page zero and Wine places the shared user data elsewhere. Wine's own x64 syscall thunks of the ARM64X `ntdll.dll`, the `EXP+#Nt...` thunks of `include/wine/asm.h`, read `0x7ffe0308`, so every x86-64 program that calls an ntdll syscall export directly, through its imports or `GetProcAddress`, faults as well. For x86-64 guests the plan is a redirection in FEX of guest reads of that page, which fixes both cases; the first stage that runs x86-64 programs other than those of `tests/win32` needs it, and an x86-64 check that calls an ntdll syscall export lands with it (runtime-macos-harness.md section 11). M4.5 builds it, for x86-64 guests only. How 32-bit guests reach the page depends on how this stage lays out their address space, and is decided with it.
- M4.5 ([L4 brief](L4-first-windows-program.md), session log of 2026-11-23): the redirection is in FEX for x86-64 guests (FEX `01b877e` and `b2ad56d`, with `72b7ac6`'s lane fix, and `b9e4fe0` and `a73652b`, a test of the decoder that runs on a Linux or macOS host). The JIT redirects the constant-address loads in the page that go through `LoadSource_WithOpSize` once a frontend calls `SetSharedUserDataAddress`, and `Source/Windows/Common/SharedUserData.cpp`, which the WoW64 module links too, emulates the loads whose faults a frontend passes to it, among them `movhps` and `movlps` even at a constant address; the WoW64 frontend does neither yet. This stage decides, with the 32-bit layout, whether i686 guests get the page at `0x7ffe0000` inside their 4 GB or the WoW64 frontend redirects as the ARM64EC one does, where the JIT's redirection puts a 64-bit host address into 32-bit code. The i386 `ntdll.dll` reads the fixed address itself (runtime-macos-harness.md section 11). `tests/win32/checks/shared_data_check.c` has no i686 version: for i686 each of its five checks fails with a line that names this stage, and `shared_data.exe` is not built for i686 until it has one (S7.3.1).
- M4.2 ([L4 brief](L4-first-windows-program.md), session log of 2026-11-16): three gaps for 32-bit guests in the Wine and FEX forks. Merge request 11638 adds three Unix calls to ntdll without entries in its WoW64 table, and the i386 PE build gets no flag for the dynamic shared user data, so its `ntdll.dll` reads the data at `0x7ffe0000` and never asks for the address; this stage decides, together with the 32-bit layout, whether it needs the flag and WoW64 entries for the request's Unix calls. FEX's WoW64 module allocates its code without `MEM_EXTENDED_PARAMETER_EC_CODE`, so the fork's `map_jit_view` does not serve it and its code would stay writable but not executable. FEX's write scopes and 16 KB guard regions already cover the WoW64 module through the shared Windows frontend (`docs/design/runtime-macos-harness.md` sections 2.1, 3.1 and 11).

**Session log.**

- **2026-12-17 (UTC), branch `contract/c-0004-d10-d11`, based on `main`: S7.3.5, the C-0004 change that records D11 for 32-bit guests ([#128](https://github.com/recelilious/Paneport/pull/128)).**
  - **Plan edit.** This brief builds S7.3.5 first, in the M7.3 session, and has that session ask recelilious whether to record the choice before L5's verdict. recelilious answered D11's 32-bit part first, on 2026-12-17: "adopt FEX WoW64". The change was built ahead, in the one `contract` commit of S7.0.2's change, so that recelilious reviews a single contract change. The coordinating session proposed the edit on the same day. M7.3 stays Planned: only this change was built.
  - **Done.** C-0004 1.5, section 2: the open item on 32-bit guests and Box64 became a paragraph. 32-bit (i686) guests run through FEX-Emu's WoW64 module, which the FEX fork already carries. Box64 stays the fallback translator that C-0001 section 4 names, and it is not a component. recelilious decided this on 2026-12-17 (D11), before the phase 1 gate's verdict. The open items on Direct3D 9, Direct3D 12 and extension processes stay. Row 1.5 of the change log covers D10 and D11, and the README's index row has the same version and date. A code commit, `StorageLayout.Saves`, sits on top of the contract commit on the branch, because the parity test of section 4 (`StorageBootstrapTests`) fails without it.
  - **Left.**
    - recelilious's review of the contract change. Nothing of it is pushed before that (C-0012 section 2).
    - The Direct3D 9 and Direct3D 12 parts of D11, after L6 (plan section 8).
    - The rest of M7.3: S7.3.1 to S7.3.4 and S7.3.6.
- **2026-12-17 (UTC), branch `feat/s7-3-1-test-programs`, based on `main`: S7.3.1, the i686 builds and the loader report programs ([#135](https://github.com/recelilious/Paneport/pull/135)).**
  - **Plan edit.** The check of S7.3.1 said that the existing programs gain i686 builds, and the table row now excepts four of them. Two of the four, `pool.exe` and `shared_data.exe`, have checks that are for 64-bit programs: `pool_check.c` generates x86-64 code and asks for memory for ARM64EC code, which FEX's WoW64 module, the translator of i686 programs, does not use, and `shared_data_check.c` tests the thunks and the instruction forms of the x64 ntdll, which have another form in the i386 ntdll. Every program still compiles the i686 branches of both checks, because every program links every check, and those branches stay the stubs that fail with a line that names M7.3. The coordinating session proposed that exception when it started this session. The other two, `seh.exe` and `console.exe`, were excepted after the first CI run of [#135](https://github.com/recelilious/Paneport/pull/135): `seh_check.c` uses `__try`, `__except` and `__finally`, and llvm-mingw's clang 23.1.5 stopped the i686 compile on each of the five functions of the check that use them, with `assembler label 'L__ehtable$<function>' can not be undefined`, ten errors in all. LLVM bug 25379 reports the same message for `i686-pc-windows-gnu`. The coordinating session decided to leave the check out of the i686 build, as `pool.exe` and `shared_data.exe` are left out, unless a clean, supported way around the error turned up, and none did. No exception frames are written by hand. `seh.exe` is the program of the check and `console.exe` runs its basic form, so neither has an i686 build, and the other programs link without the object of the check. How 32-bit programs are tested for exception handling is for S7.3.3 or S7.3.4 to decide. The fixed-base variant is built for i686 as well as for x86-64, which the check does not ask for, because M7.3 loads 32-bit fixed-base images too.
  - **Done.** `eng/mac/build-win32-tests.sh` takes `i686` besides `x86_64`. It builds the programs with the same flags, reads each program's headers back after the link, and lists every problem of a run instead of stopping at the first, because no mingw build had compiled the i686 code paths before. The loader programs are new. `loader_report.exe` reads its own headers, from its file and from the image that the loader mapped, and prints the machine type, the image base, whether it has a relocation directory and whether it loaded at its preferred base. It checks that the two copies of the headers agree with how it was linked, and that the pointers in its data hold the addresses of their objects. Its i686 build is large address aware and works on two blocks of 1 MiB above 2 GiB: it writes them, reads them back in four forms of address, queries and protects them, copies one into the other and reads its own file into one. `loader_report_fixed.exe` is the same report for an image linked without relocations. The `runtime` job builds the i686 programs and analyzes them with llvm-mingw's clang-tidy. It uploads no program: the first version of the pull request uploaded both builds for check 5, and its review took that out, because C-0011 section 4 names only the logs as what the job uploads, and an upload of build products would have to be named there first. How the programs reach the workstation for check 5 is open (see Left). `tests/device/TestPrograms.cs` describes the two loader programs, as it does the others.
  - **Confirmed here.** The two things that the check left to this stage. The linker options for an image without relocations are `-Wl,--disable-reloc-section` (lld's `/fixed`: no `.reloc` section, a relocation directory of size 0, and `IMAGE_FILE_RELOCS_STRIPPED` in the file header) with `--disable-dynamicbase`, `--disable-high-entropy-va` and `--image-base`. The PE flag that allows addresses above 2 GB is `IMAGE_FILE_LARGE_ADDRESS_AWARE` in the COFF file header, which lld sets for x86-64 by default and `-Wl,--large-address-aware` sets for i686. The README of `tests/win32/` has the options, what the headers say and the lines that the programs print on Windows.
  - **Verification.**
    - The workstation has no mingw toolchain, so WSL's clang and lld 22 stood in for it. clang-format, the compile with the repository's flags and its clang-tidy ran on the new files for both targets, against declarations of the Win32 names that were written for the purpose. lld's options were read back with `llvm-readobj` from a freestanding image. `build-win32-tests.sh` ran for both targets, and with a failing program, check and link, against a stand-in `mingw-clang` made of those tools.
    - The build of the existing programs for i686 with llvm-mingw, and its clang-tidy run, are first run by the `runtime` job. Its first run on [#135](https://github.com/recelilious/Paneport/pull/135) (run 50054639900) failed on two steps. clang-tidy 23.1.5 reported `readability-trailing-comma` for the initializer of `g_pointers` in `loader_check.c`, which the clang-tidy 22 of the workstation does not have; that is fixed. The i686 build stopped on `seh_check.c`, which led to the exclusion of the plan edit above. That run built all 17 x86-64 programs, and the header checks of both loader programs passed. No i686 program reached the link, because a check did not compile, so the link of the i686 programs, with `-lntdll`, `-lgdi32` and the Direct3D libraries, and the header checks after it, are not yet seen.
    - The loader programs ran natively on Windows 11 in builds that WSL's clang and lld-link made for the MSVC target, from stand-in declarations and import libraries and without the Windows SDK. All four printed the expected lines and exited with 0, and a build that kept `/dynamicbase` was moved by Windows and still passed the check of its pointers (`tests/win32/README.md`, "On Windows"). No program of llvm-mingw's build has run, and no i686 build of an existing program, natively or in Wine.
  - **Left.**
    - Check 5 of M7.3, and the last check of S7.3.1 ("On Windows 11 the programs print the expected lines natively"): the native run, on the Windows 11 workstation, of the programs that the pinned llvm-mingw builds. How the programs of the harness build reach the workstation was open and waited for recelilious's decision; the session of 2026-12-22 below settled it. The local run above covers the logic of the loader programs and the section alignment of 16384 for lld-link's images, not llvm-mingw's build or the other programs.
    - The harness cases and expected-output files for the new programs, which belong to S7.3.3 (the i686 programs) and S7.3.4 (the fixed-base programs): the lines that the programs print under Wine are for those stages to settle. The lines on Windows are in the README.
    - The i686 versions of the checks of `pool.exe` and `shared_data.exe`, which M7.3 decides with the 32-bit layout of the address space.
    - The i686 builds of `seh_check.c`, `seh.exe` and `console.exe`, and with them a way to test the exception handling of 32-bit programs, which S7.3.3 or S7.3.4 decide. `console.exe` also runs the CPU, checksum and thread checks, so an i686 variant of it without its exception line could come sooner than the rest.
  - **Notes.** The M4.2 bullet on the i686 build and the M4.5 bullet on `shared_data.exe`, under "Notes from earlier stages", say what S7.3.1 did.
- **2026-12-17 (UTC), the statuses before the merge of [#135](https://github.com/recelilious/Paneport/pull/135).**
  - **Review.** The review of the pull request left no finding above low. Fixed in this push: the build script lists a missing or failing `llvm-readobj` and a header field that it cannot read as problems, instead of ending silently or reading the field as 0, and it checks that neither loader program has the high-entropy flag; the README of `tests/win32` says how many checks of `pool_check.c` (two) and `shared_data_check.c` (five) fail with a line that names M7.3 on i686; the header of `loader_check.c` says what holds on Windows 11 and what under Wine; and the upload of the programs is removed, as the entry above says.
  - **Verification.** The first run of the `runtime` job (run 50054639900, on `7b2a4715`) failed on two steps, which this push fixes (the entry above): clang-tidy 23.1.5's `readability-trailing-comma` in `loader_check.c`, and the i686 compile of `seh_check.c`, which the i686 build now leaves out. That run built all 17 x86-64 programs. The run on the head of this push is the first that can show the link of the i686 programs, their header read-back and clang-tidy on them, and this entry cannot name it: the merge waits for every job of that run to pass. Locally, before the push: clang-format 22 and the compile and clang-tidy 22 on the new C files for both targets, `dotnet test` of `TestProgramsTests`, and the build script against a stand-in for llvm-mingw, with the failure it must report for each check that it makes.
  - **Statuses.** S7.3.1 stays In progress. Its last check, "On Windows 11 the programs print the expected lines natively", needs the programs of the pinned llvm-mingw build on the workstation, which waits on the same open route as check 5 of M7.3. M7.3 stays In progress: S7.3.2 to S7.3.4 and S7.3.6 are not built, and S7.3.5 is Done in [#128](https://github.com/recelilious/Paneport/pull/128).
  - **Partial evidence for the last check.** The four loader programs, the relocatable and the fixed-base one for x86-64 and for i686, ran natively on Windows 11 on 2026-12-17 and printed the lines that `tests/win32/README.md` lists. WSL's clang built them for the MSVC target, with stand-in declarations and import libraries and linked by lld-link, not by the pinned llvm-mingw, so the run shows the logic of the programs and that images with a section alignment of 16384 run, and says nothing of the build that CI makes.
  - **Open for later stages.** How the programs of the harness build reach the workstation: it waits for recelilious's decision, and until then no program of the pinned build is available for check 5, since the `runtime` job uploads only its logs. The harness cases and expected-output files of the loader programs, which come with the stages that run them, S7.3.3 and S7.3.4, in `tests/runtime/`. The i686 versions of the checks of `pool.exe` and `shared_data.exe`, and the coverage of 32-bit exception handling, which have no i686 build.
- **2026-12-22 (UTC), branch `claude/m7-3-32bit-563e29`, based on `main`: check 5 of S7.3.1's programs, and FEX's WoW64 module in the build (S7.3.2, first part).**
  - **Check 5.** The programs of the harness build do not leave CI. The coordinating session decided, under the delegation of 2026-12-22, that a local build counts as the harness's build when its bytes are equal. The script now prints the SHA-256 hash of each program, for both targets, and runs in Git Bash, so the build was made on the Windows 11 workstation with the llvm-mingw of the pinned version for Windows. All 21 x86-64 programs have the hashes that CI had printed for its own build. For i686 CI had printed none, so the comparison of the 17 programs waits for the first `runtime` job of this branch. The programs that run in a console printed the expected lines natively for both targets; `tests/win32/README.md` lists the differences that come from Windows and the programs that the run left out.
  - **Built.** `eng/mac/build-fex.sh` builds `libwow64fex.dll` beside `libarm64ecfex.dll`, from the same sources and with the same options, and checks its machine type, its section alignment, its link, its use of x18, and that it exports the 22 functions that Wine's WoW64 layer calls. The module is a Windows module, so the harness and the iOS app use one file.
  - **Fork.** Three commits on `paneport/M7.3` of the FEX fork: the module takes the memory of its generated code from Wine's pool or `MAP_JIT` (`52cc730`), a refused allocation of the dispatcher ends with a message (`1f4ea0f`), and the build fails if a register set of the 32-bit JIT holds x18 (`196eadc`).
  - **Open for later stages.** Nothing loads the module yet. S7.3.3 brings the address window in both forks and the harness cases, among them the one that shows that executable memory outside the JIT pool is refused, which S7.3.2 needs to be done.
- **2026-12-22 (UTC), branch `claude/m7-3-window`, based on [#211](https://github.com/recelilious/Paneport/pull/211): the 32-bit window, fixed bases, and the 32-bit pieces of the prefix and the app (S7.3.3, S7.3.4 and S7.3.6, and the rest of S7.3.2).** The design is [wow64.md](../wow64.md).
  - **S7.3.1 is done.** The `runtime` job of [#211](https://github.com/recelilious/Paneport/pull/211) printed the hashes of the 17 i686 programs, and all are those of the local build that ran natively.
  - **Wine fork**, `paneport/M7.3`: sessions of 32-bit programs, the window of 4 GiB, the conversion of pointers in the WoW64 layer, the refusal of a fixed-base program whose base is taken, and FEX's module as the emulator in `wine.inf`. The entry header is version 5.
  - **FEX fork**, `paneport/M7.3`: a guest memory base for 32-bit code, held in one host register, and the WoW64 module's use of it. FEX's test runner can run the 32-bit tests in a window.
  - **Decided under the delegation of 2026-12-22.** The window's base comes from the address of the TEB, so that it holds for several Windows processes. Memory calls of a 32-bit program for another process use the caller's base, which M8.1 changes. 32-bit exceptions are tested by `vectored.exe`, with a vectored handler and Windows' own functions that hold frames, since clang compiles no `__try` for i686 and we write no frames by hand.
  - **The host** takes `PP_ARCHITECTURE_I686` without a new version of its interface, because no function and no member came with it. The preferred base was already kept free by `pp_init` (M4.4), so S7.3.4 needed no host function.
  - **The harness** runs the i686 programs in cases with the member `architecture`, and takes addresses before the start with `taken_addresses`, which is how it limits the address map for the case without room.
  - **S7.3.6.** The template prefix is version 7, since 4 to 6 belong to changes that merge before it: `wineboot` fills `syswow64`, and the marker lists the i386 modules, which the app holds in `wine/i386-windows`. The app starts 32-bit titles instead of refusing them.
  - **Checked before CI.** A build of both forks for ARM64 Linux, under an emulator, ran 13 i686 programs in a forced window with pages of 4 KiB and of 16 KiB. That build has no JIT pool and is no Apple system. It found one error, a pointer in the attributes of a new process, which the cases `x86_child_start`, `x86_cross_process` and `x86_child_suspended` now cover. These three run in multi mode, for which CI has no step before S8.1.7.
  - **Found by a review of the forks and by making a prefix with the window on**, and fixed before CI: Winsock passed unmoved pointers (new cases `sockets` and `x86_sockets`); the 32-bit `ntdll` gave `win32u` unmoved code page tables, so no 32-bit process could make a window, and `wineboot` hung in its 32-bit half (new case `x86_window`); and smaller ones that the commits of `paneport/M7.3` name. OpenGL and Vulkan stay out of reach of 32-bit programs (wow64.md section 3).
  - **An installed prefix gets the 32-bit half of the registry from the update** (S7.3.6), by a new list in the template's marker (runtime-ios.md section 7).
  - **Wine's own 32-bit tests**, run with and without a window on the ARM64 Linux build, found eight more places that passed an address of the program where the host needs its own, or the reverse. The one that programs meet first is the state of the built-in controls, so list boxes, combo boxes and check boxes in a dialog did not work (new cases `controls` and `x86_controls`). The others are `MapViewOfFileEx` with an address, scattered reads and gathered writes, memory calls for another process, the module events of a debugger, and keyed mutexes. All are fixed on `paneport/M7.3`.
  - **The first run on a Mac**, at `5a751968`: both forks built, `wineboot` filled the 32-bit half of the prefix, and every 32-bit case passed, 12 in single mode and 14 in pool mode, except `x86_no_window`. That case failed in the harness, which took the first pages above 4 GiB for free, though they lie before the start of a process's map. `loader_report_fixed_taken` was refused as planned, but the session never reported its end: a process that ends before it takes its standard handles kept the launch's pipes open, and the host waits for them. That was older than this stage, held for a missing program too, and is fixed in Wine.
  - **`jit.exe` as a 32-bit program** (cases `x86_jit` and `x86_jit_multiblock_off`) found two faults in FEX that 64-bit programs share: a link between blocks could be made to code that another thread had just made invalid, and with every block checked, code that does not decode was compiled again without end. Both are fixed.
  - **The second run on a Mac** ([51183115552](https://github.com/recelilious/Paneport/actions/runs/51183115552), at `db74c34b`): every other case passed, 88 in single and 98 in pool mode, with `x86_no_window` and `loader_report_fixed_taken` among them. Three failed because of the cases, not of the runtime: `controls` and `x86_controls` waited for a painted image that a dialog does not make, although their output was right (new case member `ends_itself`), and `x86_modules_unreal` expected a module that only 64-bit programs have.
  - **Notes to another process's emulator** (found and first patched by stage M8.1, on the branch of S6.5.4). A 32-bit program that changed another one's code left an address in its own window, which means other memory in the other's. `child_code.exe` shows it where the two windows lie apart: the child kept running its old code, and runs the new one with the fix. It is a case of multi mode. Its writing turned up two older gaps, the same for 64-bit programs, which [wow64.md](../wow64.md) section 4 names.
  - **What a tester reads.** The host's log already names the program's address, the base that it wants and the window. The cases `main_image_line` and `x86_main_image_line` now require the lines, and a test shows that the export leaves them as they are.
  - **Statuses (2026-12-23).** S7.3.2, S7.3.3, S7.3.4, S7.3.6 and M7.3 are Done with the merge of [#217](https://github.com/recelilious/Paneport/pull/217). Every harness case that their checks name passed on a Mac in single and in pool mode ([51183115552](https://github.com/recelilious/Paneport/actions/runs/51183115552)); the job was red in three other cases, whose setup was wrong. S7.3.2 also needs the `ios` job for the module's iOS build, and S7.3.6 for the app's `wine/i386-windows/`. That job ran on 2026-12-23 ([51233067567](https://github.com/recelilious/Paneport/actions/runs/51233067567)): both builds, the bundle check and the walk through the app in the simulator passed. The job failed at its last check, the package scan, for the reason that the log of S7.0.4 below gives.
  - **Left.** The runs on an iPhone.
- **2026-12-22 (UTC), branch `feat/steam-library-flow`, based on [#218](https://github.com/recelilious/Paneport/pull/218)'s branch: M7.2's parts tested together, and app information behind an address.**
  - **The whole flow.** `SteamFlowTests` joins the real library manager, classifier, launch source, launch flow and title page as the iOS head does, from the sync to the launch request, and `SteamFlowPageTests` shows the real pages over them. Covered are a pending update, an update that adds `steam_api64.dll`, and restarts during a download, between an update and its scan, and after a new review.
  - **The fault it found.** A title that only stored markers kept on the Dock path was never scanned again: its page offers no start, and only a launch would have scanned. The classifier now scans such a title at the start of the app when its reviewed entry would allow the Direct path ([steam-classification.md](../steam-classification.md) section 6).
  - **App information behind an address** is fetched, bounded and checked against its hash. An app that could not be fetched stays in the list as an earlier sync read it, and the Library page says how many there are ([steam-service.md](../steam-service.md) section 11, [library-and-downloads.md](../library-and-downloads.md) section 3).
  - **Left.** No answer of Steam has been seen that gives an address; reading a real account's library shows whether one comes and whether the reading fits it (S7.0.1). Nothing here is verified on a device.
