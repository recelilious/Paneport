// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_exit_busy.exe, the program of the cases exit_busy, exit_ending and exit_suspended and of
// their x86_ twins (S7.0.4, docs/design/pseudo-processes.md section 10): processes that end
// themselves while their threads keep the translator busy.
//
//   proc_exit_busy.exe work
//   proc_exit_busy.exe ending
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
// With ending, twelve threads only start threads, so that some are always in their last steps,
// which a translator does under locks of its own too.
//
// With suspended, one more thread suspends the main thread, reads its registers and resumes it,
// again and again. If it ends between the first and the last, nobody resumes the main thread. That
// is how Windows 11 behaves, whose processes then never end; the translator's must.
//
// The cases exit_busy_block_cache and x86_exit_busy_block_cache (L6) turn on FEX's cache of
// translated blocks, whose own thread then writes each new block. That thread can end with one of
// the cache's locks too. With --kept and the cache's folder, each child runs code that no other
// child ran, and ends itself only after the index of the cache has grown by it.

#include <stdbool.h>
#include <stddef.h>
#include <stdlib.h>
#include <string.h>

#include <windows.h>

#include "block_cache_files.h"
#include "child_process.h"
#include "new_code.h"
#include "test_output.h"

#define PROGRAM "proc_exit_busy"

#define BUSY_CODE 24U
#define CHILDREN 10U
#define THREADS 6U
#define ENDING_THREADS 12U
#define BLOCK_BYTES ((SIZE_T)64U * 1024U)

// How much the index of FEX's cache grows before a child ends: by 16 blocks with at least 100 bytes
// each, as many as one round of new code has.
#define INDEX_GROWTH 1600

struct report {
    volatile LONG rounds;      // of all threads
    volatile LONG end_at;      // the round at which the child ends itself, set by the parent
    volatile LONG end_worked;  // the callback did its work
    volatile LONG index_grown; // by how many bytes since the child began, if there is a cache
};

_Static_assert(sizeof(struct report) <= PP_CHILD_PAGE_BYTES, "the report fits the child's page");

// ---- the child ----

static struct report *g_report;
static volatile LONG g_stop;        // Nothing sets it: the end of the process ends the threads.
static volatile LONG g_suspensions; // of the main thread, each with a look at its registers

static bool change_memory(void) {
    DWORD old = 0U;
    void *memory = VirtualAlloc(NULL, BLOCK_BYTES, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    return (memory != NULL && VirtualProtect(memory, BLOCK_BYTES, PAGE_READONLY, &old) != FALSE &&
            VirtualFree(memory, 0U, MEM_RELEASE) != FALSE) != 0;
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

static const work_function k_kinds[] = {start_thread, pp_run_new_code, change_memory};
static const work_function k_only_threads[] = {start_thread};

// What the argument of the program names.
struct way {
    const char *argument;
    const char *role; // of the child
    const char *line;
    const work_function *work; // what its threads do, each one of them
    size_t kinds;
    size_t threads;
    bool suspended;
};

static const struct way k_ways[] = {
    {
        "work",
        "busy-child",
        "children ended themselves with busy threads",
        k_kinds,
        ARRAYSIZE(k_kinds),
        THREADS,
        false,
    },
    {
        "ending",
        "ending-child",
        "children ended themselves while their threads ended",
        k_only_threads,
        ARRAYSIZE(k_only_threads),
        ENDING_THREADS,
        false,
    },
    {
        "suspended",
        "suspended-child",
        "children ended themselves while a thread suspended them",
        k_kinds,
        ARRAYSIZE(k_kinds),
        THREADS,
        true,
    },
};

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
    if (change_memory() && pp_run_new_code() && change_memory()) {
        (void)InterlockedExchange(&report->end_worked, 1);
    }
}

// The growth of the index of FEX's cache in this child. The parent only waits meanwhile.
static void report_growth(const struct pp_block_cache *cache, uint64_t index_at_start) {
    const uint64_t index = pp_block_cache_size(cache->index);
    if (index > index_at_start) {
        (void)InterlockedExchange(&g_report->index_grown, (LONG)(index - index_at_start));
    }
}

static int child_busy(const struct pp_child_self *self, const struct way *way) {
    struct pp_block_cache cache;
    const bool cached = self->option[0] != '\0';
    if (cached && !pp_block_cache_find(self->option, &cache)) {
        return PP_CHILD_EXIT_SETUP;
    }
    const uint64_t index_at_start = cached ? pp_block_cache_size(cache.index) : 0U;
    g_report = self->page;
    const DWORD slot = FlsAlloc(work_at_the_end);
    if (slot == FLS_OUT_OF_INDEXES || FlsSetValue(slot, g_report) == FALSE) {
        return PP_CHILD_EXIT_SETUP;
    }
    for (size_t index = 0U; index < way->threads; index++) {
        HANDLE thread = CreateThread(NULL, 0U, work_without_pause,
                                     (LPVOID)&way->work[index % way->kinds], 0U, NULL);
        if (thread == NULL) {
            return PP_CHILD_EXIT_SETUP;
        }
        (void)CloseHandle(thread);
    }
    if ((way->suspended && !start_suspender()) || !pp_child_self_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    LONG end_at = 0;
    while (end_at == 0 || InterlockedCompareExchange(&g_report->rounds, 0, 0) < end_at ||
           (way->suspended && InterlockedCompareExchange(&g_suspensions, 0, 0) == 0)) {
        if (pp_child_self_over(self)) {
            return PP_CHILD_EXIT_ORPHAN;
        }
        if (cached && end_at == 0) {
            report_growth(&cache, index_at_start);
        }
        Sleep(1U);
        end_at = InterlockedCompareExchange(&g_report->end_at, 0, 0);
    }
    ExitProcess(BUSY_CODE);
}

// ---- the parent ----

// The folder is that of FEX's cache, or NULL.
static bool run_child(struct pp_test_run *run, const struct way *way, unsigned number,
                      const char *folder) {
    struct pp_child child;
    bool good = false;
    if (pp_child_start(run, &child, way->role, number, folder) &&
        pp_child_wait_ready(run, &child)) {
        struct report *report = child.page;
        bool stored = true;
        if (folder != NULL) {
            stored = pp_wait_for_count(child.process, &report->index_grown, INDEX_GROWTH);
        }
        good = pp_test_check(run, stored, "the child's new code goes into the cache");
        // Each child ends at another point of its threads' work.
        (void)InterlockedExchange(&report->end_at, 100 + (7 * (LONG)number));
        good = (good && pp_child_ends_with(run, &child, BUSY_CODE) &&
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
            pp_new_code_of_process(strtoul(argv[3], NULL, 10));
            return child_busy(&self, &k_ways[index]);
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
    if (watched) {
        (void)pp_test_check(&run, pp_block_cache_settle(&cache.files),
                            "the parent's own code goes into the cache");
    }
    if (pp_test_check(&run, known, "the argument is work, ending or suspended") && known) {
        unsigned number = 1U;
        while (number <= CHILDREN && run_child(&run, way, number, watched ? kept : NULL)) {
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
