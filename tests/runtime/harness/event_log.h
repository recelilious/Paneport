// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The events that one run of single mode gets from the host, in the order in which they arrive, and
// the judgment of what they say of the session's processes (S8.1.4). A program may start others,
// whose starts and ends the host reports with the process that started them (paneport/session.h).
// The functions take no lock and call nothing of the host, so that the unit tests can judge events
// that no host sent. The harness's child calls them with its own lock held, because the events
// arrive on the host's event thread while the main thread looks for them.

#ifndef PP_HARNESS_EVENT_LOG_H
#define PP_HARNESS_EVENT_LOG_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "case_file.h"
#include "paneport/host.h"

// How many events a log has room for beside the two of each child: those of the launched program
// and of the session, and those of the host's other groups.
#define PP_EVENT_LOG_SPARE 16U

typedef struct pp_event_log_t {
    pp_event_t *events;
    size_t room;
    size_t count;
    // Whether an event found no room.
    bool lost;
    // How many events had arrived when the last line of the program's output arrived.
    size_t count_at_last_line;
} pp_event_log_t;

// Makes an empty log with room for a session of this many children. Returns false when memory ran
// out.
bool pp_event_log_init(pp_event_log_t *log, unsigned children);

// Frees what pp_event_log_init took.
void pp_event_log_free(pp_event_log_t *log);

// Adds an event. One that finds no room sets lost instead.
void pp_event_log_add(pp_event_log_t *log, const pp_event_t *event);

// Notes that a line of the program's output arrived.
void pp_event_log_note_line(pp_event_log_t *log);

// Looks for the first event of the kind about the process, or about the session when process is 0.
bool pp_event_log_find(const pp_event_log_t *log, uint32_t kind, uint64_t process,
                       pp_event_t *found);

// Judges the events of a whole run of a case, whose launched program had this handle, 0 when none
// was launched. Of every session: a process starts at most once, ends at most once and never starts
// after its end; the launched program has no parent and is the title's, and every other process
// names a parent that had started before, and is the title's or a helper, the same at its start and
// at its end; the session ends at most once, after every event of a process, with every process
// that started ended, and leaves as many behind as the case says, none for a case that says
// nothing. Then as many children ended, reported their start and are helpers as the case expects,
// which may be a range, and none for a case that expects none; for a case whose children outlive
// the program, a child ended, and a line of the program's output arrived, after the program's own
// end; and for a case whose launch is refused, the program did not start. Returns false with the
// first thing that is wrong in reason. That the program and the session ended at all is for the
// caller to check.
bool pp_event_log_judge(const pp_event_log_t *log, uint64_t program, const pp_case_t *test,
                        char *reason, size_t reason_size);

#endif
