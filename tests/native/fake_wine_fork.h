// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What the fake Wine fork of fake_wine_fork.c writes, and the exit codes of its process, which
// test_session.c expects.

#ifndef PANEPORT_TESTS_FAKE_WINE_FORK_H
#define PANEPORT_TESTS_FAKE_WINE_FORK_H

// How many pool regions the fake keeps of what the bridge's get_jit_pool lists; a pool has at
// most seven.
#define FAKE_FORK_POOL_CAPACITY 16U

// The exit code of the process in the mode normal.
#define FAKE_FORK_EXIT_CODE 3U

// The exit code of a process that ends before it finishes its start (STATUS_DLL_NOT_FOUND).
#define FAKE_FORK_START_FAILURE 0xC0000135U

// The exit code of a waiting process that the session's stop ends, and that of the launched process
// of the mode dock_host once it signed off.
#define FAKE_FORK_STOPPED_EXIT_CODE 9U
#define FAKE_FORK_SIGN_OFF_EXIT_CODE 11U

// The exit code of a process that ends by itself just before process_terminate answers, as
// fake_fork_refuse_ends has it.
#define FAKE_FORK_OWN_EXIT_CODE 13U

// The exit code that the query reports in the mode query_exited, which the bridge never reports.
#define FAKE_FORK_QUERY_EXIT_CODE 42U

// The handle and the exit code of the process that fake_fork_other_process plays, which the host
// did not launch.
#define FAKE_FORK_OTHER_PROCESS 77U
#define FAKE_FORK_OTHER_EXIT_CODE 5U

// A line of 600 bytes, longer than a log line holds.
#define FAKE_FORK_X10 "xxxxxxxxxx"
#define FAKE_FORK_X100                                                                             \
    FAKE_FORK_X10 FAKE_FORK_X10 FAKE_FORK_X10 FAKE_FORK_X10 FAKE_FORK_X10 FAKE_FORK_X10            \
        FAKE_FORK_X10 FAKE_FORK_X10 FAKE_FORK_X10 FAKE_FORK_X10
#define FAKE_FORK_LONG_LINE                                                                        \
    FAKE_FORK_X100 FAKE_FORK_X100 FAKE_FORK_X100 FAKE_FORK_X100 FAKE_FORK_X100 FAKE_FORK_X100

// A line with characters of two, three and four bytes.
#define FAKE_FORK_BYTES_LINE "bytes: \xc3\xa9 \xe2\x82\xac \xf0\x9f\x98\x80 end"

// The standard output: a line that ends with CR LF, one with LF, the long line, the line of
// characters with CR LF, and a last line without a line break.
#define FAKE_FORK_OUTPUT                                                                           \
    "first line\r\n"                                                                               \
    "second line\n" FAKE_FORK_LONG_LINE "\n" FAKE_FORK_BYTES_LINE "\r\n"                           \
    "last line"

// The standard error.
#define FAKE_FORK_ERRORS "an error line\n"

// The mode flood: how many lines the process writes and the runtime logs, more than the host's
// log queue holds, and their text.
#define FAKE_FORK_FLOOD_LINES 1500U
#define FAKE_FORK_FLOOD_TEXT "a line of the flood"

// The line that the process writes in the mode late_output after it reported its end.
#define FAKE_FORK_LATE_LINE "a line after the end was reported"

// What the modes refuse and crashed print to descriptor 2, and the exit code of the process of the
// mode crashed (STATUS_ACCESS_VIOLATION).
#define FAKE_FORK_REFUSAL_LINE "fake runtime: the reason of the refusal"
#define FAKE_FORK_CRASH_LINE "wine: Unhandled page fault"
#define FAKE_FORK_CRASH_EXIT_CODE 0xC0000005U

#endif // PANEPORT_TESTS_FAKE_WINE_FORK_H
