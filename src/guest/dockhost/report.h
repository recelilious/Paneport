// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What the modes of try.h report: lines of a fixed form on the standard output, which
// docs/design/dock-host.md defines, version 1 for the first round in section 7.5, version 2 for the
// second one in section 7.6 and version 3 for the third one in section 7.7. Only the builds with
// these modes hold this file. The program that ships writes nothing (eng/mac/build-dockhost.sh
// checks it).
//
// Each line is written with one WriteFile and none waits in a buffer, so what a run learned before
// a crash or a time limit is there. No line holds a path, an address, a name of a person or
// anything else that comes from an account.
//
// Two kinds of lines are no facts, and only the first and the second round write them: the loader's
// error and the faults. No complete report needs them, and its end writes no "unknown" for them.

#ifndef DOCK_REPORT_H
#define DOCK_REPORT_H

#include <stdbool.h>
#include <stdint.h>
#include <wchar.h>

#include "exit_codes.h"
#include "object_check.h"
#include "sha256.h"

// How every line begins, since the client's library may print on the same output.
#define DOCK_REPORT_MARK "dock-try: "

// The longest line in bytes, with its mark and its line feed.
#define DOCK_REPORT_LINE_MAX 128U

// The most modules that are named, and the longest name of one.
#define DOCK_REPORT_MODULES_MAX 100U
#define DOCK_REPORT_MODULE_NAME_MAX 64U

// The most faults that are reported. One that happens again at its place is not counted again.
#define DOCK_REPORT_FAULTS_MAX 8U

// The forms that a report can have.
enum dock_report_version {
    DOCK_REPORT_FIRST_ROUND,
    DOCK_REPORT_SECOND_ROUND,
    DOCK_REPORT_THIRD_ROUND,
};

// What a run finds out. Each version has its own facts, and report.c lists them. dock_report_end
// reports as "unknown" what the run did not learn.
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
    // Only in the second round and the third.
    DOCK_FACT_GUARD_X1,
    DOCK_FACT_GUARD_C3,
    DOCK_FACT_GUARD_C4,
    DOCK_FACT_GUARD_C5,
    DOCK_FACT_GUARD_C6,
    DOCK_FACT_GUARD_C7,
    DOCK_FACT_ANSWER_C2,
    DOCK_FACT_ANSWER_C10,
    DOCK_FACT_ANSWER_C11,
    DOCK_FACT_ANSWER_C1_OPEN,
    DOCK_FACT_ANSWER_C3,
    DOCK_FACT_ANSWER_C4,
    DOCK_FACT_ANSWER_C5,
    DOCK_FACT_ANSWER_C6,
    DOCK_FACT_ANSWER_C7,
    DOCK_FACT_ANSWER_X2,
    DOCK_FACT_ANSWER_B1,
    DOCK_FACT_ANSWER_SIZES,
    DOCK_FACT_ANSWER_H4,
    DOCK_FACT_ANSWER_H5,
    DOCK_FACT_ANSWER_U3,
    DOCK_FACT_ANSWER_U4,
    DOCK_FACT_ANSWER_U15,
    DOCK_FACT_ANSWER_U16,
    DOCK_FACT_ANSWER_U20,
    DOCK_FACT_ANSWER_U22,
    DOCK_FACT_ANSWER_A2,
    DOCK_FACT_ANSWER_A3,
    DOCK_FACT_ANSWER_C13,
    DOCK_FACT_ANSWER_C1_CLOSED,
    DOCK_FACT_VALUE_H5,
    DOCK_FACT_VALUE_U4,
    DOCK_FACT_VALUE_U5,
    DOCK_FACT_VALUE_U16,
    DOCK_FACT_VALUE_A2,
    DOCK_FACT_LENGTH_A3,
    DOCK_FACT_EVENTS,
    DOCK_FACT_EVENTS_KNOWN,
    DOCK_FACT_EVENTS_OWN_USER,
    DOCK_FACT_EVENTS_E1,
    DOCK_FACT_EVENTS_E2,
    DOCK_FACT_EVENTS_E3,
    DOCK_FACT_SIZE_EVENT,
    DOCK_FACT_ENDED_AT,
    DOCK_FACT_SHUTDOWN,
    DOCK_FACT_TIME_SESSION,
    DOCK_FACT_TIME_INTERFACES,
    DOCK_FACT_TIME_EVENTS,
    DOCK_FACT_TIME_ANSWERS,
    DOCK_FACT_TIME_SHUTDOWN,
    // Only in the third round. "in" stands for the time after U1, and "off" for that after U19.
    DOCK_FACT_MODE,
    DOCK_FACT_TOKEN,
    DOCK_FACT_TOKEN_WIPED,
    DOCK_FACT_EVENTS_DROPPED,
    DOCK_FACT_ANSWER_X2_IN,
    DOCK_FACT_ANSWER_B1_IN,
    DOCK_FACT_ANSWER_SIZES_IN,
    DOCK_FACT_SIZE_EVENT_IN,
    DOCK_FACT_ANSWER_U2,
    DOCK_FACT_VALUE_U2,
    DOCK_FACT_REFUSAL,
    DOCK_FACT_REFUSAL_RESULT,
    DOCK_FACT_REFUSAL_RETRIES,
    DOCK_FACT_E5_SEEN,
    DOCK_FACT_ANSWER_E5,
    DOCK_FACT_VALUE_U6,
    DOCK_FACT_ANSWER_U3_IN,
    DOCK_FACT_ANSWER_U4_IN,
    DOCK_FACT_VALUE_U4_IN,
    DOCK_FACT_VALUE_U5_IN,
    DOCK_FACT_VALUE_U7,
    DOCK_FACT_VALUE_A13,
    DOCK_FACT_LATER_END,
    DOCK_FACT_LICENSES_REST,
    DOCK_FACT_ANSWER_I2,
    DOCK_FACT_ANSWER_U10_KNOWN,
    DOCK_FACT_ANSWER_U10_OTHER,
    DOCK_FACT_ANSWER_U11,
    DOCK_FACT_ANSWER_U11_KNOWN,
    DOCK_FACT_ANSWER_U10_LIST,
    DOCK_FACT_ANSWER_A1,
    DOCK_FACT_LAYOUT_A1,
    DOCK_FACT_SIGN_OFF,
    DOCK_FACT_ANSWER_U3_OFF,
    DOCK_FACT_ANSWER_U4_OFF,
    DOCK_FACT_VALUE_U4_OFF,
    DOCK_FACT_TIME_TOKEN,
    DOCK_FACT_TIME_SIGN_IN,
    DOCK_FACT_TIME_SIGNED_IN,
    DOCK_FACT_TIME_LICENSES,
    DOCK_FACT_TIME_SIGN_OFF,
    DOCK_FACTS,
};

// Says which form the report has. Without a call it is that of the first round.
void dock_report_choose(enum dock_report_version chosen);

// The first line. Called once, before anything else is reported.
void dock_report_begin(void);

// A step begins.
void dock_report_step(const char *name);

// A function of the interface record is called now. The ID is printed in lowercase. The third round
// reports a function that it asks in a loop only once in each step.
void dock_report_call(const char *id);

// A fact with an ID of the record.
void dock_report_id(enum dock_fact fact, const char *id);

// What stands in front of a fact's value, such as "guard-c3".
const char *dock_report_name(enum dock_fact fact);

// The time in milliseconds, from a clock that only counts up, and how long something took that
// began then.
int64_t dock_report_clock(void);
void dock_report_time(enum dock_fact fact, int64_t began);

// A fact with a word of ours, or with a number. The first report of a fact counts.
void dock_report_word(enum dock_fact fact, const char *word);
void dock_report_number(enum dock_fact fact, uint64_t number);
void dock_report_sha256(const uint8_t digest[DOCK_SHA256_SIZE]);

// What the guard says of an object.
void dock_report_object(enum dock_fact fact, const struct dock_object_check *check);

// Names one loaded module by its base name. A name that is too long or that holds anything but
// letters, digits, ".", "_", "+" and "-" is reported as "unknown".
void dock_report_module(const wchar_t *name);

// The last error that Windows left when it refused the library. Called once at most.
void dock_report_loader_error(uint32_t error);

// Reports a fault, from the handler of faults.h: its exception code, what the instruction wanted
// to do with the address, as docs/design/dock-host.md section 7.5 names it, and the image by its
// name with the offset in it. The name is checked as a module's is, so a caller gives L"none" for
// no image and an empty name for one without a name. A fault that the report has already writes no
// second line, so that a library that probes memory leaves room for others. It waits for the line
// of another thread only as long as dock_report_end does, and drops the fault then. False once no
// further fault is taken.
bool dock_report_fault(uint32_t code, const char *access, const wchar_t *module, uint32_t offset);

// How long dock_report_end and dock_report_fault wait for a line that another thread is writing,
// in milliseconds.
#define DOCK_REPORT_END_WAIT 1000U

// Reports every fact that is still missing as "unknown", and the exit code last, after the first
// line if dock_report_begin was never called. No line follows:
// another thread that wants to write one waits until the process is gone. When another thread is
// stuck in a line, because nobody reads the output, nothing is reported. A write of its own can get
// stuck in the same way, so the caller has to see to it that the process ends all the same.
void dock_report_end(enum dock_exit code);

#endif
