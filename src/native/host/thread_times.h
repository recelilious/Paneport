// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The part of pp_threads_read_times (paneport/threads.h) that needs no system call: which group a
// thread belongs to, and the walk over a source of threads that fills the caller's array.
// thread_times_darwin.c is the source of the process's own threads; a test plants another.

#ifndef PANEPORT_HOST_THREAD_TIMES_H
#define PANEPORT_HOST_THREAD_TIMES_H

#include <stdbool.h>
#include <stdint.h>

#include "paneport/threads.h"

// The bytes of a thread's name with its NUL, as many as the system keeps.
#define PP_THREAD_NAME_SIZE 64U

// The base priority of a thread of the class user-initiated; a thread of user-interactive has 46
// or 47 (docs/design/native-host.md section 13). A guest thread above it has the highest class.
#define PP_THREAD_PRIORITY_USER_INITIATED 37

// What the group of a thread is decided by, with its identifier and its processor time.
typedef struct pp_thread_facts_t {
    uint64_t thread;
    uint64_t cpu_ns;
    int32_t base_priority;
    bool is_main;
    bool is_marked; // As a guest or translator thread (signals/signals.h).
    char name[PP_THREAD_NAME_SIZE];
} pp_thread_facts_t;

// Where the walk gets the threads from.
typedef struct pp_thread_source_t {
    void *context;
    // Lists the threads and sets *count. Returns false when the system does not list them.
    bool (*open)(void *context, uint32_t *count);
    // Fills facts, which arrives zeroed, for the thread at index. Returns false when the thread
    // cannot be read, as one that has ended since the listing.
    bool (*read)(void *context, uint32_t index, pp_thread_facts_t *facts);
    // Releases the listing. Called once after every open that returned true.
    void (*close)(void *context);
} pp_thread_source_t;

// Returns the PP_THREAD_GROUP_ value of a thread.
uint32_t pp_thread_group_of(const pp_thread_facts_t *facts);

// pp_threads_read_times over a source, with its arguments, results and error messages.
pp_status_t pp_thread_times_read(const pp_thread_source_t *source, pp_thread_time_t *threads,
                                 uint32_t capacity, uint32_t *count);

#endif // PANEPORT_HOST_THREAD_TIMES_H
