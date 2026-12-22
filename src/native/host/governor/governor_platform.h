// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The seam between the governor and the system (docs/design/memory.md section 5): the thermal
// state and the system's own reports of memory pressure. governor_platform_ios.m reads iOS;
// governor_platform_stub.c, of the macOS builds, holds what tests set.

#ifndef PANEPORT_HOST_GOVERNOR_PLATFORM_H
#define PANEPORT_HOST_GOVERNOR_PLATFORM_H

#include <stdint.h>

#include "paneport/common.h"

// Receives the system's memory pressure as a PP_MEMORY_PRESSURE_ value, on a thread of the
// platform's. On iOS a critical one can also be the kernel's warning that the app's footprint has
// passed 80 % of its own limit; pressure.h tells the two apart.
typedef void (*pp_governor_pressure_handler_t)(uint32_t level);

// Returns the device's thermal state now, a PP_THERMAL_STATE_ value. Any thread.
uint32_t pp_governor_platform_thermal_state(void);

// Starts reporting the system's memory pressure to handler. The governor calls it once, from
// pp_init.
void pp_governor_platform_start(pp_governor_pressure_handler_t handler);

// Ends the reports. Once it returns, no call of the handler is running and none follows.
void pp_governor_platform_stop(void);

// Set what the stub reports, for tests. Each returns PP_OK, or PP_E_UNSUPPORTED on iOS, where the
// system is read. A pressure level goes to the handler on the calling thread.
pp_status_t pp_governor_platform_set_thermal_stub(uint32_t state);
pp_status_t pp_governor_platform_report_pressure_stub(uint32_t level);

#endif // PANEPORT_HOST_GOVERNOR_PLATFORM_H
