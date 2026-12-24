// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// lock_wake.exe: that a thread that waits for a lock of the program is woken when the lock is free
// (S7.0.4, docs/design/wow64.md). A thread has one alert that ends such a wait, and the ntdll of a
// 32-bit program is code that the translator translates. If the translator itself waits in the
// middle of ntdll's wait, it can take the alert that was meant for the program.
//
//   lock_wake.exe [srw] [section] [condition]
//
// Threads pass each kind of lock around, and other threads tell the system again and again that the
// code of ntdll's wait has changed, so that the translator has to translate it anew each time. A
// thread that waits for four seconds has lost its wake: every lock is free again after some
// microseconds. Only the critical section has a limit of its own, of five seconds. Without an
// argument all three kinds run at once.

#include <stdbool.h>
#include <stddef.h>
#include <string.h>

#include <windows.h>

#include "test_output.h"

#define PROGRAM "lock_wake"

#define KINDS 3U
#define THREADS_PER_KIND 3U
#define FLUSHERS 2U
#define RUN_MS 15000U
#define LOST_MS 4000U
#define JOIN_MS 10000U

struct user {
    unsigned kind;
    unsigned number;
    volatile LONG since;  // when the thread began to wait, or 0
    volatile LONG rounds; // how often it had the lock
};

static const char *const k_names[KINDS] = {"srw", "section", "condition"};
static const char *const k_lines[KINDS] = {
    "an SRW lock",
    "a critical section",
    "a condition variable",
};

static SRWLOCK g_srw = SRWLOCK_INIT;
static CRITICAL_SECTION g_section;
static SRWLOCK g_turn_lock = SRWLOCK_INIT;
static CONDITION_VARIABLE g_turn_changed[THREADS_PER_KIND];
static unsigned g_turn;
static volatile LONG g_stop;
static struct user g_users[KINDS * THREADS_PER_KIND];

static bool stopped(void) { return InterlockedCompareExchange(&g_stop, 0, 0) != 0; }

static void begin_wait(struct user *self) {
    (void)InterlockedExchange(&self->since, (LONG)(GetTickCount() | 1U));
}

static void end_wait(struct user *self) {
    (void)InterlockedExchange(&self->since, 0);
    (void)InterlockedIncrement(&self->rounds);
}

// Long enough for the other threads to begin their wait.
static void hold(unsigned turns) {
    for (volatile unsigned turn = 0; turn < turns; turn++) {
    }
}

static void use_srw_lock(struct user *self) {
    begin_wait(self);
    AcquireSRWLockExclusive(&g_srw);
    end_wait(self);
    hold(200);
    ReleaseSRWLockExclusive(&g_srw);
}

static void use_critical_section(struct user *self) {
    begin_wait(self);
    EnterCriticalSection(&g_section);
    end_wait(self);
    hold(200);
    LeaveCriticalSection(&g_section);
}

// The threads take turns, and each wakes the next one.
static void use_condition_variable(struct user *self) {
    AcquireSRWLockExclusive(&g_turn_lock);
    begin_wait(self);
    while (g_turn != self->number && !stopped()) {
        (void)SleepConditionVariableSRW(&g_turn_changed[self->number], &g_turn_lock, INFINITE, 0);
    }
    end_wait(self);
    g_turn = (self->number + 1) % THREADS_PER_KIND;
    ReleaseSRWLockExclusive(&g_turn_lock);
    WakeConditionVariable(&g_turn_changed[(self->number + 1) % THREADS_PER_KIND]);
}

static DWORD WINAPI use_the_lock(void *parameter) {
    static void (*const k_uses[KINDS])(struct user *) = {
        use_srw_lock,
        use_critical_section,
        use_condition_variable,
    };
    struct user *self = parameter;
    while (!stopped()) {
        k_uses[self->kind](self);
    }
    return 0;
}

static DWORD WINAPI flush_the_wait(void *code) {
    while (!stopped()) {
        (void)FlushInstructionCache(GetCurrentProcess(), code, 1);
    }
    return 0;
}

// Returns the kind of a lock whose waiter was not woken, or KINDS.
static unsigned lost_wake(void) {
    for (unsigned index = 0; index < KINDS * THREADS_PER_KIND; index++) {
        const LONG since = InterlockedCompareExchange(&g_users[index].since, 0, 0);
        if (since != 0 && (LONG)(GetTickCount() - (DWORD)since) > (LONG)LOST_MS) {
            return g_users[index].kind;
        }
    }
    return KINDS;
}

static bool chosen(int argc, char **argv, unsigned kind) {
    for (int index = 1; index < argc; index++) {
        if (strcmp(argv[index], k_names[kind]) == 0) {
            return true;
        }
    }
    return argc == 1;
}

int main(int argc, char **argv) {
    struct pp_test_run run = {PROGRAM, 0U, false};
    HANDLE threads[(KINDS * THREADS_PER_KIND) + FLUSHERS];
    DWORD count = 0;
    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    // C has no cast from the address of code to one of data.
    FARPROC wait = ntdll == NULL ? NULL : GetProcAddress(ntdll, "NtWaitForAlertByThreadId");
    void *wait_code = NULL;
    memcpy((void *)&wait_code, (const void *)&wait, sizeof wait_code);
    if (!pp_test_check(&run, wait_code != NULL, "ntdll has the wait")) {
        return pp_test_finish(&run, 0);
    }
    InitializeCriticalSection(&g_section);
    for (unsigned index = 0; index < KINDS * THREADS_PER_KIND; index++) {
        struct user *user = &g_users[index];
        user->kind = index / THREADS_PER_KIND;
        user->number = index % THREADS_PER_KIND;
        if (chosen(argc, argv, user->kind)) {
            threads[count++] = CreateThread(NULL, 0, use_the_lock, user, 0, NULL);
        }
    }
    for (unsigned index = 0; index < FLUSHERS; index++) {
        threads[count++] = CreateThread(NULL, 0, flush_the_wait, wait_code, 0, NULL);
    }

    unsigned lost = KINDS;
    const DWORD start = GetTickCount();
    while (lost == KINDS && GetTickCount() - start < RUN_MS) {
        Sleep(100);
        lost = lost_wake();
    }
    if (lost != KINDS) {
        pp_test_line(&run, PROGRAM ": a thread waits for %s that is free", k_lines[lost]);
    }
    (void)pp_test_check(&run, lost == KINDS, "every thread that waited was woken");
    (void)InterlockedExchange(&g_stop, 1);
    if (lost == KINDS) {
        for (unsigned index = 0; index < THREADS_PER_KIND; index++) {
            WakeAllConditionVariable(&g_turn_changed[index]);
        }
        (void)pp_test_check(
            &run, WaitForMultipleObjects(count, threads, TRUE, JOIN_MS) < WAIT_OBJECT_0 + count,
            "the threads end");
        pp_test_line(&run, PROGRAM ": every thread that waited for a lock was woken");
    }
    return pp_test_finish(&run, 0);
}
