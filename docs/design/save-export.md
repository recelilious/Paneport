# Save export

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-17T08:28Z |

Back to the [design index](README.md).

This document records the notice that saves are not backed up and the export of them to the Files app (stage S7.0.2, built ahead of the L7 session; see the [L7 brief](stages/L7-steam-library.md)). It applies recelilious's decision D10 and the rule of C-0004 1.5. Where this document and a contract differ, the [contracts](../contracts/README.md) win.

## 1. The decision and the rule

A game writes its save files inside its Wine prefix, which lies in `Library/Application Support/Paneport/prefixes/`. C-0004 section 4 leaves that folder out of backups, so a lost or wiped device loses the saves. Cloud saves come later (C-0007 section 7). D10 asked whether, until then, a notice and an export to `Documents/` are enough. recelilious answered, in Chinese, that it is enough (2026-12-17; [development-plan.md](development-plan.md) section 4).

C-0004 1.5 made that a rule and added the folder `Documents/Saves/`, which is the user's choice for backups, as `Documents/Import/` is:

- The app tells the user that saves in the prefixes are not backed up, and offers to export a prefix's user folder to `Documents/Saves/`.
- The export copies the user folder into a new folder of `Documents/Saves/`, named for the prefix and the time of the export. The Files app shows it, and Paneport sets no exclusion mark on it.
- The export only reads the prefix. It changes or deletes no file inside one, and follows no symbolic link out of the user folder.
- The export replaces nothing in `Documents/Saves/` and deletes nothing there. A failed or cancelled export leaves no partial folder.

## 2. What the user sees

Settings has a **Game saves** section between JIT and About ([app-shell.md](app-shell.md) describes the page).

| Part | Shown | Text or behavior |
|---|---|---|
| Notice | Always | "The save files of your games are kept inside Paneport and are not backed up. If you delete Paneport or lose this device, they are lost." |
| What the export does | Where the head has an exporter | "Export copies them to the Saves folder of Paneport in the Files app. A copy there can go into your device backup, or you can move it elsewhere." |
| Button | Where the head has an exporter | **Export saves**. It is disabled while an export runs, and a progress bar and a **Cancel** button show then. |
| Result | After an export | "Exported 2 folders: 133 files, 4.2 MB. Open the Files app and look in Paneport, in the Saves folder." A number of links that were left out is added ("1 link was not copied."). With no user folder anywhere: "There are no game saves to export yet." After a cancel: "The export was cancelled. Nothing was added to the Saves folder." After a refusal or failure: its message, such as "There is not enough free space to export the saves." |

The iOS head has an exporter. The desktop head has none, because it has no prefixes, so it shows the notice alone. `SavesSection` is the view model, `SettingsPage` shows it, and `SettingsViewModel.Saves` holds it, as `About` holds the About section.

The Files app shows the folder because Info.plist has `UIFileSharingEnabled` and `LSSupportsOpeningDocumentsInPlace` ([ios-app-head.md](ios-app-head.md) section 7), and the storage bootstrap creates `Documents/Saves/` at launch, empty, so the folder is there before the first export.

## 3. What an export copies and names

- **Which prefixes.** Each folder directly in `prefixes/` whose name is made of ASCII letters, digits and hyphens, as `PrefixInstaller` requires, and that has `drive_c/users/paneport`: `shared` and the prefix of each isolated title. That leaves out a `.staging-` folder of an unfinished install and any folder that Paneport did not make. Each folder on the way to the user folder must be a real folder, never a link.
- **Which folder.** `drive_c/users/paneport`, the user of the template prefix ([runtime-ios.md](runtime-ios.md) section 7), which the host gives each session as `USER` (section 10 of the same document). `drive_c/users/Public`, `ProgramData` and the registry files are not copied, because C-0004 1.5 names the user folder; a game that writes saves elsewhere needs a contract change first.
- **What is in the copy.** Every folder and file of the user folder, byte for byte: empty folders, dot files and names that are not ASCII too. Each file is flushed to storage after it is copied, as the prefix installer's copy does.
- **What is left out.** Symbolic links. They are counted, and the result says how many. The listing does not follow a link, so what a link points at is never read. The template prefix holds no link: `eng/mac/make-template-prefix.sh` makes it with an empty `HOME`, so that Wine does not link the shell folders to the home folder ([runtime-ios.md](runtime-ios.md) section 7), and fails the build on any link that is left. The usual places of saves, `Documents`, `AppData` and `Saved Games`, are real folders, so leaving links out loses none of them today, and the rule keeps an export from leaving the prefix through a link that a game makes.
- **The name.** `<prefix name>-<yyyyMMdd>T<HHmmss>Z`, in UTC, such as `shared-20261217T083000Z`. When a file or folder of that name exists, the export takes the first of `-2`, `-3` and so on that does not. An export of several prefixes in one run has the same time in each name.

## 4. The steps of an export

`SaveExporter.ExportAsync` runs one export at a time, on a worker thread, and logs only counts and exception types.

1. List the prefixes and their user folders with `IPrefixFiles.ListFolders` and `IPrefixFiles.List`. No user folder anywhere is a result with no folders, not a failure, and nothing is created.
2. Add up the files' sizes. When the free space of the container's volume, from `DeviceFreeSpace.Of` on iOS, is less than the sum and `SpaceMargin` (256 MiB, as for an import), refuse with "There is not enough free space to export the saves." Nothing was copied by then. A free space that is not known does not refuse.
3. Create `Documents/Saves/` when it is missing, and delete the staging folders that an export that the system ended left behind. A staging folder is a folder of the Saves folder whose name starts with `.staging-`, and the Files app is expected to hide a name that starts with a dot (section 7). Nothing else in the Saves folder is ever deleted.
4. For each prefix, copy its user folder into `.staging-<name>` of the Saves folder, one file at a time. The listing puts a folder before what it holds, so each parent exists. Cancellation is checked before each entry, so a cancel takes effect between two files, not in the middle of one.
5. Check for cancellation one last time, then rename each staging folder to its name. The renames make the folders appear, and no cancellation is looked at after the check.

A failure or a cancel before the renames deletes every staging folder of the run, so the Saves folder looks as it did before. A rename that fails after another one worked leaves the finished folder, which is whole, and deletes the staging folders that are left; the export reports the failure. A failure reaches the user as `SaveExportException`, with the exception's type and no path, because the messages of the file system can hold local paths.

Progress is reported when a megabyte or 64 files have been copied since the last report, and at the end, so that thousands of small files do not flood the UI thread. The reports never run backward and the last one is the whole size.

## 5. What the tests check

| Rule | Test |
|---|---|
| The copy is the user folder, file by file, with its empty folder, dot file and non-ASCII name, and nothing from outside it | `SaveExporterTests.TheExportCopiesTheUserFolderFileByFile`, `AnInstalledPrefixIsExportedWithItsUserFolderOnly` |
| Nothing inside a prefix changes, and every path that the exporter writes or deletes lies in the Saves folder | `NothingInsideAPrefixChangesAndNothingOutsideTheSavesFolderIsWritten` |
| One folder for each prefix with a user folder, and none for a staging leftover, a foreign folder or a prefix without a user | `EachPrefixWithAUserFolderGetsAFolderOfItsOwn` |
| No user folder anywhere is an empty result, and nothing is created, not even the Saves folder | `WithoutAUserFolderThereIsNothingToExportAndNothingIsCreated` |
| A taken name gets a number, an earlier export is not replaced, and two exports started together run one after the other | `AnExportThatFindsTheNameTakenGetsANumberAndReplacesNothing`, `TwoExportsStartedTogetherRunOneAfterTheOther` |
| Links are left out, counted and not followed, and a user folder that is a link is not exported | `LinksAreLeftOutCountedAndNeverFollowed`, `AUserFolderThatIsALinkIsNotExported` |
| A cancel, a failed copy and a failed rename leave no staging folder and touch no earlier export | `ACancelledExportLeavesNothingBehindAndTouchesNoEarlierExport`, `AFailedCopyLeavesNothingBehindAndTheMessageNamesNoPath`, `ARenameThatFailsKeepsTheFolderThatIsWholeAndRemovesTheRest` |
| Too little free space refuses before a copy, to the byte | `AnExportThatDoesNotFitIsRefusedBeforeAnythingIsCopied` |
| Only staging folders are deleted | `ALeftoverStagingFolderGoesAndNothingElseInTheSavesFolderDoes` |
| Progress and its steps | `TheProgressNeverRunsBackwardAndEndsAtTheWholeSize`, `ThousandsOfSmallFilesAreReportedInStepsAndNotOneByOne` |
| The log holds counts and no path or name | `TheLogHoldsCountsAndNoPathOrName` and the checks of the failure test |
| The listings that the export relies on | `PhysicalPrefixFilesTests` |
| The section's words, states and cancel | `SavesSectionTests` (view model), `SavesSectionPageTests` (headless, at a phone's size) |
| The contract's table and `StorageLayout` agree on the new folder | `StorageBootstrapTests.TheLayoutListsEveryPathOfTheContractWithItsBackupMark` |

The Core tests use a container in a temporary folder whose `Documents/Saves/` stands in for the folder that the Files app shows, and the physical files, wrapped where a test must fail a copy or a rename, cancel the run in the middle, or record each call that changes something.

## 6. Where the code is

| Part | Place |
|---|---|
| The exporter, its interface, its result and its exception | `src/Paneport.Core/Saves/` |
| The listings that it needs: a file's size in `PrefixEntry.Length` and `IPrefixFiles.ListFolders` | `src/Paneport.Core/Prefixes/` |
| The section's view model | `src/Paneport.Core/ViewModels/SavesSection.cs` |
| The section on the page | `src/Paneport.UI/Views/SettingsPage.axaml` |
| The iOS head's exporter, over the container, `PhysicalPrefixFiles` and `DeviceFreeSpace.Of` | `src/Paneport.iOS/CompositionRoot.cs`, `AppServices.SaveExporter` |
| The folder in the layout | `StorageLayout.Saves` |

## 7. Not verified on a device

- That the Files app shows `Saves` under Paneport and the export folders inside it, which is acceptance step 14 of L7, and that it hides a `.staging-` folder while an export runs.
- How long an export of a prefix with real saves takes, and what iOS does with an export that is running when the app goes to the background. The export stops with the app, and the next export deletes the staging folder that it left.
- That `DeviceFreeSpace.Of` answers for the volume of `Documents/`, as it does for the importer.
- That a prefix in use still has real folders where Wine puts a game's saves. A game that makes a link of its own, or a `HOME` that is not empty at run time, would put saves where the export does not look; the result's count of links shows it.

## 8. Not built

- Restoring or importing an export into a prefix. The Files app cannot reach the prefixes, so a restore needs a flow of its own.
- An export of one game's saves. Today every prefix with a user folder is exported.
- Saves outside the user folder, such as `drive_c/users/Public` and `ProgramData` (a contract change).
- A button that opens the Files app, an export on a schedule, and a check of the saves' size before the user taps.
- Cloud saves (C-0007 section 7). When they work, the notice and the export are revisited.

## 9. Sources

- C-0004 section 4 and its change log entry 1.5, C-0007 section 7, C-0009 section 4 (the Info.plist keys), and plan decision D10.
- The code of this repository: `GameImporter` for the staging and rename pattern, `PrefixInstaller` for the file operations and the naming rule. No outside code or document was consulted.
