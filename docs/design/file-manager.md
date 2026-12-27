# File manager

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-26T18:45Z |

Back to the [design index](README.md).

This document records the rules of the file manager and its work on files, as `src/Paneport.Core/Files/` has them (stage S8.5.9). It applies C-0004 1.10 section 4, "File manager". Where this document and a contract differ, the [contracts](../contracts/README.md) win. The pages over these rules are in [native-pages.md](native-pages.md) section 24; opening a text file and starting a program from a file come later.

A mistake here deletes a player's saves. Where a rule left something open, the code takes the answer that deletes and replaces less.

## 1. Places

| Order | Place | Folder |
|---|---|---|
| 1 | Each installed Steam title and each added title, by name | `library/steamapps/common/<folder>` and `library/local-<slug>` |
| 2 | Drive C of the shared prefix, then of each own prefix with the title's name | `prefixes/<name>/drive_c` |
| 3 | Imported, then Exported | `Documents/Import/`, `Documents/Saves/` |

A place is left out when its folder is not there, or when a folder on the way from the container is a link. Two app manifests that name one folder give one place with the files of both.

A location is a place and a path with `/`. Each name of the path has to pass `InstallPath.IsFolderName`, has to be on the disk exactly as written, and must not be a link. So nothing else of the container can be reached, and a path in another case finds nothing.

A link is a symbolic link or a junction. Where Windows programs write (the titles' folders and drive C), a name that ends in `?` is Wine's way to keep a link and counts as one. A link is not listed, followed, copied or shared. A deleted folder takes a link in it along, and never what the link points to.

## 2. Entries

Names are compared without case and without regard to the form of accents.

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

A path that a manifest names as a program file stays Steam's when the file is missing, so nothing may take its name. When a title's manifests cannot all be read, or the title is at work, every file of its folder counts as named and every program file as Steam's.

## 3. When nothing changes

- While a game session starts or runs (`FileManager.IsSessionPhase` says which launch phases those are; the head passes `GameRuns`).
- In the folder of a Steam title that has a download, also a paused or failed one, a `download.json` on the disk, or the mark of a removal.

Listing, copying out of such a title and sharing still work. A listing carries the reason.

## 4. Work

One work runs at a time, on a worker thread, in two steps.

A **plan** changes nothing. It says why the work is refused, or how many files and bytes it takes, which names are there already, how many files "replace" would replace, whether "replace" or "keep both" is refused, and whether something is Steam's or Windows'.

A **run** takes the plan and the answer and checks everything again. It refuses with "Something changed meanwhile" when it would replace or delete a file, or touch something of Steam's or Windows', that the plan did not show.

| Work | Rule |
|---|---|
| New folder | The name that the user types, which nothing in the folder has; offered is "New folder", then " 2", " 3" |
| Rename | A name of Windows that nothing else in the folder has; the case of its own name may change |
| Copy | Entries of one folder into a folder. Into its own folder, and for two entries of one name, the next free name, "name 2.ext" |
| Move | Renames only. A folder cannot go into itself, nor be joined into a folder that holds it |
| Delete | Final. The plan gives the files and the bytes |
| Import | Full paths from outside the container are copied. A path that leads into the container, also through a link, is refused |
| Share | Gives paths. Where a folder holds a link, something of Valve's or a file that a manifest names, the path is that of a copy without it, which stays until `ReleaseShareAsync` |
| Unzip | Section 5 |

**Replace** joins folders of the same name and replaces files of the same name. A file and a folder never replace each other. A program file of Steam in the way refuses the whole work and says how many there are. **Keep both** gives what comes in a name of its own.

A copy, an import and an unzip need the bytes and 256 MiB free; where the free space is not known, they go on.

**Whole or not at all.** What is written goes into `Library/Caches/Paneport/files/<run>/` first. Then it is renamed into place entry by entry, and what it replaces is renamed into the run's folder before. A rename never overwrites. When one fails, all are taken back in the reverse order. A delete renames the entries into the run's folder and deletes them there. A cancel is taken until the renames begin.

**A run that did not finish.** Before an entry is moved aside, its path is noted, and a run whose renames are all done is marked. The next work first puts back what an unmarked run had moved aside, where its place is free, and then deletes the run's folder. A run that could not take a rename back keeps its folder as long as that folder holds something that was moved aside and could not return.

**Afterwards**, when something was renamed, also in a failed work: each changed Steam title is classified again (`ClassifyAgain`, which the head wires to `SteamTitleClassifier.ClassifyAsync`, because the classifier otherwise keeps this run's scan of an unchanged build), and `library/` or `prefixes/` gets its backup mark again.

**Logs** hold the kind of work, the counts and a refusal's kind or an exception's type, never a name, a path or a title.

## 5. Unzip

Zip only. The result is one new folder beside the archive: its one top folder, or one named after the archive, with " 2" when the name is there.

A name that is marked as UTF-8 is UTF-8. Another name is read as UTF-8 when its bytes are valid UTF-8, else in the code page of the user's program language: 936 for `zh-CN`, 950 for `zh-TW`, 932 for `ja-JP`, 949 for `ko-KR`, else 437.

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
| Valve's folders | `ValvesFoldersAreNotListedNotCountedAndNotFound`, `ACopyOfADriveTakesEverythingButValves`, `NothingComesToLieWhereValveKeepsItsFiles`, `AJoinDoesNotBringAFileIntoValvesFolder`, `FileImportShareTests.AFolderAboveValvesIsSharedWithoutThem`, `FileUnzipTests.NothingIsUnpackedIntoValvesFolders` |
| Names, replace, keep both | `ARenameTakesANameOfWindowsThatNothingElseHas`, `ReplaceJoinsFoldersAndReplacesTheFilesOfTheSameName`, `KeepBothGivesWhatComesInANameOfItsOwn`, `NamesThatAreThereNeedAnAnswer` |
| Nothing unasked | `AFileThatAppearsAfterThePlanIsNotDeletedUnasked`, `AFileThatAppearsAfterThePlanIsNotReplacedUnasked` |
| Whole or not at all | `ARenameThatFailsLeavesTheTargetAndTheSourceAsTheyWere`, `ADeleteThatFailsHalfWayDeletesNothing`, `WhatCannotBeTakenBackStaysInTheStagingFolder`, `WhatARunThatTheSystemEndedHadMovedAsideGoesBack`, `ACancelInTheMiddleOfACopyLeavesNothing`, `ACancelAfterTheRenamesBeganIsNotTaken` |
| Game runs, title at work | `WhileAGameRunsOrATitleIsUpdatedNoWorkRuns`, `AGameThatStartsWhileFilesAreCopiedStopsTheCopy`, `CopyingOutOfATitleThatIsUpdatedStillWorks`, `FilePlacesTests.ATitleWithADownloadOnTheDiskIsAtWorkBeforeTheLibraryHasReadIt` |
| Space, afterwards, log | `ACopyNeedsItsBytesAndTheMargin`, `AChangedTitleIsClassifiedAgainAndItsFolderMarkedAgain`, `AFailedWorkClassifiesOnlyWhenSomethingMoved`, `TheLogHoldsNoName` |
| Import and share | `FileImportShareTests` |
| Unzip | `FileUnzipTests` |

The tests use a container in a temporary folder with invented names. Tests that need a link skip where the system cannot make one.

## 7. Limits

- A file that Steam installed is known by its path. A copy of it elsewhere in the app, or a named file that is not a program file and that the user renamed, is the user's from then on and can be shared and exported. C-0004 allows both steps.
- A session that starts, or a download that begins, in the moment between the last check and the renames is not seen.
- A move never copies and deletes. Every place lies on the app container's one volume.
- Modification times are not kept by a copy.

## 8. Not verified on a device

- The case-sensitive volume of the phone, with two names that differ only in case.
- That iOS keeps `Library/Caches/`, `Library/Application Support/` and `Documents/` on one volume for renames.
- Sharing the paths through iOS, and the import of paths that the document picker gives.
- The code pages of `CodePagesEncodingProvider` in the trimmed iOS build.

## 9. Sources

C-0004 section 4, C-0001 sections 5 and 7, C-0008 section 5, and the code of this repository: `SaveExporter` for staging, `InstallPath`, `SafeTree`, `ClientInstaller` and `Crc32`. No outside code was consulted.
