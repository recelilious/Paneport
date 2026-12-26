// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

/**
 * @file
 * The thread group of the host interface: how much processor time each thread of the process has
 * used, with the group that the thread belongs to. Version 1.24 of the interface added it.
 *
 * The host keeps nothing between two calls, so a reader works out what a thread used between two
 * readings itself. A thread that ends between two readings takes what it used since the last one
 * with it. A program's own names of its threads never cross the interface. The one name that does
 * is that of a guest or translator thread whose name is on the host's fixed list of the names that
 * the threads of Wine, of the libraries bundled with it and of DXMT give themselves, since version
 * 1.26. A reading asks the system about every thread, so it is meant to be made every couple of
 * seconds, not every frame.
 */

#ifndef PP_THREADS_H
#define PP_THREADS_H

#include <stdint.h>

#include "paneport/common.h"

PP_EXTERN_C_BEGIN

/** The groups of threads. docs/design/native-host.md section 13 says how a thread gets one. */
enum {
    /** No group knows the thread: threads of .NET, of Metal and of libdispatch, for example. */
    PP_THREAD_GROUP_OTHER = 0,
    /** The wineserver's thread. */
    PP_THREAD_GROUP_WINESERVER = 1,
    /** DXMT's thread that encodes the frames. */
    PP_THREAD_GROUP_DXMT_ENCODE = 2,
    /** DXMT's thread that finishes the frames. */
    PP_THREAD_GROUP_DXMT_FINISH = 3,
    /** Another guest thread of the highest class of service. */
    PP_THREAD_GROUP_GUEST_HIGHEST = 4,
    /** Every other guest thread. */
    PP_THREAD_GROUP_GUEST = 5,
    /** The process's main thread. */
    PP_THREAD_GROUP_MAIN = 6,
    /** A thread that the host itself started, except the wineserver's. */
    PP_THREAD_GROUP_HOST = 7,
};

/** The bytes of pp_thread_time_t.name, its NUL included. */
#define PP_THREAD_TIME_NAME_SIZE 40U

/** One thread's processor time. */
typedef struct pp_thread_time_t {
    /** sizeof(pp_thread_time_t) as the caller knows it. Set by the caller in the first entry. */
    uint32_t struct_size;
    /** One of the PP_THREAD_GROUP_ values. */
    uint32_t group;
    /**
     * The system's identifier of the thread, which tells the threads of this process apart as
     * long as it runs and is never reused.
     */
    uint64_t thread;
    /** The user and system time of the thread since it started, in nanoseconds. */
    uint64_t cpu_ns;
    /**
     * The name of a guest or translator thread when it is on the host's fixed list, else empty;
     * NUL-terminated. Version 1.26 added it.
     */
    char name[PP_THREAD_TIME_NAME_SIZE];
} pp_thread_time_t;

/**
 * Reads the processor time of each thread of the process. Version 1.24 added it.
 *
 * Thread rule: [any]. It does not need pp_init(). Memory: the caller owns the array.
 *
 * @param threads An array of capacity entries, whose first has struct_size set to the size of one
 *                entry, at least 4; may be NULL when capacity is 0. The host writes the threads
 *                that fit, in no order that a caller may rely on, and in each entry only the
 *                members that lie entirely inside that size.
 * @param capacity How many entries the array holds.
 * @param count Receives how many threads were read, which may exceed capacity.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for a NULL count, a NULL array with a capacity above 0, or
 *         a struct_size below 4; PP_E_SYSTEM when the system does not list the threads.
 */
PP_EXPORT pp_status_t pp_threads_read_times(pp_thread_time_t *threads, uint32_t capacity,
                                            uint32_t *count);

PP_EXTERN_C_END

#endif /* PP_THREADS_H */
