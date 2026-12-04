<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# host/tier

The file-backed tier of guest memory (stage S6.3.3). [memory.md](../../../../docs/design/memory.md) section 9 describes it. Nothing is exported from this folder, and nothing in the app opens the tier yet.

| File | What it holds |
|---|---|
| `tier.h`, `tier.c` | The backing file, the commits and what is given back of them, their guest reservations and the counters |

Everything here is our own code under the MIT License (C-0003 section 4). Its mutable global state is the process's one tier, `s_tier` in `tier.c`, behind one mutex.
