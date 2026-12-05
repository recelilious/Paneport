// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S6.5.7: the ring of present times, with its cursor, its overwriting and concurrent writers and
// readers, which the tsan preset checks.

#include <pthread.h>
#include <stdatomic.h>
#include <stddef.h>
#include <stdint.h>

#include "frames.h"
#include "paneport/frames.h"
#include "paneport/host.h"
#include "pp_check.h"

typedef struct read_result_t {
    uint32_t count;
    uint64_t first;
    uint64_t total;
} read_result_t;

static read_result_t read_from(uint64_t from, uint64_t *times, uint32_t capacity) {
    read_result_t result = {0};
    PP_CHECK_EQUAL(
        pp_frames_read(from, times, capacity, &result.count, &result.first, &result.total), PP_OK);
    return result;
}

static void empty_ring(void) {
    uint64_t times[4] = {0};
    const read_result_t result = read_from(0U, times, 4U);
    PP_CHECK_EQUAL(result.count, 0U);
    PP_CHECK_EQUAL(result.first, 0U);
    PP_CHECK_EQUAL(result.total, 0U);
}

static void cursor_reads_each_present_once(void) {
    for (uint64_t i = 0U; i < 10U; i++) {
        pp_frames_record(100U + i);
    }

    uint64_t times[4] = {0};
    uint64_t next = 0U;
    uint32_t seen = 0U;
    for (;;) {
        const read_result_t result = read_from(next, times, 4U);
        PP_CHECK_EQUAL(result.total, 10U);
        if (result.count == 0U) {
            break;
        }
        PP_CHECK_EQUAL(result.first, next);
        for (uint32_t i = 0U; i < result.count; i++) {
            PP_CHECK_EQUAL(times[i], 100U + seen);
            seen++;
        }
        next = result.first + result.count;
    }
    PP_CHECK_EQUAL(seen, 10U);

    // A capacity of 0 reads only the total.
    const read_result_t counted = read_from(0U, NULL, 0U);
    PP_CHECK_EQUAL(counted.count, 0U);
    PP_CHECK_EQUAL(counted.total, 10U);
}

static void old_presents_are_overwritten(void) {
    const uint64_t recorded = (uint64_t)PP_FRAMES_CAPACITY + 100U;
    for (uint64_t i = 0U; i < recorded; i++) {
        pp_frames_record(i);
    }

    uint64_t times[2] = {0};
    const read_result_t result = read_from(0U, times, 2U);
    PP_CHECK_EQUAL(result.total, recorded);
    PP_CHECK_EQUAL(result.first, 100U);
    PP_CHECK_EQUAL(result.count, 2U);
    PP_CHECK_EQUAL(times[0], 100U);
    PP_CHECK_EQUAL(times[1], 101U);

    const read_result_t past = read_from(recorded + 5U, times, 2U);
    PP_CHECK_EQUAL(past.count, 0U);
    PP_CHECK_EQUAL(past.first, recorded + 5U);
}

static void recorded_presents_take_the_clock(void) {
    pp_frames_record_present();
    pp_frames_record_present();

    uint64_t times[2] = {0};
    const read_result_t result = read_from(0U, times, 2U);
    PP_CHECK_EQUAL(result.count, 2U);
    PP_CHECK(times[0] > 0U);
    PP_CHECK(times[1] >= times[0]);
}

static void invalid_arguments(void) {
    uint64_t times[1] = {0};
    uint32_t count = 0U;
    uint64_t first = 0U;
    uint64_t total = 0U;
    PP_CHECK_EQUAL(pp_frames_read(0U, NULL, 1U, &count, &first, &total), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_frames_read(0U, times, 1U, NULL, &first, &total), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_frames_read(0U, times, 1U, &count, NULL, &total), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_frames_read(0U, times, 1U, &count, &first, NULL), PP_E_INVALID_ARGUMENT);
}

#define WRITERS 3U
#define PRESENTS_PER_WRITER 20000U

static _Atomic(uint32_t) s_writers_done;

// Each writer records times that name it and count up, so that a reader can tell a torn or a
// repeated value from a real one.
static void *write_presents(void *argument) {
    const uint64_t writer = *(const uint64_t *)argument;
    for (uint64_t i = 1U; i <= PRESENTS_PER_WRITER; i++) {
        pp_frames_record((writer << 32U) | i);
    }
    atomic_fetch_add(&s_writers_done, 1U);
    return NULL;
}

static void concurrent_writes_and_reads(void) {
    pthread_t threads[WRITERS];
    uint64_t writers[WRITERS];
    for (uint32_t i = 0U; i < WRITERS; i++) {
        writers[i] = i + 1U;
        PP_CHECK_EQUAL(pthread_create(&threads[i], NULL, write_presents, &writers[i]), 0);
    }

    uint64_t times[512] = {0};
    uint64_t next = 0U;
    uint64_t last_of[WRITERS + 1U] = {0};
    bool done = false;
    while (!done) {
        done = atomic_load(&s_writers_done) == WRITERS;
        read_result_t result = read_from(next, times, 512U);
        while (result.count > 0U) {
            PP_CHECK(result.first >= next);
            for (uint32_t i = 0U; i < result.count; i++) {
                const uint64_t writer = times[i] >> 32U;
                const uint64_t number = times[i] & 0xFFFFFFFFU;
                PP_CHECK(writer >= 1U && writer <= WRITERS);
                PP_CHECK(number > last_of[writer] && number <= PRESENTS_PER_WRITER);
                last_of[writer] = number;
            }
            next = result.first + result.count;
            result = read_from(next, times, 512U);
        }
    }

    for (uint32_t i = 0U; i < WRITERS; i++) {
        PP_CHECK_EQUAL(pthread_join(threads[i], NULL), 0);
    }
    PP_CHECK_EQUAL(read_from(0U, NULL, 0U).total, (uint64_t)WRITERS * PRESENTS_PER_WRITER);
    PP_CHECK_EQUAL(next, (uint64_t)WRITERS * PRESENTS_PER_WRITER);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"empty_ring", empty_ring},
        {"cursor_reads_each_present_once", cursor_reads_each_present_once},
        {"old_presents_are_overwritten", old_presents_are_overwritten},
        {"recorded_presents_take_the_clock", recorded_presents_take_the_clock},
        {"invalid_arguments", invalid_arguments},
        {"concurrent_writes_and_reads", concurrent_writes_and_reads},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
