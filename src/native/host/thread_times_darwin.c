// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The threads of this process as the Mach calls list them, and the export of paneport/threads.h
// over them (thread_times.h).

#include <mach/mach.h>
#include <pthread.h>
#include <stdbool.h>
#include <stdint.h>
#include <string.h>

#include "signals/signals.h"
#include "thread_times.h"

// One listing of the task's threads. It holds a send right of each thread's port, and the array
// that names them, until it is closed.
typedef struct task_listing_t {
    thread_act_array_t ports;
    mach_msg_type_number_t count;
    uint64_t main_thread; // The identifier of the main thread.
} task_listing_t;

static bool read_identifier(thread_act_t port, uint64_t *identifier) {
    thread_identifier_info_data_t info;
    mach_msg_type_number_t count = THREAD_IDENTIFIER_INFO_COUNT;
    if (thread_info(port, THREAD_IDENTIFIER_INFO, (thread_info_t)&info, &count) != KERN_SUCCESS ||
        count < THREAD_IDENTIFIER_INFO_COUNT) {
        return false;
    }
    *identifier = info.thread_id;
    return true;
}

// The system's public calls say only of the calling thread whether it is the main one
// (pthread_main_np). Identifiers are given in rising order and never again, and the main thread
// is the process's first, so while it runs it is the thread with the smallest one.
static uint64_t smallest_identifier(const task_listing_t *listing) {
    uint64_t smallest = UINT64_MAX;
    for (mach_msg_type_number_t index = 0U; index < listing->count; index++) {
        uint64_t identifier = 0U;
        if (read_identifier(listing->ports[index], &identifier) && identifier < smallest) {
            smallest = identifier;
        }
    }
    return smallest;
}

static bool open_listing(void *context, uint32_t *count) {
    task_listing_t *listing = context;
    if (task_threads(mach_task_self(), &listing->ports, &listing->count) != KERN_SUCCESS) {
        return false;
    }
    listing->main_thread = smallest_identifier(listing);
    *count = listing->count;
    return true;
}

static bool read_listed_thread(void *context, uint32_t index, pp_thread_facts_t *facts) {
    const task_listing_t *listing = context;
    const thread_act_t port = listing->ports[index];
    thread_extended_info_data_t info;
    mach_msg_type_number_t count = THREAD_EXTENDED_INFO_COUNT;
    if (!read_identifier(port, &facts->thread) ||
        thread_info(port, THREAD_EXTENDED_INFO, (thread_info_t)&info, &count) != KERN_SUCCESS ||
        count < THREAD_EXTENDED_INFO_COUNT) {
        return false;
    }
    facts->cpu_ns = info.pth_user_time + info.pth_system_time;
    facts->base_priority = info.pth_priority;
    facts->is_main = facts->thread == listing->main_thread;
    // A thread that no pthread_t stands for has no mark.
    const pthread_t thread = pthread_from_mach_thread_np(port);
    if (thread != NULL) {
        facts->is_marked = pp_signals_is_marked((uintptr_t)thread);
    }
    // The facts arrive zeroed, so the last byte stays the name's end.
    _Static_assert(sizeof info.pth_name <= PP_THREAD_NAME_SIZE, "a whole name fits");
    memcpy(facts->name, info.pth_name, sizeof info.pth_name);
    facts->name[sizeof facts->name - 1U] = '\0';
    return true;
}

// Gives back one send right of every listed port, also of a thread that has ended since, whose
// right names a dead port now, and then the array.
static void close_listing(void *context) {
    task_listing_t *listing = context;
    for (mach_msg_type_number_t index = 0U; index < listing->count; index++) {
        (void)mach_port_deallocate(mach_task_self(), listing->ports[index]);
    }
    (void)vm_deallocate(mach_task_self(), (vm_address_t)listing->ports,
                        listing->count * sizeof(thread_act_t));
}

PP_EXPORT pp_status_t pp_threads_read_times(pp_thread_time_t *threads, uint32_t capacity,
                                            uint32_t *count) {
    task_listing_t listing = {0};
    const pp_thread_source_t source = {
        .context = &listing,
        .open = open_listing,
        .read = read_listed_thread,
        .close = close_listing,
    };
    return pp_thread_times_read(&source, threads, capacity, count);
}
