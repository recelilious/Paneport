// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// jit.exe: code that the program generates, patches and faults in at run time, as games with a
// JIT compiler do. Each of its 16 checks prints one line. "--only <names>" runs only the checks of
// a comma-separated list and "--skip <names>" all others, so that a case can leave a check out
// with a recorded reason; each check that does not run prints "jit: <name>: skipped".

#include "jit_check.h"
#include "test_output.h"

int main(int argc, char **argv) {
    struct pp_test_run run = {"jit", 0U, false};
    pp_test_line(&run, "jit: an %s build", PP_TEST_ARCHITECTURE);
    const bool hung = pp_jit_run(&run, "jit", argc, argv);
    const int exit_code = pp_test_finish(&run, 0);
    if (hung) {
        // A check that passed its bound was ended with TerminateThread, which may have left a
        // lock of the process held that the C runtime's exit would wait for.
        pp_jit_end_process(exit_code);
    }
    return exit_code;
}
