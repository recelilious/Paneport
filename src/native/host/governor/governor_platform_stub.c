// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The macOS side of the governor, for the test builds and the harness: the thermal state and the
// system's memory pressure are what tests set, so that no run depends on the state of the machine
// that runs it.

#include "governor_platform.h"

#include <stdatomic.h>
#include <stddef.h>

#include "paneport/memory.h"

// The stub's values: a process-wide singleton (C-0010 section 3).
static _Atomic(uint32_t) s_thermal_state;
static _Atomic(pp_governor_pressure_handler_t) s_handler;

uint32_t pp_governor_platform_thermal_state(void) { return atomic_load(&s_thermal_state); }

void pp_governor_platform_start(pp_governor_pressure_handler_t handler) {
    atomic_store(&s_handler, handler);
}

// Tests report pressure only from their own threads, which they join before pp_shutdown, so
// clearing the handler is enough.
void pp_governor_platform_stop(void) { atomic_store(&s_handler, NULL); }

pp_status_t pp_governor_platform_set_thermal_stub(uint32_t state) {
    atomic_store(&s_thermal_state, state);
    return PP_OK;
}

pp_status_t pp_governor_platform_report_pressure_stub(uint32_t level) {
    const pp_governor_pressure_handler_t handler = atomic_load(&s_handler);
    if (handler != NULL) {
        handler(level);
    }
    return PP_OK;
}
