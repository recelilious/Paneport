// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// memory.exe: the physical memory that Windows reports (stage S6.3.2). It prints what each call
// that reports physical memory gives and checks that they agree. In the harness's case memory, the
// runtime reports what the host derived from the harness's memory stub, which the expected output
// holds. An argument from 0 to 255 sets the exit code of a passing run.

#include "memory_check.h"
#include "test_output.h"

int main(int argc, char **argv) {
    struct pp_test_run run = {"memory", 0U, false};
    int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_test_line(&run, "memory: an %s build", PP_TEST_ARCHITECTURE);
    pp_memory_report(&run, "memory");
    return pp_test_finish(&run, exit_code);
}
