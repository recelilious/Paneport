// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "layout.h"

#include <math.h>
#include <stddef.h>

#include "strokes.h"

// The design counts in points of an iPhone 17 Pro on its side: the picture is 402 high, and as wide
// as its shape says. Across, every place counts from the middle, so that a narrower picture only
// brings the outer parts nearer. The narrowest shape that keeps its full height is 4:3.
#define DESIGN_HEIGHT 402.0F
#define LEAST_WIDTH 536.0F

// The keyboard: 16 keys across and six rows, with a gap below the row of the function keys.
#define KEY_ROWS 6U
#define KEY_PITCH 25.8F
#define ROW_PITCH 21.2F
#define KEY_GAP 2.6F
#define KEYBOARD_HALF 206.4F
#define KEYBOARD_TOP 59.0F
#define FUNCTION_ROW_GAP 3.4F

// The columns beside the keyboard. The outer parts stand in the middle of what is left there, but
// no further out than the safe area of the phone.
#define FURTHEST_OUT 85.0F
#define BESIDE_THE_FRAME 5.0F

#define MOUSE_WIDTH 58.0F
#define MOUSE_HEIGHT 87.0F
#define MOUSE_MIDDLE 155.5F
#define CIRCLE_SIZE 66.0F
#define CIRCLE_MIDDLE 146.0F

static const struct key keys[KEY_COUNT] = {
    {0x01U, 1.0F, "ESC"},
    {0x3bU, 1.0F, "F1"},
    {0x3cU, 1.0F, "F2"},
    {0x3dU, 1.0F, "F3"},
    {0x3eU, 1.0F, "F4"},
    {0x3fU, 1.0F, "F5"},
    {0x40U, 1.0F, "F6"},
    {0x41U, 1.0F, "F7"},
    {0x42U, 1.0F, "F8"},
    {0x43U, 1.0F, "F9"},
    {0x44U, 1.0F, "F10"},
    {0x57U, 1.0F, "F11"},
    {0x58U, 1.0F, "F12"},
    {KEY_EXTENDED | 0x52U, 1.0F, "INS"},
    {KEY_EXTENDED | 0x53U, 1.0F, "DEL"},
    {0U, 1.0F, STROKE_DOTS},

    {0x29U, 1.0F, "`"},
    {0x02U, 1.0F, "1"},
    {0x03U, 1.0F, "2"},
    {0x04U, 1.0F, "3"},
    {0x05U, 1.0F, "4"},
    {0x06U, 1.0F, "5"},
    {0x07U, 1.0F, "6"},
    {0x08U, 1.0F, "7"},
    {0x09U, 1.0F, "8"},
    {0x0aU, 1.0F, "9"},
    {0x0bU, 1.0F, "0"},
    {0x0cU, 1.0F, "-"},
    {0x0dU, 1.0F, "="},
    {0x0eU, 2.0F, STROKE_BACKSPACE},
    {KEY_EXTENDED | 0x47U, 1.0F, "HOME"},

    {0x0fU, 1.5F, STROKE_TAB},
    {0x10U, 1.0F, "Q"},
    {0x11U, 1.0F, "W"},
    {0x12U, 1.0F, "E"},
    {0x13U, 1.0F, "R"},
    {0x14U, 1.0F, "T"},
    {0x15U, 1.0F, "Y"},
    {0x16U, 1.0F, "U"},
    {0x17U, 1.0F, "I"},
    {0x18U, 1.0F, "O"},
    {0x19U, 1.0F, "P"},
    {0x1aU, 1.0F, "["},
    {0x1bU, 1.0F, "]"},
    {0x2bU, 1.5F, "\\"},
    {KEY_EXTENDED | 0x49U, 1.0F, "PGUP"},

    {0x3aU, 1.75F, STROKE_CAPS},
    {0x1eU, 1.0F, "A"},
    {0x1fU, 1.0F, "S"},
    {0x20U, 1.0F, "D"},
    {0x21U, 1.0F, "F"},
    {0x22U, 1.0F, "G"},
    {0x23U, 1.0F, "H"},
    {0x24U, 1.0F, "J"},
    {0x25U, 1.0F, "K"},
    {0x26U, 1.0F, "L"},
    {0x27U, 1.0F, ";"},
    {0x28U, 1.0F, "'"},
    {0x1cU, 2.25F, STROKE_ENTER},
    {KEY_EXTENDED | 0x51U, 1.0F, "PGDN"},

    {0x2aU, 2.25F, STROKE_SHIFT},
    {0x2cU, 1.0F, "Z"},
    {0x2dU, 1.0F, "X"},
    {0x2eU, 1.0F, "C"},
    {0x2fU, 1.0F, "V"},
    {0x30U, 1.0F, "B"},
    {0x31U, 1.0F, "N"},
    {0x32U, 1.0F, "M"},
    {0x33U, 1.0F, ","},
    {0x34U, 1.0F, "."},
    {0x35U, 1.0F, "/"},
    {0x36U, 1.75F, STROKE_SHIFT},
    {KEY_EXTENDED | 0x48U, 1.0F, STROKE_UP},
    {KEY_EXTENDED | 0x4fU, 1.0F, "END"},

    {0x1dU, 1.25F, "CTRL"},
    {KEY_EXTENDED | 0x5bU, 1.25F, "WIN"},
    {0x38U, 1.25F, "ALT"},
    {0x39U, 6.25F, " "},
    {KEY_EXTENDED | 0x38U, 1.0F, "ALT"},
    {KEY_EXTENDED | 0x5dU, 1.0F, STROKE_MENU},
    {KEY_EXTENDED | 0x1dU, 1.0F, "CTRL"},
    {KEY_EXTENDED | 0x4bU, 1.0F, STROKE_LEFT},
    {KEY_EXTENDED | 0x50U, 1.0F, STROKE_DOWN},
    {KEY_EXTENDED | 0x4dU, 1.0F, STROKE_RIGHT},
};

static const unsigned keys_of_row[KEY_ROWS] = {16U, 15U, 15U, 14U, 14U, 10U};

// A place of the design: from the middle across and from the top down, in points.
struct place {
    unsigned part;
    float left;
    float top;
    float width;
    float height;
};

static const struct place gamepad_places[] = {
    {PART_LEFT_TRIGGER, -84.0F, 197.0F, 38.0F, 21.0F},
    {PART_RIGHT_TRIGGER, 46.0F, 197.0F, 38.0F, 21.0F},
    {PART_LEFT_SHOULDER, -88.0F, 220.5F, 46.0F, 11.5F},
    {PART_RIGHT_SHOULDER, 42.0F, 220.5F, 46.0F, 11.5F},
    {PART_LEFT_STICK, -74.0F, 246.0F, 32.0F, 32.0F},
    {PART_RIGHT_STICK, 13.0F, 283.0F, 32.0F, 32.0F},
    {PART_PAD_UP, -34.0F, 283.5F, 10.0F, 10.0F},
    {PART_PAD_RIGHT, -23.5F, 294.0F, 10.0F, 10.0F},
    {PART_PAD_DOWN, -34.0F, 304.5F, 10.0F, 10.0F},
    {PART_PAD_LEFT, -44.5F, 294.0F, 10.0F, 10.0F},
    {PART_PAD_VIEW, -23.0F, 250.0F, 16.0F, 11.0F},
    {PART_PAD_MENU, 7.0F, 250.0F, 16.0F, 11.0F},
    {PART_PAD_Y, 51.0F, 240.0F, 14.0F, 14.0F},
    {PART_PAD_X, 36.4F, 254.6F, 14.0F, 14.0F},
    {PART_PAD_B, 65.6F, 254.6F, 14.0F, 14.0F},
    {PART_PAD_A, 51.0F, 269.2F, 14.0F, 14.0F},
    {PART_FIRST_SLOT, -16.5F, 270.0F, 6.0F, 6.0F},
    {PART_SECOND_SLOT, -7.5F, 270.0F, 6.0F, 6.0F},
    {PART_THIRD_SLOT, 1.5F, 270.0F, 6.0F, 6.0F},
    {PART_LAST_SLOT, 10.5F, 270.0F, 6.0F, 6.0F},
};

// The parts of the mouse, from its upper left corner, for its full size.
static const struct place mouse_places[] = {
    {PART_MOUSE_FORWARD, 0.0F, 41.0F, 4.5F, 12.0F}, {PART_MOUSE_BACK, 0.0F, 55.0F, 4.5F, 12.0F},
    {PART_MOUSE_LEFT, 9.5F, 3.5F, 16.0F, 29.0F},    {PART_MOUSE_RIGHT, 38.5F, 3.5F, 16.0F, 29.0F},
    {PART_WHEEL_UP, 27.5F, 4.5F, 9.0F, 5.5F},       {PART_MOUSE_MIDDLE, 28.0F, 12.5F, 8.0F, 18.0F},
    {PART_WHEEL_DOWN, 27.5F, 35.0F, 9.0F, 5.5F},    {PART_WHEEL_LEFT, 19.5F, 34.0F, 5.0F, 8.0F},
    {PART_WHEEL_RIGHT, 39.5F, 34.0F, 5.0F, 8.0F},   {PART_MOTION, 15.0F, 47.0F, 34.0F, 34.0F},
};

// The body of the mouse begins beside its two side buttons.
#define MOUSE_BODY 6.0F

// The whole pixel that a length of the design comes to.
static float pixels(const struct layout *layout, float points) {
    return roundf(points * layout->unit);
}

// The box of a place of the design. Its sides lie on whole pixels, so that thin lines are sharp,
// and a square stays one.
static struct box box_of(const struct layout *layout, float left, float top, float width,
                         float height) {
    const float middle = layout->width / 2.0F;
    const float above = (layout->height - (DESIGN_HEIGHT * layout->unit)) / 2.0F;
    return (struct box){
        .left = roundf(middle + (left * layout->unit)),
        .top = roundf(above + (top * layout->unit)),
        .width = pixels(layout, width),
        .height = pixels(layout, height),
    };
}

static void place_keys(struct layout *layout) {
    unsigned part = PART_FIRST_KEY;
    for (unsigned row = 0U; row < KEY_ROWS; row++) {
        const float below = row == 0U ? 0.0F : FUNCTION_ROW_GAP;
        const float top = KEYBOARD_TOP + below + ((float)row * ROW_PITCH);
        float left = -KEYBOARD_HALF;
        for (unsigned at = 0U; at < keys_of_row[row]; at++) {
            const float width = keys[part].width * KEY_PITCH;
            layout->parts[part] =
                box_of(layout, left + (KEY_GAP / 2.0F), top, width - KEY_GAP, ROW_PITCH - KEY_GAP);
            left += width;
            part++;
        }
    }
}

static void place_gamepad(struct layout *layout) {
    for (size_t at = 0U; at < sizeof gamepad_places / sizeof gamepad_places[0]; at++) {
        const struct place *place = &gamepad_places[at];
        layout->parts[place->part] =
            box_of(layout, place->left, place->top, place->width, place->height);
    }
    layout->gamepad = box_of(layout, -88.0F, 235.0F, 176.0F, 107.0F);
}

// The mouse stands to the left of the keyboard and the circle to its right, where the shipped
// presets have nothing between the upper row of their controls and the lower ones.
static void place_sides(struct layout *layout, float half) {
    const float column = half - KEYBOARD_HALF;
    const float middle = KEYBOARD_HALF + fminf(column / 2.0F, FURTHEST_OUT);
    const float room = column - (2.0F * BESIDE_THE_FRAME);

    const float scale = fminf(room / MOUSE_WIDTH, 1.0F);
    const float left = -middle - (MOUSE_WIDTH * scale / 2.0F);
    const float top = MOUSE_MIDDLE - (MOUSE_HEIGHT * scale / 2.0F);
    for (size_t at = 0U; at < sizeof mouse_places / sizeof mouse_places[0]; at++) {
        const struct place *place = &mouse_places[at];
        layout->parts[place->part] =
            box_of(layout, left + (place->left * scale), top + (place->top * scale),
                   place->width * scale, place->height * scale);
    }
    layout->mouse = box_of(layout, left + (MOUSE_BODY * scale), top,
                           (MOUSE_WIDTH - MOUSE_BODY) * scale, MOUSE_HEIGHT * scale);

    const float circle = fminf(room, CIRCLE_SIZE);
    layout->parts[PART_CIRCLE] =
        box_of(layout, middle - (circle / 2.0F), CIRCLE_MIDDLE - (circle / 2.0F), circle, circle);
}

void layout_make(struct layout *layout, unsigned width, unsigned height) {
    *layout = (struct layout){.width = (float)width, .height = (float)height};
    layout->unit = fminf(layout->height / DESIGN_HEIGHT, layout->width / LEAST_WIDTH);
    layout->frame = fmaxf(pixels(layout, 0.7F), 1.0F);
    layout->tick = pixels(layout, 8.0F);
    const float half = layout->width / layout->unit / 2.0F;

    place_keys(layout);
    place_gamepad(layout);
    place_sides(layout, half);
    layout->parts[PART_LEFT_SPEAKER] = box_of(layout, -247.0F, 20.0F, 32.0F, 26.0F);
    layout->parts[PART_RIGHT_SPEAKER] = box_of(layout, 215.0F, 20.0F, 32.0F, 26.0F);
    const float line = fminf(half - 24.0F, 347.0F);
    layout->parts[PART_LINE] = box_of(layout, -line, 384.0F, 2.0F * line, 8.0F);
}

const struct key *layout_key(unsigned part) { return &keys[part]; }

unsigned layout_part_of_key(unsigned scan_code) {
    for (unsigned part = PART_FIRST_KEY; part < KEY_COUNT; part++) {
        if (keys[part].scan_code == scan_code && part != PART_OTHER_KEY) {
            return part;
        }
    }
    return PART_OTHER_KEY;
}
