// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The ring of present times (docs/design/session-flow.md section 6). Writers take a sequence
// number each and publish their time into the slot of that number; readers copy a slot and
// check that it holds their number. A writer takes no lock and a reader takes none, so neither
// waits for a thread that was held up: a writer repeats a step when another writer made progress
// or when its weak compare-and-swap failed spuriously, which waits for no other thread either,
// and a reader never repeats one.
//
// Why a slot is built as it is. A writer can be held between taking its number and publishing,
// long enough for other writers to lap the ring. It must then neither overwrite the newer
// present in its slot nor leave the reader waiting for a present that will never come. A slot
// of a time and a mark cannot give that: the held writer's stores come after the newer writer's,
// and no check made before them is still true when they happen. So a slot is two words, each
// with the tag of its writer's number in the upper half and half of the time in the lower half.
// A word is written with a compare-and-swap that never replaces a word whose tag is newer, so
// tags only move forward and the lapped present is always the one that loses: its writer finds a
// newer tag and drops the present. A slot holds a number's present when both words carry its
// tag, and only that number's writer writes that tag, so the halves never come from two
// presents, and no mark or second read is needed. A word with a newer tag tells a reader that
// its number is lost, so it skips the number instead of waiting for a writer that dropped it.
// The two designs that were set aside both fall short: a mark that readers treat as foreign when
// it is not their number keeps the clobbered time, and a version with a lock bit makes the newer
// writer wait for the older one, or take over a slot that the older one is still writing.

#include "frames.h"

#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <time.h>

#include "error.h"
#include "frame_pacer.h"

#define NS_PER_SECOND UINT64_C(1000000000)

// The upper half of a word is the tag, the lower half is half of the time.
#define TAG_SHIFT 32U
#define HALF_MASK UINT64_C(0xFFFFFFFF)
// Tags are compared modulo 2^32: one is newer than another when it is less than half of that
// ahead. A present would have to be held for over two billion others to look newer than it is.
#define TAG_HALF_RANGE UINT32_C(0x80000000)

// One present, as two words. A word that no writer wrote is 0.
typedef struct frame_slot_t {
    _Atomic(uint64_t) low;
    _Atomic(uint64_t) high;
} frame_slot_t;

static frame_slot_t s_slots[PP_FRAMES_CAPACITY];

// How many sequence numbers writers have taken.
static _Atomic(uint64_t) s_taken;

// The tag of a sequence number: the number plus one, so that no number's tag is that of a word
// that was never written (only number 2^32 - 1 has tag 0, and no slot is empty by then).
static uint32_t tag_of_sequence(uint64_t sequence) { return (uint32_t)(sequence + 1U); }

static uint32_t tag_of_word(uint64_t word) { return (uint32_t)(word >> TAG_SHIFT); }

static bool tag_is_newer(uint32_t tag, uint32_t than) {
    const uint32_t ahead = tag - than;
    if (ahead == 0U) {
        return false;
    }
    return ahead < TAG_HALF_RANGE;
}

// Writes one half of a present, unless the word already holds a newer present's; returns false
// then. The loop goes round again when another writer changed the word, and also when the weak
// compare-exchange failed with the word unchanged.
static bool write_half(_Atomic(uint64_t) *word, uint32_t tag, uint64_t half) {
    const uint64_t mine = ((uint64_t)tag << TAG_SHIFT) | half;
    uint64_t current = atomic_load_explicit(word, memory_order_relaxed);
    while (!tag_is_newer(tag_of_word(current), tag)) {
        if (atomic_compare_exchange_weak_explicit(word, &current, mine, memory_order_relaxed,
                                                  memory_order_relaxed)) {
            return true;
        }
    }
    return false;
}

uint64_t pp_frames_take(void) {
    return atomic_fetch_add_explicit(&s_taken, 1U, memory_order_relaxed);
}

void pp_frames_publish(uint64_t sequence, uint64_t time_ns) {
    frame_slot_t *slot = &s_slots[sequence % PP_FRAMES_CAPACITY];
    const uint32_t tag = tag_of_sequence(sequence);
    // A present that a newer one replaced in either word is dropped, and the other half with it.
    if (write_half(&slot->low, tag, time_ns & HALF_MASK)) {
        (void)write_half(&slot->high, tag, time_ns >> TAG_SHIFT);
    }
}

void pp_frames_record(uint64_t time_ns) { pp_frames_publish(pp_frames_take(), time_ns); }

void pp_frames_record_present(void) {
    // A cap holds the present first, and its time is the one at which it goes out.
    pp_frame_pacer_wait();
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
    // A later present took the slot, so this one is lost or will be dropped by its writer.
    SLOT_OVERWRITTEN,
} slot_state_t;

static slot_state_t read_slot(uint64_t sequence, uint64_t *time_ns) {
    const frame_slot_t *slot = &s_slots[sequence % PP_FRAMES_CAPACITY];
    const uint64_t low = atomic_load_explicit(&slot->low, memory_order_relaxed);
    const uint64_t high = atomic_load_explicit(&slot->high, memory_order_relaxed);
    const uint32_t tag = tag_of_sequence(sequence);
    if (tag_of_word(low) == tag && tag_of_word(high) == tag) {
        *time_ns = (high << TAG_SHIFT) | (low & HALF_MASK);
        return SLOT_READ;
    }
    if (tag_is_newer(tag_of_word(low), tag) || tag_is_newer(tag_of_word(high), tag)) {
        return SLOT_OVERWRITTEN;
    }
    // Both words are older or this number's: its writer is on the way, or it was held up for
    // longer than a lap, which the count of taken numbers tells.
    const uint64_t taken = atomic_load_explicit(&s_taken, memory_order_relaxed);
    return taken > sequence + PP_FRAMES_CAPACITY ? SLOT_OVERWRITTEN : SLOT_PENDING;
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
