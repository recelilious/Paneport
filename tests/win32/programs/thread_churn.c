// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// thread_churn.exe: starts 512 threads, 8 at a time, waits for each batch and closes its
// handles. Every thread adds one to a shared counter and returns, so that the case thread_churn
// ends many guest threads in one process, after which the harness counts the Mach names that they
// left (tests/runtime/README.md, dead_names_max). It takes no argument.

#include <stdio.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_CHURN_THREADS 512U
#define PP_CHURN_BATCH 8U
#define PP_CHURN_WAIT_MS 60000U

static DWORD WINAPI add_one(void *argument) {
    (void)InterlockedIncrement((volatile LONG *)argument);
    return 0;
}

// Starts one batch, waits for its threads and closes their handles. A batch that fails fails a
// check that names it, counted from 0.
static bool run_batch(struct pp_test_run *run, unsigned batch, volatile LONG *counter) {
    HANDLE threads[PP_CHURN_BATCH];
    DWORD started = 0;
    while (started < PP_CHURN_BATCH) {
        threads[started] = CreateThread(NULL, 0, add_one, (void *)counter, 0, NULL);
        if (threads[started] == NULL) {
            break;
        }
        started++;
    }
    const bool all_started = started == PP_CHURN_BATCH;
    bool ended = false;
    if (started > 0) {
        const DWORD waited = WaitForMultipleObjects(started, threads, TRUE, PP_CHURN_WAIT_MS);
        ended = waited < WAIT_OBJECT_0 + started;
    }
    for (DWORD index = 0; index < started; index++) {
        (void)CloseHandle(threads[index]);
    }
    char what[64];
    (void)snprintf(what, sizeof what, "batch %u: every thread started and ended", batch);
    if (!all_started || !ended) {
        return pp_test_check(run, false, what);
    }
    return true;
}

int main(void) {
    struct pp_test_run run = {"thread_churn", 0U, false};
    volatile LONG counter = 0;
    for (unsigned batch = 0; batch < PP_CHURN_THREADS / PP_CHURN_BATCH; batch++) {
        if (!run_batch(&run, batch, &counter)) {
            return pp_test_finish(&run, 0);
        }
    }
    if (pp_test_check(&run, InterlockedCompareExchange(&counter, 0, 0) == (LONG)PP_CHURN_THREADS,
                      "the counter is 512")) {
        pp_test_line(&run, "thread_churn: %u threads started and ended", PP_CHURN_THREADS);
    }
    return pp_test_finish(&run, 0);
}
