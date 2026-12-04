// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S6.3.2: the formula of the physical memory size that a session reports to Windows, and of the
// part of it that Windows reports as available.

#include <stdint.h>

#include "governor/physical_memory.h"
#include "pp_check.h"

#define MIB (UINT64_C(1024) * 1024U)

static uint64_t reported_mib(uint64_t limit_mib) {
    const uint64_t reported = pp_physical_memory_from_limit(limit_mib * MIB);
    PP_CHECK_EQUAL(reported % MIB, 0U);
    return reported / MIB;
}

// The limit rounded to the nearest 256 MiB, less the reserve of 512 MiB.
static void follows_the_limit(void) {
    PP_CHECK_EQUAL(reported_mib(4096U), 3584U);
    PP_CHECK_EQUAL(reported_mib(5120U), 4608U);
    PP_CHECK_EQUAL(reported_mib(6144U), 5632U);
    PP_CHECK_EQUAL(reported_mib(8191U), 7680U);
    PP_CHECK_EQUAL(reported_mib(8192U), 7680U);
}

// Readings of one limit that differ by a few MiB report one size.
static void jitter_changes_nothing(void) {
    for (uint64_t limit_mib = 6016U; limit_mib < 6272U; limit_mib++) {
        PP_CHECK_EQUAL(reported_mib(limit_mib), 5632U);
    }
    PP_CHECK_EQUAL(reported_mib(6015U), 5376U);
    PP_CHECK_EQUAL(reported_mib(6272U), 5888U);
}

// At least 1,024 MiB, never above the limit, nothing for an unknown limit, and no overflow.
static void small_and_unknown_limits(void) {
    PP_CHECK_EQUAL(pp_physical_memory_from_limit(0U), 0U);
    PP_CHECK_EQUAL(reported_mib(512U), 512U);
    PP_CHECK_EQUAL(reported_mib(1024U), 1024U);
    PP_CHECK_EQUAL(reported_mib(1400U), 1024U);
    PP_CHECK_EQUAL(reported_mib(2048U), 1536U);
    PP_CHECK_EQUAL(pp_physical_memory_from_limit(UINT64_MAX),
                   UINT64_MAX - (PP_PHYSICAL_MEMORY_STEP_BYTES - 1U) -
                       PP_PHYSICAL_MEMORY_RESERVE_BYTES);
}

// The reported size less the footprint, at most what is still available, and 0 once the
// footprint fills the reported size or no size is reported.
static void available_follows_the_footprint(void) {
    PP_CHECK_EQUAL(pp_physical_memory_available(5632U * MIB, 1144U * MIB, 5000U * MIB),
                   4488U * MIB);
    PP_CHECK_EQUAL(pp_physical_memory_available(5632U * MIB, 1144U * MIB, 3000U * MIB),
                   3000U * MIB);
    PP_CHECK_EQUAL(pp_physical_memory_available(5632U * MIB, 1144U * MIB, 4488U * MIB),
                   4488U * MIB);
    PP_CHECK_EQUAL(pp_physical_memory_available(5632U * MIB, 5632U * MIB, 5000U * MIB), 0U);
    PP_CHECK_EQUAL(pp_physical_memory_available(5632U * MIB, 6000U * MIB, 5000U * MIB), 0U);
    PP_CHECK_EQUAL(pp_physical_memory_available(0U, 0U, 5000U * MIB), 0U);
    PP_CHECK_EQUAL(pp_physical_memory_available(UINT64_MAX, 0U, UINT64_MAX), UINT64_MAX);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"follows_the_limit", follows_the_limit},
        {"jitter_changes_nothing", jitter_changes_nothing},
        {"small_and_unknown_limits", small_and_unknown_limits},
        {"available_follows_the_footprint", available_follows_the_footprint},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
