// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S8.1.4: the shares of the JIT code pool that the runtime's lines name, judged against the roles
// that the events of a run name.

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "code_shares.h"
#include "paneport/session.h"
#include "pp_check.h"

// The launched program, and the processes beside it.
#define PP_PROGRAM 1U
#define PP_SECOND 2U
#define PP_THIRD 3U
#define PP_FOURTH 4U

// The bytes of the four shares.
#define PP_LARGE 104857600U
#define PP_MEDIUM 54525952U
#define PP_SMALL 16777216U
#define PP_TINY 4194304U

// A run's events and lines.
typedef struct run_t {
    pp_event_log_t events;
    pp_code_shares_t shares;
} run_t;

static void begin(run_t *run) {
    memset(run, 0, sizeof *run);
    PP_CHECK(pp_event_log_init(&run->events, 8U));
}

static void add(run_t *run, uint32_t kind, uint64_t process, uint64_t parent, uint32_t role) {
    const pp_event_t event = {
        .struct_size = (uint32_t)sizeof(pp_event_t),
        .kind = kind,
        .handle = process,
        .parent = parent,
        .role = role,
    };
    pp_event_log_add(&run->events, &event);
}

static void started(run_t *run, uint64_t process, uint64_t parent, uint32_t role) {
    add(run, PP_EVENT_PROCESS_STARTED, process, parent, role);
}

static void exited(run_t *run, uint64_t process, uint64_t parent, uint32_t role) {
    add(run, PP_EVENT_PROCESS_EXITED, process, parent, role);
}

// A process that started and ended.
static void ran(run_t *run, uint64_t process, uint64_t parent, uint32_t role) {
    started(run, process, parent, role);
    exited(run, process, parent, role);
}

// The line of a process that is gone, with this share in bytes.
static void gone(run_t *run, unsigned bytes) {
    char line[256];
    (void)snprintf(line, sizeof line,
                   "process memory: process 0024 views 12 bytes 345 mutex_locks 1 mutex_waits 0 "
                   "code_bytes 16842752 code_budget %u image_bytes 31260672",
                   bytes);
    pp_code_shares_note(&run->shares, line);
}

// Judges a run, frees it, and checks the reason: a part of it, or NULL for a run that passes.
static void judged(run_t *run, unsigned launches, const char *part) {
    char reason[512] = "";
    const bool passed = pp_code_shares_judge(&run->shares, &run->events, PP_PROGRAM, launches,
                                             reason, sizeof reason);
    pp_event_log_free(&run->events);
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

static void program_alone(void) {
    run_t run;
    begin(&run);
    ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
    gone(&run, PP_LARGE);
    judged(&run, 0U, NULL);
    begin(&run);
    ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
    gone(&run, PP_MEDIUM);
    judged(&run, 0U,
           "the runtime logged 0 large, 1 medium, 0 small and 0 tiny shares, and the roles call "
           "for 1 large, 0 medium, 0 small and 0 tiny");
    begin(&run);
    ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
    gone(&run, PP_TINY);
    judged(&run, 0U, "0 large, 0 medium, 0 small and 1 tiny shares");
}

// The program and two helpers.
static void with_helpers(run_t *run) {
    begin(run);
    ran(run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
    ran(run, PP_SECOND, PP_PROGRAM, PP_PROGRAM_HELPER);
    ran(run, PP_THIRD, PP_PROGRAM, PP_PROGRAM_HELPER);
    gone(run, PP_LARGE);
    gone(run, PP_SMALL);
}

static void helpers_are_small(void) {
    run_t run;
    with_helpers(&run);
    gone(&run, PP_SMALL);
    judged(&run, 0U, NULL);
    with_helpers(&run);
    gone(&run, PP_MEDIUM);
    judged(&run, 0U, "the roles call for 1 large, 0 medium, 2 small and 0 tiny");
}

static void child_of_title_is_medium(void) {
    static const unsigned bytes[] = {PP_MEDIUM, PP_LARGE};
    static const char *const parts[] = {NULL, "2 large, 0 medium"};
    for (size_t index = 0U; index < 2U; index++) {
        run_t run;
        begin(&run);
        ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
        ran(&run, PP_SECOND, PP_PROGRAM, PP_PROGRAM_TITLE);
        gone(&run, PP_LARGE);
        gone(&run, bytes[index]);
        judged(&run, 0U, parts[index]);
    }
}

// The Dock host as the launched program, a helper first, then two programs.
static void dock_host_run(run_t *run) {
    begin(run);
    started(run, PP_PROGRAM, 0U, PP_PROGRAM_DOCK_HOST);
    ran(run, PP_SECOND, PP_PROGRAM, PP_PROGRAM_HELPER);
    ran(run, PP_THIRD, PP_PROGRAM, PP_PROGRAM_TITLE);
    ran(run, PP_FOURTH, PP_PROGRAM, PP_PROGRAM_TITLE);
    exited(run, PP_PROGRAM, 0U, PP_PROGRAM_DOCK_HOST);
}

static void dock_host_first_program_is_large(void) {
    run_t run;
    dock_host_run(&run);
    gone(&run, PP_SMALL);
    gone(&run, PP_LARGE);
    gone(&run, PP_MEDIUM);
    gone(&run, PP_MEDIUM);
    judged(&run, 0U, NULL);
    dock_host_run(&run);
    gone(&run, PP_SMALL);
    gone(&run, PP_LARGE);
    gone(&run, PP_LARGE);
    gone(&run, PP_MEDIUM);
    judged(&run, 0U, "the roles call for 1 large, 2 medium, 1 small and 0 tiny");
}

// The Dock host, a program of it that ended without a start, and one that started after it if it is
// asked for.
static void failed_start_run(run_t *run, bool with_next) {
    begin(run);
    started(run, PP_PROGRAM, 0U, PP_PROGRAM_DOCK_HOST);
    exited(run, PP_SECOND, PP_PROGRAM, PP_PROGRAM_TITLE);
    if (with_next) {
        ran(run, PP_THIRD, PP_PROGRAM, PP_PROGRAM_TITLE);
    }
    exited(run, PP_PROGRAM, 0U, PP_PROGRAM_DOCK_HOST);
    gone(run, PP_MEDIUM);
}

// One program of the Dock host is large: the one that started, when the one before it was given up
// and has no line. Else it may be the one before it, and the one that started is medium.
static void dock_host_passes_over_a_failed_start(void) {
    run_t run;
    failed_start_run(&run, true);
    gone(&run, PP_LARGE);
    judged(&run, 0U, NULL);
    failed_start_run(&run, true);
    gone(&run, PP_LARGE);
    gone(&run, PP_MEDIUM);
    judged(&run, 0U, NULL);
    failed_start_run(&run, true);
    gone(&run, PP_LARGE);
    gone(&run, PP_LARGE);
    judged(&run, 0U, "the roles call for 1 large, 1 to 2 medium, 0 small and 0 tiny");
}

// A program of the Dock host that ended without a start, and beside which none started, has the
// large share or no line.
static void dock_host_whose_program_never_started(void) {
    run_t run;
    failed_start_run(&run, false);
    judged(&run, 0U, NULL);
    failed_start_run(&run, false);
    gone(&run, PP_LARGE);
    judged(&run, 0U, NULL);
    failed_start_run(&run, false);
    gone(&run, PP_MEDIUM);
    judged(&run, 0U, "the roles call for 0 to 1 large, 1 medium, 0 small and 0 tiny");
}

static void smaller_share_is_counted(void) {
    run_t run;
    begin(&run);
    ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
    pp_code_shares_note(&run.shares, "jit pool: a new process gets room for 52 MiB of generated "
                                     "code instead of 100");
    gone(&run, PP_MEDIUM);
    judged(&run, 0U, NULL);
    begin(&run);
    ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
    gone(&run, PP_MEDIUM);
    judged(&run, 0U, "1 medium");
    // One process still has one share, and at least one: the wanted and the smaller one each fit
    // alone.
    static const unsigned lines[] = {0U, 2U};
    static const char *const parts[] = {"logged 0 large, 0 medium", "logged 1 large, 1 medium"};
    for (size_t index = 0U; index < 2U; index++) {
        begin(&run);
        ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
        pp_code_shares_note(&run.shares, "jit pool: a new process gets room for 52 MiB of "
                                         "generated code instead of 100");
        if (lines[index] != 0U) {
            gone(&run, PP_LARGE);
            gone(&run, PP_MEDIUM);
        }
        judged(&run, 0U, parts[index]);
    }
}

static void process_that_never_started(void) {
    for (unsigned with_line = 0U; with_line < 2U; with_line++) {
        run_t run;
        begin(&run);
        ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
        exited(&run, PP_SECOND, PP_PROGRAM, PP_PROGRAM_TITLE);
        gone(&run, PP_LARGE);
        if (with_line != 0U) {
            gone(&run, PP_MEDIUM);
        }
        judged(&run, 0U, NULL);
    }
    run_t run;
    begin(&run);
    ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
    exited(&run, PP_SECOND, PP_PROGRAM, PP_PROGRAM_TITLE);
    gone(&run, PP_LARGE);
    gone(&run, PP_SMALL);
    judged(&run, 0U, "the roles call for 1 large, 0 to 1 medium, 0 small and 0 tiny");
    // The line of the process that may have none does not stand in for the program's.
    begin(&run);
    ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
    exited(&run, PP_SECOND, PP_PROGRAM, PP_PROGRAM_TITLE);
    gone(&run, PP_MEDIUM);
    judged(&run, 0U, "logged 0 large, 1 medium");
}

static void left_behind_not_judged(void) {
    run_t run;
    begin(&run);
    ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
    const pp_event_t end = {
        .struct_size = (uint32_t)sizeof(pp_event_t),
        .kind = PP_EVENT_SESSION_ENDED,
        .left_behind = 1U,
    };
    pp_event_log_add(&run.events, &end);
    judged(&run, 0U, NULL);
}

static void launches_are_large(void) {
    static const unsigned lines[] = {71U, 70U};
    static const char *const parts[] = {
        NULL,
        "70 large, 0 medium, 0 small and 0 tiny shares, and the roles call for 71 large",
    };
    for (size_t index = 0U; index < 2U; index++) {
        run_t run;
        begin(&run);
        ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
        for (unsigned line = 0U; line < lines[index]; line++) {
            gone(&run, PP_LARGE);
        }
        judged(&run, 70U, parts[index]);
    }
}

// What the fork logged on a Mac when process_launches found the pool full, before that case waited
// for the earlier programs (CI run 51450580823, the first attempt): the program that stays, and
// five that the harness launched beside it, two of them with no room for the large share.
static void lines_of_a_full_pool(void) {
    static const char *const lines[] = {
        "process memory: process 0028 views 53 bytes 224444416 mutex_locks 1000 mutex_waits 86 "
        "code_bytes 16842752 code_budget 104857600 image_bytes 31260672",
        "jit pool: a new process gets room for 52 MiB of generated code instead of 100",
        "jit pool: a new process gets room for 16 MiB of generated code instead of 100",
        "process memory: process 0038 views 53 bytes 224444416 mutex_locks 2935 mutex_waits 86 "
        "code_bytes 16842752 code_budget 104857600 image_bytes 31260672",
        "process memory: process 0044 views 53 bytes 224444416 mutex_locks 2938 mutex_waits 86 "
        "code_bytes 16842752 code_budget 104857600 image_bytes 31260672",
        "process memory: process 0050 views 53 bytes 224444416 mutex_locks 2941 mutex_waits 86 "
        "code_bytes 16842752 code_budget 54525952 image_bytes 31260672",
        "process memory: process 005c views 9 bytes 11378688 mutex_locks 2944 mutex_waits 86 "
        "code_bytes 0 code_budget 16777216 image_bytes 7274496",
        "process memory: process 0020 views 52 bytes 224444416 mutex_locks 2957 mutex_waits 86 "
        "code_bytes 16842752 code_budget 104857600 image_bytes 31326208",
    };
    const size_t count = sizeof lines / sizeof lines[0];
    // The second round leaves out the first line of a smaller share, so the medium one is wrong.
    for (size_t round = 0U; round < 2U; round++) {
        run_t run;
        begin(&run);
        ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
        for (size_t index = 0U; index < count; index++) {
            if (round == 0U || index != 1U) {
                pp_code_shares_note(&run.shares, lines[index]);
            }
        }
        judged(&run, 5U,
               round == 0U ? NULL
                           : "logged 4 large, 1 medium, 1 small and 0 tiny shares, and the roles "
                             "call for 6 large");
    }
}

static void missing_line_refused(void) {
    run_t run;
    begin(&run);
    ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
    judged(&run, 0U, "logged 0 large, 0 medium, 0 small and 0 tiny shares");
}

// A line that cannot be read fails a run whose other lines are right.
static void unreadable_lines_refused(void) {
    static const struct {
        const char *line;
        const char *part;
    } faults[] = {
        {"process memory: process 0024 code_budget 1048576", "1048576 bytes, which is no share"},
        {"process memory: process 0024 code_budget 104857601", "which is no share"},
        {"process memory: process 0024 views 12", "has no code_budget"},
        {
            "jit pool: a new process gets room for 50 MiB of generated code instead of 100",
            "does not name two shares: \"50 MiB",
        },
        {
            "jit pool: a new process gets room for 52 MiB of generated code instead of 64",
            "does not name two shares",
        },
        {"jit pool: a new process gets room for 52 MiB", "does not name two shares"},
    };
    for (size_t index = 0U; index < sizeof faults / sizeof faults[0]; index++) {
        run_t run;
        begin(&run);
        ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
        pp_code_shares_note(&run.shares, faults[index].line);
        gone(&run, PP_LARGE);
        judged(&run, 0U, faults[index].part);
    }
}

static void other_lines_ignored(void) {
    static const char *const lines[] = {
        "",
        "jit pool: allocations 4 frees 0",
        "jit pool: a new process",
        "jit code: 1 code_budget 3",
        "process: code_budget 3",
    };
    run_t run;
    begin(&run);
    ran(&run, PP_PROGRAM, 0U, PP_PROGRAM_TITLE);
    for (size_t index = 0U; index < sizeof lines / sizeof lines[0]; index++) {
        pp_code_shares_note(&run.shares, lines[index]);
    }
    gone(&run, PP_LARGE);
    judged(&run, 0U, NULL);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"program_alone", program_alone},
        {"helpers_are_small", helpers_are_small},
        {"child_of_title_is_medium", child_of_title_is_medium},
        {"dock_host_first_program_is_large", dock_host_first_program_is_large},
        {"dock_host_passes_over_a_failed_start", dock_host_passes_over_a_failed_start},
        {"dock_host_whose_program_never_started", dock_host_whose_program_never_started},
        {"smaller_share_is_counted", smaller_share_is_counted},
        {"process_that_never_started", process_that_never_started},
        {"left_behind_not_judged", left_behind_not_judged},
        {"launches_are_large", launches_are_large},
        {"lines_of_a_full_pool", lines_of_a_full_pool},
        {"missing_line_refused", missing_line_refused},
        {"unreadable_lines_refused", unreadable_lines_refused},
        {"other_lines_ignored", other_lines_ignored},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
