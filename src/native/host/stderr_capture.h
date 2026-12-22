// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The capture of the host process's descriptor 2 while a session runs, in the framework. Wine reads
// descriptor 2 once, when its runtime initialises, and turns its default err and fixme output off
// when the descriptor is /dev/null, as it can be in an iOS app; and the reasons for which a Windows
// process's first thread is aborted, or the runtime's server ends a process, are printed to
// descriptor 2 only, as DXMT's log is. Without them the export of a game that failed holds little
// more than an exit code. So the session replaces descriptor 2, before the runtime loads, with the
// write end of a pipe whose read end a reader thread of the host drains: it splits the bytes into
// lines as the guest's output is split (guest_output.h), and queues each line as a log line of the
// runtime (PP_LOG_SOURCE_RUNTIME) at PP_LOG_WARNING, with the prefix "stderr: " so that it differs
// from the fork's own runtime lines. A line longer than a log line is cut with "...", and the rest
// of it is left out, because the redaction of an export looks at one log line at a time and knows a
// path by its beginning. The log callback is the only place where a line goes.
//
// What ships bounds the capture (pp_stderr_bound_t): the first lines go out as they come, and of
// the later ones the newest wait in memory and go out when the capture ends, behind one line,
// "stderr: N lines left out", for those between. So a game that prints without end costs the
// record a fixed number of lines, each no longer than a log line, and the last words before a
// failure are among them. When the whole app dies, by a crash or because the player closed it over
// a game that hangs, the lines that wait and their count die with it. The device's test flavor has
// no bound (PANEPORT_STDERR_UNBOUNDED in session.c).
//
// The write end is non-blocking, so that a write to descriptor 2 never waits for the reader: when
// the pipe is full the write fails with EAGAIN and those bytes are lost, which no host code can
// count, since the writer is the runtime's own. The reader never stops draining: it posts, waiting
// at most 20 ms per line, and a line that finds the log queue full is dropped and counted, and the
// count is reported in one line, "stderr: N lines dropped", once room returns. The capture is made
// at most once per process and lasts until the session ends (below); the tests' static builds and
// the harness do not call it, since they write to descriptor 2 themselves.
//
// The capture ends with the Windows session. pp_stderr_capture_stop gives descriptor 2 back as the
// launch had it, before it wakes the reader, which then takes what the pipe still held, queues it
// and ends. Whatever descriptor 2 receives afterwards, such as a UIKit line that NSLog writes when
// a system sheet closes, is not Wine's and never becomes a line of the runtime. A copy of the
// pipe's write end that some code made during the session does not keep the reader going: it ends
// once a look finds the pipe empty, and the stop waits for it at most half a second, so a copy
// that keeps writing can add lines until then. The host makes no such copy.

#ifndef PANEPORT_HOST_STDERR_CAPTURE_H
#define PANEPORT_HOST_STDERR_CAPTURE_H

#include <stdint.h>

#include "paneport/common.h"

// The prefix that every captured line carries.
#define PP_STDERR_PREFIX "stderr: "

// The bound of what ships. Together they stay below the 1000 warnings that a session record still
// takes once it is full (docs/design/session-flow.md section 8), and with at most 511 bytes to a
// line, below 350 KiB.
#define PP_STDERR_FIRST_LINES 500U
#define PP_STDERR_LAST_LINES 200U

// How many lines a capture delivers at most: the first ones, and the newest of those after them.
// last_lines is at least 1.
typedef struct pp_stderr_bound_t {
    uint32_t first_lines;
    uint32_t last_lines;
} pp_stderr_bound_t;

// Captures descriptor 2 as described above, with the bound, or every line for NULL, and logs one
// line of the host about what descriptor 2 was before. The host must run (pp_init succeeded), so
// that the lines have a queue. Returns PP_OK, also when an earlier call made the capture, whose
// bound then stays, or PP_E_SYSTEM when memory, a pipe, the thread or the redirection failed, in
// which case descriptor 2 is as it was.
pp_status_t pp_stderr_capture_start(const pp_stderr_bound_t *bound);

// Ends the capture: puts descriptor 2 back as pp_stderr_capture_start found it (open on the same
// file, with its own flags, or closed if it was closed), lets the reader queue the bytes that the
// pipe held, waits for it for at most half a second, and logs one host line. Does nothing when no
// capture runs, also on a second call. Any thread.
void pp_stderr_capture_stop(void);

#endif // PANEPORT_HOST_STDERR_CAPTURE_H
