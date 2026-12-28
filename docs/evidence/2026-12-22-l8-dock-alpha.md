# L8 Dock Alpha Acceptance Record

| Part | Written by | Timestamp (UTC) |
|---|---|---|
| Template | Claude (Anthropic), for the Paneport project | 2026-12-22T06:37Z |

Back to the [evidence index](README.md).

This is the template of the record of the phase 4 gate, Alpha with Dock, for the [L8 brief](../design/stages/L8-dock-alpha.md). **The gate has not run yet, and nothing in it is verified on a device.** Every field marked _pending_ comes from recelilious's run. The template was written before the Dock host and its launch wiring (S8.0.1) exist, so the L8 integration session checks each step against the package before the run, and names the buttons and pages that this template leaves open. The commit that fills the record in also renames the file to the UTC date of the run and changes its links in the [evidence index](README.md) and drops "(template)" there, gives its row and the gate's row the verdict, and updates the brief.

C-0012 section 3, which is authoritative, says that the gate passes when:

> A SteamStub-protected AAA game from the 2010s starts through the Dock host and plays with a median of at least 30 fps at 720p. A game that needs a launcher service gets in-game. The session's peak footprint stays below the memory limit the host read during that session, and the record states that limit and whether Game Mode was active. The record also lists the files Valve's client wrote into the prefix (C-0007 section 3).

## Never record

This record, its attachments and what is sent for it never hold any of these (C-0012 section 4; C-0001 section 7 and C-0007 section 6 for Valve's files):

- a Steam account name, a Steam ID in any form, or a profile name;
- a password, a Steam Guard code, a sign-in QR code, or an access or refresh token;
- a depot key or a manifest request code;
- an e-mail address, an Apple ID or a real name;
- a device name, serial number, UDID or ECID, or an IP address;
- a team identifier, an application-identifier prefix or a re-signed bundle identifier;
- a local path. The paths of the files table below start at the client folder or at `drive_c`, never higher;
- any content of a file that Valve's client wrote, not even one line;
- a Valve binary or a game file.

**Names can identify too.** In a path, write `<name>` for a user folder and `ssfn<digits>` for an `ssfn` file, because its digits identify a machine. Write `<id>` for any other part of a name that is or may be an account's number, such as a folder directly below `userdata/`. If you are not sure what a number is, write `<id>`. The page of step 8 masks such names itself, as `<user 1>`, `<digits 1>`, `<id 1>` and the like; the numbers only keep two names apart and may stay.

**Never send** a screenshot of the sign-in page, of StikDebug or of Settings (iOS's or Paneport's), a pairing file or a whole `.ips` file. Never copy the prefix, the client folder or the app's container off the phone to make the list, and do not use "Export saves" from the start of a Dock session until its cleanup has been checked: the copies can hold the sign-in. The session export leaves out what it recognizes. Read it all the same before you send it, because no such filter is certain.

## Build and environment

| Field (C-0012 section 4) | Value |
|---|---|
| Gate | Phase 4, Alpha with Dock |
| Build: commit | _pending_: Diagnostics, Build section |
| Build: version and CI run | _pending_: Diagnostics, Build section, and the run that Claude names |
| Wine, FEX and DXMT forks' commits | _pending_: Claude reads them from the submodules of the build's commit |
| Flavor | _pending_: the brief names the device test flavor, "Paneport Test" |
| Build of Valve's client | _pending_: the build's entry in `src/guest/dockhost/client-pins.json` of the build's commit (C-0007 section 6) |
| Device model identifier | _pending_: Diagnostics, Device section |
| iOS version and build | _pending_: Diagnostics, Device section |
| Signing route | _pending_: free or paid team |
| Sideloading tool and its version | _pending_ |
| `get-task-allow` | _pending_: Diagnostics, Entitlements section |
| `com.apple.developer.kernel.increased-memory-limit` | _pending_: Diagnostics, Entitlements section |
| `com.apple.developer.kernel.extended-virtual-addressing` | _pending_: Diagnostics, Entitlements section |
| JIT enabler and its version | _pending_ |
| Game Mode | _pending_: active or not, for each session under Metrics |
| Memory limit read during the run | _pending_: for each session under Metrics |
| The SteamStub-protected AAA title (D6) | _pending_: name, Steam app ID and build ID |
| The launcher-service title (D6) | _pending_: name, Steam app ID and build ID, and the launcher's name |

## Steps

The step numbers are those of the acceptance steps in the brief. **Session A** is the session of the SteamStub-protected AAA title, **session B** that of the launcher-service title. Each launch of Paneport runs one Windows session, so session B needs a relaunch and JIT again. Paneport also deletes the cached sign-in at every launch, so arm the lists of step 8 **before** you start each game, and give Paneport ten seconds after the game before you close it.

### Step 1: install and Diagnostics

**Do.** Install the L8 build and open it. Turn the developer mode on: Settings, seven taps on the version. It opens Diagnostics and has the measurement of step 5, so leave it on until the last step. Then open Diagnostics.

**Expected.** The app installs and starts. Diagnostics shows the native host and the memory limit.

| Observed | Result |
|---|---|
| The app installs and starts | _pending_ |
| Diagnostics shows the native host | _pending_ |
| Memory limit in Diagnostics | _pending_: MB |

### Step 2: JIT

**Do.** Open the JIT setup page and tap "Enable JIT". Wait until State ends.

**Expected.** State reads "Ready (ready)".

| Observed | Result |
|---|---|
| State before session A | _pending_ |
| State before session B, after the relaunch | _pending_ |

### Step 3: sign-in and library

**Do.** Sign in to Steam with your own account and open the library, then the page of each of the two titles. Install a title that is not installed yet.

**Expected.** The library lists both titles, and both show the launch path `dock`, which the title's page writes as "Dock". Answer in words, without a screenshot.

| Observed | Result |
|---|---|
| The sign-in succeeded | _pending_ |
| The AAA title is listed, with its launch path | _pending_ |
| The launcher-service title is listed, with its launch path | _pending_ |

### Step 4: start the AAA title through the Dock host (session A)

**Do.** Start the SteamStub-protected AAA title.

**Expected.** Paneport pauses its downloads and signs off from Steam. Then the Dock host starts inside the Wine session, loads Valve's `steamclient64.dll` and signs in with the refresh token, Valve's client checks the license, and Valve's own launch function starts the title. The game reaches gameplay.

| Observed | Result |
|---|---|
| Downloads paused and Paneport signed off before the Dock host signed in | _pending_ |
| The Dock host started and accepted the pinned client build | _pending_ |
| Valve's client signed in with the token, with no further prompt | _pending_ |
| Valve's client checked the license and started the title | _pending_ |
| The game reached gameplay, and how long that took | _pending_ |

### Step 5: play the AAA title at 720p (session A)

**Do.** Set the game to 720p. In gameplay, open the menu, tap "Start" in the row "Measure for 10 minutes" and play until it ends. Afterwards tap "Send a problem report" under Settings, Help.

**Expected.** The median is at least 30 fps at 720p.

| Observed | Result |
|---|---|
| Resolution set in the game, render scale and MetalFX setting | _pending_ |
| Median in the performance numbers at the end of the measurement | _pending_ |
| Median from the session's export | _pending_: under Metrics |
| How it played, in your words | _pending_ |

### Step 6: the launcher-service title (session B)

**Do.** Relaunch Paneport, enable JIT again and start the launcher-service title. After some minutes of gameplay, quit the game and export the session.

**Expected.** The launcher and the game run as pseudo-processes under the helper policy, and the title reaches gameplay.

| Observed | Result |
|---|---|
| The launcher started and kept running beside the game | _pending_ |
| The title reached gameplay | _pending_ |
| Helpers that the policy refused | _pending_: names from the log, or none |

### Step 7: memory and Game Mode (both sessions)

**Do.** During each session, look at the footprint, the memory limit and the Game Mode flag in the performance numbers. The export holds them for every second.

**Expected.** In each session the peak footprint stays below the memory limit that the host read during that session. The record states that limit and whether Game Mode was active.

| Observed | Session A | Session B |
|---|---|---|
| The peak footprint stayed below the limit | _pending_ | _pending_ |
| Game Mode was active | _pending_ | _pending_ |

The values are under Metrics.

### Step 8: the files of Valve's client (both sessions)

**Do.** Everything is on the page "Prefix files" of the Developer section ([dock-host.md](../design/dock-host.md) section 1.8).

1. Before session A, tap "List now: shared", then "Share text". If the title uses a prefix of its own, tap the button with that prefix's name instead.
2. For each session, after the relaunch and before you start the game, tap "Arm: 300 s". Then enable JIT, start the game and play for longer than five minutes. For a shorter session choose a shorter time. The page takes the first list by itself at that time, and the second one when the session has ended and the cleanup is done.
3. After the game, wait ten seconds before you tap "Close Paneport". Open Paneport and the page again. It shows the text of the session; tap "Share text". If the app crashed during the game, the text has the first list only: tap "List now: shared" for what is there after the launch's own cleanup, and send both.
4. After session B, sign out in Settings ("Sign out of Steam", then "Sign out"), tap "List now: shared" and then "Share text". Paneport does not know the account's name any more then, so look for it in this text yourself and take it out before you send it.

Fill in the table under [Files that Valve's client wrote](#files-that-valves-client-wrote).

**Expected.** The files match the design's list, or the table names each difference. The cached sign-in is gone after the session, and still gone after the sign-out.

| Observed | Session A | Session B |
|---|---|---|
| How the lists were made | _pending_: the page "Prefix files", and the seconds that were armed | _pending_ |
| What the text says of entries that could not be read, and of a limit | _pending_ | _pending_ |
| The text's line "Cleanup" (deleted, skipped, failed) | _pending_ | _pending_ |
| The text's line on the same names in another place, and the marked files | _pending_ | _pending_ |
| The log's line "Cleaned Valve's cached login state" at the sign-out, if the build shows it | Does not apply | _pending_ |
| Every cached sign-in file is gone after the session | _pending_ | _pending_ |
| Every cached sign-in file is gone after the sign-out | Does not apply | _pending_ |

### Step 9: the record

**Do.** Nothing on the phone. Claude fills in this record from what you sent, and you confirm the verdict of each criterion.

**Expected.** Every field has a value or says "Not recorded", and the gate has a verdict.

| Observed | Result |
|---|---|
| The record is filled in and read against "Never record" | _pending_ |

## Files that Valve's client wrote

The design's list is the table of [dock-host.md](../design/dock-host.md) section 1.2. It holds **login state only**, comes from public articles, and is unconfirmed until this run. The files that Valve's client writes in total are more, and this table lists all of them. "Login state" below means that the file is in the design's list, so it must be gone after the session and after the sign-out. Any other file may stay.

**How the list is made.** By the page "Prefix files" of the device test flavor, as step 8 says. It gives places, names, sizes and times, opens only Paneport's own list of the template's files, and masks names ([dock-host.md](../design/dock-host.md) section 1.8). Its text says for each file of the design's list whether it was there during the session and whether it is gone, or that it can give no verdict. It says whether the cleanup ran and how many files it deleted, marks files with a name of the design's list in another place, and names what was there only during the session, only after it, or changed. A list taken only after the session could not show what the cleanup deleted, and the list from before session A, with the times of the files, tells the client's files from those that Wine or Paneport put there. The list after the sign-out follows a launch of Paneport, which cleans too, so it shows that the files are gone and not which of the two cleanups deleted them. Read the text against "Never record" all the same before you send it.

- **Client folder.** `drive_c/Program Files (x86)/Steam` ([dock-host.md](../design/dock-host.md) section 4.2).
- **Written.** A, B, both or no, for the sessions in which the list during the session shows the file.
- **Gone.** Yes, no, or "Not written". If the two sessions differ, say which.
- One row may stand for a folder of many files with generated names, with their number.

| File | In the design's list | Written | Gone after the session | Gone after sign-out |
|---|---|---|---|---|
| Client folder: `ssfn<digits>` | Login state | _pending_ | _pending_ | _pending_ |
| Client folder: `config/config.vdf` | Login state | _pending_ | _pending_ | _pending_ |
| Client folder: `config/loginusers.vdf` | Login state | _pending_ | _pending_ | _pending_ |
| Client folder: `local.vdf` | Login state; place unconfirmed | _pending_ | _pending_ | _pending_ |
| `drive_c/users/<name>/AppData/Local/Steam/local.vdf` | Login state; place unconfirmed | _pending_ | _pending_ | _pending_ |
| Client folder: `config/remoteclients.vdf` | No: open item (section 1.3) | _pending_ | _pending_ | _pending_ |
| Client folder: `appcache/` | No: open item (section 1.3) | _pending_ | _pending_ | _pending_ |
| Client folder: `logs/` | No: open item (section 1.3) | _pending_ | _pending_ | _pending_ |
| `drive_c/users/<name>/AppData/Local/Steam/htmlcache/` | No: open item (section 1.3), not expected, since the web helper never runs | _pending_ | _pending_ | _pending_ |
| _pending_: one row for each further file | No | _pending_ | _pending_ | _pending_ |

**When a file appears that the design does not list:**

1. Add a row with its place and its name, written as "Never record" says. **Never record its content**, and do not open the file or send it.
2. Fill in the two "Gone" columns for it too, and write "No" in the design's column.
3. Claude looks in public sources for whether such a file can hold login state. If one says so, the file joins the table of `dock-host.md` with its source and the cleanup deletes it from then on.
4. If such a file stayed behind, the cached sign-in was not deleted as C-0007 section 3 asks. The record says so under criterion G4, and step 8 runs again on a build that deletes the file.

A listed file that did not appear stays in the table with "no" under Written. One run does not remove it from the design's list.

## Criteria

Each criterion gets its own verdict: **Pass**, **Fail** or **Waived**. The gate is a Pass only when all four are. Only recelilious waives, and the waiver is a new evidence record for the gate that states the reason (C-0012 section 3). The second half of G4, that the cached sign-in is gone, comes from step 8 of the brief and C-0007 section 3; the gate's text in C-0012 asks for the list.

| Criterion | Steps | Verdict |
|---|---|---|
| G1. A SteamStub-protected AAA game from the 2010s starts through the Dock host and plays with a median of at least 30 fps at 720p | 4, 5 | _pending_ |
| G2. A game that needs a launcher service gets in-game | 6 | _pending_ |
| G3. The session's peak footprint stays below the memory limit that the host read during that session, and the record states that limit and whether Game Mode was active | 7 | _pending_ |
| G4. The record lists the files that Valve's client wrote into the prefix, and the cached sign-in is gone after the session and after the sign-out | 8 | _pending_ |

## Metrics

Claude takes the values from each session's export with `tools/SessionMetrics.cs` ([session-flow.md](../design/session-flow.md) section 9), and the memory limit and Game Mode over time from the export's `memory` lines, which the tool does not print.

| Metric | Session A: AAA title | Session B: launcher-service title |
|---|---|---|
| Length of the measurement | _pending_ | _pending_ |
| Median frame rate | _pending_ | _pending_ |
| 1% low frame rate | _pending_ | _pending_ |
| Peak memory footprint | _pending_ | _pending_ |
| Memory limit that the host read during the session, lowest and highest | _pending_ | _pending_ |
| Game Mode active, and from when | _pending_ | _pending_ |
| Thermal states over time, and the highest | _pending_ | _pending_ |
| JIT pool | _pending_ | _pending_ |

## What the gate also answers

| Question | Where | Answer |
|---|---|---|
| Does Valve's client accept the refresh token that Paneport's sign-in got? ([L8 brief](../design/stages/L8-dock-alpha.md#m82-dock-host), notes of M8.2) | Step 4 | _pending_ |
| Which place does `local.vdf` have on Windows, the client folder or the user folder? ([dock-host.md](../design/dock-host.md) section 1.2) | The files table | _pending_ |
| After the cleanup, does Valve's client sign in with the token again? ([dock-host.md](../design/dock-host.md) section 1.7) | Step 6, after session A's cleanup | _pending_ |
| Does Paneport sign in to Steam again by itself once the session has ended? (C-0007 section 4) | After each session | _pending_ |
| How soon after session A does Steam accept the next sign-in of the Dock host? ([dock-host.md](../design/dock-host.md) section 4.4) | Step 6 | _pending_ |
| Did Valve's client leave the installed title as it was, with no update, check or removal? ([dock-host.md](../design/dock-host.md) section 4.2) | After each session | _pending_ |

## Logs

_pending_: the scrubbed lines that the verdict needs, or "None".

```text
pending
```

## Verdict

| Field | Value |
|---|---|
| Verdict | _pending_: Pass, Fail or Waived, from the four criteria; only recelilious waives, with the reason |
| Tester | `recelilious` |
| Date (UTC) | _pending_ |
