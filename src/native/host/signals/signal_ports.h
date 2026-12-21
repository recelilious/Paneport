// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The Mach exception ports that the ownership check of test builds compares (C-0005 section 4,
// docs/design/signals.md section 11): the exception port for EXC_MASK_BAD_ACCESS of the thread
// that called pp_init, and the task's exception ports for the kinds of exception that CoreCLR
// takes. pp_init records them; the check reads them again and compares. Test builds only.
// Nothing here runs in a signal handler.

#ifndef PANEPORT_HOST_SIGNAL_PORTS_H
#define PANEPORT_HOST_SIGNAL_PORTS_H

#include <stdbool.h>
#include <stdint.h>

#include "paneport/common.h"

// What pp_signal_ports_compare found.
enum {
    PP_PORTS_SAME = 0,
    PP_PORTS_THREAD_CHANGED = 1,
    PP_PORTS_THREAD_UNREADABLE = 2,
    PP_PORTS_TASK_CHANGED = 3,
    PP_PORTS_TASK_UNREADABLE = 4,
};

// Reads and keeps the ports of the calling thread, which is the thread that calls pp_init, and
// of the task, and keeps the send rights that the system gave with them, so that a port keeps
// its name for the comparison. Returns PP_OK, or PP_E_SYSTEM with the message set when the
// system refuses a read.
pp_status_t pp_signal_ports_record(void);

// Gives the rights back and forgets the ports. A call without a record does nothing.
void pp_signal_ports_forget(void);

// Compares the ports now with the recorded ones: the port of the recorded thread, which counts
// as unchanged once that thread has ended, at whichever step of its end the read meets it, and
// the task's. Returns PP_PORTS_SAME, also without a record, or the first difference.
// mach_result receives the Mach result of the read that failed for PP_PORTS_THREAD_UNREADABLE
// and PP_PORTS_TASK_UNREADABLE, and KERN_SUCCESS otherwise. Any thread.
int pp_signal_ports_compare(int32_t *mach_result);

// Whether the recorded thread had an exception port for EXC_MASK_BAD_ACCESS when it was
// recorded, which the main thread has under CoreCLR (coreclr-signals.md section 5).
bool pp_signal_ports_thread_has_bad_access(void);

#endif // PANEPORT_HOST_SIGNAL_PORTS_H
