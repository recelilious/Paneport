// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "priority_check.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_PRIORITY_WAIT_MS 30000U
#define PP_PRIORITY_COUNT(values) (sizeof(values) / sizeof(values)[0])

// The changes that a thread makes to its own priority. The first one of each class of the host is
// the one that the runtime's log names, so the case thread_priorities depends on the order.
static const int k_own_priorities[] = {
    THREAD_PRIORITY_HIGHEST,      THREAD_PRIORITY_TIME_CRITICAL, THREAD_PRIORITY_NORMAL,
    THREAD_PRIORITY_ABOVE_NORMAL, THREAD_PRIORITY_BELOW_NORMAL,  THREAD_PRIORITY_LOWEST,
    THREAD_PRIORITY_IDLE,         THREAD_PRIORITY_NORMAL,
};

// The changes that another thread makes. Each asks for another class than the one before it, and
// the first for another than a thread starts with. HIGHEST is missing, because the thread sets it
// for itself afterwards: then the first line of the runtime's log about that importance comes from
// a thread that lost its class.
static const int k_other_priorities[] = {
    THREAD_PRIORITY_LOWEST,
    THREAD_PRIORITY_BELOW_NORMAL,
    THREAD_PRIORITY_NORMAL,
};

// A thread that says it is ready and waits for release, then sets its own priority. The other
// thread changes its priority only once it is ready: Wine keeps a priority that is set earlier for
// the thread's start, and the runtime would see only the last one. own_read is what the thread
// read back, or THREAD_PRIORITY_ERROR_RETURN when the wait or the change failed.
struct waiting_thread {
    HANDLE ready;
    HANDLE release;
    int own_read;
};

// Sets the priority of a thread and reads it back.
static bool change_priority(HANDLE thread, int priority) {
    return (SetThreadPriority(thread, priority) != FALSE &&
            GetThreadPriority(thread) == priority) != 0;
}

static DWORD WINAPI own_worker(void *parameter) {
    unsigned *changed = parameter;
    for (size_t index = 0; index < PP_PRIORITY_COUNT(k_own_priorities); index++) {
        if (change_priority(GetCurrentThread(), k_own_priorities[index])) {
            (*changed)++;
        }
    }
    return 0;
}

static DWORD WINAPI waiting_worker(void *parameter) {
    struct waiting_thread *state = parameter;
    SetEvent(state->ready);
    if (WaitForSingleObject(state->release, PP_PRIORITY_WAIT_MS) == WAIT_OBJECT_0 &&
        SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_HIGHEST) != FALSE) {
        state->own_read = GetThreadPriority(GetCurrentThread());
    }
    return 0;
}

static DWORD WINAPI reading_worker(void *parameter) {
    int *read = parameter;
    *read = GetThreadPriority(GetCurrentThread());
    return 0;
}

// Waits for the thread and closes its handle. A thread that does not end still uses its state,
// which its caller holds, so the check ends it.
static bool end_thread(HANDLE thread) {
    const bool ended = WaitForSingleObject(thread, PP_PRIORITY_WAIT_MS) == WAIT_OBJECT_0;
    if (!ended) {
        TerminateThread(thread, 1);
        WaitForSingleObject(thread, PP_PRIORITY_WAIT_MS);
    }
    CloseHandle(thread);
    return ended;
}

static void check_own_priority(struct pp_test_run *run, const char *area) {
    unsigned changed = 0;
    HANDLE thread = CreateThread(NULL, 0, own_worker, &changed, 0, NULL);
    bool passed = pp_test_check(run, thread != NULL, "CreateThread starts the first thread");
    if (thread != NULL) {
        passed = pp_test_check(run, end_thread(thread), "the first thread ends");
    }
    if (passed) {
        passed = pp_test_check(run, changed == PP_PRIORITY_COUNT(k_own_priorities),
                               "a thread reads back each priority that it gives itself");
    }
    pp_test_line(run, "%s: own priority: %u changes: %s", area, changed, pp_test_verdict(passed));
}

// Changes the priority of the waiting thread from this one, once it is ready, and counts the
// changes that read back.
static unsigned change_from_outside(HANDLE thread, HANDLE ready) {
    unsigned changed = 0;
    if (WaitForSingleObject(ready, PP_PRIORITY_WAIT_MS) != WAIT_OBJECT_0) {
        return 0;
    }
    for (size_t index = 0; index < PP_PRIORITY_COUNT(k_other_priorities); index++) {
        if (change_priority(thread, k_other_priorities[index])) {
            changed++;
        }
    }
    return changed;
}

// Runs the waiting thread and changes its priority. Returns whether it ran to its end.
static bool run_waiting_thread(struct pp_test_run *run, struct waiting_thread *state,
                               unsigned *changed) {
    if (!pp_test_check(run, (state->ready != NULL && state->release != NULL) != 0,
                       "CreateEvent makes the two events")) {
        return false;
    }
    HANDLE thread = CreateThread(NULL, 0, waiting_worker, state, 0, NULL);
    if (!pp_test_check(run, thread != NULL, "CreateThread starts the second thread")) {
        return false;
    }
    *changed = change_from_outside(thread, state->ready);
    SetEvent(state->release);
    return pp_test_check(run, end_thread(thread), "the second thread ends");
}

static void check_other_priority(struct pp_test_run *run, const char *area) {
    struct waiting_thread state = {
        CreateEventA(NULL, TRUE, FALSE, NULL),
        CreateEventA(NULL, TRUE, FALSE, NULL),
        THREAD_PRIORITY_ERROR_RETURN,
    };
    unsigned changed = 0;
    bool passed = run_waiting_thread(run, &state, &changed);
    if (state.ready != NULL) {
        CloseHandle(state.ready);
    }
    if (state.release != NULL) {
        CloseHandle(state.release);
    }
    if (passed) {
        passed = pp_test_check(run, changed == PP_PRIORITY_COUNT(k_other_priorities),
                               "a thread reads back each priority that it gives another");
    }
    if (passed) {
        passed = pp_test_check(run, state.own_read == THREAD_PRIORITY_HIGHEST,
                               "a thread can set its own priority after another one did");
    }
    pp_test_line(run, "%s: priority from another thread: %u changes, then one of its own: %s", area,
                 changed, pp_test_verdict(passed));
}

static void check_early_priority(struct pp_test_run *run, const char *area) {
    int read = THREAD_PRIORITY_ERROR_RETURN;
    HANDLE thread = CreateThread(NULL, 0, reading_worker, &read, CREATE_SUSPENDED, NULL);
    bool passed = pp_test_check(run, thread != NULL, "CreateThread makes the third thread");
    if (thread != NULL) {
        const bool changed = change_priority(thread, THREAD_PRIORITY_BELOW_NORMAL);
        const bool resumed = ResumeThread(thread) == 1U;
        passed = pp_test_check(run, changed, "a suspended thread takes a priority");
        passed =
            (pp_test_check(run, resumed, "ResumeThread starts the third thread") && passed) != 0;
        passed = (pp_test_check(run, end_thread(thread), "the third thread ends") && passed) != 0;
    }
    if (passed) {
        passed = pp_test_check(run, read == THREAD_PRIORITY_BELOW_NORMAL,
                               "a thread starts with the priority that it got before");
    }
    pp_test_line(run, "%s: priority set before the start: %s", area, pp_test_verdict(passed));
}

bool pp_priority_report(struct pp_test_run *run, const char *area) {
    const unsigned failures = run->failures;
    check_own_priority(run, area);
    check_other_priority(run, area);
    check_early_priority(run, area);
    return run->failures == failures;
}
