<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# Paneport.Core

The domain model, the view models, the settings, the compatibility database reader, and the interfaces that platform code implements (C-0004 section 2). It uses no platform API.

| Folder or file | What it holds |
|---|---|
| `Library/` | Titles: their identity, install state and launch path, the library service interface, the importer, the folder picker's interface and the library of imported titles; and for the Steam library of M7.1, the choice of depots, the app manifest's writer and reader, the store of installed titles and the cache of the library list |
| `Classification/` | The classifier of an imported game's files: the PE reader and the Steam markers ([pe-classifier.md](../../docs/design/pe-classifier.md)) |
| `Compat/` | The compatibility database core (C-0008): the typed model of title entries, the reader and writer of title files, the precedence rules and the launch rule, the bundled snapshot, the device layer store, and the database over both |
| `Hosting/` | The runtime host interface, the host ABI version, the memory budget and iOS's thermal states; the native host's calls as an interface, the guard for functions that a later minor version added, the host adapter over them, the startup sequence and the UI dispatcher interface; and the queue that brings the host's lines and events to the UI thread in order |
| `Memory/` | The shell's side of the memory governor: its status and pressure levels, the kinds of its events, `MemoryWatch`, which keeps the HUD's readout and asks caches to be released, and the launch check ([memory.md](../../docs/design/memory.md)) |
| `Steam/` | The Steam service interface and the signed-out stub that the heads use until M2.3 |
| `Downloads/` | The manifest types and the chunk check, and the disk layer of a Steam download ([library-and-downloads.md](../../docs/design/library-and-downloads.md)): the path rules, the install plan, our own manifest format, `download.json`, the chunk journal, the staged files with their read-back check, the installed files that an update reuses, and the repeatable commit of an install and of an update |
| `Settings/` | The app settings (the locale and the touch-to-mouse mode), the locales on offer, the settings store interface, and the settings file of the device |
| `Security/` | The secret value type, whose text form is redacted, the saved sign-in, the token store interface, and the token store over a secure-item interface that the keychain implements on the device |
| `Logging/` | The logging interface, the flushable log that the managed exception recorder uses, and the log file of the device |
| `Storage/` | The on-device storage layout of C-0004 section 4, its bootstrap with the backup marks, and the file-system interface, with a synchronous write for code that runs as the app ends, and its System.IO implementation |
| `Prefixes/` | The prefix installer: the template's version marker, the file operations behind an interface with a System.IO implementation, and the installer that copies the bundled template prefix on first launch and replaces part of it when a newer one ships |
| `Diagnostics/` | What the Diagnostics page reads: the memory timeline, the crash record reader and store, the managed exception record with its recorder, entry-point events and pairing with the host's record, the entitlement readers for the code signature and the profile, the build stamp, the device facts with the reading of the model identifier, and what became of the call that turns off Mono's crash chaining |
| `Gates/` | The verdict of the signal gate, with the criteria of L2 step 13, the hang threshold and the heartbeat, and the record that keeps a run in a file; the memory and thermal samples of a gate run, and the summary that the gate pages copy into the evidence record (S2.0.2); the record and the summary go through the redactor of `Sessions/` |
| `Display/` | The frame statistics of the render loop: the presented times, and their summary with the median and the 1% low; and the frame rates of a game's presents |
| `Input/` | The touches of the game view and the overlay: their owner, phase and position, the observer interface, and the ledger that counts swallowed and lost touches; the seam to the input that goes to the game, and the controller combination of the in-game menu; and the input stack of M6.1 ([input.md](../../docs/design/input.md)): the event and sink types, the conversion of controller readings, player slots, `GameInputRouter`, the on-screen gamepad's layout, frame and touch mapping, and `TouchToMouse` |
| `Jit/` | The request with which the app asks StikDebug for JIT: the URL that names StikDebug's built-in script with the app's bundle identifier and process identifier (C-0006 section 3 step 2); the JIT state, failure and status that mirror the host's; the URL opener interface; `JitFlow`, which opens StikDebug, follows the state and asks for the pool; and the list of verified iOS builds with its strict reader |
| `Sessions/` | The launch's one Windows session: what the console needs of it (S4.0.2); and for games (M6.5) the launch flow, the session configuration, the refusal rule, the monitor, the session records with their redacted export, and the services that a head provides ([session-flow.md](../../docs/design/session-flow.md)) |
| `ViewModels/` | The shell, its navigation and the Library, Title details, Settings, Diagnostics, JIT setup, Console and Import pages, the in-game overlay and the relaunch prompt, made with the CommunityToolkit.Mvvm generators |
| `AppServices.cs` | The services that an app head provides to the shell |
| `AppStart.cs` | The start of the run, once per process: the memory timeline's first sample and timer, then the shell's first load |

- **Depends on:** nothing else in the solution, and the CommunityToolkit.Mvvm package.
- **Build:** a library with `IsAotCompatible`, so the trimming and AOT analyzers check it, and with an XML documentation file, so a public API without a documentation comment fails the build (C-0010 sections 2 and 5).
- **Tests:** [Paneport.Core.Tests](../../tests/Paneport.Core.Tests/README.md).
- **Design:** [app-shell.md](../../docs/design/app-shell.md), [compat-db.md](../../docs/design/compat-db.md) for `Compat/`, [jit-broker.md](../../docs/design/jit-broker.md) for `Jit/`, [memory.md](../../docs/design/memory.md) for `Memory/`, and [ios-app-head.md](../../docs/design/ios-app-head.md) for what the iOS head uses from `Hosting/`, `Storage/`, `Settings/`, `Security/`, `Logging/` and `Diagnostics/`, [signals.md](../../docs/design/signals.md) for `Gates/` and the crash-chaining state, and [game-view-and-overlay.md](../../docs/design/game-view-and-overlay.md) for `Display/` and `Input/`. [solution-and-build.md](../../docs/design/solution-and-build.md) records its role in the solution.
