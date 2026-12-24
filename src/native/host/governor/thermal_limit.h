// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The governor's answer to heat (S8.4.4 and S8.4.6, docs/design/memory.md section 4): the frame
// rate cap of each thermal state, and the wait before a lower state counts again. Pure; the caller
// guards its pp_thermal_limit_t and its pp_heat_caps_t.

#ifndef PANEPORT_HOST_GOVERNOR_THERMAL_LIMIT_H
#define PANEPORT_HOST_GOVERNOR_THERMAL_LIMIT_H

#include <stdbool.h>
#include <stdint.h>

#include "paneport/memory.h"

// The caps of a hot and a very hot device until the app gives its own with
// pp_frames_set_heat_caps; the two cooler states have none until then.
#define PP_HEAT_DEFAULT_SERIOUS_CAP 40U
#define PP_HEAT_DEFAULT_CRITICAL_CAP 30U

// How many thermal states have a cap of their own.
#define PP_HEAT_STATES 4U

// How long the device must stay cooler than the limit's state before the limit is relaxed, so that
// the rate does not go up and down with a device that hovers between two states.
#define PP_THERMAL_RELAX_MS UINT64_C(60000)

// The frame rate cap of each thermal state, indexed by its PP_THERMAL_STATE_ value; 0 for none.
typedef struct pp_heat_caps_t {
    uint32_t cap[PP_HEAT_STATES];
} pp_heat_caps_t;

// The state that the limit answers, a PP_THERMAL_STATE_ value, and since when the device has been
// cooler than it, 0 when it has not. Zeroes mean nominal.
typedef struct pp_thermal_limit_t {
    uint32_t state;
    uint64_t cooler_since_ms;
    // The hottest state since then: the one that the limit is relaxed to.
    uint32_t hottest_since;
} pp_thermal_limit_t;

// Takes a reading of the thermal state at now_ms and returns the state that the limit answers from
// now on. A hotter state counts at once, a cooler one once PP_THERMAL_RELAX_MS have passed.
uint32_t pp_thermal_limit_update(pp_thermal_limit_t *limit, uint32_t thermal_state,
                                 uint64_t now_ms);

// Returns whether caps can be taken: each at most PP_FRAMES_MAX_CAP, and none of a hotter state
// above one of a cooler state, where 0, no cap, counts as the highest.
bool pp_heat_caps_valid(const pp_heat_caps_t *caps);

// Returns the cap of a state, 0 for none. A state above critical counts as critical.
uint32_t pp_heat_cap_of(const pp_heat_caps_t *caps, uint32_t thermal_state);

#endif // PANEPORT_HOST_GOVERNOR_THERMAL_LIMIT_H
