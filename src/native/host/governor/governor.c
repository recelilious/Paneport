// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "governor.h"

#include <inttypes.h>
#include <pthread.h>
#include <stdbool.h>
#include <stddef.h>
#include <string.h>
#include <time.h>

#include "error.h"
#include "event_thread.h"
#include "frame_pacer.h"
#include "governor_platform.h"
#include "jit/jit_machine.h"
#include "jit/jit_provider.h"
#include "log.h"
#include "memory_budget.h"
#include "memory_sampler.h"
#include "paneport/frames.h"
#include "paneport/host.h"
#include "physical_memory.h"
#include "platform.h"
#include "pressure.h"
#include "thermal_limit.h"

// The governor: a process-wide singleton (C-0010 section 3). The mutex guards every member but
// thread and running, which only the main thread uses. A reading is taken and recorded while the
// mutex is held, so that readings are recorded in the order they were taken and each level's event
// follows the one before it.
static struct {
    pthread_mutex_t mutex;
    pthread_cond_t wake;
    pthread_t thread;
    bool running;
    bool stop_requested;

    pp_memory_sampler_t sampler;
    pp_pressure_t pressure;
    uint32_t thermal_state;
    pp_thermal_limit_t thermal_limit;
    // The cap of each thermal state, the one that the pacer has from them, and the one that the
    // last log line said paces, 0 for none.
    pp_heat_caps_t heat_caps;
    // Whether the heat caps count: from pp_governor_start to pp_governor_stop, while something
    // reads the thermal state.
    bool follows_heat;
    uint32_t thermal_cap;
    uint32_t said_cap;
    // The level and the state of the last event that the queue took. Both start at 0, normal and
    // nominal, so that the first event reports a departure from them.
    uint32_t posted_pressure;
    uint32_t posted_thermal;
    uint64_t physical_memory_bytes;
} s_governor = {
    .mutex = PTHREAD_MUTEX_INITIALIZER,
    .wake = PTHREAD_COND_INITIALIZER,
    .heat_caps = {{0U, 0U, PP_HEAT_DEFAULT_SERIOUS_CAP, PP_HEAT_DEFAULT_CRITICAL_CAP}},
};

static uint64_t monotonic_milliseconds(void) {
    struct timespec now;
    (void)clock_gettime(CLOCK_MONOTONIC, &now);
    return ((uint64_t)now.tv_sec * 1000U) + ((uint64_t)now.tv_nsec / 1000000U);
}

// Posts an event when value differs from the last one that the queue took. A full queue refuses
// the post, and the next reading tries again; without a running event thread nothing is posted.
// The caller holds the mutex.
static void post_change(uint32_t kind, uint32_t value, uint32_t *posted) {
    if (value == *posted) {
        return;
    }
    const pp_event_t event = {
        .struct_size = (uint32_t)sizeof(pp_event_t),
        .kind = kind,
        .code = (int64_t)value,
    };
    if (pp_event_thread_post_event(&event) == PP_OK) {
        *posted = value;
    }
}

static void post_changes(void) {
    post_change(PP_EVENT_MEMORY_PRESSURE, pp_pressure_level(&s_governor.pressure),
                &s_governor.posted_pressure);
    post_change(PP_EVENT_THERMAL_STATE_CHANGED, s_governor.thermal_state,
                &s_governor.posted_thermal);
}

// Gives the pacer the heat cap of the state that the limit answers, and nothing while the
// governor does not run: the caps are only stored then. The caller holds the mutex.
static void apply_heat_cap(void) {
    if (!s_governor.follows_heat) {
        return;
    }
    s_governor.thermal_cap = pp_heat_cap_of(&s_governor.heat_caps, s_governor.thermal_limit.state);
    pp_frame_pacer_set_thermal_cap(s_governor.thermal_cap);
}

// Follows the heat (S8.4.4), and says when the heat cap that paces the session changes; nothing
// while the session has a cap of its own. The caller holds the mutex.
static void follow_heat(uint64_t now_ms) {
    if (!s_governor.follows_heat) {
        return;
    }
    const uint32_t state =
        pp_thermal_limit_update(&s_governor.thermal_limit, s_governor.thermal_state, now_ms);
    apply_heat_cap();
    const bool own = pp_frame_pacer_cap() != 0U;
    const uint32_t cap = own ? 0U : s_governor.thermal_cap;
    if (cap == s_governor.said_cap) {
        return;
    }
    s_governor.said_cap = cap;
    if (own) {
        return;
    }
    if (cap == 0U) {
        (void)pp_log(PP_LOG_INFO, "No heat cap limits the frame rate in thermal state %u.",
                     (unsigned)state);
    } else if (state < PP_THERMAL_STATE_SERIOUS) {
        (void)pp_log(PP_LOG_INFO, "The heat cap limits the frame rate to %u in thermal state %u.",
                     (unsigned)cap, (unsigned)state);
    } else {
        (void)pp_log(PP_LOG_WARNING,
                     "The device is hot (thermal state %u), so the host limits the frame rate to "
                     "%u.",
                     (unsigned)state, (unsigned)cap);
    }
}

// Reads, records and reports. The caller holds the mutex.
static pp_status_t sample_locked(pp_memory_budget_t *budget) {
    const pp_status_t status = pp_memory_read_budget(budget);
    const uint64_t now_ms = monotonic_milliseconds();
    if (status != PP_OK) {
        // Nothing is recorded, but a report of the system lapses all the same.
        pp_pressure_read(&s_governor.pressure, 0U, 0U, now_ms);
        post_changes();
        return status;
    }
    s_governor.thermal_state = pp_governor_platform_thermal_state();
    follow_heat(now_ms);
    pp_pressure_read(&s_governor.pressure, budget->limit_bytes, budget->available_bytes, now_ms);
    const uint32_t interval = pp_memory_sampler_interval_ms(&s_governor.sampler);
    (void)pp_memory_sampler_add(&s_governor.sampler, now_ms, budget,
                                pp_pressure_level(&s_governor.pressure), s_governor.thermal_state);
    if (pp_memory_sampler_interval_ms(&s_governor.sampler) < interval) {
        // The thread may be inside a longer wait than the reading now asks for.
        (void)pthread_cond_signal(&s_governor.wake);
    }
    post_changes();
    return PP_OK;
}

pp_status_t pp_governor_sample(pp_memory_budget_t *budget) {
    (void)pthread_mutex_lock(&s_governor.mutex);
    const pp_status_t status = sample_locked(budget);
    (void)pthread_mutex_unlock(&s_governor.mutex);
    return status;
}

pp_status_t pp_governor_sample_for_session(pp_memory_budget_t *budget,
                                           uint64_t *physical_memory_bytes) {
    (void)pthread_mutex_lock(&s_governor.mutex);
    const pp_status_t status = sample_locked(budget);
    *physical_memory_bytes = s_governor.physical_memory_bytes;
    (void)pthread_mutex_unlock(&s_governor.mutex);
    return status;
}

// Takes a report of the platform's, with a reading of its own: whether the app's own limit explains
// the report shows only in the headroom of this moment.
static void report_system_pressure(uint32_t level) {
    pp_memory_budget_t budget = {0};
    (void)pthread_mutex_lock(&s_governor.mutex);
    const uint64_t headroom_bytes = sample_locked(&budget) == PP_OK ? budget.available_bytes : 0U;
    pp_pressure_report(&s_governor.pressure, level, headroom_bytes, monotonic_milliseconds());
    post_changes();
    (void)pthread_mutex_unlock(&s_governor.mutex);
}

static void *governor_main(void *argument) {
    (void)argument;
    pp_platform_name_thread("paneport.governor");

    (void)pthread_mutex_lock(&s_governor.mutex);
    while (!s_governor.stop_requested) {
        pp_memory_budget_t budget;
        // A reading that fails is skipped; the next one tries again.
        (void)sample_locked(&budget);
        const uint32_t interval = pp_memory_sampler_interval_ms(&s_governor.sampler);
        // One wait for each reading: a spurious wake only reads early.
        if (!s_governor.stop_requested) {
            pp_platform_wait_relative(&s_governor.wake, &s_governor.mutex, interval);
        }
    }
    (void)pthread_mutex_unlock(&s_governor.mutex);
    return NULL;
}

// Takes the heat cap off the pacer and keeps the caps that were set for the next start. The
// caller holds the mutex.
static void end_heat_limit(void) {
    s_governor.follows_heat = false;
    s_governor.thermal_limit = (pp_thermal_limit_t){0};
    s_governor.said_cap = 0U;
    s_governor.thermal_cap = 0U;
    pp_frame_pacer_set_thermal_cap(0U);
}

pp_status_t pp_governor_start(void) {
    (void)pthread_mutex_lock(&s_governor.mutex);
    s_governor.stop_requested = false;
    // A pp_init that failed before may have left values of a thread that has ended.
    s_governor.posted_pressure = PP_MEMORY_PRESSURE_NORMAL;
    s_governor.posted_thermal = PP_THERMAL_STATE_NOMINAL;
    // The first reading limits the frame rate again if the device is still hot.
    s_governor.thermal_limit = (pp_thermal_limit_t){0};
    s_governor.said_cap = 0U;
    s_governor.follows_heat = true;
    apply_heat_cap();
    (void)pthread_mutex_unlock(&s_governor.mutex);

    if (pthread_create(&s_governor.thread, NULL, governor_main, NULL) != 0) {
        (void)pthread_mutex_lock(&s_governor.mutex);
        end_heat_limit();
        (void)pthread_mutex_unlock(&s_governor.mutex);
        return PP_E_SYSTEM;
    }
    s_governor.running = true;
    pp_governor_platform_start(report_system_pressure);
    return PP_OK;
}

void pp_governor_stop(void) {
    if (!s_governor.running) {
        return;
    }
    pp_governor_platform_stop();
    (void)pthread_mutex_lock(&s_governor.mutex);
    s_governor.stop_requested = true;
    (void)pthread_cond_signal(&s_governor.wake);
    (void)pthread_mutex_unlock(&s_governor.mutex);
    (void)pthread_join(s_governor.thread, NULL);
    s_governor.running = false;
    // Nothing reads the thermal state from here on, so no limit may outlast the governor.
    (void)pthread_mutex_lock(&s_governor.mutex);
    end_heat_limit();
    (void)pthread_mutex_unlock(&s_governor.mutex);
}

void pp_governor_fix_physical_memory(void) {
    pp_memory_budget_t budget;
    (void)pthread_mutex_lock(&s_governor.mutex);
    uint64_t reported = 0U;
    // Without available memory the limit is the footprint alone, which says nothing about it.
    if (sample_locked(&budget) == PP_OK && budget.available_bytes != 0U) {
        reported = pp_physical_memory_from_limit(budget.limit_bytes);
    }
    s_governor.physical_memory_bytes = reported;
    (void)pthread_mutex_unlock(&s_governor.mutex);
    pp_error_clear();

    if (reported == 0U) {
        (void)pp_log(PP_LOG_WARNING,
                     "The memory limit is unknown, so the session reports no memory size of "
                     "the host's to Windows.");
        return;
    }
    (void)pp_log(PP_LOG_INFO,
                 "The session's physical memory size for Windows is %" PRIu64
                 " MiB, from a memory limit of %" PRIu64 " MiB.",
                 reported / PP_MIB, budget.limit_bytes / PP_MIB);
}

// A caller built against an older header knows fewer members, and the host writes only those that
// lie entirely inside its struct_size (paneport/memory.h). These are the ends of the members of
// each struct, in order.
#define PP_END_OF(type, member) (offsetof(type, member) + sizeof(((type *)0)->member))

static const size_t k_status_ends[] = {
    PP_END_OF(pp_memory_status_t, game_mode_level_reached),
    PP_END_OF(pp_memory_status_t, pressure_level),
    PP_END_OF(pp_memory_status_t, thermal_state),
    PP_END_OF(pp_memory_status_t, sample_interval_ms),
    PP_END_OF(pp_memory_status_t, sample_count),
    PP_END_OF(pp_memory_status_t, limit_bytes),
    PP_END_OF(pp_memory_status_t, available_bytes),
    PP_END_OF(pp_memory_status_t, footprint_bytes),
    PP_END_OF(pp_memory_status_t, peak_footprint_bytes),
    PP_END_OF(pp_memory_status_t, highest_limit_bytes),
    PP_END_OF(pp_memory_status_t, jit_pool_bytes),
    PP_END_OF(pp_memory_status_t, physical_memory_bytes),
};

static const size_t k_sample_ends[] = {
    PP_END_OF(pp_memory_sample_t, pressure_level),
    PP_END_OF(pp_memory_sample_t, thermal_state),
    PP_END_OF(pp_memory_sample_t, game_mode_level_reached),
    PP_END_OF(pp_memory_sample_t, elapsed_ms),
    PP_END_OF(pp_memory_sample_t, limit_bytes),
    PP_END_OF(pp_memory_sample_t, available_bytes),
    PP_END_OF(pp_memory_sample_t, footprint_bytes),
};

// The end of the last member that lies entirely inside size bytes; the end of struct_size when
// none does.
static size_t whole_members(size_t size, const size_t *ends, size_t count) {
    size_t end = sizeof(uint32_t);
    for (size_t index = 0U; index < count; index++) {
        if (ends[index] <= size) {
            end = ends[index];
        }
    }
    return end;
}

// The pool's size once it is authorized, which the footprint then holds (C-0006 section 4).
static uint64_t authorized_pool_bytes(void) {
    if (!pp_jit_is_ready()) {
        return 0U;
    }
    pp_jit_pool_region_t regions[PP_JIT_REGISTRY_REGIONS];
    uint32_t count = 0U;
    pp_jit_pool_copy(regions, PP_JIT_REGISTRY_REGIONS, &count);
    uint64_t bytes = 0U;
    for (uint32_t index = 0U; index < count && index < PP_JIT_REGISTRY_REGIONS; index++) {
        bytes += regions[index].size;
    }
    return bytes;
}

PP_EXPORT pp_status_t pp_memory_get_status(pp_memory_status_t *status) {
    pp_error_clear();
    if (status == NULL || status->struct_size < sizeof(uint32_t)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_memory_get_status needs a struct with a struct_size of at "
                            "least 4.");
    }
    const uint64_t pool_bytes = authorized_pool_bytes();

    pp_memory_status_t full;
    memset(&full, 0, sizeof full);
    full.jit_pool_bytes = pool_bytes;

    (void)pthread_mutex_lock(&s_governor.mutex);
    pp_memory_budget_t budget;
    const pp_status_t read = sample_locked(&budget);
    if (read != PP_OK) {
        (void)pthread_mutex_unlock(&s_governor.mutex);
        return read;
    }
    const pp_memory_sampler_t *sampler = &s_governor.sampler;
    full.game_mode_level_reached = budget.game_mode_level_reached;
    full.pressure_level = pp_pressure_level(&s_governor.pressure);
    full.thermal_state = s_governor.thermal_state;
    full.sample_interval_ms = pp_memory_sampler_interval_ms(sampler);
    full.sample_count = sampler->sample_count;
    full.limit_bytes = budget.limit_bytes;
    full.available_bytes = budget.available_bytes;
    full.footprint_bytes = budget.footprint_bytes;
    full.peak_footprint_bytes = sampler->peak_footprint_bytes;
    full.highest_limit_bytes = sampler->highest_limit_bytes;
    full.physical_memory_bytes = s_governor.physical_memory_bytes;
    (void)pthread_mutex_unlock(&s_governor.mutex);

    const size_t end = whole_members(status->struct_size, k_status_ends,
                                     sizeof k_status_ends / sizeof k_status_ends[0]);
    memcpy((unsigned char *)status + sizeof(uint32_t),
           (const unsigned char *)&full + sizeof(uint32_t), end - sizeof(uint32_t));
    return PP_OK;
}

PP_EXPORT pp_status_t pp_memory_get_timeline(pp_memory_sample_t *samples, uint32_t capacity,
                                             uint32_t *count) {
    pp_error_clear();
    if (count == NULL || (samples == NULL && capacity > 0U)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_memory_get_timeline needs a count, and an array for a capacity "
                            "above 0.");
    }
    const size_t stride = capacity > 0U ? samples->struct_size : 0U;
    if (capacity > 0U && stride < sizeof(uint32_t)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_memory_get_timeline needs a struct_size of at least 4 in the "
                            "first entry.");
    }

    (void)pthread_mutex_lock(&s_governor.mutex);
    const pp_memory_sampler_t *sampler = &s_governor.sampler;
    const uint32_t kept = sampler->count;
    const uint32_t written = kept < capacity ? kept : capacity;
    const size_t end =
        whole_members(stride, k_sample_ends, sizeof k_sample_ends / sizeof k_sample_ends[0]);
    for (uint32_t index = 0U; index < written; index++) {
        // The newest entries, the oldest of them first.
        const pp_memory_sample_t *entry = pp_memory_sampler_entry(sampler, kept - written + index);
        unsigned char *to = (unsigned char *)samples + (stride * index);
        const uint32_t struct_size = (uint32_t)stride;
        memcpy(to, &struct_size, sizeof struct_size);
        memcpy(to + sizeof(uint32_t), (const unsigned char *)entry + sizeof(uint32_t),
               end - sizeof(uint32_t));
    }
    (void)pthread_mutex_unlock(&s_governor.mutex);
    *count = kept;
    return PP_OK;
}

PP_EXPORT pp_status_t pp_frames_set_heat_caps(uint32_t nominal, uint32_t fair, uint32_t serious,
                                              uint32_t critical) {
    pp_error_clear();
    const pp_heat_caps_t caps = {{nominal, fair, serious, critical}};
    if (!pp_heat_caps_valid(&caps)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_frames_set_heat_caps takes at most 1000 frames per second in each "
                            "state, or 0 for no cap, and no higher cap for a hotter state.");
    }
    (void)pthread_mutex_lock(&s_governor.mutex);
    s_governor.heat_caps = caps;
    apply_heat_cap();
    (void)pthread_mutex_unlock(&s_governor.mutex);
    return PP_OK;
}
