// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "physical_memory.h"

uint64_t pp_physical_memory_from_limit(uint64_t limit_bytes) {
    const uint64_t half = PP_PHYSICAL_MEMORY_STEP_BYTES / 2U;
    const uint64_t shifted = limit_bytes > UINT64_MAX - half ? UINT64_MAX : limit_bytes + half;
    const uint64_t rounded = shifted - (shifted % PP_PHYSICAL_MEMORY_STEP_BYTES);

    uint64_t reported = PP_PHYSICAL_MEMORY_MINIMUM_BYTES;
    if (rounded > PP_PHYSICAL_MEMORY_MINIMUM_BYTES + PP_PHYSICAL_MEMORY_RESERVE_BYTES) {
        reported = rounded - PP_PHYSICAL_MEMORY_RESERVE_BYTES;
    }
    return reported < limit_bytes ? reported : limit_bytes;
}

uint64_t pp_physical_memory_available(uint64_t physical_memory_bytes, uint64_t footprint_bytes,
                                      uint64_t available_bytes) {
    if (physical_memory_bytes <= footprint_bytes) {
        return 0U;
    }
    const uint64_t rest = physical_memory_bytes - footprint_bytes;
    return rest < available_bytes ? rest : available_bytes;
}
