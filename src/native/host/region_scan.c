// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "region_scan.h"

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include <mach/mach.h>
#include <mach/vm_map.h>

// The scan hands the system's protection bits on as they are.
_Static_assert((unsigned)VM_PROT_READ == PP_TEST_REGION_READ, "VM_PROT_READ");
_Static_assert((unsigned)VM_PROT_WRITE == PP_TEST_REGION_WRITE, "VM_PROT_WRITE");
_Static_assert((unsigned)VM_PROT_EXECUTE == PP_TEST_REGION_EXECUTE, "VM_PROT_EXECUTE");

// How deep the walk follows the maps that the system shares between processes, as the address
// map walk does: the recursion enters a submap only while the depth allows it.
#define PP_REGION_SCAN_DEPTH 16U

#define PP_REGION_WRITE_EXECUTE (PP_TEST_REGION_WRITE | PP_TEST_REGION_EXECUTE)

void pp_region_scan_add(pp_test_region_scan_t *scan, pp_test_region_range_t *ranges,
                        uint32_t capacity, uint64_t start, uint64_t size, int protection,
                        int max_protection) {
    scan->regions++;
    if (((unsigned)max_protection & PP_REGION_WRITE_EXECUTE) == PP_REGION_WRITE_EXECUTE) {
        scan->max_both_regions++;
        scan->max_both_bytes += size;
    }
    if (((unsigned)protection & PP_REGION_WRITE_EXECUTE) != PP_REGION_WRITE_EXECUTE) {
        return;
    }
    // The count goes on past the capacity: the caller learns how many findings it did not see.
    if (ranges != NULL && scan->kept < capacity) {
        pp_test_region_range_t *range = &ranges[scan->kept];
        range->struct_size = (uint32_t)sizeof *range;
        range->protection = (uint32_t)protection & (PP_TEST_REGION_READ | PP_REGION_WRITE_EXECUTE);
        range->max_protection =
            (uint32_t)max_protection & (PP_TEST_REGION_READ | PP_REGION_WRITE_EXECUTE);
        range->reserved = 0U;
        range->start = start;
        range->size = size;
        scan->kept++;
    }
    scan->findings++;
}

bool pp_region_scan_walk(pp_test_region_scan_t *scan, pp_test_region_range_t *ranges,
                         uint32_t capacity) {
    scan->kept = 0U;
    scan->regions = 0U;
    scan->findings = 0U;
    scan->max_both_regions = 0U;
    scan->max_both_bytes = 0U;
    // Another thread maps and unmaps while this one walks. Each call asks for the first region
    // at or above the address, and the address only grows, so the walk ends however the map
    // changes; a region that appears or goes during it is counted or missed as of the instant of
    // the call that saw it. Nothing is allocated, logged or locked: the locals are the whole
    // state.
    vm_address_t address = 0U;
    for (;;) {
        vm_size_t size = 0U;
        natural_t depth = PP_REGION_SCAN_DEPTH;
        struct vm_region_submap_info_64 info;
        mach_msg_type_number_t count = VM_REGION_SUBMAP_INFO_COUNT_64;
        const kern_return_t result = vm_region_recurse_64(mach_task_self(), &address, &size, &depth,
                                                          (vm_region_recurse_info_t)&info, &count);
        if (result != KERN_SUCCESS) {
            // The walk is over when no region lies at or above the address.
            return result == KERN_INVALID_ADDRESS;
        }
        pp_region_scan_add(scan, ranges, capacity, (uint64_t)address, (uint64_t)size,
                           (int)info.protection, (int)info.max_protection);
        const vm_address_t next = address + size;
        if (next <= address) {
            // The region ends at the top of the address space, which is the end of the walk; a
            // region without a size would never let the walk advance.
            return size != 0U;
        }
        address = next;
    }
}
