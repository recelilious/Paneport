// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The capture of the host process's descriptor 2 in test builds. Wine reads descriptor 2 once, when
// its runtime initialises, and turns its default err and fixme output off when the descriptor is
// /dev/null, as it can be in an iOS app; and the reasons for which a Windows process's first thread
// is aborted, or the runtime's server ends a process, are printed to descriptor 2 only. A device
// run then shows no cause. So test builds replace descriptor 2, before the runtime loads, with the
// write end of a pipe whose read end a reader thread of the host drains: it splits the bytes into
// lines as the guest's output is split (guest_output.h), and queues each line as a log line of the
// runtime (PP_LOG_SOURCE_RUNTIME) at PP_LOG_WARNING, with the prefix "stderr: " so that it differs
// from the fork's own runtime lines.
//
// The write end is non-blocking, so that a write to descriptor 2 never waits for the reader: when
// the pipe is full the write fails with EAGAIN and those bytes are lost, which no host code can
// count, since the writer is the runtime's own. The reader never stops draining: it posts without
// waiting, and a line that finds the log queue full is dropped and counted, and the count is
// reported in one line, "stderr: N lines dropped", once room returns. The capture is made at most
// once per process and stays for its life; shipped builds never compile it in, and the tests'
// static builds and the harness do not call it, since they write to descriptor 2 themselves.

#ifndef PANEPORT_HOST_STDERR_CAPTURE_H
#define PANEPORT_HOST_STDERR_CAPTURE_H

#include "paneport/common.h"

// The prefix that every captured line carries.
#define PP_STDERR_PREFIX "stderr: "

// Captures descriptor 2 as described above, and logs one line of the host about what descriptor 2
// was before. The host must run (pp_init succeeded), so that the lines have a queue. Returns
// PP_OK, also when an earlier call made the capture, or PP_E_SYSTEM when a pipe, the thread or
// the redirection failed, in which case descriptor 2 is as it was. The main thread.
pp_status_t pp_stderr_capture_start(void);

#endif // PANEPORT_HOST_STDERR_CAPTURE_H
