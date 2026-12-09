// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "jit/jit_layout_probe.h"

#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>

#include <mach/mach.h>
#include <mach/vm_map.h>

#include "error.h"
#include "jit/jit_machine.h"
#include "jit/jit_map.h"
#include "jit/jit_probe.h"
#include "jit/jit_provider.h"
#include "paneport/session.h"
#include "signals/signals.h"
#include "wine_session.h"

// How many pages a probe replaces in the middle of the region, and how many the region must
// have for the probes' pages around its middle.
#define PP_JIT_LAYOUT_REPLACED_PAGES 4U
#define PP_JIT_LAYOUT_MIN_PAGES 16U

// The values that the probes' routines return, apart from those of the verification probe.
#define PP_JIT_LAYOUT_VALUE 0x6000U

// What a probe works with: the region's two views at the region's middle, the page size, and
// where the outcome goes.
typedef struct layout_t {
    uint64_t exec_middle;
    uint64_t write_middle;
    uint64_t page;
    uint32_t *outcome;
    int64_t *detail;
} layout_t;

// Records a step that the system refused; returns whether it did.
static bool refused(const layout_t *layout, kern_return_t result) {
    if (result == KERN_SUCCESS) {
        return false;
    }
    *layout->outcome = PP_JIT_LAYOUT_REFUSED;
    *layout->detail = (int64_t)result;
    return true;
}

// Runs the routine of one page and records a fault or a wrong value; returns whether it ran.
static bool run_page(const layout_t *layout, uint64_t write_address, uint64_t exec_address,
                     uint32_t value) {
    const uint64_t returned = pp_jit_probe_page(write_address, exec_address, value);
    if (returned == value) {
        return true;
    }
    if (returned == PP_JIT_PROBE_FAULTED) {
        *layout->outcome = PP_JIT_LAYOUT_FAULTED;
        *layout->detail =
            (int64_t)atomic_load_explicit(&pp_jit_probe_window.first_signal, memory_order_relaxed);
    } else {
        *layout->outcome = PP_JIT_LAYOUT_WRONG_VALUE;
        *layout->detail = (int64_t)returned;
    }
    return false;
}

// P1: ordinary memory replaces a range of the execute view, as the Wine fork's first layout did
// with the data of an image (a device refused it, runtime-ios.md section 5.4), and inaccessible
// memory the same range of the alias. A fixed mapping that overwrites is what mmap with MAP_FIXED
// asks the kernel for.
static void probe_replace(const layout_t *layout) {
    const vm_size_t span = (vm_size_t)(PP_JIT_LAYOUT_REPLACED_PAGES * layout->page);
    vm_address_t exec = (vm_address_t)layout->exec_middle;
    kern_return_t result = vm_map(
        mach_task_self(), &exec, span, 0U, VM_FLAGS_FIXED | VM_FLAGS_OVERWRITE, MEMORY_OBJECT_NULL,
        0U, FALSE, VM_PROT_READ | VM_PROT_WRITE, VM_PROT_ALL, VM_INHERIT_DEFAULT);
    if (refused(layout, result)) {
        return;
    }
    vm_address_t alias = (vm_address_t)layout->write_middle;
    result = vm_map(mach_task_self(), &alias, span, 0U, VM_FLAGS_FIXED | VM_FLAGS_OVERWRITE,
                    MEMORY_OBJECT_NULL, 0U, FALSE, VM_PROT_NONE, VM_PROT_NONE, VM_INHERIT_DEFAULT);
    if (refused(layout, result)) {
        return;
    }
    // The replacement is data: a write to it works.
    const uint32_t mark = PP_JIT_LAYOUT_VALUE;
    result = vm_write(mach_task_self(), (vm_address_t)layout->exec_middle, (vm_offset_t)&mark,
                      (mach_msg_type_number_t)sizeof mark);
    if (refused(layout, result)) {
        return;
    }
    // The pages before and after the replaced range still run code.
    if (run_page(layout, layout->write_middle - layout->page, layout->exec_middle - layout->page,
                 PP_JIT_LAYOUT_VALUE + 1U)) {
        (void)run_page(layout, layout->write_middle + span, layout->exec_middle + span,
                       PP_JIT_LAYOUT_VALUE + 2U);
    }
}

// P2: a second mapping of one prepared page, readable and executable, at an address that the
// system picks. The dispatcher learns its range for the run, so that a fault there reaches the
// probe handler.
static void probe_remap(const layout_t *layout) {
    const uint64_t offset = 2U * layout->page;
    vm_address_t second = 0U;
    vm_prot_t current = VM_PROT_NONE;
    vm_prot_t maximum = VM_PROT_NONE;
    kern_return_t result = vm_remap(
        mach_task_self(), &second, (vm_size_t)layout->page, 0U, VM_FLAGS_ANYWHERE, mach_task_self(),
        (vm_address_t)(layout->exec_middle - offset), FALSE, &current, &maximum, VM_INHERIT_NONE);
    if (refused(layout, result)) {
        return;
    }
    result = vm_protect(mach_task_self(), second, (vm_size_t)layout->page, FALSE,
                        VM_PROT_READ | VM_PROT_EXECUTE);
    uint64_t range = 0U;
    if (!refused(layout, result)) {
        if (pp_signals_add_pool_range((uint64_t)second, layout->page, &range) == PP_OK) {
            (void)run_page(layout, layout->write_middle - offset, (uint64_t)second,
                           PP_JIT_LAYOUT_VALUE + 3U);
            (void)pp_signals_remove_pool_range(range);
        } else {
            *layout->outcome = PP_JIT_LAYOUT_REFUSED;
            *layout->detail = -1;
        }
    }
    (void)vm_deallocate(mach_task_self(), second, (vm_size_t)layout->page);
}

// P3: one prepared page is made writable, written where it is, made executable again and run.
static void probe_protect(const layout_t *layout) {
    const uint64_t offset = 3U * layout->page;
    const vm_address_t exec = (vm_address_t)(layout->exec_middle - offset);
    kern_return_t result = vm_protect(mach_task_self(), exec, (vm_size_t)layout->page, FALSE,
                                      VM_PROT_READ | VM_PROT_WRITE);
    if (refused(layout, result)) {
        return;
    }
    const uint32_t words[2] = {0U, 0U};
    result =
        vm_write(mach_task_self(), exec, (vm_offset_t)words, (mach_msg_type_number_t)sizeof words);
    if (refused(layout, result)) {
        return;
    }
    result = vm_protect(mach_task_self(), exec, (vm_size_t)layout->page, FALSE,
                        VM_PROT_READ | VM_PROT_EXECUTE);
    if (refused(layout, result)) {
        return;
    }
    (void)run_page(layout, layout->write_middle - offset, (uint64_t)exec, PP_JIT_LAYOUT_VALUE + 4U);
}

pp_status_t pp_jit_layout_probe(uint32_t probe, uint32_t *outcome, int64_t *detail) {
    if (probe < PP_JIT_LAYOUT_REPLACE || probe > PP_JIT_LAYOUT_PROTECT || outcome == NULL ||
        detail == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "A layout probe needs a probe from 1 to 3 and two outputs.");
    }
    if (pp_session_is_active()) {
        return pp_error_set(PP_E_BUSY, "A layout probe cannot run while a session uses the pool.");
    }
    pp_jit_pool_region_t regions[PP_JIT_REGISTRY_REGIONS];
    uint32_t count = 0U;
    pp_jit_pool_copy(regions, PP_JIT_REGISTRY_REGIONS, &count);
    const uint64_t page = pp_jit_page_size();
    if (!pp_jit_is_ready() || count == 0U || count > PP_JIT_REGISTRY_REGIONS || page == 0U ||
        regions[count - 1U].size < PP_JIT_LAYOUT_MIN_PAGES * page) {
        return pp_error_set(PP_E_JIT_NOT_READY, "A layout probe needs the JIT code pool ready.");
    }
    const pp_jit_pool_region_t *region = &regions[count - 1U];
    const uint64_t middle = ((region->size / 2U) / page) * page;
    *outcome = PP_JIT_LAYOUT_PASSED;
    *detail = 0;
    const layout_t layout = {
        .exec_middle = region->exec_address + middle,
        .write_middle = region->write_address + middle,
        .page = page,
        .outcome = outcome,
        .detail = detail,
    };

    // The verification probe's window and handler, for this run only.
    pp_jit_probe_window_t *window = &pp_jit_probe_window;
    atomic_store_explicit(&window->page_size, page, memory_order_relaxed);
    atomic_store_explicit(&window->faults, 0U, memory_order_relaxed);
    atomic_store_explicit(&window->phase, PP_JIT_PROBE_IDLE, memory_order_release);
    (void)pp_signals_set_probe_handler(pp_jit_probe_handle_fault, NULL);
    (void)pp_signals_set_probe_mode(1U);
    if (probe == PP_JIT_LAYOUT_REPLACE) {
        probe_replace(&layout);
    } else if (probe == PP_JIT_LAYOUT_REMAP) {
        probe_remap(&layout);
    } else {
        probe_protect(&layout);
    }
    (void)pp_signals_set_probe_mode(0U);
    (void)pp_signals_set_probe_handler(NULL, NULL);
    return PP_OK;
}
