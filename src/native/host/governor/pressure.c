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

void pp_pressure_read(pp_pressure_t *pressure, uint64_t limit_bytes, uint64_t headroom_bytes,
                      uint64_t now_ms) {
    if (now_ms >= pressure->system_until_ms) {
        pressure->system_level = PP_MEMORY_PRESSURE_NORMAL;
    }
    if (headroom_bytes == 0U) {
        return;
    }
    pressure->headroom_level = pp_pressure_from_headroom(pressure->headroom_level, headroom_bytes);

    // The kernel warns once for each time that the footprint passes the mark, so a footprint that
    // stays well above it expects one warning, and one at the mark any number. A limit that drops
    // needs no rule of its own: an app that survives the drop from 8,192 to 6,144 MiB was below the
    // old mark, so its next warning is still to come.
    const uint64_t mark_headroom = limit_bytes / PP_PRESSURE_MARK_HEADROOM_DIVISOR;
    pressure->above_mark = headroom_bytes < mark_headroom;
    if (!pressure->above_mark) {
        pressure->own_warning_came = false;
    }
    const bool at_or_above = headroom_bytes <= mark_headroom + PP_PRESSURE_MARK_MARGIN_BYTES;
    const bool well_above = headroom_bytes + PP_PRESSURE_MARK_MARGIN_BYTES < mark_headroom;
    if (at_or_above && !(well_above && pressure->own_warning_came)) {
        pressure->own_warning_until_ms = now_ms + PP_PRESSURE_MARK_WAIT_MS;
    }
}

void pp_pressure_report(pp_pressure_t *pressure, uint32_t level, uint64_t headroom_bytes,
                        uint64_t now_ms) {
    // Only a critical report can be about the app's own limit: the kernel picks that value for a
    // source that asks for it. An app without headroom is over its limit or has no known one, and
    // then the report counts.
    if (level == PP_MEMORY_PRESSURE_CRITICAL && headroom_bytes != 0U &&
        now_ms < pressure->own_warning_until_ms) {
        // A footprint that is below the mark again has ended the passing that this warning is
        // about. The kernel warns again at the next one, so that warning is still to come.
        pressure->own_warning_came = pressure->above_mark;
        pressure->own_warning_until_ms = 0U;
        return;
    }
    pressure->system_level = level;
    pressure->system_until_ms = now_ms + PP_PRESSURE_SYSTEM_HOLD_MS;
}

uint32_t pp_pressure_level(const pp_pressure_t *pressure) {
    return pressure->headroom_level > pressure->system_level ? pressure->headroom_level
                                                             : pressure->system_level;
}
