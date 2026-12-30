// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "watch.h"

// How long the thread has to wait: until the deadline, or for ever.
static DWORD remaining(const struct dock_watch *watch) {
    if (!watch->armed) {
        return INFINITE;
    }
    const ULONGLONG now = GetTickCount64();
    if (now >= watch->deadline) {
        return 0U;
    }
    const ULONGLONG left = watch->deadline - now;
    if (left >= INFINITE) {
        return INFINITE - 1U;
    }
    return (DWORD)left;
}

// Called with the lock held, which is never given back: whichever thread comes first decides, and
// the other one waits for the lock until the process is gone.
_Noreturn static void end_process(struct dock_watch *watch, enum dock_exit code) {
    dock_token_wipe(watch->token);
    if (watch->observer != NULL) {
        watch->observer->end(code, watch->token);
    }
    for (;;) {
        (void)TerminateProcess(GetCurrentProcess(), (UINT)code);
    }
}

// Called with the lock held, by the thread that sees the event first. Only the first time counts. A
// code that was decided before stands, and so does its limit, which began earlier.
static void begin_end(struct dock_watch *watch) {
    if (watch->ending) {
        return;
    }
    watch->ending = true;
    watch->ended = GetTickCount64();
    dock_token_wipe(watch->token);
    if (!watch->leaving) {
        watch->deadline = watch->ended + watch->end_limit;
        watch->code = DOCK_EXIT_OK;
        watch->armed = true;
    }
}

// Called with the lock held. Whether the session has ended and nobody has seen it yet.
static bool has_ended(const struct dock_watch *watch) {
    if (watch->ending || watch->session_end == NULL) {
        return false;
    }
    return WaitForSingleObject(watch->session_end, 0U) == WAIT_OBJECT_0;
}

static DWORD WINAPI run_watch(void *parameter) {
    struct dock_watch *watch = parameter;
    AcquireSRWLockExclusive(&watch->lock);
    watch->running = true;
    WakeAllConditionVariable(&watch->started);
    for (;;) {
        const DWORD left = remaining(watch);
        if (left == 0U) {
            // The session may have ended in the same moment, and then the program still signs off.
            if (has_ended(watch)) {
                begin_end(watch);
                continue;
            }
            end_process(watch, watch->code);
        }
        const HANDLE events[] = {watch->wake, watch->session_end};
        const DWORD count = watch->session_end == NULL || watch->ending ? 1U : 2U;
        ReleaseSRWLockExclusive(&watch->lock);
        const DWORD result = WaitForMultipleObjects(count, events, FALSE, left);
        AcquireSRWLockExclusive(&watch->lock);
        if (result == WAIT_OBJECT_0 + 1U) {
            begin_end(watch);
        } else if (result == WAIT_FAILED) {
            // An event that cannot be waited for is none.
            watch->session_end = NULL;
        }
    }
}

bool dock_watch_start(struct dock_watch *watch, struct dock_token *token,
                      const struct dock_observer *observer) {
    *watch = (struct dock_watch){.token = token, .observer = observer, .code = DOCK_EXIT_INTERNAL};
    InitializeSRWLock(&watch->lock);
    InitializeConditionVariable(&watch->started);
    watch->wake = CreateEventW(NULL, FALSE, FALSE, NULL);
    if (watch->wake == NULL) {
        return false;
    }
    watch->thread = CreateThread(NULL, 0U, run_watch, watch, 0U, NULL);
    if (watch->thread == NULL) {
        return false;
    }
    AcquireSRWLockExclusive(&watch->lock);
    while (!watch->running) {
        (void)SleepConditionVariableSRW(&watch->started, &watch->lock, INFINITE, 0U);
    }
    ReleaseSRWLockExclusive(&watch->lock);
    return true;
}

void dock_watch_arm(struct dock_watch *watch, DWORD milliseconds, enum dock_exit code) {
    AcquireSRWLockExclusive(&watch->lock);
    if (!watch->ending) {
        watch->deadline = GetTickCount64() + milliseconds;
        watch->code = code;
        watch->armed = true;
    }
    ReleaseSRWLockExclusive(&watch->lock);
    (void)SetEvent(watch->wake);
}

void dock_watch_disarm(struct dock_watch *watch) {
    AcquireSRWLockExclusive(&watch->lock);
    if (!watch->ending) {
        watch->armed = false;
    }
    ReleaseSRWLockExclusive(&watch->lock);
}

void dock_watch_follow(struct dock_watch *watch, HANDLE session_end, DWORD milliseconds) {
    AcquireSRWLockExclusive(&watch->lock);
    watch->session_end = session_end;
    watch->end_limit = milliseconds;
    ReleaseSRWLockExclusive(&watch->lock);
    (void)SetEvent(watch->wake);
}

bool dock_watch_pause(struct dock_watch *watch, DWORD milliseconds) {
    AcquireSRWLockExclusive(&watch->lock);
    HANDLE session_end = watch->session_end;
    bool ending = watch->ending;
    ReleaseSRWLockExclusive(&watch->lock);
    if (ending) {
        return true;
    }
    if (session_end == NULL) {
        Sleep(milliseconds);
        return false;
    }
    // The event itself, since the thread may not have run since it was set.
    const DWORD result = WaitForSingleObject(session_end, milliseconds);
    if (result == WAIT_FAILED) {
        Sleep(milliseconds);
    }
    AcquireSRWLockExclusive(&watch->lock);
    if (result == WAIT_OBJECT_0) {
        begin_end(watch);
    }
    ending = watch->ending;
    ReleaseSRWLockExclusive(&watch->lock);
    if (ending) {
        (void)SetEvent(watch->wake);
    }
    return ending;
}

DWORD dock_watch_since_end(struct dock_watch *watch) {
    AcquireSRWLockExclusive(&watch->lock);
    const ULONGLONG passed = watch->ending ? GetTickCount64() - watch->ended : 0U;
    ReleaseSRWLockExclusive(&watch->lock);
    return (DWORD)passed;
}

enum dock_exit dock_watch_leave(struct dock_watch *watch, DWORD milliseconds, enum dock_exit code) {
    (void)dock_watch_pause(watch, 0U);
    AcquireSRWLockExclusive(&watch->lock);
    if (!watch->ending) {
        watch->deadline = GetTickCount64() + milliseconds;
        watch->code = code;
        watch->armed = true;
        watch->leaving = true;
    }
    const enum dock_exit decided = watch->code;
    ReleaseSRWLockExclusive(&watch->lock);
    (void)SetEvent(watch->wake);
    return decided;
}

void dock_watch_finish(struct dock_watch *watch, enum dock_exit code) {
    AcquireSRWLockExclusive(&watch->lock);
    end_process(watch, code);
}
