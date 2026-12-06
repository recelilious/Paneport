// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The path redaction of the crash record's message and the host log ring
// (src/native/host/redact.h): a pure function, so the cases call it directly.

#include <stddef.h>
#include <string.h>

#include "pp_check.h"
#include "redact.h"

// Redacts text into a buffer of size bytes, checks the reported length against the copy and the
// copy's NUL, and compares the copy with expected.
static void check_redacted(const char *text, size_t size, const char *expected) {
    char out[256];
    memset(out, 'x', sizeof out);
    const size_t written = pp_redact_paths(text, strlen(text), out, size);
    PP_CHECK_EQUAL(written, strlen(expected));
    PP_CHECK_EQUAL(out[written], '\0');
    PP_CHECK_TEXT(out, expected);
}

static void no_separator_is_copied(void) {
    check_redacted("failed to load ntdll error c0000017", 256U,
                   "failed to load ntdll error c0000017");
    check_redacted("", 256U, "");
}

static void unix_path_loses_its_directories(void) {
    check_redacted("failed to load /private/var/containers/x/ntdll.dll error c0000017", 256U,
                   "failed to load ntdll.dll error c0000017");
    check_redacted("/a/b/c.dll", 256U, "c.dll");
}

static void path_with_spaces_loses_all_of_it(void) {
    check_redacted("failed to load /private/var/.../Application Support/x/ntdll.dll error c0000017",
                   256U, "failed to load ntdll.dll error c0000017");
}

static void backslash_path_loses_its_directories(void) {
    check_redacted("cannot open C:\\Users\\Public\\ntdll.dll now", 256U,
                   "cannot open ntdll.dll now");
}

static void url_loses_its_host_and_directories(void) {
    check_redacted("fetch https://example.invalid/a/b.json failed", 256U, "fetch b.json failed");
}

static void two_paths_lose_everything_between(void) {
    check_redacted("copy /a/b/one.dll to /c/d/two.dll ok", 256U, "copy two.dll ok");
}

static void separator_at_the_end_leaves_the_head(void) {
    check_redacted("cannot list /a/b/", 256U, "cannot list ");
}

// A text that does not fit is cut to the buffer, whole characters only. Each "é" is two bytes.
static void cut_keeps_whole_characters(void) {
    check_redacted("aaa\xC3\xA9\xC3\xA9", 6U, "aaa\xC3\xA9");
    check_redacted("aaaa\xC3\xA9", 6U, "aaaa");
    // The tail is cut too, after the head: "ab " and then whole characters of the file name.
    check_redacted("ab /x/y/\xC3\xA9\xC3\xA9\xC3\xA9", 7U, "ab \xC3\xA9");
    check_redacted("abc", 1U, "");
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"no_separator_is_copied", no_separator_is_copied},
        {"unix_path_loses_its_directories", unix_path_loses_its_directories},
        {"path_with_spaces_loses_all_of_it", path_with_spaces_loses_all_of_it},
        {"backslash_path_loses_its_directories", backslash_path_loses_its_directories},
        {"url_loses_its_host_and_directories", url_loses_its_host_and_directories},
        {"two_paths_lose_everything_between", two_paths_lose_everything_between},
        {"separator_at_the_end_leaves_the_head", separator_at_the_end_leaves_the_head},
        {"cut_keeps_whole_characters", cut_keeps_whole_characters},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
