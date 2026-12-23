// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The processes of the launch's session (paneport/session.h), for session.c: one record for each,
// and the handles that name them. The table takes no lock: session.c keeps it under the session's
// mutex.
//
// Handles count up from 1 and are never given out twice, so an old one never names another
// process. The record of the launched program, which no other process started, stays for the rest
// of the app's life. That of another process stays until the table needs it: once every record was
// used, a new process takes that of the process whose process-exited event was posted first. The
// record of a process without that event is never taken, so a table full of them refuses.

#ifndef PANEPORT_HOST_PROCESS_TABLE_H
#define PANEPORT_HOST_PROCESS_TABLE_H

#include <stdbool.h>
#include <stdint.h>

// How many records the table has. The Wine fork runs at most 63 processes at a time
// (docs/design/pseudo-processes.md), so at least half of them can hold processes that ended.
#define PP_PROCESS_TABLE_SIZE 128U

// The record of one process, or one that was never used, whose handle is 0.
typedef struct pp_process_record_t {
    uint64_t handle;
    // The handle of the process that started this one, or 0 for the launched program.
    uint64_t parent;
    // What it is to the session, a PP_PROGRAM_ value.
    uint32_t role;
    // A PP_PROCESS_ value, and the exit code once it is PP_PROCESS_EXITED.
    uint32_t state;
    uint32_t exit_code;
    // Whether the runtime reported the process's start, and when, in milliseconds of the monotonic
    // clock.
    bool started;
    uint64_t started_at;
    // The place of the process-exited event among those of all processes, counted from 1, or 0
    // until it was posted.
    uint64_t exit_place;
    // Whether the runtime reported that it left the process behind.
    bool left_behind;
} pp_process_record_t;

// An empty table holds zeros.
typedef struct pp_process_table_t {
    pp_process_record_t records[PP_PROCESS_TABLE_SIZE];
    uint64_t last_handle;
    uint64_t exits_posted;
} pp_process_table_t;

// Adds a process that parent starts, or the launched program for 0, with its role, in the state
// PP_PROCESS_STARTING, and returns its record, or NULL when the process-exited event of every
// process in the table is still to come.
pp_process_record_t *pp_process_table_add(pp_process_table_t *table, uint64_t parent,
                                          uint32_t role);

// Returns the record of the process that the handle names, or NULL when the table has none.
pp_process_record_t *pp_process_table_find(pp_process_table_t *table, uint64_t handle);

// Notes that the process's process-exited event was posted, after which another process may take
// the record, except the launched program's.
void pp_process_table_note_exit_posted(pp_process_table_t *table, pp_process_record_t *record);

// Returns the process with the lowest handle above the given one whose process-exited event was not
// posted yet, or NULL.
pp_process_record_t *pp_process_table_next_open(pp_process_table_t *table, uint64_t handle);

// Returns whether a process that parent started has neither finished its start nor ended.
bool pp_process_table_has_starting(const pp_process_table_t *table, uint64_t parent);

#endif // PANEPORT_HOST_PROCESS_TABLE_H
