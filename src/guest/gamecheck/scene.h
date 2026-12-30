// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What the picture shows: everything that arrived and that arrives now. The drawing only reads it.

#ifndef GAMECHECK_SCENE_H
#define GAMECHECK_SCENE_H

#include <stdbool.h>
#include <stdint.h>

#include "layout.h"

// The marks of a part. Neither: it never came. A part that is held is used from then on too.
#define MARK_USED 1U
#define MARK_HELD 2U

// How far a stick or the ball of the mouse is from its middle, from -1 to 1, with right and up as
// the positive ways, as XInput has them.
struct push {
    float x;
    float y;
};

struct scene {
    // By the number of the part. For a slot, held means that a gamepad is connected there; for a
    // trigger, that it is pulled; for a stick, that its own button is pressed; for a wheel arrow,
    // that the wheel has just turned that way; for the ball of the mouse, that it has just moved;
    // for a speaker, that its side sounds now. The circle and the line take no mark.
    uint8_t marks[PART_COUNT];
    // The left and the right one.
    struct push sticks[2];
    // Whether each stick was ever pushed. The mark of its part is for its button.
    bool stick_moved[2];
    // From 0 to 1, the left and the right one.
    float triggers[2];
    // The ball in the mouse, which follows relative motion.
    struct push motion;
    // The pointer in pixels of the picture. It is drawn only once Windows has moved it.
    bool has_pointer;
    bool pointer_held;
    float pointer_x;
    float pointer_y;
    // How far the running ball is along its line, from 0 to 1.
    float ball;
    // The frames of the last half second, as frames per second, or a negative number while none is
    // known.
    int frames;
};

#endif
