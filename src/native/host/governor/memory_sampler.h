// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The limit sampler of the memory governor (S6.3.1, docs/design/memory.md section 2): from
// readings that a caller takes with its own clock, the latest budget, the peak footprint, the
// highest limit, the cadence at which to read again, and a timeline. It reads nothing itself and
// holds no lock, so a test drives it with a fake clock and fake readings; governor.c guards the
// one that the host runs.

#ifndef PANEPORT_HOST_GOVERNOR_MEMORY_SAMPLER_H
#define PANEPORT_HOST_GOVERNOR_MEMORY_SAMPLER_H

#include <stdbool.h>
#include <stdint.h>

#include "paneport/memory.h"

#define PP_MIB (UINT64_C(1024) * 1024U)

// How long the sampler asks to wait before the next reading: normally, and near the limit.
#define PP_SAMPLER_NORMAL_INTERVAL_MS 2000U
#define PP_SAMPLER_NEAR_INTERVAL_MS 250U

// The headroom below which a reading counts as near the limit: 20 % of 8,192 MiB, where the kernel
// warns an app with the Game Mode limit (docs/design/memory.md section 2 has the calculation), and
// the headroom from which it no longer does.
#define PP_SAMPLER_NEAR_ENTER_BYTES (UINT64_C(1639) * PP_MIB)
#define PP_SAMPLER_NEAR_LEAVE_BYTES (UINT64_C(1767) * PP_MIB)

// The timeline: one entry covers the readings of this many milliseconds, so that the fast
// cadence does not fill it, and it keeps the newest entries, one hour of them.
#define PP_SAMPLER_TIMELINE_STEP_MS 2000U
#define PP_SAMPLER_TIMELINE_CAPACITY 1800U

typedef struct pp_memory_sampler_t {
    // Whether a usable reading came. start_ms is the first one's time.
    bool has_sample;
    uint64_t start_ms;
    pp_memory_budget_t latest;
    uint64_t peak_footprint_bytes;
    uint64_t highest_limit_bytes;
    bool near_limit;
    uint32_t sample_count;
    // The ring of timeline entries: count of them, the oldest at first.
    pp_memory_sample_t timeline[PP_SAMPLER_TIMELINE_CAPACITY];
    uint32_t first;
    uint32_t count;
} pp_memory_sampler_t;

// Empties the sampler. A sampler of static storage is already empty.
void pp_memory_sampler_reset(pp_memory_sampler_t *sampler);

// Takes one reading at now_ms of a monotonic clock, with the pressure level and thermal state of
// that moment. The footprint of every reading counts towards the peak. A reading whose available
// memory is 0 changes nothing else and returns false: os_proc_available_memory() returns 0 for a
// process that is not an app, as in the simulator, and for an app that is already over its limit,
// so the value gives no limit. An app over its limit is about to be ended, and the readings
// before it have raised the pressure level.
bool pp_memory_sampler_add(pp_memory_sampler_t *sampler, uint64_t now_ms,
                           const pp_memory_budget_t *budget, uint32_t pressure_level,
                           uint32_t thermal_state);

// Returns how long to wait before the next reading, in milliseconds.
uint32_t pp_memory_sampler_interval_ms(const pp_memory_sampler_t *sampler);

// Returns the entry at index, 0 being the oldest that the timeline keeps; index < count.
const pp_memory_sample_t *pp_memory_sampler_entry(const pp_memory_sampler_t *sampler,
                                                  uint32_t index);

#endif // PANEPORT_HOST_GOVERNOR_MEMORY_SAMPLER_H
