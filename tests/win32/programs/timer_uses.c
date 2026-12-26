// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// timer_uses.exe: that a waitable timer does what Windows promises, whoever uses it and however.
// Wine's Unix side keeps the state of a timer in the program's process while only the thread that
// made it uses it, and gives it to the wineserver before any other use. Every line below is a use
// on one side of that border or a step across it: a signal must neither be lost there nor release
// two threads. Times are judged loosely, for a slow computer and for the 16 ms steps of Windows.

#include <stdbool.h>
#include <string.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PROGRAM "timer_uses"

// Milliseconds. A SHORT timer expires soon, LIMIT is a wait that must not need its whole time,
// LATER a timer that must not expire during a check, and EARLY how much too soon Windows may let
// one expire.
#define SHORT 50U
#define LIMIT 5000U
#define LATER 900U
#define EARLY 16U
#define HEAD_START 30U

struct waiter {
    HANDLE timer; // or NULL for a timer of the thread's own, which it then leaves here
    DWORD due;    // of its own timer
    DWORD limit;
    HANDLE ready;
    DWORD result;
    ULONGLONG waited;
};

static volatile LONG g_calls;

// Whether every step of the present check went as it must. Only the main thread uses it.
static bool g_passed;

static void must(bool step) {
    if (!step) {
        g_passed = false;
    }
}

static bool set_timer(HANDLE timer, DWORD ms) {
    LARGE_INTEGER due;
    due.QuadPart = -(LONGLONG)ms * 10000LL;
    return SetWaitableTimer(timer, &due, 0, NULL, NULL, FALSE) != FALSE;
}

static HANDLE new_timer(bool manual, DWORD ms) {
    HANDLE timer = CreateWaitableTimerW(NULL, manual ? TRUE : FALSE, NULL);
    if (timer != NULL && ms != 0U && !set_timer(timer, ms)) {
        (void)CloseHandle(timer);
        return NULL;
    }
    return timer;
}

// Milliseconds on an exact clock. GetTickCount64 is none under Wine: the server writes its value,
// and does so late while nothing wakes it, which a timer that stays in the process does not.
static LONGLONG now_ms(void) {
    LARGE_INTEGER count;
    LARGE_INTEGER frequency;
    (void)QueryPerformanceCounter(&count);
    (void)QueryPerformanceFrequency(&frequency);
    return count.QuadPart / (frequency.QuadPart / 1000LL);
}

static bool expires(HANDLE timer) { return WaitForSingleObject(timer, LIMIT) == WAIT_OBJECT_0; }

static bool stays_quiet(HANDLE timer, DWORD ms) {
    return WaitForSingleObject(timer, ms) == WAIT_TIMEOUT;
}

static DWORD WINAPI wait_in_thread(LPVOID parameter) {
    struct waiter *waiter = parameter;
    if (waiter->timer == NULL) {
        waiter->timer = new_timer(false, waiter->due);
    }
    HANDLE timer = waiter->timer;
    (void)SetEvent(waiter->ready);
    const ULONGLONG start = GetTickCount64();
    waiter->result = WaitForSingleObject(timer, waiter->limit);
    waiter->waited = GetTickCount64() - start;
    return 0;
}

// Starts a thread that waits and gives it time to begin.
static HANDLE start_waiter(struct waiter *waiter) {
    waiter->ready = CreateEventW(NULL, TRUE, FALSE, NULL);
    waiter->result = WAIT_FAILED;
    HANDLE thread = CreateThread(NULL, 0U, wait_in_thread, waiter, 0U, NULL);
    if (thread != NULL) {
        (void)WaitForSingleObject(waiter->ready, LIMIT);
        Sleep(HEAD_START);
    }
    return thread;
}

static void end_waiter(struct waiter *waiter, HANDLE thread) {
    must(WaitForSingleObject(thread, 2U * LIMIT) == WAIT_OBJECT_0);
    must(CloseHandle(thread) != FALSE);
    (void)CloseHandle(waiter->ready);
}

static void check_auto(void) {
    const LONGLONG start = now_ms();
    HANDLE timer = new_timer(false, SHORT);
    must(expires(timer));
    must(now_ms() - start + EARLY >= SHORT);
    must(stays_quiet(timer, 0U));
    must(set_timer(timer, 1U));
    must(expires(timer));
    must(CloseHandle(timer) != FALSE);
}

static void check_manual(void) {
    HANDLE timer = new_timer(true, 1U);
    must(expires(timer));
    must(expires(timer));
    must(set_timer(timer, LATER));
    must(stays_quiet(timer, 0U));
    must(CloseHandle(timer) != FALSE);
}

static void check_limit(void) {
    HANDLE timer = new_timer(false, 4U * SHORT);
    must(stays_quiet(timer, 1U));
    const LONGLONG start = now_ms();
    must(stays_quiet(timer, SHORT));
    must(now_ms() - start >= SHORT);
    must(expires(timer));
    must(CloseHandle(timer) != FALSE);
}

// A new timer has nothing of the one that was closed before it, whether that had expired or not.
static void check_closed(void) {
    HANDLE timer = new_timer(false, 1U);
    Sleep(SHORT);
    must(CloseHandle(timer) != FALSE);
    timer = new_timer(false, 0U);
    must(stays_quiet(timer, 0U));
    must(CloseHandle(timer) != FALSE);
    timer = new_timer(false, SHORT);
    must(CloseHandle(timer) != FALSE);
    timer = new_timer(false, 0U);
    must(stays_quiet(timer, 2U * SHORT));
    must(CloseHandle(timer) != FALSE);
}

static void check_duplicate(DWORD delay) {
    HANDLE timer = new_timer(false, SHORT);
    HANDLE other = NULL;
    Sleep(delay);
    HANDLE process = GetCurrentProcess();
    must(DuplicateHandle(process, timer, process, &other, 0U, FALSE, DUPLICATE_SAME_ACCESS) !=
         FALSE);
    if (delay > SHORT) { // it has expired, and must be signaled at once
        must(WaitForSingleObject(other, 0U) == WAIT_OBJECT_0);
    } else {
        must(expires(other));
    }
    must(stays_quiet(timer, 0U));
    must(set_timer(timer, 1U));
    must(expires(other));
    must(CloseHandle(timer) != FALSE);
    must(CloseHandle(other) != FALSE);
}

static void check_duplicate_set(void) { check_duplicate(0U); }

static void check_duplicate_expired(void) { check_duplicate(2U * SHORT); }

// A manual-reset timer releases every wait, also those through a copy that is made afterwards.
static void check_duplicate_manual(void) {
    HANDLE timer = new_timer(true, 1U);
    HANDLE other = NULL;
    must(expires(timer));
    HANDLE process = GetCurrentProcess();
    must(DuplicateHandle(process, timer, process, &other, 0U, FALSE, DUPLICATE_SAME_ACCESS) !=
         FALSE);
    must(expires(other));
    must(expires(other));
    must(expires(timer));
    must(CloseHandle(timer) != FALSE);
    must(CloseHandle(other) != FALSE);
}

// The two low bits of a handle are the program's to use, and name the same timer. The second timer
// is set, and only its close goes through the marked handle. If the event gets that handle next, it
// must have nothing of the timer.
static void check_low_bits(void) {
    HANDLE timer = new_timer(false, 0U);
    HANDLE marked = (HANDLE)((ULONG_PTR)timer | 1U); // NOLINT(performance-no-int-to-ptr)
    must(set_timer(marked, 1U));
    must(expires(timer));
    must(set_timer(timer, 1U));
    must(expires(marked));
    must(CloseHandle(marked) != FALSE);
    timer = new_timer(false, 1U);
    marked = (HANDLE)((ULONG_PTR)timer | 1U); // NOLINT(performance-no-int-to-ptr)
    must(CloseHandle(marked) != FALSE);
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, NULL);
    must(stays_quiet(event, SHORT));
    must(CloseHandle(event) != FALSE);
}

static void check_cancel(void) {
    HANDLE timer = new_timer(false, SHORT);
    must(CancelWaitableTimer(timer) != FALSE);
    must(stays_quiet(timer, 2U * SHORT));
    must(CloseHandle(timer) != FALSE);
}

// The thread that made the timer waits, and this one joins it before the timer expires.
static void check_two_waiters(void) {
    struct waiter owner = {NULL, LATER, 2U * LATER, NULL, 0U, 0U};
    HANDLE thread = start_waiter(&owner);
    const DWORD mine = WaitForSingleObject(owner.timer, 2U * LATER);
    end_waiter(&owner, thread);
    if (mine == WAIT_OBJECT_0) {
        must(owner.result == WAIT_TIMEOUT);
    } else {
        must(mine == WAIT_TIMEOUT);
        must(owner.result == WAIT_OBJECT_0);
    }
    must(CloseHandle(owner.timer) != FALSE);
}

// This thread sets the timer that another one waits for, to a sooner time.
static void check_set_by_other(void) {
    struct waiter owner = {NULL, LATER, LIMIT, NULL, 0U, 0U};
    HANDLE thread = start_waiter(&owner);
    must(set_timer(owner.timer, 1U));
    end_waiter(&owner, thread);
    must(owner.result == WAIT_OBJECT_0);
    must(owner.waited < LATER / 2U);
    must(CloseHandle(owner.timer) != FALSE);
}

static void check_several(void) {
    HANDLE handles[2] = {CreateEventW(NULL, FALSE, FALSE, NULL), new_timer(false, SHORT)};
    must(WaitForMultipleObjects(2U, handles, FALSE, LIMIT) == WAIT_OBJECT_0 + 1U);
    must(set_timer(handles[1], SHORT));
    must(SetEvent(handles[0]) != FALSE);
    must(WaitForMultipleObjects(2U, handles, TRUE, LIMIT) == WAIT_OBJECT_0);
    must(CloseHandle(handles[0]) != FALSE);
    must(CloseHandle(handles[1]) != FALSE);
}

static void check_signal_and_wait(void) {
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, NULL);
    HANDLE timer = new_timer(false, SHORT);
    must(SignalObjectAndWait(event, timer, LIMIT, FALSE) == WAIT_OBJECT_0);
    must(WaitForSingleObject(event, 0U) == WAIT_OBJECT_0);
    must(CloseHandle(event) != FALSE);
    must(CloseHandle(timer) != FALSE);
}

static void CALLBACK count_call(LPVOID argument, DWORD low, DWORD high) {
    (void)argument;
    (void)low;
    (void)high;
    (void)InterlockedIncrement(&g_calls);
}

static void check_callback(void) {
    HANDLE timer = new_timer(true, 1U);
    must(expires(timer));
    LARGE_INTEGER due;
    due.QuadPart = -10000LL;
    must(SetWaitableTimer(timer, &due, 0, count_call, NULL, FALSE) != FALSE);
    must(SleepEx(LIMIT, TRUE) == WAIT_IO_COMPLETION);
    must(g_calls == 1);
    must(CloseHandle(timer) != FALSE);
}

static void check_period(void) {
    HANDLE timer = new_timer(false, 1U);
    must(expires(timer));
    LARGE_INTEGER due;
    due.QuadPart = -10000LL;
    must(SetWaitableTimer(timer, &due, 10, NULL, NULL, FALSE) != FALSE);
    must(expires(timer));
    must(expires(timer));
    must(expires(timer));
    must(CloseHandle(timer) != FALSE);
}

static void check_time_of_day(void) {
    HANDLE timer = new_timer(false, 1U);
    must(expires(timer));
    FILETIME now;
    GetSystemTimeAsFileTime(&now);
    LARGE_INTEGER due;
    due.LowPart = now.dwLowDateTime;
    due.HighPart = (LONG)now.dwHighDateTime;
    due.QuadPart += (LONGLONG)SHORT * 10000LL;
    must(SetWaitableTimer(timer, &due, 0, NULL, NULL, FALSE) != FALSE);
    must(expires(timer));
    must(CloseHandle(timer) != FALSE);
}

static void check_suspended(void) {
    struct waiter owner = {NULL, 4U * SHORT, LIMIT, NULL, 0U, 0U};
    HANDLE thread = start_waiter(&owner);
    must(SuspendThread(thread) == 0U);
    must(stays_quiet(thread, LATER));
    must(ResumeThread(thread) == 1U);
    end_waiter(&owner, thread);
    must(owner.result == WAIT_OBJECT_0);
    must(CloseHandle(owner.timer) != FALSE);
}

// A thread ends while it waits, and its timer still serves this one.
static void check_ended(void) {
    struct waiter owner = {NULL, LATER, INFINITE, NULL, 0U, 0U};
    HANDLE thread = start_waiter(&owner);
    must(TerminateThread(thread, 0U) != FALSE);
    must(WaitForSingleObject(thread, LATER / 2U) == WAIT_OBJECT_0);
    must(expires(owner.timer));
    must(CloseHandle(owner.timer) != FALSE);
    end_waiter(&owner, thread);
}

// More timers at once than the process keeps itself, closed in another order than made.
static void check_many(void) {
    enum { MANY = 150, ROUNDS = 3, STEP = 7 };
    HANDLE timers[MANY];
    for (unsigned round = 0U; round < ROUNDS; round++) {
        for (unsigned i = 0U; i < MANY; i++) {
            timers[i] = new_timer(i % 2U == round % 2U, 1U + (i % STEP));
        }
        for (unsigned i = 0U; i < MANY; i++) {
            must(expires(timers[i]));
        }
        for (unsigned i = 0U; i < MANY; i++) {
            must(CloseHandle(timers[(i * STEP) % MANY]) != FALSE);
        }
    }
}

static const struct {
    const char *name;
    void (*check)(void);
} g_checks[] = {
    {"a timer releases one wait, and no sooner than it must", check_auto},
    {"a manual-reset timer stays signaled until it is set", check_manual},
    {"a wait with a limit ends at the limit", check_limit},
    {"a new timer has nothing of a closed one", check_closed},
    {"a duplicate of a set timer expires", check_duplicate_set},
    {"a duplicate of an expired timer is signaled", check_duplicate_expired},
    {"a duplicate of a manual-reset timer stays signaled", check_duplicate_manual},
    {"a handle with its low bits set names the same timer", check_low_bits},
    {"a cancelled timer stays quiet", check_cancel},
    {"of two threads that wait, one is released", check_two_waiters},
    {"another thread sets the timer that one waits for", check_set_by_other},
    {"a wait for several objects", check_several},
    {"a signal and a wait in one call", check_signal_and_wait},
    {"a timer with a callback", check_callback},
    {"a periodic timer", check_period},
    {"a timer for a time of day", check_time_of_day},
    {"a thread is suspended in its wait", check_suspended},
    {"a thread is ended in its wait", check_ended},
    {"many timers at once", check_many},
};

int main(void) {
    struct pp_test_run run = {PROGRAM, 0U, false};
    for (size_t i = 0U; i < sizeof g_checks / sizeof g_checks[0]; i++) {
        g_passed = true;
        g_checks[i].check();
        (void)pp_test_check(&run, g_passed, g_checks[i].name);
        pp_test_line(&run, PROGRAM ": %s: %s", g_checks[i].name, pp_test_verdict(g_passed));
    }
    return pp_test_finish(&run, 0);
}
