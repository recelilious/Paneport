// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S4.2.5: every case and expected output that tests/runtime holds parses, and every case names
// a program of tests/win32 and an expected output that exists, so that a mistake in them fails
// here, without Wine. A session case names neither; every kind of session case is there once at
// least (S4.3.2, S4.3.4 and the session cases of M4.3's verification).

#include <dirent.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdio.h>
#include <string.h>
#include <sys/stat.h>

#include "case_file.h"
#include "expected.h"
#include "pp_check.h"

#ifndef PP_REPOSITORY_ROOT
#error "tests/runtime/CMakeLists.txt defines PP_REPOSITORY_ROOT."
#endif

#define PP_PATH_SIZE 1024U

static bool has_suffix(const char *name, const char *suffix) {
    size_t length = strlen(name);
    size_t suffix_length = strlen(suffix);
    if (length <= suffix_length) {
        return false;
    }
    return strcmp(name + length - suffix_length, suffix) == 0;
}

static bool exists(const char *path) {
    struct stat status;
    if (stat(path, &status) != 0) {
        return false;
    }
    return S_ISREG(status.st_mode) != 0;
}

// The test runs on one thread, so readdir's static state is no concern.
static struct dirent *next_entry(DIR *directory) {
    return readdir(directory); // NOLINT(concurrency-mt-unsafe)
}

static void join(char *path, const char *folder, const char *name) {
    int length = snprintf(path, PP_PATH_SIZE, "%s/%s/%s", PP_REPOSITORY_ROOT, folder, name);
    PP_CHECK(length > 0 && (size_t)length < PP_PATH_SIZE);
}

// Checks that a program or library that a case names has its source in tests/win32, or in the Dock
// host's build (eng/mac/build-dockhost.sh) or the check program's (eng/mac/build-gamecheck.sh).
static void check_source(const char *path, const char *name) {
    char source[256];
    char file[PP_PATH_SIZE];
    (void)snprintf(source, sizeof source, "%.*s.c", (int)(strlen(name) - 4U), name);
    if (has_suffix(name, ".dll")) {
        join(file, "tests/win32/libraries", source);
    } else if (strcmp(source, "dockhost.c") == 0) {
        join(file, "src/guest/dockhost", "main.c");
    } else if (strcmp(source, "dockhost_try.c") == 0) {
        join(file, "src/guest/dockhost", "try.c");
    } else if (strncmp(source, "dockhost_", 9U) == 0) {
        join(file, "tests/win32/dockhost", source);
    } else if (strcmp(source, "gamecheck.c") == 0) {
        join(file, "src/guest/gamecheck", "main.c");
    } else if (strcmp(source, "gamecheck_test.c") == 0) {
        join(file, "tests/win32/gamecheck", source);
    } else {
        join(file, "tests/win32/programs", source);
    }
    if (!exists(file)) {
        (void)fprintf(stderr, "%s names %s, but %s does not exist\n", path, name, file);
        PP_CHECK(false);
    }
}

// Checks that an expected output that a case names exists, unless the case is planted. Planted
// cases may name an expected output that eng/mac/run-harness.sh derives from a real one.
static void check_output(const char *path, const char *output, bool planted) {
    char expected[PP_PATH_SIZE];
    join(expected, "tests/runtime/expected", output);
    if (!planted && !exists(expected)) {
        (void)fprintf(stderr, "%s names %s, which does not exist\n", path, output);
        PP_CHECK(false);
    }
}

// Checks the files that a program case names: its program, its companions and its expected output,
// and the program and the expected output of its second process. A case whose program never runs
// has no expected output.
static void check_program_case(const char *path, const pp_case_t *test, bool planted) {
    check_source(path, test->program);
    for (size_t index = 0U; index < test->companion_count; index++) {
        check_source(path, test->companions[index]);
    }
    if (pp_case_never_runs(test)) {
        PP_CHECK(test->expected == NULL);
        return;
    }
    check_output(path, test->expected, planted);
    if (test->expected_later != NULL) {
        check_output(path, test->expected_later, planted);
    }
    if (test->has_second_process) {
        const pp_case_second_t *second = &test->second_process;
        check_source(path, second->program == NULL ? test->program : second->program);
        check_output(path, second->expected, planted);
    }
}

// Checks every case file in folder and returns how many there were; kinds receives a bit for
// each kind of case among them, 1 << kind.
static unsigned check_cases(const char *folder, bool planted, unsigned *kinds) {
    char path[PP_PATH_SIZE];
    join(path, folder, "");
    DIR *directory = opendir(path);
    PP_CHECK(directory != NULL);
    unsigned count = 0;
    *kinds = 0U;
    for (struct dirent *entry = next_entry(directory); entry != NULL;
         entry = next_entry(directory)) {
        if (!has_suffix(entry->d_name, ".json")) {
            continue;
        }
        join(path, folder, entry->d_name);
        pp_case_t test;
        char error[256] = "";
        if (!pp_case_read(path, &test, error, sizeof error)) {
            (void)fprintf(stderr, "%s: %s\n", path, error);
            PP_CHECK(false);
        }
        if (test.kind == PP_CASE_PROGRAM) {
            check_program_case(path, &test, planted);
        }
        *kinds |= 1U << (unsigned)test.kind;
        pp_case_free(&test);
        count++;
    }
    (void)closedir(directory);
    return count;
}

static void cases_are_valid(void) {
    unsigned kinds = 0U;
    PP_CHECK(check_cases("tests/runtime/cases", false, &kinds) >= 14U);
    const unsigned every_kind =
        (1U << (unsigned)PP_CASE_PROGRAM) | (1U << (unsigned)PP_CASE_START_STOP) |
        (1U << (unsigned)PP_CASE_SECOND_START) | (1U << (unsigned)PP_CASE_JIT_NOT_READY) |
        (1U << (unsigned)PP_CASE_DISPATCHER_CHECK);
    PP_CHECK_EQUAL(kinds, every_kind);
    // The planted cases run a program, whose wrong line, wrong exit code, wrong colors and failed
    // check the runtime job looks for in their lines, or a second process with a wrong exit code.
    PP_CHECK_EQUAL(check_cases("tests/runtime/planted", true, &kinds), 10);
    PP_CHECK_EQUAL(kinds, 1U << (unsigned)PP_CASE_PROGRAM);
}

// The outputs of the programs that fail in the middle on purpose hold the line that says which way
// they fail, and no more; missing_dll.exe fails before it runs and prints nothing. Returns whether
// name is one of them.
static bool check_failed_start(const char *name, const pp_expected_t *expected) {
    static const struct {
        const char *name;
        const char *line;
    } k_failures[] = {
        {"missing_dll.txt", NULL},
        {"missing_function.txt", "failures: missing-function"},
        {"null_read.txt", "failures: null-read"},
        {"dotnet_entry.txt", "failures: dotnet"},
    };
    for (size_t index = 0U; index < sizeof k_failures / sizeof k_failures[0]; index++) {
        if (strcmp(name, k_failures[index].name) != 0) {
            continue;
        }
        const size_t count = k_failures[index].line == NULL ? 0U : 1U;
        PP_CHECK_EQUAL(expected->count, count);
        if (count != 0U && expected->count == count) {
            PP_CHECK_TEXT(expected->lines[0].text, k_failures[index].line);
        }
        return true;
    }
    return false;
}

// Every program ends with its result line but those of check_failed_start, two builds of the Dock
// host and the check program that ships: of the Dock host's, the one that ships prints nothing at
// all, and the device test build ends its report with the exit code; the check program ends with
// the line of its sums. In the case whose child outlives the program, the child's one line follows
// the result. A title that the harness stops gets no further than the line of its "stop_at"; the
// Dock host does. The planted program that ends the app prints nothing before that.
static void check_last_line(const char *name, const pp_expected_t *expected) {
    if (check_failed_start(name, expected)) {
        return;
    }
    if (strcmp(name, "dockhost_silent.txt") == 0 || strcmp(name, "abort_of_c_library.txt") == 0) {
        PP_CHECK_EQUAL(expected->count, 0);
        return;
    }
    if (strcmp(name, "session_end_stragglers.txt") == 0) {
        PP_CHECK_EQUAL(expected->count, 1);
        return;
    }
    const size_t after = strcmp(name, "launcher_exit_event_single.txt") == 0 ? 1U : 0U;
    PP_CHECK(expected->count >= 2U + after);
    const char *last = expected->lines[expected->count - 1U - after].text;
    if (strcmp(name, "gamecheck_product.txt") == 0 ||
        strcmp(name, "gamecheck_quit_only.txt") == 0) {
        PP_CHECK(strncmp(last, "gamecheck: sums: ", 17U) == 0);
        return;
    }
    if (strcmp(name, "dockhost_device_try.txt") == 0 ||
        strcmp(name, "dockhost_device_second_round.txt") == 0) {
        PP_CHECK_TEXT(last, "dock-try: exit 66");
        return;
    }
    PP_CHECK_TEXT(last, "result: pass");
}

static void expected_outputs_are_valid(void) {
    char path[PP_PATH_SIZE];
    join(path, "tests/runtime/expected", "");
    DIR *directory = opendir(path);
    PP_CHECK(directory != NULL);
    unsigned count = 0;
    for (struct dirent *entry = next_entry(directory); entry != NULL;
         entry = next_entry(directory)) {
        if (!has_suffix(entry->d_name, ".txt")) {
            continue;
        }
        join(path, "tests/runtime/expected", entry->d_name);
        pp_expected_t expected;
        char error[256] = "";
        if (!pp_expected_read(path, &expected, error, sizeof error)) {
            (void)fprintf(stderr, "%s: %s\n", path, error);
            PP_CHECK(false);
        }
        check_last_line(entry->d_name, &expected);
        pp_expected_free(&expected);
        count++;
    }
    (void)closedir(directory);
    PP_CHECK(count >= 6U);
}

// Reads the case file of a name in tests/runtime/cases.
static void read_case(const char *name, pp_case_t *test) {
    char file[256];
    PP_CHECK((size_t)snprintf(file, sizeof file, "%s.json", name) < sizeof file);
    char path[PP_PATH_SIZE];
    join(path, "tests/runtime/cases", file);
    char error[256] = "";
    if (!pp_case_read(path, test, error, sizeof error)) {
        (void)fprintf(stderr, "%s: %s\n", path, error);
        PP_CHECK(false);
    }
}

// Reads the text of the case file of a name in tests/runtime/cases into text.
static void read_case_text(const char *name, char *text, size_t size) {
    char file[256];
    PP_CHECK((size_t)snprintf(file, sizeof file, "%s.json", name) < sizeof file);
    char path[PP_PATH_SIZE];
    join(path, "tests/runtime/cases", file);
    FILE *stream = fopen(path, "rb");
    PP_CHECK(stream != NULL);
    size_t length = fread(text, 1U, size - 1U, stream);
    PP_CHECK(feof(stream) != 0);
    (void)fclose(stream);
    text[length] = '\0';
}

// The text of the uncached case without its switch must be the text of the cached case, so that a
// member that pp_case_t gains later, and that the checks below do not name, cannot differ.
static void check_uncached_text(const char *cached_name, const char *uncached_name) {
    static const char switch_member[] = "\"environment\": {\"PANEPORT_LOOKUP_CACHE\": \"0\"}, ";
    char cached[2048];
    char uncached[2048];
    read_case_text(cached_name, cached, sizeof cached);
    read_case_text(uncached_name, uncached, sizeof uncached);
    char *at = strstr(uncached, switch_member);
    PP_CHECK(at != NULL);
    PP_CHECK(strstr(at + 1, switch_member) == NULL);
    memmove(at, at + sizeof switch_member - 1U, strlen(at + sizeof switch_member - 1U) + 1U);
    PP_CHECK_TEXT(uncached, cached);
}

// Checks that an uncached case is its cached case with the lookup cache's switch at 0 and with
// nothing else different, so that the two stay alike and share one expected output (S6.6.1).
static void check_uncached_pair(const char *cached_name, const char *uncached_name) {
    check_uncached_text(cached_name, uncached_name);
    pp_case_t cached;
    pp_case_t uncached;
    read_case(cached_name, &cached);
    read_case(uncached_name, &uncached);
    PP_CHECK_EQUAL(cached.kind, PP_CASE_PROGRAM);
    PP_CHECK_EQUAL(uncached.kind, PP_CASE_PROGRAM);
    PP_CHECK_TEXT(uncached.program, cached.program);
    PP_CHECK_EQUAL(uncached.argument_count, cached.argument_count);
    for (size_t index = 0U; index < cached.argument_count; index++) {
        PP_CHECK_TEXT(uncached.arguments[index], cached.arguments[index]);
    }
    PP_CHECK_EQUAL(uncached.runs, cached.runs);
    PP_CHECK_EQUAL(uncached.timeout_seconds, cached.timeout_seconds);
    PP_CHECK_EQUAL(uncached.exit_code, cached.exit_code);
    PP_CHECK(cached.case_sensitive_volume);
    PP_CHECK(uncached.case_sensitive_volume);
    PP_CHECK_TEXT(uncached.expected, cached.expected);
    // The cached case leaves the switch alone, and the uncached one sets it to 0 and sets
    // nothing else.
    PP_CHECK_EQUAL(cached.variable_count, 0U);
    PP_CHECK_EQUAL(uncached.variable_count, 1U);
    PP_CHECK_TEXT(uncached.variables[0], "PANEPORT_LOOKUP_CACHE=0");
    pp_case_free(&cached);
    pp_case_free(&uncached);
}

static void uncached_cases_pair_with_cached(void) {
    check_uncached_pair("file_lookup", "file_lookup_uncached");
    check_uncached_pair("file_lookup_bench", "file_lookup_bench_uncached");
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"cases_are_valid", cases_are_valid},
        {"expected_outputs_are_valid", expected_outputs_are_valid},
        {"uncached_cases_pair_with_cached", uncached_cases_pair_with_cached},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
