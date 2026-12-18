// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The fault trail's report in test builds of the framework (PANEPORT_FAULT_TRAIL, set with
// PANEPORT_TEST_BUILD for the framework form only, as PANEPORT_STDERR_CAPTURE is). The first device
// run of console.exe ended with its first thread aborted by Wine 68 ms after its start, after a
// stack overflow built from nested exceptions, and nothing said which faults the host's signal
// handler had routed to the guest's handler before that. The dispatcher keeps the first eight in
// a trail (signals/fault_trail.h); this file logs them when a Windows process ends, with the
// counts of the session and, for each address, the region that the host knows to hold it:
//
//   - the session start notes the images (the host's and the Wine runtime's, whose load addresses
//     it logs) and the pool's regions (jit/jit_pool_report.h), which fills the table of regions;
//   - the end of a process logs the counts and one line for each recorded fault (fault_text.h).
//
// A launch runs one session, and no fault reaches the guest handler before it starts, so the
// trail, which counts from the start of the process, is the session's; the counters of handled and
// declined faults are read at the session's start and subtracted, since the trail has no part in
// them. The functions run outside signal context.

#ifndef PANEPORT_HOST_FAULT_REPORT_H
#define PANEPORT_HOST_FAULT_REPORT_H

#include <stdint.h>

#include "fault_text.h"

// Starts the report of a session: empties the table of regions and reads the counters of handled
// and declined faults, which the report subtracts. The session's start calls it before the notes
// below.
void pp_fault_report_session_started(void);

// Adds an image, or a pool region, to the table of regions. Each returns false when the table did
// not take it (fault_text.h).
bool pp_fault_report_note_image(const pp_fault_image_t *image);
bool pp_fault_report_note_pool_region(const pp_fault_pool_region_t *pool);

// Logs the counts of the session's guest faults and one line for each recorded fault, all at the
// given level: PP_LOG_INFO or PP_LOG_WARNING.
void pp_fault_report_log(int32_t level);

#endif // PANEPORT_HOST_FAULT_REPORT_H
