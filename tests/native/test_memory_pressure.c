// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S6.3.4: the pressure levels of the governor policy, over synthetic series, and the rule that
// tells the kernel's warning about the app's own limit from a report about the system, with
// injected readings, reports and times.

#include <stddef.h>
#include <stdint.h>

#include "governor/pressure.h"
#include "paneport/memory.h"
#include "pp_check.h"

#define MIB (UINT64_C(1024) * 1024U)

static uint32_t level_after(uint32_t previous, uint64_t headroom_mib) {
    return pp_pressure_from_headroom(previous, headroom_mib * MIB);
}

// Each level is entered below one threshold and left from a higher one.
static void levels_with_hysteresis(void) {
    PP_CHECK_EQUAL(level_after(PP_MEMORY_PRESSURE_NORMAL, 1024U), PP_MEMORY_PRESSURE_NORMAL);
    PP_CHECK_EQUAL(level_after(PP_MEMORY_PRESSURE_NORMAL, 1023U), PP_MEMORY_PRESSURE_WARNING);
    PP_CHECK_EQUAL(level_after(PP_MEMORY_PRESSURE_NORMAL, 512U), PP_MEMORY_PRESSURE_WARNING);
    PP_CHECK_EQUAL(level_after(PP_MEMORY_PRESSURE_NORMAL, 511U), PP_MEMORY_PRESSURE_CRITICAL);

    PP_CHECK_EQUAL(level_after(PP_MEMORY_PRESSURE_WARNING, 1279U), PP_MEMORY_PRESSURE_WARNING);
    PP_CHECK_EQUAL(level_after(PP_MEMORY_PRESSURE_WARNING, 1280U), PP_MEMORY_PRESSURE_NORMAL);
    PP_CHECK_EQUAL(level_after(PP_MEMORY_PRESSURE_WARNING, 511U), PP_MEMORY_PRESSURE_CRITICAL);

    PP_CHECK_EQUAL(level_after(PP_MEMORY_PRESSURE_CRITICAL, 767U), PP_MEMORY_PRESSURE_CRITICAL);
    PP_CHECK_EQUAL(level_after(PP_MEMORY_PRESSURE_CRITICAL, 768U), PP_MEMORY_PRESSURE_WARNING);
    PP_CHECK_EQUAL(level_after(PP_MEMORY_PRESSURE_CRITICAL, 1100U), PP_MEMORY_PRESSURE_WARNING);
    PP_CHECK_EQUAL(level_after(PP_MEMORY_PRESSURE_CRITICAL, 1280U), PP_MEMORY_PRESSURE_NORMAL);
}

// A footprint that rises and falls under a limit of 6,144 MiB changes the level four times: a
// footprint that moves back and forth inside the hysteresis changes nothing.
static void footprint_series(void) {
    static const struct {
        uint64_t footprint_mib;
        uint32_t level;
    } k_series[] = {
        {1000U, PP_MEMORY_PRESSURE_NORMAL},   {5000U, PP_MEMORY_PRESSURE_NORMAL},
        {5200U, PP_MEMORY_PRESSURE_WARNING},  {5100U, PP_MEMORY_PRESSURE_WARNING},
        {5200U, PP_MEMORY_PRESSURE_WARNING},  {5700U, PP_MEMORY_PRESSURE_CRITICAL},
        {5600U, PP_MEMORY_PRESSURE_CRITICAL}, {5700U, PP_MEMORY_PRESSURE_CRITICAL},
        {5300U, PP_MEMORY_PRESSURE_WARNING},  {4800U, PP_MEMORY_PRESSURE_NORMAL},
    };
    uint32_t level = PP_MEMORY_PRESSURE_NORMAL;
    uint32_t changes = 0U;
    for (size_t index = 0U; index < sizeof k_series / sizeof k_series[0]; index++) {
        const uint32_t next = level_after(level, 6144U - k_series[index].footprint_mib);
        PP_CHECK_EQUAL(next, k_series[index].level);
        changes += next != level ? 1U : 0U;
        level = next;
    }
    PP_CHECK_EQUAL(changes, 4U);
}

// The level is the higher of what the headroom and the system say.
static void system_level_counts(void) {
    static const struct {
        pp_pressure_t pressure;
        uint32_t level;
    } k_cases[] = {
        {{.headroom_level = 0U, .system_level = 0U}, 0U},
        {{.headroom_level = 1U, .system_level = 0U}, 1U},
        {{.headroom_level = 0U, .system_level = 2U}, 2U},
        {{.headroom_level = 2U, .system_level = 1U}, 2U},
        {{.headroom_level = 1U, .system_level = 2U}, 2U},
    };
    for (size_t index = 0U; index < sizeof k_cases / sizeof k_cases[0]; index++) {
        PP_CHECK_EQUAL(pp_pressure_level(&k_cases[index].pressure), k_cases[index].level);
    }
}

// The two limits on record. The kernel warns at 80 % of them, 6,553.6 and 4,915.2 MiB.
#define GAME_MODE_MIB UINT64_C(8192)
#define NORMAL_MIB UINT64_C(6144)

// A pressure with its clock and the headroom of its last reading, which a report comes with.
typedef struct driven_t {
    pp_pressure_t pressure;
    uint64_t now_ms;
    uint64_t headroom_mib;
} driven_t;

// A clock that has run for a while and a footprint far below the mark.
static driven_t start(void) {
    driven_t driven = {.now_ms = 1000000U, .headroom_mib = GAME_MODE_MIB - 2000U};
    pp_pressure_read(&driven.pressure, GAME_MODE_MIB * MIB, driven.headroom_mib * MIB,
                     driven.now_ms);
    PP_CHECK_EQUAL(pp_pressure_level(&driven.pressure), PP_MEMORY_PRESSURE_NORMAL);
    return driven;
}

// Reads after a wait and returns the level.
static uint32_t read_after(driven_t *driven, uint64_t wait_ms, uint64_t limit_mib,
                           uint64_t footprint_mib) {
    driven->now_ms += wait_ms;
    driven->headroom_mib = limit_mib - footprint_mib;
    pp_pressure_read(&driven->pressure, limit_mib * MIB, driven->headroom_mib * MIB,
                     driven->now_ms);
    return pp_pressure_level(&driven->pressure);
}

// Reports with the headroom of the last reading and returns the level.
static uint32_t report(driven_t *driven, uint32_t level) {
    pp_pressure_report(&driven->pressure, level, driven->headroom_mib * MIB, driven->now_ms);
    return pp_pressure_level(&driven->pressure);
}

// The report of the app's own limit comes a little before or after a reading shows the footprint at
// 80 %, or with the reading that shows it far above. It changes nothing under either limit; the
// headroom alone gives the level, also when that is critical.
static void own_warning_changes_nothing(void) {
    static const struct {
        uint64_t limit_mib;
        uint64_t footprint_mib;
        uint32_t level;
    } k_cases[] = {
        {GAME_MODE_MIB, 6400U, PP_MEMORY_PRESSURE_NORMAL},
        {GAME_MODE_MIB, 6554U, PP_MEMORY_PRESSURE_NORMAL},
        {GAME_MODE_MIB, 7100U, PP_MEMORY_PRESSURE_NORMAL},
        {GAME_MODE_MIB, 7400U, PP_MEMORY_PRESSURE_WARNING},
        {GAME_MODE_MIB, 7800U, PP_MEMORY_PRESSURE_CRITICAL},
        {NORMAL_MIB, 4800U, PP_MEMORY_PRESSURE_NORMAL},
        {NORMAL_MIB, 4916U, PP_MEMORY_PRESSURE_NORMAL},
        {NORMAL_MIB, 5400U, PP_MEMORY_PRESSURE_WARNING},
    };
    for (size_t index = 0U; index < sizeof k_cases / sizeof k_cases[0]; index++) {
        driven_t driven = start();
        PP_CHECK_EQUAL(
            read_after(&driven, 2000U, k_cases[index].limit_mib, k_cases[index].footprint_mib),
            k_cases[index].level);
        PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), k_cases[index].level);
        PP_CHECK_EQUAL(driven.pressure.system_level, PP_MEMORY_PRESSURE_NORMAL);
    }
}

// A reading of another thread sees the footprint pass the mark, and the report comes only after
// many more of them; or the footprint has fallen far below again before the report comes. A report
// that comes long after the fall is one about the system.
static void warning_comes_after_the_reading(void) {
    driven_t driven = start();
    for (uint32_t reading = 0U; reading < 40U; reading++) {
        (void)read_after(&driven, 250U, GAME_MODE_MIB, 7000U);
    }
    PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), PP_MEMORY_PRESSURE_NORMAL);

    driven = start();
    (void)read_after(&driven, 2000U, GAME_MODE_MIB, 7000U);
    (void)read_after(&driven, 1000U, GAME_MODE_MIB, 3000U);
    PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), PP_MEMORY_PRESSURE_NORMAL);

    driven = start();
    (void)read_after(&driven, 2000U, GAME_MODE_MIB, 7000U);
    (void)read_after(&driven, 2000U, GAME_MODE_MIB, 3000U);
    PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), PP_MEMORY_PRESSURE_CRITICAL);
}

// The kernel warns again each time that the footprint has fallen below the mark and passes it.
static void each_passing_is_warned_of(void) {
    driven_t driven = start();
    for (uint32_t passing = 0U; passing < 5U; passing++) {
        (void)read_after(&driven, 2000U, GAME_MODE_MIB, 7000U);
        PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), PP_MEMORY_PRESSURE_NORMAL);
        PP_CHECK_EQUAL(read_after(&driven, 5000U, GAME_MODE_MIB, 6000U), PP_MEMORY_PRESSURE_NORMAL);
    }
    // A footprint that moves around the mark raises many reports, and readings may see it on the
    // same side each time.
    (void)read_after(&driven, 250U, GAME_MODE_MIB, 6600U);
    for (uint32_t passing = 0U; passing < 20U; passing++) {
        PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), PP_MEMORY_PRESSURE_NORMAL);
        (void)read_after(&driven, 10U, GAME_MODE_MIB, 6600U + (passing % 3U));
    }
}

// A warning that comes when the footprint is below the mark again does not stand for the next
// passing, which the kernel warns of again. The waits are the slow cadence's and the fast one's.
static void late_warning_leaves_the_next_expected(void) {
    static const struct {
        uint64_t limit_mib;
        uint64_t passing_mib;
        uint64_t fallen_mib;
        uint64_t next_mib;
        uint64_t wait_ms;
    } k_cases[] = {
        {GAME_MODE_MIB, 6520U, 6520U, 6850U, 1900U},
        {GAME_MODE_MIB, 6600U, 6300U, 6850U, 1900U},
        {GAME_MODE_MIB, 7000U, 3000U, 7000U, 1900U},
        {NORMAL_MIB, 4890U, 4890U, 5200U, 249U},
    };
    for (size_t index = 0U; index < sizeof k_cases / sizeof k_cases[0]; index++) {
        driven_t driven = start();
        const uint64_t limit_mib = k_cases[index].limit_mib;
        (void)read_after(&driven, 250U, limit_mib, k_cases[index].passing_mib);
        (void)read_after(&driven, 250U, limit_mib, k_cases[index].fallen_mib);
        (void)report(&driven, PP_MEMORY_PRESSURE_CRITICAL);
        PP_CHECK_EQUAL(driven.pressure.system_level, PP_MEMORY_PRESSURE_NORMAL);
        (void)read_after(&driven, k_cases[index].wait_ms, limit_mib, k_cases[index].next_mib);
        (void)report(&driven, PP_MEMORY_PRESSURE_CRITICAL);
        PP_CHECK_EQUAL(driven.pressure.system_level, PP_MEMORY_PRESSURE_NORMAL);
        // That warning has come above the mark, so another report is the system's.
        (void)read_after(&driven, 250U, limit_mib, k_cases[index].next_mib);
        (void)report(&driven, PP_MEMORY_PRESSURE_CRITICAL);
        PP_CHECK_EQUAL(driven.pressure.system_level, PP_MEMORY_PRESSURE_CRITICAL);
    }
}

// Well above the mark one warning is the app's own. A second report without a new passing is about
// the system, whether it follows at once or after the footprint has grown slowly past the mark.
static void second_report_is_the_systems(void) {
    driven_t driven = start();
    (void)read_after(&driven, 2000U, GAME_MODE_MIB, 7000U);
    PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), PP_MEMORY_PRESSURE_NORMAL);
    (void)read_after(&driven, 0U, GAME_MODE_MIB, 7000U);
    PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), PP_MEMORY_PRESSURE_CRITICAL);

    driven = start();
    (void)read_after(&driven, 250U, GAME_MODE_MIB, 6560U);
    PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), PP_MEMORY_PRESSURE_NORMAL);
    for (uint64_t footprint_mib = 6600U; footprint_mib <= 7000U; footprint_mib += 10U) {
        (void)read_after(&driven, 250U, GAME_MODE_MIB, footprint_mib);
    }
    PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), PP_MEMORY_PRESSURE_CRITICAL);
}

// On the way to the background the limit drops from 8,192 to 6,144 MiB, and the same footprint is
// above 80 % of it. The kernel warns on every trip, and the level is the headroom's.
static void limit_drops_in_the_background(void) {
    driven_t driven = start();
    for (uint32_t trip = 0U; trip < 3U; trip++) {
        PP_CHECK_EQUAL(read_after(&driven, 2000U, GAME_MODE_MIB, 5000U), PP_MEMORY_PRESSURE_NORMAL);
        PP_CHECK_EQUAL(read_after(&driven, 2000U, NORMAL_MIB, 5000U), PP_MEMORY_PRESSURE_NORMAL);
        PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), PP_MEMORY_PRESSURE_NORMAL);

        PP_CHECK_EQUAL(read_after(&driven, 2000U, GAME_MODE_MIB, 5900U), PP_MEMORY_PRESSURE_NORMAL);
        PP_CHECK_EQUAL(read_after(&driven, 2000U, NORMAL_MIB, 5900U), PP_MEMORY_PRESSURE_CRITICAL);
        PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), PP_MEMORY_PRESSURE_CRITICAL);
        PP_CHECK_EQUAL(read_after(&driven, 2000U, GAME_MODE_MIB, 5900U), PP_MEMORY_PRESSURE_NORMAL);
    }
}

// Away from the mark a critical report counts at once, and a warning anywhere, because the kernel
// never sends the app's own as one. A normal report ends either at once.
static void system_reports_count(void) {
    driven_t driven = start();
    PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), PP_MEMORY_PRESSURE_CRITICAL);
    PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_WARNING), PP_MEMORY_PRESSURE_WARNING);
    PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_NORMAL), PP_MEMORY_PRESSURE_NORMAL);

    (void)read_after(&driven, 2000U, GAME_MODE_MIB, 6600U);
    PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_WARNING), PP_MEMORY_PRESSURE_WARNING);
    // The app's own warning neither raises nor ends what the system reported.
    PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_CRITICAL), PP_MEMORY_PRESSURE_WARNING);
    PP_CHECK_EQUAL(report(&driven, PP_MEMORY_PRESSURE_NORMAL), PP_MEMORY_PRESSURE_NORMAL);
}

// A report that nothing follows counts for a minute. One that comes every 25 s, the shortest wait
// between two reports of one level, keeps the level without a gap.
static void system_report_lapses(void) {
    driven_t driven = start();
    (void)report(&driven, PP_MEMORY_PRESSURE_CRITICAL);
    PP_CHECK_EQUAL(read_after(&driven, 59999U, GAME_MODE_MIB, 2000U), PP_MEMORY_PRESSURE_CRITICAL);
    PP_CHECK_EQUAL(read_after(&driven, 1U, GAME_MODE_MIB, 2000U), PP_MEMORY_PRESSURE_NORMAL);
    PP_CHECK_EQUAL(read_after(&driven, 2000U, GAME_MODE_MIB, 2000U), PP_MEMORY_PRESSURE_NORMAL);

    for (uint32_t second = 0U; second < 250U; second++) {
        if (second % 25U == 0U) {
            (void)report(&driven, PP_MEMORY_PRESSURE_CRITICAL);
        }
        PP_CHECK_EQUAL(read_after(&driven, 1000U, GAME_MODE_MIB, 2000U),
                       PP_MEMORY_PRESSURE_CRITICAL);
    }
    // The last report came at the start of the last 25 s.
    PP_CHECK_EQUAL(read_after(&driven, 34999U, GAME_MODE_MIB, 2000U), PP_MEMORY_PRESSURE_CRITICAL);
    PP_CHECK_EQUAL(read_after(&driven, 1U, GAME_MODE_MIB, 2000U), PP_MEMORY_PRESSURE_NORMAL);

    // What is left is the headroom's level.
    (void)report(&driven, PP_MEMORY_PRESSURE_CRITICAL);
    PP_CHECK_EQUAL(read_after(&driven, 60000U, GAME_MODE_MIB, 7400U), PP_MEMORY_PRESSURE_WARNING);
}

// Without a headroom nothing can explain a report, so it counts, and it lapses all the same. An app
// that is over its limit reads 0 too, and keeps the level of the readings before.
static void unknown_headroom_is_safe(void) {
    pp_pressure_t pressure = {0};
    pp_pressure_read(&pressure, 0U, 0U, 1000U);
    PP_CHECK_EQUAL(pp_pressure_level(&pressure), PP_MEMORY_PRESSURE_NORMAL);
    pp_pressure_report(&pressure, PP_MEMORY_PRESSURE_CRITICAL, 0U, 1000U);
    pp_pressure_read(&pressure, 0U, 0U, 60999U);
    PP_CHECK_EQUAL(pp_pressure_level(&pressure), PP_MEMORY_PRESSURE_CRITICAL);
    pp_pressure_read(&pressure, 0U, 0U, 61000U);
    PP_CHECK_EQUAL(pp_pressure_level(&pressure), PP_MEMORY_PRESSURE_NORMAL);

    driven_t driven = start();
    PP_CHECK_EQUAL(read_after(&driven, 250U, GAME_MODE_MIB, 8000U), PP_MEMORY_PRESSURE_CRITICAL);
    pp_pressure_read(&driven.pressure, 8200U * MIB, 0U, driven.now_ms + 250U);
    pp_pressure_report(&driven.pressure, PP_MEMORY_PRESSURE_CRITICAL, 0U, driven.now_ms + 250U);
    PP_CHECK_EQUAL(driven.pressure.system_level, PP_MEMORY_PRESSURE_CRITICAL);
    pp_pressure_read(&driven.pressure, 8200U * MIB, 0U, driven.now_ms + 90000U);
    PP_CHECK_EQUAL(driven.pressure.system_level, PP_MEMORY_PRESSURE_NORMAL);
    PP_CHECK_EQUAL(pp_pressure_level(&driven.pressure), PP_MEMORY_PRESSURE_CRITICAL);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"levels_with_hysteresis", levels_with_hysteresis},
        {"footprint_series", footprint_series},
        {"system_level_counts", system_level_counts},
        {"own_warning_changes_nothing", own_warning_changes_nothing},
        {"warning_comes_after_the_reading", warning_comes_after_the_reading},
        {"each_passing_is_warned_of", each_passing_is_warned_of},
        {"late_warning_leaves_the_next_expected", late_warning_leaves_the_next_expected},
        {"second_report_is_the_systems", second_report_is_the_systems},
        {"limit_drops_in_the_background", limit_drops_in_the_background},
        {"system_reports_count", system_reports_count},
        {"system_report_lapses", system_report_lapses},
        {"unknown_headroom_is_safe", unknown_headroom_is_safe},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
