# Classification and Direct Launch of Steam Titles

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-15T03:55Z |

Back to the [design index](README.md).

This document describes how the app classifies an installed Steam title by reading its install folder, where it keeps the result, how it decides the title's launch path, and how a title on the Direct path starts, as stage M7.2 builds them (see the [L7 brief](stages/L7-steam-library.md#m72-classification-and-direct-launch-of-steam-titles)). It builds on M6.5's classifier ([pe-classifier.md](pe-classifier.md)) and launch flow ([session-flow.md](session-flow.md)), M6.4's compatibility database ([compat-db.md](compat-db.md)) and M7.1's library manager ([library-and-downloads.md](library-and-downloads.md)). Since M8.6 the decision also takes what Steam says of an installed game, for CEG and for the program to start ([start-without-steam.md](start-without-steam.md)). Where this document and a contract differ, the [contracts](../contracts/README.md) win.

## 1. Scope and state

| Part | Stage | State |
|---|---|---|
| Install-folder scan of a Steam title | S7.2.1 | Built |
| SteamStub detector on the entry's main program | S7.2.2 | Built |
| Device-layer result and launch decision | S7.2.3 | Built |
| Direct launch request and its place in the launch flow | S7.2.4 | Built |
| Classification and launch states of the title page | S7.2.4 | Built |
| CEG and the program from Steam's facts, `.bind` in every program file, the page's lines on why a game cannot start | S8.6.3 | Built |
| The start without Steam: the choice in the decision and the checks before each such start | S8.6.4 | Built |
| The title page's offer of it: the switch, its question and the lines | S8.6.5 | Built |

Out of scope: the Dock path itself (M8.2), imported titles (M6.5), new SteamStub logic, and the compatibility check in CI (M8.3).

**Nothing here is verified on a device.** Real titles are classified only on the device, in L7's acceptance steps (C-0007 section 5).

## 2. Rules

- **Only reading.** The scan opens every file for reading, with `FileShare.Read`, and never for writing. It follows no link: a link in the install folder, to a file or to a folder, is not followed (unless it is swapped in while the scan runs), and counts as an uncertain finding (section 5). It runs nothing of the game and changes no timestamp that reading does not change by itself.
- **Nothing that skips a check.** No part of M7.2 creates a `steam_appid.txt`, sets `SteamAppId`, `SteamGameId`, `SteamAppPath` or any other variable that `steam_api` or a DRM wrapper reads, replaces a `steam_api` library, or writes, moves or patches a file in the install folder (C-0007 section 5, C-0008 section 5). Each of these guarantees has a test (section 12).
- **Our own code.** The classifier is M6.5's, written from Microsoft's public PE documentation. The source of DRM-removal tools such as Steamless is not read (C-0007 section 5), and none was read for this stage.
- **Synthetic files only** in the tests, built at test time by our own generator (C-0011 section 1). Nothing generated is committed.
- **Errs toward the Dock path.** What the scan cannot rule out counts as found (section 5). A title whose classification is uncertain takes the Dock path (C-0007 section 5).

## 3. Which files the scan reads

The install folder is the title's folder `library/steamapps/common/<installdir>/` ([library-and-downloads.md](library-and-downloads.md) section 6). The scan walks it with `FolderClassifier` and reads:

- **Every file**, by name, for `steam_api.dll`, `steam_api64.dll` and `steam_appid.txt`, in any letter case and at any depth. The iOS file system is case-sensitive and Windows names are not.
- **Program files**: every file whose name ends in `.exe` or `.dll`, in any letter case; every other file that starts with the signatures of a PE image (`MZ` at offset 0 and `PE\0\0` at the offset that the DOS header names), whatever its name, such as `.ocx`, `.cpl`, `.drv`, `.asi` or a plugin with a name of its own; and the main program, whatever its name.
- Of each program file, only the headers, the section table and the names in two import tables:

| Table | Counts | Why |
|---|---|---|
| The import table (data directory 1) | Yes | Libraries that the loader maps before the program runs |
| The delay-load import table (data directory 13) | Yes | Libraries that the program loads on first use, through the linker's helper |
| The bound import table (data directory 11) | No | It only repeats names of the import table with time stamps |
| Libraries loaded at run time with `LoadLibrary` | Not readable from files | Covered by the file name rule: an engine that loads `steam_api64.dll` at run time ships it in the folder (C-0007 section 5) |
| .NET metadata (`DllImport`) | Not read | The same: the library itself is in the folder |

Files that are neither named like a program nor start like one, such as `.pak` archives, are read only for their first 64 bytes and, when those begin with `MZ`, four more at the offset the DOS header names. A large install folder therefore costs one open and a few reads per file, and the reads of a program file stop at M6.5's limits: 96 sections, 4096 import descriptors, 260 bytes of a name ([pe-classifier.md](pe-classifier.md) section 2).

**What sets `steamApi`.** A file named `steam_api.dll` or `steam_api64.dll`, or a program file whose import table or delay-load import table names either, with or without `.dll`, in any letter case. A file that cannot be opened or read at all, and a link, also set it, as uncertain findings (section 5).

**Links.** The walk first checks the install folder itself, then lists each folder. It does not enter a symbolic link, a junction or any other reparse point, and does not open one that points at a file, unless one is swapped in while the scan runs. For entries inside the folder the check is the reparse point attribute alone (.NET sets it on Unix symbolic links too). Each such entry, the install folder itself included (reported with an empty path), sets `steamApi` as an uncertain finding with the reason `LinkNotFollowed`, because what it points at might be the Steam API and is not part of the install folder. Windows depots are not expected to hold any (library-and-downloads.md section 9). Hidden and system files are read like the others. The same holds for a local title that the importer classifies with the same `FolderClassifier` (M6.5). An import copies without links, or moves only a folder that holds none, so only a later refresh of an added title can meet a link; there a link counts only under a file name of the Steam API's library, which refuses the title (C-0007 section 5). Wine keeps a link to a file that a Windows program made as a file whose name ends in a question mark, and it counts as a link as well.

**`steam_appid.txt`.** A file of that name anywhere in the folder sets `steamAppIdFile`. It is recorded and decides nothing (C-0008 section 5). Nothing in the app creates one.

## 4. The main program and SteamStub

M6.5's detector runs on the title's **effective** `executable.path` (C-0008 section 2), relative to the install folder, matched in its exact letter case, as the reviewed program is (compat-db.md section 4). That is the program that an entry names, or, for a title without a bundled entry, the one that Steam's launch options leave ([start-without-steam.md](start-without-steam.md) section 3). Its signals and their sources are in [pe-classifier.md](pe-classifier.md) section 3; M7.2 adds one finding, `NoMainProgram`.

The main program of a Steam title may be a launcher, so the section `.bind` also counts in every other program file of the title, as the certain finding `WrapperSection` with that file's path (C-0007 section 5). The other signals, and every signal of an added program, are read from the main program alone. Where the player chose a program (start-without-steam.md section 3), that one is the main program of the scan. The title's own program, the one of its bundled entry or else the one that Steam names, is then judged by the same signals beside it, and one that is not in the folder counts like one that cannot be read. So a choice takes no doubt about a protection away. Where no program of its own is known, the chosen one is judged alone.

| Main program | `steamStub` | Finding |
|---|---|---|
| Named, read, and none of M6.5's signals | false | none |
| Named, with a `.bind` section | true | `WrapperSection`, certain |
| Named, and an unusual image (M6.5's shape signals) | true | the signal's reason, not certain |
| Named, but missing, in another letter case, or not a PE image | true | `UnreadableMainProgram`, not certain |
| Any other program file with a `.bind` section, whatever the main program is | true | `WrapperSection`, certain |
| Any other file that did not open, or that has a PE header and cannot be read as a PE image (S8.6.4) | true | `UnreadableProgram`, not certain |
| **No program is known**: no entry names one, and Steam's facts leave none | true | `NoMainProgram`, not certain (new in M7.2) |

The brief asks that the marker stays unknown without a main program. `drm.steamStub` holds only true and false, and a missing member means "not classified yet" (compat-db.md section 3), so the device file records true and the classifier's finding says that it was not ruled out. Such a title cannot take the Direct path in any case, because the Direct path needs a known program (compat-db.md section 5). C-0008's `drm.steamStub` has no value for "unknown"; a later change of C-0008 could add one, and then this case would record it. No page, log or reason says that a program is wrapped when the finding is `NoMainProgram` or another uncertain one: they say "not ruled out" (section 8).

`FolderClassifier.Classify` takes the main program as optional for this. M6.5's import always names one, so imported titles do not change.

## 5. The marker for a file that cannot be parsed

A link in the folder gives the finding `LinkNotFollowed` with `Certain` false, and the walk goes on. A program file that cannot be opened or read, or cannot be read as a PE image, or whose import tables cannot be read to their end without naming `steam_api`, gives the finding `UnreadableProgram` or `UnreadableImports` with `Certain` false, and the walk goes on. In each case `steamApi` is true in the device file (compat-db.md section 3). The decision's reasons say "the Steam API could not be ruled out" and name the reason, never the file's path in a log. The title takes the Dock path.

**A file whose wrapper could not be ruled out** (S8.6.4). For a Steam title, a file that did not open, and a program with a PE header that cannot be read as a PE image, set `steamStub` too: the section `.bind` counts in every program file, and theirs cannot be seen. So the player of such a title is told that a protection could not be ruled out (start-without-steam.md section 2); the start without Steam stays theirs to try. A file of a program's name that has no PE header is no program that could be wrapped, and sets `steamApi` alone. So do a link and import tables that cannot be followed; a link also refuses a start without Steam by its comparison (section 9).

**A folder that cannot be listed.** A single file that cannot be opened is not this case: it counts as `steamApi` true, as above. Only when a folder cannot be listed does the scan store nothing new and remove the computed members `steamApi`, `steamStub` and `steamAppIdFile` from the device entry, which keeps every other field. The title is then Unclassified and cannot start (section 8), and its reason says that its files could not be read. The scan is tried again after a minute, up to three failures in a row, and at every launch (section 6); the Not classified page offers "Check again" (section 11). A stale result of the old files never stands for the new ones.

What counts as a folder that cannot be listed: an `IOException` (which includes a folder that is gone, `DirectoryNotFoundException`, and a path that is too long, `PathTooLongException`), an `UnauthorizedAccessException` and a `SecurityException`. Any other exception is a fault of the app, not of the folder: it is not turned into an unreadable folder, the scan ends with it, and a background scan logs the exception type only.

**Cancellation** stores nothing and changes nothing. The run's record of what was classified (section 6) is not updated, so the next launch scans again.

## 6. When the scan runs

| Moment | What happens |
|---|---|
| An install finishes | The title becomes installed and current: the scan runs in the background |
| An update finishes | The same, since `IsUpdatePending` turns false only once the update is committed ([library-and-downloads.md](library-and-downloads.md) section 5) |
| The app starts | An installed, current title is scanned in the background when its device entry has no computed `steamApi` or `steamStub`, when only the stored markers keep it from the Direct path, or when its stored result was made without a program although one is known now (both below); the others keep their stored result |
| Before every launch | The scan runs unless this run of the app already classified the same content for the same program (below) |
| The player chooses a program, or takes the choice back | The title's page has the files checked again, with the program that now starts as the main one |

**"Current" content.** `SteamTitleClassifier` remembers, for this run of the app only, the content that each scan read, which is the build ID and the depot manifest IDs of the title's app manifest, and the main program that it read, with the title's own one beside it. A launch skips the scan only when the app manifest still shows the same content and both programs are still the same: another version of the app can bring an entry that names another one, or drop an entry. A choice of the player's whose file is no longer in the folder makes a launch scan as well. So a stored `steamStub` never starts a game for a program that no scan of this run read. Nothing of this is written to disk: since every game session ends the app (D9, [session-flow.md](session-flow.md) section 3.3), each launch is the first of its run, and in practice every launch scans. That also covers a scan after an update that iOS ended with the app before it finished. Should the scan of a large folder prove slow on the device, keeping the content of the last scan on disk comes later.

**Stored markers that may be out of date.** While the Dock path cannot start a title, one that the stored markers send there can only be tried without Steam, with a question that a reviewed game may not need. Those markers can be older than the files, when iOS ended the app between an update and its scan, and older than the reviewed entry, when the scan ran before a new version of the app named the main program (`NoMainProgram`). So a title is scanned again at the start when its reviewed entry names the program, sets `ceg` to `no` and sets neither `steamApi` nor `steamStub` to true, and the stored result still gives the Dock path. A game that really ships the Steam API and has such an entry is scanned at every start, in the background; the review can record `steamApi` true to end that. A result that was made without a program has `steamStub` true and no `architecture` (section 7). Once a program is known, from a new entry or from Steam's facts, such a title is scanned again at the start. The opposite case, a stored result that is clean although the update brought the Steam API, needs no scan at the start: the page offers Play, and the launch scans and goes by the new result: the Dock path, or a refusal while that cannot start the title.

**The programs and a choice.** A scan lists the folder's `.exe` files as it walks it, those nearest the top first, for the row from which the player chooses (section 11). A file that it cannot open is not listed. Before it reads the folder, a scan that finds the chosen file gone, in a folder that is there, takes the choice out of the device entry with what was computed for it, and reads the title's own program. A folder that is gone as a whole keeps the choice.

**What a scan costs.** Each scan logs its time in milliseconds, the number of files that the walk met (links included) and the bytes it read, with no path or name, for example "Classified a Steam title in 840 ms, 2113 files, 1572864 bytes read: no marker." The bytes are the sizes of the reads that the classifier makes on its files. The files are opened without a buffer of the stream's own (`bufferSize` 0), so each read is one request to the operating system. The number is the bytes the classifier asked for, not the bytes the disk delivered: the system may still read whole pages, and its own read-ahead and cache are not counted. The scan keeps the same three numbers (`SteamScanCost`), and the record of the title's session holds them as `scan`, so its export does too ([session-flow.md](session-flow.md) section 8). L7's acceptance reads them there for the largest Steam title of the run (step 9).

**The app manifest.** `AppManifestInstalls.FindAsync` reads only the manifest of the one app, `steamapps/appmanifest_<appid>.acf`, and none of the others. A manifest that is there and cannot be used, or an install folder name that is not one plain name, is logged once per run and app ID (until a good manifest of that app is read), because every scan and every launch asks again.

**How the classifier learns of an install or update.** It follows `ISteamLibrary.Changed` and compares each title's state with the one it saw last: a title that turns from anything else into installed without a pending update is scanned. One scan runs at a time, in the order the titles became ready; a scan asked for while one runs for the same title runs once more after it. A request for a title that is already waiting joins the waiting one, and a forced request upgrades a waiting "only if unclassified" one. A queued scan checks the library again when its turn comes and skips a title that is no longer ready, that is, no longer installed or with an update pending. The library's state carries no path, so the install folder comes from the app manifest (section 9).

**Dispose** cancels the classifier's own token, which stops a running scan and the queued ones, drops the planned retries and ends the following of the library. It does not dispose the gate that serializes the scans or the token source, since a running scan holds the gate and reads the token; a scan that runs at that moment ends cancelled, with an `OperationCanceledException`, or finishes without storing, and never fails in its release of the gate. A scan that is asked for after `Dispose` throws `ObjectDisposedException`, and a failed scan that ends after `Dispose` plans no retry.

**A title that is removed during its scan** stores nothing. After the folder was read and before the result is stored, the scan asks `ISteamInstalls.FindAsync` again: the title must still be found with the same install folder, and, for a result, the folder must still exist. If not, the scan returns null like a title that is not installed, keeps no record of this run and writes no device file, so that a title that is being removed does not get its file written again. A manifest that is still there while its folder is missing is not a removal: that scan fails and is tried again.

**A failed scan** is tried again after one minute (`SteamTitleClassifier.RetryDelay`), up to three failures in a row (`MaxRetries`); a success resets the count. After the third failure the title waits for the next launch, which scans in any case, or for "Check again" on its page (section 11), which calls `ClassifyAsync`. The reason the page shows for such a title, "The game's folder could not be read.", promises no retry, because none may follow. `Classified` is raised after the scan has released the classifier, and a handler that throws is only logged.

**Whether a scan runs.** `IsScanning(appId)` is true while a background request for the title waits in the queue, or while any scan of it waits for the classifier or runs; `ScanningChanged` is raised when that turns true or false. The count ends before `Classified` is raised, so a handler of `Classified` sees no scan. Both are part of `ISteamClassification`, which is what the title page uses (section 11).

**A title with a pending update** is not scanned: its files are about to change, and it cannot start (section 8).

**On Paneport.Desktop** the scan never runs on real downloads, because C-0007 section 5 checks real game files only on the device. The desktop head creates no `SteamTitleClassifier`, and its pages show Steam titles as not classified. The unit tests run the classifier on synthetic folders on every platform.

## 7. The device-layer file

The result goes into the title's device entry, one file per title in `Library/Application Support/Paneport/compat/steam-<appid>.json` (C-0008 section 1), through `DeviceLayerStore.UpdateAsync`, so that a concurrent change of the same entry is not lost ([compat-db.md](compat-db.md) section 7).

| Field | Written | Value |
|---|---|---|
| `schemaVersion` | Yes | 1 |
| `id.steamAppId` | Yes | The app ID |
| `id.slug` | When the entry is new | The bundled entry's slug when there is one, else `steam-<appid>` |
| `architecture` | When a program is known | `x86_64` or `x86`, from the main program's header; left as it was when that cannot be read, and removed when no program is known |
| `drm.steamApi`, `drm.steamStub`, `drm.steamAppIdFile` | Yes | The computed values (sections 3 to 5) |
| `drm.ceg` | Yes | `unknown`: files cannot show CEG, and a Steam title's device entry never holds `no` (C-0008 sections 1 and 5) |
| `executable` | By the player's choice, not by a scan | The program that the player chose, with `path` alone. A scan only takes out a choice whose file is gone (section 6). Without one the Direct program comes from the bundled entry, or, without that, from Steam's facts, which are never written here |
| `launch`, `rating`, `reports` | Never | `launch` follows from `drm` |
| Every other field | Kept | As the entry had it |

A device file that the reader rejects, such as one that a newer build wrote, is kept as it is: nothing is stored, and the scan's result stays in memory for this run. When the title is then Unclassified, the decision gives the reason `DeviceEntryRejected` (section 8). Only the classifier writes `drm` (compat-db.md section 3).

**Precedence is M6.4's.** `CompatPrecedence.Merge` applies both exceptions of C-0008 section 1: a `drm` member that the bundled entry sets wins over the computed one while the device runs the reviewed program (but a reviewed `ceg` of `no` never wins over the file flag `CustomExecutable` of an installed manifest), and the device layer never turns the path into Direct for a title whose `drm` requires the Dock path. The scan writes nothing that could: its `ceg` is always `unknown`, and it writes no `launch`. A program that the player chose in place of the reviewed one takes nothing of the review: the computed classification counts for it, with what Steam says. Since M8.6 the merge also takes the layer of Steam's facts ([compat-db.md](compat-db.md) section 4). A reviewed Steam entry sets only `ceg` unless it has a reason to set another member, which its review records (compat-db.md section 4).

## 8. The launch decision

`SteamLaunchDecision.Decide` takes the title's install state, whether its update is pending, the title as `CompatDatabase` merges it, and the latest classification of this run if there is one. It returns a verdict and its reasons. The verdict follows C-0008 sections 1 and 5 through `LaunchRule`; the decision adds only what keeps a title from starting before the rule is asked.

| Order | Condition | Verdict | Reason |
|---|---|---|---|
| 1 | Not installed: no app manifest (a first install not finished) | Not installed | `NotInstalled` |
| 2 | An update is pending (C-0007 section 4): an installed title whose update download is queued, running, paused or failed | Update pending | `UpdatePending` |
| 3 | The last scan of this run failed | Not classified | `FilesUnreadable` |
| 4 | Effective `launch` is Unclassified: `steamApi` or `steamStub` missing and no member blocks | Not classified | `NotClassified`, or `DeviceEntryRejected` when this run's scan found the device file unreadable for this build (section 7) |
| 5 | Effective `launch` is Dock | Dock | Every reason that applies, below |
| 6 | Effective `launch` is Direct | Direct | none |

**A start without Steam** (S8.6.4, changed by S8.6.6; C-0007 section 5, C-0008 section 5, [start-without-steam.md](start-without-steam.md) section 2). In row 5 the decision also says whether the player may choose to start the title without Steam (`OffersWithoutSteam`). They may wherever a program is known, whatever keeps the title from the Direct path: the Steam API, SteamStub or CEG, each found or not ruled out. Where the player's choice is on as well (`withoutSteam`, compat-db.md section 3), the verdict is **Without Steam** in place of Dock. Its reasons are those of Dock without `NeedsDockPath`, and it can launch. It changes neither `drm` nor `launch`, and no other row ever gives it.

What differs by the title is what the player is told. `SteamLaunchDecision.ProtectionOf` answers whether a SteamStub wrapper or CEG was found, could not be ruled out, or neither (start-without-steam.md section 2). It takes the scan's own certain finding and its stored `steamStub` as well as the effective values, because a reviewed false describes the build that was reviewed, and an update can add a wrapper.

The page needs no more than the decision and what lies beside it: `OffersWithoutSteam` says whether the choice may be offered, `EffectiveTitleSettings.WithoutSteam` whether it is on, `SteamTitle.IsOwned` whether the list holds the title, `ProtectionOf` what the player is told, `SteamLaunchDecision.StartLineOf` what to say of a title without a program, and `GameSessionController.StartRefusal` what refused the last start, with the file's name. What the page does with these stands in section 11.

The reasons of a Dock verdict, each one line on the title page:

| Reason | When |
|---|---|
| `SteamApiFound` / `SteamApiNotRuledOut` | Effective `steamApi` is true; the second when this run's scan set it from an uncertain finding only (an unreadable file, a link that was not followed, or imports that could not be followed) and no reviewed value stands for it |
| `SteamStubFound` / `SteamStubNotRuledOut` | The same for `steamStub`. Where effective `steamApi` is true, also a scan's `steamStub` that a reviewed false stands against, because the player is told of it |
| `NoMainProgram` / `NoProgramFromSteam` | No program is known; the second when there is no bundled entry and Steam's facts were read, so that its launch options left none |
| `CegYes` | Effective `ceg` is `yes` |
| `CegUnknown` / `CegNotRuledOutBySteam` | Effective `ceg` is `unknown` or missing; the second when Steam's facts were read and no reviewed value stands |
| `NoSteamFacts` | Steam's facts were not read, as after a download by an older version, and `ceg` or the program is not known because of that. A title whose reviewed entry states `ceg` and names the program never has it |
| `OtherProgram` | `ReviewedClassification` is `OtherProgram`: the device names another program, so the reviewed values do not count |
| `NeedsDockPath` | Always, last: "The game needs Steam's own software to run." The page's headline says it instead, with what is missing, and says nothing of the kind for a title that may be tried without Steam (section 11) |

After a restart, the device file holds true for both a found and an uncertain marker, and without a scan of this run the reason is given as found; the scan that every launch makes (section 6) tells the two apart again. The reasons come in the order of this table.

**What the rule gives, as tests check it** (C-0008 sections 1 and 5):

| Bundled entry | Computed scan | Device extra | Verdict |
|---|---|---|---|
| None, no facts of Steam's | scanned, any result | none | Dock (`CegUnknown`, `NoMainProgram`, `NoSteamFacts`); before the first scan, Not classified |
| None, facts with no mark of CEG and one program | clean | none | Direct |
| None, facts that leave `ceg` `unknown` or no program | clean | none | Dock (`CegNotRuledOutBySteam` or `NoProgramFromSteam`) |
| `ceg` `no`, `executable`; a file of an installed manifest is marked | clean | none | Dock (`CegYes`) |
| `ceg` `no`, `executable` | clean | none | Direct |
| `ceg` `unknown`, `executable` | clean | none | Dock (`CegUnknown`) |
| `ceg` `no`, `executable` | `steamApi` true | none | Dock (`SteamApiFound`) |
| `ceg` `no`, `steamApi` false, `executable` | `steamApi` true | none | Direct: the reviewed member wins at the reviewed path |
| `ceg` `no`, `steamStub` true, `executable` | clean | none | Dock: a reviewed blocker wins |
| `ceg` `no`, `executable`, no facts of Steam's | clean | `executable` of another path | Dock (`CegUnknown`, `OtherProgram`) |
| any reviewed value; facts with no mark of CEG | clean | `executable` of another path | Direct: the review does not count for it |
| none; facts with no mark of CEG and one program | clean but for the shape of that program | `executable` of another path | Dock (`SteamStubNotRuledOut`): the title's own program is judged too (section 4) |
| `ceg` `unknown`, `executable` | clean | a device file with `ceg` `no` | Dock: the reader rejects that device file (compat-db.md section 3), and the merge would not take a Steam title's device `ceg` of `no` in any case |
| `ceg` `no`, `executable` | not yet scanned | none | Not classified |
| any | any | update pending | Update pending |

**An update that adds `steam_api.dll`** to a title whose reviewed entry sets only `ceg` moves it from Direct to Dock at the scan after the update; a reviewed `steamApi` of false would keep it Direct at the same path (compat-db.md section 4). A test runs both.

**The decision and the shell.** `TitleLibrary` keeps mapping the effective `launch` to `LaunchPath`, so the Library shows Direct, Dock or not classified. `LaunchRefusal.Reasons` has two overloads for it. `Reasons(CompatTitle)` gives a Steam title the lines of the decision computed from its compatibility entries, taking it as installed, with no update pending and no scan of this run, in place of M6.5's one line. `Reasons(SteamLaunchDecision)` gives the lines of a whole decision, and the controller uses it. The title page lists the same lines through `SteamLaunchDecision.TextOf`, without the one that its headline says (section 11).

**Found or not ruled out.** The device file keeps only true or false, and a scan's findings live only in its run. After a restart, a `steamApi` or `steamStub` that a scan recorded from an uncertain finding is read back as a plain true. So the texts of `SteamApiFound` and `SteamStubFound` say either: "The Steam API is in the game's files, or a check of them could not rule it out." and "A program of the game carries a SteamStub wrapper, or a check could not rule one out." The `NotRuledOut` reasons, which need this run's scan, stay specific.

## 9. Direct launch

**The request.** `DirectLaunchRequest.Create` turns a Direct verdict, or one of Without Steam, into M6.5's `GameSessionConfig`; the two requests are the same:

| What | From |
|---|---|
| Program folder | The install folder, `library/steamapps/common/<installdir>`, from the app manifest's `installdir` through `LibraryFolders.InstallFolderOf`. `installdir` must be one plain folder name, as the library manager checks it; otherwise the title counts as not installed |
| Session record | `gameBuild` is the title's Steam build ID from the app manifest |
| Program | The effective `executable.path`: the one that the player chose, else the bundled entry's, or, without an entry, the program that Steam's launch options leave |
| Arguments | The effective `executable.arguments`. When the device layer names an `executable` with the reviewed path, its arguments must equal the reviewed ones; with any other path it must have none. Otherwise the request is refused: review checks arguments only in `compat/titles/` (compat-db.md section 8), and the app writes no device arguments |
| Working directory | Section 10. When the device layer names an `executable` with the reviewed path, it must start in the reviewed folder too; with any other path it names none, so the program starts in its own folder. Otherwise the request is refused |
| Environment, prefix, shader cache, memory, JIT pool | As for an imported title ([session-flow.md](session-flow.md) section 4) |

The request is refused, with a reason for the page, when the verdict cannot launch, when the install folder or the program file is missing, or when the environment that would reach the session names a Steam variable. That last check is defence in depth: the environment allow-list of C-0008 section 5 never holds one, and the session adds only `LANG`, `LC_ALL` and `WINEDLLOVERRIDES`. The check refuses `SteamAppId`, `SteamGameId`, `SteamAppPath`, `SteamClientLaunch`, `SteamEnv`, `SteamPath`, `SteamOverlayGameId`, `SteamNoOverlayUIDrawing` and any other name that starts with `Steam`, in any letter case.

**The launch flow.** `GameSessionController.PrepareAsync` takes a Steam title through the same phases as an imported one ([session-flow.md](session-flow.md) section 3): the classifier makes sure the title's result is current (section 6; if the app manifest vanished while the scan waited, the launch sees the title as not installed, and the update state is read again after the scan), the decision runs, the request is made, the memory check and JIT follow, then the prefix and the session. A Steam title on a verdict that cannot launch ends in `Refused` with the decision's reasons, except one of Dock where the head has that path. The controller gets the Steam side through `ISteamLaunchSource`, which is null where no Steam library exists, such as on the desktop and in M6.5's tests; there a Steam title is refused as before.

**Downloads during a game.** From the moment a launch prepares its prefix, downloads pause, because a game needs the memory and the cores ([library-and-downloads.md](library-and-downloads.md) section 12). M7.1's hold, which pauses downloads for a game (PR #96), does it for every title. M7.2 adds nothing to it. A start without Steam holds them earlier (below).

**Before a start without Steam** (S8.6.4; [start-without-steam.md](start-without-steam.md) section 5). `SteamLaunchSource` prepares a title whose choice is on in this order, anew for each start. No other title gets the steps 3 and 4.

1. It holds the downloads (`ISteamLibrary.HoldAsync`), which stops the one that runs and waits out a commit.
2. It scans the folder again, whatever this run scanned before, and decides as in section 8. Anything but Without Steam ends here as that verdict does, and the hold is given back.
3. The latest list of the account must hold the title (`SteamTitle.IsOwned`). Offline the last list counts, and after a sign-out there is none.
4. `ProgramFilesCheck` must answer that the program files are as the installed manifests give them ([start-without-steam.md](start-without-steam.md) section 5).
5. An update that became known during the comparison makes the verdict Update pending, and the list is asked again, because a sign-out or another account during the comparison takes the title from it.

A refusal of step 3 or 4 is kept as `GameSessionController.StartRefusal`, and its line is the launch's message (the texts T5 and T7 of start-without-steam.md section 6; T7 without its parenthesis where no one file can be named, as without installed manifests). A verdict of Without Steam whose checks did not pass starts nothing.

**What keeps the folder still.** The comparison cannot keep a writer out, so nothing may write to the title's folder from before the scan until the session ends. The file manager refuses every change while a launch checks or a game runs (`FileManager.IsSession`), and the launch first waits out a change that was under way (`FileWorkGate.PassAsync`). Downloads, updates and their commits wait on the hold of step 1, which the controller gives back only when the launch gets no session. A removal only takes files away, and the title's page offers none while a launch runs.

**The log and the record.** A started session of this kind logs one line: that the game was started without Steam, and how long the comparison took, over how many files and bytes. No path or name is in it. The session record names no launch path of any title, so it gains nothing.

A start without Steam that is refused logs one line as well (S8.6.5): which check refused it and, where the program files were compared, the comparison's verdict, how long it took, and over how many files and bytes. It holds no path and no name either.

**After the game** the page may say what may have stopped it, Steam or a copy protection, and that another program can be chosen ([start-without-steam.md](start-without-steam.md) section 7, [session-flow.md](session-flow.md) section 3.3). `SteamStartWithoutSteam` carries both facts from the preparation to the end of the session.

## 10. How the library folder appears in the Wine session

M6.5's mapping covers Steam titles without anything new: the launch names the install folder as `program_folder`, the fork points `dosdevices/d:` at it, and the program runs as `D:\<program>` with backslashes ([single-process-wine.md](single-process-wine.md) sections 5 and 9). So a Steam title sees its install folder as `D:\`, and the rest of `library/` stays out of sight: neither other titles, nor `steamapps/`, nor the app manifests, nor `.paneport/`.

**The working directory.** C-0008 section 2 makes `workingDirectory` relative to the install folder. Without one, the fork starts the process in the folder that holds `executable.path`; with another folder than that, the app names it to the host as `working_folder` of `pp_process_config_t`, which version 1.22 of the host interface added (single-process-wine.md section 5):

| `executable.workingDirectory` | Program `game.exe` | Program `bin/game.exe` |
|---|---|---|
| Missing | Starts in `D:\` | Starts in `D:\bin` |
| `.`, or `""`, which means the same: the install folder itself | Starts in `D:\` | Starts in `D:\` |
| `bin` | Starts in `D:\bin` | Starts in `D:\bin` |
| Any other folder of the title, such as `data/en` | Starts in `D:\data\en` | Starts in `D:\data\en` |
| A folder that the title does not have, a link, or a path that leaves the install folder | Refused | Refused |

A missing working directory means the program's folder, as a Windows shortcut or Steam's launch option without one does. M6.5 took `.` for a program in a subfolder, which would have started it in another folder than the entry asked for; `GameSessionConfig.Create` now applies this table to imported titles too. The app looks at the disk only for a folder other than the program's own, and takes no link there; the host checks the folder again and follows links as long as they stay in the install folder. The names must have the letter case of the files, because iOS tells the two apart, as for `executable.path`.

## 11. The title page

The page of a Steam title shows its launch state where a local title has its Play button, from the decision of section 8. The page decides with the same inputs as a launch: the library's install and update state, the title's compatibility entries, and this run's latest scan. It scans by itself only before it says why a title cannot start (below); otherwise a launch, the classifier's own triggers (section 6) and "Check again" do. It decides again when the library changes, when a scan of the title starts or ends (`ScanningChanged`), when a scan of the title ended (`Classified`, which reloads the entries), when the launch flow's phase or message changes, and each time the page is shown again, which also reloads the entries.

| State | Shows | Buttons |
|---|---|---|
| Direct | "Starts directly." | Play |
| Without Steam | No line of its own; the launch path reads "Without Steam", and the reasons other than "needs Steam's software" stay in the list | Play |
| Dock, no build of Valve's client is supported, which is so today, and a program is known | On the iPhone's page the line for what is known of a protection (start-without-steam.md section 6), the decision's reasons, and the switch (below) | Play, which asks first |
| Dock, no build of Valve's client is supported, and no program is known | What to do about it (below), and the decision's reasons | None |
| Dock, and something else is missing | The refusal of [dock-host.md](dock-host.md) section 6, and the decision's reasons | For missing packages Download with their size; while they download, their progress and Cancel |
| Dock, and nothing is missing | "Starts with Steam's own software.", and the decision's reasons | Play |
| Not classified | "Not classified yet.", and the reasons other than "not classified" itself, such as a folder that could not be read or a device entry from another version | Check again, which calls `ClassifyAsync` |
| A scan of the title waits or runs, a scan newer than the entries the page read has ended, or the page was shown again and reads its entries (any of the three above) | "Checking the game's files.", and no reasons, because the scan may change them | Play or Check again stay where they are, disabled |
| The entries could not be read | "The game's classification on this device could not be read." No decision from older entries is kept | Check again, which scans and reads the entries again |
| Update pending | Nothing in this place: M7.1's line "An update is needed before this game can start." and its Update button speak | None |
| Not installed | Nothing in this place: the install controls of M7.1 speak | None |

**Why a title does not start.** Where no build of Valve's client is supported and no program is known, the line asks the player to choose one below, where the scan of this run listed a program, and otherwise says that Paneport does not know which starts the game (`StartLineOf`). A title with a program is offered the start without Steam, whatever is in the way (below). A head that starts no games offers nothing, and there the line stays "This game needs Steam's own software to run, and this version of Paneport does not support it yet.". A 32-bit game without a program keeps the line of a 32-bit game.

Before the page says why a title does not start, or offers the switch or the row of programs, it has the files checked once, if this run of the app has not scanned them: an old stored result would otherwise keep a wrong line, for example when iOS ended the app between an update and its scan. The lines and the programs rest on what that scan saw. A 32-bit line rests on the stored architecture, which may be that of an earlier program; it stays where the new scan still finds 32 bits. The page shows "Checking the game's files." meanwhile.

**The start without Steam** (S8.6.5 and S8.6.6; [start-without-steam.md](start-without-steam.md) section 6, which holds the table and the words). The page offers it where the head starts games, `OffersWithoutSteam` is true and the files are not being checked, and either the choice is on or no build of Valve's client can start the title. A 32-bit title, which no build takes, is offered it like the others. The offer is `SteamTitleDetailsViewModel.WithoutSteam`: whether the choice is on, whether the list holds the title, whether the launch flow is free, and what is known of a protection. The question before the choice starts with a sentence about a protection that was found or could not be ruled out.

**The row of programs** is `SteamTitleDetailsViewModel.ProgramsOffer`: the programs that the latest scan listed and the one that would start. It is there when a program may be chosen (start-without-steam.md section 6). Choosing calls `ChooseProgramAsync`, which takes only a listed program, saves it (`CompatDatabase.ChooseProgramAsync`) and has the files checked again. A choice that cannot be saved puts "The settings could not be saved." under the button, and nothing is checked.

- The switch shows while the choice is on, or while the list holds the title, so that a choice can always be taken back while the offer stands. It is not shown while a start of the title is checked, prepares or runs.
- Turning it on asks first, from Play or from the switch, and only the yes saves (`CompatDatabase.ChooseWithoutSteamAsync`). A yes after Play also starts the title, if the page is still shown and the flow is free. Turning it off asks nothing.
- A choice that cannot be saved puts "The settings could not be saved." under the button, and nothing starts. The log gets the type of the error only.
- With a build of Valve's client the page offers no new choice. It keeps the switch only while the choice is on. The second way of [start-without-steam.md](start-without-steam.md) section 9 beside a start through Steam is not built.
- Only the iPhone's page draws the offer. The model's own headline stays that of the Dock path, and the Avalonia page, whose desktop head starts no games, shows it as before.

Each reason is its own item in a list. The "Launch path" row of the facts follows the decision (Direct, Dock, Not classified yet) and is hidden for a title that is not installed or waits for an update.

**What the head offers.** `SteamLibraryServices` carries the classifier as `ISteamClassification` and the game services; the iOS head sets both. A failure to make the classifier leaves both Steam parts out and the app running, and sets `ClassificationFailed`, so that the page says "Paneport could not start its check of Steam games, so it does not start them. Close Paneport and open it again." in place of the desktop's line. The desktop sets neither: a title that is not classified, or one that a reviewed entry makes Direct, adds "This version of Paneport does not classify Steam games, so it does not start them." and shows no button. A head that classifies but starts no games adds "This version of Paneport does not start games." to a Direct title. Without a compatibility database the page keeps M7.1's line that this version cannot start Steam games.

**The launch flow on the page.**
- Play is enabled while no scan of the title runs and the launch flow is free. It calls `GameSessionController.LaunchAsync` with the title's ID.
- While the flow works on this title (Checking to Stopping), the flow's message is the headline in place of the decision's, and Remove and Update are neither offered nor carried out: a launch needs the files. An open removal question closes.
- After the flow ends, its outcome shows only while the decision is the one that Play was tapped under; once the decision changes, that outcome never shows again. A refusal or failure puts "The game did not start." as the headline and the flow's lines beneath it, without lines that the page already lists as reasons. A wait for JIT puts the flow's message as the headline, and "Set up JIT" shows when the page can open the JIT setup page, which it can from the Library and from Downloads.
- For a Direct title the page also says that a game already ran in this run, or that the runtime is unavailable.

**Check again** clears only an answer of an earlier check, not one of a removal or an install, says "The game's files were not found." when the scan finds no install, and is cancelled when the page is left.

The texts are English, as on M7.1's pages. A headless UI test shows that a Dock title has no Play button.

## 12. Tests

| What | Where |
|---|---|
| Scan markers: `steam_api64.dll` in a nested folder, imports of `STEAM_API.DLL` through the import and the delay-load table, a shipped `steam_appid.txt`, an unparseable program file, a program file of another name, no main program, a clean folder | `tests/Paneport.Core.Tests/Classification/SteamFolderScanTests.cs` |
| The scan changes nothing: names, sizes, SHA-256 hashes and timestamps of every file before and after | The same |
| SteamStub follows the entry's main program and is not ruled out without one | `SteamStubReuseTests.cs` |
| The device file: fields written and kept, slug, `ceg` `unknown`, a folder that cannot be listed removes the computed members, a rejected file is kept and its result is not stored | `SteamTitleClassifierTests.cs` |
| An unreadable file counts as `steamApi` true and the walk goes on | `SteamFolderScanTests.cs` |
| A link to a folder outside the install folder (with a `steam_api64.dll`) and a link to a file are not followed, give `LinkNotFollowed`, and nothing outside changes; skipped where the system does not let the test create links | The same |
| An archive costs exactly its first 64 bytes of reads | The same |
| `Dispose` while a scan runs: the scan ends without an `ObjectDisposedException`, no retry runs; a title removed during the scan stores nothing | `SteamTitleClassifierTests.cs` |
| One app manifest is read, a bad one of another app is neither read nor logged, a bad one of the title is logged once per run | `AppManifestInstallsTests.cs` |
| The `installdir` check and the build ID of an install | `AppManifestInstallsTests.cs` |
| The cost log line; a throwing `Classified` handler; a cancelled scan stores nothing; joined and skipped requests | `SteamTitleClassifierTests.cs` |
| The launch source: not installed, update pending, a failed scan, a manifest that vanishes or an update that becomes known during the scan | `SteamLaunchSourceTests.cs` |
| A start without Steam: the offer, the verdict and what is told of a protection over every combination; the hold, the fresh scan, the list and the comparison; the launch flow's refusals, hold, log line and the sentence after an early end; and the whole way over the real parts | `SteamLaunchDecisionTests.cs`, `SteamLaunchSourceTests.cs`, `WithoutSteamLaunchTests.cs`, `SteamGuaranteeTests.cs`, `SteamFlowTests.cs` |
| When the scan runs: install, update, start, launch, the run's record of content, the retry after a minute and its limit of three | `SteamTitleClassifierTests.cs` |
| `LaunchRefusal` lines of a Steam title and of a decision (section 8) | `SteamLaunchDecisionTests.cs` |
| The title page of a title that may be tried without Steam: each row of the table of start-without-steam.md section 6, the question, a choice that cannot be saved, a double tap, the page left while asking, a list that loses the title, an update; the start from the shelf | `SteamTitlePageTests.WithoutSteam.cs`, `ShelfStartTests.cs` |
| The program that the player chooses: stored and taken back, listed by the scan, gone from the folder, started without arguments, and the row of the page | `CompatDatabaseTests.cs`, `SteamTitleClassifierTests.cs`, `DirectLaunchRequestTests.cs`, `SteamTitlePageTests.Programs.cs` |
| The session record's `gameBuild` is the Steam build ID | `DirectLaunchRequestTests.cs`, `GameSessionControllerTests.cs` |
| The decision table of section 8, every combination of markers, reviewed `ceg`, entry presence, device overrides and pending update; the order of the page's lines | `SteamLaunchDecisionTests.cs` |
| `ceg` and the program from Steam's facts, the order of the layers, facts that do not count | `SteamFactsLayerTests.cs` |
| The update that adds `steam_api.dll` | The same |
| The request: program, working directory and arguments; no Steam variable; no new file in the install folder | `DirectLaunchRequestTests.cs` |
| The working directory table (section 10) | `GameSessionConfigTests.cs` |
| The launch flow of a Steam title with a fake host: refused on Dock, started on Direct | `GameSessionControllerTests.cs` |
| No `steam_appid.txt`, no Steam variable, no replaced `steam_api` library, no written file, over a whole launch | `SteamGuaranteeTests.cs` |
| The title page without a launch flow: the texts of each verdict, Check again, the `Classified` event, a head without a classifier | `SteamTitleLaunchTests.cs` |
| The title page with a real launch flow over fakes: Play only for Direct and an idle flow, disabled during a scan or a launch; moves out of Direct (a failed scan, Dock, an update, a download); refusals and JIT; Remove and Update locked during a launch; entries read again when shown, or unreadable; `IsScanning` | `SteamTitleLaunchFlowTests.cs` |
| A Dock title shows no Play button, one item per reason; Play and Check again at touch size; the desktop case; Play stays in place, disabled, during a launch | `tests/Paneport.UI.Tests/SteamTitleLaunchPageTests.cs`, `SteamTitleLaunchFlowPageTests.cs` |
| `IsScanning` and `ScanningChanged` around a scan, and before `Classified` | `SteamTitleClassifierTests.cs` |
| The parts joined as the iOS head joins them, with the real library manager, classifier, launch source, launch flow and title page over a fake Steam and a fake host (`SteamFlow.cs`, `SteamFlowRun.cs`): from the sync to the launch request, a pending update, an update that adds the Steam API, a restart during a download, restarts between an update and its scan and after a new review, and a removal with a new install | `SteamFlowTests.cs` |
| The same parts under the real pages: install, update and Play by touch | `tests/Paneport.UI.Tests/SteamFlowPageTests.cs` |

The synthetic folders come from `SyntheticFolder` in `tools/Shared/SyntheticImage.cs`, which gains the kinds `steam-api-nested`, `steam-api-delay-upper`, `odd-program-name` and `unparseable-program`, and a builder of a Steam install with its app manifest for the classifier's tests.

## 13. Sources

- [C-0004](../contracts/C-0004-architecture-and-layout.md) sections 1 and 4, [C-0005](../contracts/C-0005-native-host-interface.md) section 2, [C-0007](../contracts/C-0007-steam-integration.md) sections 1, 4, 5 and 8, [C-0008](../contracts/C-0008-compatibility-database.md) sections 1, 2 and 5, [C-0011](../contracts/C-0011-testing-review-quality.md) section 1.
- Microsoft, *PE Format* (the import, delay-load import and bound import directories): <https://learn.microsoft.com/en-us/windows/win32/debug/pe-format>, as the author knows it; the page was not fetched in this stage.
- [steam_launch_single_process.md](../research/steam_launch_single_process.md) Key Question 6: the signals that only read files, and that the reported SteamStub section name is unverified.
- [steam_integration.md](../research/steam_integration.md) Key Question 3: how `steam_api` finds the client, and that `steam_appid.txt` and environment variables change its checks, which is why the app never creates or sets either.
