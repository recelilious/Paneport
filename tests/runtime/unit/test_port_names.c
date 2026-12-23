// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The counter of Mach port names, which the case member dead_names_max uses: it sees a thread's
// port whose send right was taken and not given back, and not one that was given back.

#include <pthread.h>
#include <stdbool.h>
#include <stdint.h>
#include <time.h>

#include <mach/mach.h>

#include "port_names.h"
#include "pp_check.h"

#define PP_THREADS 8U
// How long the names may take to die or to go after their threads were joined, the step between
// two counts, and how long the case of the returned rights waits before its first count.
#define PP_DEAD_SECONDS 5
#define PP_DEAD_STEP_NANOSECONDS 20000000L
#define PP_SETTLE_NANOSECONDS 300000000L

static void wait_nanoseconds(long nanoseconds) {
    const struct timespec step = {.tv_sec = 0, .tv_nsec = nanoseconds};
    (void)nanosleep(&step, NULL);
}

static void *keep_right(void *argument) {
    (void)mach_thread_self();
    return argument;
}

static void *give_right_back(void *argument) {
    const mach_port_t self = mach_thread_self();
    (void)mach_port_deallocate(mach_task_self(), self);
    return argument;
}

static void run_threads(void *(*body)(void *)) {
    pthread_t threads[PP_THREADS];
    for (uint32_t index = 0; index < PP_THREADS; index++) {
        PP_CHECK(pthread_create(&threads[index], NULL, body, NULL) == 0);
    }
    for (uint32_t index = 0; index < PP_THREADS; index++) {
        PP_CHECK(pthread_join(threads[index], NULL) == 0);
    }
}

static uint32_t count_dead_names(void) {
    uint32_t names = 0U;
    uint32_t dead = 0U;
    PP_CHECK(pp_port_names_count(&names, &dead));
    PP_CHECK(dead <= names);
    return dead;
}

// Counts until the dead names are at least `least` and at most `most`, and fails after
// PP_DEAD_SECONDS.
static void wait_for_dead_names(uint32_t least, uint32_t most) {
    struct timespec start;
    PP_CHECK(clock_gettime(CLOCK_MONOTONIC, &start) == 0);
    for (;;) {
        const uint32_t dead = count_dead_names();
        if (dead >= least && dead <= most) {
            return;
        }
        struct timespec now;
        PP_CHECK(clock_gettime(CLOCK_MONOTONIC, &now) == 0);
        PP_CHECK(now.tv_sec - start.tv_sec <= PP_DEAD_SECONDS);
        wait_nanoseconds(PP_DEAD_STEP_NANOSECONDS);
    }
}

static void kept_rights_are_counted(void) {
    const uint32_t before = count_dead_names();
    run_threads(keep_right);
    wait_for_dead_names(before + PP_THREADS, UINT32_MAX);
}

static void given_back_rights_are_not(void) {
    const uint32_t before = count_dead_names();
    run_threads(give_right_back);
    wait_nanoseconds(PP_SETTLE_NANOSECONDS);
    wait_for_dead_names(0U, before);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"kept_rights_are_counted", kept_rights_are_counted},
        {"given_back_rights_are_not", given_back_rights_are_not},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
