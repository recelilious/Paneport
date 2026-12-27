# C-0008 Compatibility Database

| Field | Value |
|---|---|
| Status | Accepted |
| Version | 1.5 |
| Date | 2026-12-27 |
| Owner | recelilious |

This contract defines where per-title settings and test results live, their format, and the rules for changing them.

## 1. Location, format and layers

- The reviewed database lives in `compat/` (C-0004 section 3).
- Each title is one JSON file in `compat/titles/`:
  - Steam titles are named `steam-<appid>.json`.
  - Titles not obtained through Steam are named `local-<slug>.json`, where `<slug>` uses only lowercase letters, digits and single hyphens and is unique in the folder.
- Every `*.json` title file is validated against a JSON Schema (draft 2020-12) in `compat/schema/title.schema.json`. The schema implements section 2 and never contradicts it. The folder's `README.md` is not a title file.
- The app bundles a snapshot of `compat/` at build time.
- On the device the app keeps its own layer, one JSON file per title in `Library/Application Support/Paneport/compat/` (C-0004 section 4). It holds the classification computed under C-0007 section 5 and the user's own overrides. One override of a `drm` value is allowed: for a `local-` title, the user may declare that `ceg` is `no` (section 5). It never leaves the device.
- **The user's defaults.** The app keeps one set of default settings that the user chooses for all titles, in one file in `Library/Application Support/Paneport/settings/` (C-0004 section 4). Its fields have the names and the value rules of section 2, and it holds only the fields that the table under **Precedence** allows it. A field, or a member of a field, that the user has not set is absent and takes no part in the precedence. The app's own `heatPreset` (section 2) is one of them. It never leaves the device.
- **Precedence.** The effective settings come from the layers in this order, where a later layer wins:

  | Fields | Order |
  |---|---|
  | Compatibility: `runtimes`, `jitPoolMiB`, `translator`, `prefix` | Schema defaults, the user's defaults, the bundled entry, the device layer |
  | Preferences: `graphics`, `touchLayout`, `play` | Schema defaults, the bundled entry, the user's defaults, the device layer |
  | Every other field, which the user's defaults never hold | Schema defaults, the bundled entry, the device layer |

  There are two exceptions: a `drm` value set in the bundled entry wins over a computed one, and over the user's `ceg` declaration, while the device runs the reviewed program, and the device layer can never turn `launch` into `direct` for a title whose `drm` requires the Dock path (section 5). For a Steam title, the device runs the reviewed program when the device layer names no `executable.path` other than the bundled entry's; a path where the bundled entry names none is another program. For a `local-` title, it does when the device layer holds an entry for the title whose `exeSha256` values are all among the bundled entry's, whatever path that entry names. Otherwise only the computed classification and, for a `local-` title, the user's `ceg` declaration count, so the title takes the Dock path, or the app refuses to launch a `local-` title whose values do not satisfy the launch rule of section 5.
- A title with no bundled entry runs without that layer and shows as `untested`.

## 2. Fields

All sizes are in MiB (1,048,576 bytes).

| Field | Type | Meaning |
|---|---|---|
| `schemaVersion` | integer | Currently 1. |
| `id` | object | `steamAppId` (integer, Steam titles), `exeSha256` (array of SHA-256 hashes of the file named by `executable.path`, one per known build, for `local-` titles), and `slug` (string, always). |
| `name` | string | The title's display name. |
| `executable` | object | `path` and optional `workingDirectory`, both relative to the install folder with forward slashes, and `arguments` (array of strings). Used on the Direct path only. |
| `architecture` | string | `x86_64` or `x86`. |
| `drm` | object | `steamApi` (boolean), `steamStub` (boolean), `steamAppIdFile` (boolean) and `ceg` (`yes`, `no` or `unknown`). A classification (C-0007 section 5), and for a `local-` title the user's `ceg` declaration (sections 1 and 5). Absent means not yet classified. |
| `launch` | string | `direct` or `dock`, derived from `drm` (section 5). |
| `graphicsApi` | array | Any of `gdi`, `ddraw`, `d3d8`, `d3d9`, `d3d10`, `d3d11`, `d3d12`, `opengl`, `vulkan`. |
| `runtimes` | array | Runtime identifiers from a fixed list in the schema, for example `vcredist-v14-x64` for the Microsoft Visual C++ v14 redistributable. |
| `memoryEstimateMiB` | integer | Expected peak memory that a session of the title adds to the app, with every program that runs in it: the game, its helpers and, on the Dock path, the Dock host. It is the app's footprint during play minus its footprint just before the session's first program started. |
| `jitPoolMiB` | integer | Optional JIT pool size, 256 to 896, still limited by C-0006 section 4. |
| `translator` | object | Translator options. Keys must come from an allow-list in the schema. |
| `graphics` | object | `renderScale` (greater than 0, at most 1: the internal resolution as a fraction of the output), `metalFx` (`off` or `spatial`), `frameRateCap` (an integer that divides the display's refresh rate), `heatPreset` (`saving`, `balanced`, `performance` or `custom`: which frame rate cap applies in each thermal state; without it the one in the user's defaults applies). `heatPreset` is the user's choice and appears only in the user's defaults and in the device layer, never in `compat/`. |
| `environment` | object | Environment variables for the game. Keys must come from an allow-list in the schema. |
| `helperPolicy` | object | `blockedExecutables`: helper programs the session refuses to start, such as crash reporters. |
| `prefix` | string | `shared` (default) or `isolated`. |
| `touchLayout` | string | The layout of the on-screen controls, by the name of a layout that the app ships. |
| `play` | object | How the title is shown and controlled: `display` (`full` or `side`), `controls` (`auto`, `onScreen`, `controller` or `touchOnly`), `touch` (`direct`, `trackpad` or `off`) and `locale` (a language that the app offers, such as `zh-CN`). |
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

- **Launch follows the classification.** `launch` is `direct` only when `steamApi` and `steamStub` are false and `ceg` is `no`; otherwise it is `dock`. A `local-` title is launched only when `steamApi` and `steamStub` are false and `ceg` is `no`; otherwise the app refuses to launch it. The CI check rejects any other combination, including a `local-` file whose `drm` shows a Steam marker.
- **The user's `ceg` declaration.** For a `local-` title the user may declare in the device layer that its main program has no CEG, as `drm.ceg` `no`. The declaration covers the main program only, not programs that it starts, and is valid only while the device entry's `id.exeSha256` lists exactly one hash. Before every launch the app hashes the file that `executable.path` names and uses the declaration only when that hash is the one listed; otherwise it removes the declaration. The app classifies the title again whenever files of the title are replaced, and a new classification of the same program keeps the declaration. It sets `ceg` only: a title whose `steamApi` or `steamStub` is true is still refused, and a `ceg` value that the bundled entry sets wins over it while the device runs the reviewed program (section 1). It supplies only the `ceg` value that the app's own launch rule reads. It skips, satisfies or replaces no check that Steam or a DRM performs, removes or emulates nothing, and never changes a program file, an argument or an environment variable. It never applies to a Steam title.
- **No field may skip, satisfy or replace a Steam or DRM check** (C-0007 section 5). The environment allow-list never contains `SteamAppId`, `SteamGameId`, `SteamAppPath` or any other variable read by `steam_api` or a DRM wrapper. `arguments` never contain a switch that skips a launcher or an ownership check. `blockedExecutables` never lists a program that performs a license or DRM check.
- **When a change applies.** A change of a default applies to every title that follows it, from that title's next start. What the in-game menu changes is an override of that title only.
- **A title keeps its prefix.** A title's saves lie in the prefix in which it ran. So once a title has been started, no change of `prefix` in the user's defaults or in the bundled entry moves it to another one; the app records the prefix at the first start. Only the user changes it for that title, after the app has said that the saves stay in the old prefix.
- **Our own data only.** Every setting and report comes from Paneport's own tests. Nothing is copied, translated or imported from another project's compatibility list or per-game settings, such as those of Madeira and its forks, Winlator, GameNative or dxmt.report (C-0001 section 6). Such lists may only be read to learn what is feasible.
- **No game material.** No game files, assets, program files or other copyrighted material from a game.
- **No personal data.** No Apple ID, Steam account name or Steam ID, device serial number, UDID, device name, real name or local path.
- **Reviewed changes.** Every change comes through a reviewed branch (C-0002), and every report names its evidence record (C-0012).
- **Schema changes.** Adding an optional field or an allow-list entry changes the schema only, within the rules above. Adding a required field, or removing or renaming a field or value, raises `schemaVersion` and needs a change to this contract.
- **CI.** CI validates every `*.json` file in `compat/titles/` against the schema, checks that each file name matches its `id`, and checks the launch, allow-list and rating rules (C-0011). The other rules in this section are checked in review.

## 6. License of the data

The data is released under the repository's MIT license, as recelilious decided on 2026-10-28. JSON files cannot carry a license header, so `REUSE.toml` at the repository root declares their license (C-0010 section 6).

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
