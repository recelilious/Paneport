// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The layout probes of the device test flavor (docs/design/runtime-ios.md section 5.4). The
// Wine fork places the images whose code the host runs itself in the JIT code pool, and how it
// does so rests on what a device allows with a region that a debugger prepared, which no
// simulated broker can answer. Each probe tries one design on the last region of the pool and
// runs the verification probe's routine there:
//
// - replace (P1, the design that a device refused, section 5.4): a range in the middle of the
//   region is replaced by ordinary memory with a fixed mapping, and the pages before and after
//   it must still run.
// - remap (P2): one prepared page is mapped a second time at another address, readable and
//   executable, and must run there. Code would then cost the pool its own size only.
// - protect (P3): a prepared page is made writable, written, made executable again, and must
//   run. The macOS backend lowers the view's maximum protection, so it refuses this there.
//
// The probes change the pool for good, so they run in a launch that starts no session
// afterwards. Test builds only.

#ifndef PANEPORT_HOST_JIT_LAYOUT_PROBE_H
#define PANEPORT_HOST_JIT_LAYOUT_PROBE_H

#include <stdint.h>

#include "paneport/common.h"

// The probes.
#define PP_JIT_LAYOUT_REPLACE 1U
#define PP_JIT_LAYOUT_REMAP 2U
#define PP_JIT_LAYOUT_PROTECT 3U

// What a probe found: every routine ran; the system refused a step, with its kern_return_t as
// the detail, or -1 when the signal dispatcher refused the second mapping's range; a routine
// faulted, with the signal; or a routine returned another value, with that value.
#define PP_JIT_LAYOUT_PASSED 0U
#define PP_JIT_LAYOUT_REFUSED 1U
#define PP_JIT_LAYOUT_FAULTED 2U
#define PP_JIT_LAYOUT_WRONG_VALUE 3U

// Runs a probe on the pool's last region. Returns PP_OK with the outcome and its detail;
// PP_E_INVALID_ARGUMENT for another probe; PP_E_JIT_NOT_READY without a ready pool; PP_E_BUSY
// while a session runs, whose code lives in the pool. Any thread outside signal context, one
// at a time, and never beside the verification probe.
pp_status_t pp_jit_layout_probe(uint32_t probe, uint32_t *outcome, int64_t *detail);

#endif // PANEPORT_HOST_JIT_LAYOUT_PROBE_H
