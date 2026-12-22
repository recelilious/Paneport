// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The exception ports that the ownership check compares (signal_ports.h). Test builds only.

#include "signal_ports.h"

#include <mach/mach.h>
#include <mach/mig_errors.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "error.h"

// The kinds of exception that CoreCLR takes through the task's or a thread's port (coreclr-
// signals.md section 5): bad access, arithmetic, bad instruction, emulation, breakpoint and
// software.
#define PP_PORT_KINDS                                                                              \
    (EXC_MASK_BAD_ACCESS | EXC_MASK_ARITHMETIC | EXC_MASK_BAD_INSTRUCTION | EXC_MASK_EMULATION |   \
     EXC_MASK_BREAKPOINT | EXC_MASK_SOFTWARE)

// What the system reports for a mask: the handlers that are set, each with the kinds it takes,
// its behavior and its thread state flavor. Each port in it holds one send right of this task.
typedef struct port_set_t {
    mach_msg_type_number_t count;
    exception_mask_t masks[EXC_TYPES_COUNT];
    mach_port_t ports[EXC_TYPES_COUNT];
    exception_behavior_t behaviors[EXC_TYPES_COUNT];
    thread_state_flavor_t flavors[EXC_TYPES_COUNT];
} port_set_t;

// What pp_init found: a process-wide singleton (C-0010 section 3), written by the thread that
// calls pp_init and pp_shutdown's failure path, and read by the check on any thread after
// pp_init returned. thread is that thread's port, which the record keeps a right to.
static struct {
    bool recorded;
    mach_port_t thread;
    port_set_t thread_ports;
    port_set_t task_ports;
} s_recorded;

// Drops the entries whose port is null. A mask set with no port is no handler, and a thread that
// never had a port reports none, while one that had its port set to null and back reports an entry
// with a null port (XNU allocates the thread's exception actions on the first set), so both read
// the same once the entries without a port are gone.
static void drop_null_ports(port_set_t *set) {
    mach_msg_type_number_t kept = 0U;
    for (mach_msg_type_number_t index = 0U; index < set->count && index < EXC_TYPES_COUNT;
         index++) {
        if (set->ports[index] == MACH_PORT_NULL) {
            continue;
        }
        set->masks[kept] = set->masks[index];
        set->ports[kept] = set->ports[index];
        set->behaviors[kept] = set->behaviors[index];
        set->flavors[kept] = set->flavors[index];
        kept++;
    }
    set->count = kept;
}

static kern_return_t read_thread_ports(mach_port_t thread, port_set_t *set) {
    set->count = EXC_TYPES_COUNT;
    const kern_return_t result =
        thread_get_exception_ports(thread, EXC_MASK_BAD_ACCESS, set->masks, &set->count, set->ports,
                                   set->behaviors, set->flavors);
    if (result == KERN_SUCCESS) {
        drop_null_ports(set);
    }
    return result;
}

static kern_return_t read_task_ports(port_set_t *set) {
    set->count = EXC_TYPES_COUNT;
    const kern_return_t result =
        task_get_exception_ports(mach_task_self(), PP_PORT_KINDS, set->masks, &set->count,
                                 set->ports, set->behaviors, set->flavors);
    if (result == KERN_SUCCESS) {
        drop_null_ports(set);
    }
    return result;
}

// Gives back the rights that a read brought.
static void release_set(port_set_t *set) {
    for (mach_msg_type_number_t index = 0U; index < set->count && index < EXC_TYPES_COUNT;
         index++) {
        if (MACH_PORT_VALID(set->ports[index])) {
            (void)mach_port_deallocate(mach_task_self(), set->ports[index]);
        }
        set->ports[index] = MACH_PORT_NULL;
    }
    set->count = 0U;
}

static bool same_set(const port_set_t *first, const port_set_t *second) {
    if (first->count != second->count || first->count > EXC_TYPES_COUNT) {
        return false;
    }
    for (mach_msg_type_number_t index = 0U; index < first->count; index++) {
        if (first->masks[index] != second->masks[index] ||
            first->ports[index] != second->ports[index] ||
            first->behaviors[index] != second->behaviors[index] ||
            first->flavors[index] != second->flavors[index]) {
            return false;
        }
    }
    return true;
}

// Whether a failed read says that the thread has ended, which leaves nothing to compare.
// pthread_join can return before the kernel has ended the thread, so a read after the join can
// meet each step of the thread's end (docs/design/signals.md section 8): a thread that is no
// longer active or is terminated, a port that no longer leads to the thread, the port's death
// while the request was on its way, which MIG's stub reports as MIG_SERVER_DIED, and a dead name
// once the kernel has destroyed the port. KERN_FAILURE is what the read of exception ports
// reports for a thread that is no longer active. The list is shorter than thread_ended's in
// thread_control.c on purpose: the record holds a send right of its own to the thread's port,
// which the host gives back only in pp_signal_ports_forget, so the name stays a send right or
// becomes a dead name and can never be an invalid name or right. KERN_INVALID_NAME,
// KERN_INVALID_RIGHT and MACH_SEND_INVALID_RIGHT would mean that the host lost that right,
// which the check reports as a port that could not be read instead of hiding it.
static bool thread_has_ended(kern_return_t result) {
    switch (result) {
    case KERN_INVALID_ARGUMENT:
    case KERN_TERMINATED:
    case KERN_FAILURE:
    case MIG_SERVER_DIED:
    case MACH_SEND_INVALID_DEST:
        return true;
    default:
        return false;
    }
}

pp_status_t pp_signal_ports_record(void) {
    s_recorded.thread = mach_thread_self();
    kern_return_t result = read_thread_ports(s_recorded.thread, &s_recorded.thread_ports);
    if (result == KERN_SUCCESS) {
        result = read_task_ports(&s_recorded.task_ports);
        if (result != KERN_SUCCESS) {
            release_set(&s_recorded.thread_ports);
        }
    }
    if (result != KERN_SUCCESS) {
        (void)mach_port_deallocate(mach_task_self(), s_recorded.thread);
        s_recorded.thread = MACH_PORT_NULL;
        return pp_error_set(PP_E_SYSTEM, "The exception ports could not be read (Mach error %d).",
                            (int)result);
    }
    s_recorded.recorded = true;
    return PP_OK;
}

void pp_signal_ports_forget(void) {
    if (!s_recorded.recorded) {
        return;
    }
    release_set(&s_recorded.thread_ports);
    release_set(&s_recorded.task_ports);
    (void)mach_port_deallocate(mach_task_self(), s_recorded.thread);
    s_recorded.thread = MACH_PORT_NULL;
    s_recorded.recorded = false;
}

int pp_signal_ports_compare(int32_t *mach_result) {
    *mach_result = KERN_SUCCESS;
    if (!s_recorded.recorded) {
        return PP_PORTS_SAME;
    }
    port_set_t current = {.count = 0U};
    kern_return_t result = read_thread_ports(s_recorded.thread, &current);
    if (result == KERN_SUCCESS) {
        const bool same = same_set(&current, &s_recorded.thread_ports);
        release_set(&current);
        if (!same) {
            return PP_PORTS_THREAD_CHANGED;
        }
    } else if (!thread_has_ended(result)) {
        *mach_result = (int32_t)result;
        return PP_PORTS_THREAD_UNREADABLE;
    }
    result = read_task_ports(&current);
    if (result != KERN_SUCCESS) {
        *mach_result = (int32_t)result;
        return PP_PORTS_TASK_UNREADABLE;
    }
    const bool same = same_set(&current, &s_recorded.task_ports);
    release_set(&current);
    if (same) {
        return PP_PORTS_SAME;
    }
    return PP_PORTS_TASK_CHANGED;
}

uint32_t pp_signal_ports_swap_thread(uint32_t thread) {
    const mach_port_t previous = s_recorded.thread;
    s_recorded.thread = (mach_port_t)thread;
    return (uint32_t)previous;
}

bool pp_signal_ports_thread_has_bad_access(void) {
    if (!s_recorded.recorded) {
        return false;
    }
    for (mach_msg_type_number_t index = 0U;
         index < s_recorded.thread_ports.count && index < EXC_TYPES_COUNT; index++) {
        if (MACH_PORT_VALID(s_recorded.thread_ports.ports[index])) {
            return true;
        }
    }
    return false;
}
