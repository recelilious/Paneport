# Compatibility Database

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-10-31T03:07Z |

Back to the [design index](README.md).

This document records the design of the compatibility database core: the title schema in `compat/schema/`, the typed model, the loader, the precedence rules and the device layer store in Paneport.Core, and the desktop head's folders. Stage M6.4 wrote it (see the [L6 brief](stages/L6-2d-game.md)). Stage M8.3 added the compatibility check that CI runs on the title files, with the rating it computes (sections 2.2 and 8.1; see the [L8 brief](stages/L8-dock-alpha.md)). Stage M6.6 added the layout field `touchLayout` (sections 2 and 4). Stage S8.6.4 added the field `withoutSteam` (sections 2 to 4; [start-without-steam.md](start-without-steam.md)). Stage S8.6.6 let the player choose the program of a Steam title and made the app warn where it refused (C-0007 1.9, C-0008 1.11; sections 3 to 5). It implements [C-0008](../contracts/C-0008-compatibility-database.md) and joins the domain model of [app-shell.md](app-shell.md). Where this document and a contract differ, the [contracts](../contracts/README.md) win.

## 1. Components

| Part | Where | What it does |
|---|---|---|
| Title schema | `compat/schema/title.schema.json` | JSON Schema draft 2020-12 for the files in `compat/titles/` (C-0008 section 1). The compatibility check validates every file against it in CI (section 8.1). |
| Typed model | `src/Paneport.Core/Compat/` | `TitleEntry` and its parts (`TitleEntryId`, `ExecutableSpec`, `DrmClassification`, `GraphicsSettings`, `HelperPolicy`, `TestReport`) with enumerations for every list of values. `ThermalState` lives in `Hosting/`, because the host reports it too (C-0005 section 2). |
| Reader and writer | `TitleEntryJson` | Reads a file into a `TitleEntry` or the rules it breaks, checks an entry made in code, and writes one. Source-generated `System.Text.Json` code, with no reflection (C-0010 section 2). |
| Precedence | `CompatPrecedence`, `LaunchRule` | Merge the layers into `EffectiveTitleSettings` (section 4), and derive the launch decision from the classification (section 5). |
| Layers | `BundledSnapshot`, `DeviceLayerStore` | Read the bundled snapshot; read and write the device layer (section 7). |
| Database | `CompatDatabase` | Reads both layers of a title, and for a Steam title what Steam said of the installed build (section 4), and merges them into a `CompatTitle`. |
| Desktop folders | `src/Paneport.Desktop/LocalFolders.cs` | The desktop head's stand-ins for the bundle and the container (section 7). |
| Compatibility check | `tools/CheckCompat.cs` | Validates every file in `compat/titles/` against the schema with a validator of our own (plan decision D8), and checks the file names, the launch and allow-list rules, the rating and the evidence records, in the `checks` CI job (section 8.1). Its fixtures are in `tests/compat/`. |

The app needs no schema library. It checks in code the rules it relies on: types, ranges, allow-lists and the launch rule, and also every other rule of the schema that is simple to state in code, so that the `dotnet` job checks the entries as the app reads them. The compatibility check is written apart from that code, so that each checks the other (section 8.1).

## 2. The title schema

Every row of C-0008 section 2, and of section 4 for the reports, maps to a clause of the schema and to the check in code. "Required" means required in a reviewed file; the device layer's rules are in section 3.

| C-0008 field | Schema clause | Checked in code |
|---|---|---|
| `schemaVersion` | `properties.schemaVersion`: `const` 1; required | Missing, not 1, or newer (section 6) |
| `id` | `$defs/id`: required; `oneOf` `steamAppId` or `exeSha256`; `slug` required | The same; and the file name must match the id |
| `id.steamAppId` | integer from 1 to 4294967295 | The same range |
| `id.exeSha256` | array of `$defs/sha256` (64 lowercase hex digits), at least one, unique | The same |
| `id.slug` | `$defs/slug`: `^[a-z0-9]+(-[a-z0-9]+)*$`, at most 64 characters | `TitleId.IsValidSlug`, the same pattern and length (app-shell.md section 2) |
| `name` | string with a character other than white space, white space being every unit that any dialect of regular expression counts as such, U+0085 and U+FEFF included (section 9); required | The same; and text without an unpaired surrogate (section 6) |
| `executable` | `$defs/executable`: `path` required; the whole object is required for a local title and for an entry that states `direct` (section 5) | The same |
| `executable.path` | `$defs/relativePath`: relative, forward slashes, no empty, `.` or `..` segment, no segment ending in a dot or a space (Windows trims them), none of `\ : * ? " < > \|` or U+0000 to U+001F | The same rule |
| `executable.workingDirectory` | `.` for the install folder, or `$defs/relativePath` | The same. The game does not start when the title has no such folder (steam-classification.md section 10) |
| `executable.arguments` | array of `$defs/text` (no U+0000); default `[]` | The same |
| `architecture` | `x86_64` or `x86` | The same names |
| `drm` | `$defs/drm`: four optional members, no default | The same; per-layer rules in section 3 |
| `drm.steamApi`, `drm.steamStub`, `drm.steamAppIdFile` | booleans | The same |
| `drm.ceg` | `yes`, `no` or `unknown` | The same names |
| `launch` | `direct` or `dock`, with the conditions under `allOf` (section 5) | The same |
| `withoutSteam` | boolean; the user's choice, only in the device layer, so a `not` under `allOf` refuses a reviewed file that holds it, `false` too | The same type. The reader refuses it in the bundled layer (`BundledLayer`) and in the device entry of a local title (`DeviceLayer`). |
| `graphicsApi` | unique items of `gdi`, `ddraw`, `d3d8`, `d3d9`, `d3d10`, `d3d11`, `d3d12`, `opengl`, `vulkan`; default `[]` | The same |
| `runtimes` | unique items of `$defs/runtime`, the fixed list `vcredist-v14-x64`, `vcredist-v14-x86`; default `[]` | `CompatLists.RuntimeIds` |
| `memoryEstimateMiB` | integer from 1 to 2147483647: what a session of the title adds to the app, with every program that runs in it (C-0008 1.3) | The same |
| `jitPoolMiB` | integer from 256 to 896 | The same; the JIT flow still applies C-0006 section 4 |
| `translator` | object whose keys are the `properties` listed: `TSOEnabled`, `VectorTSOEnabled` and `MemcpySetTSOEnabled`, each with the string `"0"` or `"1"`; default `{}` | `TranslatorOptions.All`, which `CompatLists.TranslatorKeys` is made from; a value that the option does not take is `InvalidValue` at `$.translator.<key>` |
| `graphics.renderScale` | number greater than 0 and at most 1; default 1 | The same |
| `graphics.metalFx` | `off` or `spatial`; default `off` | The same names |
| `graphics.frameRateCap` | integer from 1 to 2147483647 | The same. That it divides the display's refresh rate is for the session to check, which knows the display: `GameSessionConfig.Create` passes a cap that divides it to DXMT and drops one that does not (section 10). |
| `graphics.aspectRatio` (not in C-0008's table; see below) | `screen`, `16:9`, `16:10` or `4:3`; default `screen` | The same names |
| `graphics.heatPreset` | `saving`, `balanced`, `performance` or `custom` (C-0008 1.3); only in the user's defaults and the device layer, so a `not` under `allOf` refuses a reviewed file that states it | The same names. The reader refuses it in the bundled layer (`BundledLayer`). |
| `controlPresets.kind`, `controlPresets.gamepad`, `controlPresets.keyboardMouse` | `$defs/controlPresets`, each optional: `gamepad` or `keyboardMouse`; two `$defs/controlPreset`, with `preset` (`$defs/presetName`: the form of a slug, at most 64 characters, not beginning with `own-`) and `touchMouse`, a boolean (C-0008 1.6) | The same names. `kind` is `ControlPresetKind`. A preset's name has the form of a slug (`ControlPresetNames`); whether there is such a preset is not checked. The reader refuses the id of one of the user's own in the bundled layer (`BundledLayer`). |
| `play.display`, `play.controls`, `play.touch`, `play.locale` | `$defs/play`, each optional: `full` or `side`; `auto`, `onScreen`, `controller` or `touchOnly`; `direct`, `trackpad` or `off`; one of the app's languages (C-0008 1.4) | The same names. `touch` is `TouchMouseMode`, `locale` a tag of `LocaleOption` in its exact case. |
| `environment` | object whose keys are the `properties` listed, none so far; default `{}` | `CompatLists.EnvironmentKeys`; values are strings without U+0000 |
| `helperPolicy.blockedExecutables` | unique items of `$defs/relativePath`; default `[]` | The same |
| `helperPolicy.helperExecutables` (not in C-0008's table; see below) | unique items of `$defs/relativePath`; default `[]` | The same |
| `prefix` | `shared` or `isolated`; default `shared` | The same names |
| `touchLayout` | `$defs/layoutName`: lowercase ASCII letters and digits joined by single hyphens, at most 64 characters; default `standard` | The same form and length (`TitleEntryRules.MaxLayoutNameLength`); the list of layouts is not checked |
| `rating` | `$defs/rating`, the six ratings of section 3; default `untested` | The same names. The compatibility check computes it (section 2.2). |
| `reports` | array of `$defs/report`; default `[]` | The same |
| `reports[].date` | `YYYY-MM-DD` pattern, `format: date` | A calendar date |
| `reports[].device` | `^[A-Za-z]+[0-9]+,[0-9]+$`, a model identifier | The same, which keeps device names out |
| `reports[].iosVersion` | version and build, such as `27.2 (24B119)` | The same |
| `reports[].paneportVersion` | `v` and a Semantic Version (C-0009 section 6), or a 40-digit commit hash | The same |
| `reports[].gameBuild` | a Steam build ID for a Steam title, a `$defs/sha256` for a local title (`allOf`) | The same |
| `reports[].rating` | one of the five observed ratings, never `untested` | The same |
| `reports[].evidence` | `docs/evidence/YYYY-MM-DD-<topic>.md` (C-0012 section 4) | The same |
| `reports[].fpsMedian`, `fpsLow1` | numbers greater than 0, required for `runs` or better | The same |
| `reports[].peakMemoryMiB` | integer from 1 to 2147483647, required for `runs` or better | The same |
| `reports[].thermalState` | `nominal`, `fair`, `serious` or `critical`, iOS's thermal states | The same names |
| `reports[].notes` | string | The same; and text without an unpaired surrogate (section 6) |
| Any other field | `additionalProperties: false` on every object | Rejected (section 6) |

Sizes are in MiB, and the field names say so.

**The slug.** C-0008 section 1 allows "lowercase letters, digits and single hyphens". The schema reads this as app-shell.md section 2 does: one or more groups of lowercase ASCII letters and digits joined by single hyphens, with no leading, trailing or double hyphen. Every title has a slug, so the pattern applies to a Steam title's slug too. The slug is at most 64 characters long, as `TitleId.MaxSlugLength` says: it becomes the file names `local-<slug>.json` and `local-<slug>.json.tmp` (section 7), which NTFS and APFS limit to 255 units. The temporary file's name holds 15 characters besides the slug, so with a slug of more than 240 characters every save would fail.

**The title's helpers.** `helperExecutables` is an optional field of S8.1.6, which C-0008 section 5 lets a change add without raising `schemaVersion`. It names programs of the title that run beside the game and do not keep the session: when no other program of the title runs any more, the session ends, and they end with it. They also get a smaller share of the JIT pool ([pseudo-processes.md](pseudo-processes.md) sections 9.2 and 10.2). An updater or a tray program that stays after the game belongs there, and the game and its launcher do not, because the session would end under them. The installers of runtimes that games carry are helpers without an entry. A program in both lists is refused.

**The shape of the picture.** `graphics.aspectRatio` is an optional field of S8.4.7, which C-0008 section 5 lets a change add without raising `schemaVersion`. It is the shape of the monitor that the game sees: `screen` is that of the device's screen, and with another one the picture is as large as fits, with black beside it ([display-driver.md](display-driver.md) section 3). A reviewed entry may set it for a game that was tested in that shape, and the player's value goes before it, `screen` included.

**The layout name.** `touchLayout` (C-0008 section 2, [input.md](input.md) section 10) names a layout that the app ships, and `standard` is the only one. The schema and the reader check the form of the name, which is a slug's, and not the list. A newer app's entry may name a layout that this build lacks, and input.md section 10 has that name show the standard layout, with a warning in the log, instead of rejecting the entry. A value of another form or another type is rejected as any invalid value is. The dotnet job holds the repository's own entries to the list (`CompatDatabaseTests.EveryFileInCompatTitlesLoads`), so that the fallback does not hide a typo in a reviewed entry.

**Control presets.** `controlPresets` (C-0008 sections 2 and 7) names, for each of the two kinds, the preset that a title uses and whether a touch on the picture is the mouse ([control-presets.md](control-presets.md)). It takes the place of `touchLayout`, `play.display` and `play.touch`, which an app with control presets does not read. A name that no preset has counts as not set, so the schema and the reader check its form alone.

**The allow-lists.** The `environment` list started empty, as the brief asks, and is empty still, so `environment` holds only `{}` for now. The `translator` list holds six options. Three are the memory-ordering options of S6.6.2, the lever that the research names for the translator's speed ([x86_to_arm_translation.md](../research/x86_to_arm_translation.md) KQ2): `TSOEnabled`, which FEX turns on by default, and `VectorTSOEnabled` and `MemcpySetTSOEnabled`, which it leaves off. Each takes `"0"` or `"1"` and no other word. FEX reads a boolean option with `strtoull` in base 0, so `true` would read as 0, `0x1` as 1 and any other non-zero number as on; the schema's `enum` and `TranslatorOptions` keep a title's entry from meaning one thing to the reviewer and another to FEX. The session turns each option into the variable that FEX reads, `FEX_` and the key in capitals, such as `FEX_TSOENABLED` ([session-flow.md](session-flow.md) section 4), and the option's value wins over a variable of the same name.

S8.4.3 added three more, from FEX's own table of options at the pinned revision (`FEXCore/Source/Interface/Config/Config.json.in`), each for one kind of trouble that a title can show:

| Option | FEX's default | When an entry sets it |
|---|---|---|
| `HalfBarrierTSOEnabled` | 1 | `"0"` for a title that breaks because an access that FEX rewrote for an unaligned address is no longer atomic. It is slower |
| `Multiblock` | 1 | `"0"` for a title that stutters when new code runs: each compilation is shorter, and the code that it makes slower |
| `X87ReducedPrecision` | 0 | `"1"` for an old title that spends its time in x87 code. The unit then computes with doubles, which is faster and less exact, so rendering must be checked. A title that repairs memory faults in a handler and goes on can then lose the x87 values that it held, and computes with older ones (S7.0.4) |

These options are not on the list, and each is a choice that recelilious may reverse: `MaxInst` and `SMCChecks`, which are further compatibility knobs that no title has asked for yet; `VolatileMetadata`, which the module for Windows programs does not read at the pin; `HostFeatures`, which can make the translator fault; and `MaxCodeBufferSize`, which the JIT pool's rules own (C-0006). FEX has two caches of translated code on disk, and both are off. The one of whole images (`EnableCodeCachingWIP`) is not keyed by the option set (`ConfigId` is fixed at 0 in the fork's source), so a stage that turns it on must key it, which is a fork change. The one of single blocks (`DiskCache`, [runtime-ios.md](runtime-ios.md) section 4.7) is keyed by every option that changes the generated code. A stage that needs another entry adds it to the schema's `properties` and to `TranslatorOptions` or `CompatLists` in one change (C-0008 section 5). The environment allow-list never holds `SteamAppId`, `SteamGameId`, `SteamAppPath` or any other variable that `steam_api` or a DRM wrapper reads; a test rejects any name that starts with `Steam` in any letter case, because Windows reads environment names that way. It holds no variable that the session sets itself either, which are `LANG`, `LC_ALL`, `WINEDLLOVERRIDES`, DXMT's `DXMT_CONFIG` and cache variables and every `FEX_` variable, so that a title's environment cannot override the session's own values. Translator values are strings, like those of the environment, and each option narrows its value in the schema.

**The fixed list of runtimes** names the Microsoft Visual C++ v14 redistributable for both architectures, the example that C-0008 section 2 gives. Runtimes are not provisioned yet (plan section 7.5); a later stage adds the identifiers it needs.

**No `$id`.** The schema is used from the repository only, and the compatibility check loads it by its path, so it names no URI of its own.

### 2.1 Target devices

`$defs/targetDevices` lists the model identifiers of the devices of C-0001 section 2, whose reports count for the rating (C-0008 section 3). A test reads this table and compares it with the schema.

| Device | Model identifiers |
|---|---|
| iPhone 17 Pro | `iPhone18,1` |
| iPhone 17 Pro Max | `iPhone18,2` |
| iPhone 18 Pro | `iPhone19,2` |
| iPhone 18 Pro Max | `iPhone19,3`, `iPhone19,7` |

The research named `iPhone18,1` and `iPhone18,2`. This stage confirmed all five identifiers on 2026-10-31 against the firmware listings of ipsw.me, and the iPhone 18 Pro's also against EveryMac and AppleDB (section 11). The iPhone 18 Pro Max has two: ipsw.me names `iPhone19,3` "iPhone 18 Pro Max (US)" and `iPhone19,7` "iPhone 18 Pro Max". No identifier is missing.

### 2.2 The rating

`rating` is computed from the reports, not edited by hand (C-0008 section 3). The compatibility check computes it and rejects a file whose `rating` differs; a file without `rating` has the schema's default, `untested`.

1. **The reports that count.** A report counts when its `paneportVersion` is a release tag and its `device` is a target device (section 2.1). A release tag is `v` and a Semantic Version, as the schema's pattern has it (C-0009 section 6), and a pre-release such as `v0.1.0-rc.1` is one too. A numeric identifier of a pre-release with a leading zero, as in `v1.0.0-01`, which the pattern lets through, makes no Semantic Version (its item 9), so such a report does not count either. A report that names a commit hash never counts, so an entry whose reports all come from builds of a branch stays `untested`.
2. **The highest release.** Of the reports that count, those of the highest release count, by the precedence of Semantic Versioning 2.0.0, its section 11: `v0.10.0` is higher than `v0.9.0`, a pre-release is lower than its release, and `v0.5.0-beta.10` is higher than `v0.5.0-beta.2`. Two tags of equal precedence are the same release.
3. **Ties.** What a device says on that release is its latest report for it: the one with the latest `date`, and of two on one date the later in `reports`, where a new report is added at the end. The target devices disagree when what they say differs, and the lower rating then wins. Otherwise the latest report wins, and its rating is the one they all say.

So the rating is the lowest of what the target devices say on the highest release, in the order `broken`, `boots`, `runs`, `playable` and `perfect`, and `untested` when no report counts. C-0008 section 3 does not say how the reports of one device combine. This design takes the latest, so a retest on a device replaces its earlier result for the release, as rule 3 lets the latest report win where the devices agree; recelilious accepted this reading on 2026-11-26, in the review of M8.3.

A device here is one of the four target devices of C-0001 section 2, which C-0008 section 3 counts. A report's `device` is a model identifier (C-0008 section 4), and the compatibility check names its device through the table of section 2.1, which it holds as a map: the reports of `iPhone19,3` and `iPhone19,7` are those of one device, the iPhone 18 Pro Max, and that device's latest report on the release is what it says. Its self-test compares the map with the table and with `$defs/targetDevices`.

## 3. Layers

Both layers use the fields and types of the schema. Each has rules of its own, which `TitleEntryJson` applies by `CompatLayer`.

| Rule | Bundled entry | Device entry |
|---|---|---|
| Follows the schema | Yes, as a reviewed file | Its fields, types and value rules, but not what the schema requires of a reviewed file, such as `name`; the schema itself is for `compat/titles/` |
| `name` | Required | Optional; Steam's app information or the import names the title, and the app's texts the check program ([session-flow.md](session-flow.md) section 2.4) |
| `executable` for a local title | Required, because `exeSha256` hashes the program it names | Optional; the bundled entry may name the program |
| `launch` | Allowed where the device cannot change the path (section 5) | Never: the launch path follows from `drm` |
| `rating`, `reports` | Allowed | Never: only reviewed entries hold them |
| `withoutSteam` | Never: only the user chooses it | A Steam title only (section 3) |
| `drm.ceg` | `yes`, `no` or `unknown` | `unknown`; a local title may hold `no`, which an earlier version stored as the user's declaration |
| A local title's Steam marker | Rejected: `steamApi` or `steamStub` true, or `ceg` `yes` (C-0008 section 5) | Allowed: it is the computed classification, which says what was found; the launch is refused only for a `steamApi` of true that no reviewed value of a reviewed build overrides (sections 4 and 5) |

**What the device layer's `ceg` may be.** The device layer holds the classification computed under C-0007 section 5 and the user's overrides (C-0008 section 1). CEG cannot be detected by reading files, so the classifier records `unknown`. An earlier version let the user declare that the main program of a local title has no CEG, and the device layer then holds `no` (decided on 2026-12-04; C-0007 1.3 and C-0008 1.2). Since C-0008 1.11 the user overrides no `drm` value: the declaration stays readable and changes nothing, because the launch rule of a local title does not ask for `ceg` (section 5). A device entry of a Steam title never holds `no`, and no device entry holds `yes`.

**Who writes `drm`.** A file cannot tell a computed value from an override, so the code that saves device entries writes computed values only: `GameImporter` those of a local title, and `SteamTitleClassifier` those and the `architecture` of a Steam title. When a Steam title's folder cannot be listed, the classifier removes them. A change of a Steam title's program removes them too (below), and the next scan writes them anew. The user's overrides are the other fields.

**The start without Steam.** `withoutSteam` is the user's choice to start a Steam title on the Direct path although its classification sends it to the Dock path, because of the Steam API, SteamStub or CEG (C-0007 section 5, C-0008 section 5; [start-without-steam.md](start-without-steam.md)).

- **Who writes it.** `CompatDatabase.ChooseWithoutSteamAsync` alone. It keeps every other member of the entry, makes the entry of a Steam title that has none yet, and makes none to take a choice back. It writes nothing over a file that this build cannot read, and returns false. A local title cannot choose it.
- **Only `true` is written.** A build from before the field rejects a whole device entry that has it (section 6), so taking the choice back removes the member. A `false` that a file holds reads as not chosen, and the next save leaves it out. For a local title and in a reviewed entry the member is refused whatever its value.
- **It stays.** Every other writer of a device entry changes the entry as it finds it: the scan, after an update too, the settings and presets of the title, the note of its prefix, and "Use the defaults for all", which takes away settings of how a title runs and not this choice. Removing a Steam title leaves its entry, and so the choice.
- **What it changes.** `EffectiveTitleSettings.WithoutSteam` says that it is on, for a Steam title only. It sets neither `drm` nor `launch`: whether a start may use it is decided at that start.

**The program that the player chose.** In the device layer of a Steam title, `executable` is the program that the user chose (C-0008 sections 2 and 5), with `path` alone.

- **Who writes it.** `CompatDatabase.ChooseProgramAsync`, which removes `drm` and `architecture` with a change, because they describe the program before it. Choosing the program of the bundled entry, or, without one, the one that Steam names, takes the choice back and removes `executable`. It writes nothing over a file that this build cannot read, and returns false.
- **A file that is gone.** A scan that finds the chosen file missing from a folder that is there removes `executable`, `drm` and `architecture`, and reads the title's own program, as C-0008 section 5 says.
- **A program that is reviewed later.** A newer version of the app can bring an entry that names the very program that the player chose. The title then starts it as it was reviewed, with the arguments and the folder of the entry.
- **It stays** otherwise, as `withoutSteam` does.

**An uncertain marker is recorded as true.** C-0008 section 2 gives `steamApi` and `steamStub` only the values true and false, and a missing member means that the title is not classified yet. C-0007 section 5 sends a Steam title whose classification is uncertain to the Dock path. So its classifier records true for a marker that it cannot rule out, such as a SteamStub signal on a main program it cannot parse (M6.5) or the Steam API in a program file it cannot read (M7.2). The title then takes the Dock path, and once classified it is not Unclassified again, except when its folder cannot be listed or its program changes (above and section 5). For a local title on the device, `steamApi` and `steamStub` say only what was found (C-0008 section 2). The classifier's own result can still tell a marker it found from one it could not rule out, for the reasons the UI shows; the device file holds true for both. Recording that difference in the file would need a new value and a change to C-0008.

**The user's defaults** are a third layer (C-0008 1.4): one set of settings that the user chooses for all titles. `UserDefaults` holds the fields that the table of C-0008 section 1 allows it, and each is null until the user sets it: `runtimes`, `jitPoolMiB`, `translator`, `prefix`, `graphics`, `touchLayout`, `controlPresets` and `play`.

- **File.** `defaults.json` in the settings folder, beside `settings.json`. It has `schemaVersion` and those fields, with the names and value rules of a title file. `UserDefaultsJson` reads and writes it through the same scan, mapper and rules, and refuses every other field. `IUserDefaultsStore` is the interface, and `FileUserDefaultsStore` the store.
- **Writing.** A temporary file takes the file's place in one step.
- **A file that cannot be read** counts as nothing set. Where its content is at fault, a newer schema version included, it moves to `defaults-unreadable.json` and an empty file takes its place. Where the system cannot read it, it stays, and a change fails. The log names only the kind of the failure.
- **Older values.** While the file does not exist, the language, the touch mode and the heat preset come from `settings.json`, each only where it differs from the app's default (`en-US`, `direct`, `balanced`). A value that nobody touched must give way to a reviewed one.

## 4. Precedence and merging

`CompatPrecedence.Merge` gives the effective settings from the schema defaults and three layers, a later one winning (C-0008 section 1). It takes layers that passed their checks. For a Steam title `CompatDatabase` hands it one more layer, what Steam said of the installed build ("Steam's facts" below), which holds no settings but a value of `ceg` and a program.

| Fields | Order |
|---|---|
| `runtimes`, `jitPoolMiB`, `translator`, `prefix` | The user's defaults, the bundled entry, the device layer |
| `graphics`, `touchLayout`, `controlPresets`, `play` | The bundled entry, the user's defaults, the device layer |
| Every other field | The bundled entry, the device layer |

The table below says how the layers join.

**A title keeps its prefix** (C-0008 section 5). Its saves lie in the prefix in which it ran. `GameSessionController` writes `prefix` into the device layer at the title's first start, where the device entry has none, and the device layer then wins over every other layer. A Steam title without a device entry gets one. A file that this build cannot read stays as it is. A failed write is logged, and the app's next start makes up for it (below).

**A program that was removed** finds its saves again when it comes back. Removing it deletes its entry. Before that, `last-used.json` takes the prefix in which it ran ([native-pages.md](native-pages.md) section 7), and the next import of the same title puts it into the new entry. Where the entry says nothing of it, as a damaged one, the title's own prefix folder means `isolated`, and a title that may have run gets `shared`. A player who removes the program with its Windows files leaves neither a time nor a note ([native-pages.md](native-pages.md) section 11), so it then comes back as one that was never here. The same holds where its own Windows files went in a removal that stopped before the program had gone, and the program is removed afterwards.

**Titles played before that note existed** get it without a start, from `PlayedPrefixNotes`, which looks at them on a worker thread at each start of the app.

- **The first pass** looks at every title with a device entry, and at every title of which the times of use hold a start (`ILastUsedStore`). Those times began later than the games did, but each title that was ever started has an entry: an added one from its import, a Steam one from the classifier. Once no note is missing, the app setting `prefixesNoted` says that this pass is done.
- **Later passes** look only at titles of which a start is known, so a title that came since follows the user's default until its first start. They find what the first start of a title could not write. Where the file of the times cannot be read, every title with an entry counts again.
- **What the note says.** `isolated` where the title's own prefix folder is there, because it ran in it. Without that folder, `shared` for a title of which a start is known, and for any other the reviewed value, else `shared`. It is never the user's default. So a title that had an entry before this version and was never started stays in `shared` too, until the user changes it on its page.
- **What stays.** Every other field, a value that is noted already, and a file that this build cannot read. A Steam title without an entry gets one.
- **Who waits.** The page of the defaults waits for the notes, or writes them, before it stores a change of the default `prefix`, and stores none while a note or that app setting cannot be written. A title's advanced page waits for them before it shows its rows. The log names their number and the type of a failure, and no title.

| Field | How the layers merge |
|---|---|
| Scalars: `name`, `architecture`, `memoryEstimateMiB`, `jitPoolMiB`, `prefix`, `touchLayout` | The last layer in the field's order that has a value, else the schema default or none |
| `executable` | Replaced as a whole: a device `executable` replaces the reviewed program together with its working directory and arguments, because they belong to the program they were set for. Two cases keep them. A Steam title's entry that names the very reviewed program and sets neither is that program as it was reviewed. And an imported title's entry names its program and sets neither, and while its hashes are all among the reviewed ones the program is the reviewed one, wherever it lies. The reviewed arguments then apply, and so does the working directory, moved to where it lies on the device when the user imported the folder around the reviewed install folder or one inside it. The import stores no copy, so a later correction of the reviewed entry reaches titles that are already imported. The effective arguments are never null. |
| `graphics`, `play` | Member by member, so that a user's render scale keeps the reviewed frame-rate cap. `heatPreset` is the user's choice and comes from the user's defaults and the device layer. |
| `play.locale` | Where no layer names one, the merge leaves it unset, and the app takes the automatic language (below). |
| `controlPresets` | Member by member, also inside each kind. Until a layer sets one, `kind` is `gamepad`, and `touchMouse` is false for `gamepad` and true for `keyboardMouse`. Of `preset`, the merge keeps every layer's name, the highest first and each once, so that the next one applies when a preset is missing or damaged (C-0008 section 7). |
| `helperPolicy` | Member by member; both members are lists |
| `translator`, `environment` | Key by key: a later layer's keys replace an earlier one's, and the others stay. A key cannot be removed, only given another allowed value. The allow-lists are enforced where an entry is read or written, not in the merge. |
| Lists: `graphicsApi`, `runtimes`, `blockedExecutables`, `helperExecutables` | Replaced as a whole. An empty list in the device layer replaces the bundled list; a list left out keeps it. `arguments` go with their `executable`. |
| `drm` | Member by member, with the bundled entry first: exception 1 (below) |
| `launch` | Never merged. `LaunchRule` derives it from the merged `drm`, and without a program to start the Direct path is closed (section 5). |
| `rating`, `reports` | The bundled entry's only, else `untested` and none |
| `withoutSteam` | The device layer's alone, and only for a Steam title (section 3) |

The model keeps a list that a file leaves out apart from an empty one, so that this distinction survives reading and writing.

**The automatic language** (S8.6.7). Old programs read their texts by the code page of the language, so one that runs well on a PC in the player's language shows broken letters in another. So where no layer names a `play.locale`, the language is the phone's first one where the app offers it, and `en-US` otherwise. `LocaleOption.ForPhone` maps the phone's tag: for Chinese the script goes before the region (`zh-Hans-HK` is `zh-CN`, `zh-HK` is `zh-TW`), and Cantonese is read the same way; of the kinds of English only `en-GB` stands for itself, and every other is `en-US`, as before S8.6.7: they share one code page, so another region would gain nothing; and every other language takes the one region that the app offers of it, such as `pt-BR` for `pt-PT`. `CompatDatabase.AutomaticLocale` holds the result for the whole app, from the tag that the iPhone's composition root gives the database; the desktop head gives none. The session of a title, the language of a new download ([library-and-downloads.md](library-and-downloads.md) section 4) and the two settings pages take it. The merge does not fill it in, so that "nothing named" stays apart from a choice. The Dock's tries and the developer console's programs do not take it, because their results are compared.

**Exception 1.** "A `drm` value set in the bundled entry wins over a computed one while the device runs the reviewed program (but a reviewed `ceg` of `no` never wins over the file flag `CustomExecutable` of an installed manifest)." Each member counts as a value of its own. A reviewed entry can set `ceg` by hand while the classifier computes `steamApi`, `steamStub` and `steamAppIdFile`, which is how the entries of S6.6.5 and S7.0.3 work.

**The reviewed program.** The reviewed values describe the program that was reviewed, so they count only while the device runs that program. recelilious chose this on 2026-11-01 and accepted it the same day as C-0008 1.1 (section 1) and C-0007 1.1 (section 5); version 1.0 let a reviewed value always win. The device runs the reviewed program when:

- for a Steam title, the device layer names no `executable.path` other than the bundled entry's. Another path, the same path in another letter case, or any path where the bundled entry names none, is another program: a reviewed entry that names no program has reviewed none in particular. Other arguments or another working directory for the same path are not another program.
- for a local title, the device layer has an entry whose `exeSha256` values are all among the bundled entry's, whatever path that entry names. The hashes are what the entry reviewed, one per build (C-0008 section 2), so a reviewed build moved to another folder keeps the reviewed classification, and a build that the entry does not list does not. Without a device entry nothing shows which build the device runs. The rule trusts the device entry's hash, so the code that writes it hashes the program that the device runs (M6.5).

Otherwise only the computed classification counts, whatever the reviewed entry says, by the launch rule of section 5. For a Steam title that includes what Steam's facts say of `ceg`, so a program that the player chose takes the Direct path where nothing is found; before a scan has read it, the title is Unclassified or on the Dock path. A reviewed value that names a protection stops counting in the same way, and then only Steam's facts and the scan can name it. No entry holds such a value yet. Whether it should count for every program of the title is a question for the next change of C-0008, before the first such entry is written. `EffectiveTitleSettings.ReviewedClassification` says which case applies: `Used`, `OtherProgram`, `UnreviewedBuild`, or `None` when no bundled entry sets a `drm` member, so that a title's page can say why the title is not Direct. Without this rule, a device `executable` such as a launcher whose computed `steamStub` is true, or an unreviewed build of a local title, took the reviewed `drm` along and could take the Direct path. Besides `drm`, the reviewed arguments and working directory of a local title follow this rule: an unreviewed build does not get them (section 3). The other reviewed settings still apply (section 10).

**What a reviewed value hides.** A Steam title is judged by its path, so a reviewed value also covers whatever program an update puts at that path. After an update that adds the Steam API or SteamStub, a reviewed `steamApi` or `steamStub` of false still wins over the computed true, and the title keeps the Direct path; an entry that sets only `ceg` lets the computed members count, and the title moves to the Dock path. This follows C-0008 section 1, which judges a Steam title by its path: the merge cannot tell an updated program from the reviewed one. A reviewed Steam entry therefore sets only `ceg`, unless it has a reason to set another member, such as a marker that the classifier misreads, and its review records that reason. What the app says before a start without Steam looks past it: the player hears of a sign that the scan stored, whatever a reviewed false says ([steam-classification.md](steam-classification.md) section 8). A local title is judged by its hashes, so an update that changes its program is an unreviewed build. A reviewed `steamApi` of false counts for it also when a library of the Steam API lies beside the reviewed program, which was reviewed without one.

**Steam's facts.** `CompatDatabase` reads `facts.json` beside the installed manifests of a Steam title ([library-and-downloads.md](library-and-downloads.md) section 6) and works two values out of it ([start-without-steam.md](start-without-steam.md) sections 3 and 4). Neither is written into the device entry, whose rules allow a Steam title no `ceg` but `unknown`, and where a program counts as another one than the reviewed one. A file that is missing, damaged or of other manifests gives neither.

| Value | Where it counts |
|---|---|
| `ceg` `yes`, `no` or `unknown` | After a reviewed `ceg`, `unknown` included, while the device runs the reviewed program. One exception: the flag `CustomExecutable` of a file in an installed manifest gives `yes` whatever the entry says (C-0008 section 1), and a key does not |
| The one program that the launch options leave, with its folder | Only for a title without a bundled entry. A bundled entry that names no program leaves the title without one |

**Exception 2.** "The device layer can never turn `launch` into `direct` for a title whose `drm` requires the Dock path." The structure enforces it:

- the device layer never holds `launch`, and the merge never reads it;
- the bundled entry's `drm` members win over the device layer's, and where the device runs another program none of them counts, `ceg` `no` included;
- from the device layer's `ceg` the merge takes only `unknown`, or `no` for a local title, even from an entry that skipped its checks, and a reviewed `ceg` wins over both.

The Direct path of a Steam title needs `ceg` `no`, which a reviewed entry gives, or Steam's facts where no reviewed value stands. A title whose reviewed classification blocks the Direct path keeps it blocked for the reviewed program, whatever the device computes.

**A title with no bundled entry** runs without that layer and shows as `untested`; its launch decision is Unclassified until the classifier runs (C-0008 section 1).

## 5. The launch rule

C-0008 section 5: "`launch` is `direct` only when `steamApi` and `steamStub` are false and `ceg` is `no`; otherwise it is `dock`." That holds for every Steam title and every file in `compat/titles/`. On the device a local title takes the Direct path unless `steamApi` is true. `LaunchRule.Decide` applies the rule to the effective classification:

| Effective `drm` | Steam title | Local title |
|---|---|---|
| `steamApi` true | Dock | Refused |
| Otherwise, `steamStub` true, or `ceg` `yes` or `unknown` | Dock | Direct |
| Otherwise, `steamApi` or `steamStub` missing | Unclassified | Unclassified |
| `steamApi` and `steamStub` false, `ceg` `no` | Direct | Direct |
| `steamApi` and `steamStub` false, `ceg` missing | Dock | Direct |

Unclassified means that the classifier has not run yet, or, for a Steam title, that its folder could not be listed at the last scan. A classified title is Direct, Dock or Refused (a Steam title returns to Unclassified only when its folder cannot be listed or its program changes). For a Steam title a missing `ceg` counts as unknown, because the device's classification can never find it. `steamAppIdFile` is recorded only and decides nothing. `LaunchDecision` has its own `Refused` value, because a local title can take no other path; `Title` and `LaunchPath` of the shell stay as M0.3 made them; M6.5 added `Title.Refused`, and the title's page names the values that refuse it.

**A program to start.** The Direct path starts "the program named in the compatibility entry" (C-0007 section 5), so `CompatPrecedence.Merge` gives the Dock path, or a refusal for a local title, where no layer names an `executable`, even when the classification allows the Direct path. `ReviewedClassification` can still be `Used` then, and a title's page tells this case by the missing `Executable`. For a Steam title, the program of the Direct path is the bundled entry's, or, without a bundled entry, the one that Steam's facts give; the program that the player chose wins over both (section 3), and it is another program than the reviewed one unless it has the reviewed path (section 4). A reviewed local entry always names its program (section 3).

**A stated `launch`.** A reviewed entry may state `launch` where the device's classification cannot change the path. `direct` needs `steamApi` and `steamStub` false and `ceg` `no` in the entry itself, and an `executable`. `dock` is what C-0008 section 5 derives from any other `drm`, including none at all, and an entry may state it, except one whose `drm` sets `ceg` to `no` and neither `steamApi` nor `steamStub` to true: the device could fill in the other members with false and make the path Direct, so the rule is narrower here, on purpose, than the literal text of C-0008 section 5, which derives `dock` from such a `drm` too. Where the entry states `ceg`, a stated `dock` holds once the title is classified; before that, the decision is Unclassified. A Steam entry that states `dock`, names a program and sets neither `ceg` nor a marker to true is not held to it: Steam's facts can give `ceg` `no` (section 4), and a stated `launch` is never merged. A local title never states `dock`.

**A local title's markers.** A reviewed local entry is rejected when its `drm` shows a Steam marker: `steamApi` or `steamStub` true, or `ceg` `yes`, CEG being Steam's own DRM. `steamAppIdFile` is not a marker for the rule, which names only the other three. On the device, such values are the classification of an imported folder, and only a `steamApi` of true refuses the launch, unless the reviewed entry of a reviewed build sets that member (section 4).

## 6. Reading and writing

`TitleEntryJson.Read` takes a file's bytes and its layer, and the identity its name gives. A file that breaks a rule is rejected as a whole: none of its values are used.

| Step | Rejects |
|---|---|
| Size | More than 1 MiB (`Json`) |
| Encoding | Bytes that are not UTF-8 (`Json`); a UTF-8 byte-order mark is skipped |
| Syntax | Anything but one JSON object, comments and trailing commas (`Json`) |
| Strict scan | `null`, which no field takes (`Type`); a field that appears twice in one object (`DuplicateField`); a field the schema does not define, in any letter case (`UnknownField`); an entry of `translator` or `environment` that is not a string (`Type`); a name or string that escapes half of a surrogate pair without the other, such as `"\ud800"`, which is valid JSON but no text (`Json`, at `$`, because the name may be the part that cannot be decoded) |
| Schema version | A newer one (`NewerSchemaVersion`), reported alone unless the version itself appears twice; missing, or not 1 (`MissingField`, `InvalidValue`) |
| Types | A value of the wrong type, including an integer with a fraction or an exponent (`Type`) |
| Values | Required fields, names on their lists in their exact letter case, ranges, patterns, duplicate items (`MissingField`, `InvalidValue`), allow-lists (`NotAllowed`) |
| Rules | The identity (`Identity`), the launch rule (`Launch`), the device layer's rules (`DeviceLayer`) |
| File name | An `id` that does not match the name (`Identity`) |

**Unknown fields** are rejected in both layers. In a reviewed file an unknown field is most often a misspelled one, which would otherwise be ignored without a word. The device layer is written by the app itself. Adding an optional field does not raise `schemaVersion` (C-0008 section 5), so a build can meet a device file that a newer build wrote, after recelilious installs an older build. That file is rejected, and the title's settings are then the defaults and the bundled entry, but the title does not go on as before. An imported title is no longer in the library: adding the same copy again is refused as already there when its program is the one of a reviewed entry, and otherwise makes a second copy. A Steam title with a reviewed classification starts with it, and one without stays unclassified and cannot start, because nothing is stored into a file that cannot be read. The file stays as it is, so the newer build finds it again, with one exception: the check program that the app brings, whose entry the app makes again (section 7). A build never carries values that it cannot check against its own rules. The one value that this leaves open is the name in `touchLayout`: a name of the right form that the build does not ship shows the standard layout (section 2).

**A newer `schemaVersion`** may add or rename fields, so the reader reports only the version, before any other check. The file is rejected and left in place, as above, but for the check program (section 7). The bundled snapshot comes from the same commit as the app, so only the device layer can meet one.

**An older `schemaVersion`** does not exist yet. The change that raises the version also brings the migration of device files and its tests.

**Problems** name the field as a JSON path, such as `$.reports[0].date`, the rule, and what the rule asks for, never the value: a rejected value may be a local path or other personal data, and problems reach logs (C-0010 section 2). A field name that is not a plain name shows as `<name not shown>`, as the personal-data scanner prints such names (repository-checks.md section 3). A path from the serializer shows its plain names and indices up to the first other segment, and `<name not shown>` in place of the rest, because the end of a name that the serializer puts in brackets cannot be told for sure. Only known names reach the serializer, so this only guards.

**Names and integers.** The document classes keep the names of enumerations as strings and integers as 64-bit numbers, and the reader matches names ordinally and checks ranges itself, because the serializer's own enumeration handling ignores letter case and takes numbers.

**Text.** A string that the app passes on as text, such as `name`, a path, an argument, a value of `translator` or `environment`, or a report's `notes`, has no surrogate without its pair (`InvalidValue`). The writer would replace such a surrogate with U+FFFD, so the file would hold another value than the one checked. A file that is read never holds one, because the scan rejects its escape, so only an entry made in code can break this rule.

**Writing.** `TitleEntryJson.Write` checks the entry against its layer's rules and throws `ArgumentException` naming the first problem. It writes the schema's field order, two-space indents and LF line endings on every platform (C-0002 section 7), leaves out the fields the entry does not set and a `withoutSteam` of false (section 3), writes map keys in ordinal order and ends with a line break. Reading a valid file, writing it and reading it again keeps every value.

## 7. Storage

**Bundled snapshot.** `BundledSnapshot` reads `compat/titles/` in the app bundle, where the build copies `compat/` (C-0009 section 4). It never writes. `LoadAllAsync` reads every file, such as for matching an imported program by its hash (M6.5).

**Device layer.** `DeviceLayerStore` keeps one file per title in `Library/Application Support/Paneport/compat/`, named `steam-<appid>.json` or `local-<slug>.json` like the repository's files (C-0008 section 1).

- **Atomic replace.** A save writes the file's bytes to `<name>.tmp` in the same folder, flushes them to the disk, and moves the temporary file over the old one. An app crash leaves the old file or the new one. A save that fails or is cancelled before the move leaves the old file and deletes the temporary one.
- **Power loss.** On iOS, .NET's `Flush(flushToDisk: true)` is `fsync`, not `F_FULLFSYNC`, which .NET uses only on macOS (section 11), and the folder is not synced after the move. A save made just before a power loss may therefore be lost, or leave a file that the reader rejects, after which the title falls back as section 6 describes and is classified again.
- **Errors.** A file or folder that cannot be read, written or deleted throws `IOException` or `UnauthorizedAccessException`, as the file system reports it. Their messages can hold a local path, so callers log only the exception's type (app-shell.md section 3).
- **One operation at a time.** The store runs its operations one by one, so two saves never share the temporary file and a load waits for a pending save. One store serves a folder.
- **Update.** `UpdateAsync` loads, changes and saves one entry while the store holds its lock, so that two callers cannot lose each other's change. The change gets no entry for a missing or rejected file, and may then save nothing; `GameImporter` leaves a rejected file as it is and asks the user to import the game again. The one exception is the check program, which nobody imports and which nothing else would bring back: `PlaceGameCheckAsync` logs a warning and replaces the file with a new entry, so what was set for that title is lost ([session-flow.md](session-flow.md) section 2.4).
- **Rejected files** stay until a save replaces them. Deleting a title deletes its file.
- **Backup.** The folder is backed up (C-0004 section 4), so the store sets no exclusion.
- **Folder listing.** `LoadAllAsync` reads every `*.json` file in ordinal order of the names, and rejects a name that is not a title identity, matching the extension in any letter case so that Windows reports names that iOS, whose file system is case-sensitive, would not find. Other files, such as a leftover temporary file, are ignored.

**Heads.** Each app head creates the database over its own folders, and hands it an `InstalledSteamFactsSource` over its library folders.

| Head | Bundled snapshot | Device layer |
|---|---|---|
| iOS (M6.5) | `compat/titles` in the app bundle, with the build step that copies `compat/` | `Library/Application Support/Paneport/compat/` in the container |
| Desktop | `compat/titles` next to the program: the project copies `compat/**/*.json` into its output | `Paneport.Desktop/compat` in the user's local application data |

`LocalFolders` in Paneport.Desktop names the desktop folders. Since M6.5 the iOS head opens the database and hands it to the shell in `AppServices.Games` ([session-flow.md](session-flow.md) section 11). The desktop head opens none: its Library keeps the sample titles, and M7.1 adds the database there when its pages need it.

## 8. Rules the code enforces, with their tests

Every rule of C-0008 sections 1 and 5 that the loader enforces, and the tests in `tests/Paneport.Core.Tests/Compat/` that cover it.

| Rule | Tests |
|---|---|
| Effective settings: the three layers in each field's order (section 1) | `UserDefaultsPrecedenceTests`; `FileUserDefaultsStoreTests`; `CompatPrecedenceTests`: `TitleWithNoEntryRunsWithTheSchemaDefaultsAndShowsUntested`, `BundledEntryOverridesTheDefaults`, `DeviceLayerOverridesTheBundledEntry`; `CompatDatabaseTests.LoadsBothLayersAndMergesThem` |
| A title that was started keeps its prefix, whatever changes in the user's defaults or in the reviewed entry, also when it is removed and comes back (section 5) | `PlayedPrefixNotesTests`; `RemovedProgramTests`; `GameSessionControllerTests`: `AFirstStartNotesThePrefixInTheDeviceLayer`, `ADefaultChangedAfterAStartDoesNotMoveTheTitle`, `ASteamTitleWithoutADeviceEntryGetsOneThatNotesItsPrefix` |
| Exception 1: a bundled `drm` value wins over a computed one, while the device runs the reviewed program | `CompatPrecedenceTests`: `DrmValueOfTheBundledEntryWinsOverTheComputedOne`, `ReviewedCegAndComputedMembersTogetherGiveTheDirectPath`, `ReviewedSteamProgramNeedsNoDeviceEntry`, `ReviewedDrmCoversOnlyTheReviewedProgram`, `ReviewedDrmCoversOnlyTheReviewedBuildsOfALocalTitle`, `LocalDeviceEntryThatListsNoBuildRunsNoReviewedBuild`, `AnotherProgramWithoutAComputedClassificationWaitsForTheClassifier`, `OnlyDrmDependsOnTheReviewedProgram`; the fixtures `empty-hash-list.json` of both layers |
| Exception 2: the device layer never turns the launch path into Direct | `CompatPrecedenceTests`: `DeviceLayerCannotTurnTheLaunchPathIntoDirect`, `ReviewedBlockersKeepTheDirectPathClosedForAnotherProgram`; `SteamFactsLayerTests.AnotherProgramThanTheReviewedOneTakesNothingOfTheReview`; the device fixtures `launch.json`, `ceg-no.json`, `ceg-yes.json` |
| A `ceg` of `no` that an older version stored is read for a local title only, and changes nothing (section 3) | `CompatPrecedenceTests.UserCegDeclarationCountsOnlyForALocalTitle`; `GameImporterTests.AStoredDeclarationOfAnOlderVersionIsReadAndMakesNoDifference` |
| The Direct path starts the program that an entry names (C-0007 section 5) | `CompatPrecedenceTests.DirectPathNeedsAProgramToStart`; the fixture `direct-without-executable.json` |
| A title with no entry runs with the defaults and shows as untested | `CompatPrecedenceTests.TitleWithNoEntryRunsWithTheSchemaDefaultsAndShowsUntested`, `CompatDatabaseTests.TitleWithNoEntryShowsAsUntested`, `TitleSchemaTests.DefaultsMatchWhatTheMergeGivesWithoutEntries` |
| `drm` has no default that allows a launch | `TitleSchemaTests.NothingThatAllowsALaunchHasADefault` |
| File names: `steam-<appid>.json`, `local-<slug>.json`, matching the id (section 1) | `DeviceLayerStoreTests`: `EachTitleHasOneFileNamedAfterItsId`, `FileWhoseIdIsAnotherTitlesIsRejected`, `LoadAllReadsTitleFilesAndRejectsOtherNames`; `TitleEntryJsonTests.FileOfAnotherTitleIsRejected` |
| The slug pattern (section 1) | The fixture `bad-slug.json`; `TitleIdTests` |
| Launch follows the classification, for Steam and local titles (section 5) | `LaunchRuleTests`; `TitleEntryJsonTests.EntryStatesDockWhereTheDeviceCannotMakeItDirect`; the fixtures `direct-without-ceg.json`, `dock-without-blocker.json`, `local-dock.json`, `launch-unclassified.json` |
| A local title shows no Steam marker (section 5) | The fixtures `local-steam-api.json`, `local-steam-stub.json`, `local-ceg-yes.json`; `LaunchRuleTests.ClassificationDecidesThePath` for the refusal |
| The environment allow-list holds no Steam variable (section 5) | `TitleSchemaTests.EnvironmentAllowListHoldsNoSteamVariable`, `ListsMatchTheCode`; the fixture `environment-steam-key.json` |
| Allow-list of translator options and the values that each takes (section 2) | The fixtures `translator-key.json`, `translator-key-case.json`, `translator-value.json` and `translator-not-string.json`; `TitleSchemaTests.ListsMatchTheCode` and `TranslatorOptionsMatchTheTable`; `GameSessionConfigTests.ATranslatorOptionOrValueThatTheTableDoesNotHoldIsRefused` |
| The session's own variables are never in the environment allow-list, and a translator option wins over a variable of its name (section 2) | `TitleSchemaTests.TheSessionOwnsTheVariablesThatItSetsItself`; `GameSessionConfigTests.ATranslatorOptionWinsOverAnEnvironmentVariableOfTheSameName` |
| The translator options become the variables that FEX reads, and a frame rate cap becomes DXMT's option only when it divides the screen's refresh rate (S6.6.2, S6.6.3) | `GameSessionConfigTests.TranslatorOptionsBecomeTheVariablesThatFexReads`, `ACapThatDividesTheRefreshRateIsPassedToDxmt`, `ACapThatDoesNotDivideTheRefreshRateIsLeftOut`; `GameSessionControllerTests`; the cases of `PerformanceCaseTests` |
| MetalFX becomes DXMT's switch and size only when the screen's size is known, and the player's page writes only the setting that was changed (S8.4.1) | `GameSessionConfigTests.MetalFxUpscalesToTheScreensPixels`, `MetalFxIsLeftOutWhenTheScreensSizeIsNotKnown`; `GameGraphicsViewModelTests` |
| Every `*.json` file in `compat/titles/` is checked (sections 1 and 5), and a `touchLayout` in it names a layout that the app ships | `CompatDatabaseTests.EveryFileInCompatTitlesLoads` |
| The layout field (section 2, input.md section 10): the form of the name, the default `standard`, the precedence of the layers, and the hand-over to the session and the overlay | The fixtures `touch-layout-wrong-case.json`, `touch-layout-blank.json`, `touch-layout-too-long.json`, `touch-layout-number.json` and the device `touch-layout.json`; the valid fixtures that name `standard` and a name that the app does not ship; `CompatPrecedenceTests.TouchLayoutFollowsTheSamePrecedenceAsTheOtherScalars`; `TitleSchemaTests.LayoutNameFormAgreesWithTheCode`; `GameSessionConfigTests.TheTouchLayoutOfTheEntryReachesTheConfiguration`; `GameSessionControllerTests` (the warning for a name that the app does not ship); `GameOverlayGamepadTests` (the overlay's layout) |
| `controlPresets` (sections 2 and 4): the form of the names, the id of a user's own preset in the device layer alone, each member by itself over the layers, and the defaults | `ControlPresetFieldTests`; `UserDefaultsPrecedenceTests`; `TitleSchemaTests.ControlPresetKindsAgree` and `PresetNameFormAgreesWithTheCode`; the cases `schema-preset-name-not-a-name` and `schema-preset-of-the-users-own` of the compatibility check |
| `graphics.heatPreset` appears only in the user's defaults and the device layer (C-0008 section 2) | `UserDefaultsPrecedenceTests.TheHeatPresetIsTheDevicesOverTheUsersDefault`; `CompatPrecedenceTests.TheHeatPresetIsTheDevicesAlone`; the fixtures `heat-preset.json` and `bad-heat-preset.json`; `TitleSchemaTests.HeatPresetsAgree`; the case `device-only-heat-preset` of the compatibility check |
| `withoutSteam` (sections 2 and 5): only in the device layer of a Steam title, only `true` written, kept by every writer of the entry, and no change of `drm` or `launch` (section 3) | `WithoutSteamTests`; `TitleEntryJsonTests` with the fixtures `without-steam.json`, `without-steam-false.json` and `local-without-steam.json`; `FileUserDefaultsStoreTests.AFieldThatOnlyATitleMayHaveIsRefused`; `SteamTitleClassifierTests.AScanAfterAnUpdateAndOneThatFailsKeepTheChoiceToStartWithoutSteam`; `GameSessionControllerTests.TheNoteOfAFirstStartKeepsTheChoiceToStartWithoutSteam`; `SteamTitlePageTests.ARemovalLeavesTheChoiceToStartWithoutSteam`; the case `device-only-without-steam` of the compatibility check |
| The program that the player chooses (C-0008 sections 2 and 5): a path alone, stored and taken back, taken out once its file is gone, started without arguments, and left by "Use the defaults for all" (section 3) | `CompatDatabaseTests`: `AChosenProgramIsKeptChangedAndTakenBackAndEverythingElseStays`, `TheTitlesOwnProgramAndNoProgramTakeTheChoiceBack`, `AnEntryThatCannotBeReadStaysAsItIsWhenAProgramIsChosen`; `SteamTitleClassifierTests.AChosenProgramThatIsGoneLeavesTheEntrySoThatTheTitlesOwnCounts`; `DirectLaunchRequestTests.AnotherProgramWithArgumentsOrAFolderIsRefused`; `TitleSettingsTests.TheResetLeavesTheChosenProgram`; for one that is reviewed later `CompatPrecedenceTests.AChoiceOfTheReviewedProgramIsThatProgramAsItWasReviewed` and `DirectLaunchRequestTests.AChosenProgramThatIsReviewedLaterStartsAsItWasReviewed` |
| A start without Steam (C-0007 section 5, section 5 of C-0008): offered wherever a Steam title takes the Dock path and its program is known, never for a local title, and `withoutSteam` counts only there ([steam-classification.md](steam-classification.md) sections 8 and 9) | `SteamLaunchDecisionTests.EveryCombinationFollowsTheRuleOfC0008`, with the choice as one of its values; `GameSessionControllerTests.AnAddedProgramWithASteamFileIsRefusedWhateverItsDeviceEntrySays`; `DirectLaunchRequestTests.AStartWithoutSteamMakesTheRequestOfTheDirectPath`; `SteamGuaranteeTests.AStartWithoutSteamPutsNothingInSteamsPlaceAndChangesNoFileOfTheLibrary` |
| `graphics.aspectRatio` reads and writes its four values, and the device's value goes before the user's default, which goes before the reviewed one (S8.4.7) | `TitleSchemaTests.AspectRatiosAgree`; `CompatPrecedenceTests.TheDevicesShapeGoesBeforeTheReviewedOne`; `UserDefaultsPrecedenceTests.TheLastLayerOfTheFieldsOrderWins`; the fixture `bad-aspect-ratio.json` |
| The schema implements section 2 | `TitleSchemaTests`: `SchemaDefinesTheFieldsOfC0008AndNoOthers`, `SchemaNamesTheFieldsTheCodeWrites`, `RangesMatchTheCode`, `NamePatternFindsTheSameBlankNamesAsTheCode`, and one test per list of names |
| Each field's type, range and form (sections 2 and 4) | `TitleEntryJsonTests.InvalidFixtureIsRejectedForTheRuleItBreaks`, which lists every invalid fixture with the rule it breaks |

Not enforced in the app's code: that `rating` matches the reports, and that each report's evidence record exists, which the compatibility check enforces (section 8.1); and, checked in review as C-0008 section 5 says, that `arguments` hold no switch that skips a launcher or an ownership check, that `blockedExecutables` lists no program that performs a license or DRM check, and that the data is our own, with no game material and no personal data beyond what the scanner finds. Review sees only `compat/titles/`, never a device file, and a device `executable` that keeps the reviewed path with other arguments keeps the reviewed classification (section 4). So the app takes no device `arguments` from free text without a check of its own. No code writes device `arguments` yet; M6.5 added no way to set them, and a chosen program of a Steam title holds its path alone, which `DirectLaunchRequest` checks. The stage that first does, such as M7.2, designs that check.

### 8.1 The compatibility check

`tools/CheckCompat.cs` runs in the `checks` job on every file in `compat/titles/` (C-0011 sections 1 and 4), and fails when any of them breaks a rule. It reads each file as the app's reader does (section 6), validates it against the schema with a validator of our own (plan decision D8), and then checks in code what a schema cannot state. Each problem names the file, the JSON pointer and the rule, never the value, and a member name that is not a plain name shows as `<name not shown>`, as in section 6.

The validator is the one that M3.1 wrote for the list of verified iOS builds ([jit.md](jit.md) section 9), which the check reads the same way, extended with the keywords that the title schema uses. Each schema may use only its vocabulary, the keywords and annotations that it uses now, so that a keyword that a schema starts to use comes with self-test cases of its own: the list's schema may not use `enum` or `$comment`, which the title schema uses. The self-test checks that each schema uses all of its vocabulary and that the validator implements nothing that no schema uses, and the validator refuses a schema with a keyword's value in a form that it does not implement, or with an annotation that breaks its rules ([repository-checks.md](repository-checks.md) section 9).

| Rule | What fails it |
|---|---|
| `json` | More than 1 MiB, text that is not UTF-8, anything but one JSON value, a comment or a trailing comma, a string or member name that escapes half of a surrogate pair, and a member that appears twice in one object (section 6) |
| A keyword of the schema, such as `enum` or `pattern` | A value that the schema does not allow |
| `file-name` | A Steam title's file named other than `steam-<steamAppId>.json`, a local title's other than `local-<slug>.json`, a `.json` extension in another letter case, any other file but the README, and a folder (C-0008 section 1) |
| `launch` | A stated `launch` that the entry's own `drm` does not allow, a stated `direct` without an `executable`, and a local title on the Dock path or with a Steam marker (section 5) |
| `allow-list` | A `translator` or `environment` key that the schema does not list, a `translator` value that is not one of its option's `enum`, a Steam variable in the environment or in the schema's environment allow-list, and a schema whose `translator` or `environment` takes keys that it does not list (section 2) |
| `rating` | A `rating` other than the computed one (section 2.2) |
| `evidence-file` | A report whose evidence record is not in the repository (C-0012 section 4) |
| `device-only` | A value that only the user chooses, `graphics.heatPreset` or `withoutSteam` (C-0008 section 2) |

Where the schema states the launch rule and the device layer's own field, in its `allOf`, and the allow-lists, in `additionalProperties`, a problem names the rule rather than the keyword. The check also states both rules in code, so that a change of the schema that drops one fails the check rather than passing every file: its self-test removes the schema's `allOf`, opens `translator` and `environment` to any key, and adds `SteamAppId`, `SteamGameId`, `SteamAppPath` and `steamappid` to the environment allow-list, and expects the same failures. The rules in code read the file's values, so they run only on a file that matches the schema; the file name is checked in any case. They test the type of each member that they read, so that a change of the schema that drops a member's type makes a value of another type fail the rule that reads it, which the self-test also checks. The root and the id are left out: the rules read a root that is not an object as an entry without members, and check the file name of an id whose `steamAppId` or `slug` has another type only by its form. A change of the schema that drops the root's type fails the self-test, through M6.4's loader fixture `not-an-object.json`. One that drops the id's types passes CI, but a file whose `steamAppId` or `slug` then has another type still fails it: the reader in the `dotnet` job rejects it in `compat/titles/`.

The check does not use Paneport.Core, though C-0004 section 2 would allow it, and the tools use only the base class library (repository-checks.md section 2). Its rules are written apart from the reader's, so that the two check each other and a schema that drifts from C-0008 is caught, while the `dotnet` job still loads every file through the reader (`CompatDatabaseTests.EveryFileInCompatTitlesLoads`). Its self-test checks the valid files of `tests/compat/valid`, and the fixtures of `tests/compat/invalid`, each of which fails exactly one rule. It also checks M6.4's reviewed fixtures in `tests/Paneport.Core.Tests/Compat/Fixtures`: each valid one matches the schema and each invalid one fails the reading or the schema, so on them the check and the reader agree on whether a file is valid.

## 9. Where the schema and the code differ

- **Integers with a fraction.** JSON Schema counts `512.0` as an integer; the reader does not. Entries write integers without a fraction, and the test over `compat/titles/` catches one in CI. The compatibility check follows the reader and rejects it, and it matches a number at the top of a `const` or an `enum` only as the same text, so that `1.0` is not the `schemaVersion` 1. Numbers nested in a list or an object of a `const` or an `enum` compare by value, as JSON Schema compares them, and no schema has such a number.
- **Dates.** `format: date` asserts a calendar date only in validators that assert formats; the pattern checks the shape. The reader checks the calendar, and the compatibility check asserts the format, as RFC 3339's full-date, except that, like the reader, it rejects the year 0000.
- **`$` in patterns.** The schema writes ECMA-262 patterns, where `$` matches only at the end. In .NET, `$` also matches before a final line break, so the code's patterns end in `\z`. The compatibility check gives each pattern its ECMA-262 meaning before .NET runs it: every `$` outside a class becomes `\z`, a `.` excludes the line terminators, `\s`, `\d` and `\w` take ECMA-262's characters, and in a class `\-` may start a range. It refuses a construct whose meaning differs and that the schemas do not use, such as `\b`, `\-` outside a class, which the `u` flag refuses, or a range in a class with `\s`, `\d` or `\w` at one end, as in `[\w-z]`. It also refuses an empty branch, as the last one of `^(?:a+|){2}$`, an empty group and a quantifier `{0}`: .NET reads such a branch otherwise in a counted group, and fails `"a"` there, which ECMA-262 matches. The refusal is broader than that on purpose, since such branches have no use in a schema, and a rule for counted groups alone is harder to get right. For the same reasons it refuses a lazy quantifier, such as `*?`: whether a text matches does not depend on it, and with one .NET misreads some patterns, such as `^(?:^|(a))*?x$`, and fails on others. The meaning is that of ECMA-262 without the `u` flag, by UTF-16 code units, as .NET and the reader match: `.` or a negated class matches half of a character outside the Basic Multilingual Plane, so `^.$` rejects U+1F600. JSON Schema recommends the `u` flag, and only such characters read differently with it; no pattern of the schemas gives them another answer.
- **White space in patterns.** ECMA-262's `\s` counts U+FEFF and not U+0085, and .NET's `\s` and `char.IsWhiteSpace` count U+0085 and not U+FEFF; in the Basic Multilingual Plane they differ in nothing else. .NET's ECMAScript option makes `\s` ASCII only, and PowerShell 7.6's `Test-Json` behaves that way. It is built on JsonSchema.Net 7.4, which Paneport does not use (plan decision D8). With the earlier pattern `[^\s\u0085\ufeff]`, `Test-Json` accepted a name of U+00A0, U+1680, U+2000 to U+200A, U+2028, U+2029, U+202F, U+205F or U+3000, which the code rejects. The pattern of `name` therefore names every white-space unit outside ASCII, `[^\s\u0085\u00a0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000\ufeff]`, and reads the same in all three dialects: under ECMA-262, node finds it equal to the earlier pattern on every unit of the Basic Multilingual Plane; `Test-Json` rejects a name of each of those units; and `TitleSchemaTests.NamePatternFindsTheSameBlankNamesAsTheCode` compares it with the code under .NET's dialect and its ECMAScript option. The code counts the same units as white space.
- **Numbers.** The reader reads a number with a fraction as a `double`, so a `renderScale` of `1.0000000000000001` reads as 1 and passes, while a validator that compares decimal numbers rejects it as more than 1. Integers are read exactly. The compatibility check compares numbers exactly, from their text, as JSON Schema does: it rejects that value, which is safe, and accepts a `renderScale` of `1e-29`, as the reader does. Like the reader, it rejects a number too large for a `double`, such as `1e400`, where the schema's type is `number`. A positive number too small for a `double`, such as `1e-400`, reads as 0, so the reader rejects it where the schema wants more than 0; the check compares an exclusive minimum also against the `double` and rejects it too.
- **Surrogate halves.** JSON allows a string that escapes half of a surrogate pair, such as `"\ud800"`, and a validator may accept it; the reader and the compatibility check reject the file (section 6).
- **Device files** follow the device layer's rules in code, not the schema, which requires what a reviewed file must hold: `name`, and `executable` for a local title.

Each of the check's readings that are stricter than JSON Schema, an integer written without a fraction or an exponent, a finite number, the exclusive minimum also as a `double`, a number at the top of a `const` or an `enum` as the same text, and the asserted date, is looser than JSON Schema below `not`, where a match fails the value: `{"not": {"const": 1}}` takes `1.0`. In an `if` condition or a `oneOf` branch, where a match picks the branch or is counted, each can go either way. No schema has one in those places, which the self-test checks by walking both schemas.

A local run of PowerShell 7.6's `Test-Json`, which validates draft 2020-12, accepted every valid bundled fixture and rejected every invalid bundled one except `fraction-integer.json` and `report-bad-date.json`, as expected from the first two points. It rejects every device fixture, valid or not: `surrogate-name.json` because it cannot parse it, and the others because each lacks what the schema requires of a reviewed file, as the last point says. That run is not part of CI. The compatibility check took its place in M8.3: it agrees with the reader on every bundled fixture, the two above included, and its self-test checks them all (section 8.1).

## 10. Open questions

- **Migration.** The first change that raises `schemaVersion` migrates device files (section 6).
- **The database in the desktop head.** M7.1 adds it where its pages need it (section 7).
- **Frame-rate cap (decided in M6.6, S6.6.3).** The session that applies the graphics settings checks that `frameRateCap` divides the display's refresh rate, because the schema does not know the display. `GameSessionConfig.Create` takes the screen's refresh rate in hertz, rounded to a whole number. A cap that divides it, such as 60 or 40 on a 120 Hz screen, becomes `DXMT_CONFIG=d3d11.preferredMaxFrameRate=<N>` in the session's environment. A cap at the rate or above it holds nothing back and counts as no limit, without a line in the log: the page stores "No limit" over a reviewed limit as such a cap, and the session then gets the heat caps ([memory.md](memory.md) section 4). A cap that does not divide the rate, and a cap that cannot be checked because the rate is unknown are dropped from the session's graphics and its environment, with one warning in the log that says which of the two it was, so that the game runs uncapped and not unevenly paced. The rate is unknown when the game view is in no window, and the app reports 0 then and does not make a rate up ([game-view-and-overlay.md](game-view-and-overlay.md) section 4). The setting covers Direct3D 10 and 11 titles, which run on DXMT; a title that draws with another API needs its own pacing, or the limit is stated for it. Since S8.4.2 the host paces the presents to the cap too, whatever API made them, as long as they go through the display driver.
- **MetalFX (S8.4.1).** `metalFx: spatial` makes DXMT upscale the finished frame to the pixels of the game's picture, which are the screen's unless `aspectRatio` names another shape (S8.4.7), also when `renderScale` is 1 and the game chose a lower resolution itself ([session-flow.md](session-flow.md) section 4). It needs the screen's size, and is left out with a warning when that is not known.
- **The player's overrides (S8.4.1, S8.4.2, S8.4.7).** The page of a title's graphics settings writes `renderScale`, `metalFx`, `frameRateCap`, `heatPreset` and `aspectRatio` into the device layer, one member at a time. It makes the entry of a Steam title that has none yet, with the app ID, the slug and no `drm`, so the title still shows as not classified.
- **Another program's rating.** Where the device runs another program than the reviewed one, `drm` stops counting (section 4), and so do the reviewed arguments and working directory for an unreviewed build of a local title; the rating, the reports and the other reviewed settings still come from the bundled entry. The page of a local title says so since M6.5; M7.1 decides it for Steam titles. Since S8.6.6 the player of a Steam title can choose such a program, and the page does not say that the rating was made with another.

## 11. Sources

Public material consulted (C-0001 section 6):

- JSON Schema 2020-12, Core: <https://json-schema.org/draft/2020-12/json-schema-core>
- JSON Schema 2020-12, Validation: <https://json-schema.org/draft/2020-12/json-schema-validation>
- ECMAScript regular expressions, as JSON Schema uses them: <https://tc39.es/ecma262/#sec-regexp-regular-expression-objects>
- System.Text.Json source generation: <https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/source-generation>
- System.Text.Json, unmapped members: <https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/missing-members>
- `Utf8JsonReader`: <https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/use-utf8jsonreader>
- `JsonElement.DeepEquals`: <https://learn.microsoft.com/en-us/dotnet/api/system.text.json.jsonelement.deepequals>
- Regular expression anchors in .NET, `$` and `\z`: <https://learn.microsoft.com/en-us/dotnet/standard/base-types/anchors-in-regular-expressions>
- `File.Move` with overwrite: <https://learn.microsoft.com/en-us/dotnet/api/system.io.file.move>
- .NET's `SystemNative_FSync`, which uses `F_FULLFSYNC` only when built for macOS and `fsync` elsewhere, iOS included: <https://github.com/dotnet/runtime/blob/release/10.0/src/native/libs/System.Native/pal_io.c>
- Naming files on Windows, the reserved characters: <https://learn.microsoft.com/en-us/windows/win32/fileio/naming-a-file>
- iOS thermal states, `ProcessInfo.ThermalState`: <https://developer.apple.com/documentation/foundation/processinfo/thermalstate>
- Semantic Versioning 2.0.0, whose section 11 orders the release tags of the rating: <https://semver.org/spec/v2.0.0.html>
- RFC 3339, the full-date that `format: date` names: <https://www.rfc-editor.org/rfc/rfc3339#section-5.6>
- RFC 6901, JavaScript Object Notation (JSON) Pointer, the pointer that each problem of the compatibility check names: <https://www.rfc-editor.org/rfc/rfc6901>
- Firmware listings by model identifier: iPhone 17 Pro <https://ipsw.me/iPhone18,1/>, iPhone 17 Pro Max <https://ipsw.me/iPhone18,2/>, iPhone 18 Pro <https://ipsw.me/iPhone19,2/>, iPhone 18 Pro Max (US) <https://ipsw.me/iPhone19,3/>, iPhone 18 Pro Max <https://ipsw.me/iPhone19,7/>
- EveryMac, iPhone 18 Pro (Global/A3714), model identifier `iPhone19,2`: <https://everymac.com/systems/apple/iphone/specs/apple-iphone-18-pro-global-a3714-specs.html>
- AppleDB, iPhone device selection: <https://appledb.dev/device-selection/iPhone.html>
- Research note `ios_platform_constraints.md`, the device identifiers: [ios_platform_constraints.md](../research/ios_platform_constraints.md)
- Roadmap, phase 4, which places the database in the larger plan: [roadmap-2026-10.md](../research/roadmap-2026-10.md)
