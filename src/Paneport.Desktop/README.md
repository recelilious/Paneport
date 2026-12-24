<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# Paneport.Desktop

The Avalonia desktop head, for working on the Paneport UI from Windows without a device (C-0004 section 2). It is never shipped, and it never writes a Steam sign-in token to disk.

| File or folder | What it is |
|---|---|
| `Program.cs` | The entry point. It creates the desktop application lifetime, so that Paneport.UI holds no desktop-only concept. |
| `CompositionRoot.cs` | Wires the head by hand: the log, Paneport.UI's forwarder of Avalonia's warnings to it, the fakes, the memory timeline over the fake host, the Steam service on SteamKit2 with its sign-in in memory only (C-0007 section 3), the shell over them with a Developer section that opens the Steam gate page, and the window titled Paneport that hosts the shell's view; the window's Opened handler starts the run through `AppStart`. |
| `Fakes/` | The fake runtime host, which has no JIT, the URL opener that refuses every URL, the fictional sample library, the in-memory settings and token stores, `DesktopDevice`, which says that it is not a device, `SampleInputCheck`, a made-up controller that moves by itself for the Input check page, and a log sink that writes to the terminal. |
| `AvaloniaUiDispatcher.cs` | Runs the Steam service's updates on Avalonia's UI thread, where the view models live. |
| `FreeSpace.cs` | The free space of the drive that holds a folder, for the library's check before a download. |
| `LocalFolders.cs` | The folders that stand in for the app bundle and the container: the snapshot of `compat/`, which the build copies next to the program, a local folder for the device layer of the compatibility database, and a local downloads folder for the Steam gate's test downloads. No page reads the database yet. |

Run it from the repository root:

```bash
dotnet run --project src/Paneport.Desktop
```

The window opens on the Library page with the sample titles. Diagnostics says that the host is a fake and shows its values. The JIT setup page, opened from Settings, says that the JIT state cannot be read, because the desktop has no JIT. Developer opens the Steam gate page of the L2 brief (M2.3), which signs in to Steam for real, with the account of whoever runs it, and keeps the sign-in in memory for that run only. Its test downloads go to the `downloads` folder of `LocalFolders`, below `%LOCALAPPDATA%/Paneport.Desktop`, and its Delete test data removes them; with `--folder` (below) they go to `downloads/steam-gate-test` in that folder instead.

To work with the real Steam library, give the head a folder of its own, outside any git working tree:

```bash
dotnet run --project src/Paneport.Desktop -- --folder D:\PaneportData
```

The library then lies in `<folder>\library`, the downloads in `<folder>\downloads` and the cache in `<folder>\cache`; the sign-in still stays in memory for the run. A relative path is made full. A folder inside a git working tree is refused with one line and exit code 2, because no game file may come into the repository. Without `--folder` the head shows the sample titles and has no Steam library; with it, the Library page holds the account's titles only. Closing the window stops the library first, so that a download resumes at the next run.

- **Depends on:** Paneport.Core, Paneport.Steam and Paneport.UI, and the Avalonia.Desktop package.
- **Build:** a console executable, so that a run from a terminal shows the app's log there, with Avalonia's warnings and errors, and any unhandled exception.
- **Design:** [app-shell.md](../../docs/design/app-shell.md) lists the sample titles and the fake host's values, and [compat-db.md](../../docs/design/compat-db.md) section 7 the folders of the compatibility database. [solution-and-build.md](../../docs/design/solution-and-build.md) records its role in the solution.
