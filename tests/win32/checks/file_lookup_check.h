// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// File lookups by names whose letter case differs from the case that the file was made with
// (stage S6.6.1, docs/design/file-lookup-cache.md). Windows looks names up without regard to
// case; a Unix file system that is case-sensitive does not, so Wine's Unix side finds such a
// name by scanning the folder. Both checks run in a folder below the one that the caller names,
// which the program makes and removes. No line names a path, because a path holds the user's
// name.

#ifndef PP_FILE_LOOKUP_CHECK_H
#define PP_FILE_LOOKUP_CHECK_H

#include "test_output.h"

// The most files that the benchmark makes, and the number that it makes by default.
#define PP_FILE_LOOKUP_BENCH_MAX 100000U
#define PP_FILE_LOOKUP_BENCH_FILES 10000U

// Makes a folder of files with names in mixed letter case and looks each of them up by its
// exact name and by the names that differ from it in case, with open, attributes and a listing:
// every such lookup must give what the exact name gives. It then looks up names that do not
// exist, and creates, renames and deletes files by names of other case, so that a lookup that
// remembers an earlier answer is caught giving a stale one. The result must be the same with
// and without a cache of lookups (docs/design/file-lookup-cache.md), and on a volume of any case
// sensitivity. Prints one line per step and returns whether every step passed.
bool pp_file_lookup_report(struct pp_test_run *run, const char *area, const char *root);

// Makes files in one folder, files of them, timing the makes, and times three passes of one lookup
// of each by GetFileAttributesW: by a name in lower case, by a name in upper case in another order,
// which a cache that was filled by the first pass answers, and by the exact name. It prints the
// four times in microseconds on a line of key=value pairs, and fails only if a lookup did not find
// its file. It does not judge the speed. files is from 1 to PP_FILE_LOOKUP_BENCH_MAX.
bool pp_file_lookup_bench(struct pp_test_run *run, const char *area, const char *root,
                          unsigned files);

#endif
