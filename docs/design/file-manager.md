# File manager

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-27T03:20Z |

Back to the [design index](README.md).

This document records the rules of the file manager and its work on files, as `src/Paneport.Core/Files/` has them (stage S8.5.9). It applies C-0004 1.11 section 4, "File manager", and what 1.15 says there of the export of the saves. Where this document and a contract differ, the [contracts](../contracts/README.md) win. The pages over these rules are in [native-pages.md](native-pages.md) section 24; opening a text file and starting a program from a file come later.

A mistake here deletes a player's saves. Where a rule left something open, the code takes the answer that deletes and replaces less.

## 1. Places

| Order | Place | Folder |
|---|---|---|
| 1 | Each installed Steam title and each added title, by name | `library/steamapps/common/<folder>` and `library/local-<slug>` |
| 2 | Drive C of the shared prefix, then of each own prefix with the title's name | `prefixes/<name>/drive_c` |
| 3 | Imported, then Exported | `Documents/Import/`, `Documents/Saves/` |

A place is left out when its folder is not there, or when a folder on the way from the container is a link. An added title whose folder is not below `library/` is no place: the app brings the check program, whose files are not the player's to change ([session-flow.md](session-flow.md) section 2.4). Two app manifests that name one folder give one place with the files of both.

A location is a place and a path with `/`. Each name of the path has to pass `InstallPath.IsFolderName`, has to be on the disk exactly as written, and must not be a link. So nothing else of the container can be reached, and a path in another case finds nothing.

A link is a symbolic link or a junction. Where Windows programs write (the titles' folders and drive C), a name that ends in `?` is Wine's way to keep a link and counts as one. A link is not listed, followed, copied or shared. A deleted folder takes a link in it along, and never what the link points to.

## 2. Entries

Names are compared without case and without regard to the form of accents. A folder that cannot be read says so in place of its number, and has no action.

| Entry | Copy | Rename, move, delete, replace | Share |
|---|---|---|---|
| A file that an installed manifest of the Steam title names and that ends in `.exe`, `.dll` or `.sys` | Yes, not into Imported or Exported | No | No |
| Any other file that such a manifest names | Yes, not into Imported or Exported | Yes; the plan says that it is Steam's. A move into Imported or Exported is refused too | No |
| A folder that holds a file of the first row | As its files | Not as a whole. A new file may go into it | Without the files that a manifest names |
| Everything else of a title's folder | Yes | Yes | Yes |
| A place itself | Its content | No | No |
| Valve's client folder, the installer's staging folder beside it, the data folders of each user folder (`ValveCacheTable.UserDataFolders`: `AppData/{Local,LocalLow,Roaming}/Steam`) and `ProgramData/Steam` | Never listed, counted or found | | |
| A folder that could hold one of these | Without them | Not as a whole | Without them |
| `windows`, `users`, `users/paneport`, `Program Files`, `Program Files (x86)`, `ProgramData` of a drive C | Yes | Not as a whole | Yes |
| Anything below `drive_c/windows` | Yes | Yes; the plan says that it is Windows' | Yes |

"A folder that could hold one" goes by the path, whether or not a Valve folder is there: `users/<name>`, `AppData` and its three folders stay as they are. Nothing may come to lie at a path of Valve's: a copy, move, import, rename or archive that would put something there is refused.

**Three files come into the folder of a Steam title by no way at all:** `steam_appid.txt`, `steam_api.dll` and `steam_api64.dll`, which decide how a game connects to Steam (C-0004 section 4, C-0007 section 5). A copy, a move, an import, a new name or an archive that would put a file of such a name there is refused as a whole, also when it lies deep in a folder, when one is there already, and when it comes from another folder of the same title. What may be done with one that is there already, the table says. An added title may get them, as every other place may.

**One way leads a file that a manifest names into Exported:** the export of the saves takes it when it has changed, is no program file and is not larger than 1 MiB (C-0004 1.15, [save-export.md](save-export.md) section 9.2). The file manager makes the list for that export (`FileManager.ListWrittenAsync` in `FileManager.Written.cs`): it reads the manifests of the titles as its own rules do, and only reads.

A path that a manifest names as a program file stays Steam's when the file is missing, so nothing may take its name. The manifests are the installed ones and those of a download that is not finished, whose files may already be in the folder. When one of them is there and cannot be read, or no installed one is there, every file of the folder counts as named and every program file as Steam's.

## 3. When nothing changes

- While a Windows session starts or runs. `FileManager.IsSession` says when that is: in the phases of a launch from its check to its stop, and, in the device test flavor, from the moment in which the Console or the first try of Valve's client takes the one session of the app's run.
- In the folder of a Steam title that has a download, also a paused or failed one, a `download.json` on the disk, or the mark of a removal, and in that of an added title while `GameImporter` removes it.
- In drive C of a title's own Windows files while they are deleted with it (`GameSessionController.IsRemovingWindowsFiles`). The deletion makes this known and then passes the gate below, before it renames the folder.

Listing, copying out of such a title and sharing still work, also into Imported and Exported, as far as section 2 allows. A listing carries the reason, and for a download that is not finished also the title whose page settles it, to which the page of the folder leads ([native-pages.md](native-pages.md) section 24). A removal names none, because it ends by itself.

**A launch and the renames keep apart** through `FileWorkGate`, which the app has once. A launch first sets its phase and then passes the gate, before it reads or uses any file. A run holds the gate from its last look at the files until its renames are done or taken back, and that look asks once more for a session and for a title at work. So a launch waits until nothing is renamed, and no rename begins once a launch has passed. The Steam library passes nothing: its start waits for the recovery of section 4, and the renames of a run are over long before a new download puts files into place.

**A removal does not break into a work that reads.** A copy can take minutes, and it can be the one that brings the saves to safety. So every run, and every export of the saves, makes itself known to the same gate until it has read its last file (`FileWorkGate.ReadAsync`). While one is under way, no title is removed, with or without Windows files of its own (`TryKeepOut` gives nothing), and the title's page says that files are being copied or exported. A run or an export that begins during a removal waits until it is over, which takes seconds, and then finds what is there.

## 4. Work

One work runs at a time, on a worker thread, in two steps.

A **plan** changes nothing. It says why the work is refused, or how many files and bytes it takes, which names are there already, how many files "replace" would replace, whether "replace" or "keep both" is refused, and whether something is Steam's or Windows'.

A **run** takes the plan and the answer and checks everything again. It refuses with "Something changed meanwhile" when it would replace or delete a file, or touch something of Steam's or Windows', that the plan did not show.

| Work | Rule |
|---|---|
| New folder | The name that the user types, which nothing in the folder has; offered is "New folder", then " 2", " 3" |
| Rename | A name of Windows that nothing else in the folder has; the case of its own name may change |
| Copy | Entries of one folder into a folder. Into its own folder, and for two entries of one name, the next free name, "name 2.ext" |
| Move | Renames only. A folder cannot go into itself, nor be joined into a folder that holds it. Out of Imported and Exported, the names have to be names of Windows, no two of them one, as for a copy. Into them, a folder with a link in it is refused, because a move would take the link along. What comes into an added title from another place gets the time of the move, after the last rename and before the run is marked as done, so that the export of the saves does not take it for what the title came with ([save-export.md](save-export.md) section 9.2) |
| Delete | Final. The plan gives the files and the bytes |
| Import | Full paths from outside the container are copied. A path that leads into the container, also through a link, is refused, and so is a file that is only in the cloud, in whose place iOS keeps `.name.icloud` |
| Share | Gives paths. Where a folder holds a link, something of Valve's or a file that a manifest names, the path is that of a copy without it, which stays until `ReleaseShareAsync`. The plan says how many files that a manifest names stay out (`StaysOut`) |
| Unzip | Section 5 |

**Replace** joins folders of the same name and replaces files of the same name. Two entries of one folder whose names Windows takes for one do not go into a joined folder. A file and a folder never replace each other. A program file of Steam in the way refuses the whole work and says how many there are. **Keep both** gives what comes in a name of its own.

A copy, an import, an unzip and a share that makes a copy need the bytes and 256 MiB free; where the free space is not known, they go on.

**Whole or not at all.** Each run has a folder of its own, `Library/Application Support/Paneport/files/<number>/`, which goes into no backup and which iOS never empties. What a run writes goes into `new/` there first. Then it is renamed into place entry by entry, and what it replaces is renamed into `old/` right before. A delete renames the entries into `old/` and deletes them there. A rename never overwrites. A file that replaces another gets the name as the one that was there had it.

**The journal** (`FileJournal`) says what the run is about to do: every rename in its order, the folders that a move joins into others and that go when they are empty, and the apps to classify again. It is written whole, flushed to storage and read again before the first rename. Its paths are relative to the container, whose own place changes with an update of the app. **The name of its file says how far the run is:**

| File | What it means | What is left to do |
|---|---|---|
| none, or `draft` | Nothing was renamed, or everything is back | The folder goes |
| `journal` | The renames are under way, and after them the times of a move into an added title are set (section 4) | What was done is taken back |
| `done` | All renames are done | The emptied folders go, then `old/`, then the rest, and `done` last |

So one rename of that file makes a work count, and nothing that was moved aside is deleted before it.

**There is one way back** (`FileRun`), for a rename that fails and for a run that the system ended. It goes through the journal from its end. A rename was done when its origin is gone. One that replaces something was not done, or is back already, when the old entry does not lie in `old/`: then the file at the place is the player's, also when the origin has gone because the player deleted the source of a move meanwhile. What came goes back to where it came from, and then the old entry to its place. When something else has that place by now, the old entry goes beside it under the next free name, and a folder that has gone is made again. A step that fails does not stop the others. When something could not go back, the folder stays, and a journal of only those steps takes the place of the first one, in one rename. The next start of the app tries them again, and what is back stays out of its reach. Otherwise the journal goes first, and then the folder.

**The recovery** (`FileManager.RecoverAsync`) runs once, at the start of the app: every run that is not done is taken back, the latest first. The places, a listing, a plan, a run, a launch and the start of the Steam library wait for it. It only renames. What is left to delete goes afterwards: the folders of the runs, and the copies that the shares of an earlier run of the app left. A share that begins meanwhile keeps its own.

**A cancel** is taken until the last look at the files. From then on the progress says that none is taken (`FileProgress.CanCancel`). A copy and an unpacking look before every part of a file, at most a megabyte, whether they were cancelled, whether a session starts and whether the title goes to work, and end there. The device stays awake from the start of a run to its end, with the hold that the import of a game takes ([session-flow.md](session-flow.md) section 2.2).

**The copies of a share** lie in `Library/Caches/Paneport/files/` until no app reads them any more. They are lost without harm.

**Afterwards**, when something was renamed, also in a failed work: each changed Steam title is classified again (`ClassifyAgain`, which the head wires to `SteamTitleClassifier.ClassifyAsync`, because the classifier otherwise keeps this run's scan of an unchanged build), and `library/` or `prefixes/` gets its backup mark again.

**Logs** hold the kind of work, the counts and a refusal's kind or an exception's type, never a name, a path or a title.

## 5. Unzip

Zip only. The result is one new folder beside the archive: its one top folder, or one named after the archive, with " 2" when the name is there. The archive stays. The sheet that adds a program unpacks a zip of the Import folder in the same way and then deletes it, as its button says ([receiving.md](receiving.md) section 8).

A name that is marked as UTF-8 is UTF-8. Another name is read as UTF-8 when its bytes are valid UTF-8, else in a code page of Windows: 936 for simplified Chinese, 950 for traditional Chinese, 932 for Japanese, 949 for Korean. Which one, the user's program language says, and where that is none of these, the phone's first language, whatever language the app's own texts have; where neither is, it is 437. A tag that names the simplified script is simplified Chinese in every region. The program language alone would not do: an English that the user chose, also on a Chinese phone, says nothing about where an archive comes from. While the user has chosen no program language, the phone's first one decides, which is also the one that the programs take then where the app offers it ([compat-db.md](compat-db.md) section 4).

The whole archive is refused before anything is written for: an absolute path, a drive or `..`; a name that Windows does not allow; a link; two entries that would be one; a password; a method that .NET cannot read; more than 200,000 entries. .NET cuts an entry at the size that the archive states without a word, so the size and the CRC-32 of each entry are checked, and a difference stops the work.

## 6. What the tests check

| Rule | Test (`tests/Paneport.Core.Tests/Files/`) |
|---|---|
| Places, their order and what is left out | `FilePlacesTests.ThePlacesAreTheTitlesByNameThenEachDriveThenImportedAndExported`, `APlaceWhoseFolderIsNotThereIsLeftOut` |
| Nothing outside a place is reached | `APathThatCouldLeaveItsPlaceFindsNothing`, `APathInAnotherCaseThanOnTheDiskFindsNothing`, `ALinkIsNotListedNotFollowedAndNoPlace`, `ANameThatEndsInAQuestionMarkIsWinesLinkOnlyWhereWineWrites` |
| Each row of the table, as entries | `AProgramFileThatSteamInstalledCanBeCopiedAndNothingElse` to `EverythingElseOfADriveCanBeChanged` |
| Missing or damaged manifests | `WithoutTheManifestsOfATitleEveryProgramFileCountsAsSteams`, `ADamagedManifestCountsAsMissing`, `AFileInAnotherCaseThanTheManifestNamesItIsStillSteams` |
| Each row of the table, for each work | `FileWorkTests.WhatStaysIsNotRenamedMovedOrDeleted`, `EverythingElseIsRenamedMovedAndDeletedAndAskingSaysWhoseItIs`, `WhatSteamInstalledDoesNotGoWhereOtherAppsSee`, `WhatSteamInstalledCanBeCopiedWithinTheApp` |
| Program files of Steam are not replaced | `AProgramFileOfSteamIsNotReplacedAndThePlanSaysHowMany`, `AModCopiedOverAGameIsRefusedAsAWholeWhenItHoldsAProgramFileOfSteam`, `NothingTakesTheNameOfAMissingProgramFileOfSteam` |
| The three files that decide how a game connects to Steam | `FileSteamConnectionTests`, each way in with each name |
| Valve's folders | `ValvesFoldersAreNotListedNotCountedAndNotFound`, `ACopyOfADriveTakesEverythingButValves`, `NothingComesToLieWhereValveKeepsItsFiles`, `AJoinDoesNotBringAFileIntoValvesFolder`, `FileImportShareTests.AFolderAboveValvesIsSharedWithoutThem`, `FileUnzipTests.NothingIsUnpackedIntoValvesFolders` |
| Names, replace, keep both | `ARenameTakesANameOfWindowsThatNothingElseHas`, `ReplaceJoinsFoldersAndReplacesTheFilesOfTheSameName`, `KeepBothGivesWhatComesInANameOfItsOwn`, `NamesThatAreThereNeedAnAnswer`, `OfTwoNamesThatWindowsTakesForOneNoneIsReplaced` |
| Nothing unasked | `AFileThatAppearsAfterThePlanIsNotDeletedUnasked`, `AFileThatAppearsAfterThePlanIsNotReplacedUnasked` |
| Whole or not at all | `FileRunEndTests`, below. `ARenameThatFailsLeavesTheTargetAndTheSourceAsTheyWere`, `ADeleteThatFailsHalfWayDeletesNothing`, `ACancelInTheMiddleOfACopyLeavesNothing`, `ACancelAfterTheRenamesBeganIsNotTaken` |
| What stands in the way of the recovery, and who waits for whom | `FileRecoveryTests` |
| What comes after the last look at the files, and a plan that is wrong | `FileRunTests` |
| Game runs, title at work | `WhileAGameRunsOrATitleIsUpdatedNoWorkRuns`, `AGameThatStartsWhileFilesAreCopiedStopsTheCopy`, `CopyingOutOfATitleThatIsUpdatedStillWorks`, `FilePlacesTests.ATitleWithADownloadOnTheDiskIsAtWorkBeforeTheLibraryHasReadIt`, `AnAddedTitleThatIsBeingRemovedIsAtWork`, `TheDriveOfATitleWhoseWindowsFilesAreBeingDeletedIsAtWork`, `AnotherUserOfTheOneSessionCountsAsAGame`, `WindowsFilesRemovalTests.TheFilesGoOnceTheFileManagerRenamesNothing`, `WindowsFilesRemovalTests.FilesThatAreBeingReadStayAndWhatComesDuringTheDeletionWaits`, `FileRecoveryTests.NoWindowsFilesAreDeletedUnderACopy`, `SaveExporterTests.NoWindowsFilesAreDeletedUnderAnExport`, `RemovalUnderTheGateTests.NoTitleIsRemovedWhileFilesAreRead` |
| What the games wrote, for the export of the saves | `FileWrittenTests` |
| The time of what a move brings into an added title, and an end of the app while it is set | `FileMoveTimeTests`, `FileRunEndTests.AMoveThatTheSystemEndsWhileItDatesTheFilesIsTakenBack` |
| An unfinished update | `FilePlacesTests.AnUnfinishedUpdateLeavesThePlayersFilesToThePlayer`, `OfAnUpdateThatCannotBeReadNothingIsKnown` |
| Space, afterwards, log | `ACopyNeedsItsBytesAndTheMargin`, `AChangedTitleIsClassifiedAgainAndItsFolderMarkedAgain`, `AFailedWorkClassifiesOnlyWhenSomethingMoved`, `TheLogHoldsNoName` |
| Import and share | `FileImportShareTests` |
| Unzip | `FileUnzipTests` |

**`FileRunEndTests`** ends the app at every change on the disk. All changes of the file manager go through `IFileOps`, and the test's own one stops at the change with a given number and refuses every later one, also what the code does about the failure. For fourteen works, one of each kind and those with joined folders among them, and for each of their changes, the files are afterwards exactly as before the work, or exactly as after it when the run was marked as done. Each of these runs is recovered several times over, with the app ended again at each change of the recovery.

The tests use a container in a temporary folder with invented names. Tests that need a link skip where the system cannot make one, and those with two names that differ only in case skip on a disk that takes them for one. On Windows such a disk is a folder with `fsutil file setCaseSensitiveInfo <folder> enable` and `TEMP` set to it.

## 7. Limits

- A file that Steam installed is known by its path. A copy of it elsewhere in the app, what comes out of an archive that Steam installed, or a named file that is not a program file and that the user renamed, is the user's from then on and can be shared and exported. C-0004 allows these steps.
- Two Steam apps can have one install folder. When the app manifest of one of them is damaged, nothing says that its files lie there, and its program files count as the user's.
- The preview of iOS can let the user select a text or lift the subject of a picture, also in a file that Steam installed. What it offers there is not known (section 8).
- Between the end of the app in the middle of a run and its next start, another app can change files in `Documents/`. What the ended run had brought there goes away again with such a change.
- When a rename fails and what the run had brought cannot be taken away either, that stays at its place until the app's next start. Then it goes, with whatever a game wrote into it since, and the old file comes back.
- The export of saves does not wait for a run. One that reads drive C or a title's folder in the moment of the renames can miss a file.
- A file that a move brought into an added title and whose time could not be set keeps its old time, and the export takes it for part of what the title came with.
- A move never copies and deletes. Every place lies on the app container's one volume.
- Modification times are not kept by a copy.

## 8. Not verified on a device

- The case-sensitive volume of the phone, with two names that differ only in case.
- That iOS keeps `Library/Application Support/` and `Documents/` on one volume for renames.
- The recovery after iOS has ended the app in the middle of a run.
- Whether a deletion can begin on a volume that is completely full, since the run first makes its folders and writes its journal. If it cannot, the player cannot make space here.
- Sharing the paths through iOS, with an app that goes on reading after the sheet has gone, and the import of paths that the document picker gives, of files that are only in the cloud too.
- What the preview offers in a text, a PDF and a picture that Steam installed: selecting, lifting, dragging. Only if something can be handed on there does the preview of such a file need a page of the app's own.
- The code pages of `CodePagesEncodingProvider` in the trimmed iOS build.

## 9. Sources

C-0004 section 4, C-0001 sections 5 and 7, C-0008 section 5, and the code of this repository: `InstallPath`, `SafeTree`, `ClientInstaller` and `Crc32`. No outside code was consulted.
