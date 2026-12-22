// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The priorities of threads: a thread that changes its own, one whose priority another thread
// changes, and one that gets a priority before it starts. Windows gives back what was set, and so
// does Wine, whatever the host made of it. What the host made of it is in the runtime's log, which
// the case thread_priorities checks (S6.6.4, docs/design/native-host.md section 13).

#ifndef PP_PRIORITY_CHECK_H
#define PP_PRIORITY_CHECK_H

#include "test_output.h"

// Runs the three checks, prints one line for each, and returns whether every one passed.
bool pp_priority_report(struct pp_test_run *run, const char *area);

#endif
