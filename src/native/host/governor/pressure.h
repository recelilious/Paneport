// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The pressure levels of the governor policy (S6.3.4, docs/design/memory.md section 4): from the
// headroom between the footprint and the limit, with hysteresis, and from what the system itself
// reports about memory pressure. Pure; the caller guards its pp_pressure_t.

#ifndef PANEPORT_HOST_GOVERNOR_PRESSURE_H
#define PANEPORT_HOST_GOVERNOR_PRESSURE_H

#include <stdint.h>

#include "paneport/memory.h"

// The headroom, in bytes, below which a level is entered, and from which it is left again.
#define PP_PRESSURE_WARNING_ENTER_BYTES (UINT64_C(1024) * 1024U * 1024U)
#define PP_PRESSURE_WARNING_LEAVE_BYTES (UINT64_C(1280) * 1024U * 1024U)
#define PP_PRESSURE_CRITICAL_ENTER_BYTES (UINT64_C(512) * 1024U * 1024U)
#define PP_PRESSURE_CRITICAL_LEAVE_BYTES (UINT64_C(768) * 1024U * 1024U)

// The two inputs of the level, each a PP_MEMORY_PRESSURE_ value. Zeroes mean normal.
typedef struct pp_pressure_t {
    uint32_t headroom_level;
    uint32_t system_level;
} pp_pressure_t;

// Returns the level that a headroom gives after the previous one.
uint32_t pp_pressure_from_headroom(uint32_t previous, uint64_t headroom_bytes);

// Returns the level: the higher of the two inputs.
uint32_t pp_pressure_level(const pp_pressure_t *pressure);

#endif // PANEPORT_HOST_GOVERNOR_PRESSURE_H
