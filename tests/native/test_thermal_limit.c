// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S8.4.4: what the governor does at each thermal state. A hotter state limits the frame rate at
// once, a cooler one relaxes the limit only after a minute, and the limit divides the screen's
// rate.

#include <stddef.h>
#include <stdint.h>

#include "governor/thermal_limit.h"
#include "pp_check.h"

#define START_MS UINT64_C(5000)

static void states_have_their_caps(void) {
    static const struct {
        uint32_t state;
        uint32_t refresh_rate;
        uint32_t cap;
    } k_expected[] = {
        {PP_THERMAL_STATE_NOMINAL, 120U, 0U},
        {PP_THERMAL_STATE_FAIR, 120U, 0U},
        {PP_THERMAL_STATE_SERIOUS, 120U, 30U},
        {PP_THERMAL_STATE_SERIOUS, 60U, 30U},
        {PP_THERMAL_STATE_CRITICAL, 120U, 20U},
        {PP_THERMAL_STATE_CRITICAL, 60U, 20U},
        // A screen of 80 Hz has 20 as its largest divisor up to 30.
        {PP_THERMAL_STATE_SERIOUS, 80U, 20U},
        // Without a screen the limit is the state's own, and so it is for a rate whose divisors
        // are far below it.
        {PP_THERMAL_STATE_SERIOUS, 0U, 30U},
        {PP_THERMAL_STATE_CRITICAL, 0U, 20U},
        {PP_THERMAL_STATE_SERIOUS, 59U, 30U},
        {PP_THERMAL_STATE_SERIOUS, 165U, 30U},
        {PP_THERMAL_STATE_CRITICAL, 50U, 20U},
        {PP_THERMAL_STATE_CRITICAL, 90U, 18U},
        {PP_THERMAL_STATE_CRITICAL, 1U, 20U},
        // A state that this build does not know is hotter than those it does.
        {PP_THERMAL_STATE_CRITICAL + 1U, 60U, 20U},
    };
    for (size_t index = 0U; index < sizeof k_expected / sizeof k_expected[0]; index++) {
        PP_CHECK_EQUAL(
            pp_thermal_limit_cap(k_expected[index].state, k_expected[index].refresh_rate),
            k_expected[index].cap);
    }
}

static void hotter_counts_at_once(void) {
    pp_thermal_limit_t limit = {0};
    PP_CHECK_EQUAL(pp_thermal_limit_update(&limit, PP_THERMAL_STATE_FAIR, START_MS),
                   PP_THERMAL_STATE_FAIR);
    PP_CHECK_EQUAL(pp_thermal_limit_update(&limit, PP_THERMAL_STATE_CRITICAL, START_MS + 1U),
                   PP_THERMAL_STATE_CRITICAL);
}

static void cooler_counts_after_a_minute(void) {
    pp_thermal_limit_t limit = {0};
    (void)pp_thermal_limit_update(&limit, PP_THERMAL_STATE_SERIOUS, START_MS);
    const uint64_t cooled = START_MS + 1000U;
    PP_CHECK_EQUAL(pp_thermal_limit_update(&limit, PP_THERMAL_STATE_FAIR, cooled),
                   PP_THERMAL_STATE_SERIOUS);
    PP_CHECK_EQUAL(
        pp_thermal_limit_update(&limit, PP_THERMAL_STATE_FAIR, cooled + PP_THERMAL_RELAX_MS - 1U),
        PP_THERMAL_STATE_SERIOUS);
    PP_CHECK_EQUAL(
        pp_thermal_limit_update(&limit, PP_THERMAL_STATE_FAIR, cooled + PP_THERMAL_RELAX_MS),
        PP_THERMAL_STATE_FAIR);
}

// A device that hovers between two states keeps the limit: the minute starts over.
static void hovering_keeps_the_limit(void) {
    pp_thermal_limit_t limit = {0};
    uint64_t now = START_MS;
    for (int round = 0; round < 10; round++) {
        PP_CHECK_EQUAL(pp_thermal_limit_update(&limit, PP_THERMAL_STATE_SERIOUS, now),
                       PP_THERMAL_STATE_SERIOUS);
        now += 1000U;
        PP_CHECK_EQUAL(pp_thermal_limit_update(&limit, PP_THERMAL_STATE_FAIR, now),
                       PP_THERMAL_STATE_SERIOUS);
        now += PP_THERMAL_RELAX_MS - 1U;
        PP_CHECK_EQUAL(pp_thermal_limit_update(&limit, PP_THERMAL_STATE_FAIR, now),
                       PP_THERMAL_STATE_SERIOUS);
    }
}

// The limit is relaxed to the hottest state of the minute, not to that of the last reading.
static void relaxes_to_the_hottest_of_the_minute(void) {
    pp_thermal_limit_t limit = {0};
    (void)pp_thermal_limit_update(&limit, PP_THERMAL_STATE_CRITICAL, START_MS);
    (void)pp_thermal_limit_update(&limit, PP_THERMAL_STATE_FAIR, START_MS + 1U);
    (void)pp_thermal_limit_update(&limit, PP_THERMAL_STATE_SERIOUS, START_MS + 2U);
    PP_CHECK_EQUAL(pp_thermal_limit_update(&limit, PP_THERMAL_STATE_NOMINAL,
                                           START_MS + 1U + PP_THERMAL_RELAX_MS),
                   PP_THERMAL_STATE_SERIOUS);
    // From there a further minute leads to nominal.
    const uint64_t second = START_MS + 2U + PP_THERMAL_RELAX_MS;
    (void)pp_thermal_limit_update(&limit, PP_THERMAL_STATE_NOMINAL, second);
    PP_CHECK_EQUAL(
        pp_thermal_limit_update(&limit, PP_THERMAL_STATE_NOMINAL, second + PP_THERMAL_RELAX_MS),
        PP_THERMAL_STATE_NOMINAL);
}

// A reading at the clock's zero starts the minute like any other.
static void clock_may_start_at_zero(void) {
    pp_thermal_limit_t limit = {.state = PP_THERMAL_STATE_SERIOUS};
    (void)pp_thermal_limit_update(&limit, PP_THERMAL_STATE_NOMINAL, 0U);
    PP_CHECK_EQUAL(
        pp_thermal_limit_update(&limit, PP_THERMAL_STATE_NOMINAL, PP_THERMAL_RELAX_MS + 1U),
        PP_THERMAL_STATE_NOMINAL);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"states_have_their_caps", states_have_their_caps},
        {"hotter_counts_at_once", hotter_counts_at_once},
        {"cooler_counts_after_a_minute", cooler_counts_after_a_minute},
        {"hovering_keeps_the_limit", hovering_keeps_the_limit},
        {"relaxes_to_the_hottest_of_the_minute", relaxes_to_the_hottest_of_the_minute},
        {"clock_may_start_at_zero", clock_may_start_at_zero},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
