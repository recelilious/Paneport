<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# Shared

Source files that several test projects compile in, each through a `Compile` item with a link in its project file. This folder is not a project, so no test project depends on another one.

| File or folder | What it is |
|---|---|
| `ProjectReferences.cs` | Reads the project references that the build recorded in the test assembly's `deps.json` file. The dependency direction tests use it. |
| `Fakes/` | Hand-written fakes of the services that the shell needs (among them `FakeSteamLibrary` and `SteamSamples`, the made-up Steam titles and downloads of the Steam pages) (C-0011 section 1), the made-up titles they list, and `FakeServices`, which collects them. The settings fake can hold a load or a save open, as a store on disk would take its time. For M1.3: the native host's calls (`FakeNativeHost`, whose model call fails on a host older than 1.1, as the real one does), the device, the clock, the UI dispatcher, the file system (which can also hold a synchronous write, call back when one starts, and fail renames and deletions), the backup marks and the secure-item store, the JIT group of the host fakes and `FakeUrlOpener`, a log that records its lines and the bounds of its flushes, synthetic code signatures and profiles (`SigningSamples`) and crash records (`CrashRecordBytes`). For M2.3: the Steam service plays sign-ins through `FakeSignInAttempt`, `FakeSteamGateSteps` answers the steps of the Steam gate, and the token store records every call. For S4.0.2: `FakeGuestSession`, the console's session. For S9.0.1: `FakeNoticeSource`, notices in memory from a sample index of made-up components. For S7.1: `SyntheticDepot` builds a depot manifest with files of deterministic content cut into chunks (IDs are SHA-1 hashes), with chunks that files share, folders, links, user-configuration flags and entries that are wrong on purpose. Paneport.Core.Tests and Paneport.UI.Tests compile them in; For S7.1 the manager's scenario tests add `ManualClock` (time moves only when the test says so, and timers fire then), `FakeContentServer` (chunks and manifests of synthetic depots, with failures after a number of calls, holds that ignore cancellation, damaged chunks once or always, refused manifests, going offline, and a count of fetches for each chunk), `ServerHold`, `FakeLibrarySource` and `FakeBackgroundTask`. Paneport.Steam.Tests compiles the clock, the token store and the recording log. |
