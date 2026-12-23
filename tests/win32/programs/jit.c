// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// jit.exe: code that the program generates, patches and faults in at run time, as games with a
// JIT compiler do. Each of its 18 checks, 14 in an i686 program, prints one line. "--only <names>"
// runs only the checks of a comma-separated list and "--skip <names>" all others, so that a case
// can leave a check out with a recorded reason; each check that does not run prints "jit: <name>:
// skipped".

#include "block_cache_files.h"
#include "jit_check.h"
#include "test_output.h"

int main(int argc, char **argv) {
    struct pp_test_run run = {"jit", 0U, false};
    static struct pp_kept_cache cache;
    const char *const kept = pp_kept_cache_argument(&argc, argv);
    pp_test_line(&run, "jit: an %s build", PP_TEST_ARCHITECTURE);
    const bool watched = pp_kept_cache_begin(&run, kept, &cache);
    const bool hung = pp_jit_run(&run, "jit", argc, argv);
    if (watched) {
        pp_kept_cache_end(&run, &cache);
    }
    const int exit_code = pp_test_finish(&run, 0);
    if (hung) {
        // The thread of a check that hung still runs and may hold a lock of the process that the C
        // runtime's exit would wait for.
        pp_jit_end_process(exit_code);
    }
    return exit_code;
}
