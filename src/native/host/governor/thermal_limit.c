// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "thermal_limit.h"

#include "paneport/frames.h"

uint32_t pp_thermal_limit_update(pp_thermal_limit_t *limit, uint32_t thermal_state,
                                 uint64_t now_ms) {
    if (thermal_state >= limit->state) {
        limit->state = thermal_state;
        limit->cooler_since_ms = 0U;
        limit->hottest_since = PP_THERMAL_STATE_NOMINAL;
        return limit->state;
    }
    if (limit->cooler_since_ms == 0U) {
        // The clock's 0 stands for no time, and a reading there loses a millisecond.
        limit->cooler_since_ms = now_ms == 0U ? 1U : now_ms;
        limit->hottest_since = thermal_state;
        return limit->state;
    }
    if (thermal_state > limit->hottest_since) {
        limit->hottest_since = thermal_state;
    }
    if (now_ms >= limit->cooler_since_ms &&
        now_ms - limit->cooler_since_ms >= PP_THERMAL_RELAX_MS) {
        limit->state = limit->hottest_since;
        limit->cooler_since_ms = 0U;
        limit->hottest_since = PP_THERMAL_STATE_NOMINAL;
    }
    return limit->state;
}

bool pp_heat_caps_valid(const pp_heat_caps_t *caps) {
    uint32_t cooler = UINT32_MAX;
    for (uint32_t state = 0U; state < PP_HEAT_STATES; state++) {
        const uint32_t cap = caps->cap[state];
        if (cap > PP_FRAMES_MAX_CAP) {
            return false;
        }
        const uint32_t rank = cap == 0U ? UINT32_MAX : cap;
        if (rank > cooler) {
            return false;
        }
        cooler = rank;
    }
    return true;
}

uint32_t pp_heat_cap_of(const pp_heat_caps_t *caps, uint32_t thermal_state) {
    return caps->cap[thermal_state < PP_HEAT_STATES ? thermal_state : PP_HEAT_STATES - 1U];
}
