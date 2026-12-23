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
// Three more second arguments stand for a start that the system spoiled by taking the base of a
// program without relocations (run_result.h, base_taken), and the fake counts the starts of such a
// case in its log folder, in PP_FAKE_STARTS_FILE: with "base_taken_once" the first start reports
// it, with the exit code of the first argument and no line, and every later one runs as the program
// does, with exit code 0; with "base_taken_always" every start reports it; and with "no_line" the
// start ends as they do but reports nothing of the base, as another fault would.
//
// The fake checks that the parent put the program into the prefix, under the name that it is
// started by and no other, and, for a case with a second process, what the parent prepares for
// one: its program beside the case's, and the folder that holds its expected output. The fake
// writes its result as the real child does (run_result.h), with no refused call, and exits with 0,
// or with 1 when the result names a failure.

#include <errno.h>
#include <limits.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>

#include "case_file.h"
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

// Whether the case's second argument is one of those that count the starts.
static bool counts_starts(const pp_case_t *test) {
    if (has_second_argument(test, "base_taken_once") || has_second_argument(test, "no_line")) {
        return true;
    }
    return has_second_argument(test, "base_taken_always");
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

// Does what the real child does for a program, as far as the parent can see it.
static void run_program(const pp_single_child_t *paths, const pp_case_t *test,
                        pp_run_result_t *result) {
    if ((test->argument_count != 1U && !has_second_argument(test, "lock") &&
         !has_second_argument(test, "unchecked") && !has_second_argument(test, "line") &&
         !counts_starts(test)) ||
        !read_exit_code(test->arguments[0], &result->exit_code)) {
        pp_run_result_add_failure(result,
                                  "the fake child needs the exit code as its argument, alone or "
                                  "with \"lock\", \"unchecked\", \"line\", \"base_taken_once\", "
                                  "\"base_taken_always\" or \"no_line\"");
        return;
    }
    result->has_exit_code = true;
    bool prints = true;
    if (test->launch_refused != PP_CASE_REFUSED_NONE) {
        prints = has_second_argument(test, "line");
    }
    if (counts_starts(test)) {
        const long starts = count_start(paths, result);
        prints = false;
        if (starts > 1) {
            prints = has_second_argument(test, "base_taken_once");
        }
        if (prints) {
            result->exit_code = 0U;
        } else if (!has_second_argument(test, "no_line")) {
            result->base_taken = true;
        }
    }
    if (prints) {
        write_text(STDOUT_FILENO, PP_FAKE_CHILD_LINE, result);
    }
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
    if (pp_case_read(paths->case_path, &test, error, sizeof error)) {
        check_locks(&test, &result);
        if (test.kind == PP_CASE_PROGRAM) {
            check_program(paths, &test, &result);
            run_program(paths, &test, &result);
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
    if (result.failure_count > 0U) {
        return 1;
    }
    return 0;
}
