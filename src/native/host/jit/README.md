<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# host/jit

The JIT provider of C-0006: the app side of the JIT request protocol, which obtains, maps and verifies the executable code pool and reports its state through the JIT group of C-0005 section 2 (`paneport/jit.h`). [jit.md](../../../../docs/design/jit.md) describes each part. Only the four functions of `paneport/jit.h` are exported; the rest of the host and later stages reach the pool through `jit_provider.h`.

| File | What it holds |
|---|---|
| `jit_provider.h`, `jit_provider.c` | The exports of `paneport/jit.h`, the supervisor and request threads, the events, the pool registry, and what the session group and the Wine bridge need: `pp_jit_is_ready` and `pp_jit_pool_copy`; in test builds the layout plans, the diagnostics of the enable (the prediction, the commands' times, the tails, E1) and the registry of 48 regions ([jit.md](../../../../docs/design/jit.md) section 6) |
| `jit_machine.h`, `jit_machine.c` | The state machine of C-0006 sections 3 to 5 with no thread and no system call, the pool sizes of section 4, and the regions of 128 MiB |
| `jit_platform.h` | The seam between the protocol and the system: reading the flags, command 1, command 0 and the clock |
| `jit_flags.c` | `CS_DEBUGGED` read with `csops` and `P_TRACED` read with `sysctl`, and the monotonic clock |
| `jit_backend_ios.c` | The iOS backend: the system's flags, and the commands as `brk #0xf00d` with the command in `x16`. Built for iOS only |
| `jit_backend_macos.c` | The macOS backend of the tests and the harness: a simulated broker, and regions of anonymous memory that is readable and executable, whose maximum protection allows writing, so that the fork's in-place reprotection of an image's data runs on the image region as on a device. Built for macOS only |
| `jit_map.h`, `jit_map.c` | The writable alias of each region, made with `vm_remap` and `vm_protect`, and the check that no view is writable and executable now (the current protection only, C-0012 section 3); `lower_view` says whether the view's maximum is lowered (the product does for every region but the last K, the image regions, whose views keep what the debugger gave them, with K = 1 in the product and 2 under the harness's plan for the Direct3D cases, and the suite's region U does not), and the result reports what the mapping saw |
| `jit_probe.h`, `jit_probe.c` | The verification probe of C-0006 section 3 step 6, through the signal dispatcher's JIT probe route, and `pp_jit_probe_routine`, which runs a routine of up to 16 words in the probe's window, with an argument; in test builds the load phase and the helpers that the layout suite uses one by one: store a word, load a word, write a routine, call it |
| `jit_layout_probe.h`, `jit_layout_probe.c` | The layout probes of the device test flavor, which try three ways to hold the native code of PE images in the pool on its last region, with the verification probe's routine. Layout D2 does not need them: the layout suite asked the same questions with the fork's own calls. Test builds only |
| `jit_layout_suite.h`, `jit_layout_suite.c` | The layout suite of L4's diagnostic build: the probes E0 to Z of `pp_test_jit_layout_suite`, each of which answers with a line of text, on the standard pool with region U or on 43 small regions, and U3, which runs layout D2's sequence on the top pages of region U ([runtime-ios.md](../../../../docs/design/runtime-ios.md) section 5.4). The plans of `pp_test_jit_set_layout_plan` are the product's (0), the suite's (1), the small regions' (2) and the product's with two image regions (3); only plans 1 and 2 are diagnostic and start no session. Test builds only |
| `jit_self_test.h`, `jit_self_test.c` | The self-test of the device test flavor: on the first page of every region of the ready pool, a routine of six words that adds 1 to n in a loop is written through the alias, run from the executable view and wiped, with the protections of both views checked around it. Test builds only |
| `jit_pool_report.h`, `jit_pool_report.c` | Test builds only (L4): the log of the pool's regions at the session start of a device test build, one line for each region with its index, executable base, writable base when it is mapped twice, size and whether it is for images, which also fills the table of regions that the fault report uses ([native-host.md](../../../../docs/design/native-host.md) section 6) |
| `jit_probe_handler.c` | The probe handler, which runs in signal context, in a file of its own so that a CTest test can list its calls with `nm` |

Everything here is our own code under the MIT License (C-0003 section 4), written from C-0006, StikJIT's `INTEGRATION.md` for the convention of the two commands, and Apple's and Arm's documentation; nothing comes from StikDebug or any other product's JIT helper (C-0001 section 6, C-0003 section 9). It holds no mutable global state except the documented process-wide singletons: the provider's state in `jit_provider.c` (`s_jit`), the probe's window `pp_jit_probe_window`, and the simulated broker of `jit_backend_macos.c` (`s_broker`).
