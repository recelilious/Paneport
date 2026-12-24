// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_exit_busy.exe, the program of the cases exit_busy and x86_exit_busy (S7.0.4,
// docs/design/pseudo-processes.md section 10): processes that end themselves while their threads
// keep the translator busy.
//
//   proc_exit_busy.exe work
//
// ExitProcess ends the other threads wherever they are, and the last one then runs what the DLLs do
// at the end. A thread that ends in the translator with one of its locks never gives it back. If
// the last steps need that lock, the process never ends.
//
// There are ten children, one after another. In each, two threads start threads, two run code that
// is new each time, and two allocate, protect and free memory. The child calls ExitProcess in the
// midst of that, and a callback at its end does the same work once more.

#include <stdbool.h>
#include <stddef.h>
#include <string.h>

#include <windows.h>

#include "child_process.h"
#include "test_output.h"

#define PROGRAM "proc_exit_busy"

#define BUSY_CODE 24U
#define CHILDREN 10U
#define THREADS_OF_A_KIND 2U
#define BLOCK_BYTES ((SIZE_T)64U * 1024U)
#define FUNCTIONS 16U
#define FUNCTION_BYTES 16U

struct report {
    volatile LONG rounds;     // of all threads
    volatile LONG end_at;     // the round at which the child ends itself, set by the parent
    volatile LONG end_worked; // the callback did its work
};

_Static_assert(sizeof(struct report) <= PP_CHILD_PAGE_BYTES, "the report fits the child's page");

// ---- the child ----

static struct report *g_report;
static volatile LONG g_stop; // Nothing sets it: the end of the process ends the threads.
static volatile LONG g_value;

static bool change_memory(void) {
    DWORD old = 0U;
    void *memory = VirtualAlloc(NULL, BLOCK_BYTES, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    return (memory != NULL && VirtualProtect(memory, BLOCK_BYTES, PAGE_READONLY, &old) != FALSE &&
            VirtualFree(memory, 0U, MEM_RELEASE) != FALSE) != 0;
}

// Each function returns a value that no function had before, so each is new to the translator.
static bool run_new_code(void) {
    unsigned char *code =
        VirtualAlloc(NULL, BLOCK_BYTES, MEM_RESERVE | MEM_COMMIT, PAGE_EXECUTE_READWRITE);
    if (code == NULL) {
        return false;
    }
    bool good = true;
    for (size_t index = 0U; index < FUNCTIONS && good; index++) {
        unsigned char *start = code + (index * FUNCTION_BYTES);
        const LONG value = InterlockedIncrement(&g_value);
        start[0] = 0xB8U; // mov eax, value
        memcpy(start + 1, &value, sizeof(value));
        start[1U + sizeof(value)] = 0xC3U; // ret
        LONG (*function)(void) = NULL;
        memcpy((void *)&function, (const void *)&start, sizeof(function));
        good = function() == value;
    }
    return (VirtualFree(code, 0U, MEM_RELEASE) != FALSE && good) != 0;
}

static DWORD WINAPI return_at_once(LPVOID parameter) {
    (void)parameter;
    return 0U;
}

static bool start_thread(void) {
    HANDLE thread = CreateThread(NULL, 0U, return_at_once, NULL, 0U, NULL);
    return (thread != NULL && WaitForSingleObject(thread, INFINITE) == WAIT_OBJECT_0 &&
            CloseHandle(thread) != FALSE) != 0;
}

typedef bool (*work_function)(void);

static const work_function k_kinds[] = {start_thread, run_new_code, change_memory};

static DWORD WINAPI work_without_pause(LPVOID parameter) {
    const work_function *work = (const work_function *)parameter;
    while (InterlockedCompareExchange(&g_stop, 0, 0) == 0) {
        if ((*work)()) {
            (void)InterlockedIncrement(&g_report->rounds);
        }
    }
    return 0U;
}

static void NTAPI work_at_the_end(PVOID parameter) {
    struct report *report = parameter;
    if (change_memory() && run_new_code() && change_memory()) {
        (void)InterlockedExchange(&report->end_worked, 1);
    }
}

static int child_busy(const struct pp_child_self *self) {
    g_report = self->page;
    const DWORD slot = FlsAlloc(work_at_the_end);
    if (slot == FLS_OUT_OF_INDEXES || FlsSetValue(slot, g_report) == FALSE) {
        return PP_CHILD_EXIT_SETUP;
    }
    for (size_t index = 0U; index < ARRAYSIZE(k_kinds) * THREADS_OF_A_KIND; index++) {
        HANDLE thread = CreateThread(NULL, 0U, work_without_pause,
                                     (LPVOID)&k_kinds[index % ARRAYSIZE(k_kinds)], 0U, NULL);
        if (thread == NULL) {
            return PP_CHILD_EXIT_SETUP;
        }
        (void)CloseHandle(thread);
    }
    if (!pp_child_self_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    LONG end_at = 0;
    while (end_at == 0 || InterlockedCompareExchange(&g_report->rounds, 0, 0) < end_at) {
        if (pp_child_self_over(self)) {
            return PP_CHILD_EXIT_ORPHAN;
        }
        Sleep(1U);
        end_at = InterlockedCompareExchange(&g_report->end_at, 0, 0);
    }
    ExitProcess(BUSY_CODE);
}

// ---- the parent ----

static bool run_child(struct pp_test_run *run, unsigned number) {
    struct pp_child child;
    bool good = false;
    if (pp_child_start(run, &child, "busy-child", number, NULL) &&
        pp_child_wait_ready(run, &child)) {
        struct report *report = child.page;
        // Each child ends at another point of its threads' work.
        (void)InterlockedExchange(&report->end_at, 100 + (7 * (LONG)number));
        good = (pp_child_ends_with(run, &child, BUSY_CODE) &&
                pp_test_check(run, InterlockedCompareExchange(&report->end_worked, 0, 0) == 1,
                              "the child's callback does its work at the end")) != 0;
    }
    pp_child_release(&child);
    return good;
}

int main(int argc, char **argv) {
    if (argc >= 2 && strcmp(argv[1], "busy-child") == 0) {
        struct pp_child_self self;
        if (!pp_child_self_open(&self, PROGRAM, argc, argv)) {
            return PP_CHILD_EXIT_SETUP;
        }
        return child_busy(&self);
    }

    struct pp_test_run run = {PROGRAM, 0U, false};
    if (pp_test_check(&run, (argc == 2 && strcmp(argv[1], "work") == 0) != 0,
                      "the argument is work")) {
        unsigned number = 1U;
        while (number <= CHILDREN && run_child(&run, number)) {
            number++;
        }
        if (number > CHILDREN) {
            pp_test_line(&run, PROGRAM ": %u children ended themselves with busy threads",
                         CHILDREN);
        }
    }
    return pp_test_finish(&run, 0);
}
