# C-0008 Compatibility Database

| Field | Value |
|---|---|
| Status | Accepted |
| Version | 1.12 |
| Date | 2027-01-01 |
| Owner | recelilious |

This contract defines where per-title settings and test results live, their format, and the rules for changing them.

## 1. Location, format and layers

- The reviewed database lives in `compat/` (C-0004 section 3).
- Each title is one JSON file in `compat/titles/`:
  - Steam titles are named `steam-<appid>.json`.
  - Titles not obtained through Steam are named `local-<slug>.json`, where `<slug>` uses only lowercase letters, digits and single hyphens and is unique in the folder.
- Every `*.json` title file is validated against a JSON Schema (draft 2020-12) in `compat/schema/title.schema.json`. The schema implements section 2 and never contradicts it. The folder's `README.md` is not a title file.
- The app bundles a snapshot of `compat/` at build time.
- **The title that the app ships.** The app brings one title of its own, `local-paneport-check`, whose program is the check program (C-0004 section 2). It has a file in `compat/titles/` like any reviewed title, and the launch rule of section 5 applies to it without an exception. Its `exeSha256` names the build that the app holds, and CI fails when it does not. Its program stays in the app bundle (C-0009 section 4) and is not copied to `library/`, so the file manager does not show it. The app makes its device entry by itself, takes its name from the app's own texts, and always gives it the shared prefix, whatever the user's default says. The user can neither remove it nor change its program or its prefix.
- On the device the app keeps its own layer, one JSON file per title in `Library/Application Support/Paneport/compat/` (C-0004 section 4). It holds the classification computed under C-0007 section 5 and the user's own overrides. What the app takes from Steam's data for the `ceg` value and the program is kept elsewhere (C-0007 section 5). The user overrides no `drm` value; a `ceg` of `no` that an earlier version of the app stored as a declaration of the user's changes nothing. It never leaves the device.
- **The user's defaults.** The app keeps one set of default settings that the user chooses for all titles, in one file in `Library/Application Support/Paneport/settings/` (C-0004 section 4). Its fields have the names and the value rules of section 2, and it holds only the fields that the table under **Precedence** allows it. A field, or a member of a field, that the user has not set is absent and takes no part in the precedence. The app's own `heatPreset` (section 2) is one of them. It never leaves the device.
- **Precedence.** The effective settings come from the layers in this order, where a later layer wins:

  | Fields | Order |
  |---|---|
  | Compatibility: `runtimes`, `jitPoolMiB`, `translator`, `prefix` | Schema defaults, the user's defaults, the bundled entry, the device layer |
  | Preferences: `graphics`, `touchLayout`, `controlPresets`, `play` | Schema defaults, the bundled entry, the user's defaults, the device layer |
  | Every other field, which the user's defaults never hold | Schema defaults, the bundled entry, the device layer |

  There are two exceptions: a `drm` value set in the bundled entry wins over a computed one while the device runs the reviewed program (but a reviewed `ceg` of `no` never wins over the file flag `CustomExecutable` of an installed manifest), and the device layer can never turn `launch` into `direct` for a title whose `drm` requires the Dock path (section 5). For a Steam title, the device runs the reviewed program when the device layer names no `executable.path` other than the bundled entry's; a path where the bundled entry names none is another program. For a `local-` title, it does when the device layer holds an entry for the title whose `exeSha256` values are all among the bundled entry's, whatever path that entry names. Otherwise only the computed classification counts, by the launch rule of section 5.
- A title with no bundled entry runs without that layer and shows as `untested`.

## 2. Fields

All sizes are in MiB (1,048,576 bytes).

| Field | Type | Meaning |
|---|---|---|
| `schemaVersion` | integer | Currently 1. |
| `id` | object | `steamAppId` (integer, Steam titles), `exeSha256` (array of SHA-256 hashes of the file named by `executable.path`, one per known build, for `local-` titles), and `slug` (string, always). |
| `name` | string | The title's display name. |
| `executable` | object | `path` and optional `workingDirectory`, both relative to the install folder with forward slashes, and `arguments` (array of strings). Used on the Direct path only. In the device layer of a Steam title it is the program that the user chose (section 5) and holds `path` alone. |
| `architecture` | string | `x86_64` or `x86`. |
| `drm` | object | `steamApi` (boolean), `steamStub` (boolean), `steamAppIdFile` (boolean) and `ceg` (`yes`, `no` or `unknown`). A classification (C-0007 section 5). For a `local-` title on the device, `steamApi` and `steamStub` say only what was found. Absent means not yet classified. |
| `launch` | string | `direct` or `dock`, derived from `drm` (section 5). |
| `withoutSteam` | boolean | `true` when the user chose to start a Steam title without Steam (section 5). It is the user's choice and appears only in the device layer, never in the user's defaults or in `compat/`. |
| `graphicsApi` | array | Any of `gdi`, `ddraw`, `d3d8`, `d3d9`, `d3d10`, `d3d11`, `d3d12`, `opengl`, `vulkan`. |
| `runtimes` | array | Runtime identifiers from a fixed list in the schema, for example `vcredist-v14-x64` for the Microsoft Visual C++ v14 redistributable. |
| `memoryEstimateMiB` | integer | Expected peak memory that a session of the title adds to the app, with every program that runs in it: the game, its helpers and, on the Dock path, the Dock host. It is the app's footprint during play minus its footprint just before the session's first program started. |
| `jitPoolMiB` | integer | Optional JIT pool size, 256 to 896, still limited by C-0006 section 4. |
| `translator` | object | Translator options. Keys must come from an allow-list in the schema. |
| `graphics` | object | `renderScale` (greater than 0, at most 1: the internal resolution as a fraction of the output), `metalFx` (`off` or `spatial`), `frameRateCap` (an integer that divides the display's refresh rate), `heatPreset` (`saving`, `balanced`, `performance` or `custom`: which frame rate cap applies in each thermal state; without it the one in the user's defaults applies). `heatPreset` is the user's choice and appears only in the user's defaults and in the device layer, never in `compat/`. |
| `environment` | object | Environment variables for the game. Keys must come from an allow-list in the schema. |
| `helperPolicy` | object | `blockedExecutables`: helper programs the session refuses to start, such as crash reporters. |
| `prefix` | string | `shared` (default) or `isolated`. |
| `touchLayout` | string | The layout of the on-screen controls from before the control presets, by the name of a layout that the app ships. An app with control presets does not read it. |
| `controlPresets` | object | How the title is operated (section 7): `kind` (the kind in use, `gamepad` or `keyboardMouse`), and for each kind an object of that name with `preset` (the name of a preset that the app ships or, on the device only, the id of one of the user's own) and `touchMouse` (boolean: whether a touch on the picture is the mouse while the preset sends gamepad input alone). The user's defaults name only shipped and shared presets. Each member counts by itself in the order of the layers (section 1). |
| `play` | object | How the title is shown and controlled: `controls` (`auto`, `onScreen`, `controller` or `touchOnly`) and `locale` (a language that the app offers, such as `zh-CN`). `display` (`full` or `side`) and `touch` (`direct`, `trackpad` or `off`) are from before the control presets, which hold both. An app with control presets does not read them. |
| `rating` | string | Computed from the reports, see section 3. |
| `reports` | array | Test reports, see section 4. |

## 3. Ratings

| Rating | Meaning |
|---|---|
| `perfect` | Completes the main story at its target frame rate with no known issues. |
| `playable` | Can be played through, with minor issues. |
| `runs` | Starts and gets in-game, but has serious issues. |
| `boots` | Starts but does not reach gameplay. |
| `broken` | Does not start. |
| `untested` | No report counts yet. |

`rating` is computed, not edited by hand:

1. Only reports whose `paneportVersion` is a release tag and whose `device` is a target device of C-0001 section 2 count. The schema lists the model identifiers of those devices as `targetDevices`.
2. Among those, the reports for the highest release count.
3. If target devices disagree on that release, the lower rating wins; otherwise the latest report wins.

The CI check rejects a file whose `rating` differs from this result (C-0011).

## 4. Test reports

| Field | Required | Meaning |
|---|---|---|
| `date` | Yes | Test date, `YYYY-MM-DD`, in UTC. |
| `device` | Yes | The device model identifier, for example `iPhone18,1`. |
| `iosVersion` | Yes | iOS version and build. |
| `paneportVersion` | Yes | Release tag or commit hash. |
| `gameBuild` | Yes | The Steam build ID, or for `local-` titles the SHA-256 of the program file. |
| `rating` | Yes | The rating this test observed. |
| `evidence` | Yes | Path of the evidence record under `docs/evidence/` (C-0012 section 4). |
| `fpsMedian`, `fpsLow1` | When rating is `runs` or better | Median and 1% low frame rates. |
| `peakMemoryMiB` | When rating is `runs` or better | Peak memory footprint of the whole process. |
| `thermalState` | No | The highest thermal state seen. |
| `notes` | No | Free text. |

## 5. Rules

- **Launch follows the classification.** `launch` is `direct` only when `steamApi` and `steamStub` are false and `ceg` is `no`; otherwise it is `dock`. That holds for every Steam title and for every file in `compat/titles/`, where the CI check rejects any other combination, including a `local-` file whose `drm` shows a Steam marker. On the device a `local-` title takes the Direct path unless `steamApi` is true; then the app refuses to launch it (C-0007 section 5). The app classifies a `local-` title again whenever files of it are replaced.
- **A Steam title without a bundled entry.** Its program on the Direct path is the one that Steam's own launch options name, if they leave no doubt. The options count that are of the ordinary type and for Windows or for every system, but not those for a beta or a DLC. Equal options count once. One with a condition that the app does not know leaves a doubt. A 64-bit option goes before a 32-bit one. Of those left, it is the only one marked as the default, or else the only one at all. It has no arguments, and its `.exe` is exactly one installed file. It starts in the folder that the option names, or else in the program's own. Otherwise no program is known until the user chooses one. The app never chooses a program by itself, never leaves out a launcher that Steam names, and never stores the program that Steam names as the device layer's `executable`. Where the bundle holds an entry for the title, that entry names the program in place of Steam's options, or none is known.
- **The program that the user chooses.** For a Steam title the user may choose which program the Direct path starts, among the programs in the title's folder, when none is known or when the title may be started without Steam. The choice is the `executable` of the device layer and wins over the program of the bundled entry and over the one that Steam names. It starts in its own folder, without arguments. The app then classifies the title with this program as the main one. The choice stays until the user changes it or takes it back, or until the title's folder no longer holds the file. The Dock path does not use it: there Valve's client starts the title's default launch option.
- **A start without Steam.** For a Steam title whose `launch` is `dock`, for whatever reason, the user may choose to start it without Steam, under the conditions of C-0007 section 5. The choice is the field `withoutSteam` of the device layer. It is no classification: it sets neither `drm` nor `launch`. It skips, satisfies or replaces no check that Steam or a DRM performs; a protection stays in the program and runs with it. Before the user makes the choice, the app says what will be missing, and what it found, or could not rule out, of such a protection. The choice stays through updates and a removal until the user takes it back, and counts only while the conditions hold. It never applies to a `local-` title.
- **No field may skip, satisfy or replace a Steam or DRM check** (C-0007 section 5). The environment allow-list never contains `SteamAppId`, `SteamGameId`, `SteamAppPath` or any other variable read by `steam_api` or a DRM wrapper. `arguments` never contain a switch that skips a launcher or an ownership check. `blockedExecutables` never lists a program that performs a license or DRM check.
- **When a change applies.** A change of a default applies to every title that follows it, from that title's next start. What the in-game menu changes is an override of that title only. The one exception is a control preset that several titles share (section 7).
- **A title keeps its prefix.** A title's saves lie in the prefix in which it ran. So once a title has been started, no change of `prefix` in the user's defaults or in the bundled entry moves it to another one; the app records the prefix at the first start. Only the user changes it for that title, after the app has said that the saves stay in the old prefix.
- **Our own data only.** Every setting and report comes from Paneport's own tests. Nothing is copied, translated or imported from another project's compatibility list or per-game settings, such as those of Madeira and its forks, Winlator, GameNative or dxmt.report (C-0001 section 6). Such lists may only be read to learn what is feasible. What the app takes from Steam's data for `ceg` and for the program (C-0007 section 5) stays on the device and never enters `compat/`.
- **No game material.** No game files, assets, program files or other copyrighted material from a game.
- **No personal data.** No Apple ID, Steam account name or Steam ID, device serial number, UDID, device name, real name or local path.
- **Reviewed changes.** Every change comes through a reviewed branch (C-0002), and every report names its evidence record (C-0012).
- **Schema changes.** Adding an optional field or an allow-list entry changes the schema only, within the rules above. Adding a required field, or removing or renaming a field or value, raises `schemaVersion` and needs a change to this contract.
- **CI.** CI validates every `*.json` file in `compat/titles/` against the schema, checks that each file name matches its `id`, and checks the launch, allow-list and rating rules (C-0011). The other rules in this section are checked in review.

## 6. License of the data

The data is released under the repository's MIT license, as recelilious decided on 2026-10-28. JSON files cannot carry a license header, so `REUSE.toml` at the repository root declares their license (C-0010 section 6).

## 7. Control presets

A control preset says what stands on the screen while a title runs, what each control sends, and what touches on the picture do. recelilious decided on 2026-12-28 how presets work.

- **Two kinds.** A preset is of the kind `gamepad` or `keyboardMouse`, by the buttons that the user operates. What they send does not change the kind: a button of a gamepad may send a key, and a key may send a button of a gamepad. Each title has one preset of each kind, and uses one of the two kinds. A real controller always works by the title's preset of the kind `gamepad`.
- **Shipped and own presets.** A preset that the app ships never changes on the device: a change of it is stored as a preset of the user's own. The user's own presets lie in `Library/Application Support/Paneport/controls/` (C-0004 section 4), one file each. Each of them belongs to one title or is shared by all titles.
- **When a change applies.** A change of a preset applies at once, also while the title runs. The size in which the title draws may wait for its next start. A change of a shared preset applies to every title that uses it. When there are several, the app first asks whether the change is for all of them or for a copy for this title alone. A new name is no such change: it applies to all of them without a question.
- **When a title is removed,** the presets that belong to it go the way of its other settings. Those of a Steam title stay on the device and apply again when it comes back. Those of a `local-` title are deleted with its device entry, and the app says so when it asks before the removal. Shared presets stay.
- **A preset that is missing or damaged** counts as not set. The next layer's applies then, at last one that the app ships, and the launch goes on.
- **What a preset can do.** It sends gamepad input, keys and mouse input to the running title. It can also open the app's keyboard or the menu, and change to another preset. It does nothing else. Its name and its labels are words that the user chose. Beside them it holds no program, file, path or address, and nothing about the user or the device.
- **The picture beside the controls.** A preset may show the title's picture smaller, with the controls beside it. It then says how large the picture is and where it stands and, where the user chose one, its shape: the screen's, 16:9, 4:3, 1:1, 3:4, 9:16, or the screen's turned by 90 degrees. That shape goes before the title's own in `graphics`, and from the title's next start it is the shape of the monitor that the title sees. While a title runs its monitor does not change: the app only makes the picture larger or smaller, and never stretches it.
- **The button of the menu** is on the screen while a title runs and the menu is closed. A preset can say where it stands, how large it is and how strongly it is drawn, within limits at which it can still be found. No preset can take it away or cover it, not even one from a pasted text: it moves out of the way of the controls, and lies above them where the screen has no room.
- **Nothing stays pressed.** What a control holds down is let go when the finger leaves it, or at the next touch for a control that locks. Everything is let go at once when the menu, the app's keyboard or the adjusting of the controls opens, when the preset changes, when a controller connects or disconnects, when the app is no longer active (another app, a call, the Control Center), and when the title ends. In these last cases a running macro ends too.
- **Limits.** A preset has at most 40 controls and 8 macros. A macro has at most 32 steps, and one run of it takes at most 10 seconds. Every number has a range, and the name and every label a greatest length. The app checks all of this whenever it reads a preset.
- **The shortest press.** A key or button that a preset presses stays down for at least 50 ms, unless everything is let go. A repeat and a macro also keep it up for at least 50 ms before the next press. So a game that looks at its input 24 times a second sees every press and every pause.
- **Macros and online games.** Where the user makes a macro, the app says that some online games do not allow them.
- **The mouse by touch.** While a preset sends gamepad input alone, the user can turn the touch mouse off and on (`touchMouse`). Until something else is set, it is off for the kind `gamepad` and on for the kind `keyboardMouse`. While the app's keyboard is open, while the user has turned the on-screen controls off, or as long as the title has shown no picture yet, a touch on the picture is the mouse whatever `touchMouse` says.
- **A preset as text.** The user can copy a preset as one text and paste it on another device. The text begins with the version of its form and holds a check sum, and the same preset always gives the same text. It is scrambled so that it is copied as one piece. That is no encryption, and the app never calls it one.
- **A pasted text is untrusted.** The app reads at most 4,000 characters. It takes a preset in only when it knows the version, the check sum is right, it knows every part, and every number lies in its range. Otherwise it refuses the whole text and changes nothing. Before the user decides, the app shows how the preset looks and what its macros press.
- **Privacy.** A preset leaves the device only in a text that the user copies, or in the user's own backup. No log holds a key that was pressed, a text that was typed, or the name that the user gave a preset.
- **Our own work.** The shipped presets, the look of the controls and the form of the text are Paneport's own. Nothing comes from the layouts or codes of another product (C-0001 section 6).

## Change log

| Version | Date | Notes |
|---|---|---|
| 0.1 | 2026-10-28 | First draft |
| 1.0 | 2026-10-28 | Accepted by recelilious |
| 1.1 | 2026-11-01 | Accepted by recelilious. Section 1: a `drm` value set in the bundled entry wins over a computed one only while the device runs the reviewed program, because stage M6.4 found that a device `executable` such as a launcher, or a `local-` build whose hash the bundled entry does not list, could otherwise take the Direct path with the reviewed classification. |
| 1.2 | 2026-12-05 | Accepted by recelilious. Comes from stage M6.5 and from recelilious's decision of 2026-12-04. Sections 1, 2 and 5: for a `local-` title the user may declare on the device that its main program has no CEG, as `ceg` `no`. Together with C-0007 1.3. |
| 1.3 | 2026-12-24 | Accepted by recelilious. Comes from stages M8.1 and M8.4. Section 2: `memoryEstimateMiB` covers every program of the title's session, because all of them run in the app's one iOS process, so that the footprint cannot tell them apart, and the check before a launch (M6.3) needs the sum. `graphics` gets `heatPreset`, so that a title can have a heat preset of its own beside the app's default, as recelilious confirmed for the frame-rate control on 2026-12-24. |
| 1.4 | 2026-12-26 | Accepted by recelilious. Comes from recelilious's decisions of 2026-12-22 to 2026-12-24 on the interface. Section 1: the user's defaults, one set of settings for all titles, become a layer of their own. For compatibility fields the bundled entry wins over them, for preferences they win over the bundled entry. Section 2: the fields `touchLayout`, which the schema has already, and `play`; `heatPreset` may also stand in the user's defaults. Section 5: when a change applies, and that a title that has been started keeps its prefix. |
| 1.5 | 2026-12-27 | Accepted by recelilious. Comes from the review of the pull request that brought the three changes of 2026-12-26 (#280): this sentence no longer agreed with them. Section 1: a title with no bundled entry runs without that layer, so the user's defaults and its device entry count for it too. The row of 1.4 names the days of its decisions rightly. |
| 1.6 | 2026-12-28 | Accepted by recelilious, together with C-0004 1.12. Comes from recelilious's request of 2026-12-28 for one system of control presets in a game. Section 7, new: the two kinds, shipped, own and shared presets, what becomes of those of a removed title, what a preset can do, that nothing stays pressed, the limits and the shortest press, the mouse by touch, and presets as text, where a pasted one is untrusted. Section 2: the field `controlPresets`; `touchLayout` and two members of `play` belong to the time before. Section 1: `controlPresets` is a preference. Section 5: a shared preset is the exception to what the in-game menu changes. |
| 1.7 | 2026-12-29 | Accepted by recelilious. Comes from the review of the presets of a program (S8.5.16). Section 7: a new name for a shared preset applies to every title that uses it, and the app asks nothing. |
| 1.8 | 2026-12-31 | Accepted by recelilious, together with C-0004 1.13, C-0009 1.8, C-0010 1.6 and C-0011 1.15. Comes from recelilious's request of 2026-12-23 for a program inside Windows that shows which input arrives, and its plan of 2026-12-30. Section 1: the title that the app ships. The launch rules of section 5 do not change. |
| 1.9 | 2026-12-31 | Accepted by recelilious, together with C-0007 1.8. Comes from recelilious's decision of 2026-12-31 that a game from Steam with the Steam API in its files may be tried on the phone without Steam. Section 1: where the values from Steam's data lie, that a reviewed `ceg` of `no` never wins over the file flag of an installed manifest, and what holds when the device runs another program than the reviewed one, now that a computed `ceg` can be `no`. Section 2: the field `withoutSteam`. Section 5: which program starts a Steam title without a bundled entry, the start without Steam, and that what the app takes from Steam's data never enters `compat/`. The launch rule does not change. |
| 1.10 | 2026-12-31 | Accepted by recelilious. Comes from recelilious's wishes of 2026-12-31 for the controls in a game. Section 7: the size, the place and the shape of the picture beside the controls, and the button of the menu, which a preset can move but not take away. |
| 1.11 | 2026-12-31 | Accepted by recelilious, together with C-0007 1.9. Comes from recelilious's request of 2026-12-31 to let the player start a game and look at the error afterwards, instead of refusing the start. Section 5: a Steam title may be started without Steam whatever sends it to the Dock path; the user may choose its program; on the device a `local-` title is refused only when `steamApi` is true. The user's `ceg` declaration (1.2) goes away, in sections 1, 2 and 5. The rule for the reviewed files in `compat/titles/` stays as it was. |
| 1.12 | 2027-01-01 | Accepted by recelilious. A title that fails at its start shows a message box of Windows, which a touch could not answer beside the controls of a gamepad. Section 7: as long as the title has shown no picture yet, a touch on the picture is the mouse. |
