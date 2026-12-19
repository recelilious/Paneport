// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// file_lookup.exe: file lookups by names whose letter case differs from the stored one (stage
// S6.6.1, docs/design/file-lookup-cache.md). The first argument is the folder in which the
// program works, a plain ASCII Windows path; the harness's case file_lookup gives it a folder on
// a case-sensitive volume, where Wine's Unix side finds a name of another case by scanning the
// folder. The second argument is "check", the default, which looks files up in every case and
// checks that each answer is the exact name's, through creates, renames and deletes; or "bench",
// which times the lookups of files files, 10,000 by default, and prints the times without judging
// them. The check passes without a cache of lookups and must pass with one.

#include <stdbool.h>
#include <string.h>

#include "file_lookup_check.h"
#include "test_output.h"

// The number that text spells in decimal with at most six digits, or 0.
static unsigned files_argument(const char *text) {
    const size_t length = strlen(text);
    if (length == 0U || length > 6U) {
        return 0U;
    }
    unsigned value = 0;
    for (size_t index = 0; index < length; index++) {
        if (text[index] < '0' || text[index] > '9') {
            return 0U;
        }
        value = (value * 10U) + (unsigned)(text[index] - '0');
    }
    return value;
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"file_lookup", 0U, false};
    pp_test_line(&run, "file_lookup: an %s build", PP_TEST_ARCHITECTURE);
    const bool has_mode = argc >= 3;
    const bool check = (!has_mode || strcmp(argv[2], "check") == 0) != 0;
    const bool bench = (has_mode && strcmp(argv[2], "bench") == 0) != 0;
    unsigned files = PP_FILE_LOOKUP_BENCH_FILES;
    if (argc == 4 && bench) {
        files = files_argument(argv[3]);
    }
    const bool arguments = (argc >= 2 && argc <= 4 && (check || bench) && (argc < 4 || bench)) != 0;
    if (!pp_test_check(&run, arguments,
                       "the arguments are a folder, then check, or bench and a file count")) {
        return pp_test_finish(&run, 0);
    }
    if (bench) {
        pp_file_lookup_bench(&run, "file_lookup", argv[1], files);
    } else {
        pp_file_lookup_report(&run, "file_lookup", argv[1]);
    }
    return pp_test_finish(&run, 0);
}
