// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// poll_waits.exe: what it costs to wait for a millisecond again and again, as the idle workers of a
// game engine do. Four threads do nothing else for some seconds, in one of the ways below, and the
// program prints how many rounds they made. The harness says beside it what processor time the run
// took and how much of that was the wineserver's, so that the difference between a way and "none"
// is the price of its rounds. The program judges no time, only that every wait ended as it must.
//
// The arguments, in this order:
//
//   <way>       new-timer: makes a waitable timer, sets it, waits for it and closes it
//               one-timer: sets the timer that the thread made at its start, and waits for it
//               sleep:     calls Sleep
//               none:      waits once, until the end of the run
//   <seconds>   how long the threads do it, from 1 to 600
//
// An unknown or malformed argument exits with 2. On Windows a round takes as long as the timer's
// resolution, which the program does not change, so its counts there are lower.

#include <stdbool.h>
#include <stdlib.h>
#include <string.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PROGRAM "poll_waits"

#define THREADS 4U
#define EXIT_ARGUMENTS 2
#define MAX_SECONDS 600UL

// One millisecond, as Sleep takes it and as a timer does: in units of 100 ns, negative because it
// counts from now.
#define ROUND_MS 1U
#define ROUND_DUE (-10000LL)

// How long the program stays after its result, so that the harness still finds the wineserver,
// which ends with its last process, and can read its time.
#define LINGER_MS 100U

// One thread's work. The main thread reads the rest once the thread has ended.
struct worker {
    HANDLE thread;
    bool (*wait)(HANDLE timer);
    unsigned long rounds;
    bool passed;
};

struct way {
    const char *name;
    bool (*wait)(HANDLE timer);
};

// Set at the end of the run. "none" waits for it, and the others look at it in each round without a
// system call.
static HANDLE g_end;
static volatile LONG g_ended;

static bool wait_for_timer(HANDLE timer) {
    LARGE_INTEGER due;
    due.QuadPart = ROUND_DUE;
    if (!SetWaitableTimer(timer, &due, 0, NULL, NULL, FALSE)) {
        return false;
    }
    return WaitForSingleObject(timer, INFINITE) == WAIT_OBJECT_0;
}

static bool wait_new_timer(HANDLE timer) {
    (void)timer;
    HANDLE own = CreateWaitableTimerW(NULL, TRUE, NULL);
    if (own == NULL) {
        return false;
    }
    const bool waited = wait_for_timer(own);
    if (!CloseHandle(own)) {
        return false;
    }
    return waited;
}

static bool wait_sleep(HANDLE timer) {
    (void)timer;
    Sleep(ROUND_MS);
    return true;
}

static bool wait_none(HANDLE timer) {
    (void)timer;
    return WaitForSingleObject(g_end, INFINITE) == WAIT_OBJECT_0;
}

static const struct way g_ways[] = {
    {"new-timer", wait_new_timer},
    {"one-timer", wait_for_timer},
    {"sleep", wait_sleep},
    {"none", wait_none},
};

// Every thread makes the timer, so that the ways differ in their rounds alone.
static DWORD WINAPI work(LPVOID parameter) {
    struct worker *worker = parameter;
    HANDLE timer = CreateWaitableTimerW(NULL, FALSE, NULL);
    worker->passed = timer != NULL;
    while (worker->passed && g_ended == 0) {
        worker->passed = worker->wait(timer);
        worker->rounds++;
    }
    if (timer != NULL) {
        (void)CloseHandle(timer);
    }
    return 0;
}

static const struct way *way_of(const char *name) {
    for (size_t i = 0U; i < sizeof g_ways / sizeof g_ways[0]; i++) {
        if (strcmp(name, g_ways[i].name) == 0) {
            return &g_ways[i];
        }
    }
    return NULL;
}

static void run_way(struct pp_test_run *run, const struct way *way, unsigned long seconds) {
    struct worker workers[THREADS];
    memset(workers, 0, sizeof workers);
    const ULONGLONG start = GetTickCount64();
    for (unsigned i = 0U; i < THREADS; i++) {
        workers[i].wait = way->wait;
        workers[i].thread = CreateThread(NULL, 0U, work, &workers[i], 0U, NULL);
        (void)pp_test_check(run, workers[i].thread != NULL, "a thread starts");
    }
    Sleep((DWORD)(seconds * 1000UL));
    (void)InterlockedExchange(&g_ended, 1);
    (void)SetEvent(g_end);
    unsigned long rounds = 0UL;
    bool passed = true;
    for (unsigned i = 0U; i < THREADS; i++) {
        if (workers[i].thread == NULL) {
            passed = false;
            continue;
        }
        (void)WaitForSingleObject(workers[i].thread, INFINITE);
        (void)CloseHandle(workers[i].thread);
        rounds += workers[i].rounds;
        if (!workers[i].passed || workers[i].rounds == 0UL) {
            passed = false;
        }
    }
    pp_test_line(run, PROGRAM ": %lu rounds in %llu ms", rounds, GetTickCount64() - start);
    (void)pp_test_check(run, passed, "every thread waits as it must");
    pp_test_line(run, PROGRAM ": every wait ends as it must: %s", pp_test_verdict(passed));
}

int main(int argc, char **argv) {
    struct pp_test_run run = {PROGRAM, 0U, false};
    const struct way *way = argc == 3 ? way_of(argv[1]) : NULL;
    char *end = NULL;
    const unsigned long seconds = way != NULL ? strtoul(argv[2], &end, 10) : 0UL;
    if (seconds == 0UL || seconds > MAX_SECONDS || *end != '\0') {
        pp_test_line(&run, PROGRAM ": the arguments are a way to wait and 1 to 600 seconds");
        return EXIT_ARGUMENTS;
    }
    pp_test_line(&run, PROGRAM ": %u threads, %s", THREADS, way->name);
    g_end = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (pp_test_check(&run, g_end != NULL, "the event is made")) {
        run_way(&run, way, seconds);
        (void)CloseHandle(g_end);
    }
    const int exit_code = pp_test_finish(&run, 0);
    Sleep(LINGER_MS);
    return exit_code;
}
