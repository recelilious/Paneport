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

static DWORD WINAPI run_watch(void *parameter) {
    struct dock_watch *watch = parameter;
    AcquireSRWLockExclusive(&watch->lock);
    watch->running = true;
    WakeAllConditionVariable(&watch->changed);
    for (;;) {
        const DWORD left = remaining(watch);
        if (left == 0U) {
            end_process(watch, watch->code);
        }
        (void)SleepConditionVariableSRW(&watch->changed, &watch->lock, left, 0U);
    }
}

bool dock_watch_start(struct dock_watch *watch, struct dock_token *token,
                      const struct dock_observer *observer) {
    *watch = (struct dock_watch){.token = token, .observer = observer, .code = DOCK_EXIT_INTERNAL};
    InitializeSRWLock(&watch->lock);
    InitializeConditionVariable(&watch->changed);
    watch->thread = CreateThread(NULL, 0U, run_watch, watch, 0U, NULL);
    if (watch->thread == NULL) {
        return false;
    }
    AcquireSRWLockExclusive(&watch->lock);
    while (!watch->running) {
        (void)SleepConditionVariableSRW(&watch->changed, &watch->lock, INFINITE, 0U);
    }
    ReleaseSRWLockExclusive(&watch->lock);
    return true;
}

void dock_watch_arm(struct dock_watch *watch, DWORD milliseconds, enum dock_exit code) {
    AcquireSRWLockExclusive(&watch->lock);
    watch->deadline = GetTickCount64() + milliseconds;
    watch->code = code;
    watch->armed = true;
    ReleaseSRWLockExclusive(&watch->lock);
    WakeConditionVariable(&watch->changed);
}

void dock_watch_disarm(struct dock_watch *watch) {
    AcquireSRWLockExclusive(&watch->lock);
    watch->armed = false;
    ReleaseSRWLockExclusive(&watch->lock);
}

void dock_watch_finish(struct dock_watch *watch, enum dock_exit code) {
    AcquireSRWLockExclusive(&watch->lock);
    end_process(watch, code);
}
