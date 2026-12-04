// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The ring of present times (docs/design/session-flow.md section 6). Writers take a sequence
// number each and publish their slot with a mark of their own; readers copy a slot and check
// that its mark did not move meanwhile, so neither ever waits for the other.

#include "frames.h"

#include <stdatomic.h>
#include <stddef.h>
#include <time.h>

#include "error.h"

#define NS_PER_SECOND UINT64_C(1000000000)

// One present. The mark is the sequence number plus one once the time is written, and 0 while a
// writer fills the slot or before any did.
typedef struct frame_slot_t {
    _Atomic(uint64_t) mark;
    _Atomic(uint64_t) time_ns;
} frame_slot_t;

static frame_slot_t s_slots[PP_FRAMES_CAPACITY];

// How many sequence numbers writers have taken.
static _Atomic(uint64_t) s_taken;

void pp_frames_record(uint64_t time_ns) {
    const uint64_t sequence = atomic_fetch_add_explicit(&s_taken, 1U, memory_order_relaxed);
    frame_slot_t *slot = &s_slots[sequence % PP_FRAMES_CAPACITY];
    atomic_store_explicit(&slot->mark, 0U, memory_order_relaxed);
    // A reader that sees this time also sees the mark above or a later one.
    atomic_store_explicit(&slot->time_ns, time_ns, memory_order_release);
    atomic_store_explicit(&slot->mark, sequence + 1U, memory_order_release);
}

void pp_frames_record_present(void) {
    struct timespec now = {0};
    if (clock_gettime(CLOCK_MONOTONIC, &now) != 0) {
        return;
    }
    pp_frames_record(((uint64_t)now.tv_sec * NS_PER_SECOND) + (uint64_t)now.tv_nsec);
}

// What a slot holds for one sequence number.
typedef enum slot_state_t {
    SLOT_READ,
    // The writer of this number has not published it yet.
    SLOT_PENDING,
    // A later present took the slot.
    SLOT_OVERWRITTEN,
} slot_state_t;

static slot_state_t read_slot(uint64_t sequence, uint64_t *time_ns) {
    const frame_slot_t *slot = &s_slots[sequence % PP_FRAMES_CAPACITY];
    const uint64_t before = atomic_load_explicit(&slot->mark, memory_order_acquire);
    if (before == sequence + 1U) {
        const uint64_t time = atomic_load_explicit(&slot->time_ns, memory_order_acquire);
        if (atomic_load_explicit(&slot->mark, memory_order_relaxed) == before) {
            *time_ns = time;
            return SLOT_READ;
        }
        return SLOT_OVERWRITTEN;
    }
    const uint64_t taken = atomic_load_explicit(&s_taken, memory_order_relaxed);
    return before > sequence + 1U || taken > sequence + PP_FRAMES_CAPACITY ? SLOT_OVERWRITTEN
                                                                           : SLOT_PENDING;
}

PP_EXPORT pp_status_t pp_frames_read(uint64_t from, uint64_t *times_ns, uint32_t capacity,
                                     uint32_t *count, uint64_t *first, uint64_t *total) {
    pp_error_clear();
    if (count == NULL || first == NULL || total == NULL || (times_ns == NULL && capacity > 0U)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_frames_read needs count, first and total, and an array for a "
                            "capacity.");
    }

    const uint64_t taken = atomic_load_explicit(&s_taken, memory_order_acquire);
    const uint64_t oldest = taken > PP_FRAMES_CAPACITY ? taken - PP_FRAMES_CAPACITY : 0U;
    uint64_t sequence = from > oldest ? from : oldest;
    uint64_t start = sequence;
    uint32_t copied = 0U;
    while (copied < capacity && sequence < taken) {
        const slot_state_t state = read_slot(sequence, &times_ns[copied]);
        if (state == SLOT_READ) {
            copied++;
        } else if (state == SLOT_OVERWRITTEN && copied == 0U) {
            start = sequence + 1U;
        } else {
            // A present still being written ends the copy; the next call takes it. So does a
            // gap after the copy began, which keeps the copied numbers consecutive.
            break;
        }
        sequence++;
    }

    *count = copied;
    *first = start;
    *total = taken;
    return PP_OK;
}
