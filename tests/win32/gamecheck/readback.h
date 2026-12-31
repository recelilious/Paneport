// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Says from the pixels of a picture what is lit in it, as a player would see it. The places to look
// at follow from the layout, and what to look for from how a part that is there looks (README.md of
// src/guest/gamecheck): most are filled with white, the dots of the sticks and the ball of the
// mouse move away from their middle, a trigger fills from below, an arrow of the wheel gets thick,
// and the pointer is in the one accent.

#ifndef PP_GAMECHECK_READBACK_H
#define PP_GAMECHECK_READBACK_H

#include <stdbool.h>
#include <stddef.h>

#include "draw.h"
#include "layout.h"
#include "scene.h"

// The ways of a dot, a bit for each.
#define LIT_UP 1U
#define LIT_RIGHT 2U
#define LIT_DOWN 4U
#define LIT_LEFT 8U

// Room for the names of everything that can be lit at once.
#define LIT_TEXT_BYTES 4096U

struct lit {
    // By the number of the part. The ball of the mouse, the circle and the running ball are never
    // set here.
    bool parts[PART_COUNT];
    // The ways in which the dots of the left and the right stick and the ball of the mouse are away
    // from their middle.
    unsigned sticks[2];
    unsigned motion;
    // Whether the left and the right trigger are filled to the top.
    bool full[2];
    // The pointer at the place that the scene gives: 0 none is there, 1 a ring, 2 filled.
    unsigned pointer;
    int pointer_x;
    int pointer_y;
};

// Keeps the texture into which pictures are copied for the processor. All zero before the first.
struct readback {
    ID3D11Texture2D *copy;
};

// Reads the picture of the drawing, which holds the scene, on the thread that draws. False when a
// call of Direct3D fails, with a line on the standard error output.
bool readback_read(struct readback *readback, const struct drawing *drawing,
                   const struct scene *scene, struct lit *lit);

// Gives the texture back. All zero is allowed.
void readback_close(struct readback *readback);

// Writes the names of all that is lit, with ", " between them, or "nothing", into a text of
// LIT_TEXT_BYTES.
void readback_describe(const struct lit *lit, char *text);

// The mode --shapes (gamecheck_test.h). Gives the exit code.
int readback_check_shapes(void);

#endif
