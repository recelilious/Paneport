// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The address space that the host shares with the Wine session (docs/design/runtime-ios.md
// section 6). The session's Windows code lives in the host's own process, whose map may end at
// 63 GiB on iOS, so the Wine fork reserves a bounded window of addresses instead of every free
// range. One range cannot wait for the session: an EXE without relocations loads only at its
// preferred base, 0x140000000 for an x86-64 program, and whatever the app maps there first
// keeps such a program from starting. pp_init therefore reserves that range before anything
// else that it does, with inaccessible memory, and the session hands it to the fork.
//
// Test builds also walk the address map, for the harness's checks and the device's evidence:
// how much is free below a limit, and which executable pages lie outside the JIT code pool and
// outside the images that the system's loader mapped.

#ifndef PANEPORT_HOST_ADDRESS_SPACE_H
#define PANEPORT_HOST_ADDRESS_SPACE_H

#include <stdbool.h>
#include <stdint.h>

// The preferred base of an x86-64 EXE, where the reserved range starts.
#define PP_ADDRESS_EXE_BASE UINT64_C(0x140000000)

// The largest size of the reserved range, 320 MiB, and the smallest that is still worth
// reserving, 64 MiB. The range ends at 0x154000000 at the latest. From there to the system's
// shared cache of libraries, which starts at 0x180000000, lie the app's stacks, whose place
// changes with each launch, and wherever they lie, four regions of the JIT pool fit around them
// (docs/design/jit.md section 6).
#define PP_ADDRESS_EXE_SIZE (UINT64_C(320) * 1024U * 1024U)
#define PP_ADDRESS_EXE_MIN_SIZE (UINT64_C(64) * 1024U * 1024U)

// Where the system's shared cache of libraries starts, and with it the end of the low part of
// the address space, in which the reserved range, the app's own memory and the JIT regions that
// the debugger allocates lie. The JIT provider asks for its writable aliases from here up, so
// that they leave the low part to those regions (docs/design/jit.md section 6).
#define PP_ADDRESS_SHARED_CACHE_START UINT64_C(0x180000000)

// Reserves the range at PP_ADDRESS_EXE_BASE with inaccessible memory: PP_ADDRESS_EXE_SIZE when
// that much is free there, else as much as is free in steps of PP_ADDRESS_EXE_MIN_SIZE, and
// nothing when less than one step is. Once per process: a later call does nothing, and the range
// stays until the process ends, because the session's runtime keeps it. Any thread; pp_init
// calls it first.
void pp_address_space_reserve_early(void);

// Returns whether pp_address_space_reserve_early reserved a range, and its base and size.
// Any thread.
bool pp_address_space_reservation(uint64_t *address, uint64_t *size);

#ifdef PANEPORT_TEST_BUILD
// Test builds only: sets where the session is told that the address space ends, and how many
// bytes of addresses it may reserve, instead of 0 and 0, with which the fork reads the limit
// from the system and takes its default budget. The harness sets them for its small address
// map. Any thread, before pp_session_start.
void pp_address_space_set_session_limits(uint64_t limit, uint64_t budget);

// Test builds only: reads what pp_address_space_set_session_limits set.
void pp_address_space_session_limits(uint64_t *limit, uint64_t *budget);

// How many runs of "other" executable pages a walk keeps (more are counted, not kept).
#define PP_ADDRESS_OTHER_RUNS 16U

// What a walk of the address map found.
typedef struct pp_address_map_t {
    // Where the system says that the task's map ends, or 0 when it does not say.
    uint64_t max_address;
    // The end of the highest mapped region.
    uint64_t highest_end;
    // How many regions the walk saw.
    uint64_t regions;
    // The free addresses from 4 GiB up to the walk's limit, and the largest free range there.
    uint64_t free_below_limit;
    uint64_t largest_free_below_limit;
    // The host pages that are executable: all of them, those in an execute view of the JIT
    // code pool, those in an image that the system's loader mapped, those in memory that the
    // system shares between processes (its cache of libraries and the kernel's shared pages),
    // and the rest, which must be none while a session runs with a pool.
    uint64_t exec_pages;
    uint64_t exec_pages_pool;
    uint64_t exec_pages_images;
    uint64_t exec_pages_shared;
    uint64_t exec_pages_other;
    // The first region that holds such other pages, and its size; 0 without one.
    uint64_t first_other_address;
    uint64_t first_other_size;
    // The host pages whose current protection is writable and executable at once, wherever they
    // lie (none may), and the first region that holds such pages; 0 without one. The maximum
    // protection is no part of that rule (C-0012 section 3).
    uint64_t wx_pages;
    uint64_t first_wx_address;
    uint64_t first_wx_size;
    // The executable pages of the pool's execute views whose maximum protection still allows
    // writing, a measure and no failure by itself. The pool lowers the maximum of the views of
    // its regions of generated code and keeps that of the image regions' views, which the fork
    // lowers page by page as an image takes them. The second count is
    // the part of the first that lies in a view that keeps the debugger's maximum: the pages that
    // no image has taken, and those whose maximum the system refused to lower. The difference of
    // the two counts belongs to the views that lost their maximum, so it must be 0.
    uint64_t pool_max_writable_pages;
    uint64_t pool_kept_max_writable_pages;
    // The pages of a view that keeps the debugger's maximum that are not executable now and
    // whose maximum allows it. Layout D2 makes the data pages of an image read-write in place and
    // lowers their maximum, so that they never run code again: a page counted here is one
    // whose maximum the system refused to lower, and none may be left.
    uint64_t pool_kept_data_max_exec_pages;
    // Every run of executable pages that no pool view, image or shared mapping explains, the
    // first PP_ADDRESS_OTHER_RUNS of them, in address order: the evidence of what the "other"
    // count holds. other_runs is how many are stored. The first one is also first_other_address.
    uint32_t other_runs;
    struct {
        uint64_t start;
        uint64_t size;
        int32_t protection;
        int32_t max_protection;
        uint32_t user_tag; // The VM_MEMORY_ tag of the region, which names who mapped it.
    } other[PP_ADDRESS_OTHER_RUNS];
} pp_address_map_t;

// Adds one region to the counts of a map: its executable pages by where they lie, its pages
// that are writable and executable, its executable pages in the pool's execute views whose
// maximum protection allows writing, and its pages in a view that keeps the debugger's maximum
// that are not executable but could be. pool is how many bytes of the region lie in an execute
// view of the pool and kept how many of those lie in a view that keeps the debugger's maximum,
// an image region's; protection and max_protection are the Mach bits. The walk calls it for
// every region; the tests call it with regions that no system would map.
void pp_address_map_add_region(pp_address_map_t *map, uint64_t start, uint64_t size, bool shared,
                               int protection, int max_protection, uint64_t pool, uint64_t kept,
                               uint64_t page_size);

// The same with the region's user tag, which the walk reads from the submap info; the run of
// "other" pages that the region leaves is kept with it.
void pp_address_map_add_tagged_region(pp_address_map_t *map, uint64_t start, uint64_t size,
                                      bool shared, int protection, int max_protection,
                                      uint64_t pool, uint64_t kept, uint64_t page_size,
                                      uint32_t user_tag);

// Test builds only: walks every region of the task. limit is where the count of free addresses
// ends, or 0 for the map's end. With log_regions it also logs the map through the host's log,
// one line for each run of regions with the same protection, for the device's evidence
// record. Returns false when the system refuses the walk. Any thread; the map changes while
// other threads run, so the caller walks when the session is quiet.
bool pp_address_map_walk(uint64_t limit, bool log_regions, pp_address_map_t *map);
#endif

#endif // PANEPORT_HOST_ADDRESS_SPACE_H
