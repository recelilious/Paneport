# Library and Downloads

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-13T03:30Z |

Back to the [design index](README.md).

This document describes the library manager of C-0007 sections 2 and 4 as stage M7.1 builds it (see the [L7 brief](stages/L7-steam-library.md#m71-sign-in-library-and-downloads)): how the list of owned titles is made, the install states, the free-space check, the download queue, the resume state on disk, how chunks are checked and files assembled, updates, removal, the app manifest, the background task, sign-out and privacy. The connection to Steam and the sign-in are in [steam-service.md](steam-service.md). Where this document and a contract differ, the [contracts](../contracts/README.md) win.

## 1. Scope and state

| Part | Stage | State |
|---|---|---|
| Library sync | S7.1.1 | Done |
| Queue, free-space check, resume state | S7.1.2 | Done |
| Chunk writer and file assembly | S7.1.3 | Done |
| Background task | S7.1.4 | Done; not yet verified on device |
| App manifest | S7.1.5 | Done |
| Updates | S7.1.6 | Done |
| Sign-in pages | S7.1.7 | Done |
| Library, title details and downloads pages | S7.1.8 | Done |
| Token store and sign-out; the app heads | S7.1.9 | Done |

Out of scope: classification and launch of Steam titles (M7.2), the Dock host (M8.2), and what C-0007 section 7 leaves for later. A choice of DLC, beta branches and a check of installed files on demand are not built either.

**How the code was written.** Against SteamKit2's public API and documentation, the public documents of section 18 and this design. DepotDownloader's source was not opened (C-0007 section 2). What the research notes say about it was used only as observable behavior, never as an outline.

## 2. Components

| Where | What |
|---|---|
| `Paneport.Core/Steam` | `ISteamLibrarySource`, the owned apps and an app's content; `SteamOwnedApp` and `SteamAppDepot` |
| `Paneport.Core/Downloads` | `IDepotContentSource`, manifests and chunks; the manifest types and `ChunkVerifier`, which M2.3 kept in Paneport.Steam; the install plan, the staging folder with its journal, the chunk writer, the download run, the queue, and the background task's interface |
| `Paneport.Core/Library` | `SteamLibrary`, the library manager; the depot choice; the app manifest's writer and reader; the store of installed titles; the cache of the library list; `TitleLibrary`, which lists imported and Steam titles together; `WifiOnlyDownloads`, the switch that keeps downloads to Wi-Fi |
| `Paneport.Steam` | `SteamLibrarySource` and `DepotContentSource` on the ports of [steam-service.md](steam-service.md) section 3 |
| `Paneport.iOS` | `ContinuedTaskScheduler` and `ContinuedProcessingTaskHandle` over `BGTaskScheduler` and `BGContinuedProcessingTask`, the free space, the keychain; `ContinuedDownloadTask`, `GameDownloadHold` and `SteamAppLifecycle` in Paneport.Core hold what they decide |
| `Paneport.Desktop` | The same flows on Windows, over a folder that the user chooses |

Paneport.Core holds everything that decides something, so the tests run it against a fake source and a fake content server. Paneport.Steam only translates.

```mermaid
flowchart LR
  UI["Pages"] --> Library["SteamLibrary"]
  Library --> Queue["DownloadQueue"]
  Queue --> Run["DownloadRun"]
  Run --> Staging["Staging folder<br>and journal"]
  Library --> Source["ISteamLibrarySource"]
  Run --> Content["IDepotContentSource"]
  Source --> Steam["Paneport.Steam"]
  Content --> Steam
  Queue --> Background["IBackgroundDownloadTask"]
```

## 3. Library sync

**From licenses to titles.** Steam sends the account's licenses after each logon and again when they change.

1. A license counts unless another account owns it or its flags say that it is borrowed (family sharing, C-0007 section 7), expired, cancelled, pending, refunded or not activated. The flag `RegionRestrictionExpired` is none of these: it says that a restriction to a region has ended, and the license stands. On the first real account that this was tried with, nearly every license carried it, and a rule that took it for an ended license hid almost the whole library (S7.0.1).
2. The packages of these licenses give app IDs and depot IDs, from PICS product information, asked for in batches of at most 100, each with the license's access token where it has one.
3. The apps of these packages give their name, type, install folder, build and depots, again in batches with access tokens. Each batch is read and dropped before the next one, so that an account with thousands of apps does not hold all of Steam's key-value trees at once.
4. An app is in the library when at least one of its depots holds Windows content and one of the account's packages holds that depot. A depot holds Windows content as [steam-service.md](steam-service.md) section 6 says: its `oslist` names `windows`, or it has none and the app's own `oslist` names `windows` or is missing.

**Types.** The source lists every such app with its type, as C-0007 section 4 says. The Library page shows games, demos, betas and applications, and offers "Everything" for the rest, such as tools. An app of an unknown type shows.

**When.** After each logon, when the licenses change during it, and when the user asks. The list that Steam sends right after a logon is no change: the logon's own sync waits for it. One sync runs at a time, and a request during a sync makes it run once more. A sign-out or another account's logon closes the gate (section 15), and a request does nothing until the next logon.

**The marks of CEG and the launch options.** With each app, the source also gives what a start without Steam has to know (C-0007 section 5, [steam-service.md](steam-service.md) section 6): whether the information holds a key that marks CEG, and the launch options. They reach `facts.json` with a download (section 6), from which the app takes CEG and the program of a game without a reviewed entry ([compat-db.md](compat-db.md) section 4). The list's cache holds none of them. Each read of the list writes at most three lines to the log: how many apps came whole, with a missing token and without a `config` section, how many leave exactly one program by the rules of C-0008 section 5 and how many none, by the reason, how many have each key, and the words and names that Steam uses in its launch options, each with its count. The lines hold no name, app ID, path, argument or description: a word of Steam's is written only when it has at most 24 characters of `a` to `z`, `0` to `9`, `_` and `,`, and anything else counts as `other`. An app of the cache has none of these facts.

**The cache.** The list is kept in `Library/Caches/Paneport/steam-library.json`, so that the page has content before the connection stands and without one. It holds app IDs, names, types, sizes, manifest IDs and the names of the covers' files (section 17), and no account name or Steam ID. iOS may purge it, and sign-out deletes it. A file that cannot be read counts as missing.

**Problems.** An app whose information Steam does not return is left out and counted in the log. The page does not show that count, because it holds IDs that never were games. So that a missing game can be explained, the log also says, as numbers only, how many licenses count and which flags the account's own carry, how many of the packages Steam described, and how many owned apps have no Windows depot or none that a package holds. A read in which Steam left packages out is not kept, and the next sync asks for them again. Information that Steam gives as an address is fetched from it ([steam-service.md](steam-service.md) section 11). Where that fails, the rest of the list applies, and the app stays in the list and in the cache as an earlier sync read it. An app that no earlier sync read is missing until a later one reads it. After its "Updated" text, the Library page says how many apps this concerns: "Steam's information for 2 apps could not be fetched, so games may be missing or out of date." It says apps, because nothing tells what an app is while its information is missing. An installed title of these keeps its update flag, since the older entry can be older than the installed files. The next sync asks again. A sync that fails keeps the last list, and the page says that it may be old.

**The compatibility entry.** A title's rating and launch path come from `CompatDatabase` ([compat-db.md](compat-db.md)). When the device runs another program than the reviewed one, the title's page says that the rating belongs to another program, as the page of a local title does.

## 4. Which depots are installed

The choice is a pure function of the app's depots, the account's depots and the language:

| Depot | Installed |
|---|---|
| Without a public manifest, or not in the account's packages | No |
| Without Windows content | No |
| For 64-bit systems (`osarch` 64) | Yes |
| For 32-bit systems (`osarch` 32) | Only when the app has no depot for 64-bit systems |
| With a language | Only the user's language, or English when no depot has the user's language |
| Of a DLC (`dlcappid`) | No; a choice of DLC is out of scope |
| A low-violence variant | No |
| Shared redistributables (`sharedinstall`) | No. They hold installers of Microsoft's runtimes; the prefix has Wine's own libraries first (plan section 7.5) |
| Taken from another app (`depotfromapp`) without `sharedinstall` | Yes, with the manifest from that app's information |

The language follows the title's effective `play.locale`, or where no layer names one the automatic language, which follows the phone ([compat-db.md](compat-db.md) section 4), with Steam's name for it, such as `schinese` for `zh-CN`. The install remembers it, so that an update does not change it, and neither does a phone that now has another language. An app that has depots for some languages and none for the wanted one is taken with its English depots, whether the language was chosen or is the phone's, and the install then remembers English. An app without an install folder name, or without any depot to install, cannot be installed, and its page says so.

**Depot order.** Files of a depot further down in the app's list replace files of the same path of an earlier one. Whether Valve's client resolves such a conflict the same way is to be confirmed in M8.2; conflicts are rare.

## 5. Install states

`InstallStatus` has the seven states of the brief:

| State | Meaning | Kept in |
|---|---|---|
| Not installed | No app manifest and no download | Nothing |
| Queued | Waits for its turn | The download's folder |
| Downloading | The active download, with its progress | The download's folder |
| Paused | Stopped by the user or by iOS, with its resume state | The download's folder |
| Failed | Stopped by an error that a retry alone does not cure, with a message | The download's folder |
| Installed | The app manifest says that the files are complete | The app manifest |
| Update pending | Installed, and Steam has other manifests than the installed ones | The app manifest's state flags |

A title that updates shows the download's state, and its update stays pending until the end: `SteamLibrary.IsUpdatePending` is true from the moment the update is known until it has finished, also after a restart without a connection. M7.2's launch decision reads it (C-0007 section 4).

## 6. The layout on disk

```text
library/
  steamapps/
    appmanifest_<appid>.acf         written last
    common/<installdir>/            the game's files
  .paneport/
    steam-<appid>/<depot>-<manifest>.manifest   the installed manifests
    steam-<appid>/facts.json        what Steam said of the installed build
    kept/steam-<appid>/<n>/         files that were found in a title's place and are not Paneport's
    removing/steam-<appid>          the mark of a removal that has begun
downloads/
  steam-<appid>/
    download.json                   what is downloaded, and the state
    chunks.journal                  the chunks that are written
    <depot>-<manifest>.manifest     the manifests of the download
    files/                          the files under assembly
```

- `library/` has the layout of a Steam library folder, so that Valve's client can be pointed at it (M8.2). Imported titles keep their folders `library/local-<slug>` beside it.
- The installed manifests are kept because an update needs to know what each installed chunk and file was. Their format is our own (section 8). They describe installed game files, are left out of backups and go when the title goes, so this document counts them among the "installed game files and Steam app manifests" that C-0004 section 4 gives `library/`.
- `facts.json` holds what Steam said of the installed build, and no conclusion from it: for each depot whether a file of its manifest has the flag `CustomExecutable`, the three keys that mark CEG, each as found, not found or not read, the launch options with every part and condition, the spelling on the disk of each program and working folder that an option names and a manifest holds, and the manifests that all this belongs to. It has a version number of its own and is written in one step. It counts only while exactly the manifests that it names lie beside it: a missing, damaged, too large or newer file, and one that belongs to other manifests, mean that there are no facts. A commit of a download that has nothing of what Steam said deletes the file of the older manifests.
- `library/` and `downloads/` are on one volume, so a finished file moves and is never copied, and an install needs its size only once.
- Both folders are excluded from backup. The mark is renewed after each install, update and removal (C-0004 section 4).

**The install folder's name** comes from Steam's `installdir`. It must be one plain folder name by the rules of section 9; otherwise the title cannot be installed. When the folder belongs to another installed title, the install is refused and says so. A folder that the title's removal mark names (section 15) is the rest of that removal, and an install replaces it. Any other folder or file in the way may be the user's and is never deleted: it is moved to `kept/steam-<appid>/<n>/`, where `n` is the first free number from 1, and the log says so without a path. Each `<n>/` is laid out like the title's folder: what is moved keeps its path below that folder, and the title's folder itself, when it is what is moved aside, becomes `<n>/`. A plain file or a link that stands where the title's folder should be keeps its name inside `<n>/`. Removing the title deletes its kept files too; cancelling an install does not (section 12).

## 7. Free space

A download starts only when

> free space ≥ bytes still to write + **2 GiB**

- The bytes still to write are the install size without the chunks that the journal holds already. For an update they are the sizes of the files that change, since each is assembled anew beside the installed one.
- **Why a fixed 2 GiB.** Files are assembled in place and moved, so the download itself needs no extra share of the install size. The margin is for what comes next: the prefix and the shader cache that the game writes, and room for iOS itself, which deletes caches and slows down when storage runs short. These do not grow with the size of the game. The file-backed memory tier, once it is turned on, writes to the same volume and refuses a commit that would leave less than 1 GiB free ([memory.md](memory.md) section 9), so the margin leaves it 1 GiB. recelilious accepted the number on 2026-12-13. It is one constant in the code.
- The page shows both numbers, the space needed with the margin and the free space. A refused download creates no game file and no journal; its manifests and `download.json` are saved by then.
- The check runs at the start, at each resume and between titles of the queue. It comes before the first game file of the download is created and counts the chunks of the journal only. It runs again when the read-back drops chunks, because the journal may have claimed chunks whose files were gone. Running out of space during a download stops it as failed, with the state kept, and Resume checks again.
- When the system gives no free space, the download starts, as an import does.

## 8. The resume state

**`download.json`** holds a format version, the app ID, the name, the install folder's name, the build, the language, the depots with their manifest IDs and sizes, whether it is an install or an update, what Steam said for `facts.json` (section 6), for each depot whether a file of its manifest has the flag `CustomExecutable`, whether the user started it, when it was put into the queue, its place in the queue, its state, its phase, `downloading` or `committing`, and the progress at the last stop, which is only shown. It is replaced in one step through a temporary file. A file of a build that did not write the start time still reads, and the download then has no time. So does one without what Steam said: a download that such a build began gets no `facts.json`. A build that does not know a member skips it. A record that cannot be read at all, for example because a later build wrote a value that this one does not know, keeps its folder. The queue shows it as a failed download, an update where the title is installed, under the installed title's name, else the one that the file still gives, else "Steam app" and the app ID. Nothing runs on that record. Resume, like an install or an update from the title's page, asks Steam for the title anew, writes a new record and goes on from the journal; where the installed version is Steam's current one, it deletes the folder instead. Cancel and a removal of the title delete the folder.

**How long a download took.** When a download ends, the queue keeps its start and its end for the rest of the run (`SteamTitle.LastDownload`), pauses and restarts of the app included, and the record of a session in the same run holds them ([session-flow.md](session-flow.md) section 8). `download.json` goes with the download's folder, so a later run does not know them. A clock that was set back past the start gives no time.

**The plan.** From the manifests, `InstallPlan` makes the list of files and the list of distinct chunks in a fixed order. A chunk that occurs in several places is fetched once and written to all of them. The same manifests always give the same plan, so a chunk is named by its index.

**`chunks.journal`** is a file that only grows: a header with the plan's fingerprint, then one record of eight bytes per written chunk, its index and a check value. The order is always

1. fetch the chunk and check it (section 10),
2. write it to every place it belongs to,
3. append its record.

A stop between 2 and 3 makes only that chunk be fetched again. A torn or wrong record ends the reading, and the rest of the journal is cut off. A journal whose fingerprint is not the plan's is dropped with its files.

**Power loss.** A record can reach storage before the chunk's bytes do. Therefore nothing trusts the journal alone: before anything moves to the library, every file is read back and each of its chunks is hashed again. A chunk that does not match is taken out of the journal and fetched again. Before the phase `committing` is saved, the staged files and the journal are flushed to storage once, so that the read-back does not rest on the cache alone. This covers the content of the files and of the journal. It does not cover the entries of the folders, and a power loss during the commit itself is met by the commit being repeatable (section 10), not by the flush. Every manifest of the download is also read and checked once more just before that, and one that is damaged is fetched again.

**Manifests** are kept in a binary format of our own with a version, the depot and manifest IDs, the files and the chunks, and the SHA-256 of all that at the end. A file that fails its check is fetched again from Steam. The format does not hold the flag `CustomExecutable`, so `download.json` notes it when a manifest arrives from Steam. A manifest that lies on the disk without a noted answer is fetched again before anything is planned, so that it never counts as one without the flag.

## 9. Paths

A manifest's paths come from outside, so they are checked before anything is created. A path is split at `\` and `/`, and the whole download is refused when a path is empty, starts at a root or a drive, or has a part that is empty, is `.` or `..`, has a control character or one of `<>:"|?*`, ends with a dot or a space, or has more than 255 bytes in UTF-8. A path is refused too when it, with the longer of the two roots that its file is created under (the staging folder and the title's folder) and a separator, would have more than 1000 bytes in UTF-8, since iOS opens no path of 1024 bytes or more.

**Letter case.** Windows treats `Data\a.bin` and `data\b.bin` as one folder, and the file system of iOS does not. The first spelling of each folder that the plan meets is used for all. An update first takes the spellings of the installed files. Two files whose paths differ only in case are one file (section 4).

**Unicode form.** APFS keeps names that differ only in Unicode form, such as an accented letter in one character and in two, as one name, and NTFS holds both. The plan folds every name to form C for its table, so two such names are one path like two that differ only in case, and the first spelling is used. A name that cannot be normalized, such as a lone surrogate, is refused.

**Links** are not created, and their number is logged. Windows depots are not expected to have any.

## 10. Chunks and files

**Verification.** Paneport.Steam decrypts and decompresses a chunk with SteamKit2, which checks its length and Adler-32 checksum. `ChunkVerifier` in Paneport.Core then compares the length and the SHA-1 hash with the manifest's entry (C-0007 section 4). Only a chunk that passes is written.

**Fetching.** Six chunks of one title at a time. A chunk has about 1 MiB, and a worker may hold up to three copies of it at once (as sent, decrypted and unpacked), so the buffers stay near 18 MiB for chunks of that size. The plan refuses a chunk of more than 4 MiB, a compressed length of more than 4 MiB and 64 KiB, and a compressed length of zero for a chunk that is not empty, so that no manifest can ask for more; for chunks at that limit the six workers hold up to about 75 MiB. One title downloads at a time.

| What goes wrong | What happens |
|---|---|
| A chunk that does not match | Fetched again, at most three times in all. Then the download fails with "Steam's servers sent damaged data", and nothing reaches the library. |
| A server that fails (a status of 5xx or a timeout) | The next server, at most four for one attempt; then a wait of 1, 2, 4 and 8 seconds between attempts. After five attempts the download waits for the connection. |
| No connection to Steam | The download waits and goes on when the session is logged on again, or after 30 seconds when the session stands. It stays in the state Downloading and says what it waits for (section 12). |
| Steam grants no depot key or request code | The download fails: the account has no access to the content. |
| A chunk or a manifest that every server refuses (404, or 401 and 403 once the token and the code were asked for again) | The same rounds of attempts, with the wait of 30 seconds between rounds while the session is logged on. After three rounds in a row the download fails with "Steam's servers no longer have this content. Cancel the download and install the game again." |
| A request code or a server token that a server refuses | Asked for again, once for each request. |
| A disk error | The download fails, with "not enough space" when the free space says so. |

Every message is in plain words and names no path, key or code.

**Assembly.** A file under `files/` gets its chunks at their offsets. A manifest whose chunks overlap, leave a gap or pass the end of their file is refused. Every chunk of the plan must be written and checked before the commit starts: a chunk that is missing counts as one that does not match, and workers that end without finishing their chunks and without a cancellation fail the download. When that is so and every file has been read back (section 8), the commit starts.

**Commit of an install.**

1. `download.json` gets the phase `committing`.
2. The tree `files/` moves to `library/steamapps/common/<installdir>` in one step.
3. The manifests move to `library/.paneport/`.
4. `facts.json` is written beside them, in one step (section 6). A download without what Steam said deletes an older one instead.
5. The app manifest is written, in one step.
6. The download's folder is deleted.

A start of the app that finds the phase `committing` finishes these steps; each can run again. A title counts as installed only after step 5.

## 11. Updates

After each sync, the manifest IDs of every installed title are compared with the app's current ones. Where they differ, the app manifest's flags say that an update is needed.

- **What is fetched.** The plan of an update holds only the files whose content changed or that are new. Each is assembled anew in the download's folder. A chunk that the installed files have is copied from there after its hash was checked, and everything else is fetched.
- **Files of the user.** A file that the manifest marks as user configuration is not replaced when it exists. A file that exists, whose content is the same in both versions and that is no program file (`.exe`, `.dll`, `.sys`) is left alone whatever its size, because a game may have written its progress over it. A missing one is written again, and so is, with another size, a program file or a `steam_appid.txt`, which the check before a start without Steam compares ([start-without-steam.md](start-without-steam.md)). Files that no manifest names, such as saves in the game's folder, are never touched.
- **A file that was changed since it was installed.** A game may write its progress over a small file that it came with, which the new version changes or no longer has. Before the commit replaces or deletes a file that the old manifests name, it compares the file with them. This is done for a file that the manifest gives as at most 1 MiB (the limit of the export of the saves, C-0004 section 4), whatever size it has on the disk by then, that is no program file by its name or its content and is not named `steam_appid.txt`. A differing file that the new version no longer has stays where it is and counts as the player's own from then on. One that the new version changes is moved to `kept/steam-<appid>/<n>/` with its path below the title's folder, as in section 6, and the new file takes its place. The update does not overwrite it there, but no page shows `kept/` yet. The export of the saves takes from it ([save-export.md](save-export.md) section 9.2), and removing the title deletes it. A file that the manifest gives as larger is not protected: it is replaced or deleted with what was written into it, and so is a file that cannot be read.
- **Commit.** First the files that only the old manifests name are deleted (a changed one stays, as above), so that a path that changes from a file to a folder or back is free; then the changed files replace the installed ones one by one; then the folders that the new version no longer has are removed when they are empty; then the manifests, `facts.json` and the app manifest are replaced. A folder where the new version has a file is removed when only empty folders are left in it. When a file is left in it, or a file stands where the new version has a folder, it is not Paneport's and is moved aside as in section 6. So is a file that stands where the new version adds one and that no old manifest names, unless it holds the same bytes as the new file. When the old manifests are missing or damaged, nothing tells such a file, or a changed one, from one of Paneport's: no file is deleted then, and the new files replace what has their names. A stop in between is finished at the next start, and the update stays pending until then.
- **A newer build during a download.** A download keeps the manifests that it started with, and an update follows when Steam has newer ones by then. What Steam said when the download was asked for replaces the older facts of the last sync. Only when a manifest cannot be had at the start, because Steam no longer gives it, does the download take the current ones instead, with what Steam says with them; it does so once for each run, also when the manifests of other depots were had already; a question that Steam did not answer does not count, and is asked again after the wait. When the current ones are the same as before, the download ends if Steam grants no access to the manifest, ends as the table of section 10 says if every server refuses it, and waits as there if the servers fail. No chunk is written before all manifests are saved, so nothing is lost by that. The one exception is a download that a build without the noted answers of section 8 began and may have written chunks for: all its manifests are asked for again, and when Steam no longer gives one, the current ones are taken and the staged files start anew, or the download ends as above. A saved manifest that is found damaged before the commit is fetched again by the same rules, but never replaced by another one.

**Who starts an update.** Paneport checks by itself and marks the title; the user starts the download. Nothing downloads without a tap, because the phone may be on a mobile connection. recelilious decided this on 2026-12-13. Since S8.6.6 a download that was asked for keeps to Wi-Fi as well, until the player allows more (section 12). A tap that first has to lead to the sign-in counts for the download that it asked for, where the page says its size before the player signs in ([native-pages.md](native-pages.md) section 11). The queue can also hold downloads that the user did not start: they come after the user's, run only while the app is open (a commit that has begun excepted), and never begin a background task (C-0007 section 4).

## 12. The queue

- One title is active. The others wait in their order. A title can be moved to the front.
- **Pause** ends the running fetches, keeps what is written, and lets the next title start. **Resume** puts the title at the end of the queue. **Cancel** deletes the download's folder; a title that was updating stays installed with its update pending. A commit that has started cannot be cancelled. When the commit of an install failed after it had moved the files to the library, a cancel deletes that folder too, since it is Paneport's own: it is marked first as in section 15, so that the next start finishes what could not be deleted. Files that the install had moved to `kept/` stay. A request that cannot save the new state to disk fails and leaves memory and disk as they were. An install that was begun and is in its commit may finish in the background, also when the user did not start it, because the commit needs no network.
- **What a request needs.** An install or an update asks Steam what to download, so it needs a session that is logged on. A resume needs only a sign-in that is kept: it goes into the queue and waits there for the connection. The answer (`InstallAnswer`) says which of the two is missing (`SteamNeed`), the sign-in or the connection, and the pages act on that ([native-pages.md](native-pages.md) section 11). No page decides it by itself. While nobody has looked for a kept sign-in yet, the connection is what is missing.
- **What a waiting download says.** One that waits for the session or for Wi-Fi says what it lacks, and never the same for two things (`DownloadWait`). The queue alone decides that, and every page shows it. What only the player can bring, the pages offer there ([native-pages.md](native-pages.md) section 11).

  | The session, or the network | The download says |
  |---|---|
  | The app looks for a kept sign-in as it starts, or connects with it, also for another time | "Connecting to Steam" |
  | A sign-in is kept, and nothing connects any more: every try failed, Steam refused the logon without refusing the sign-in, another client took the session, or the player opened a new sign-in and left it | "Not connected to Steam" |
  | No sign-in is kept, as after Steam refused the one that was, or a sign-out is under way | "Sign in to Steam again" |
  | Logged on, but Steam's servers do not answer | "Waiting for Steam" |
  | The phone uses its cellular data, and downloads run on Wi-Fi only (below) | "Waiting for Wi-Fi" |

  Where two are missing, a sign-in is said first, because only the player can bring it, and then the Wi-Fi, because a connection comes with it. A queued download says so at once, and a running one when a fetch of it has to wait: what Steam granted it before still arrives. Where every try failed, the session connects by itself once the phone's network came back or became another one ([steam-service.md](steam-service.md) section 4), and the downloads go on without a tap. That holds for the cellular network too, where the player lets downloads use it. A commit needs nothing of Steam and never says it. While the queue is held, its reason is said instead. After a new sign-in with the same account all that waited go on by themselves. With another account than the last one of the run they are paused (section 15), and only the one whose button led to the sign-in goes on.
- **On Wi-Fi only** (S8.6.6). A game is large, and a download that had begun over Wi-Fi went on over the cellular network when the Wi-Fi was gone. recelilious asked for a switch on 2027-01-01, and decided that it is on until the player turns it off. It stands in the settings ([native-pages.md](native-pages.md) section 14). `WifiOnlyDownloads` joins it with what `NetworkWatch` says of the network, and tells the library when downloads wait (`ISteamLibrary.SetWaitsForWifi`), which the log says too.
  - **While they wait** nothing is fetched. What runs goes back into the queue with what it has written, and no other begins. What needs no network goes on: the read-back of a download that has everything, and every commit. So a player who leaves the house in that moment finds the game installed. Where the read-back finds something damaged, that waits too. So does a download that was stopped before its read-back was over, as it waits for the connection to Steam as well. With Wi-Fi, or when the switch is turned off, all go on by themselves.
  - **It is no hold.** A hold stops commits too, and the start of the library waits for those.
  - **What counts as cellular data** (`NetworkPathText.UsesCellularData`): a path that carries data, uses neither Wi-Fi nor a cable, and uses the cellular network, or is one that iOS calls expensive, as a VPN over the cellular network should be. Another phone's hotspot counts as the Wi-Fi or the cable that leads to it, except beside a VPN that hides it, because iOS calls a hotspot expensive too. Without a connection, or where iOS cannot be asked, nothing waits for Wi-Fi, and the state of the session is said.
  - **At the start** the setting is read before the library goes on with its downloads. Settings that cannot be read leave the switch on.
  - **What it does not cover:** the sign-in, the list of the titles and the covers, which are small, and the packages of the Dock's trial, which only a developer asks for. Between the loss of the Wi-Fi and iOS's word of it a few pieces can still come over the cellular network.

  Not yet verified on device: what iOS says of the path there, above all beside a VPN. Many players have one on, because StikDebug needs it for JIT.
- **Holds.** `HoldAsync(reason)` stops the active download and returns when it has stopped; the queue goes on when the last hold is released. Three parts use it:
  - a **game session**: downloads pause from the moment a launch prepares its prefix until the app is closed, because a game needs the memory and the cores. A launch that fails before its session releases the hold;
  - the **Dock host** of M8.2 (S8.2.6, C-0007 section 4): `DockSteamHandoff` takes the hold with the reason "A game is using Steam." before the Dock host signs in, and the session signs off while the saved sign-in stays ([steam-service.md](steam-service.md) section 4). The hold is released when the lease is disposed at the end of the game session, right after the resume has been started and not after the logon: the queue starts no download while the session is not logged on, and the logon lets it go on by itself. A sign-out by the user during the lease proceeds, and its gate stays closed. Not yet verified on device: Valve's client signing in beside Paneport.
  - an **export of the saves** (S8.5.30): held from before the list of the files is made until the export has ended, with the reason "Waiting until the saves are copied", so that no update ends under it ([save-export.md](save-export.md) section 4).
- **After a restart** the queue comes back from the folders in `downloads/`. Downloads that were active or queued go on by themselves once Steam is connected; paused and failed ones wait for the user.

## 13. In the background

`BGContinuedProcessingTask` (iOS 26) lets a download go on after the user leaves the app and shows it in a Live Activity (C-0007 section 4).

- **When.** When a download that the user started becomes active while the app is in the foreground, `BackgroundContinuation` asks for the task. It asks too when the app comes to the foreground while such a download runs without one. One task covers all downloads of the user that follow, and ends when none is left, or all wait for the user.
- **While the queue is held** (section 12) no task is asked for, and an open one ends, except that a commit that has begun keeps it to its end. A game counts on iOS suspending Paneport after Home (display-driver.md section 4), and an open task would keep it running. After the hold, the download that goes on asks for a new task, in the foreground.
- **A refusal.** The request has the strategy Fail: iOS either can run the task now or refuses it, so the Downloads page says the truth at once. After a refusal the download runs while the app is open, and the next download or return to the foreground asks again.
- **Progress** is reported at most once a second, and the title and percentage as text. The task gets the bytes written and the bytes read back before the commit (section 8), out of twice the size of each download, because iOS may end a task whose progress stands still; the percentage in the text counts the bytes written only. Where the read-back finds something damaged, its count starts over, and the task's progress steps back. The flush after it reports after each file, with the same numbers. While the download that it names waits for something (section 12), the text says that, because a number that stands still explains nothing.
- **While downloads wait for Wi-Fi** an open task stays, as it does while the connection is away, so that they go on when the Wi-Fi is back soon. When iOS ends the task, nothing is paused, because nothing runs: the downloads go on once Paneport is open and there is Wi-Fi.
- **Expiration.** iOS calls the expiration handler when it ends the task and when the user cancels it in the Live Activity, without saying which. The active download therefore becomes paused, with "iOS stopped the download in the background", and goes on after a tap on Resume. In the background no other download starts until the app is open again. In the foreground only the active download is paused: the next one goes on, but no new task is asked for until the user starts or resumes a download or the app comes to the foreground again. The fetches, the read-back, the check of the files and their flush to the disk (between two files) stop within **two seconds**: the fetches are cancelled at once, and only a chunk that is being written finishes. A commit that has begun is not cancelled and runs to its end, so the task may be finished while it goes on. The journal is right at every moment. `download.json` with the state paused and its reason is saved by the queue when the run has ended, which can come after the task was finished; when the process ends before that, the download comes back as queued at the next start and goes on by itself.
- **The way back.** While the task runs, iOS does not suspend the app, so its connection to Steam stays alive. When the task ran from the moment the app entered the background until it came back, and the session is still logged on, the return neither reconnects nor reads the library again (`ISteamLibrary.KeptRunning`, steam-service.md section 4).
- **Closing the app** in the app switcher ends it without notice. The next start resumes as section 12 says.
- **The code.** `ContinuedDownloadTask` (Paneport.Core) is the `IBackgroundDownloadTask` over the port `IContinuedTaskScheduler`; it ends a task that no one finished within two seconds of an expiration, and delivers an expiration that comes before `TryBegin` has returned right after it has, on a worker, so that `BackgroundContinuation` is never called back while it still makes the call. Each request has an object that names it, so that a late `Finish` or `Cancel` of an old request never touches a newer one. While the total is unknown it reports 0 of 1, since `NSProgress` needs a total above zero. `GameDownloadHold` takes the hold of section 12 from the launch phase Preparing and releases it at Idle, Refused, NeedsJit and Failed; at Ended it keeps it until the app is closed.
- **The identifier.** Apple wants a continued task's identifier to begin with the bundle identifier of the app that submits it, and to be covered by an entry of `BGTaskSchedulerPermittedIdentifiers` that ends with `.*` (`init(identifier:title:subtitle:)`, read on 2026-12-13). A sideloading tool changes the bundle identifier when it installs the app; AltStore appends to it. So `BackgroundTaskIdentifier` makes the identifier at run time, the installed app's bundle identifier and `.download`, and Info.plist has the entry `io.github.recelilious.paneport.*`, which covers the bundle identifier of D3 and any that begins with it. The identifier is checked against the entries first: when none covers it, because a tool replaced the bundle identifier instead of appending to it, the app registers nothing, downloads run only while the app is open, and the Downloads page says so. It is registered once, at launch, since a second registration ends the app. Whether iOS accepts the changed identifier with this entry is a device check of L7.

Nothing in this section is verified on a device yet.

## 14. The app manifest

`appmanifest_<appid>.acf` is a text file in Valve's key-value format: quoted names and values, sections in braces, `\\`, `\"`, `\n` and `\t` as escapes. One section `AppState` holds:

| Field | Value |
|---|---|
| `appid` | The app ID |
| `Universe` | `1`, the public one |
| `name` | The title's name |
| `StateFlags` | `4`, fully installed; `6` when an update is needed as well |
| `installdir` | The folder's name below `common/` |
| `LastUpdated` | The end of the install or update, in seconds since 1970 |
| `SizeOnDisk` | The size of the installed files in bytes |
| `buildid` | The public branch's build |
| `InstalledDepots` | One section per depot, with `manifest` and `size` |
| `UserConfig`, `MountedConfig` | `language` |

`LastOwner`, the owner's Steam ID, is left out, because it is personal data and nothing in this stage needs it. Whether Valve's client accepts the file without it, and the whole layout, is confirmed in M8.2; the writer is one class so that a correction stays small. The reader takes files with more fields, keeps none of them, and treats a file that it cannot read as missing. The tests also read our file with SteamKit2's own parser. No manifest of a real install is in the repository.

## 15. Removal, sign-out and privacy

**Removal** stops the title's download, writes the removal mark (a small file that holds the install folder's name, and after a cancelled install the word `keep` on a second line, which spares the files in `kept/`), and deletes the app manifest. From then on the title counts as not installed. Then the title's folder, the installed manifests with `facts.json`, everything in `kept/steam-<appid>/` and the mark go, and any download of the title. The page says that saves inside the game's folder go with it, kept files included, and that those in the Windows prefix stay. No title is removed while files are copied or saves exported ([file-manager.md](file-manager.md) section 3), and the native page offers to export the title's saves first ([save-export.md](save-export.md) section 9.4).

- When the app manifest cannot be deleted, the removal stops: the title stays installed, no file of the game is touched, and the mark is deleted again.
- When a later step fails, the mark stays and the removal reports it. A second removal of the title works from the mark, although the title is not installed, and so does the next start, which finishes marked removals beside its other work without waiting for them. A title that is being installed again is left alone there, because its commit replaces the folder that the mark names. A mark of a title that has an app manifest, a mark that does not name one plain folder, and a mark that names the folder of another installed title are only deleted, and no folder is touched. A successful install of the title deletes a mark that is left.

**Sign-out** (C-0007 section 3) first closes a gate: until the next logon no sync and no download starts, and none is queued or resumed (the page is told that Paneport is signed out). An install that was asked for before is refused as well, also when the next logon came meanwhile. A request that comes with the next logon, as from the page on which the player has just signed in, is not refused: it waits until the gate is open, which can take a moment while the list of another account is forgotten. Then, in this order: the list is forgotten, and the published state says so at once, so that no page can ask again for what the next steps delete; every download stops, which never waits for a commit that has begun, since that finishes alone; the steps that other parts registered run, which is where the deletion of the cached state of Valve's client in every prefix runs (built by S8.2.5, [dock-host.md](dock-host.md) section 1), and that of the covers (section 17); the cache of the library list is deleted, so that a sign-out that the app's end cuts short leaves no list behind the deleted sign-in; the token is deleted and the session signed off, also when the delete failed; the sync is cancelled and the list forgotten once more, and last the cache is deleted again. A sign-out that could not delete the saved sign-in or the cache has done everything else, and says so ("Sign out again"). When the session is still logged on afterwards, the gate opens again at once.

**Another account.** When a logon with another account than the last one of the run begins, the session says so before anything of it is used. That closes the gate too, so nothing in the queue begins with the new account. The downloads pause with the signed-out note, the list and its cache are forgotten, the covers are deleted, and then the gate opens for the logon, which starts the next sync. The account's ID never leaves Paneport.Steam.

- Installed titles stay installed, listed and removable. Their updates wait for the next sign-in.
- Unfinished downloads stay as paused and can be cancelled. After a sign-in with an account that owns the title they can be resumed.
- Titles that are not installed leave the list.
- Files that were moved to `kept/` stay: only a removal of the title deletes them.

**The token store** is the one of M1.3 and M2.3, unchanged: the keychain holds the account name and the refresh token as one item, and the desktop head keeps them in memory for one run.

**Privacy.** Nothing about the account or the library leaves the device, except what Steam itself needs (C-0007 section 3). The log names app and depot IDs, counts and sizes, and never a title's path, the account name, a key, a code or a token. Exceptions are logged by type.

## 16. Threads and tests

The library, the queue and the runs work on the thread pool and publish immutable snapshots. Their events come on any thread, and the view models pass them to the UI thread through `IUiDispatcher`. Progress is published at most four times a second; a change of structure, such as a download that starts or ends or the number of fetches that wait, is published at once.

The tests use a fake library source and a fake content server in `tests/Shared/Fakes/`, which serve licenses, apps, manifests and chunks that the tests make. The server can stop after a number of chunks, damage a chunk once or always, refuse a manifest and lose the connection. The files are real ones in a temporary folder. Waits go through a clock that the test moves. The covers have a source of the test's own, and those in the pictures of the interface are drawn by the test app itself: no real cover, and no request for one, is ever part of a test.

## 17. Covers

C-0007 section 4 says what may be loaded, from where, and how it is kept. This is how Paneport does it (S8.5.21).

**The name.** Steam's app information names the file of a title's cover below `common/library_assets_full/library_capsule`: in `image2x` the one of 600 x 900 pixels, in `image` the one of half that size, each with a value for every language. `AppInfoReader` takes the language of the interface, else English, else the first that is there, and in each the larger picture before the smaller one. Older titles have a plain name such as `library_600x900_2x.jpg`, and newer ones the same name in a folder that 40 hexadecimal digits name. The name comes from outside and becomes part of an address and of a file's name, so `CoverFile.IsName` takes these two shapes and nothing else. It is asked when the name is read, when it comes back from the cache of the list, and before an address is made. Anything else means that the title has no cover.

**The address** is `https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/<app ID>/<file>`. When that server cannot be reached, `shared.akamai.steamstatic.com` is asked for the same path, and is the first one asked from then on. The request holds nothing but the address, and no redirect is followed.

**Loading.** `CoverStore` gives the path of a cover's file, or nothing.

- A cover is loaded when a row or a page first shows its title, once, however many ask for it, and at most four are loaded at the same time.
- A row that leaves the screen before its cover had its turn takes the request back. So a fast scroll through a long shelf loads only what stays on the screen.
- A load may take 20 s. The file has at most 4 MB and begins as a JPEG or a PNG does. It is written under another name and renamed.
- A cover that could not be loaded is left alone for ten minutes, or until the player pulls the shelf down or Steam logs on. One that the server does not have waits for the app's next start.
- While a Windows session starts or runs, no load begins. One that runs already goes on to its end. A cover that was asked for in that time counts as one to ask for again: when the game did not start and its row still shows, pulling the shelf down loads it.

**Keeping.** The covers lie in `Library/Caches/Paneport/covers/`. A cover's file bears the time at which it was last asked for. When a new one would take the folder above 200 MB, those with the oldest times go, until it is a tenth below. iOS may empty the folder at any time, and a cover that is gone is loaded again.

**Sign-out** deletes the folder in the steps of section 15, and so does the logon of another account. A load that ends after that writes nothing, and a page that still shows the old list loads nothing.

**On the screen** (`Pages/` of `Paneport.iOS`). `OwnCover` reads a file away from the main thread, brings it to the pixels that show, and keeps up to 24 MB of such pictures, which iOS may empty too and which go when a game takes the screen. `CoverSlot` is what one view waits with: the plain cover shows until the title's own one is there and fades in, and a view that shows another title by then does not take it. A file that iOS cannot read as a picture is deleted and counts as one that could not be loaded.

**The log** says that a cover could not be loaded, with the type of the error, once until the covers are tried again. It names no title, number or address. The line about a read of the library says how many apps name a cover, as a number.

## 18. Open items and sources

**Open:** everything on the device (section 13), and what iOS says of the network there (section 12); the app manifest and the depot order with Valve's client (M8.2); app information that Steam gives as an address, on a real account (section 3); where Steam's app information names the covers (section 17), which is known from public descriptions only, so the first sign-in on the iPhone decides it.

**Public material consulted** (C-0001 section 6):

- SteamKit2 4.0.0-Beta.2, its public API and XML documentation: `SteamApps`, `SteamContent`, `CDN.Client`, `DepotManifest`, `ELicenseFlags` and `EDepotFileFlag`: <https://github.com/SteamRE/SteamKit/tree/4.0.0-Beta.2>
- Apple, "Performing long-running tasks on iOS and iPadOS": <https://developer.apple.com/documentation/backgroundtasks/performing-long-running-tasks-on-ios-and-ipados>
- Apple, `BGContinuedProcessingTask` and `BGTaskScheduler`: <https://developer.apple.com/documentation/backgroundtasks/bgcontinuedprocessingtask>
- Apple, `BGTaskSchedulerPermittedIdentifiers`: <https://developer.apple.com/documentation/bundleresources/information-property-list/bgtaskschedulerpermittedidentifiers>
- Microsoft, the binding of `BGContinuedProcessingTask`: <https://learn.microsoft.com/en-us/dotnet/api/backgroundtasks.bgcontinuedprocessingtask>
- The app manifest's field names and state flags are general knowledge of Steam's library folders, written down by the author without a source at hand; M8.2 confirms them.
- Research notes: [steam_integration.md](../research/steam_integration.md) Key Questions 2 and 6, [avalonia_ui_layer.md](../research/avalonia_ui_layer.md) section 2.3, [precedents_and_ux_layer.md](../research/precedents_and_ux_layer.md) KQ5.
- Contracts C-0001, C-0003, C-0004, C-0007, C-0008, C-0009, C-0010 and C-0011.
