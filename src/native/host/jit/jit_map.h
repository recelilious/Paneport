// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The dual mapping of each region of the pool (C-0006 sections 1 and 3 step 4): the region
// that the debugger prepared stays the executable view, readable and executable and never
// writable and executable at once, and vm_remap with vm_protect makes its writable alias,
// readable and writable and never executable. Both share the same memory, so code written
// through the alias runs from the view. The maximum protection of the alias is lowered, and that
// of the view too, except for the views of the image regions, the last ones, which keep what the
// debugger gave them so that the Wine fork can make the pages of an image's data writable in
// place, and lower each page's maximum as it does (runtime-ios.md section 5.4). jit.md section 6
// describes it, and what the probe of stage M3.1 found on the runner.

#ifndef PANEPORT_HOST_JIT_MAP_H
#define PANEPORT_HOST_JIT_MAP_H

#include <stdbool.h>
#include <stdint.h>

#include <mach/vm_prot.h>

#include "paneport/jit.h"

// One region of the pool, as the registry keeps it: the hand-off to the translator through the
// Wine bridge lists these (C-0005 section 3).
typedef struct pp_jit_pool_region_t {
    uint64_t exec_address;  // The executable view: readable and executable when it is handed over.
    uint64_t write_address; // The writable alias: readable and writable, never executable.
    uint64_t size;          // Bytes; a multiple of the page size.
    uint64_t exec_range;    // The signal dispatcher's handle of the view's pool range.
    uint64_t write_range;   // The handle of the alias's pool range.
    // Whether the view keeps the maximum protection that the debugger gave it: an image region
    // (layout D2). Host-internal: the bridge copies the addresses and the size only.
    bool view_max_kept;
} pp_jit_pool_region_t;

// The protections of the two views.
#define PP_JIT_EXEC_PROTECTION (VM_PROT_READ | VM_PROT_EXECUTE)
#define PP_JIT_WRITE_PROTECTION (VM_PROT_READ | VM_PROT_WRITE)

// What the mapping of one region found besides its addresses.
typedef struct pp_jit_map_result_t {
    uint64_t write_address;
    // Whether every maximum protection that the caller asked to lower was lowered to the current
    // one, so that the view cannot gain the other's permission: the alias's always, and the
    // view's when lower_view is set; true for a view that is left alone, if the alias's was
    // lowered. Best effort: the current protections are what C-0006 requires.
    bool maxima_lowered;
    // What the mapping saw, for the diagnostics of the layout suite (jit_provider.h): the
    // current and maximum protection that vm_remap returned for the alias, how many
    // vm_region_64 entries covered the view before anything was lowered, and the kern_return_t
    // of each lowering vm_protect (view_lowering is -1 when the view was left alone).
    int32_t remap_current;
    int32_t remap_maximum;
    uint32_t entries_before;
    int32_t alias_lowering;
    int32_t view_lowering;
} pp_jit_map_result_t;

// Returns whether every page of [address, address + size) is mapped, with exactly the current
// protection expected (PP_JIT_EXEC_PROTECTION or PP_JIT_WRITE_PROTECTION), and none of them both
// writable and executable. When check_maximum is true, the maximum protection must equal
// expected as well. Any thread.
bool pp_jit_map_has_protection(uint64_t address, uint64_t size, int expected, bool check_maximum);

// Returns whether any page of [address, address + size) is both writable and executable now,
// that is, whether its current protection holds both permissions (C-0012 section 3 counts
// nothing else: a maximum protection that would allow it is no violation); or whether the
// range is not mapped throughout. Any thread.
bool pp_jit_map_has_writable_executable(uint64_t address, uint64_t size);

// Makes the writable alias of a region that the debugger prepared at exec_address, and checks
// both views. Returns PP_JIT_FAILURE_NONE; PP_JIT_FAILURE_REGION_REFUSED when the region is not
// mapped readable and executable only; PP_JIT_FAILURE_MAPPING when the alias cannot be made
// with its protection, in which case no alias is left behind. lower_view says whether the
// view's maximum protection is lowered as well: the product passes true for every region but
// the image regions, the last ones, which keep the maximum that the debugger gave them, and the
// layout suite's region U passes false too. The alias's maximum is lowered either way. The
// alias lies at PP_ADDRESS_SHARED_CACHE_START or above (address_space.h); it lies lower only
// when the system finds no place from there up. Any thread.
pp_jit_failure_t pp_jit_map_alias(uint64_t exec_address, uint64_t size, bool lower_view,
                                  pp_jit_map_result_t *result);

// Unmaps a writable alias. The executable view stays: on iOS it belongs to the authorization.
void pp_jit_map_release_alias(uint64_t write_address, uint64_t size);

// Counts the pages of [address, address + size) that have been written, those that the system
// reports as in core or paged out, into *written. Returns false when the address is 0, when the
// address or the size is not a whole number of pages, and when the system does not answer. Any
// thread.
bool pp_jit_map_written_pages(uint64_t address, uint64_t size, uint64_t *written);

// Returns the system's page size in bytes: 16 KiB on every Apple silicon device.
uint64_t pp_jit_page_size(void);

#endif // PANEPORT_HOST_JIT_MAP_H
