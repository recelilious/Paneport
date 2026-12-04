// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The physical memory size that a session reports to Windows (S6.3.2, docs/design/memory.md
// section 3), derived from the memory limit (C-0005 section 2) and never from the device's
// installed memory.

#ifndef PANEPORT_HOST_GOVERNOR_PHYSICAL_MEMORY_H
#define PANEPORT_HOST_GOVERNOR_PHYSICAL_MEMORY_H

#include <stdint.h>

// The limit is rounded to the nearest multiple of this, so that the few MiB by which two
// readings of one limit differ do not change the reported value.
#define PP_PHYSICAL_MEMORY_STEP_BYTES (UINT64_C(256) * 1024U * 1024U)
// The part of the limit that is not reported: the safety margin of process_and_memory_model.md
// Q7, 300 to 500 MB, taken from its upper end.
#define PP_PHYSICAL_MEMORY_RESERVE_BYTES (UINT64_C(512) * 1024U * 1024U)
// The smallest value that is reported while the limit allows it.
#define PP_PHYSICAL_MEMORY_MINIMUM_BYTES (UINT64_C(1024) * 1024U * 1024U)

// Returns the size to report for a memory limit, in bytes: the limit rounded to the nearest step,
// less the reserve, at least the minimum, and never above the limit; 0 for a limit of 0, which
// means that no reading exists. Pure; any thread.
uint64_t pp_physical_memory_from_limit(uint64_t limit_bytes);

// Returns the part of the reported size that Windows reports as available, in bytes: the reported
// size less the app's footprint, so that what Windows sees in use is the footprint, and never more
// than the memory still available; 0 when the footprint fills the reported size, and when the
// reported size is 0. Pure; any thread.
uint64_t pp_physical_memory_available(uint64_t physical_memory_bytes, uint64_t footprint_bytes,
                                      uint64_t available_bytes);

#endif // PANEPORT_HOST_GOVERNOR_PHYSICAL_MEMORY_H
