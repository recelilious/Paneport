// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The parent role of single mode, main.c, end to end: the harness, built with a fake of its child
// role (fake_single_child.c) that reports the exit code that its case's argument names, judges
// the program's whole Windows exit code, as the session reports it, where multi mode has only its
// low 8 bits. No Win32 test program can exit with more than 255, so no case of tests/runtime can
// show a code whose low 8 bits are the expected ones. The parent also turns on the lock check of
// the Wine fork, and fails a run in which the check found something or in which the fork did not
// say that it checks, neither of which a correct build of the fork shows. For a case with a second
// process it copies that one's program too and tells the child where the expected outputs are.

#include <fcntl.h>
#include <limits.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

#include "child.h"
#include "pp_check.h"
#include "prefix.h"

#ifndef PP_FAKE_CHILD_HARNESS
#error "tests/runtime/CMakeLists.txt defines PP_FAKE_CHILD_HARNESS."
#endif

extern char **environ;

// The folders of the harness's runs, all in one temporary folder: the template prefix, the
// programs, the expected outputs, the cases, Wine's loader, which the parent only names, the run's
// prefix and the logs.
typedef struct folders_t {
    char root[PATH_MAX];
    char template_folder[PATH_MAX];
    char programs[PATH_MAX];
    char expected[PATH_MAX];
    char cases[PATH_MAX];
    char loader[PATH_MAX];
    char prefix[PATH_MAX];
    char logs[PATH_MAX];
} folders_t;

static void path_of(char *out, size_t size, const char *base, const char *name) {
    const int length = snprintf(out, size, "%s/%s", base, name);
    PP_CHECK(length > 0 && (size_t)length < size);
}

static void write_text(const char *path, const char *text) {
    const int file = open(path, O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC, 0644);
    PP_CHECK(file >= 0);
    const size_t length = strlen(text);
    PP_CHECK(write(file, text, length) == (ssize_t)length);
    PP_CHECK_EQUAL(close(file), 0);
}

static void make_folder(const char *path) { PP_CHECK_EQUAL(mkdir(path, 0755), 0); }

// Makes the folders, with a template that holds drive C:, a program for the parent to copy into
// each run's prefix, and the expected output, the fake child's line.
static void make_folders(folders_t *folders) {
    PP_CHECK(snprintf(folders->root, sizeof folders->root, "/tmp/paneport-single-XXXXXX") > 0);
    PP_CHECK(mkdtemp(folders->root) != NULL);
    path_of(folders->template_folder, PATH_MAX, folders->root, "template");
    path_of(folders->programs, PATH_MAX, folders->root, "programs");
    path_of(folders->expected, PATH_MAX, folders->root, "expected");
    path_of(folders->cases, PATH_MAX, folders->root, "cases");
    path_of(folders->loader, PATH_MAX, folders->root, "wine/bin/wine");
    path_of(folders->prefix, PATH_MAX, folders->root, "prefix");
    path_of(folders->logs, PATH_MAX, folders->root, "logs");
    char path[PATH_MAX];
    make_folder(folders->template_folder);
    path_of(path, sizeof path, folders->template_folder, "drive_c");
    make_folder(path);
    make_folder(folders->programs);
    path_of(path, sizeof path, folders->programs, "fake.exe");
    write_text(path, "MZ");
    path_of(path, sizeof path, folders->programs, "second.exe");
    write_text(path, "MZ");
    make_folder(folders->expected);
    path_of(path, sizeof path, folders->expected, "fake.txt");
    write_text(path, "= fake: the program's only line\n");
    path_of(path, sizeof path, folders->expected, "second.txt");
    write_text(path, "= second: a line\n");
    make_folder(folders->cases);
}

// Runs the harness in mode on a case named name, whose file holds text, and checks that the harness
// exits with status and prints line, of which it compares the first compared bytes.
static void check_case(const folders_t *folders, const char *mode, const char *name,
                       const char *text, int status, const char *line, size_t compared) {
    char file_name[128];
    (void)snprintf(file_name, sizeof file_name, "%s.json", name);
    char case_file[PATH_MAX];
    path_of(case_file, sizeof case_file, folders->cases, file_name);
    write_text(case_file, text);
    char *arguments[] = {
        PP_FAKE_CHILD_HARNESS,
        "--mode",
        (char *)mode,
        "--case",
        case_file,
        "--programs",
        (char *)folders->programs,
        "--expected",
        (char *)folders->expected,
        "--template",
        (char *)folders->template_folder,
        "--prefix",
        (char *)folders->prefix,
        "--loader",
        (char *)folders->loader,
        "--logs",
        (char *)folders->logs,
        NULL,
    };
    pp_child_result_t run;
    PP_CHECK(pp_child_run(arguments, environ, NULL, 60U, 65536U, &run));
    const char *output = run.output == NULL ? "" : run.output;
    if (strncmp(output, line, compared) != 0 || !run.exited || run.exit_code != status) {
        (void)fprintf(stderr,
                      "%s: the harness printed \"%s\" and exited with %d, not \"%s\" and %d\n",
                      name, output, run.exit_code, line, status);
        if (run.errors != NULL) {
            (void)fprintf(stderr, "its error output: %s\n", run.errors);
        }
        PP_CHECK(false);
    }
    pp_child_result_free(&run);
}

// Runs the harness as check_case does on a case of the fake program, which gets arguments, JSON
// strings that start with the exit code that it reports, while the case expects expected.
static void check_run(const folders_t *folders, const char *mode, const char *name,
                      const char *arguments_text, int expected, int status, const char *line,
                      size_t compared) {
    char text[256];
    (void)snprintf(text, sizeof text,
                   "{\"program\": \"fake.exe\", \"arguments\": [%s], \"timeout_seconds\": 60, "
                   "\"exit_code\": %d, \"expected\": \"fake.txt\"}\n",
                   arguments_text, expected);
    check_case(folders, mode, name, text, status, line, compared);
}

// Checks that the harness passes the case: its line starts with "PASS <name> (", before its time.
static void check_pass(const folders_t *folders, const char *name, const char *arguments_text,
                       int expected) {
    char head[160];
    (void)snprintf(head, sizeof head, "PASS %s (", name);
    check_run(folders, "single", name, arguments_text, expected, 0, head, strlen(head));
}

// Checks that the harness fails the case with exactly the line given.
static void check_fail(const folders_t *folders, const char *name, const char *arguments_text,
                       int expected, const char *line) {
    check_run(folders, "single", name, arguments_text, expected, 1, line, strlen(line) + 1U);
}

// A code whose low 8 bits are the expected ones fails, and is named in hexadecimal too, while a
// code equal to the expected one passes, and a code of 255 or less is named in decimal alone, as
// the planted case wrong_exit_code reads in CI.
static void whole_exit_code_judged(void) {
    folders_t folders;
    make_folders(&folders);
    check_pass(&folders, "code_0_for_0", "\"0\"", 0);
    check_pass(&folders, "code_3_for_3", "\"3\"", 3);
    check_fail(&folders, "code_256_for_0", "\"256\"", 0,
               "FAIL code_256_for_0: exited with 256, not 0 (Windows exit code 0x100)\n");
    check_fail(&folders, "code_c0000100_for_0", "\"3221225728\"", 0,
               "FAIL code_c0000100_for_0: exited with 3221225728, not 0 (Windows exit code "
               "0xc0000100)\n");
    check_fail(&folders, "code_259_for_3", "\"259\"", 3,
               "FAIL code_259_for_3: exited with 259, not 3 (Windows exit code 0x103)\n");
    check_fail(&folders, "code_3_for_4", "\"3\"", 4, "FAIL code_3_for_4: exited with 3, not 4\n");
    char error[512] = "";
    PP_CHECK(pp_prefix_remove(folders.root, error, sizeof error));
}

// Checks what one mode makes of the lock check. The fake writes the fork's lines only when the
// parent turned the check on in its environment, so the case that passes shows that as well.
static void check_lock_check(const folders_t *folders, const char *mode) {
    char name[32];
    char line[160];
    (void)snprintf(name, sizeof name, "checked_%s", mode);
    (void)snprintf(line, sizeof line, "PASS %s (", name);
    check_run(folders, mode, name, "\"0\"", 0, 0, line, strlen(line));

    (void)snprintf(name, sizeof name, "lock_%s", mode);
    (void)snprintf(line, sizeof line,
                   "FAIL %s: lock check: thread 0024 holds 1 locks too many at the end of NtClose "
                   "(000f)\n",
                   name);
    check_run(folders, mode, name, "\"0\", \"lock\"", 0, 1, line, strlen(line) + 1U);

    (void)snprintf(name, sizeof name, "unchecked_%s", mode);
    (void)snprintf(line, sizeof line, "FAIL %s: Wine did not say that it checks the locks\n", name);
    check_run(folders, mode, name, "\"0\", \"unchecked\"", 0, 1, line, strlen(line) + 1U);
}

// A program that leaves a lock held fails the run in single and in pool mode, with the line of the
// lock check as the reason, and so does a fork that does not say that it checks. The session of
// "jit_not_ready" never reaches the fork, so that case passes without the fork's line.
static void lock_check_judged(void) {
    folders_t folders;
    make_folders(&folders);
    check_lock_check(&folders, "single");
    check_lock_check(&folders, "pool");
    static const char passes[] = "PASS no_session (";
    check_case(&folders, "single", "no_session",
               "{\"session\": \"jit_not_ready\", \"timeout_seconds\": 60}\n", 0, passes,
               sizeof passes - 1U);
    char error[512] = "";
    PP_CHECK(pp_prefix_remove(folders.root, error, sizeof error));
}

// Runs the harness in mode on a case whose second process is second, the JSON object.
static void check_second(const folders_t *folders, const char *mode, const char *name,
                         const char *second, int status, const char *line) {
    char text[512];
    const int length = snprintf(text, sizeof text,
                                "{\"program\": \"fake.exe\", \"arguments\": [\"0\"], "
                                "\"timeout_seconds\": 60, \"exit_code\": 0, \"expected\": "
                                "\"fake.txt\", \"second_process\": %s}\n",
                                second);
    PP_CHECK(length > 0 && (size_t)length < sizeof text);
    check_case(folders, mode, name, text, status, line, strlen(line));
}

// The parent copies the program of the second process into the prefix, unless it is the case's own,
// and gives the child the folder of the expected outputs; the fake child looks for both. A program
// that is not there fails the preparation, and multi mode, which has no session, skips the case.
static void second_process_prepared(void) {
    folders_t folders;
    make_folders(&folders);
    static const char other[] =
        "{\"program\": \"second.exe\", \"exit_code\": 0, \"expected\": \"second.txt\"}";
    check_second(&folders, "single", "other_program", other, 0, "PASS other_program (");
    check_second(&folders, "pool", "other_in_pool_mode", other, 0, "PASS other_in_pool_mode (");
    check_second(&folders, "single", "same_program",
                 "{\"exit_code\": 0, \"expected\": \"second.txt\"}", 0, "PASS same_program (");
    check_second(&folders, "single", "no_program",
                 "{\"program\": \"no.exe\", \"exit_code\": 0, \"expected\": \"second.txt\"}", 2,
                 "ERROR no_program: cannot copy the second program no.exe into the prefix\n");
    check_second(&folders, "multi", "in_multi_mode", other, 3,
                 "SKIP in_multi_mode: it has a display, a memory stub, program_folder, audio, "
                 "input, steam_token, a second process, taken addresses, a refused launch, "
                 "left_behind or stop_at, which needs a session of single or pool mode\n");
    char error[512] = "";
    PP_CHECK(pp_prefix_remove(folders.root, error, sizeof error));
}

// Runs the harness on a case of the fake program that is started under another name, with arguments
// and other members, JSON text.
static void check_launch(const folders_t *folders, const char *name, const char *arguments_text,
                         const char *members, int status, const char *line) {
    char text[512];
    const int length = snprintf(text, sizeof text,
                                "{\"program\": \"fake.exe\", \"launch_as\": \"other.exe\", "
                                "\"arguments\": [%s], \"timeout_seconds\": 60, %s}\n",
                                arguments_text, members);
    PP_CHECK(length > 0 && (size_t)length < sizeof text);
    check_case(folders, "single", name, text, status, line, strlen(line));
}

// The parent puts the program into the prefix under the name of "launch_as" alone, which the fake
// child checks. A case whose program the session refuses passes with the exit code that such a
// program gets and without a line, and with nothing else.
static void other_name_and_refused_launch(void) {
    folders_t folders;
    make_folders(&folders);
    check_launch(&folders, "renamed", "\"0\"", "\"exit_code\": 0, \"expected\": \"fake.txt\"", 0,
                 "PASS renamed (");
    static const char refused[] = "\"launch_refused\": \"launch\"";
    check_launch(&folders, "refused", "\"1\"", refused, 0, "PASS refused (");
    check_launch(&folders, "refused_with_0", "\"0\"", refused, 1,
                 "FAIL refused_with_0: exited with 0, not 1\n");
    check_launch(&folders, "refused_with_a_line", "\"1\", \"line\"", refused, 1,
                 "FAIL refused_with_a_line: ");
    static const char denied[] = "\"launch_refused\": \"start\"";
    check_launch(&folders, "denied", "\"3221225506\"", denied, 0, "PASS denied (");
    check_launch(&folders, "denied_with_1", "\"1\"", denied, 1,
                 "FAIL denied_with_1: exited with 1, not 3221225506");
    char error[512] = "";
    PP_CHECK(pp_prefix_remove(folders.root, error, sizeof error));
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"whole_exit_code_judged", whole_exit_code_judged},
        {"lock_check_judged", lock_check_judged},
        {"second_process_prepared", second_process_prepared},
        {"other_name_and_refused_launch", other_name_and_refused_launch},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
