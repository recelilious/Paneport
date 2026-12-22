<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# guest/dockhost

The Dock host (C-0007 section 6): the headless host that lets Valve's own client code run inside the Wine session. The host's program comes with a later stage of M8.2.

| File | What it holds |
|---|---|
| `client-pins.json` | The pins of the supported Valve client builds: for each build the served package files, with their byte size and SHA-256 hash, the same for the library `steamclient64.dll` inside them, and the SHA-256 hash of the list of all unpacked files. It ships inside `Paneport.Core` as an embedded resource, and the app never downloads it. It lists no build yet. |

Adding a build to `client-pins.json` is a reviewed change with an evidence record (C-0007 section 6). The format, the rules that make the app refuse the whole table, and the facts that are still unconfirmed are in [dock-host.md](../../../docs/design/dock-host.md) section 2.
