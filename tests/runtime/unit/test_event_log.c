// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S8.1.4: the events of a run of single mode and the judgment of what they say of the session's
// processes. Each fault below is one change to a run that passes.

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "event_log.h"
#include "paneport/session.h"
#include "pp_check.h"

// The launched program and its two children, the second of which the first started.
#define PP_PROGRAM 1U
#define PP_CHILD 2U
#define PP_GRANDCHILD 3U

static pp_event_t event_of(uint32_t kind, uint64_t process, uint64_t parent) {
    return (pp_event_t){
        .struct_size = (uint32_t)sizeof(pp_event_t),
        .kind = kind,
        .handle = process,
        .parent = parent,
    };
}

// A run in which the program ends before its children, with a line after its end.
static const struct {
    uint32_t kind;
    uint64_t process;
    uint64_t parent;
} k_run[] = {
    {PP_EVENT_PROCESS_STARTED, PP_PROGRAM, 0U},
    {PP_EVENT_PROCESS_STARTED, PP_CHILD, PP_PROGRAM},
    {PP_EVENT_PROCESS_STARTED, PP_GRANDCHILD, PP_CHILD},
    {PP_EVENT_PROCESS_EXITED, PP_PROGRAM, 0U},
    {PP_EVENT_PROCESS_EXITED, PP_CHILD, PP_PROGRAM},
    {PP_EVENT_PROCESS_EXITED, PP_GRANDCHILD, PP_CHILD},
    {PP_EVENT_SESSION_ENDED, 0U, 0U},
};
enum { PP_RUN_EVENTS = 7, PP_RUN_PROGRAM_END = 3 };

static const pp_case_children_t k_children = {
    .ended = 2U,
    .has_started = true,
    .started = 2U,
    .outlives_program = true,
};

// Fills a log with the run above.
static void fill(pp_event_log_t *log) {
    PP_CHECK(pp_event_log_init(log, 2U));
    for (size_t index = 0U; index < PP_RUN_EVENTS; index++) {
        const pp_event_t event =
            event_of(k_run[index].kind, k_run[index].process, k_run[index].parent);
        pp_event_log_add(log, &event);
        if (index == PP_RUN_PROGRAM_END) {
            pp_event_log_note_line(log);
        }
    }
}

// Judges a log for a case, frees it, and checks the reason: a part of it, or NULL for a run that
// passes.
static void judged_for(pp_event_log_t *log, const pp_case_t *test, const char *part) {
    char reason[256] = "";
    const bool passed = pp_event_log_judge(log, PP_PROGRAM, test, reason, sizeof reason);
    pp_event_log_free(log);
    if (part == NULL) {
        if (!passed) {
            (void)fprintf(stderr, "the run was refused: %s\n", reason);
        }
        PP_CHECK(passed);
        return;
    }
    PP_CHECK(!passed);
    if (strstr(reason, part) == NULL) {
        (void)fprintf(stderr, "the reason \"%s\" does not hold \"%s\"\n", reason, part);
        PP_CHECK(false);
    }
}

// The same for a case that says nothing but what children it expects.
static void judged(pp_event_log_t *log, const pp_case_children_t *children, const char *part) {
    const pp_case_t test = {.children = *children};
    judged_for(log, &test, part);
}

static void whole_run_passes(void) {
    pp_event_log_t log;
    fill(&log);
    pp_event_t found;
    PP_CHECK(pp_event_log_find(&log, PP_EVENT_PROCESS_EXITED, PP_GRANDCHILD, &found));
    PP_CHECK_EQUAL(found.parent, PP_CHILD);
    PP_CHECK(pp_event_log_find(&log, PP_EVENT_SESSION_ENDED, 0U, &found));
    PP_CHECK(!pp_event_log_find(&log, PP_EVENT_PROCESS_EXITED, 9U, &found));
    judged(&log, &k_children, NULL);

    // A child that was ended before its start was reported, in a case that does not count starts.
    fill(&log);
    log.events[2].kind = 1U;
    const pp_case_children_t uncounted = {.ended = 2U};
    judged(&log, &uncounted, NULL);
}

static void run_without_children(void) {
    const pp_case_children_t none = {.ended = 0U};
    pp_event_log_t log;
    PP_CHECK(pp_event_log_init(&log, 0U));
    pp_event_t event = event_of(PP_EVENT_PROCESS_STARTED, PP_PROGRAM, 0U);
    pp_event_log_add(&log, &event);
    event.kind = PP_EVENT_PROCESS_EXITED;
    pp_event_log_add(&log, &event);
    judged(&log, &none, NULL);
    // A case that says nothing of children has none.
    fill(&log);
    judged(&log, &none, "2 children ended, and the case expects 0");
    // An event that finds no room.
    PP_CHECK(pp_event_log_init(&log, 0U));
    for (unsigned count = 0U; count <= PP_EVENT_LOG_SPARE; count++) {
        const pp_event_t other = event_of(1U, 0U, 0U);
        pp_event_log_add(&log, &other);
    }
    judged(&log, &none, "more than 16 events");
}

static void wrong_processes_refused(void) {
    static const struct {
        size_t index;
        uint32_t kind;
        uint64_t process;
        uint64_t parent;
        const char *part;
    } changes[] = {
        {0U, PP_EVENT_PROCESS_STARTED, PP_PROGRAM, 4U, "launched program names the parent 4"},
        {1U, PP_EVENT_PROCESS_STARTED, PP_CHILD, 0U, "process 2 names no parent"},
        {1U, PP_EVENT_PROCESS_STARTED, PP_CHILD, PP_GRANDCHILD, "parent 3, which had not started"},
        {2U, PP_EVENT_PROCESS_STARTED, PP_CHILD, PP_PROGRAM, "process 2 started twice"},
        {4U, PP_EVENT_PROCESS_EXITED, PP_CHILD, PP_GRANDCHILD, "at its start and 3 at its end"},
        {5U, PP_EVENT_PROCESS_EXITED, PP_CHILD, PP_PROGRAM, "process 2 ended twice"},
        {5U, PP_EVENT_PROCESS_STARTED, PP_CHILD, PP_PROGRAM, "process 2 started twice"},
        {5U, PP_EVENT_PROCESS_EXITED, 4U, 4U, "parent 4, which had not started"},
        {5U, 1U, 0U, 0U, "the session ended without the end of process 3"},
    };
    for (size_t index = 0U; index < sizeof changes / sizeof changes[0]; index++) {
        pp_event_log_t log;
        fill(&log);
        log.events[changes[index].index] =
            event_of(changes[index].kind, changes[index].process, changes[index].parent);
        judged(&log, &k_children, changes[index].part);
    }
    // A child that starts after its end.
    pp_event_log_t log;
    fill(&log);
    log.events[1] = event_of(PP_EVENT_PROCESS_EXITED, PP_CHILD, PP_PROGRAM);
    log.events[2] = event_of(PP_EVENT_PROCESS_STARTED, PP_CHILD, PP_PROGRAM);
    judged(&log, &k_children, "process 2 started after its end");
}

static void wrong_session_end_refused(void) {
    pp_event_log_t log;
    fill(&log);
    log.events[6].left_behind = 1U;
    judged(&log, &k_children, "the session left 1 processes behind, and the case expects 0");
    fill(&log);
    const pp_event_t end = event_of(PP_EVENT_SESSION_ENDED, 0U, 0U);
    pp_event_log_add(&log, &end);
    judged(&log, &k_children, "the session ended twice");
    fill(&log);
    log.events[6] = log.events[5];
    log.events[5] = end;
    judged(&log, &k_children, "the session ended without the end of process 3");
    fill(&log);
    const pp_event_t late = event_of(PP_EVENT_PROCESS_STARTED, 4U, PP_CHILD);
    pp_event_log_add(&log, &late);
    judged(&log, &k_children, "process 4 arrived after the session's end");
}

// A case with left_behind passes with that number of processes left behind, and with no other.
static void left_behind_counted(void) {
    const pp_case_t test = {.children = k_children, .left_behind = 2U};
    pp_event_log_t log;
    fill(&log);
    log.events[6].left_behind = 2U;
    judged_for(&log, &test, NULL);
    fill(&log);
    log.events[6].left_behind = 1U;
    judged_for(&log, &test, "the session left 1 processes behind, and the case expects 2");
    fill(&log);
    judged_for(&log, &test, "the session left 0 processes behind, and the case expects 2");
}

static void wrong_counts_refused(void) {
    pp_event_log_t log;
    pp_case_children_t children = k_children;
    children.ended = 3U;
    fill(&log);
    judged(&log, &children, "2 children ended, and the case expects 3");
    children = k_children;
    children.started = 1U;
    fill(&log);
    judged(&log, &children, "2 children reported their start, and the case expects 1");
    // The program's own end comes last, as it does when it waits for the end of its output.
    fill(&log);
    const pp_event_t program_end = log.events[PP_RUN_PROGRAM_END];
    memmove(&log.events[3], &log.events[4], 2U * sizeof log.events[0]);
    log.events[5] = program_end;
    judged(&log, &k_children, "no child ended after the launched program's");
    // The last line came before the program's end.
    fill(&log);
    log.count_at_last_line = PP_RUN_PROGRAM_END;
    judged(&log, &k_children, "no line of the program's output arrived after");
}

// A case whose number of children is luck says the least and the most.
static void range_of_children(void) {
    pp_event_log_t log;
    const pp_case_children_t fits[] = {
        {.ended = 1U, .ended_max = 2U, .has_started = true, .started = 1U},
        {.ended = 2U, .ended_max = 3U, .has_started = true, .started = 2U},
        {.ended = 1U, .ended_max = 9U, .outlives_program = true},
    };
    for (size_t index = 0U; index < sizeof fits / sizeof fits[0]; index++) {
        fill(&log);
        judged(&log, &fits[index], NULL);
    }
    const struct {
        pp_case_children_t children;
        const char *part;
    } misses[] = {
        {{.ended = 3U, .ended_max = 5U}, "2 children ended, and the case expects 3 to 5"},
        {{.ended = 0U, .ended_max = 1U}, "2 children ended, and the case expects 0 to 1"},
        {
            {.ended = 1U, .ended_max = 4U, .has_started = true, .started = 3U},
            "2 children reported their start, and the case expects 3 or more",
        },
        {
            {.ended = 1U, .ended_max = 4U, .helpers = 1U},
            "0 children were helpers, and the case expects 1",
        },
    };
    for (size_t index = 0U; index < sizeof misses / sizeof misses[0]; index++) {
        fill(&log);
        judged(&log, &misses[index].children, misses[index].part);
    }
}

// Gives the process's events the role.
static void set_role(pp_event_log_t *log, uint64_t process, uint32_t role) {
    for (size_t index = 0U; index < log->count; index++) {
        if (log->events[index].handle == process) {
            log->events[index].role = role;
        }
    }
}

static void helpers_counted(void) {
    pp_event_log_t log;
    pp_case_children_t children = k_children;
    children.helpers = 1U;
    fill(&log);
    set_role(&log, PP_GRANDCHILD, PP_PROGRAM_HELPER);
    judged(&log, &children, NULL);
    // A helper that the case does not expect, and one that ran as a program of the title.
    fill(&log);
    set_role(&log, PP_GRANDCHILD, PP_PROGRAM_HELPER);
    judged(&log, &k_children, "1 children were helpers, and the case expects 0");
    fill(&log);
    judged(&log, &children, "0 children were helpers, and the case expects 1");
}

static void wrong_roles_refused(void) {
    pp_event_log_t log;
    fill(&log);
    set_role(&log, PP_PROGRAM, PP_PROGRAM_HELPER);
    judged(&log, &k_children, "the process-started event of process 1 names the role 2");
    fill(&log);
    set_role(&log, PP_PROGRAM, PP_PROGRAM_DOCK_HOST);
    judged(&log, &k_children, "the process-started event of process 1 names the role 1");
    fill(&log);
    set_role(&log, PP_CHILD, PP_PROGRAM_DOCK_HOST);
    judged(&log, &k_children, "the process-started event of process 2 names the role 1");
    // A role that changes, and a wrong one of a child that never reported its start.
    fill(&log);
    log.events[4].role = PP_PROGRAM_HELPER;
    judged(&log, &k_children, "process 2 names the role 0 at its start and 2 at its end");
    const pp_case_children_t uncounted = {.ended = 2U};
    fill(&log);
    log.events[2].kind = 1U;
    log.events[5].role = 3U;
    judged(&log, &uncounted, "the process-exited event of process 3 names the role 3");
}

// The run of a case with dock_host: the launched program is the Dock host, and nothing else is.
static void dock_host_named(void) {
    const pp_case_t test = {.children = k_children, .dock_host = true};
    pp_event_log_t log;
    fill(&log);
    set_role(&log, PP_PROGRAM, PP_PROGRAM_DOCK_HOST);
    judged_for(&log, &test, NULL);
    fill(&log);
    judged_for(&log, &test, "the process-started event of process 1 names the role 0");
    fill(&log);
    set_role(&log, PP_PROGRAM, PP_PROGRAM_DOCK_HOST);
    set_role(&log, PP_CHILD, PP_PROGRAM_DOCK_HOST);
    judged_for(&log, &test, "the process-started event of process 2 names the role 1");
}

// The run of a case with launch_refused, in either form: the end of the program that never ran, and
// the session's.
static void refused_launch(void) {
    static const pp_case_refusal_t refusals[] = {PP_CASE_REFUSED_LAUNCH, PP_CASE_REFUSED_START};
    const pp_event_t started = event_of(PP_EVENT_PROCESS_STARTED, PP_PROGRAM, 0U);
    const pp_event_t exited = event_of(PP_EVENT_PROCESS_EXITED, PP_PROGRAM, 0U);
    const pp_event_t ended = event_of(PP_EVENT_SESSION_ENDED, 0U, 0U);
    for (size_t index = 0U; index < sizeof refusals / sizeof refusals[0]; index++) {
        const pp_case_t test = {.launch_refused = refusals[index]};
        pp_event_log_t log;
        PP_CHECK(pp_event_log_init(&log, 0U));
        pp_event_log_add(&log, &exited);
        pp_event_log_add(&log, &ended);
        judged_for(&log, &test, NULL);
        // The program ran after all.
        PP_CHECK(pp_event_log_init(&log, 0U));
        pp_event_log_add(&log, &started);
        pp_event_log_add(&log, &exited);
        pp_event_log_add(&log, &ended);
        judged_for(&log, &test, "the launched program started, although the session refuses it");
        // Its end was reported twice.
        PP_CHECK(pp_event_log_init(&log, 0U));
        pp_event_log_add(&log, &exited);
        pp_event_log_add(&log, &exited);
        pp_event_log_add(&log, &ended);
        judged_for(&log, &test, "process 1 ended twice");
    }
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"whole_run_passes", whole_run_passes},
        {"run_without_children", run_without_children},
        {"wrong_processes_refused", wrong_processes_refused},
        {"wrong_session_end_refused", wrong_session_end_refused},
        {"left_behind_counted", left_behind_counted},
        {"wrong_counts_refused", wrong_counts_refused},
        {"range_of_children", range_of_children},
        {"helpers_counted", helpers_counted},
        {"wrong_roles_refused", wrong_roles_refused},
        {"dock_host_named", dock_host_named},
        {"refused_launch", refused_launch},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
