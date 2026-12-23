// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What the mode --try (try.h) reports: lines of a fixed form on the standard output, which
// docs/design/dock-host.md section 7.5 defines and which the app reads. Only the builds with that
// mode hold this file. The program that ships writes nothing (eng/mac/build-dockhost.sh checks it).
//
// Each line is written with one WriteFile and none waits in a buffer, so what a run learned before
// a crash or a time limit is there. No line holds a path, an address or a name of a person.

#ifndef DOCK_REPORT_H
#define DOCK_REPORT_H

#include <stdint.h>

#include "exit_codes.h"
#include "sha256.h"

// How every line begins, since the client's library may print on the same output.
#define DOCK_REPORT_MARK "dock-try: "

// The longest line in bytes, with its mark and its line feed, and the most lines of a run.
#define DOCK_REPORT_LINE_MAX 128U
#define DOCK_REPORT_LINES_MAX 160U

// The most modules that are named, and the longest name of one.
#define DOCK_REPORT_MODULES_MAX 100U
#define DOCK_REPORT_MODULE_NAME_MAX 64U

// What a run finds out. dock_report_end reports as "unknown" what the run did not learn.
enum dock_fact {
    DOCK_FACT_LIBRARY_SIZE,
    DOCK_FACT_LIBRARY_SHA256,
    DOCK_FACT_EXPORT_X1,
    DOCK_FACT_EXPORT_X2,
    DOCK_FACT_EXPORT_X3,
    DOCK_FACT_OBJECT,
    DOCK_FACT_FAILURE_CODE,
    DOCK_FACT_GUARD,
    DOCK_FACT_CLOSE_BYTE,
    DOCK_FACT_TIME_LIBRARY,
    DOCK_FACT_TIME_EXPORTS,
    DOCK_FACT_TIME_OBJECT,
    DOCK_FACT_TIME_CLOSE,
    DOCK_FACT_TIME_WAIT,
    DOCK_FACT_THREADS_BEFORE,
    DOCK_FACT_THREADS_AFTER,
    DOCK_FACT_MODULES,
    DOCK_FACTS,
};

// The first line. Called once, before anything else is reported.
void dock_report_begin(void);

// A step begins.
void dock_report_step(const char *name);

// A fact with a word of ours, or with a number. The first report of a fact counts.
void dock_report_word(enum dock_fact fact, const char *word);
void dock_report_number(enum dock_fact fact, uint64_t number);
void dock_report_sha256(const uint8_t digest[DOCK_SHA256_SIZE]);

// The guard refused this entry of the object's table.
void dock_report_refused_entry(unsigned entry);

// Names one loaded module by its base name. A name that is too long or that holds anything but
// letters, digits, ".", "_", "+" and "-" is reported as "unknown".
void dock_report_module(const wchar_t *name);

// How long dock_report_end waits for a line that another thread is writing, in milliseconds.
#define DOCK_REPORT_END_WAIT 1000U

// Reports every fact that is still missing as "unknown", and the exit code last, after the first
// line if dock_report_begin was never called. No line follows:
// another thread that wants to write one waits until the process is gone. When another thread is
// stuck in a line, because nobody reads the output, nothing is reported. A write of its own can get
// stuck in the same way, so the caller has to see to it that the process ends all the same.
void dock_report_end(enum dock_exit code);

#endif
