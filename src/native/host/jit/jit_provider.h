// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The JIT provider: the exports of paneport/jit.h, and what the rest of the host needs from the
// pool. It drives the state machine (jit_machine.h) with the readings and the commands of a
// backend (jit_platform.h) on two threads of its own: the supervisor, "paneport.jit", which
// reads the flags while the host waits for the broker and its detach, applies the timeouts and
// runs the probe; and the request, "paneport.jit-pool", which sends the commands, maps each
// region and registers it with the signal dispatcher. docs/design/jit.md describes it.

#ifndef PANEPORT_HOST_JIT_PROVIDER_H
#define PANEPORT_HOST_JIT_PROVIDER_H

#include <stdbool.h>
#include <stdint.h>

#include "jit/jit_map.h"
#include "jit/jit_platform.h"
#include "paneport/jit.h"

// Stops the supervisor and waits for it. pp_shutdown calls it before the event thread stops,
// so that the provider's last events still arrive. The request thread may be inside a command
// that never returns, so nobody waits for it. From this call on, no command passes its check
// and no region that a command returns is kept. A command that passed its check just before
// the call may still go out, to the debugger that the check found attached, and its region's
// alias is then given back.
void pp_jit_provider_stop(void);

// Returns whether the state is ready: the precondition of pp_session_start (C-0005 section 2).
// Any thread.
bool pp_jit_is_ready(void);

// Copies the pool's regions, the registry that the Wine bridge hands to the translator
// (C-0005 section 3): up to capacity of them into regions, and their number into *count. Any
// thread, in any state; in the ready state the list no longer changes.
void pp_jit_pool_copy(pp_jit_pool_region_t *regions, uint32_t capacity, uint32_t *count);

#ifdef PANEPORT_TEST_BUILD
// Test builds only: makes the provider use replacement, which must outlive the process, instead
// of the backend of the build. Call it before the first call of the JIT group.
void pp_jit_provider_use_platform(const pp_jit_platform_t *replacement);

// Test builds only: wakes the supervisor at once, as a test that moved its clock needs.
void pp_jit_provider_wake(void);

// Test builds only: makes the request thread call callback, with context and the region's
// index, each time it has kept a region and before it asks whether the next command may go
// out, so that a test can stop it between two commands; NULL ends it.
void pp_jit_provider_on_region_kept(void (*callback)(void *context, uint32_t index), void *context);

// Test builds only: makes pp_jit_get_state report a copy of status, whose struct_size must be
// sizeof(pp_jit_status_t), instead of the provider's own status; NULL ends it. The state of
// the provider does not change. pp_test_jit_plant_status uses it.
void pp_jit_provider_plant_status(const pp_jit_status_t *status);

// The layout plans of the device test flavor (docs/design/jit.md section 6): which pool the
// request builds. The plan is chosen before the pool is requested and stays for the launch.
// PP_JIT_PLAN_PRODUCT is the product's pool, whose last region, the image region of layout D2,
// keeps its view's maximum protection as the debugger gave it, and whose other regions lose it.
// PP_JIT_PLAN_IMAGES2 is the same pool with two image regions, the last two, for the harness's
// cases whose images add up to more than one region holds; a pool of two regions keeps one, since
// a region of generated code must remain. PP_JIT_PLAN_SUITE is the standard pool in which the
// region before the last one, U, keeps it instead and the last one, L, is lowered like a region
// of generated code, so that the layout suite can ask what a vm_protect does to each.
// PP_JIT_PLAN_SMALL is 3 regions of 128 MiB, 32 of 1 MiB and 8 of 64 KiB, in that order, for the
// question of how many regions the system takes; it keeps no view's maximum, since no region of
// it could hold an image. The product's plans are the first and the last of those; a session
// refuses to start under the other two, which are diagnostic (pp_jit_plan_is_diagnostic).
#define PP_JIT_PLAN_PRODUCT 0U
#define PP_JIT_PLAN_SUITE 1U
#define PP_JIT_PLAN_SMALL 2U
#define PP_JIT_PLAN_IMAGES2 3U

// The regions of PP_JIT_PLAN_SMALL, and the size of the pool that they add up to (416.5 MiB,
// rounded up).
#define PP_JIT_SMALL_LARGE_REGIONS 3U
#define PP_JIT_SMALL_MEDIUM_REGIONS 32U
#define PP_JIT_SMALL_TINY_REGIONS 8U
#define PP_JIT_SMALL_REGIONS 43U
#define PP_JIT_SMALL_POOL_MIB 417U

// The size of the tail that a diagnostic plan maps right after each region: 1 MiB.
#define PP_JIT_TAIL_BYTES PP_JIT_MIB

// What E1 found at enable time (the debugger is still attached, so it only maps).
#define PP_JIT_E1_NOT_RUN 0U
#define PP_JIT_E1_PASSED 1U
#define PP_JIT_E1_REFUSED 2U

// What the request thread saw about one region at enable time.
typedef struct pp_jit_region_diagnostics_t {
    uint64_t exec_address;
    uint64_t size;
    bool predicted;        // vm_allocate(ANYWHERE) just before the command returned this address.
    uint32_t command_ms;   // How long command 1 took.
    int32_t remap_current; // What vm_remap returned for the alias.
    int32_t remap_maximum;
    uint32_t entries_before; // vm_region_64 entries over the view before any lowering.
    int32_t alias_lowering;  // The kern_return_t of the alias's maximum-lowering vm_protect.
    int32_t view_lowering;   // The same for the view; -1 when it was not lowered.
    uint64_t tail_address;   // The 1 MiB mapped after the region, or 0.
    int32_t tail_result;     // The kern_return_t of that vm_map.
    bool view_kept;          // The view kept the debugger's maximum: U, or an image region.
} pp_jit_region_diagnostics_t;

// Everything that a diagnostic plan recorded.
typedef struct pp_jit_diagnostics_t {
    uint32_t plan;
    uint32_t count; // Regions kept.
    pp_jit_region_diagnostics_t regions[PP_JIT_REGISTRY_REGIONS];
    uint32_t e1_outcome;    // PP_JIT_E1_NOT_RUN and the others.
    uint32_t e1_step;       // The step that was refused, 1 or 2; 0 otherwise.
    int32_t e1_errno;       // Its errno.
    uint64_t e1_exec_start; // The range that E1 replaced, in the view and in the alias, or 0.
    uint64_t e1_write_start;
    uint64_t e1_size;
} pp_jit_diagnostics_t;

// Test builds only: chooses the plan, which must be one of the four above. Returns false for
// another plan, and once a pool was requested. Any thread.
bool pp_jit_provider_set_plan(uint32_t plan);

// Test builds only: whether a plan lays the pool out for the layout suite, which maps a tail
// after each region, predicts the addresses of the commands and replaces pages of the pool, and
// under which no session starts: the suite's plan and the small plan. The product's plans, and
// the one that keeps two image regions, are not diagnostic. Any thread.
bool pp_jit_plan_is_diagnostic(uint32_t plan);

// Test builds only: returns the plan; PP_JIT_PLAN_PRODUCT until one is set. Any thread.
uint32_t pp_jit_provider_plan(void);

// Test builds only: copies what the request thread recorded under a diagnostic plan. Any thread.
void pp_jit_provider_diagnostics(pp_jit_diagnostics_t *out);
#endif

#endif // PANEPORT_HOST_JIT_PROVIDER_H
