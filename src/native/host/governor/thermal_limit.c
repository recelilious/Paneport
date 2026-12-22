// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "thermal_limit.h"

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

uint32_t pp_thermal_limit_cap(uint32_t thermal_state, uint32_t refresh_rate) {
    if (thermal_state < PP_THERMAL_STATE_SERIOUS) {
        return 0U;
    }
    const uint32_t most = thermal_state == PP_THERMAL_STATE_SERIOUS ? PP_THERMAL_SERIOUS_RATE
                                                                    : PP_THERMAL_CRITICAL_RATE;
    if (refresh_rate == 0U) {
        return most;
    }
    uint32_t cap = most;
    while (refresh_rate % cap != 0U) {
        cap--;
    }
    // A screen whose rate has no divisor near the limit gets the limit itself: an uneven pace is
    // better than one that is much slower than the heat asks for.
    return cap * 3U >= most * 2U ? cap : most;
}
