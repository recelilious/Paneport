// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "jit/jit_self_test.h"

#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <string.h>

#include "error.h"
#include "jit/jit_machine.h"
#include "jit/jit_map.h"
#include "jit/jit_probe.h"
#include "jit/jit_provider.h"
#include "paneport/session.h"
#include "signals/signals.h"
#include "wine_session.h"

// The tag goes in bits 5 to 20 of the movz, and only the low 12 bits are used.
#define PP_JIT_SELF_TEST_TAG_SHIFT 5U
#define PP_JIT_SELF_TEST_TAG_MASK 0xFFFU

void pp_jit_self_test_routine(uint32_t index, uint32_t *words) {
    // x1 counts down from the argument, x0 starts at the tag and adds x1 on each turn.
    words[0] = PP_JIT_SELF_TEST_MOV_X1_X0;
    words[1] = PP_JIT_SELF_TEST_MOVZ_X0 |
               ((index & PP_JIT_SELF_TEST_TAG_MASK) << PP_JIT_SELF_TEST_TAG_SHIFT);
    words[2] = PP_JIT_SELF_TEST_ADD_X0_X0_X1;
    words[3] = PP_JIT_SELF_TEST_SUBS_X1_X1_1;
    words[4] = PP_JIT_SELF_TEST_BNE_TO_ADD;
    words[5] = PP_JIT_SELF_TEST_RET;
}

uint64_t pp_jit_self_test_argument(uint32_t index) {
    return (uint64_t)PP_JIT_SELF_TEST_BASE_COUNT + index;
}

uint64_t pp_jit_self_test_expected(uint32_t index) {
    const uint64_t count = pp_jit_self_test_argument(index);
    const uint64_t sum = (count * (count + 1U)) / 2U;
    return sum + (index & PP_JIT_SELF_TEST_TAG_MASK);
}

// Returns whether the first page of the region has the protections of its two views: the view
// readable and executable, the alias readable and writable, and neither both.
static bool has_protections(const pp_jit_pool_region_t *region, uint64_t page) {
    if (!pp_jit_map_has_protection(region->exec_address, page, PP_JIT_EXEC_PROTECTION, false)) {
        return false;
    }
    return pp_jit_map_has_protection(region->write_address, page, PP_JIT_WRITE_PROTECTION, false);
}

static void fail(pp_jit_self_test_result_t *result, uint32_t outcome, int64_t detail) {
    result->outcome = outcome;
    result->detail = detail;
}

void pp_jit_self_test_run(const pp_jit_pool_region_t *regions, uint32_t count,
                          pp_jit_self_test_result_t *result) {
    memset(result, 0, sizeof *result);
    const uint64_t page = pp_jit_page_size();
    pp_jit_probe_window_t *window = &pp_jit_probe_window;
    atomic_store_explicit(&window->page_size, page, memory_order_relaxed);
    atomic_store_explicit(&window->faults, 0U, memory_order_relaxed);
    atomic_store_explicit(&window->phase, PP_JIT_PROBE_IDLE, memory_order_release);
    (void)pp_signals_set_probe_handler(pp_jit_probe_handle_fault, NULL);
    (void)pp_signals_set_probe_mode(1U);

    for (uint32_t index = 0U; index < count && result->outcome == PP_JIT_SELF_TEST_PASSED;
         index++) {
        const pp_jit_pool_region_t *region = &regions[index];
        if (!has_protections(region, page)) {
            fail(result, PP_JIT_SELF_TEST_PROTECTION, (int64_t)index);
            break;
        }
        uint32_t words[PP_JIT_SELF_TEST_WORDS];
        pp_jit_self_test_routine(index, words);
        const uint64_t returned =
            pp_jit_probe_routine(region->write_address, region->exec_address, words,
                                 PP_JIT_SELF_TEST_WORDS, pp_jit_self_test_argument(index));
        if (returned == PP_JIT_PROBE_FAULTED) {
            const int32_t signal =
                atomic_load_explicit(&window->first_signal, memory_order_relaxed);
            fail(result, PP_JIT_SELF_TEST_FAULTED, (int64_t)signal);
        } else if (returned != pp_jit_self_test_expected(index)) {
            fail(result, PP_JIT_SELF_TEST_WRONG_VALUE, (int64_t)returned);
        } else if (!has_protections(region, page)) {
            fail(result, PP_JIT_SELF_TEST_PROTECTION, (int64_t)index);
        } else {
            result->regions++;
        }
    }

    (void)pp_signals_set_probe_mode(0U);
    (void)pp_signals_set_probe_handler(NULL, NULL);
}

pp_status_t pp_jit_self_test(uint32_t *outcome, int64_t *detail, uint32_t *regions) {
    if (outcome == NULL || detail == NULL || regions == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "The JIT self-test needs three outputs.");
    }
    if (pp_session_is_active()) {
        return pp_error_set(PP_E_BUSY,
                            "The JIT self-test cannot run while a session uses the pool.");
    }
    pp_jit_pool_region_t pool[PP_JIT_REGISTRY_REGIONS];
    uint32_t count = 0U;
    pp_jit_pool_copy(pool, PP_JIT_REGISTRY_REGIONS, &count);
    if (!pp_jit_is_ready() || count == 0U || count > PP_JIT_REGISTRY_REGIONS ||
        pp_jit_page_size() == 0U) {
        return pp_error_set(PP_E_JIT_NOT_READY, "The JIT self-test needs the JIT code pool ready.");
    }
    pp_jit_self_test_result_t result;
    pp_jit_self_test_run(pool, count, &result);
    *outcome = result.outcome;
    *detail = result.detail;
    *regions = result.regions;
    return PP_OK;
}
