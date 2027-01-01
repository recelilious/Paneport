// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The runtime harness (docs/design/runtime-macos-harness.md section 5): runs one case of
// tests/runtime and compares what the program printed with its expected output.
// eng/mac/run-harness.sh runs each case in a fresh harness process.
//
//   paneport_harness --case <file> --programs <folder> --expected <folder> --prefix <folder>
//                    --loader <file> --logs <folder> [--mode single|pool|multi]
//                    [--template <folder>] [--address-map small|small-unbounded|phone]
//
// Both modes copy the program into the prefix's drive C:, at C:\paneport-tests, and run it as
// C:\paneport-tests\<program> with the case's arguments and variables, once for each of the
// case's runs, which stop at the first that fails.
//
// - single, the default: before each run the harness makes the prefix a fresh copy of the
//   template prefix, then starts itself in the child role of single_child.h, which runs the
//   program in its own process through the native host's session API and writes the program's
//   exit code into its result file (run_result.h). The session cases run in this mode only.
//   Every path that single mode takes is absolute.
// - multi: Wine as upstream runs it. The harness starts Wine's loader on the program as a child
//   process, with WINEPREFIX naming the prefix, and the runs share the prefix. A session case
//   is skipped.
//
// "--address-map" gives the child of pool mode the small or the phone's address map of
// address_map.h, or the planted one whose session must not start; the other modes refuse it.
//
// It prints one line: "PASS <case> (<seconds> s)", with ", <n> runs" after the seconds for a
// case of more than one run; "FAIL <case>: <why>", which names the failed run in such a case; or
// "SKIP <case>: <why>". In single and pool mode a run that failed because the system had taken the
// base of a program without relocations before the host could reserve it is started again, once per
// case, and a line that starts with "    restart: " says so before the case's line, and
// <logs>/<case>/restart.txt holds that line without its spaces.
//
// It writes the last run's output, its error output and the result into <logs>/<case>/, and exits
// with 0 when the case passed, 1 when it failed, 2 when it could not run and 3 when it was skipped.
//
// The child role, which only the harness itself starts:
//
//   paneport_harness --run-single <case file> --prefix <folder> --runtime <folder> --logs <folder>
//                    [--jit pool] [--address-map small|small-unbounded|phone]
//                    [--shader-cache <folder>]
//                    [--expected <folder>]

#include <errno.h>
#include <fcntl.h>
#include <inttypes.h>
#include <limits.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

#include "address_map.h"
#include "audio_capture.h"
#include "case_file.h"
#include "child.h"
#include "crash_copy.h"
#include "expected.h"
#include "prefix.h"
#include "run_result.h"
#include "shader_cache.h"
#include "single_child.h"
#include "volume.h"

#define PP_HARNESS_OUTPUT_LIMIT ((size_t)4U * 1024U * 1024U)
#define PP_HARNESS_ERROR_SIZE 512U
#define PP_HARNESS_REASONS_SIZE 4096U

extern char **environ;

typedef struct options_t {
    const char *case_path;
    const char *programs;
    // The folder of the i686 build, which a case with "architecture" or "companions_architecture"
    // as "x86" needs.
    const char *programs_x86;
    const char *expected;
    const char *prefix;
    const char *loader;
    const char *logs;
    const char *mode;
    const char *template_folder;
    const char *run_single;
    const char *runtime;
    // "pool" when the child gets its code memory from the JIT code pool; the parent passes it
    // to the child in pool mode.
    const char *jit;
    // "small", "small-unbounded" or "phone" for the child's address map in pool mode, which the
    // parent passes on to the child; NULL for the process's own map.
    const char *address_map;
    // The folder that the child gives its session as shader_cache_folder, which the parent passes
    // on to it for a case with "shader_cache"; NULL for no shader cache.
    const char *shader_cache;
    // The harness's own path, as it was started, which single mode starts its children with.
    const char *self;
} options_t;

static int usage(void) {
    (void)fprintf(stderr, "usage: paneport_harness --case <file> --programs <folder> --expected "
                          "<folder> --prefix <folder> --loader <file> --logs <folder> "
                          "[--programs-x86 <folder>] [--mode single|pool|multi] "
                          "[--template <folder>] "
                          "[--address-map small|small-unbounded|phone]\n");
    return 2;
}

// The member of options that an option of the command line sets, or NULL for an unknown one.
static const char **option_slot(options_t *options, const char *name) {
    if (strcmp(name, "--case") == 0) {
        return &options->case_path;
    }
    if (strcmp(name, "--programs") == 0) {
        return &options->programs;
    }
    if (strcmp(name, "--programs-x86") == 0) {
        return &options->programs_x86;
    }
    if (strcmp(name, "--expected") == 0) {
        return &options->expected;
    }
    if (strcmp(name, "--prefix") == 0) {
        return &options->prefix;
    }
    if (strcmp(name, "--loader") == 0) {
        return &options->loader;
    }
    if (strcmp(name, "--logs") == 0) {
        return &options->logs;
    }
    if (strcmp(name, "--mode") == 0) {
        return &options->mode;
    }
    if (strcmp(name, "--template") == 0) {
        return &options->template_folder;
    }
    if (strcmp(name, "--run-single") == 0) {
        return &options->run_single;
    }
    if (strcmp(name, "--runtime") == 0) {
        return &options->runtime;
    }
    if (strcmp(name, "--jit") == 0) {
        return &options->jit;
    }
    if (strcmp(name, "--address-map") == 0) {
        return &options->address_map;
    }
    if (strcmp(name, "--shader-cache") == 0) {
        return &options->shader_cache;
    }
    return NULL;
}

static bool read_options(int argc, char *const *argv, options_t *options) {
    memset(options, 0, sizeof *options);
    options->mode = "single";
    options->self = argv[0];
    for (int index = 1; index + 1 < argc; index += 2) {
        const char **slot = option_slot(options, argv[index]);
        if (slot == NULL) {
            return false;
        }
        *slot = argv[index + 1];
    }
    return argc % 2 == 1;
}

// Whether the options hold what a run of a case needs; the child role needs fewer.
static bool has_case_options(const options_t *options) {
    const char *const required[] = {
        options->case_path, options->programs, options->expected,
        options->prefix,    options->loader,   options->logs,
    };
    for (size_t index = 0; index < sizeof required / sizeof required[0]; index++) {
        if (required[index] == NULL) {
            return false;
        }
    }
    return true;
}

// The case's name: its file name without the folder and without .json.
static void case_name(const char *path, char *name, size_t size) {
    const char *slash = strrchr(path, '/');
    const char *start = slash == NULL ? path : slash + 1;
    (void)snprintf(name, size, "%s", start);
    size_t length = strlen(name);
    if (length > 5U && strcmp(name + length - 5U, ".json") == 0) {
        name[length - 5U] = '\0';
    }
}

// Writes base/name into out; fails when it does not fit.
static bool join(char *out, size_t size, const char *base, const char *name) {
    int length = snprintf(out, size, "%s/%s", base, name);
    if (length <= 0) {
        return false;
    }
    return (size_t)length < size;
}

static bool make_folder(const char *path) {
    if (mkdir(path, 0755) == 0) {
        return true;
    }
    return errno == EEXIST;
}

static bool write_file(const char *path, const char *data, size_t length) {
    FILE *file = fopen(path, "wb");
    if (file == NULL) {
        return false;
    }
    bool written = true;
    if (length > 0U && fwrite(data, 1U, length, file) != length) {
        written = false;
    }
    if (fclose(file) != 0) {
        written = false;
    }
    return written;
}

static bool copy_file(const char *source, const char *target) {
    int input = open(source, O_RDONLY | O_CLOEXEC);
    if (input < 0) {
        return false;
    }
    int output = open(target, O_WRONLY | O_CREAT | O_TRUNC | O_CLOEXEC, 0755);
    bool copied = output >= 0;
    char buffer[65536];
    while (copied) {
        ssize_t count = read(input, buffer, sizeof buffer);
        if (count == 0) {
            break;
        }
        if (count < 0 || write(output, buffer, (size_t)count) != count) {
            copied = false;
        }
    }
    (void)close(input);
    if (output >= 0 && close(output) != 0) {
        copied = false;
    }
    return copied;
}

static void add_reason(char *reasons, const char *reason) {
    size_t used = strlen(reasons);
    (void)snprintf(reasons + used, PP_HARNESS_REASONS_SIZE - used, "%s%s", used == 0U ? "" : "; ",
                   reason);
}

// Copies a program of the programs folder into the folder of the prefix, as staged. Says which one,
// in error, when it cannot.
static bool stage_file(const char *programs, const char *name, const char *folder,
                       const char *staged, const char *role, char *error) {
    char source[PATH_MAX];
    char target[PATH_MAX];
    if (!join(source, sizeof source, programs, name) ||
        !join(target, sizeof target, folder, staged)) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE, "a path is too long");
        return false;
    }
    if (!copy_file(source, target)) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE, "cannot copy %s%s into the prefix", role,
                       name);
        return false;
    }
    return true;
}

// Puts the program, under the name that it is started by, its companions and another program for
// the second process into the prefix and returns their folder there, the working folder of the run.
static bool stage_program(const options_t *options, const pp_case_t *test, char *folder,
                          size_t folder_size, char *error) {
    char drive[PATH_MAX];
    const char *programs =
        test->architecture == PP_CASE_X86 ? options->programs_x86 : options->programs;
    if (programs == NULL) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE,
                       "the case runs a 32-bit program, which needs --programs-x86");
        return false;
    }
    if (!join(drive, sizeof drive, options->prefix, "drive_c") ||
        !join(folder, folder_size, drive, "paneport-tests")) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE, "a path is too long");
        return false;
    }
    struct stat status;
    if (stat(drive, &status) != 0 || !S_ISDIR(status.st_mode)) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE,
                       "the prefix has no drive_c; eng/mac/run-harness.sh prepares it");
        return false;
    }
    if (!make_folder(folder)) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE, "cannot copy %s into the prefix",
                       test->program);
        return false;
    }
    if (!stage_file(programs, test->program, folder, pp_case_launch_name(test), "", error)) {
        return false;
    }
    const char *companion_programs =
        test->companions_architecture == PP_CASE_X86 ? options->programs_x86 : options->programs;
    if (test->companion_count > 0U && companion_programs == NULL) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE,
                       "the case has a 32-bit companion, which needs --programs-x86");
        return false;
    }
    for (size_t index = 0; index < test->companion_count; index++) {
        const char *name = test->companions[index];
        if (!stage_file(companion_programs, name, folder, name, "the companion ", error)) {
            return false;
        }
    }
    const char *second = test->second_process.program;
    if (second != NULL) {
        return stage_file(programs, second, folder, second, "the second program ", error);
    }
    return true;
}

// Prints the note of a detach that failed and still counted as done, as a line that starts with
// four spaces: eng/mac/run-harness.sh prints it under the case's line, so that the log shows how
// often it happens.
static void print_volume_note(const pp_volume_t *volume) {
    if (volume->note[0] != '\0') {
        (void)printf("    volume: %s\n", volume->note);
    }
}

// Mounts the case-sensitive volume of a case with "case_sensitive_volume" at the folder below the
// program's folder in the prefix, where the program finds it as C:\paneport-tests\volume. The
// failed tries that were repeated are printed, as the note of a detach is.
static bool attach_volume(const char *program_folder, pp_volume_t *volume, char *error) {
    char mount_point[PATH_MAX];
    if (!join(mount_point, sizeof mount_point, program_folder, PP_VOLUME_FOLDER)) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE, "a path is too long");
        return false;
    }
    const bool attached =
        pp_volume_attach(volume, PP_VOLUME_TOOL, mount_point, error, PP_HARNESS_ERROR_SIZE);
    (void)fputs(volume->retries, stdout);
    return attached;
}

// --- Judging a run ---------------------------------------------------------------------------

static void compare_output(const pp_case_t *test, const pp_expected_t *expected,
                           const pp_child_result_t *run, char *reasons) {
    pp_comparison_t comparison;
    const char *output = run->output == NULL ? "" : run->output;
    if (test->has_image || test->frame_rate_cap != 0U) {
        // The program's lines of varying values are not in the expected output.
        pp_expected_compare_ignoring(expected, output, run->output_length, PP_CASE_IGNORED_PREFIX,
                                     &comparison);
    } else {
        pp_expected_compare(expected, output, run->output_length, &comparison);
    }
    if (!comparison.matches) {
        add_reason(reasons, comparison.message);
    }
}

// Wine's report of an unhandled exception in the error output: a fault of any case but one with
// unhandled_exception, which wants exactly one.
static void report_unhandled(const pp_case_t *test, const pp_child_result_t *run, char *reasons) {
    const char *errors = run->errors == NULL ? "" : run->errors;
    char line[512];
    char reason[600];
    if (!test->unhandled_exception) {
        if (pp_wine_reported_unhandled(errors, run->errors_length, line, sizeof line)) {
            (void)snprintf(reason, sizeof reason, "Wine reported: %s", line);
            add_reason(reasons, reason);
        }
        return;
    }
    if (!pp_wine_reported_unhandled(errors, run->errors_length, line, sizeof line)) {
        add_reason(reasons, "Wine reported no unhandled exception");
    } else if (pp_wine_reported_unhandled_again(errors, run->errors_length, line, sizeof line)) {
        (void)snprintf(reason, sizeof reason, "Wine reported a second one: %s", line);
        add_reason(reasons, reason);
    }
}

// What the error output of a run must and must not hold, and the streams that were cut.
static void report_streams(const pp_case_t *test, const pp_child_result_t *run, char *reasons) {
    report_unhandled(test, run, reasons);
    // A case with FEX_DISKCACHEVALIDATION compiles every block that FEX's cache has, and FEX says
    // this about one that differs.
    if (pp_errors_contain(run->errors == NULL ? "" : run->errors, run->errors_length,
                          "DiskCache: validate ")) {
        add_reason(reasons, "FEX's cache of blocks holds code that differs from a new translation, "
                            "as the error output says after \"DiskCache: validate\"");
    }
    for (size_t index = 0; index < test->error_contains_count; index++) {
        if (!pp_errors_contain(run->errors == NULL ? "" : run->errors, run->errors_length,
                               test->error_contains[index])) {
            char reason[600];
            (void)snprintf(reason, sizeof reason, "the error output does not hold \"%s\"%s",
                           test->error_contains[index],
                           run->errors_truncated ? " (the error output was cut)" : "");
            add_reason(reasons, reason);
        }
    }
    if (run->output_truncated) {
        add_reason(reasons, "the output went past 4 MiB and was cut");
    }
    if (run->errors_truncated) {
        add_reason(reasons, "the error stream went past 4 MiB and only its last 4 MiB were kept, "
                            "so a report of Wine's in the part that was cut would be missed");
    }
}

static void judge_multi(const pp_case_t *test, const pp_expected_t *expected,
                        const pp_child_result_t *run, char *reasons) {
    compare_output(test, expected, run, reasons);
    if (run->timed_out || !run->exited) {
        add_reason(reasons, run->message);
    } else if ((uint32_t)run->exit_code != test->exit_code) {
        char reason[96];
        (void)snprintf(reason, sizeof reason, "exited with %d, not %u", run->exit_code,
                       (unsigned)test->exit_code);
        add_reason(reasons, reason);
    }
    report_streams(test, run, reasons);
}

// What one run of single mode left: how the harness child ended, with its output and error
// output, and the result that it wrote, if it wrote one.
typedef struct single_run_t {
    pp_child_result_t child;
    pp_run_result_t result;
    bool result_read;
    char result_error[PP_HARNESS_ERROR_SIZE];
    // The name of the crash record that the run left in the case's log folder, or "".
    char crash_record[PP_CRASH_COPY_NAME_SIZE];
} single_run_t;

// Appends text to a reason of PP_HARNESS_REASONS_SIZE bytes, cut where it would not fit.
static void append_text(char *reason, const char *separator, const char *text) {
    const size_t used = strlen(reason);
    (void)snprintf(reason + used, PP_HARNESS_REASONS_SIZE - used, "%s%s", separator, text);
}

// Adds "<head><item>; <item>...<tail>" to the reasons.
static void add_list(char *reasons, const char *head, const char (*items)[PP_RESULT_TEXT_SIZE],
                     size_t count, const char *tail) {
    char reason[PP_HARNESS_REASONS_SIZE] = "";
    append_text(reason, "", head);
    for (size_t index = 0; index < count; index++) {
        append_text(reason, index == 0U ? "" : "; ", items[index]);
    }
    append_text(reason, "", tail);
    add_reason(reasons, reason);
}

// What the harness child reported about its side of the run, or that it reported nothing.
static void report_child(const pp_case_t *test, const single_run_t *run, char *reasons) {
    const pp_child_result_t *child = &run->child;
    const pp_run_result_t *result = &run->result;
    char reason[PP_HARNESS_ERROR_SIZE + 96U];
    if (!run->result_read) {
        // A child that ran out of time was ended before it could write its result.
        if (child->exited) {
            (void)snprintf(reason, sizeof reason,
                           "the harness child exited with %d and wrote no result: %s",
                           child->exit_code, run->result_error);
            add_reason(reasons, reason);
        } else if (!child->timed_out) {
            (void)snprintf(reason, sizeof reason, "the harness child wrote no result: %s",
                           run->result_error);
            add_reason(reasons, reason);
        }
        return;
    }
    if (result->failure_count > 0U) {
        const char *tail = "";
        if (result->failures_cut) {
            tail = "; and more";
        }
        add_list(reasons, "the harness child found: ", result->failures, result->failure_count,
                 tail);
    }
    if (result->trap_count > 0U) {
        char head[64];
        (void)snprintf(head, sizeof head,
                       "the trap refused %u call%s: ", (unsigned)result->trap_count,
                       result->trap_count == 1U ? "" : "s");
        add_list(reasons, head, result->traps, result->trap_lines,
                 result->trap_count > result->trap_lines ? "; and more" : "");
    }
    // A refused call explains the child's exit with 1 as well (single_child.c).
    const bool explained = (result->failure_count + result->trap_count) > 0U;
    if (child->exited && child->exit_code != 0 && !explained) {
        (void)snprintf(reason, sizeof reason, "the harness child exited with %d", child->exit_code);
        add_reason(reasons, reason);
    }
    if (test->kind == PP_CASE_PROGRAM && !result->has_exit_code && !explained &&
        !child->timed_out) {
        add_reason(reasons, "the harness child reported no exit code for the program");
    }
}

// The lock check's part of a run: its first report, or that the fork did not say that it checks.
// The session of "jit_not_ready" never reaches the fork. A run without a result, or whose error
// output was cut, fails for that, and the fork's line may be missing for the same reason.
static void judge_lock_check(const pp_case_t *test, const single_run_t *run, char *reasons) {
    const pp_child_result_t *child = &run->child;
    const char *errors = child->errors == NULL ? "" : child->errors;
    char line[512];
    if (pp_wine_reported_lock(errors, child->errors_length, line, sizeof line)) {
        add_reason(reasons, line);
    }
    if (test->kind != PP_CASE_JIT_NOT_READY && run->result_read && !child->errors_truncated &&
        !pp_errors_contain(errors, child->errors_length, PP_LOCK_CHECK_LINE)) {
        add_reason(reasons, "Wine did not say that it checks the locks");
    }
}

// Judges a run of single mode: the same comparison and reports of Wine as in multi mode, the
// program's whole exit code, the lock check, then what the harness child found.
static void judge_single(const pp_case_t *test, const pp_expected_t *expected,
                         const single_run_t *run, char *reasons) {
    const pp_child_result_t *child = &run->child;
    if (test->kind == PP_CASE_PROGRAM) {
        compare_output(test, expected, child, reasons);
    }
    if (child->timed_out) {
        add_reason(reasons, child->message);
    } else if (!child->exited) {
        char reason[96];
        (void)snprintf(reason, sizeof reason, "the harness child ended by signal %d",
                       child->signal);
        add_reason(reasons, reason);
    } else if (test->kind == PP_CASE_PROGRAM && run->result_read && run->result.has_exit_code) {
        char reason[128];
        if (!pp_run_result_exit_code_matches(run->result.exit_code, test->exit_code, reason,
                                             sizeof reason)) {
            add_reason(reasons, reason);
        }
    }
    report_streams(test, child, reasons);
    judge_lock_check(test, run, reasons);
    const char *errors = child->errors == NULL ? "" : child->errors;
    char line[512];
    if (pp_case_checks_graphics(test) &&
        pp_graphics_reported_error(errors, child->errors_length, line, sizeof line)) {
        char reason[600];
        (void)snprintf(reason, sizeof reason, "the graphics layer reported: %s", line);
        add_reason(reasons, reason);
    }
    report_child(test, run, reasons);
}

// --- The logs and the case's line --------------------------------------------------------------

static bool write_log(const char *folder, const char *name, const char *data, size_t length) {
    char path[PATH_MAX];
    if (!join(path, sizeof path, folder, name)) {
        return false;
    }
    return write_file(path, data, length);
}

static bool write_logs(const options_t *options, const char *name, const pp_child_result_t *run,
                       const char *summary) {
    char folder[PATH_MAX];
    if (!join(folder, sizeof folder, options->logs, name) || !make_folder(options->logs) ||
        !make_folder(folder)) {
        return false;
    }
    bool written = write_log(folder, "stdout.txt", run->output, run->output_length);
    if (!write_log(folder, "stderr.txt", run->errors, run->errors_length)) {
        written = false;
    }
    if (!write_log(folder, "result.txt", summary, strlen(summary))) {
        written = false;
    }
    return written;
}

// Prints the case's line and writes its logs, those of the last run. Returns 0 when the case
// passed and 1 when it failed.
static int report(const options_t *options, const char *name, const pp_case_t *test,
                  unsigned runs_done, double seconds, const char *reasons,
                  const pp_child_result_t *run) {
    char summary[PP_HARNESS_REASONS_SIZE + 128U];
    bool passed = reasons[0] == '\0';
    if (passed && test->runs == 1U) {
        (void)snprintf(summary, sizeof summary, "PASS %s (%.1f s)\n", name, seconds);
    } else if (passed) {
        (void)snprintf(summary, sizeof summary, "PASS %s (%.1f s, %u runs)\n", name, seconds,
                       test->runs);
    } else if (test->runs == 1U) {
        (void)snprintf(summary, sizeof summary, "FAIL %s: %s\n", name, reasons);
    } else {
        (void)snprintf(summary, sizeof summary, "FAIL %s: run %u of %u: %s\n", name, runs_done,
                       test->runs, reasons);
    }
    (void)fputs(summary, stdout);
    if (!write_logs(options, name, run, summary)) {
        (void)printf("ERROR %s: cannot write the logs into %s\n", name, options->logs);
    }
    if (passed) {
        return 0;
    }
    return 1;
}

// --- Multi mode ------------------------------------------------------------------------------

static int run_multi(const options_t *options, const char *name, const pp_case_t *test,
                     const pp_expected_t *expected) {
    char error[PP_HARNESS_ERROR_SIZE];
    char folder[PATH_MAX];
    char windows_path[PATH_MAX];
    if (!stage_program(options, test, folder, sizeof folder, error) ||
        snprintf(windows_path, sizeof windows_path, "C:\\paneport-tests\\%s",
                 pp_case_launch_name(test)) <= 0) {
        (void)printf("ERROR %s: %s\n", name, error);
        return 2;
    }
    pp_volume_t volume;
    memset(&volume, 0, sizeof volume);
    if (test->case_sensitive_volume && !attach_volume(folder, &volume, error)) {
        (void)printf("ERROR %s: %s\n", name, error);
        return 2;
    }

    char *arguments[PP_CASE_MAX_ARGUMENTS + 3U];
    arguments[0] = (char *)options->loader;
    arguments[1] = windows_path;
    for (size_t index = 0; index < test->argument_count; index++) {
        arguments[index + 2U] = test->arguments[index];
    }
    arguments[test->argument_count + 2U] = NULL;
    char *prefix_variable = NULL;
    char **environment = pp_case_environment(test, environ, options->prefix, &prefix_variable);
    pp_child_result_t run;
    memset(&run, 0, sizeof run);
    bool started = environment != NULL;
    if (!started) {
        (void)snprintf(run.message, sizeof run.message, "out of memory");
    }
    // The runs stop at the first that fails, and the logs hold the last run.
    char reasons[PP_HARNESS_REASONS_SIZE] = "";
    unsigned runs_done = 0;
    double seconds = 0.0;
    while (started && runs_done < test->runs && reasons[0] == '\0') {
        pp_child_result_free(&run);
        started = pp_child_run(arguments, environment, folder, test->timeout_seconds,
                               PP_HARNESS_OUTPUT_LIMIT, &run);
        if (started) {
            runs_done++;
            seconds += run.seconds;
            judge_multi(test, expected, &run, reasons);
        }
    }
    free((void *)environment);
    free(prefix_variable);
    // The volume goes before the verdict, so that no run leaves a mounted image behind.
    if (test->case_sensitive_volume &&
        !pp_volume_detach(&volume, PP_VOLUME_TOOL, error, sizeof error)) {
        (void)printf("ERROR %s: %s\n", name, error);
        pp_child_result_free(&run);
        return 2;
    }
    print_volume_note(&volume);
    if (!started) {
        (void)printf("ERROR %s: %s\n", name, run.message);
        pp_child_result_free(&run);
        return 2;
    }
    const int status = report(options, name, test, runs_done, seconds, reasons, &run);
    pp_child_result_free(&run);
    return status;
}

// Whether the mode is pool mode: single mode with the JIT code pool.
static bool is_pool_mode(const options_t *options) { return strcmp(options->mode, "pool") == 0; }

// A case that "modes" does not place in this mode, a session case in multi mode, which has no
// session API, or a case of pool mode in another mode: its line says so, and so does its log.
static int skip(const options_t *options, const char *name, const pp_case_t *test) {
    char summary[512];
    if (!pp_case_runs_in_mode(test, options->mode)) {
        (void)snprintf(summary, sizeof summary, "SKIP %s: the case runs in %s mode only\n", name,
                       pp_case_modes_text(test->modes));
    } else if (pp_case_needs_pool(test) && !is_pool_mode(options)) {
        (void)snprintf(
            summary, sizeof summary,
            "SKIP %s: the case has pool_mib, pool_check or memory_tier, so it runs in pool mode "
            "only\n",
            name);
    } else if (pp_case_needs_session(test)) {
        (void)snprintf(
            summary, sizeof summary,
            "SKIP %s: it has a display, a memory stub, program_folder, audio, input, "
            "keep_prefix, steam_token, a second process, taken addresses, a refused launch, "
            "left_behind, stop_at, dock_host, graphics_checks or an exit code above 255, which "
            "needs a session of single or pool mode\n",
            name);
    } else {
        (void)snprintf(summary, sizeof summary,
                       "SKIP %s: %s is a session case, which runs in single mode only\n", name,
                       pp_case_kind_name(test->kind));
    }
    (void)fputs(summary, stdout);
    pp_child_result_t nothing;
    memset(&nothing, 0, sizeof nothing);
    if (!write_logs(options, name, &nothing, summary)) {
        (void)printf("ERROR %s: cannot write the logs into %s\n", name, options->logs);
    }
    return 3;
}

// --- Single mode -----------------------------------------------------------------------------

// What the runs of single mode share: the harness's own path and Wine's install folder for the
// child's command line, the case's log folder, and the result file in it.
typedef struct single_t {
    char self[PATH_MAX];
    char runtime[PATH_MAX];
    char logs[PATH_MAX];
    char result[PATH_MAX];
    // The file that says that a run of the case started again.
    char restart[PATH_MAX];
    // The case's shader cache folder, or "" for a case without one.
    char shader_cache[PATH_MAX];
} single_t;

// Writes the folder that holds path into folder, which may be path itself.
static bool parent_folder(const char *path, char *folder, size_t size) {
    const char *slash = strrchr(path, '/');
    if (slash == NULL || slash == path) {
        return false;
    }
    const size_t length = (size_t)(slash - path);
    if (length >= size) {
        return false;
    }
    memmove(folder, path, length);
    folder[length] = '\0';
    return true;
}

// Prepares what the runs of single mode share. The child gets absolute paths only, because it
// runs in the program's folder.
static bool prepare_single(const options_t *options, const char *name, single_t *single,
                           char *error) {
    const char *const paths[] = {
        options->case_path, options->prefix, options->template_folder,
        options->loader,    options->logs,   options->expected,
    };
    for (size_t index = 0; index < sizeof paths / sizeof paths[0]; index++) {
        if (paths[index] == NULL || paths[index][0] != '/') {
            (void)snprintf(error, PP_HARNESS_ERROR_SIZE,
                           "single mode needs --template, and absolute paths for --case, "
                           "--prefix, --template, --loader, --logs and --expected");
            return false;
        }
    }
    if (strchr(options->self, '/') == NULL || realpath(options->self, single->self) == NULL) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE,
                       "single mode needs the harness started by its path, which it starts its "
                       "children with");
        return false;
    }
    // Wine's install is the folder above the loader's bin/, and holds lib/wine.
    if (!parent_folder(options->loader, single->runtime, sizeof single->runtime) ||
        !parent_folder(single->runtime, single->runtime, sizeof single->runtime)) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE,
                       "the loader is not in the bin folder of Wine's install");
        return false;
    }
    if (!join(single->logs, sizeof single->logs, options->logs, name) ||
        !join(single->result, sizeof single->result, single->logs, PP_RESULT_FILE) ||
        !join(single->restart, sizeof single->restart, single->logs, "restart.txt") ||
        !make_folder(options->logs) || !make_folder(single->logs)) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE, "cannot make the log folder of the case");
        return false;
    }
    // An earlier run of the harness may have left one; the file is to belong to this run alone.
    if (unlink(single->restart) != 0 && errno != ENOENT) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE, "cannot remove the last run's restart file");
        return false;
    }
    return true;
}

// Checks the shader cache folder after run number: the first run must leave a compiled library in
// it, and every later run the same files with the same sizes and modification times, which shows
// that it found the entries instead of writing them anew. first holds what the first run left.
// Adds a reason when the check fails.
static void judge_shader_cache(const single_t *single, unsigned number, pp_shader_cache_t *first,
                               char *reasons) {
    char error[PP_HARNESS_ERROR_SIZE];
    pp_shader_cache_t now;
    if (!pp_shader_cache_read(single->shader_cache, &now, error, sizeof error)) {
        add_reason(reasons, error);
        return;
    }
    if (number == 1U) {
        if (pp_shader_cache_has_library(single->shader_cache, &now)) {
            *first = now;
            return;
        }
        add_reason(reasons, "the first run left no compiled library in the shader cache");
    } else if (!pp_shader_cache_same(first, &now, error, sizeof error)) {
        add_reason(reasons, error);
    }
    pp_shader_cache_free(&now);
}

// Makes the staged program and its folder read-only, or writable again. The folder of test programs
// in the signed app bundle is read-only on a device. A device-like case makes its folder read-only
// for the child, and writable again afterwards, so that the next run can stage the program anew and
// the prefix can be removed.
static bool set_program_folder_writable(const pp_case_t *test, const char *folder, bool writable,
                                        char *error) {
    char program[PATH_MAX];
    if (!join(program, sizeof program, folder, pp_case_launch_name(test))) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE, "a path is too long");
        return false;
    }
    mode_t mode = 0555;
    if (writable) {
        mode = 0755;
    }
    if (chmod(program, mode) != 0 || chmod(folder, mode) != 0) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE, "cannot change the permissions of %s", folder);
        return false;
    }
    return true;
}

// One run of single mode: a fresh copy of the template prefix with the program in it, and a harness
// child that runs it. The runs after the first of a device-like case and of one with keep_prefix
// reuse the prefix that the run before left, and stage the program again. Returns false, with a
// message in error, when the run could not start.
static bool run_single_once(const options_t *options, const single_t *single, const pp_case_t *test,
                            char *const environment[], unsigned number, single_run_t *run,
                            char *error) {
    const bool device = test->device_like != PP_CASE_DEVICE_OFF;
    // The app keeps one prefix for all the launches of a game: the later runs of a device-like case
    // and of one with keep_prefix find what the run before left in it.
    bool reused = false;
    if (device || test->keep_prefix) {
        reused = number > 1U;
    }
    if (!reused && (!pp_prefix_remove(options->prefix, error, PP_HARNESS_ERROR_SIZE) ||
                    !pp_prefix_copy(options->template_folder, options->prefix, error,
                                    PP_HARNESS_ERROR_SIZE))) {
        return false;
    }
    char folder[PATH_MAX];
    const char *directory = NULL;
    if (test->kind == PP_CASE_PROGRAM) {
        if (!stage_program(options, test, folder, sizeof folder, error)) {
            return false;
        }
        directory = folder;
    }
    if (unlink(single->result) != 0 && errno != ENOENT) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE, "cannot remove the last run's result");
        return false;
    }
    // The child gives the host this folder for its crash record, so the record that is there
    // after the run is the run's own.
    if (!pp_crash_copy_clear(single->logs, error, PP_HARNESS_ERROR_SIZE)) {
        return false;
    }
    // In pool mode the child takes its code memory from the JIT code pool; "--jit pool" says so,
    // and "--address-map" goes on to the child as it came. The child judges the second process of a
    // case itself, so it gets the folder of the expected outputs for one.
    char *arguments[] = {
        (char *)single->self,
        "--run-single",
        (char *)options->case_path,
        "--prefix",
        (char *)options->prefix,
        "--runtime",
        (char *)single->runtime,
        "--logs",
        (char *)single->logs,
        NULL,
        NULL,
        NULL,
        NULL,
        NULL,
        NULL,
        NULL,
        NULL,
        NULL,
    };
    size_t next = 9U;
    if (is_pool_mode(options)) {
        arguments[next++] = "--jit";
        arguments[next++] = "pool";
        if (options->address_map != NULL) {
            arguments[next++] = "--address-map";
            arguments[next++] = (char *)options->address_map;
        }
    }
    if (single->shader_cache[0] != '\0') {
        arguments[next++] = "--shader-cache";
        arguments[next++] = (char *)single->shader_cache;
    }
    if (test->has_second_process) {
        arguments[next++] = "--expected";
        arguments[next++] = (char *)options->expected;
    }
    if (device && !set_program_folder_writable(test, folder, false, error)) {
        return false;
    }
    pp_volume_t volume;
    memset(&volume, 0, sizeof volume);
    if (test->case_sensitive_volume && !attach_volume(folder, &volume, error)) {
        return false;
    }
    const bool ran = pp_child_run(arguments, environment, directory, test->timeout_seconds,
                                  PP_HARNESS_OUTPUT_LIMIT, &run->child);
    if (test->case_sensitive_volume &&
        !pp_volume_detach(&volume, PP_VOLUME_TOOL, error, PP_HARNESS_ERROR_SIZE)) {
        return false;
    }
    print_volume_note(&volume);
    if (device && !set_program_folder_writable(test, folder, true, error)) {
        return false;
    }
    if (!ran) {
        (void)snprintf(error, PP_HARNESS_ERROR_SIZE, "%s", run->child.message);
        return false;
    }
    run->result_read = pp_run_result_read(single->result, &run->result, run->result_error,
                                          sizeof run->result_error);
    bool found = false;
    return pp_crash_copy_collect(single->logs, number, &found, run->crash_record,
                                 sizeof run->crash_record, error, PP_HARNESS_ERROR_SIZE);
}

// Deletes the case's shader cache folder, if it made one; a failure goes to the error output.
static void remove_shader_cache(const single_t *single) {
    char error[PP_HARNESS_ERROR_SIZE];
    if (single->shader_cache[0] != '\0' &&
        !pp_prefix_remove(single->shader_cache, error, sizeof error)) {
        (void)fprintf(stderr, "paneport_harness: %s\n", error);
    }
}

// Judges run number of single mode: the run itself, the shader cache after a run that passed, and
// the crash record that a failed run left.
static void judge_single_run(const single_t *single, const pp_case_t *test,
                             const pp_expected_t *expected, const single_run_t *run,
                             unsigned number, pp_shader_cache_t *first_cache, char *reasons) {
    judge_single(test, expected, run, reasons);
    if (single->shader_cache[0] != '\0' && reasons[0] == '\0') {
        judge_shader_cache(single, number, first_cache, reasons);
    }
    if (reasons[0] != '\0' && run->crash_record[0] != '\0') {
        char named[PP_HARNESS_ERROR_SIZE];
        (void)snprintf(named, sizeof named, "the crash record is %s", run->crash_record);
        add_reason(reasons, named);
    }
}

// Whether a failed run is one that the system caused, so that a new process, which gets another
// layout, may well run it: the runtime refused the program because its base was taken, which the
// host had not reserved. A refused start fails by itself in several ways, so the failures do not
// tell; what a start without a program cannot explain does. A second start must not hide it: a
// crash record, a refused call, a child that did not exit by itself or ran out of time, and a
// report of the lock check. A case that takes addresses itself wants the refusal.
static bool refused_by_system(const pp_case_t *test, const single_run_t *run) {
    if (!run->result_read || !run->result.base_taken) {
        return false;
    }
    if (test->taken != PP_CASE_TAKEN_NONE || run->crash_record[0] != '\0') {
        return false;
    }
    if (run->result.trap_count != 0U) {
        return false;
    }
    const pp_child_result_t *child = &run->child;
    if (!child->exited || child->timed_out) {
        return false;
    }
    const char *errors = child->errors == NULL ? "" : child->errors;
    char line[512];
    if (pp_wine_reported_lock(errors, child->errors_length, line, sizeof line)) {
        return false;
    }
    return true;
}

// The line of a run that starts again. It starts with four spaces, as a note that
// eng/mac/run-harness.sh prints under the case's line, and it keeps the reasons of the refused
// start, on one line. The case's restart file gets the line too, without the spaces: the runner
// counts the cases that have one.
static void print_restart_note(const single_t *single, unsigned number, unsigned runs,
                               char *reasons) {
    for (char *next = reasons; *next != '\0'; next++) {
        if (*next == '\n' || *next == '\r') {
            *next = ' ';
        }
    }
    char line[PP_HARNESS_REASONS_SIZE + 256U];
    (void)snprintf(line, sizeof line,
                   "restart: run %u of %u starts again, because the system had taken 0x%" PRIx64
                   ", the base of a program without relocations, before the host could reserve "
                   "it; the refused start: %s\n",
                   number, runs, PP_ADDRESS_MAP_IMAGE_BASE, reasons);
    (void)printf("    %s", line);
    if (!write_file(single->restart, line, strlen(line))) {
        (void)fprintf(stderr, "paneport_harness: cannot write %s\n", single->restart);
    }
}

// Whether run number, which was judged, starts again; then the reasons of the refused start are
// printed and cleared. restarted says that the case had its one restart.
static bool restart_refused_start(const single_t *single, const pp_case_t *test,
                                  const single_run_t *run, unsigned number, bool *restarted,
                                  char *reasons) {
    if (*restarted || reasons[0] == '\0' || !refused_by_system(test, run)) {
        return false;
    }
    *restarted = true;
    print_restart_note(single, number, test->runs, reasons);
    reasons[0] = '\0';
    return true;
}

// expected is the expected output of the first run, and later that of every run after it.
static int run_single(const options_t *options, const char *name, const pp_case_t *test,
                      const pp_expected_t *expected, const pp_expected_t *later) {
    char error[PP_HARNESS_ERROR_SIZE] = "";
    single_t single;
    if (!prepare_single(options, name, &single, error)) {
        (void)printf("ERROR %s: %s\n", name, error);
        return 2;
    }
    single.shader_cache[0] = '\0';
    if (test->shader_cache && !pp_shader_cache_make(single.shader_cache, sizeof single.shader_cache,
                                                    error, sizeof error)) {
        (void)printf("ERROR %s: %s\n", name, error);
        return 2;
    }
    // A case with an image or graphics_checks runs with Metal's API validation, which ends the
    // child at an error. It reads its variable when Metal loads, so the child gets it at its start.
    // The harness has one thread and runs one case.
    if (pp_case_checks_graphics(test) &&
        setenv("MTL_DEBUG_LAYER", "1", 1) != 0) { // NOLINT(concurrency-mt-unsafe)
        (void)printf("ERROR %s: cannot turn Metal's API validation on\n", name);
        remove_shader_cache(&single);
        return 2;
    }
    // The session of every run checks the locks of Wine's Unix libraries. It reads its variable
    // before it takes the case's own ones, so the variable is in the child's environment.
    char lock_check[] = PP_LOCK_CHECK_VARIABLE "=1";
    // A case with audio names the capture file to the driver there too.
    char capture[sizeof PP_AUDIO_CAPTURE_VARIABLE + PATH_MAX];
    char *added[] = {lock_check, NULL, NULL};
    if (test->audio != PP_CASE_AUDIO_NONE) {
        const bool late =
            (test->audio == PP_CASE_AUDIO_LATE || test->audio == PP_CASE_AUDIO_NEVER) != 0;
        const char *folder = late ? PP_AUDIO_LATE_FOLDER "/" : "";
        (void)snprintf(capture, sizeof capture, "%s=%s/%s%s", PP_AUDIO_CAPTURE_VARIABLE,
                       single.logs, folder, PP_AUDIO_CAPTURE_FILE);
        added[1] = capture;
    }
    char **environment = pp_case_inherited_environment(test, environ, added);
    if (environment == NULL) {
        (void)printf("ERROR %s: out of memory\n", name);
        remove_shader_cache(&single);
        return 2;
    }
    pp_shader_cache_t first_cache = {NULL, 0U};
    single_run_t run;
    memset(&run, 0, sizeof run);
    // The runs stop at the first that fails, and the logs hold the last run.
    char reasons[PP_HARNESS_REASONS_SIZE] = "";
    unsigned runs_done = 0;
    double seconds = 0.0;
    bool started = true;
    bool restarted = false;
    while (started && runs_done < test->runs && reasons[0] == '\0') {
        pp_child_result_free(&run.child);
        pp_run_result_init(&run.result);
        run.result_read = false;
        run.crash_record[0] = '\0';
        started = run_single_once(options, &single, test, environment, runs_done + 1U, &run, error);
        if (!started) {
            break;
        }
        judge_single_run(&single, test, runs_done == 0U ? expected : later, &run, runs_done + 1U,
                         &first_cache, reasons);
        // A refused start is no run of the case: the same number runs again.
        if (!restart_refused_start(&single, test, &run, runs_done + 1U, &restarted, reasons)) {
            runs_done++;
            seconds += run.child.seconds;
        }
    }
    free((void *)environment);
    pp_shader_cache_free(&first_cache);
    remove_shader_cache(&single);
    if (!started) {
        (void)printf("ERROR %s: %s\n", name, error);
        pp_child_result_free(&run.child);
        return 2;
    }
    const int status = report(options, name, test, runs_done, seconds, reasons, &run.child);
    pp_child_result_free(&run.child);
    return status;
}

// --- The case --------------------------------------------------------------------------------

// Reads the expected output of a case that is named file, and says why it cannot.
static bool read_expected(const options_t *options, const char *name, const char *file,
                          pp_expected_t *expected) {
    char error[PP_HARNESS_ERROR_SIZE] = "a path is too long";
    char path[PATH_MAX];
    if (!join(path, sizeof path, options->expected, file) ||
        !pp_expected_read(path, expected, error, sizeof error)) {
        (void)printf("ERROR %s: %s: %s\n", name, file, error);
        return false;
    }
    return true;
}

static int run_case(const options_t *options, const char *name, bool single) {
    char error[PP_HARNESS_ERROR_SIZE];
    pp_case_t test;
    if (!pp_case_read(options->case_path, &test, error, sizeof error)) {
        (void)printf("ERROR %s: %s: %s\n", name, options->case_path, error);
        return 2;
    }
    if (!pp_case_runs_in_mode(&test, options->mode) ||
        (!single && (test.kind != PP_CASE_PROGRAM || pp_case_needs_session(&test))) ||
        (pp_case_needs_pool(&test) && !is_pool_mode(options))) {
        const int skipped = skip(options, name, &test);
        pp_case_free(&test);
        return skipped;
    }
    pp_expected_t expected;
    memset(&expected, 0, sizeof expected);
    pp_expected_t later;
    memset(&later, 0, sizeof later);
    // Both files are read before the first run, so that a broken one costs no run.
    bool read = true;
    if (test.kind == PP_CASE_PROGRAM && !pp_case_never_runs(&test)) {
        read = read_expected(options, name, test.expected, &expected);
    }
    if (read && test.expected_later != NULL) {
        read = read_expected(options, name, test.expected_later, &later);
    }
    int status = 2;
    if (read && single) {
        status = run_single(options, name, &test, &expected,
                            test.expected_later == NULL ? &expected : &later);
    } else if (read) {
        // Multi mode skips a case with expected_later, which needs a session.
        status = run_multi(options, name, &test, &expected);
    }
    pp_expected_free(&later);
    pp_expected_free(&expected);
    pp_case_free(&test);
    return status;
}

int main(int argc, char **argv) {
    options_t options;
    if (!read_options(argc, argv, &options)) {
        return usage();
    }
    if (options.run_single != NULL) {
        if (options.prefix == NULL || options.runtime == NULL || options.logs == NULL) {
            return usage();
        }
        if (options.jit != NULL && strcmp(options.jit, "pool") != 0) {
            return usage();
        }
        pp_address_map_kind_t address_map = PP_ADDRESS_MAP_FULL;
        if (!pp_address_map_kind(options.address_map, &address_map) ||
            (address_map != PP_ADDRESS_MAP_FULL && options.jit == NULL)) {
            return usage();
        }
        const pp_single_child_t child = {
            .case_path = options.run_single,
            .prefix = options.prefix,
            .runtime = options.runtime,
            .logs = options.logs,
            .pool = options.jit != NULL,
            .address_map = address_map,
            .shader_cache = options.shader_cache,
            .expected = options.expected,
        };
        return pp_single_child_run(&child);
    }
    if (!has_case_options(&options)) {
        return usage();
    }
    char name[256];
    case_name(options.case_path, name, sizeof name);
    int status = 2;
    pp_address_map_kind_t address_map = PP_ADDRESS_MAP_FULL;
    if (!pp_address_map_kind(options.address_map, &address_map)) {
        (void)printf("ERROR %s: there is no address map %s; the maps are small, "
                     "small-unbounded and phone\n",
                     name, options.address_map);
    } else if (address_map != PP_ADDRESS_MAP_FULL && !is_pool_mode(&options)) {
        (void)printf("ERROR %s: --address-map needs --mode pool\n", name);
    } else if (strcmp(options.mode, "single") == 0 || is_pool_mode(&options)) {
        status = run_case(&options, name, true);
    } else if (strcmp(options.mode, "multi") == 0) {
        status = run_case(&options, name, false);
    } else {
        (void)printf("ERROR %s: there is no mode %s; the modes are single, pool and multi\n", name,
                     options.mode);
    }
    (void)fflush(stdout);
    return status;
}
