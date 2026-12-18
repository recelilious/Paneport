<!--
SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
SPDX-License-Identifier: MIT
-->

# include/paneport

The public C17 headers of the host interface (C-0005 section 1). They compile as C17 and as C++20, wrap their declarations in `extern "C"` for C++ callers, and give every function a comment with its purpose, its thread rule and who owns the memory it takes or returns (C-0010 section 3). Only the function groups that the host implements are declared; later groups come with their stages and raise the minor version.

| Header | What it declares |
|---|---|
| `common.h` | The interface version (`PP_ABI_VERSION_MAJOR`, `PP_ABI_VERSION_MINOR`), `pp_status_t` and its codes, and the export and linkage macros |
| `audio.h` | The audio group, which version 1.13 added: `pp_audio_set_active`, with which the app pauses and resumes the session's audio ([audio.md](../../../../docs/design/audio.md) section 6) |
| `display.h` | The display group, which version 1.8 added: `pp_display_attach`, `pp_display_resize` and `pp_display_detach`, `pp_display_size_t` and the status code `PP_E_NO_DISPLAY`; version 1.15 added `pp_display_driver_loaded` |
| `host.h` | The life cycle and diagnostics groups: `pp_abi_version`, `pp_last_error`, `pp_free`, `pp_init`, `pp_shutdown`, the event and log callbacks, their structs, and `pp_device_get_model`, which version 1.1 added; since version 1.4 a log line names its source, the host, the runtime or a Windows program's output or errors, and the program's process, and since version 1.5 its `PP_LOG_FLAG_` flags and the count of a drop report |
| `input.h` | The input group, which version 1.16 added: `pp_input_submit`, `pp_input_event_t`, the kinds of events, the `PP_PAD_` buttons, the `PP_MOUSE_` buttons and the `PP_TOUCH_` phases ([input.md](../../../../docs/design/input.md) section 3) |
| `jit.h` | The JIT group, which version 1.3 added: `pp_jit_get_state`, `pp_jit_set_enabler_opened`, `pp_jit_note_foreground` and `pp_jit_request_pool`, the states and failure reasons of C-0006, `pp_jit_status_t`, the pool sizes and timeouts, `PP_E_JIT_STATE` and the event kind `PP_EVENT_JIT_STATE_CHANGED` |
| `memory.h` | The memory group: `pp_memory_get_budget` and `pp_memory_budget_t`, and since version 1.10 `pp_memory_get_status`, `pp_memory_get_timeline`, their structs, the pressure levels and thermal states, and the kinds of their events ([memory.md](../../../../docs/design/memory.md)) |
| `session.h` | The session and process groups, which version 1.4 added: `pp_session_start`, `pp_session_stop`, `pp_process_launch`, `pp_process_get_state` and `pp_process_terminate`, their three structs, the architectures and process states, the status codes `PP_E_JIT_NOT_READY`, `PP_E_SESSION_EXISTS` and `PP_E_NO_SESSION`, and the event kinds of the session and its process |
| `wine_bridge.h` | The Wine bridge of C-0005 section 3: `pp_wine_bridge_t`, the table of the host's functions that the Wine fork calls, the types of the guest fault handler, and since bridge version 3 `get_display`, `set_display_handler` and `pp_wine_display_t` for the display, and since bridge version 5 `report_present` for the frame times, and since bridge version 7 the rule that the last K regions of `get_jit_pool` of a pool of two or more, which the host chooses, keep the maximum protection of their views, and since bridge version 8 `set_input_handler`, `drain_input` and `get_gamepad` for the input. It includes no other Paneport header, declares no export, and the fork's build reads it from this folder |
| `testing.h` | The exports of the host's test builds only: the layout table of C-0005 section 5, a test crash record, the memory stub, helpers for the binding tests, since version 1.2 the signal dispatcher's installed check and the stress harness of the signal gate, and since version 1.4 the JIT state that the macOS harness sets ready and a log line with a source and a process for the binding tests; since version 1.10 the thermal and memory pressure stubs of the governor; since version 1.14 the choice of the JIT pool's layout plan and the probes of the layout suite; since version 1.15 `pp_test_scan_regions`, the scan of the task's memory for writable and executable mappings, with its two structs; since version 1.16 the stand-in consumer of the input queue and the reader of a gamepad slot; since version 1.17 the signal dispatcher's ownership check and the start-up facts for the device test (S10.1.3) |
| `frames.h` | The frame group, since version 1.12: `pp_frames_read`, the times of the newest presents ([session-flow.md](../../../../docs/design/session-flow.md) section 6) |
| `paneport.h` | Includes every header of the shipped interface, which leaves out `testing.h` and `wine_bridge.h` |

[native-host.md](../../../../docs/design/native-host.md) describes the conventions, and [single-process-wine.md](../../../../docs/design/single-process-wine.md) the session and the bridge.
