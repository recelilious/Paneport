// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The iOS side of the governor: ProcessInfo's thermalState and the memory pressure source of
// libdispatch (docs/design/memory.md section 5). It is compiled with ARC, which releases the
// dispatch objects. Not yet verified on device.

#include "governor_platform.h"

#import <Foundation/Foundation.h>
#include <dispatch/dispatch.h>

#include "paneport/memory.h"

// The pressure source: a process-wide singleton (C-0010 section 3), which pp_init starts and
// pp_shutdown stops.
static struct {
    dispatch_queue_t queue;
    dispatch_source_t source;
    pp_governor_pressure_handler_t handler;
} s_pressure;

uint32_t pp_governor_platform_thermal_state(void) {
    @autoreleasepool {
        switch (NSProcessInfo.processInfo.thermalState) {
        case NSProcessInfoThermalStateNominal:
            return PP_THERMAL_STATE_NOMINAL;
        case NSProcessInfoThermalStateFair:
            return PP_THERMAL_STATE_FAIR;
        case NSProcessInfoThermalStateSerious:
            return PP_THERMAL_STATE_SERIOUS;
        case NSProcessInfoThermalStateCritical:
            return PP_THERMAL_STATE_CRITICAL;
        }
        return PP_THERMAL_STATE_NOMINAL;
    }
}

static void on_pressure(void *context) {
    (void)context;
    const unsigned long flags = dispatch_source_get_data(s_pressure.source);
    uint32_t level = PP_MEMORY_PRESSURE_NORMAL;
    if ((flags & DISPATCH_MEMORYPRESSURE_CRITICAL) != 0U) {
        level = PP_MEMORY_PRESSURE_CRITICAL;
    } else if ((flags & DISPATCH_MEMORYPRESSURE_WARN) != 0U) {
        level = PP_MEMORY_PRESSURE_WARNING;
    }
    s_pressure.handler(level);
}

static void do_nothing(void *context) { (void)context; }

void pp_governor_platform_start(pp_governor_pressure_handler_t handler) {
    s_pressure.handler = handler;
    s_pressure.queue = dispatch_queue_create("paneport.governor.pressure", DISPATCH_QUEUE_SERIAL);
    s_pressure.source =
        dispatch_source_create(DISPATCH_SOURCE_TYPE_MEMORYPRESSURE, 0U,
                               DISPATCH_MEMORYPRESSURE_NORMAL | DISPATCH_MEMORYPRESSURE_WARN |
                                   DISPATCH_MEMORYPRESSURE_CRITICAL,
                               s_pressure.queue);
    if (s_pressure.source == nil) {
        return;
    }
    dispatch_source_set_event_handler_f(s_pressure.source, on_pressure);
    dispatch_resume(s_pressure.source);
}

void pp_governor_platform_stop(void) {
    if (s_pressure.source != nil) {
        dispatch_source_cancel(s_pressure.source);
        // The queue is serial, so a handler that is running ends before this returns.
        dispatch_sync_f(s_pressure.queue, NULL, do_nothing);
    }
    s_pressure.source = nil;
    s_pressure.queue = nil;
}

pp_status_t pp_governor_platform_set_thermal_stub(uint32_t state) {
    (void)state;
    return PP_E_UNSUPPORTED;
}

pp_status_t pp_governor_platform_report_pressure_stub(uint32_t level) {
    (void)level;
    return PP_E_UNSUPPORTED;
}
