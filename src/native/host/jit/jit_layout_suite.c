// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "jit/jit_layout_suite.h"

#include <dlfcn.h>
#include <errno.h>
#include <stdarg.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdio.h>
#include <string.h>
#include <sys/mman.h>

#include <mach/mach.h>
#include <mach/vm_map.h>

#include "address_space.h"
#include "error.h"
#include "jit/jit_machine.h"
#include "jit/jit_map.h"
#include "jit/jit_probe.h"
#include "jit/jit_provider.h"
#include "jit/jit_self_test.h"
#include "paneport/jit.h"
#include "paneport/session.h"
#include "signals/signals.h"
#include "wine_session.h"

// The sets of pages (jit_layout_suite.h): four pages each, set k at k times 16 MiB and 4 MiB in.
#define PP_SUITE_PAGES 4U
#define PP_SUITE_INTERVAL (UINT64_C(16) * 1024U * 1024U)
#define PP_SUITE_BASE (UINT64_C(4) * 1024U * 1024U)

// The values of the routines of the probes' neighbour pages, and of the words that a store and
// load check writes, the tails and A1's routines.
#define PP_SUITE_VALUE 0x6100U
#define PP_SUITE_WORD 0x70000000U
#define PP_SUITE_TAIL_S2 0x52000000U
#define PP_SUITE_TAIL_S3 0x53000000U
#define PP_SUITE_A1_VALUE 0xA1000000U

// The routine of A1: ldr w0, .+8 loads the word that follows the ret; S3's ldr w0, .+16384 loads
// the first word of the tail, a page further.
#define PP_SUITE_LDR_W0_8 0x18000040U
#define PP_SUITE_LDR_W0_PAGE 0x18020000U
#define PP_SUITE_RET 0xD65F03C0U
#define PP_SUITE_MOVZ_W0 0x52800000U

// The rungs of the replacement of a set's view (the memo's B1, A, B and C), in the order in which
// B6 looks for one that passed.
enum { RUNG_B1 = 0, RUNG_A = 1, RUNG_B = 2, RUNG_C = 3, RUNG_COUNT = 4 };

// What a probe needs of the launch's plan.
enum { NEEDS_ANY = 0, NEEDS_DIAGNOSTIC = 1, NEEDS_SUITE_PLAN = 2 };

// The most ranges that probes mark as changed for good, E1's among them.
#define PP_SUITE_MAX_REPLACED 16U

typedef struct replaced_t {
    uint32_t region;
    uint64_t offset;
    uint64_t span;
} replaced_t;

// What the probes remember between two runs: a process-wide singleton (C-0010 section 3) that
// only the probe that holds s_busy touches.
static struct {
    bool ran[PP_JIT_SUITE_LAST + 1U];
    bool rung_passed[RUNG_COUNT];
    uint32_t replaced_count;
    replaced_t replaced[PP_SUITE_MAX_REPLACED];
} s_suite;

static atomic_flag s_busy = ATOMIC_FLAG_INIT;

// A set of pages in both views of one region.
typedef struct pageset_t {
    uint32_t region;
    uint64_t offset;
    uint64_t exec;
    uint64_t write;
    uint64_t span;
    uint32_t pages;
} pageset_t;

// One run of one probe: the pool as it is, and where the text goes.
typedef struct suite_t {
    pp_jit_pool_region_t regions[PP_JIT_REGISTRY_REGIONS];
    uint32_t count;
    uint64_t page;
    pp_jit_diagnostics_t diagnostics;
    char *text;
    size_t size;
    size_t length;
    uint32_t step; // The number of the step that runs, from 1.
} suite_t;

// --- Text --------------------------------------------------------------------------------------

static void put(suite_t *suite, const char *format, ...) __attribute__((format(printf, 2, 3)));

// Appends to the text, cut to its size.
static void put(suite_t *suite, const char *format, ...) {
    if (suite->length + 1U >= suite->size) {
        return;
    }
    const size_t room = suite->size - suite->length;
    va_list arguments;
    va_start(arguments, format);
    const int written = vsnprintf(suite->text + suite->length, room, format, arguments);
    va_end(arguments);
    if (written > 0) {
        const size_t count = (size_t)written;
        suite->length += count < room - 1U ? count : room - 1U;
    }
}

static int32_t first_signal(void) {
    return atomic_load_explicit(&pp_jit_probe_window.first_signal, memory_order_relaxed);
}

static bool fail_errno(suite_t *suite, int error) {
    put(suite, "step %u refused (errno %d)", suite->step, error);
    return false;
}

static bool fail_kern(suite_t *suite, kern_return_t result) {
    put(suite, "step %u refused (kern %d)", suite->step, (int)result);
    return false;
}

static bool fail_signal(suite_t *suite) {
    put(suite, "step %u faulted (signal %d)", suite->step, (int)first_signal());
    return false;
}

static bool fail_wrong(suite_t *suite, uint64_t value) {
    put(suite, "step %u wrong (0x%llx)", suite->step, (unsigned long long)value);
    return false;
}

// Writes "rwx" style text for the Mach protection bits into out.
static void protection_text(int32_t protection, char out[4]) {
    const uint32_t bits = (uint32_t)protection;
    out[0] = (bits & (uint32_t)VM_PROT_READ) != 0U ? 'r' : '-';
    out[1] = (bits & (uint32_t)VM_PROT_WRITE) != 0U ? 'w' : '-';
    out[2] = (bits & (uint32_t)VM_PROT_EXECUTE) != 0U ? 'x' : '-';
    out[3] = '\0';
}

static bool fail_protection(suite_t *suite, int32_t current, int32_t maximum) {
    char now_text[4];
    char max_text[4];
    protection_text(current, now_text);
    protection_text(maximum, max_text);
    put(suite, "step %u wrong (%s/%s)", suite->step, now_text, max_text);
    return false;
}

// --- The window and the sets -------------------------------------------------------------------

static void clear_window(void) {
    atomic_store_explicit(&pp_jit_probe_window.first_signal, 0, memory_order_relaxed);
}

// The verification probe's window and handler, for one run of a probe.
static void open_window(uint64_t page) {
    pp_jit_probe_window_t *window = &pp_jit_probe_window;
    atomic_store_explicit(&window->page_size, page, memory_order_relaxed);
    atomic_store_explicit(&window->faults, 0U, memory_order_relaxed);
    atomic_store_explicit(&window->phase, PP_JIT_PROBE_IDLE, memory_order_release);
    clear_window();
    (void)pp_signals_set_probe_handler(pp_jit_probe_handle_fault, NULL);
    (void)pp_signals_set_probe_mode(1U);
}

static void close_window(void) {
    (void)pp_signals_set_probe_mode(0U);
    (void)pp_signals_set_probe_handler(NULL, NULL);
}

// Returns the pointer for an address that a mapping call or dladdr takes.
static void *pointer_of(uint64_t address) {
    return (void *)(uintptr_t)address; // NOLINT(performance-no-int-to-ptr): fixed mappings
}

static uint64_t set_offset(uint32_t k) { return ((uint64_t)k * PP_SUITE_INTERVAL) + PP_SUITE_BASE; }

// Makes a set of pages at offset of a region, with room for the page before it and the page
// after it. Returns false when the region is too small.
static bool make_set(const suite_t *suite, uint32_t region, uint64_t offset, uint32_t pages,
                     pageset_t *set) {
    const pp_jit_pool_region_t *entry = &suite->regions[region];
    const uint64_t span = (uint64_t)pages * suite->page;
    if (offset < suite->page || offset + span + suite->page > entry->size) {
        return false;
    }
    set->region = region;
    set->offset = offset;
    set->exec = entry->exec_address + offset;
    set->write = entry->write_address + offset;
    set->span = span;
    set->pages = pages;
    return true;
}

static uint32_t last_index(const suite_t *suite) { return suite->count - 1U; }

// The index of region U, or UINT32_MAX when the plan has none.
static uint32_t u_index(const suite_t *suite) {
    for (uint32_t index = 0U; index < suite->diagnostics.count; index++) {
        if (suite->diagnostics.regions[index].view_kept) {
            return index;
        }
    }
    return UINT32_MAX;
}

// Notes that a range of a region is not the pool's any more, once.
static void note_range(uint32_t region, uint64_t offset, uint64_t span) {
    for (uint32_t index = 0U; index < s_suite.replaced_count; index++) {
        if (s_suite.replaced[index].region == region && s_suite.replaced[index].offset == offset) {
            return;
        }
    }
    if (s_suite.replaced_count < PP_SUITE_MAX_REPLACED) {
        s_suite.replaced[s_suite.replaced_count].region = region;
        s_suite.replaced[s_suite.replaced_count].offset = offset;
        s_suite.replaced[s_suite.replaced_count].span = span;
        s_suite.replaced_count++;
    }
}

static bool is_replaced(uint32_t region, uint64_t offset) {
    for (uint32_t index = 0U; index < s_suite.replaced_count; index++) {
        const replaced_t *range = &s_suite.replaced[index];
        if (range->region == region && offset >= range->offset &&
            offset - range->offset < range->span) {
            return true;
        }
    }
    return false;
}

// --- Steps -------------------------------------------------------------------------------------

static bool do_mmap(suite_t *suite, uint64_t address, uint64_t span, int protection) {
    suite->step++;
    void *mapped = mmap(pointer_of(address), (size_t)span, protection,
                        MAP_PRIVATE | MAP_ANON | MAP_FIXED, -1, 0);
    if (mapped == MAP_FAILED) {
        return fail_errno(suite, errno);
    }
    return true;
}

static bool do_mprotect(suite_t *suite, uint64_t address, uint64_t span, int protection) {
    suite->step++;
    if (mprotect(pointer_of(address), (size_t)span, protection) != 0) {
        return fail_errno(suite, errno);
    }
    return true;
}

static bool do_munmap(suite_t *suite, uint64_t address, uint64_t span) {
    suite->step++;
    if (munmap(pointer_of(address), (size_t)span) != 0) {
        return fail_errno(suite, errno);
    }
    return true;
}

// A vm_map of ordinary memory, readable and writable with that maximum, at a fixed address.
static bool do_vm_map(suite_t *suite, uint64_t address, uint64_t span, bool overwrite) {
    suite->step++;
    vm_address_t target = (vm_address_t)address;
    const int flags = overwrite ? (VM_FLAGS_FIXED | VM_FLAGS_OVERWRITE) : VM_FLAGS_FIXED;
    const kern_return_t result =
        vm_map(mach_task_self(), &target, (vm_size_t)span, 0U, flags, MEMORY_OBJECT_NULL, 0U, FALSE,
               VM_PROT_READ | VM_PROT_WRITE, VM_PROT_READ | VM_PROT_WRITE, VM_INHERIT_DEFAULT);
    if (result != KERN_SUCCESS) {
        return fail_kern(suite, result);
    }
    return true;
}

static bool do_vm_protect(suite_t *suite, uint64_t address, uint64_t span, bool maximum,
                          int protection) {
    suite->step++;
    const kern_return_t result = vm_protect(mach_task_self(), (vm_address_t)address,
                                            (vm_size_t)span, maximum ? TRUE : FALSE, protection);
    if (result != KERN_SUCCESS) {
        return fail_kern(suite, result);
    }
    return true;
}

// The current and maximum protection of the mapping at address; false when it is not mapped.
static bool read_protection(uint64_t address, int32_t *current, int32_t *maximum) {
    vm_address_t start = (vm_address_t)address;
    vm_size_t length = 0U;
    vm_region_basic_info_data_64_t info;
    memset(&info, 0, sizeof info);
    mach_msg_type_number_t count = VM_REGION_BASIC_INFO_COUNT_64;
    mach_port_t object = MACH_PORT_NULL;
    const kern_return_t result =
        vm_region_64(mach_task_self(), &start, &length, VM_REGION_BASIC_INFO_64,
                     (vm_region_info_t)&info, &count, &object);
    if (result != KERN_SUCCESS || (uint64_t)start > address) {
        return false;
    }
    *current = (int32_t)info.protection;
    *maximum = (int32_t)info.max_protection;
    return true;
}

// Compares what a routine returned with its value, and records a fault or a wrong value.
static bool check_returned(suite_t *suite, uint64_t returned, uint64_t expected) {
    if (returned == expected) {
        return true;
    }
    if (returned == PP_JIT_PROBE_FAULTED) {
        return fail_signal(suite);
    }
    return fail_wrong(suite, returned);
}

// Writes each page of the set a word through its view and reads it back: the pages must hold
// data now.
static bool do_store_load(suite_t *suite, const pageset_t *set) {
    suite->step++;
    clear_window();
    for (uint32_t index = 0U; index < set->pages; index++) {
        const uint64_t address = set->exec + ((uint64_t)index * suite->page);
        const uint32_t value = PP_SUITE_WORD | index;
        uint32_t loaded = 0xFFFFFFFFU;
        if (!pp_jit_probe_store_word(address, value) || !pp_jit_probe_load_word(address, &loaded)) {
            return fail_signal(suite);
        }
        if (loaded != value) {
            return fail_wrong(suite, loaded);
        }
    }
    return true;
}

// Runs a routine in the page before the set, or after it, which must still be pool code.
static bool do_neighbour(suite_t *suite, const pageset_t *set, bool before) {
    suite->step++;
    uint64_t exec = set->exec + set->span;
    uint64_t write = set->write + set->span;
    if (before) {
        exec = set->exec - suite->page;
        write = set->write - suite->page;
    }
    const uint32_t value = PP_SUITE_VALUE + suite->step;
    clear_window();
    return check_returned(suite, pp_jit_probe_page(write, exec, value), value);
}

static bool do_neighbours(suite_t *suite, const pageset_t *set) {
    if (!do_neighbour(suite, set, true)) {
        return false;
    }
    return do_neighbour(suite, set, false);
}

// The alias of the set becomes inaccessible memory, as the fork's second call does.
static bool do_alias_none(suite_t *suite, const pageset_t *set) {
    return do_mmap(suite, set->write, set->span, PROT_NONE);
}

// --- The rungs ---------------------------------------------------------------------------------

static const char *const k_rung_names[RUNG_COUNT] = {"B1", "rung A", "rung B", "rung C"};

// The steps that replace the set's view with ordinary memory, by rung.
static bool apply_view(suite_t *suite, uint32_t rung, const pageset_t *set) {
    const int data = PROT_READ | PROT_WRITE;
    switch (rung) {
    case RUNG_A:
        if (!do_mprotect(suite, set->exec, set->span, PROT_READ)) {
            return false;
        }
        return do_mmap(suite, set->exec, set->span, data);
    case RUNG_B:
        return do_vm_map(suite, set->exec, set->span, true);
    case RUNG_C:
        if (!do_munmap(suite, set->exec, set->span)) {
            return false;
        }
        return do_vm_map(suite, set->exec, set->span, false);
    default:
        return do_mmap(suite, set->exec, set->span, data);
    }
}

// The view, then the alias.
static bool replace_pages(suite_t *suite, uint32_t rung, const pageset_t *set) {
    if (!apply_view(suite, rung, set)) {
        return false;
    }
    return do_alias_none(suite, set);
}

static bool run_rung(suite_t *suite, uint32_t rung, const pageset_t *set) {
    if (!replace_pages(suite, rung, set)) {
        return false;
    }
    if (!do_store_load(suite, set)) {
        return false;
    }
    return do_neighbours(suite, set);
}

// Finds the set of the probe in its region, or says why not.
static bool fit_set(suite_t *suite, uint32_t region, uint64_t offset, uint32_t pages, bool replaces,
                    pageset_t *set) {
    if (region == UINT32_MAX || region >= suite->count) {
        put(suite, "not run: the plan has no such region");
        return false;
    }
    if (!make_set(suite, region, offset, pages, set)) {
        put(suite, "not run: region %u is too small for this probe", region);
        return false;
    }
    if (replaces) {
        note_range(set->region, set->offset, set->span);
    }
    return true;
}

// B1, B2, B3 and B5: one rung on set k of L.
static void probe_rung(suite_t *suite, uint32_t rung, uint32_t k) {
    pageset_t set;
    if (!fit_set(suite, last_index(suite), set_offset(k), PP_SUITE_PAGES, true, &set)) {
        return;
    }
    if (run_rung(suite, rung, &set)) {
        s_suite.rung_passed[rung] = true;
        put(suite, "PASS");
    }
}

static void probe_b1(suite_t *suite) { probe_rung(suite, RUNG_B1, 1U); }
static void probe_b2(suite_t *suite) { probe_rung(suite, RUNG_B, 2U); }
static void probe_b3(suite_t *suite) { probe_rung(suite, RUNG_A, 3U); }
static void probe_b5(suite_t *suite) { probe_rung(suite, RUNG_C, 5U); }

// The first rung that passed, in the order B1, A, B, C.
static bool first_rung(uint32_t *rung) {
    for (uint32_t index = 0U; index < RUNG_COUNT; index++) {
        if (s_suite.rung_passed[index]) {
            *rung = index;
            return true;
        }
    }
    return false;
}

// B4: the fork's alias call at virtual.c:3879 on pages that still hold code. The routines are
// written through the alias and run from the view; the alias then becomes inaccessible; the view
// must still run them. The routines stay: the alias that could wipe them is gone.
static bool b4_run_views(suite_t *suite, const pageset_t *set) {
    for (uint32_t index = 0U; index < set->pages; index++) {
        const uint64_t exec = set->exec + ((uint64_t)index * suite->page);
        clear_window();
        if (!check_returned(suite, pp_jit_probe_call(exec, 0U), PP_SUITE_VALUE + 0x100U + index)) {
            return false;
        }
    }
    return true;
}

static bool b4_write_views(suite_t *suite, const pageset_t *set) {
    for (uint32_t index = 0U; index < set->pages; index++) {
        const uint64_t offset = (uint64_t)index * suite->page;
        const uint32_t words[2] = {
            PP_SUITE_MOVZ_W0 | ((PP_SUITE_VALUE + 0x100U + index) << 5U),
            PP_SUITE_RET,
        };
        clear_window();
        if (!pp_jit_probe_write_routine(set->write + offset, set->exec + offset, words, 2U)) {
            return fail_signal(suite);
        }
    }
    return true;
}

static void probe_b4(suite_t *suite) {
    pageset_t set;
    if (!fit_set(suite, last_index(suite), set_offset(4U), PP_SUITE_PAGES, true, &set)) {
        return;
    }
    suite->step = 1U;
    if (!b4_write_views(suite, &set) || !b4_run_views(suite, &set)) {
        return;
    }
    if (!do_alias_none(suite, &set)) {
        return;
    }
    suite->step++;
    if (b4_run_views(suite, &set)) {
        put(suite, "PASS");
    }
}

// B6: the first rung that passed, again on the last pages of L.
static void probe_b6(suite_t *suite) {
    uint32_t rung = 0U;
    if (!first_rung(&rung)) {
        put(suite, "not run: no rung passed");
        return;
    }
    pageset_t set;
    const uint64_t top_pages = (uint64_t)(PP_SUITE_PAGES + 1U) * suite->page;
    if (suite->regions[last_index(suite)].size < top_pages) {
        put(suite, "not run: the last region is too small for it");
        return;
    }
    const uint64_t offset = suite->regions[last_index(suite)].size - top_pages;
    if (!fit_set(suite, last_index(suite), offset, PP_SUITE_PAGES, true, &set)) {
        return;
    }
    put(suite, "%s on the top pages: ", k_rung_names[rung]);
    if (run_rung(suite, rung, &set)) {
        put(suite, "PASS");
    }
}

// B7: that rung on set 6, then the view's protection changes the allocator may ask for.
static bool b7_steps(suite_t *suite, uint32_t rung, const pageset_t *set) {
    if (!replace_pages(suite, rung, set) || !do_store_load(suite, set)) {
        return false;
    }
    if (!do_mprotect(suite, set->exec, set->span, PROT_READ) ||
        !do_mprotect(suite, set->exec, set->span, PROT_READ | PROT_WRITE)) {
        return false;
    }
    if (!do_store_load(suite, set)) {
        return false;
    }
    return do_neighbours(suite, set);
}

static void probe_b7(suite_t *suite) {
    uint32_t rung = 0U;
    if (!first_rung(&rung)) {
        put(suite, "not run: no rung passed");
        return;
    }
    pageset_t set;
    if (!fit_set(suite, last_index(suite), set_offset(6U), PP_SUITE_PAGES, true, &set)) {
        return;
    }
    put(suite, "%s on set 6: ", k_rung_names[rung]);
    if (b7_steps(suite, rung, &set)) {
        put(suite, "PASS");
    }
}

// E1's own result was recorded at enable time.
static void probe_e1(suite_t *suite) {
    const pp_jit_diagnostics_t *diagnostics = &suite->diagnostics;
    if (diagnostics->e1_outcome == PP_JIT_E1_NOT_RUN) {
        put(suite, "not run: the last region is too small for it");
    } else if (diagnostics->e1_outcome == PP_JIT_E1_PASSED) {
        put(suite, "PASS");
    } else {
        put(suite, "step %u refused (errno %d)", diagnostics->e1_step, diagnostics->e1_errno);
    }
}

// --- U: the region whose view keeps the debugger's maximum -------------------------------------

// U1: the fork's exact calls on U, with the maximum as the debugger gave it.
static void probe_u1(suite_t *suite) {
    pageset_t set;
    if (!fit_set(suite, u_index(suite), set_offset(1U), PP_SUITE_PAGES, true, &set)) {
        return;
    }
    if (run_rung(suite, RUNG_B1, &set)) {
        put(suite, "PASS");
    }
}

// The steps 6 to 9 of U2: the view's current and maximum protection are the allocator's to set.
static bool u2_protect_steps(suite_t *suite, const pageset_t *set) {
    if (!do_vm_protect(suite, set->exec, set->span, false, VM_PROT_READ) ||
        !do_vm_protect(suite, set->exec, set->span, false, VM_PROT_READ | VM_PROT_WRITE) ||
        !do_vm_protect(suite, set->exec, set->span, true, VM_PROT_READ | VM_PROT_WRITE)) {
        return false;
    }
    suite->step++;
    int32_t current = 0;
    int32_t maximum = 0;
    if (!read_protection(set->exec, &current, &maximum)) {
        return fail_protection(suite, 0, 0);
    }
    if (maximum != (VM_PROT_READ | VM_PROT_WRITE)) {
        return fail_protection(suite, current, maximum);
    }
    return true;
}

static bool u2_steps(suite_t *suite, const pageset_t *set) {
    if (!do_vm_protect(suite, set->exec, set->span, false, VM_PROT_READ | VM_PROT_WRITE)) {
        return false;
    }
    suite->step++;
    int32_t current = 0;
    int32_t maximum = 0;
    if (!read_protection(set->exec, &current, &maximum) ||
        current != (VM_PROT_READ | VM_PROT_WRITE)) {
        return fail_protection(suite, current, maximum);
    }
    if (!do_store_load(suite, set) || !do_neighbours(suite, set)) {
        return false;
    }
    return u2_protect_steps(suite, set);
}

static void probe_u2(suite_t *suite) {
    pageset_t set;
    if (!fit_set(suite, u_index(suite), set_offset(2U), PP_SUITE_PAGES, true, &set)) {
        return;
    }
    if (u2_steps(suite, &set)) {
        put(suite, "PASS");
    }
}

// --- U3: the calls of layout D2 on the top pages of U ------------------------------------------

// The pages of the set of U3: the data half below and the code half above, and above them the
// last page of the region, which is the set's neighbour after it and still runs code. The page
// below the set is its other neighbour.
#define PP_SUITE_U3_PAGES 8U
#define PP_SUITE_U3_VALUE 0x6300U

// The part of a set that starts at page first and has the given number of pages.
static pageset_t part_of(const suite_t *suite, const pageset_t *set, uint32_t first,
                         uint32_t pages) {
    pageset_t part = *set;
    const uint64_t shift = (uint64_t)first * suite->page;
    part.offset += shift;
    part.exec += shift;
    part.write += shift;
    part.span = (uint64_t)pages * suite->page;
    part.pages = pages;
    return part;
}

// The current and maximum protection of the set's first page must be the given ones.
static bool do_check_protection(suite_t *suite, const pageset_t *set, int32_t expected_current,
                                int32_t expected_maximum) {
    suite->step++;
    int32_t current = 0;
    int32_t maximum = 0;
    if (!read_protection(set->exec, &current, &maximum)) {
        return fail_protection(suite, 0, 0);
    }
    if (current != expected_current || maximum != expected_maximum) {
        return fail_protection(suite, current, maximum);
    }
    return true;
}

// A routine in each page of the set is written through the alias and runs from the view.
static bool do_run_routines(suite_t *suite, const pageset_t *set, uint32_t value) {
    suite->step++;
    for (uint32_t index = 0U; index < set->pages; index++) {
        const uint64_t shift = (uint64_t)index * suite->page;
        clear_window();
        if (!check_returned(suite,
                            pp_jit_probe_page(set->write + shift, set->exec + shift, value + index),
                            value + index)) {
            return false;
        }
    }
    return true;
}

// A call that the system must refuse: the current protection of the set, raised to protection,
// which the maximum that the pages have does not allow.
static bool do_vm_protect_refused(suite_t *suite, const pageset_t *set, int protection) {
    suite->step++;
    const kern_return_t result = vm_protect(mach_task_self(), (vm_address_t)set->exec,
                                            (vm_size_t)set->span, FALSE, protection);
    if (result == KERN_SUCCESS) {
        put(suite, "step %u wrong (the maximum let the pages become writable)", suite->step);
        return false;
    }
    return true;
}

// The data half: the current protection to read and write, then the maximum, which the fork
// does for each run of an image's data, and a store and a load.
static bool u3_make_data(suite_t *suite, const pageset_t *data) {
    if (!do_vm_protect(suite, data->exec, data->span, false, VM_PROT_READ | VM_PROT_WRITE) ||
        !do_vm_protect(suite, data->exec, data->span, true, VM_PROT_READ | VM_PROT_WRITE) ||
        !do_check_protection(suite, data, VM_PROT_READ | VM_PROT_WRITE,
                             VM_PROT_READ | VM_PROT_WRITE) ||
        !do_store_load(suite, data)) {
        return false;
    }
    return true;
}

// The code half: the maximum to read and execute, which the fork does for each run of native
// code, routines through the alias that run from the view, and a refusal to make it writable.
static bool u3_make_code(suite_t *suite, const pageset_t *code) {
    if (!do_vm_protect(suite, code->exec, code->span, true, VM_PROT_READ | VM_PROT_EXECUTE) ||
        !do_check_protection(suite, code, VM_PROT_READ | VM_PROT_EXECUTE,
                             VM_PROT_READ | VM_PROT_EXECUTE) ||
        !do_run_routines(suite, code, PP_SUITE_U3_VALUE) ||
        !do_vm_protect_refused(suite, code, VM_PROT_READ | VM_PROT_WRITE)) {
        return false;
    }
    return true;
}

// What an image's release and its slot's reuse do to the data half: the pages become inaccessible,
// and then readable and writable again, with the maximum asked for again, as the fork does.
static bool u3_reuse_data(suite_t *suite, const pageset_t *data) {
    if (!do_vm_protect(suite, data->exec, data->span, false, VM_PROT_NONE) ||
        !do_check_protection(suite, data, VM_PROT_NONE, VM_PROT_READ | VM_PROT_WRITE) ||
        !do_vm_protect(suite, data->exec, data->span, false, VM_PROT_READ | VM_PROT_WRITE) ||
        !do_vm_protect(suite, data->exec, data->span, true, VM_PROT_READ | VM_PROT_WRITE) ||
        !do_store_load(suite, data)) {
        return false;
    }
    return true;
}

static bool u3_steps(suite_t *suite, const pageset_t *set) {
    const pageset_t data = part_of(suite, set, 0U, PP_SUITE_U3_PAGES / 2U);
    const pageset_t code = part_of(suite, set, PP_SUITE_U3_PAGES / 2U, PP_SUITE_U3_PAGES / 2U);
    if (!u3_make_data(suite, &data) || !u3_make_code(suite, &code) ||
        !u3_reuse_data(suite, &data) || !do_run_routines(suite, &code, PP_SUITE_U3_VALUE + 0x80U) ||
        !do_neighbours(suite, set)) {
        return false;
    }
    return true;
}

// U3: the calls of layout D2 (docs/design/runtime-ios.md section 5.5) on the top eight pages of U,
// whose view keeps the debugger's maximum as the image region's does in the product's pool, and at
// the top of a region, where the fork's allocator takes its first slots. The four pages below play
// the data of an image and the four above its code. The steps are:
//   1 to 4   data: the current protection to read and write, then the maximum, which reads back as
//            read-write, and a store and a load through the view;
//   5 to 8   code: the maximum to read and execute, which reads back so, a routine in each page,
//            written through the alias and run from the view, and a call that raises the current
//            protection to read and write, which the maximum must refuse;
//   9 to 13  the data again, as the release of a slot and its reuse do: none, read back, read and
//            write, the maximum again, and a store and a load;
//   14 to 16 the code's routines again, and the neighbours before and after the set.
static void probe_u3(suite_t *suite) {
    const uint32_t region = u_index(suite);
    const uint64_t room = region < suite->count ? suite->regions[region].size : 0U;
    const uint64_t taken = ((uint64_t)PP_SUITE_U3_PAGES + 1U) * suite->page;
    pageset_t set;
    if (!fit_set(suite, region, room > taken ? room - taken : 0U, PP_SUITE_U3_PAGES, true, &set)) {
        return;
    }
    if (u3_steps(suite, &set)) {
        put(suite, "PASS");
    }
}

// --- P2b: a second mapping of a prepared page ----------------------------------------------------

// Steps 4 and 5: the control from the original view page, then the same routine from the second
// mapping. Writes the line.
static bool p2b_run(suite_t *suite, const pageset_t *set, uint64_t second, int32_t current,
                    int32_t maximum) {
    const uint32_t value = PP_SUITE_VALUE + 0x200U;
    const uint32_t words[2] = {PP_SUITE_MOVZ_W0 | (value << 5U), PP_SUITE_RET};
    suite->step = 4U;
    clear_window();
    if (!pp_jit_probe_write_routine(set->write, set->exec, words, 2U)) {
        return fail_signal(suite);
    }
    if (!check_returned(suite, pp_jit_probe_call(set->exec, 0U), value)) {
        return false;
    }
    char now_text[4];
    char max_text[4];
    protection_text(current, now_text);
    protection_text(maximum, max_text);
    put(suite, "control PASS; second cur %s max %s; run: ", now_text, max_text);
    clear_window();
    const uint64_t returned = pp_jit_probe_call(second, 0U);
    if (returned == value) {
        put(suite, "PASS");
    } else if (returned == PP_JIT_PROBE_FAULTED) {
        const uint64_t pc =
            atomic_load_explicit(&pp_jit_probe_window.last_pc, memory_order_relaxed);
        const uint64_t address =
            atomic_load_explicit(&pp_jit_probe_window.last_address, memory_order_relaxed);
        put(suite, "faulted (signal %d) at 0x%llx pc 0x%llx (+0x%llx in the page)",
            (int)first_signal(), (unsigned long long)address, (unsigned long long)pc,
            (unsigned long long)(pc % suite->page));
    } else {
        put(suite, "wrong (0x%llx)", (unsigned long long)returned);
    }
    return true;
}

// Steps 2 and 3, then 4 and 5.
static void p2b_second(suite_t *suite, const pageset_t *set, uint64_t second, int32_t current,
                       int32_t maximum) {
    suite->step = 1U;
    if (!do_vm_protect(suite, second, suite->page, false, VM_PROT_READ | VM_PROT_EXECUTE)) {
        return;
    }
    uint64_t range = 0U;
    suite->step++;
    if (pp_signals_add_pool_range(second, suite->page, &range) != PP_OK) {
        put(suite, "step %u refused (dispatcher)", suite->step);
        return;
    }
    (void)p2b_run(suite, set, second, current, maximum);
    (void)pp_signals_remove_pool_range(range);
}

static void probe_p2b(suite_t *suite) {
    pageset_t set;
    if (!fit_set(suite, last_index(suite), set_offset(7U), 1U, false, &set)) {
        return;
    }
    vm_address_t second = 0U;
    vm_prot_t current = VM_PROT_NONE;
    vm_prot_t maximum = VM_PROT_NONE;
    suite->step = 1U;
    const kern_return_t result = vm_remap(
        mach_task_self(), &second, (vm_size_t)suite->page, 0U, VM_FLAGS_ANYWHERE, mach_task_self(),
        (vm_address_t)set.exec, FALSE, &current, &maximum, VM_INHERIT_NONE);
    if (result != KERN_SUCCESS) {
        (void)fail_kern(suite, result);
        return;
    }
    p2b_second(suite, &set, (uint64_t)second, (int32_t)current, (int32_t)maximum);
    const uint32_t zeros[2] = {0U, 0U};
    (void)pp_jit_probe_write_routine(set.write, set.exec, zeros, 2U);
    (void)vm_deallocate(mach_task_self(), second, (vm_size_t)suite->page);
}

// --- Enable-time diagnostics -------------------------------------------------------------------

static void probe_e0_line(suite_t *suite, uint32_t index) {
    const pp_jit_region_diagnostics_t *region = &suite->diagnostics.regions[index];
    char now_text[4];
    char max_text[4];
    protection_text(region->remap_current, now_text);
    protection_text(region->remap_maximum, max_text);
    char view[16] = "kept";
    if (region->view_lowering != -1) {
        (void)snprintf(view, sizeof view, "%d", (int)region->view_lowering);
    }
    char tail[16] = "ok";
    if (region->tail_result != 0) {
        (void)snprintf(tail, sizeof tail, "kern %d", (int)region->tail_result);
    }
    if (index > 0U) {
        put(suite, "\n");
    }
    // How far the region starts from a 64 KiB boundary, which a PE image's sections assume.
    const uint64_t off_64k = region->exec_address % (UINT64_C(64) * 1024U);
    put(suite,
        "r%u: 0x%llx mod64K 0x%llx remap %s/%s entries %u lowering alias %d view %s "
        "command %u ms predicted %s tail %s",
        index, (unsigned long long)region->exec_address, (unsigned long long)off_64k, now_text,
        max_text, region->entries_before, (int)region->alias_lowering, view, region->command_ms,
        region->predicted ? "yes" : "no", tail);
}

static void probe_e0(suite_t *suite) {
    for (uint32_t index = 0U; index < suite->diagnostics.count; index++) {
        probe_e0_line(suite, index);
    }
}

static void probe_e2(suite_t *suite) {
    const uint32_t count = suite->diagnostics.count;
    uint32_t mapped = 0U;
    for (uint32_t index = 0U; index < count; index++) {
        if (suite->diagnostics.regions[index].tail_result == 0) {
            mapped++;
        }
    }
    put(suite, "tails %u of %u", mapped, count);
    uint32_t listed = 0U;
    for (uint32_t index = 0U; index < count && listed < 4U; index++) {
        const pp_jit_region_diagnostics_t *region = &suite->diagnostics.regions[index];
        if (region->tail_result != 0) {
            put(suite, "%s r%u kern %d", listed == 0U ? ":" : ",", index, (int)region->tail_result);
            listed++;
        }
    }
}

static void probe_s4(suite_t *suite) {
    uint32_t predicted = 0U;
    uint32_t unaligned = 0U;
    for (uint32_t index = 0U; index < suite->diagnostics.count; index++) {
        const pp_jit_region_diagnostics_t *region = &suite->diagnostics.regions[index];
        if (region->predicted) {
            predicted++;
        }
        if (region->exec_address % (UINT64_C(64) * 1024U) != 0U) {
            unaligned++;
        }
    }
    put(suite, "predicted %u of %u; address mod 64 KiB not 0 in %u", predicted,
        suite->diagnostics.count, unaligned);
}

// S1: how long the commands took, which decides whether edge images (one region each) cost
// the authorization too much time.
static void probe_s1(suite_t *suite) {
    uint32_t times[PP_JIT_REGISTRY_REGIONS] = {0U};
    const uint32_t count = suite->diagnostics.count;
    for (uint32_t index = 0U; index < count; index++) {
        const uint32_t value = suite->diagnostics.regions[index].command_ms;
        uint32_t position = index;
        while (position > 0U && times[position - 1U] > value) {
            times[position] = times[position - 1U];
            position--;
        }
        times[position] = value;
    }
    pp_jit_status_t status;
    memset(&status, 0, sizeof status);
    status.struct_size = (uint32_t)sizeof status;
    if (count == 0U || pp_jit_get_state(&status) != PP_OK) {
        put(suite, "not run: no region was recorded");
        return;
    }
    put(suite, "regions %u of %u; command ms min/median/max %u/%u/%u; total %llu ms",
        status.regions_mapped, status.regions_planned, times[0], times[count / 2U],
        times[count - 1U], (unsigned long long)status.authorization_ms);
}

// S2: the first word of every tail takes a write and gives it back.
static void probe_s2(suite_t *suite) {
    uint32_t written = 0U;
    for (uint32_t index = 0U; index < suite->diagnostics.count; index++) {
        const uint64_t tail = suite->diagnostics.regions[index].tail_address;
        if (tail == 0U) {
            continue;
        }
        volatile uint32_t *const word = pointer_of(tail);
        *word = PP_SUITE_TAIL_S2 | index;
        if (*word == (PP_SUITE_TAIL_S2 | index)) {
            written++;
        }
    }
    put(suite, "tails %u of %u mapped and written", written, suite->diagnostics.count);
}

// S3 for one region: the routine at its top page loads the first word of the tail, one page
// further, with a pc-relative load, which an image at the region's edge does.
static bool s3_region(const suite_t *suite, uint32_t index, uint32_t *value) {
    const pp_jit_pool_region_t *region = &suite->regions[index];
    volatile uint32_t *const word = pointer_of(suite->diagnostics.regions[index].tail_address);
    const uint32_t expected = PP_SUITE_TAIL_S3 | index;
    *word = expected;
    const uint64_t top = region->size - suite->page;
    const uint32_t words[2] = {PP_SUITE_LDR_W0_PAGE, PP_SUITE_RET};
    const uint64_t returned = pp_jit_probe_routine(region->write_address + top,
                                                   region->exec_address + top, words, 2U, 0U);
    *value = (uint32_t)returned;
    return returned == expected;
}

static void probe_s3(suite_t *suite) {
    uint32_t tested = 0U;
    uint32_t failed = 0U;
    uint32_t first = 0U;
    int32_t first_fault = 0;
    uint32_t first_value = 0U;
    const uint32_t count =
        suite->count < suite->diagnostics.count ? suite->count : suite->diagnostics.count;
    for (uint32_t index = 0U; index < count; index++) {
        if (suite->diagnostics.regions[index].tail_address == 0U) {
            continue;
        }
        tested++;
        uint32_t value = 0U;
        clear_window();
        if (s3_region(suite, index, &value)) {
            continue;
        }
        if (failed == 0U) {
            first = index;
            first_fault = value == (uint32_t)PP_JIT_PROBE_FAULTED ? first_signal() : 0;
            first_value = value;
        }
        failed++;
    }
    if (failed == 0U) {
        put(suite, "edges: PASS %u", tested);
    } else if (first_fault != 0) {
        put(suite, "edges: FAIL %u of %u: first region %u signal %d", failed, tested, first,
            (int)first_fault);
    } else {
        put(suite, "edges: FAIL %u of %u: first region %u value 0x%x", failed, tested, first,
            first_value);
    }
}

// --- A0 and A1 ---------------------------------------------------------------------------------

// The file name of the image that holds address, never its path, or "none".
static const char *image_name(uint64_t address) {
    Dl_info info;
    memset(&info, 0, sizeof info);
    if (dladdr(pointer_of(address), &info) == 0 || info.dli_fname == NULL) {
        return "none";
    }
    const char *slash = strrchr(info.dli_fname, '/');
    return slash != NULL ? slash + 1 : info.dli_fname;
}

static void probe_a0(suite_t *suite) {
    pp_address_map_t map;
    memset(&map, 0, sizeof map);
    if (!pp_address_map_walk(0U, false, &map)) {
        put(suite, "not run: the system refused the walk of the address map");
        return;
    }
    put(suite,
        "exec %llu pool %llu images %llu shared %llu other %llu wx %llu pool_max_writable "
        "%llu pool_kept_max_writable %llu pool_kept_data_max_exec %llu; other runs:",
        (unsigned long long)map.exec_pages, (unsigned long long)map.exec_pages_pool,
        (unsigned long long)map.exec_pages_images, (unsigned long long)map.exec_pages_shared,
        (unsigned long long)map.exec_pages_other, (unsigned long long)map.wx_pages,
        (unsigned long long)map.pool_max_writable_pages,
        (unsigned long long)map.pool_kept_max_writable_pages,
        (unsigned long long)map.pool_kept_data_max_exec_pages);
    if (map.other_runs == 0U) {
        put(suite, " none");
    }
    for (uint32_t index = 0U; index < map.other_runs && index < PP_ADDRESS_OTHER_RUNS; index++) {
        char now_text[4];
        char max_text[4];
        protection_text(map.other[index].protection, now_text);
        protection_text(map.other[index].max_protection, max_text);
        put(suite, "%s 0x%llx %llu KiB %s/%s tag %u image %s", index == 0U ? "" : ";",
            (unsigned long long)map.other[index].start,
            (unsigned long long)(map.other[index].size / 1024U), now_text, max_text,
            map.other[index].user_tag, image_name(map.other[index].start));
    }
}

typedef struct a1_t {
    uint32_t pages;
    uint32_t skipped;
    uint32_t failed;
    uint32_t region;
    uint64_t offset;
    int32_t signal;
    uint64_t value;
} a1_t;

// Runs one page's routine, which returns a value of its own, and notes a failure.
static void a1_page(const suite_t *suite, a1_t *result, uint32_t region, uint64_t offset,
                    uint32_t serial) {
    const pp_jit_pool_region_t *entry = &suite->regions[region];
    const uint32_t value = PP_SUITE_A1_VALUE | (serial & 0xFFFFFFU);
    const uint32_t words[4] = {PP_SUITE_LDR_W0_8, PP_SUITE_RET, value, 0U};
    clear_window();
    const uint64_t returned = pp_jit_probe_routine(entry->write_address + offset,
                                                   entry->exec_address + offset, words, 4U, 0U);
    result->pages++;
    if (returned == value) {
        return;
    }
    if (result->failed == 0U) {
        result->region = region;
        result->offset = offset;
        result->signal = returned == PP_JIT_PROBE_FAULTED ? first_signal() : 0;
        result->value = returned;
    }
    result->failed++;
}

static void probe_a1(suite_t *suite) {
    a1_t result;
    memset(&result, 0, sizeof result);
    uint32_t serial = 0U;
    for (uint32_t region = 0U; region < suite->count; region++) {
        for (uint64_t offset = 0U; offset < suite->regions[region].size; offset += suite->page) {
            if (is_replaced(region, offset)) {
                result.skipped++;
                continue;
            }
            a1_page(suite, &result, region, offset, serial++);
        }
    }
    if (result.failed == 0U) {
        put(suite, "all pages: PASS %u (%u skipped)", result.pages, result.skipped);
    } else if (result.signal != 0) {
        put(suite, "all pages: FAIL %u of %u: first region %u offset 0x%llx signal %d",
            result.failed, result.pages, result.region, (unsigned long long)result.offset,
            (int)result.signal);
    } else {
        put(suite, "all pages: FAIL %u of %u: first region %u offset 0x%llx value 0x%llx",
            result.failed, result.pages, result.region, (unsigned long long)result.offset,
            (unsigned long long)result.value);
    }
}

// --- Z -----------------------------------------------------------------------------------------

static void probe_z(suite_t *suite) {
    uint32_t outcome = 0U;
    int64_t detail = 0;
    uint32_t regions = 0U;
    if (pp_jit_self_test(&outcome, &detail, &regions) != PP_OK) {
        put(suite, "not run: the self-test refused");
        return;
    }
    if (outcome == PP_JIT_SELF_TEST_PASSED) {
        put(suite, "PASS in %u regions", regions);
    } else if (outcome == PP_JIT_SELF_TEST_FAULTED) {
        put(suite, "faulted (signal %lld) after %u regions", (long long)detail, regions);
    } else if (outcome == PP_JIT_SELF_TEST_WRONG_VALUE) {
        put(suite, "wrong (0x%llx) after %u regions", (unsigned long long)detail, regions);
    } else {
        put(suite, "region %lld has the wrong protection after %u regions", (long long)detail,
            regions);
    }
}

// --- The dispatch ------------------------------------------------------------------------------

typedef struct probe_t {
    void (*run)(suite_t *suite);
    uint32_t needs;
} probe_t;

static const probe_t k_probes[PP_JIT_SUITE_LAST + 1U] = {
    [PP_JIT_SUITE_E0] = {probe_e0, NEEDS_DIAGNOSTIC},
    [PP_JIT_SUITE_E1] = {probe_e1, NEEDS_SUITE_PLAN},
    [PP_JIT_SUITE_E2] = {probe_e2, NEEDS_DIAGNOSTIC},
    [PP_JIT_SUITE_A0] = {probe_a0, NEEDS_ANY},
    [PP_JIT_SUITE_A1] = {probe_a1, NEEDS_ANY},
    [PP_JIT_SUITE_B1] = {probe_b1, NEEDS_SUITE_PLAN},
    [PP_JIT_SUITE_B2] = {probe_b2, NEEDS_SUITE_PLAN},
    [PP_JIT_SUITE_B3] = {probe_b3, NEEDS_SUITE_PLAN},
    [PP_JIT_SUITE_B4] = {probe_b4, NEEDS_SUITE_PLAN},
    [PP_JIT_SUITE_B5] = {probe_b5, NEEDS_SUITE_PLAN},
    [PP_JIT_SUITE_B6] = {probe_b6, NEEDS_SUITE_PLAN},
    [PP_JIT_SUITE_B7] = {probe_b7, NEEDS_SUITE_PLAN},
    [PP_JIT_SUITE_U1] = {probe_u1, NEEDS_SUITE_PLAN},
    [PP_JIT_SUITE_U2] = {probe_u2, NEEDS_SUITE_PLAN},
    [PP_JIT_SUITE_P2B] = {probe_p2b, NEEDS_SUITE_PLAN},
    [PP_JIT_SUITE_S1] = {probe_s1, NEEDS_DIAGNOSTIC},
    [PP_JIT_SUITE_S2] = {probe_s2, NEEDS_DIAGNOSTIC},
    [PP_JIT_SUITE_S3] = {probe_s3, NEEDS_DIAGNOSTIC},
    [PP_JIT_SUITE_S4] = {probe_s4, NEEDS_DIAGNOSTIC},
    [PP_JIT_SUITE_Z] = {probe_z, NEEDS_ANY},
    [PP_JIT_SUITE_U3] = {probe_u3, NEEDS_SUITE_PLAN},
};

// Says why the probe does not fit the plan, or returns false when it does.
static bool plan_refuses(suite_t *suite, uint32_t needs) {
    const uint32_t plan = suite->diagnostics.plan;
    if (needs == NEEDS_DIAGNOSTIC && !pp_jit_plan_is_diagnostic(plan)) {
        put(suite, "not run: this launch kept a product plan");
        return true;
    }
    if (needs == NEEDS_SUITE_PLAN && plan != PP_JIT_PLAN_SUITE) {
        put(suite, "not run: this launch did not choose the standard-pool plan");
        return true;
    }
    return false;
}

static void run_probe(suite_t *suite, uint32_t probe) {
    suite->text[0] = '\0';
    if (s_suite.ran[probe]) {
        put(suite, "not run: already run in this launch");
        return;
    }
    if (plan_refuses(suite, k_probes[probe].needs)) {
        return;
    }
    s_suite.ran[probe] = true;
    suite->step = 0U;
    // E1 changed pages at enable time, and no probe may run them.
    const pp_jit_diagnostics_t *diagnostics = &suite->diagnostics;
    if (diagnostics->e1_exec_start != 0U) {
        const uint32_t last = last_index(suite);
        note_range(last, diagnostics->e1_exec_start - suite->regions[last].exec_address,
                   diagnostics->e1_size);
    }
    open_window(suite->page);
    k_probes[probe].run(suite);
    close_window();
}

pp_status_t pp_jit_layout_suite(uint32_t probe, char *text, size_t size) {
    if (probe < PP_JIT_SUITE_E0 || probe > PP_JIT_SUITE_LAST || text == NULL || size == 0U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "A layout suite probe needs a probe from 1 to 21 and a text.");
    }
    if (atomic_flag_test_and_set(&s_busy)) {
        return pp_error_set(PP_E_BUSY, "A layout suite probe is running.");
    }
    pp_status_t status = PP_OK;
    if (pp_session_is_active()) {
        status = pp_error_set(PP_E_BUSY, "A layout suite probe cannot run while a session runs.");
    } else if (!pp_jit_is_ready()) {
        status = pp_error_set(PP_E_JIT_NOT_READY, "A layout suite probe needs the JIT pool ready.");
    }
    suite_t suite;
    memset(&suite, 0, sizeof suite);
    if (status == PP_OK) {
        pp_jit_pool_copy(suite.regions, PP_JIT_REGISTRY_REGIONS, &suite.count);
        suite.page = pp_jit_page_size();
        if (suite.count == 0U || suite.page == 0U) {
            status = pp_error_set(PP_E_JIT_NOT_READY, "A layout suite probe needs a pool.");
        }
    }
    if (status == PP_OK) {
        pp_jit_provider_diagnostics(&suite.diagnostics);
        suite.text = text;
        suite.size = size;
        run_probe(&suite, probe);
    }
    atomic_flag_clear(&s_busy);
    return status;
}
