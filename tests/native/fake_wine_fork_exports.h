// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The functions that the fake Wine fork of fake_wine_fork.c exports, which the session tests
// find with dlsym, as the host finds the fork's.

#ifndef PANEPORT_TESTS_FAKE_WINE_FORK_EXPORTS_H
#define PANEPORT_TESTS_FAKE_WINE_FORK_EXPORTS_H

#include <stdint.h>

#include "paneport/wine_bridge.h"
#include "wine/paneport.h"

// The entry points, under the names of the fork's header, which follow Wine's __wine_ prefix
// for its exports; .clang-tidy allows these five reserved names.
int32_t __wine_paneport_session_start(const pp_wine_bridge_t *bridge,
                                      const struct wine_paneport_session *session);
int32_t __wine_paneport_session_stop(void);
int32_t __wine_paneport_process_launch(const struct wine_paneport_launch *launch);
int32_t __wine_paneport_process_terminate(uint64_t process, uint32_t exit_code);
int32_t __wine_paneport_process_query(uint64_t process, struct wine_paneport_process_state *state);

// 1 when the bridge that the fake received is complete and of this version, else 0.
int fake_fork_bridge_ok(void);

// The stack size of the thread that the host created for the fake's server, in KiB.
int fake_fork_server_stack_kib(void);

// Waits up to a minute until the fake's server thread, which the host made for the bridge's
// start_thread, has read its class of service, and returns it as a qos_class_t value, or 0 when it
// did not.
int fake_fork_server_qos(void);

// The same for the first thread of the process that the fake launched, which marks itself as a
// guest thread through the bridge's mark_thread, as every thread of the fork does.
int fake_fork_guest_qos(void);

// How often the host called the fake's launch, and its stop.
int fake_fork_launches(void);
int fake_fork_stops(void);

// Plays a process that the host did not launch, with the handle FAKE_FORK_OTHER_PROCESS, on a
// thread of its own: it reports its start and its end, with the exit code
// FAKE_FORK_OTHER_EXIT_CODE. Returns 1 once both reports returned, or 0 when there was no thread or
// when the report of the start left SIGUSR2 blocked, through which the fork interrupts a thread.
int fake_fork_other_process(void);

// What the bridge's start_thread returned when the fake's stop asked for a thread in the mode
// late_thread, or 1 while the stop has not run.
int fake_fork_late_thread_status(void);

// Waits up to a minute until the fake waits at the gate of the modes launch_hold_reported and
// late_sigsegv; 1 when it does, else 0.
int fake_fork_reached_gate(void);

// Opens the fake's gate, and returns 1.
int fake_fork_open_gate(void);

// Copies up to capacity of the pool regions that the bridge's get_jit_pool gave the fake at the
// session's start, and returns their number as the bridge reported it, or -1 when the call
// failed.
int fake_fork_pool_copy(pp_wine_jit_region_t *regions, uint32_t capacity);

// What the session named of the runtime's folders: "layout=<n> pe=<folder> unix=<folder>
// nls=<folder>", with - for a folder that was not given.
const char *fake_fork_session_report(void);

// The working folder that the last launch named, or - for none.
const char *fake_fork_launch_report(void);

// What the session's environment held of USER: "count=<number of USER entries> value=<the last>",
// with - for no value.
const char *fake_fork_user_report(void);

// What the session's environment held of DXMT_SHADER_CACHE and DXMT_SHADER_CACHE_PATH:
// "cache=<entries>:<the last value> path=<entries>:<the last value>", with - for no value.
const char *fake_fork_shader_report(void);

// 1 when get_jit_pool refuses a NULL count and NULL regions with a capacity, and reports the
// pool's number of regions to an array that holds none; else 0.
int fake_fork_pool_argument_checks(void);

// Reads the memory through the bridge's get_memory, and returns its status.
int fake_fork_read_memory(pp_wine_memory_t *memory);

// 1 when get_memory refuses a NULL struct and one that is too small, and when, with the tier
// off, tier_map refuses as off and tier_unmap succeeds; else 0.
int fake_fork_memory_argument_checks(void);

// Waits for the turn of count presents and reports each, through the bridge, as the display driver
// does. 0 when no session passed the bridge.
int fake_fork_report_presents(int count);

// Registers the fake's display handler through the bridge's set_display_handler, and returns its
// status. The handler records every call, as fake_fork_display_report tells.
int fake_fork_display_register(void);

// What the display handler heard, one entry for each call, as text: "attached=<0 or 1>
// size=<width>x<height> scale=<scale> rate=<rate> layer=<pointer> serial=<serial> same=<1 when
// get_display inside the handler read the same display, else 0>;".
const char *fake_fork_display_report(void);

// Reads the display with the bridge's get_display, and returns its status.
int fake_fork_display_read(pp_wine_display_t *display);

// Registers the fake's audio handler through the bridge's set_audio_handler, and returns its
// status. The handler records every call, as fake_fork_audio_report tells.
int fake_fork_audio_register(void);

// What the audio handler heard, one entry for each call, as text: "<start or stop> read=<what
// get_audio_active returned inside the handler>;".
const char *fake_fork_audio_report(void);

// Registers the fake's input handler through the bridge's set_input_handler, or removes it, and
// returns the call's status. The handler counts its calls.
int fake_fork_input_register(void);
int fake_fork_input_unregister(void);

// How often the input handler ran, and what set_input_handler returned inside it.
unsigned fake_fork_input_wakes(void);
int fake_fork_input_inside_status(void);

// Calls the bridge's drain_input and get_gamepad, and returns their status.
int fake_fork_input_drain(pp_wine_input_event_t *events, uint32_t capacity, uint32_t *count,
                          uint32_t *lost);
int fake_fork_input_gamepad(uint32_t slot, pp_wine_gamepad_t *gamepad);

// Calls the bridge's take_steam_token, and returns its status.
int fake_fork_take_steam_token(char *buffer, uint32_t capacity, uint32_t *size);

// What the session said of the title's programs: "install=<folder> blocked=<paths>
// helpers=<paths> shares=<the title's>/<any other's>/<a helper's>", each path followed by a
// semicolon, with - for a folder or a list that was not given.
const char *fake_fork_policy_report(void);

// The kind that the launch gave its program, a WINE_PANEPORT_PROGRAM_ value.
int fake_fork_launch_kind(void);

// In the modes of a launcher, on the calling thread. The first registers a process that parent
// starts, with its role, and returns the status of the bridge's register_process. The next two
// report the start and the end of a process, and return 1, or 0 for a report that the fork never
// makes: about a process that the fake does not know, or the end of one that ended already. The
// last has the server report the process as left behind at the session's end, whatever the handle
// is.
int fake_fork_register_process(uint64_t parent, uint32_t role, uint64_t *process);
int fake_fork_start_process(uint64_t process);
int fake_fork_end_process(uint64_t process, uint32_t exit_code);
int fake_fork_leave_process(uint64_t process);

// In the modes of a launcher: has the next calls of process_terminate, as many as calls says,
// answer that the runtime does not know the process, and returns 1. With ended, the process of the
// first of them ends by itself before that, with the exit code FAKE_FORK_OWN_EXIT_CODE.
int fake_fork_refuse_ends(uint32_t calls, int ended);

// In the modes of a launcher: waits up to a minute until the launched process has reported its end;
// 1 when it has, else 0.
int fake_fork_launched_ended(void);

// In the modes of a launcher: ends the session by itself, as the fork's server does once no process
// is left that keeps it, and returns 1.
int fake_fork_end_session(void);

// In the modes of a launcher: writes into the copy of the launched process's output that stayed
// open, or closes it, and returns 1, or 0 when there is none.
int fake_fork_write_output(const char *text);
int fake_fork_close_output(void);

// What the bridge's register_process returned when the fake's stop asked for a process in the mode
// late_process, or 1 while the stop has not run.
int fake_fork_late_process_status(void);

#endif // PANEPORT_TESTS_FAKE_WINE_FORK_EXPORTS_H
