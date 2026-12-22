// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What a case of dockhost_test.exe plays. The case names a scenario in the environment variable
// PANEPORT_DOCK_SCENARIO, and both the test build and the stub client read it from there, as
// they share no other channel. Without the variable the whole way succeeds.

#ifndef PP_STUB_SCENARIO_H
#define PP_STUB_SCENARIO_H

#include <stdbool.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// The token of the tests. It belongs to nobody, and no output may hold it.
#define PP_STUB_TOKEN "paneport-test-token.not-a-real-one.0123456789"

// The token that the harness gives the native host in a case with steam_token (set_steam_token of
// tests/runtime/harness/single_child.c): its size, and the letters that repeat in it.
#define PP_STUB_SESSION_TOKEN_SIZE 1234U
#define PP_STUB_SESSION_TOKEN_LETTERS 26U
#define PP_STUB_SESSION_TOKEN_STEP 7U

// The exit code with which the stub ends the process itself. The Dock host has no such code.
#define PP_STUB_OWN_CODE 9

#define PP_STUB_SCENARIO_VARIABLE "PANEPORT_DOCK_SCENARIO"
#define PP_STUB_SCENARIO_MAX 32U

// Every scenario. Those of the first group are played by the test build, the others by the stub.
#define PP_STUB_SCENARIOS                                                                          \
    "success", "no_token", "token_failed", "client_missing", "client_changed", "client_longer",    \
        "client_incomplete", "part_missing", "session_token",                                      \
                                                                                                   \
        "load_blocks", "open_refused", "open_blocks", "close_refused", "close_blocks",             \
        "sign_in_not_taken", "sign_in_refused", "sign_in_silent", "sign_in_blocks",                \
        "sign_in_elsewhere", "license_refused", "license_silent", "license_unknown_answer",        \
        "prepare_refused", "prepare_silent", "launch_not_taken", "launch_refused",                 \
        "launch_silent", "sign_off_blocks", "license_crashes", "detach_blocks",                    \
        "detach_changes_code", "open_refused_detach_blocks", "sign_in_exits",                      \
        "sign_in_exits_in_thread", "sign_in_exits_late", "sign_in_faults",                         \
        "sign_in_faults_in_thread"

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

#endif
