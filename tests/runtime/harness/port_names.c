// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "port_names.h"

#include <stddef.h>

#include <mach/mach.h>

bool pp_port_names_count(uint32_t *names, uint32_t *dead_names) {
    mach_port_name_array_t name_array = NULL;
    mach_port_type_array_t type_array = NULL;
    mach_msg_type_number_t name_count = 0;
    mach_msg_type_number_t type_count = 0;
    if (mach_port_names(mach_task_self(), &name_array, &name_count, &type_array, &type_count) !=
        KERN_SUCCESS) {
        return false;
    }
    uint32_t dead = 0U;
    for (mach_msg_type_number_t index = 0; index < type_count; index++) {
        if ((type_array[index] & MACH_PORT_TYPE_DEAD_NAME) != 0U) {
            dead++;
        }
    }
    // The kernel hands both arrays over as memory of the caller's; their sizes are in bytes.
    (void)vm_deallocate(mach_task_self(), (vm_address_t)name_array,
                        (vm_size_t)name_count * sizeof *name_array);
    (void)vm_deallocate(mach_task_self(), (vm_address_t)type_array,
                        (vm_size_t)type_count * sizeof *type_array);
    *names = (uint32_t)name_count;
    *dead_names = dead;
    return true;
}
