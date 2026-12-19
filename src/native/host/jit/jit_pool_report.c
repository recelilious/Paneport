// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "jit/jit_pool_report.h"

#include <stdint.h>

#include "fault_report.h"
#include "fault_text.h"
#include "jit/jit_machine.h"
#include "jit/jit_map.h"
#include "jit/jit_provider.h"
#include "log.h"
#include "paneport/host.h"

void pp_jit_pool_report(void) {
    pp_jit_pool_region_t regions[PP_JIT_REGISTRY_REGIONS];
    uint32_t count = 0U;
    pp_jit_pool_copy(regions, PP_JIT_REGISTRY_REGIONS, &count);
    for (uint32_t index = 0U; index < count && index < PP_JIT_REGISTRY_REGIONS; index++) {
        const pp_fault_pool_region_t pool = {
            .index = index,
            .images = regions[index].view_max_kept,
            .execute_base = regions[index].exec_address,
            .write_base = regions[index].write_address,
            .size = regions[index].size,
        };
        char text[PP_FAULT_LINE_SIZE];
        pp_fault_format_pool_region(text, sizeof text, &pool);
        (void)pp_log(PP_LOG_INFO, "%s", text);
        (void)pp_fault_report_note_pool_region(&pool);
    }
}
