// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// A fake of the child role of single mode (single_child.h), with which test_single_parent runs the
// harness's parent role, main.c, on any host, without the native host and without Wine. For a
// program case it prints PP_FAKE_CHILD_LINE as the program's only line and reports, as the
// program's Windows exit code, the number that the case's one argument names, from 0 to
// 4294967295, as the session's process-exited event would: no Win32 test program can exit with
// more than 255. When its environment turns the lock check of the Wine fork on, it writes the
// fork's line that says so into its error output, for every case but "jit_not_ready", whose
// session never reaches the fork. A second argument changes that: with "lock" the program is one
// whose system call leaves a lock held, which the fake then reports as the fork does, and with
// "unchecked" the fork ignored the variable and says nothing. A program that the session refuses
// prints no line, but with "line" as its second argument.
//
// The second arguments of the table k_ways put lines into the error output as the graphics layer
// and Wine write them, some with a lock left held or a refused call beside them. With "later_line"
// a run prints another line when the prefix holds what an earlier run of the program left, which
// the parent keeps for the runs of a device-like case alone.
//
// The second arguments of the table k_starts stand for a start that the system spoiled by taking
// the base of a program without relocations (run_result.h, base_taken), and the fake counts the
// starts of such a case in its log folder, in PP_FAKE_STARTS_FILE. A start that the table names as
// refused reports it, with the exit code of the first argument and no line, and may add what a
// second start must not hide; every other one runs as the program does, with exit code 0.
//
// The fake checks that the parent put the program into the prefix, under the name that it is
// started by and no other, and, for a case with a second process, what the parent prepares for
// one: its program beside the case's, and the folder that holds its expected output. The fake
// writes its result as the real child does (run_result.h), with no refused call, and exits with 0,
// or with 1 when the result names a failure.

#include <errno.h>
#include <limits.h>
#include <signal.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

#include "case_file.h"
#include "crash_copy.h"
#include "expected.h"
#include "run_result.h"
#include "single_child.h"

// The program's line that the fake prints, which test_single_parent's expected output holds.
#define PP_FAKE_CHILD_LINE "fake: the program's only line\n"

// The line of the lock check, which test_single_parent expects as the reason of the failure.
#define PP_FAKE_LOCK_LINE                                                                          \
    "lock check: thread 0024 holds 1 locks too many at the end of NtClose (000f)\n"

// The file in the case's log folder to which the fake adds a byte at each start of a case that
// counts them, which test_single_parent reads too.
#define PP_FAKE_STARTS_FILE "fake-starts"

// What a refused start leaves beside the taken base.
typedef enum fault_t {
    PP_FAKE_NO_FAULT,
    PP_FAKE_REFUSED_CALL,
    PP_FAKE_CRASH_RECORD,
    PP_FAKE_LOCK_REPORT,
    // The child ends by a signal once it has written the result.
    PP_FAKE_KILLED,
} fault_t;

// A second argument that counts the starts: which of them are refused, from the first to the last,
// and whether a refused one reports the base.
typedef struct start_t {
    const char *argument;
    long first;
    long last;
    bool reports;
    fault_t fault;
} start_t;

static const start_t k_starts[] = {
    {"base_taken_once", 1, 1, true, PP_FAKE_NO_FAULT},
    {"base_taken_second", 2, 2, true, PP_FAKE_NO_FAULT},
    {"base_taken_always", 1, LONG_MAX, true, PP_FAKE_NO_FAULT},
    // Ends as a refused start does, as another fault would, and reports nothing of the base.
    {"no_line", 1, LONG_MAX, false, PP_FAKE_NO_FAULT},
    {"base_taken_and_a_call", 1, LONG_MAX, true, PP_FAKE_REFUSED_CALL},
    {"base_taken_and_a_crash", 1, LONG_MAX, true, PP_FAKE_CRASH_RECORD},
    {"base_taken_and_a_lock", 1, LONG_MAX, true, PP_FAKE_LOCK_REPORT},
    {"base_taken_and_killed", 1, LONG_MAX, true, PP_FAKE_KILLED},
};

// The line that the fake prints for "later_line" once an earlier run left PP_FAKE_SAVE_FILE.
#define PP_FAKE_LATER_LINE "fake: what a later run prints\n"
#define PP_FAKE_SAVE_FILE "drive_c/fake.save"

#define PP_FAKE_UNHANDLED_LINE                                                                     \
    "wine: Unhandled page fault on read access to 0000000000000000 at address 0000000140001000 "   \
    "(thread 0024), starting debugger...\n"
#define PP_FAKE_UNIMPLEMENTED_LINE                                                                 \
    "wine: Unimplemented function kernel32.dll.Missing called at address 00006FFFFF9E7DD0 "        \
    "(thread 0024), starting debugger...\n"

// A second argument that adds to the error output, and the fault that it leaves beside it.
typedef struct way_t {
    const char *argument;
    const char *errors;
    fault_t fault;
} way_t;

static const way_t k_ways[] = {
    {"graphics_error", "err:   the fake graphics error\n", PP_FAKE_NO_FAULT},
    {"unhandled", PP_FAKE_UNHANDLED_LINE, PP_FAKE_NO_FAULT},
    {"unimplemented", PP_FAKE_UNIMPLEMENTED_LINE, PP_FAKE_NO_FAULT},
    {"unhandled_twice", PP_FAKE_UNHANDLED_LINE PP_FAKE_UNHANDLED_LINE, PP_FAKE_NO_FAULT},
    {"unhandled_and_a_lock", PP_FAKE_UNHANDLED_LINE, PP_FAKE_LOCK_REPORT},
    {"unhandled_and_a_call", PP_FAKE_UNHANDLED_LINE, PP_FAKE_REFUSED_CALL},
};

extern char **environ;

// Reads text as a decimal number from 0 to UINT32_MAX, with nothing after it.
static bool read_exit_code(const char *text, uint32_t *code) {
    if (text[0] < '0' || text[0] > '9') {
        return false;
    }
    errno = 0;
    char *end = NULL;
    const unsigned long long value = strtoull(text, &end, 10);
    if (errno != 0 || *end != '\0' || value > UINT32_MAX) {
        return false;
    }
    *code = (uint32_t)value;
    return true;
}

// Whether the environment turns the lock check on. As getenv, which the fork calls, it takes the
// first entry of the name.
static bool checks_locks(void) {
    static const char name[] = PP_LOCK_CHECK_VARIABLE "=";
    const size_t length = sizeof name - 1U;
    for (size_t index = 0; environ[index] != NULL; index++) {
        if (strncmp(environ[index], name, length) == 0) {
            return strcmp(environ[index] + length, "1") == 0;
        }
    }
    return false;
}

static void write_text(int file, const char *text, pp_run_result_t *result) {
    const size_t length = strlen(text);
    if (write(file, text, length) != (ssize_t)length) {
        pp_run_result_add_failure(result, "the fake child cannot write its line");
    }
}

// Whether the case's program has a second argument, and it is text.
static bool has_second_argument(const pp_case_t *test, const char *text) {
    if (test->argument_count != 2U) {
        return false;
    }
    return strcmp(test->arguments[1], text) == 0;
}

// Does what the fork's lock check does in a session, as far as the parent can see it.
static void check_locks(const pp_case_t *test, pp_run_result_t *result) {
    if (!checks_locks() || test->kind == PP_CASE_JIT_NOT_READY ||
        has_second_argument(test, "unchecked")) {
        return;
    }
    write_text(STDERR_FILENO, PP_LOCK_CHECK_LINE "\n", result);
    if (has_second_argument(test, "lock")) {
        write_text(STDERR_FILENO, PP_FAKE_LOCK_LINE, result);
    }
}

// The entry of k_starts that the case's second argument names, or NULL.
static const start_t *find_start(const pp_case_t *test) {
    for (size_t index = 0U; index < sizeof k_starts / sizeof k_starts[0]; index++) {
        if (has_second_argument(test, k_starts[index].argument)) {
            return &k_starts[index];
        }
    }
    return NULL;
}

// Adds a byte to the file of the starts and returns how many it then holds, or 0 when it cannot.
static long count_start(const pp_single_child_t *paths, pp_run_result_t *result) {
    char path[PATH_MAX];
    const int length = snprintf(path, sizeof path, "%s/%s", paths->logs, PP_FAKE_STARTS_FILE);
    FILE *file = NULL;
    if (length > 0 && (size_t)length < sizeof path) {
        file = fopen(path, "ab");
    }
    long starts = 0;
    if (file != NULL) {
        if (fputc('x', file) != EOF && fflush(file) == 0) {
            starts = ftell(file);
        }
        if (fclose(file) != 0) {
            starts = 0;
        }
    }
    if (starts <= 0) {
        pp_run_result_add_failure(result, "the fake child cannot count its starts");
        return 0;
    }
    return starts;
}

// Leaves in the run what a refused start leaves beside the taken base.
static void add_fault(const pp_single_child_t *paths, fault_t fault, pp_run_result_t *result) {
    if (fault == PP_FAKE_REFUSED_CALL) {
        result->trap_count = 1U;
        pp_run_result_add_trap(result, "fork from the fake child");
    } else if (fault == PP_FAKE_LOCK_REPORT) {
        write_text(STDERR_FILENO, PP_FAKE_LOCK_LINE, result);
    } else if (fault == PP_FAKE_CRASH_RECORD) {
        char path[PATH_MAX];
        const int length =
            snprintf(path, sizeof path, "%s/%s", paths->logs, PP_CRASH_COPY_SOURCE_NAME);
        FILE *file = NULL;
        if (length > 0 && (size_t)length < sizeof path) {
            file = fopen(path, "wb");
        }
        if (file == NULL || fputs("not a record", file) < 0 || fclose(file) != 0) {
            pp_run_result_add_failure(result, "the fake child cannot write its crash record");
        }
    }
}

// The entry of k_ways that the case's second argument names, or NULL.
static const way_t *find_way(const pp_case_t *test) {
    for (size_t index = 0U; index < sizeof k_ways / sizeof k_ways[0]; index++) {
        if (has_second_argument(test, k_ways[index].argument)) {
            return &k_ways[index];
        }
    }
    return NULL;
}

// The line of a program that keeps something in its prefix for its next run.
static const char *saved_line(const pp_single_child_t *paths, pp_run_result_t *result) {
    char path[PATH_MAX];
    const int length = snprintf(path, sizeof path, "%s/%s", paths->prefix, PP_FAKE_SAVE_FILE);
    if (length <= 0 || (size_t)length >= sizeof path) {
        pp_run_result_add_failure(result, "the fake child's save has too long a path");
        return PP_FAKE_CHILD_LINE;
    }
    if (access(path, F_OK) == 0) {
        return PP_FAKE_LATER_LINE;
    }
    FILE *file = fopen(path, "wb");
    if (file == NULL || fclose(file) != 0) {
        pp_run_result_add_failure(result, "the fake child cannot write its save");
    }
    return PP_FAKE_CHILD_LINE;
}

// Does what the real child does for a program, as far as the parent can see it. Returns the fault
// of the start.
static fault_t run_program(const pp_single_child_t *paths, const pp_case_t *test,
                           pp_run_result_t *result) {
    const start_t *start = find_start(test);
    const way_t *way = find_way(test);
    const bool later = has_second_argument(test, "later_line");
    if ((test->argument_count != 1U && !has_second_argument(test, "lock") &&
         !has_second_argument(test, "unchecked") && !has_second_argument(test, "line") && !later &&
         way == NULL && start == NULL) ||
        !read_exit_code(test->arguments[0], &result->exit_code)) {
        pp_run_result_add_failure(result,
                                  "the fake child needs the exit code as its argument, alone or "
                                  "with \"lock\", \"unchecked\", \"line\", \"later_line\" or a "
                                  "name of k_starts or k_ways");
        return PP_FAKE_NO_FAULT;
    }
    result->has_exit_code = true;
    bool prints = true;
    if (test->launch_refused != PP_CASE_REFUSED_NONE) {
        prints = has_second_argument(test, "line");
    }
    fault_t fault = PP_FAKE_NO_FAULT;
    if (start != NULL) {
        const long number = count_start(paths, result);
        if (number >= start->first && number <= start->last) {
            prints = false;
            result->base_taken = start->reports;
            fault = start->fault;
            add_fault(paths, fault, result);
        } else {
            result->exit_code = 0U;
        }
    }
    if (way != NULL) {
        write_text(STDERR_FILENO, way->errors, result);
        fault = way->fault;
        add_fault(paths, fault, result);
    }
    if (prints) {
        write_text(STDOUT_FILENO, later ? saved_line(paths, result) : PP_FAKE_CHILD_LINE, result);
    }
    return fault;
}

// Whether the folder has a file of the name.
static bool has_file(const char *folder, const char *name) {
    char path[PATH_MAX];
    const int length = snprintf(path, sizeof path, "%s/%s", folder, name);
    if (length <= 0 || (size_t)length >= sizeof path) {
        return false;
    }
    return access(path, R_OK) == 0;
}

// Checks that a file is there which the parent prepares for a case.
static void expect_file(const char *folder, const char *name, pp_run_result_t *result) {
    if (!has_file(folder, name)) {
        pp_run_result_add_failure(result, "the fake child does not find %s", name);
    }
}

// The folder of the run's prefix that the parent puts the programs into.
static void find_programs(const pp_single_child_t *paths, char *folder, size_t size) {
    (void)snprintf(folder, size, "%s/drive_c/paneport-tests", paths->prefix);
}

// Checks that the case's program lies in the prefix under the name that it is started by alone.
static void check_program(const pp_single_child_t *paths, const pp_case_t *test,
                          pp_run_result_t *result) {
    char folder[PATH_MAX];
    find_programs(paths, folder, sizeof folder);
    expect_file(folder, pp_case_launch_name(test), result);
    if (test->launch_as != NULL && has_file(folder, test->program)) {
        pp_run_result_add_failure(result, "the parent put %s into the prefix beside %s",
                                  test->program, test->launch_as);
    }
}

// Checks what the parent prepares for the second process of a case, as the child needs it.
static void check_second_process(const pp_single_child_t *paths, const pp_case_t *test,
                                 pp_run_result_t *result) {
    if (!test->has_second_process) {
        if (paths->expected != NULL) {
            pp_run_result_add_failure(result, "the parent named the expected outputs to the child "
                                              "of a case without a second process");
        }
        return;
    }
    if (paths->expected == NULL) {
        pp_run_result_add_failure(result, "the parent did not name the expected outputs");
        return;
    }
    expect_file(paths->expected, test->second_process.expected, result);
    char folder[PATH_MAX];
    find_programs(paths, folder, sizeof folder);
    expect_file(folder,
                test->second_process.program == NULL ? test->program : test->second_process.program,
                result);
}

int pp_single_child_run(const pp_single_child_t *paths) {
    pp_run_result_t result;
    pp_run_result_init(&result);
    pp_case_t test;
    char error[512];
    fault_t fault = PP_FAKE_NO_FAULT;
    if (pp_case_read(paths->case_path, &test, error, sizeof error)) {
        check_locks(&test, &result);
        if (test.kind == PP_CASE_PROGRAM) {
            check_program(paths, &test, &result);
            fault = run_program(paths, &test, &result);
        }
        check_second_process(paths, &test, &result);
        pp_case_free(&test);
    } else {
        pp_run_result_add_failure(&result, "the fake child cannot read the case: %s", error);
    }
    char path[PATH_MAX];
    const int length = snprintf(path, sizeof path, "%s/%s", paths->logs, PP_RESULT_FILE);
    if (length <= 0 || (size_t)length >= sizeof path || !pp_run_result_write(&result, path)) {
        return 1;
    }
    // SIGKILL leaves no core dump and runs no handler of a sanitizer.
    if (fault == PP_FAKE_KILLED) {
        (void)raise(SIGKILL);
    }
    if (result.failure_count > 0U || result.trap_count > 0U) {
        return 1;
    }
    return 0;
}
