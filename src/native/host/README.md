<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# host

The code of the native host (C-0004 section 2), in C17. [native-host.md](../../../docs/design/native-host.md) describes each part.

| File | What it holds |
|---|---|
| `host.c`, `host_state.h` | The life cycle: `pp_init`, `pp_shutdown`, which refuses while a Wine session runs or a launch is still inside the fork and first collects a session that ended by itself, the callback setters, `pp_abi_version`, `pp_free`, and the rule for the main thread |
| `error.c`, `error.h` | The per-thread message of `pp_last_error` |
| `event_queue.c`, `event_queue.h` | The bounded lock-free queue with many producers and one consumer, and the hook of the test builds between a push's claim of a slot and its publication |
| `event_thread.c`, `event_thread.h` | The host event thread, its two queues, the callbacks, the buffer for early log lines, the overflow notices, the post that waits for room, the bounded post of a program's lines, and each event delivered after the lines posted before it, with a bounded wait for a producer inside its push, whose waits the test builds count |
| `log.c`, `log.h` | The log pipeline, the only path for native log lines, and the entries of the runtime's lines and a Windows program's, with their source and process |
| `session.c`, `wine_session.h` | The session and process groups of `paneport/session.h` and the Wine bridge of `paneport/wine_bridge.h`: loading the Wine fork's Unix library and its five entry points, the bridge table, the query of a process that `pp_process_get_state` asks until the host recorded its end, the launch's last check that the session runs before it calls the fork, the exit event held while the fork's launch runs, so that a refused launch ends its process with exit code 1, the stop's bounded wait, also for a launch still inside the fork, which `pp_shutdown` runs too for a session that ended by itself, the launch's one session and its process, their events, and in test builds the dispatcher checks after a session's start and when the fork reports a process's start, which fails the session and, after the launch's wait, ends the process itself, their hooks and the shorter waits of the stop and of a launch's start |
| `guest_output.c`, `guest_output.h` | The capture of a Windows program's standard output and error: the pipes, the reader thread, its wake pipe, through which the session's stop ends it although a write end stays open, after at most 64 KiB of each pipe, and the splitter of lines, with the continuation mark of a piece, the bound of 256 lines and the drop reports (S4.4.7) |
| `stderr_capture.c`, `stderr_capture.h` | Test builds of the framework only: the capture of descriptor 2 before the Wine runtime loads, as a non-blocking pipe whose reader queues each line as a runtime warning with the prefix `stderr: ` ([native-host.md](../../../docs/design/native-host.md) section 6) |
| `address_space.c`, `address_space.h` | The range that `pp_init` reserves at the preferred base of an EXE and the session hands to the Wine fork; in test builds the session's address limit and budget that a test sets, and the walk of the address map that counts free addresses and executable pages; since L4 it also keeps each other run of executable pages, with its tag, for the layout suite and the JIT pool layout page |
| `region_scan.c`, `region_scan.h` | Test builds only (L5): the scan for mappings that are writable and executable by their current protection, which the device test flavor repeats every ten seconds; no logging, no allocation, no image list. The shipped framework does not compile it |
| `jit_state.c`, `jit_state.h` | The JIT precondition of `pp_session_start`: M3.1's state, and in test builds the state that `pp_test_jit_set_ready` sets |
| `memory_budget.c`, `memory_budget.h` | `pp_memory_get_budget`: the system's readings on iOS, a stub that tests set on macOS, and the Game Mode level |
| [`governor/`](governor/README.md) | The memory and thermal governor: the sampler, the pressure levels and events, the physical memory size for Windows, and the status and timeline exports ([memory.md](../../../docs/design/memory.md)) |
| [`tier/`](tier/README.md) | The file-backed tier of guest memory, which nothing in the app opens yet ([memory.md](../../../docs/design/memory.md) section 9) |
| `crash_record.h`, `crash_record.c`, `crash_record_writer.c` | The crash record's layout; the preparation of its folder; and its async-signal-safe writer, in a file of its own so that a test can list the calls of its object |
| `redact.c`, `redact.h` | L4: `pp_redact_paths`, a pure function that takes the directories of paths out of a text, for the message of an abort's crash record ([native-host.md](../../../docs/design/native-host.md) section 8) |
| `device.c` | `pp_device_get_model`: the device's model identifier, into the caller's buffer |
| `audio.c`, `audio_state.h` | The audio group of `paneport/audio.h`: whether audio is active, the fork's audio handler and the bridge's two audio members ([audio.md](../../../docs/design/audio.md) section 6) |
| `input.c`, `input_state.h` | The input group of `paneport/input.h`: the gamepad slots, which readers copy without a lock, the queue for keys, the mouse and touches with its wake function, and what the fork's side of the bridge calls ([input.md](../../../docs/design/input.md) section 3) |
| `display.c`, `display_state.h` | The display group of `paneport/display.h`: the attached layer and the size that the app reports, checked and turned into pixels, the two mutexes of the values and of the fork's handler, the bridge's `get_display` and `set_display_handler`, the answer whether the fork's driver has registered, and the handler's call on the main thread inside each successful call, which `pp_shutdown` also makes when it detaches a layer. The host never touches the layer |
| `platform.h`, `platform_darwin.c` | The calls whose spelling is Apple's: the thread identifier, the main thread, thread names, the model identifier (`hw.machine`), the governor's relative wait on a condition, the memory tier's hole punching and the app's footprint for the tier's canary |
| `thread_role.c`, `thread_role.h` | The calling thread's role for a crash record and the bounds of its stack, which the signal dispatcher's handler reads; async-signal-safe, with its calls checked together with the handler's |
| [`jit/`](jit/README.md) | The JIT provider of C-0006: the JIT group of `paneport/jit.h`, the state machine, the backends of iOS and macOS, the pool's dual mapping and the verification probe ([jit.md](../../../docs/design/jit.md)) |
| [`signals/`](signals/README.md) | The signal dispatcher of C-0005 section 4, its registries and the Mach thread control helpers ([signals.md](../../../docs/design/signals.md)) |
| `frames.c` | The ring of present times of `paneport/frames.h`, behind the performance HUD ([session-flow.md](../../../docs/design/session-flow.md) section 6) |
| `test_exports.c` | The `pp_test_` exports of `paneport/testing.h`, compiled into test builds only |
| `signal_harness.c`, `signal_harness.h`, `signal_harness_handler.c` | The native part of the signal gate's stress harness and its `pp_test_` exports, and its guest fault handler in a file of its own, so that a test can list the handler's calls; compiled into test builds only |
| `signal_interplay.c` | The hooks of the interplay suite (S10.1.4): a loop that suspends, reads, writes and resumes guest-marked worker threads with the Mach calls, and a fault planted on the calling thread; compiled into test builds only |
| `Info.plist.in` | The template of the framework's Info.plist |

Everything here is our own code under the MIT License (C-0003 section 4). It holds no mutable global state except the documented process-wide singleton of each part.
