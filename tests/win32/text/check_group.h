// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// A check of text.exe that looks at many letters or names: it prints one line for each thing that
// is not as it wants, up to a few of them, and one line with its verdict at its end.

#ifndef PP_TEXT_CHECK_GROUP_H
#define PP_TEXT_CHECK_GROUP_H

#include <stdbool.h>

#include <windows.h>

#include "test_output.h"

// How many failures of one group have a line of their own.
#define PP_GROUP_LINES 4U

struct pp_group {
    struct pp_test_run *run;
    // The line with the verdict is "<area>: <name> pass" or "... fail".
    const char *area;
    const char *name;
    unsigned failed;
};

struct pp_group pp_group_begin(struct pp_test_run *run, const char *area, const char *name);

// Returns passed. When it is false, the line says what was wanted and what was found.
bool pp_expect(struct pp_group *group, bool passed, const char *format, ...)
    __attribute__((format(printf, 3, 4)));

void pp_group_end(const struct pp_group *group);

// The text in UTF-8, in one of a few buffers that the calls take in turn, for the lines.
const char *pp_utf8(const WCHAR *text);

bool pp_runs_under_wine(void);

#endif
