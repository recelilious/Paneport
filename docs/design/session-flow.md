<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# Game import and session flow

This document describes how a game gets into the app, how it starts, what the app shows while it runs and what it keeps afterwards, as stage M6.5 is building them (see the [L6 brief](stages/L6-2d-game.md)). The classifier that reads a game's files has its own document, [pe-classifier.md](pe-classifier.md). Where this document and a contract differ, the [contracts](../contracts/README.md) win.

## 1. Scope and state

| Part | Stage | State |
|---|---|---|
| Import pipeline | S6.5.1 | Built |
| PE classifier and synthetic files | S6.5.2 | Built ([pe-classifier.md](pe-classifier.md)) |
| Local title entries and the refusal rule | S6.5.3 | Built |
| Launch flow and session configuration | S6.5.4 | Built; the harness case runs in CI's `runtime` job |
| Relaunch prompt and crash notice | S6.5.5 | Built |
| In-game menu | S6.5.6 | Built, over the input of M6.1 (section 5) |
| Frame ring, `pp_frames_read`, statistics and HUD | S6.5.7 | Built |
| The runtime's report of each present | S6.5.7 | Built, in the display driver of the Wine fork (section 6); the harness's present-count check runs in CI's `runtime` job |
| Session record, export and summary tool | S6.5.8 | Built |
| Connections to M6.1, M6.2 and M6.3 | M6.5 | M6.3's launch check and memory readout are used; M6.1's input and M6.2's audio session are connected on the device (section 11) |
| Translator options, the frame rate cap and the render scale from the entry | S6.6.2, S6.6.3 | Built (section 4); the harness cases run in CI's `runtime` job; the stretch of the smaller picture and the cap on the phone are device checks |
| MetalFX, the host's pacing of the cap, and the player's graphics settings | S8.4.1, S8.4.2 | Built (section 4); how the upscaled picture looks and what it costs are device checks |
| The Dock path of a Steam title | S8.0.1 | Built in the app (section 3.4); no Dock session can start yet |
| Games whose programs start others: how such a game ends, its exit code, the helper policy, the notice of a process left behind | S8.1.4, S8.1.6 | Built (sections 3, 3.3 and 4); a game with a launcher is a device check |
| Thread classes of service | S6.6.4 | Built in the host and in the Wine fork, which follows the threads' Windows priorities ([native-host.md](native-host.md) section 13); the harness checks the log lines of both; not measured on a device |

**A first game has gone through this flow on an iPhone** ([L6 record](../evidence/2026-12-24-l6-2d-game.md)): import, start, performance HUD, measurement, "Quit game" and export. The rest of steps 5 to 18 of L6's acceptance is not yet verified on device, and the iOS code of section 11 is compiled only by CI.

The code is in `src/Paneport.Core/` (`Classification/`, `Library/`, `Sessions/`, `Input/`, `Display/` and `ViewModels/`), the pages in `src/Paneport.UI/Views/`, the iOS side in `src/Paneport.iOS/`, and the frame ring in `src/native/host/frames.c`.

## 2. Import

`GameImporter` brings a folder of files into the library. It never changes a file of a game.

- **Where a folder comes from.** The user picks it with `UIDocumentPickerViewController`, or puts it into `Documents/Import/` through the Files app, which the Import page lists. The storage bootstrap makes `Documents/Import/` at start (C-0004 section 4). The picked folder stays readable while its security scope is open; the page releases it when it leaves the screen, unless a copy still runs.
- **What is refused before anything is written.** A folder with no `.exe` file; the container itself, a folder that holds it, or a folder inside the container that is not below `Documents/`, or `Documents/Import/` itself.
- **Move or copy.** A folder inside the app container is moved, unless it is or holds a link, because a move would bring the link into the library, where the classifier does not follow it and Wine would. Such a folder, and a folder from elsewhere, is copied into a staging folder `library/.staging-<slug>`, which takes the game's place only once the copy and the device entry are done. A cancelled or failed import deletes the staging folder and the device entry, so it leaves nothing behind. Whether a move of a folder within the container keeps working on the device, as it does on the workstation's file system, is not verified there yet.
- **An import that ends with the app.** iOS can end the app in the middle of a copy, and then no cleanup runs. What stays is the staging folder, which is never shown as a title, because the device entry is saved only once the whole copy is there. If the app ends between that save and the move, the entry stays too; the library leaves out an entry that has a staging folder and no folder of its own. `GameImporter.SweepAsync` deletes the staging folder, and with it the entry of a title that has no folder. It runs at each start of the app (`AppStart`), at each look at a folder, before anything is checked or measured, and at each import. It takes its turn like every other operation, so it never touches a copy that runs. The start does not wait for it. A move of a folder makes no staging folder. If the app ends between the save and such a move, the files stay where the user put them, and no sweep finds the entry: it shows as a title that is not installed, until the user removes it on the title's page.
- **Free space.** An import that copies needs the folder's size and 256 MiB more. The free space comes from `NSFileManager`; when iOS does not say, the import does not refuse.
- **Links** are neither followed nor copied: what they point at is not part of the game.
- **Backup.** The library folder is excluded from backup (C-0004 section 4). The mark is renewed after each import (`StorageBootstrap.MarkAgain`).
- **The program and the name.** The page lists the folder's `.exe` files, shallow ones first. If one of them has the SHA-256 that a bundled `local-` entry lists in `exeSha256`, the page proposes that program and the entry's name, and the title takes the entry's slug, because the layers pair by slug ([compat-db.md](compat-db.md) section 4). Otherwise the user chooses, and the slug comes from the name: lowercase ASCII letters and digits joined by single hyphens, at most 64 characters, `game` when nothing is left, with `-2`, `-3` and so on until no folder, device entry or bundled entry has it.
- **The device entry** holds the name, the program, its SHA-256, the architecture of the program's header and the computed `drm`. It is saved before the move, so that a move that stops in between leaves the user's files where they were and a title that shows as not installed.
- **Removal** deletes the files and then the device entry.

One operation runs at a time. The messages of file system exceptions can hold local paths, so neither the user nor the log gets them, only the exception's type.

### 2.1 The library

`ImportedLibrary` lists one title for each local entry of the device layer: installed when its folder exists, `Direct` when the compatibility database says so, and marked as refused otherwise. The title's page makes the same reading each time it loads, and after a declaration, a change of the program or a launch that did not start the game: an import opens the page before the title is in the list, and a launch reads the files again. Steam titles come in M7.1.

### 2.2 A copy on a phone that locks itself

A copy of a large game takes minutes, and a phone that nobody touches locks itself and suspends the app. `GameImporter` therefore takes an `ICopyHold` from the first byte of a copy until the copy has its place in the library or is deleted again. A move takes none, because it only renames the folder. `CopyHold` does two things:

- **The screen stays on.** UIKit has one switch for the whole app, and a running game needs it too. `KeepAwake` counts the holds, and the switch goes back only when the last one is released, so neither a copy nor a game ends the other's.
- **Background time.** It asks iOS for a background task when the copy starts. When the user leaves the app or locks the phone, the copy goes on for the short time that iOS gives. When that time is used up, the task is ended at once, because iOS ends an app that does not do so, and iOS suspends the app. The copy goes on when the user comes back, and the hold then asks for a task again.

If iOS ends the suspended app, the copy is lost, and the next start deletes what it left (section 2). The page asks the user to keep Paneport open until the copy is done.

### 2.3 Changing the program

A folder can hold several programs, and the user can choose the wrong one at the import, such as a tool or an updater. The title's page lists the programs of the title's folder whenever there is one besides the main program, and `GameImporter.ChangeProgramAsync` makes the chosen one the main program:

- Only a program of the title's own folder is accepted, from the same list as at the import, so no path leaves the folder and no link is followed.
- The files stay as they are. The new program is classified and hashed as at the import, and the device entry gets its path, its SHA-256, its architecture and the computed `drm` in one save. The old program's `arguments` and `workingDirectory` go. The name and the player's settings stay.
- The declaration of `ceg` goes, because it covers one main program (section 3.1), and the page offers it again.
- The page locks the change while a launch of the title is live, as it does the removal and the declaration. All three are also locked while a change runs, because the page still shows the old program. The page may have been closed and opened again meanwhile, so the importer also refuses a declaration that was given for another program than the title now has. A launch that is asked for during a change waits for it and then checks the new program.
- The title keeps its identity. One that was imported under a name of its own therefore does not take over a reviewed entry that lists the new program; a new import does.

## 3. The launch flow

`GameSessionController` runs one launch from the choice of a title to the end of its session. The app keeps one controller for its life, because a process runs one session (C-0004 section 1). Its phases:

| Phase | What happens | Leads to |
|---|---|---|
| `Idle` | Nothing was asked yet | `Checking` |
| `Checking` | The files of a local title are classified again, the title is loaded, the refusal rule is applied, the configuration is made (section 4), and the memory launch check of M6.3 runs with `memoryEstimateMiB` and `jitPoolMiB` | `Refused`, `NeedsJit`, `Preparing`, `Failed` |
| `Refused` | The page shows why | `Checking` |
| `NeedsJit` | The JIT state is not `ready`; the page offers the JIT setup (section 3.2) | `Checking` |
| `Preparing` | The app turns to landscape (section 4.1), the title's prefix is made or brought up to date, and its shader cache folder made | `Starting`, `Failed` |
| `Starting` | The game screen is shown and its layer attached, then `pp_session_start` | `Launching`, `NeedsJit`, `Ended`, `Failed` |
| `Launching` | `pp_process_launch`, on a worker thread, since it returns up to 120 s later | `Running`, `Stopping` |
| `Running` | The game runs, its launched program or one that it started | `Stopping` |
| `Stopping` | The screen says so; then `pp_session_stop`. Quit on the Dock path calls `pp_session_begin_stop` first (section 3.4) | `Ended` |
| `Ended` | The relaunch prompt shows (section 3.3) | |
| `Failed` | The launch failed before a session ran; the message says why | `Checking` |

- `PP_E_JIT_NOT_READY` from `pp_session_start` leads back to `NeedsJit`; `PP_E_SESSION_EXISTS` leads to `Ended`, because only a relaunch helps.
- The host refuses a start with `PP_E_INVALID_ARGUMENT`, `PP_E_NOT_INITIALIZED`, `PP_E_WRONG_THREAD` or `PP_E_UNSUPPORTED` before its session counts as having run, which leads to `Failed`. Every other failure, such as `PP_E_IO` for a runtime that cannot be loaded, comes after that point: the session is used, and the launch ends in `Ended` with the relaunch prompt.
- Once `pp_session_start` returned, the run's one session is used, whatever happens next: a failed launch of the program stops the session and ends in `Ended`. A cancellation after that point does the same, and one that nobody asked for, such as a time limit, counts as a failure at every point.
- `LaunchSession` says who has the run's one session. The flow takes it before its first check and gives it back when no session started. The test flavor's Console page and first try share the object, so no two of them prepare a session at once.
- A program that exits before `pp_process_launch` returns is remembered and handled once the call returns.
- **The game ends with its session,** as C-0005 section 2 has it, and not with the launched program, because a launcher may start the game and end (S8.1.4). `GameProcessTracker` follows the session's programs through the host's events, which name the program that started each one. The launched program's process-exited event stops the session only when no program has started another one. Otherwise the flow stays in `Running` until the host's session-ended event, which comes when no program is left that keeps the session. That event stops the session in `Launching` and `Running` in every case.
- **The message names the exit code** of the launched program, in hexadecimal when it is above 255. When that program started others and ended with 0, as a launcher does, the code is that of the title's program that ended last. A launcher can also wait for its game and end after it, so when it ends with 0 at most 10 seconds after another program ended with the code of a crash, that code counts. A helper's code never does. A code of `0xC0000000` or above, with which Windows ends a program whose exception nothing handled, reads "The game crashed (exit code 0xC0000005)." Not called a crash are the loader's codes for a program that never ran (`0xC0000018`, `0xC000007B`, `0xC0000135`, `0xC0000139`, `0xC0000142`), the one of a program that was told to end (`0xC000013A`), and `0xFFFFFFFF`, which programs return themselves.
- **Why a game ended** (the Direct path only). `EndReasonCollector` reads the lines that the session captures (section 8), and those that the runtime hands to the host itself, and keeps one match of each kind. The line about the base address is the runtime's own; the others are captured. A cause needs both a line and an exit code that fits it, so a line that did not end the game names none:

  | Cause | Line holds | Exit code |
  |---|---|---|
  | A file the game needs is missing | `Library NAME (which is needed by ...) not found` | `0xC0000135` |
  | The program's base address is taken | `main image: the program has no relocations, and its base 0x` | `0xC0000018` |
  | The game needs .NET | `Wine Mono is not installed` | any but 0, or a failed start |
  | A function of Windows is missing | `Unimplemented function DLL.FUNCTION called`, or the last `to unimplemented function DLL.FUNCTION, aborting` | `0x80000100` |
  | The game crashed | `wine: Unhandled ` | `0xC0000000` or above |

  A cause whose code is one exact value wins over the two others. `NAME` is kept as a file name alone and `DLL.FUNCTION` likewise, without control characters and at most 80 characters. The harness expects these lines and codes from the runtime, in the cases `missing_dll`, `missing_function`, `null_read` and `dotnet_entry` with their `x86_` forms, and the line about the base in `loader_report_fixed_taken` ([tests/runtime/README.md](../../tests/runtime/README.md)). So a change of the Wine fork that words one otherwise fails there. A cause that is known when the game ends stands in front of the message, as a sentence about the cause and one about what the player can do. For a crash the message itself says what happened, so it comes first and only the advice follows. The last captured lines can arrive after the stop, so the flow asks again when the phase becomes `Ended`, and after that when lines or the session-ended event arrive; a cause that comes only then goes into the notice (section 3.3). A cause is told once. A failed start takes the exit code from the program's process-exited event, or else from the host's message, and names it in place of the host's status, also without a cause.
- **An end with exit code 0 and no present** in the whole session says "The game ended. Paneport did not see a picture from it." in place of "The game ended.", when the presents could be read. A program that draws with GDI alone reports no present either (section 6).
- **Quit** from the menu asks the game to close first. `GameInputRouter` lets go of what is held and sends Left Alt and F4, which Wine's default window procedure turns into a request to close ([input.md](input.md) section 7). The phase stays `Running`, the message says "Asking the game to close.", and the menu can still be opened. When the session's programs end by themselves within 5 seconds (`GameSessionController.CloseBound`), the session stops as after any end. When the time is over, at a second Quit, or when the keys cannot be sent, the flow calls `pp_process_terminate` with exit code 0, unless the launched program has ended already, and then `pp_session_stop`, which ends every program that still runs. After a Quit the message is "The game was quit." and no cause is looked for.

### 3.1 The refusal rule

A local title starts only when `steamApi` and `steamStub` are false and `ceg` is `no` (C-0008 section 5). `LaunchRefusal` names each value that blocks it, and also an unclassified title, a missing program, and a reviewed record that belongs to another build, in which case its classification does not count ([compat-db.md](compat-db.md) section 4). Where the record belongs to another build, the title's page also says that the rating and the reviewed settings are that build's.

**The user's declaration of `ceg`.** Files cannot show CEG (C-0007 section 5). recelilious decided on 2026-12-04 that the user may declare that a local game's main program has none; asked whether the user may set `ceg`, recelilious chose to allow it, which was not the recommended answer. C-0007 1.3 and C-0008 1.2, accepted on 2026-12-05, allow it. The page offers the declaration only for a local title with a program, whose `steamApi` and `steamStub` are false, whose `ceg` is `unknown`, and for which no reviewed entry sets `ceg` for the device's build. It says what the user agrees to, and the user can take it back. The device entry then holds `ceg: no`. It covers the main program only, not programs that it starts. Every launch hashes the file that `executable.path` names and classifies the files again, and the declaration stays only while that hash is the one the entry lists; a marker refuses the title without removing it, and a reviewed `ceg` for the reviewed program wins over it. A change of the program (section 2.3) removes the declaration. No operation of the app replaces a title's files; one that is added must classify the title again ([compat-db.md](compat-db.md) sections 3 and 10).

### 3.2 JIT

Before it asks for JIT, the controller sets the pool size to the title's `jitPoolMiB`, or the default of C-0006 section 4, because the size is fixed when the pool is requested. The user then runs the JIT flow of [jit.md](jit.md) from the title's page and starts the game again.

### 3.3 The relaunch prompt (D9)

**D9, decided by recelilious on 2026-12-04:** option (b) of the brief, a button that ends the app, after which the user opens it again. Asked how the app asks for the relaunch, recelilious answered, in Chinese, with that option: "b: the button ends the app".

Once the session has ended, whether the game quit, exited or crashed, a prompt covers the whole shell. A cause of the end that became known only after it stands below the message, on a line of its own beside the notice of a process left behind. It shows how the session ended and one button, which ends the process with `Environment.Exit(0)`, because iOS has no call for it. Between the two, below a line and the heading "To play again", stands that Paneport has to be opened again after every game, also when nothing went wrong. Without that heading, recelilious took the hint for the reason of a crash (2026-12-24). What the app keeps is on disk by then: each log line and each tick of the session record is written as it comes, and the button first ends a record that still waits for last lines (section 8). Behind the prompt no launch is offered: `CanLaunch` is false for the rest of the run.

**The notice of a process left behind.** When the session-ended event says that a thread of a program did not end (C-0005 section 2, "Processes left behind"), the prompt says below the message: "A program of this game did not end cleanly. Restarting Paneport frees its memory." The log gets a warning with the number of such processes. When the app stops the session, the event arrives after the stop has returned, so the prompt can show first and the notice a moment later (`GameSessionController.Notice`). It holds for both paths.

**The crash notice.** When the previous launch left a crash record (C-0005 section 2), the host's record or the [managed exception record](managed-exception-record.md), the Library says so once. `crash-record.noticed` beside the records holds the SHA-256 of the announced records' bytes, so a later launch does not repeat it. The records stay on Diagnostics until the user dismisses them.

**A session that was cut off.** When iOS ends the app for its memory, no crash record is left, and the next start would look as if nothing had happened. So the first look at the Library after a start reads the newest session record (`SessionRecordStore.TakeUnfinishedAsync`). If the record has no `end` line and its last `app` line says `active`, the page says once that the last game session stopped without an end, with the footprint and the limit of the last reading, and that the export holds more. It names no cause, because the record holds none. A new crash record's notice takes its place, since it says more. `unfinished.noticed` beside the session records holds the name of the record that was announced, or of one that a failed write stopped (below).

An ordinary swipe leaves no notice:

- A swipe closes the app from the app switcher, where the scene is inactive, so the last `app` line of such a record says `inactive` or `background`. iOS can also end an app in the background; that looks the same in the record, and the page stays silent.
- The relaunch prompt shows before the record has its end: `CloseRecord` runs when the host's session-ended event arrives, which is background work of the UI thread, or after 2 seconds without one (section 8). An app that leaves in that time still writes its `app` line, and the prompt's button ends the record first.
- A record of a version without `app` lines cannot tell a swipe from a kill, so it gives no notice.

A failed write, for example on full storage, stops the record while the session goes on (section 8). Its last `app` line can then say `active` although the player quit normally. So the recorder writes the record's name to `unfinished.noticed` when the write fails, and tries again when the app leaves and when the session ends. Such a session never gives a notice, not even when iOS ends the app later, because the record cannot tell the two apart.

Two cases are left in which the next start gives the notice although the player quit normally:

- A write of the record failed, and none of the tries could write its name to `unfinished.noticed`.
- The player closed the app while `pp_session_start` or `pp_session_stop` held the UI thread. The app cannot note then that it leaves.

### 3.4 The Dock path

A Steam title that needs Valve's own client goes through the same phases with more steps. [dock-host.md](dock-host.md) section 4 describes them, and section 6 there holds every message. What differs from the table above:

- `Checking` also asks whether the title can start on this path: its architecture, a supported build of the client, the saved sign-in and the client's packages.
- `Preparing` also unpacks and checks the client, sets the drive `L:`, signs Paneport's Steam service off and hands the token to the host. Whatever fails here leaves the session unused.
- `Running` begins with the Dock host, and its message is "Steam is preparing the game." until a process of the title runs.
- The session-ended event ends the launch. The exit of the launched program, which is the Dock host, does not.
- **Quit** ends no program by itself first. It calls `pp_session_begin_stop`, which returns at once, so that the UI thread does not wait while the Dock host signs Valve's client off ([dock-host.md](dock-host.md) section 4.4), and the phase is `Stopping`. `pp_session_stop` follows with the session-ended event, or after 10 seconds without it (`GameSessionController.QuitBound`).

Before **every** session, a Direct one too, the flow removes the drive `L:` that an earlier Dock session may have left in the prefix, because the session's start publishes each letter that it finds. If that fails, the launch ends in `Failed`.

## 4. The session configuration

`GameSessionConfig` takes the title's effective settings (C-0008) and the app's settings:

| What | From |
|---|---|
| Architecture | `architecture`; only x86-64 starts for now |
| Program and arguments | `executable.path` and `executable.arguments` |
| Working directory | `executable.workingDirectory`, relative to the install folder, which is the `program_folder` of `pp_process_launch` and `D:` ([single-process-wine.md](single-process-wine.md) sections 5 and 9). A missing one means the folder that holds the program: the process starts in `D:\` for `game.exe` and in `D:\bin` for `bin/game.exe`. `.` and `""` mean the install folder itself. Another folder goes to the host as `working_folder`, when it is among the title's files; otherwise the game does not start, and the message says so. The table is in [steam-classification.md](steam-classification.md) section 10 |
| Environment | `environment` of the entry, whose allow list is empty today. Then one variable for each option of `translator`, which is `FEX_` and the option's name in capitals, such as `FEX_TSOENABLED` for `TSOEnabled`; FEX reads them from the session's environment, and the option's value replaces a variable of the same name (S6.6.2). Then `DXMT_CONFIG` as `d3d11.preferredMaxFrameRate=<N>`, when the entry's `frameRateCap` divides the screen's refresh rate (S6.6.3, the row of the graphics settings). If the settings hold a `DXMT_CONFIG` of their own, which the allow list does not let an entry do, the cap goes after it as its last entry, `;d3d11.preferredMaxFrameRate=<N>`, and a value that ends in a semicolon or white space loses it first; DXMT reads the variable as entries apart by semicolons and keeps the last entry of a name, so the cap wins over one of its name in the settings' value. For `metalFx: spatial` come `DXMT_METALFX_SPATIAL_SWAPCHAIN` as `1` and a further entry of `DXMT_CONFIG`, `d3d11.metalSpatialUpscaleSize=<width>x<height>` with the screen's own pixels (S8.4.1). Then `LANG` and `LC_ALL` as `de_DE.UTF-8` for the settings' `de-DE`, `en_US.UTF-8` for a tag the app does not know. This answers the question that [app-shell.md](app-shell.md) section 10 left to this stage; what a game gets from them stands below the table, under "The region". Last comes `WINEDLLOVERRIDES`, which has Wine load its own XInput even where the game's folder holds another ([input.md](input.md) section 5). An entry can set none of the session's own variables: these three, `DXMT_CONFIG`, `DXMT_METALFX_SPATIAL_SWAPCHAIN` and the `FEX_` variables. The host drops `DXMT_SHADER_CACHE` and `DXMT_SHADER_CACHE_PATH` from the block, because it sets the shader cache itself |
| Translator options | The allow list holds `TSOEnabled`, `VectorTSOEnabled`, `MemcpySetTSOEnabled` and, since S8.4.3, `HalfBarrierTSOEnabled`, `Multiblock` and `X87ReducedPrecision`, each `"0"` or `"1"` ([compat-db.md](compat-db.md) section 2). `GameSessionConfig.Create` makes the variables above from the effective settings, and refuses the launch (`This game's settings hold a translator option that this version of Paneport does not know.`) for a key or a value that the table `TranslatorOptions` does not hold, which the loader refuses earlier, so that is a second guard |
| Graphics settings | `renderScale`, `metalFx` and `frameRateCap` form `GameSessionConfig.Graphics`, which `ShowAsync` hands to the game screen before the host's session starts. `GameDisplay` gives the host the screen's scale times `renderScale` as the display's scale, limited to the host's 0.5 to 8 (`GameGraphics.HostScale`), so a render scale of 0.5 on a screen of scale 3 makes a monitor of 1.5 times the points, and the layer stretches the smaller picture ([display-driver.md](display-driver.md) section 3). The cap: the screen's refresh rate (`IGameScreen.RefreshRate`, the screen's `MaximumFramesPerSecond`) goes to `GameSessionConfig.Create`, which passes a cap that divides it as `DXMT_CONFIG` and clears one that does not, or one that cannot be checked, from `Graphics` with one warning in the log. The rate is 0 when the game view is in no window, since there is no screen to ask ([game-view-and-overlay.md](game-view-and-overlay.md) section 4), and the app does not make one up. The cap is then left out, and the warning says that the screen's refresh rate is not known, where for a rate that the cap does not divide it says that it does not divide it (`GameGraphics.RateIsKnown` tells the two apart). The monitor that the game sees still needs a rate, from 1 to 1000, so `GameDisplay` reports 60 Hz for a view in no window, with a warning in the log, and the next resize or attach that finds a window reports the screen's. The app also gives the cap to the host before the session starts (`pp_frames_set_cap`), and 0 when there is none; the host then holds each present back until its time, for every API that presents through the display driver ([display-driver.md](display-driver.md) section 6, S8.4.2). MetalFX: `IGameScreen.Pixels` gives the size of the game view in the screen's own pixels, rounded as the host rounds the monitor's, and DXMT upscales every finished frame to it ([graphics-dxmt.md](graphics-dxmt.md) section 5). A view in no window has no size to give, and MetalFX is then left out with one warning in the log |
| The player's settings | The page `GameGraphicsViewModel`, which the page of a title opens, shows the settings that the next launch uses and saves each change at once in the device layer: the resolution as full, 90, 80, 70, 60 or 50%, the upscaling on or off, and the frame rate limits that divide the screen's rate, from half of it down to 24. A change writes only the setting that was changed, so that a reviewed value of another one stays in force. "No limit" over a reviewed limit is stored as the screen's refresh rate, since a missing value would bring the reviewed one back. A limit that the session would leave out says so. The recommended settings are the reviewed ones, or the defaults: the button removes the player's three. A device entry that this build cannot read is not replaced (compat-db.md section 6), and the page then changes nothing |
| Prefix | `shared`, or the title id for `prefix: isolated` (plan section 7.4) |
| Shader cache folder | One per title below `Library/Caches/Paneport/shaders/` |
| JIT pool, memory estimate | `jitPoolMiB`, `memoryEstimateMiB` |
| Programs that may not start, and helpers | `helperPolicy.blockedExecutables` and `helperPolicy.helperExecutables`, paths below the install folder. They go to the host as `blocked_programs` and `helper_programs` of `pp_session_config_t`, with that folder's Windows path, `D:\` on the Direct path (`GameSessionConfig.InstallFolder`). The session refuses to start the first, and the second do not keep it. The lists that Paneport has itself are in the Wine fork ([pseudo-processes.md](pseudo-processes.md) section 10.2) |
| On-screen gamepad layout | `touchLayout`, or `standard`. It goes to the overlay and not to the host: the view model of the overlay finds the layout by the name, and a name that this build does not ship shows the standard layout and writes one warning ([input.md](input.md) section 10) |

The drive of the install folder is the answer to the brief's question on drive letters: no mapping of the library folder is needed beyond `program_folder`.

The harness case `session_config` starts `console.exe` with the configuration of a fixture entry, through `program_folder`, and the program prints its arguments, its working directory `D:\` and the variables ([runtime-macos-harness.md](runtime-macos-harness.md) section 5.7). `SessionConfigCaseTests` holds the case and the entry together, and the two cases `session_working_folder` and `session_working_folder_below`, which name a working folder, with what the app passes.

**The region.** Wine takes the locale, the language and the code pages of the program from `LANG` and `LC_ALL`, and where the system does not know that locale, it reads `LC_ALL` itself. The harness cases `region_german`, `region_japanese` (with an `x86_` twin) and `region_chinese` expect the code pages 1252, 932 and 936 and the locales de-DE, ja-JP and zh-CN, and a file whose name is written in that code page. The session sets no `TZ`, and it should not start to: Wine takes the name of the time zone from it, but the variable reaches the program too, where the C library reads a name such as `Asia/Tokyo` as 0 minutes from UTC, as the library of Windows does, and a program that asks it for the local time gets UTC. The Japanese and the Chinese case set `TZ` and expect both. Without `TZ`, Wine takes the zone from the link `/etc/localtime`, when that leads below `/usr/share/zoneinfo`, and otherwise looks for a zone with the same clock, which may bear the name of another place. Which name the phone gives is open: `saves.exe region` of the device test flavor prints it.

### 4.1 Landscape

**A game is always landscape.** This is a default, decided under the delegation of 2026-12-22 and open to change. Before it, a launch with the phone upright gave the game a monitor of 1206 by 2622 pixels, and the picture of a game that never resizes its swapchain was stretched after a turn ([the record of L5](../evidence/2026-12-20-l5-one-triangle.md)).

- **When.** `LandscapeHold` holds the app in landscape from the phase `Preparing` until the game screen is hidden, or until a launch that has not started a session ends. The checks come first, so a refused title, or one that needs JIT, leaves the page as the phone is held.
- **How.** `RootViewController` supports the two landscape orientations only, tells UIKit so, and asks the window scene for landscape. Its set is otherwise that of Info.plist. The phone may still be turned from one landscape side to the other, which keeps the size.
- **The wait.** iOS turns the screen in its own time. The launch waits until the game view is wider than high, for 2 seconds at most, and only then goes on. It does so twice: when `Preparing` starts, and at its end, right before the game screen is shown and the layer is attached with the size that the screen then has. The second wait asks iOS again. It is there because iOS may have refused the first time, such as while the scene was not active, and because a return to the app during a long preparation can show the screen upright for a moment, as the record of L5 saw before this change. It takes no time when the screen is in landscape. When the time of a wait is up, the launch goes on with the size that the screen has, and the log says so. A game can therefore still start upright when iOS does not turn the screen in either wait, or when the player leaves the app at the second one. The hold stays, and a turn that comes later resizes the display as any turn does. When iOS refuses, the log has its answer, and the wait goes on, because the changed set can turn the screen without the request.
- **MetalFX.** The configuration is made during the checks, before the turn, so `metalSpatialUpscaleSize` gets the screen's pixels with the longer side across. That is the size after the turn. Should the screen stay upright, DXMT exchanges the two numbers ([graphics-dxmt.md](graphics-dxmt.md) section 5).
- **Not held.** The programs of the test flavor's console keep every orientation, because steps of the device runs turn the phone on purpose.

Apple's documentation says that the system chooses from the orientations that are both asked for and supported, and that a request can be denied. It does not say what a request does while the user's rotation lock is on, or whether the app turns back by itself when all orientations are allowed again (section 13). Both are device checks (section 12).

## 5. The in-game menu

The overlay is a transparent Avalonia view over the game view ([game-view-and-overlay.md](game-view-and-overlay.md) section 2): a small menu button, the HUD, a status line while the game starts or stops, and the menu.

- **Opening.** The button, or a controller: **View and Menu held together for half a second** (`MenuChord`). Both must be released before the combination fires again. These two buttons are rarely held together in a game. The input layer of M6.1 feeds `MenuChord` and raises `IGameInput.MenuRequested`.
- **Entries.** Resume, the phone's keyboard shown or hidden ([input.md](input.md) section 7.1), Quit game, the performance HUD on or off, the on-screen gamepad on or off (only where there is one), and the 10-minute measurement, whose start closes the menu.
- **Quit game** closes the menu first, so that the input passes again, and then asks the game to close (section 3). Its second use, while the game is asked, ends the game at once.
- **Input.** While the menu is open, `IGameInput.IsBlocked` is true, so nothing reaches the game. On the device `GameInputRouter` is that input (M6.1); `NoGameInput` remains for a head or a test that sends none to a game.
- **The game keeps running.** The menu does not freeze the game's threads. A freeze would need a new host function (C-0005 section 1), could stop a thread while it holds a lock that the audio or the presentation needs, and would hide the load that the HUD and a measurement report. Games that need a pause have their own.
- **System gestures.** While the game shows, the home indicator hides, a first swipe from any edge goes to the game instead of the system, and the screen does not turn itself off.
- Touches outside the button, the HUD and the open menu pass through to the game view ([game-view-and-overlay.md](game-view-and-overlay.md) section 5).

## 6. Frame times and the performance HUD

**Where frame times come from.** The host keeps a ring of the newest 8192 presents (`PP_FRAMES_CAPACITY`), more than two minutes at 60 frames per second, each with a sequence number and the time of the host's monotonic clock. `pp_frames_read`, version 1.12 of the host interface, reads it from a cursor, on any thread. Neither the writer nor the reader waits. A writer takes a sequence number, then writes the time into the slot of that number as two words, each holding the number's tag and half of the time; a word is replaced only by a present that is not older, so a writer that was held up while later presents lapped the ring finds a newer tag and drops its own present instead of overwriting theirs. A reader takes a present only when both words carry its number's tag, treats a word of a newer number as the loss of the present, and ends its copy at a present whose writer has not published yet (`frames.c` explains the design). Presents that were overwritten or dropped before they were read are skipped, and the monitor does not count the time across such a gap as a frame. Under a frame rate cap the host first holds the thread back until its present is due and records the present after the wait, so the ring shows the pace that the game got (S8.4.2).

**What reports a present.** DXMT hands every drawable of a swapchain to `present_drawable` of the table that the display driver exports ([display-driver.md](display-driver.md) section 6). The driver calls `report_present` of the Wine bridge there (bridge version 5, C-0005 section 3), once for each drawable, and the host takes the time of its monotonic clock and puts it into the ring. The wait of a frame rate cap comes earlier, before the driver takes the drawable (`wait_for_present`, bridge version 10). The time is therefore taken when the swapchain submits the present, on the thread that submits it, before the command buffer is committed: it is neither the end of the GPU's work nor the moment at which the screen shows the image. A swapchain gets drawables no faster than the layer hands them out, so the times follow the rate of the frames that reach the layer. The evidence of a measurement names this point, because different points give slightly different numbers.

**What is not counted.** A present without a drawable, as while no layer is attached, reports nothing. The images that the driver composes of windows are not frames: a program that draws with GDI alone reports no present, and the HUD and the measurements say "no frames reported" for it.

**No picture yet.** On the Direct path, when a game has run for 30 seconds with the app active (`SessionMonitor.PictureWait`) and the session has had no present, the record gets a `picture` line (section 8) and the overlay says for ten seconds: "Paneport has not seen a picture from the game yet. Some games take longer to start." The warnings about memory and heat go before it, and it goes at the first present. A reading that fails is not taken as "no present". This happens once a session.

**The check.** The harness case `d3d11_triangle` compares the presents counted while the program ran with the frames that the program says it drew, within 1 (`present_count`, [tests/runtime/README.md](../../tests/runtime/README.md)).

**The HUD** shows, redrawn at most twice a second because an overlay that animates competes with the game for GPU time (avalonia_ui_layer.md section 3.1):

- the median and 1% low frame rate of about the last five seconds;
- those of the running or the last measurement, and how often leaving the app interrupted it (section 7);
- the footprint and the memory limit, the Game Mode flag and the thermal state, from `MemoryWatch` of M6.3 ([memory.md](memory.md) section 7).

## 7. Frame rates

From the times between presents, over a set of *n* frame times sorted from short to long:

- **Median:** 1 divided by the median frame time.
- **1% low:** 1 divided by the frame time at position ⌈0.99 *n*⌉, the 99th percentile of frame times.
- **Mean of the slowest 1%:** the number of the slowest ⌈*n*/100⌉ frames divided by the sum of their times. The summary tool reports it beside the 1% low.

`GameFrameRates` computes them in the app and `FrameRates` in `tools/Shared/SessionReport.cs`, because a tool includes only shared files; a test holds the two together. A measurement lasts ten minutes, or until the user stops it or the session ends.

**Trips out of the app.** The game view's layer is detached while the scene is not active, so a call, Control Center or the background stops the presents. The time from the last present before such a trip to the first one after it is not the time of a frame: `SessionMonitor.NotePresence`, which hears the scene, forgets the last present at each change. A measurement stands still during a trip: neither the time nor a frame that still comes counts, so ten minutes are ten minutes in the app. The HUD and the summary tool say how often a trip interrupted the measurement, because the first frames after a return may be slower, and whether such a run counts for a gate is for the reader to decide.

The recent rates cover the newest frames whose times add up to about five seconds; once no present has arrived for five seconds, there are none, rather than the rates from before the stall.

## 8. The session record and its export

**The record.** `SessionMonitor` follows the controller from `Starting` to the end. `SessionRecorder` writes one JSON object per line to `Library/Caches/Paneport/sessions/<start>-<title id>.jsonl`, flushed every half second, and at once when the host's lines bring a captured one (below) or an error, so a record survives the relaunch and a crash up to its last flush. The folder keeps the ten newest records. iOS may purge caches when storage runs short, so an export that matters should be made soon after the session.

| `type` | Members |
|---|---|
| `session` (first line) | `format` 1, `startedUtc`, `titleId`, `gameBuild` (the SHA-256 of a local title's program), `paneportVersion`, `commit`, `configuration`, `device` (model identifier), `iosVersion`, `iosBuild`, `entitlements`, `gameMode`, `memoryLimitMiB`, `jitPoolMiB`, `shaderCache` (`files`, `bytes`; below), `locale`, `graphics` (`renderScale`, `metalFx`, `frameRateCap`), `touchMode`, and for a Steam title `scan` (`ms`, `files`, `bytes`) and `download` (`startedUtc`, `finishedUtc`) |
| `frames` | `s`, the time at which the first of its times begins (below); `ms`: up to 600 times between presents, in milliseconds |
| `started` (as it happens) | `s`, `what`: `program` or `picture`; `sincePlayMs` |
| `memory` (every second) | `s`, `footprintMiB`, `peakFootprintMiB`, `availableMiB`, `limitMiB`, `thermal`, `pressure`, `gameMode` |
| `measurement` | `s`, `state`: `start` or `end` |
| `cpu` (every two seconds; below) | `s`, the end of the interval; `seconds`, its length; `frames`, the presents in it; `ms`: `server`, `encode`, `finish`, `guestHighest`, `guest`, `busiest`, `main`, `host`, `other`, in milliseconds |
| `app` (first as the session begins, then at each change) | `s`, `state`: `active`, `inactive` (a call, Control Center, the app switcher) or `background`; at a return, `awaySeconds` |
| `log` | `s`, `level`, `from`, `text`, `continuation`, `dropped` |
| `picture` (at most once) | `s`, `state`: `none`, no present had come when the game had run for 30 seconds (section 6) |
| `input` (before `cause` and `end`) | `controller`, `events` (`gamepad`, `key`, `mouseMove`, `mousePosition`, `mouseButton`, `mouseWheel`, `touch`), `onScreenSeconds` |
| `cause` (only when one is known, before `end`) | `s`, the time of the end; `kind`: `missingLibrary`, `takenBase`, `dotNet`, `missingFunction` or `crash`; `exitCode`, when known; `name`, the library or `DLL.FUNCTION` |
| `end` | `s`, `reason`, `exitCode`, `quit`, `logLinesLeftOut` |

`quit` is there only after a Quit on the Direct path: `closed` when the game ended by itself after it was asked, `timeout` when Paneport ended it after the wait, `again` when a second Quit did, and `direct` when it could not be asked.

**The processor time.** A `cpu` line says how much processor time the groups of threads of [native-host.md](native-host.md) section 13 used over an interval: the wineserver (`server`), DXMT's encode and finish threads (`encode`, `finish`), the other guest threads of the highest class (`guestHighest`), all other guest threads (`guest`), the main thread (`main`), the host's other threads (`host`) and the rest (`other`). `busiest` is the single thread of `guestHighest` and `guest` that used the most in that interval; its time is in its group's too. The monitor reads the times (`pp_threads_read_times`, version 1.24) when the session begins, which is the baseline, then every two seconds, and also when a measurement begins or ends and when the app leaves. A measurement that the session's end cuts off is the exception: the game's threads are gone by then, so its last interval, of at most two seconds, has no line. So no interval lies half in a measurement: the line of the interval that ends at an edge stands before that edge's `measurement` line. At the return to the app the monitor takes a new baseline and reads nothing while the app is away, so no interval reaches over a trip. The two-second reading is left out when another one was less than a second ago. A thread that the reading before did not have counts with all its time, and a thread that is gone or whose time fell counts nothing. So the lines miss what a thread used in the last up to two seconds before it ended, and what all threads used after the last reading of the session. A reading that fails, as on a host without the function, is logged once, and the session reads no more. No name and no identifier of a thread is in the record.

**The settings and the Steam values.** They are here so that a tester can fill in an evidence record from the export.

- `graphics` is what the session applies (section 4), not what was asked for: a limit that does not divide the refresh rate is left out, and so is MetalFX on a screen whose size is not known. No `frameRateCap` means no limit.
- `touchMode` is `direct`, `trackpad` or `off`, read last, once everything else is ready and right before the game screen reads the same setting ([input.md](input.md) section 9).
- `scan` is the cost of this run's scan of the title's folder ([steam-classification.md](steam-classification.md) section 6). A title that the user brought in has none: its files are read again at each launch, and nothing measures that.
- `download` gives when the title was put into the queue and when its files were in the library, pauses included ([library-and-downloads.md](library-and-downloads.md) section 8). It is there only when the download, or the latest update, ended in the same run of the app as the session, because nothing keeps the times after that. A record without it says nothing about the download.

`format` stays 1: the older members did not change, and a reader ignores a member that it does not know. An export of an older build has none of the new ones, which the summary tool shows as "unknown" or "not recorded".

**The time of a `frames` line.** Its `s` is the time of the present that begins its first interval. The present times are the host's monotonic clock and `s` is the session's clock, so `SessionMonitor` keeps the smallest difference between the time of a read and the newest present that the read brought. A read never comes before the present it reads, so that smallest difference is right to within about a frame once a read has followed a present closely. It starts anew at each change of the app's presence, because one of the two clocks can stand still while the phone sleeps. Each line of a batch that is split has its own `s`, a gap of lost presents starts a new line, and no `s` is below 0 or below that of the line before.

**The start.** `sincePlayMs` counts from the moment the player tapped Play, which is the phase `Checking` of the same launch, so a launch that was refused or needed JIT does not count. `program` is written when the phase becomes `Running`; on the Dock path that is when the Dock host runs, before the game itself does (section 3.4). `picture` is the session's first present, with its own time through the difference above; it can come before `program`, and a game that presents nothing has no such line.

**The shader cache.** `shaderCache` is the title's shader cache folder as the session found it: the files and their bytes, counted through its folders without following links, and no further than 10,000 files. No file is named. A folder that is not there gives 0 files, and one that cannot be read gives no member.

**The input.** The `input` line says what reached the host from the session's start to its end. `events` counts the events of each kind that the input router's sink took; a gamepad event is one state, or one gamepad that went away. `controller` is the category that GameController gives for the controller that last reached the game with something pressed or moved, such as "DualSense", or "unknown" where iOS gives none; without such a state there is no member. `onScreenSeconds` is how long the on-screen gamepad showed from `program` on, without the time the app was away and without the time the phone's keyboard was open. No name of a controller, no key and no key code is in the record. A record that was cut off has no such line.

`s` is the time since the session started, in seconds, on a clock that can stand still while the phone sleeps. `awaySeconds` therefore follows the wall clock, and is never less than the time on the other one. The `app` line of a change is in the file at once, because iOS may suspend or end the app right after it. A record without such lines comes from an older version, and its frame times and its measurement can hold trips that nothing marks; the summary tool then shows the trips as "not recorded".

A record keeps the first 4000 log lines, which say how the game started, and after that up to 1000 warnings and errors; `end` counts what was left out. A write that fails stops the record, and never the game; section 3.3 says what the next start makes of such a record.

**The reason of a failure.** Wine and DXMT print why a program failed to the app's descriptor 2 alone, so a session captures it, in the app that ships too ([native-host.md](native-host.md) section 6). Its lines are `log` lines from `runtime` with the prefix `stderr: `, at the level of a warning. The host hands over at most the first 500 and the last 200 of a session, which together stay below the 1000 warnings that a full record still takes. The last ones come when the session ends, so their `s` is the end's. The start and the stop of a session hold the UI thread, so the lines that they bring reach the app only after the launch flow has ended: the record stays open until the host's session-ended event, which comes after the last line, or for 2 seconds after a start that the host refused before it began, which brings no such event. These lines, and what a Windows program prints, go into the record and nowhere else: the app's own log file leaves them out, because it outlives the session and the export of another game's session takes lines from it. The device test flavor alone logs them, under the source `Program`, and its Previous run page shows them.

**What a dying app loses.** When the whole app dies, by a crash or a forced close, the record keeps what the UI thread has written. A captured line is in the file as soon as the UI thread has taken it from the host. Three kinds of lines are lost: those that still wait in the host for the end of the capture ([native-host.md](native-host.md) section 6); those that came in the last moment, before the UI thread took them; and all that come while `pp_session_start` or `pp_session_stop` holds the UI thread. So the record of an app that dies inside `pp_session_start` holds none of the lines of that start. What is left of them then is the app's log file, which has the host's and the runtime's own lines but no captured one, and after a crash the crash record.

**The export** writes the record's lines to `sessions/export/paneport-session-<name>.jsonl`, adds what the app knows besides them (below) and offers the file through the share sheet. A last line of the record that a crash cut short is left out. `PersonalDataRedactor` removes from every text that the app did not make itself what C-0012 section 4 lists: the device's name and the re-signed bundle identifier, which only the app knows (it ignores the names that iOS gives every device of a kind, such as "iPhone", which name no one); names such as "Name's iPhone"; e-mail addresses; values after labels such as UDID, ECID, serial number, team ID, Apple ID, user name, token, depot key and manifest request code; web tokens; team prefixes; the prefix of a line of the system's log, as NSLog writes it (the date, the time with its zone offset, the process's name and its ids), which the capture of descriptor 2 can take in (the message stays); UUIDs and UDIDs; long hexadecimal strings; Steam identifiers and other long numbers; user folders of Windows paths, except the template prefix's `paneport` and `public`; device and computer paths, with forward slashes, with backslashes or in Wine's `\??\unix` form, up to a double quote, a comma, a semicolon or the end of the line, because container paths hold spaces; and IP addresses. It errs toward removing too much, and no redaction is certain, so the app tells the user to read the file before sending it. The values of the members that the app makes itself, such as `commit` and `gameBuild`, are written as they are.

L2's gate texts use the same redactor, line by line (`RedactReport`): the summaries of the three gate pages, the record of a signal gate run, when it is written and when it is read, and the build and device lines of the developer menu. A line stays as it is only when it holds nothing but the commit, or that Steam granted or refused a depot key or a manifest request code, which the rules would take for a key and for the value after its label.

**After the session's lines.** The session's lines come first and are what they were before anything followed them. The further lines are made by `ExportContext`, which the head fills; a head without a source leaves its lines out. Every text in them goes through `PersonalDataRedactor` too.

| `type` | Members |
|---|---|
| `export` (the first of them) | `exportedUtc`, `paneportVersion`, `commit`, `configuration`, `device`, `iosVersion`, `iosBuild`, `session` (whether a session's lines stand before it) |
| `earlierSession` (each other kept record, newest first) | `startedUtc`, `seconds` (of its last line with a time, `frames` lines aside), `exitCode` of its `end`, with the `kind` of its `cause` line as `cause`, or without such a line the `reason` of its `end`; or `ended` false. Never the title, and no name from the game: the reason of an end with a known cause can hold one |
| `crash` | The host's crash record of the previous run, as read at launch: `summary` and `rows`, the rows of the Diagnostics page. A malformed record's `summary` names the problem. No line without a record |
| `managedException` | The same for the managed exception record, with every frame, `commit` and `version` in place of the Build row, and `pairsWithCrash` when there is a host record too |
| `jit` | `state`, `reason` for a failure, `poolMiB`, `requestedMiB`, in the words of "Export diagnostics"; `problem` when the host cannot tell |
| `appLog` | `run` (0 for this run, then up to 3 earlier ones), `text`, one line of the log, oldest first within a run: at most the last 300 of this run and 100 of each earlier one, each cut at 2000 characters. The number of a Steam app or depot is `<id>`. Lines that a program can have made are withheld: those of the source `Program`, and those of `NativeHost`, under which older builds logged the host's lines and a program's alike |
| `appLogEnd` | `run`, `leftOut`: how many older lines of that run were left out; `withheld`: how many were withheld, when there are any |

The log is flushed first, for at most a second, and its files are read off the UI thread. A part that cannot be read leaves a line with its `type` and `problem`, and the export goes on. Without a session the file holds these lines alone, is `paneport-app-<UTC time>.jsonl` in the same folder, and the page says so; the button "Export the last session" is there before the first session too.

## 9. The summary tool

[tools/SessionMetrics.cs](../../tools/SessionMetrics.cs) reads an export:

```powershell
dotnet run tools/SessionMetrics.cs -- <export.jsonl> --rating playable --evidence docs/evidence/<name>.md
```

It prints the metrics table of an evidence record, with the settings of the session and, for a Steam title, the scan and the download when the export holds them, a `reports` entry for the title file (C-0008 section 4), with placeholders where the app cannot know a value, where the **long frames** were, what took the **processor time per frame**, what the runtime printed as **captured lines**, and a summary of the log: the counts of warnings and errors, the first errors, and the **Direct3D device lines**. The table also has the times from Play to the program and to the first picture, whether the shader cache was cold (no files) or warm, with its files and bytes, the controller, the events, and the minutes on the on-screen gamepad. The row "Cause of the end" gives the kind of the `cause` line in words, with its name and its exit code in hexadecimal; without that line it says "none known", and "not recorded" for an export of an older build, which has no `export` line. "How the game was quit" is there when `end` has `quit`, and "No picture yet after", with the time of the `picture` line, when there is one. A last section, "Besides the session", prints the earlier sessions, the crash and managed exception records, JIT, and the number of log lines with the last 20 of this run. An export without a session prints that section alone, and a value that an older build did not write is "not recorded". The frame rates of the table and the entry are those of the last measurement, or of the whole session when there was none, which the table says. The row "Frame times counted" also says when leaving the app interrupted the measurement, and the row "Trips out of the app" counts the trips of the whole session. The `reports` entry has no field for either, so read the table before you use its numbers.

A device line starts with one of the prefixes of DXMT's log, `info:  `, `warn:  ` or `err:   `, and names `D3D11`, `D3D10`, `D3D_FEATURE_LEVEL` or `DXGI`. On a phone it comes from the runtime with the prefix `stderr: ` (section 8), which the summary leaves out; a line of the program's own output or standard error counts too. The device runs of [L5](../evidence/2026-12-20-l5-one-triangle.md) showed what DXMT writes when a program makes its device: `info:  Maximum supported feature level: D3D_FEATURE_LEVEL_11_1` and `info:  Using feature level D3D_FEATURE_LEVEL_11_0`.

**Processor time per frame.** The table has a row for each group of the `cpu` lines, one for the busiest guest thread, which is part of a guest group above it, and one for the sum of the groups. For the last measurement, from the intervals between its two lines, and for the whole session, it gives the milliseconds per frame, which is the group's time divided by the presents of the same intervals, and the share of one core, which is the group's time divided by the length of the intervals. An interval without presents counts for the share and not for the time per frame. An export without `cpu` lines says so in one sentence.

**Long frames.** The section says when the first frame began, counts the frames longer than 25, 40 and 100 ms (a missed refresh at 60 and at 30 fps, and a stall) with their shares, for the session and for the last measurement, and lists the ten longest frames over 25 ms. Below each stands what the record holds from 2 s before its start to 2 s after its end, at most five lines: first the `jit code:` lines ([runtime-ios.md](runtime-ios.md) section 4.4), changes of the thermal state and of the memory pressure and trips out of the app, then warnings and errors.

A `frames` line holds lengths. In a record of an older build it has no time, and then frames that follow one another form a chain, in which frame *k* ended at *c* plus the lengths up to it. A `memory` line of time *A*, written after the frames of the same tick, bounds *c* from above by *A* less the lengths so far, and *c* is the smallest of these bounds. A chain ends at an `app` line, and before a frame that would have ended more than 20 ms before a `memory` line that it was read after, because presents were lost in between. A chain without a `memory` line ends at the next line that has a time, and without one it follows the chain before it. A `frames` line with the member `s` (section 8) is placed by it, and the tool takes that time.

What this can miss: after lost presents, the frames of the `frames` lines up to the next `memory` line can lie too early by the lost time; a loss shorter than about a frame is not noticed; and a log line's time is the moment at which the app took it, so lines that came while a start or a stop held the app, among them the last captured ones, carry a later time. Past 4000 log lines a record keeps no information lines, such as `jit code:`, and the section says from when.

**Captured lines.** The lines from descriptor 2 are counted for each minute of the session as `err`, `fixme`, `warn` (by Wine's `<thread>:<class>:` or DXMT's `err:   ` and `warn:  `) or other, with the lines that the host left out or dropped and the five most frequent messages, the thread's number aside.

**The log summary** gives the exit code in hexadecimal too, also behind the decimal one of the host's lines among the last ones, because the end of a failed start names none. Its first errors are the lines of the level `error`, and the captured lines of the class `err` or that start with `wine: `, since every captured line has the level of a warning. It sums up the code pool from the `jit code:` and `jit pool: regions` lines, and ends with the last 20 log lines.

## 10. Tests

| What | Where |
|---|---|
| Import: progress to 100%, cancel, free space, backup mark, removal, slugs, matching a bundled entry, refusals, the declaration | `tests/Paneport.Core.Tests/Library/` |
| What an interrupted import leaves: the look deletes it before it measures the free space, the sweep at the start, the entry without files, a copy that runs | `GameImporterTests`, `AppStartTests` |
| The hold of a copy: taken for a copy that ends, is cancelled or fails, never for a move; the screen beside a game's hold; background time used up, refused and asked for again | `GameImporterTests`, `CopyHoldTests` |
| The launch path on the title's page after an import, the declaration, a change of the program and a refused launch | `TitleDetailsViewModelTests`, `GamePageTests` |
| Changing the program: the new hash and classification, the lost declaration, the files that stay, a program outside the folder, one that is gone, a launch that is live or follows at once | `GameImporterTests`, `TitleDetailsViewModelTests`, `GamePageTests` |
| Launch flow against a fake host and session; the configuration; the harness case | `tests/Paneport.Core.Tests/Sessions/` |
| A launcher that ends before its game, one that waits for it, the exit code that counts, helpers, a process left behind | `GameProcessTrackerTests` and `GameSessionControllerTests` there; the notice on the prompt in `GamePageTests` |
| The Dock path: the order of its steps, each refusal, each way out, the drive, the messages, the offer of the packages | `DockLaunchTests` there, `tests/Paneport.Core.Tests/Dock/`, `SteamTitleDockTests` and `SteamTitleDockPageTests` |
| The settings, the scan and the download in the record, its export and the table; an export without them | `SessionMonitorTests`, `GameSessionControllerTests`, `SteamFlowTests`, `GamePageTests` |
| Frame rates, monitor, record, the last lines of a session that failed or stopped, export with planted personal values, summary tool | `tests/Paneport.Core.Tests/Display/` and `Sessions/` |
| Long frames placed in time (stalls, trips, lost presents, `s` in `frames`), captured lines, the failed start, the exit code and the code pool in the summary | `SessionTimelineTests` there |
| Trips out of the app: outside and inside a measurement, across its end, without a return; an old record | `SessionMonitorTests`, `GamePageTests` |
| The times of `frames` lines, the `started` and `input` lines and the shader cache in a session | `SessionMonitorTests`; `GameInputRouterTests` for what the router counts |
| The export's further lines, planted values, an export without a session, a source or a readable log, the shader cache's count, the tool on these and on an old record | `SessionExportTests`; `FileLogTests` for the earlier runs' files; `GamePageTests` for the button |
| A session that was cut off: with an end, a trip, a cut line, no `app` line, no lines, an unreadable file or a failed write; said once; a crash record's notice in its place; the end that the prompt's button writes | `UnfinishedSessionTests`, `GamePageTests` |
| The thread times between two readings; the `cpu` lines in a session: their interval, the edges of a measurement, a trip, a source that fails, no source, the end | `ThreadTimeTallyTests` and `SessionThreadTimeTests` in `tests/Paneport.Core.Tests/Sessions/` |
| The tool's processor time per frame and its rows for the cause of the end, the way of a Quit and a game without a picture | `SessionReportTests` there |
| Why a game ended, an end without a picture, Quit | `EndReasonCollectorTests` and `SessionEndTests` in `tests/Paneport.Core.Tests/Sessions/`; the keys in `GameInputRouterTests`; the notice and the menu in `GameOverlayViewModelTests` and `GamePageTests` of `tests/Paneport.UI.Tests/` |
| Menu combination | `tests/Paneport.Core.Tests/Input/` |
| Import page, declaration, change of the program, relaunch prompt, crash notice, menu and input blocking with a fake input sink, HUD, quit order | `tests/Paneport.UI.Tests/GamePageTests.cs` |
| The frame ring with concurrent writes and reads, and with a writer held up while the ring is lapped, under `asan-ubsan` and `tsan` | `tests/native/test_frames.c` |
| Interop of `pp_frames_read` | `tests/Paneport.Interop.Tests/` |
| A session configuration started as a game | `tests/runtime/cases/session_config.json` |
| A program started in another folder than its own | `GameSessionConfigTests`, `CompatPrecedenceTests` and `GameImporterTests` for the entry; `tests/native/test_session.c`; the cases `session_working_folder` and `session_working_folder_below` |
| Landscape: a screen that is turned already, turns in time or never, or is upright again after the preparation, a cancelled wait, the orientations given back after each way out, one size for MetalFX and the monitor | `LandscapeHoldTests`, `GameSessionControllerTests` and `DockLaunchTests` there |
| The translator options, the cap and the render scale in the configuration, and the screen's graphics | `tests/Paneport.Core.Tests/Sessions/`: `GameSessionConfigTests`, `GameSessionControllerTests` |
| The player's graphics settings | `tests/Paneport.Core.Tests/GameGraphicsViewModelTests.cs`, `tests/Paneport.UI.Tests/GamePageTests.cs` |
| The pacing of the presents to a cap, on injected times and with two threads | `tests/native/test_frames.c` |
| The harness's cases of translator options, of the half-size and the upscaled triangle and of the cap, held to what the app passes | `tests/Paneport.Core.Tests/Sessions/PerformanceCaseTests.cs`; the cases `checksum_*`, `d3d11_triangle_half`, `d3d11_triangle_upscaled` and `d3d11_triangle_cap` of `tests/runtime/cases/` |

## 11. The iOS side

`GameAdapters.cs` implements the host's session calls over `HostSession` with the bundle's `wine/` folder (a build without it says that no game can run), the game screen (overlay, system gestures, the hold in landscape, the game view's layer through `GameDisplay`, which attaches it with `pp_display_attach`, resizes it with the view and detaches it while the scene is not active, [display-driver.md](display-driver.md) section 4), the present times, the thread times, the end of the app, the document picker, the background time of a copy, the share sheet and the free space. `ScreenAwake.cs` holds the app's one use of the idle timer's switch (section 2.2). The compatibility database reads `compat/titles` from the bundle, which the app head now bundles, and `Library/Application Support/Paneport/compat/` ([compat-db.md](compat-db.md) section 7). The desktop head has no game services: its Library keeps the sample titles.

## 12. Open items

- The input of M6.1 behind `IGameInput` and `MenuChord`, and the audio of M6.2, are connected in the app's composition root and in `GameAdapters.cs` (section 11). With a game on a device, only the on-screen gamepad, a Bluetooth keyboard and the sound have run ([L6 record](../evidence/2026-12-24-l6-2d-game.md)).
- The capture of descriptor 2 in the app that ships (section 8), on a device: what a game that fails leaves in its export, and what Wine's `err` and `fixme` lines cost while a game runs. On a Mac the harness case `speed_debug_lines` gives the price of one such line ([tests/runtime/README.md](../../tests/runtime/README.md)).
- MetalFX on a device: how the upscaled picture looks beside the layer's own stretch, and the GPU time that it costs.
- The frame rate cap on a device: that the host's pacing and `DXMT_CONFIG` pace the presents of a game as they should, and whether the screen's `MaximumFramesPerSecond`, which the check divides, still names the rate that the display runs at in every power state, such as Low Power Mode. The display link asks for 80 to 120 Hz and takes what Low Power Mode, heat and accessibility settings leave it ([game-view-and-overlay.md](game-view-and-overlay.md) section 4), so a cap that divides the screen's best rate may not divide the rate that the link gets. The check reads the rate once, when the game starts.
- Landscape on a device (section 4.1): that the game starts with a monitor of 2622 by 1206 pixels when the phone was upright at Play, also while the rotation lock is on; how the app turns back after the game or after a launch that failed; and whether a return from the background still comes through portrait first.
- Trips out of the app on a device: that a call, Control Center and the background give the lines of section 8, that a swipe out of a running game gives no notice at the next start, and that a kill for memory gives one.
- The export on a device: that the present times agree with the session's clock to about a frame, the categories that GameController gives, and how long the count of a large shader cache holds up the start of a session.
- The render scale on a device: how the stretched picture looks, and what the scale saves in frame time and heat.
- A copy on a device: that the screen stays on during it, also after a game that ran meanwhile has ended; how much time iOS gives it after the phone is locked; and whether iOS suspends the copy and lets it go on later. .NET takes an advisory lock on each file that it has open, and iOS ends apps that it suspends while they hold certain file locks, so the app may be ended instead. Then the next start must delete what the copy left.
- Everything on the device.

## 13. Sources

- [C-0004](../contracts/C-0004-architecture-and-layout.md), [C-0005](../contracts/C-0005-native-host-interface.md), [C-0006](../contracts/C-0006-jit-request-protocol.md), [C-0007](../contracts/C-0007-steam-integration.md), [C-0008](../contracts/C-0008-compatibility-database.md), [C-0009](../contracts/C-0009-build-signing-release.md), [C-0012](../contracts/C-0012-acceptance-process.md).
- Apple's documentation of `UIDocumentPickerViewController`, `UIActivityViewController`, `UIViewController.preferredScreenEdgesDeferringSystemGestures` and `prefersHomeIndicatorAutoHidden`, as the author knows it; the pages were not re-read in this stage.
- Apple's documentation of [`requestGeometryUpdate(_:errorHandler:)`](https://developer.apple.com/documentation/uikit/uiwindowscene/requestgeometryupdate(_:errorhandler:)), of its preference [`interfaceOrientations`](https://developer.apple.com/documentation/uikit/uiwindowscene/geometrypreferences/ios/interfaceorientations), of [`supportedInterfaceOrientations`](https://developer.apple.com/documentation/uikit/uiviewcontroller/supportedinterfaceorientations) and of [`setNeedsUpdateOfSupportedInterfaceOrientations()`](https://developer.apple.com/documentation/uikit/uiviewcontroller/setneedsupdateofsupportedinterfaceorientations()), read on 2026-12-23. None of these pages mentions the user's rotation lock.
- Apple's documentation of [`beginBackgroundTask(withName:expirationHandler:)`](https://developer.apple.com/documentation/uikit/uiapplication/beginbackgroundtask(withname:expirationhandler:)), read on 2026-12-22: iOS calls the handler on the main thread, and ends an app that does not end its task there. Microsoft's documentation of the binding, [`UIApplication.BeginBackgroundTask`](https://learn.microsoft.com/en-us/dotnet/api/uikit.uiapplication.beginbackgroundtask), read on the same day.
- [precedents_and_ux_layer.md](../research/precedents_and_ux_layer.md) KQ5 and [avalonia_ui_layer.md](../research/avalonia_ui_layer.md) sections 3.1 and 4.
