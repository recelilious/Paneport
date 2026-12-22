// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The governor's answer to heat (S8.4.4, docs/design/memory.md section 4): the frame rate that a
// thermal state leaves to a session, with a wait before a limit is relaxed. Pure; the caller guards
// its pp_thermal_limit_t.

#ifndef PANEPORT_HOST_GOVERNOR_THERMAL_LIMIT_H
#define PANEPORT_HOST_GOVERNOR_THERMAL_LIMIT_H

#include <stdint.h>

#include "paneport/memory.h"

// The most frames per second that a hot and a very hot device draws. Both divide 60 and 120 Hz, the
// two rates that a phone's screen may run at when the device is hot.
#define PP_THERMAL_SERIOUS_RATE 30U
#define PP_THERMAL_CRITICAL_RATE 20U

// How long the device must stay cooler than the limit's state before the limit is relaxed, so that
// the rate does not go up and down with a device that hovers between two states.
#define PP_THERMAL_RELAX_MS UINT64_C(60000)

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

// Returns the frame rate cap of a state on a screen of refresh_rate Hz, 0 when the rate is not
// known: 0 for no cap, or the largest rate that divides the screen's and is not above the state's,
// so that every frame stays for the same number of refreshes.
uint32_t pp_thermal_limit_cap(uint32_t thermal_state, uint32_t refresh_rate);

#endif // PANEPORT_HOST_GOVERNOR_THERMAL_LIMIT_H
