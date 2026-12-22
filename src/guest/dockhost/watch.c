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

// The lock is held from the decision to the end, so the main thread cannot pass it in between.
static DWORD WINAPI run_watch(void *parameter) {
    struct dock_watch *watch = parameter;
    AcquireSRWLockExclusive(&watch->lock);
    watch->running = true;
    WakeAllConditionVariable(&watch->changed);
    while (!watch->stopping) {
        const DWORD left = remaining(watch);
        if (left == 0U) {
            dock_token_wipe(watch->token);
            if (watch->observer != NULL) {
                watch->observer->end(watch->code, watch->token);
            }
            (void)TerminateProcess(GetCurrentProcess(), (UINT)watch->code);
        }
        (void)SleepConditionVariableSRW(&watch->changed, &watch->lock, left, 0U);
    }
    ReleaseSRWLockExclusive(&watch->lock);
    return 0U;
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

void dock_watch_stop(struct dock_watch *watch) {
    if (watch->thread == NULL) {
        return;
    }
    AcquireSRWLockExclusive(&watch->lock);
    watch->stopping = true;
    ReleaseSRWLockExclusive(&watch->lock);
    WakeConditionVariable(&watch->changed);
    (void)WaitForSingleObject(watch->thread, INFINITE);
    (void)CloseHandle(watch->thread);
    watch->thread = NULL;
}
