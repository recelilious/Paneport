// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_suspend.exe, the program of the cases remote_suspend and x86_remote_suspend (S7.0.4,
// docs/design/wow64.md section 4): a process whose memory another one changes suspends its own
// threads.
//
//   proc_suspend.exe work
//
// Wine tells a translator about memory that another process allocates, protects or frees with two
// notes, one from before the change and one from after it. Any thread of the process takes up the
// notes that wait, so the two can reach different threads. A translator that locks something in the
// first and unlocks it in the second then has a thread that keeps its lock, or that never stops
// when it is suspended.
//
// There are two children, one after another. Each has two threads that make one system call after
// another, and a third that suspends them in turn, reads where they stand, allocates memory and
// resumes them. The parent changes the first child's memory before the suspensions and the second
// child's during them.

#include <stdbool.h>
#include <stddef.h>
#include <string.h>

#include <windows.h>

#include "child_process.h"
#include "test_output.h"

#define PROGRAM "proc_suspend"

#define SUSPENDED_CODE 23U
#define WORKERS 2U
#define SUSPENSIONS 1000
#define CHANGES 300U
#define CHANGED_BYTES ((SIZE_T)64U * 1024U)

// What a child and its parent tell each other.
struct report {
    volatile LONG may_suspend;
    volatile LONG changes_done;
    volatile LONG suspensions;
};

_Static_assert(sizeof(struct report) <= PP_CHILD_PAGE_BYTES, "the report fits the child's page");

// ---- the child ----

static volatile LONG g_stop;
static volatile LONG g_calls[WORKERS];

static DWORD WINAPI call_without_pause(LPVOID parameter) {
    volatile LONG *calls = parameter;
    while (InterlockedCompareExchange(&g_stop, 0, 0) == 0) {
        Sleep(0U);
        (void)InterlockedIncrement(calls);
    }
    return 0U;
}

static bool suspend_once(HANDLE thread) {
    CONTEXT context = {.ContextFlags = CONTEXT_CONTROL};
    if (SuspendThread(thread) == (DWORD)-1) {
        return false;
    }
    const bool read = GetThreadContext(thread, &context) != FALSE;
    void *memory = VirtualAlloc(NULL, CHANGED_BYTES, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    const bool allocated = (memory != NULL && VirtualFree(memory, 0U, MEM_RELEASE) != FALSE) != 0;
    return (ResumeThread(thread) != (DWORD)-1 && read && allocated) != 0;
}

static int child_suspend(const struct pp_child_self *self) {
    struct report *report = self->page;
    HANDLE workers[WORKERS] = {NULL};
    for (unsigned index = 0U; index < WORKERS; index++) {
        workers[index] =
            CreateThread(NULL, 0U, call_without_pause, (LPVOID)&g_calls[index], 0U, NULL);
        if (workers[index] == NULL) {
            return PP_CHILD_EXIT_SETUP;
        }
        while (InterlockedCompareExchange(&g_calls[index], 0, 0) == 0) {
            Sleep(1U);
        }
    }
    if (!pp_child_self_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    while (InterlockedCompareExchange(&report->may_suspend, 0, 0) == 0) {
        if (pp_child_self_over(self)) {
            return PP_CHILD_EXIT_ORPHAN;
        }
        Sleep(1U);
    }
    // A child that ended before the last change would fail the parent's call.
    for (unsigned round = 0U;
         round < SUSPENSIONS || InterlockedCompareExchange(&report->changes_done, 0, 0) == 0;
         round++) {
        if (pp_child_self_over(self)) {
            return PP_CHILD_EXIT_ORPHAN;
        }
        if (!suspend_once(workers[round % WORKERS])) {
            return PP_CHILD_EXIT_SETUP;
        }
        (void)InterlockedIncrement(&report->suspensions);
    }
    (void)InterlockedExchange(&g_stop, 1);
    return WaitForMultipleObjects(WORKERS, workers, TRUE, PP_CHILD_END_BOUND_MS) == WAIT_OBJECT_0
               ? (int)SUSPENDED_CODE
               : PP_CHILD_EXIT_ORPHAN;
}

// ---- the parent ----

static bool change_memory(HANDLE process) {
    DWORD old = 0U;
    void *memory =
        VirtualAllocEx(process, NULL, CHANGED_BYTES, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    return (memory != NULL &&
            VirtualProtectEx(process, memory, CHANGED_BYTES, PAGE_READONLY, &old) != FALSE &&
            VirtualFreeEx(process, memory, 0U, MEM_RELEASE) != FALSE) != 0;
}

static bool change_and_watch(struct pp_test_run *run, struct pp_child *child, unsigned number,
                             bool meanwhile) {
    if (!pp_child_start(run, child, "suspend-child", number, NULL) ||
        !pp_child_wait_ready(run, child)) {
        return false;
    }
    struct report *report = child->page;
    if (meanwhile) {
        (void)InterlockedExchange(&report->may_suspend, 1);
    }
    bool changed = true;
    for (unsigned round = 0U; round < CHANGES && changed; round++) {
        changed = change_memory(child->process);
    }
    if (!pp_test_check(run, changed, "the parent changes the child's memory")) {
        return false;
    }
    (void)InterlockedExchange(&report->changes_done, 1);
    (void)InterlockedExchange(&report->may_suspend, 1);
    return (pp_test_check(run, pp_wait_for_count(child->process, &report->suspensions, SUSPENSIONS),
                          "the child suspends its threads") &&
            pp_child_ends_with(run, child, SUSPENDED_CODE)) != 0;
}

static bool run_child(struct pp_test_run *run, unsigned number, bool meanwhile, const char *when) {
    struct pp_child child;
    const bool good = change_and_watch(run, &child, number, meanwhile);
    pp_child_release(&child);
    if (good) {
        pp_test_line(run, PROGRAM ": a child suspended its threads %s its parent's changes", when);
    }
    return good;
}

int main(int argc, char **argv) {
    if (argc >= 2 && strcmp(argv[1], "suspend-child") == 0) {
        struct pp_child_self self;
        if (!pp_child_self_open(&self, PROGRAM, argc, argv)) {
            return PP_CHILD_EXIT_SETUP;
        }
        return child_suspend(&self);
    }

    struct pp_test_run run = {PROGRAM, 0U, false};
    if (pp_test_check(&run, (argc == 2 && strcmp(argv[1], "work") == 0) != 0,
                      "the argument is work")) {
        (void)(run_child(&run, 1U, false, "after") && run_child(&run, 2U, true, "during"));
    }
    return pp_test_finish(&run, 0);
}
