// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// vectored.exe, the exception program for both targets: faults, breakpoints, single steps and
// raised exceptions, caught by a vectored handler or by the handlers of Windows' own functions. An
// argument from 0 to 255 sets the exit code of a passing run.

#include "test_output.h"
#include "vectored_check.h"

int main(int argc, char **argv) {
    struct pp_test_run run = {"vectored", 0U, false};
    int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_test_line(&run, "vectored: an %s build", PP_TEST_ARCHITECTURE);
    pp_vectored_check(&run, "vectored");
    return pp_test_finish(&run, exit_code);
}
