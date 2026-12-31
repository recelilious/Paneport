// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The one shape that everything on the picture is made of: a rectangle with round corners, turned
// or not, filled or as a line along its edge. A circle, a ring and a line with round ends are such
// rectangles too. Each shape is six vertices that carry all its values, so the pixel shader needs
// no constant buffer, a draw that the macOS harness loses (tests/win32/programs/smoke.c).

#ifndef GAMECHECK_SHAPES_H
#define GAMECHECK_SHAPES_H

#include <stdint.h>

#include "layout.h"

// An opaque color as 0xRRGGBB. No shape shines through another, so that shapes of one color may
// lie on each other.
typedef uint32_t color;

struct point {
    float x;
    float y;
};

// The radii of the four corners in pixels.
struct corners {
    float top_left;
    float top_right;
    float bottom_right;
    float bottom_left;
};

// One vertex, as the vertex shader reads it.
struct vertex {
    // The place in pixels.
    float x;
    float y;
    // The same from the middle of the shape and along its sides.
    float local_x;
    float local_y;
    float half_width;
    float half_height;
    struct corners corners;
    // The thickness of the line, or SHAPE_FILLED.
    float stroke;
    // Red, green, blue and alpha, a byte each.
    uint8_t rgba[4];
};

_Static_assert(sizeof(struct vertex) == 48U, "the input layout of draw.c names these offsets");

#define SHAPE_FILLED 100000.0F
#define SHAPE_VERTICES 6U
#define SHAPE_LIMIT 4096U

struct shapes {
    // Room for SHAPE_LIMIT shapes, which belongs to the caller. What comes after them is left out.
    struct vertex *vertices;
    unsigned count;
};

// All functions below add to the caller's list. One thread at a time for each list.

// Adds a rectangle with four corners, whose stroke is a thickness in pixels or SHAPE_FILLED. The
// line lies inside the box.
void shapes_add(struct shapes *shapes, struct box box, struct corners corners, float stroke,
                color rgb);

// Adds only what of a filled rectangle lies between two shares of its height, from the top.
void shapes_add_part(struct shapes *shapes, struct box box, struct corners corners, float from,
                     float to, color rgb);

// Adds a straight line with round ends.
void shapes_add_line(struct shapes *shapes, struct point from, struct point to, float thickness,
                     color rgb);

// Adds an arc of a corner: from where the line towards the corner has that distance to it, to
// where the line after it has. Together with the straight lines between them, such arcs make a path
// whose corners are round.
void shapes_add_bend(struct shapes *shapes, struct point from, struct point corner, struct point to,
                     float thickness, color rgb);

// The same radius at all corners.
struct corners corners_all(float radius);

#endif
