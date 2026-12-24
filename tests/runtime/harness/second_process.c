// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "second_process.h"

#include <errno.h>
#include <fcntl.h>
#include <inttypes.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

#include "case_file.h"
#include "paneport/wine_bridge.h"
#include "run_result.h"

// The most output of a second process that is read; a program of such a case prints far less.
#define PP_SECOND_OUTPUT_LIMIT ((size_t)1024U * 1024U)

// The size of a reason without the message of a comparison, such as the one for an exit code.
#define PP_SECOND_REASON_SIZE 160U

// The name of a status of the fork's entry points.
static const char *status_name(int32_t status) {
    switch (status) {
    case PP_WINE_OK:
        return "PP_WINE_OK";
    case PP_WINE_E_INVALID_ARGUMENT:
        return "PP_WINE_E_INVALID_ARGUMENT";
    case PP_WINE_E_OUT_OF_MEMORY:
        return "PP_WINE_E_OUT_OF_MEMORY";
    case PP_WINE_E_IO:
        return "PP_WINE_E_IO";
    case PP_WINE_E_UNSUPPORTED:
        return "PP_WINE_E_UNSUPPORTED";
    case PP_WINE_E_BUSY:
        return "PP_WINE_E_BUSY";
    case PP_WINE_E_SYSTEM:
        return "PP_WINE_E_SYSTEM";
    default:
        return "an unknown status";
    }
}

// Asks the fork for the state of a process. Fails for a status other than PP_WINE_OK and for a
// state that wine/paneport.h does not name.
static bool query(const pp_second_calls_t *calls, uint64_t handle,
                  struct wine_paneport_process_state *state, char *error, size_t error_size) {
    memset(state, 0, sizeof *state);
    state->struct_size = (uint32_t)sizeof *state;
    const int32_t status = calls->query(handle, state);
    if (status != PP_WINE_OK) {
        (void)snprintf(error, error_size, "the runtime's query of it returned %s (%" PRId32 ")",
                       status_name(status), status);
        return false;
    }
    if (state->state < WINE_PANEPORT_PROCESS_STARTING ||
        state->state > WINE_PANEPORT_PROCESS_EXITED) {
        (void)snprintf(error, error_size, "the runtime's query of it gave the state %" PRIu32,
                       state->state);
        return false;
    }
    return true;
}

// Starts the second process under handle, with its output into the emptied file.
static bool launch(const pp_second_process_t *second, const pp_second_calls_t *calls,
                   uint64_t handle, char *error, size_t error_size) {
    const int output = open(second->output_path, O_WRONLY | O_CREAT | O_TRUNC | O_CLOEXEC, 0644);
    if (output < 0) {
        char reason[128] = "unknown error";
        (void)strerror_r(errno, reason, sizeof reason);
        (void)snprintf(error, error_size, "the file for its output could not be opened: %s",
                       reason);
        return false;
    }
    const struct wine_paneport_launch request = {
        .struct_size = (uint32_t)sizeof(struct wine_paneport_launch),
        .stdin_fd = -1,
        .stdout_fd = output,
        .stderr_fd = second->error_output,
        .process = handle,
        .program_folder = NULL,
        .program = second->program,
        .arguments = second->arguments,
    };
    const int32_t status = calls->launch(&request);
    // The fork duplicated what it keeps.
    (void)close(output);
    if (status != PP_WINE_OK) {
        (void)snprintf(error, error_size, "the runtime's launch of it returned %s (%" PRId32 ")",
                       status_name(status), status);
        return false;
    }
    return true;
}

// Waits until the process has ended, and gives its exit code.
static bool wait_for_end(const pp_second_calls_t *calls, uint64_t handle, uint32_t *exit_code,
                         char *error, size_t error_size) {
    for (;;) {
        struct wine_paneport_process_state state;
        if (!query(calls, handle, &state, error, error_size)) {
            return false;
        }
        if (state.state == WINE_PANEPORT_PROCESS_EXITED) {
            *exit_code = state.exit_code;
            return true;
        }
        const char *stopped = calls->wait(calls->context);
        if (stopped != NULL) {
            (void)snprintf(error, error_size, "%s before it ended; it was %s", stopped,
                           state.state == WINE_PANEPORT_PROCESS_STARTING ? "starting" : "running");
            return false;
        }
    }
}

// Compares the output in the file with the expected lines.
static bool compare_output(const pp_second_process_t *second, char *error, size_t error_size) {
    char ignored[PP_SECOND_REASON_SIZE];
    size_t length = 0U;
    char *output =
        pp_read_file(second->output_path, PP_SECOND_OUTPUT_LIMIT, &length, ignored, sizeof ignored);
    if (output == NULL) {
        // The reader's own message names the path, which the logs leave out.
        (void)snprintf(error, error_size, "its output could not be read, or is above 1 MiB");
        return false;
    }
    pp_comparison_t comparison;
    pp_expected_compare(second->expected, output, length, &comparison);
    free(output);
    if (!comparison.matches) {
        (void)snprintf(error, error_size, "%s", comparison.message);
        return false;
    }
    return true;
}

// Judges a process that has ended. A wrong exit code and a wrong output are both named, because the
// output is what says why a test program returned another code.
static bool judge(const pp_second_process_t *second, uint32_t exit_code, char *error,
                  size_t error_size) {
    char code[PP_SECOND_REASON_SIZE] = "";
    char output[PP_COMPARISON_MESSAGE_SIZE] = "";
    const bool code_matches =
        pp_run_result_exit_code_matches(exit_code, second->exit_code, code, sizeof code);
    const bool output_matches = compare_output(second, output, sizeof output);
    if (code_matches && output_matches) {
        return true;
    }
    if (code_matches) {
        (void)snprintf(error, error_size, "%s", output);
    } else {
        (void)snprintf(error, error_size, "it %s%s%s", code, output_matches ? "" : "; ", output);
    }
    return false;
}

// Checks, after more launches than the fork's table holds beside the case's program, that the slot
// of the first of them went to a later one: the fork no longer knows it.
static bool check_first_slot(const pp_second_process_t *second, const pp_second_calls_t *calls,
                             char *error, size_t error_size) {
    if (second->launches <= PP_SECOND_PROCESS_SLOTS) {
        return true;
    }
    struct wine_paneport_process_state state = {.struct_size = (uint32_t)sizeof state};
    const int32_t status = calls->query(PP_SECOND_PROCESS_HANDLE, &state);
    if (status != PP_WINE_E_INVALID_ARGUMENT) {
        (void)snprintf(error, error_size,
                       "the runtime's query of the first of %u launches of the second process "
                       "returned %s (%" PRId32 ") and not PP_WINE_E_INVALID_ARGUMENT, so no slot "
                       "of its table was given out again",
                       second->launches, status_name(status), status);
        return false;
    }
    return true;
}

bool pp_second_process_run(const pp_second_process_t *second, const pp_second_calls_t *calls,
                           char *error, size_t error_size) {
    for (unsigned index = 0U; index < second->launches; index++) {
        char reason[PP_COMPARISON_MESSAGE_SIZE + PP_SECOND_REASON_SIZE] = "";
        const uint64_t handle = PP_SECOND_PROCESS_HANDLE + (uint64_t)index;
        uint32_t exit_code = 0U;
        if (launch(second, calls, handle, reason, sizeof reason) &&
            wait_for_end(calls, handle, &exit_code, reason, sizeof reason) &&
            judge(second, exit_code, reason, sizeof reason)) {
            continue;
        }
        if (second->launches == 1U) {
            (void)snprintf(error, error_size, "the second process: %s", reason);
        } else {
            (void)snprintf(error, error_size, "the second process, launch %u of %u: %s", index + 1U,
                           second->launches, reason);
        }
        return false;
    }
    return check_first_slot(second, calls, error, error_size);
}

bool pp_second_process_check_end(const pp_second_calls_t *calls, uint64_t handle,
                                 uint32_t exit_code, char *error, size_t error_size) {
    char reason[PP_SECOND_REASON_SIZE] = "";
    struct wine_paneport_process_state state;
    if (!query(calls, handle, &state, reason, sizeof reason)) {
        (void)snprintf(error, error_size, "the case's program: %s", reason);
        return false;
    }
    if (state.state != WINE_PANEPORT_PROCESS_EXITED) {
        (void)snprintf(error, error_size,
                       "the case's program: the runtime reported its end, but its query says that "
                       "it is %s",
                       state.state == WINE_PANEPORT_PROCESS_STARTING ? "starting" : "running");
        return false;
    }
    if (state.exit_code != exit_code) {
        (void)snprintf(error, error_size,
                       "the case's program: the runtime reported exit code %" PRIu32
                       ", but its query says %" PRIu32,
                       exit_code, state.exit_code);
        return false;
    }
    return true;
}
