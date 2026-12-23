// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// How long single operations take: memory accesses, locked instructions and flags, whose
// translation depends on the features that FEX finds, and the calls that ask the wineserver.

#ifndef PP_SPEED_CHECK_H
#define PP_SPEED_CHECK_H

#include "test_output.h"

// Prints one line per operation, "<area>: <operation>: <time> ns" for the processor's and "... us"
// for the wineserver's, each the time per operation in the fastest of several passes. The times
// are not judged. It checks only that every counter ends at its value and that every wait ends as
// it must, and returns whether they did.
bool pp_speed_report(struct pp_test_run *run, const char *area);

#endif
