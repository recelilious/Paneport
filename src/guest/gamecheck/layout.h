// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Where every part of the picture stands. The places are made from the size of the picture alone,
// because the program does not know what Paneport draws over it. README.md says which places the
// controls of the shipped presets leave free, and why each part stands where it does.

#ifndef GAMECHECK_LAYOUT_H
#define GAMECHECK_LAYOUT_H

#include <stdbool.h>

// A rectangle in pixels, from the upper left corner of the picture.
struct box {
    float left;
    float top;
    float width;
    float height;
};

// Everything that can light up has a number. The keys come first, row after row, and the last of
// the first row is the lamp of every key that has no place of its own.
#define PART_FIRST_KEY 0U
#define PART_OTHER_KEY 15U
#define KEY_COUNT 84U

// The parts after the keys.
enum part {
    PART_PAD_UP = KEY_COUNT,
    PART_PAD_RIGHT,
    PART_PAD_DOWN,
    PART_PAD_LEFT,
    PART_PAD_VIEW,
    PART_PAD_MENU,
    PART_LEFT_STICK,
    PART_RIGHT_STICK,
    PART_LEFT_SHOULDER,
    PART_RIGHT_SHOULDER,
    PART_PAD_A,
    PART_PAD_B,
    PART_PAD_X,
    PART_PAD_Y,
    PART_LEFT_TRIGGER,
    PART_RIGHT_TRIGGER,
    PART_FIRST_SLOT,
    PART_SECOND_SLOT,
    PART_THIRD_SLOT,
    PART_LAST_SLOT,
    PART_MOUSE_LEFT,
    PART_MOUSE_RIGHT,
    PART_MOUSE_MIDDLE,
    PART_MOUSE_FORWARD,
    PART_MOUSE_BACK,
    PART_WHEEL_UP,
    PART_WHEEL_DOWN,
    PART_WHEEL_LEFT,
    PART_WHEEL_RIGHT,
    PART_MOTION,
    PART_LEFT_SPEAKER,
    PART_RIGHT_SPEAKER,
    PART_CIRCLE,
    PART_LINE,
    PART_COUNT,
};

// One key: its scan code, with KEY_EXTENDED for a key of the second set, its width in keys, and
// what stands on it, in the characters of strokes.h.
struct key {
    unsigned scan_code;
    float width;
    const char *label;
};

#define KEY_EXTENDED 0x100U

struct layout {
    float width;
    float height;
    // How many pixels a point of the design has.
    float unit;
    // The thickness of the frame on the outermost pixels, in whole pixels, and the length of its
    // ticks.
    float frame;
    float tick;
    struct box parts[PART_COUNT];
    // The outlines around the parts of the gamepad and of the mouse.
    struct box gamepad;
    struct box mouse;
};

// Places all parts in a picture of that many pixels. Any thread; the caller owns the layout.
void layout_make(struct layout *layout, unsigned width, unsigned height);

// Gives a key by its part, which is below KEY_COUNT. The key is static.
const struct key *layout_key(unsigned part);

// Finds the part of a key by its scan code, with KEY_EXTENDED for the second set. A key without a
// place of its own gives PART_OTHER_KEY.
unsigned layout_part_of_key(unsigned scan_code);

#endif
