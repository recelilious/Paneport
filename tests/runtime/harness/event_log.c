// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "event_log.h"

#include "paneport/session.h"

#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

// What a judgment works with.
typedef struct judge_t {
    const pp_event_log_t *log;
    const pp_case_t *test;
    uint64_t program;
    char *reason;
    size_t reason_size;
} judge_t;

bool pp_event_log_init(pp_event_log_t *log, unsigned children) {
    memset(log, 0, sizeof *log);
    log->room = PP_EVENT_LOG_SPARE + ((size_t)children * 2U);
    log->events = calloc(log->room, sizeof *log->events);
    return log->events != NULL;
}

void pp_event_log_free(pp_event_log_t *log) {
    free(log->events);
    memset(log, 0, sizeof *log);
}

void pp_event_log_add(pp_event_log_t *log, const pp_event_t *event) {
    if (log->count == log->room) {
        log->lost = true;
        return;
    }
    log->events[log->count] = *event;
    log->count++;
}

void pp_event_log_note_line(pp_event_log_t *log) { log->count_at_last_line = log->count; }

// Where the first event of the kind about the process is among the first count events, or count.
static size_t find_index(const pp_event_log_t *log, size_t count, uint32_t kind, uint64_t process) {
    for (size_t index = 0U; index < count; index++) {
        if (log->events[index].kind == kind && log->events[index].handle == process) {
            return index;
        }
    }
    return count;
}

bool pp_event_log_find(const pp_event_log_t *log, uint32_t kind, uint64_t process,
                       pp_event_t *found) {
    const size_t index = find_index(log, log->count, kind, process);
    if (index == log->count) {
        return false;
    }
    *found = log->events[index];
    return true;
}

static bool refuse(const judge_t *judge, const char *format, ...)
    __attribute__((format(printf, 2, 3)));

// Writes why the events are wrong, and returns false for the check that found it.
static bool refuse(const judge_t *judge, const char *format, ...) {
    va_list list;
    va_start(list, format);
    (void)vsnprintf(judge->reason, judge->reason_size, format, list);
    va_end(list);
    return false;
}

// Whether an event of the kind about the process came before the one at index.
static bool came_before(const judge_t *judge, size_t index, uint32_t kind, uint64_t process) {
    return find_index(judge->log, index, kind, process) < index;
}

// Checks the parent that the event at index names. name is the event's, for the reason.
static bool check_parent(const judge_t *judge, size_t index, const char *name) {
    const pp_event_t *event = &judge->log->events[index];
    const unsigned long long process = (unsigned long long)event->handle;
    const unsigned long long parent = (unsigned long long)event->parent;
    if (event->handle == judge->program) {
        if (event->parent != 0U) {
            return refuse(judge, "the %s event of the launched program names the parent %llu", name,
                          parent);
        }
        return true;
    }
    if (event->parent == 0U) {
        return refuse(judge, "the %s event of process %llu names no parent", name, process);
    }
    if (!came_before(judge, index, PP_EVENT_PROCESS_STARTED, event->parent)) {
        return refuse(judge,
                      "the %s event of process %llu names the parent %llu, which had not started",
                      name, process, parent);
    }
    return true;
}

// Checks what the event at index says that its process is to the session: the harness launches the
// title's program, or the Dock host in a case with dock_host, and the program starts others and
// helpers. name is the event's, for the reason.
static bool check_role(const judge_t *judge, size_t index, const char *name) {
    const pp_event_t *event = &judge->log->events[index];
    if (event->handle == judge->program) {
        const uint32_t launched = judge->test->dock_host ? PP_PROGRAM_DOCK_HOST : PP_PROGRAM_TITLE;
        if (event->role == launched) {
            return true;
        }
    } else if (event->role == PP_PROGRAM_TITLE || event->role == PP_PROGRAM_HELPER) {
        return true;
    }
    return refuse(judge, "the %s event of process %llu names the role %u", name,
                  (unsigned long long)event->handle, (unsigned)event->role);
}

static bool check_started(const judge_t *judge, size_t index) {
    const uint64_t process = judge->log->events[index].handle;
    if (came_before(judge, index, PP_EVENT_PROCESS_STARTED, process)) {
        return refuse(judge, "process %llu started twice", (unsigned long long)process);
    }
    if (came_before(judge, index, PP_EVENT_PROCESS_EXITED, process)) {
        return refuse(judge, "process %llu started after its end", (unsigned long long)process);
    }
    if (!check_parent(judge, index, "process-started")) {
        return false;
    }
    return check_role(judge, index, "process-started");
}

// Checks the event of a process's end against that of its start.
static bool check_same_process(const judge_t *judge, const pp_event_t *start,
                               const pp_event_t *end) {
    const unsigned long long process = (unsigned long long)end->handle;
    if (start->parent != end->parent) {
        return refuse(judge, "process %llu names the parent %llu at its start and %llu at its end",
                      process, (unsigned long long)start->parent, (unsigned long long)end->parent);
    }
    if (start->role != end->role) {
        return refuse(judge, "process %llu names the role %u at its start and %u at its end",
                      process, (unsigned)start->role, (unsigned)end->role);
    }
    return true;
}

static bool check_ended(const judge_t *judge, size_t index) {
    const pp_event_t *event = &judge->log->events[index];
    if (came_before(judge, index, PP_EVENT_PROCESS_EXITED, event->handle)) {
        return refuse(judge, "process %llu ended twice", (unsigned long long)event->handle);
    }
    const size_t start = find_index(judge->log, index, PP_EVENT_PROCESS_STARTED, event->handle);
    if (start < index && !check_same_process(judge, &judge->log->events[start], event)) {
        return false;
    }
    if (!check_parent(judge, index, "process-exited")) {
        return false;
    }
    return check_role(judge, index, "process-exited");
}

// Checks the session-ended event at index against every other event of the run.
static bool check_session_end(const judge_t *judge, size_t index) {
    const pp_event_log_t *log = judge->log;
    if (came_before(judge, index, PP_EVENT_SESSION_ENDED, 0U)) {
        return refuse(judge, "the session ended twice");
    }
    const unsigned left_behind = (unsigned)log->events[index].left_behind;
    if (left_behind != judge->test->left_behind) {
        return refuse(judge, "the session left %u processes behind, and the case expects %u",
                      left_behind, judge->test->left_behind);
    }
    for (size_t other = 0U; other < log->count; other++) {
        const pp_event_t *event = &log->events[other];
        const unsigned long long process = (unsigned long long)event->handle;
        if (event->kind != PP_EVENT_PROCESS_STARTED && event->kind != PP_EVENT_PROCESS_EXITED) {
            continue;
        }
        if (other > index) {
            return refuse(judge, "an event of process %llu arrived after the session's end",
                          process);
        }
        if (!came_before(judge, index, PP_EVENT_PROCESS_EXITED, event->handle)) {
            return refuse(judge, "the session ended without the end of process %llu", process);
        }
    }
    return true;
}

// How many processes besides the launched program have an event of the kind, with the role.
static unsigned count_children(const judge_t *judge, uint32_t kind, uint32_t role) {
    unsigned count = 0U;
    for (size_t index = 0U; index < judge->log->count; index++) {
        const pp_event_t *event = &judge->log->events[index];
        if (event->kind == kind && event->role == role && event->handle != judge->program) {
            count++;
        }
    }
    return count;
}

// Checks how many children ended and how many reported their start against numbers of which the
// case says the least and the most.
static bool check_range(const judge_t *judge, const pp_case_children_t *expected, unsigned ended,
                        unsigned started) {
    if (ended < expected->ended || ended > expected->ended_max) {
        return refuse(judge, "%u children ended, and the case expects %u to %u", ended,
                      expected->ended, expected->ended_max);
    }
    if (expected->has_started && started < expected->started) {
        return refuse(judge, "%u children reported their start, and the case expects %u or more",
                      started, expected->started);
    }
    return true;
}

// The same against the numbers of any case, which are exact unless it says the most.
static bool check_numbers(const judge_t *judge, const pp_case_children_t *expected, unsigned ended,
                          unsigned started) {
    if (expected->ended_max != 0U) {
        return check_range(judge, expected, ended, started);
    }
    if (ended != expected->ended) {
        return refuse(judge, "%u children ended, and the case expects %u", ended, expected->ended);
    }
    if (expected->has_started && started != expected->started) {
        return refuse(judge, "%u children reported their start, and the case expects %u", started,
                      expected->started);
    }
    return true;
}

// Checks how many children the run had, and how many of them were helpers, against what the case
// expects.
static bool check_counts(const judge_t *judge, const pp_case_children_t *expected) {
    const unsigned helpers =
        count_children(judge, PP_EVENT_PROCESS_EXITED, (uint32_t)PP_PROGRAM_HELPER);
    const unsigned ended =
        helpers + count_children(judge, PP_EVENT_PROCESS_EXITED, (uint32_t)PP_PROGRAM_TITLE);
    const unsigned started =
        count_children(judge, PP_EVENT_PROCESS_STARTED, (uint32_t)PP_PROGRAM_HELPER) +
        count_children(judge, PP_EVENT_PROCESS_STARTED, (uint32_t)PP_PROGRAM_TITLE);
    if (!check_numbers(judge, expected, ended, started)) {
        return false;
    }
    if (helpers != expected->helpers) {
        return refuse(judge, "%u children were helpers, and the case expects %u", helpers,
                      expected->helpers);
    }
    return true;
}

// Checks that a child ended, and that a line of the program's output arrived, after the program's
// own end.
static bool check_outlived(const judge_t *judge) {
    const pp_event_log_t *log = judge->log;
    const size_t end = find_index(log, log->count, PP_EVENT_PROCESS_EXITED, judge->program);
    bool later = false;
    for (size_t index = end; index < log->count; index++) {
        if (index > end && log->events[index].kind == PP_EVENT_PROCESS_EXITED) {
            later = true;
        }
    }
    if (!later) {
        return refuse(judge, "no child ended after the launched program's process-exited event");
    }
    if (log->count_at_last_line <= end) {
        return refuse(judge, "no line of the program's output arrived after the launched program's "
                             "process-exited event");
    }
    return true;
}

bool pp_event_log_judge(const pp_event_log_t *log, uint64_t program, const pp_case_t *test,
                        char *reason, size_t reason_size) {
    const judge_t judge = {log, test, program, reason, reason_size};
    if (log->lost) {
        return refuse(&judge, "more than %zu events arrived", log->room);
    }
    for (size_t index = 0U; index < log->count; index++) {
        const uint32_t kind = log->events[index].kind;
        bool right = true;
        if (kind == PP_EVENT_PROCESS_STARTED) {
            right = check_started(&judge, index);
        } else if (kind == PP_EVENT_PROCESS_EXITED) {
            right = check_ended(&judge, index);
        } else if (kind == PP_EVENT_SESSION_ENDED) {
            right = check_session_end(&judge, index);
        }
        if (!right) {
            return false;
        }
    }
    if (!check_counts(&judge, &test->children)) {
        return false;
    }
    if (test->launch_refused != PP_CASE_REFUSED_NONE &&
        came_before(&judge, log->count, PP_EVENT_PROCESS_STARTED, program)) {
        return refuse(&judge, "the launched program started, although the session refuses it");
    }
    if (test->children.outlives_program) {
        return check_outlived(&judge);
    }
    return true;
}
