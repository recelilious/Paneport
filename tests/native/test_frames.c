// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S6.5.7: the ring of present times, with its cursor, its overwriting and concurrent writers and
// readers, which the tsan preset checks.

#include <pthread.h>
#include <stdatomic.h>
#include <stddef.h>
#include <stdint.h>
#include <time.h>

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

// A reader's view of the whole ring: every present it can copy from 0.
static uint64_t s_all[PP_FRAMES_CAPACITY];

// A time uses all 64 bits, and both of its halves come back whole.
static void full_width_times_read_back(void) {
    static const uint64_t times[] = {
        UINT64_C(0xFEDCBA9876543210),
        UINT64_C(0xFFFFFFFFFFFFFFFF),
        UINT64_C(0x00000000FFFFFFFF),
        UINT64_C(0xFFFFFFFF00000000),
        UINT64_C(0),
    };
    for (size_t i = 0U; i < sizeof(times) / sizeof(times[0]); i++) {
        pp_frames_record(times[i]);
    }
    uint64_t read[8] = {0};
    const read_result_t result = read_from(0U, read, 8U);
    PP_CHECK_EQUAL(result.count, 5U);
    for (uint32_t i = 0U; i < result.count; i++) {
        PP_CHECK_EQUAL(read[i], times[i]);
    }
}

// A writer that took sequence 0 and was held back while others lapped the ring must not take the
// slot of the present that lapped it: the newer present stays, and the reader sees all of them.
static void lapped_writer_does_not_clobber(void) {
    const uint64_t held = pp_frames_take();
    PP_CHECK_EQUAL(held, 0U);
    for (uint64_t i = 0U; i < PP_FRAMES_CAPACITY; i++) {
        pp_frames_record(1000U + i);
    }
    // The newest present shares its slot with the held writer's.
    pp_frames_publish(held, 99U);

    const read_result_t result = read_from(0U, s_all, PP_FRAMES_CAPACITY);
    PP_CHECK_EQUAL(result.total, (uint64_t)PP_FRAMES_CAPACITY + 1U);
    PP_CHECK_EQUAL(result.first, 1U);
    PP_CHECK_EQUAL(result.count, PP_FRAMES_CAPACITY);
    for (uint32_t i = 0U; i < result.count; i++) {
        PP_CHECK_EQUAL(s_all[i], 1000U + i);
    }
}

// The same, with the held writer lapped twice and its slot written by two later presents.
static void writer_lapped_twice_does_not_clobber(void) {
    const uint64_t held = pp_frames_take();
    for (uint64_t i = 0U; i < 2U * (uint64_t)PP_FRAMES_CAPACITY; i++) {
        pp_frames_record(1000U + i);
    }
    pp_frames_publish(held, 99U);

    const read_result_t result = read_from(0U, s_all, PP_FRAMES_CAPACITY);
    PP_CHECK_EQUAL(result.total, (2U * (uint64_t)PP_FRAMES_CAPACITY) + 1U);
    PP_CHECK_EQUAL(result.first, (uint64_t)PP_FRAMES_CAPACITY + 1U);
    PP_CHECK_EQUAL(result.count, PP_FRAMES_CAPACITY);
    for (uint32_t i = 0U; i < result.count; i++) {
        PP_CHECK_EQUAL(s_all[i], 1000U + PP_FRAMES_CAPACITY + i);
    }
}

// A writer that never publishes holds the reader only until later presents overwrite its number.
static void unpublished_present_is_skipped_once_lapped(void) {
    const uint64_t lost = pp_frames_take();
    PP_CHECK_EQUAL(lost, 0U);
    // Before the lap the reader is held at number 0.
    const read_result_t held = read_from(0U, s_all, PP_FRAMES_CAPACITY);
    PP_CHECK_EQUAL(held.first, 0U);
    PP_CHECK_EQUAL(held.count, 0U);
    for (uint64_t i = 0U; i < PP_FRAMES_CAPACITY; i++) {
        pp_frames_record(1000U + i);
    }

    const read_result_t result = read_from(0U, s_all, PP_FRAMES_CAPACITY);
    PP_CHECK_EQUAL(result.first, 1U);
    PP_CHECK_EQUAL(result.count, PP_FRAMES_CAPACITY);
    PP_CHECK_EQUAL(s_all[0], 1000U);
    PP_CHECK_EQUAL(s_all[PP_FRAMES_CAPACITY - 1U], 1000U + PP_FRAMES_CAPACITY - 1U);
}

// A present that is only taken stops the copy before it, and the next call has it once published.
static void pending_present_waits_for_its_writer(void) {
    uint64_t times[8] = {0};
    pp_frames_record(10U);
    const uint64_t held = pp_frames_take();
    pp_frames_record(30U);
    pp_frames_record(40U);

    read_result_t result = read_from(0U, times, 8U);
    PP_CHECK_EQUAL(result.total, 4U);
    PP_CHECK_EQUAL(result.first, 0U);
    PP_CHECK_EQUAL(result.count, 1U);
    PP_CHECK_EQUAL(times[0], 10U);

    result = read_from(1U, times, 8U);
    PP_CHECK_EQUAL(result.first, 1U);
    PP_CHECK_EQUAL(result.count, 0U);

    pp_frames_publish(held, 20U);
    result = read_from(1U, times, 8U);
    PP_CHECK_EQUAL(result.first, 1U);
    PP_CHECK_EQUAL(result.count, 3U);
    PP_CHECK_EQUAL(times[0], 20U);
    PP_CHECK_EQUAL(times[1], 30U);
    PP_CHECK_EQUAL(times[2], 40U);
}

// The writer of the older present publishes after the newer one took its number and before it
// published: both are written, in order, and the reader sees the newer one only once it is there.
static void older_writer_publishes_before_the_newer(void) {
    const uint64_t older = pp_frames_take();
    for (uint64_t i = 1U; i < PP_FRAMES_CAPACITY; i++) {
        pp_frames_record(1000U + i);
    }
    const uint64_t newer = pp_frames_take();
    PP_CHECK_EQUAL(newer, older + PP_FRAMES_CAPACITY);
    pp_frames_publish(older, 500U);

    // The slot still holds the older present, which the newer number has made stale.
    read_result_t result = read_from(0U, s_all, PP_FRAMES_CAPACITY);
    PP_CHECK_EQUAL(result.first, 1U);
    PP_CHECK_EQUAL(result.count, PP_FRAMES_CAPACITY - 1U);

    pp_frames_publish(newer, 2000U);
    result = read_from(0U, s_all, PP_FRAMES_CAPACITY);
    PP_CHECK_EQUAL(result.first, 1U);
    PP_CHECK_EQUAL(result.count, PP_FRAMES_CAPACITY);
    PP_CHECK_EQUAL(s_all[0], 1001U);
    PP_CHECK_EQUAL(s_all[PP_FRAMES_CAPACITY - 1U], 2000U);
}

#define WRITERS 3U
#define PRESENTS_PER_WRITER 20000U
// The first writer holds every so many of its numbers back for a while, which other writers lap
// when they are quick enough; the test does not require it, the deterministic cases do.
#define HELD_EVERY 997U
#define HELD_NS 3000000L

static _Atomic(uint32_t) s_writers_done;

// Each writer records times that name it and count up, so that a reader can tell a torn or a
// repeated value from a real one.
static void *write_presents(void *argument) {
    const uint64_t writer = *(const uint64_t *)argument;
    for (uint64_t i = 1U; i <= PRESENTS_PER_WRITER; i++) {
        if (writer == 1U && i % HELD_EVERY == 0U) {
            const uint64_t sequence = pp_frames_take();
            const struct timespec hold = {.tv_sec = 0, .tv_nsec = HELD_NS};
            nanosleep(&hold, NULL);
            pp_frames_publish(sequence, (writer << 32U) | i);
        } else {
            pp_frames_record((writer << 32U) | i);
        }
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
        {"full_width_times_read_back", full_width_times_read_back},
        {"lapped_writer_does_not_clobber", lapped_writer_does_not_clobber},
        {"writer_lapped_twice_does_not_clobber", writer_lapped_twice_does_not_clobber},
        {"unpublished_present_is_skipped_once_lapped", unpublished_present_is_skipped_once_lapped},
        {"pending_present_waits_for_its_writer", pending_present_waits_for_its_writer},
        {"older_writer_publishes_before_the_newer", older_writer_publishes_before_the_newer},
        {"concurrent_writes_and_reads", concurrent_writes_and_reads},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
