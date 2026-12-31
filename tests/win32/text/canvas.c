// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "canvas.h"

#include <string.h>

static bool is_black(const struct pp_canvas *canvas, int column, int row) {
    return (canvas->pixels[(row * PP_CANVAS_WIDTH) + column] & 0x00FFFFFFU) != 0x00FFFFFFU;
}

bool pp_canvas_open(struct pp_canvas *canvas) {
    BITMAPINFO info;
    memset(&info, 0, sizeof(info));
    info.bmiHeader.biSize = sizeof(info.bmiHeader);
    info.bmiHeader.biWidth = PP_CANVAS_WIDTH;
    info.bmiHeader.biHeight = -PP_CANVAS_HEIGHT;
    info.bmiHeader.biPlanes = 1;
    info.bmiHeader.biBitCount = 32;
    info.bmiHeader.biCompression = BI_RGB;
    memset(canvas, 0, sizeof(*canvas));
    void *bits = NULL;
    canvas->context = CreateCompatibleDC(NULL);
    if (canvas->context == NULL) {
        return false;
    }
    canvas->bitmap = CreateDIBSection(canvas->context, &info, DIB_RGB_COLORS, &bits, NULL, 0U);
    if (canvas->bitmap == NULL) {
        (void)DeleteDC(canvas->context);
        canvas->context = NULL;
        return false;
    }
    canvas->pixels = bits;
    canvas->old_bitmap = SelectObject(canvas->context, canvas->bitmap);
    (void)SetTextColor(canvas->context, RGB(0, 0, 0));
    (void)SetBkMode(canvas->context, TRANSPARENT);
    (void)SetTextAlign(canvas->context, TA_BASELINE | TA_LEFT);
    pp_canvas_clear(canvas);
    return true;
}

void pp_canvas_close(struct pp_canvas *canvas) {
    if (canvas->context != NULL) {
        (void)SelectObject(canvas->context, canvas->old_bitmap);
        (void)DeleteObject(canvas->bitmap);
        (void)DeleteDC(canvas->context);
        canvas->context = NULL;
    }
}

void pp_canvas_clear(const struct pp_canvas *canvas) {
    (void)GdiFlush();
    memset(canvas->pixels, 0xFF, (size_t)PP_CANVAS_PIXELS * sizeof(canvas->pixels[0]));
}

// FNV-1a over the positions of the black pixels in the box.
static uint64_t hash_box(const struct pp_canvas *canvas, int left, int top, int right, int bottom) {
    uint64_t hash = 1469598103934665603ULL;
    for (int row = top; row <= bottom; row++) {
        for (int column = left; column <= right; column++) {
            if (is_black(canvas, column, row)) {
                hash ^= ((uint64_t)(unsigned)(row - top) << 32U) | (unsigned)(column - left);
                hash *= 1099511628211ULL;
            }
        }
    }
    return hash;
}

struct pp_shape pp_canvas_shape(const struct pp_canvas *canvas) {
    struct pp_shape shape = {0, 0, 0, 0, 0U, 0U};
    int left = PP_CANVAS_WIDTH;
    int top = PP_CANVAS_HEIGHT;
    int right = -1;
    int bottom = -1;
    (void)GdiFlush();
    for (int row = 0; row < PP_CANVAS_HEIGHT; row++) {
        for (int column = 0; column < PP_CANVAS_WIDTH; column++) {
            if (is_black(canvas, column, row)) {
                left = column < left ? column : left;
                top = row < top ? row : top;
                right = column > right ? column : right;
                bottom = row > bottom ? row : bottom;
                shape.ink++;
            }
        }
    }
    if (shape.ink == 0U) {
        return shape;
    }
    shape.left = left - PP_ORIGIN_X;
    shape.top = top - PP_BASELINE;
    shape.width = right - left + 1;
    shape.height = bottom - top + 1;
    shape.hash = hash_box(canvas, left, top, right, bottom);
    return shape;
}

bool pp_same_shape(struct pp_shape one, struct pp_shape other) {
    return (one.width == other.width && one.height == other.height && one.ink == other.ink &&
            one.hash == other.hash) != 0;
}

HFONT pp_hard_font(const WCHAR *face, int height, int width) {
    return CreateFontW(height, width, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE, DEFAULT_CHARSET,
                       OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, NONANTIALIASED_QUALITY,
                       DEFAULT_PITCH, face);
}

struct pp_shape pp_canvas_text(const struct pp_canvas *canvas, HFONT font, const WCHAR *text,
                               int length) {
    HGDIOBJ old_font = SelectObject(canvas->context, font);
    pp_canvas_clear(canvas);
    (void)TextOutW(canvas->context, PP_ORIGIN_X, PP_BASELINE, text, length);
    const struct pp_shape shape = pp_canvas_shape(canvas);
    (void)SelectObject(canvas->context, old_font);
    return shape;
}

struct pp_shape pp_canvas_bytes(const struct pp_canvas *canvas, HFONT font, const char *bytes,
                                int length) {
    HGDIOBJ old_font = SelectObject(canvas->context, font);
    pp_canvas_clear(canvas);
    (void)TextOutA(canvas->context, PP_ORIGIN_X, PP_BASELINE, bytes, length);
    const struct pp_shape shape = pp_canvas_shape(canvas);
    (void)SelectObject(canvas->context, old_font);
    return shape;
}

struct pp_shape pp_letter_shape(const struct pp_canvas *canvas, const WCHAR *face, int height,
                                WCHAR letter) {
    struct pp_shape shape = {0, 0, 0, 0, 0U, 0U};
    HFONT font = pp_hard_font(face, height, 0);
    if (font != NULL) {
        shape = pp_canvas_text(canvas, font, &letter, 1);
        (void)DeleteObject(font);
    }
    return shape;
}

void pp_canvas_mask(const struct pp_canvas *canvas, uint8_t *mask) {
    (void)GdiFlush();
    for (int row = 0; row < PP_CANVAS_HEIGHT; row++) {
        for (int column = 0; column < PP_CANVAS_WIDTH; column++) {
            mask[(row * PP_CANVAS_WIDTH) + column] = is_black(canvas, column, row) ? 1U : 0U;
        }
    }
}

// Whether the mask, moved by (x, y), is black at the pixel.
static bool black_at(const uint8_t *mask, int x, int y, int column, int row) {
    column -= x;
    row -= y;
    return (column >= 0 && column < PP_CANVAS_WIDTH && row >= 0 && row < PP_CANVAS_HEIGHT &&
            mask[(row * PP_CANVAS_WIDTH) + column] != 0U) != 0;
}

// Whether the mask, moved by (x, y), is black at the pixel or beside it.
static bool black_near(const uint8_t *mask, int x, int y, int column, int row) {
    for (int down = -1; down <= 1; down++) {
        for (int right = -1; right <= 1; right++) {
            if (black_at(mask, x, y, column + right, row + down)) {
                return true;
            }
        }
    }
    return false;
}

unsigned pp_mask_stray(const uint8_t *moved, const uint8_t *fixed, int x, int y) {
    unsigned stray = 0U;
    for (int row = 0; row < PP_CANVAS_HEIGHT; row++) {
        for (int column = 0; column < PP_CANVAS_WIDTH; column++) {
            if (black_at(moved, x, y, column, row) && !black_near(fixed, 0, 0, column, row)) {
                stray++;
            }
            if (black_at(fixed, 0, 0, column, row) && !black_near(moved, x, y, column, row)) {
                stray++;
            }
        }
    }
    return stray;
}
