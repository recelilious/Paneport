// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The JIT group of paneport/jit.h and the provider behind it (jit_provider.h).

#include "jit/jit_provider.h"

#include <pthread.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <time.h>

#include "error.h"
#include "event_thread.h"
#include "host_state.h"
#include "jit/jit_machine.h"
#include "jit/jit_map.h"
#include "jit/jit_platform.h"
#include "jit/jit_probe.h"
#include "log.h"
#include "paneport/host.h"
#include "paneport/jit.h"
#include "paneport/memory.h"
#include "platform.h"
#include "signals/signals.h"

#ifdef PANEPORT_TEST_BUILD
#include <errno.h>
#include <mach/mach.h>
#include <mach/vm_map.h>
#include <sys/mman.h>
#endif

// The provider: a process-wide singleton (C-0010 section 3). The mutex guards all of it. The
// supervisor sleeps on wake between two readings. The commands and the probe run without the
// mutex, so that pp_jit_get_state() answers while they take seconds.
static struct {
    pthread_mutex_t mutex;
    pthread_cond_t wake;
    const pp_jit_platform_t *platform;
    bool machine_started;
    pp_jit_machine_t machine;
    bool supervisor_started; // Created and not yet joined.
    bool stopping;
    bool woken;
    pthread_t supervisor;
    bool probe_started;
    pp_jit_pool_region_t regions[PP_JIT_REGISTRY_REGIONS];
    uint32_t region_count;
#ifdef PANEPORT_TEST_BUILD
    void (*region_kept)(void *context, uint32_t index); // pp_jit_provider_on_region_kept().
    void *region_kept_context;
    bool status_planted; // pp_jit_provider_plant_status().
    pp_jit_status_t planted_status;
    uint32_t plan;       // pp_jit_provider_set_plan(): one of PP_JIT_PLAN_.
    bool pool_requested; // A pool request went past the state check; the plan stays.
    bool e1_touched;     // E1's first step replaced the pages of the view and the alias.
    pp_jit_diagnostics_t diagnostics;
#endif
} s_jit = {
    .mutex = PTHREAD_MUTEX_INITIALIZER,
    .wake = PTHREAD_COND_INITIALIZER,
};

// The helpers below run with the mutex held.

static const pp_jit_platform_t *platform(void) {
    if (s_jit.platform == NULL) {
        s_jit.platform = pp_jit_default_platform();
    }
    return s_jit.platform;
}

static uint64_t now(void) { return platform()->now_ms(platform()->context); }

static pp_jit_machine_t *machine(void) {
    if (!s_jit.machine_started) {
        pp_jit_machine_init(&s_jit.machine, now());
        s_jit.machine_started = true;
    }
    return &s_jit.machine;
}

// Reports a change of the state since before: a log line, and the event of C-0005 section 2.
static void report(pp_jit_state_t before) {
    const pp_jit_machine_t *state = &s_jit.machine;
    if (state->state == before) {
        return;
    }
    if (state->state == PP_JIT_STATE_FAILED) {
        (void)pp_log(PP_LOG_ERROR,
                     "JIT: %s -> failed. %s Relaunch the app to enable JIT again. If that does not "
                     "help, close LocalDevVPN, StikDebug and the app, wait a moment and redo the "
                     "setup from the start.",
                     pp_jit_state_name(before), pp_jit_failure_text(state->failure));
    } else {
        (void)pp_log(PP_LOG_INFO, "JIT: %s -> %s, after %llu ms in %s in all.",
                     pp_jit_state_name(before), pp_jit_state_name(state->state),
                     (unsigned long long)state->durations_ms[before], pp_jit_state_name(before));
    }
    const pp_event_t event = {
        .struct_size = (uint32_t)sizeof(pp_event_t),
        .kind = PP_EVENT_JIT_STATE_CHANGED,
        .code = state->state,
        .handle = 0U,
        .address = 0U,
    };
    // A full queue counts the loss and logs it once (native-host.md section 5).
    (void)pp_event_thread_post_event(&event);
}

static void fail(pp_jit_failure_t failure) {
    const pp_jit_state_t before = machine()->state;
    pp_jit_machine_fail(machine(), failure, now());
    report(before);
}

// Reads the flags and applies them and the timeouts, reporting each change.
static void step(void) {
    pp_jit_machine_t *state = machine();
    const pp_jit_platform_t *backend = platform();
    pp_jit_flags_t flags = {.debugged_since_launch = false, .attached_now = false};
    if (!backend->read_flags(backend->context, &flags)) {
        fail(PP_JIT_FAILURE_SYSTEM);
        return;
    }
    const pp_jit_state_t before = state->state;
    pp_jit_machine_apply_flags(state, flags, now());
    report(before);
    const pp_jit_state_t after = state->state;
    pp_jit_machine_tick(state, now());
    report(after);
}

static void wake_supervisor(void) {
    s_jit.woken = true;
    (void)pthread_cond_signal(&s_jit.wake);
}

// Returns whether [address, address + size) keeps the protection of a view, leaving out
// [skip, skip + skip_size) when skip is not 0: the pages that E1 of the layout suite replaced
// (its first step made them readable and writable) are not the pool's any more.
static bool view_holds(uint64_t address, uint64_t size, int protection, uint64_t skip,
                       uint64_t skip_size) {
    if (skip == 0U || skip < address || skip - address >= size) {
        return pp_jit_map_has_protection(address, size, protection, false);
    }
    bool holds = true;
    if (skip > address && !pp_jit_map_has_protection(address, skip - address, protection, false)) {
        holds = false;
    }
    const uint64_t skip_end = skip + skip_size;
    const uint64_t end = address + size;
    if (skip_end < end && !pp_jit_map_has_protection(skip_end, end - skip_end, protection, false)) {
        holds = false;
    }
    return holds;
}

// Runs the probe of C-0006 section 3 step 6 over the registry, without the mutex.
static void verify(void) {
    s_jit.probe_started = true;
    pp_jit_pool_region_t regions[PP_JIT_REGISTRY_REGIONS];
    memcpy(regions, s_jit.regions, sizeof regions);
    const uint32_t count = s_jit.region_count;
    uint64_t skip_exec = 0U;
    uint64_t skip_write = 0U;
    uint64_t skip_size = 0U;
#ifdef PANEPORT_TEST_BUILD
    if (s_jit.e1_touched) {
        skip_exec = s_jit.diagnostics.e1_exec_start;
        skip_write = s_jit.diagnostics.e1_write_start;
        skip_size = s_jit.diagnostics.e1_size;
    }
#endif
    (void)pthread_mutex_unlock(&s_jit.mutex);

    pp_jit_probe_result_t result;
    pp_jit_probe_run(regions, count, &result);
    // A last look: no view may have become writable and executable meanwhile.
    bool protections_hold = true;
    for (uint32_t index = 0U; index < count; index++) {
        if (!view_holds(regions[index].exec_address, regions[index].size, PP_JIT_EXEC_PROTECTION,
                        skip_exec, skip_size) ||
            !view_holds(regions[index].write_address, regions[index].size, PP_JIT_WRITE_PROTECTION,
                        skip_write, skip_size)) {
            protections_hold = false;
        }
    }

    (void)pthread_mutex_lock(&s_jit.mutex);
    if (!result.passed && result.signal != 0) {
        (void)pp_log(PP_LOG_ERROR,
                     "JIT: the probed page at offset %llu of region %u faulted with signal %d.",
                     (unsigned long long)result.offset, result.region, result.signal);
    } else if (!result.passed) {
        (void)pp_log(PP_LOG_ERROR,
                     "JIT: the probed page at offset %llu of region %u returned %llu, not its "
                     "own value.",
                     (unsigned long long)result.offset, result.region,
                     (unsigned long long)result.returned);
    } else if (!protections_hold) {
        (void)pp_log(PP_LOG_ERROR, "JIT: a view of the pool changed its protection.");
    } else {
        (void)pp_log(PP_LOG_INFO, "JIT: the probe passed on %u pages of %u regions.", result.pages,
                     count);
    }
    bool passed = false;
    if (result.passed && protections_hold) {
        passed = true;
    }
    const pp_jit_state_t before = machine()->state;
    pp_jit_machine_verified(machine(), passed, now());
    report(before);
}

static void *supervisor_main(void *argument) {
    (void)argument;
    pp_platform_name_thread("paneport.jit");
    (void)pthread_mutex_lock(&s_jit.mutex);
    while (!s_jit.stopping) {
        if (!s_jit.woken) {
            const uint32_t pause_ms = platform()->poll_ms;
            const struct timespec pause = {
                .tv_sec = (time_t)(pause_ms / 1000U),
                .tv_nsec = (long)(pause_ms % 1000U) * 1000000L,
            };
            (void)pthread_cond_timedwait_relative_np(&s_jit.wake, &s_jit.mutex, &pause);
        }
        s_jit.woken = false;
        if (s_jit.stopping) {
            break;
        }
        step();
        if (machine()->state == PP_JIT_STATE_VERIFYING && !s_jit.probe_started) {
            verify();
        }
        if (machine()->state == PP_JIT_STATE_READY || machine()->state == PP_JIT_STATE_FAILED) {
            break;
        }
    }
    (void)pthread_mutex_unlock(&s_jit.mutex);
    return NULL;
}

static bool start_supervisor(void) {
    if (s_jit.supervisor_started) {
        return true;
    }
    s_jit.stopping = false;
    if (pthread_create(&s_jit.supervisor, NULL, supervisor_main, NULL) != 0) {
        return false;
    }
    s_jit.supervisor_started = true;
    return true;
}

// The request thread's helpers lock the mutex themselves.

// Reads the flags, and returns whether a command may go out now: pp_shutdown has not begun, the
// state is requesting and a debugger is attached now (C-0006 section 3). For command 0 it also
// starts the detach timeout.
static bool command_allowed(bool detach) {
    (void)pthread_mutex_lock(&s_jit.mutex);
    bool allowed = false;
    if (!s_jit.stopping) {
        step();
        if (machine()->state == PP_JIT_STATE_REQUESTING && machine()->flags.attached_now) {
            allowed = true;
            if (detach) {
                pp_jit_machine_detach_sent(machine(), now());
            }
        }
    }
    (void)pthread_mutex_unlock(&s_jit.mutex);
    return allowed;
}

// What the request thread knows about a region before it is kept: whether its view's maximum
// protection is lowered (for every region but the image regions, and under the layout suite's
// plan but region U), how long its command took, how many of its pages have been written since,
// where the system says so, and, under a diagnostic plan, the predicted address.
typedef struct region_notes_t {
    uint32_t index;
    uint32_t plan; // PP_JIT_PLAN_PRODUCT in a build that ships.
    bool lower_view;
    uint64_t predicted_address;
    uint32_t command_ms;
    bool pages_counted;
    uint64_t written_pages;
} region_notes_t;

// The regions whose views keep the maximum protection that the debugger gave them: count of them
// from the region first.
typedef struct kept_views_t {
    uint32_t first;
    uint32_t count;
} kept_views_t;

// The image regions (layout D2) are the last wanted regions of a pool of two or more, and always
// leave one region of generated code: the fork loads the images of the native machine there, and
// makes the pages of their data writable in place, which the system allows only in a view that
// kept the maximum protection that the debugger gave it (docs/design/runtime-ios.md section 5.4).
// The view of every other region loses that maximum. The fork learns the number of image regions
// from those views. A pool of one region has none, since its only region serves generated code,
// and the fork refuses images then; the product always has at least two (PP_JIT_POOL_MIN_MIB).
// The product wants one; a test plan may want two.
static kept_views_t image_regions(uint32_t planned, uint32_t wanted) {
    kept_views_t kept = {0U, 0U};
    if (planned >= 2U) {
        kept.count = wanted < planned ? wanted : planned - 1U;
        kept.first = planned - kept.count;
    }
    return kept;
}

// Whether the view of a region loses the maximum protection that the debugger gave it.
static bool view_is_lowered(const kept_views_t *kept, uint32_t index) {
    bool lowered = true;
    if (index >= kept->first && index - kept->first < kept->count) {
        lowered = false;
    }
    return lowered;
}

#ifdef PANEPORT_TEST_BUILD
static uint32_t current_plan(void) {
    (void)pthread_mutex_lock(&s_jit.mutex);
    const uint32_t plan = s_jit.plan;
    (void)pthread_mutex_unlock(&s_jit.mutex);
    return plan;
}
#else
static uint32_t current_plan(void) { return 0U; }
static uint64_t diagnostic_prediction(uint32_t plan, uint64_t length) {
    (void)plan;
    (void)length;
    return 0U;
}
static kept_views_t kept_views(uint32_t plan, uint32_t planned) {
    (void)plan;
    return image_regions(planned, 1U);
}
#endif

#ifdef PANEPORT_TEST_BUILD
// The address that the system would give an anonymous mapping of length bytes now: the
// diagnostic plans ask whether command 1 returns that one. Returns 0 when it cannot say.
static uint64_t predict_address(uint64_t length) {
    vm_address_t address = 0U;
    if (vm_allocate(mach_task_self(), &address, (vm_size_t)length, VM_FLAGS_ANYWHERE) !=
        KERN_SUCCESS) {
        return 0U;
    }
    (void)vm_deallocate(mach_task_self(), address, (vm_size_t)length);
    return (uint64_t)address;
}

bool pp_jit_plan_is_diagnostic(uint32_t plan) {
    bool diagnostic = false;
    if (plan == PP_JIT_PLAN_SUITE || plan == PP_JIT_PLAN_SMALL) {
        diagnostic = true;
    }
    return diagnostic;
}

static uint64_t diagnostic_prediction(uint32_t plan, uint64_t length) {
    if (pp_jit_plan_is_diagnostic(plan)) {
        return predict_address(length);
    }
    return 0U;
}

// The regions whose views keep the debugger's maximum: the image regions of layout D2, one under
// the product's plan and two under PP_JIT_PLAN_IMAGES2, and under the suite plan region U
// instead, so that the last region L stays lowered, as a region of generated code is, for the
// suite to compare the two. The small plan keeps none: its regions are too small for an image,
// and it only measures what a pool of many regions costs.
static kept_views_t kept_views(uint32_t plan, uint32_t planned) {
    if (plan == PP_JIT_PLAN_SUITE && planned >= 2U) {
        const kept_views_t u = {planned - 2U, 1U};
        return u;
    }
    if (plan == PP_JIT_PLAN_SMALL) {
        const kept_views_t none = {0U, 0U};
        return none;
    }
    return image_regions(planned, plan == PP_JIT_PLAN_IMAGES2 ? 2U : 1U);
}

// Maps the tail of PP_JIT_TAIL_BYTES that follows a region, readable and writable, so that the
// layout suite can ask what an access at the region's very end meets. The tail stays for the
// launch. Returns the kern_return_t, and the tail's address or 0 in *mapped.
static int32_t map_tail(uint64_t address, uint64_t *mapped) {
    vm_address_t tail = (vm_address_t)address;
    const kern_return_t result =
        vm_map(mach_task_self(), &tail, (vm_size_t)PP_JIT_TAIL_BYTES, 0U, VM_FLAGS_FIXED,
               MEMORY_OBJECT_NULL, 0U, FALSE, VM_PROT_READ | VM_PROT_WRITE,
               VM_PROT_READ | VM_PROT_WRITE, VM_INHERIT_DEFAULT);
    *mapped = result == KERN_SUCCESS ? address : 0U;
    return (int32_t)result;
}

static void fill_diagnostics(pp_jit_region_diagnostics_t *diagnostics, uint64_t exec_address,
                             uint64_t length, const region_notes_t *notes,
                             const pp_jit_map_result_t *mapped) {
    diagnostics->exec_address = exec_address;
    diagnostics->size = length;
    diagnostics->predicted = notes->predicted_address == exec_address;
    diagnostics->command_ms = notes->command_ms;
    diagnostics->remap_current = mapped->remap_current;
    diagnostics->remap_maximum = mapped->remap_maximum;
    diagnostics->entries_before = mapped->entries_before;
    diagnostics->alias_lowering = mapped->alias_lowering;
    diagnostics->view_lowering = mapped->view_lowering;
    diagnostics->view_kept = false;
    if (!notes->lower_view) {
        diagnostics->view_kept = true;
    }
}

// Keeps what the diagnostic plans record of a region as it joins the registry, at the same
// index. Called under the mutex.
static void note_diagnostics(const region_notes_t *notes, uint64_t exec_address, uint64_t length,
                             const pp_jit_map_result_t *mapped, uint64_t tail_address,
                             int32_t tail_result) {
    if (!pp_jit_plan_is_diagnostic(notes->plan)) {
        return;
    }
    pp_jit_region_diagnostics_t *diagnostics = &s_jit.diagnostics.regions[s_jit.region_count];
    fill_diagnostics(diagnostics, exec_address, length, notes, mapped);
    diagnostics->tail_address = tail_address;
    diagnostics->tail_result = tail_result;
    s_jit.diagnostics.count = s_jit.region_count + 1U;
}
#endif

// Says that a region keeps its view's maximum protection, and for whom. Called under the mutex.
static void log_kept_maximum(const region_notes_t *notes) {
#ifdef PANEPORT_TEST_BUILD
    if (pp_jit_plan_is_diagnostic(notes->plan)) {
        // Region U of the layout suite's plan, which holds no images.
        (void)pp_log(PP_LOG_INFO, "JIT: region %u keeps its view's maximum protection.",
                     notes->index);
        return;
    }
#endif
    // An image region, whose pages the fork lowers one by one as images use them.
    (void)pp_log(PP_LOG_INFO, "JIT: region %u keeps its view's maximum for the images (layout D2).",
                 notes->index);
}

// The registry holds every region that a plan asks for: the product's plan at most
// PP_JIT_MAX_REGIONS, from a pool of at most PP_JIT_POOL_MAX_MIB, and the small plan of the test
// builds PP_JIT_SMALL_REGIONS.
_Static_assert(PP_JIT_MAX_REGIONS <= PP_JIT_REGISTRY_REGIONS,
               "The registry is smaller than the largest pool.");
#ifdef PANEPORT_TEST_BUILD
_Static_assert(PP_JIT_SMALL_LARGE_REGIONS + PP_JIT_SMALL_MEDIUM_REGIONS +
                       PP_JIT_SMALL_TINY_REGIONS ==
                   PP_JIT_SMALL_REGIONS,
               "The small plan's regions do not add up.");
_Static_assert(PP_JIT_SMALL_REGIONS <= PP_JIT_REGISTRY_REGIONS,
               "The registry is smaller than the small plan.");
#endif

// The failure that a region meets as it joins the registry: its own, or PP_JIT_FAILURE_SYSTEM
// when the registry is full. The machine takes no region once regions_planned are mapped, and
// no plan asks for more than the registry holds (the assertions above), so a full registry
// would be a broken plan, which fails the request instead of a write past the array. Called
// under the mutex.
static pp_jit_failure_t joining_failure(pp_jit_failure_t failure) {
    if (failure == PP_JIT_FAILURE_NONE && s_jit.region_count >= PP_JIT_REGISTRY_REGIONS) {
        return PP_JIT_FAILURE_SYSTEM;
    }
    return failure;
}

// Says where a region and its alias lie, how long the command took and how many of the region's
// pages have been written, on which the setup depends on the device (docs/design/jit.md
// section 6). The caller holds the mutex.
static void log_region(const pp_jit_pool_region_t *region, const region_notes_t *notes) {
    char pages[96] = "how many of its pages are written is unknown";
    if (notes->pages_counted) {
        (void)snprintf(pages, sizeof pages, "%llu of its %llu pages are written",
                       (unsigned long long)notes->written_pages,
                       (unsigned long long)(region->size / pp_jit_page_size()));
    }
    (void)pp_log(PP_LOG_INFO,
                 "JIT: region %u lies at 0x%llx, its alias at 0x%llx; command 1 took %u ms; %s.",
                 notes->index, (unsigned long long)region->exec_address,
                 (unsigned long long)region->write_address, notes->command_ms, pages);
}

// Maps the alias of the region that command 1 returned, registers both views with the
// dispatcher, and adds the region to the registry. Returns whether the request goes on. Once
// pp_shutdown has begun, the region is not kept, as in a state that takes no more regions.
static bool keep_region(uint64_t exec_address, uint64_t length, const region_notes_t *notes) {
    pp_jit_failure_t failure = PP_JIT_FAILURE_REGION_REFUSED;
    pp_jit_map_result_t mapped;
    memset(&mapped, 0, sizeof mapped);
    pp_jit_pool_region_t region = {
        .exec_address = exec_address,
        .write_address = 0U,
        .size = length,
        .exec_range = 0U,
        .write_range = 0U,
        .view_max_kept = false,
    };
    if (!notes->lower_view) {
        region.view_max_kept = true;
    }
#ifdef PANEPORT_TEST_BUILD
    uint64_t tail_address = 0U;
    int32_t tail_result = 0;
    if (exec_address != 0U && pp_jit_plan_is_diagnostic(notes->plan)) {
        // Before the alias exists, so that the tail is the first thing next to the view.
        tail_result = map_tail(exec_address + length, &tail_address);
    }
#endif
    if (exec_address != 0U) {
        failure = pp_jit_map_alias(exec_address, length, notes->lower_view, &mapped);
    }
    if (failure == PP_JIT_FAILURE_NONE) {
        region.write_address = mapped.write_address;
        // Registered before anything can run in them (docs/design/signals.md section 12).
        if (pp_signals_add_pool_range(exec_address, length, &region.exec_range) != PP_OK ||
            pp_signals_add_pool_range(region.write_address, length, &region.write_range) != PP_OK) {
            failure = PP_JIT_FAILURE_SYSTEM;
        }
    }

    (void)pthread_mutex_lock(&s_jit.mutex);
    bool kept = false;
    if (!s_jit.stopping && machine()->state == PP_JIT_STATE_REQUESTING) {
        failure = joining_failure(failure);
        if (failure != PP_JIT_FAILURE_NONE) {
            fail(failure);
        } else {
#ifdef PANEPORT_TEST_BUILD
            note_diagnostics(notes, exec_address, length, &mapped, tail_address, tail_result);
#endif
            s_jit.regions[s_jit.region_count] = region;
            s_jit.region_count++;
            pp_jit_machine_region_mapped(machine(), now());
            kept = true;
            log_region(&region, notes);
            // Regions are numbered from 0 here and in the layout suite's lines (r0 to r3).
            if (!mapped.maxima_lowered) {
                (void)pp_log(PP_LOG_WARNING,
                             "JIT: the maximum protection of region %u could not "
                             "be lowered; its current protection holds.",
                             notes->index);
            }
            if (!notes->lower_view) {
                log_kept_maximum(notes);
            }
        }
    }
    (void)pthread_mutex_unlock(&s_jit.mutex);

    if (!kept) {
        // A region that came too late, after a timeout or pp_shutdown, or that failed: nothing
        // keeps it.
        if (region.exec_range != 0U) {
            (void)pp_signals_remove_pool_range(region.exec_range);
        }
        if (region.write_range != 0U) {
            (void)pp_signals_remove_pool_range(region.write_range);
        }
        pp_jit_map_release_alias(region.write_address, length);
    }
    return kept;
}

#ifdef PANEPORT_TEST_BUILD
static void note_region_kept(uint32_t index) {
    (void)pthread_mutex_lock(&s_jit.mutex);
    void (*const callback)(void *context, uint32_t index) = s_jit.region_kept;
    void *const context = s_jit.region_kept_context;
    (void)pthread_mutex_unlock(&s_jit.mutex);
    if (callback != NULL) {
        callback(context, index);
    }
}

// Returns the pointer for an address that a mapping call takes.
static void *pointer_of(uint64_t address) {
    return (void *)(uintptr_t)address; // NOLINT(performance-no-int-to-ptr): fixed mappings
}

// E1 of the layout suite, with the debugger still attached, so that it only maps and nothing
// runs in the pool: on four pages of the last region, 4 MiB in, the two calls that the Wine
// fork makes to place the data of an image there (virtual.c, the view then the alias): the
// view is replaced by ordinary readable and writable memory, and the alias by inaccessible
// memory. Records the outcome, the step and the errno.
static void run_e1(void) {
    (void)pthread_mutex_lock(&s_jit.mutex);
    pp_jit_pool_region_t last;
    memset(&last, 0, sizeof last);
    if (s_jit.region_count > 0U) {
        last = s_jit.regions[s_jit.region_count - 1U];
    }
    (void)pthread_mutex_unlock(&s_jit.mutex);

    const uint64_t page = pp_jit_page_size();
    const uint64_t offset = (uint64_t)4U * PP_JIT_MIB;
    const uint64_t span = (uint64_t)4U * page;
    if (last.size == 0U || last.size < offset + span + page) {
        return; // The outcome stays "not run".
    }
    uint32_t outcome = PP_JIT_E1_PASSED;
    uint32_t step = 0U;
    int32_t error = 0;
    bool touched = false;
    void *view = mmap(pointer_of(last.exec_address + offset), (size_t)span, PROT_READ | PROT_WRITE,
                      MAP_PRIVATE | MAP_ANON | MAP_FIXED, -1, 0);
    if (view == MAP_FAILED) {
        outcome = PP_JIT_E1_REFUSED;
        step = 1U;
        error = (int32_t)errno;
    } else {
        touched = true;
        void *alias = mmap(pointer_of(last.write_address + offset), (size_t)span, PROT_NONE,
                           MAP_PRIVATE | MAP_ANON | MAP_FIXED, -1, 0);
        if (alias == MAP_FAILED) {
            outcome = PP_JIT_E1_REFUSED;
            step = 2U;
            error = (int32_t)errno;
        }
    }

    (void)pthread_mutex_lock(&s_jit.mutex);
    s_jit.diagnostics.e1_outcome = outcome;
    s_jit.diagnostics.e1_step = step;
    s_jit.diagnostics.e1_errno = error;
    if (touched) {
        s_jit.e1_touched = true;
        s_jit.diagnostics.e1_exec_start = last.exec_address + offset;
        s_jit.diagnostics.e1_write_start = last.write_address + offset;
        s_jit.diagnostics.e1_size = span;
    }
    (void)pthread_mutex_unlock(&s_jit.mutex);
}
#else
static void note_region_kept(uint32_t index) { (void)index; }
#endif

// The size of a region of the request. Under the small plan the sizes are the plan's own.
static uint64_t region_bytes(uint32_t plan, uint32_t pool_mib, uint32_t index) {
#ifdef PANEPORT_TEST_BUILD
    if (plan == PP_JIT_PLAN_SMALL) {
        if (index < PP_JIT_SMALL_LARGE_REGIONS) {
            return (uint64_t)PP_JIT_REGION_MIB * PP_JIT_MIB;
        }
        if (index < PP_JIT_SMALL_LARGE_REGIONS + PP_JIT_SMALL_MEDIUM_REGIONS) {
            return PP_JIT_MIB;
        }
        return (uint64_t)64U * 1024U;
    }
#endif
    (void)plan;
    return pp_jit_region_bytes(pool_mib, index);
}

static void *request_main(void *argument) {
    (void)argument;
    pp_platform_name_thread("paneport.jit-pool");
    (void)pthread_mutex_lock(&s_jit.mutex);
    const pp_jit_platform_t *backend = platform();
    const uint32_t planned = machine()->regions_planned;
    const uint32_t pool_mib = machine()->pool_mib;
    (void)pthread_mutex_unlock(&s_jit.mutex);
    const uint32_t plan = current_plan();
    const kept_views_t kept = kept_views(plan, planned);

    // C-0006 section 3 step 3: command 1 with a NULL address for each region.
    for (uint32_t index = 0U; index < planned; index++) {
        if (!command_allowed(false)) {
            return NULL;
        }
        const uint64_t length = region_bytes(plan, pool_mib, index);
        region_notes_t notes = {
            .index = index,
            .plan = plan,
            .lower_view = view_is_lowered(&kept, index),
            .predicted_address = diagnostic_prediction(plan, length),
            .command_ms = 0U,
            .pages_counted = false,
            .written_pages = 0U,
        };
        const uint64_t started_ms = backend->now_ms(backend->context);
        const uint64_t exec_address = backend->prepare_region(backend->context, length);
        const uint64_t finished_ms = backend->now_ms(backend->context);
        notes.command_ms = (uint32_t)(finished_ms > started_ms ? finished_ms - started_ms : 0U);
        notes.pages_counted = pp_jit_map_written_pages(exec_address, length, &notes.written_pages);
        if (!keep_region(exec_address, length, &notes)) {
            return NULL;
        }
        note_region_kept(index);
    }
#ifdef PANEPORT_TEST_BUILD
    if (plan == PP_JIT_PLAN_SUITE) {
        run_e1();
    }
#endif

    // Step 5: command 0, then the wait for the detach.
    if (!command_allowed(true)) {
        return NULL;
    }
    backend->detach(backend->context);
    (void)pthread_mutex_lock(&s_jit.mutex);
    const pp_jit_state_t before = machine()->state;
    pp_jit_machine_detach_returned(machine(), now());
    report(before);
    wake_supervisor();
    (void)pthread_mutex_unlock(&s_jit.mutex);
    return NULL;
}

static bool start_request(void) {
    pthread_attr_t attributes;
    if (pthread_attr_init(&attributes) != 0) {
        return false;
    }
    // Nobody waits for it: a command may never return (jit_provider.h).
    bool started = pthread_attr_setdetachstate(&attributes, PTHREAD_CREATE_DETACHED) == 0;
    pthread_t thread;
    if (started) {
        started = pthread_create(&thread, &attributes, request_main, NULL) == 0;
    }
    (void)pthread_attr_destroy(&attributes);
    return started;
}

// Copies the members of full that lie entirely inside status->struct_size; struct_size stays.
static void copy_status(const pp_jit_status_t *full, pp_jit_status_t *status) {
#define PP_JIT_MEMBER_END(member) (offsetof(pp_jit_status_t, member) + sizeof full->member)
    const size_t ends[] = {
        PP_JIT_MEMBER_END(state),
        PP_JIT_MEMBER_END(failure),
        PP_JIT_MEMBER_END(debugged_since_launch),
        PP_JIT_MEMBER_END(attached_now),
        PP_JIT_MEMBER_END(enabler_opened),
        PP_JIT_MEMBER_END(foreign_debugger),
        PP_JIT_MEMBER_END(requested_mib),
        PP_JIT_MEMBER_END(pool_mib),
        PP_JIT_MEMBER_END(regions_planned),
        PP_JIT_MEMBER_END(regions_mapped),
        PP_JIT_MEMBER_END(in_state_ms),
        PP_JIT_MEMBER_END(debugger_attached_ms),
        PP_JIT_MEMBER_END(requesting_ms),
        PP_JIT_MEMBER_END(waiting_detach_ms),
        PP_JIT_MEMBER_END(verifying_ms),
        PP_JIT_MEMBER_END(authorization_ms),
    };
#undef PP_JIT_MEMBER_END
    // The members follow each other without padding, so the bytes up to the last whole member
    // are exactly the whole members.
    size_t end = sizeof(uint32_t);
    for (size_t index = 0U; index < sizeof ends / sizeof ends[0]; index++) {
        if (ends[index] <= status->struct_size) {
            end = ends[index];
        }
    }
    const unsigned char *from = (const unsigned char *)full;
    unsigned char *to = (unsigned char *)status;
    memcpy(to + sizeof(uint32_t), from + sizeof(uint32_t), end - sizeof(uint32_t));
}

PP_EXPORT pp_status_t pp_jit_get_state(pp_jit_status_t *status) {
    pp_error_clear();
    if (status == NULL || status->struct_size < sizeof(uint32_t)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_jit_get_state needs a struct with a struct_size of at least 4.");
    }
    if (!pp_host_is_running()) {
        return pp_error_set(PP_E_NOT_INITIALIZED,
                            "pp_jit_get_state needs a running host: call pp_init first.");
    }
    pp_jit_status_t full;
    (void)pthread_mutex_lock(&s_jit.mutex);
    pp_jit_machine_status(machine(), now(), &full);
#ifdef PANEPORT_TEST_BUILD
    if (s_jit.status_planted) {
        full = s_jit.planted_status;
    }
#endif
    (void)pthread_mutex_unlock(&s_jit.mutex);
    copy_status(&full, status);
    return PP_OK;
}

PP_EXPORT pp_status_t pp_jit_set_enabler_opened(uint8_t opened) {
    pp_error_clear();
    const pp_status_t status = pp_host_check_main_call("pp_jit_set_enabler_opened");
    if (status != PP_OK) {
        return status;
    }
    if (opened > 1U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_jit_set_enabler_opened takes 0 or 1, not %u.", (unsigned)opened);
    }

    (void)pthread_mutex_lock(&s_jit.mutex);
    pp_jit_machine_t *state = machine();
    if (!pp_jit_machine_takes_enabler(state, opened == 1U)) {
        const char *name = pp_jit_state_name(state->state);
        (void)pthread_mutex_unlock(&s_jit.mutex);
        return pp_error_set(PP_E_JIT_STATE, "The JIT enabler cannot be %s in the %s state.",
                            opened == 1U ? "opened" : "taken back", name);
    }
    const pp_jit_platform_t *backend = platform();
    pp_jit_flags_t flags = {.debugged_since_launch = false, .attached_now = false};
    if (!backend->read_flags(backend->context, &flags)) {
        fail(PP_JIT_FAILURE_SYSTEM);
    } else {
        const pp_jit_state_t before = state->state;
        (void)pp_jit_machine_set_enabler(state, opened == 1U, flags, now());
        report(before);
        if (opened == 1U) {
            (void)pp_log(PP_LOG_INFO, "JIT: the app opens the JIT enabler.");
            if (backend->enabler_opened != NULL) {
                backend->enabler_opened(backend->context);
            }
            // From now on the supervisor watches for the broker.
            if (!start_supervisor()) {
                fail(PP_JIT_FAILURE_SYSTEM);
            }
        } else {
            (void)pp_log(PP_LOG_INFO, "JIT: the JIT enabler did not open.");
        }
    }
    wake_supervisor();
    (void)pthread_mutex_unlock(&s_jit.mutex);
    return PP_OK;
}

PP_EXPORT pp_status_t pp_jit_note_foreground(void) {
    pp_error_clear();
    const pp_status_t status = pp_host_check_main_call("pp_jit_note_foreground");
    if (status != PP_OK) {
        return status;
    }
    (void)pthread_mutex_lock(&s_jit.mutex);
    step();
    const pp_jit_machine_t *state = machine();
    if (state->state == PP_JIT_STATE_READY && state->flags.attached_now) {
        (void)pp_log(PP_LOG_WARNING, "JIT: a debugger is attached again; the pool stays "
                                     "authorized, but a debugger takes the faults of a session.");
    }
    wake_supervisor();
    (void)pthread_mutex_unlock(&s_jit.mutex);
    return PP_OK;
}

PP_EXPORT pp_status_t pp_jit_request_pool(uint32_t size_mib) {
    pp_error_clear();
    const pp_status_t status = pp_host_check_main_call("pp_jit_request_pool");
    if (status != PP_OK) {
        return status;
    }
    if (size_mib == 0U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_jit_request_pool needs a size above 0.");
    }

    pp_memory_budget_t budget;
    memset(&budget, 0, sizeof budget);
    budget.struct_size = (uint32_t)sizeof budget;
    const bool limit_read = pp_memory_get_budget(&budget) == PP_OK;
    pp_error_clear();

    (void)pthread_mutex_lock(&s_jit.mutex);
    // The state follows the flags of this moment, so a broker that left is seen.
    step();
    pp_jit_machine_t *state = machine();
    if (state->state != PP_JIT_STATE_DEBUGGER_ATTACHED) {
        const char *name = pp_jit_state_name(state->state);
        (void)pthread_mutex_unlock(&s_jit.mutex);
        return pp_error_set(PP_E_JIT_STATE,
                            "pp_jit_request_pool needs the debugger_attached state, not %s.", name);
    }
#ifdef PANEPORT_TEST_BUILD
    // From here on the plan stays for the launch.
    s_jit.pool_requested = true;
    s_jit.diagnostics.plan = s_jit.plan;
#endif
    if (!limit_read) {
        fail(PP_JIT_FAILURE_SYSTEM);
    } else {
        const pp_jit_state_t before = state->state;
        (void)pp_jit_machine_request(state, size_mib, budget.limit_bytes, now());
        report(before);
        if (state->state == PP_JIT_STATE_REQUESTING) {
#ifdef PANEPORT_TEST_BUILD
            if (s_jit.plan == PP_JIT_PLAN_SMALL) {
                // The small plan asks for its own regions, whatever the limit allowed; the
                // timeouts of the machine stay.
                state->regions_planned = PP_JIT_SMALL_REGIONS;
                state->pool_mib = PP_JIT_SMALL_POOL_MIB;
            }
#endif
            (void)pp_log(PP_LOG_INFO,
                         "JIT: a pool of %u MiB, of %u MiB asked, is requested in %u regions.",
                         state->pool_mib, size_mib, state->regions_planned);
            if (!start_supervisor() || !start_request()) {
                fail(PP_JIT_FAILURE_SYSTEM);
            }
        }
    }
    wake_supervisor();
    (void)pthread_mutex_unlock(&s_jit.mutex);
    return PP_OK;
}

void pp_jit_provider_stop(void) {
    (void)pthread_mutex_lock(&s_jit.mutex);
    const bool started = s_jit.supervisor_started;
    s_jit.stopping = true;
    wake_supervisor();
    (void)pthread_mutex_unlock(&s_jit.mutex);
    if (started) {
        (void)pthread_join(s_jit.supervisor, NULL);
        (void)pthread_mutex_lock(&s_jit.mutex);
        s_jit.supervisor_started = false;
        (void)pthread_mutex_unlock(&s_jit.mutex);
    }
}

bool pp_jit_is_ready(void) {
    (void)pthread_mutex_lock(&s_jit.mutex);
    bool ready = false;
    if (s_jit.machine_started && s_jit.machine.state == PP_JIT_STATE_READY) {
        ready = true;
    }
    (void)pthread_mutex_unlock(&s_jit.mutex);
    return ready;
}

void pp_jit_pool_copy(pp_jit_pool_region_t *regions, uint32_t capacity, uint32_t *count) {
    (void)pthread_mutex_lock(&s_jit.mutex);
    const uint32_t copied = s_jit.region_count < capacity ? s_jit.region_count : capacity;
    if (copied > 0U) {
        memcpy(regions, s_jit.regions, copied * sizeof regions[0]);
    }
    *count = copied;
    (void)pthread_mutex_unlock(&s_jit.mutex);
}

#ifdef PANEPORT_TEST_BUILD
void pp_jit_provider_use_platform(const pp_jit_platform_t *replacement) {
    (void)pthread_mutex_lock(&s_jit.mutex);
    s_jit.platform = replacement;
    (void)pthread_mutex_unlock(&s_jit.mutex);
}

void pp_jit_provider_wake(void) {
    (void)pthread_mutex_lock(&s_jit.mutex);
    wake_supervisor();
    (void)pthread_mutex_unlock(&s_jit.mutex);
}

void pp_jit_provider_on_region_kept(void (*callback)(void *context, uint32_t index),
                                    void *context) {
    (void)pthread_mutex_lock(&s_jit.mutex);
    s_jit.region_kept = callback;
    s_jit.region_kept_context = context;
    (void)pthread_mutex_unlock(&s_jit.mutex);
}

void pp_jit_provider_plant_status(const pp_jit_status_t *status) {
    (void)pthread_mutex_lock(&s_jit.mutex);
    s_jit.status_planted = false;
    if (status != NULL) {
        s_jit.planted_status = *status;
        s_jit.status_planted = true;
    }
    (void)pthread_mutex_unlock(&s_jit.mutex);
}

bool pp_jit_provider_set_plan(uint32_t plan) {
    (void)pthread_mutex_lock(&s_jit.mutex);
    bool accepted = false;
    if (plan <= PP_JIT_PLAN_IMAGES2 && !s_jit.pool_requested) {
        s_jit.plan = plan;
        accepted = true;
    }
    (void)pthread_mutex_unlock(&s_jit.mutex);
    return accepted;
}

uint32_t pp_jit_provider_plan(void) { return current_plan(); }

void pp_jit_provider_diagnostics(pp_jit_diagnostics_t *out) {
    (void)pthread_mutex_lock(&s_jit.mutex);
    *out = s_jit.diagnostics;
    out->plan = s_jit.plan;
    (void)pthread_mutex_unlock(&s_jit.mutex);
}
#endif
