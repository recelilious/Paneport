// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The memory and thermal governor of the host (C-0004 section 2): the one sampler of the process,
// the thread that reads at its cadence, the pressure level and thermal state with their events,
// and the physical memory size of the session. governor.c also holds the exports
// pp_memory_get_status and pp_memory_get_timeline of paneport/memory.h.

#ifndef PANEPORT_HOST_GOVERNOR_H
#define PANEPORT_HOST_GOVERNOR_H

#include <stdint.h>

#include "paneport/memory.h"

// Starts the governor's thread and the system's pressure reports. The caller is pp_init, once the
// event thread runs. Returns PP_OK or PP_E_SYSTEM.
pp_status_t pp_governor_start(void);

// Ends the thread and the reports. Once it returns, the governor posts no event of its own; a
// reading that another thread takes later finds the event thread gone. pp_shutdown, and a
// pp_init that fails.
void pp_governor_stop(void);

// Reads the memory budget now, records the reading and posts the events that it causes. Returns
// PP_OK, with the reading in budget, or PP_E_SYSTEM with the calling thread's message set. Any
// thread, with or without pp_init.
pp_status_t pp_governor_sample(pp_memory_budget_t *budget);

// Fixes the physical memory size that the session reports to Windows, from a reading taken now.
// pp_session_start calls it once, before the runtime loads.
void pp_governor_fix_physical_memory(void);

// Reads the memory budget now, as pp_governor_sample does, together with the physical memory size
// that the session fixed, 0 before that or when the limit was unknown then. For the bridge's
// get_memory. Any thread.
pp_status_t pp_governor_sample_for_session(pp_memory_budget_t *budget,
                                           uint64_t *physical_memory_bytes);

#endif // PANEPORT_HOST_GOVERNOR_H
