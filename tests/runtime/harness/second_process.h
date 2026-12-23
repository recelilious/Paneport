// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The second process of a case with "second_process" (case_file.h): a program that the harness's
// child starts in the running session with the Wine fork's own launch, beside the program that
// pp_process_launch started. The host starts one program in a session and refuses another, so such
// a case is what shows that the fork runs several Windows processes in one Unix process.
//
// The module starts the second process as often as the case says, each time once the last one has
// ended, waits for each end with the fork's query, and compares the exit code and the output with
// what the case expects. It gets the fork's entry points and the step of its waits from its caller,
// so that test_second_process can stand in for the fork. Every function here runs on the caller's
// one thread.

#ifndef PP_HARNESS_SECOND_PROCESS_H
#define PP_HARNESS_SECOND_PROCESS_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <wine/paneport.h>

#include "expected.h"

// The handle of the first launch; every later one gets the next number. The host numbers its own
// processes from 1.
#define PP_SECOND_PROCESS_HANDLE 1000U

// How many processes the fork's table holds beside the case's program: it has 64 slots, of which
// the session's own record takes one and the program another. A slot keeps the exit code of its
// process until a later process needs the slot, so a case with more launches than this shows that
// the fork gives a slot out again (check_first_slot).
#define PP_SECOND_PROCESS_SLOTS 62U

// The file in the case's log folder that takes the output of the second process. Each launch
// empties it, so that it holds the last one's.
#define PP_SECOND_PROCESS_OUTPUT "second-stdout.txt"

// The size of the message of a failure, which may hold the message of a comparison.
#define PP_SECOND_PROCESS_ERROR_SIZE (PP_COMPARISON_MESSAGE_SIZE + 256U)

// What the module calls: the fork's entry points, which wine/paneport.h describes, and one step of
// a wait, which gets context. The step returns NULL when the wait goes on, or says why it must end,
// as in "the case's time was over".
typedef struct pp_second_calls_t {
    wine_paneport_process_launch_t launch;
    wine_paneport_process_query_t query;
    const char *(*wait)(void *context);
    void *context;
} pp_second_calls_t;

// The second process of one run.
typedef struct pp_second_process_t {
    // Its program as a Windows path, and its arguments: strings that each end with a NUL, with an
    // empty one after the last, or NULL.
    const char *program;
    const char *arguments;
    // The absolute path of the file that takes its output, and the descriptor that takes its error
    // output.
    const char *output_path;
    int error_output;
    // The exit code and the output that each launch must have.
    int exit_code;
    const pp_expected_t *expected;
    unsigned launches;
} pp_second_process_t;

// Starts the second process, waits for its end and judges it, as often as its launches say. Returns
// true when every one of them ended as expected; otherwise it stops at the first that did not and
// writes why into error, with the number of the launch when there are several. After more than
// PP_SECOND_PROCESS_SLOTS launches the fork must not know the first of them any more.
bool pp_second_process_run(const pp_second_process_t *second, const pp_second_calls_t *calls,
                           char *error, size_t error_size);

// Checks that the fork's query says of the process with this handle what the fork's report to the
// host said: that it has ended, with exit_code. Otherwise it writes what the query said into error
// and returns false.
bool pp_second_process_check_end(const pp_second_calls_t *calls, uint64_t handle,
                                 uint32_t exit_code, char *error, size_t error_size);

#endif
