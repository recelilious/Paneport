// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S6.3.1: the limit sampler, driven with a fake clock and fake readings.

#include <stdint.h>
#include <stdlib.h>

#include "governor/memory_sampler.h"
#include "memory_budget.h"
#include "paneport/memory.h"
#include "pp_check.h"

// The sampler holds an hour of timeline, which is too large for the stack.
static pp_memory_sampler_t *new_sampler(void) {
    pp_memory_sampler_t *sampler = malloc(sizeof *sampler);
    PP_CHECK(sampler != NULL);
    pp_memory_sampler_reset(sampler);
    return sampler;
}

// Takes one reading of the given MiB at a time of the fake clock.
static bool add_reading(pp_memory_sampler_t *sampler, uint64_t now_ms, uint64_t available_mib,
                        uint64_t footprint_mib, uint32_t pressure_level, uint32_t thermal_state) {
    pp_memory_budget_t budget;
    pp_memory_budget_compute(available_mib * PP_MIB, footprint_mib * PP_MIB, &budget);
    return pp_memory_sampler_add(sampler, now_ms, &budget, pressure_level, thermal_state);
}

// The sampler reads faster near the limit, and slows down only once the headroom is clearly
// back.
static void cadence_follows_the_headroom(void) {
    static const struct {
        uint64_t available_mib;
        uint32_t interval_ms;
    } k_steps[] = {
        {3000U, PP_SAMPLER_NORMAL_INTERVAL_MS}, {1229U, PP_SAMPLER_NORMAL_INTERVAL_MS},
        {1228U, PP_SAMPLER_NEAR_INTERVAL_MS},   {1300U, PP_SAMPLER_NEAR_INTERVAL_MS},
        {1356U, PP_SAMPLER_NEAR_INTERVAL_MS},   {1357U, PP_SAMPLER_NORMAL_INTERVAL_MS},
        {1300U, PP_SAMPLER_NORMAL_INTERVAL_MS},
    };
    pp_memory_sampler_t *sampler = new_sampler();
    PP_CHECK_EQUAL(pp_memory_sampler_interval_ms(sampler), PP_SAMPLER_NORMAL_INTERVAL_MS);
    for (size_t index = 0U; index < sizeof k_steps / sizeof k_steps[0]; index++) {
        PP_CHECK(add_reading(sampler, index * 100U, k_steps[index].available_mib, 1000U, 0U, 0U));
        PP_CHECK_EQUAL(pp_memory_sampler_interval_ms(sampler), k_steps[index].interval_ms);
    }
    free(sampler);
}

// The latest reading carries the Game Mode flag of its own limit, the highest limit stays, and a
// timeline entry keeps the flag of any of its readings.
static void game_mode_at_the_level(void) {
    pp_memory_sampler_t *sampler = new_sampler();
    PP_CHECK(add_reading(sampler, 0U, 5000U, 1144U, 0U, 0U));
    PP_CHECK_EQUAL(sampler->latest.game_mode_level_reached, 0U);
    PP_CHECK_EQUAL(sampler->highest_limit_bytes, 6144U * PP_MIB);

    PP_CHECK(add_reading(sampler, 100U, 7000U, 1192U, 0U, 0U));
    PP_CHECK_EQUAL(sampler->latest.game_mode_level_reached, 1U);
    PP_CHECK_EQUAL(sampler->highest_limit_bytes, 8192U * PP_MIB);

    PP_CHECK(add_reading(sampler, 200U, 5000U, 1144U, 0U, 0U));
    PP_CHECK_EQUAL(sampler->latest.game_mode_level_reached, 0U);
    PP_CHECK_EQUAL(sampler->latest.limit_bytes, 6144U * PP_MIB);
    PP_CHECK_EQUAL(sampler->highest_limit_bytes, 8192U * PP_MIB);

    PP_CHECK_EQUAL(sampler->count, 1U);
    PP_CHECK_EQUAL(pp_memory_sampler_entry(sampler, 0U)->game_mode_level_reached, 1U);
    PP_CHECK_EQUAL(pp_memory_sampler_entry(sampler, 0U)->limit_bytes, 6144U * PP_MIB);
    free(sampler);
}

// The peak is the largest footprint of every reading, also of one without headroom.
static void peak_is_the_largest(void) {
    pp_memory_sampler_t *sampler = new_sampler();
    PP_CHECK(add_reading(sampler, 0U, 5000U, 1000U, 0U, 0U));
    PP_CHECK(add_reading(sampler, 100U, 3000U, 3000U, 0U, 0U));
    PP_CHECK(add_reading(sampler, 200U, 4000U, 2000U, 0U, 0U));
    PP_CHECK_EQUAL(sampler->peak_footprint_bytes, 3000U * PP_MIB);
    PP_CHECK(!add_reading(sampler, 300U, 0U, 4000U, 0U, 0U));
    PP_CHECK_EQUAL(sampler->peak_footprint_bytes, 4000U * PP_MIB);
    free(sampler);
}

// A reading whose available memory is 0, as in the simulator, says nothing about the headroom.
static void readings_without_headroom(void) {
    pp_memory_sampler_t *sampler = new_sampler();
    PP_CHECK(!add_reading(sampler, 0U, 0U, 1000U, 0U, 0U));
    PP_CHECK(!sampler->has_sample);
    PP_CHECK_EQUAL(sampler->sample_count, 0U);
    PP_CHECK_EQUAL(sampler->count, 0U);
    PP_CHECK_EQUAL(sampler->highest_limit_bytes, 0U);
    PP_CHECK_EQUAL(pp_memory_sampler_interval_ms(sampler), PP_SAMPLER_NORMAL_INTERVAL_MS);

    PP_CHECK(add_reading(sampler, 5000U, 500U, 5000U, 0U, 0U));
    PP_CHECK(!add_reading(sampler, 9000U, 0U, 100U, 0U, 0U));
    PP_CHECK_EQUAL(pp_memory_sampler_interval_ms(sampler), PP_SAMPLER_NEAR_INTERVAL_MS);
    PP_CHECK_EQUAL(sampler->latest.available_bytes, 500U * PP_MIB);
    PP_CHECK_EQUAL(sampler->sample_count, 1U);
    PP_CHECK_EQUAL(sampler->count, 1U);
    // The timeline counts from the first reading that was recorded.
    PP_CHECK_EQUAL(pp_memory_sampler_entry(sampler, 0U)->elapsed_ms, 0U);
    free(sampler);
}

// The readings of one step make one entry, which holds the worst of them.
static void timeline_merges_a_step(void) {
    pp_memory_sampler_t *sampler = new_sampler();
    PP_CHECK(add_reading(sampler, 5000U, 3000U, 1000U, 0U, 1U));
    PP_CHECK(add_reading(sampler, 5250U, 2000U, 2000U, 2U, 0U));
    PP_CHECK(add_reading(sampler, 6999U, 2500U, 1500U, 1U, 0U));
    PP_CHECK_EQUAL(sampler->count, 1U);
    const pp_memory_sample_t *entry = pp_memory_sampler_entry(sampler, 0U);
    PP_CHECK_EQUAL(entry->struct_size, sizeof(pp_memory_sample_t));
    PP_CHECK_EQUAL(entry->elapsed_ms, 0U);
    PP_CHECK_EQUAL(entry->footprint_bytes, 2000U * PP_MIB);
    PP_CHECK_EQUAL(entry->available_bytes, 2000U * PP_MIB);
    PP_CHECK_EQUAL(entry->limit_bytes, 4000U * PP_MIB);
    PP_CHECK_EQUAL(entry->pressure_level, 2U);
    PP_CHECK_EQUAL(entry->thermal_state, 1U);

    PP_CHECK(add_reading(sampler, 7000U, 3000U, 1000U, 0U, 0U));
    PP_CHECK_EQUAL(sampler->count, 2U);
    entry = pp_memory_sampler_entry(sampler, 1U);
    PP_CHECK_EQUAL(entry->elapsed_ms, 2000U);
    PP_CHECK_EQUAL(entry->footprint_bytes, 1000U * PP_MIB);
    PP_CHECK_EQUAL(entry->pressure_level, 0U);
    PP_CHECK_EQUAL(entry->thermal_state, 0U);
    free(sampler);
}

// A full timeline drops its oldest entry.
static void timeline_keeps_the_newest(void) {
    enum { EXTRA = 10 };
    pp_memory_sampler_t *sampler = new_sampler();
    for (uint32_t index = 0U; index < PP_SAMPLER_TIMELINE_CAPACITY + (uint32_t)EXTRA; index++) {
        PP_CHECK(add_reading(sampler, (uint64_t)index * PP_SAMPLER_TIMELINE_STEP_MS, 4000U, index,
                             0U, 0U));
    }
    PP_CHECK_EQUAL(sampler->count, PP_SAMPLER_TIMELINE_CAPACITY);
    PP_CHECK_EQUAL(sampler->sample_count, PP_SAMPLER_TIMELINE_CAPACITY + (uint32_t)EXTRA);
    for (uint32_t index = 0U; index < PP_SAMPLER_TIMELINE_CAPACITY; index++) {
        const pp_memory_sample_t *entry = pp_memory_sampler_entry(sampler, index);
        const uint64_t reading = (uint64_t)index + (uint64_t)EXTRA;
        PP_CHECK_EQUAL(entry->elapsed_ms, reading * PP_SAMPLER_TIMELINE_STEP_MS);
        PP_CHECK_EQUAL(entry->footprint_bytes, reading * PP_MIB);
    }

    pp_memory_sampler_reset(sampler);
    PP_CHECK_EQUAL(sampler->count, 0U);
    PP_CHECK_EQUAL(sampler->peak_footprint_bytes, 0U);
    free(sampler);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"cadence_follows_the_headroom", cadence_follows_the_headroom},
        {"game_mode_at_the_level", game_mode_at_the_level},
        {"peak_is_the_largest", peak_is_the_largest},
        {"readings_without_headroom", readings_without_headroom},
        {"timeline_merges_a_step", timeline_merges_a_step},
        {"timeline_keeps_the_newest", timeline_keeps_the_newest},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
