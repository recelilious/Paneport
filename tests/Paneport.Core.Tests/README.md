<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# Paneport.Core.Tests

Tests of [Paneport.Core](../../src/Paneport.Core/README.md).

| Files | What they test |
|---|---|
| `TitleIdTests.cs`, `TitleTests.cs`, `InstallStateTests.cs` | Identities and slugs follow C-0008 section 1 and nothing but ASCII digits counts in an app ID, a local title never takes the Dock path, and download progress stays within 0 to 1. |
| `HostAbiVersionTests.cs`, `MemoryBudgetTests.cs` | The ABI version decodes as C-0005 section 1 packs it and a different major version is incompatible, and the memory budget keeps its four values. |
| `SecretTests.cs` | The secret value type's text forms, and a log line that holds one, never contain the secret. |
| `SettingsModelTests.cs`, `AppServicesTests.cs`, `SignedOutSteamServiceTests.cs` | The settings and locales, the services record, and the Steam stub. |
| `PageViewModelTests.cs`, `ShellViewModelTests.cs` | Page loading and its failures; navigating to every page and back; choosing the marked section; and a newer navigation while a page loads, whose cancelled load ends quietly. |
| `DeveloperMenuTests.cs` | The device test flavor's developer menu, compiled into this project: a page that cannot be made shows why instead of ending the app. |
| `TestProgramsTests.cs`, `AddressMapLinesTests.cs` | S4.0.3: two pure files of the device test flavor, compiled into this project: the check of the bundled Windows test programs against `SHA256SUMS`, and what the JIT pool layout page reads from the address map. |
| `ConsoleViewModelTests.cs`, `Hosting/HostFeedTests.cs`, `Hosting/NativeRuntimeHostLinesTests.cs` | S4.0.2: the console's runs, refusals, output and summary over a fake session, and the queue that keeps the host's lines and events in order on the UI thread. |
| `AppStartTests.cs` | The run starts once per process: the first start samples the memory timeline, starts its timer and loads the shell, and a later start, such as from a scene that iOS connected again, does nothing. |
| `LibraryViewModelTests.cs`, `TitleViewModelTests.cs`, `TitleDetailsViewModelTests.cs` | Listing, choosing and showing titles, with exact download percentages. |
| `SteamGateViewModelTests.cs` | S2.3.9: the Steam gate page over fake services: each sign-in, the password dropped at once, the code passed on, the QR challenge kept for drawing only, every step's result and its problem, status changes through the UI dispatcher while the page is shown, and the summary. |
| `SettingsViewModelTests.cs`, `DiagnosticsViewModelTests.cs` | A setting that round-trips through the store, a choice made while the page loads, a save that a newer change supersedes, and the host's values with the Game Mode level reached and not reached. |
| `DiagnosticsSectionsTests.cs` | S1.3.7: the sections of the Diagnostics page over a fake host, clock and device: the host and its compatibility, the memory timeline with its warning, the entitlements, the crash record, the storage folders, the build and the device. |
| `ShellPageLifecycleTests.cs` | The shell tells a page when it starts and stops being shown, also on the way back, and a head that gives a developer menu gets a Developer section. |
| `Hosting/` | S1.3.2: the startup sequence over a fake host, with the major version check, a 1.0 host for bindings of 1.1, and the host's events reaching the view models through the UI dispatcher; the guard of functions that a later minor version added, which lets a missing library or a type that cannot load pass through; and, from the source of the iOS head's `InteropNativeHost`, which no test can run, that each binding of such a function goes through that guard, and that every member of `NativeHost` it uses is either of interface 1.0 or listed as such a function. |
| `Memory/` | S6.3.4 and S6.3.5: the launch check with fake budgets and estimates, titles with no estimate, the pool it counts and its wait for Game Mode; and the host's pressure and thermal events becoming the HUD's readout, with the requests to release caches. |
| `Prefixes/` | S4.4.6: the template marker's strict reading, and the prefix installer over temporary folders: first install, current install, interrupted copy, update that keeps the registry and the user's files, interrupted update, older template, unmanaged prefix and a bundle without a template. |
| `Storage/` | S1.3.4: the layout table against C-0004 section 4 itself, and the bootstrap's folders and backup marks; and the System.IO file system in a temporary folder. |
| `Settings/` | S1.3.5: the settings file over a fake file system: a round trip, an interrupted write, an unreadable file, and saves and loads in order. |
| `Security/` | S1.3.6: the token store over a fake secure-item store, a corrupt item, and no token or account name in a log line or a text form. |
| `Diagnostics/` | S1.3.7 and S1.3.8: the memory timeline, the entitlement readers on synthetic signatures and profiles, the crash record reader and store, the model identifier's reading, and the iOS build in the system's version text. |
| `Logging/` | The log file in a temporary folder: lines from many threads, the previous run's file, the size limit, and a failed write that stops the log and drops the lines queued while it was in progress. |
| `Library/` | The empty library of the iOS head. |
| `OverlayGate/` | S2.1.5: the pure files of the gate page in `tests/device/OverlayGate`, compiled in through links. The layout at 402 by 874, 440 by 956 and both landscapes, at scales 3 and 2: nothing overlaps, everything stays in the safe area, controls are at least 44 points, the board and every part fall on whole pixels, a quarter of the safe area stays free, and a landscape screen too narrow for the full board shrinks the module by whole points. The gradient has a period of 256 pixels and no jump at the wrap, the checkerboard has its squares and lines, the dot is round and its runs cover exactly its pixels, and copies are clipped to the target. The trail clips, keeps the newest of its ring and drops old dots; the touch log has one line for each touch, newest first and bounded; the drag rate ignores the pauses between drags. |
| `Jit/JitFlowTests.cs`, `Jit/VerifiedIosBuildsTests.cs`, `JitSetupViewModelTests.cs` | S3.0.1: the JIT flow over the fake host and opener (the order of the host call and the opening with the exact URL, a refusal, an exception, the pool asked once for each attach, the foreground, an unreadable state, the timeline and its bound); the list of verified iOS builds, valid, the repository's own, missing and malformed in 19 ways; and the texts, flags and command of the setup page for every state and failure. `Hosting/NativeRuntimeHostJitTests.cs` adds the adapter's JIT calls and a host older than interface 1.3. |
| `Jit/StikDebugRequestTests.cs` | S3.1.6: the URL that asks StikDebug for JIT, exactly, with its three query items in order; a bundle identifier's own characters kept; every character outside RFC 3986's unreserved set escaped as UTF-8, with `_` and `~` kept, among them those that could end the value, a line feed and a character beyond the Basic Multilingual Plane; no trimming; and an empty bundle identifier and a process identifier that is not above 0 refused. |
| `Display/` | S2.1.1: the median and the 1% low of synthetic frame times against hand-computed values, for odd and even counts and below, at and above 100 frames; skipped frames, a pause, and the bound on the kept frame times. |
| `Input/` | S2.1.4: the touch ledger on synthetic sequences: up to five touches with interleaved phases and any order of lifting keep their owners; swallowed, lost and cancelled touches, and touches whose beginning was not seen. |
| `FakeNavigator.cs` | Not a test. A navigator that records the pages it shows. |
| `Compat/TitleSchemaTests.cs` | The title schema read as plain JSON: draft 2020-12, the fields of C-0008, no `Steam` variable on the environment allow-list, the target devices of `compat-db.md`, and the lists, ranges, defaults and names that the code checks. |
| `Compat/TitleEntryJsonTests.cs` | Every valid fixture loads, every invalid fixture is rejected for the rule it breaks, and loading, writing and loading again keeps every value. |
| `Compat/CompatPathTests.cs` | The paths of the serializer's problems show no name that is not plain. No file reaches this guard, so the test calls the internal `CompatPath` directly. Paneport.Core lets this project see its internals, which the tests use only where no public path reaches what they check. |
| `Compat/CompatPrecedenceTests.cs`, `Compat/LaunchRuleTests.cs` | Each precedence rule of C-0008 section 1 with both exceptions, how the layers merge, and the launch rule for Steam and local titles. |
| `Compat/DeviceLayerStoreTests.cs`, `Compat/CompatDatabaseTests.cs` | The device layer store in a temporary folder: one file per title named after its id, and an atomic replace that leaves the old file when a write fails and deletes its temporary file when the replace fails. The database over both layers, and every file in `compat/titles/`. |
| `Compat/Fixtures/` | Not tests. Synthetic title files, valid and invalid, for each layer, with made-up titles and values only (C-0008 section 5). `TitleEntryJsonTests` lists each invalid one with the rule it breaks. |
| `Compat/TestEntries.cs`, `Compat/CompatTestFiles.cs`, `Compat/TemporaryFolder.cs` | Not tests. Entries made in code, the places of the fixtures and of the repository files that the project copies into its output, and a temporary folder. |
| `Gates/SignalGateTests.cs`, `Gates/HeartbeatMonitorTests.cs` | S2.2.6: on synthetic counters the signal gate's verdict is PASS only when every criterion of L2 step 13 holds, and each criterion alone fails it, named; the heartbeat keeps its longest gap, an open one included. |
| `Gates/SignalGateRecordTests.cs` | The file that keeps a signal gate run: a run that ended, one that was stopped, one still running, a damaged file and every cut of a whole one, no file, failed reads and writes, and a storage that hangs. |
| `Diagnostics/CrashChainingStateTests.cs` | S2.2.5: every outcome of the call that turns off Mono's crash chaining is recorded and logged, none ends the startup, and a head without the call says so. |
| `DependencyDirectionTests.cs` | Paneport.Core references no other project of the solution, and this test project references Paneport.Core only (C-0004 section 2). |

The fakes of the services come from [Shared](../Shared/README.md).
