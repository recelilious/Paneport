// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The verification probe of C-0006 section 3 step 6: with no debugger attached, a small test
// routine is written through the alias into the first page, the last page and one page in
// every 16 MiB of each region, and run from the executable view under the signal dispatcher's
// JIT probe route (C-0005 section 4). Any fault, and any wrong return value, means that the
// authorization failed. jit.md section 7 describes it.
//
// The probe handler (jit_probe_handler.c) runs in the faulting thread's signal context. It
// takes a fault only inside the window that the probe opened for the current page, moves the
// thread to its recovery point, and counts the fault; any other fault it declines, which ends
// the app with a crash record (docs/design/signals.md section 6).

#ifndef PANEPORT_HOST_JIT_PROBE_H
#define PANEPORT_HOST_JIT_PROBE_H

#include <stdatomic.h>
#include <stdbool.h>
#include <stdint.h>

#include "jit/jit_machine.h"
#include "jit/jit_map.h"
#include "signals/signals.h"

// The probed pages are the first of every block of this size, and the last page.
#define PP_JIT_PROBE_INTERVAL (UINT64_C(16) * 1024U * 1024U)

// The most pages the probe runs in one region, which is at most PP_JIT_REGION_MIB: one in
// every interval, and the last page. It follows the region size, so that a larger region
// still has its last page probed.
#define PP_JIT_PROBE_MAX_PAGES                                                                     \
    ((uint32_t)((((uint64_t)PP_JIT_REGION_MIB * 1024U * 1024U) + PP_JIT_PROBE_INTERVAL - 1U) /     \
                PP_JIT_PROBE_INTERVAL) +                                                           \
     1U)

// The value that the routine of the probe's first page returns. Each later page's routine
// returns the next value, so that a page that runs another page's routine fails.
#define PP_JIT_PROBE_FIRST_VALUE 0x5000U

// The value that x0 holds when a probed routine faulted.
#define PP_JIT_PROBE_FAULTED UINT64_C(0xFFFFFFFF)

// The most instruction words that pp_jit_probe_routine takes: one 64-byte line of the page.
#define PP_JIT_PROBE_MAX_WORDS 16U

// What the probe does at the moment, which tells the handler where a fault may come from.
enum {
    PP_JIT_PROBE_IDLE = 0,  // Nothing: the handler declines every fault.
    PP_JIT_PROBE_STORE = 1, // Writing the routine through the alias at write_start.
    PP_JIT_PROBE_FLUSH = 2, // Making it visible to instruction fetches at exec_start.
    PP_JIT_PROBE_RUN = 3,   // Running it from the view at exec_start.
};

#ifdef PANEPORT_TEST_BUILD
// The layout suite's phase, in an enum of its own so that no directive sits inside the braces
// above, where clang-tidy's trailing-comma check takes the #endif for a missing comma.
enum {
    PP_JIT_PROBE_LOAD = 4, // Loading a word at write_start (test builds only).
};
#endif

// The window of the current page: a process-wide singleton that the probe writes and the
// handler reads (C-0010 section 3). Only one probe runs at a time.
typedef struct pp_jit_probe_window_t {
    _Atomic(uint32_t) phase;
    _Atomic(uint64_t) write_start; // The alias address of the routine's 8 bytes.
    _Atomic(uint64_t) exec_start;  // The view address of the page being probed.
    _Atomic(uint64_t) page_size;
    _Atomic(uint32_t) faults;      // Faults that the handler took since the probe began.
    _Atomic(int32_t) first_signal; // The signal of the current page's first fault, or 0.
    _Atomic(int32_t) last_signal;
    _Atomic(uint64_t) last_address;
    _Atomic(uint64_t) last_pc;
} pp_jit_probe_window_t;

extern pp_jit_probe_window_t pp_jit_probe_window;

// The probe handler, for pp_signals_set_probe_handler(). Async-signal-safe: atomics and the
// fault's context only, which a CTest test checks with nm.
uint32_t pp_jit_probe_handle_fault(pp_guest_fault_t *fault, void *user_data);

// What a probe found.
typedef struct pp_jit_probe_result_t {
    bool passed;
    uint32_t pages;    // Pages probed, the failing one included.
    uint32_t region;   // The failing page's region.
    uint64_t offset;   // The failing page's offset in its region.
    int32_t signal;    // The page's first fault's signal, or 0 for a wrong return value.
    uint64_t returned; // What the routine returned, PP_JIT_PROBE_FAULTED after a fault.
    uint32_t faults;   // Faults that the handler took.
} pp_jit_probe_result_t;

// Writes the offsets in a region of region_size bytes that the probe runs, in order: the start
// of every PP_JIT_PROBE_INTERVAL, and the last page. Returns their count, at most capacity.
uint32_t pp_jit_probe_offsets(uint64_t region_size, uint64_t page_size, uint64_t *offsets,
                              uint32_t capacity);

// Runs the probe over the regions, which the dispatcher must know as pool ranges, and stops at
// the first page that fails. It sets the probe handler and turns the probe mode on for its own
// run only, and leaves no routine behind. Any thread outside signal context; one at a time.
void pp_jit_probe_run(const pp_jit_pool_region_t *regions, uint32_t count,
                      pp_jit_probe_result_t *result);

// Writes the routine of one page, which returns value, through the alias at write_address and
// runs it from the view at exec_address, inside the probe's window; the probe handler must be
// set and the probe mode on. Returns what the routine returned, or PP_JIT_PROBE_FAULTED.
uint64_t pp_jit_probe_page(uint64_t write_address, uint64_t exec_address, uint32_t value);

// Writes a routine of count instruction words through the alias at write_address, makes it
// visible to instruction fetches, runs it from the view at exec_address with argument in x0,
// wipes it with zero words and returns the x0 that it left, or PP_JIT_PROBE_FAULTED after any
// fault. It runs inside the probe's window, like pp_jit_probe_page, which calls it: the probe
// handler must be set and the probe mode on, and the routine must lie in one page of the view.
//
// The routine must be a leaf that returns with ret and changes only x0, x1 and the flags; the
// call declares no other register. count must be even, because the words are stored in pairs
// (the handler skips a store of 8 bytes), and at most PP_JIT_PROBE_MAX_WORDS; any other count
// runs nothing and returns PP_JIT_PROBE_FAULTED, as does a NULL words. A routine
// whose own result is exactly PP_JIT_PROBE_FAULTED would pass for a fault. That cannot happen
// here: the probe's routines return small values, and the self-test's largest is about 510,000.
uint64_t pp_jit_probe_routine(uint64_t write_address, uint64_t exec_address, const uint32_t *words,
                              uint32_t count, uint64_t argument);

#ifdef PANEPORT_TEST_BUILD
// The helpers below, for test builds only, are the pieces of pp_jit_probe_routine, for the
// layout suite's probes that need them one by one. Each runs inside the probe's window, like
// pp_jit_probe_page: the probe
// handler must be set and the probe mode on, and the caller sets the window's page_size. Each
// returns failure, or PP_JIT_PROBE_FAULTED, when the window's fault count rose during it; the
// first fault's signal is in the window until the caller clears first_signal.

// Stores one word at address, which may lie in any accessible or inaccessible page of the pool.
bool pp_jit_probe_store_word(uint64_t address, uint32_t value);

// Loads the word at address into *value. *value is the sentinel that stays when the load
// faulted, which the handler skips.
bool pp_jit_probe_load_word(uint64_t address, uint32_t *value);

// Writes count instruction words (even, at most PP_JIT_PROBE_MAX_WORDS) through the alias at
// write_address and makes them visible to instruction fetches at exec_address. They stay: the
// caller wipes them.
bool pp_jit_probe_write_routine(uint64_t write_address, uint64_t exec_address,
                                const uint32_t *words, uint32_t count);

// Runs the routine at exec_address with argument in x0, under the rules of pp_jit_probe_routine,
// and returns its x0, or PP_JIT_PROBE_FAULTED after a fault.
uint64_t pp_jit_probe_call(uint64_t exec_address, uint64_t argument);
#endif // PANEPORT_TEST_BUILD

#endif // PANEPORT_HOST_JIT_PROBE_H
