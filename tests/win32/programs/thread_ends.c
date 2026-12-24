// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// thread_ends.exe: suspends threads in their last steps and runs new code while they stand (S7.0.4,
// docs/design/wow64.md). When a thread ends, a translator frees what it kept for it, under locks of
// its own. If the thread is stopped with such a lock, no other thread can run code that is new.
//
// Other threads start and end meanwhile. A watchdog resumes a thread that has kept the program from
// going on for five seconds, so that the program can say so. It takes no argument.

#include <stdbool.h>
#include <stddef.h>

#include <windows.h>

#include "new_code.h"
#include "test_output.h"

#define PROGRAM "thread_ends"

#define ROUNDS 2000U
#define MEASURED_ROUNDS 50U
#define STEPS 100U        // points of a thread's end at which it is suspended, one after another
#define SUSPENDED_MIN 50U // of the rounds; in the others the thread had ended before
#define OTHERS 2U
#define STUCK_MS 5000U
#define WAIT_MS 60000U

static volatile LONG g_near_end; // the thread of this round is about to return
static volatile LONG g_stop;
static volatile LONG g_since; // when the main thread suspended a thread, or 0
static volatile LONG g_stuck; // the watchdog had to resume one
static HANDLE g_handles[2];   // the main thread, and the thread of this round
static unsigned g_suspended;  // threads that were suspended, counted by the main thread

static LONGLONG now(void) {
    LARGE_INTEGER ticks;
    (void)QueryPerformanceCounter(&ticks);
    return ticks.QuadPart;
}

static DWORD WINAPI say_so_and_return(void *parameter) {
    (void)parameter;
    (void)InterlockedExchange(&g_near_end, 1);
    return 0;
}

static DWORD WINAPI return_at_once(void *parameter) {
    (void)parameter;
    return 0;
}

static DWORD WINAPI start_threads(void *parameter) {
    (void)parameter;
    while (InterlockedCompareExchange(&g_stop, 0, 0) == 0) {
        HANDLE thread = CreateThread(NULL, 0, return_at_once, NULL, 0, NULL);
        if (thread != NULL) {
            (void)WaitForSingleObject(thread, WAIT_MS);
            (void)CloseHandle(thread);
        }
    }
    return 0;
}

// Does the same each time, stuck or not, because it could not run new code when it has to help.
// When no thread is stuck it resumes the main thread, which nobody suspends.
static DWORD WINAPI resume_a_stuck_thread(void *parameter) {
    (void)parameter;
    while (InterlockedCompareExchange(&g_stop, 0, 0) == 0) {
        const LONG since = InterlockedCompareExchange(&g_since, 0, 0);
        const DWORD passed = (GetTickCount() | 1U) - (DWORD)since;
        const ULONG stuck =
            (ULONG)(since != 0) & (ULONG)(passed > STUCK_MS) & (ULONG)(passed < WAIT_MS);
        (void)InterlockedOr(&g_stuck, (LONG)stuck);
        (void)ResumeThread(g_handles[stuck]);
        Sleep(50);
    }
    return 0;
}

static HANDLE start_near_its_end(void) {
    (void)InterlockedExchange(&g_near_end, 0);
    HANDLE thread = CreateThread(NULL, 0, say_so_and_return, NULL, 0, NULL);
    while (thread != NULL && InterlockedCompareExchange(&g_near_end, 0, 0) == 0) {
        YieldProcessor();
    }
    return thread;
}

static bool wait_and_close(HANDLE thread) {
    const bool ended = WaitForSingleObject(thread, WAIT_MS) == WAIT_OBJECT_0;
    return (CloseHandle(thread) != FALSE && ended) != 0;
}

// Returns how long a thread takes to end, or 0.
static LONGLONG measure_an_end(void) {
    LONGLONG sum = 0;
    for (unsigned round = 0; round < MEASURED_ROUNDS; round++) {
        HANDLE thread = start_near_its_end();
        const LONGLONG start = now();
        if (thread == NULL || !wait_and_close(thread)) {
            return 0;
        }
        sum += now() - start;
    }
    return sum / MEASURED_ROUNDS;
}

// The thread may have ended before it is suspended, so a round without a suspension is good too.
static bool suspend_after(LONGLONG ticks) {
    CONTEXT context = {.ContextFlags = CONTEXT_CONTROL};
    HANDLE thread = start_near_its_end();
    if (thread == NULL) {
        return false;
    }
    for (const LONGLONG start = now(); now() - start < ticks;) {
        YieldProcessor();
    }
    g_handles[1] = thread;
    bool good = true;
    if (SuspendThread(thread) != (DWORD)-1) {
        (void)InterlockedExchange(&g_since, (LONG)(GetTickCount() | 1U));
        (void)GetThreadContext(thread, &context); // returns when the thread stands
        g_suspended++;
        good = pp_run_new_code();
        (void)InterlockedExchange(&g_since, 0);
        (void)ResumeThread(thread);
    }
    return (wait_and_close(thread) && good) != 0;
}

int main(void) {
    struct pp_test_run run = {PROGRAM, 0U, false};
    HANDLE others[OTHERS + 1U];
    (void)DuplicateHandle(GetCurrentProcess(), GetCurrentThread(), GetCurrentProcess(),
                          &g_handles[0], 0, FALSE, DUPLICATE_SAME_ACCESS);
    for (size_t index = 0; index < ARRAYSIZE(others); index++) {
        others[index] = CreateThread(NULL, 0, index == 0 ? resume_a_stuck_thread : start_threads,
                                     NULL, 0, NULL);
    }
    const LONGLONG end = measure_an_end();
    bool good = pp_test_check(&run, end > 0, "threads start and end");
    for (unsigned round = 0; round < ROUNDS && good; round++) {
        good = pp_test_check(&run, suspend_after(end * (round % STEPS) / STEPS),
                             "new code runs and the thread ends");
        good = (pp_test_check(&run, InterlockedCompareExchange(&g_stuck, 0, 0) == 0,
                              "a suspended thread keeps no other from running new code") &&
                good) != 0;
    }
    (void)InterlockedExchange(&g_stop, 1);
    good = (pp_test_check(&run,
                          WaitForMultipleObjects((DWORD)ARRAYSIZE(others), others, TRUE, WAIT_MS) <
                              WAIT_OBJECT_0 + ARRAYSIZE(others),
                          "the other threads end") &&
            good) != 0;
    good = (pp_test_check(&run, g_suspended >= SUSPENDED_MIN,
                          "some of the threads are suspended before they have ended") &&
            good) != 0;
    if (good) {
        pp_test_line(&run, PROGRAM ": %u of %u threads were suspended in their last steps",
                     g_suspended, ROUNDS);
    }
    return pp_test_finish(&run, 0);
}
