// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "gamecheck_test.h"

#include <math.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "draw.h"
#include "readback.h"
#include "self_test.h"
#include "unseen.h"
#include "watched.h"

__attribute__((used)) static const char test_mark[] = PP_GAMECHECK_TEST_MARK;

#define EXIT_USAGE 2
#define LARGEST_SIDE 16384UL
// The longest that --unseen runs, in milliseconds.
#define LONGEST_RUN 600000UL

// ---- The scenes -----------------------------------------------------------------------------

static void mark(struct scene *scene, const unsigned *parts, size_t count, uint8_t marks) {
    for (size_t at = 0U; at < count; at++) {
        scene->marks[parts[at]] = marks;
    }
}

static void mark_keys(struct scene *scene, const unsigned *scan_codes, size_t count,
                      uint8_t marks) {
    for (size_t at = 0U; at < count; at++) {
        scene->marks[layout_part_of_key(scan_codes[at])] = marks;
    }
}

#define COUNT(array) (sizeof(array) / sizeof((array)[0]))

// Nothing came yet.
static struct scene scene_at_rest(void) { return (struct scene){.ball = 0.3F, .frames = 80}; }

// Every kind of part in each of its looks.
static struct scene scene_lit(const struct layout *layout) {
    static const unsigned held_keys[] = {0x11U, 0x20U, 0x2aU, 0x39U, KEY_EXTENDED | 0x48U};
    static const unsigned used_keys[] = {
        0x01U,
        0x02U,
        0x03U,
        0x0fU,
        0x1eU,
        0x1fU,
        0x10U,
        0x12U,
        0x13U,
        0x1dU,
        0x1cU,
        0x3fU,
        KEY_EXTENDED | 0x4bU,
    };
    static const unsigned held[] = {
        PART_PAD_A,      PART_PAD_UP,       PART_RIGHT_SHOULDER, PART_LEFT_TRIGGER,
        PART_FIRST_SLOT, PART_RIGHT_STICK,  PART_MOUSE_LEFT,     PART_WHEEL_UP,
        PART_MOTION,     PART_LEFT_SPEAKER, PART_MOUSE_BACK,     PART_RIGHT_TRIGGER,
    };
    static const unsigned used[] = {
        PART_PAD_B,      PART_PAD_X,         PART_PAD_RIGHT,      PART_PAD_MENU,
        PART_LEFT_STICK, PART_LEFT_SHOULDER, PART_FIRST_SLOT + 1, PART_MOUSE_RIGHT,
        PART_WHEEL_DOWN, PART_RIGHT_SPEAKER, PART_MOUSE_MIDDLE,   PART_OTHER_KEY,
    };
    struct scene scene = {
        .sticks = {{-0.6F, 0.75F}, {0.35F, -0.2F}},
        .stick_moved = {true, true},
        .triggers = {0.7F, 0.25F},
        .motion = {0.55F, 0.4F},
        .has_pointer = true,
        .ball = 0.72F,
        .frames = 60,
    };
    mark_keys(&scene, held_keys, COUNT(held_keys), MARK_HELD | MARK_USED);
    mark_keys(&scene, used_keys, COUNT(used_keys), MARK_USED);
    mark(&scene, held, COUNT(held), MARK_HELD | MARK_USED);
    mark(&scene, used, COUNT(used), MARK_USED);
    // Between the gamepad and the outer edge, where most presets have no control.
    scene.pointer_x = (layout->width / 2.0F) + (118.0F * layout->unit);
    scene.pointer_y = 218.0F * layout->unit;
    return scene;
}

// ---- The pixels -----------------------------------------------------------------------------

static int fail(const char *call, HRESULT result) {
    (void)fprintf(stderr, "gamecheck_test: %s failed, HRESULT 0x%08lX\n", call,
                  (unsigned long)result);
    return EXIT_FAILURE;
}

static bool write_rows(const struct drawing *drawing, const D3D11_MAPPED_SUBRESOURCE *mapped,
                       const char *path) {
    FILE *file = fopen(path, "wb");
    if (file == NULL) {
        return false;
    }
    const size_t row = (size_t)drawing->width * 4U;
    bool written = true;
    for (unsigned y = 0U; y < drawing->height && written; y++) {
        const uint8_t *from = (const uint8_t *)mapped->pData + ((size_t)y * mapped->RowPitch);
        written = fwrite(from, 1U, row, file) == row;
    }
    if (fclose(file) != 0) {
        return false;
    }
    return written;
}

// Copies the picture to where the processor can read it, and writes it out.
static int write_picture(const struct drawing *drawing, const char *path) {
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D *copy = NULL;
    D3D11_MAPPED_SUBRESOURCE mapped = {0};
    ID3D11Texture2D_GetDesc(drawing->picture, &description);
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    HRESULT result = ID3D11Device_CreateTexture2D(drawing->device, &description, NULL, &copy);
    if (FAILED(result)) {
        return fail("ID3D11Device::CreateTexture2D", result);
    }
    ID3D11DeviceContext_CopyResource(drawing->context, (ID3D11Resource *)copy,
                                     (ID3D11Resource *)drawing->picture);
    int code = EXIT_SUCCESS;
    result = ID3D11DeviceContext_Map(drawing->context, (ID3D11Resource *)copy, 0U, D3D11_MAP_READ,
                                     0U, &mapped);
    if (FAILED(result)) {
        code = fail("ID3D11DeviceContext::Map", result);
    } else {
        if (!write_rows(drawing, &mapped, path)) {
            (void)fprintf(stderr, "gamecheck_test: could not write %s\n", path);
            code = EXIT_FAILURE;
        }
        ID3D11DeviceContext_Unmap(drawing->context, (ID3D11Resource *)copy, 0U);
    }
    (void)ID3D11Texture2D_Release(copy);
    return code;
}

static int draw_picture(const char *name, unsigned width, unsigned height, const char *path) {
    struct drawing drawing = {0};
    struct draw_result result = draw_open(&drawing, NULL, width, height);
    if (result.failed_call == NULL) {
        const struct scene scene =
            strcmp(name, "lit") == 0 ? scene_lit(&drawing.layout) : scene_at_rest();
        result = draw_scene(&drawing, &scene);
    }
    int code = EXIT_SUCCESS;
    if (result.failed_call != NULL) {
        code = fail(result.failed_call, result.result);
    } else {
        code = write_picture(&drawing, path);
        (void)printf("picture: %s, %u x %u, %u shapes of %u\n", name, width, height,
                     drawing.shapes.count, SHAPE_LIMIT);
    }
    draw_close(&drawing);
    return code;
}

// ---- The places -----------------------------------------------------------------------------

static const char *const part_names[PART_COUNT - KEY_COUNT] = {
    "pad up",       "pad right",     "pad down",   "pad left",    "pad view",     "pad menu",
    "left stick",   "right stick",   "pad LB",     "pad RB",      "pad A",        "pad B",
    "pad X",        "pad Y",         "pad LT",     "pad RT",      "slot 1",       "slot 2",
    "slot 3",       "slot 4",        "mouse left", "mouse right", "mouse middle", "mouse forward",
    "mouse back",   "wheel up",      "wheel down", "wheel left",  "wheel right",  "motion",
    "left speaker", "right speaker", "circle",     "line",
};

void gamecheck_test_part_name(unsigned part, char *name, size_t size) {
    if (part < KEY_COUNT) {
        (void)snprintf(name, size, "key %03X", layout_key(part)->scan_code);
    } else {
        (void)snprintf(name, size, "%s", part_names[part - KEY_COUNT]);
    }
}

void gamecheck_test_print_part(unsigned part) {
    char name[GAMECHECK_TEST_NAME_BYTES];
    gamecheck_test_part_name(part, name, sizeof name);
    (void)printf("%s", name);
}

static int print_parts(unsigned width, unsigned height) {
    struct layout layout;
    layout_make(&layout, width, height);
    for (unsigned part = 0U; part < PART_COUNT; part++) {
        const struct box *box = &layout.parts[part];
        gamecheck_test_print_part(part);
        (void)printf(": %.0f %.0f %.0f %.0f\n", (double)box->left, (double)box->top,
                     (double)box->width, (double)box->height);
    }
    return EXIT_SUCCESS;
}

static bool is_inside(const struct box *inner, const struct box *outer) {
    if (inner->left < outer->left || inner->top < outer->top ||
        inner->left + inner->width > outer->left + outer->width) {
        return false;
    }
    return inner->top + inner->height <= outer->top + outer->height;
}

static bool overlap(const struct box *one, const struct box *other) {
    if (one->left >= other->left + other->width || other->left >= one->left + one->width ||
        one->top >= other->top + other->height) {
        return false;
    }
    return other->top < one->top + one->height;
}

static bool is_tiny(const struct box *box) { return fminf(box->width, box->height) < 3.0F; }

// The ticks reach into the picture in the middle of each side; the parts keep off them.
static bool is_on_a_tick(const struct layout *layout, const struct box *box) {
    const float thick = layout->frame * 2.0F;
    const float across = (layout->width - thick) / 2.0F;
    const float down = (layout->height - thick) / 2.0F;
    const struct box ticks[4] = {
        {across, 0.0F, thick, layout->tick},
        {across, layout->height - layout->tick, thick, layout->tick},
        {0.0F, down, layout->tick, thick},
        {layout->width - layout->tick, down, layout->tick, thick},
    };
    for (size_t at = 0U; at < COUNT(ticks); at++) {
        if (overlap(&ticks[at], box)) {
            return true;
        }
    }
    return false;
}

static unsigned complain(const char *problem, unsigned part) {
    (void)printf("layout: ");
    gamecheck_test_print_part(part);
    (void)printf(" %s\n", problem);
    return 1U;
}

// Whether a part keeps off the outline of a group that it does not belong to.
static bool belongs_to_gamepad(unsigned part) {
    if (part < PART_PAD_UP) {
        return false;
    }
    return part <= PART_LAST_SLOT;
}

static bool belongs_to_mouse(unsigned part) {
    if (part < PART_MOUSE_LEFT) {
        return false;
    }
    return part <= PART_MOTION;
}

// Counts what is wrong with one part of a layout.
static unsigned check_part(const struct layout *layout, unsigned part) {
    const struct box *box = &layout->parts[part];
    const struct box inside = {
        layout->frame,
        layout->frame,
        layout->width - (2.0F * layout->frame),
        layout->height - (2.0F * layout->frame),
    };
    unsigned problems = 0U;
    if (!is_inside(box, &inside)) {
        problems += complain("is not inside the frame", part);
    }
    if (is_tiny(box)) {
        problems += complain("is too small to see", part);
    }
    if (is_on_a_tick(layout, box)) {
        problems += complain("lies on a tick of the frame", part);
    }
    if ((!belongs_to_gamepad(part) && overlap(box, &layout->gamepad)) ||
        (!belongs_to_mouse(part) && overlap(box, &layout->mouse))) {
        problems += complain("lies on the gamepad or the mouse", part);
    }
    for (unsigned other = part + 1U; other < PART_COUNT; other++) {
        if (overlap(box, &layout->parts[other])) {
            problems += complain("lies on another part", part);
        }
    }
    return problems;
}

unsigned gamecheck_test_check_size(unsigned width, unsigned height) {
    struct layout layout;
    layout_make(&layout, width, height);
    unsigned problems = 0U;
    for (unsigned part = 0U; part < PART_COUNT; part++) {
        problems += check_part(&layout, part);
    }
    const struct box *circle = &layout.parts[PART_CIRCLE];
    if (circle->width != circle->height) {
        problems += complain("is no circle", PART_CIRCLE);
    }
    const struct box *key = &layout.parts[layout_part_of_key(0x11U)];
    (void)printf("layout: %4u x %4u: %u parts, W is %.0f x %.0f pixels: %s\n", width, height,
                 (unsigned)PART_COUNT, (double)key->width, (double)key->height,
                 problems == 0U ? "passed" : "FAILED");
    return problems;
}

// First the pictures that PictureArea.cs makes on the two sizes of screen that the supported phones
// have, 2622 x 1206 and 2868 x 1320: the whole screen, 16:9, 16:10 and 4:3, then those three beside
// the controls, and 16:9 there at 80 and at 120 percent. After them other sizes that a monitor has.
static int check_layout(void) {
    static const unsigned sizes[][2] = {
        {2622U, 1206U}, {2144U, 1206U}, {1930U, 1206U}, {1608U, 1206U}, {1736U, 976U},
        {1562U, 976U},  {1302U, 976U},  {1390U, 782U},  {2084U, 1172U}, {2868U, 1320U},
        {2346U, 1320U}, {2112U, 1320U}, {1760U, 1320U}, {1902U, 1070U}, {1712U, 1070U},
        {1426U, 1070U}, {1522U, 856U},  {2282U, 1284U}, {1920U, 1080U}, {1280U, 720U},
        {1280U, 800U},  {1024U, 768U},  {1280U, 1024U}, {800U, 600U},   {640U, 480U},
        {1024U, 512U},
    };
    unsigned problems = 0U;
    for (size_t at = 0U; at < COUNT(sizes); at++) {
        problems += gamecheck_test_check_size(sizes[at][0], sizes[at][1]);
    }
    // The check has to find a part that lies wrong.
    struct layout layout;
    layout_make(&layout, sizes[0][0], sizes[0][1]);
    layout.parts[PART_CIRCLE].left = layout.parts[PART_FIRST_KEY].left;
    layout.parts[PART_CIRCLE].top = layout.parts[PART_FIRST_KEY].top;
    if (check_part(&layout, PART_FIRST_KEY) == 0U) {
        (void)printf("layout: a circle on the first key was not found\n");
        problems++;
    } else {
        (void)printf("layout: that one was moved there on purpose\n");
    }
    (void)printf("layout: %u problems\n", problems);
    return problems == 0U ? EXIT_SUCCESS : EXIT_FAILURE;
}

// ---- The arguments --------------------------------------------------------------------------

// A side of the picture, or 0 when the text is none.
static unsigned side_of(const char *text) {
    char *end = NULL;
    const unsigned long value = strtoul(text, &end, 10);
    return end == text || *end != '\0' || value > LARGEST_SIDE ? 0U : (unsigned)value;
}

// The mode --unseen with the way to end it and the length of the run, or 2 for wrong arguments.
static int run_unseen(const char *way, const char *length) {
    char *end = NULL;
    const unsigned long milliseconds = strtoul(length, &end, 10);
    const bool as_quit = strcmp(way, "quit") == 0;
    if ((!as_quit && strcmp(way, "close") != 0) || end == length || *end != '\0' ||
        milliseconds > LONGEST_RUN) {
        return EXIT_USAGE;
    }
    return unseen_run(as_quit, (unsigned)milliseconds);
}

bool gamecheck_test_wants_window(int argc, char *const *argv) {
    if (argc != 2) {
        return false;
    }
    return strcmp(argv[1], "--window") == 0;
}

// Runs a mode that takes nothing more, or gives EXIT_USAGE for a word that is none.
static int run_plain(const char *mode) {
    if (strcmp(mode, "--self-test") == 0) {
        return self_test_run();
    }
    if (strcmp(mode, "--layout") == 0) {
        return check_layout();
    }
    if (strcmp(mode, "--shapes") == 0) {
        return readback_check_shapes();
    }
    if (strcmp(mode, "--lit") == 0) {
        return watched_run(WATCHED_INPUT);
    }
    if (strcmp(mode, "--idle") == 0) {
        return watched_run(WATCHED_IDLE);
    }
    if (strcmp(mode, "--tone") == 0) {
        return watched_run(WATCHED_TONE);
    }
    return EXIT_USAGE;
}

int gamecheck_test_run(int argc, char *const *argv) {
    if (argc == 2) {
        const int code = run_plain(argv[1]);
        if (code != EXIT_USAGE) {
            return code;
        }
    }
    if (argc == 4 && strcmp(argv[1], "--unseen") == 0) {
        const int code = run_unseen(argv[2], argv[3]);
        if (code != EXIT_USAGE) {
            return code;
        }
    }
    if (argc == 4 && strcmp(argv[1], "--parts") == 0) {
        const unsigned width = side_of(argv[2]);
        const unsigned height = side_of(argv[3]);
        if (width != 0U && height != 0U) {
            return print_parts(width, height);
        }
    }
    if (argc == 6 && strcmp(argv[1], "--picture") == 0 &&
        (strcmp(argv[2], "rest") == 0 || strcmp(argv[2], "lit") == 0)) {
        const unsigned width = side_of(argv[3]);
        const unsigned height = side_of(argv[4]);
        if (width != 0U && height != 0U) {
            return draw_picture(argv[2], width, height, argv[5]);
        }
    }
    (void)fprintf(stderr, "usage: gamecheck_test --picture <rest|lit> <width> <height> <file> | "
                          "--layout | --parts <width> <height> | --self-test | "
                          "--unseen <close|quit> <milliseconds> | --shapes | --lit | --idle | "
                          "--tone | --window\n");
    return EXIT_USAGE;
}
