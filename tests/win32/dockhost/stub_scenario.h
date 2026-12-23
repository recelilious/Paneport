// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What a case of dockhost_test.exe plays. The case names a scenario in the environment variable
// PANEPORT_DOCK_SCENARIO, and both the test build and the stub client read it from there, as
// they share no other channel. Without the variable the whole way succeeds.

#ifndef PP_STUB_SCENARIO_H
#define PP_STUB_SCENARIO_H

#include <stdbool.h>
#include <stdio.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// The name and the token of the tests. They belong to nobody, and no output may hold either.
#define PP_STUB_NAME "paneport-test-name.nobody"
#define PP_STUB_TOKEN "paneport-test-token.not-a-real-one.0123456789"

// The payload that the harness gives the native host in a case with steam_token (set_steam_token of
// tests/runtime/harness/single_child.c): the lengths of its two texts, and the letters that repeat
// in it. A letter follows from its place in the whole payload.
#define PP_STUB_SESSION_NAME_LENGTH 24U
#define PP_STUB_SESSION_TOKEN_LENGTH 1200U
#define PP_STUB_SESSION_TOKEN_LETTERS 26U
#define PP_STUB_SESSION_TOKEN_STEP 7U

// The exit code with which the stub ends the process itself. The Dock host has no such code.
#define PP_STUB_OWN_CODE 9

#define PP_STUB_SCENARIO_VARIABLE "PANEPORT_DOCK_SCENARIO"
#define PP_STUB_SCENARIO_MAX 32U

// Every scenario. Those of the first group are played by the test build, the others by the stub.
// In the third group the session ends, and the test build has an event for it (session_end.h). The
// last group is played in the session of the mode --second-round (stub_session.c).
#define PP_STUB_SCENARIOS                                                                          \
    "success", "no_token", "token_failed", "client_missing", "client_changed", "client_longer",    \
        "client_incomplete", "part_missing", "session_token", "payload_damaged", "port_partial",   \
                                                                                                   \
        "load_blocks", "open_refused", "open_blocks", "close_refused", "close_blocks",             \
        "sign_in_not_taken", "sign_in_refused", "sign_in_silent", "sign_in_blocks",                \
        "sign_in_elsewhere", "license_refused", "license_silent", "license_unknown_answer",        \
        "prepare_refused", "prepare_silent", "launch_not_taken", "launch_refused",                 \
        "launch_silent", "sign_off_blocks", "license_crashes", "detach_blocks",                    \
        "detach_changes_code", "open_refused_detach_blocks", "sign_in_exits",                      \
        "sign_in_exits_in_thread", "sign_in_exits_late", "sign_in_faults",                         \
        "sign_in_faults_in_thread", "close_faults", "output_filled", "output_filled_aside",        \
        "object_unreadable", "table_elsewhere", "entry_first_elsewhere", "entry_middle_elsewhere", \
        "entry_last_elsewhere", "entry_in_data", "table_short",                                    \
                                                                                                   \
        "end_never", "end_unusable", "end_at_once", "end_with_token", "end_in_load",               \
        "end_in_load_blocks", "end_in_open", "end_in_open_refused", "end_in_sign_in",              \
        "end_in_sign_in_not_taken", "end_in_sign_in_blocks", "end_in_sign_in_answer",              \
        "end_in_license", "end_in_prepare", "end_before_launch", "end_in_launch", "end_in_title",  \
        "end_in_sign_off", "end_in_sign_off_refused", "end_in_sign_off_blocks",                    \
        "end_in_close_blocks", "end_at_limit", "end_twice", "end_by_harness",                      \
                                                                                                   \
        "c2_no_user", "c2_no_pipe", "c2_blocks", "c10_no", "c10_blocks_total", "c11_none",         \
        "c11_unreadable", "c11_long", "c11_other", "c11_unprintable", "close_open_yes", "c3_none", \
        "c3_table", "c3_entry", "c3_short", "c4_none", "c4_entry", "c5_none", "c5_object",         \
        "c6_none", "c6_table", "c7_none", "c7_entry", "events_none", "events_unknown",             \
        "x2_endless", "x2_blocks", "x2_faults", "x3_blocks", "b1_overrun", "b1_unreadable",        \
        "b1_negative", "sizes_e2", "sizes_e14", "h4_none", "h4_unended", "h4_other", "h4_no_utf8", \
        "h4_spelled", "h5_other", "h5_other_build", "h5_wide", "h5_address", "u3_yes",             \
        "u3_yes_c13_blocks", "u3_yes_c13_no", "u4_off", "u4_connected", "u4_signing_in",           \
        "u4_large", "u15_yes", "u16_one", "u20_none", "u20_empty", "u20_same", "u20_beside",       \
        "u20_above", "u22_other", "u22_longer", "u22_silent", "u22_blocks", "u22_faults",          \
        "a2_zero", "a2_many", "a3_other", "a3_unended", "a3_zero_counted", "a3_length_other",      \
        "c13_no", "c13_blocks"

struct pp_stub_scenario {
    char name[PP_STUB_SCENARIO_MAX];
};

// Reads the scenario, "success" without the variable. A value that does not fit reads as "".
static inline struct pp_stub_scenario pp_stub_scenario_read(void) {
    struct pp_stub_scenario scenario = {"success"};
    char value[PP_STUB_SCENARIO_MAX];
    const DWORD length =
        GetEnvironmentVariableA(PP_STUB_SCENARIO_VARIABLE, value, PP_STUB_SCENARIO_MAX);
    if (length >= PP_STUB_SCENARIO_MAX) {
        scenario.name[0] = '\0';
    } else if (length > 0U) {
        memcpy(scenario.name, value, length + 1U);
    }
    return scenario;
}

static inline bool pp_stub_scenario_is(const struct pp_stub_scenario *scenario, const char *name) {
    return strcmp(scenario->name, name) == 0;
}

// Whether the test build has an event of the session's end.
static inline bool pp_stub_scenario_ends(const struct pp_stub_scenario *scenario) {
    return strncmp(scenario->name, "end_", 4U) == 0;
}

// The event of the session's end: the test build makes it and the stub sets it. The name holds the
// process, since cases may run side by side.
#define PP_STUB_END_NAME_MAX 64U

static inline void pp_stub_end_name(char name[PP_STUB_END_NAME_MAX]) {
    (void)snprintf(name, PP_STUB_END_NAME_MAX, "paneport-dock-test-session-end-%lu",
                   (unsigned long)GetCurrentProcessId());
}

#endif
