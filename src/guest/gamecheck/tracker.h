// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Decides from everything that arrives what is lit, what counts and which lines to print. It makes
// no call of a window or a device, so that the test program can play every input through it
// (--self-test). It takes the constants and the types of window messages from windows.h alone.
//
// One thread makes all calls. The caller owns the tracker and gives the time in milliseconds of one
// clock that never goes back.

#ifndef GAMECHECK_TRACKER_H
#define GAMECHECK_TRACKER_H

#include <stdbool.h>
#include <stdint.h>
#include <windows.h>

#include "scene.h"

// The slots of XInput.
#define TRACKER_SLOTS 4U
// How long a notch of the wheel and a motion of the mouse stay lit.
#define TRACKER_MOMENT_MS 250U
// How often a line with the sums is printed.
#define TRACKER_SUMS_MS 30000U
// How long the position of the playing stream may stand, while frames come, before a line says so.
#define TRACKER_STILL_MS 5000U
// The scan codes of both sets.
#define TRACKER_SCAN_CODES 512U
// The times of the frames are counted in steps of 0.1 ms, up to a quarter of a second.
#define TRACKER_FRAME_STEPS 2500U
// The wheel has four ways, and the ball of the mouse stays lit for a moment as they do.
#define TRACKER_MOMENTS 5U

// The state of one gamepad, with the fields and the bits of XINPUT_GAMEPAD.
struct pad_reading {
    uint16_t buttons;
    uint8_t left_trigger;
    uint8_t right_trigger;
    int16_t left_x;
    int16_t left_y;
    int16_t right_x;
    int16_t right_y;
};

enum sound_state { SOUND_OPENING, SOUND_PLAYING, SOUND_FAILED };

// What a line of arrival is about. Each is printed once.
enum arrival {
    ARRIVAL_PICTURE,
    ARRIVAL_SOUND_PLAYED,
    ARRIVAL_SOUND_FAILED,
    ARRIVAL_SOUND_STILL,
    ARRIVAL_PAD_CONNECTED,
    ARRIVAL_PAD_PRESSED,
    ARRIVAL_KEY,
    ARRIVAL_POINTER,
    ARRIVAL_MOTION,
    ARRIVAL_BUTTON,
    ARRIVAL_WHEEL,
    ARRIVAL_COUNT,
};

// Takes one line without its beginning and without a line feed. The text lives until the call
// returns.
typedef void (*tracker_say)(void *context, const char *line);

struct pad_slot {
    bool connected;
    struct pad_reading reading;
    // Whether the reading changed while the window was not active.
    bool changed_unseen;
};

struct tracker {
    // What the picture shows. The caller sets the running ball and the digits; the tracker sets the
    // rest.
    struct scene scene;
    tracker_say say;
    void *context;
    bool said[ARRIVAL_COUNT];
    // Whether the window has lost its activation.
    bool inactive;
    // The keys that are down and those that count for the sums, by scan code.
    bool keys_down[TRACKER_SCAN_CODES];
    bool keys_counted[TRACKER_SCAN_CODES];
    // How many keys without a place of their own are down.
    unsigned other_keys_down;
    // The pointer: where it was when the window became ready, and whether it has left that place.
    bool ready;
    bool has_start;
    int start_x;
    int start_y;
    bool pointer_left_start;
    // The buttons of the mouse, a bit for each, from the part of the left one on.
    unsigned buttons_down;
    unsigned buttons_used;
    // When each notch and the motion go dark.
    uint64_t moment_ends[TRACKER_MOMENTS];
    unsigned wheel_ways_used;
    // The gamepads, and the slot that was used last, which is drawn.
    struct pad_slot slots[TRACKER_SLOTS];
    unsigned current;
    unsigned slots_used;
    uint32_t pad_buttons_used;
    // The sound: how far the stream had played, when that last grew, when it was last looked at,
    // and for how long it has stood still.
    uint64_t sound_played_ms;
    uint64_t sound_moved_at;
    uint64_t sound_checked_at;
    uint64_t sound_still_ms;
    // How many frames took each time.
    uint32_t frame_steps[TRACKER_FRAME_STEPS];
    uint64_t frame_count;
    uint64_t next_sums_at;
};

// Begins with nothing lit and nothing said.
void tracker_start(struct tracker *tracker, uint64_t now_ms, tracker_say say, void *context);

// The window shows its first picture. The place is where the pointer is then, in pixels of the
// picture, when the caller knows it: a move to that very place says nothing until the pointer has
// been elsewhere. When the caller does not know it, the place of the first move takes its part.
// Moves before this call are left out.
void tracker_ready(struct tracker *tracker, bool has_place, int x, int y);

// Takes a message of the window: the keys, the mouse messages and WM_ACTIVATE. Others do nothing.
void tracker_message(struct tracker *tracker, uint64_t now_ms, UINT message, WPARAM wparam,
                     LPARAM lparam);

// Takes a relative motion of raw input, with down as the positive way of dy.
void tracker_motion(struct tracker *tracker, uint64_t now_ms, long dx, long dy);

// Takes the state of one slot, below TRACKER_SLOTS, or NULL when no gamepad is connected there.
void tracker_pad(struct tracker *tracker, unsigned slot, const struct pad_reading *reading);

// Takes what the stream of the sound does now: its state, and how much of it was played.
void tracker_sound(struct tracker *tracker, uint64_t now_ms, enum sound_state state,
                   uint64_t played_ms);

// A frame was shown, this many microseconds after the one before it, or 0 for the first.
void tracker_picture(struct tracker *tracker, uint64_t frame_us);

// Puts out what was lit for a moment, and prints the sums when their time has come.
void tracker_tick(struct tracker *tracker, uint64_t now_ms);

// Prints the sums a last time.
void tracker_end(struct tracker *tracker);

#endif
