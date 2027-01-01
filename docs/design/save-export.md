# Save export

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-19T04:55Z |

Back to the [design index](README.md).

This document records the notice that saves are not backed up and the export of them to the Files app (stage S7.0.2, built ahead of the L7 session; see the [L7 brief](stages/L7-steam-library.md)). Section 9 adds what the games wrote into their own folders (stage S8.5.30; see the [L8 brief](stages/L8-dock-alpha.md)). It applies recelilious's decision D10 and the rules of C-0004 1.5 and 1.6. Where this document and a contract differ, the [contracts](../contracts/README.md) win.

## 1. The decision and the rule

A game writes its save files inside its Wine prefix, which lies in `Library/Application Support/Paneport/prefixes/`. C-0004 section 4 leaves that folder out of backups, so a lost or wiped device loses the saves. Cloud saves come later (C-0007 section 7). D10 asked whether, until then, a notice and an export to `Documents/` are enough. recelilious answered, in Chinese, that it is enough (2026-12-17; [development-plan.md](development-plan.md) section 4).

C-0004 1.5 made that a rule and added the folder `Documents/Saves/`, which is the user's choice for backups, as `Documents/Import/` is. C-0004 1.6 then moved the export's staging out of that folder:

- The app tells the user that saves in the prefixes are not backed up, and offers to export a prefix's user folder to `Documents/Saves/`.
- The export copies the user folder into a new folder of `Documents/Saves/`, named for the prefix and the time of the export. It copies into a staging folder of `Library/Caches/Paneport/` first, and renames it into `Documents/Saves/` in one step, only when the copy is whole. The Files app shows the folder, and Paneport sets no exclusion mark on it.
- The export only reads the prefix. It changes or deletes no file inside one, and follows no symbolic link out of the user folder.
- The export replaces nothing in `Documents/Saves/` and deletes nothing there, whatever a folder in it is called: the user manages that folder in the Files app. A failed or cancelled export leaves no partial folder there. The only things that an export deletes are staging folders in `Library/Caches/Paneport/`.

**Why the staging is in the caches folder.** The first version staged the copy in `.staging-` folders of `Documents/Saves/` and, at the start of each export, deleted every folder there whose name started with `.staging-`. A name cannot tell an export's own leftover from a folder that the user made or moved in, and the rule that the export deletes nothing in `Documents/Saves/` could not hold with staging in it. The review of the stage's pull request found it, and 1.6 is the fix. The caches folder is Paneport's own: the Files app does not show it, nobody but Paneport puts anything in it, and iOS may purge it, so a copy that stays there is a leftover to sweep and was never an export.

## 2. What the user sees

Settings has a **Game saves** section between JIT and About ([app-shell.md](app-shell.md) describes the page).

| Part | Shown | Text or behavior |
|---|---|---|
| Notice | Always | "The save files of your games are kept inside Paneport and are not backed up. If you delete Paneport or lose this device, they are lost." |
| What the export does | Where the head has an exporter | "Export copies the saves in the Windows user folder to the Saves folder of Paneport in the Files app. A copy there can go into your device backup, or you can move it elsewhere. Saves in other places are not copied, such as those in a game's own folder or in the registry." |
| Button | Where the head has an exporter | **Export saves**. It is disabled while an export runs, and a progress bar and a **Cancel** button show then. |
| Result | After an export | "Exported 2 folders: 133 files, 4.2 MB. Open the Files app and look in Paneport, in the Saves folder." A number of links that were left out is added ("1 link was not copied."). With no user folder anywhere: "There are no game saves to export yet." After a cancel: "The export was cancelled. Nothing was added to the Saves folder." After a refusal or failure: its message, such as "There is not enough free space to export the saves." or "The saves could not be exported (IOException)." A failure of a kind that the section does not know shows "The saves could not be exported." |

The iOS head has an exporter. The desktop head has none, because it has no prefixes, so it shows the notice alone. `SavesSection` is the view model, `SettingsPage` shows it, and `SettingsViewModel.Saves` holds it, as `About` holds the About section.

The Files app shows the folder because Info.plist has `UIFileSharingEnabled` and `LSSupportsOpeningDocumentsInPlace` ([ios-app-head.md](ios-app-head.md) section 7), and the storage bootstrap creates `Documents/Saves/` at launch, empty, so the folder is there before the first export.

## 3. What an export copies and names

- **Which prefixes.** Each folder directly in `prefixes/` whose name is made of ASCII letters, digits and hyphens, as `PrefixInstaller` requires, and that has `drive_c/users/paneport`: `shared` and the prefix of each isolated title. That leaves out the `.staging-` folder of an unfinished install and any folder that Paneport did not make. Each folder on the way to the user folder must be a real folder, never a link.
- **Which folder.** `drive_c/users/paneport`, the user of the template prefix ([runtime-ios.md](runtime-ios.md) section 7), which the host gives each session as `USER` (section 10 of the same document). `drive_c/users/Public`, `ProgramData` and the registry files are not copied, because C-0004 1.5 names the user folder; a game that writes saves elsewhere needs a contract change first.
- **What is in the copy.** Every folder and file of the user folder, except the data folders of Valve's client (below): empty folders, dot files and names that are not ASCII too. The content of each file is copied byte for byte, and each file is flushed to storage after it is copied, as the prefix installer's copy does. Modification times and file modes are not kept: a copied file has the time at which the export wrote it. A restore, which does not exist yet (section 8), would have to take that into account.
- **What is left out.** Symbolic links. They are counted, and the result says how many. The listing does not follow a link, so what a link points at is never read. The template prefix holds no link: `eng/mac/make-template-prefix.sh` makes it with an empty `HOME`, so that Wine does not link the shell folders to the home folder ([runtime-ios.md](runtime-ios.md) section 7), and fails the build on any link that is left. The usual places of saves, `Documents`, `AppData` and `Saved Games`, are real folders, so leaving links out loses none of them today, and the rule keeps an export from leaving the prefix through a link that a game makes.
- **What stays in the prefix.** The data folders of Valve's client, `AppData/Local/Steam` and a folder of that name in `AppData/LocalLow` and `AppData/Roaming`, in whatever case (`ValveCacheTable.UserDataFolders`). They can hold a sign-in: `local.vdf`, or the cookies of the client's browser. Paneport deletes the login state that it knows at each start and at the end of a Dock session (C-0007 section 3), but `Documents/Saves/` is a folder that the Files app shows and that a device backup may take, so the export does not rely on that. No game is known to keep a save there.
- **The name.** `<prefix name>-<yyyyMMdd>T<HHmmss>Z`, in UTC, such as `shared-20261217T083000Z`. When a file or folder of that name exists, the export takes the first of `-2`, `-3` and so on that does not. An export of several prefixes in one run has the same time in each name.
- **A prefix that is in use.** The export reads a live prefix: it takes no lock and does not wait for a prefix install or upgrade, a running game or any other writer. A file that changes while it is copied gives a copy of what the export read, so the files of one export may come from slightly different moments, and the sizes in the result and in the progress are the bytes copied, not those of the listing: a file that grows or shrinks after the listing counts as what was read. A file or folder that disappears during the copy, as when an install replaces a prefix, fails the export with the file system's exception; the run's staging folder goes and the user sees the exception's type. One writer waits for it: a title's own Windows files are not deleted while an export runs ([file-manager.md](file-manager.md) section 3).

### 3.1 When a save is in the files

An export copies what the files hold at that moment, and iOS may end the app at any time. So it matters when a write of a game reaches its file. The table was read in the Wine fork at its commit `5ca0f29d`.

| What the game uses | What happens | What an end of the app can take away |
|---|---|---|
| `WriteFile` | The bytes go to the host's file at once | Nothing |
| `FlushFileBuffers` | `fsync` of the host's file | Nothing |
| A mapped view of a file, and `FlushViewOfFile` | The view shares the pages of the host's file, and the flush is `msync` with `MS_ASYNC` | Nothing |
| `MoveFileExW` with `MOVEFILE_REPLACE_EXISTING` | One `rename` of the host, so the name holds the old save or the new one at any moment. It is refused while the old file is open | Nothing |
| `ReplaceFileW` | Two steps. The old file goes to the backup's name, or to a temporary name where it is deleted. Then the new file takes the name of the save | Between the two steps no file has the name of the save. The new content is still there, under the name that the game wrote it to |
| The registry: `RegSetValueExW`, and `RegFlushKey` | The wineserver keeps the registry in memory. It writes what changed every 30 seconds, through a temporary file and a `rename`, and at the end of the session. `RegFlushKey` does nothing | The values of up to 30 seconds, also those that the game flushed |

The harness cases `saves_device` and `x86_saves_device` write in each of these ways and read all of it back, and a counter in a file and in the registry must rise from one session on a prefix to the next ([tests/win32/README.md](../../tests/win32/README.md), `saves.exe`). No case ends the app before the wineserver has written the registry.

So a game that keeps its progress in the registry can lose half a minute of it, and an export does not have it at all, because the registry files lie outside the user folder. A flush that writes the file would be a change of the Wine fork, and the registry in an export a change of C-0004. Neither is decided.

## 4. The steps of an export

`SaveExporter.ExportAsync` runs one export at a time, on a worker thread, and logs only counts and exception types. The lock that serializes the exports belongs to the exporter, and the iOS head makes one.

1. **Sweep.** Delete every folder of `Library/Caches/Paneport/save-export/`: what a run that the system ended left behind, and what a delete that failed left. Paneport made them all, in a folder that holds nothing else, so the sweep cannot reach anything that the user made, and it needs no test of a name. A delete that fails is logged with the exception's type and does not stop the export, because a run's staging folder is new (step 4) and a leftover cannot mix into it. The sweep comes first, so that the space that leftovers held counts as free in step 3. Without a staging folder there is nothing to sweep, and nothing is created.
2. **List.** The prefixes and their user folders, with `IPrefixFiles.ListFolders` and `IPrefixFiles.List`, without the data of Valve's client (section 3), which therefore does not count in step 3 either. No user folder anywhere is a result with no folders, not a failure, and nothing is created.
3. **Space.** Add up the files' sizes. When the free space of the container's volume, from `DeviceFreeSpace.Of` on iOS, is less than the sum and `SpaceMargin` (256 MiB, as for an import), refuse with "There is not enough free space to export the saves." Nothing was copied by then. A free space that is not known does not refuse.
4. **Folders.** Create `Documents/Saves/` when it is missing, and the run's staging folder, `Library/Caches/Paneport/save-export/<run>/`, where `<run>` is a new random name of 32 hexadecimal digits. A staging folder that exists already fails the export, and the export never copies into it, so the files of an earlier run cannot become part of a new export.
5. **Copy.** For each prefix, copy its user folder into `<run>/<name>`, where `<name>` is the export folder's name (section 3), one file at a time. The listing puts a folder before what it holds, so each parent exists. `IPrefixFiles.CopyFile` copies in chunks of 1 MiB, checks the cancellation token between chunks and returns the bytes it copied, so a cancel takes effect within one chunk, even in the middle of a very large file; a copy that stops deletes its partial file, and in any case the copies lie in the run's staging folder, never under a name in the Saves folder. The step 3 sum is the listing's estimate: the progress's total is that sum until the end, and the last report, like the result, holds the bytes copied.
6. **Rename.** Check for cancellation one last time, then rename each copy to `Documents/Saves/<name>`. Both folders are in the app container, on one volume, so a rename takes one step: the folder is there whole or not at all. `Directory.Move` refuses a destination that exists, so a rename replaces and merges nothing. No cancellation is looked at after the check.
7. **Clean up.** Delete the run's staging folder, which is empty now.

A failure or a cancel before the renames deletes the run's staging folder with every copy in it, so the Saves folder looks as it did before. A rename that fails after another one worked leaves the folder that was renamed: it is a whole export of its prefix, and the export deletes nothing in the Saves folder. The staging folder with the rest goes, and the export reports the failure with the exception's type and how many of the folders were added to the Saves folder and are whole (counts only, no path or name; with no folder added, the report is the plain one). The next export takes a new name. A clean-up that fails is logged with the exception's type. It does not replace the failure that came first, and does not turn a finished export into a failed one; the next export sweeps what stayed.

A failure of any kind reaches the user as `SaveExportException`, with the exception's type and no path, because the messages of the file system can hold local paths. A cancel is not a failure and reaches the caller as an `OperationCanceledException`.

Progress is reported when a megabyte or 64 files have been copied since the last report, and at the end, so that thousands of small files do not flood the UI thread. A report comes after each file, not within one. The reports never run backward and the last one is the whole size, which is the bytes copied.

## 5. What the tests check

| Rule | Test |
|---|---|
| The copy is the user folder, file by file, with its empty folder, dot file and non-ASCII name, and nothing from outside it; no staging folder is left | `SaveExporterTests.TheExportCopiesTheUserFolderFileByFile`, `AnInstalledPrefixIsExportedWithItsUserFolderOnly` |
| The data folders of Valve's client are neither copied nor counted, in whatever case, and a folder whose name only begins like theirs, or that lies elsewhere, is copied | `TheDataOfValvesClientStaysInThePrefix`, `AFolderWhoseNameOnlyBeginsLikeTheClientsIsExported` |
| Nothing inside a prefix changes; every call that writes lies in the staging folder or the Saves folder, and in the Saves folder the calls make the folder itself and rename the finished folders into it; nothing there is deleted | `NothingInsideAPrefixChangesAndTheSavesFolderOnlyGainsTheFinishedFolders` |
| What the user keeps in the Saves folder, even a folder named like the first version's staging folders, survives a good, a refused, a failed, a half-renamed and a cancelled export | `WhatTheUserKeepsInTheSavesFolderSurvivesEveryKindOfExport` |
| One folder for each prefix with a user folder, and none for a staging leftover of an install, a foreign folder or a prefix without a user | `EachPrefixWithAUserFolderGetsAFolderOfItsOwn` |
| No user folder anywhere is an empty result, and nothing is created, not even the Saves folder | `WithoutAUserFolderThereIsNothingToExportAndNothingIsCreated` |
| A taken name gets a number, an earlier export is not replaced, and two exports started together run one after the other | `AnExportThatFindsTheNameTakenGetsANumberAndReplacesNothing`, `TwoExportsStartedTogetherRunOneAfterTheOther` |
| Links are left out, counted and not followed, and a user folder that is a link is not exported | `LinksAreLeftOutCountedAndNeverFollowed`, `AUserFolderThatIsALinkIsNotExported` |
| A cancel, a failed copy and a failed rename leave nothing in the Saves folder and no staging folder, and touch no earlier export | `ACancelledExportLeavesNothingBehindAndTouchesNoEarlierExport`, `AFailedCopyLeavesNothingBehindAndTheMessageNamesNoPath`, `ARenameThatFailsKeepsTheFolderThatIsWholeAndRemovesTheRest`, `ARenameThatFindsItsNameTakenReplacesNothingAndFails`, `ARenameThatFindsItsNameTakenAfterAnotherWorkedKeepsTheFirstAndReplacesNothing` (a name planted between the free-name check and the rename is never overwritten: the export fails with its clear error and does not take another name) |
| Too little free space refuses before a copy, to the byte, and creates nothing | `AnExportThatDoesNotFitIsRefusedBeforeAnythingIsCopied` |
| Each run stages in a folder of its own | `EachRunStagesInAFolderOfItsOwn` |
| The leftovers of earlier runs go before the space is checked | `LeftoversInTheStagingFolderAreSweptBeforeTheSpaceIsChecked` |
| A leftover that cannot be deleted stays apart from the next export, and a staging folder that exists already fails the export instead of taking its files | `ALeftoverThatCannotBeDeletedStaysApartFromTheNextExport`, `AStagingFolderThatExistsAlreadyFailsTheExportInsteadOfTakingItsFiles` |
| A clean-up that fails does not replace the first failure, and the next export sweeps its leftover | `AFailureWhileCleaningUpDoesNotReplaceTheFailureThatCameFirst` |
| A failure of any type becomes a `SaveExportException` that names only its type, and the section shows a generic message for one it does not know | `AnExceptionOfAnyOtherTypeBecomesASaveExportExceptionThatNamesOnlyItsType`, `SavesSectionTests.AnyOtherFailureShowsAGenericMessageAndLogsOnlyItsType`, `ACancellationThatTheSectionDidNotAskForIsAFailure` |
| A cancel lands within a chunk of a large file and leaves no export; a cancelled copy leaves no file under its name; the copy returns the bytes copied | `ACancelInTheMiddleOfALargeFileStopsInsideItAndLeavesNoExport`, `PhysicalPrefixFilesTests.CopyFileCopiesInChunksAndReturnsTheBytesCopied`, `PhysicalPrefixFilesTests.ACopyThatIsCancelledStopsInTheFileAndLeavesNothingUnderTheDestinationName` |
| Progress and the result count the bytes copied, also for a file that changed after the listing | `ProgressAndTheResultCountTheBytesCopiedWhenAFileChangesAfterTheListing` |
| Progress and its steps | `TheProgressNeverRunsBackwardAndEndsAtTheWholeSize`, `ThousandsOfSmallFilesAreReportedInStepsAndNotOneByOne` |
| The log holds counts and no path or name | `TheLogHoldsCountsAndNoPathOrName` and the checks of the failure tests |
| The listings that the export relies on | `PhysicalPrefixFilesTests` |
| The section's words, states and cancel | `SavesSectionTests` (view model), `SavesSectionPageTests` (headless, at a phone's size) |
| The contract's table and `StorageLayout` agree on the new folder | `StorageBootstrapTests.TheLayoutListsEveryPathOfTheContractWithItsBackupMark` |

The Core tests use a container in a temporary folder whose `Documents/Saves/` stands in for the folder that the Files app shows and whose `Library/Caches/Paneport/save-export/` is the staging folder. They use the physical files, wrapped where a test must fail a copy, a rename or a delete, cancel the run in the middle, or record each call that changes something or tries to delete.

## 6. Where the code is

| Part | Place |
|---|---|
| The exporter, its interface, its result and its exception | `src/Paneport.Core/Saves/` |
| The listings that it needs: a file's size in `PrefixEntry.Length` and `IPrefixFiles.ListFolders` | `src/Paneport.Core/Prefixes/` |
| The section's view model | `src/Paneport.Core/ViewModels/SavesSection.cs` |
| The section on the page | `src/Paneport.UI/Views/SettingsPage.axaml` |
| The iOS head's exporter, over the container, `PhysicalPrefixFiles` and `DeviceFreeSpace.Of` | `src/Paneport.iOS/CompositionRoot.cs`, `AppServices.SaveExporter` |
| The folders in the layout | `StorageLayout.Saves` and `StorageLayout.Caches`, whose subfolder `save-export` is `SaveExporter.StagingFolderName` |

## 7. Not verified on a device

- That the Files app shows `Saves` under Paneport and the export folders inside it, which is acceptance step 14 of L7.
- That a rename from `Library/Caches/Paneport/save-export/` into `Documents/Saves/` takes one step on the device. Both are in the app container, which iOS keeps on one volume, and the tests rename between two folders of one volume, but no device has run it.
- How long an export of a prefix with real saves takes, and what iOS does with an export that is running when the app goes to the background. The export stops with the app, and the next export sweeps the staging folder that it left. If iOS purges the caches folder while the export runs, the renames fail and the export reports the failure; nothing was added to the Saves folder.
- That `DeviceFreeSpace.Of` answers for the volume of `Documents/`, as it does for the importer.
- That a prefix in use still has real folders where Wine puts a game's saves. A game that makes a link of its own, or a `HOME` that is not empty at run time, would put saves where the export does not look; the result's count of links shows it.

## 8. Not built

- Restoring or importing an export into a prefix. The Files app cannot reach the prefixes, so a restore needs a flow of its own, and it must allow for the modification times and file modes that a copy does not keep.
- An export of one game's saves. Today every prefix with a user folder is exported.
- Saves outside the user folder, such as `drive_c/users/Public` and `ProgramData` (a contract change).
- A button that opens the Files app, an export on a schedule, and a check of the saves' size before the user taps.
- Cloud saves (C-0007 section 7). When they work, the notice and the export are revisited.

## 9. What the games wrote into their own folders (S8.5.30)

C-0004 1.15 lets the export take more than the user folder. recelilious was asked on 2027-01-01 whether it should take along the files that a game wrote itself, answered "要，先起草" ("yes, draft it first"), read the Chinese text of the change and accepted it on the same day. Two larger drafts came before this one: the first had a rule for every rare case, the second counted files before a removal and changed the folders of the export. This one keeps the export and the question of today and adds to them. Putting an export back is not part of it.

### 9.1 What the player gets

1. "Export saves" in Settings also copies what the games wrote into their own folders, where RPG Maker, Ren'Py and many small games keep their saves.
2. The question before a game is removed has one button more, "Export saves first". It exports that one game.

A second step adds the registry and three more places of drive C (section 9.6).

### 9.2 What a game wrote

The file manager knows already which titles there are and which files of a title the installed manifests name, also those of an unfinished update (`FileManager.ReadPlacesAsync`, `RulesOfAsync`). So the rule is a new part of the file manager, `FileManager.Written.cs`, which gives the exporter a list, and the two cannot disagree on whose a file is.

| Title | A file of its folder is in the export when |
|---|---|
| From Steam | no manifest names it; or one does, the file is not larger than 1 MiB and is no program file, and its content is not what the manifest gives |
| Added from a file | its time of change is later than the arrival of the title (`LastUse.Arrived` in `last-used.json`, kept since 2026-12-25 and set after the import has put the files in their place) |

- **The comparison reads small files only.** Another size than the manifest's is a change, and nothing is read. Otherwise the file is held against the checksums of its chunks, as `ProgramFilesCheck.CompareContent` does. Of a file that two manifests name, as during an update, either content counts as Steam's, so each manifest gets a plan of its own.
- **Larger files of Steam's** stay in the app. The result counts those that look changed, by another size or a time after the last update.
- **Where the app cannot tell** which files came with a title: manifests that are missing or damaged, an unfinished download that cannot be read, or an added title without `Arrived`. Nothing of that folder is taken, and the result names the games and the way out, which is to share the files from the Files page.
- **A file that the file manager moves** into an added title's folder from elsewhere keeps its old time, so the file manager gives it the time of the move. What it copies, imports or unzips has a new time already.
- **Left out, by one table that is compared without case:** every file that begins with `MZ`; logs (`*.log`, `log.txt`, `traceback.txt`, `errors.txt`, `output_log.txt`, `*.dmp`, the folders `Crashes` and `Crashpad`); caches (`GPUCache`, `Code Cache`, `DawnCache`, `GrShaderCache`, `ShaderCache`, `shader_cache`, `Service Worker/CacheStorage`, `com.unity.addressables`, `*.upipelinecache`, `game/cache`); and everything that `ValveCacheTable` names, plus `steam_autocloud.vdf`, in case a folder holds Valve's client.
- **Links** are neither followed nor copied.
- **Nothing is left out by its size**, and what the player added to a game, such as a mod, comes along without its program files. The check of the free space and Cancel are there as today.
- **No update ends while the export runs.** The export holds the downloads as the start of a game does (`ISteamLibrary.HoldAsync`), from before the list is made until the last file is copied. An update that has begun to put its files in place ends first. The other downloads wait with a line that says why, and go on by themselves.

The user's folder of each prefix is copied as today, whole but for the data folders of Valve's client.

### 9.3 The folders

The exporter works as today: each source gets a new folder in `Documents/Saves/`, named for it and the time, is copied into the staging folder first and renamed in one step. Until now each source is a prefix (`shared-20270102T152030Z`). Now each title with something to copy is one too, under the name that the library shows (`My Game-20270102T152030Z`), made valid for Windows and at most 200 bytes of UTF-8, or under its identity when nothing of the name is left. Two titles of one name get a number, also within one export: today only the folders that stand in `Documents/Saves/` are looked at, because the names of prefixes are unique.

The export of one title holds its folder and, where it has Windows files of its own, their user folder.

### 9.4 Before a title is removed

Today's question stays word for word. It says already that the saves in the game's folder go too. It gets a button above the others, "Export saves first" (先导出存档).

- It closes the question and exports this one title, on the page of the title: the line says "Copying the saves." (正在拷贝存档。) and the bar shows how far it is. The result stands in the same place, in today's words: "Exported 1 folder: 12 files, 3.4 MB. Open the Files app and look in Paneport, in the Saves folder."
- Nothing is removed. The player taps "Remove from this iPhone" again when the export is there.
- Where nothing was found, the line says only that: "There is nothing to export. Paneport found nothing new in this game's folder." (没有可以导出的。这个游戏的文件夹里没有找到新的文件。) For a game that was added it goes on: "Saves that were there when you added the game are not exported." (添加游戏时就在里面的存档不会导出。) Where the folder could not be told apart, or a large file looks changed, that is said in its place.
- A title with Windows files of its own has two ways to be removed, so its question has four buttons. Its text gets one sentence: "Saves in other places of its Windows files, such as the registry, are not exported." (系统环境里其他地方的存档不会导出，比如注册表里的。) After the second step only "such as the registry" goes.
- A removal and an export never run at the same time. Every removal takes `FileWorkGate.TryKeepOut` until the files are gone, as the one with the Windows files does today. While an export runs, the tap on "Remove from this iPhone" gives `TitleTexts.FilesAreRead` in place of the question, so the new button is never there for a second export, and that answer goes when the export ends. The export takes `ICopyHold`, so that the screen stays on.
- The button stands on the native pages. The two Avalonia pages of the developer mode keep today's question.

Classes: `SavesSection` already runs an export, shows its progress and puts the result into words. Today the settings make it. It becomes the app's one object for this, which the settings and the titles' pages share, so that a player who left the page finds the export there again. It keeps the title that its last export was for. A title's page shows the line, the bar and the result of its own export only. The settings show every export while it runs, with the Cancel that they have today, and the result of an export of everything. `ISaveExporter.ExportAsync` takes an optional title. `TitleQuestion` and `QuestionAlert` get a fourth button, and the two title sides the line and the bar.

### 9.5 What the app says

| Text | English | Chinese |
|---|---|---|
| `SaveTexts.ExportExplained` | Export copies what your games saved, in the Windows user folder and in their own folders, to the Saves folder of Paneport in the Files app. A copy there can go into your device backup, or you can move it elsewhere. Saves in other places, such as the registry, are not copied yet. | 导出会把游戏存在 Windows 用户文件夹和自己文件夹里的内容拷到“文件”应用里 Paneport 的 Saves 文件夹。放在那里的副本能进设备备份，也可以挪到别处。其他地方的存档现在还不会拷贝，比如注册表里的。 |
| `SaveTexts.GamesNotRead` (new) | Nothing was copied from the folder of these games: My Game. Paneport could not tell their saves from the other files. You can share them from the Files page. | 这些游戏的文件夹没有拷贝：My Game。Paneport 分不清里面哪些是存档，可以在“文件”页里自己共享出来。 |
| `SaveTexts.LargeFilesStay` (new) | 1 large file of a game has changed and was not copied. | 有 1 个改过的游戏大文件没有拷贝。 |
| `DownloadTexts.WaitingForExport` (new) | Waiting until the saves are copied | 等存档拷贝完 |
| `HelpTexts.SavesAnswer` | When you remove a game, the saves in its folder go with it. You can export them first: the question before the removal has a button for it. Nothing backs up saves by itself. "Export saves" in Settings copies what all your games saved to the Files app. Saves in other places, such as the registry, are not copied yet. What is in a game's folder can also be shared from the Files page, apart from files that Steam installed. | 删除游戏时，放在游戏文件夹里的存档会一起删掉。删除前的提问里有“先导出存档”，可以先导出来。存档没有自动备份。设置里的“导出存档”会把所有游戏存下的内容拷到“文件”应用。其他地方的存档现在还不会拷贝，比如注册表里的。游戏文件夹里的文件也可以在“文件”页里自己共享，Steam 装的除外。 |

The pages of the web site on deleting Paneport and on questions change when a test build has the new export.

### 9.6 The second step (S8.5.31)

- **The registry.** From each prefix the keys below `Software` and `Software\Wow6432Node` in `user.reg` and `system.reg` that the template does not have, without the branches of Wine and Windows and without `Valve\Steam`, which names the account. One `registry.reg` that Windows can import. `RegistryAdditions.TryRead` reads Wine's form already. The writer is our own, after Microsoft's public pages on the format, and a case of the harness imports the result with Wine's `reg import`.
- **Three more places:** `C:\users\Public`, `C:\ProgramData` and `.ini`, `.sav` and `.dat` files directly in `C:\windows`, without what the template put there and without what installers of runtimes keep in `C:\ProgramData`.
- The sentences on the registry go from the texts. That saves in other places are not copied stays.

### 9.7 Tests

Each row of section 9.2 with invented manifests, also a file changed before an update and one that an unfinished update brought; a counting reader that shows that no larger file is read; an added title with and without its time, and a file that the file manager moved into it; one planted file for each entry of the table; the hold of the downloads, given back after a failure and a cancel too; the names of the folders, also of two titles with one name; the export of one title with and without Windows files of its own; the question with four buttons, the export on both kinds of page, cancelled, failed, without space, with nothing found, left and opened again, and a removal during it; both languages; the pictures and the walk.

**Only the phone can show:** how long the list takes with a real library; that real games' saves are in the export; what iOS does with a long export when the app leaves the screen.

### 9.8 Limits

- Progress that a game writes over a file of its own that is larger than 1 MiB stays in the app. One that was changed before the last update and kept its size is not counted either.
- Saves that were in an added game's folder when it came are part of what it came with, until the game writes to them. So is a file that a game copies from one of those and that keeps the old time.
- A file that an update moved out of the game's folder, because Steam brought another one of its name, is not exported, and goes with the title as today.
- Files of Steam's that no manifest names any more come along, as the file manager shares them today: what a failed and then cancelled update left in the folder, and what the player or a tool renamed or copied inside it. So does a settings file that Steam tells an update to leave alone, in the form of the older version.
- A game that its own installer put on drive C, and one that saves in a folder of its own directly on drive C, are not covered. The file manager reaches them.
- A game that unpacks or downloads data into its folder brings that into the export.
- An export while a game runs can catch a save half written, as today.

## 10. Sources

- C-0004 section 4 and its change log entries 1.5 and 1.6, C-0007 section 7, C-0009 section 4 (the Info.plist keys), and plan decision D10.
- The code of this repository: `GameImporter` for the staging and rename pattern, `PrefixInstaller` for the file operations and the naming rule. No outside code or document was consulted.
