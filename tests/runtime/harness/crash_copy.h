// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The crash record of a run of single mode, on the parent's side. The harness child hands the
// case's log folder to pp_init as the crash record folder (single_child.c), so the host writes
// <logs>/<case>/crash-record.bin there when a fault ends the child (docs/design/native-host.md
// section 8). The parent empties that name before each run, so that a record is from that run
// only, and after it moves the record to a name that holds the run's number, so that a later run
// does not replace it and CI's logs artifact carries it, with a short text beside it that says
// what the record holds. Every function here runs on the harness's only thread.

#ifndef PP_HARNESS_CRASH_COPY_H
#define PP_HARNESS_CRASH_COPY_H

#include <stdbool.h>
#include <stddef.h>

// The names that the host gives the record and its temporary file in the crash record folder.
#define PP_CRASH_COPY_SOURCE_NAME "crash-record.bin"
#define PP_CRASH_COPY_TEMPORARY_NAME "crash-record.tmp"

// The size of a record of version 2, which the host writes, and of version 1, which the summary
// still reads; where the message ends in both; and the size of the longest name that
// pp_crash_copy_collect makes.
#define PP_CRASH_COPY_RECORD_SIZE 160U
#define PP_CRASH_COPY_RECORD_SIZE_V1 128U
#define PP_CRASH_COPY_MESSAGE_END 128U
#define PP_CRASH_COPY_NAME_SIZE 48U

// Removes the record and its temporary file from folder. Returns false, with a message in error,
// when one exists and cannot be removed.
bool pp_crash_copy_clear(const char *folder, char *error, size_t error_size);

// Looks for the record in folder after run number run, from 1. When there is one, moves it to
// "crash-record-run<run>.bin", with its bytes unchanged, writes "crash-record-run<run>.txt" beside
// it, sets found and writes the record's name into name. Returns false, with a message in error,
// when a record exists and cannot be kept; a missing record is not an error.
bool pp_crash_copy_collect(const char *folder, unsigned run, bool *found, char *name,
                           size_t name_size, char *error, size_t error_size);

// Describes the bytes of a record of version 1 or 2 in one line per field, as the layout of
// section 8 reads it, with the link register and the first fault of version 2;
// bytes of another size or without the magic are named as such. Writes at most size bytes,
// including the NUL.
void pp_crash_copy_describe(const unsigned char *bytes, size_t length, char *text, size_t size);

#endif
