// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "address_map.h"

#include <stdio.h>
#include <string.h>

#include <mach/mach.h>
#include <mach/vm_map.h>

bool pp_address_map_kind(const char *name, pp_address_map_kind_t *kind) {
    if (name == NULL) {
        *kind = PP_ADDRESS_MAP_FULL;
        return true;
    }
    if (strcmp(name, "small") == 0) {
        *kind = PP_ADDRESS_MAP_SMALL;
        return true;
    }
    if (strcmp(name, "small-unbounded") == 0) {
        *kind = PP_ADDRESS_MAP_SMALL_UNBOUNDED;
        return true;
    }
    return false;
}

// Finds the start of the mapped region at or above address, and its size; a region that starts
// at end or above, or none at all, counts as one of no size at end.
static void next_region(vm_address_t address, vm_address_t end, vm_address_t *start,
                        vm_size_t *size) {
    vm_region_basic_info_data_64_t info;
    mach_msg_type_number_t count = VM_REGION_BASIC_INFO_COUNT_64;
    mach_port_t object = MACH_PORT_NULL;
    *start = address;
    *size = 0U;
    const kern_return_t result =
        vm_region_64(mach_task_self(), start, size, VM_REGION_BASIC_INFO_64,
                     (vm_region_info_t)&info, &count, &object);
    if (result != KERN_SUCCESS || *start >= end) {
        *start = end;
        *size = 0U;
    }
}

bool pp_address_map_block(uint64_t limit, uint64_t *blocked, char *error, size_t error_size) {
    task_vm_info_data_t task;
    mach_msg_type_number_t task_count = TASK_VM_INFO_COUNT;
    memset(&task, 0, sizeof task);
    if (task_info(mach_task_self(), TASK_VM_INFO, (task_info_t)&task, &task_count) !=
            KERN_SUCCESS ||
        task.max_address <= limit) {
        (void)snprintf(error, error_size,
                       "the system does not say where the address space ends above %llx",
                       (unsigned long long)limit);
        return false;
    }
    const vm_address_t end = (vm_address_t)task.max_address;
    vm_address_t address = (vm_address_t)limit;
    while (address < end) {
        vm_address_t region = 0U;
        vm_size_t size = 0U;
        next_region(address, end, &region, &size);
        if (region > address) {
            // A fixed mapping that replaces nothing, with no access and none to gain.
            vm_address_t hole = address;
            const kern_return_t result =
                vm_map(mach_task_self(), &hole, (vm_size_t)(region - address), 0U, VM_FLAGS_FIXED,
                       MEMORY_OBJECT_NULL, 0U, FALSE, VM_PROT_NONE, VM_PROT_NONE, VM_INHERIT_NONE);
            if (result != KERN_SUCCESS) {
                (void)snprintf(error, error_size,
                               "the free range %llx-%llx could not be mapped inaccessible (%d)",
                               (unsigned long long)address, (unsigned long long)region,
                               (int)result);
                return false;
            }
            *blocked += (uint64_t)(region - address);
        }
        address = region + size;
    }
    return true;
}
