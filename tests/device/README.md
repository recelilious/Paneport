<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# device

The device test flavor of the iOS app head (plan section 7.3): the full app plus the developer menu, which the device stages use on the iPhone. It shares the main app's bundle identifier (D12), so installing it replaces the main app and keeps the free account's three apps; it has its own display name, Paneport Test, and embeds the `ios-device-test` build of the host with its test exports.

| File | What it is |
|---|---|
| `Paneport.DeviceTest.csproj` | The project. It imports the head's build from `src/Paneport.iOS/AppHead.props` and compiles the head's sources and Info.plist, instead of referencing the head's project, on which nothing may depend (C-0004 section 2). |
| `DeveloperMenu.cs` | The flavor's part of the composition root: it adds the Developer section with its menu, among it the Steam gate page of L2 steps 16 to 28, whose view model and view live in Paneport.Core and Paneport.UI. The Steam service starts with that page's first opening, with the installation's machine identity from the keychain, and follows the app's returns to the foreground. The menu also lists the main app's JIT setup screen, so that the device run and a walk of the menu's pages reach it. |
| `DeveloperMenuViewModel.cs`, `DeveloperEntry.cs` | The menu, one entry per developer page. A page that cannot be made shows why, in a page of its own. |
| `ExceptionReport.cs` | What a developer page and the log show of an exception: types and method names, and a message only from the runtime's own refusals of code. `DeveloperMenuTests` in Paneport.Core.Tests compiles it with the menu. |
| `DeveloperToolViewModel.cs`, `DeveloperAction.cs` | A developer page: a description, its actions and the result of the last one. |
| `DeveloperTools.cs` | The first pages: Interface conformance, Token store and Crash record; and JIT pool layout, which runs the layout probes P1 to P3 of M4.4 on the JIT code pool and logs the address map ([runtime-ios.md](../../docs/design/runtime-ios.md) sections 5.4 and 6.3); and JIT self-test, which writes a routine of the host's own into the first page of each region of the ready pool and runs it ([jit.md](../../docs/design/jit.md) section 7.1); and Memory, which shows the governor's memory limit, footprint, peak, Game Mode flag and thermal state, and runs the memory tier's canary of 512 MiB, not yet verified on device ([memory.md](../../docs/design/memory.md) section 9). |
| `GuestSession.cs`, `LateNavigator.cs` | What the Console page of L4 needs from this flavor: the session over Paneport.Interop, and the navigator that the page gets before the shell exists ([ios-app-head.md](../../docs/design/ios-app-head.md) section 10). |
| `TestPrograms.cs`, `AddressMapLines.cs` | Pure files, which Paneport.Core.Tests compiles too: the check of the bundled test programs against `SHA256SUMS`, and what the JIT pool layout page reads from the address map. |
| `SignalGateViewModel.cs`, `SignalGateRun.cs` | The signal gate page of L2 steps 11 to 13: the startup check, a run of four hours or ten minutes with live counters, and the verdict; and the run itself, with the host's stress harness, a managed null-reference loop that also reads through a null pointer, garbage collection pressure and a heartbeat. The page keeps the last run in a file and shows it in a later launch ([signals.md](../../docs/design/signals.md) section 9). |
| `ExceptionProbesViewModel.cs`, `ExceptionProbeControl.cs`, `ExceptionProbeException.cs` | The page "Exception probes" for the device check of the managed exception record ([managed-exception-record.md](../../docs/design/managed-exception-record.md) section 10): seven buttons bound straight to the page's own commands, never through `DeveloperToolViewModel`, whose catch-all would keep the app alive. Each throws where an exception goes unhandled: in a posted job, in a queued layout pass, in the tap's own command, in the block of a one-shot `NSTimer`, in the layout pass that the next resize runs (the tester then turns the phone), and on a new thread; each of these ends the app, and the next launch's Diagnostics shows the record. The last faults a task that nothing awaits and collects it, and the app goes on with a log line that names the type. `ExceptionProbeControl` is the control whose measure pass throws once armed, and `ExceptionProbeException` is the type every probe throws, with a made-up path and a made-up token in its message, assembled at run time, that must show nowhere. The simulator walk opens the page and presses none of its buttons. |
| `DeveloperViews.cs` | The pages' views, built in code and matched to their view models by type, through templates from `ViewTemplates.For<T>` in Paneport.UI. A view template must never match null, and Avalonia's generic `FuncDataTemplate<T>` does: with it, the Settings page built the developer menu's view for null and ended the app ([app-shell.md](../../docs/design/app-shell.md) section 5). |
| `OverlayGate/` | The overlay gate page of L2 steps 3 to 10 ([game-view-and-overlay.md](../../docs/design/game-view-and-overlay.md) section 8). Pure files, which the test projects compile too: `OverlayGateLayout.cs` and `PixelRect.cs` (where everything goes, from the size, the safe area and the scale, in whole pixels), `OverlayGatePattern.cs` (the gradient that wraps at 256 pixels, the checkerboard, the round dot and its runs), `TouchTrail.cs`, `BlitClip.cs` (every copy clipped to the texture), `TouchLog.cs`, `MoveRateMeter.cs` (drag rate from the events' own timestamps) and `OverlayGateClock.cs`. `OverlayGateView.cs` is the code-built Avalonia overlay, with no iOS type, so that the UI tests compile it: no background, four buttons with counters, a stick, Animate, Reset and Done, the probe panels from `OverlayBoard.Regions` and readouts on opaque plates, none of which takes a touch. With iOS types: `OverlayGateRenderer.cs` (the pattern, copied into the drawable with one blit encoder a frame, no shaders), `OverlayGateSession.cs` (one run: the overlay, the renderer, the touch observer, the idle timer, the readouts twice a second, and putting everything back exactly once), `OverlayGateViewModel.cs` and `OverlayGatePageView.cs` (the page, which starts the run once for each opening). The project also compiles `../../tools/Shared/OverlayBoard.cs`, the board's geometry, colors and alphas that the blend check tool shares. |
| `PageWalk.cs`, `PlantedPageViewModel.cs` | The simulator walk of C-0011 section 4, which runs only when the launch asks for it, and the planted pages that must fail it ([ios-app-head.md](../../docs/design/ios-app-head.md) section 10). The walk prints its lines and also writes them to `Library/Caches/Paneport/page-walk.txt`, from which `eng/mac/walk-pages.sh` takes its verdict. If the file cannot be written, the walk prints why, and the runner fails the launch with that reason. |
| `../../build/test-programs/` | Not in this folder: the x86-64 Win32 test programs of `tests/win32` and their `SHA256SUMS`, which `eng/mac/build-win32-tests.sh x86_64` and `eng/mac/stage-test-programs.sh` write and the project bundles as `test-programs/`. The folder is the property `PaneportTestProgramsDir`. The project builds without it outside CI, and fails in CI when it is missing. The main app bundles none. |
| `Simulator.entitlements.plist` | What only the simulator build declares, in a section of its executable, so that the keychain works in the simulator. It names no team, and no signature holds it. |
| `packages.lock.json` | The lock file, which only a restore with the iOS workload can write; to renew it without a Mac, follow [dev-environment.md](../../docs/design/dev-environment.md) section 5. |

Building it needs what the head needs: a Mac with the pinned Xcode and the iOS workload, and the `ios-device-test` framework, built first with the CMake preset of that name in `src/native`. From the repository root:

```bash
dotnet build tests/device/Paneport.DeviceTest.csproj -c Release
```

The `ios` job also walks its pages in the iOS simulator, with a build of its own. On a Mac, after building the preset `ios-simulator-test` in `src/native`:

```bash
dotnet build tests/device/Paneport.DeviceTest.csproj -c Release -p:PaneportSimulator=true
eng/mac/walk-pages.sh tests/device/bin/Release/net10.0-ios/iossimulator-arm64/Paneport.DeviceTest.app
```

The `ios` job builds the device build, signs it ad hoc, checks and scans it, and uploads it as `Paneport-test-<commit>`. [ios-app-head.md](../../docs/design/ios-app-head.md) section 10 describes the flavor and its pages, and L1's acceptance steps use them.

- **Depends on:** Paneport.Core, Paneport.Steam, Paneport.UI and Paneport.Interop, as the head does (C-0004 section 2).
- **Not in `eng/ci.slnf`:** it needs the iOS workload (C-0011 section 4).
