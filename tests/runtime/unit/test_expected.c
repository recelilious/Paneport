// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S4.2.5: the harness's expected outputs and their comparison with a program's output.

#include <stdbool.h>
#include <string.h>

#include "expected.h"
#include "pp_check.h"

static pp_expected_t parsed(const char *text) {
    pp_expected_t expected;
    char error[256] = "";
    if (!pp_expected_parse(text, strlen(text), &expected, error, sizeof error)) {
        (void)fprintf(stderr, "the expected text does not parse: %s\n", error);
        PP_CHECK(false);
    }
    return expected;
}

static pp_comparison_t compared(const char *expected_text, const char *output) {
    pp_expected_t expected = parsed(expected_text);
    pp_comparison_t comparison;
    pp_expected_compare(&expected, output, strlen(output), &comparison);
    pp_expected_free(&expected);
    return comparison;
}

static void holds(const char *message, const char *part) {
    if (strstr(message, part) == NULL) {
        (void)fprintf(stderr, "the message \"%s\" does not hold \"%s\"\n", message, part);
        PP_CHECK(false);
    }
}

static void literal_and_pattern_lines(void) {
    pp_comparison_t comparison = compared(
        "= console: hello from an x86-64 build\n~ checksum: 0x[0-9a-f]{16}, [0-9]+ MiB/s\n",
        "console: hello from an x86-64 build\nchecksum: 0x5e75a40f80343ce2, 812 MiB/s\n");
    PP_CHECK(comparison.matches);
    PP_CHECK_EQUAL(comparison.first_difference, 0);
    PP_CHECK_EQUAL(comparison.expected_count, 2);
    PP_CHECK_EQUAL(comparison.output_count, 2);
}

static void carriage_returns(void) {
    PP_CHECK(compared("= a\n~ b [0-9]\n", "a\r\nb 7\r\n").matches);
}

static void pattern_matches_whole_line(void) {
    pp_comparison_t comparison = compared("~ b|c\n", "b and more\n");
    PP_CHECK(!comparison.matches);
    PP_CHECK_EQUAL(comparison.first_difference, 1);
    PP_CHECK(compared("~ b|c\n", "c\n").matches);
    PP_CHECK(!compared("~ b\n", "ab\n").matches);
    PP_CHECK(!compared("~ a\n", "ab\n").matches);
    PP_CHECK(compared("~ (ab|a)(c|bc)\n", "abc\n").matches);
}

// Crossed parentheses must not escape the whole-line rule: a pattern that does not compile by
// itself is refused, instead of matching any line that starts with "a" or ends with "b".
static void crossed_parentheses_refused(void) {
    pp_expected_t expected;
    char error[256] = "";
    PP_CHECK(!pp_expected_parse("~ a)|(b\n", 8U, &expected, error, sizeof error));
    holds(error, "does not compile");
}

static void literal_is_not_a_pattern(void) {
    PP_CHECK(!compared("= a.c\n", "abc\n").matches);
    PP_CHECK(compared("= a.c (x)\n", "a.c (x)\n").matches);
}

static void first_difference_named(void) {
    pp_comparison_t comparison = compared("= a\n= b\n= c\n", "a\nB\nc\n");
    PP_CHECK(!comparison.matches);
    PP_CHECK_EQUAL(comparison.first_difference, 2);
    holds(comparison.message, "line 2 differs");
    holds(comparison.message, "printed B");
}

static void missing_lines(void) {
    pp_comparison_t comparison = compared("= a\n= result: pass\n", "a\n");
    PP_CHECK(!comparison.matches);
    PP_CHECK_EQUAL(comparison.first_difference, 2);
    holds(comparison.message, "ends after 1 lines");
    PP_CHECK(!compared("= a\n", "").matches);
}

static void extra_lines(void) {
    pp_comparison_t comparison = compared("= a\n", "a\nfixme: more\n");
    PP_CHECK(!comparison.matches);
    PP_CHECK_EQUAL(comparison.first_difference, 2);
    holds(comparison.message, "more than the 1 expected lines");
    PP_CHECK(compared("", "").matches);
}

static void control_characters_quoted(void) {
    pp_comparison_t comparison = compared("= a\n", "a\x1b[31mb\n");
    PP_CHECK(!comparison.matches);
    holds(comparison.message, "printed a.[31mb");
}

// A case with an image leaves out the output lines that start with the ignored prefix, at the
// start of a line only, and counts the lines that remain.
static void info_lines_ignored(void) {
    pp_expected_t expected = parsed("= a\n= b\n");
    pp_comparison_t comparison;
    const char *output = "info: one\na\ninfo: two\r\nb\nhas info: inside\n";
    pp_expected_compare_ignoring(&expected, output, strlen(output), "info: ", &comparison);
    PP_CHECK(!comparison.matches);
    PP_CHECK_EQUAL(comparison.first_difference, 3);
    holds(comparison.message, "more than the 2 expected lines");
    output = "info: one\na\ninfo: two\r\nb\ninfo: three";
    pp_expected_compare_ignoring(&expected, output, strlen(output), "info: ", &comparison);
    PP_CHECK(comparison.matches);
    PP_CHECK_EQUAL(comparison.output_count, 2);
    output = "info: one\na\ninfo: two\n";
    pp_expected_compare_ignoring(&expected, output, strlen(output), "info: ", &comparison);
    PP_CHECK(!comparison.matches);
    holds(comparison.message, "the output ends after 1 lines");
    pp_expected_free(&expected);
}

static void bad_expected_files(void) {
    pp_expected_t expected;
    char error[256] = "";
    PP_CHECK(!pp_expected_parse("a\n", 2U, &expected, error, sizeof error));
    holds(error, "line 1");
    PP_CHECK(!pp_expected_parse("= a\n=b\n", 7U, &expected, error, sizeof error));
    holds(error, "line 2");
    PP_CHECK(!pp_expected_parse("~ (\n", 4U, &expected, error, sizeof error));
    holds(error, "does not compile");
    PP_CHECK(!pp_expected_parse("= a", 3U, &expected, error, sizeof error));
    holds(error, "line feed");
    PP_CHECK(!pp_expected_parse("= a\n\n", 5U, &expected, error, sizeof error));
    holds(error, "line 2");
}

static void unhandled_reported(void) {
    char line[256] = "";
    const char *errors = "0024:fixme:ntdll:NtQuerySystemInformation info_class 0\n"
                         "wine: Unhandled page fault on write access to 0000000000000010 at "
                         "address 0000000140001234 (thread 0024), starting debugger...\n";
    PP_CHECK(pp_wine_reported_unhandled(errors, strlen(errors), line, sizeof line));
    holds(line, "wine: Unhandled page fault on write access");
    const char *quiet = "0024:fixme:ntdll:NtQuerySystemInformation info_class 0\n";
    PP_CHECK(!pp_wine_reported_unhandled(quiet, strlen(quiet), line, sizeof line));
    const char *debugger = "Unhandled exception: page fault on read access to 0x00000000\n";
    PP_CHECK(pp_wine_reported_unhandled(debugger, strlen(debugger), line, sizeof line));
}

// Wine writes two lines on a call of a function that it lacks: one at the call, which a program can
// still handle, and one when nothing did. Only the second reports an unhandled exception.
static void missing_function_reported_once(void) {
    char line[256] = "";
    const char *errors =
        "wine: Call from 00006FFFFF9E7DD0 (kernelbase.dll+0001565d) to unimplemented function "
        "KERNEL32.dll.FindNextVolumeMountPointW, aborting\n"
        "wine: Unimplemented function KERNEL32.dll.FindNextVolumeMountPointW called at address "
        "00006FFFFF9E7DD0 (thread 0024), starting debugger...\n";
    PP_CHECK(pp_wine_reported_unhandled(errors, strlen(errors), line, sizeof line));
    holds(line, "wine: Unimplemented function KERNEL32.dll.FindNextVolumeMountPointW");
    PP_CHECK(!pp_wine_reported_unhandled_again(errors, strlen(errors), line, sizeof line));
}

// The second report of an unhandled exception, of either kind, is found apart from the first.
static void unhandled_reported_again(void) {
    char line[256] = "";
    const char *one = "0024:fixme:ntdll:x\nwine: Unhandled page fault on read access\nmore\n";
    PP_CHECK(!pp_wine_reported_unhandled_again(one, strlen(one), line, sizeof line));
    const char *two = "wine: Unimplemented function a.dll.b called at address 1\n"
                      "0024:fixme:ntdll:x\n"
                      "wine: Unhandled page fault on read access\n";
    PP_CHECK(pp_wine_reported_unhandled_again(two, strlen(two), line, sizeof line));
    PP_CHECK_TEXT(line, "wine: Unhandled page fault on read access");
}

// A line of the fork's lock check is found, the first of several, also behind what another thread
// wrote without its line feed. The host's lines about locks are none.
static void lock_check_reported(void) {
    char line[256] = "";
    const char *errors = "0024:fixme:ntdll:NtQuerySystemInformation info_class 0\n"
                         "lock check: thread 0024 holds 1 locks too many at the end of NtClose "
                         "(000f)\n"
                         "lock check: thread 0028 holds 2 locks too many at the start of NtClose "
                         "(000f)\n";
    PP_CHECK(pp_wine_reported_lock(errors, strlen(errors), line, sizeof line));
    PP_CHECK_TEXT(line, "lock check: thread 0024 holds 1 locks too many at the end of NtClose "
                        "(000f)");
    const char *behind = "0024:err:ntdll:xlock check: thread 0024 holds 1 locks too many\n";
    PP_CHECK(pp_wine_reported_lock(behind, strlen(behind), line, sizeof line));
    const char *quiet = "paneport host: the locks are checked\nlock check\ncheck: 1\n";
    PP_CHECK(!pp_wine_reported_lock(quiet, strlen(quiet), line, sizeof line));
    PP_CHECK(!pp_wine_reported_lock("", 0U, line, sizeof line));
}

// An error output holds a string when it occurs anywhere in it, and an empty string is in none.
static void errors_contain(void) {
    const char *errors = "0024:fixme:ntdll:x\n[winemetal] _NSArray_object raised the exception "
                         "NSRangeException: index 102 beyond bounds [0 .. 1]\n";
    size_t length = strlen(errors);
    PP_CHECK(pp_errors_contain(
        errors, length, "[winemetal] _NSArray_object raised the exception NSRangeException: "));
    PP_CHECK(pp_errors_contain(errors, length, "0024:fixme"));
    PP_CHECK(pp_errors_contain(errors, length, "bounds [0 .. 1]\n"));
    PP_CHECK(!pp_errors_contain(errors, length, "_NSArray_count raised"));
    PP_CHECK(!pp_errors_contain(errors, length, ""));
    // The match stops at the length: a string that starts in the output and ends past it is not in.
    PP_CHECK(!pp_errors_contain(errors, length - 1U, "bounds [0 .. 1]\n"));
    PP_CHECK(!pp_errors_contain("", 0U, "a"));
}

static void graphics_error_reported(void) {
    char line[256] = "";
    const char *quiet =
        "info:  Found config file\nwarn:  a warning\n0024:err:module:x a Wine line\n";
    PP_CHECK(!pp_graphics_reported_error(quiet, strlen(quiet), line, sizeof line));
    const char *error = "info:  ready\nerr:   Failed to create compute PSO: why\n";
    PP_CHECK(pp_graphics_reported_error(error, strlen(error), line, sizeof line));
    holds(line, "Failed to create compute PSO");
    const char *cache = "2026-12-03 12:00:00.000 h[1:2] [CacheWriter] Failed to open DB: why\n";
    PP_CHECK(pp_graphics_reported_error(cache, strlen(cache), line, sizeof line));
    const char *metal = "-[MTLDebugDevice newBufferWithLength:options:]:1: failed assertion `x'\n";
    PP_CHECK(pp_graphics_reported_error(metal, strlen(metal), line, sizeof line));
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"literal_and_pattern_lines", literal_and_pattern_lines},
        {"carriage_returns", carriage_returns},
        {"pattern_matches_whole_line", pattern_matches_whole_line},
        {"literal_is_not_a_pattern", literal_is_not_a_pattern},
        {"first_difference_named", first_difference_named},
        {"missing_lines", missing_lines},
        {"extra_lines", extra_lines},
        {"control_characters_quoted", control_characters_quoted},
        {"bad_expected_files", bad_expected_files},
        {"crossed_parentheses_refused", crossed_parentheses_refused},
        {"unhandled_reported", unhandled_reported},
        {"missing_function_reported_once", missing_function_reported_once},
        {"unhandled_reported_again", unhandled_reported_again},
        {"lock_check_reported", lock_check_reported},
        {"info_lines_ignored", info_lines_ignored},
        {"errors_contain", errors_contain},
        {"graphics_error_reported", graphics_error_reported},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
