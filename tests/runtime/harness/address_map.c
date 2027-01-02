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
    if (strcmp(name, "phone") == 0) {
        *kind = PP_ADDRESS_MAP_PHONE;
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

// Finds where the task's map ends, which must be above limit.
static bool map_end(uint64_t limit, vm_address_t *end, char *error, size_t error_size) {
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
    *end = (vm_address_t)task.max_address;
    return true;
}

// Maps size bytes at address, with no access and none to gain, where nothing is mapped.
static kern_return_t map_inaccessible(vm_address_t address, vm_size_t size) {
    return vm_map(mach_task_self(), &address, size, 0U, VM_FLAGS_FIXED, MEMORY_OBJECT_NULL, 0U,
                  FALSE, VM_PROT_NONE, VM_PROT_NONE, VM_INHERIT_NONE);
}

bool pp_address_map_take_image_base(bool *was_taken, char *error, size_t error_size) {
    const kern_return_t result =
        map_inaccessible((vm_address_t)PP_ADDRESS_MAP_IMAGE_BASE, vm_page_size);
    *was_taken = result == KERN_NO_SPACE;
    if (result != KERN_SUCCESS && !*was_taken) {
        (void)snprintf(error, error_size, "the page at %llx could not be mapped (%d)",
                       (unsigned long long)PP_ADDRESS_MAP_IMAGE_BASE, (int)result);
        return false;
    }
    return true;
}

bool pp_address_map_take_windows(uint64_t *pages, char *error, size_t error_size) {
    vm_address_t end = 0U;
    if (!map_end(PP_ADDRESS_MAP_WINDOW_SIZE, &end, error, error_size)) {
        return false;
    }
    vm_address_t window = (vm_address_t)PP_ADDRESS_MAP_WINDOW_SIZE;
    vm_address_t address = window;
    while (address < end) {
        vm_address_t region = 0U;
        vm_size_t size = 0U;
        next_region(address, end, &region, &size);
        if (region > address) {
            const kern_return_t result = map_inaccessible(address, vm_page_size);
            // The map does not reach to the page: macOS moves the map's start up with the
            // executable, which leaves the first pages above 4 GiB out. Nobody can map them, so no
            // program can have this window either.
            const bool outside = result == KERN_INVALID_ADDRESS;
            if (result != KERN_SUCCESS && !outside) {
                (void)snprintf(error, error_size, "the free page at %llx could not be mapped (%d)",
                               (unsigned long long)address, (int)result);
                return false;
            }
            if (!outside) {
                (*pages)++;
            }
            // One page is enough for this window.
            window += (vm_address_t)PP_ADDRESS_MAP_WINDOW_SIZE;
            address = window;
        } else {
            address = region + size;
            while (address >= window + (vm_address_t)PP_ADDRESS_MAP_WINDOW_SIZE) {
                window += (vm_address_t)PP_ADDRESS_MAP_WINDOW_SIZE;
            }
        }
    }
    return true;
}

bool pp_address_map_block(uint64_t limit, uint64_t *blocked, char *error, size_t error_size) {
    vm_address_t end = 0U;
    if (!map_end(limit, &end, error, error_size)) {
        return false;
    }
    vm_address_t address = (vm_address_t)limit;
    while (address < end) {
        vm_address_t region = 0U;
        vm_size_t size = 0U;
        next_region(address, end, &region, &size);
        if (region > address) {
            const kern_return_t result = map_inaccessible(address, (vm_size_t)(region - address));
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
