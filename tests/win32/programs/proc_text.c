// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_text.exe, GDI text in three processes at once (docs/design/fonts.md). Each process has its
// own lists of fonts, but in the app all of them use one FreeType, one set of mapped font files and
// one lock. The program starts two children of itself. All three draw Tahoma in many sizes and a
// bitmap font again and again, and each compares every picture with its first one, pixel for pixel.
// One child ends by itself and the other is terminated while it draws, and the parent goes on
// drawing after each end. A child reports through its exit code and a counter in its page, and
// prints nothing.

#include <stdbool.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

#include <windows.h>

#include "child_process.h"
#include "test_output.h"

#define PROGRAM "proc_text"
#define SAMPLE L"Paneport 0123"
#define SAMPLE_LENGTH 13

#define IMAGE_WIDTH 192
#define IMAGE_HEIGHT 32
#define IMAGE_PIXELS (IMAGE_WIDTH * IMAGE_HEIGHT)

// More sizes than GDI keeps for a process when no DC uses them, ten, so that every round opens and
// closes faces of the one library.
#define SMALLEST_HEIGHT 8
#define TRUETYPE_SIZES 16
// The sizes of Tahoma, and the bitmap font.
#define PICTURES (TRUETYPE_SIZES + 1)
#define BITMAP_FAMILY L"MS Sans Serif"
#define BITMAP_HEIGHT 13

#define OUTLINE_BYTES 2048U
#define TABLE_BYTES 54U

// The rounds of the child that ends by itself, the rounds that the other has made before it is
// terminated, and those of the parent after each end.
#define LEAVING_ROUNDS 100
#define KILLED_AFTER_ROUNDS 5
#define ROUNDS_AFTER_END 10

#define EXIT_DIFFERENT 5
#define EXIT_KILLED 6

// What one font gives: the pixels of the sample, and for a TrueType font also the gray picture of
// one glyph and the head table, which GDI hands out without drawing.
struct picture {
    uint32_t pixels[IMAGE_PIXELS];
    BYTE outline[OUTLINE_BYTES];
    BYTE table[TABLE_BYTES];
};

struct canvas {
    HDC context;
    HBITMAP bitmap;
    HGDIOBJ old_bitmap;
    const uint32_t *bits;
    struct picture first[PICTURES];
    struct picture now;
};

// The canvas of this process. A child ends with it as it is.
static struct canvas *g_canvas;

static bool open_canvas(void) {
    struct canvas *canvas = calloc(1U, sizeof(*canvas));
    if (canvas == NULL) {
        return false;
    }
    BITMAPINFO info;
    memset(&info, 0, sizeof(info));
    info.bmiHeader.biSize = sizeof(info.bmiHeader);
    info.bmiHeader.biWidth = IMAGE_WIDTH;
    info.bmiHeader.biHeight = -IMAGE_HEIGHT;
    info.bmiHeader.biPlanes = 1;
    info.bmiHeader.biBitCount = 32;
    info.bmiHeader.biCompression = BI_RGB;
    void *bits = NULL;
    canvas->context = CreateCompatibleDC(NULL);
    canvas->bitmap = CreateDIBSection(canvas->context, &info, DIB_RGB_COLORS, &bits, NULL, 0U);
    if (canvas->context == NULL || canvas->bitmap == NULL) {
        free(canvas);
        return false;
    }
    canvas->bits = bits;
    canvas->old_bitmap = SelectObject(canvas->context, canvas->bitmap);
    g_canvas = canvas;
    return true;
}

static void close_canvas(struct canvas *canvas) {
    (void)SelectObject(canvas->context, canvas->old_bitmap);
    (void)DeleteObject(canvas->bitmap);
    (void)DeleteDC(canvas->context);
    free(canvas);
}

// Draws the picture of one index into canvas->now. Returns whether the font was the one asked for
// and every call succeeded.
static bool draw_picture(struct canvas *canvas, int index) {
    const bool truetype = index < TRUETYPE_SIZES;
    const WCHAR *family = truetype ? L"Tahoma" : BITMAP_FAMILY;
    const int height = truetype ? SMALLEST_HEIGHT + index : BITMAP_HEIGHT;
    HFONT font = CreateFontW(-height, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE, DEFAULT_CHARSET,
                             OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS, DEFAULT_QUALITY,
                             DEFAULT_PITCH, family);
    if (font == NULL) {
        return false;
    }
    HGDIOBJ old_font = SelectObject(canvas->context, font);
    WCHAR name[LF_FACESIZE] = L"";
    (void)GetTextFaceW(canvas->context, LF_FACESIZE, name);
    const RECT area = {0, 0, IMAGE_WIDTH, IMAGE_HEIGHT};
    (void)FillRect(canvas->context, &area, GetStockObject(WHITE_BRUSH));
    bool drawn = (wcscmp(name, family) == 0 &&
                  TextOutW(canvas->context, 2, 2, SAMPLE, SAMPLE_LENGTH) != 0) != 0;
    (void)GdiFlush();
    memset(&canvas->now, 0, sizeof(canvas->now));
    memcpy(canvas->now.pixels, canvas->bits, sizeof(canvas->now.pixels));
    if (truetype) {
        const MAT2 identity = {{0, 1}, {0, 0}, {0, 0}, {0, 1}};
        GLYPHMETRICS metrics;
        const DWORD size = GetGlyphOutlineW(canvas->context, L'g', GGO_GRAY8_BITMAP, &metrics,
                                            OUTLINE_BYTES, canvas->now.outline, &identity);
        // The head table, by its tag in the order of the file.
        const DWORD read =
            GetFontData(canvas->context, 0x64616568U, 0U, canvas->now.table, TABLE_BYTES);
        drawn = (drawn && size != GDI_ERROR && size <= OUTLINE_BYTES && read == TABLE_BYTES) != 0;
    }
    (void)SelectObject(canvas->context, old_font);
    (void)DeleteObject(font);
    return drawn;
}

// Draws the first pictures. Each must have text in it.
static bool draw_first(struct canvas *canvas) {
    for (int index = 0; index < PICTURES; index++) {
        if (!draw_picture(canvas, index)) {
            return false;
        }
        bool inked = false;
        for (int pixel = 0; pixel < IMAGE_PIXELS; pixel++) {
            inked = (inked || (canvas->now.pixels[pixel] & 0xFFFFFFU) != 0xFFFFFFU) != 0;
        }
        if (!inked) {
            return false;
        }
        canvas->first[index] = canvas->now;
    }
    return true;
}

// Compares what was drawn and read, and not the padding that the struct may have.
static bool same_picture(const struct picture *one, const struct picture *other) {
    return (memcmp(one->pixels, other->pixels, sizeof(one->pixels)) == 0 &&
            memcmp(one->outline, other->outline, sizeof(one->outline)) == 0 &&
            memcmp(one->table, other->table, sizeof(one->table)) == 0) != 0;
}

// Draws every picture again and compares it with the first one. Returns the index of the first
// that differs or cannot be drawn, or -1.
static int draw_round(struct canvas *canvas) {
    for (int index = 0; index < PICTURES; index++) {
        if (!draw_picture(canvas, index) || !same_picture(&canvas->now, &canvas->first[index])) {
            return index;
        }
    }
    return -1;
}

static bool check_round(struct pp_test_run *run, struct canvas *canvas) {
    const int different = draw_round(canvas);
    if (different >= 0) {
        pp_test_line(run, PROGRAM ": picture %d of the parent changed", different);
    }
    return pp_test_check(run, different < 0, "the parent's pictures stay the same");
}

static bool check_rounds(struct pp_test_run *run, struct canvas *canvas, int rounds) {
    for (int round = 0; round < rounds; round++) {
        if (!check_round(run, canvas)) {
            return false;
        }
    }
    return true;
}

// A child draws until it has made its rounds, when it leaves, and otherwise until it is
// terminated. Its page holds the count of its rounds.
static int draw_as_child(int argc, char **argv) {
    struct pp_child_self self;
    if (!pp_child_self_open(&self, PROGRAM, argc, argv)) {
        return PP_CHILD_EXIT_SETUP;
    }
    const bool leaves = strcmp(self.option, "leave") == 0;
    volatile LONG *rounds = self.page;
    if (!open_canvas() || !draw_first(g_canvas) || !pp_child_self_ready(&self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    while (!leaves || *rounds < LEAVING_ROUNDS) {
        if (draw_round(g_canvas) >= 0) {
            return EXIT_DIFFERENT;
        }
        (void)InterlockedIncrement(rounds);
        if (pp_child_self_over(&self)) {
            return PP_CHILD_EXIT_ORPHAN;
        }
    }
    // It leaves with its fonts and its canvas as they are, as a program that does not tidy up.
    return 0;
}

static void draw_as_parent(struct pp_test_run *run, struct canvas *canvas) {
    struct pp_child leaving = {0};
    struct pp_child killed = {0};
    if (pp_child_start(run, &leaving, "child", 1U, "leave") &&
        pp_child_start(run, &killed, "child", 2U, "stay") && pp_child_wait_ready(run, &leaving) &&
        pp_child_wait_ready(run, &killed)) {
        // Draws beside both children until the first has ended.
        const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_END_BOUND_MS);
        bool same = true;
        while (same && pp_child_runs(&leaving) && pp_ticks_now() < end) {
            same = check_round(run, canvas);
        }
        const bool left = (pp_child_ends_with(run, &leaving, 0U) && same &&
                           check_rounds(run, canvas, ROUNDS_AFTER_END)) != 0;
        pp_test_line(run, PROGRAM ": a child that ended by itself %s", pp_test_verdict(left));

        const volatile LONG *rounds = killed.page;
        const bool drawing =
            (pp_test_check(run, pp_wait_for_count(killed.process, rounds, KILLED_AFTER_ROUNDS),
                           "the second child draws") &&
             check_round(run, canvas) &&
             pp_test_check(run, pp_wait_for_count(killed.process, rounds, *rounds + 1),
                           "the second child still draws")) != 0;
        const bool ended = (pp_child_kill(run, &killed, EXIT_KILLED) && drawing &&
                            check_rounds(run, canvas, ROUNDS_AFTER_END)) != 0;
        pp_test_line(run, PROGRAM ": a child that was terminated %s", pp_test_verdict(ended));
    }
    pp_child_release(&leaving);
    pp_child_release(&killed);
}

int main(int argc, char **argv) {
    if (argc > 1 && strcmp(argv[1], "child") == 0) {
        return draw_as_child(argc, argv);
    }
    struct pp_test_run run = {.program = PROGRAM, .failures = 0U, .output_failed = false};
    pp_test_line(&run, PROGRAM ": an %s build", PP_TEST_ARCHITECTURE);
    if (pp_test_check(&run, open_canvas(), "GDI makes a bitmap")) {
        const bool drawn = pp_test_check(&run, draw_first(g_canvas), "GDI draws every font");
        pp_test_line(&run, PROGRAM ": first pictures %s", pp_test_verdict(drawn));
        if (drawn) {
            draw_as_parent(&run, g_canvas);
        }
        close_canvas(g_canvas);
    }
    return pp_test_finish(&run, 0);
}
