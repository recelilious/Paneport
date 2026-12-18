// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The fault trail of test builds: the first faults that the dispatcher's handler routed to the
// guest fault handler, kept in a fixed array so that a device run can show them after the guest
// ended, although the fork's own handler may never return from the first of them. The record runs
// in signal context, so it follows the rules of docs/design/signals.md section 6: an atomic slot
// index that the fault claims with one fetch-and-add, stores that no other thread shares (the
// relaxed atomic stores compile to plain ones), no lock, no allocation, no logging and no call;
// the functions here are static inline, which the nm check of signal_handler.c needs, since a call
// to another function would be an undefined symbol that its list does not hold.
//
// The slot's publication is the only ordering: a fault stores its fields, then sets the slot's
// published word with release order, and a reader that sees the word with acquire order sees the
// fields. A reader never waits, and skips a slot that its fault has not published yet. Only
// test builds compile the trail into the dispatcher (signal_handler.c, signal_state.h); the shipped
// handler is as it was.

#ifndef PANEPORT_HOST_SIGNAL_FAULT_TRAIL_H
#define PANEPORT_HOST_SIGNAL_FAULT_TRAIL_H

#include <stdatomic.h>
#include <stdint.h>

#include "paneport/wine_bridge.h"

// How many faults the trail keeps; later ones are only counted.
#define PP_FAULT_TRAIL_SLOTS 8U

// One recorded fault: the fields of pp_guest_fault_t that name it, without the pointers.
typedef struct pp_fault_entry_t {
    uint32_t route;       // A PP_FAULT_ROUTE_ value.
    uint32_t thread_mark; // The faulting thread's PP_THREAD_MARK_ value.
    int32_t signal;
    int32_t code; // The signal's si_code.
    uint64_t fault_address;
    uint64_t program_counter;
} pp_fault_entry_t;

typedef struct pp_fault_trail_slot_t {
    _Atomic(uint32_t) published; // 1 once the fields below are final.
    _Atomic(uint32_t) route;
    _Atomic(uint32_t) thread_mark;
    _Atomic(int32_t) signal;
    _Atomic(int32_t) code;
    _Atomic(uint64_t) fault_address;
    _Atomic(uint64_t) program_counter;
} pp_fault_trail_slot_t;

// The trail. A zero-initialised one is empty; the dispatcher keeps one in pp_signal_state.
typedef struct pp_fault_trail_t {
    _Atomic(uint64_t) count; // Faults that claimed an index, kept or not.
    pp_fault_trail_slot_t slots[PP_FAULT_TRAIL_SLOTS];
} pp_fault_trail_t;

// What a reader gets: the count, and the published entries in the order of their indices.
typedef struct pp_fault_trail_snapshot_t {
    uint64_t count;   // Faults that claimed an index; more than kept when later ones were dropped.
    uint32_t kept;    // Entries below that a reader copied.
    uint32_t pending; // Slots whose fault claimed them but had not published yet.
    pp_fault_entry_t entries[PP_FAULT_TRAIL_SLOTS];
} pp_fault_trail_snapshot_t;

// Records a fault: the first PP_FAULT_TRAIL_SLOTS faults of the trail fill its slots in the order
// of their indices, and later ones only add to the count. Async-signal-safe, lock-free, any thread.
static inline void pp_fault_trail_record(pp_fault_trail_t *trail, const pp_guest_fault_t *fault) {
    const uint64_t index = atomic_fetch_add_explicit(&trail->count, 1U, memory_order_relaxed);
    if (index >= PP_FAULT_TRAIL_SLOTS) {
        return;
    }
    pp_fault_trail_slot_t *slot = &trail->slots[index];
    atomic_store_explicit(&slot->route, fault->route, memory_order_relaxed);
    atomic_store_explicit(&slot->thread_mark, fault->thread_mark, memory_order_relaxed);
    atomic_store_explicit(&slot->signal, fault->signal, memory_order_relaxed);
    atomic_store_explicit(&slot->code, fault->code, memory_order_relaxed);
    atomic_store_explicit(&slot->fault_address, fault->fault_address, memory_order_relaxed);
    atomic_store_explicit(&slot->program_counter, fault->program_counter, memory_order_relaxed);
    atomic_store_explicit(&slot->published, 1U, memory_order_release);
}

// Copies what the trail holds into *snapshot. Any thread, also while faults are recorded.
static inline void pp_fault_trail_read(const pp_fault_trail_t *trail,
                                       pp_fault_trail_snapshot_t *snapshot) {
    snapshot->count = atomic_load_explicit(&trail->count, memory_order_acquire);
    snapshot->kept = 0U;
    snapshot->pending = 0U;
    const uint64_t claimed =
        snapshot->count < PP_FAULT_TRAIL_SLOTS ? snapshot->count : PP_FAULT_TRAIL_SLOTS;
    for (uint32_t index = 0U; index < claimed; index++) {
        const pp_fault_trail_slot_t *slot = &trail->slots[index];
        if (atomic_load_explicit(&slot->published, memory_order_acquire) == 0U) {
            snapshot->pending++;
            continue;
        }
        pp_fault_entry_t *entry = &snapshot->entries[snapshot->kept++];
        entry->route = atomic_load_explicit(&slot->route, memory_order_relaxed);
        entry->thread_mark = atomic_load_explicit(&slot->thread_mark, memory_order_relaxed);
        entry->signal = atomic_load_explicit(&slot->signal, memory_order_relaxed);
        entry->code = atomic_load_explicit(&slot->code, memory_order_relaxed);
        entry->fault_address = atomic_load_explicit(&slot->fault_address, memory_order_relaxed);
        entry->program_counter = atomic_load_explicit(&slot->program_counter, memory_order_relaxed);
    }
}

#endif // PANEPORT_HOST_SIGNAL_FAULT_TRAIL_H
