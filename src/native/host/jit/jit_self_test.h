// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The self-test of the device test flavor (docs/design/jit.md section 7.1): the first page of
// every region of the pool gets a routine of the host's own, which does real work, and the host
// runs it from the executable view. The verification probe of jit_probe.h answers the question
// once, in the verifying state; this test asks it again on demand, on the ready pool, with a
// routine of a loop and an argument, and reports the protections of both views as well. Any
// fault is reported and never ends the app. Test builds only.
//
// The routine of region r, with n = 1000 + r and the tag r, returns the tag plus the sum of
// 1 to n. It lies in the first 24 bytes of the page and is wiped with zero words afterwards.

#ifndef PANEPORT_HOST_JIT_SELF_TEST_H
#define PANEPORT_HOST_JIT_SELF_TEST_H

#include <stdint.h>

#include "jit/jit_map.h"
#include "paneport/common.h"

// What the self-test found: every region passed; a routine faulted, with the signal as the
// detail; a routine returned another value, with that value; or a page had the wrong
// protection, with the index of its region.
#define PP_JIT_SELF_TEST_PASSED 0U
#define PP_JIT_SELF_TEST_FAULTED 1U
#define PP_JIT_SELF_TEST_WRONG_VALUE 2U
#define PP_JIT_SELF_TEST_PROTECTION 3U

// The words of the routine, from the instructions that they encode.
#define PP_JIT_SELF_TEST_MOV_X1_X0 0xAA0003E1U    // mov x1, x0
#define PP_JIT_SELF_TEST_MOVZ_X0 0xD2800000U      // movz x0, #tag; the tag goes in bits 5 to 20
#define PP_JIT_SELF_TEST_ADD_X0_X0_X1 0x8B010000U // add x0, x0, x1
#define PP_JIT_SELF_TEST_SUBS_X1_X1_1 0xF1000421U // subs x1, x1, #1
#define PP_JIT_SELF_TEST_BNE_TO_ADD 0x54FFFFC1U   // b.ne to the add, two words back
#define PP_JIT_SELF_TEST_RET 0xD65F03C0U          // ret

// The number of words of the routine: even, as pp_jit_probe_routine needs.
#define PP_JIT_SELF_TEST_WORDS 6U

// The count that region index counts to, and the argument that the routine receives.
#define PP_JIT_SELF_TEST_BASE_COUNT 1000U

// What the self-test found, with the regions that passed before it stopped.
typedef struct pp_jit_self_test_result_t {
    uint32_t outcome; // One of PP_JIT_SELF_TEST_PASSED and the others.
    int64_t detail;   // The signal, the returned value or the region's index; 0 for passed.
    uint32_t regions; // The regions that passed.
} pp_jit_self_test_result_t;

// Writes the words of region index's routine into words, PP_JIT_SELF_TEST_WORDS of them. The
// index must be below 4096, which a pool of at most PP_JIT_REGISTRY_REGIONS regions keeps.
void pp_jit_self_test_routine(uint32_t index, uint32_t *words);

// Returns the argument that region index's routine receives.
uint64_t pp_jit_self_test_argument(uint32_t index);

// Returns the value that region index's routine returns: the tag, which is the index, plus the
// sum of 1 to the argument.
uint64_t pp_jit_self_test_expected(uint32_t index);

// Runs the self-test over the regions, which the dispatcher must know as pool ranges, and stops
// at the first region that fails. It sets the probe handler and turns the probe mode on for its
// own run only, and leaves no routine behind. Any thread outside signal context; one at a time,
// and never beside the verification probe or a layout probe.
void pp_jit_self_test_run(const pp_jit_pool_region_t *regions, uint32_t count,
                          pp_jit_self_test_result_t *result);

// Runs the self-test over the pool. Returns PP_OK with the result; PP_E_INVALID_ARGUMENT for a
// NULL output; PP_E_JIT_NOT_READY without a ready pool; PP_E_BUSY while a session runs, whose
// code lives in the pool. Any thread outside signal context; one at a time.
pp_status_t pp_jit_self_test(uint32_t *outcome, int64_t *detail, uint32_t *regions);

#endif // PANEPORT_HOST_JIT_SELF_TEST_H
