// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "main_loop.h"

#import <CoreFoundation/CoreFoundation.h>

#include <errno.h>
#include <pthread.h>
#include <stdbool.h>
#include <stdint.h>
#include <time.h>

// One second, in nanoseconds.
#define PP_MAIN_LOOP_SECOND INT64_C(1000000000)

// The time now on the monotonic clock, in nanoseconds.
static int64_t now_nanoseconds(void) {
    struct timespec now;
    (void)clock_gettime(CLOCK_MONOTONIC, &now);
    return ((int64_t)now.tv_sec * PP_MAIN_LOOP_SECOND) + (int64_t)now.tv_nsec;
}

// Sleeps for the given number of nanoseconds, and again for the rest after a signal.
static void sleep_for(int64_t nanoseconds) {
    if (nanoseconds <= 0) {
        return;
    }
    struct timespec step = {
        .tv_sec = (time_t)(nanoseconds / PP_MAIN_LOOP_SECOND),
        .tv_nsec = (long)(nanoseconds % PP_MAIN_LOOP_SECOND),
    };
    struct timespec left = {0, 0};
    while (nanosleep(&step, &left) != 0 && errno == EINTR) {
        step = left;
    }
}

void pp_main_loop_wait(long nanoseconds) {
    if (nanoseconds <= 0) {
        return;
    }
    if (pthread_main_np() == 0) {
        sleep_for(nanoseconds);
        return;
    }
    const int64_t end = now_nanoseconds() + nanoseconds;
    int64_t left = nanoseconds;
    while (left > 0) {
        bool empty = false;
        @autoreleasepool {
            // The default mode of the main run loop holds the main dispatch queue, so a run ends
            // when its time is up, or earlier when something stops the run loop.
            empty = CFRunLoopRunInMode(kCFRunLoopDefaultMode, (CFTimeInterval)left / 1.0e9,
                                       false) == kCFRunLoopRunFinished;
        }
        left = end - now_nanoseconds();
        if (empty) {
            // A mode that holds nothing returns at once, so the rest of the time is slept.
            sleep_for(left);
            return;
        }
    }
}
