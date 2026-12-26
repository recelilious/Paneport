<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# Paneport.iOS

The iOS app head (C-0004 section 2): .NET for iOS on Mono (C-0010 section 1), built for iPhones with arm64 and iOS 26.0 or later (C-0001 section 2). It shows the native pages over the screen of a game, starts the native host behind the interface of C-0005, and gives the pages the device's storage, keychain and diagnostics. [ios-app-head.md](../../docs/design/ios-app-head.md) describes it.

| File | What it is |
|---|---|
| `Program.cs` | The entry point, which starts UIKit with the app delegate. |
| `AppDelegate.cs` | The application delegate, which composes the app at launch. It owns no window, because apps built with Xcode 27 must use the scene life cycle. |
| `SceneDelegate.cs` | The delegate of the window scene, registered as `PaneportSceneDelegate`, which Info.plist names. It gives the scene a window with the root view controller, and tells the JIT flow and the Steam library of every return to the foreground, the library of every trip to the background, and the input layer of its loss and gain of focus. The device test flavor can show pages over invented titles in place of the app's own, through `ShowInstead`. |
| `Pages/FrameController.cs`, `TabSelection.cs` | The frame of the native pages ([native-pages.md](../../docs/design/native-pages.md) section 3): one `UITab` for each tab of the view model, the search tab apart, the player's choice of a tab, and the download strip as the bottom accessory of the library tab. Of all files in `Pages/` only `HostedPageController.cs` uses Avalonia. Not yet verified on device. |
| `Pages/PageNavigation.cs`, `ShownPages.cs`, `PageControllers.cs`, `PlainPageController.cs` | The large-titled navigation controller of one tab over its `PageStack`, which follows pushes and tells the stack where the player went back; the controller of each page; and the page that says it comes later, for those that are not built yet. |
| `Pages/ShelfController.cs`, `ShelfSearchController.cs`, `ShelfSearchField.cs` | The shelf with its title, menus, empty page, pull to refresh and alert, and the search with iOS's search field and its scopes (native-pages.md sections 4 and 5). They show the view models and run their commands. Not yet verified on device. |
| `Pages/ShelfList.cs`, `ShelfListContents.cs`, `ShelfRowCells.cs`, `ShelfListCell.cs`, `ShelfCoverCell.cs`, `IShelfCell.cs`, `RowBinding.cs` | The collection view of both pages: its diffable data source, the sections as a list or as covers, the delegate with the taps and the context menu, and the two cells, each of which follows its row only while it is displayed. |
| `Pages/DownloadStrip.cs` | The strip's cover, name, line and percentage, one button for VoiceOver. |
| `Pages/ModelFollower.cs`, `Commands.cs`, `Styles.cs`, `PlainCover.cs`, `TitleRow.cs`, `MenuActions.cs`, `MissingContent.cs`, `EmptyList.cs`, `Pulling.cs`, `WideButton.cs`, `Presenting.cs`, `RefusalAlert.cs` | What the pages share: drawing a view model once for all changes of one turn of the main loop, running a command unless it runs already, fonts and the look of a card, the plain covers with their small cache, what the rows of titles and downloads have in common, menu entries, iOS's page for missing content, also behind an empty list, pulling a list down, the buttons of a page that offers one or two things to do, and the alert after a refused request. |
| `Pages/TitlePageController.cs`, `TitlePageContents.cs`, `TitlePageCells.cs`, `FollowingCell.cs`, `TitleHeadCell.cs`, `SettingCell.cs`, `PillView.cs`, `QuestionAlert.cs` | The page of a title (native-pages.md section 11): its list with the head, the settings and the program, the cells, which follow what they show only while they are displayed, the mark of a value, and the alert that asks before something is deleted or declared. Not yet verified on device. |
| `Pages/AddingSheet.cs`, `AddProgramController.cs`, `AddProgramContents.cs`, `AddProgramCells.cs`, `AddProgramTaps.cs` | The sheet that adds a program (native-pages.md section 12): when it is there, its list of folders and programs, the field of the name, the bar of a copy, and what a tap does. Not yet verified on device. |
| `Pages/DownloadsController.cs`, `DownloadCell.cs` | The downloads (native-pages.md section 13): the one that runs with its bar, those that wait, and those that ended. Not yet verified on device. |
| `Pages/RowsPageController.cs`, `RowsList.cs`, `RowsListContents.cs`, `RowsListCells.cs`, `FollowingCells.cs`, `ListGroup.cs`, `PlainRowCell.cs`, `SwitchCell.cs`, `StepperCell.cs`, `LicenseTextController.cs` | The settings, the defaults, a title's advanced settings, the licenses and the developer mode (native-pages.md sections 11, 14, 15 and 23): one controller for every page whose rows stand in groups, its list, which the downloads and the input check use too, the kinds of rows, and the text of a license. Not yet verified on device. |
| `Pages/HostedPageController.cs` | A page that Avalonia draws, inside the native frame, as the pages of the developer mode are (native-pages.md section 15). Not yet verified on device. |
| `Pages/SignInController.cs`, `SignInParts.cs`, `SignInWait.cs`, `FieldCard.cs`, `QrCode.cs` | The sign-in to Steam (native-pages.md section 16): the form, a code, a QR code, and the wait for Steam or the player's Steam app. Not yet verified on device. |
| `Pages/InputCheckController.cs`, `InputCheckRow.cs`, `InputCheckCells.cs`, `PadView.cs`, `SteadyText.cs` | What Paneport receives from controllers, the keyboard, the mouse and fingers (native-pages.md section 17). Not yet verified on device. |
| `Pages/FrameOverGame.cs` | Lays the frame over the screen of a game, and takes it away with everything on it while a game shows ([ios-app-head.md](../../docs/design/ios-app-head.md) section 2). Not yet verified on device. |
| `Pages/FrameCover.cs`, `FirstStartController.cs` | What lies over the frame for a while: the first start, the sheet that gets the phone ready and the page after a game, each presented and taken away as the frame's view model says; and the first start's page with its three steps (native-pages.md section 18). Not yet verified on device. |
| `Pages/PreparationSheet.cs`, `PreparationController.cs` | The sheet that gets the phone ready for a game (native-pages.md section 20), and its page, which says how tall the sheet is. Not yet verified on device. |
| `Pages/GameEndController.cs`, `LastRunView.cs` | The page after a game, and the line above the shelf's groups about a last run that did not end well (native-pages.md sections 21 and 22). Not yet verified on device. |
| `ContinuedTaskScheduler.cs`, `ContinuedProcessingTaskHandle.cs` | The background download task of M7.1 over `BGTaskScheduler`: the identifier made from the installed bundle identifier, checked against Info.plist and registered at launch, the request with the strategy Fail, and the started `BGContinuedProcessingTask` as Paneport.Core's `IContinuedTask`. Not yet verified on device. |
| `RootViewController.cs` | The root view controller: the screen of a game, which is the game view under one `OverlayView` whose content is a `ScreenView` with an overlay, kept out of the safe area; over both the native pages while no game shows; or the startup's message when the host did not start. It asks for the pointer lock while a game shows and a mouse is connected, and supports landscape only while a game is prepared and shows. Pages reach it through `AppComposition.Screen` ([game-view-and-overlay.md](../../docs/design/game-view-and-overlay.md)). |
| `GameRateLink.cs` | A display link that asks for 80 Hz while the cap of the game is 80, draws nothing, and logs the rate that iOS gives. |
| `GameView.cs` | The full-screen view that holds one opaque stock `CAMetalLayer` without a delegate, with one owner at a time, its size and visibility events and its touch reports. |
| `GameAudioSession.cs` | The audio session of a game or console session: the playback category mixed with other apps' audio, activation and deactivation, and the interruptions, which pause and resume the sound through `HostAudio.SetActive` ([audio.md](../../docs/design/audio.md) sections 4 and 5). |
| `OverlayView.cs` | The `AvaloniaView` over the game view: it claims touches by the pass-through rule, sets the sRGB color space on its layer and reports touches. |
| `RenderLoop.cs`, `IGameRenderer.cs` | The display-link loop that presents a renderer's frames on the game view's layer and feeds the frame statistics, and the interface of a renderer. Nothing Metal exists until a page attaches. |
| `TouchReporter.cs` | Numbers each touch and reports it to one `ITouchObserver`, for both views. It can drop the touches that iOS makes of a connected mouse, which `GCMouse` reports too. |
| `HostInputSink.cs` | Paneport.Core's `IInputSink` over `HostInput.Submit` (interface 1.16): events go through one reused buffer, an older host is a failure that is logged and never thrown into UIKit, and each kind of failure is logged once, by status only ([input.md](../../docs/design/input.md) section 1). Not yet verified on device. |
| `HostDockTokenChannel.cs` | Paneport.Core's `IDockTokenChannel` over `HostSteam` (interface 1.21): the way of the Steam refresh token to the Dock host; clearing it never throws |
| `GameInputCapture.cs` | `GCController` (extended gamepad only), `GCKeyboard` and `GCMouse` into the router ([input.md](../../docs/design/input.md) sections 2 and 7): a lease says who needs it, the last one gives everything back, and a lease for a game also turns off the system's gestures on Menu, View and Share. Not yet verified on device. |
| `GameTouchInput.cs`, `DeviceGameInput.cs` | The game view's touches into `TouchToMouse`, dropped while the menu is open; and what runs while a game shows: the router and the capture on, the touch mode, a release when the scene deactivates, and the pointer lock's wish. Not yet verified on device. |
| `DeviceInputCheck.cs` | What the Input check page reads ([input.md](../../docs/design/input.md) section 11): a router and a capture of its own for each reading, which ends before a game's input starts and when the app goes to the background. Not yet verified on device. |
| `GameKeyboardPanel.cs`, `KeyInputView.cs` | The phone's keyboard over a game: a view without a size that takes the text, with every correction off and secure entry on, and hands it to Paneport.Core's `GameKeyboard` without keeping or logging it ([input.md](../../docs/design/input.md) section 7.1). Not yet verified on device. |
| `DisplayColorSpace.cs` | The sRGB color space of both layers. |
| `PlatformSupport.cs` | Tells the platform analyzer that the app does not run on Mac Catalyst, which iOS code otherwise counts as. |
| `CompositionRoot.cs`, `AppComposition.cs` | The startup on the main thread and what it made: storage, log, crash records, the managed exception recorder and its entry points, Avalonia's platform, the call that turns off Mono's crash chaining, the native host, the JIT flow with the list of verified iOS builds, the Steam service and library, and the frame of the native pages. |
| `DevicePresence.cs`, `MainQueueDispatcher.cs` | Where the app is, in front, covered or in the background, for the sheet that waits until the player is back from the helper app; and the view models' way to the main thread. |
| `AppLifecycle.cs`, `DeveloperContext.cs` | The scene's returns to the foreground, after which the JIT flow has the host read the debugger flags and the Steam service logs on again; its trips to the background, which the Steam library follows; the scene's loss and gain of focus, which the input layer follows; and what the composition root gives the device test flavor's developer menu, the prefix's folder and the prefix installer's run among it. |
| `GameDisplay.cs` | The app's side of the display path: it shows the game view under an overlay, hands its layer to the host while the scene is active, and in any case until the display driver has loaded (`LayerAttachment` in Paneport.Core), and takes it back ([display-driver.md](../../docs/design/display-driver.md) section 4). The game screen and the console of the device test flavor use it. Not yet verified on device. |
| `GameAdapters.cs` | The device's side of games: the host's session calls, the game screen, the present times, the thread times, the graphics memory, the end of the app, the folder picker, the background time of a copy, the share sheet and the free space ([session-flow.md](../../docs/design/session-flow.md) section 11). Not yet verified on device. |
| `ScreenAwake.cs` | The app's one use of UIKit's idle timer switch, which a running game, a copy of a game's files, a reading of the Input check page and, in the device test flavor, a run of the Memory page hold together through Paneport.Core's `KeepAwake`. The gate pages of that flavor set the switch themselves. Not yet verified on device. |
| `InteropNativeHost.cs` | Paneport.Core's `INativeHost` over the bindings of Paneport.Interop, the JIT group included. |
| `UrlOpener.cs` | Paneport.Core's `IUrlOpener` over UIKit's `OpenUrl`, which opens StikDebug's request. It never logs the URL. |
| `BuildInfo.cs` | The build stamp of Diagnostics, and the version of the About section with the commit, the release tag and the CI run's page (S9.0.2). The notices come from the bundle's `licenses/` folder through Paneport.Core's `FolderNoticeSource`. |
| `AvaloniaUiDispatcher.cs` | Runs the host's events on the UI thread. |
| `KeychainItemStore.cs` | The secure items of the token store in the keychain. |
| `BackupMarks.cs` | The backup marks of the storage folders. |
| `DeviceInfo.cs` | The model identifier, the iOS version and build, and the thermal state. |
| `NetworkWatch.cs` | Follows `NWPathMonitor` and logs the network path's status, kinds of interface, DNS, IPv4, IPv6 and Low Data Mode, at the start and at each change, never a name or an address ([steam-service.md](../../docs/design/steam-service.md) section 8). Not yet verified on device. |
| `NativeBoundaryExceptions.cs` | The entry point of the managed exception record at the native boundary, which records what `ObjCRuntime.Runtime.MarshalManagedException` reports and leaves its mode as it is, and the key function that gives the recorder an `ObjCException`'s native handle ([managed-exception-record.md](../../docs/design/managed-exception-record.md) sections 3 and 4). |
| `ContainerFolders.cs`, `ConsoleLog.cs` | The app container's root, and the log when the log file cannot be opened. |
| `AppHead.props` | The build of the head, which the device test flavor in `tests/device` imports too: the target, the bundle identifier, the versions, the signing settings, the embedded host framework, the Wine runtime, the bundled `compat/ios-builds.json`, the build stamp and the references. |
| `Info.plist` | The scene manifest, the launch screen, the device family, the orientations and the keys of C-0009 section 4. The build adds the bundle identifier, the name, the versions and the minimum iOS version. |
| `Entitlements.plist` | The entitlements that the app declares: `increased-memory-limit`. `eng/mac/sign-adhoc.sh` signs the app with it. |
| `packages.lock.json` | The lock file. Only a restore with the iOS workload can write it: on a Mac, or in the `ios` job, which prints it when the file is missing. To renew it without a Mac, follow [dev-environment.md](../../docs/design/dev-environment.md) section 5. |

Building it needs a Mac with Apple silicon, the Xcode that `eng/toolchain.json` pins and the iOS workload, which `eng/mac/bootstrap.sh` checks and installs, and the host framework of the `ios-device` preset. From the repository root:

```bash
eng/mac/bootstrap.sh --ios
```

```bash
(cd src/native && cmake --preset ios-device && cmake --build --preset ios-device --parallel)
```

```bash
dotnet build src/Paneport.iOS/Paneport.iOS.csproj -c Release
```

The build makes `bin/Release/net10.0-ios/ios-arm64/Paneport.iOS.app`, unsigned; `tools/GenerateNotices.cs` places its third-party notices in it, and `eng/mac/sign-adhoc.sh`, `eng/mac/check-app.sh` and `eng/mac/package-ipa.sh` sign, check and package it as the `ios` job does. On Windows without a Mac, the `ios` job of CI builds both flavors and uploads their `.ipa` files ([dev-environment.md](../../docs/design/dev-environment.md)).

- **Depends on:** Paneport.Core, Paneport.Steam, Paneport.UI and Paneport.Interop, and the Avalonia.iOS package. Nothing may depend on this project; the device test flavor compiles its sources instead.
- **Build:** `net10.0-ios` for `ios-arm64` only. Release compiles everything ahead of time with the interpreter off (C-0009 section 3). The build signs nothing; CI signs the app ad hoc afterwards, with no Apple identity (C-0009 section 5). The bundle identifier is `io.github.recelilious.paneport` (D3). `eng/ci.slnf` leaves the project out (C-0011 section 4).
