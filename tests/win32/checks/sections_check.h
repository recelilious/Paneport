// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What a program with sections of 4 KiB needs from the runtime: its data beside its constants in
// one host page of 16 KiB, relocated pointers in both, thread-local data, shared sections that do
// not start on a host page, and code beside data that the program writes.

#ifndef PP_SECTIONS_CHECK_H
#define PP_SECTIONS_CHECK_H

#include <stdbool.h>
#include <stdint.h>

#include "test_output.h"

// Prints the program's sections and runs the checks, each with a line of its own.
void pp_sections_check(struct pp_test_run *run);

#endif
