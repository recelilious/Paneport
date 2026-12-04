<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# host/tier

The file-backed tier of guest memory (stage S6.3.3). [memory.md](../../../../docs/design/memory.md) section 9 describes it. Nothing in the app opens the tier yet: the Wine fork reaches it through the bridge's `tier_map` and `tier_unmap` once something has opened it, and the test builds export its opening, its counters and its canary (`paneport/testing.h`, version 1.11).

| File | What it holds |
|---|---|
| `tier.h`, `tier.c` | The backing file, the commits and what is given back of them, their guest reservations and the counters |
| `tier_canary.h`, `tier_canary.c` | Test builds only: the canary of the device test flavor's memory page, which writes a number of bytes through the tier, reads them back, gives them back and reports the footprint on the way |

Everything here is our own code under the MIT License (C-0003 section 4). Its mutable global state is the process's one tier, `s_tier` in `tier.c`, behind one mutex.
