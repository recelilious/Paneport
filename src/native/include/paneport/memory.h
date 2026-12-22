// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

/**
 * @file
 * The memory group of the host interface (C-0005 section 2): the memory budget, and since
 * version 1.10 the governor's status, timeline and events. The host samples the memory limit and
 * the footprint all the time, every 2 s and every 250 ms near the limit, from pp_init to
 * pp_shutdown (docs/design/memory.md).
 *
 * Events: PP_EVENT_MEMORY_PRESSURE carries the new pressure level in code, and
 * PP_EVENT_THERMAL_STATE_CHANGED the new thermal state. Each comes once for each change, from
 * the normal level and the nominal state of a start; a change that came before an event callback
 * was set is read with pp_memory_get_status(). Events arrive only on the host event thread.
 */

#ifndef PP_MEMORY_H
#define PP_MEMORY_H

#include <stdint.h>

#include "paneport/common.h"

PP_EXTERN_C_BEGIN

/**
 * The memory figures of the app, in bytes. The memory limit is the host's estimate:
 * the available memory plus the current footprint. Wherever a contract says "memory
 * limit", it means this value (C-0005 section 2).
 */
typedef struct pp_memory_budget_t {
    /** sizeof(pp_memory_budget_t) as the caller knows it. Set by the caller. */
    uint32_t struct_size;
    /** 1 when the limit has reached the Game Mode level of about 8,192 MB, else 0. */
    uint8_t game_mode_level_reached;
    /** The memory limit: available_bytes plus footprint_bytes. */
    uint64_t limit_bytes;
    /** The memory still available to the app. */
    uint64_t available_bytes;
    /** The app's current memory footprint. */
    uint64_t footprint_bytes;
} pp_memory_budget_t;

/**
 * The memory pressure levels: the higher of what the headroom between the footprint and the
 * limit gives and what the system reports. docs/design/memory.md section 4 says which of the
 * system's reports count, and for how long.
 */
enum {
    /** The headroom is at least 1 GiB, and no report of the system's pressure counts now. */
    PP_MEMORY_PRESSURE_NORMAL = 0,
    /** The headroom or the system's memory is low: release the caches that can be made again. */
    PP_MEMORY_PRESSURE_WARNING = 1,
    /** The app or the system is close to its limit: release everything that can be. */
    PP_MEMORY_PRESSURE_CRITICAL = 2,
};

/** The thermal states, with the values of ProcessInfo's thermalState. */
enum {
    /** Within the normal range. */
    PP_THERMAL_STATE_NOMINAL = 0,
    /** Slightly warm. */
    PP_THERMAL_STATE_FAIR = 1,
    /** Hot: iOS reduces performance. */
    PP_THERMAL_STATE_SERIOUS = 2,
    /** Very hot: the device must cool down. */
    PP_THERMAL_STATE_CRITICAL = 3,
};

/** The kinds of event of the memory group, in pp_event_t's kind. Version 1.10 added them. */
enum {
    /** The pressure level changed: code is the new PP_MEMORY_PRESSURE_ value. */
    PP_EVENT_MEMORY_PRESSURE = 5,
    /** The thermal state changed: code is the new PP_THERMAL_STATE_ value. */
    PP_EVENT_THERMAL_STATE_CHANGED = 6,
};

/** What the governor knows of the app's memory and heat. Version 1.10 added it. */
typedef struct pp_memory_status_t {
    /** sizeof(pp_memory_status_t) as the caller knows it. Set by the caller. */
    uint32_t struct_size;
    /** 1 when the current limit has reached the Game Mode level, else 0. */
    uint8_t game_mode_level_reached;
    /** The PP_MEMORY_PRESSURE_ value. */
    uint32_t pressure_level;
    /** The PP_THERMAL_STATE_ value. */
    uint32_t thermal_state;
    /** How often the governor reads now, in milliseconds. */
    uint32_t sample_interval_ms;
    /** How many readings were recorded since the process started. */
    uint32_t sample_count;
    /** The memory limit now: available_bytes plus footprint_bytes. */
    uint64_t limit_bytes;
    /** The memory still available to the app. */
    uint64_t available_bytes;
    /** The app's footprint now. */
    uint64_t footprint_bytes;
    /** The largest footprint that any reading saw. */
    uint64_t peak_footprint_bytes;
    /** The highest limit that any reading saw. */
    uint64_t highest_limit_bytes;
    /** The size of the authorized JIT code pool, which the footprint holds, or 0 (C-0006). */
    uint64_t jit_pool_bytes;
    /**
     * The physical memory size that the session reports to Windows, which pp_session_start
     * derived from the limit; 0 before a session started, or when the limit was unknown.
     */
    uint64_t physical_memory_bytes;
} pp_memory_status_t;

/**
 * One entry of the governor's timeline, which covers the readings of 2 s: the largest footprint,
 * the smallest available memory and the highest level and state of them. Version 1.10 added it.
 */
typedef struct pp_memory_sample_t {
    /** The size of one entry of the caller's array, as pp_memory_get_timeline() reads it. */
    uint32_t struct_size;
    /** The highest PP_MEMORY_PRESSURE_ value. */
    uint32_t pressure_level;
    /** The highest PP_THERMAL_STATE_ value. */
    uint32_t thermal_state;
    /** 1 when a reading of the entry had reached the Game Mode level, else 0. */
    uint8_t game_mode_level_reached;
    /** When the entry's first reading was taken, in milliseconds after the first reading. */
    uint64_t elapsed_ms;
    /** The limit of the entry's last reading. */
    uint64_t limit_bytes;
    /** The smallest available memory. */
    uint64_t available_bytes;
    /** The largest footprint. */
    uint64_t footprint_bytes;
} pp_memory_sample_t;

/**
 * Reads the memory budget now. On iOS the available memory comes from
 * os_proc_available_memory() and the footprint from phys_footprint of TASK_VM_INFO; no
 * private call is used. Each call reads both again, and the governor records the reading, so
 * that it counts towards the peak and the timeline.
 *
 * Thread rule: [any]. It does not need pp_init(). Memory: the caller owns budget.
 *
 * @param budget The caller's struct, with struct_size set. The host writes only the members
 *               that lie entirely inside struct_size, and leaves the rest untouched.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL or a struct_size below 4; PP_E_SYSTEM when
 *         the system does not report the footprint.
 */
PP_EXPORT pp_status_t pp_memory_get_budget(pp_memory_budget_t *budget);

/**
 * Reads the governor's status, from a reading taken now. Version 1.10 added it.
 *
 * Thread rule: [any]. It does not need pp_init(). Memory: the caller owns status.
 *
 * @param status The caller's struct, with struct_size set to at least 4. The host writes only the
 *               members that lie entirely inside struct_size.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for NULL or a struct_size below 4; PP_E_SYSTEM when the
 *         system does not report the footprint.
 */
PP_EXPORT pp_status_t pp_memory_get_status(pp_memory_status_t *status);

/**
 * Copies the governor's timeline, one entry for each 2 s with a reading; it keeps the newest
 * hour. Version 1.10 added it.
 *
 * Thread rule: [any]. It does not need pp_init(). Memory: the caller owns the array.
 *
 * @param samples An array of capacity entries, whose first has struct_size set to the size of one
 *                entry, at least 4; may be NULL when capacity is 0. The host writes the newest
 *                entries that fit, the oldest of them first, and in each only the members that lie
 *                entirely inside that size.
 * @param capacity How many entries the array holds.
 * @param count Receives how many entries the timeline keeps, which may exceed capacity.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for a NULL count, a NULL array with a capacity above 0, or
 *         a struct_size below 4.
 */
PP_EXPORT pp_status_t pp_memory_get_timeline(pp_memory_sample_t *samples, uint32_t capacity,
                                             uint32_t *count);

PP_EXTERN_C_END

#endif /* PP_MEMORY_H */
