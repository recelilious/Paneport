// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

/**
 * @file
 * The input group of the host interface (C-0005 section 2), which version 1.16 added: the app
 * submits batches of fixed-size input events, and the Wine fork takes them (docs/design/input.md).
 *
 * Gamepads are state, not a stream: the host keeps the newest state of each player slot, and a
 * program's XInput reads it whenever it likes, so a program that does not read for a while misses
 * nothing that it could still use. Keys, the mouse and touches are a stream: they wait in a queue
 * in the order in which they were submitted, until the fork's display driver takes them. Without a
 * driver that takes them, as before a program opens its first window, the host discards them.
 */

#ifndef PP_INPUT_H
#define PP_INPUT_H

#include <stdint.h>

#include "paneport/common.h"

PP_EXTERN_C_BEGIN

/** The limits of the input functions. */
enum {
    /** The player slots of gamepads, 0 to 3, as many as XInput has. */
    PP_INPUT_GAMEPAD_SLOTS = 4,
    /** The most events that one call of pp_input_submit() takes. */
    PP_INPUT_MAX_BATCH = 256,
    /** How many key, mouse and touch events the host keeps until the fork takes them. */
    PP_INPUT_QUEUE_CAPACITY = 1024,
    /** The x or y of the right or bottom edge of the display layer in absolute positions. */
    PP_INPUT_POSITION_MAX = 65535,
};

/** The kinds of input events. Each says which members of pp_input_event_t it uses. */
enum {
    /**
     * The whole state of one gamepad. id is the player slot, state is 1 while the gamepad is
     * connected and 0 when it is gone, code holds the PP_PAD_ buttons that are down, x and y are
     * the left stick and right_x and right_y the right one, from -32768 to 32767 with right and
     * up positive, and left_trigger and right_trigger go from 0 to 255.
     */
    PP_INPUT_GAMEPAD = 1,
    /** A key. code is its usage on the HID page Keyboard/Keypad (0x07), and state 1 for down. */
    PP_INPUT_KEY = 2,
    /** The mouse moved by x and y, in counts, with right and down positive. */
    PP_INPUT_MOUSE_MOVE = 3,
    /** The pointer is at x and y, from 0 at the left and top edge of the display layer to
     * PP_INPUT_POSITION_MAX at the right and bottom edge. The layer can be smaller than the game
     * view, when the game has a picture of another shape than the screen. */
    PP_INPUT_MOUSE_POSITION = 4,
    /** A mouse button. code is one of the PP_MOUSE_ buttons, and state 1 for down. */
    PP_INPUT_MOUSE_BUTTON = 5,
    /** The wheel turned by y, and the horizontal wheel by x: 120 for one notch, with away from the
     * user and right positive. */
    PP_INPUT_MOUSE_WHEEL = 6,
    /**
     * A touch on the game view. id is the number of the finger, state one of the PP_TOUCH_ phases,
     * and x and y its position as in PP_INPUT_MOUSE_POSITION. No part of the runtime uses touches
     * yet: the app turns them into mouse events itself.
     */
    PP_INPUT_TOUCH = 7,
};

/** The buttons of a gamepad, with the values of XInput's masks. */
enum {
    PP_PAD_DPAD_UP = 0x0001,
    PP_PAD_DPAD_DOWN = 0x0002,
    PP_PAD_DPAD_LEFT = 0x0004,
    PP_PAD_DPAD_RIGHT = 0x0008,
    /** The Menu button, which XInput calls Start. */
    PP_PAD_START = 0x0010,
    /** The View button, which XInput calls Back. */
    PP_PAD_BACK = 0x0020,
    PP_PAD_LEFT_THUMB = 0x0040,
    PP_PAD_RIGHT_THUMB = 0x0080,
    PP_PAD_LEFT_SHOULDER = 0x0100,
    PP_PAD_RIGHT_SHOULDER = 0x0200,
    PP_PAD_A = 0x1000,
    PP_PAD_B = 0x2000,
    PP_PAD_X = 0x4000,
    PP_PAD_Y = 0x8000,
    /** Every button that PP_INPUT_GAMEPAD may carry. */
    PP_PAD_ALL = 0xF3FF,
};

/** The buttons of a mouse. */
enum {
    PP_MOUSE_LEFT = 1,
    PP_MOUSE_RIGHT = 2,
    PP_MOUSE_MIDDLE = 3,
    /** The first extra button, XBUTTON1 of Windows. */
    PP_MOUSE_EXTRA_1 = 4,
    /** The second extra button, XBUTTON2 of Windows. */
    PP_MOUSE_EXTRA_2 = 5,
};

/** The phases of a touch. */
enum {
    PP_TOUCH_BEGAN = 1,
    PP_TOUCH_MOVED = 2,
    PP_TOUCH_ENDED = 3,
    PP_TOUCH_CANCELLED = 4,
};

/**
 * One input event. Its kind says what id, code, state and the values mean. A member that the kind
 * does not name must be 0.
 */
typedef struct pp_input_event_t {
    /** sizeof(pp_input_event_t) in the caller, the same in every event of a batch. The events of a
     * batch lie struct_size bytes apart. Must cover every member of this version. */
    uint32_t struct_size;
    /** One of the PP_INPUT_ kinds. */
    uint32_t kind;
    /** When it happened, in nanoseconds of the system's uptime clock, or 0 when the caller does
     * not know. The host only passes it on. */
    uint64_t time_ns;
    /** The player slot of a gamepad, or the number of a finger. */
    uint32_t id;
    /** The buttons of a gamepad, the usage of a key, or a mouse button. */
    uint32_t code;
    /** 1 for connected or down, 0 for gone or up, or the phase of a touch. */
    uint32_t state;
    /** The left stick, a motion, a position or the horizontal wheel. */
    int32_t x;
    /** The left stick, a motion, a position or the wheel. */
    int32_t y;
    /** The right stick. */
    int32_t right_x;
    /** The right stick. */
    int32_t right_y;
    /** The left trigger. */
    uint32_t left_trigger;
    /** The right trigger. */
    uint32_t right_trigger;
    /** Must be 0. */
    uint32_t reserved;
} pp_input_event_t;

/**
 * Submits a batch of input events, in the order in which they happened. The whole batch is checked
 * first: when one event is invalid, none is taken. Events of one thread reach the program in their
 * order; events that several threads submit at once may mix.
 *
 * The call takes no lock except while it wakes the fork's driver, which happens only when the
 * queue had been emptied, and for gamepad events, and it never waits for a thread of a program.
 * When the queue is full, the newer events are dropped and counted, the host logs one warning for
 * each such stretch, and the fork learns that events are missing, so that its driver releases the
 * keys and buttons that it holds down.
 *
 * Thread rule: [any]. Memory: the caller owns events; the host copies them.
 *
 * @param events The events. May be NULL only when count is 0.
 * @param count How many events there are, at most PP_INPUT_MAX_BATCH.
 * @param dropped Receives how many events of this batch were dropped because the queue was full.
 *                May be NULL.
 * @return PP_OK, also when events were dropped or discarded; PP_E_INVALID_ARGUMENT for a NULL
 *         array, too many events, a struct_size that is too small or differs within the batch, or
 *         an event that breaks the rules of its kind; PP_E_NOT_INITIALIZED.
 */
PP_EXPORT pp_status_t pp_input_submit(const pp_input_event_t *events, uint32_t count,
                                      uint32_t *dropped);

PP_EXTERN_C_END

#endif /* PP_INPUT_H */
