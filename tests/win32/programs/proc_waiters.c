// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_waiters.exe, the program of the case ended_waiters (S8.1.7): TerminateThread ends threads
// that wait for a kernel object, and the threads that still wait must get every signal that comes
// after that. It takes no argument.
//
// In each round six threads wait in each of four ways: for an auto-reset event, for a semaphore,
// for a mutex that another thread owns, and for two semaphores at once. Every second one is ended,
// in half of the rounds after a pause in which all of them reach their wait, in the others at once.
// New threads then write over their stacks, in case one got the memory of a thread that ended. The
// signals that follow are just enough for the threads that are left: a signal that an ended thread
// took would be missing, and one thread would wait until the bound. Nothing may be left over.
// The mutex becomes free because its owner is ended, so one thread gets it as abandoned.
//
// Critical sections, SRW locks, condition variables and WaitOnAddress have no part here. They keep
// the list of their waiters on the waiters' stacks, and Windows frees the stack of a thread that
// TerminateThread ends, so that the next wake crashes there.

#include <stdbool.h>
#include <stddef.h>

#include <windows.h>

#include "test_output.h"

#define PROGRAM "proc_waiters"

#define ROUNDS 20U

// The threads that wait in one way, and how many of them are left after the ends.
#define WAITERS 6U
#define LEFT 3

// The new threads of a round, and how much of its stack each writes over.
#define FILLERS 12U
#define FILLER_BYTES 32768U

#define PAUSE_MS 30U
#define BOUND_MS 10000U
#define END_CODE 9U

enum way { WAY_EVENT, WAY_SEMAPHORE, WAY_MUTEX, WAY_BOTH, WAYS };

struct round;

struct waiter {
    struct round *round;
    enum way way;
};

struct round {
    HANDLE event;
    HANDLE semaphore;
    HANDLE mutex;
    HANDLE both[2]; // semaphores
    HANDLE never;   // an event that nobody sets, for which the owner of the mutex waits
    HANDLE owner;
    HANDLE threads[WAYS][WAITERS];
    struct waiter waiters[WAYS];
    volatile LONG owned;
    volatile LONG waiting; // threads that are about to wait
    volatile LONG passed[WAYS];
    volatile LONG abandoned;
};

// Static, because the threads of a round that failed may still use it when main returns.
static struct round current;

// ---- the threads ----

static DWORD WINAPI own_mutex(void *argument) {
    struct round *round = argument;

    if (WaitForSingleObject(round->mutex, INFINITE) == WAIT_OBJECT_0) {
        (void)InterlockedIncrement(&round->owned);
        (void)WaitForSingleObject(round->never, INFINITE);
    }
    return 0U;
}

static DWORD WINAPI wait_for_signal(void *argument) {
    const struct waiter *waiter = argument;
    struct round *round = waiter->round;
    bool passed = false;

    (void)InterlockedIncrement(&round->waiting);
    switch (waiter->way) {
    case WAY_EVENT:
        passed = WaitForSingleObject(round->event, INFINITE) == WAIT_OBJECT_0;
        break;
    case WAY_SEMAPHORE:
        passed = WaitForSingleObject(round->semaphore, INFINITE) == WAIT_OBJECT_0;
        break;
    case WAY_MUTEX: {
        const DWORD waited = WaitForSingleObject(round->mutex, INFINITE);
        if (waited == WAIT_ABANDONED_0) {
            (void)InterlockedIncrement(&round->abandoned);
        }
        passed = ((waited == WAIT_OBJECT_0 || waited == WAIT_ABANDONED_0) &&
                  ReleaseMutex(round->mutex) != 0) != 0;
        break;
    }
    case WAY_BOTH:
        passed = WaitForMultipleObjects(2U, round->both, TRUE, INFINITE) < WAIT_OBJECT_0 + 2U;
        break;
    case WAYS:
        break;
    }
    if (passed) {
        (void)InterlockedIncrement(&round->passed[waiter->way]);
    }
    return 0U;
}

static DWORD WINAPI fill_stack(void *argument) {
    volatile unsigned char bytes[FILLER_BYTES];

    (void)argument;
    for (size_t index = 0U; index < sizeof(bytes); index++) {
        bytes[index] = 0xA5U;
    }
    return bytes[0];
}

// ---- the parts of a round ----

// Waits until the count has reached the number. False when it has not within the bound.
static bool reaches(const volatile LONG *count, LONG number) {
    const ULONGLONG start = GetTickCount64();

    while (*count < number) {
        if (GetTickCount64() - start > BOUND_MS) {
            return false;
        }
        Sleep(1U);
    }
    return true;
}

static bool has_ended(HANDLE thread) {
    return WaitForSingleObject(thread, BOUND_MS) == WAIT_OBJECT_0;
}

// Ends the thread, and is true once its handle says so and gives the exit code.
static bool end_thread(HANDLE thread) {
    DWORD code = 0U;

    return (TerminateThread(thread, END_CODE) != 0 && has_ended(thread) &&
            GetExitCodeThread(thread, &code) != 0 && code == END_CODE) != 0;
}

// Makes the objects and starts the threads. True once the mutex has its owner and every waiter is
// about to wait.
static bool start_round(struct round *round) {
    *round = (struct round){
        .event = CreateEventW(NULL, FALSE, FALSE, NULL),
        .semaphore = CreateSemaphoreW(NULL, 0, LEFT, NULL),
        .mutex = CreateMutexW(NULL, FALSE, NULL),
        .both = {CreateSemaphoreW(NULL, 0, LEFT, NULL), CreateSemaphoreW(NULL, 0, LEFT, NULL)},
        .never = CreateEventW(NULL, TRUE, FALSE, NULL),
    };
    if (round->event == NULL || round->semaphore == NULL || round->mutex == NULL ||
        round->both[0] == NULL || round->both[1] == NULL || round->never == NULL) {
        return false;
    }
    round->owner = CreateThread(NULL, 0U, own_mutex, round, 0U, NULL);
    if (round->owner == NULL || !reaches(&round->owned, 1)) {
        return false;
    }
    for (unsigned index = 0U; index < WAITERS; index++) {
        for (unsigned way = 0U; way < (unsigned)WAYS; way++) {
            round->waiters[way] = (struct waiter){.round = round, .way = (enum way)way};
            round->threads[way][index] =
                CreateThread(NULL, 0U, wait_for_signal, &round->waiters[way], 0U, NULL);
            if (round->threads[way][index] == NULL) {
                return false;
            }
        }
    }
    return reaches(&round->waiting, (LONG)(WAITERS * (unsigned)WAYS));
}

static bool end_every_second(const struct round *round) {
    bool passed = true;

    for (unsigned way = 0U; way < (unsigned)WAYS; way++) {
        for (unsigned index = 0U; index < WAITERS; index += 2U) {
            passed = (end_thread(round->threads[way][index]) && passed) != 0;
        }
    }
    return passed;
}

static bool run_fillers(void) {
    bool passed = true;

    for (unsigned index = 0U; index < FILLERS; index++) {
        HANDLE filler = CreateThread(NULL, 0U, fill_stack, NULL, 0U, NULL);
        passed = (filler != NULL && has_ended(filler) && passed) != 0;
        if (filler != NULL) {
            (void)CloseHandle(filler);
        }
    }
    return passed;
}

// Gives the threads that wait in one way as many signals as there are threads left. True when all
// of these pass and the objects have no signal left over.
static bool signal_threads(struct round *round, enum way way) {
    volatile LONG *passed = &round->passed[way];

    switch (way) {
    case WAY_EVENT:
        for (LONG count = 1; count <= LEFT; count++) {
            if (SetEvent(round->event) == 0 || !reaches(passed, count)) {
                return false;
            }
        }
        return WaitForSingleObject(round->event, 0U) == WAIT_TIMEOUT;
    case WAY_SEMAPHORE:
        return (ReleaseSemaphore(round->semaphore, LEFT, NULL) != 0 && reaches(passed, LEFT) &&
                WaitForSingleObject(round->semaphore, 0U) == WAIT_TIMEOUT) != 0;
    case WAY_MUTEX:
        return (end_thread(round->owner) && reaches(passed, LEFT) && round->abandoned == 1 &&
                WaitForSingleObject(round->mutex, 0U) == WAIT_OBJECT_0 &&
                ReleaseMutex(round->mutex) != 0) != 0;
    case WAY_BOTH:
        return (ReleaseSemaphore(round->both[0], LEFT, NULL) != 0 &&
                ReleaseSemaphore(round->both[1], LEFT, NULL) != 0 && reaches(passed, LEFT) &&
                WaitForSingleObject(round->both[0], 0U) == WAIT_TIMEOUT &&
                WaitForSingleObject(round->both[1], 0U) == WAIT_TIMEOUT) != 0;
    case WAYS:
        break;
    }
    return false;
}

static bool close_round(const struct round *round) {
    const HANDLE objects[] = {
        round->event,   round->semaphore, round->mutex, round->both[0],
        round->both[1], round->never,     round->owner,
    };
    bool passed = true;

    for (unsigned way = 0U; way < (unsigned)WAYS; way++) {
        for (unsigned index = 0U; index < WAITERS; index++) {
            passed = (has_ended(round->threads[way][index]) && passed) != 0;
            (void)CloseHandle(round->threads[way][index]);
        }
    }
    for (size_t index = 0U; index < sizeof(objects) / sizeof(objects[0]); index++) {
        (void)CloseHandle(objects[index]);
    }
    return passed;
}

// Runs one round and notes for each way whether its threads passed. False ends the program's run.
static bool run_round(struct pp_test_run *run, bool pause, bool passed[WAYS]) {
    struct round *round = &current;
    bool all_passed = true;

    if (!pp_test_check(run, start_round(round), "every thread is about to wait")) {
        return false;
    }
    if (pause) {
        Sleep(PAUSE_MS);
    }
    if (!pp_test_check(run, end_every_second(round), "TerminateThread ends a thread that waits") ||
        !pp_test_check(run, run_fillers(), "new threads run")) {
        return false;
    }
    for (unsigned way = 0U; way < (unsigned)WAYS; way++) {
        passed[way] = signal_threads(round, (enum way)way);
        all_passed = (passed[way] && all_passed) != 0;
    }
    // After a failure some threads still wait, and there is nothing more to learn from them.
    return (all_passed &&
            pp_test_check(run, close_round(round), "every thread of a round has ended")) != 0;
}

int main(void) {
    static const char *const texts[WAYS] = {
        [WAY_EVENT] = "every set of an auto-reset event reaches a thread that is left",
        [WAY_SEMAPHORE] = "every count of a semaphore reaches a thread that is left",
        [WAY_MUTEX] = "a mutex whose owner ended reaches every thread that is left",
        [WAY_BOTH] = "every count of two semaphores at once reaches a thread that is left",
    };
    struct pp_test_run run = {PROGRAM, 0U, false};
    bool passed[WAYS] = {false};
    unsigned rounds = 0U;

    while (rounds < ROUNDS && run_round(&run, rounds % 2U == 0U, passed)) {
        rounds++;
    }
    (void)pp_test_check(&run, rounds == ROUNDS, "every round passes");
    for (unsigned way = 0U; way < (unsigned)WAYS; way++) {
        pp_test_line(&run, PROGRAM ": %s: %s", texts[way], pp_test_verdict(passed[way]));
    }
    return pp_test_finish(&run, 0);
}
