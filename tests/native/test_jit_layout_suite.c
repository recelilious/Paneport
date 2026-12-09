// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The layout suite of the device test flavor (src/native/host/jit/jit_layout_suite.h) and the
// plans that it needs, on the macOS backend's simulated broker. On macOS most probes may pass or
// be refused, as on a device, so the cases check that each answers with a line of its own and
// never with its id, and check the plans, the guard of the session, the refusals and the probe
// helpers' report of a fault.

#include <mach/mach.h>
#include <mach/vm_map.h>
#include <stdbool.h>
#include <stdint.h>
#include <string.h>

#include "jit/jit_layout_suite.h"
#include "jit/jit_map.h"
#include "jit/jit_probe.h"
#include "jit/jit_provider.h"
#include "jit_test_support.h"
#include "paneport/host.h"
#include "paneport/jit.h"
#include "paneport/session.h"
#include "paneport/testing.h"
#include "pp_check.h"
#include "signals/signals.h"
#include "test_support.h"

#define TEXT_SIZE 4096U

// Drives the provider to ready with the simulated broker, after the plan.
static void make_ready_pool(uint32_t plan) {
    pp_start_host(NULL);
    pp_jit_set_limit_mib(8192U);
    PP_CHECK_EQUAL(pp_test_jit_set_layout_plan(plan), PP_OK);
    PP_CHECK_EQUAL(pp_jit_set_enabler_opened(1U), PP_OK);
    (void)pp_jit_wait_for_state(PP_JIT_STATE_DEBUGGER_ATTACHED);
    PP_CHECK_EQUAL(pp_jit_request_pool(PP_JIT_POOL_DEFAULT_MIB), PP_OK);
    (void)pp_jit_wait_for_state(PP_JIT_STATE_READY);
}

// Runs a probe, checks that it returned PP_OK with a line, and returns the line.
static const char *run_probe(uint32_t probe, char *text) {
    memset(text, 0, TEXT_SIZE);
    PP_CHECK_EQUAL(pp_test_jit_layout_suite(probe, text, TEXT_SIZE), PP_OK);
    PP_CHECK(strlen(text) > 0U);
    return text;
}

static bool starts_with(const char *text, const char *prefix) {
    return strncmp(text, prefix, strlen(prefix)) == 0;
}

static void product_plan_keeps_the_image_region(void) {
    make_ready_pool(PP_TEST_JIT_PLAN_PRODUCT);
    PP_CHECK_EQUAL(pp_jit_provider_plan(), PP_JIT_PLAN_PRODUCT);
    pp_jit_pool_region_t regions[PP_JIT_REGISTRY_REGIONS];
    uint32_t count = 0U;
    pp_jit_pool_copy(regions, PP_JIT_REGISTRY_REGIONS, &count);
    PP_CHECK_EQUAL(count, 4U);
    // The views of the regions of generated code lose their maximum, and the view of the image
    // region, the last one, keeps it, for the fork to lower page by page.
    for (uint32_t index = 0U; index < count; index++) {
        PP_CHECK(pp_jit_map_has_protection(regions[index].exec_address, regions[index].size,
                                           PP_JIT_EXEC_PROTECTION, false));
        PP_CHECK_EQUAL(pp_jit_map_has_protection(regions[index].exec_address, regions[index].size,
                                                 PP_JIT_EXEC_PROTECTION, true),
                       index != 3U);
    }
    pp_jit_diagnostics_t diagnostics;
    pp_jit_provider_diagnostics(&diagnostics);
    PP_CHECK_EQUAL(diagnostics.count, 0U);
    char text[TEXT_SIZE];
    PP_CHECK(starts_with(run_probe(PP_TEST_JIT_SUITE_E0, text), "not run:"));
    PP_CHECK(starts_with(run_probe(PP_TEST_JIT_SUITE_B1, text), "not run:"));
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void small_plan_reaches_ready(void) {
    make_ready_pool(PP_TEST_JIT_PLAN_SMALL);
    const pp_jit_status_t status = pp_jit_read_status();
    PP_CHECK_EQUAL(status.regions_planned, 43U);
    PP_CHECK_EQUAL(status.regions_mapped, 43U);
    PP_CHECK_EQUAL(status.pool_mib, 417U);
    pp_jit_diagnostics_t diagnostics;
    pp_jit_provider_diagnostics(&diagnostics);
    PP_CHECK_EQUAL(diagnostics.plan, PP_JIT_PLAN_SMALL);
    PP_CHECK_EQUAL(diagnostics.count, 43U);
    PP_CHECK_EQUAL(diagnostics.regions[0].size, 128U * 1024U * 1024U);
    PP_CHECK_EQUAL(diagnostics.regions[3].size, 1024U * 1024U);
    PP_CHECK_EQUAL(diagnostics.regions[42].size, 64U * 1024U);
    char text[TEXT_SIZE];
    PP_CHECK(starts_with(run_probe(PP_TEST_JIT_SUITE_S1, text), "regions 43 of 43; command ms"));
    PP_CHECK(starts_with(run_probe(PP_TEST_JIT_SUITE_S2, text), "tails "));
    PP_CHECK(starts_with(run_probe(PP_TEST_JIT_SUITE_S3, text), "edges: "));
    PP_CHECK(starts_with(run_probe(PP_TEST_JIT_SUITE_S4, text), "predicted "));
    PP_CHECK_TEXT(run_probe(PP_TEST_JIT_SUITE_Z, text), "PASS in 43 regions");
    // A probe runs once per launch.
    PP_CHECK_TEXT(run_probe(PP_TEST_JIT_SUITE_S4, text), "not run: already run in this launch");
    // The suite plan's probes do not fit the small plan.
    PP_CHECK(starts_with(run_probe(PP_TEST_JIT_SUITE_B1, text), "not run:"));
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// Whether the region's view has the executable protection as its maximum too, apart from the
// range that E1 replaced with read-write pages (the provider's verify skips it the same way).
static bool view_has_maximum(const pp_jit_pool_region_t *region,
                             const pp_jit_diagnostics_t *diagnostics) {
    const uint64_t start = region->exec_address;
    const uint64_t end = start + region->size;
    const uint64_t skip = diagnostics->e1_exec_start;
    const uint64_t skip_end = skip + diagnostics->e1_size;
    if (skip == 0U || skip < start || skip_end > end) {
        return pp_jit_map_has_protection(start, region->size, PP_JIT_EXEC_PROTECTION, true);
    }
    if (skip > start &&
        !pp_jit_map_has_protection(start, skip - start, PP_JIT_EXEC_PROTECTION, true)) {
        return false;
    }
    if (skip_end < end &&
        !pp_jit_map_has_protection(skip_end, end - skip_end, PP_JIT_EXEC_PROTECTION, true)) {
        return false;
    }
    return true;
}

static void suite_plan_answers_every_probe(void) {
    make_ready_pool(PP_TEST_JIT_PLAN_SUITE);
    pp_jit_pool_region_t regions[PP_JIT_REGISTRY_REGIONS];
    uint32_t count = 0U;
    pp_jit_pool_copy(regions, PP_JIT_REGISTRY_REGIONS, &count);
    PP_CHECK_EQUAL(count, 4U);
    pp_jit_diagnostics_t diagnostics;
    pp_jit_provider_diagnostics(&diagnostics);
    PP_CHECK_EQUAL(diagnostics.count, 4U);
    // Region U, index 2 of 4, keeps its view's maximum, and the others lose it.
    for (uint32_t index = 0U; index < count; index++) {
        PP_CHECK_EQUAL(diagnostics.regions[index].view_kept, index == 2U);
        PP_CHECK_EQUAL(view_has_maximum(&regions[index], &diagnostics), index != 2U);
    }
    char text[TEXT_SIZE];
    const char *e0 = run_probe(PP_TEST_JIT_SUITE_E0, text);
    uint32_t lines = 1U;
    for (const char *at = e0; *at != '\0'; at++) {
        lines += *at == '\n' ? 1U : 0U;
    }
    PP_CHECK_EQUAL(lines, 4U);
    PP_CHECK(starts_with(e0, "r0: 0x"));
    (void)run_probe(PP_TEST_JIT_SUITE_E1, text);
    PP_CHECK(starts_with(run_probe(PP_TEST_JIT_SUITE_E2, text), "tails "));
    PP_CHECK(starts_with(run_probe(PP_TEST_JIT_SUITE_A0, text), "exec "));
    PP_CHECK(starts_with(run_probe(PP_TEST_JIT_SUITE_A1, text), "all pages: PASS "));
    for (uint32_t probe = PP_TEST_JIT_SUITE_B1; probe <= PP_TEST_JIT_SUITE_P2B; probe++) {
        (void)run_probe(probe, text);
    }
    // U3 is the probe of layout D2: on the simulated broker's memory, which has the maximum that
    // the calls need, every step of it passes.
    PP_CHECK_TEXT(run_probe(PP_TEST_JIT_SUITE_U3, text), "PASS");
    PP_CHECK_TEXT(run_probe(PP_TEST_JIT_SUITE_Z, text), "PASS in 4 regions");
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void session_refuses_a_diagnostic_launch(void) {
    make_ready_pool(PP_TEST_JIT_PLAN_SUITE);
    PP_CHECK_EQUAL(pp_session_start(NULL), PP_E_JIT_STATE);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The plan with two image regions is the product's pool, which the harness uses for the cases
// whose images need two regions: no diagnostic runs on it, and a session is not refused for it
// (with no configuration, the start reaches the check of the configuration, which a diagnostic
// plan never does).
static void images2_plan_is_not_diagnostic(void) {
    PP_CHECK(!pp_jit_plan_is_diagnostic(PP_JIT_PLAN_PRODUCT));
    PP_CHECK(!pp_jit_plan_is_diagnostic(PP_JIT_PLAN_IMAGES2));
    PP_CHECK(pp_jit_plan_is_diagnostic(PP_JIT_PLAN_SUITE));
    PP_CHECK(pp_jit_plan_is_diagnostic(PP_JIT_PLAN_SMALL));
    make_ready_pool(PP_TEST_JIT_PLAN_IMAGES2);
    PP_CHECK_EQUAL(pp_jit_provider_plan(), PP_JIT_PLAN_IMAGES2);
    pp_jit_diagnostics_t diagnostics;
    pp_jit_provider_diagnostics(&diagnostics);
    PP_CHECK_EQUAL(diagnostics.count, 0U);
    char text[TEXT_SIZE];
    PP_CHECK(starts_with(run_probe(PP_TEST_JIT_SUITE_E0, text), "not run:"));
    PP_CHECK_EQUAL(pp_session_start(NULL), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void plan_is_checked_and_fixed(void) {
    pp_start_host(NULL);
    pp_jit_set_limit_mib(8192U);
    PP_CHECK_EQUAL(pp_test_jit_set_layout_plan(4U), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_jit_set_layout_plan(PP_TEST_JIT_PLAN_SUITE), PP_OK);
    PP_CHECK_EQUAL(pp_jit_provider_plan(), PP_JIT_PLAN_SUITE);
    PP_CHECK_EQUAL(pp_jit_set_enabler_opened(1U), PP_OK);
    (void)pp_jit_wait_for_state(PP_JIT_STATE_DEBUGGER_ATTACHED);
    PP_CHECK_EQUAL(pp_jit_request_pool(PP_JIT_POOL_DEFAULT_MIB), PP_OK);
    PP_CHECK_EQUAL(pp_test_jit_set_layout_plan(PP_TEST_JIT_PLAN_PRODUCT), PP_E_JIT_STATE);
    PP_CHECK_EQUAL(pp_jit_provider_plan(), PP_JIT_PLAN_SUITE);
    (void)pp_jit_wait_for_state(PP_JIT_STATE_READY);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void probes_are_checked(void) {
    char text[TEXT_SIZE];
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_test_jit_layout_suite(PP_TEST_JIT_SUITE_A1, text, TEXT_SIZE),
                   PP_E_JIT_NOT_READY);
    PP_CHECK_EQUAL(pp_test_jit_layout_suite(0U, text, TEXT_SIZE), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_jit_layout_suite(22U, text, TEXT_SIZE), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_jit_layout_suite(PP_TEST_JIT_SUITE_A1, NULL, TEXT_SIZE),
                   PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_jit_layout_suite(PP_TEST_JIT_SUITE_A1, text, 63U),
                   PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void helpers_report_a_fault(void) {
    make_ready_pool(PP_TEST_JIT_PLAN_PRODUCT);
    pp_jit_pool_region_t regions[PP_JIT_REGISTRY_REGIONS];
    uint32_t count = 0U;
    pp_jit_pool_copy(regions, PP_JIT_REGISTRY_REGIONS, &count);
    const uint64_t page = pp_jit_page_size();
    const uint64_t good = regions[0].write_address + (2U * page);
    const uint64_t bad = regions[0].write_address + (3U * page);
    PP_CHECK_EQUAL(
        vm_protect(mach_task_self(), (vm_address_t)bad, (vm_size_t)page, FALSE, VM_PROT_NONE),
        KERN_SUCCESS);

    pp_jit_probe_window_t *window = &pp_jit_probe_window;
    atomic_store(&window->page_size, page);
    atomic_store(&window->faults, 0U);
    atomic_store(&window->phase, PP_JIT_PROBE_IDLE);
    PP_CHECK_EQUAL(pp_signals_set_probe_handler(pp_jit_probe_handle_fault, NULL), PP_OK);
    PP_CHECK_EQUAL(pp_signals_set_probe_mode(1U), PP_OK);

    uint32_t loaded = 0xFFFFFFFFU;
    PP_CHECK(pp_jit_probe_store_word(good, 0x1234U));
    PP_CHECK(pp_jit_probe_load_word(good, &loaded));
    PP_CHECK_EQUAL(loaded, 0x1234U);
    PP_CHECK(pp_jit_probe_store_word(good, 0U));
    PP_CHECK_EQUAL(atomic_load(&window->faults), 0U);

    // A store or a load on an inaccessible page is skipped and counted; the load leaves its
    // sentinel.
    loaded = 0xFFFFFFFFU;
    PP_CHECK(!pp_jit_probe_store_word(bad, 1U));
    PP_CHECK_EQUAL(atomic_load(&window->faults), 1U);
    PP_CHECK(!pp_jit_probe_load_word(bad, &loaded));
    PP_CHECK_EQUAL(loaded, 0xFFFFFFFFU);
    PP_CHECK_EQUAL(atomic_load(&window->faults), 2U);
    PP_CHECK(atomic_load(&window->first_signal) != 0);

    // The helpers that make up pp_jit_probe_routine: write, call, wipe.
    const uint32_t words[2] = {0x52800000U | (0x2468U << 5U), 0xD65F03C0U};
    const uint32_t zeros[2] = {0U, 0U};
    const uint64_t write = regions[0].write_address;
    const uint64_t exec = regions[0].exec_address;
    PP_CHECK(pp_jit_probe_write_routine(write, exec, words, 2U));
    PP_CHECK_EQUAL(pp_jit_probe_call(exec, 0U), 0x2468U);
    PP_CHECK(pp_jit_probe_write_routine(write, exec, zeros, 2U));
    PP_CHECK(!pp_jit_probe_write_routine(write, exec, words, 3U));

    PP_CHECK_EQUAL(pp_signals_set_probe_mode(0U), PP_OK);
    PP_CHECK_EQUAL(pp_signals_set_probe_handler(NULL, NULL), PP_OK);
    PP_CHECK_EQUAL(vm_protect(mach_task_self(), (vm_address_t)bad, (vm_size_t)page, FALSE,
                              VM_PROT_READ | VM_PROT_WRITE),
                   KERN_SUCCESS);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"product_plan_keeps_the_image_region", product_plan_keeps_the_image_region},
        {"small_plan_reaches_ready", small_plan_reaches_ready},
        {"suite_plan_answers_every_probe", suite_plan_answers_every_probe},
        {"session_refuses_a_diagnostic_launch", session_refuses_a_diagnostic_launch},
        {"images2_plan_is_not_diagnostic", images2_plan_is_not_diagnostic},
        {"plan_is_checked_and_fixed", plan_is_checked_and_fixed},
        {"probes_are_checked", probes_are_checked},
        {"helpers_report_a_fault", helpers_report_a_fault},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
