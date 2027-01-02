# C-0004 Architecture, Components and Layout

| Field | Value |
|---|---|
| Status | Accepted |
| Version | 1.17 |
| Date | 2027-01-02 |
| Owner | recelilious |

This contract fixes how Paneport is split into components, who owns what at run time, and where every kind of file lives, both in the repository and on the device. Later contracts refine the individual interfaces. The reasoning behind these choices is in [the roadmap](../research/roadmap-2026-10.md).

## 1. Runtime model

- Paneport's code runs in **one iOS process** and never creates child processes (C-0001 section 3). Adding any app-extension process, such as an in-app JIT enabler (C-0006) or a memory donor, needs a change to this contract.
- Each app launch runs **at most one Wine session**. A session runs either one game title or one setup task, such as installing the runtimes a title needs (C-0008). The programs that a title starts run in the same session, and so does the Dock host on the Dock path (C-0007).
- **Switching games needs a relaunch.** iOS has no public API for an app to relaunch itself, so after a session ends the user relaunches Paneport, and JIT authorization (C-0006) is repeated on every launch. A design document decides how the app asks for the relaunch, and a device test confirms it (C-0012).
- Every Windows process is a **pseudo-process**: a group of threads inside the iOS process, created by the Wine fork.
- Code from a Windows program runs only on threads the Wine fork creates (the wineserver and pseudo-process threads) and on the translator's and graphics layers' own threads. **None of these threads ever attaches to the .NET runtime.**
- .NET code never calls into Wine, FEX or DXMT directly. Everything crosses through the host interface (C-0005).
- Data between those threads and managed code passes through lock-free queues owned by the native host.

| Thread | Owner | Work |
|---|---|---|
| Main thread | iOS and .NET | UIKit run loop, scene life cycle, the UIKit pages, Avalonia UI thread (layout, input, bindings) |
| Avalonia render thread | Avalonia (.NET) | Rendering of the Avalonia pages and of the Avalonia overlay, driven by a display link on its own thread |
| Managed worker threads | .NET | Steam service, downloads, library and file work |
| Host event thread | Native host | Delivers host events and log lines to .NET |
| wineserver thread | Wine fork | The wineserver event loop |
| Pseudo-process threads | Wine fork | The threads of each Windows process |
| Render threads | Graphics layers | Metal command encoding and presentation |

## 2. Components

| Component | Language | License | Location | Responsibility |
|---|---|---|---|---|
| Paneport.Core | C# | MIT | `src/Paneport.Core` | Domain model, view models, settings, compatibility database reader, and the interfaces that platform code implements. No platform APIs. |
| Paneport.Steam | C# | MIT | `src/Paneport.Steam` | Steam sign-in, licenses, app information and depot downloads, built on SteamKit2 (C-0007). No UI code. |
| Paneport.UI | C#, AXAML | MIT | `src/Paneport.UI` | Avalonia views and styles: the pages of developer mode, the in-game overlay controls that are not UIKit's, and the pages of the desktop head. |
| Paneport.Interop | C# | MIT | `src/Paneport.Interop` | Source-generated bindings to the host interface (C-0005). The only project allowed to use unsafe code. |
| Paneport.iOS | C# | MIT | `src/Paneport.iOS` | App entry point, the UIKit root view controller, the player's pages, the in-game menu and the on-screen controls in UIKit, the game view that owns the `CAMetalLayer`, the transparent Avalonia overlay, GameController input, the keychain token store and background tasks. |
| Paneport.Desktop | C# | MIT | `src/Paneport.Desktop` | An Avalonia desktop head with a fake host, for working on the UI from Windows. Never shipped. It never writes a Steam sign-in token to disk. |
| Native host | C17, Objective-C | MIT | `src/native/host` | Process-wide setup, the single signal dispatcher, the JIT code pool (C-0006), the memory and thermal governor, Wine session and pseudo-process control, display and input bridging, logging. |
| Host interface headers | C17 | MIT | `src/native/include/paneport` | The public C headers of the host interface and the Wine bridge (C-0005). |
| Dock host | C17 | MIT | `src/guest/dockhost` | The headless host for Valve's Steam client library inside the Wine session (C-0007). A Windows x86-64 program built with llvm-mingw. |
| Check program | C17 | MIT | `src/guest/gamecheck` | The program of the title that the app ships (C-0008 section 1). It shows the player what arrives inside Windows: gamepad, keys, mouse, picture and sound. A Windows x86-64 program built with llvm-mingw. |
| Wine fork | C, Objective-C | LGPL-2.1-or-later | `external/Paneport-wine` | Single-process wineserver, pseudo-processes, the iOS display and input driver, RemoteIO audio, Darwin and iOS fixes. |
| FEX fork | C++ | MIT | `external/Paneport-FEX` | The ARM64EC and WoW64 emulation modules, with iOS host hooks. |
| DXMT fork | C++ | LGPL-2.1-or-later | `external/Paneport-dxmt` | Direct3D 10 and 11 on Metal. |
| Tools | C# | MIT | `tools` | Build orchestration and repository checks. |
| Compatibility database | JSON | MIT | `compat` | Per-title settings and test reports (C-0008). |

Windows-side binaries built with llvm-mingw also contain the mingw-w64 runtime and LLVM's runtime libraries. They ship in the app, so they are registered under C-0003 before the first Windows-side build, and their notices go into the generated third-party notices (C-0009 section 6).

**Dependency direction.** Dependencies point only in these directions:

- Paneport.Steam and Paneport.UI depend on Paneport.Core.
- Paneport.Interop depends on nothing else in the solution.
- Paneport.iOS depends on Core, Steam, UI and Interop. Paneport.Desktop depends on Core, Steam and UI.
- Nothing depends on Paneport.iOS or Paneport.Desktop.
- A test project depends only on the project it tests, that project's dependencies and registered test libraries. The device test app in `tests/device` may also depend on Paneport.Interop.
- Tools may depend on Paneport.Core and on nothing else under `src/`.
- The native host does not depend on .NET.
- The Wine fork reaches the host only through the bridge header defined in C-0005, and the host reaches the Wine fork only through the fork's own entry header.
- The Dock host reaches the native host only through a call that the Wine fork forwards over the bridge (C-0005 section 3).

**The player's pages** hold no logic of their own. They show the view models of Paneport.Core and run their commands, as the Avalonia views do, so that both sets of pages behave alike and the logic stays testable without a device.

**32-bit guests.** 32-bit (i686) guests run through FEX-Emu's WoW64 module, which the FEX fork already carries (see its row in the table above). Box64 stays the fallback translator that C-0001 section 4 names, and it is not a component. recelilious decided this on 2026-12-17 (plan decision D11), before the verdict of the phase 1 gate, which this section had waited for.

**Open items for recelilious.**

- **Direct3D 12.** Accepted C-0001 section 4 says Direct3D 12 is evaluated separately. The only approach proven on iOS is a Metal-native layer that depends on Apple's Metal Shader Converter, which is under review (C-0003 section 5). Whether Paneport writes such a layer is decided through a change to this contract.
- **Direct3D 9.** The research did not establish whether DXMT covers Direct3D 9. The path is decided after the phase 1 gate (C-0012).
- **Extension processes.** Isolating risky helper programs in app-extension processes stays a research item.

## 3. Repository layout

```
Paneport/
├── src/
│   ├── Paneport.Core/
│   ├── Paneport.Steam/
│   ├── Paneport.UI/
│   ├── Paneport.Interop/
│   ├── Paneport.iOS/
│   ├── Paneport.Desktop/
│   ├── native/
│   │   ├── include/paneport/
│   │   └── host/
│   └── guest/
│       ├── dockhost/
│       └── gamecheck/
├── tests/
│   ├── Paneport.Core.Tests/
│   ├── Paneport.Steam.Tests/
│   ├── Paneport.UI.Tests/
│   ├── Paneport.Interop.Tests/
│   ├── Paneport.TrimTest/
│   ├── Shared/
│   ├── compat/
│   ├── native/
│   ├── runtime/
│   ├── win32/
│   └── device/
├── external/
├── compat/
│   ├── schema/
│   └── titles/
├── tools/
├── eng/
├── docs/
│   ├── contracts/
│   ├── research/
│   ├── design/
│   ├── evidence/
│   └── site/
├── LICENSES/
├── .github/workflows/
├── .clang-format, .clang-tidy, .editorconfig
├── .gitattributes, .gitignore, .gitmessage, .gitmodules
├── REUSE.toml
├── Paneport.slnx, global.json
├── Directory.Build.props, Directory.Packages.props
└── README.md, LICENSE, CLAUDE.md, CONTRIBUTING.md
```

| Folder | Holds |
|---|---|
| `src/` | Original code only, all MIT (C-0003 section 4). |
| `tests/` | Automated tests, the runtime harness in `runtime/` with the Win32 test programs of our own in `win32/` that it runs, the title files on which the compatibility check tests itself in `compat/`, and the on-device test app (C-0011). |
| `external/` | Git submodules only: our fork repositories (`Paneport-<upstream>`, C-0003 section 4), and unmodified upstream source dependencies registered under C-0003, each pinned to an upstream release tag. |
| `compat/` | The compatibility database, the list of verified iOS builds, and their JSON schemas (C-0006, C-0008). |
| `tools/` | C# file-based tools for building and checking the repository. |
| `eng/` | Engineering configuration: toolchain pins, CMake presets and toolchain files, Xcode configuration, solution filters, CI helper scripts and the Bash scripts for macOS-only build steps (C-0010). |
| `docs/design/` | Design documents. Each one lists the public sources it consulted (C-0001 section 6). |
| `docs/evidence/` | Acceptance evidence records (C-0012). |
| `docs/site/` | The sources of the web site for players, in English and Simplified Chinese. `tools/BuildSite.cs` builds the site, and GitHub Pages shows it (C-0011 section 4). |
| `LICENSES/` | Texts of the licenses that files in this repository use (C-0003 section 4). |

The native CMake project's root is `src/native/`, which holds its `CMakeLists.txt` and `CMakePresets.json`; shared presets and toolchain files live in `eng/cmake/`. `THIRD_PARTY_NOTICES.md` is generated into each release and into the app bundle and is not committed (C-0009 section 6).

Rules:

- A new top-level folder or a new root file needs a change to this contract. Folders ignored by git are outside this rule.
- `build/`, `bin/` and `obj/` are reserved for build output and stay ignored by git, which is why engineering files live in `eng/`.
- Every folder shown in the tree, except `external/` with the submodules inside it and `LICENSES/`, has a `README.md` that says what it holds.

## 4. On-device storage layout

All paths are inside the app container.

| Path | Holds | In backups |
|---|---|---|
| `Library/Application Support/Paneport/prefixes/` | Wine prefixes, including the games' save files. One shared prefix by default; a title may ask for its own in its compatibility entry. | No |
| `Library/Application Support/Paneport/library/` | Installed game files and Steam app manifests. | No |
| `Library/Application Support/Paneport/downloads/` | Downloads in progress. | No |
| `Library/Application Support/Paneport/runtime/` | Components downloaded on the device, such as Valve client packages and Wine Mono (C-0003 section 8). | No |
| `Library/Application Support/Paneport/compat/` | The device's own compatibility layer: computed classifications and the user's overrides (C-0008 section 1). | Yes |
| `Library/Application Support/Paneport/settings/` | App settings, and the user's default settings for titles (C-0008 section 1). | Yes |
| `Library/Application Support/Paneport/controls/` | The user's own control presets, one file each (C-0008 section 7). | Yes |
| `Library/Application Support/Paneport/files/` | What a running work of the file manager writes, and what it moves aside to replace or delete it (below). Nothing is left there when the work ends; if the system ended the app in the middle, the app undoes the work at its next start. | No |
| `Library/Application Support/Paneport/receiving/` | The one transfer from a computer that is not complete yet (below). It stays until it is complete or the user deletes it in the app. | No |
| `Library/Caches/Paneport/` | Shader caches, logs and crash records that iOS may purge. Also the backing file of the file-backed memory tier, which the host unlinks as soon as it creates it, so that no file remains after the process ends. Also the unfinished copies of a save export and the copies that the file manager shares (below), which exist only while they are needed, or until the next such work if the system ended it. Also the covers of Steam titles (C-0007 section 4). | No |
| `Documents/Import/` | Files the user brings in through the Files app or from a computer (below), such as their own game copies or runtime installers. | User's choice |
| `Documents/Saves/` | Exports of what the games wrote, which the user makes from the app (below) and manages in the Files app or in the app's file manager. Each export makes new folders. | User's choice |
| Keychain | Steam refresh tokens and any other secret, stored with `kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly` and not synchronizable. | Never leaves the device |

- Paneport marks the folders that say "No" as excluded from backup and marks them again after replacing files in them. iOS treats the mark as guidance, and `Library/Caches` is excluded by iOS itself.
- Logs never contain passwords, tokens or other credentials. Before the user exports logs, the app removes the personal data listed in C-0012 section 4.

**Saves.** Save files are not backed up, neither those inside the prefixes nor those in a game's own folder. Until cloud saves work (C-0007 section 7), the app tells the user so and offers to export them to `Documents/Saves/`. recelilious decided on 2026-12-17 (plan decision D10) that an export is enough until then, and on 2027-01-01 that it also takes the files that the games wrote themselves.

- The export copies the user folder of a prefix (`C:\users\<name>` inside it), without the data folders of Valve's client (C-0007 section 3), and what a game wrote into its own folder. Each export makes a new folder of `Documents/Saves/` for each prefix, and one for each title that has something to copy, named for it and the time of the export. It copies into a staging folder of `Library/Caches/Paneport/` first, and renames that folder into `Documents/Saves/` in one step, only when the copy is whole. The Files app shows the folder, so the user can copy it elsewhere. Paneport sets no exclusion mark on `Documents/Saves/`, so the user's backup settings decide whether it is backed up.
- **From a title's folder** it takes the files that did not come with the title and those that changed since it came. Files that the user added are among them, because nothing tells them apart. It leaves out program files, caches, logs and the files of Valve's client. It also takes what an install or an update of a Steam title moved out of the way, under the same rules, into a folder of its own inside the title's export. Where several files were moved together, one of more than 1 MiB that no manifest names stays in the app and is counted.
- **A file that Steam installed,** which is one that the manifests of the title name, those of an unfinished update too, is taken only when it is no program file, is not larger than 1 MiB, and its content is no longer what the manifests give. So settings and progress that a game wrote over one of its own small files come along, and the game's data stays in the app (C-0001 section 5). The app says how many larger files look changed and were not taken.
- **Where the app cannot tell** which files came with a title, for example because a manifest cannot be read, it takes nothing from that title's folder and says so.
- **Before a title is removed,** the player's page of the title offers to export its saves first.
- **Other places.** The app says that saves in other places are not exported. A second step adds the registry entries of programs, `C:\users\Public`, `C:\ProgramData`, and the settings and save files directly in `C:\windows`, without what came with the prefix.
- The export only reads the prefixes and the titles' folders. It never changes or deletes a file there, and it never follows a symbolic link.
- The export replaces nothing in `Documents/Saves/` and never deletes anything there: the user manages that folder in the Files app or in the file manager. An export that fails or is cancelled leaves no partial folder there. The only things that an export deletes are staging folders in `Library/Caches/Paneport/`.

**File manager.** Windows programs often need a file to be copied, moved or renamed, so the app has a file manager (recelilious decided this on 2026-12-22). The user can open, copy, move, rename, delete, unzip, import and share files in it. It is a plain file tool, under these rules:

- **Places.** It shows the folders of the installed and added titles in `library/`, drive `C:` of each prefix, `Documents/Import/` and `Documents/Saves/`, and nothing else of the container.
- **Valve's client.** Its folder and its data folders in a prefix are never shown, because they may hold a cached sign-in state (C-0007 section 3). A folder above them is copied and shared without them, and cannot be moved or deleted as a whole.
- **Program files that Steam manages.** An `.exe`, `.dll` or `.sys` file that the installed manifests of a Steam title name can be opened and copied, but not changed, replaced, renamed, moved or deleted. So the title stays as Steam installed it, and no check inside it can be swapped out (C-0001 section 7). Files that the manifests do not name, such as saves and additions of the user, and the other files that they name can be changed. It puts no file named `steam_appid.txt`, `steam_api.dll` or `steam_api64.dll` into the folder of a Steam title (C-0007 section 5).
- **Game files stay in the app.** A file that the installed manifests of a Steam title name is not offered for sharing, and is not copied or moved into `Documents/`, which the Files app shows (C-0001 section 5). The one exception is the export of the saves, which takes such a file when it has changed, is no program file and is not larger than 1 MiB (above).
- **When nothing changes.** It changes nothing while a Wine session runs, and nothing in the folder of a title that is being installed, updated or removed. A title as a whole is removed only from its page.
- **Names** follow Windows: none of `\ / : * ? " < > |`, no dot or space at the end, no reserved device name, and two names in one folder that differ only in case are the same name.
- **Links.** It follows no symbolic link and creates none.
- **Whole or not at all.** It checks the free space first. A copy, an edited text file, an unzipped archive and an import are written into `Library/Application Support/Paneport/files/`, which iOS never empties, and reach their target in one step, when they are whole. What a work replaces or deletes is moved there first. Work that fails or is cancelled leaves nothing at the target, and what it had moved goes back; if the system ended the app in the middle, this happens at the next start of the app, before a game or a download starts. An archive with an absolute path, a path that leaves the target or a link is refused.
- **Asking first.** It replaces and deletes nothing before the user has confirmed it, and says so when a file belongs to Windows or to a title that Steam installed. Deleting is final.
- **Starting a program** from here follows the launch rule of a `local-` title (C-0008 section 5). In the folder of a Steam title nothing is started from here.
- **Afterwards.** When files in a title's folder have changed, the app classifies the title again before its next start (C-0008 section 5). The folders that the table marks with "No" get their backup mark again.
- **Logs** hold no name and no path of a file that the user handles.

**Receiving from a computer.** The app can receive a game's folder or a zip from a browser on a computer in the same local network, under these rules:

- **When.** It listens only while its page is open and the app is in the foreground, and it receives nothing while a Wine session starts or runs.
- **Who.** The page shows an address of the local network and a code for one use. The app takes files only from the browser that gave the code, until the page is closed or the user asks for a new code. Too many wrong codes end the listening.
- **One way.** It only takes files in. No request reaches a file outside `receiving/`, gives out what a file holds, or starts a program.
- **What is taken.** The names follow the file manager's rules, and a transfer with a name that breaks them, or for which the free space is too small, is refused as a whole before anything is written.
- **Whole or not at all.** The files reach `Documents/Import/` in one step, when all have arrived, and replace nothing there. A transfer that was cut off goes on where it stopped. What has arrived whole is deleted only when the user says so in the app.
- **No encryption.** What is sent, the code included, can be read and changed by others in the same network, who could then also send files. The page says that others may see the files and advises against a public Wi-Fi.
- **Names of devices and logs.** It shows and sends no name of the phone, and the logs hold no address, code, name or path.

## Change log

| Version | Date | Notes |
|---|---|---|
| 0.1 | 2026-10-28 | First draft |
| 1.0 | 2026-10-28 | Accepted by recelilious |
| 1.1 | 2026-11-17 | Accepted by recelilious. Comes from stage M4.2, which adds the runtime harness in `tests/runtime/` and the Win32 test programs of our own in `tests/win32/` that it runs. Section 3 lists both in the tree, together with `Paneport.TrimTest/` and `Shared/`, which existed already, so that the tree shows every folder of `tests/`, and the row of `tests/` says what the new folders hold. Section 2 does not change: the harness and the test programs are tests, not components of the main app. |
| 1.2 | 2026-11-23 | Accepted by recelilious, together with C-0003 1.9, C-0006 1.1, C-0009 1.3 and C-0010 1.2. Comes from stage M3.1 and from recelilious's decision of 2026-11-23 that Paneport names StikDebug's built-in `universal.js` in its JIT request and writes no broker script of its own (C-0006 1.1). Section 2 drops the JIT broker script component, and section 3 drops `src/jit-broker/` from the tree. |
| 1.3 | 2026-11-26 | Accepted by recelilious, together with C-0003 1.10 and C-0011 1.5. Comes from stage M8.3, which adds the title files on which the compatibility check tests itself in `tests/compat/`. Section 3 lists the folder in the tree, which shows every folder of `tests/`, and the row of `tests/` says what it holds. Section 2 does not change: the files are test data, not a component. |
| 1.4 | 2026-12-04 | Accepted by recelilious. Comes from stage M6.3. Section 4: `Library/Caches/Paneport/` also holds the unlinked backing file of the file-backed memory tier. |
| 1.5 | 2026-12-17 | Accepted by recelilious. Comes from stages S7.0.2 and S7.3.5, and from recelilious's decisions of 2026-12-17 on plan decisions D10 and D11. D10: asked whether the notice and the export of a prefix's user folder are enough while saves are not backed up, recelilious answered that it is enough. Section 4: the table gains `Documents/Saves/`, where the exports go, and the open item becomes a rule. The app tells the user that saves inside the prefixes are not backed up and offers the export. The export only reads the prefix, replaces and deletes nothing in `Documents/Saves/`, and leaves no partial folder. D11, for 32-bit guests: recelilious decided that they run through FEX's WoW64 module, before the verdict of the phase 1 gate. Section 2: the open item on 32-bit guests and Box64 becomes that decision, and Box64 stays the fallback and is not a component. The open items on Direct3D 9, Direct3D 12 and extension processes stay. |
| 1.6 | 2026-12-17 | Accepted by recelilious. Comes from the review of stage S7.0.2's pull request: the export staged its copy in hidden folders of `Documents/Saves/` and deleted the ones that a stopped export left behind, which cannot hold together with the rule that it deletes nothing there. Section 4: the export copies into a staging folder of `Library/Caches/Paneport/` and renames it into `Documents/Saves/` in one step, only when the copy is whole, so its only act in `Documents/Saves/` is that rename. The only things that it deletes are staging folders in `Library/Caches/Paneport/`, and the row of that folder names the unfinished copy of an export. |
| 1.7 | 2026-12-23 | Accepted by recelilious, together with C-0005 1.7 and C-0006 1.4. Comes from stage M8.1 (S8.1.4). Section 1 speaks of the programs that a title starts, and names the Dock host, in place of "helper programs", because C-0005 section 2 now gives the word "helper" a narrower meaning. What a session may run does not change. |
| 1.8 | 2026-12-24 | Accepted by recelilious, together with C-0001 1.3, C-0010 1.5 and C-0011 1.13. Comes from recelilious's decision of 2026-12-22 that the pages the player sees use Apple's own controls. Section 1: the main thread also runs the UIKit pages, and Avalonia's render thread draws only the Avalonia pages and overlay. Section 2: Paneport.iOS holds the player's pages and the in-game menu, Paneport.UI the pages of developer mode and of the desktop head, and the player's pages hold no logic of their own. |
| 1.9 | 2026-12-26 | Accepted by recelilious, together with C-0007 1.6. Section 4: `Library/Caches/Paneport/` also holds the covers of Steam titles. |
| 1.10 | 2026-12-26 | Accepted by recelilious, together with C-0008 1.4. Comes from recelilious's decisions of 2026-12-22 to 2026-12-24 on the interface. Section 4: the app gets a file manager, with the places it shows, what it never shows or changes, and how it writes. The table says that `settings/` also holds the user's defaults, that the staging folder also serves the file manager, and that the file manager shows the exports. |
| 1.11 | 2026-12-27 | Accepted by recelilious. Comes from the review of the pull request that brought the three changes of 2026-12-26 (#280): these sentences no longer agreed with them. Section 4: the save export leaves out the data folders of Valve's client, as C-0007 section 3 already asked; the file manager neither copies nor moves a file of a Steam title into `Documents/`, and puts none of the three files by which a title could start without Steam into a Steam title's folder. The row of 1.10 names the days of its decisions rightly. What a work of the file manager writes or moves aside lies in a folder of its own that iOS never empties, and the app undoes an ended work at its next start; this comes from the review of stage S8.5.9. |
| 1.12 | 2026-12-28 | Accepted by recelilious, together with C-0008 1.6. Comes from recelilious's request of 2026-12-28 for one system of control presets in a game. Section 2: Paneport.iOS also holds the on-screen controls, in UIKit. Section 4: a folder for the user's own control presets, which is part of the backups. |
| 1.13 | 2026-12-31 | Accepted by recelilious, together with C-0008 1.8, C-0009 1.8, C-0010 1.6 and C-0011 1.15. Comes from recelilious's request of 2026-12-23 for a program inside Windows that shows which input arrives, and its plan of 2026-12-30. Section 2: a row for the check program. Section 3: its folder. |
| 1.14 | 2026-12-31 | Accepted by recelilious, together with C-0003 1.17, C-0011 1.17 and C-0012 1.3. Comes from recelilious's request of 2026-12-31 for a web site for players. Section 3: its folder, `docs/site/`. |
| 1.15 | 2027-01-01 | Accepted by recelilious. Comes from recelilious's decision of 2027-01-01 that an export of the saves also takes the files that the games wrote themselves. Section 4: the export also takes the new and the changed files of the titles' own folders, and in a second step the registry entries of programs and three more places of drive `C:`. A file that Steam installed leaves the app only when it is no program file, is not larger than 1 MiB and has changed. Before a title is removed, its page offers to export its saves. The row of `Documents/Saves/` and the file manager's rule on game files say so too. |
| 1.16 | 2027-01-02 | Accepted by recelilious, together with C-0010 1.8. Comes from recelilious's question of 2027-01-01 whether files can be received over the local network, and their decision to put it into the plan (S8.5.28). Section 4: `Documents/Import/` also takes what a computer sends, an unfinished transfer has a folder of its own, and a paragraph holds the rules. |
| 1.17 | 2027-01-02 | Accepted by recelilious. Comes from the look over the whole app before the first public package, which found that the export left out, without a word, what an install or an update of a Steam title had moved aside. Section 4: the export of the saves takes that too. |
