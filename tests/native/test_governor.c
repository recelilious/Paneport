// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S6.3.5 and the governor's exports: pressure and thermal events reach the callback only on the
// event thread, whatever thread caused them, and pp_memory_get_status and pp_memory_get_timeline
// report the readings. The memory and thermal stubs of the macOS builds stand for the system.

#include <pthread.h>
#include <stdatomic.h>
#include <stddef.h>
#include <stdint.h>
#include <string.h>

#include "event_thread.h"
#include "governor/governor.h"
#include "paneport/frames.h"
#include "paneport/host.h"
#include "paneport/memory.h"
#include "paneport/testing.h"
#include "pp_check.h"
#include "test_support.h"

#define MIB (UINT64_C(1024) * 1024U)

enum { THREADS = 4, READINGS = 2000, MAX_SEEN = 32 };

// Available memory that is far from the limit, and that is at the critical level.
#define FAR_BYTES (5000U * MIB)
#define CRITICAL_BYTES (400U * MIB)

// The governor's events that the callback received. last_pressure is the newest level, or -1
// before any.
typedef struct seen_t {
    pthread_mutex_t mutex;
    uint32_t count;
    uint32_t kinds[MAX_SEEN];
    int64_t codes[MAX_SEEN];
    _Atomic(uint64_t) total;
    _Atomic(int64_t) last_pressure;
    bool repeated_level;
} seen_t;

static void seen_init(seen_t *seen) {
    memset(seen, 0, sizeof *seen);
    PP_CHECK_EQUAL(pthread_mutex_init(&seen->mutex, NULL), 0);
    atomic_init(&seen->total, 0U);
    atomic_init(&seen->last_pressure, -1);
}

static void record_event(const pp_event_t *event, void *user_data) {
    if (event->kind != PP_EVENT_MEMORY_PRESSURE && event->kind != PP_EVENT_THERMAL_STATE_CHANGED) {
        return;
    }
    seen_t *seen = user_data;
    PP_CHECK(pp_event_thread_is_current());
    (void)pthread_mutex_lock(&seen->mutex);
    if (seen->count < (uint32_t)MAX_SEEN) {
        seen->kinds[seen->count] = event->kind;
        seen->codes[seen->count] = event->code;
        seen->count++;
    }
    if (event->kind == PP_EVENT_MEMORY_PRESSURE) {
        // An event is posted for a change only.
        if (atomic_exchange(&seen->last_pressure, event->code) == event->code) {
            seen->repeated_level = true;
        }
    }
    (void)pthread_mutex_unlock(&seen->mutex);
    (void)atomic_fetch_add(&seen->total, 1U);
}

static void wait_for_pressure(seen_t *seen, int64_t level) {
    for (int round = 0; round < 60000 && atomic_load(&seen->last_pressure) != level; round++) {
        pp_sleep_milliseconds(1);
    }
    PP_CHECK_EQUAL(atomic_load(&seen->last_pressure), level);
}

static void start_watched_host(seen_t *seen) {
    seen_init(seen);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_set_event_callback(record_event, seen), PP_OK);
}

static void set_available(uint64_t available_bytes) {
    PP_CHECK_EQUAL(pp_test_set_memory_stub(available_bytes, 0U), PP_OK);
}

static void read_budget(void) {
    pp_memory_budget_t budget = {.struct_size = (uint32_t)sizeof(pp_memory_budget_t)};
    PP_CHECK_EQUAL(pp_memory_get_budget(&budget), PP_OK);
}

static pp_memory_status_t read_status(void) {
    pp_memory_status_t status = {.struct_size = (uint32_t)sizeof(pp_memory_status_t)};
    PP_CHECK_EQUAL(pp_memory_get_status(&status), PP_OK);
    return status;
}

// The first thread moves the headroom between far and critical; every thread reads.
static void *read_while_the_headroom_moves(void *argument) {
    const pp_thread_argument_t *thread = argument;
    for (int reading = 0; reading < READINGS; reading++) {
        if (thread->number == 0U && reading % 10 == 0) {
            set_available(reading % 20 == 0 ? CRITICAL_BYTES : FAR_BYTES);
        }
        read_budget();
    }
    return NULL;
}

// Readings of many threads change the level; its events arrive on the event thread, each a
// change from the one before.
static void events_reach_the_event_thread(void) {
    seen_t seen;
    start_watched_host(&seen);

    pthread_t threads[THREADS];
    pp_thread_argument_t arguments[THREADS];
    pp_start_threads(threads, arguments, (size_t)THREADS, read_while_the_headroom_moves, NULL);
    pp_join_threads(threads, (size_t)THREADS);

    set_available(CRITICAL_BYTES);
    read_budget();
    wait_for_pressure(&seen, PP_MEMORY_PRESSURE_CRITICAL);
    set_available(FAR_BYTES);
    read_budget();
    wait_for_pressure(&seen, PP_MEMORY_PRESSURE_NORMAL);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK(!seen.repeated_level);
}

// The governor's own thread notices a change that no call of the app reads.
static void thread_samples_by_itself(void) {
    seen_t seen;
    start_watched_host(&seen);
    set_available(CRITICAL_BYTES);
    wait_for_pressure(&seen, PP_MEMORY_PRESSURE_CRITICAL);
    set_available(FAR_BYTES);
    wait_for_pressure(&seen, PP_MEMORY_PRESSURE_NORMAL);

    // The thread is now in its long wait. A reading of another caller that is near the limit
    // wakes it, and it goes on at the fast cadence: within a second it has read twice or more,
    // beside the two readings of the test.
    set_available(CRITICAL_BYTES);
    const pp_memory_status_t near_limit = read_status();
    PP_CHECK_EQUAL(near_limit.sample_interval_ms, 250U);
    pp_sleep_milliseconds(1000);
    PP_CHECK(read_status().sample_count >= near_limit.sample_count + 3U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

typedef struct reported_t {
    uint32_t level;
} reported_t;

static void *report_pressure(void *argument) {
    const reported_t *reported = argument;
    PP_CHECK_EQUAL(pp_test_report_system_pressure(reported->level), PP_OK);
    return NULL;
}

// Reports the system's pressure from a thread of its own, as the platform does.
static void report_from_a_thread(uint32_t level) {
    reported_t reported = {.level = level};
    pp_join_thread(pp_start_thread(report_pressure, &reported));
}

// A thermal change and the system's pressure raise events; the level is the higher of the
// headroom's and the system's, and only a change of it is reported.
static void thermal_and_system_events(void) {
    seen_t seen;
    start_watched_host(&seen);

    PP_CHECK_EQUAL(pp_test_set_thermal_stub(PP_THERMAL_STATE_SERIOUS), PP_OK);
    PP_CHECK_EQUAL(read_status().thermal_state, PP_THERMAL_STATE_SERIOUS);
    PP_CHECK_EQUAL(pp_test_set_thermal_stub(PP_THERMAL_STATE_NOMINAL), PP_OK);
    PP_CHECK_EQUAL(read_status().thermal_state, PP_THERMAL_STATE_NOMINAL);

    report_from_a_thread(PP_MEMORY_PRESSURE_WARNING);
    PP_CHECK_EQUAL(read_status().pressure_level, PP_MEMORY_PRESSURE_WARNING);
    report_from_a_thread(PP_MEMORY_PRESSURE_CRITICAL);
    report_from_a_thread(PP_MEMORY_PRESSURE_NORMAL);
    PP_CHECK_EQUAL(read_status().pressure_level, PP_MEMORY_PRESSURE_NORMAL);

    // With the headroom critical, what the system says no longer changes the level.
    set_available(CRITICAL_BYTES);
    read_budget();
    report_from_a_thread(PP_MEMORY_PRESSURE_WARNING);
    report_from_a_thread(PP_MEMORY_PRESSURE_NORMAL);
    PP_CHECK_EQUAL(read_status().pressure_level, PP_MEMORY_PRESSURE_CRITICAL);

    static const struct {
        uint32_t kind;
        int64_t code;
    } k_expected[] = {
        {PP_EVENT_THERMAL_STATE_CHANGED, PP_THERMAL_STATE_SERIOUS},
        {PP_EVENT_THERMAL_STATE_CHANGED, PP_THERMAL_STATE_NOMINAL},
        {PP_EVENT_MEMORY_PRESSURE, PP_MEMORY_PRESSURE_WARNING},
        {PP_EVENT_MEMORY_PRESSURE, PP_MEMORY_PRESSURE_CRITICAL},
        {PP_EVENT_MEMORY_PRESSURE, PP_MEMORY_PRESSURE_NORMAL},
        {PP_EVENT_MEMORY_PRESSURE, PP_MEMORY_PRESSURE_CRITICAL},
    };
    const uint32_t expected = (uint32_t)(sizeof k_expected / sizeof k_expected[0]);
    pp_wait_for_count(&seen.total, expected);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK_EQUAL(seen.count, expected);
    for (uint32_t index = 0U; index < expected; index++) {
        PP_CHECK_EQUAL(seen.kinds[index], k_expected[index].kind);
        PP_CHECK_EQUAL(seen.codes[index], k_expected[index].code);
    }
}

// The footprint passes 80 % of a limit of 8,192 MiB, and iOS reports that as critical pressure. The
// report takes a reading of its own, so no reading has to come first, and no event follows. The
// next report without a new passing is the system's.
static void own_limit_raises_no_event(void) {
    seen_t seen;
    start_watched_host(&seen);
    PP_CHECK_EQUAL(pp_test_set_memory_stub(5192U * MIB, 3000U * MIB), PP_OK);
    read_budget();
    PP_CHECK_EQUAL(pp_test_set_memory_stub(1192U * MIB, 7000U * MIB), PP_OK);
    report_from_a_thread(PP_MEMORY_PRESSURE_CRITICAL);
    PP_CHECK_EQUAL(read_status().pressure_level, PP_MEMORY_PRESSURE_NORMAL);

    report_from_a_thread(PP_MEMORY_PRESSURE_CRITICAL);
    PP_CHECK_EQUAL(read_status().pressure_level, PP_MEMORY_PRESSURE_CRITICAL);
    report_from_a_thread(PP_MEMORY_PRESSURE_NORMAL);
    wait_for_pressure(&seen, PP_MEMORY_PRESSURE_NORMAL);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK_EQUAL(seen.count, 2U);
    PP_CHECK_EQUAL(seen.codes[0], PP_MEMORY_PRESSURE_CRITICAL);
    PP_CHECK_EQUAL(seen.codes[1], PP_MEMORY_PRESSURE_NORMAL);
}

// The first thread moves the footprint around the mark, the second reports each time as the kernel
// does, and the others read.
static void *report_around_the_mark(void *argument) {
    const pp_thread_argument_t *thread = argument;
    for (int round = 0; round < READINGS; round++) {
        if (thread->number == 0U) {
            const uint64_t moved = (uint64_t)(round % 5) * 20U * MIB;
            PP_CHECK_EQUAL(pp_test_set_memory_stub((1680U * MIB) - moved, (6512U * MIB) + moved),
                           PP_OK);
        } else if (thread->number == 1U) {
            PP_CHECK_EQUAL(pp_test_report_system_pressure(PP_MEMORY_PRESSURE_CRITICAL), PP_OK);
        }
        read_budget();
    }
    return NULL;
}

// Whatever the order of the reports and the readings of many threads, a footprint around the mark
// raises no level.
static void reports_and_readings_in_any_order(void) {
    seen_t seen;
    start_watched_host(&seen);
    PP_CHECK_EQUAL(pp_test_set_memory_stub(1680U * MIB, 6512U * MIB), PP_OK);
    read_budget();

    pthread_t threads[THREADS];
    pp_thread_argument_t arguments[THREADS];
    pp_start_threads(threads, arguments, (size_t)THREADS, report_around_the_mark, NULL);
    pp_join_threads(threads, (size_t)THREADS);
    PP_CHECK_EQUAL(read_status().pressure_level, PP_MEMORY_PRESSURE_NORMAL);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK_EQUAL(atomic_load(&seen.total), 0U);
}

// The status holds the latest reading and what all of them reached. No pp_init: only the
// test's own readings are recorded.
static void status_reports_the_readings(void) {
    PP_CHECK_EQUAL(pp_test_set_memory_stub(6000U * MIB, 1000U * MIB), PP_OK);
    pp_memory_status_t status = read_status();
    PP_CHECK_EQUAL(status.struct_size, sizeof(pp_memory_status_t));
    PP_CHECK_EQUAL(status.limit_bytes, 7000U * MIB);
    PP_CHECK_EQUAL(status.available_bytes, 6000U * MIB);
    PP_CHECK_EQUAL(status.footprint_bytes, 1000U * MIB);
    PP_CHECK_EQUAL(status.peak_footprint_bytes, 1000U * MIB);
    PP_CHECK_EQUAL(status.highest_limit_bytes, 7000U * MIB);
    PP_CHECK_EQUAL(status.game_mode_level_reached, 0U);
    PP_CHECK_EQUAL(status.pressure_level, PP_MEMORY_PRESSURE_NORMAL);
    PP_CHECK_EQUAL(status.thermal_state, PP_THERMAL_STATE_NOMINAL);
    PP_CHECK_EQUAL(status.sample_interval_ms, 2000U);
    PP_CHECK_EQUAL(status.sample_count, 1U);
    PP_CHECK_EQUAL(status.jit_pool_bytes, 0U);
    PP_CHECK_EQUAL(status.physical_memory_bytes, 0U);

    PP_CHECK_EQUAL(pp_test_set_memory_stub(400U * MIB, 7800U * MIB), PP_OK);
    status = read_status();
    PP_CHECK_EQUAL(status.game_mode_level_reached, 1U);
    PP_CHECK_EQUAL(status.pressure_level, PP_MEMORY_PRESSURE_CRITICAL);
    PP_CHECK_EQUAL(status.sample_interval_ms, 250U);
    PP_CHECK_EQUAL(status.peak_footprint_bytes, 7800U * MIB);

    PP_CHECK_EQUAL(pp_test_set_memory_stub(6000U * MIB, 1000U * MIB), PP_OK);
    status = read_status();
    PP_CHECK_EQUAL(status.footprint_bytes, 1000U * MIB);
    PP_CHECK_EQUAL(status.peak_footprint_bytes, 7800U * MIB);
    PP_CHECK_EQUAL(status.highest_limit_bytes, 8200U * MIB);
    PP_CHECK_EQUAL(status.sample_count, 3U);

    // A reading without headroom is reported as it is, and not recorded.
    PP_CHECK_EQUAL(pp_test_set_memory_stub(0U, 500U * MIB), PP_OK);
    status = read_status();
    PP_CHECK_EQUAL(status.available_bytes, 0U);
    PP_CHECK_EQUAL(status.sample_count, 3U);

    // A caller that knows fewer members gets only those.
    pp_memory_status_t shorter;
    memset(&shorter, 0xAB, sizeof shorter);
    shorter.struct_size = (uint32_t)offsetof(pp_memory_status_t, sample_interval_ms);
    PP_CHECK_EQUAL(pp_memory_get_status(&shorter), PP_OK);
    PP_CHECK_EQUAL(shorter.thermal_state, PP_THERMAL_STATE_NOMINAL);
    PP_CHECK_EQUAL(shorter.sample_interval_ms, UINT32_C(0xABABABAB));
    PP_CHECK_EQUAL(shorter.limit_bytes, UINT64_C(0xABABABABABABABAB));
}

// The timeline is read with the caller's size of an entry, and keeps the newest entries that fit.
static void timeline_follows_struct_size(void) {
    uint32_t count = 99U;
    PP_CHECK_EQUAL(pp_memory_get_timeline(NULL, 0U, &count), PP_OK);
    PP_CHECK_EQUAL(count, 0U);

    PP_CHECK_EQUAL(pp_test_set_memory_stub(5000U * MIB, 1000U * MIB), PP_OK);
    read_budget();
    // The next entry starts 2 s after the first.
    pp_sleep_milliseconds(2100);
    PP_CHECK_EQUAL(pp_test_set_memory_stub(4000U * MIB, 2000U * MIB), PP_OK);
    read_budget();
    PP_CHECK_EQUAL(pp_memory_get_timeline(NULL, 0U, &count), PP_OK);
    PP_CHECK_EQUAL(count, 2U);

    // One slot receives the newest entry.
    pp_memory_sample_t newest = {.struct_size = (uint32_t)sizeof(pp_memory_sample_t)};
    PP_CHECK_EQUAL(pp_memory_get_timeline(&newest, 1U, &count), PP_OK);
    PP_CHECK_EQUAL(count, 2U);
    PP_CHECK_EQUAL(newest.footprint_bytes, 2000U * MIB);
    PP_CHECK(newest.elapsed_ms >= 2000U);

    // Entries that are longer than the host's: the host writes its own members of each.
    struct {
        pp_memory_sample_t sample;
        uint64_t newer_member;
    } longer[3];
    memset(longer, 0xAB, sizeof longer);
    longer[0].sample.struct_size = (uint32_t)sizeof longer[0];
    PP_CHECK_EQUAL(pp_memory_get_timeline(&longer[0].sample, 3U, &count), PP_OK);
    PP_CHECK_EQUAL(longer[0].sample.footprint_bytes, 1000U * MIB);
    PP_CHECK_EQUAL(longer[0].sample.elapsed_ms, 0U);
    PP_CHECK_EQUAL(longer[1].sample.footprint_bytes, 2000U * MIB);
    PP_CHECK_EQUAL(longer[1].sample.struct_size, sizeof longer[0]);
    PP_CHECK_EQUAL(longer[0].newer_member, UINT64_C(0xABABABABABABABAB));
    PP_CHECK_EQUAL(longer[1].newer_member, UINT64_C(0xABABABABABABABAB));
    PP_CHECK_EQUAL(longer[2].sample.footprint_bytes, UINT64_C(0xABABABABABABABAB));

    // Entries that are shorter: only the members that lie entirely inside them.
    const size_t stride = offsetof(pp_memory_sample_t, elapsed_ms);
    pp_memory_sample_t shorter[3];
    const unsigned char *bytes = (const unsigned char *)shorter;
    memset(shorter, 0xAB, sizeof shorter);
    shorter[0].struct_size = (uint32_t)stride;
    PP_CHECK_EQUAL(pp_memory_get_timeline(shorter, 2U, &count), PP_OK);
    for (size_t index = 0U; index < 2U; index++) {
        const unsigned char *entry = bytes + (index * stride);
        uint32_t written = 0U;
        memcpy(&written, entry, sizeof written);
        PP_CHECK_EQUAL(written, stride);
        uint32_t thermal_state = 1U;
        memcpy(&thermal_state, entry + offsetof(pp_memory_sample_t, thermal_state),
               sizeof thermal_state);
        PP_CHECK_EQUAL(thermal_state, PP_THERMAL_STATE_NOMINAL);
    }
    const size_t size = sizeof shorter;
    for (size_t index = 2U * stride; index < size; index++) {
        PP_CHECK_EQUAL(bytes[index], 0xABU);
    }
}

static void invalid_arguments(void) {
    PP_CHECK_EQUAL(pp_memory_get_status(NULL), PP_E_INVALID_ARGUMENT);
    pp_memory_status_t status = {.struct_size = 3U};
    PP_CHECK_EQUAL(pp_memory_get_status(&status), PP_E_INVALID_ARGUMENT);
    PP_CHECK(strstr(pp_last_error(), "at least 4") != NULL);

    uint32_t count = 0U;
    pp_memory_sample_t sample = {.struct_size = 3U};
    PP_CHECK_EQUAL(pp_memory_get_timeline(NULL, 0U, NULL), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_memory_get_timeline(NULL, 1U, &count), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_memory_get_timeline(&sample, 1U, &count), PP_E_INVALID_ARGUMENT);
    PP_CHECK(strstr(pp_last_error(), "at least 4") != NULL);

    PP_CHECK_EQUAL(pp_test_set_thermal_stub(4U), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_report_system_pressure(3U), PP_E_INVALID_ARGUMENT);
    // Before pp_init nothing receives a report, and nothing fails.
    PP_CHECK_EQUAL(pp_test_report_system_pressure(PP_MEMORY_PRESSURE_CRITICAL), PP_OK);
    PP_CHECK_EQUAL(read_status().pressure_level, PP_MEMORY_PRESSURE_NORMAL);
}

// After pp_shutdown, readings still work and no event arrives.
static void no_events_after_shutdown(void) {
    seen_t seen;
    start_watched_host(&seen);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);

    set_available(CRITICAL_BYTES);
    PP_CHECK_EQUAL(read_status().pressure_level, PP_MEMORY_PRESSURE_CRITICAL);
    // The platform's handler is gone: a report no longer changes the level.
    set_available(FAR_BYTES);
    PP_CHECK_EQUAL(pp_test_report_system_pressure(PP_MEMORY_PRESSURE_CRITICAL), PP_OK);
    PP_CHECK_EQUAL(read_status().pressure_level, PP_MEMORY_PRESSURE_NORMAL);
    pp_sleep_milliseconds(500);
    PP_CHECK_EQUAL(atomic_load(&seen.total), 0U);
}

// A reading without available memory gives no limit, so a session reports no memory size.
static void no_size_without_headroom(void) {
    PP_CHECK_EQUAL(pp_test_set_memory_stub(0U, 120U * MIB), PP_OK);
    pp_governor_fix_physical_memory();
    PP_CHECK_EQUAL(read_status().physical_memory_bytes, 0U);

    PP_CHECK_EQUAL(pp_test_set_memory_stub(6024U * MIB, 120U * MIB), PP_OK);
    pp_governor_fix_physical_memory();
    PP_CHECK_EQUAL(read_status().physical_memory_bytes, 5632U * MIB);
}

static void set_thermal(uint32_t state) {
    PP_CHECK_EQUAL(pp_test_set_thermal_stub(state), PP_OK);
    (void)read_status();
}

static void check_caps(uint32_t effective, uint32_t thermal) {
    uint32_t effective_now = 99U;
    uint32_t thermal_now = 99U;
    PP_CHECK_EQUAL(pp_frames_get_cap(&effective_now, &thermal_now), PP_OK);
    PP_CHECK_EQUAL(effective_now, effective);
    PP_CHECK_EQUAL(thermal_now, thermal);
}

// A hot device gets the cap of its thermal state at the next reading. A session with a cap of its
// own keeps it, and new heat caps count at once. The minute that a relaxed limit waits for is in
// test_thermal_limit.
static void heat_limits_the_frame_rate(void) {
    pp_start_host(NULL);
    // Until the first call the two hot states have a cap, the two cooler ones none.
    set_thermal(PP_THERMAL_STATE_FAIR);
    check_caps(0U, 0U);
    PP_CHECK_EQUAL(pp_frames_set_heat_caps(80U, 60U, 40U, 30U), PP_OK);
    check_caps(60U, 60U);
    set_thermal(PP_THERMAL_STATE_SERIOUS);
    check_caps(40U, 40U);
    // The session's own cap paces, above or below the heat cap, which is still told.
    PP_CHECK_EQUAL(pp_frames_set_cap(60U), PP_OK);
    check_caps(60U, 40U);
    PP_CHECK_EQUAL(pp_frames_set_cap(15U), PP_OK);
    check_caps(15U, 40U);
    PP_CHECK_EQUAL(pp_frames_set_cap(0U), PP_OK);
    set_thermal(PP_THERMAL_STATE_CRITICAL);
    check_caps(30U, 30U);
    // Cooler, but not for a minute yet; new caps count at once for the state that the limit
    // answers.
    set_thermal(PP_THERMAL_STATE_NOMINAL);
    check_caps(30U, 30U);
    PP_CHECK_EQUAL(pp_frames_set_heat_caps(0U, 0U, 60U, 24U), PP_OK);
    check_caps(24U, 24U);
    // Refused caps change nothing.
    PP_CHECK_EQUAL(pp_frames_set_heat_caps(30U, 30U, 30U, 40U), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_frames_set_heat_caps(30U, 30U, 30U, 0U), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_frames_set_heat_caps(1001U, 30U, 30U, 30U), PP_E_INVALID_ARGUMENT);
    check_caps(24U, 24U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The limit ends with the governor, which no longer reads the thermal state, and the session's cap
// stays. Heat caps that are set while it does not run are kept and do not pace. A process starts
// its host only once, so the test ends it with the host.
static void limit_ends_with_the_governor(void) {
    PP_CHECK_EQUAL(pp_frames_set_heat_caps(90U, 60U, 40U, 30U), PP_OK);
    check_caps(0U, 0U);
    pp_start_host(NULL);
    check_caps(90U, 90U);
    PP_CHECK_EQUAL(pp_frames_set_cap(60U), PP_OK);
    set_thermal(PP_THERMAL_STATE_CRITICAL);
    check_caps(60U, 30U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    check_caps(60U, 0U);
    PP_CHECK_EQUAL(pp_frames_set_cap(0U), PP_OK);
    PP_CHECK_EQUAL(pp_frames_set_heat_caps(80U, 60U, 40U, 30U), PP_OK);
    check_caps(0U, 0U);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"events_reach_the_event_thread", events_reach_the_event_thread},
        {"thread_samples_by_itself", thread_samples_by_itself},
        {"thermal_and_system_events", thermal_and_system_events},
        {"own_limit_raises_no_event", own_limit_raises_no_event},
        {"reports_and_readings_in_any_order", reports_and_readings_in_any_order},
        {"status_reports_the_readings", status_reports_the_readings},
        {"timeline_follows_struct_size", timeline_follows_struct_size},
        {"invalid_arguments", invalid_arguments},
        {"no_events_after_shutdown", no_events_after_shutdown},
        {"no_size_without_headroom", no_size_without_headroom},
        {"heat_limits_the_frame_rate", heat_limits_the_frame_rate},
        {"limit_ends_with_the_governor", limit_ends_with_the_governor},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
