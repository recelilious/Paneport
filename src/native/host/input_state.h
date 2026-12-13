// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What the input group of paneport/input.h offers the rest of the host (docs/design/input.md
// section 3): the side of the Wine fork, which version 8 of the bridge connects. A guest thread
// that calls these must hold the signals of thread control blocked around the drain, as around
// every call of the bridge that takes a host lock.

#ifndef PANEPORT_HOST_INPUT_STATE_H
#define PANEPORT_HOST_INPUT_STATE_H

#include <stdint.h>

#include "paneport/common.h"
#include "paneport/input.h"

// One gamepad as a reader sees it.
typedef struct pp_gamepad_state_t {
    // Grows by one with each change of the members below.
    uint32_t packet;
    // 1 while a gamepad is connected to the slot; every other member but packet is 0 otherwise.
    uint32_t connected;
    uint16_t buttons;
    uint8_t left_trigger;
    uint8_t right_trigger;
    int16_t left_x;
    int16_t left_y;
    int16_t right_x;
    int16_t right_y;
} pp_gamepad_state_t;

// Wakes the consumer: called on the thread that submits, when an event arrives or is lost after the
// consumer had started to empty the queue. It must return quickly, may call nothing of this header,
// and must not wait for a thread of a program.
typedef void (*pp_input_wake_t)(void *user_data);

// Sets the consumer's wake function, or removes it with NULL. Without one, key, mouse and touch
// events are discarded; setting one drops what the queue holds and wakes the new consumer first
// with the next event. When it returns, no call of the function that it replaced is running,
// so the caller must hold no lock that the function takes. An event that a thread was submitting
// while the function changed can still reach the new consumer, and so can the events that were
// queued behind it and the count of dropped ones. Returns PP_OK, or PP_E_BUSY when called from
// inside the wake function.
pp_status_t pp_input_set_wake(pp_input_wake_t wake, void *user_data);

// Takes up to capacity events out of the queue, the oldest first, and allows the next wake before
// it looks, so that an event that arrives while it runs is either taken or wakes the consumer. A
// consumer therefore drains until it gets 0 events and lost is 0. Returns how many it took. lost
// receives how many events a full queue dropped: a call that has taken everything that was queued
// before the newest of them stops there and reports them, so they are missing after the events of
// this call and before those of the next one. Until then it stays 0, and each new drop moves that
// point on, so the count waits for as long as producers keep the queue full. Relative motion is not
// dropped: when the queue fills, it is summed into one event. The caller makes sure that one thread
// at a time drains, and that no drain runs during pp_input_set_wake.
uint32_t pp_input_drain(pp_input_event_t *events, uint32_t capacity, uint32_t *lost);

// Reads the newest state of a slot without a lock, all members of one change together. A slot past
// the last one reads as not connected. Any thread.
void pp_input_read_gamepad(uint32_t slot, pp_gamepad_state_t *state);

// Allocates the queue, which pp_init does once. The memory stays until the process ends, so that a
// thread that submits while pp_shutdown runs never reads freed memory. Returns PP_OK or
// PP_E_OUT_OF_MEMORY.
pp_status_t pp_input_start(void);

// Leaves the state as pp_init found it, which pp_shutdown calls: removes the wake function, which
// empties the queue, and disconnects every gamepad. Main thread.
void pp_input_stop(void);

#endif // PANEPORT_HOST_INPUT_STATE_H
