// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// threads.exe: interlocked updates, a critical section, events, the clocks, misaligned accesses
// from a second thread, one worker suspended, its context changed, then resumed, and a thread
// that loops on a syscall suspended again and again, each on a line of its own with its counts.
// With the argument "stress" it runs only the stress form of the syscall loop instead, for the
// case threads_stress, and with "priorities" only the checks of thread priorities, for the case
// thread_priorities; any other argument is the exit code of a passing run.

#include <string.h>

#include "block_cache_files.h"
#include "priority_check.h"
#include "test_output.h"
#include "threads_check.h"

int main(int argc, char **argv) {
    struct pp_test_run run = {"threads", 0U, false};
    if (argc == 2 && strcmp(argv[1], "stress") == 0) {
        pp_test_line(&run, "threads: an %s build", PP_TEST_ARCHITECTURE);
        pp_threads_stress(&run, "threads");
        return pp_test_finish(&run, 0);
    }
    if (argc == 2 && strcmp(argv[1], "priorities") == 0) {
        pp_test_line(&run, "threads: an %s build", PP_TEST_ARCHITECTURE);
        pp_priority_report(&run, "threads");
        return pp_test_finish(&run, 0);
    }
    static struct pp_kept_cache cache;
    const char *const kept = pp_kept_cache_argument(&argc, argv);
    int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_test_line(&run, "threads: an %s build", PP_TEST_ARCHITECTURE);
    const bool watched = pp_kept_cache_begin(&run, kept, &cache);
    pp_threads_report(&run, "threads", true);
    if (watched) {
        pp_kept_cache_end(&run, &cache);
    }
    return pp_test_finish(&run, exit_code);
}
