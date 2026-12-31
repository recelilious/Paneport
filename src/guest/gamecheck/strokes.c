// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "strokes.h"

#include <math.h>
#include <stdbool.h>
#include <stddef.h>

// A capital letter is this high in the grid of the glyphs, from 0 at its top, and this much stands
// between two glyphs.
#define GRID_HEIGHT 60.0F
#define SPACING 15.0F

#define UP {PATH_UP, 0, 0}
#define END {PATH_END, 0, 0}
#define PATH(...) ((const struct path_point[]){__VA_ARGS__, END})

struct glyph {
    char character;
    signed char width;
    const struct path_point *path;
};

static const struct glyph glyphs[] = {
    {'A', 42, PATH({0, 60, 0}, {21, 0, 0}, {42, 60, 0}, UP, {7, 41, 0}, {35, 41, 0})},
    {
        'B',
        38,
        PATH({0, 29, 0}, {35, 29, 14}, {35, 0, 14}, {0, 0, 0}, {0, 60, 0}, {38, 60, 15},
             {38, 29, 15}, {20, 29, 0}),
    },
    {'C', 40, PATH({40, 15, 0}, {40, 0, 15}, {0, 0, 20}, {0, 60, 20}, {40, 60, 15}, {40, 45, 0})},
    {'D', 39, PATH({0, 30, 0}, {0, 0, 0}, {39, 0, 21}, {39, 60, 21}, {0, 60, 0}, {0, 30, 0})},
    {'E', 33, PATH({33, 0, 0}, {0, 0, 0}, {0, 60, 0}, {33, 60, 0}, UP, {0, 29, 0}, {29, 29, 0})},
    {'F', 33, PATH({33, 0, 0}, {0, 0, 0}, {0, 60, 0}, UP, {0, 30, 0}, {28, 30, 0})},
    {
        'G',
        41,
        PATH({40, 15, 0}, {40, 0, 15}, {0, 0, 20}, {0, 60, 20}, {41, 60, 18}, {41, 33, 0},
             {24, 33, 0}),
    },
    {
        'H',
        38,
        PATH({0, 0, 0}, {0, 60, 0}, UP, {38, 0, 0}, {38, 60, 0}, UP, {0, 29, 0}, {38, 29, 0}),
    },
    {'I', 0, PATH({0, 0, 0}, {0, 60, 0})},
    {'J', 29, PATH({29, 0, 0}, {29, 60, 15}, {0, 60, 14}, {0, 45, 0})},
    {
        'K',
        37,
        PATH({0, 0, 0}, {0, 60, 0}, UP, {35, 0, 0}, {0, 36, 0}, UP, {13, 23, 0}, {37, 60, 0}),
    },
    {'L', 32, PATH({0, 0, 0}, {0, 60, 0}, {32, 60, 0})},
    {'M', 46, PATH({0, 60, 0}, {0, 0, 0}, {23, 38, 0}, {46, 0, 0}, {46, 60, 0})},
    {'N', 39, PATH({0, 60, 0}, {0, 0, 0}, {39, 60, 0}, {39, 0, 0})},
    {'O', 43, PATH({21, 0, 0}, {43, 0, 21}, {43, 60, 21}, {0, 60, 21}, {0, 0, 21}, {21, 0, 0})},
    {'P', 36, PATH({0, 60, 0}, {0, 0, 0}, {36, 0, 16}, {36, 33, 16}, {0, 33, 0})},
    {
        'Q',
        43,
        PATH({21, 0, 0}, {43, 0, 21}, {43, 60, 21}, {0, 60, 21}, {0, 0, 21}, {21, 0, 0}, UP,
             {27, 44, 0}, {43, 62, 0}),
    },
    {
        'R',
        37,
        PATH({0, 60, 0}, {0, 0, 0}, {36, 0, 16}, {36, 33, 16}, {0, 33, 0}, UP, {20, 33, 0},
             {37, 60, 0}),
    },
    {
        'S',
        38,
        PATH({36, 13, 0}, {36, 0, 13}, {1, 0, 14}, {1, 29, 14}, {38, 29, 15}, {38, 60, 15},
             {0, 60, 13}, {0, 47, 0}),
    },
    {'T', 40, PATH({0, 0, 0}, {40, 0, 0}, UP, {20, 0, 0}, {20, 60, 0})},
    {'U', 39, PATH({0, 0, 0}, {0, 60, 19}, {39, 60, 19}, {39, 0, 0})},
    {'V', 42, PATH({0, 0, 0}, {21, 60, 0}, {42, 0, 0})},
    {'W', 58, PATH({0, 0, 0}, {15, 60, 0}, {29, 8, 0}, {43, 60, 0}, {58, 0, 0})},
    {'X', 39, PATH({0, 0, 0}, {39, 60, 0}, UP, {39, 0, 0}, {0, 60, 0})},
    {'Y', 40, PATH({0, 0, 0}, {20, 31, 0}, {40, 0, 0}, UP, {20, 31, 0}, {20, 60, 0})},
    {'Z', 37, PATH({0, 0, 0}, {37, 0, 0}, {0, 60, 0}, {37, 60, 0})},

    {'0', 38, PATH({19, 0, 0}, {38, 0, 18}, {38, 60, 18}, {0, 60, 18}, {0, 0, 18}, {19, 0, 0})},
    {'1', 15, PATH({0, 11, 0}, {15, 0, 0}, {15, 60, 0})},
    {'2', 37, PATH({0, 16, 0}, {0, 0, 16}, {36, 0, 17}, {36, 29, 11}, {0, 60, 0}, {37, 60, 0})},
    {
        '3',
        37,
        PATH({0, 13, 0}, {0, 0, 13}, {34, 0, 14}, {34, 28, 14}, {14, 28, 0}, UP, {14, 28, 0},
             {37, 28, 16}, {37, 60, 16}, {0, 60, 14}, {0, 46, 0}),
    },
    {'4', 40, PATH({30, 60, 0}, {30, 0, 0}, {0, 43, 0}, {40, 43, 0})},
    {
        '5',
        37,
        PATH({33, 0, 0}, {4, 0, 0}, {2, 25, 0}, {37, 25, 17}, {37, 60, 17}, {0, 60, 14},
             {0, 47, 0}),
    },
    {
        '6',
        38,
        PATH({35, 11, 0}, {35, 0, 11}, {0, 0, 18}, {0, 60, 17}, {38, 60, 17}, {38, 26, 17},
             {0, 26, 15}, {0, 41, 0}),
    },
    {'7', 37, PATH({0, 0, 0}, {37, 0, 0}, {13, 60, 0})},
    {
        '8',
        38,
        PATH({19, 0, 0}, {35, 0, 14}, {35, 28, 14}, {3, 28, 14}, {3, 0, 14}, {19, 0, 0}, UP,
             {19, 28, 0}, {38, 28, 16}, {38, 60, 16}, {0, 60, 16}, {0, 28, 16}, {19, 28, 0}),
    },
    {
        '9',
        38,
        PATH({3, 49, 0}, {3, 60, 11}, {38, 60, 18}, {38, 0, 17}, {0, 0, 17}, {0, 34, 17},
             {38, 34, 15}, {38, 19, 0}),
    },

    {'`', 12, PATH({0, 2, 0}, {12, 16, 0})},
    {'-', 30, PATH({0, 31, 0}, {30, 31, 0})},
    {'=', 32, PATH({0, 21, 0}, {32, 21, 0}, UP, {0, 41, 0}, {32, 41, 0})},
    {'[', 13, PATH({13, -2, 0}, {0, -2, 0}, {0, 62, 0}, {13, 62, 0})},
    {']', 13, PATH({0, -2, 0}, {13, -2, 0}, {13, 62, 0}, {0, 62, 0})},
    {'\\', 26, PATH({0, 0, 0}, {26, 60, 0})},
    {';', 7, PATH({6, 22, 0}, {6, 22, 0}, UP, {7, 48, 0}, {0, 64, 0})},
    {'\'', 0, PATH({0, 2, 0}, {0, 18, 0})},
    {',', 7, PATH({7, 48, 0}, {0, 64, 0})},
    {'.', 0, PATH({0, 56, 0}, {0, 57, 0})},
    {'/', 26, PATH({26, 0, 0}, {0, 60, 0})},

    {STROKE_LEFT[0], 46, PATH({46, 30, 0}, {0, 30, 0}, UP, {17, 13, 0}, {0, 30, 0}, {17, 47, 0})},
    {STROKE_RIGHT[0], 46, PATH({0, 30, 0}, {46, 30, 0}, UP, {29, 13, 0}, {46, 30, 0}, {29, 47, 0})},
    {STROKE_UP[0], 34, PATH({17, 53, 0}, {17, 7, 0}, UP, {0, 24, 0}, {17, 7, 0}, {34, 24, 0})},
    {STROKE_DOWN[0], 34, PATH({17, 7, 0}, {17, 53, 0}, UP, {0, 36, 0}, {17, 53, 0}, {34, 36, 0})},
    {
        STROKE_BACKSPACE[0],
        72,
        PATH({40, 8, 0}, {72, 8, 6}, {72, 52, 6}, {20, 52, 4}, {0, 30, 4}, {20, 8, 4}, {42, 8, 0},
             UP, {34, 20, 0}, {54, 40, 0}, UP, {54, 20, 0}, {34, 40, 0}),
    },
    {
        STROKE_TAB[0],
        58,
        PATH({0, 30, 0}, {46, 30, 0}, UP, {30, 14, 0}, {46, 30, 0}, {30, 46, 0}, UP, {58, 12, 0},
             {58, 48, 0}),
    },
    {
        STROKE_CAPS[0],
        52,
        PATH({40, 27, 0}, {52, 27, 0}, {26, 0, 0}, {0, 27, 0}, {15, 27, 0}, {15, 43, 0},
             {37, 43, 0}, {37, 27, 0}, {52, 27, 0}, UP, {15, 58, 0}, {37, 58, 0}),
    },
    {
        STROKE_ENTER[0],
        52,
        PATH({52, 6, 0}, {52, 37, 6}, {0, 37, 0}, UP, {16, 21, 0}, {0, 37, 0}, {16, 53, 0}),
    },
    {
        STROKE_SHIFT[0],
        52,
        PATH({40, 31, 0}, {52, 31, 0}, {26, 3, 0}, {0, 31, 0}, {15, 31, 0}, {15, 57, 0},
             {37, 57, 0}, {37, 31, 0}, {52, 31, 0}),
    },
    {
        STROKE_MENU[0],
        42,
        PATH({0, 13, 0}, {42, 13, 0}, UP, {0, 30, 0}, {42, 30, 0}, UP, {0, 47, 0}, {42, 47, 0}),
    },
    {
        STROKE_VIEW[0],
        52,
        PATH({14, 42, 0}, {0, 42, 5}, {0, 6, 5}, {38, 6, 5}, {38, 18, 0}, UP, {30, 18, 0},
             {52, 18, 5}, {52, 54, 5}, {14, 54, 5}, {14, 18, 5}, {32, 18, 0}),
    },
    {
        STROKE_DOTS[0],
        40,
        PATH({0, 30, 0}, {0, 30, 0}, UP, {20, 30, 0}, {20, 30, 0}, UP, {40, 30, 0}, {40, 30, 0}),
    },
};

static const struct glyph *glyph_of(char character) {
    for (size_t at = 0U; at < sizeof glyphs / sizeof glyphs[0]; at++) {
        if (glyphs[at].character == character) {
            return &glyphs[at];
        }
    }
    return NULL;
}

static struct point on_picture(const struct path_point *point, struct point origin,
                               struct point scale) {
    return (struct point){
        origin.x + ((float)point->x * scale.x),
        origin.y + ((float)point->y * scale.y),
    };
}

// The point that lies that far from one point on the way to another.
static struct point towards(struct point from, struct point to, float distance) {
    const float length = hypotf(to.x - from.x, to.y - from.y);
    const float share = length > 0.0F ? fminf(distance / length, 1.0F) : 0.0F;
    return (struct point){from.x + ((to.x - from.x) * share), from.y + ((to.y - from.y) * share)};
}

void strokes_add_path(struct shapes *shapes, const struct path_point *path, struct point origin,
                      struct point scale, struct writing writing) {
    // Where the pen is, or nothing to draw from yet.
    struct point pen = {0.0F, 0.0F};
    bool is_down = false;
    for (const struct path_point *at = path; at->x != PATH_END; at++) {
        if (at->x == PATH_UP) {
            is_down = false;
            continue;
        }
        const struct point here = on_picture(at, origin, scale);
        if (is_down && at->bend > 0) {
            const float bend = (float)at->bend * fabsf(scale.x);
            const struct point before = towards(here, pen, bend);
            const struct point after = towards(here, on_picture(at + 1, origin, scale), bend);
            shapes_add_line(shapes, pen, before, writing.thickness, writing.rgb);
            shapes_add_bend(shapes, before, here, after, writing.thickness, writing.rgb);
            pen = after;
        } else {
            if (is_down) {
                shapes_add_line(shapes, pen, here, writing.thickness, writing.rgb);
            }
            pen = here;
        }
        is_down = true;
    }
}

void strokes_add(struct shapes *shapes, const char *text, struct point middle,
                 struct writing writing) {
    float width = -SPACING;
    for (const char *at = text; *at != '\0'; at++) {
        const struct glyph *glyph = glyph_of(*at);
        width += glyph != NULL ? (float)glyph->width + SPACING : 0.0F;
    }
    // The lines go half their thickness beyond the grid on both sides.
    const float scale = (writing.height - writing.thickness) / GRID_HEIGHT;
    struct point origin = {
        middle.x - (width * scale / 2.0F),
        middle.y - (GRID_HEIGHT * scale / 2.0F),
    };
    for (const char *at = text; *at != '\0'; at++) {
        const struct glyph *glyph = glyph_of(*at);
        if (glyph != NULL) {
            strokes_add_path(shapes, glyph->path, origin, (struct point){scale, scale}, writing);
            origin.x += ((float)glyph->width + SPACING) * scale;
        }
    }
}
