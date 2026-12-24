// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// unix_abort.exe: what is left when Wine's Unix side gives up in a system call (M8.1,
// docs/design/pseudo-processes.md section 10.1). An abort and a failed assertion there may fail
// their own call only. The abort of Apple's C library takes the signals of all other threads
// before it raises its own, so a thread that went on after it would stand still at its next fault.
// The calls that give up are made for the harness (checks/thread_places.h), and only the harness's
// builds of Paneport's Wine fork have them. So the program fails on Windows and as a build for
// i686. In multi mode an abort is an exception of the program, as upstream, which ends it.
//
// The first argument is a role, which a case runs. Every wait is bounded, and every line of a
// passing run is fixed.
//
//   in_call    Makes calls that end in an abort and in a failed assertion, each with a lock held
//              and without one. Each must return the code of Wine's assertion. After it the lock
//              must be free, and the thread that made the call must handle faults. So must a thread
//              that was there before, which another thread must also be able to stop. Then a child
//              process makes the same calls, after which all of that must still hold here.
//   c_library  Makes a call that ends in the abort of the C library itself. The app must end there,
//              so this role prints nothing unless the call comes back.

#include <stdbool.h>
#include <stddef.h>
#include <string.h>

#include <windows.h>

#include "child_process.h"
#include "end_cases.h"
#include "test_output.h"
#include "thread_places.h"

#define PROGRAM "unix_abort"

// What a call that gave up returns: EXCEPTION_WINE_ASSERTION of Wine's winternl.h.
#define ASSERTION_STATUS 0x80000101UL

// How long a call tries for the lock, and how long the other thread may take to answer.
#define LOCK_WAIT_MS 5000U
#define ANSWER_MS 10000U

#define PAGE_BYTES 4096U

// The exit code of a child whose calls all failed alone. Another one has the row of the call that
// did not added to CHILD_BAD.
#define CHILD_GOOD 44
#define CHILD_BAD 50

#define COUNT_OF(table) (sizeof(table) / sizeof(table)[0])

// ---- faults ----

// How many guard pages were met. Only one thread at a time meets any.
static volatile LONG g_guards;

static LONG CALLBACK count_guard(EXCEPTION_POINTERS *information) {
    if (information->ExceptionRecord->ExceptionCode != STATUS_GUARD_PAGE_VIOLATION) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    (void)InterlockedIncrement(&g_guards);
    // The page has lost its guard, so the write works now.
    return EXCEPTION_CONTINUE_EXECUTION;
}

// Writes to a guard page, whose fault comes to the program.
static bool meets_guard(void) {
    const LONG before = g_guards;
    volatile unsigned char *page =
        VirtualAlloc(NULL, PAGE_BYTES, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE | PAGE_GUARD);
    if (page == NULL) {
        return false;
    }
    page[0] = 1U;
    const bool good = (g_guards == before + 1 && page[0] == 1U) != 0;
    (void)VirtualFree((void *)page, 0U, MEM_RELEASE);
    return good;
}

// Writes to a page whose writes are watched, whose fault stays in Wine's Unix side.
static bool meets_watch(void) {
    volatile unsigned char *page =
        VirtualAlloc(NULL, PAGE_BYTES, MEM_RESERVE | MEM_COMMIT | MEM_WRITE_WATCH, PAGE_READWRITE);
    if (page == NULL) {
        return false;
    }
    page[0] = 1U;
    void *written[1] = {NULL};
    ULONG_PTR count = COUNT_OF(written);
    ULONG granularity = 0U;
    const UINT result = GetWriteWatch(0U, (void *)page, PAGE_BYTES, written, &count, &granularity);
    const bool good = (result == 0U && count == 1U && written[0] == (const void *)page) != 0;
    (void)VirtualFree((void *)page, 0U, MEM_RELEASE);
    return good;
}

static bool handles_faults(void) { return (meets_guard() && meets_watch()) != 0; }

// ---- the other thread ----

// A thread that is there before the calls and that meets a fault when it is asked.
static struct {
    HANDLE thread;
    HANDLE ask;
    HANDLE answer;
    volatile LONG over;
    volatile LONG good;
} g_other;

static DWORD WINAPI answer_questions(void *parameter) {
    (void)parameter;
    while (WaitForSingleObject(g_other.ask, INFINITE) == WAIT_OBJECT_0 && g_other.over == 0) {
        g_other.good = handles_faults() ? 1 : 0;
        (void)SetEvent(g_other.answer);
    }
    return 0U;
}

static bool open_other(void) {
    g_other.ask = CreateEventW(NULL, FALSE, FALSE, NULL);
    g_other.answer = CreateEventW(NULL, FALSE, FALSE, NULL);
    if (g_other.ask == NULL || g_other.answer == NULL) {
        return false;
    }
    g_other.thread = CreateThread(NULL, 0U, answer_questions, NULL, 0U, NULL);
    return g_other.thread != NULL;
}

// The process's end closes the handles. A thread that stands still at a fault stays until then.
static void close_other(void) {
    if (g_other.thread != NULL) {
        g_other.over = 1;
        (void)SetEvent(g_other.ask);
        (void)WaitForSingleObject(g_other.thread, ANSWER_MS);
    }
}

static bool other_handles_faults(void) {
    g_other.good = 0;
    if (!SetEvent(g_other.ask) || WaitForSingleObject(g_other.answer, ANSWER_MS) != WAIT_OBJECT_0) {
        return false;
    }
    return g_other.good != 0;
}

static bool other_can_be_stopped(void) {
    CONTEXT context;
    memset(&context, 0, sizeof context);
    context.ContextFlags = CONTEXT_CONTROL;
    if (SuspendThread(g_other.thread) == (DWORD)-1) {
        return false;
    }
    const bool read = GetThreadContext(g_other.thread, &context) != FALSE;
    return (ResumeThread(g_other.thread) == 1U && read) != 0;
}

// ---- in_call ----

struct way {
    ULONG flags;
    const char *what;
};

static const struct way k_ways[] = {
    {PP_HARNESS_ABORT, "an abort"},
    {PP_HARNESS_ABORT | PP_HARNESS_LOCK, "an abort under a lock"},
    {PP_HARNESS_ASSERT, "a failed assertion"},
    {PP_HARNESS_ASSERT | PP_HARNESS_LOCK, "a failed assertion under a lock"},
};

static LONG give_up(ULONG flags) {
    struct pp_harness_call call;
    memset(&call, 0, sizeof call);
    call.flags = flags;
    call.lock_ms = LOCK_WAIT_MS;
    return pp_harness_status(&call);
}

static bool everything_goes_on(struct pp_test_run *run) {
    return (pp_test_check(run, handles_faults(), "this thread handles a fault") &&
            pp_test_check(run, other_handles_faults(), "the other thread handles a fault") &&
            pp_test_check(run, other_can_be_stopped(), "the other thread can be stopped") &&
            pp_end_lock_is_free(run)) != 0;
}

static bool fails_its_call_only(struct pp_test_run *run, const struct way *way) {
    const ULONG status = (ULONG)give_up(way->flags);
    if (status != ASSERTION_STATUS) {
        pp_test_line(run, PROGRAM ": the call with %s returned 0x%08lX", way->what, status);
        return pp_test_check(run, false, "a call that gave up returns the code of an assertion");
    }
    return everything_goes_on(run);
}

// A child that makes the same calls. It prints nothing.
static int child_gives_up(const struct pp_child_self *self) {
    (void)self;
    if (AddVectoredExceptionHandler(1U, count_guard) == NULL) {
        return PP_CHILD_EXIT_SETUP;
    }
    for (size_t row = 0U; row < COUNT_OF(k_ways); row++) {
        if ((ULONG)give_up(k_ways[row].flags) != ASSERTION_STATUS || !handles_faults()) {
            return CHILD_BAD + (int)row;
        }
    }
    return CHILD_GOOD;
}

static bool goes_on_beside_a_child(struct pp_test_run *run) {
    struct pp_child child;
    if (!pp_child_start_row(run, &child, "gives-up", 0U)) {
        return false;
    }
    const bool good = (pp_child_ends_with(run, &child, CHILD_GOOD) && everything_goes_on(run)) != 0;
    pp_child_release(&child);
    return good;
}

static bool all_ways_fail_alone(struct pp_test_run *run) {
    for (size_t row = 0U; row < COUNT_OF(k_ways); row++) {
        if (!fails_its_call_only(run, &k_ways[row])) {
            return false;
        }
        pp_test_line(run, PROGRAM ": %s failed its own call only", k_ways[row].what);
    }
    return true;
}

static void run_in_call(struct pp_test_run *run, unsigned count) {
    (void)count;
    if (pp_test_check(run, AddVectoredExceptionHandler(1U, count_guard) != NULL,
                      "the handler of guard pages is there") &&
        pp_test_check(run, open_other(), "the other thread starts") && everything_goes_on(run) &&
        all_ways_fail_alone(run) && goes_on_beside_a_child(run)) {
        pp_test_line(run, PROGRAM ": a child that did the same left this process whole");
    }
    close_other();
}

// ---- c_library ----

static void run_c_library(struct pp_test_run *run, unsigned count) {
    (void)count;
    const ULONG status = (ULONG)give_up(PP_HARNESS_C_ABORT);
    pp_test_line(run, PROGRAM ": the abort of the C library came back with 0x%08lX", status);
    (void)pp_test_check(run, false, "the abort of the C library ends the app");
}

// ---- main ----

int main(int argc, char **argv) {
    static const struct pp_child_role k_children[] = {
        {"gives-up", child_gives_up},
    };
    static const struct pp_parent_role k_parents[] = {
        {"in_call", run_in_call, 0U},
        {"c_library", run_c_library, 0U},
    };
    const struct pp_roles roles = {
        PROGRAM, k_children, COUNT_OF(k_children), k_parents, COUNT_OF(k_parents),
    };
    return pp_run_role(&roles, argc, argv);
}
