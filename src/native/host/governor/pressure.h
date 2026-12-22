// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The pressure levels of the governor policy (S6.3.4, docs/design/memory.md section 4): from the
// headroom between the footprint and the limit, with hysteresis, and from what the system itself
// reports about memory pressure. iOS sends its warning about the app's own limit as a critical
// report too, and the rule here keeps that one out of the level. Pure; the caller guards its
// pp_pressure_t.

#ifndef PANEPORT_HOST_GOVERNOR_PRESSURE_H
#define PANEPORT_HOST_GOVERNOR_PRESSURE_H

#include <stdbool.h>
#include <stdint.h>

#include "paneport/memory.h"

// The headroom, in bytes, below which a level is entered, and from which it is left again.
#define PP_PRESSURE_WARNING_ENTER_BYTES (UINT64_C(1024) * 1024U * 1024U)
#define PP_PRESSURE_WARNING_LEAVE_BYTES (UINT64_C(1280) * 1024U * 1024U)
#define PP_PRESSURE_CRITICAL_ENTER_BYTES (UINT64_C(512) * 1024U * 1024U)
#define PP_PRESSURE_CRITICAL_LEAVE_BYTES (UINT64_C(768) * 1024U * 1024U)

// The kernel warns an app each time its footprint passes 80 % of its limit, so when this fraction
// of the limit is left. "The mark" below is that footprint.
#define PP_PRESSURE_MARK_HEADROOM_DIVISOR 5U

// How far from the mark a footprint still counts as at it, where every critical report is the
// warning: the kernel sends one for each passing, and readings do not see each of them. Further
// above the mark, the warning of a passing that no reading sees counts as the system's. For that,
// the footprint must fall below the mark and rise to this much above it within the 250 ms of the
// fast cadence: 1,024 MiB/s or more (docs/design/memory.md section 4).
#define PP_PRESSURE_MARK_MARGIN_BYTES (UINT64_C(256) * 1024U * 1024U)

// How long after a reading that expects the warning it may still come: one slow wait of the
// sampler, for a footprint that has fallen again before the report arrives.
#define PP_PRESSURE_MARK_WAIT_MS UINT64_C(2000)

// How long a report of the system counts when no other follows; one that follows replaces it at
// once. A choice; it is longer than the 25 s that the kernel leaves between two reports of one
// level when no normal report comes between them, so that reports at that pace leave no gap.
#define PP_PRESSURE_SYSTEM_HOLD_MS UINT64_C(60000)

// The two inputs of the level, each a PP_MEMORY_PRESSURE_ value, and what tells the kernel's
// warning about the app's own limit from a report about the system. Zeroes mean normal. Times are
// the caller's monotonic clock.
typedef struct pp_pressure_t {
    uint32_t headroom_level;
    uint32_t system_level;
    // When system_level lapses.
    uint64_t system_until_ms;
    // Until when a critical report can be the warning about the app's own limit.
    uint64_t own_warning_until_ms;
    // Whether the last reading with a headroom found the footprint above the mark.
    bool above_mark;
    // Whether that warning has come for the latest passing. Never true below the mark.
    bool own_warning_came;
} pp_pressure_t;

// Returns the level that a headroom gives after the previous one.
uint32_t pp_pressure_from_headroom(uint32_t previous, uint64_t headroom_bytes);

// Takes a reading of the limit and the headroom at now_ms. A headroom of 0 is unknown and only lets
// a report of the system lapse.
void pp_pressure_read(pp_pressure_t *pressure, uint64_t limit_bytes, uint64_t headroom_bytes,
                      uint64_t now_ms);

// Takes a report that arrived at now_ms, a PP_MEMORY_PRESSURE_ value. The caller takes a reading
// just before it and passes that reading's headroom, 0 when it is unknown. A critical report that
// the app's own limit explains changes nothing, because the headroom gives that level; every other
// report counts until the next one, and for PP_PRESSURE_SYSTEM_HOLD_MS at most.
void pp_pressure_report(pp_pressure_t *pressure, uint32_t level, uint64_t headroom_bytes,
                        uint64_t now_ms);

// Returns the level: the higher of the two inputs.
uint32_t pp_pressure_level(const pp_pressure_t *pressure);

#endif // PANEPORT_HOST_GOVERNOR_PRESSURE_H
