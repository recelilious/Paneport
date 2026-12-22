// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The log of DXMT in a case with "frame_rate_cap" (S6.6.3) or "drawable" (S8.4.1). DXMT writes its
// log to a file only when DXMT_LOG_PATH names a folder, as a Windows path of the program's prefix,
// so the harness makes a folder of its own in the prefix, names it in that variable, and reads the
// file after the
// run: when DXMT reads DXMT_CONFIG it logs "Found config env: " and the whole value, so the line
// holds "d3d11.preferredMaxFrameRate=<cap>" as one of the value's entries, which shows that the
// setting reached it. The log can name the graphics device and paths, so it stays in the prefix:
// the harness copies none of it into the case's logs, and a failure's message names the file below
// the prefix, the line that was expected and the names of
// the files that the folder holds, never the file's content. Every function runs on the harness's
// only thread.

#ifndef PP_HARNESS_DXMT_LOG_H
#define PP_HARNESS_DXMT_LOG_H

#include <stdbool.h>
#include <stddef.h>

// The variable that names DXMT's log folder, which the harness owns.
#define PP_DXMT_LOG_VARIABLE "DXMT_LOG_PATH"

// The folder as the program sees it, and the same folder below the prefix. It is a Windows path
// without a final separator, which DXMT adds, and shorter than MAX_PATH, which DXMT reads the
// variable with.
#define PP_DXMT_LOG_WINDOWS_FOLDER "C:\\paneport-tests\\dxmt-log"
#define PP_DXMT_LOG_PREFIX_FOLDER "drive_c/paneport-tests/dxmt-log"

// Writes "DXMT_LOG_PATH=<the Windows folder>", the entry that the harness adds to the environment
// of a case that reads the log, into entry. Returns false when it does not fit.
bool pp_dxmt_log_entry(char *entry, size_t size);

// Writes the name of the log that DXMT's d3d11 module makes for a program, its file name without
// ".exe" and then "_d3d11.log", into name. Returns false when it does not fit.
bool pp_dxmt_log_file_name(const char *program, char *name, size_t size);

// Writes the line that DXMT's log holds for a cap, without the level that starts each line, into
// line. Returns false when it does not fit.
bool pp_dxmt_log_line(unsigned cap, char *line, size_t size);

// Makes the log folder below the prefix, whose drive C: holds the folder paneport-tests already.
// A file of an earlier run in it is removed, since DXMT writes the file anew. On failure it
// writes a message into error and returns false.
bool pp_dxmt_log_prepare(const char *prefix, char *error, size_t error_size);

// Checks that the log of program below the prefix holds the line of cap: a line with the message
// after its level, nothing or a space before it, and then the whole value of DXMT_CONFIG, whose
// entries are apart by semicolons and whose last entry for the cap must give the cap. A line that
// is longer than 511 bytes is not judged. On failure it writes a message into message that names
// the file as a path below the prefix and the Windows path that the program saw, and the line
// that was expected, and returns false.
bool pp_dxmt_log_check(const char *prefix, const char *program, unsigned cap, char *message,
                       size_t message_size);

// Finds what the log of program below the prefix says last of the scaler that upscales the frames
// (d3d11_swapchain.cpp of the DXMT fork), and writes it into message: "spatial scaler, <sizes>"
// with MetalFX, or "no spatial scaler, <sizes>: <reason>". The fork writes these texts itself, and
// they name no device and no path. Returns false when the log is not there or says nothing of a
// scaler, with a message that says so.
bool pp_dxmt_log_scaler(const char *prefix, const char *program, char *message,
                        size_t message_size);

#endif
