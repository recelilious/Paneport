// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The self-test of the JIT pool (docs/design/jit.md section 7.1): the words and the results of
// its routine; a refusal before the pool is ready; a pass in every region of a ready pool, which
// leaves zero words and can run again; a protection that is wrong on the first page of a view or
// of an alias; a view that holds no routine, which faults with its signal; and a view that holds
// another region's routine, which returns another value.

#include <mach/mach.h>
#include <mach/vm_map.h>
#include <signal.h>
#include <stdint.h>
#include <string.h>

#include "jit/jit_map.h"
#include "jit/jit_probe.h"
#include "jit/jit_provider.h"
#include "jit/jit_self_test.h"
#include "jit_test_support.h"
#include "paneport/host.h"
#include "paneport/jit.h"
#include "paneport/session.h"
#include "paneport/testing.h"
#include "pp_check.h"
#include "signals/signals.h"
#include "test_support.h"

// Drives the provider to ready with the macOS backend's simulated broker, and copies the pool.
static uint32_t make_ready_pool(pp_jit_pool_region_t *regions) {
    pp_start_host(NULL);
    pp_jit_set_limit_mib(8192U);
    PP_CHECK_EQUAL(pp_jit_set_enabler_opened(1U), PP_OK);
    (void)pp_jit_wait_for_state(PP_JIT_STATE_DEBUGGER_ATTACHED);
    PP_CHECK_EQUAL(pp_jit_request_pool(PP_JIT_POOL_DEFAULT_MIB), PP_OK);
    (void)pp_jit_wait_for_state(PP_JIT_STATE_READY);
    uint32_t count = 0U;
    pp_jit_pool_copy(regions, PP_JIT_MAX_REGIONS, &count);
    PP_CHECK_EQUAL(count, 4U);
    return count;
}

static uint64_t probe_handled(void) {
    pp_signal_counters_t counters;
    memset(&counters, 0, sizeof counters);
    counters.struct_size = (uint32_t)sizeof counters;
    pp_signals_read_counters(&counters);
    return counters.probe_handled;
}

static void poison(uint64_t address, vm_prot_t protection) {
    PP_CHECK_EQUAL(vm_protect(mach_task_self(), (vm_address_t)address,
                              (vm_size_t)pp_jit_page_size(), FALSE, protection),
                   KERN_SUCCESS);
}

// Checks that the words that the self-test wrote are gone from the first page of the view.
static void check_wiped(const pp_jit_pool_region_t *region) {
    for (uint32_t offset = 0U; offset < PP_JIT_PROBE_MAX_WORDS * 4U; offset++) {
        PP_CHECK_EQUAL(pp_jit_test_load_byte(region->exec_address + offset), 0U);
    }
}

// Leaves the routine of region index on the first page of a region, as the self-test writes it,
// but without taking it away.
static void plant_self_test_routine(const pp_jit_pool_region_t *region, uint32_t index) {
    uint32_t words[PP_JIT_SELF_TEST_WORDS];
    pp_jit_self_test_routine(index, words);
    const uint8_t *bytes = (const uint8_t *)words;
    for (uint32_t offset = 0U; offset < PP_JIT_SELF_TEST_WORDS * 4U; offset++) {
        pp_jit_test_store_byte(region->write_address + offset, bytes[offset]);
    }
    __asm__ volatile("dc cvau, %0\n"
                     "dsb ish\n"
                     "ic ivau, %1\n"
                     "dsb ish\n"
                     "isb\n"
                     :
                     : "r"(region->write_address), "r"(region->exec_address)
                     : "memory");
}

static void routine_words(void) {
    uint32_t words[PP_JIT_SELF_TEST_WORDS];
    pp_jit_self_test_routine(0U, words);
    // Assembled with clang for arm64: mov x1, x0; mov x0, #0; add x0, x0, x1; subs x1, x1, #1;
    // b.ne to the add, two words back; ret.
    PP_CHECK_EQUAL(words[0], 0xAA0003E1U);
    PP_CHECK_EQUAL(words[1], 0xD2800000U);
    PP_CHECK_EQUAL(words[2], 0x8B010000U);
    PP_CHECK_EQUAL(words[3], 0xF1000421U);
    PP_CHECK_EQUAL(words[4], 0x54FFFFC1U);
    PP_CHECK_EQUAL(words[5], 0xD65F03C0U);
    // The tag of region 5 is the immediate of the movz, which is mov x0, #5.
    pp_jit_self_test_routine(5U, words);
    PP_CHECK_EQUAL(words[1], 0xD28000A0U);
    PP_CHECK_EQUAL(PP_JIT_SELF_TEST_WORDS % 2U, 0U);
    PP_CHECK(PP_JIT_SELF_TEST_WORDS <= PP_JIT_PROBE_MAX_WORDS);

    PP_CHECK_EQUAL(pp_jit_self_test_argument(0U), 1000U);
    PP_CHECK_EQUAL(pp_jit_self_test_argument(3U), 1003U);
    // 1000 * 1001 / 2 and 1003 * 1004 / 2, plus the tag.
    PP_CHECK_EQUAL(pp_jit_self_test_expected(0U), 500500U);
    PP_CHECK_EQUAL(pp_jit_self_test_expected(3U), 503506U + 3U);
    // The results differ from region to region and stay far below the mark of a fault.
    for (uint32_t index = 1U; index < PP_JIT_MAX_REGIONS; index++) {
        PP_CHECK(pp_jit_self_test_expected(index) > pp_jit_self_test_expected(index - 1U));
        PP_CHECK(pp_jit_self_test_expected(index) < PP_JIT_PROBE_FAULTED);
    }
}

static void refused_before_ready(void) {
    pp_start_host(NULL);
    uint32_t outcome = 7U;
    int64_t detail = 7;
    uint32_t regions = 7U;
    PP_CHECK_EQUAL(pp_test_jit_self_test(&outcome, &detail, &regions), PP_E_JIT_NOT_READY);
    PP_CHECK(strstr(pp_last_error(), "JIT code pool ready") != NULL);
    PP_CHECK_EQUAL(outcome, 7U);
    PP_CHECK_EQUAL(detail, 7);
    PP_CHECK_EQUAL(regions, 7U);
    PP_CHECK_EQUAL(pp_test_jit_self_test(NULL, &detail, &regions), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_jit_self_test(&outcome, NULL, &regions), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_jit_self_test(&outcome, &detail, NULL), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void passes_in_every_region(void) {
    pp_jit_pool_region_t regions[PP_JIT_MAX_REGIONS];
    const uint32_t count = make_ready_pool(regions);
    const uint64_t handled = probe_handled();
    uint32_t outcome = 7U;
    int64_t detail = 7;
    uint32_t passed = 0U;
    PP_CHECK_EQUAL(pp_test_jit_self_test(&outcome, &detail, &passed), PP_OK);
    PP_CHECK_EQUAL(outcome, PP_TEST_JIT_SELF_TEST_PASSED);
    PP_CHECK_EQUAL(detail, 0);
    PP_CHECK_EQUAL(passed, count);
    PP_CHECK_EQUAL(probe_handled(), handled);
    // The handler and the probe mode are back as they were, and nothing is left in the pool.
    PP_CHECK_EQUAL(atomic_load(&pp_jit_probe_window.phase), PP_JIT_PROBE_IDLE);
    for (uint32_t index = 0U; index < count; index++) {
        check_wiped(&regions[index]);
    }
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void runs_twice(void) {
    pp_jit_pool_region_t regions[PP_JIT_MAX_REGIONS];
    const uint32_t count = make_ready_pool(regions);
    for (uint32_t round = 0U; round < 2U; round++) {
        uint32_t outcome = 7U;
        int64_t detail = 7;
        uint32_t passed = 0U;
        PP_CHECK_EQUAL(pp_jit_self_test(&outcome, &detail, &passed), PP_OK);
        PP_CHECK_EQUAL(outcome, PP_JIT_SELF_TEST_PASSED);
        PP_CHECK_EQUAL(detail, 0);
        PP_CHECK_EQUAL(passed, count);
    }
    // The verification probe's routines run in the same pool afterwards.
    PP_CHECK_EQUAL(pp_jit_probe_page(regions[1].write_address, regions[1].exec_address, 0x5123U),
                   0x5123U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// Changes the protection of the first page of a view or an alias of one region and checks that
// the self-test names the region, with the regions before it passed.
static void check_wrong_protection(uint32_t region, bool alias, vm_prot_t protection) {
    pp_jit_pool_region_t regions[PP_JIT_MAX_REGIONS];
    (void)make_ready_pool(regions);
    if (alias) {
        poison(regions[region].write_address, protection);
    } else {
        poison(regions[region].exec_address, protection);
    }
    uint32_t outcome = 7U;
    int64_t detail = 7;
    uint32_t passed = 0U;
    PP_CHECK_EQUAL(pp_jit_self_test(&outcome, &detail, &passed), PP_OK);
    PP_CHECK_EQUAL(outcome, PP_JIT_SELF_TEST_PROTECTION);
    PP_CHECK_EQUAL(detail, (int64_t)region);
    PP_CHECK_EQUAL(passed, region);
    PP_CHECK_EQUAL(atomic_load(&pp_jit_probe_window.phase), PP_JIT_PROBE_IDLE);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void view_without_access_is_named(void) { check_wrong_protection(2U, false, VM_PROT_NONE); }

static void alias_that_is_read_only_is_named(void) {
    check_wrong_protection(1U, true, VM_PROT_READ);
}

static void view_that_is_not_executable_is_named(void) {
    check_wrong_protection(0U, false, VM_PROT_READ);
}

static void view_without_routine_faults(void) {
    // The first region's view has the right protection but holds no routine, as a view that
    // shows other memory would: the self-test writes its routine to the second region's alias,
    // and the run from the first view meets zero words, an undefined instruction.
    pp_jit_pool_region_t regions[PP_JIT_MAX_REGIONS];
    (void)make_ready_pool(regions);
    pp_jit_pool_region_t crossed = regions[1];
    crossed.exec_address = regions[0].exec_address;
    crossed.exec_range = regions[0].exec_range;
    const uint64_t handled = probe_handled();
    pp_jit_self_test_result_t result;
    pp_jit_self_test_run(&crossed, 1U, &result);
    PP_CHECK_EQUAL(result.outcome, PP_JIT_SELF_TEST_FAULTED);
    PP_CHECK(result.detail == SIGILL || result.detail == SIGBUS || result.detail == SIGSEGV);
    PP_CHECK_EQUAL(result.regions, 0U);
    PP_CHECK(probe_handled() >= handled + 1U);
    PP_CHECK_EQUAL(atomic_load(&pp_jit_probe_window.phase), PP_JIT_PROBE_IDLE);
    check_wiped(&regions[1]);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void routine_of_another_region_fails(void) {
    // The first region's view holds the routine of region 3, and the self-test, which writes
    // its own routine to the second region's alias, runs the first view as region 0. Nothing
    // faults, so only the tag of the routine, which differs from region to region, tells.
    pp_jit_pool_region_t regions[PP_JIT_MAX_REGIONS];
    (void)make_ready_pool(regions);
    plant_self_test_routine(&regions[0], 3U);
    pp_jit_pool_region_t crossed = regions[1];
    crossed.exec_address = regions[0].exec_address;
    crossed.exec_range = regions[0].exec_range;
    const uint64_t handled = probe_handled();
    pp_jit_self_test_result_t result;
    pp_jit_self_test_run(&crossed, 1U, &result);
    PP_CHECK_EQUAL(result.outcome, PP_JIT_SELF_TEST_WRONG_VALUE);
    PP_CHECK_EQUAL(result.detail, (int64_t)(pp_jit_self_test_expected(0U) + 3U));
    PP_CHECK_EQUAL(result.regions, 0U);
    PP_CHECK_EQUAL(probe_handled(), handled);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"routine_words", routine_words},
        {"refused_before_ready", refused_before_ready},
        {"passes_in_every_region", passes_in_every_region},
        {"runs_twice", runs_twice},
        {"view_without_access_is_named", view_without_access_is_named},
        {"alias_that_is_read_only_is_named", alias_that_is_read_only_is_named},
        {"view_that_is_not_executable_is_named", view_that_is_not_executable_is_named},
        {"view_without_routine_faults", view_without_routine_faults},
        {"routine_of_another_region_fails", routine_of_another_region_fails},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
