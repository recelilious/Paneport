// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S6.3.4: the pressure levels of the governor policy, over synthetic series.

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
        {{0U, 0U}, 0U}, {{1U, 0U}, 1U}, {{0U, 2U}, 2U}, {{2U, 1U}, 2U}, {{1U, 2U}, 2U},
    };
    for (size_t index = 0U; index < sizeof k_cases / sizeof k_cases[0]; index++) {
        PP_CHECK_EQUAL(pp_pressure_level(&k_cases[index].pressure), k_cases[index].level);
    }
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"levels_with_hysteresis", levels_with_hysteresis},
        {"footprint_series", footprint_series},
        {"system_level_counts", system_level_counts},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
