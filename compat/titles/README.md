<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# compat/titles

One JSON file per title (C-0008 section 1):

- `steam-<appid>.json` for a Steam title;
- `local-<slug>.json` for a title not obtained through Steam. The slug is one or more groups of lowercase ASCII letters and digits joined by single hyphens, and it is unique in the folder.

Every `*.json` file here follows [the title schema](../schema/title.schema.json); this README is not a title file. The entries so far are those of L6's test title, Gunbrella (`local-gunbrella.json`), and of L7's two, Dusk City (`steam-2973120.json`) and the free demo of Disjunction (`local-disjunction-demo.json`). The entries of the other test titles follow; recelilious chooses the titles in D6. `local-paneport-check.json` is the app's own title, and its hash follows the build of `gamecheck.exe`.

- **What an entry holds.** Only the fields of C-0008 section 2. Its values come from Paneport's own tests and recelilious's own checks, and each report names its evidence record under `docs/evidence/` (C-0008 sections 4 and 5).
- **What it never holds.** Game files or any other game material; personal data, such as an Apple ID, a Steam account name or Steam ID, a device name, a serial number or a local path; anything copied from another project's compatibility list; and any setting that skips, satisfies or replaces a Steam or DRM check (C-0008 section 5).
- **Nothing else.** The folder holds only this README and the title files.
- **The rating** is computed from the reports, never edited by hand: of the reports of a release on a target device, those of the highest release count, a device's latest report replaces its earlier ones, and where the devices disagree, the lower rating wins ([compat-db.md](../../docs/design/compat-db.md) section 2.2). When a report is added, the check says which rating the reports now give.
- **Checks.** The `checks` job runs the compatibility check, `tools/CheckCompat.cs`, on this folder: each file must match the title schema, be named after its id, hold to the launch and allow-list rules, have the rating that its reports give, and name evidence records that exist, and the folder may hold nothing else (C-0011 section 1, [compat-db.md](../../docs/design/compat-db.md) section 8.1). The same job scans the folder for personal data, and the `dotnet` job loads every file here through the app's loader.
- **Design:** [compat-db.md](../../docs/design/compat-db.md).
