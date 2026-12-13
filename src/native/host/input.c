// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The input group of paneport/input.h and the functions of input_state.h that the Wine fork's side
// of the bridge calls (docs/design/input.md section 3). Gamepads are four slots of state that
// readers copy without a lock. Keys, the mouse and touches wait in a bounded queue with many
// producers and one consumer, and a wake function tells the consumer that it has something to
// take.

#include "input_state.h"

#include <pthread.h>
#include <sched.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <string.h>

#include "error.h"
#include "event_queue.h"
#include "host_state.h"
#include "log.h"
#include "paneport/common.h"
#include "paneport/input.h"

// A slot keeps the connected flag in a bit of the buttons that PP_PAD_ALL leaves unused.
#define PP_SLOT_CONNECTED_BIT UINT64_C(0x0400)

// How full the queue may be before relative motion stops taking slots of it and is summed instead,
// so that a program that does not read for a while still gets the releases of its keys and buttons.
#define PP_MOTION_LIMIT (3U * (uint32_t)PP_INPUT_QUEUE_CAPACITY / 4U)

// How often a reader of a slot tries again before it lets other threads run.
#define PP_SLOT_SPINS 64U

// One gamepad slot as two words. word0 holds the packet in bits 0 to 31, the buttons and the
// connected bit in bits 32 to 47, the left trigger in 48 to 55 and the right trigger in 56 to 63;
// word1 holds the four stick values, 16 bits each. The sequence is odd while a writer changes the
// words (a seqlock), so that a reader that sees an even sequence twice, with the words between,
// has all members of one change.
typedef struct gamepad_slot_t {
    _Atomic(uint64_t) sequence;
    _Atomic(uint64_t) word0;
    _Atomic(uint64_t) word1;
} gamepad_slot_t;

// The input state of the process: a singleton (C-0010 section 3).
//
// writers_mutex serializes the writers of the slots. wake_mutex guards wake and wake_data, and a
// producer holds it across the call of the wake function, which is what makes set_wake wait for a
// running call. The queue's memory is allocated once and kept until the process ends, because a
// thread that submits during pp_shutdown could still be inside it.
static struct {
    pthread_mutex_t writers_mutex;
    gamepad_slot_t slots[PP_INPUT_GAMEPAD_SLOTS];

    pp_queue_t queue;
    pthread_mutex_t wake_mutex;
    pp_input_wake_t wake;
    void *wake_data;
    // Whether a wake function is set, which lets a producer discard without taking a lock.
    _Atomic(bool) has_consumer;
    // Set by the producer that wakes, so that set_wake from inside the function is refused instead
    // of waiting for itself. The thread is written before the flag.
    _Atomic(bool) in_wake;
    _Atomic(pthread_t) wake_thread;
    // Whether a wake went out since the last drain began.
    _Atomic(bool) woken;
    // How far the consumer has read, as the last drain left it, for the producers.
    _Atomic(uint64_t) read_position;
    // The motion that is summed outside the queue: x in the low half and y in the high one, 0 for
    // none. It comes after everything in the queue.
    _Atomic(uint64_t) summed_motion;
    // Events dropped and not yet reported, the position in the queue behind which the newest of
    // them would have been, which is written first, and whether this stretch of overflow has
    // logged.
    _Atomic(uint64_t) lost;
    _Atomic(uint64_t) gap;
    _Atomic(bool) overflow_logged;
} s_input = {
    .writers_mutex = PTHREAD_MUTEX_INITIALIZER,
    .wake_mutex = PTHREAD_MUTEX_INITIALIZER,
};

static uint64_t pack_word0(uint32_t packet, const pp_gamepad_state_t *state) {
    const uint64_t buttons =
        (uint64_t)state->buttons | (state->connected != 0U ? PP_SLOT_CONNECTED_BIT : 0U);
    return (uint64_t)packet | (buttons << 32U) | ((uint64_t)state->left_trigger << 48U) |
           ((uint64_t)state->right_trigger << 56U);
}

static uint64_t pack_word1(const pp_gamepad_state_t *state) {
    return (uint64_t)(uint16_t)state->left_x | ((uint64_t)(uint16_t)state->left_y << 16U) |
           ((uint64_t)(uint16_t)state->right_x << 32U) |
           ((uint64_t)(uint16_t)state->right_y << 48U);
}

static void unpack(uint64_t word0, uint64_t word1, pp_gamepad_state_t *state) {
    const uint64_t buttons = (word0 >> 32U) & 0xFFFFU;
    state->packet = (uint32_t)(word0 & 0xFFFFFFFFU);
    state->connected = (buttons & PP_SLOT_CONNECTED_BIT) != 0U ? 1U : 0U;
    state->buttons = (uint16_t)(buttons & ~PP_SLOT_CONNECTED_BIT);
    state->left_trigger = (uint8_t)((word0 >> 48U) & 0xFFU);
    state->right_trigger = (uint8_t)(word0 >> 56U);
    state->left_x = (int16_t)(uint16_t)(word1 & 0xFFFFU);
    state->left_y = (int16_t)(uint16_t)((word1 >> 16U) & 0xFFFFU);
    state->right_x = (int16_t)(uint16_t)((word1 >> 32U) & 0xFFFFU);
    state->right_y = (int16_t)(uint16_t)(word1 >> 48U);
}

// Writes a slot's new state, and raises its packet when anything differs. The caller holds
// writers_mutex, so the relaxed reads see the last write.
static void write_slot(gamepad_slot_t *slot, const pp_gamepad_state_t *state) {
    const uint64_t old0 = atomic_load_explicit(&slot->word0, memory_order_relaxed);
    const uint64_t old1 = atomic_load_explicit(&slot->word1, memory_order_relaxed);
    const uint32_t packet = (uint32_t)(old0 & 0xFFFFFFFFU);
    const uint64_t new1 = pack_word1(state);
    const uint64_t same_packet0 = pack_word0(packet, state);
    if (same_packet0 == old0 && new1 == old1) {
        return;
    }
    const uint64_t sequence = atomic_load_explicit(&slot->sequence, memory_order_relaxed);
    // The odd value comes first, and the words are release stores, so a reader that sees a new
    // word also sees the odd sequence or a later one when it checks again.
    atomic_store_explicit(&slot->sequence, sequence + 1U, memory_order_relaxed);
    atomic_store_explicit(&slot->word0, pack_word0(packet + 1U, state), memory_order_release);
    atomic_store_explicit(&slot->word1, new1, memory_order_release);
    atomic_store_explicit(&slot->sequence, sequence + 2U, memory_order_release);
}

void pp_input_read_gamepad(uint32_t slot, pp_gamepad_state_t *state) {
    if (slot >= (uint32_t)PP_INPUT_GAMEPAD_SLOTS) {
        memset(state, 0, sizeof *state);
        return;
    }
    const gamepad_slot_t *source = &s_input.slots[slot];
    for (uint32_t tries = 1U;; tries++) {
        // A writer that was preempted in the middle needs the processor to finish.
        if (tries % PP_SLOT_SPINS == 0U) {
            (void)sched_yield();
        }
        const uint64_t before = atomic_load_explicit(&source->sequence, memory_order_acquire);
        if ((before & 1U) != 0U) {
            continue;
        }
        const uint64_t word0 = atomic_load_explicit(&source->word0, memory_order_acquire);
        const uint64_t word1 = atomic_load_explicit(&source->word1, memory_order_acquire);
        if (atomic_load_explicit(&source->sequence, memory_order_acquire) == before) {
            unpack(word0, word1, state);
            return;
        }
    }
}

// Applies a valid gamepad event to its slot.
static void apply_gamepad(const pp_input_event_t *event) {
    pp_gamepad_state_t state;
    memset(&state, 0, sizeof state);
    state.connected = event->state;
    state.buttons = (uint16_t)event->code;
    state.left_trigger = (uint8_t)event->left_trigger;
    state.right_trigger = (uint8_t)event->right_trigger;
    state.left_x = (int16_t)event->x;
    state.left_y = (int16_t)event->y;
    state.right_x = (int16_t)event->right_x;
    state.right_y = (int16_t)event->right_y;
    (void)pthread_mutex_lock(&s_input.writers_mutex);
    write_slot(&s_input.slots[event->id], &state);
    (void)pthread_mutex_unlock(&s_input.writers_mutex);
}

// The checks of one event, which return a sentence that names the rule that it breaks, or NULL.
static bool in_range(int32_t value, int32_t low, int32_t high) {
    if (value < low || value > high) {
        return false;
    }
    return true;
}

static bool is_flag(uint32_t value) { return value <= 1U; }

static const char *check_gamepad(const pp_input_event_t *event) {
    if (event->id >= (uint32_t)PP_INPUT_GAMEPAD_SLOTS) {
        return "a gamepad's id is a slot from 0 to 3";
    }
    if (!is_flag(event->state)) {
        return "a gamepad's state is 0 or 1";
    }
    if ((event->code & ~(uint32_t)PP_PAD_ALL) != 0U) {
        return "a gamepad's code holds PP_PAD_ buttons only";
    }
    if (!in_range(event->x, INT16_MIN, INT16_MAX) || !in_range(event->y, INT16_MIN, INT16_MAX) ||
        !in_range(event->right_x, INT16_MIN, INT16_MAX) ||
        !in_range(event->right_y, INT16_MIN, INT16_MAX)) {
        return "a stick goes from -32768 to 32767";
    }
    if (event->left_trigger > 255U || event->right_trigger > 255U) {
        return "a trigger goes from 0 to 255";
    }
    if (event->state == 0U &&
        (event->code != 0U || event->x != 0 || event->y != 0 || event->right_x != 0 ||
         event->right_y != 0 || event->left_trigger != 0U || event->right_trigger != 0U)) {
        return "a gamepad that is gone carries zeroes";
    }
    return NULL;
}

// Whether the members of the event that no key, button, wheel or position uses are all 0.
static bool right_stick_and_triggers_unused(const pp_input_event_t *event) {
    if (event->right_x != 0 || event->right_y != 0 || event->left_trigger != 0U ||
        event->right_trigger != 0U) {
        return false;
    }
    return true;
}

static const char *check_key(const pp_input_event_t *event) {
    if (event->code < 1U || event->code > 0xFFFFU) {
        return "a key's code is a usage from 1 to 65535";
    }
    if (!is_flag(event->state)) {
        return "a key's state is 0 or 1";
    }
    if (event->id != 0U || event->x != 0 || event->y != 0 ||
        !right_stick_and_triggers_unused(event)) {
        return "a key uses code and state only";
    }
    return NULL;
}

static const char *check_mouse_move(const pp_input_event_t *event) {
    if (event->id != 0U || event->code != 0U || event->state != 0U ||
        !right_stick_and_triggers_unused(event)) {
        return "a mouse motion uses x and y only";
    }
    return NULL;
}

static const char *check_mouse_position(const pp_input_event_t *event) {
    if (!in_range(event->x, 0, PP_INPUT_POSITION_MAX) ||
        !in_range(event->y, 0, PP_INPUT_POSITION_MAX)) {
        return "a position goes from 0 to 65535";
    }
    if (event->id != 0U || event->code != 0U || event->state != 0U ||
        !right_stick_and_triggers_unused(event)) {
        return "a mouse position uses x and y only";
    }
    return NULL;
}

static const char *check_mouse_button(const pp_input_event_t *event) {
    if (event->code < (uint32_t)PP_MOUSE_LEFT || event->code > (uint32_t)PP_MOUSE_EXTRA_2) {
        return "a mouse button is from 1 to 5";
    }
    if (!is_flag(event->state)) {
        return "a mouse button's state is 0 or 1";
    }
    if (event->id != 0U || event->x != 0 || event->y != 0 ||
        !right_stick_and_triggers_unused(event)) {
        return "a mouse button uses code and state only";
    }
    return NULL;
}

static const char *check_mouse_wheel(const pp_input_event_t *event) {
    if (event->id != 0U || event->code != 0U || event->state != 0U ||
        !right_stick_and_triggers_unused(event)) {
        return "a wheel uses x and y only";
    }
    return NULL;
}

static const char *check_touch(const pp_input_event_t *event) {
    if (event->state < (uint32_t)PP_TOUCH_BEGAN || event->state > (uint32_t)PP_TOUCH_CANCELLED) {
        return "a touch's state is a phase from 1 to 4";
    }
    if (!in_range(event->x, 0, PP_INPUT_POSITION_MAX) ||
        !in_range(event->y, 0, PP_INPUT_POSITION_MAX)) {
        return "a touch position goes from 0 to 65535";
    }
    if (event->code != 0U || !right_stick_and_triggers_unused(event)) {
        return "a touch uses id, state, x and y only";
    }
    return NULL;
}

// Returns a sentence for the first rule that the event breaks, or NULL when it is valid.
static const char *check_event(const pp_input_event_t *event) {
    if (event->reserved != 0U) {
        return "reserved is 0";
    }
    switch (event->kind) {
    case PP_INPUT_GAMEPAD:
        return check_gamepad(event);
    case PP_INPUT_KEY:
        return check_key(event);
    case PP_INPUT_MOUSE_MOVE:
        return check_mouse_move(event);
    case PP_INPUT_MOUSE_POSITION:
        return check_mouse_position(event);
    case PP_INPUT_MOUSE_BUTTON:
        return check_mouse_button(event);
    case PP_INPUT_MOUSE_WHEEL:
        return check_mouse_wheel(event);
    case PP_INPUT_TOUCH:
        return check_touch(event);
    default:
        return "the kind is not known";
    }
}

// Copies the version-1 part of the event at an index of a batch whose events lie stride bytes
// apart. The stride need not be a multiple of the struct's alignment, so the copy goes through
// memcpy.
static void copy_event(const pp_input_event_t *events, uint32_t stride, uint32_t index,
                       pp_input_event_t *event) {
    memcpy(event, (const unsigned char *)events + ((size_t)index * stride), sizeof *event);
}

static pp_status_t check_batch(const pp_input_event_t *events, uint32_t count) {
    // Only struct_size first: the caller's struct may end before the rest of this version's.
    uint32_t stride = 0U;
    memcpy(&stride, events, sizeof stride);
    if (stride < (uint32_t)sizeof(pp_input_event_t)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_input_submit needs a struct_size of at least %u, not %u.",
                            (unsigned)sizeof(pp_input_event_t), (unsigned)stride);
    }
    for (uint32_t index = 0; index < count; index++) {
        pp_input_event_t event;
        copy_event(events, stride, index, &event);
        if (event.struct_size != stride) {
            return pp_error_set(PP_E_INVALID_ARGUMENT,
                                "pp_input_submit needs the same struct_size in every event: "
                                "event %u has %u, the first %u.",
                                (unsigned)index, (unsigned)event.struct_size, (unsigned)stride);
        }
        const char *rule = check_event(&event);
        if (rule != NULL) {
            return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_input_submit refused event %u: %s.",
                                (unsigned)index, rule);
        }
    }
    return PP_OK;
}

// Whether the thread that calls is inside the wake function.
static bool inside_wake(void) {
    return atomic_load(&s_input.in_wake) &&
           pthread_equal(atomic_load(&s_input.wake_thread), pthread_self()) != 0;
}

static void call_wake(void) {
    (void)pthread_mutex_lock(&s_input.wake_mutex);
    if (s_input.wake != NULL) {
        atomic_store(&s_input.wake_thread, pthread_self());
        atomic_store(&s_input.in_wake, true);
        s_input.wake(s_input.wake_data);
        atomic_store(&s_input.in_wake, false);
    }
    (void)pthread_mutex_unlock(&s_input.wake_mutex);
}

static uint64_t pack_motion(int32_t delta_x, int32_t delta_y) {
    return (uint64_t)(uint32_t)delta_x | ((uint64_t)(uint32_t)delta_y << 32U);
}

static int32_t add_clamped(int32_t value, int32_t delta) {
    const int64_t sum = (int64_t)value + delta;
    if (sum > INT32_MAX) {
        return INT32_MAX;
    }
    return sum < INT32_MIN ? INT32_MIN : (int32_t)sum;
}

static void unpack_motion(uint64_t motion, pp_input_event_t *event) {
    memset(event, 0, sizeof *event);
    event->struct_size = (uint32_t)sizeof *event;
    event->kind = PP_INPUT_MOUSE_MOVE;
    event->x = (int32_t)(uint32_t)(motion & 0xFFFFFFFFU);
    event->y = (int32_t)(uint32_t)(motion >> 32U);
}

// Adds a motion to the one that waits outside the queue.
static void sum_motion(int32_t delta_x, int32_t delta_y) {
    uint64_t old = atomic_load(&s_input.summed_motion);
    uint64_t sum = 0U;
    do {
        pp_input_event_t waiting;
        unpack_motion(old, &waiting);
        sum = pack_motion(add_clamped(waiting.x, delta_x), add_clamped(waiting.y, delta_y));
    } while (!atomic_compare_exchange_weak(&s_input.summed_motion, &old, sum));
}

// Puts a key, mouse or touch event behind the ones that came before it. Returns false when the
// queue is full, which never happens to motion.
static bool enqueue(const pp_input_event_t *event) {
    if (event->kind == (uint32_t)PP_INPUT_MOUSE_MOVE) {
        const uint64_t waiting = pp_queue_tail(&s_input.queue) -
                                 atomic_load_explicit(&s_input.read_position, memory_order_relaxed);
        if (waiting >= PP_MOTION_LIMIT || atomic_load(&s_input.summed_motion) != 0U) {
            sum_motion(event->x, event->y);
            return true;
        }
        if (!pp_queue_try_push(&s_input.queue, event)) {
            // Other threads filled the rest since the look.
            sum_motion(event->x, event->y);
        }
        return true;
    }
    const uint64_t motion = atomic_exchange(&s_input.summed_motion, 0U);
    if (motion != 0U) {
        pp_input_event_t summed;
        unpack_motion(motion, &summed);
        if (!pp_queue_try_push(&s_input.queue, &summed)) {
            // The event is refused too, or it would overtake the motion that came before it.
            sum_motion(summed.x, summed.y);
            return false;
        }
    }
    return pp_queue_push(&s_input.queue, event);
}

// Notes an event that the full queue refused, where it would have been, and logs the first of a
// stretch. The position is written before the count, so a drain that sees the count sees a position
// that is at least this one.
static void note_dropped(void) {
    const uint64_t position = pp_queue_tail(&s_input.queue);
    uint64_t gap = atomic_load(&s_input.gap);
    while (gap < position && !atomic_compare_exchange_weak(&s_input.gap, &gap, position)) {
    }
    (void)atomic_fetch_add(&s_input.lost, 1U);
    if (!atomic_exchange(&s_input.overflow_logged, true)) {
        (void)pp_log(PP_LOG_WARNING,
                     "The input queue is full, so the newest key, mouse and touch events are "
                     "dropped until the program reads some.");
    }
}

PP_EXPORT pp_status_t pp_input_submit(const pp_input_event_t *events, uint32_t count,
                                      uint32_t *dropped) {
    pp_error_clear();
    if (dropped != NULL) {
        *dropped = 0U;
    }
    if (!pp_host_is_running()) {
        return pp_error_set(PP_E_NOT_INITIALIZED,
                            "pp_input_submit needs a running host: call pp_init first.");
    }
    if (count > (uint32_t)PP_INPUT_MAX_BATCH) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_input_submit takes at most %d events.",
                            PP_INPUT_MAX_BATCH);
    }
    if (count == 0U) {
        return PP_OK;
    }
    if (events == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_input_submit needs events for a count.");
    }
    const pp_status_t checked = check_batch(events, count);
    if (checked != PP_OK) {
        return checked;
    }

    uint32_t stride = 0U;
    memcpy(&stride, events, sizeof stride);
    const bool consumer = atomic_load_explicit(&s_input.has_consumer, memory_order_acquire);
    uint32_t pushed = 0U;
    uint32_t refused = 0U;
    for (uint32_t index = 0; index < count; index++) {
        pp_input_event_t event;
        copy_event(events, stride, index, &event);
        if (event.kind == (uint32_t)PP_INPUT_GAMEPAD) {
            apply_gamepad(&event);
        } else if (consumer) {
            event.struct_size = (uint32_t)sizeof(pp_input_event_t);
            if (enqueue(&event)) {
                pushed++;
            } else {
                refused++;
                note_dropped();
            }
        }
    }

    // A refusal also wakes: the consumer must come to take the count of what is missing, which
    // could be all of this batch if it emptied the queue a moment after the push failed.
    if ((pushed > 0U || refused > 0U) && !atomic_exchange(&s_input.woken, true)) {
        call_wake();
    }
    if (dropped != NULL) {
        *dropped = refused;
    }
    return PP_OK;
}

pp_status_t pp_input_set_wake(pp_input_wake_t wake, void *user_data) {
    if (inside_wake()) {
        return PP_E_BUSY;
    }
    (void)pthread_mutex_lock(&s_input.wake_mutex);
    atomic_store_explicit(&s_input.has_consumer, false, memory_order_release);
    s_input.wake = wake;
    s_input.wake_data = user_data;
    // What the old consumer left, and what was counted for it, is not the new one's.
    pp_input_event_t discarded;
    while (s_input.queue.capacity != 0U && pp_queue_pop(&s_input.queue, &discarded)) {
    }
    atomic_store(&s_input.read_position,
                 s_input.queue.capacity != 0U ? pp_queue_head(&s_input.queue) : 0U);
    atomic_store(&s_input.summed_motion, 0U);
    (void)atomic_exchange(&s_input.lost, 0U);
    atomic_store(&s_input.overflow_logged, false);
    atomic_store(&s_input.woken, false);
    atomic_store_explicit(&s_input.has_consumer, wake != NULL, memory_order_release);
    (void)pthread_mutex_unlock(&s_input.wake_mutex);
    return PP_OK;
}

// Takes the count of dropped events once everything that was queued before the newest of them is
// out, and returns 0 until then.
static uint64_t take_lost(void) {
    if (atomic_load(&s_input.lost) == 0U ||
        pp_queue_head(&s_input.queue) < atomic_load(&s_input.gap)) {
        return 0U;
    }
    const uint64_t lost = atomic_exchange(&s_input.lost, 0U);
    // A drop between the two looks moved the gap on before it raised the count.
    if (pp_queue_head(&s_input.queue) < atomic_load(&s_input.gap)) {
        (void)atomic_fetch_add(&s_input.lost, lost);
        return 0U;
    }
    return lost;
}

// Takes the summed motion after a pop that gave nothing, and returns how many events that makes. A
// pop also fails when a producer has claimed the next place and not filled it. Events may wait
// behind that place, and the sum belongs after them, so it stays for the drain that the producer's
// wake brings.
static uint32_t take_summed_motion(pp_input_event_t *event) {
    const uint64_t head = pp_queue_head(&s_input.queue);
    if (head != pp_queue_tail(&s_input.queue)) {
        return 0U;
    }
    // Known before the sum is taken, so that newer motion goes into the empty queue again.
    atomic_store_explicit(&s_input.read_position, head, memory_order_relaxed);
    const uint64_t motion = atomic_exchange(&s_input.summed_motion, 0U);
    if (motion == 0U) {
        return 0U;
    }
    unpack_motion(motion, event);
    return 1U;
}

uint32_t pp_input_drain(pp_input_event_t *events, uint32_t capacity, uint32_t *lost) {
    *lost = 0U;
    if (s_input.queue.capacity == 0U || capacity == 0U) {
        return 0U;
    }
    // Before the look into the queue: an event that arrives after the look finds the flag clear
    // and wakes the consumer again.
    atomic_store(&s_input.woken, false);
    uint32_t taken = 0U;
    uint64_t missing = take_lost();
    while (missing == 0U && taken < capacity) {
        if (!pp_queue_pop(&s_input.queue, &events[taken])) {
            taken += take_summed_motion(&events[taken]);
            break;
        }
        taken++;
        missing = take_lost();
    }
    atomic_store_explicit(&s_input.read_position, pp_queue_head(&s_input.queue),
                          memory_order_relaxed);
    if (taken > 0U) {
        atomic_store(&s_input.overflow_logged, false);
    }
    *lost = missing > UINT32_MAX ? UINT32_MAX : (uint32_t)missing;
    return taken;
}

pp_status_t pp_input_start(void) {
    if (s_input.queue.capacity != 0U) {
        return PP_OK;
    }
    return pp_queue_init(&s_input.queue, (uint32_t)PP_INPUT_QUEUE_CAPACITY,
                         (uint32_t)sizeof(pp_input_event_t));
}

void pp_input_stop(void) {
    (void)pp_input_set_wake(NULL, NULL);
    (void)pthread_mutex_lock(&s_input.writers_mutex);
    const pp_gamepad_state_t gone = {0};
    for (uint32_t slot = 0; slot < (uint32_t)PP_INPUT_GAMEPAD_SLOTS; slot++) {
        write_slot(&s_input.slots[slot], &gone);
    }
    (void)pthread_mutex_unlock(&s_input.writers_mutex);
}
