// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The layout suite of the device test flavor (docs/design/runtime-ios.md section 5.4): the
// questions that the layout probes of jit_layout_probe.h left open about how the Wine fork may
// place the code of the images it loads next to the JIT code pool, each as a probe that runs
// once per launch and answers with one line of text. They run on the ready pool of a launch
// that chose a diagnostic plan (jit_provider.h), after which no session starts. Test builds
// only.
//
// A probe works on sets of four pages of the pool's regions. Set k of a region starts k times
// 16 MiB and 4 MiB in, which avoids the pages of the verification probe, and its neighbours are
// the page before the set and the page after it; the neighbours must keep running code while
// the set is changed. L is the last region and U the one before it, the one whose view keeps the
// debugger's maximum protection under the suite plan. U3 takes the eight pages at the top of U
// instead of a set. A probe that the plan or the pool does not fit answers "not run: <reason>".
// Every probe that changes the pool marks its set, so that A1, which runs every page, leaves it
// out.
//
// The text never starts with the probe's id: the page that shows it writes the id first.

#ifndef PANEPORT_HOST_JIT_LAYOUT_SUITE_H
#define PANEPORT_HOST_JIT_LAYOUT_SUITE_H

#include <stddef.h>
#include <stdint.h>

#include "paneport/common.h"

// The probes. Their numbers are those of PP_TEST_JIT_SUITE_ in paneport/testing.h.
#define PP_JIT_SUITE_E0 1U
#define PP_JIT_SUITE_E1 2U
#define PP_JIT_SUITE_E2 3U
#define PP_JIT_SUITE_A0 4U
#define PP_JIT_SUITE_A1 5U
#define PP_JIT_SUITE_B1 6U
#define PP_JIT_SUITE_B2 7U
#define PP_JIT_SUITE_B3 8U
#define PP_JIT_SUITE_B4 9U
#define PP_JIT_SUITE_B5 10U
#define PP_JIT_SUITE_B6 11U
#define PP_JIT_SUITE_B7 12U
#define PP_JIT_SUITE_U1 13U
#define PP_JIT_SUITE_U2 14U
#define PP_JIT_SUITE_P2B 15U
#define PP_JIT_SUITE_S1 16U
#define PP_JIT_SUITE_S2 17U
#define PP_JIT_SUITE_S3 18U
#define PP_JIT_SUITE_S4 19U
#define PP_JIT_SUITE_Z 20U
#define PP_JIT_SUITE_U3 21U

// The number of the last probe: every table and bound of the suite goes by it.
#define PP_JIT_SUITE_LAST PP_JIT_SUITE_U3

// Runs a probe and writes its text, NUL-terminated and cut to size, into text: one line, or one
// line per region for E0, separated by line feeds. Returns PP_OK, also when the probe did not
// run or found a problem, which the text says; PP_E_INVALID_ARGUMENT for another probe, a NULL
// text or a size of 0; PP_E_JIT_NOT_READY without a ready pool; PP_E_BUSY while a session runs,
// whose code lives in the pool, or while another probe runs. A probe that already ran in this
// launch answers "not run: already run in this launch". Any thread outside signal context.
pp_status_t pp_jit_layout_suite(uint32_t probe, char *text, size_t size);

#endif // PANEPORT_HOST_JIT_LAYOUT_SUITE_H
