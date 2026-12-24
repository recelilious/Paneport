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
// It starts a run again, once per case, when the runtime refused the program because the system had
// taken its base, which the fake reports too.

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

// Runs the harness in mode on a case named name, whose file holds text, into run.
static void run_harness(const folders_t *folders, const char *mode, const char *name,
                        const char *text, pp_child_result_t *run) {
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
    PP_CHECK(pp_child_run(arguments, environ, NULL, 60U, 65536U, run));
}

// Runs the harness in mode on a case named name, whose file holds text, and checks that the harness
// exits with status and prints line, of which it compares the first compared bytes.
static void check_case(const folders_t *folders, const char *mode, const char *name,
                       const char *text, int status, const char *line, size_t compared) {
    pp_child_result_t run;
    run_harness(folders, mode, name, text, &run);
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
    check_second(
        &folders, "multi", "in_multi_mode", other, 3,
        "SKIP in_multi_mode: it has a display, a memory stub, program_folder, audio, "
        "input, keep_prefix, steam_token, a second process, taken addresses, a refused "
        "launch, left_behind, stop_at, dock_host, graphics_checks or an exit code above 255, "
        "which needs a session of single or pool mode\n");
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

// Reads the whole text file at path, shorter than size bytes, into text.
static void read_text(const char *path, char *text, size_t size) {
    const int file = open(path, O_RDONLY | O_CLOEXEC);
    PP_CHECK(file >= 0);
    const ssize_t length = read(file, text, size - 1U);
    PP_CHECK(length > 0 && (size_t)length < size - 1U);
    text[length] = '\0';
    PP_CHECK_EQUAL(close(file), 0);
}

// What is wrong with a refused start: no line, and the exit code of the refusal.
#define PP_REFUSED_REASONS                                                                         \
    "the output ends after 0 lines, but line 1 should be = fake: the program's only line; "        \
    "exited with 3221225496, not 0 (Windows exit code 0xc0000018)\n"

// How the line that a restart prints starts, before "run <n> of <runs>".
#define PP_RESTART_HEAD "    restart: "

// Runs the harness in mode on a case of the fake program with these arguments and members, and
// checks its exit status, that it starts the case starts times, that it prints no restart line, or
// one alone, for the run that restarted names as "run <n> of <runs>", and that the line after it
// starts with line.
static void check_restart(const folders_t *folders, const char *mode, const char *name,
                          const char *arguments_text, const char *members, int status,
                          unsigned starts, const char *restarted, const char *line) {
    char text[512];
    const int length = snprintf(text, sizeof text,
                                "{\"program\": \"fake.exe\", \"arguments\": [%s], "
                                "\"timeout_seconds\": 60, %s}\n",
                                arguments_text, members);
    PP_CHECK(length > 0 && (size_t)length < sizeof text);
    pp_child_result_t run;
    run_harness(folders, mode, name, text, &run);
    const char *output = run.output == NULL ? "" : run.output;
    const char *verdict = output;
    const bool noted = strncmp(output, PP_RESTART_HEAD, sizeof PP_RESTART_HEAD - 1U) == 0;
    bool wanted = false;
    if (restarted == NULL) {
        if (!noted) {
            wanted = true;
        }
    } else if (noted &&
               strncmp(output + sizeof PP_RESTART_HEAD - 1U, restarted, strlen(restarted)) == 0) {
        wanted = true;
    }
    if (noted) {
        const char *end = strchr(output, '\n');
        PP_CHECK(end != NULL);
        verdict = end + 1;
    }
    char starts_path[PATH_MAX];
    const int path_length =
        snprintf(starts_path, sizeof starts_path, "%s/%s/fake-starts", folders->logs, name);
    PP_CHECK(path_length > 0 && (size_t)path_length < sizeof starts_path);
    struct stat found;
    PP_CHECK_EQUAL(stat(starts_path, &found), 0);
    // The restart file of the case holds the printed line without its spaces, and only then.
    char note_path[PATH_MAX];
    const int note_length =
        snprintf(note_path, sizeof note_path, "%s/%s/restart.txt", folders->logs, name);
    PP_CHECK(note_length > 0 && (size_t)note_length < sizeof note_path);
    if (noted) {
        char note[8192];
        read_text(note_path, note, sizeof note);
        PP_CHECK_EQUAL(strncmp(output + 4, note, strlen(note)), 0);
        PP_CHECK_EQUAL(strlen(note), (size_t)(verdict - output) - 4U);
    } else {
        PP_CHECK(access(note_path, F_OK) != 0);
    }
    if (!wanted || strncmp(verdict, line, strlen(line)) != 0 ||
        strstr(verdict, "    restart: ") != NULL || !run.exited || run.exit_code != status ||
        found.st_size != (off_t)starts) {
        (void)fprintf(stderr, "%s: the harness printed \"%s\", exited with %d and started %lld\n",
                      name, output, run.exit_code, (long long)found.st_size);
        PP_CHECK(false);
    }
    pp_child_result_free(&run);
}

// A start that the system spoiled by taking the program's base is repeated, once per case: a case
// whose next start runs passes, one that is refused again fails, and another fault with the same
// exit code is not repeated, nor is a case that takes the base itself. The repeated start is no run
// of the case.
static void taken_base_starts_again(void) {
    folders_t folders;
    make_folders(&folders);
    static const char runs_once[] = "\"exit_code\": 0, \"expected\": \"fake.txt\"";
    static const char three[] = "\"exit_code\": 0, \"expected\": \"fake.txt\", \"runs\": 3";
    static const char taken_once[] = "\"3221225496\", \"base_taken_once\"";
    static const char always[] = "\"3221225496\", \"base_taken_always\"";
    static const char first[] = "run 1 of 1 ";
    check_restart(&folders, "single", "once", taken_once, runs_once, 0, 2U, first, "PASS once (");
    check_restart(&folders, "pool", "once_in_pool_mode", taken_once, runs_once, 0, 2U, first,
                  "PASS once_in_pool_mode (");
    check_restart(&folders, "single", "twice", always, runs_once, 1, 2U, first,
                  "FAIL twice: " PP_REFUSED_REASONS);
    check_restart(&folders, "pool", "twice_in_pool_mode", always, runs_once, 1, 2U, first,
                  "FAIL twice_in_pool_mode: " PP_REFUSED_REASONS);
    check_restart(&folders, "single", "other_fault", "\"3221225496\", \"no_line\"", runs_once, 1,
                  1U, NULL, "FAIL other_fault: ");
    check_restart(&folders, "pool", "other_fault_in_pool_mode", "\"3221225496\", \"no_line\"",
                  runs_once, 1, 1U, NULL, "FAIL other_fault_in_pool_mode: ");
    check_restart(&folders, "single", "takes_the_base", "\"0\", \"base_taken_always\"",
                  "\"taken_addresses\": \"image_base\"", 1, 1U, NULL,
                  "FAIL takes_the_base: exited with 0, not 3221225496");
    // Three runs after the refused start, which the starts and the case's line both show.
    check_restart(&folders, "single", "three_runs", taken_once, three, 0, 4U, "run 1 of 3 ",
                  "PASS three_runs (");
    check_restart(&folders, "single", "second_run", "\"3221225496\", \"base_taken_second\"", three,
                  0, 4U, "run 2 of 3 ", "PASS second_run (");
    char error[512] = "";
    PP_CHECK(pp_prefix_remove(folders.root, error, sizeof error));
}

// A refused start that also shows a fault of another kind is not repeated, since the second start
// would hide it: a refused call, a crash record, a report of the lock check, and a child that ended
// by a signal after it wrote its result.
static void other_faults_stay(void) {
    folders_t folders;
    make_folders(&folders);
    static const char *const faults[] = {
        "base_taken_and_a_call",
        "base_taken_and_a_crash",
        "base_taken_and_a_lock",
        "base_taken_and_killed",
    };
    for (size_t index = 0U; index < sizeof faults / sizeof faults[0]; index++) {
        char arguments[96];
        (void)snprintf(arguments, sizeof arguments, "\"3221225496\", \"%s\"", faults[index]);
        char line[96];
        (void)snprintf(line, sizeof line, "FAIL %s: ", faults[index]);
        check_restart(&folders, "single", faults[index], arguments,
                      "\"exit_code\": 0, \"expected\": \"fake.txt\"", 1, 1U, NULL, line);
    }
    char error[512] = "";
    PP_CHECK(pp_prefix_remove(folders.root, error, sizeof error));
}

// Runs the harness in mode on a case of the fake program, which reports the exit code code and gets
// the second argument way, or none for NULL, with the members, and checks its status and line.
static void check_way(const folders_t *folders, const char *mode, const char *name,
                      const char *code, const char *way, const char *members, int status,
                      const char *line) {
    char text[512];
    const int length = snprintf(text, sizeof text,
                                "{\"program\": \"fake.exe\", \"arguments\": [\"%s\"%s%s%s], "
                                "\"timeout_seconds\": 60, \"expected\": \"fake.txt\", %s}\n",
                                code, way == NULL ? "" : ", \"", way == NULL ? "" : way,
                                way == NULL ? "" : "\"", members);
    PP_CHECK(length > 0 && (size_t)length < sizeof text);
    check_case(folders, mode, name, text, status, line, strlen(line));
}

// A case with graphics_checks fails for an error of the graphics layer, which the line names, and
// passes without one; the same line fails no other case.
static void graphics_checks_judged(void) {
    folders_t folders;
    make_folders(&folders);
    static const char checked[] = "\"exit_code\": 0, \"graphics_checks\": true";
    check_way(&folders, "single", "quiet", "0", NULL, checked, 0, "PASS quiet (");
    check_way(&folders, "single", "error", "0", "graphics_error", checked, 1,
              "FAIL error: the graphics layer reported: err:   the fake graphics error\n");
    check_way(&folders, "pool", "error_in_pool_mode", "0", "graphics_error", checked, 1,
              "FAIL error_in_pool_mode: the graphics layer reported: err:   ");
    check_way(&folders, "single", "unchecked_graphics", "0", "graphics_error", "\"exit_code\": 0",
              0, "PASS unchecked_graphics (");
    char error[512] = "";
    PP_CHECK(pp_prefix_remove(folders.root, error, sizeof error));
}

#define PP_DEVICE_MEMBERS                                                                          \
    "\"exit_code\": 0, \"program_folder\": true, \"device_like\": \"captured\", "                  \
    "\"pool_mib\": 512, \"runs\": 3"

// The first run is compared with "expected" and every later one with "expected_later".
static void later_runs_compared(void) {
    folders_t folders;
    make_folders(&folders);
    char path[PATH_MAX];
    path_of(path, sizeof path, folders.expected, "later.txt");
    write_text(path, "= fake: what a later run prints\n");
    check_way(&folders, "pool", "same_each_run", "0", NULL, PP_DEVICE_MEMBERS, 0,
              "PASS same_each_run (");
    check_way(&folders, "pool", "finds_the_save", "0", "later_line",
              PP_DEVICE_MEMBERS ", \"expected_later\": \"later.txt\"", 0, "PASS finds_the_save (");
    check_way(&folders, "pool", "save_lost", "0", NULL,
              PP_DEVICE_MEMBERS ", \"expected_later\": \"later.txt\"", 1,
              "FAIL save_lost: run 2 of 3: line 1 differs: expected = fake: what a later run "
              "prints, printed fake: the program's only line\n");
    // The first run is not compared with the later output.
    check_way(&folders, "pool", "first_run_too_late", "0", "later_line", PP_DEVICE_MEMBERS, 1,
              "FAIL first_run_too_late: run 2 of 3: line 1 differs: expected = fake: the "
              "program's only line");
    char error[512] = "";
    PP_CHECK(pp_prefix_remove(folders.root, error, sizeof error));
}

// A later output that cannot be read is an error of the case before its first run.
static void later_output_missing_named(void) {
    folders_t folders;
    make_folders(&folders);
    check_way(&folders, "pool", "no_later", "0", NULL,
              PP_DEVICE_MEMBERS ", \"expected_later\": \"none.txt\"", 2,
              "ERROR no_later: none.txt: cannot open ");
    char path[PATH_MAX];
    path_of(path, sizeof path, folders.expected, "broken.txt");
    write_text(path, "no marker\n");
    check_way(&folders, "pool", "broken_later", "0", NULL,
              PP_DEVICE_MEMBERS ", \"expected_later\": \"broken.txt\"", 2,
              "ERROR broken_later: broken.txt: line 1: ");
    path_of(path, sizeof path, folders.logs, "no_later/run-result.txt");
    PP_CHECK(access(path, F_OK) != 0);
    char error[512] = "";
    PP_CHECK(pp_prefix_remove(folders.root, error, sizeof error));
}

#define PP_CRASH_MEMBERS "\"exit_code\": \"0xC0000005\", \"unhandled_exception\": true"

// A case with unhandled_exception wants Wine's report of one, once, and is judged for everything
// else as any case is.
static void unhandled_exception_judged(void) {
    folders_t folders;
    make_folders(&folders);
    static const char crash[] = "3221225477";
    check_way(&folders, "single", "reported", crash, "unhandled", PP_CRASH_MEMBERS, 0,
              "PASS reported (");
    check_way(&folders, "pool", "missing_in_pool_mode", crash, "unimplemented", PP_CRASH_MEMBERS, 0,
              "PASS missing_in_pool_mode (");
    check_way(&folders, "single", "no_report", crash, NULL, PP_CRASH_MEMBERS, 1,
              "FAIL no_report: Wine reported no unhandled exception\n");
    check_way(&folders, "single", "reported_twice", crash, "unhandled_twice", PP_CRASH_MEMBERS, 1,
              "FAIL reported_twice: Wine reported a second one: wine: Unhandled ");
    check_way(&folders, "single", "other_code", "1", "unhandled", PP_CRASH_MEMBERS, 1,
              "FAIL other_code: exited with 1, not 3221225477");
    check_way(&folders, "single", "lock_held", crash, "unhandled_and_a_lock", PP_CRASH_MEMBERS, 1,
              "FAIL lock_held: lock check: ");
    check_way(&folders, "single", "call_refused", crash, "unhandled_and_a_call", PP_CRASH_MEMBERS,
              1, "FAIL call_refused: the trap refused 1 call");
    check_way(&folders, "single", "not_wanted", "0", "unhandled", "\"exit_code\": 0", 1,
              "FAIL not_wanted: Wine reported: wine: Unhandled ");
    char error[512] = "";
    PP_CHECK(pp_prefix_remove(folders.root, error, sizeof error));
}

// Wine's line for a call of a function that it lacks fails a case that does not want it.
static void missing_function_judged(void) {
    folders_t folders;
    make_folders(&folders);
    check_way(&folders, "single", "not_wanted", "0", "unimplemented", "\"exit_code\": 0", 1,
              "FAIL not_wanted: Wine reported: wine: Unimplemented function ");
    check_way(&folders, "pool", "not_wanted_in_pool_mode", "0", "unimplemented", "\"exit_code\": 0",
              1, "FAIL not_wanted_in_pool_mode: Wine reported: wine: Unimplemented function ");
    char error[512] = "";
    PP_CHECK(pp_prefix_remove(folders.root, error, sizeof error));
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"whole_exit_code_judged", whole_exit_code_judged},
        {"lock_check_judged", lock_check_judged},
        {"second_process_prepared", second_process_prepared},
        {"other_name_and_refused_launch", other_name_and_refused_launch},
        {"taken_base_starts_again", taken_base_starts_again},
        {"other_faults_stay", other_faults_stay},
        {"graphics_checks_judged", graphics_checks_judged},
        {"later_runs_compared", later_runs_compared},
        {"later_output_missing_named", later_output_missing_named},
        {"unhandled_exception_judged", unhandled_exception_judged},
        {"missing_function_judged", missing_function_judged},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
