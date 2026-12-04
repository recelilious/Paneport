// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "memory_sampler.h"

#include <string.h>

static uint64_t larger(uint64_t first, uint64_t second) { return first > second ? first : second; }

static uint32_t larger32(uint32_t first, uint32_t second) {
    return first > second ? first : second;
}

void pp_memory_sampler_reset(pp_memory_sampler_t *sampler) { memset(sampler, 0, sizeof *sampler); }

// Adds the reading to the newest entry while it is younger than a step, and otherwise starts a new
// one, dropping the oldest from a full ring. An entry holds the worst of its readings: the largest
// footprint, the smallest available memory, the highest level and state.
static void add_to_timeline(pp_memory_sampler_t *sampler, uint64_t elapsed_ms,
                            const pp_memory_budget_t *budget, uint32_t pressure_level,
                            uint32_t thermal_state) {
    if (sampler->count > 0U) {
        const uint32_t newest =
            (sampler->first + sampler->count - 1U) % PP_SAMPLER_TIMELINE_CAPACITY;
        pp_memory_sample_t *entry = &sampler->timeline[newest];
        if (elapsed_ms - entry->elapsed_ms < PP_SAMPLER_TIMELINE_STEP_MS) {
            entry->limit_bytes = budget->limit_bytes;
            entry->footprint_bytes = larger(entry->footprint_bytes, budget->footprint_bytes);
            if (budget->available_bytes < entry->available_bytes) {
                entry->available_bytes = budget->available_bytes;
            }
            entry->pressure_level = larger32(entry->pressure_level, pressure_level);
            entry->thermal_state = larger32(entry->thermal_state, thermal_state);
            if (budget->game_mode_level_reached != 0U) {
                entry->game_mode_level_reached = 1U;
            }
            return;
        }
    }

    if (sampler->count == PP_SAMPLER_TIMELINE_CAPACITY) {
        sampler->first = (sampler->first + 1U) % PP_SAMPLER_TIMELINE_CAPACITY;
        sampler->count--;
    }
    pp_memory_sample_t *entry =
        &sampler->timeline[(sampler->first + sampler->count) % PP_SAMPLER_TIMELINE_CAPACITY];
    entry->struct_size = (uint32_t)sizeof(pp_memory_sample_t);
    entry->pressure_level = pressure_level;
    entry->thermal_state = thermal_state;
    entry->game_mode_level_reached = budget->game_mode_level_reached;
    entry->elapsed_ms = elapsed_ms;
    entry->limit_bytes = budget->limit_bytes;
    entry->available_bytes = budget->available_bytes;
    entry->footprint_bytes = budget->footprint_bytes;
    sampler->count++;
}

bool pp_memory_sampler_add(pp_memory_sampler_t *sampler, uint64_t now_ms,
                           const pp_memory_budget_t *budget, uint32_t pressure_level,
                           uint32_t thermal_state) {
    sampler->peak_footprint_bytes = larger(sampler->peak_footprint_bytes, budget->footprint_bytes);
    if (budget->available_bytes == 0U) {
        return false;
    }

    if (!sampler->has_sample) {
        sampler->has_sample = true;
        sampler->start_ms = now_ms;
    }
    sampler->latest = *budget;
    sampler->highest_limit_bytes = larger(sampler->highest_limit_bytes, budget->limit_bytes);
    if (sampler->sample_count < UINT32_MAX) {
        sampler->sample_count++;
    }

    if (budget->available_bytes < PP_SAMPLER_NEAR_ENTER_BYTES) {
        sampler->near_limit = true;
    } else if (budget->available_bytes >= PP_SAMPLER_NEAR_LEAVE_BYTES) {
        sampler->near_limit = false;
    }

    const uint64_t elapsed_ms = now_ms > sampler->start_ms ? now_ms - sampler->start_ms : 0U;
    add_to_timeline(sampler, elapsed_ms, budget, pressure_level, thermal_state);
    return true;
}

uint32_t pp_memory_sampler_interval_ms(const pp_memory_sampler_t *sampler) {
    if (sampler->near_limit) {
        return PP_SAMPLER_NEAR_INTERVAL_MS;
    }
    return PP_SAMPLER_NORMAL_INTERVAL_MS;
}

const pp_memory_sample_t *pp_memory_sampler_entry(const pp_memory_sampler_t *sampler,
                                                  uint32_t index) {
    return &sampler->timeline[(sampler->first + index) % PP_SAMPLER_TIMELINE_CAPACITY];
}
