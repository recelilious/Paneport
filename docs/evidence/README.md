# Evidence

This folder holds the acceptance evidence records (C-0012 section 4). Every Large stage of the [development plan](../design/development-plan.md) ends with a record of its manual acceptance run, and every milestone gate of C-0012 section 3 is decided by one.

## Naming

Each record is one Markdown file named `YYYY-MM-DD-<topic>.md`, with the UTC date of the run (C-0012 section 4), for example `2026-10-30-l0-foundation.md`. A stage's integration session commits its record as a template (C-0012 section 2). If the run happens on another date, the file is renamed to the date of the run, and its link in the Records table below changes in the same commit; lychee fails the `checks` job on a broken link. The [record template](#record-template) below has every field.

## Contents

A record holds the fields of C-0012 section 4:

- the gate or feature, and the build: its commit hash and version;
- the device model identifier, and the iOS version and build;
- the signing route (free or paid team), the sideloading tool and its version, and the values of the entitlements that C-0009 section 4 lists (`get-task-allow`, `increased-memory-limit` and `extended-virtual-addressing`) in the installed app;
- the JIT enabler and its version, whether Game Mode was active, and the memory limit read during the run;
- the steps with their expected and observed results, the metrics, and scrubbed logs;
- the verdict, the tester as a project handle (`recelilious` or `Claude`, never a real name), and the date.

A field that does not apply says so, and the stage's brief names what the record holds in its place.

A record and its attachments never contain personal data or secrets: no UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path (C-0012 section 4). In CI, `tools/ScanPersonalData.cs` checks the text of this folder for the items it can recognize by their form, such as UDIDs, e-mail addresses, Steam IDs, IP addresses, tokens and local paths, and lychee checks its links (C-0011 section 2). The scanner cannot recognize a device name, a real name, a Steam account name or an Apple ID that is not an e-mail address, and it does not read images such as screenshots; it only lists them. The writer and the reviewer check those by eye ([repository-checks.md](../design/repository-checks.md) section 3).

## Gates

The current verdict of each gate of C-0012 section 3, with its latest record: **Pass**, **Fail** or **Waived** once a record decides it, and **Not run** until then. Only recelilious can waive a gate, through a new record that states the reason. The commit that fills in a gate's record sets the gate's verdict here and links the record. A gate that has not run may link the template of its record, marked as one. `tools/ReleaseVersion.cs` reads this table when it composes a release, so keep its header, its four columns and the names of its gates.

| Phase | Gate | Verdict | Latest record |
|---|---|---|---|
| 0 | Transparent overlay | Pass | [2026-12-05-l2-overlay.md](2026-12-05-l2-overlay.md) |
| 0 | Signal dispatcher | Pass | [2026-12-05-l2-signal-dispatcher.md](2026-12-05-l2-signal-dispatcher.md) |
| 0 | SteamKit2 on the device | Waived | [2026-12-06-l2-steamkit2-waiver.md](2026-12-06-l2-steamkit2-waiver.md) |
| 1 | One triangle | Pass | [2026-12-20-l5-one-triangle.md](2026-12-20-l5-one-triangle.md) |
| 2 | A 2D game | Pass | [2026-12-26-l6-2d-game.md](2026-12-26-l6-2d-game.md) |
| 3 | Steam download | Not run | [2026-12-26-l7-steam.md](2026-12-26-l7-steam.md) (all four criteria met by the readings; recelilious's decision is pending) |
| 4 | Alpha with Dock | Not run | [2026-12-22-l8-dock-alpha.md](2026-12-22-l8-dock-alpha.md) (template) |
| Before 2027-05-11 | Runtime migration | Not run | [2026-12-22-l10-coreclr.md](2026-12-22-l10-coreclr.md) (template) |

## Records

Every record has a row here. The commit that fills in a record gives its row the verdict, and for a gate also updates that gate's row above.

| Record | Stage | Gate | Verdict |
|---|---|---|---|
| [2026-10-30-l0-foundation.md](2026-10-30-l0-foundation.md) | L0 Foundation | None | Pass |
| [2026-11-30-l1-app-on-iphone.md](2026-11-30-l1-app-on-iphone.md) | L1 Paneport on the iPhone | None | Pending: step 13 failed on 2026-11-30 and passed when it ran again on 2026-12-04, with the build of #60, which counts for L1; recelilious's acceptance is still to come |
| [2026-12-05-l2-overlay.md](2026-12-05-l2-overlay.md) | L2 Phase 0 gates | Transparent overlay | Pass, with two deviations that the record states; recelilious accepted L2 on 2026-12-06 |
| [2026-12-05-l2-signal-dispatcher.md](2026-12-05-l2-signal-dispatcher.md) | L2 Phase 0 gates | Signal dispatcher | Pass; recelilious accepted L2 on 2026-12-06 |
| [2026-12-05-l2-steamkit2.md](2026-12-05-l2-steamkit2.md) | L2 Phase 0 gates | SteamKit2 on the device | Waived: the times of the approval, the code and the QR sign-in were not recorded, and recelilious waived that clause on 2026-12-06 |
| [2026-12-06-l2-steamkit2-waiver.md](2026-12-06-l2-steamkit2-waiver.md) | L2 Phase 0 gates | SteamKit2 on the device | Waived |
| [2026-12-06-l3-jit.md](2026-12-06-l3-jit.md) | L3 JIT on the iPhone | None | Pass, with two deviations that the record states, and the times, the peak footprint and the thermal state not recorded; recelilious accepted L3 on 2026-12-06 |
| [2026-12-09-l4-pool-diagnostics.md](2026-12-09-l4-pool-diagnostics.md) | L4 First Windows program on the iPhone (the diagnostic sitting for the JIT pool layout) | None | Pass for the diagnostic, no acceptance of L4: the layout suite answered, and layout D2 follows; the sample program's first run failed with `c0000017` |
| [2026-12-18-l4-first-program.md](2026-12-18-l4-first-program.md) | L4 First Windows program on the iPhone | None | Pass by its steps, with six deviations that the record states: the sample program failed four times before the fix of #156, and the steps ran on five packages between 2026-12-17 and 2026-12-20; recelilious accepted L4 on 2026-12-21 |
| [2026-12-20-l5-one-triangle.md](2026-12-20-l5-one-triangle.md) | L5 One triangle | One triangle | Pass by the gate's criteria, with six deviations that the record states: the triangle failed on three packages before it passed, and recelilious gave words and no picture; recelilious accepted this record and its deviations on 2026-12-21, so the gate counts; L5's own acceptance is still to come |
| [2026-12-24-l6-2d-game.md](2026-12-24-l6-2d-game.md) | L6 2D game | A 2D game | Fail: the median was 59.8 fps, and the 1% low 29.4 fps instead of 45, because the phone got hot after 5:44 and Paneport then limits every game to 30 fps. Before that the 1% low was 57.6 fps. The gate was measured again on 2026-12-26 |
| [2026-12-26-l6-2d-game.md](2026-12-26-l6-2d-game.md) | L6 2D game | A 2D game | Pass: median 60.0 fps, 1% low 58.3 fps, peak footprint 1711 of 8192 MiB, and the phone never hotter than "fair". recelilious accepted L6 with this run on 2026-12-26. A physical controller and the steps outside the gate are not verified on device |
| [2026-12-26-l7-steam.md](2026-12-26-l7-steam.md) | L7 Steam library and downloads | Steam download | Pending: all four criteria are met by the readings of 2026-12-26, with Dusk City, a DRM-free game (sign-in, download, 35 minutes of play), and the free demo of Disjunction, a 32-bit, fixed-base game imported from GOG, whose picture was stretched. recelilious's decision is pending. Steps 7, 8 and 14 to 18 have not run |
| [2026-12-22-l8-dock-alpha.md](2026-12-22-l8-dock-alpha.md) | L8 Dock alpha | Alpha with Dock | Template; the gate has not run |
| [2026-12-22-l10-coreclr.md](2026-12-22-l10-coreclr.md) | L10 Runtime migration to CoreCLR | Runtime migration; Signal dispatcher on CoreCLR | Template; the gate has not run |

## Record template

A new record starts from the block below, named as [Naming](#naming) says. Replace every part in angle brackets. A field that does not apply says so, such as "None: the run uses no JIT", and a value that the run did not give says "Not recorded". Add the record's row to the Records table above, and for a gate also set its row in the Gates table.

````markdown
# <Gate or feature> Acceptance Record

| Part | Written by | Timestamp (UTC) |
|---|---|---|
| Results | <Claude (Anthropic) for the Paneport project, or recelilious> | <YYYY-MM-DDTHH:MMZ> |

Back to the [evidence index](README.md).

<What ran, and who ran the steps and filled in the record. A gate quotes its criterion from C-0012 section 3, which is authoritative.>

The record and its attachments never hold what C-0012 section 4 forbids: no UDID, ECID, serial number, device name, Apple ID, team identifier, application-identifier prefix, re-signed bundle identifier, Steam account name, Steam ID, IP address, access or refresh token, depot key, manifest request code, real name or local path.

## Build and environment

| Field (C-0012 section 4) | Value |
|---|---|
| Gate or feature | <the gate of C-0012 section 3 with its phase, or the stage's feature> |
| Build: commit | <commit hash, as Paneport shows it> |
| Build: version | <version, and the CI run of the package> |
| Device model identifier | <such as iPhone18,1> |
| iOS version and build | <version (build)> |
| Signing route | <free or paid Apple account> |
| Sideloading tool and its version | <tool and version> |
| `get-task-allow` | <value in the installed app> |
| `com.apple.developer.kernel.increased-memory-limit` | <value in the installed app> |
| `com.apple.developer.kernel.extended-virtual-addressing` | <value in the installed app> |
| JIT enabler and its version | <enabler and version, or "None: the run uses no JIT"> |
| Game Mode | <active, not active or not recorded> |
| Memory limit read during the run | <MB> |

## Steps

| Step | What to do | Expected | Observed |
|---|---|---|---|
| <number> | <the step> | <the expected result> | <what happened> |

## Metrics

| Metric | Value |
|---|---|
| Peak memory footprint | <MB> |
| Thermal state over time | <each state with its time, and the highest> |
| <the run's own metrics, such as median and 1% low frame rates, counters or times> | <value> |

## Logs

<Scrubbed log lines or the page's copied summary, in code blocks, or "None". Attach a tool's output rather than a screenshot, and never a screenshot of another app or of Settings.>

## Verdict

| Field | Value |
|---|---|
| Verdict | <Pass, Fail or Waived; only recelilious waives, with the reason> |
| Tester | <recelilious or Claude, never a real name> |
| Date (UTC) | <YYYY-MM-DD> |
````
