// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "fault_report.h"

#include <pthread.h>
#include <stdbool.h>
#include <stdint.h>

#include "log.h"
#include "signals/signals.h"

// The table of regions and the counters read at the session's start: a process-wide singleton
// (C-0010 section 3), guarded by its mutex.
static struct {
    pthread_mutex_t mutex;
    pp_fault_regions_t regions;
    pp_signal_counters_t baseline;
} s_report = {.mutex = PTHREAD_MUTEX_INITIALIZER};

void pp_fault_report_session_started(void) {
    (void)pthread_mutex_lock(&s_report.mutex);
    s_report.regions.count = 0U;
    s_report.regions.dropped = 0U;
    pp_signals_read_counters(&s_report.baseline);
    (void)pthread_mutex_unlock(&s_report.mutex);
}

bool pp_fault_report_note_image(const pp_fault_image_t *image) {
    (void)pthread_mutex_lock(&s_report.mutex);
    const bool added = pp_fault_regions_add_image(&s_report.regions, image);
    (void)pthread_mutex_unlock(&s_report.mutex);
    return added;
}

bool pp_fault_report_note_pool_region(const pp_fault_pool_region_t *pool) {
    (void)pthread_mutex_lock(&s_report.mutex);
    const bool added = pp_fault_regions_add_pool(&s_report.regions, pool);
    (void)pthread_mutex_unlock(&s_report.mutex);
    return added;
}

// The counter's rise since the session started, or 0 for a counter that fell, which none does.
static uint64_t rise(uint64_t now, uint64_t before) { return now > before ? now - before : 0U; }

void pp_fault_report_log(int32_t level) {
    pp_fault_trail_snapshot_t trail;
    pp_signals_read_fault_trail(&trail);
    pp_signal_counters_t counters;
    pp_signals_read_counters(&counters);

    (void)pthread_mutex_lock(&s_report.mutex);
    const pp_fault_counts_t counts = {
        .reached = trail.count,
        .handled = rise(counters.guest_handled, s_report.baseline.guest_handled),
        .declined = rise(counters.guest_declined, s_report.baseline.guest_declined),
        .listed = trail.kept,
    };
    char text[PP_FAULT_LINE_SIZE];
    pp_fault_format_counts(text, sizeof text, &counts);
    (void)pp_log(level, "%s", text);
    for (uint32_t index = 0U; index < trail.kept; index++) {
        pp_fault_format_entry(text, sizeof text, index + 1U, &trail.entries[index],
                              &s_report.regions);
        (void)pp_log(level, "%s", text);
    }
    if (s_report.regions.dropped != 0U) {
        (void)pp_log(level, "%u regions could not be added to the table of known regions.",
                     (unsigned)s_report.regions.dropped);
    }
    (void)pthread_mutex_unlock(&s_report.mutex);
}
