// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_exit_busy.exe, the program of the cases exit_busy and exit_suspended and of their x86_
// twins (S7.0.4, docs/design/pseudo-processes.md section 10): processes that end themselves
// while their threads keep the translator busy.
//
//   proc_exit_busy.exe work
//   proc_exit_busy.exe suspended
//   proc_exit_busy.exe work --kept <folder>
//
// ExitProcess ends the other threads wherever they are, and the last one then runs what the DLLs do
// at the end. A thread that ends in the translator with one of its locks never gives it back. If
// the last steps need that lock, the process never ends.
//
// There are ten children, one after another. In each, two threads start threads, two run code that
// is new each time, and two allocate, protect and free memory. The child calls ExitProcess in the
// midst of that, and a callback at its end does the same work once more.
//
// With suspended, one more thread suspends the main thread, reads its registers and resumes it,
// again and again. If it ends between the first and the last, nobody resumes the main thread. That
// is how Windows 11 behaves, whose processes then never end; the translator's must.
//
// The cases exit_busy_block_cache and x86_exit_busy_block_cache (L6) turn on FEX's cache of
// translated blocks, whose own thread then writes each new block. That thread can end with one of
// the cache's locks too. With --kept and the cache's folder, the parent checks that the cache was
// in use.

#include <stdbool.h>
#include <stddef.h>
#include <string.h>

#include <windows.h>

#include "block_cache_files.h"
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
static volatile LONG g_suspensions; // of the main thread, each with a look at its registers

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

// Stops the main thread again and again, as a garbage collector does with the threads of a program.
static DWORD WINAPI suspend_without_pause(LPVOID parameter) {
    HANDLE main_thread = parameter;
    CONTEXT context = {.ContextFlags = CONTEXT_CONTROL};
    while (InterlockedCompareExchange(&g_stop, 0, 0) == 0) {
        if (SuspendThread(main_thread) != (DWORD)-1) {
            if (GetThreadContext(main_thread, &context) != FALSE) {
                (void)InterlockedIncrement(&g_suspensions);
            }
            (void)ResumeThread(main_thread);
        }
    }
    return 0U;
}

static bool start_suspender(void) {
    HANDLE main_thread =
        OpenThread(THREAD_SUSPEND_RESUME | THREAD_GET_CONTEXT, FALSE, GetCurrentThreadId());
    if (main_thread == NULL) {
        return false;
    }
    HANDLE thread = CreateThread(NULL, 0U, suspend_without_pause, main_thread, 0U, NULL);
    return (thread != NULL && CloseHandle(thread) != FALSE) != 0;
}

static void NTAPI work_at_the_end(PVOID parameter) {
    struct report *report = parameter;
    if (change_memory() && run_new_code() && change_memory()) {
        (void)InterlockedExchange(&report->end_worked, 1);
    }
}

static int child_busy(const struct pp_child_self *self, bool suspended) {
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
    if ((suspended && !start_suspender()) || !pp_child_self_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    LONG end_at = 0;
    while (end_at == 0 || InterlockedCompareExchange(&g_report->rounds, 0, 0) < end_at ||
           (suspended && InterlockedCompareExchange(&g_suspensions, 0, 0) == 0)) {
        if (pp_child_self_over(self)) {
            return PP_CHILD_EXIT_ORPHAN;
        }
        Sleep(1U);
        end_at = InterlockedCompareExchange(&g_report->end_at, 0, 0);
    }
    ExitProcess(BUSY_CODE);
}

// ---- the parent ----

// What the argument of the program names.
struct way {
    const char *argument;
    const char *role; // of the child
    const char *line;
};

static const struct way k_ways[] = {
    {"work", "busy-child", "children ended themselves with busy threads"},
    {"suspended", "suspended-child", "children ended themselves while a thread suspended them"},
};

static bool run_child(struct pp_test_run *run, const struct way *way, unsigned number) {
    struct pp_child child;
    bool good = false;
    if (pp_child_start(run, &child, way->role, number, NULL) && pp_child_wait_ready(run, &child)) {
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
    const struct way *way = NULL;
    for (size_t index = 0U; index < ARRAYSIZE(k_ways) && argc >= 2; index++) {
        if (strcmp(argv[1], k_ways[index].role) == 0) {
            struct pp_child_self self;
            if (!pp_child_self_open(&self, PROGRAM, argc, argv)) {
                return PP_CHILD_EXIT_SETUP;
            }
            return child_busy(&self, index == 1U);
        }
        if (strcmp(argv[1], k_ways[index].argument) == 0) {
            way = &k_ways[index];
        }
    }

    static struct pp_kept_cache cache;
    const char *const kept = pp_kept_cache_argument(&argc, argv);
    struct pp_test_run run = {PROGRAM, 0U, false};
    const bool watched = pp_kept_cache_begin(&run, kept, &cache);
    const bool known = (argc == 2 && way != NULL) != 0;
    if (pp_test_check(&run, known, "the argument is work or suspended") && known) {
        unsigned number = 1U;
        while (number <= CHILDREN && run_child(&run, way, number)) {
            number++;
        }
        if (number > CHILDREN) {
            pp_test_line(&run, PROGRAM ": %u %s", CHILDREN, way->line);
        }
    }
    if (watched) {
        pp_kept_cache_end(&run, &cache);
    }
    return pp_test_finish(&run, 0);
}
