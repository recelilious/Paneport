<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# host/governor

The memory and thermal governor of the host (C-0004 section 2): the limit sampler, the physical memory size that a session reports to Windows, the pressure levels, the pressure and thermal events, and the frame rate limit of a hot device. [memory.md](../../../../docs/design/memory.md) describes each part. Only `pp_memory_get_status` and `pp_memory_get_timeline` of `paneport/memory.h` are exported from this folder.

| File | What it holds |
|---|---|
| `governor.h`, `governor.c` | The thread that reads at the sampler's cadence, the events, the physical memory size of the session, and the two exports |
| `memory_sampler.h`, `memory_sampler.c` | The sampler: latest reading, peak, highest limit, cadence and timeline. No lock and no system call |
| `pressure.h`, `pressure.c` | The pressure levels from the headroom, with hysteresis, and from the system's reports, and the rule that keeps iOS's warning about the app's own limit out of them |
| `physical_memory.h`, `physical_memory.c` | The formula of the physical memory size |
| `thermal_limit.h`, `thermal_limit.c` | The frame rate that a thermal state leaves to a session, and the wait before it rises again |
| `governor_platform.h` | The seam to the system: the thermal state and its reports of memory pressure |
| `governor_platform_ios.m` | iOS: `NSProcessInfo`'s thermal state and a libdispatch memory pressure source. Built for iOS only |
| `governor_platform_stub.c` | The values that tests set, for macOS |

Everything here is our own code under the MIT License (C-0003 section 4). Its mutable global state is the documented process-wide singletons: the governor in `governor.c` (`s_governor`) and the platform's reports or stubs.
