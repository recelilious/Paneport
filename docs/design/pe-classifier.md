<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# The PE classifier

This document describes how the app classifies the files of an imported game (C-0007 section 5), built in stage M6.5 (S6.5.2; see the [L6 brief](stages/L6-2d-game.md)). Where it uses the classification is in [session-flow.md](session-flow.md), and how the device entry keeps it in [compat-db.md](compat-db.md). Where this document and a contract differ, the [contracts](../contracts/README.md) win.

## 1. Rules

- The classifier only reads. It changes no file, follows no link (unless one is swapped in while it runs) and runs nothing of the game.
- It errs toward a marker: what it cannot rule out it reports as one too, not certain. Of a Steam title that is stored, because `drm` holds only booleans and a missing member means not yet classified ([compat-db.md](compat-db.md) sections 3 and 5). Of a local title the entry keeps only what was found (section 4).
- It is written from public documentation of the PE format, with our own structure definitions (C-0003 section 5). Its writers do not read the source code of DRM-removal tools (C-0007 section 5), and none was read for it.
- CEG cannot be detected by reading files. The computed `ceg` is always `unknown`. For a Steam title the app takes a value from what Steam says of the installed build, apart from the classifier ([compat-db.md](compat-db.md) section 4).

## 2. What it reads

`FolderClassifier` walks the install folder, not following a link, the install folder itself included, unless one is swapped in while the scan runs (a link is reported as `LinkNotFollowed`, below), and reads with `PeImage` every file that is named `.exe` or `.dll` or that starts with the signatures of a PE image, plus the main program whatever its name. `PeImage` reads the DOS header, the PE signature, the COFF header, the optional header of PE32 or PE32+, the section table, and the names in the import table and the delay-load import table. Delay-load descriptors without the attribute bit that marks relative addresses hold virtual addresses, as older linkers wrote them, and are converted with the image base. It reads no more than 96 sections, 4096 import descriptors and 260 bytes of a name, so that a malformed or hostile file costs little. A file whose headers do not hold together is not an image.

Names of files and of imported libraries match in any letter case, with or without `.dll`, because the iOS file system is case-sensitive and Windows names are not ([precedents_and_ux_layer.md](../research/precedents_and_ux_layer.md) KQ5).

## 3. Signals

| Signal | Sets | Certain | Source |
|---|---|---|---|
| A file named `steam_api.dll` or `steam_api64.dll` anywhere in the folder, or a link of that name, which is not opened | `steamApi` | yes | C-0007 section 5; Steamworks' `steam_api` documentation, as [steam_launch_single_process.md](../research/steam_launch_single_process.md) Key Question 6 cites it |
| A program file that imports one of the two, through its import table or its delay-load import table | `steamApi` | yes | The same; Microsoft's PE format |
| A file that is named or starts like a program and cannot be read as a PE image, or that cannot be opened or read at all (`UnreadableProgram`) | `steamApi`; for a Steam title also `steamStub`, where the file did not open or starts like a PE image, except for the main program, which has its own row below | no | Our rule: it might hold the import, or the wrapper's section |
| Any other link in the folder, to a file or to a folder: a symbolic link, a junction or another reparse point, neither opened nor followed, the install folder itself included (`LinkNotFollowed`; an import copies without links or moves only a folder that holds none, so only a later refresh of a local title can meet a link) | `steamApi` | no | Our rule: what it points at might be the Steam API |
| A program whose import tables cannot be read to their end, and name neither file in what was read | `steamApi` | no | Our rule |
| A section named `.bind`, in any letter case, of the main program, and for a Steam title of any program file, whose main program may be a launcher (C-0007 section 5) | `steamStub` | yes | A community report, which the research calls **unverified**: one forum comment with one example ([steam_launch_single_process.md](../research/steam_launch_single_process.md) Key Question 6) |
| The main program is missing or is not a PE image. This row and the shapes below count for a Steam title's own program too, where the player chose another ([steam-classification.md](steam-classification.md) section 4) | `steamStub` | no | Our rule |
| No main program is known (`NoMainProgram`) | `steamStub` | no | Our rule; M7.2: no entry names one, and for a Steam title Steam's launch options leave none |
| The main program has no entry point or no sections, a section reaches past the file's end, or it is a library | `steamStub` | no | Our rule: an unusual image |
| Its entry point lies outside every section, or in a section that is not executable | `steamStub` | no | Our rule |
| Its entry point lies in a section that is both writable and executable | `steamStub` | no | Our rule |
| Its entry point lies in its last section, of more than one | `steamStub` | no | Our rule |
| A file named `steam_appid.txt` anywhere in the folder | `steamAppIdFile` | yes | Steamworks' `steam_api` documentation, as the research cites it. The app records it and never creates it (C-0007 section 5) |

The signals of our own rules look at the shape of the image only. They are not derived from any knowledge of how a wrapper is built, and they mark some programs that carry none, such as programs packed by an ordinary executable packer. A Steam title with such a program is not refused for it: the app says that a protection is not ruled out, and the player may try the title. A wrapper that leaves an ordinary-looking image and another section name would pass the `steamStub` signals. A Steam title with such a wrapper still needs `ceg` to be `no`, from a reviewed entry or from Steam's facts, to take the Direct path by its classification, and the marker of the Steam API does not depend on these signals.

## 4. The result

`ClassificationResult` holds `drm`, the findings (marker, reason, file relative to the folder, certain or not) and the machine of the main program, from which the entry's `architecture` follows. The main program may be absent for a Steam title (M7.2), where no entry names one and Steam's facts leave none; the finding is then `NoMainProgram` and there is no machine. The log names only the reasons, never a file or a path.

The importer classifies on import and again before every launch of a local title, because its files can change. A local title's entry keeps `steamApi` true only for a file or link of the Steam API's names, and `steamStub` true only for a certain finding ([session-flow.md](session-flow.md) section 3.1): an import of the Steam API, and whatever could not be ruled out, refuses no added game and is not mentioned (C-0007 section 5). A bundled entry's `drm` wins while the device runs the reviewed program (C-0008 section 1, [compat-db.md](compat-db.md) section 4).

## 5. Synthetic files

[tools/Shared/SyntheticImage.cs](../../tools/Shared/SyntheticImage.cs) writes PE files of our own, following the format description: headers, a code section with the entry point, a data section with import tables, and extra sections. They are not programs that run. The unit tests build them, and [tools/SyntheticPe.cs](../../tools/SyntheticPe.cs) writes whole folders for manual and device checks, one kind for each thing the classifier looks for:

```powershell
dotnet run tools/SyntheticPe.cs -- steam-api-import <empty-folder>
```

The kinds are `clean`, `steam-api-file`, `steam-api-import`, `steam-api-delay`, `wrapper`, `app-id`, `malformed`, `steam-api-nested`, `steam-api-delay-upper`, `odd-program-name` and `unparseable-program`. M7.2 added the last four ([steam-classification.md](steam-classification.md)). The tool's output is never committed (C-0011 section 1).

Because the writer and the reader are both ours, the tests show that they agree and that the rules of section 3 are applied, not that the reader matches every real linker's output.

**Real samples are checked only on the device,** with recelilious's own titles (the D6 title in L6, Steam titles in L7 and L8). Their results go only into evidence records, and no file of a game is ever committed (C-0001 section 7, C-0007 section 5).

## 6. Public sources

- Microsoft, *PE Format*: <https://learn.microsoft.com/en-us/windows/win32/debug/pe-format>
- Microsoft, *Understand the delay load helper function* (the delay-load descriptor and its attribute bit): <https://learn.microsoft.com/en-us/cpp/build/reference/understanding-the-helper-function>
- Steamworks documentation of `steam_api` and of the Steam DRM wrapper, and the community report of the `.bind` section, as [steam_launch_single_process.md](../research/steam_launch_single_process.md) Key Question 6 cites them.
- [precedents_and_ux_layer.md](../research/precedents_and_ux_layer.md) KQ5 on the case-sensitive file system.

The reader was written from the author's knowledge of the two Microsoft pages; they were not fetched during this stage.

## 7. The graphics API of a program

`GraphicsFinder` (S8.6.6) is no part of the classification. It answers one question for the words after a game that showed nothing ([session-flow.md](session-flow.md) section 3.3): does the program draw with a graphics API that Paneport cannot show yet?

- It reads the import tables of the title's program and of the libraries beside it that the program or one of them names, at most 64 files, and follows no link. A name is looked up in any letter case.
- `d3d9.dll` and the `d3dx9_` libraries stand for DirectX 9, `d3d8.dll` for DirectX 8, `d3d12.dll` for DirectX 12 and `vulkan-1.dll` for Vulkan. Where several are named, the newest counts.
- A program that also names Direct3D 10 or 11 gives no answer, since it most likely draws with that. A library beside the program that is itself named like an API speaks for itself: it can hand the calls on to another one.
- `opengl32.dll` gives no answer. Engines name it that draw with Direct3D 11, and load what they draw with by themselves.
- The answer is likely and not certain, and changes no start. A program that loads its graphics API by hand names none, so no answer means nothing. Not yet verified on device.

**A browser engine comes first.** `BrowserEngineFinder` (S8.6.6) says whether the program belongs to a game on a browser engine, for the same page and in the same way: likely, and without an effect on the start. Where it finds one, nobody asks for the graphics API. It goes by the names beside the program, in any letter case, follows no link and opens no file:

- `nw.dll` stands for NW.js.
- `chrome_100_percent.pak`, with a folder `resources` that holds `app.asar` or a folder `app`, stands for Electron.
- `libcef.dll` gives no answer. With CEF the engine is mostly a launcher or a part of a game, and the guess would be wrong too often.
