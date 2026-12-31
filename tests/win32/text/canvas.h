// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// A bitmap in memory that text is drawn into, and what can be said of the black pixels in it. It
// needs no window and no display.

#ifndef PP_TEXT_CANVAS_H
#define PP_TEXT_CANVAS_H

#include <stdbool.h>
#include <stdint.h>

#include <windows.h>

#define PP_CANVAS_WIDTH 640
#define PP_CANVAS_HEIGHT 320
#define PP_CANVAS_PIXELS (PP_CANVAS_WIDTH * PP_CANVAS_HEIGHT)

// Where the text of pp_canvas_text starts, on its baseline. Heights up to 200 pixels fit.
#define PP_ORIGIN_X 40
#define PP_BASELINE 240

struct pp_canvas {
    HDC context;
    HBITMAP bitmap;
    HGDIOBJ old_bitmap;
    // The 32-bit pixels of the bitmap, the top row first.
    uint32_t *pixels;
};

// What is black in the canvas: the box around it, relative to the origin of the text, how many
// pixels are black, and a hash of which ones of the box are. Two letters with the same box, count
// and hash have the same shape. An empty picture has no pixels and a box of zeros.
struct pp_shape {
    int left;
    int top;
    int width;
    int height;
    unsigned ink;
    uint64_t hash;
};

// Makes the bitmap and its device context, with black text, a transparent background and the
// text's position on its baseline. False when GDI cannot.
bool pp_canvas_open(struct pp_canvas *canvas);
void pp_canvas_close(struct pp_canvas *canvas);
void pp_canvas_clear(const struct pp_canvas *canvas);
struct pp_shape pp_canvas_shape(const struct pp_canvas *canvas);
bool pp_same_shape(struct pp_shape one, struct pp_shape other);

// A font of the face for the default charset, whose edges are hard, so that a pixel is black or
// white. A negative height is that of the em, a positive one that of the cell.
HFONT pp_hard_font(const WCHAR *face, int height, int width);

// Clears the canvas and draws the text with the font at the origin, then gives what is black.
struct pp_shape pp_canvas_text(const struct pp_canvas *canvas, HFONT font, const WCHAR *text,
                               int length);
// The same for text in bytes, which TextOutA reads with the code page of the font.
struct pp_shape pp_canvas_bytes(const struct pp_canvas *canvas, HFONT font, const char *bytes,
                                int length);
// The same for one letter in a font of the face that lives for this call.
struct pp_shape pp_letter_shape(const struct pp_canvas *canvas, const WCHAR *face, int height,
                                WCHAR letter);

// Writes 1 for each black pixel and 0 for each other one, PP_CANVAS_PIXELS bytes.
void pp_canvas_mask(const struct pp_canvas *canvas, uint8_t *mask);
// How many black pixels of one mask have no black pixel of the other within one pixel, counted
// both ways, when the first is moved by (x, y) pixels first. Two ways to fill one shape, which
// differ along its edges alone, give none or few.
unsigned pp_mask_stray(const uint8_t *moved, const uint8_t *fixed, int x, int y);

#endif
