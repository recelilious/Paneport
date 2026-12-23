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

static bool check_started(const judge_t *judge, size_t index) {
    const uint64_t process = judge->log->events[index].handle;
    if (came_before(judge, index, PP_EVENT_PROCESS_STARTED, process)) {
        return refuse(judge, "process %llu started twice", (unsigned long long)process);
    }
    if (came_before(judge, index, PP_EVENT_PROCESS_EXITED, process)) {
        return refuse(judge, "process %llu started after its end", (unsigned long long)process);
    }
    return check_parent(judge, index, "process-started");
}

static bool check_ended(const judge_t *judge, size_t index) {
    const pp_event_t *event = &judge->log->events[index];
    if (came_before(judge, index, PP_EVENT_PROCESS_EXITED, event->handle)) {
        return refuse(judge, "process %llu ended twice", (unsigned long long)event->handle);
    }
    const size_t start = find_index(judge->log, index, PP_EVENT_PROCESS_STARTED, event->handle);
    if (start < index && judge->log->events[start].parent != event->parent) {
        return refuse(judge, "process %llu names the parent %llu at its start and %llu at its end",
                      (unsigned long long)event->handle,
                      (unsigned long long)judge->log->events[start].parent,
                      (unsigned long long)event->parent);
    }
    return check_parent(judge, index, "process-exited");
}

// Checks the session-ended event at index against every other event of the run.
static bool check_session_end(const judge_t *judge, size_t index) {
    const pp_event_log_t *log = judge->log;
    if (came_before(judge, index, PP_EVENT_SESSION_ENDED, 0U)) {
        return refuse(judge, "the session ended twice");
    }
    if (log->events[index].left_behind != 0U) {
        return refuse(judge, "the session left %u processes behind",
                      (unsigned)log->events[index].left_behind);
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

// How many processes besides the launched program have an event of the kind.
static unsigned count_children(const judge_t *judge, uint32_t kind) {
    unsigned count = 0U;
    for (size_t index = 0U; index < judge->log->count; index++) {
        const pp_event_t *event = &judge->log->events[index];
        if (event->kind == kind && event->handle != judge->program) {
            count++;
        }
    }
    return count;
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

bool pp_event_log_judge(const pp_event_log_t *log, uint64_t program,
                        const pp_case_children_t *expected, char *reason, size_t reason_size) {
    const judge_t judge = {log, program, reason, reason_size};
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
    const unsigned started = count_children(&judge, PP_EVENT_PROCESS_STARTED);
    const unsigned ended = count_children(&judge, PP_EVENT_PROCESS_EXITED);
    if (ended != expected->ended) {
        return refuse(&judge, "%u children ended, and the case expects %u", ended, expected->ended);
    }
    if (expected->has_started && started != expected->started) {
        return refuse(&judge, "%u children reported their start, and the case expects %u", started,
                      expected->started);
    }
    if (expected->outlives_program) {
        return check_outlived(&judge);
    }
    return true;
}
