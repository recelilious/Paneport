// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "pressure.h"

uint32_t pp_pressure_from_headroom(uint32_t previous, uint64_t headroom_bytes) {
    // A level is held until the headroom passes its leaving threshold, which lies above the
    // entering one, so that a footprint that moves around a threshold raises no event each time.
    if (headroom_bytes < PP_PRESSURE_CRITICAL_ENTER_BYTES ||
        (previous == PP_MEMORY_PRESSURE_CRITICAL &&
         headroom_bytes < PP_PRESSURE_CRITICAL_LEAVE_BYTES)) {
        return PP_MEMORY_PRESSURE_CRITICAL;
    }
    if (headroom_bytes < PP_PRESSURE_WARNING_ENTER_BYTES ||
        (previous != PP_MEMORY_PRESSURE_NORMAL &&
         headroom_bytes < PP_PRESSURE_WARNING_LEAVE_BYTES)) {
        return PP_MEMORY_PRESSURE_WARNING;
    }
    return PP_MEMORY_PRESSURE_NORMAL;
}

uint32_t pp_pressure_level(const pp_pressure_t *pressure) {
    return pressure->headroom_level > pressure->system_level ? pressure->headroom_level
                                                             : pressure->system_level;
}
