// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// M6.1: the input group of paneport/input.h and the functions of input_state.h that the Wine
// fork's side calls (docs/design/input.md section 3): validation, the queue with its producers,
// overflow and wake-ups, and the gamepad slots under concurrent writers, which the tsan preset
// checks.

#include <dlfcn.h>
#include <limits.h>
#include <pthread.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

#include "input_state.h"
#include "paneport/host.h"
#include "paneport/input.h"
#include "paneport/session.h"
#include "paneport/testing.h"
#include "paneport/wine_bridge.h"
#include "pp_check.h"
#include "test_support.h"
#include "wine_session.h"

#ifndef FAKE_FORK_PATH
#error "CMake passes the path of the fake fork's module as FAKE_FORK_PATH."
#endif

enum {
    DRAIN_CAPACITY = 256,
    PRODUCERS = 4,
    EVENTS_PER_PRODUCER = 3000,
};

static pp_input_event_t make_event(uint32_t kind) {
    pp_input_event_t event;
    memset(&event, 0, sizeof event);
    event.struct_size = (uint32_t)sizeof event;
    event.kind = kind;
    return event;
}

static pp_input_event_t key_event(uint32_t code, uint32_t state) {
    pp_input_event_t event = make_event(PP_INPUT_KEY);
    event.code = code;
    event.state = state;
    return event;
}

static pp_input_event_t move_event(int32_t x, int32_t y) {
    pp_input_event_t event = make_event(PP_INPUT_MOUSE_MOVE);
    event.x = x;
    event.y = y;
    return event;
}

static pp_input_event_t pad_event(uint32_t slot, uint32_t buttons) {
    pp_input_event_t event = make_event(PP_INPUT_GAMEPAD);
    event.id = slot;
    event.state = 1U;
    event.code = buttons;
    return event;
}

static pp_status_t submit_one(const pp_input_event_t *event, uint32_t *dropped) {
    return pp_input_submit(event, 1U, dropped);
}

// A wake function's state: how often it ran.
typedef struct wake_count_t {
    _Atomic(uint64_t) calls;
} wake_count_t;

static void count_wake(void *user_data) {
    wake_count_t *count = user_data;
    (void)atomic_fetch_add(&count->calls, 1U);
}

// Drains until nothing is left and returns how many events came, adding what was lost.
static uint32_t drain_all(pp_input_event_t *events, uint32_t capacity, uint32_t *lost) {
    uint32_t total = 0U;
    *lost = 0U;
    for (;;) {
        uint32_t lost_now = 0U;
        const uint32_t taken = pp_input_drain(&events[total], capacity - total, &lost_now);
        *lost += lost_now;
        total += taken;
        if (taken == 0U && lost_now == 0U) {
            return total;
        }
    }
}

static void expect_empty(void) {
    pp_input_event_t events[4];
    uint32_t lost = 0U;
    PP_CHECK_EQUAL(drain_all(events, 4U, &lost), 0U);
    PP_CHECK_EQUAL(lost, 0U);
}

static pp_gamepad_state_t read_pad(uint32_t slot) {
    pp_gamepad_state_t state;
    pp_input_read_gamepad(slot, &state);
    return state;
}

// Events that break one rule each, and the batch rules. Each is refused with
// PP_E_INVALID_ARGUMENT and leaves the queue and the slots as they were.
typedef struct invalid_case_t {
    const char *name;
    pp_input_event_t event;
} invalid_case_t;

static pp_input_event_t with_state(pp_input_event_t event, uint32_t state) {
    event.state = state;
    return event;
}

static pp_input_event_t with_code(pp_input_event_t event, uint32_t code) {
    event.code = code;
    return event;
}

static pp_input_event_t with_id(pp_input_event_t event, uint32_t id) {
    event.id = id;
    return event;
}

static pp_input_event_t with_xy(pp_input_event_t event, int32_t x, int32_t y) {
    event.x = x;
    event.y = y;
    return event;
}

static pp_input_event_t with_right(pp_input_event_t event, int32_t x, int32_t y) {
    event.right_x = x;
    event.right_y = y;
    return event;
}

static pp_input_event_t with_triggers(pp_input_event_t event, uint32_t left, uint32_t right) {
    event.left_trigger = left;
    event.right_trigger = right;
    return event;
}

static pp_input_event_t with_reserved(pp_input_event_t event, uint32_t reserved) {
    event.reserved = reserved;
    return event;
}

static void invalid_arguments(void) {
    wake_count_t count = {0};
    PP_CHECK_EQUAL(pp_input_submit(NULL, 0U, NULL), PP_E_NOT_INITIALIZED);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_input_set_wake(count_wake, &count), PP_OK);

    const pp_input_event_t pad = pad_event(0U, PP_PAD_A);
    const pp_input_event_t gone = with_state(pad_event(0U, 0U), 0U);
    const pp_input_event_t key = key_event(4U, 1U);
    const pp_input_event_t position = make_event(PP_INPUT_MOUSE_POSITION);
    const pp_input_event_t button =
        with_state(with_code(make_event(PP_INPUT_MOUSE_BUTTON), 1U), 1U);
    const pp_input_event_t touch = with_state(make_event(PP_INPUT_TOUCH), PP_TOUCH_BEGAN);
    const invalid_case_t cases[] = {
        {"kind 0", make_event(0U)},
        {"kind 8", make_event(8U)},
        {"slot 4", pad_event(4U, 0U)},
        {"buttons outside PP_PAD_ALL", pad_event(0U, 0x0400U)},
        {"pad state 2", with_state(pad, 2U)},
        {"left x above range", with_xy(pad, 32768, 0)},
        {"left y below range", with_xy(pad, 0, -32769)},
        {"right x above range", with_right(pad, 40000, 0)},
        {"right y below range", with_right(pad, 0, -40000)},
        {"left trigger above 255", with_triggers(pad, 256U, 0U)},
        {"right trigger above 255", with_triggers(pad, 0U, 256U)},
        {"gone with a button", with_code(gone, PP_PAD_A)},
        {"gone with a stick", with_xy(gone, 1, 0)},
        {"gone with a right stick", with_right(gone, 0, 1)},
        {"gone with a trigger", with_triggers(gone, 0U, 1U)},
        {"key usage 0", with_code(key, 0U)},
        {"key usage above 0xFFFF", with_code(key, 0x10000U)},
        {"key state 2", with_state(key, 2U)},
        {"key with x", with_xy(key, 1, 0)},
        {"key with id", with_id(key, 1U)},
        {"key with a trigger", with_triggers(key, 1U, 0U)},
        {"motion with a code", with_code(move_event(1, 1), 1U)},
        {"motion with a state", with_state(move_event(1, 1), 1U)},
        {"motion with right_x", with_right(move_event(1, 1), 1, 0)},
        {"position x above range", with_xy(position, 65536, 0)},
        {"position y below zero", with_xy(position, 0, -1)},
        {"position with a code", with_code(position, 1U)},
        {"button 0", with_code(button, 0U)},
        {"button 6", with_code(button, 6U)},
        {"button state 2", with_state(button, 2U)},
        {"button with y", with_xy(button, 0, 1)},
        {"wheel with a state", with_state(make_event(PP_INPUT_MOUSE_WHEEL), 1U)},
        {"wheel with an id", with_id(make_event(PP_INPUT_MOUSE_WHEEL), 1U)},
        {"touch phase 0", with_state(touch, 0U)},
        {"touch phase 5", with_state(touch, 5U)},
        {"touch x above range", with_xy(touch, 65536, 0)},
        {"touch with a code", with_code(touch, 1U)},
        {"reserved in a key", with_reserved(key, 1U)},
        {"reserved in a pad", with_reserved(pad, 1U)},
    };

    for (size_t index = 0; index < sizeof cases / sizeof cases[0]; index++) {
        uint32_t dropped = 99U;
        const pp_status_t status = submit_one(&cases[index].event, &dropped);
        if (status != PP_E_INVALID_ARGUMENT) {
            (void)fprintf(stderr, "case \"%s\" gave %d\n", cases[index].name, (int)status);
        }
        PP_CHECK_EQUAL(status, PP_E_INVALID_ARGUMENT);
        PP_CHECK_EQUAL(dropped, 0U);
        PP_CHECK(strlen(pp_last_error()) > 0U);
    }
    expect_empty();
    PP_CHECK_EQUAL(read_pad(0U).packet, 0U);
    PP_CHECK_EQUAL(atomic_load(&count.calls), 0U);

    // The batch rules.
    const pp_input_event_t good = key_event(4U, 1U);
    PP_CHECK_EQUAL(pp_input_submit(NULL, 1U, NULL), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_input_submit(NULL, 0U, NULL), PP_OK);
    PP_CHECK_EQUAL(pp_input_submit(&good, 0U, NULL), PP_OK);
    pp_input_event_t big[PP_INPUT_MAX_BATCH + 1];
    for (size_t index = 0; index < PP_INPUT_MAX_BATCH + 1; index++) {
        big[index] = good;
    }
    PP_CHECK_EQUAL(pp_input_submit(big, PP_INPUT_MAX_BATCH + 1U, NULL), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_input_submit(big, PP_INPUT_MAX_BATCH, NULL), PP_OK);
    PP_CHECK(strlen(pp_last_error()) == 0U);

    pp_input_event_t pair[2] = {good, good};
    pair[0].struct_size = (uint32_t)sizeof(pp_input_event_t) - 4U;
    pair[1].struct_size = pair[0].struct_size;
    PP_CHECK_EQUAL(pp_input_submit(pair, 2U, NULL), PP_E_INVALID_ARGUMENT);
    pair[0].struct_size = 0U;
    pair[1].struct_size = 0U;
    PP_CHECK_EQUAL(pp_input_submit(pair, 2U, NULL), PP_E_INVALID_ARGUMENT);
    // Nothing past a struct that is too small is read, which the address sanitizer checks.
    const uint32_t small_size = (uint32_t)sizeof small_size;
    void *small = malloc(sizeof small_size);
    PP_CHECK(small != NULL);
    memcpy(small, &small_size, sizeof small_size);
    PP_CHECK_EQUAL(pp_input_submit(small, 1U, NULL), PP_E_INVALID_ARGUMENT);
    free(small);
    pair[0] = good;
    pair[1] = good;
    pair[1].struct_size = (uint32_t)sizeof(pp_input_event_t) + 8U;
    PP_CHECK_EQUAL(pp_input_submit(pair, 2U, NULL), PP_E_INVALID_ARGUMENT);

    pp_input_event_t events[DRAIN_CAPACITY];
    uint32_t lost = 0U;
    PP_CHECK_EQUAL(drain_all(events, DRAIN_CAPACITY, &lost), PP_INPUT_MAX_BATCH);

    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK_EQUAL(submit_one(&good, NULL), PP_E_NOT_INITIALIZED);
    PP_CHECK(strstr(pp_last_error(), "pp_init") != NULL);
}

static void one_invalid_event_takes_none(void) {
    pp_start_host(NULL);
    wake_count_t count = {0};
    PP_CHECK_EQUAL(pp_input_set_wake(count_wake, &count), PP_OK);

    pp_input_event_t batch[4] = {
        key_event(4U, 1U),
        pad_event(1U, PP_PAD_B),
        move_event(3, 4),
        key_event(0U, 1U),
    };
    uint32_t dropped = 7U;
    PP_CHECK_EQUAL(pp_input_submit(batch, 4U, &dropped), PP_E_INVALID_ARGUMENT);
    PP_CHECK(strstr(pp_last_error(), "event 3") != NULL);
    PP_CHECK_EQUAL(dropped, 0U);
    expect_empty();
    PP_CHECK_EQUAL(read_pad(1U).packet, 0U);
    PP_CHECK_EQUAL(read_pad(1U).connected, 0U);
    PP_CHECK_EQUAL(atomic_load(&count.calls), 0U);

    // The same batch without the invalid event goes through whole.
    PP_CHECK_EQUAL(pp_input_submit(batch, 3U, &dropped), PP_OK);
    pp_input_event_t events[8];
    uint32_t lost = 0U;
    PP_CHECK_EQUAL(drain_all(events, 8U, &lost), 2U);
    PP_CHECK_EQUAL(read_pad(1U).buttons, PP_PAD_B);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void events_pass_through_intact(void) {
    pp_start_host(NULL);
    wake_count_t count = {0};
    PP_CHECK_EQUAL(pp_input_set_wake(count_wake, &count), PP_OK);

    pp_input_event_t sent[8];
    sent[0] = key_event(0xE7U, 1U);
    sent[0].time_ns = UINT64_C(0x123456789ABCDEF0);
    sent[1] = move_event(-5, 7);
    sent[1].time_ns = 11U;
    sent[2] = make_event(PP_INPUT_MOUSE_POSITION);
    sent[2].x = 65535;
    sent[2].y = 0;
    sent[3] = make_event(PP_INPUT_MOUSE_BUTTON);
    sent[3].code = PP_MOUSE_EXTRA_2;
    sent[3].state = 1U;
    sent[4] = make_event(PP_INPUT_MOUSE_WHEEL);
    sent[4].x = -120;
    sent[4].y = 240;
    sent[5] = make_event(PP_INPUT_TOUCH);
    sent[5].id = 9U;
    sent[5].state = PP_TOUCH_MOVED;
    sent[5].x = 1234;
    sent[5].y = 54321;
    sent[6] = key_event(4U, 0U);
    sent[7] = move_event(INT32_MIN, INT32_MAX);

    uint32_t dropped = 5U;
    PP_CHECK_EQUAL(pp_input_submit(sent, 8U, &dropped), PP_OK);
    PP_CHECK_EQUAL(dropped, 0U);
    PP_CHECK_EQUAL(atomic_load(&count.calls), 1U);

    pp_input_event_t got[8];
    uint32_t lost = 0U;
    PP_CHECK_EQUAL(drain_all(got, 8U, &lost), 8U);
    PP_CHECK_EQUAL(lost, 0U);
    PP_CHECK(memcmp(got, sent, sizeof sent) == 0);

    // A caller of a later version, whose events are larger, is read by the version-1 part, and the
    // queue keeps the host's own size.
    // The union gives the bytes the alignment of an event, so that the batch needs no cast.
    union {
        pp_input_event_t first;
        unsigned char bytes[3][72];
    } wide;
    memset(&wide, 0xEE, sizeof wide);
    for (size_t index = 0; index < 3U; index++) {
        pp_input_event_t event = key_event(10U + (uint32_t)index, 1U);
        event.struct_size = sizeof wide.bytes[0];
        memcpy(wide.bytes[index], &event, sizeof event);
    }
    PP_CHECK_EQUAL(pp_input_submit(&wide.first, 3U, NULL), PP_OK);
    PP_CHECK_EQUAL(drain_all(got, 8U, &lost), 3U);
    for (uint32_t index = 0U; index < 3U; index++) {
        PP_CHECK_EQUAL(got[index].struct_size, sizeof(pp_input_event_t));
        PP_CHECK_EQUAL(got[index].code, 10U + index);
        PP_CHECK_EQUAL(got[index].reserved, 0U);
    }
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// What the producers and the consumer of the concurrent cases share. The consumer sleeps on
// the condition until the wake function says that it has something to take, and gives up after
// a minute, which fails the case.
typedef struct stream_t {
    pthread_mutex_t mutex;
    pthread_cond_t woken;
    bool signalled;
    _Atomic(uint64_t) wakes;
    _Atomic(uint64_t) retries;
    uint64_t lost;
    uint32_t next[PRODUCERS];
    uint64_t received;
    bool use_wake;
} stream_t;

static void signal_wake(void *user_data) {
    stream_t *stream = user_data;
    (void)atomic_fetch_add(&stream->wakes, 1U);
    (void)pthread_mutex_lock(&stream->mutex);
    stream->signalled = true;
    (void)pthread_cond_signal(&stream->woken);
    (void)pthread_mutex_unlock(&stream->mutex);
}

// A producer sends its events one at a time as turns of the wheel: x is its own number and y a
// counter. An event that the full queue drops is sent again, so every event arrives once.
static void *produce(void *argument) {
    pp_thread_argument_t *self = argument;
    stream_t *stream = self->context;
    for (int32_t sequence = 0; sequence < EVENTS_PER_PRODUCER; sequence++) {
        const pp_input_event_t event =
            with_xy(make_event(PP_INPUT_MOUSE_WHEEL), (int32_t)self->number, sequence);
        uint32_t dropped = 1U;
        while (dropped != 0U) {
            PP_CHECK_EQUAL(submit_one(&event, &dropped), PP_OK);
            if (dropped != 0U) {
                (void)atomic_fetch_add(&stream->retries, 1U);
                pp_sleep_milliseconds(1);
            }
        }
    }
    return NULL;
}

// Checks events against the per-producer counters.
static void take_events(stream_t *stream, const pp_input_event_t *events, uint32_t count) {
    for (uint32_t index = 0U; index < count; index++) {
        PP_CHECK_EQUAL(events[index].kind, PP_INPUT_MOUSE_WHEEL);
        PP_CHECK(events[index].x >= 0 && events[index].x < PRODUCERS);
        const uint32_t producer = (uint32_t)events[index].x;
        PP_CHECK_EQUAL(events[index].y, stream->next[producer]);
        stream->next[producer]++;
        stream->received++;
    }
}

// Runs the producers against one consumer and checks that every event came once, intact and in
// the order of its producer. With use_wake the consumer sleeps between wakes; without, it polls.
static void run_stream(bool use_wake) {
    pp_start_host(NULL);
    stream_t stream = {
        .mutex = PTHREAD_MUTEX_INITIALIZER,
        .woken = PTHREAD_COND_INITIALIZER,
        .use_wake = use_wake,
    };
    PP_CHECK_EQUAL(pp_input_set_wake(signal_wake, &stream), PP_OK);

    pthread_t threads[PRODUCERS];
    pp_thread_argument_t arguments[PRODUCERS];
    pp_start_threads(threads, arguments, PRODUCERS, produce, &stream);

    const uint64_t total = (uint64_t)PRODUCERS * EVENTS_PER_PRODUCER;
    pp_input_event_t events[DRAIN_CAPACITY];
    int idle_rounds = 0;
    while (stream.received < total) {
        if (use_wake) {
            struct timespec deadline;
            PP_CHECK_EQUAL(clock_gettime(CLOCK_REALTIME, &deadline), 0);
            deadline.tv_sec += 60;
            (void)pthread_mutex_lock(&stream.mutex);
            while (!stream.signalled) {
                PP_CHECK_EQUAL(pthread_cond_timedwait(&stream.woken, &stream.mutex, &deadline), 0);
            }
            stream.signalled = false;
            (void)pthread_mutex_unlock(&stream.mutex);
        }
        // Drain until nothing is left, as the fork's driver does.
        for (;;) {
            uint32_t lost = 0U;
            const uint32_t taken = pp_input_drain(events, DRAIN_CAPACITY, &lost);
            take_events(&stream, events, taken);
            stream.lost += lost;
            if (taken == 0U && lost == 0U) {
                break;
            }
        }
        if (!use_wake) {
            pp_sleep_milliseconds(1);
            idle_rounds++;
            PP_CHECK(idle_rounds < 600000);
        }
    }
    pp_join_threads(threads, PRODUCERS);
    for (uint32_t producer = 0U; producer < PRODUCERS; producer++) {
        PP_CHECK_EQUAL(stream.next[producer], EVENTS_PER_PRODUCER);
    }
    // A refusal can come after the last event that it delayed was taken.
    uint32_t lost_at_the_end = 0U;
    PP_CHECK_EQUAL(drain_all(events, DRAIN_CAPACITY, &lost_at_the_end), 0U);
    PP_CHECK_EQUAL(stream.lost + lost_at_the_end, atomic_load(&stream.retries));
    PP_CHECK(atomic_load(&stream.wakes) > 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// What the producers of the motion case send: motion, with a key after every eighth one. Each
// producer has its own step and its own key, whose state alternates.
enum { MOTIONS_PER_PRODUCER = 40000, MOTIONS_PER_KEY = 8 };

static void *produce_motion(void *argument) {
    pp_thread_argument_t *self = argument;
    stream_t *stream = self->context;
    const pp_input_event_t motion = move_event((int32_t)self->number + 1, -1);
    uint32_t keys = 0U;
    for (int32_t sequence = 1; sequence <= MOTIONS_PER_PRODUCER; sequence++) {
        uint32_t dropped = 1U;
        PP_CHECK_EQUAL(submit_one(&motion, &dropped), PP_OK);
        PP_CHECK_EQUAL(dropped, 0U);
        if (sequence % MOTIONS_PER_KEY != 0) {
            continue;
        }
        const pp_input_event_t key = key_event(self->number + 1U, keys % 2U);
        keys++;
        for (;;) {
            PP_CHECK_EQUAL(submit_one(&key, &dropped), PP_OK);
            if (dropped == 0U) {
                break;
            }
            (void)atomic_fetch_add(&stream->retries, 1U);
            pp_sleep_milliseconds(1);
        }
    }
    return NULL;
}

// Several producers of motion against a consumer that falls behind, so that the motion is summed
// and the sum is taken by producers and by the consumer at the same time. The motion must add up,
// and each producer's keys must come once and in order. Where one producer's motion lies between
// another's keys is not checked, because the sum is one for all.
static void summed_motion_adds_up_under_contention(void) {
    pp_start_host(NULL);
    stream_t stream = {.mutex = PTHREAD_MUTEX_INITIALIZER, .woken = PTHREAD_COND_INITIALIZER};
    PP_CHECK_EQUAL(pp_input_set_wake(signal_wake, &stream), PP_OK);
    pthread_t threads[PRODUCERS];
    pp_thread_argument_t arguments[PRODUCERS];
    pp_start_threads(threads, arguments, PRODUCERS, produce_motion, &stream);

    // The first key that the full queue refuses says that motion has been summed.
    for (int round = 0; atomic_load(&stream.retries) == 0U; round++) {
        PP_CHECK(round < 60000);
        pp_sleep_milliseconds(1);
    }

    const uint64_t keys = (uint64_t)PRODUCERS * (MOTIONS_PER_PRODUCER / MOTIONS_PER_KEY);
    int64_t steps_x = MOTIONS_PER_PRODUCER * (int64_t)(PRODUCERS * (PRODUCERS + 1) / 2);
    int64_t steps_y = -(int64_t)MOTIONS_PER_PRODUCER * PRODUCERS;
    uint64_t motions = 0U;
    pp_input_event_t events[DRAIN_CAPACITY];
    for (int round = 0; stream.received < keys || steps_y != 0; round++) {
        PP_CHECK(round < 600000);
        uint32_t lost = 0U;
        const uint32_t taken = pp_input_drain(events, DRAIN_CAPACITY, &lost);
        stream.lost += lost;
        for (uint32_t index = 0U; index < taken; index++) {
            if (events[index].kind == (uint32_t)PP_INPUT_MOUSE_MOVE) {
                steps_x -= events[index].x;
                steps_y -= events[index].y;
                motions++;
                continue;
            }
            PP_CHECK_EQUAL(events[index].kind, PP_INPUT_KEY);
            PP_CHECK(events[index].code >= 1U && events[index].code <= PRODUCERS);
            uint32_t *next = &stream.next[events[index].code - 1U];
            PP_CHECK_EQUAL(events[index].state, *next % 2U);
            (*next)++;
            stream.received++;
        }
        if (taken == 0U && lost == 0U) {
            pp_sleep_milliseconds(1);
        }
    }
    pp_join_threads(threads, PRODUCERS);
    PP_CHECK_EQUAL(steps_x, 0);
    PP_CHECK_EQUAL(stream.received, keys);
    PP_CHECK(motions < (uint64_t)MOTIONS_PER_PRODUCER * PRODUCERS);
    uint32_t lost_at_the_end = 0U;
    PP_CHECK_EQUAL(drain_all(events, DRAIN_CAPACITY, &lost_at_the_end), 0U);
    PP_CHECK_EQUAL(stream.lost + lost_at_the_end, atomic_load(&stream.retries));
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void producers_arrive_once_in_order(void) { run_stream(false); }

static void wake_leaves_no_event_unseen(void) { run_stream(true); }

// The log lines that the overflow cases look for.
typedef struct warnings_t {
    _Atomic(uint64_t) full;
    _Atomic(uint64_t) marker;
} warnings_t;

static void count_warning(const pp_log_line_t *line, void *user_data) {
    warnings_t *warnings = user_data;
    if (strstr(line->text, "input queue is full") != NULL) {
        PP_CHECK_EQUAL(line->level, PP_LOG_WARNING);
        (void)atomic_fetch_add(&warnings->full, 1U);
    }
    if (strstr(line->text, "input marker") != NULL) {
        (void)atomic_fetch_add(&warnings->marker, 1U);
    }
}

// Waits until the log has delivered everything logged before now.
static void flush_log(warnings_t *warnings, uint64_t marker) {
    PP_CHECK_EQUAL(pp_test_log(PP_LOG_INFO, "input marker"), PP_OK);
    pp_wait_for_count(&warnings->marker, marker);
}

static void overflow_is_counted_and_reported(void) {
    pp_start_host(NULL);
    warnings_t warnings = {0};
    PP_CHECK_EQUAL(pp_set_log_callback(count_warning, &warnings), PP_OK);
    wake_count_t count = {0};
    PP_CHECK_EQUAL(pp_input_set_wake(count_wake, &count), PP_OK);

    // 1300 events in batches of 100, then a gamepad event that the full queue does not affect.
    pp_input_event_t batch[100];
    for (uint32_t index = 0U; index < 100U; index++) {
        batch[index] = key_event(index + 1U, 1U);
    }
    uint32_t dropped_total = 0U;
    for (int round = 0; round < 13; round++) {
        uint32_t dropped = 0U;
        PP_CHECK_EQUAL(pp_input_submit(batch, 100U, &dropped), PP_OK);
        dropped_total += dropped;
    }
    const pp_input_event_t pad = pad_event(0U, PP_PAD_X);
    uint32_t dropped = 9U;
    PP_CHECK_EQUAL(submit_one(&pad, &dropped), PP_OK);
    PP_CHECK_EQUAL(dropped, 0U);
    PP_CHECK_EQUAL(dropped_total, 1300U - PP_INPUT_QUEUE_CAPACITY);

    flush_log(&warnings, 1U);
    PP_CHECK_EQUAL(atomic_load(&warnings.full), 1U);

    // The oldest events stay, and the newest were dropped. The drains say so only when they have
    // given out everything that came before the gap: an earlier report would have the driver let go
    // of keys that the rest of the queue then presses again for good.
    pp_input_event_t events[DRAIN_CAPACITY];
    uint32_t lost = 5U;
    PP_CHECK_EQUAL(pp_input_drain(events, DRAIN_CAPACITY, &lost), DRAIN_CAPACITY);
    PP_CHECK_EQUAL(lost, 0U);
    PP_CHECK_EQUAL(events[0].code, 1U);
    // An event that finds room again comes after the gap.
    const pp_input_event_t later = key_event(500U, 1U);
    PP_CHECK_EQUAL(submit_one(&later, &dropped), PP_OK);
    PP_CHECK_EQUAL(dropped, 0U);
    uint32_t taken = DRAIN_CAPACITY;
    while (lost == 0U) {
        const uint32_t now = pp_input_drain(events, DRAIN_CAPACITY - 1U, &lost);
        PP_CHECK(now > 0U);
        PP_CHECK(events[now - 1U].code <= 100U);
        taken += now;
    }
    PP_CHECK_EQUAL(taken, PP_INPUT_QUEUE_CAPACITY);
    PP_CHECK_EQUAL(lost, dropped_total);
    PP_CHECK_EQUAL(pp_input_drain(events, DRAIN_CAPACITY, &lost), 1U);
    PP_CHECK_EQUAL(events[0].code, 500U);
    PP_CHECK_EQUAL(lost, 0U);

    // The stretch ended with those drains, so a new overflow warns once more, and a second
    // overflow within it does not.
    PP_CHECK_EQUAL(pp_input_submit(batch, 100U, &dropped), PP_OK);
    for (int round = 0; round < 12; round++) {
        PP_CHECK_EQUAL(pp_input_submit(batch, 100U, &dropped), PP_OK);
    }
    flush_log(&warnings, 2U);
    PP_CHECK_EQUAL(atomic_load(&warnings.full), 2U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// Motion that a program does not read takes no room from the keys: from three quarters of the queue
// on it is summed, and the sum keeps its place in the order.
static void motion_is_summed_in_a_filling_queue(void) {
    enum { SINGLE = 3 * PP_INPUT_QUEUE_CAPACITY / 4, SUMMED = 5000 };
    pp_start_host(NULL);
    wake_count_t count = {0};
    PP_CHECK_EQUAL(pp_input_set_wake(count_wake, &count), PP_OK);
    const pp_input_event_t motion = move_event(1, -2);
    uint32_t dropped = 0U;
    for (int round = 0; round < SINGLE + SUMMED; round++) {
        PP_CHECK_EQUAL(submit_one(&motion, &dropped), PP_OK);
        PP_CHECK_EQUAL(dropped, 0U);
    }
    const pp_input_event_t key = key_event(4U, 0U);
    PP_CHECK_EQUAL(submit_one(&key, &dropped), PP_OK);
    PP_CHECK_EQUAL(dropped, 0U);
    // The sum ends at the limits of its type, and goes out without another event behind it.
    const pp_input_event_t far = move_event(INT32_MAX, INT32_MIN);
    PP_CHECK_EQUAL(submit_one(&motion, &dropped), PP_OK);
    PP_CHECK_EQUAL(submit_one(&far, &dropped), PP_OK);

    pp_input_event_t events[PP_INPUT_QUEUE_CAPACITY + 8];
    uint32_t lost = 9U;
    PP_CHECK_EQUAL(drain_all(events, SINGLE + 8U, &lost), SINGLE + 3U);
    PP_CHECK_EQUAL(lost, 0U);
    for (uint32_t index = 0U; index < SINGLE; index++) {
        PP_CHECK(memcmp(&events[index], &motion, sizeof motion) == 0);
    }
    const pp_input_event_t sum = move_event(SUMMED, -2 * SUMMED);
    PP_CHECK(memcmp(&events[SINGLE], &sum, sizeof sum) == 0);
    PP_CHECK(memcmp(&events[SINGLE + 1], &key, sizeof key) == 0);
    PP_CHECK(memcmp(&events[SINGLE + 2], &far, sizeof far) == 0);

    // With room again, each motion is an event of its own.
    PP_CHECK_EQUAL(submit_one(&motion, NULL), PP_OK);
    PP_CHECK_EQUAL(submit_one(&motion, NULL), PP_OK);
    PP_CHECK_EQUAL(drain_all(events, 8U, &lost), 2U);

    // A change of the consumer drops a waiting sum too.
    for (int round = 0; round < SINGLE + 1; round++) {
        PP_CHECK_EQUAL(submit_one(&motion, NULL), PP_OK);
    }
    PP_CHECK_EQUAL(pp_input_set_wake(count_wake, &count), PP_OK);
    expect_empty();

    // A key that finds no room for the sum before it is refused, and the sum waits on: the key
    // must not overtake it.
    for (int round = 0; round < SINGLE; round++) {
        PP_CHECK_EQUAL(submit_one(&motion, NULL), PP_OK);
    }
    for (int round = SINGLE; round < PP_INPUT_QUEUE_CAPACITY; round++) {
        PP_CHECK_EQUAL(submit_one(&key, &dropped), PP_OK);
        PP_CHECK_EQUAL(dropped, 0U);
    }
    PP_CHECK_EQUAL(submit_one(&motion, &dropped), PP_OK);
    PP_CHECK_EQUAL(dropped, 0U);
    PP_CHECK_EQUAL(submit_one(&key, &dropped), PP_OK);
    PP_CHECK_EQUAL(dropped, 1U);
    PP_CHECK_EQUAL(pp_input_drain(events, 2U, &lost), 2U);
    PP_CHECK_EQUAL(submit_one(&key, &dropped), PP_OK);
    PP_CHECK_EQUAL(dropped, 0U);
    PP_CHECK_EQUAL(drain_all(events, PP_INPUT_QUEUE_CAPACITY + 8U, &lost), PP_INPUT_QUEUE_CAPACITY);
    PP_CHECK_EQUAL(lost, 1U);
    PP_CHECK(memcmp(&events[PP_INPUT_QUEUE_CAPACITY - 2], &motion, sizeof motion) == 0);
    PP_CHECK(memcmp(&events[PP_INPUT_QUEUE_CAPACITY - 1], &key, sizeof key) == 0);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void wake_goes_out_once_per_drain(void) {
    pp_start_host(NULL);
    wake_count_t count = {0};
    PP_CHECK_EQUAL(pp_input_set_wake(count_wake, &count), PP_OK);

    for (int32_t index = 0; index < 10; index++) {
        const pp_input_event_t event = move_event(index, 0);
        PP_CHECK_EQUAL(submit_one(&event, NULL), PP_OK);
    }
    PP_CHECK_EQUAL(atomic_load(&count.calls), 1U);

    // A drain that takes only part allows the next wake, which is what lets the consumer repeat
    // until it gets nothing.
    pp_input_event_t events[DRAIN_CAPACITY];
    uint32_t lost = 0U;
    PP_CHECK_EQUAL(pp_input_drain(events, 4U, &lost), 4U);
    const pp_input_event_t more = move_event(100, 0);
    PP_CHECK_EQUAL(submit_one(&more, NULL), PP_OK);
    PP_CHECK_EQUAL(atomic_load(&count.calls), 2U);
    PP_CHECK_EQUAL(submit_one(&more, NULL), PP_OK);
    PP_CHECK_EQUAL(atomic_load(&count.calls), 2U);
    PP_CHECK_EQUAL(drain_all(events, DRAIN_CAPACITY, &lost), 8U);

    // A drain of an empty queue allows it too, and gamepads never wake.
    PP_CHECK_EQUAL(pp_input_drain(events, DRAIN_CAPACITY, &lost), 0U);
    const pp_input_event_t pad = pad_event(2U, PP_PAD_A);
    PP_CHECK_EQUAL(submit_one(&pad, NULL), PP_OK);
    PP_CHECK_EQUAL(atomic_load(&count.calls), 2U);
    PP_CHECK_EQUAL(submit_one(&more, NULL), PP_OK);
    PP_CHECK_EQUAL(atomic_load(&count.calls), 3U);

    // A batch wakes once as well.
    PP_CHECK_EQUAL(drain_all(events, DRAIN_CAPACITY, &lost), 1U);
    pp_input_event_t batch[5] = {more, more, more, more, more};
    PP_CHECK_EQUAL(pp_input_submit(batch, 5U, NULL), PP_OK);
    PP_CHECK_EQUAL(atomic_load(&count.calls), 4U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void discarded_without_a_consumer(void) {
    pp_start_host(NULL);
    pp_input_event_t batch[3] = {key_event(4U, 1U), move_event(1, 1), pad_event(0U, PP_PAD_Y)};
    uint32_t dropped = 3U;
    PP_CHECK_EQUAL(pp_input_submit(batch, 3U, &dropped), PP_OK);
    PP_CHECK_EQUAL(dropped, 0U);
    // The gamepad is state, and does not wait for a consumer.
    PP_CHECK_EQUAL(read_pad(0U).buttons, PP_PAD_Y);

    // Neither the keys nor a count of dropped events wait for the consumer that comes.
    wake_count_t count = {0};
    PP_CHECK_EQUAL(pp_input_set_wake(count_wake, &count), PP_OK);
    expect_empty();
    PP_CHECK_EQUAL(atomic_load(&count.calls), 0U);

    // Removing it makes the host discard again, and what waited is gone.
    const pp_input_event_t key = key_event(5U, 1U);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(pp_input_set_wake(NULL, NULL), PP_OK);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(pp_input_set_wake(count_wake, &count), PP_OK);
    expect_empty();
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A wake function that tries to replace itself, and one that holds its caller until released.
typedef struct inside_t {
    _Atomic(int32_t) status;
    _Atomic(bool) entered;
    _Atomic(bool) release;
    _Atomic(bool) running;
    _Atomic(bool) setter_returned;
    wake_count_t after;
} inside_t;

static void wake_that_sets(void *user_data) {
    inside_t *inside = user_data;
    atomic_store(&inside->status, (int32_t)pp_input_set_wake(NULL, NULL));
    atomic_store(&inside->entered, true);
}

static void wake_that_waits(void *user_data) {
    inside_t *inside = user_data;
    atomic_store(&inside->running, true);
    atomic_store(&inside->entered, true);
    while (!atomic_load(&inside->release)) {
        pp_sleep_milliseconds(1);
    }
    atomic_store(&inside->running, false);
}

static void *submit_in_thread(void *argument) {
    const pp_input_event_t event = key_event(4U, 1U);
    PP_CHECK_EQUAL(submit_one(&event, NULL), PP_OK);
    (void)argument;
    return NULL;
}

static void *replace_in_thread(void *argument) {
    inside_t *inside = argument;
    PP_CHECK_EQUAL(pp_input_set_wake(count_wake, &inside->after), PP_OK);
    // The replaced function is not running any more.
    PP_CHECK(!atomic_load(&inside->running));
    atomic_store(&inside->setter_returned, true);
    return NULL;
}

static void set_wake_replaces_and_refuses_inside(void) {
    pp_start_host(NULL);
    wake_count_t first = {0};
    wake_count_t second = {0};
    PP_CHECK_EQUAL(pp_input_set_wake(count_wake, &first), PP_OK);
    const pp_input_event_t key = key_event(4U, 1U);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(atomic_load(&first.calls), 1U);

    // Replacing drops what waits and wakes the new consumer with the next event, once.
    PP_CHECK_EQUAL(pp_input_set_wake(count_wake, &second), PP_OK);
    expect_empty();
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(atomic_load(&first.calls), 1U);
    PP_CHECK_EQUAL(atomic_load(&second.calls), 1U);

    // From inside the wake function the call is refused, and the function stays.
    inside_t inside = {0};
    PP_CHECK_EQUAL(pp_input_set_wake(wake_that_sets, &inside), PP_OK);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK(atomic_load(&inside.entered));
    PP_CHECK_EQUAL(atomic_load(&inside.status), PP_E_BUSY);

    // A call from another thread waits for the running wake function.
    atomic_store(&inside.entered, false);
    PP_CHECK_EQUAL(pp_input_set_wake(wake_that_waits, &inside), PP_OK);
    pthread_t submitter = pp_start_thread(submit_in_thread, NULL);
    pp_wait_for_flag(&inside.entered);
    pthread_t setter = pp_start_thread(replace_in_thread, &inside);
    pp_sleep_milliseconds(100);
    PP_CHECK(!atomic_load(&inside.setter_returned));
    atomic_store(&inside.release, true);
    pp_join_thread(submitter);
    pp_join_thread(setter);
    PP_CHECK(atomic_load(&inside.setter_returned));
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void gamepad_packet_changes_only_on_change(void) {
    pp_start_host(NULL);
    PP_CHECK_EQUAL(read_pad(0U).packet, 0U);
    PP_CHECK_EQUAL(read_pad(0U).connected, 0U);
    // A slot past the last reads as not connected.
    PP_CHECK_EQUAL(read_pad(4U).connected, 0U);
    PP_CHECK_EQUAL(read_pad(UINT32_MAX).packet, 0U);

    pp_input_event_t pad = pad_event(0U, (uint32_t)PP_PAD_A | (uint32_t)PP_PAD_DPAD_LEFT);
    pad.x = -32768;
    pad.y = 32767;
    pad.right_x = -1;
    pad.right_y = 1000;
    pad.left_trigger = 255U;
    pad.right_trigger = 7U;
    PP_CHECK_EQUAL(submit_one(&pad, NULL), PP_OK);
    pp_gamepad_state_t state = read_pad(0U);
    PP_CHECK_EQUAL(state.packet, 1U);
    PP_CHECK_EQUAL(state.connected, 1U);
    PP_CHECK_EQUAL(state.buttons, (uint32_t)PP_PAD_A | (uint32_t)PP_PAD_DPAD_LEFT);
    PP_CHECK_EQUAL(state.left_x, -32768);
    PP_CHECK_EQUAL(state.left_y, 32767);
    PP_CHECK_EQUAL(state.right_x, -1);
    PP_CHECK_EQUAL(state.right_y, 1000);
    PP_CHECK_EQUAL(state.left_trigger, 255U);
    PP_CHECK_EQUAL(state.right_trigger, 7U);

    // The same state again, alone and in a batch, changes nothing.
    pp_input_event_t twice[2] = {pad, pad};
    PP_CHECK_EQUAL(submit_one(&pad, NULL), PP_OK);
    PP_CHECK_EQUAL(pp_input_submit(twice, 2U, NULL), PP_OK);
    PP_CHECK_EQUAL(read_pad(0U).packet, 1U);

    pad.right_trigger = 8U;
    PP_CHECK_EQUAL(submit_one(&pad, NULL), PP_OK);
    PP_CHECK_EQUAL(read_pad(0U).packet, 2U);
    PP_CHECK_EQUAL(read_pad(1U).packet, 0U);

    // Two changes in one batch are two packets.
    pp_input_event_t two[2] = {pad_event(0U, PP_PAD_B), pad_event(0U, PP_PAD_X)};
    PP_CHECK_EQUAL(pp_input_submit(two, 2U, NULL), PP_OK);
    PP_CHECK_EQUAL(read_pad(0U).packet, 4U);

    // Disconnecting zeroes the state and counts once; disconnecting again changes nothing.
    pp_input_event_t gone = make_event(PP_INPUT_GAMEPAD);
    PP_CHECK_EQUAL(submit_one(&gone, NULL), PP_OK);
    state = read_pad(0U);
    PP_CHECK_EQUAL(state.packet, 5U);
    PP_CHECK_EQUAL(state.connected, 0U);
    PP_CHECK_EQUAL(state.buttons, 0U);
    PP_CHECK_EQUAL(state.left_x, 0);
    PP_CHECK_EQUAL(submit_one(&gone, NULL), PP_OK);
    PP_CHECK_EQUAL(read_pad(0U).packet, 5U);

    // A gamepad that connects with a neutral state is a change as well.
    pp_input_event_t neutral = pad_event(0U, 0U);
    PP_CHECK_EQUAL(submit_one(&neutral, NULL), PP_OK);
    PP_CHECK_EQUAL(read_pad(0U).packet, 6U);
    PP_CHECK_EQUAL(read_pad(0U).connected, 1U);

    // The test export reads the same state.
    uint32_t packet = 0U;
    pp_input_event_t read;
    PP_CHECK_EQUAL(pp_test_input_read_gamepad(0U, &packet, &read), PP_OK);
    PP_CHECK_EQUAL(packet, 6U);
    PP_CHECK_EQUAL(read.kind, PP_INPUT_GAMEPAD);
    PP_CHECK_EQUAL(read.state, 1U);
    PP_CHECK_EQUAL(pp_test_input_read_gamepad(4U, &packet, &read), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The writers of the torn-read case send states whose members all follow from one number, so a
// reader that mixes two writes sees members that do not agree.
typedef struct pad_race_t {
    _Atomic(bool) stop;
    _Atomic(uint64_t) reads;
} pad_race_t;

static pp_input_event_t pad_from_number(uint32_t slot, uint32_t number) {
    pp_input_event_t event = pad_event(slot, (number * 7U) & (uint32_t)PP_PAD_ALL);
    event.x = (int32_t)(int16_t)(number * 3U);
    event.y = (int32_t)(int16_t)(number * 5U);
    event.right_x = (int32_t)(int16_t)(number * 11U);
    event.right_y = (int32_t)(int16_t)(number * 13U);
    event.left_trigger = (number * 17U) & 0xFFU;
    event.right_trigger = (number * 19U) & 0xFFU;
    return event;
}

static void *write_pads(void *argument) {
    pp_thread_argument_t *self = argument;
    const uint32_t base = self->number * 1000003U;
    for (uint32_t number = 1U; number < 200000U; number++) {
        const pp_input_event_t event = pad_from_number(0U, base + number);
        PP_CHECK_EQUAL(submit_one(&event, NULL), PP_OK);
    }
    return NULL;
}

static void *read_pads(void *argument) {
    pp_thread_argument_t *self = argument;
    pad_race_t *race = self->context;
    uint32_t last_packet = 0U;
    while (!atomic_load(&race->stop)) {
        const pp_gamepad_state_t state = read_pad(0U);
        // Every member is a multiple of one number that the writer chose, so the products of a
        // whole state agree in modular arithmetic, and the members of two writes do not.
        if (state.connected != 0U) {
            PP_CHECK_EQUAL((int16_t)((uint32_t)(uint16_t)state.left_x * 5U),
                           (int16_t)((uint32_t)(uint16_t)state.left_y * 3U));
            PP_CHECK_EQUAL((int16_t)((uint32_t)(uint16_t)state.left_x * 11U),
                           (int16_t)((uint32_t)(uint16_t)state.right_x * 3U));
            PP_CHECK_EQUAL((int16_t)((uint32_t)(uint16_t)state.left_x * 13U),
                           (int16_t)((uint32_t)(uint16_t)state.right_y * 3U));
            PP_CHECK_EQUAL((uint8_t)((uint32_t)(uint16_t)state.left_x * 17U),
                           (uint8_t)(state.left_trigger * 3U));
            PP_CHECK_EQUAL((uint8_t)(state.left_trigger * 19U),
                           (uint8_t)(state.right_trigger * 17U));
        }
        // The packet never goes back, which is also what a reader of one change sees.
        PP_CHECK((uint32_t)(state.packet - last_packet) < 0x80000000U);
        last_packet = state.packet;
        (void)atomic_fetch_add(&race->reads, 1U);
    }
    return NULL;
}

static void gamepad_reads_are_never_torn(void) {
    pp_start_host(NULL);
    pad_race_t race = {.stop = false, .reads = 0U};
    pthread_t readers[3];
    pp_thread_argument_t reader_arguments[3];
    pthread_t writers[2];
    pp_thread_argument_t writer_arguments[2];
    pp_start_threads(readers, reader_arguments, 3U, read_pads, &race);
    pp_start_threads(writers, writer_arguments, 2U, write_pads, &race);
    pp_join_threads(writers, 2U);
    atomic_store(&race.stop, true);
    pp_join_threads(readers, 3U);
    PP_CHECK(atomic_load(&race.reads) > 0U);
    // Every state was a change from the one before, bar a repeated one, so the packet is at most
    // the number of writes and at least 1.
    const uint32_t packet = read_pad(0U).packet;
    PP_CHECK(packet >= 1U && packet <= 399998U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void shutdown_leaves_a_clean_state(void) {
    pp_start_host(NULL);
    wake_count_t count = {0};
    PP_CHECK_EQUAL(pp_input_set_wake(count_wake, &count), PP_OK);
    pp_input_event_t batch[3] = {key_event(4U, 1U), key_event(5U, 1U), pad_event(3U, PP_PAD_A)};
    PP_CHECK_EQUAL(pp_input_submit(batch, 3U, NULL), PP_OK);
    PP_CHECK_EQUAL(read_pad(3U).connected, 1U);

    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK_EQUAL(read_pad(3U).connected, 0U);
    PP_CHECK_EQUAL(read_pad(3U).buttons, 0U);
    expect_empty();
    PP_CHECK_EQUAL(pp_input_submit(batch, 3U, NULL), PP_E_NOT_INITIALIZED);
    PP_CHECK(strstr(pp_last_error(), "pp_init") != NULL);
    PP_CHECK_EQUAL(atomic_load(&count.calls), 1U);

    // The wake function is gone too, and the queue stays empty.
    PP_CHECK_EQUAL(pp_input_set_wake(NULL, NULL), PP_OK);
    expect_empty();
}

static void test_exports_stand_in_for_the_driver(void) {
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_test_input_consume(2U), PP_E_INVALID_ARGUMENT);
    pp_input_event_t events[8];
    uint32_t count = 0U;
    uint32_t lost = 0U;
    const pp_input_event_t key = key_event(4U, 1U);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(pp_test_input_read(events, 8U, &count, &lost), PP_OK);
    PP_CHECK_EQUAL(count, 0U);

    PP_CHECK_EQUAL(pp_test_input_consume(1U), PP_OK);
    PP_CHECK_EQUAL(pp_test_input_consume(1U), PP_OK);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(pp_test_input_consume(1U), PP_OK);
    PP_CHECK_EQUAL(pp_test_input_read(events, 8U, &count, &lost), PP_OK);
    PP_CHECK_EQUAL(count, 1U);
    PP_CHECK_EQUAL(events[0].code, 4U);
    PP_CHECK_EQUAL(pp_test_input_read(NULL, 8U, &count, &lost), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_input_read(events, 8U, NULL, &lost), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_input_consume(0U), PP_OK);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(pp_test_input_read(events, 8U, &count, &lost), PP_OK);
    PP_CHECK_EQUAL(count, 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK_EQUAL(pp_test_input_consume(1U), PP_E_NOT_INITIALIZED);
}

// --- The bridge's input members, through the fake of the Wine fork -----------------------------
//
// The session gives the fake the bridge, as it gives the fork, and the fake's exports call the
// three input members with the arguments of the test, as the fork's driver does (C-0005).

typedef struct fixture_t {
    char runtime[PATH_MAX];
    char prefix[PATH_MAX];
    char library[PATH_MAX];
} fixture_t;

// A runtime folder whose ntdll.so is the fake, and a prefix, as test_audio.c makes them.
static void make_fixture(fixture_t *fixture) {
    pp_make_folder(fixture->runtime, sizeof fixture->runtime);
    pp_make_folder(fixture->prefix, sizeof fixture->prefix);
    static const char *const k_folders[] = {"lib", "lib/wine", "lib/wine/aarch64-unix"};
    for (size_t index = 0U; index < sizeof k_folders / sizeof k_folders[0]; index++) {
        char path[PATH_MAX];
        PP_CHECK(snprintf(path, sizeof path, "%s/%s", fixture->runtime, k_folders[index]) > 0);
        PP_CHECK_EQUAL(mkdir(path, 0755), 0);
    }
    PP_CHECK(snprintf(fixture->library, sizeof fixture->library, "%s/%s", fixture->runtime,
                      PP_WINE_INSTALL_LIBRARY_PATH) > 0);
    PP_CHECK_EQUAL(symlink(FAKE_FORK_PATH, fixture->library), 0);
}

static void start_session(const fixture_t *fixture) {
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    const pp_session_config_t config = {
        .struct_size = (uint32_t)sizeof(pp_session_config_t),
        .architecture = PP_ARCHITECTURE_X86_64,
        .prefix_folder = fixture->prefix,
        .runtime_folder = fixture->runtime,
        .environment = NULL,
    };
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);
}

// The fake's exports, found in the module that the session loaded.
typedef struct fake_t {
    void *module;
    int (*register_handler)(void);
    int (*unregister_handler)(void);
    unsigned (*wakes)(void);
    int (*inside_status)(void);
    int (*drain)(pp_wine_input_event_t *events, uint32_t capacity, uint32_t *count, uint32_t *lost);
    int (*gamepad)(uint32_t slot, pp_wine_gamepad_t *gamepad);
} fake_t;

static void *find_symbol(const fake_t *fake, const char *name) {
    void *symbol = dlsym(fake->module, name);
    PP_CHECK(symbol != NULL);
    return symbol;
}

static void open_fake(const fixture_t *fixture, fake_t *fake) {
    memset(fake, 0, sizeof *fake);
    fake->module = dlopen(fixture->library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(fake->module != NULL);
    void *symbol = find_symbol(fake, "fake_fork_input_register");
    memcpy((void *)&fake->register_handler, (const void *)&symbol, sizeof symbol);
    symbol = find_symbol(fake, "fake_fork_input_unregister");
    memcpy((void *)&fake->unregister_handler, (const void *)&symbol, sizeof symbol);
    symbol = find_symbol(fake, "fake_fork_input_wakes");
    memcpy((void *)&fake->wakes, (const void *)&symbol, sizeof symbol);
    symbol = find_symbol(fake, "fake_fork_input_inside_status");
    memcpy((void *)&fake->inside_status, (const void *)&symbol, sizeof symbol);
    symbol = find_symbol(fake, "fake_fork_input_drain");
    memcpy((void *)&fake->drain, (const void *)&symbol, sizeof symbol);
    symbol = find_symbol(fake, "fake_fork_input_gamepad");
    memcpy((void *)&fake->gamepad, (const void *)&symbol, sizeof symbol);
}

static void close_fake(fake_t *fake) { PP_CHECK_EQUAL(dlclose(fake->module), 0); }

// Events that the app submits come out of drain_input unchanged and in order, with the kinds of
// the bridge, which have the values of the host's, and in the layout of pp_wine_input_event_t.
static void bridge_events_arrive_through_the_same_members(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    start_session(&fixture);
    fake_t fake;
    open_fake(&fixture, &fake);
    PP_CHECK_EQUAL(fake.register_handler(), PP_WINE_OK);

    PP_CHECK_EQUAL(sizeof(pp_wine_input_event_t), sizeof(pp_input_event_t));
    pp_input_event_t batch[5] = {
        key_event(4U, 1U),
        move_event(-7, 9),
        key_event(4U, 0U),
        make_event(PP_INPUT_MOUSE_BUTTON),
        make_event(PP_INPUT_MOUSE_WHEEL),
    };
    batch[0].time_ns = UINT64_C(0x123456789ABCDEF0);
    batch[3].code = PP_MOUSE_RIGHT;
    batch[3].state = 1U;
    batch[4].y = -120;
    batch[4].x = 120;
    PP_CHECK_EQUAL(pp_input_submit(batch, 5U, NULL), PP_OK);

    pp_wine_input_event_t out[8];
    memset(out, 0xaa, sizeof out);
    uint32_t count = 99U;
    uint32_t lost = 99U;
    PP_CHECK_EQUAL(fake.drain(out, 8U, &count, &lost), PP_WINE_OK);
    PP_CHECK_EQUAL(count, 5U);
    PP_CHECK_EQUAL(lost, 0U);
    PP_CHECK_EQUAL(out[0].struct_size, sizeof(pp_wine_input_event_t));
    PP_CHECK_EQUAL(out[0].kind, PP_WINE_INPUT_KEY);
    PP_CHECK_EQUAL(out[0].code, 4U);
    PP_CHECK_EQUAL(out[0].state, 1U);
    PP_CHECK_EQUAL(out[1].kind, PP_WINE_INPUT_MOUSE_MOVE);
    PP_CHECK_EQUAL(out[1].x, -7);
    PP_CHECK_EQUAL(out[1].y, 9);
    PP_CHECK_EQUAL(out[2].kind, PP_WINE_INPUT_KEY);
    PP_CHECK_EQUAL(out[2].state, 0U);
    PP_CHECK_EQUAL(out[3].kind, PP_WINE_INPUT_MOUSE_BUTTON);
    PP_CHECK_EQUAL(out[3].code, PP_MOUSE_RIGHT);
    PP_CHECK_EQUAL(out[4].kind, PP_WINE_INPUT_MOUSE_WHEEL);
    PP_CHECK_EQUAL(out[4].x, 120);
    PP_CHECK_EQUAL(out[4].y, -120);
    // The events are the submitted ones, byte for byte, and nothing is written behind them.
    PP_CHECK_EQUAL(memcmp(out, batch, sizeof batch), 0);
    PP_CHECK_EQUAL(out[5].kind, 0xaaaaaaaaU);
    // Nothing is left.
    PP_CHECK_EQUAL(fake.drain(out, 8U, &count, &lost), PP_WINE_OK);
    PP_CHECK_EQUAL(count, 0U);
    // A drain with no room takes nothing and loses nothing: the event comes with the next one.
    PP_CHECK_EQUAL(pp_input_submit(batch, 1U, NULL), PP_OK);
    count = 99U;
    lost = 99U;
    PP_CHECK_EQUAL(fake.drain(NULL, 0U, &count, &lost), PP_WINE_OK);
    PP_CHECK_EQUAL(count, 0U);
    PP_CHECK_EQUAL(lost, 0U);
    PP_CHECK_EQUAL(fake.drain(out, 8U, &count, &lost), PP_WINE_OK);
    PP_CHECK_EQUAL(count, 1U);
    PP_CHECK_EQUAL(lost, 0U);
    PP_CHECK_EQUAL(memcmp(out, batch, sizeof batch[0]), 0);

    // More events than one call takes, 64 at most from a batch, come in the next calls, in order.
    pp_input_event_t many[100];
    for (uint32_t index = 0U; index < 100U; index++) {
        many[index] = key_event(1U + index, 1U);
    }
    PP_CHECK_EQUAL(pp_input_submit(many, 100U, NULL), PP_OK);
    pp_wine_input_event_t big[128];
    uint32_t total = 0U;
    for (unsigned calls = 0U; calls < 4U && total < 100U; calls++) {
        PP_CHECK_EQUAL(fake.drain(big + total, 128U - total, &count, &lost), PP_WINE_OK);
        PP_CHECK(count <= 64U);
        total += count;
    }
    PP_CHECK_EQUAL(total, 100U);
    for (uint32_t index = 0U; index < 100U; index++) {
        PP_CHECK_EQUAL(big[index].code, 1U + index);
    }
    close_fake(&fake);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The handler is called once for the events that arrive until the next drain, and again for those
// after it. A drain with no room leaves the events and the next call of the handler as they are.
static void bridge_wake_goes_out_once_until_a_drain(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    start_session(&fixture);
    fake_t fake;
    open_fake(&fixture, &fake);
    PP_CHECK_EQUAL(fake.register_handler(), PP_WINE_OK);
    PP_CHECK_EQUAL(fake.wakes(), 0U);

    const pp_input_event_t key = key_event(4U, 1U);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(fake.wakes(), 1U);

    pp_wine_input_event_t out[8];
    uint32_t count = 99U;
    uint32_t lost = 99U;
    PP_CHECK_EQUAL(fake.drain(NULL, 0U, &count, &lost), PP_WINE_OK);
    PP_CHECK_EQUAL(count, 0U);
    PP_CHECK_EQUAL(lost, 0U);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(fake.wakes(), 1U);
    PP_CHECK_EQUAL(fake.drain(out, 8U, &count, &lost), PP_WINE_OK);
    PP_CHECK_EQUAL(count, 4U);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(fake.wakes(), 2U);
    PP_CHECK_EQUAL(fake.drain(out, 8U, &count, &lost), PP_WINE_OK);
    PP_CHECK_EQUAL(count, 2U);

    // Removing the handler stops the wakes, and the events are discarded again.
    PP_CHECK_EQUAL(fake.unregister_handler(), PP_WINE_OK);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(fake.wakes(), 2U);
    PP_CHECK_EQUAL(fake.drain(out, 8U, &count, &lost), PP_WINE_OK);
    PP_CHECK_EQUAL(count, 0U);
    close_fake(&fake);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void bridge_refuses_bad_arguments(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    start_session(&fixture);
    fake_t fake;
    open_fake(&fixture, &fake);
    PP_CHECK_EQUAL(fake.register_handler(), PP_WINE_OK);
    const pp_input_event_t key = key_event(4U, 1U);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);

    pp_wine_input_event_t out[2];
    uint32_t count = 7U;
    uint32_t lost = 7U;
    PP_CHECK_EQUAL(fake.drain(out, 2U, NULL, &lost), PP_WINE_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(fake.drain(out, 2U, &count, NULL), PP_WINE_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(fake.drain(NULL, 2U, &count, &lost), PP_WINE_E_INVALID_ARGUMENT);
    // The refused calls took nothing from the queue.
    PP_CHECK_EQUAL(fake.drain(out, 2U, &count, &lost), PP_WINE_OK);
    PP_CHECK_EQUAL(count, 1U);
    // A drain that has room for one of two takes one, and leaves the other.
    const pp_input_event_t two[2] = {key_event(5U, 1U), key_event(6U, 1U)};
    PP_CHECK_EQUAL(pp_input_submit(two, 2U, NULL), PP_OK);
    PP_CHECK_EQUAL(fake.drain(out, 1U, &count, &lost), PP_WINE_OK);
    PP_CHECK_EQUAL(count, 1U);
    PP_CHECK_EQUAL(out[0].code, 5U);
    PP_CHECK_EQUAL(fake.drain(out, 1U, &count, &lost), PP_WINE_OK);
    PP_CHECK_EQUAL(out[0].code, 6U);
    close_fake(&fake);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// From inside the handler set_input_handler answers BUSY, and the handler stays.
static void bridge_refuses_the_handler_inside_itself(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    start_session(&fixture);
    fake_t fake;
    open_fake(&fixture, &fake);
    PP_CHECK_EQUAL(fake.register_handler(), PP_WINE_OK);
    const pp_input_event_t key = key_event(4U, 1U);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(fake.wakes(), 1U);
    PP_CHECK_EQUAL(fake.inside_status(), PP_WINE_E_BUSY);
    pp_wine_input_event_t out[2];
    uint32_t count = 0U;
    uint32_t lost = 0U;
    PP_CHECK_EQUAL(fake.drain(out, 2U, &count, &lost), PP_WINE_OK);
    PP_CHECK_EQUAL(submit_one(&key, NULL), PP_OK);
    PP_CHECK_EQUAL(fake.wakes(), 2U);
    close_fake(&fake);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void bridge_reads_gamepad_slots(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    start_session(&fixture);
    fake_t fake;
    open_fake(&fixture, &fake);

    pp_wine_gamepad_t pad;
    memset(&pad, 0xaa, sizeof pad);
    pad.struct_size = (uint32_t)sizeof pad;
    PP_CHECK_EQUAL(fake.gamepad(0U, &pad), PP_WINE_OK);
    PP_CHECK_EQUAL(pad.struct_size, sizeof pad);
    PP_CHECK_EQUAL(pad.connected, 0U);
    PP_CHECK_EQUAL(pad.buttons, 0U);

    pp_input_event_t event = pad_event(2U, (uint32_t)PP_PAD_A | (uint32_t)PP_PAD_DPAD_UP);
    event.x = -32768;
    event.y = 32767;
    event.right_x = 5;
    event.right_y = -5;
    event.left_trigger = 255U;
    event.right_trigger = 1U;
    PP_CHECK_EQUAL(submit_one(&event, NULL), PP_OK);
    PP_CHECK_EQUAL(fake.gamepad(2U, &pad), PP_WINE_OK);
    PP_CHECK_EQUAL(pad.connected, 1U);
    PP_CHECK_EQUAL(pad.buttons, (uint32_t)PP_PAD_A | (uint32_t)PP_PAD_DPAD_UP);
    PP_CHECK_EQUAL(pad.left_x, -32768);
    PP_CHECK_EQUAL(pad.left_y, 32767);
    PP_CHECK_EQUAL(pad.right_x, 5);
    PP_CHECK_EQUAL(pad.right_y, -5);
    PP_CHECK_EQUAL(pad.left_trigger, 255U);
    PP_CHECK_EQUAL(pad.right_trigger, 1U);
    const uint32_t packet = pad.packet;
    PP_CHECK(packet >= 1U);
    // The other slots are untouched, and no gamepad goes through the queue.
    PP_CHECK_EQUAL(fake.gamepad(1U, &pad), PP_WINE_OK);
    PP_CHECK_EQUAL(pad.connected, 0U);
    PP_CHECK_EQUAL(fake.gamepad(3U, &pad), PP_WINE_OK);
    PP_CHECK_EQUAL(pad.connected, 0U);
    PP_CHECK_EQUAL(fake.register_handler(), PP_WINE_OK);
    pp_wine_input_event_t out[2];
    uint32_t count = 9U;
    uint32_t lost = 0U;
    PP_CHECK_EQUAL(fake.drain(out, 2U, &count, &lost), PP_WINE_OK);
    PP_CHECK_EQUAL(count, 0U);

    // A repeated state keeps the packet; a change raises it; a gone pad reads zeros.
    PP_CHECK_EQUAL(submit_one(&event, NULL), PP_OK);
    PP_CHECK_EQUAL(fake.gamepad(2U, &pad), PP_WINE_OK);
    PP_CHECK_EQUAL(pad.packet, packet);
    event.state = 0U;
    event.code = 0U;
    event.x = 0;
    event.y = 0;
    event.right_x = 0;
    event.right_y = 0;
    event.left_trigger = 0U;
    event.right_trigger = 0U;
    PP_CHECK_EQUAL(submit_one(&event, NULL), PP_OK);
    PP_CHECK_EQUAL(fake.gamepad(2U, &pad), PP_WINE_OK);
    PP_CHECK(pad.packet > packet);
    PP_CHECK_EQUAL(pad.connected, 0U);
    PP_CHECK_EQUAL(pad.buttons, 0U);
    PP_CHECK_EQUAL(pad.left_x, 0);

    // Arguments: NULL, a struct that is too small, and a slot that does not exist; a larger
    // struct is accepted and its struct_size is left as the caller set it.
    PP_CHECK_EQUAL(fake.gamepad(0U, NULL), PP_WINE_E_INVALID_ARGUMENT);
    pad.struct_size = (uint32_t)sizeof pad - 1U;
    PP_CHECK_EQUAL(fake.gamepad(0U, &pad), PP_WINE_E_INVALID_ARGUMENT);
    pad.struct_size = (uint32_t)sizeof pad;
    PP_CHECK_EQUAL(fake.gamepad(PP_WINE_GAMEPAD_SLOTS, &pad), PP_WINE_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(fake.gamepad(UINT32_MAX, &pad), PP_WINE_E_INVALID_ARGUMENT);
    pad.struct_size = (uint32_t)sizeof pad + 16U;
    PP_CHECK_EQUAL(fake.gamepad(0U, &pad), PP_WINE_OK);
    PP_CHECK_EQUAL(pad.struct_size, sizeof pad + 16U);
    close_fake(&fake);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"invalid_arguments", invalid_arguments},
        {"one_invalid_event_takes_none", one_invalid_event_takes_none},
        {"events_pass_through_intact", events_pass_through_intact},
        {"producers_arrive_once_in_order", producers_arrive_once_in_order},
        {"overflow_is_counted_and_reported", overflow_is_counted_and_reported},
        {"motion_is_summed_in_a_filling_queue", motion_is_summed_in_a_filling_queue},
        {"summed_motion_adds_up_under_contention", summed_motion_adds_up_under_contention},
        {"wake_goes_out_once_per_drain", wake_goes_out_once_per_drain},
        {"wake_leaves_no_event_unseen", wake_leaves_no_event_unseen},
        {"discarded_without_a_consumer", discarded_without_a_consumer},
        {"set_wake_replaces_and_refuses_inside", set_wake_replaces_and_refuses_inside},
        {"gamepad_packet_changes_only_on_change", gamepad_packet_changes_only_on_change},
        {"gamepad_reads_are_never_torn", gamepad_reads_are_never_torn},
        {"shutdown_leaves_a_clean_state", shutdown_leaves_a_clean_state},
        {"test_exports_stand_in_for_the_driver", test_exports_stand_in_for_the_driver},
        {
            "bridge_events_arrive_through_the_same_members",
            bridge_events_arrive_through_the_same_members,
        },
        {"bridge_wake_goes_out_once_until_a_drain", bridge_wake_goes_out_once_until_a_drain},
        {"bridge_refuses_bad_arguments", bridge_refuses_bad_arguments},
        {"bridge_refuses_the_handler_inside_itself", bridge_refuses_the_handler_inside_itself},
        {"bridge_reads_gamepad_slots", bridge_reads_gamepad_slots},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
