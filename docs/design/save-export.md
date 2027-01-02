# Save export

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-19T04:55Z |

Back to the [design index](README.md).

This document records the notice that saves are not backed up and the export of them to the Files app (stage S7.0.2, built ahead of the L7 session; see the [L7 brief](stages/L7-steam-library.md)). Section 9 adds what the games wrote into their own folders (stage S8.5.30; see the [L8 brief](stages/L8-dock-alpha.md)). It applies recelilious's decision D10 and the rules of C-0004 1.5, 1.6 and 1.15. Where this document and a contract differ, the [contracts](../contracts/README.md) win.

## 1. The decision and the rule

A game writes its save files inside its Wine prefix, which lies in `Library/Application Support/Paneport/prefixes/`. C-0004 section 4 leaves that folder out of backups, so a lost or wiped device loses the saves. Cloud saves come later (C-0007 section 7). D10 asked whether, until then, a notice and an export to `Documents/` are enough. recelilious answered, in Chinese, that it is enough (2026-12-17; [development-plan.md](development-plan.md) section 4).

C-0004 1.5 made that a rule and added the folder `Documents/Saves/`, which is the user's choice for backups, as `Documents/Import/` is. C-0004 1.6 then moved the export's staging out of that folder:

- The app tells the user that saves in the prefixes are not backed up, and offers to export a prefix's user folder to `Documents/Saves/`.
- The export copies the user folder into a new folder of `Documents/Saves/`, named for the prefix and the time of the export. It copies into a staging folder of `Library/Caches/Paneport/` first, and renames it into `Documents/Saves/` in one step, only when the copy is whole. The Files app shows the folder, and Paneport sets no exclusion mark on it.
- The export only reads the prefix. It changes or deletes no file inside one, and follows no symbolic link out of the user folder.
- The export replaces nothing in `Documents/Saves/` and deletes nothing there, whatever a folder in it is called: the user manages that folder in the Files app. A failed or cancelled export leaves no partial folder there. The only things that an export deletes are staging folders in `Library/Caches/Paneport/`.

C-0004 1.15 (2027-01-01) widened the rule: the export also takes what the games wrote into their own folders, in a second step the registry entries of programs and three more places of drive C, and before a title is removed its page offers the export (section 9).

**Why the staging is in the caches folder.** The first version staged the copy in `.staging-` folders of `Documents/Saves/` and, at the start of each export, deleted every folder there whose name started with `.staging-`. A name cannot tell an export's own leftover from a folder that the user made or moved in, and the rule that the export deletes nothing in `Documents/Saves/` could not hold with staging in it. The review of the stage's pull request found it, and 1.6 is the fix. The caches folder is Paneport's own: the Files app does not show it, nobody but Paneport puts anything in it, and iOS may purge it, so a copy that stays there is a leftover to sweep and was never an export.

## 2. What the user sees

Settings has a group for the saves. The Avalonia page shows it as the **Game saves** section between JIT and About ([app-shell.md](app-shell.md) describes the page), the native page as the group [native-pages.md](native-pages.md) section 14 lists. Since S8.5.30 the question before a removal, on a title's native page, also has a button that exports that one title (section 9.4).

| Part | Shown | Text or behavior |
|---|---|---|
| Notice | Always | "The save files of your games are kept inside Paneport and are not backed up. If you delete Paneport or lose this device, they are lost." |
| What the export does | Where the head has an exporter | "Export copies what your games saved, in the Windows user folder, in their own folders, in the registry and in the shared folders of Windows, to the Saves folder of Paneport in the Files app. A copy there can go into your device backup, or you can move it elsewhere. Saves in other places are not copied. Saves that were already in a game's folder when you added it are not copied either. An export can also hold the sign-in of another game launcher, so do not give the whole folder to others." |
| Button | Where the head has an exporter | **Export saves**, which exports everything. While an export runs, also that of one title, the button cannot be used, and the progress and a **Cancel** button show. |
| Result | After an export of everything | "Exported 2 folders: 133 files, 4.2 MB. Open the Files app and look in Paneport, in the Saves folder." A number of links that were left out is added ("1 link was not copied."). The games whose folder was not taken, the large files that stayed and that registry entries could not be read are added (section 9.5). With nothing to copy and nothing of that to say: "There are no game saves to export yet." After a cancel: "The export was cancelled. Nothing was added to the Saves folder." After a refusal or failure: its message, such as "There is not enough free space to export the saves." or "The saves could not be exported (IOException)." A failure of a kind that the section does not know shows "The saves could not be exported." |

The settings say how an export of one title goes only while it runs. Its result stands on the title's page. The last result, of either kind, goes when a game starts or ends (section 9.4).

The iOS head has an exporter. The desktop head has none, because it has no prefixes, so it shows the notice alone. `SavesSection` is the view model. The app makes one (`AppServices.Saves`), which the settings (`SettingsViewModel.Saves`) and the titles' native pages share.

The Files app shows the folder because Info.plist has `UIFileSharingEnabled` and `LSSupportsOpeningDocumentsInPlace` ([ios-app-head.md](ios-app-head.md) section 7), and the storage bootstrap creates `Documents/Saves/` at launch, empty, so the folder is there before the first export.

## 3. What an export copies and names

An export has two kinds of sources: the user folders of the prefixes and, since S8.5.30, what the titles wrote into their own folders (section 9.2). An export of everything takes both from all prefixes and titles. An export of one title takes its folder and, where it has a prefix of its own in which something did not come with the prefix, what it takes of that prefix (section 9.3). Of a prefix it takes the user folder and, since S8.5.31, the registry entries of programs and three more places of drive C (section 9.6). This section is about the user folders. What it says of the copy, of links, of names and of what runs beside an export holds for both kinds.

- **Which prefixes.** Each folder directly in `prefixes/` whose name is made of ASCII letters, digits and hyphens, as `PrefixInstaller` requires, and that has something to take: `drive_c/users/paneport`, even empty, or something of section 9.6. These are `shared` and the prefix of each isolated title. That leaves out the `.staging-` folder of an unfinished install and any folder that Paneport did not make. Each folder on the way to the user folder must be a real folder, never a link.
- **Which folder.** `drive_c/users/paneport`, the user of the template prefix ([runtime-ios.md](runtime-ios.md) section 7), which the host gives each session as `USER` (section 10 of the same document). Beside what it holds, an export puts the registry entries of programs and what programs wrote in `drive_c/users/Public`, `ProgramData` and `windows`, without what came with the prefix (section 9.6).
- **What is in the copy.** Every folder and file of the user folder, except the data folders of Valve's client (below): empty folders, dot files and names that are not ASCII too. Of a title's own folder, only the files of section 9.2 and the folders above them. The content of each file is copied byte for byte, and each file is flushed to storage after it is copied, as the prefix installer's copy does. Modification times and file modes are not kept: a copied file has the time at which the export wrote it. A restore, which does not exist yet (section 8), would have to take that into account.
- **What is left out.** Symbolic links. They are counted, and the result says how many. The listing does not follow a link, so what a link points at is never read. The template prefix holds no link: `eng/mac/make-template-prefix.sh` makes it with an empty `HOME`, so that Wine does not link the shell folders to the home folder ([runtime-ios.md](runtime-ios.md) section 7), and fails the build on any link that is left. The usual places of saves, `Documents`, `AppData` and `Saved Games`, are real folders, so leaving links out loses none of them today, and the rule keeps an export from leaving the prefix through a link that a game makes.
- **What stays in the prefix.** The data folders of Valve's client, `AppData/Local/Steam` and a folder of that name in `AppData/LocalLow` and `AppData/Roaming`, in whatever case (`ValveCacheTable.UserDataFolders`). They can hold a sign-in: `local.vdf`, or the cookies of the client's browser. Paneport deletes the login state that it knows at each start and at the end of a Dock session (C-0007 section 3), but `Documents/Saves/` is a folder that the Files app shows and that a device backup may take, so the export does not rely on that. No game is known to keep a save there.
- **The name.** `<name>-<yyyyMMdd>T<HHmmss>Z`, in UTC, such as `shared-20261217T083000Z`. The name is that of the prefix, or for a title the one of section 9.3. When a file or folder of that name exists, or the same run has given the name already, the export takes the first of `-2`, `-3` and so on that is free. All folders of one run have the same time in their names.
- **What runs beside it.** The export reads live prefixes and live titles' folders. It takes no lock on them and does not wait for a prefix install or upgrade, a running game or a run of the file manager. A file that changes while it is copied gives a copy of what the export read, so the files of one export may come from slightly different moments, and the sizes in the result and in the progress are the bytes copied, not those of the listing: a file that grows or shrinks after the listing counts as what was read. A file or folder that disappears during the copy, as when an install replaces a prefix or a game deletes a save, fails the export with the file system's exception; the run's staging folder goes and the user sees the exception's type. Two things are kept apart from it: no title is removed while an export runs ([file-manager.md](file-manager.md) section 3), and the downloads are held, so no update ends under it (section 4).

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

So a game that keeps its progress in the registry can lose half a minute of it, and an export that is made while the game runs can lack as much, because it reads the registry files as the wineserver wrote them last (section 9.6). A flush that writes the file would be a change of the Wine fork, which is not decided.

## 4. The steps of an export

`SaveExporter.ExportAsync` takes one title, or none for everything. It runs one export at a time and logs only counts and exception types. The lock that serializes the exports belongs to the exporter, and the iOS head makes one.

Around its run it takes three things, in this order, and gives them back in the reverse order, also after a failure and a cancel:

- **The work gate** (`FileWorkGate.ReadAsync`), which makes known that files are read. It waits while a title is being removed, and no title is removed while it is held ([file-manager.md](file-manager.md) section 3).
- **The copy hold** (`ICopyHold`, [session-flow.md](session-flow.md) section 2.2): the screen stays on, and the copy goes on for the time that the system gives when the player leaves the app.
- **The hold of the downloads** (`ISteamLibrary.HoldAsync`, with the reason "Waiting until the saves are copied"): the active download stops and goes back into the queue, and a commit that has begun ends first ([library-and-downloads.md](library-and-downloads.md) section 12).

The order matters: an export that waits for a removal must not hold the downloads, because the removal of a Steam title waits for the download queue. The run itself is on a worker thread:

1. **Sweep.** Delete every folder of `Library/Caches/Paneport/save-export/`: what a run that the system ended left behind, and what a delete that failed left. Paneport made them all, in a folder that holds nothing else, so the sweep cannot reach anything that the user made, and it needs no test of a name. A delete that fails is logged with the exception's type and does not stop the export, because a run's staging folder is new (step 4) and a leftover cannot mix into it. The sweep comes first, so that the space that leftovers held counts as free in step 3. Without a staging folder there is nothing to sweep, and nothing is created.
2. **List.** The prefixes and their user folders, with `IPrefixFiles.ListFolders` and `IPrefixFiles.List`, without the data of Valve's client (section 3), which therefore does not count in step 3 either. With each prefix, what else is taken of it (`PrefixExtras`, section 9.6): its registry files are read, the three places are listed and their files are compared with the template's, and `registry.reg` is written in memory. Then what the games wrote, from the file manager (`IWrittenFiles.ListWrittenAsync`, section 9.2). The sources are the prefixes that have something to take, and after them the titles that have a file to copy. In the export of one title a prefix is a source only where something in it did not come with it. No source at all is a result with no folders, not a failure, and nothing is created. The result names the titles that could not be told apart, says whether the Files page can share the files of all of them, and counts the large files that stayed and the registry entries that could not be read, also then.
3. **Space.** Add up the sizes of the files of all sources, each `registry.reg` among them. When the free space of the container's volume, from `DeviceFreeSpace.Of` on iOS, is less than the sum and a margin, refuse with "There is not enough free space to export the saves." The margin of an export of everything is `SpaceMargin` (256 MiB, as for an import). That of one title is `TitleSpaceMargin` (16 MiB): a game is removed where the device is full, and its saves have to get out first. Nothing was copied by then. A free space that is not known does not refuse.
4. **Folders.** Create `Documents/Saves/` when it is missing, and the run's staging folder, `Library/Caches/Paneport/save-export/<run>/`, where `<run>` is a new random name of 32 hexadecimal digits. A staging folder that exists already fails the export, and the export never copies into it, so the files of an earlier run cannot become part of a new export.
5. **Copy.** Each source is copied into `<run>/<folder>`, where `<folder>` is the export folder's name (section 3), one file at a time. Of a prefix the user folder comes first, then `drive_c/` and `registry.reg`, each under a numbered name where the user folder has that one. The listing puts a folder before what it holds, so each parent exists. `IPrefixFiles.CopyFile` copies in chunks of 1 MiB, checks the cancellation token between chunks and returns the bytes it copied, so a cancel takes effect within one chunk, even in the middle of a very large file; a copy that stops deletes its partial file, and in any case the copies lie in the run's staging folder, never under a name in the Saves folder. The step 3 sum is the listing's estimate: the progress's total is that sum until the end, and the last report, like the result, holds the bytes copied.
6. **Rename.** Check for cancellation one last time, then rename each copy to `Documents/Saves/<folder>`. Both folders are in the app container, on one volume, so a rename takes one step: the folder is there whole or not at all. `Directory.Move` refuses a destination that exists, so a rename replaces and merges nothing. No cancellation is looked at after the check.
7. **Clean up.** Delete the run's staging folder, which is empty now.

A failure or a cancel before the renames deletes the run's staging folder with every copy in it, so the Saves folder looks as it did before. A rename that fails after another one worked leaves the folder that was renamed: it is a whole export of its prefix or title, and the export deletes nothing in the Saves folder. The staging folder with the rest goes, and the export reports the failure with the exception's type and how many of the folders were added to the Saves folder and are whole (counts only, no path or name; with no folder added, the report is the plain one). The next export takes a new name. A clean-up that fails is logged with the exception's type. It does not replace the failure that came first, and does not turn a finished export into a failed one; the next export sweeps what stayed.

A failure of any kind, also of a hold or of the listing, reaches the user as `SaveExportException`, with the exception's type and no path, because the messages of the file system can hold local paths. A cancel is not a failure and reaches the caller as an `OperationCanceledException`.

Progress is reported when a megabyte or 64 files have been copied since the last report, and at the end, so that thousands of small files do not flood the UI thread. A report comes after each file, not within one. The reports never run backward and the last one is the whole size, which is the bytes copied.

## 5. What the tests check

This table holds the rules of the export of the prefixes. Section 9.7 has those of S8.5.30.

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
| What is taken of a prefix beside its user folder: the reading (`PrefixExtras`), the table of what stays (`PrefixSaveRules`) and the writing of `registry.reg` (`RegistryFile`, which reads Wine's files with `Prefixes/RegistryAdditions`) | `src/Paneport.Core/Saves/` |
| The list of what the games wrote, and what stays out by its name | `src/Paneport.Core/Files/FileManager.Written.cs` and `WrittenRules.cs`, behind `Saves/IWrittenFiles` |
| The time of a moved file | `src/Paneport.Core/Files/FileManager.Run.cs` |
| The removals under the work gate | `src/Paneport.Core/Sessions/GameSessionController.Removal.cs`, the two title view models, `Files/FileWorkGate.cs` |
| The listings that it needs: a file's size in `PrefixEntry.Length` and `IPrefixFiles.ListFolders` | `src/Paneport.Core/Prefixes/` |
| The section's view model, one for the app, which forgets its result when a game starts or ends | `src/Paneport.Core/ViewModels/SavesSection.cs`, `AppServices.Saves` |
| The section on the pages | `src/Paneport.UI/Views/SettingsPage.axaml`, `src/Paneport.Core/ViewModels/Shelf/SettingsPageViewModel.cs` |
| The button before a removal, and the export on a title's page | `TitleQuestion.cs`, `TitleSide.cs`, `AddedTitleSide.cs` and `SteamTitleSide.cs` in `src/Paneport.Core/ViewModels/Shelf/`, `src/Paneport.iOS/Pages/QuestionAlert.cs` |
| The iOS head's exporter, over the container, `PhysicalPrefixFiles`, `DeviceFreeSpace.Of`, the work gate, the file manager, the Steam library, the copy hold and the template's folder in the bundle | `src/Paneport.iOS/CompositionRoot.cs`, `AppServices.SaveExporter` |
| The folders in the layout | `StorageLayout.Saves` and `StorageLayout.Caches`, whose subfolder `save-export` is `SaveExporter.StagingFolderName` |

## 7. Not verified on a device

- That the Files app shows `Saves` under Paneport and the export folders inside it, which is acceptance step 14 of L7.
- That a rename from `Library/Caches/Paneport/save-export/` into `Documents/Saves/` takes one step on the device. Both are in the app container, which iOS keeps on one volume, and the tests rename between two folders of one volume, but no device has run it.
- How long the list and the copy take with a real library, and what iOS does with an export that is running when the app goes to the background. The copy hold asks for time in the background; after that time the system suspends the app, and the export goes on when the player comes back. If the system ends the app instead, the next export sweeps the staging folder that stayed. If iOS purges the caches folder while the export runs, the renames fail and the export reports the failure; nothing was added to the Saves folder.
- That `DeviceFreeSpace.Of` answers for the volume of `Documents/`, as it does for the importer.
- That a prefix in use still has real folders where Wine puts a game's saves. A game that makes a link of its own, or a `HOME` that is not empty at run time, would put saves where the export does not look; the result's count of links shows it.
- That the saves of real games are in the export.

## 8. Not built

- Restoring or importing an export into a prefix or a title's folder. The Files app cannot reach them, so a restore needs a flow of its own, and it must allow for the modification times and file modes that a copy does not keep.
- An export of one game from anywhere but the question before its removal. A title's page has no button of its own for it, and no Cancel; the settings have the Cancel.
- A list of what an export left out, and a message when an export ends while the player is elsewhere.
- Saves in other places of drive C, branches of the registry outside `Software`, and putting `registry.reg` back into a prefix. What an export takes beside the user folder is in section 9.6.
- A button that opens the Files app, an export on a schedule, and a check of the saves' size before the user taps.
- Cloud saves (C-0007 section 7). When they work, the notice and the export are revisited.

## 9. What the games wrote into their own folders (S8.5.30)

C-0004 1.15 lets the export take more than the user folder. recelilious was asked on 2027-01-01 whether it should take along the files that a game wrote itself, answered "要，先起草" ("yes, draft it first"), read the Chinese text of the change and accepted it on the same day. Two larger drafts came before this one: the first had a rule for every rare case, the second counted files before a removal and changed the folders of the export. This one keeps the export and the question as they were and adds to them. Putting an export back is not part of it. Sections 9.1 to 9.6 say what is built.

### 9.1 What the player gets

1. "Export saves" in Settings also copies what the games wrote into their own folders, where RPG Maker, Ren'Py and many small games keep their saves.
2. On the native pages, the question before a game is removed has one button more, "Export saves first". It exports that one game.

From each prefix go along the registry entries of programs and three more places of drive C (section 9.6, S8.5.31).

### 9.2 What a game wrote

The file manager knows already which titles there are and which files of a title the manifests name. So the list is a part of the file manager (`FileManager.Written.cs`) behind the interface `IWrittenFiles`, and the exporter asks it. The rules of the file manager and the list read the manifests through one method, the installed ones and those of an unfinished update, so the two cannot disagree on whose a file is. The titles are those of the file manager's places ([file-manager.md](file-manager.md) section 1): the installed Steam titles and the added titles, without the check program. The list only reads. Like every listing it waits until the file manager has put right what an ended run of the app left.

| Title | A file of its folder is in the export when |
|---|---|
| From Steam | no manifest names it; or one does, the file is not larger than 1 MiB and is no program file, and its content is not what a manifest gives |
| Added from a file | its time of change is later than the arrival of the title (`LastUse.Arrived` in `last-used.json`, kept since 2026-12-25 and set after the import has put the files in their place) |

- **No program file is taken.** A file that a manifest names and that ends in `.exe`, `.dll` or `.sys` is left out without a look and is not counted. Every file that begins with `MZ`, under whatever name, stays too, in both kinds of title.
- **The comparison reads small files only.** A file of exactly 1 MiB is still small. Where no manifest that names it gives its size, it has changed, and nothing is read for that. Otherwise it is held against the checksums of its chunks, as `ProgramFilesCheck.CompareContent` does, for each manifest that gives this size, and one that is the same makes it Steam's. So of a file that two manifests name, as during an update, either content counts as Steam's; each manifest gets a plan of its own for that. A name that a manifest gives only as a link counts as one with another size.
- **Larger files of Steam's** stay in the app and are never opened. The result counts those that look changed: no manifest that names the file gives its size, or its time of change is at least a second after the last update of the title, a time that is kept in whole seconds. While an update is put into place, its files are there already with newer times, so then only the size counts.
- **Where the app cannot tell** which files came with a title: an app manifest cannot be read or names no depot, a depot's manifest is missing or damaged or gives no install plan, an unfinished download or one of its manifests cannot be read, an added title has no `Arrived`, or a folder or a file of the title cannot be read. An unfinished download whose manifest has not come yet has brought no file and is no reason. Nothing of that folder is taken, the other titles are listed as ever, and the result names the games. Where the player added every one of them, it also names the way out, which is to share the files from the Files page. Of a Steam title every file then counts as Steam's, and that page shares none.
- **An added title whose `Arrived` is uncertain** is later than the present time, or was played before it: the phone's clock was ahead at the import, or behind at that play. The time stays, and the play marks it (`arrivedUncertain` in `last-used.json`) until the title is added anew. What is later than it is taken, and the result names the game as above, because the game may have written more.
- **An app manifest that cannot be read** leaves its title without a place of the file manager's, so nothing says which folder is its own and nothing of a folder is taken for it. Each `appmanifest_<id>.acf` of `steamapps` that `InstalledTitles` cannot read is one title that could not be told apart, named `App <id>`, in the export of everything and in that of the title.
- **A file that the file manager moves** into an added title's folder from elsewhere keeps its old time, so the file manager gives it the time of the move. A move within the title keeps the times, a link is neither followed nor changed, and a folder keeps its time. The times are set after the last rename and before the run is marked as done, so that an end of the app in between takes the move back. Where a time cannot be set, the move stands and the log names the kind of failure. What the file manager copies, imports or unzips has a new time already.
- **Left out by their names, without regard to case** (`WrittenRules.cs`): logs (`*.log`, `log.txt`, `traceback.txt`, `errors.txt`, `output_log.txt`, `*.dmp`, the folders `Crashes` and `Crashpad`); caches (`GPUCache`, `Code Cache`, `DawnCache`, `GrShaderCache`, `ShaderCache`, `shader_cache`, `Service Worker/CacheStorage`, `com.unity.addressables`, `*.upipelinecache`, and `game/cache` where a folder `renpy` stands beside `game`, because Ren'Py keeps compiled code there and other games may keep saves under that name); the files that `ValveCacheTable` names (names that begin with `ssfn`, `local.vdf`, and `config.vdf` and `loginusers.vdf` in a folder `config`) and its data folders below a user folder; and `steam_autocloud.vdf`. A folder of the table stays out with all it holds, at any depth.
- **Valve's client in a title's folder.** A folder that holds `steam.exe` and `steamclient.dll` or `steamclient64.dll`, without regard to case, is the client, which keeps sign-ins and the account's number in files of many names. Nothing of it is taken, and the walk goes on only into its folder `steamapps/common`, which holds its games. Beside that folder the client keeps app manifests of its own, which name the account. All this holds also where the client is the title's own folder.
- **Links** are neither followed nor copied. A link is counted where its title has a file to copy.
- **Folders** come only where they are above a taken file.
- **Nothing else is left out by its size**, and what the player added to a game, such as a mod, comes along without its program files. The check of the free space and Cancel are there as for the prefixes.
- **No update ends while the export runs.** The export holds the downloads as the start of a game does (`ISteamLibrary.HoldAsync`), from before the list is made until it has ended. An update that has begun to put its files in place ends first. The other downloads wait with a line that says why, and go on by themselves.

The user's folder of each prefix is copied as before, whole but for the data folders of Valve's client.

**What was put aside.** An install or an update moves what is not Paneport's and stands in its way to `library/.paneport/kept/steam-<appid>/<n>/` ([library-and-downloads.md](library-and-downloads.md) sections 6 and 11): a save that a new build ships under the same name, or a whole old game folder. No page shows that folder and a removal deletes it, so the list of an installed Steam title takes from it too, by the same rules, and counts larger files in the same sum. It changes nothing there. Where the title's files cannot be told apart, nothing is taken from there either. Where something below `kept/steam-<appid>/` cannot be read, nothing of that folder is taken and the result names the game, but what was found in the title's own folder is exported.

Each `<n>/` is laid out like the title's folder, so a manifest names a put-aside file when the file's path below `<n>/` is the manifest's path. Builds before this layout put a whole old game folder at `<n>/<the folder's name>/`; where no manifest names the whole path and it begins with that name, the path below the name is looked up. A single file of the old layout lies at `<n>/<name>`. Only files that the installed version did not name were moved then, and what this section says of a file that was put aside by itself holds for it. The rules that go by the folders above a file cannot hold for it, because those folders are lost: a file from a cache folder is taken. Only `config.vdf` and `loginusers.vdf` stay out wherever they lie directly in `<n>/`, because Valve's client keeps a sign-in and account names under those names in its folder `config`.

A file is put aside by itself when its `<n>/` holds exactly one file, whatever folders are above it there. A larger file that a manifest names is counted when it was put aside by itself, because it differed from the file that took its place, or when no manifest that names it gives its size. A file that no manifest names is taken whatever its size when it was put aside by itself, because it is the player's. Where its `<n>/` holds several files, it is taken only up to 1 MiB, and a larger one, unless it is a program file by its name, is counted among the larger files: it may be game data of another build.

The rules that leave folders and files out go by the paths below `<n>/`. `game/cache` and Valve's client are told by what stands beside them, and for that what stands at the same place in the title's folder counts too, since a single file is put aside without its neighbours.

This knows only what the installed manifests and those of an unfinished update say. A file of at most 1 MiB that no such manifest names, as in an old game folder of another build, is taken like a file that the game wrote, and so is a small file of another build under a name that is still used. A title that is not installed has no manifests, and nothing of its `kept/` folder is taken until it is installed.

### 9.3 The folders

Each source gets a new folder in `Documents/Saves/`, named for it and the time, is copied into the staging folder first and renamed in one step. A prefix is a source (`shared-20270102T152030Z`), and so is each title with something to copy (`My Game-20270102T152030Z`).

What was put aside from a title is the folder `kept` inside the title's, with the numbers of `kept/` below it and the folders below those, such as `kept/1/data/profile.dat`. Where the game's own files in the export have that name, and for the second app of a shared install folder, it is `kept-2`, or the next free number. A title of which only something put aside is to be copied gets its folder too.

A title's folder has the name that the library shows, without control characters, lone surrogates and `\ / : * ? " < > |`, without spaces and dots at its ends, and cut between two characters to at most 200 bytes of UTF-8. Where nothing of the name is left, or Windows would not take what is left with the time, as for `CON.x`, the folder is named for the title's identity (`steam-<appid>` or `local-<slug>`). Two titles of one name get a number, also within one export; names that differ only in case are one name.

The export of one title holds its folder, where there is something to copy in it, and what it takes of its own prefix, where something in that did not come with it (section 9.6). That one is named for the prefix. An export of everything copies every user folder, also an empty one. Two Steam apps that share one install folder have one folder in the export.

### 9.4 Before a title is removed

The question before a removal stays word for word where nothing can be exported. On a title's native page it gets a button above the others, "Export saves first" (先导出存档). In the alert the buttons are added in the order Cancel, this one, the other, yes, and iOS puts Cancel last in a column.

- The button answers the question with no and exports this one title. While the export runs, the page shows "Copying the saves." (正在拷贝存档。) above what its line says anyway, and a bar. The main button stays as it is, so a game can be started during an export, as before. The page has no Cancel; the settings have it while any export runs.
- The result stands on the line in the words that the settings use, such as "Exported 1 folder: 12 files, 3.4 MB. Open the Files app and look in Paneport, in the Saves folder." It shows while the title is on the phone and the page is neither busy nor has a bar of its own, so that a removal, a start or a download says its own. It stays until another export starts, a game starts or ends, or the app ends. A result from before a game was played would read as the state of its saves, so the app forgets it then (`SavesSection.Forget`), on the pages and in the settings. An export during which a game started or ended says so at the end of its result: "A game was running during the export, so its newest saves may be missing." (导出时有游戏在运行，它最新的存档可能没有带上。) A failure and a cancel are not forgotten, because they may have come while the game was on the screen; they stay until another export starts. A page that was left and is opened again shows the export that runs, or its result, from the start. The page of another title shows nothing of it.
- Nothing is removed. The player taps "Remove from this iPhone" again when the export is there.
- Where nothing of the game's own folder was copied, the line says "Paneport found nothing new in this game's folder." (这个游戏的文件夹里没有找到新的文件。) Where the export made no folder at all, "There is nothing to export." (没有可以导出的。) stands before it. Where it copied the user folder of a prefix of its own, "Exported" and what follows it stand before it, so that a title with Windows files of its own does not read as if the game's saves were in the export. Where the folder could not be told apart, or a large file looks changed, that is said in its place.
- For a game that was added, every export of it also says "Saves that were there when you added the game are not exported. You can share them from the Files page." (添加游戏时就在里面的存档不会导出，可以在“文件”页里自己共享出来。) An import can move the only copies into the game's folder. It is not said where the folder could not be told apart, nor after a cancel or a failure.
- A title with Windows files of its own has two ways to be removed, so its question has four buttons. Its text gets one sentence: "Of its Windows files, an export takes only the user folder, the registry and the shared folders." (系统环境里只会导出用户文件夹、注册表和公用文件夹。)
- A removal and an export never run at the same time. Every removal of a title, with or without Windows files of its own, takes the work gate until the title has gone or stays (`GameSessionController.TryKeepReadersOut`). While anything reads the files, an export or a run of the file manager, the yes removes nothing, and the page says "Files are being copied or exported. Remove the game when that is done." (`TitleTexts.FilesAreRead`). An export that starts during a removal waits for its end. A Steam title in a head without games has no gate and is removed as before.
- While an export runs, of anything, the native page does not ask at all: the tap on "Remove from this iPhone" gives that sentence in place of the question, so the new button is never there for a second export. The sentence goes when the export ends, also when the page was away then. Where a question stood already when the settings started an export, its first button does not cancel that export. It asks again, which gives the sentence. An added title's page shows the sentence also where its line says something else, above that.
- The export takes `ICopyHold`, so that the screen stays on.
- The two Avalonia pages of the developer mode keep today's question and lines. Their yes is refused by the gate like any other. The desktop head has no exporter, so no button is there.

Classes: `SavesSection` runs an export, shows its progress and puts the result into words. The app has one (`AppServices.Saves`), which the settings and the titles' pages share. It keeps the title that its last export was for. A title's page shows the line, the bar and the result of its own export only. The settings show every export while it runs, and afterwards the result of an export of everything (`SettingsMessage`). `ISaveExporter.ExportAsync` takes an optional title. `TitleQuestion.First` and `QuestionAlert` make the fourth button, and `TitleSide`, the base of the two title sides, the line and the bar.

### 9.5 What the app says

| Text | English | Chinese |
|---|---|---|
| `SaveTexts.ExportExplained` | Export copies what your games saved, in the Windows user folder, in their own folders, in the registry and in the shared folders of Windows, to the Saves folder of Paneport in the Files app. A copy there can go into your device backup, or you can move it elsewhere. Saves in other places are not copied. Saves that were already in a game's folder when you added it are not copied either. An export can also hold the sign-in of another game launcher, so do not give the whole folder to others. | 导出会把游戏存在 Windows 用户文件夹、自己的文件夹、注册表和 Windows 公用文件夹里的内容拷到“文件”应用里 Paneport 的 Saves 文件夹。放在那里的副本能进设备备份，也可以挪到别处。其他地方的存档不会拷贝。添加游戏时就在游戏文件夹里的存档也不会拷贝。导出的内容里可能有其他游戏平台的登录信息，不要整个发给别人。 |
| `SaveTexts.ExportFirst` (new) | Export saves first | 先导出存档 |
| `SaveTexts.NothingOfTitle` (new) | There is nothing to export. | 没有可以导出的。 |
| `SaveTexts.NothingNew` (new) | Paneport found nothing new in this game's folder. | 这个游戏的文件夹里没有找到新的文件。 |
| `SaveTexts.OldSavesStay` (new) | Saves that were there when you added the game are not exported. You can share them from the Files page. | 添加游戏时就在里面的存档不会导出，可以在“文件”页里自己共享出来。 |
| `SaveTexts.PlayedMeanwhile` (new) | A game was running during the export, so its newest saves may be missing. | 导出时有游戏在运行，它最新的存档可能没有带上。 |
| `TitlePageTexts.OtherSavesNotExported` (new) | Of its Windows files, an export takes only the user folder, the registry and the shared folders. | 系统环境里只会导出用户文件夹、注册表和公用文件夹。 |
| `SaveTexts.GamesNotRead` (new) | Not everything was copied from the folder of these games: My Game. Paneport could not tell their saves from the other files. Where the player added every one of them: You can share them from the Files page. | 这些游戏的文件夹没有全部拷贝：My Game。Paneport 分不清里面哪些是存档。自己添加的游戏则是：……分不清里面哪些是存档，可以在“文件”页里自己共享出来。 |
| `SaveTexts.LargeFilesStay` (new) | 1 large file of a game may have changed and was not copied. With more: 2 large files of games may have changed and were not copied. | 有 1 个游戏大文件可能改过，没有拷贝。 |
| `SaveTexts.RegistryNotRead` (new) | Some registry entries could not be read and were not copied. | 注册表里有些内容读不出来，没有拷贝。 |
| `DownloadTexts.WaitingForExport` (new) | Waiting until the saves are copied | 等存档拷贝完 |
| `HelpTexts.SavesAnswer` | When you remove a game, the saves in its folder go with it. You can export them first: the question before the removal has a button for it. Nothing backs up saves by itself. "Export saves" in Settings copies what your games saved in their own folders and in the usual places of Windows to the Files app. Saves in other places are not copied. What is in a game's folder can also be shared from the Files page, apart from files that Steam installed. | 删除游戏时，放在游戏文件夹里的存档会一起删掉。删除前的提问里有“先导出存档”，可以先导出来。存档没有自动备份。设置里的“导出存档”会把游戏存在自己文件夹和 Windows 常用位置里的内容拷到“文件”应用。其他地方的存档不会拷贝。游戏文件夹里的文件也可以在“文件”页里自己共享，Steam 装的除外。 |

In a result, the games that were not read and the large files stand after the sentences of what was exported and of the links. Where nothing was exported, they stand alone, in place of "nothing to export". That registry entries could not be read stands right after them, also in place of "nothing to export", but it says nothing of a game's own folder. So of one title with no folder, "There is nothing to export." stands before it, and that nothing new was found after it. What is said of one title's own folder and of the saves that came with it stands after that, and a game that ran during the export last. Several names are joined with ", " in English and "、" in Chinese.

The pages of the web site on deleting Paneport and on questions change when a test build has the new export.

### 9.6 The second step (S8.5.31)

From each prefix an export also takes the registry entries of programs, and what programs wrote in three more places of drive C. Many games keep their progress in the registry. It is lost when a title is removed together with its own Windows files, and when the app is removed. This section says what is built. `PrefixExtras` reads it, `PrefixSaveRules` has the table of what stays and `RegistryFile` writes `registry.reg`.

**In the folder of a prefix,** beside what the user folder holds, lie:

| Name | What it is |
|---|---|
| `registry.reg` | The registry entries, in one file that Windows can import |
| `drive_c/` | `users/Public/`, `ProgramData/` and `windows/`, each at its place of drive C, with the files that are taken and the folders above them. An empty folder does not come along |

Each is there only when it has something in it. A link in the three places is counted with the others only where a file of one of them is taken. Where the user folder itself has something of that name, in any case of its letters, it becomes `registry-2.reg` or `drive_c-2`, and so on. An export of one title takes those of its own prefix and never those of the shared one.

**What came with the prefix.** The app's bundle holds the template from which prefixes are made ([runtime-ios.md](runtime-ios.md) section 7), and the export compares with that one. It needs no record of its own.

- A file of the three places came with the prefix when the template has a file at the same path with the same content. So a `win.ini` that a program changed is taken.
- A registry value came with the prefix when the template has the same value with the same data in the same key. So of a key that the template has, only the values that a program added or changed are taken. A key without a value, and without a key below it, is taken when the template does not have that key.
- A prefix that an older template made can hold something that the newer one no longer has or has in another form. It is taken then. Where it is not clear, the export takes too much and not too little. The same holds for a template that cannot be read.
- What a program deleted from the registry is not in the export.

**What stays out although the template does not have it.** The names of the registry stand below `Software` and below `Software\Wow6432Node`, in `user.reg` and in `system.reg` alike. A row covers everything below its name, in any case of the letters. The code has this table in one place, `PrefixSaveRules`.

| Stays in the app | Why |
|---|---|
| `Classes` | File types and components that installers register |
| `Clients`, `Policies`, `RegisteredApplications`, `Registered Applications` | Lists and rules of Windows |
| `Wine` | Wine's own settings |
| `Valve\Steam` | Names the account (C-0007 section 3). Everything else below `Valve` is taken |
| `dotnet`, and below `Microsoft`: `.NETFramework`, `NET Framework Setup`, `ASP.NET`, `Fusion`, `MSBuild`, `VisualStudio`, `DevDiv`, `DirectX`, `XNA`, `Updates` | What the installers of .NET, Visual C++, DirectX and XNA write |
| Below `Microsoft`: `ActiveMovie`, `Installer`, `PCHealth`, `Windows Error Reporting` | What Wine writes for a program that keeps nothing: the list of DirectShow filters, what an installer puts on record for the user, and the programs that want no error reports |
| `NVIDIA Corporation` | DXMT makes a key there whenever a 64-bit program draws, so without this row nearly every game would get a `registry.reg` with nothing in it. NVIDIA's installers write there too |
| Below `Microsoft`: `SystemCertificates`, `EnterpriseCertificates` | The certificates that Windows trusts. An import must never add one to another computer, so they stand here although the template has both names |
| Below `Microsoft`: `Windows`, `Windows NT`, and each name that stands directly below `Microsoft` in the template, in either file and either view | Windows' own branches, with the lists of installed programs and the data of installers. Any other name below `Microsoft` is taken, because games of Microsoft keep their keys there |
| `C:\ProgramData\Steam`, and the data folders of Valve's client below `C:\users\Public` | They can hold a sign-in (C-0007 section 3). The file manager hides them too |
| `C:\ProgramData\Package Cache`, `C:\ProgramData\Microsoft\Windows`, `C:\ProgramData\Microsoft\NetFramework` | Copies of installers, the Start menu and data of .NET |
| In `C:\windows`, every file but `.ini`, `.cfg`, `.sav` and `.dat` directly in it, and every folder | Windows' own files. The export does not list those folders, so a temporary file in them that goes meanwhile does not fail it |

Outside `Software` no key is taken.

**The form of `registry.reg`.** The first line is `Windows Registry Editor Version 5.00`. The text is UTF-16LE with a byte order mark and ends its lines with CR and LF. The user's part stands below `HKEY_CURRENT_USER` and the machine's below `HKEY_LOCAL_MACHINE`; the keys below `Wow6432Node` keep their path. Wine keeps the two parts as text, which `RegistryAdditions.TryRead` reads already.

| Data | Written as |
|---|---|
| A string (`REG_SZ`) that ends with one zero and holds no control character | `"text"`, with a backslash before each quote and each backslash |
| A number of 32 bits (`REG_DWORD`) with four bytes | `dword:` and eight digits |
| Bytes (`REG_BINARY`) | `hex:` and the bytes |
| Everything else, also a string with a line end or a zero in it, a number of another length and a type without a name | `hex(<type>):` and the bytes, with the type in hexadecimal |

The default value is `@`. Bytes are written 24 to a line. A string with a line end goes out as bytes because Microsoft's pages define no escape for it. Symbolic link keys stay out: Windows and Wine make them, and a `.reg` file has no form for one. So do the class names of keys.

**What cannot be read.** A registry file that cannot be opened, is a link or is not in Wine's form, a key or a value that cannot be read, and a name with a control character, which a `.reg` file cannot hold, are left out and counted. The rest still comes along, the log has the number, and the result says "Some registry entries could not be read and were not copied." (注册表里有些内容读不出来，没有拷贝。) A missing registry file counts as an empty one. A file of the three places that cannot be read fails the export, as one of the user folder does.

**A prefix with nothing new** gives neither `registry.reg` nor `drive_c/`. In the export of one title such a prefix has no folder at all, as before. That needs one repair: the template keeps its empty folders with hidden files named `.paneport-keep`, so on the iPhone every user folder holds a file. For one title, a user folder therefore counts only when it holds a file that the template does not have with the same content. Files that Windows keeps there by itself do not count either: those below `AppData/Local/Microsoft/Windows` and `AppData/Roaming/Microsoft/Windows`, such as the index of the internet cache. They are copied with the folder when something else in it, or the registry or one of the three places, counts. Files below `AppData/Local/Temp` do count, because some games keep all their saves there. So a temporary file that a game left behind can make an export without a save in it, which does less harm than the sentence that there is nothing to export. The words of a result stay as they are: where nothing of the title's own folder was copied, it still says so.

**While a game runs.** The wineserver writes each registry file through a temporary file and a rename, every 30 seconds and at the end of the session (section 3.1), so the export never reads half a file, and the last half minute of a running game can be missing. The result says already that a game ran during the export and that its newest saves may be missing. That sentence covers this too.

**The checks.** Unit tests hold the rules above. A Core test writes one sample and compares it byte for byte with a file of the repository, `tests/win32/programs/registry_import.reg`. The harness cases `registry_import` and `x86_registry_import` import that same file with Wine's `reg.exe` and read each value back with its type and its bytes. Their program writes to the registry, so it must not run on a computer that somebody uses. On a Windows runner of GitHub, `reg.exe` imported the file on 2027-01-01 and the program found every value (run 53190788024).

What Wine and DXMT write by themselves was looked up in two ways on 2027-01-01. Of the 188 files of Wine's sources that write to the registry, those that write below `Software` gave three more names of the table: `Installer`, `PCHealth` and `Windows Error Reporting`. Then every case of single mode ran on GitHub's Mac, with a program that calls what games call of Windows and keeps nothing, and each prefix was compared with the template afterwards (run 53192767274, red only because that program had no expected text that matched). That gave the row of DXMT, which the sources of Wine cannot show. Nothing else that an export would take was new: no file in `C:\users\Public`, `C:\ProgramData` or `C:\windows`, and no registry entry but the one that a test program writes on purpose. What Wine writes below `Wine`, `Microsoft\Windows` and `Microsoft\Windows NT`, such as its fonts and sound devices, was there and stays by the table. Not looked at were the mode with the JIT pool, real installers, and the modules that only the iPhone has. This has to be looked at again when a fork gets a new base.

**Limits.**

- Progress that a game keeps in a branch of the table, such as a value below `Software\Microsoft\Windows`, stays in the app.
- An `.ini` file directly in `C:\windows` stays as the prefix has it ([runtime-ios.md](runtime-ios.md) section 7). Any other file there that a program changed and that the template brings goes back to the template's when an update of the app brings a new template. Only an export from before it has the change.
- Nothing puts an export back. On a computer a double click on `registry.reg` adds its entries to the registry of that computer and replaces values that are there, also an installation path that the same game wrote. The part below `HKEY_LOCAL_MACHINE` needs an administrator.
- Of sign-ins only those of Valve's client stay in the app. What another launcher keeps in the user folder, the registry or `ProgramData` comes along, and the settings say so. The table has no list of launchers.
- Programs that are no games write to the registry and to these folders too, and that comes along.

Not built: a setting for any of this, a list of what was left out, and a new folder in `Documents`.

### 9.7 Tests

The tests have invented names, manifests made by the tests and files planted with set times. None waits for a time to pass.

| Rule | Test |
|---|---|
| A file that no manifest names is taken, with the folders above it and no other | `FileWrittenTests.AFileThatNoManifestNamesIsTakenWithTheFoldersAboveIt` |
| A small file of Steam's is taken only when its content differs, and 1 MiB is still small | `FileWrittenTests.ASmallFileOfSteamsIsTakenOnlyWhenItsContentDiffers`, `TheLimitIsOneMebibyte` |
| Either content of a file that two manifests or two depots name is Steam's, and so is what an unfinished update brought | `EitherContentOfAFileThatTwoManifestsNameIsSteams`, `EitherContentOfAFileThatTwoDepotsNameIsSteams`, `AFileThatAnUnfinishedUpdateBroughtIsSteams` |
| A program file of Steam's is neither taken nor counted, and a program under any name stays | `AProgramFileOfSteamsIsNeverTakenNorCounted`, `AProgramUnderAnyNameStaysInTheApp` |
| A larger file of Steam's is counted by its size or time and never opened; during a commit only the size counts; a small file changed before an update is still taken | `ALargeFileIsCountedByItsSizeOrItsTimeAndNeverOpened` (the large files are held closed to every opening), `WhileAnUpdateIsPutInPlaceTheTimeOfALargeFileSaysNothing`, `AFileChangedBeforeAnUpdateIsStillTaken` |
| Where it cannot be told, nothing of that title is taken and the others are listed | `AManifestThatCannotBeReadMakesTheTitleUnknown`, `AnAddedTitleWithoutItsArrivalIsUnknown`, `AFolderThatCannotBeListedMakesOnlyItsTitleUnknown`, `AFileThatCannotBeOpenedMakesItsTitleUnknown` |
| An added title gives what is newer than its arrival | `AnAddedTitleGivesWhatIsNewerThanItsArrival` |
| Each entry of the table stays, and a name that only looks like one is taken; `game/cache` stays only beside a folder `renpy` | `EachRowOfTheTableStaysInTheApp`, `NamesThatOnlyLookLikeTheTablesAreTaken`, `GameCacheStaysOnlyBesideAFolderOfRenPy` |
| Nothing of Valve's client is taken but what lies among its games, and one of its files alone makes no client | `OfValvesClientOnlyWhatLiesAmongItsGamesIsLookedAt`, `OneFileOfTheClientAloneMakesNoClient` |
| A title whose app manifest cannot be read is named and gives nothing | `AnAppManifestThatCannotBeReadNamesItsTitle` |
| A link is counted and not followed, an open file is taken, one title can be asked for, the list changes nothing and can be cancelled, and its log names nothing | `ALinkIsCountedAndNeverFollowed`, `AFileThatAnotherHasOpenToWriteIsTaken`, `OneTitleAloneIsListed`, `TheListChangesNothingAndStopsWhenItIsCancelled`, `TheLogNamesNothing` |
| A move into an added title from elsewhere dates the files, and no other move does; an end of the app while they are dated takes the move back | `FileMoveTimeTests`, `FileRunEndTests.AMoveThatTheSystemEndsWhileItDatesTheFilesIsTakenBack` |
| The folders' names, also two of one name and names that Windows does not take | `SaveExporterTitlesTests.EachTitleWithSomethingToCopyGetsAFolderUnderItsName`, `TwoTitlesOfOneNameGetANumberInOneExport`, `ANameIsMadeValidForWindowsOrGivesWayToTheIdentity` |
| The export of one title, with and without Windows files of its own, and no folder for a user folder without a file | `TheExportOfOneTitleHoldsItsFolderAndItsOwnWindowsFiles`, `AUserFolderWithoutAFileIsNoSourceOfOneTitle`, `SaveExporterTests.TheExportOfOneTitleHoldsOnlyTheWindowsFilesOfItsOwn` |
| The Files page is named only where it can share the files of every game that was not read | `SaveExporterTitlesTests.TheFilesPageCanShareOnlyWhereEveryUnreadGameWasAdded` |
| The originals stay, the result says what was left, the space counts all sources with a smaller margin for one title, and the file manager's list is what is copied | `SaveExporterTitlesTests.TheOriginalsStayAsTheyAre`, `WhatCouldNotBeToldApartAndWhatStayedIsInTheResult`, `TheFilesOfTheTitlesCountForTheFreeSpace`, `TheFilesThatTheFileManagerListsAreExported` |
| The holds, their order and their release after a failure and a cancel | `TheDownloadsWaitFromTheListToTheLastFile`, `AnExportThatWaitsForARemovalDoesNotHoldTheDownloads`, `TheScreenStaysOnWhileAnExportRuns`, `ACancelWhileTheDownloadsStopEndsTheExport` |
| No title is removed while files are read, and an export waits for a removal | `RemovalUnderTheGateTests.NoTitleIsRemovedWhileFilesAreRead`, `AnExportWaitsUntilAnAddedTitleIsGone`, `AnExportWaitsUntilASteamTitleIsGone`, `ASteamTitleWithoutGamesIsRemovedAsBefore` |
| The question has the button only where something can be exported | `TitleExportTests.TheQuestionHasTheExportAboveTheOthers`, `WithoutAnExporterTheQuestionIsTodays` |
| The export on both kinds of page: running, its result, cancelled, failed, without space, nothing found, left and opened again, and not that of another title | `TitleExportTests.TheExportRunsOnThePageAndRemovesNothing`, `ACancelledAndAFailedExportSaySo`, `NothingFoundIsSaid`, `AnExportThatRunsIsFoundAgain`, `AnotherTitlesExportDoesNotShow` |
| A removal during an export asks nothing, and the export that runs is not cancelled | `TitleExportTests.WhileAnExportRunsTheRemovalAsksNothing`, `AnotherAnswerStaysWhenAnExportEnds`, `TheExportOfAQuestionThatStoodDoesNotCancelTheOneThatRuns`, `AfterTheExportTheTitleCanBeRemoved` |
| A result is forgotten when a game starts and ends, an export during which one ran says so, and a failure stays | `TitleExportTests.AResultFromBeforeAGameWasPlayedIsGone`, `SavesSectionTests.ForgetEmptiesTheResult`, `AnExportDuringWhichAGameRanSaysSo`, `AFailureIsNotForgotten` |
| The words of the result, and one export for the settings and the pages | `SavesSectionTests.AnExportOfOneTitleThatFoundNothingSaysSo`, `TheExportOfAnAddedGameAlwaysSaysThatOldSavesStay`, `AfterAFailedOrACancelledExportNothingIsSaidOfOldSaves`, `WindowsFilesAloneDoNotReadAsTheSavesOfTheGame`, `WhatCouldNotBeToldApartAndWhatStayedIsSaid`, `AnExportOfOneTitleBelongsToTheTitle`, `FrameTests.TheSettingsAndTheTitlesShareOneExport`, `SettingsPageTests.TheSettingsShowATitlesExportWhileItRunsAndCanCancelIt`, `TheResultOfATitlesExportIsNotTheSettings` |
| What of a prefix goes into the file and in which form, type by type, with the sample of the harness byte for byte | `RegistryFileTests.TheSampleOfTheRepositoryIsWhatTheWriterWrites`, `EachKindOfDataHasItsForm` |
| Only what the template lacks is written, and each row of the table stays, in both views and in any case | `WhatTheTemplateHasStaysAndWhatIsNewOrChangedComes`, `EachRowOfTheTableStays`, `NamesThatOnlyLookLikeTheTablesAreTaken`, `ANameOfMicrosoftInTheTemplateStaysEverywhere`, `KeysOutsideSoftwareAndLinksStay`, `NothingNewGivesNoFile` |
| What cannot be read or written is left out and counted | `WhatCannotBeReadIsCountedAndTheRestComes`, `SaveExporterPrefixTests.ARegistryThatCannotBeReadIsCountedAndTheRestIsExported`, `ARegistryThatCannotBeReadIsSaidAlsoWithNothingToExport` |
| The folder of a prefix holds the registry and the three places beside the user folder, with numbered names where that has them, and they count for the free space | `SaveExporterPrefixTests.TheRegistryAndTheThreePlacesLieBesideTheUserFolder`, `ANameThatTheUserFolderHasGetsANumber`, `TheNewFilesCountForTheFreeSpace` |
| What came with the prefix stays, and so does what the table names; a link is not entered and nothing in a prefix changes | `WhatCameWithThePrefixStays`, `OfWindowsOnlySettingsAndSavesDirectlyInItAreTaken`, `WhatInstallersAndValvesClientKeepStays`, `APlaceThatIsALinkIsNotEntered`, `ThePrefixIsNotChanged` |
| One title takes its own prefix only, and none where nothing in it is new; a prefix without a user folder still gives its registry | `TheExportOfOneTitleTakesItsOwnPrefixOnly`, `APrefixWithNothingNewIsNoSourceOfOneTitle`, `APrefixWithoutAUserFolderStillGivesItsRegistry` |
| The result says that registry entries could not be read | `SavesSectionTests.WhatOfTheRegistryCouldNotBeReadIsSaid` |

The picture `title-export` shows a title's page after the export from its question. The walk of the native pages asks again, answers with the first button and waits for the result. Both run over an exporter of samples (`SampleSaveExporter`), which touches no file.

**Only the phone can show:** how long the list takes with a real library, for which each prefix's `C:\users\Public` and `C:\ProgramData` are listed whole; that the saves of real games are in the export; what iOS does with a long export when the app leaves the screen.

### 9.8 Limits

- Progress that a game writes over a file of its own that is larger than 1 MiB stays in the app. One that was changed before the last update and kept its size is not counted either.
- Saves that were in an added game's folder when it came are part of what it came with, until the game writes to them. So is a file that a game copies from one of those and that keeps the old time. Each export of that one game says so.
- What an install or update put aside goes with the title when it is removed. Only an export from before that has it.
- Files of Steam's that no manifest names any more come along, as the file manager shares them: what a failed and then cancelled update left in the folder, and what the player or a tool renamed or copied inside it. So does a settings file that Steam tells an update to leave alone, in the form of the older version.
- A Steam title whose app manifest cannot be read is no place of the file manager's. The export takes nothing from its folder and can name it by its app ID only, and the Files page does not show it.
- Two Steam apps can have one install folder. When the app manifest of one of them is damaged, the export names that app and says that nothing was copied from its folder. That is not true then: its files lie in the other's folder, and there they count as files that no manifest names, whatever their size ([file-manager.md](file-manager.md) section 7).
- An update replaces a file that the game changed when the new version gives it another content and the manifest gives it as larger than 1 MiB, and every file when the manifests of the installed version are missing or damaged ([library-and-downloads.md](library-and-downloads.md) section 11). Then only an export from before the update has the progress.
- A game that its own installer put on drive C, and one that saves in a folder of its own directly on drive C, are not covered. The file manager reaches them.
- A game that unpacks or downloads data into its folder brings that into the export.
- Valve's client is known by its program and one of its libraries in one folder. A folder of it that lies elsewhere, such as a copy of `userdata` alone, is taken as any other.
- An export while a game runs can catch a save half written.

## 10. Sources

- C-0004 section 4 and its change log entries 1.5, 1.6 and 1.15, C-0007 section 7, C-0009 section 4 (the Info.plist keys), and plan decision D10.
- The code of this repository: `GameImporter` for the staging and rename pattern, `PrefixInstaller` for the file operations and the naming rule. No outside code or document was consulted.
