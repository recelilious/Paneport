// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Our own letters, digits and signs, as lines with round corners. The program carries no font and
// asks Windows for none.

#ifndef GAMECHECK_STROKES_H
#define GAMECHECK_STROKES_H

#include "shapes.h"

// The signs that no keyboard types, as texts of one character.
#define STROKE_LEFT "\x01"
#define STROKE_RIGHT "\x02"
#define STROKE_UP "\x03"
#define STROKE_DOWN "\x04"
#define STROKE_BACKSPACE "\x05"
#define STROKE_TAB "\x06"
#define STROKE_CAPS "\x07"
#define STROKE_ENTER "\x08"
#define STROKE_SHIFT "\x0e"
#define STROKE_MENU "\x0f"
#define STROKE_VIEW "\x10"
#define STROKE_DOTS "\x11"

// How a text is drawn: the height of a capital letter and the thickness of the lines, in pixels.
struct writing {
    float height;
    float thickness;
    color rgb;
};

// Adds a text with its middle at that point. It may hold capital letters, digits, the signs of the
// keys and the signs above; any other character is left out. One thread at a time for each list.
void strokes_add(struct shapes *shapes, const char *text, struct point middle,
                 struct writing writing);

// One point of a path in the grid of a glyph, and how far from it the round corner begins. A path
// ends with a point whose x is PATH_END, and PATH_UP begins another line.
struct path_point {
    signed char x;
    signed char y;
    signed char bend;
};

#define PATH_UP (-127)
#define PATH_END (-128)

// Adds a path: the origin is where the point 0, 0 stands, and scale the pixels of one step.
void strokes_add_path(struct shapes *shapes, const struct path_point *path, struct point origin,
                      struct point scale, struct writing writing);

#endif
