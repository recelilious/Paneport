// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The frame rate cap of the session (docs/design/graphics-dxmt.md section 5). The runtime reports
// each present of a swapchain before it commits the command buffer that shows it, and the host
// holds that report until the present is due. The program is slowed through the queue of frames
// behind it, whatever graphics API it draws with, and it works no faster than the cap needs.

#include "frame_pacer.h"

#include <errno.h>
#include <stdatomic.h>
#include <stddef.h>
#include <time.h>

#include "error.h"
#include "paneport/frames.h"

#define NS_PER_SECOND UINT64_C(1000000000)

// The cap in frames per second, 0 for none.
static _Atomic(uint32_t) s_cap;
// When the last present was due, 0 before the first one under a cap.
static _Atomic(uint64_t) s_due_ns;

uint64_t pp_frame_pacer_next(uint64_t last_due_ns, uint64_t period_ns, uint64_t now_ns,
                             uint64_t *due_ns) {
    // Each thread that waits puts the due time a period ahead. One further ahead than the threads
    // that may wait at once belongs to a cap that was much lower than this one.
    if (last_due_ns == 0U || last_due_ns > now_ns + (PP_FRAME_PACER_THREADS * period_ns)) {
        *due_ns = now_ns;
        return now_ns;
    }
    const uint64_t next = last_due_ns + period_ns;
    if (next > now_ns) {
        *due_ns = next;
        return next;
    }
    *due_ns = now_ns - next < period_ns ? next : now_ns;
    return now_ns;
}

static uint64_t monotonic_ns(void) {
    struct timespec now = {0};
    if (clock_gettime(CLOCK_MONOTONIC, &now) != 0) {
        return 0U;
    }
    return ((uint64_t)now.tv_sec * NS_PER_SECOND) + (uint64_t)now.tv_nsec;
}

// Sleeps for a time, going on after a signal's handler.
static void sleep_ns(uint64_t duration_ns) {
    struct timespec left = {
        .tv_sec = (time_t)(duration_ns / NS_PER_SECOND),
        .tv_nsec = (long)(duration_ns % NS_PER_SECOND),
    };
    while (nanosleep(&left, &left) != 0 && errno == EINTR) {
    }
}

void pp_frame_pacer_wait(void) {
    const uint32_t cap = atomic_load_explicit(&s_cap, memory_order_relaxed);
    if (cap == 0U) {
        return;
    }
    const uint64_t period = NS_PER_SECOND / cap;
    uint64_t last = atomic_load_explicit(&s_due_ns, memory_order_relaxed);
    uint64_t now = 0U;
    uint64_t due = 0U;
    uint64_t at = 0U;
    // The loop goes round again only when another thread took a turn, or spuriously. The clock is
    // read after the due time each time, so that a thread that was held up does not move the beat
    // back.
    do {
        now = monotonic_ns();
        if (now == 0U) {
            return;
        }
        at = pp_frame_pacer_next(last, period, now, &due);
    } while (!atomic_compare_exchange_weak_explicit(&s_due_ns, &last, due, memory_order_relaxed,
                                                    memory_order_relaxed));
    if (at > now) {
        sleep_ns(at - now);
    }
}

PP_EXPORT pp_status_t pp_frames_set_cap(uint32_t frames_per_second) {
    pp_error_clear();
    if (frames_per_second > PP_FRAMES_MAX_CAP) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_frames_set_cap takes at most 1000 frames per second, or 0 for no "
                            "cap.");
    }
    if (atomic_exchange_explicit(&s_cap, frames_per_second, memory_order_relaxed) !=
        frames_per_second) {
        // A new cap starts a new beat, so that no present waits for one of the cap before.
        atomic_store_explicit(&s_due_ns, 0U, memory_order_relaxed);
    }
    return PP_OK;
}
