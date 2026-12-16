// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// console.exe, the console test program and L4's sample program: a greeting that names the
// architecture, then the CPU feature, checksum, structured exception handling and thread checks,
// and the result line. An optional argument sets the exit code that a passing run returns.
//
// With --session as its first argument it runs no check. It prints what it was started with, for
// the harness's session configuration case (S6.5.4): each argument, its working directory and the
// variables of its allow list.

#include "checksum_check.h"
#include "cpu_check.h"
#include "seh_check.h"
#include "test_output.h"
#include "threads_check.h"

#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_SESSION_ARGUMENT "--session"

// Room for a directory or a variable's value, which the case keeps short.
#define PP_SESSION_TEXT_SIZE 256U

// The variables that a session configuration sets and the program prints. A name belongs here
// when the app may set it: the locale of the app's settings and the load order of XInput
// (docs/design/session-flow.md section 4). The environment allow list of
// compat/schema/title.schema.json is empty.
static const char *const k_session_variables[] = {"LANG", "LC_ALL", "WINEDLLOVERRIDES"};

static void print_session(struct pp_test_run *run, int argc, char *const *argv) {
    for (int index = 1; index < argc; index++) {
        pp_test_line(run, "session: argument %d: %s", index, argv[index]);
    }

    char text[PP_SESSION_TEXT_SIZE];
    const DWORD length = GetCurrentDirectoryA((DWORD)sizeof text, text);
    if (pp_test_check(run, length > 0U, "the working directory is read") &&
        pp_test_check(run, length < sizeof text, "the working directory fits")) {
        pp_test_line(run, "session: working directory: %s", text);
    }

    const size_t count = sizeof k_session_variables / sizeof k_session_variables[0];
    for (size_t index = 0U; index < count; index++) {
        const char *name = k_session_variables[index];
        const DWORD size = GetEnvironmentVariableA(name, text, (DWORD)sizeof text);
        if (size == 0U) {
            pp_test_line(run, "session: environment: %s is not set", name);
        } else if (pp_test_check(run, size < sizeof text, "the variable fits")) {
            pp_test_line(run, "session: environment: %s=%s", name, text);
        }
    }
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"console", 0U, false};
    if (argc > 1 && strcmp(argv[1], PP_SESSION_ARGUMENT) == 0) {
        print_session(&run, argc, argv);
        return pp_test_finish(&run, 0);
    }
    int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_test_line(&run, "console: hello from an %s build", PP_TEST_ARCHITECTURE);
    pp_cpu_report(&run, "cpu");
    pp_checksum_report(&run);
    pp_seh_basic(&run, "seh");
    pp_threads_report(&run, "threads", false);
    return pp_test_finish(&run, exit_code);
}
