// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "readback.h"

#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "gamecheck_test.h"
#include "picture.h"

#define COLOR_WHITE 0xffffffU
// What each channel of a pixel of a white part is above.
#define BRIGHT_LEAST 200

// The picture where the processor can read it: rows of blue, green, red and alpha.
struct pixels {
    const uint8_t *data;
    size_t pitch;
    unsigned width;
    unsigned height;
};

// ---- One pixel ------------------------------------------------------------------------------

// The pixel that holds a place of the picture, or the nearest one.
static const uint8_t *pixel_at(const struct pixels *pixels, float x, float y) {
    const float inside_x = fminf(fmaxf(x, 0.0F), (float)pixels->width - 1.0F);
    const float inside_y = fminf(fmaxf(y, 0.0F), (float)pixels->height - 1.0F);
    return pixels->data + ((size_t)inside_y * pixels->pitch) + ((size_t)inside_x * 4U);
}

static bool is_bright(const struct pixels *pixels, float x, float y) {
    const uint8_t *pixel = pixel_at(pixels, x, y);
    return (pixel[0] > BRIGHT_LEAST && pixel[1] > BRIGHT_LEAST && pixel[2] > BRIGHT_LEAST) != 0;
}

// The light blue of what moves, 0x64d2ff.
static bool is_accent(const struct pixels *pixels, float x, float y) {
    const uint8_t *pixel = pixel_at(pixels, x, y);
    return (pixel[0] > 235 && pixel[1] > 190 && pixel[1] < 230 && pixel[2] > 80 &&
            pixel[2] < 130) != 0;
}

static bool is_color(const struct pixels *pixels, unsigned x, unsigned y, unsigned rgb) {
    const uint8_t *pixel = pixel_at(pixels, (float)x, (float)y);
    return (abs((int)pixel[0] - (int)(rgb & 0xffU)) <= 2 &&
            abs((int)pixel[1] - (int)(rgb >> 8U & 0xffU)) <= 2 &&
            abs((int)pixel[2] - (int)(rgb >> 16U & 0xffU)) <= 2) != 0;
}

// Whether the pixel at these shares of a box, from its upper left corner, is white.
static bool is_filled(const struct pixels *pixels, const struct box *box, float across,
                      float down) {
    return is_bright(pixels, box->left + (box->width * across), box->top + (box->height * down));
}

// ---- What moves -----------------------------------------------------------------------------

// The thickness of a line of that many points, as picture.c rounds it.
static float line_of(const struct layout *layout, float points) {
    return fmaxf(roundf(points * layout->unit), 1.0F);
}

// The ways in which a dot of that diameter has left the middle of its box: at the end of a way lies
// its center then, where nothing of a dot in the middle reaches.
static unsigned ways_of(const struct pixels *pixels, const struct layout *layout,
                        const struct box *box, float dot) {
    const float reach = ((box->width - dot) / 2.0F) - line_of(layout, 1.3F);
    const float x = box->left + (box->width / 2.0F);
    const float y = box->top + (box->height / 2.0F);
    unsigned ways = is_accent(pixels, x, y - reach) ? LIT_UP : 0U;
    ways |= is_accent(pixels, x + reach, y) ? LIT_RIGHT : 0U;
    ways |= is_accent(pixels, x, y + reach) ? LIT_DOWN : 0U;
    ways |= is_accent(pixels, x - reach, y) ? LIT_LEFT : 0U;
    return ways;
}

// How much of a box is white, in pixels: each counts for its share of the way from black to white.
static float white_of(const struct pixels *pixels, const struct box *box) {
    const int columns = (int)ceilf(box->width);
    const int rows = (int)ceilf(box->height);
    float white = 0.0F;
    for (int row = 0; row < rows; row++) {
        for (int column = 0; column < columns; column++) {
            const float x = box->left + (float)column;
            white += (float)pixel_at(pixels, x, box->top + (float)row)[0] / 255.0F;
        }
    }
    return white;
}

// An arrow of the wheel is white once it came, and thicker while it is there, which is told by how
// much of its box is white for each pixel of the length of its two legs.
static bool is_thick_arrow(const struct pixels *pixels, const struct layout *layout,
                           const struct box *box) {
    const float half = fminf(box->width, box->height) / 2.0F;
    const float side = fmaxf(box->width, box->height) / 2.0F;
    const float legs = 2.0F * hypotf(side, 2.0F * half);
    // Between the two, as measured at the sizes of --shapes.
    const float enough = (line_of(layout, 2.6F) + line_of(layout, 1.3F)) * 0.42F;
    return white_of(pixels, box) > legs * enough;
}

// A speaker that sounds is filled; four points from its back lies nothing of the empty one.
static bool is_sounding(const struct pixels *pixels, const struct layout *layout, unsigned part) {
    const struct box *box = &layout->parts[part];
    const float unit = layout->unit;
    const float x = part == PART_LEFT_SPEAKER ? box->left + box->width - (4.0F * unit)
                                              : box->left + (4.0F * unit);
    return is_bright(pixels, x, box->top + (13.0F * unit));
}

static void read_pointer(const struct pixels *pixels, const struct layout *layout,
                         const struct scene *scene, struct lit *lit) {
    if (!scene->has_pointer || !is_accent(pixels, scene->pointer_x, scene->pointer_y)) {
        return;
    }
    const float inside = scene->pointer_x + (22.0F * layout->unit * 0.35F);
    lit->pointer = is_accent(pixels, inside, scene->pointer_y) ? 2U : 1U;
    lit->pointer_x = (int)scene->pointer_x;
    lit->pointer_y = (int)scene->pointer_y;
}

// ---- All parts ------------------------------------------------------------------------------

// Where a part that is filled when it is there has nothing on it, as shares of its box.
static bool is_part_filled(const struct pixels *pixels, const struct layout *layout,
                           unsigned part) {
    const struct box *box = &layout->parts[part];
    // Above the letters.
    if (part < KEY_COUNT) {
        return is_filled(pixels, box, 0.5F, 0.15F);
    }
    switch (part) {
    case PART_PAD_A:
    case PART_PAD_B:
    case PART_PAD_X:
    case PART_PAD_Y:
        return is_filled(pixels, box, 0.5F, 0.2F);
    case PART_LEFT_SHOULDER:
    case PART_RIGHT_SHOULDER:
        return is_filled(pixels, box, 0.12F, 0.5F);
    case PART_PAD_VIEW:
    case PART_PAD_MENU:
        return is_filled(pixels, box, 0.2F, 0.5F);
    case PART_LEFT_STICK:
    case PART_RIGHT_STICK:
        // Beside the dot, wherever a stick pushes it along one of its axes.
        return is_filled(pixels, box, 0.78F, 0.78F);
    case PART_LEFT_TRIGGER:
    case PART_RIGHT_TRIGGER:
        return is_filled(pixels, box, 0.5F, 0.88F);
    case PART_WHEEL_UP:
    case PART_WHEEL_DOWN:
    case PART_WHEEL_LEFT:
    case PART_WHEEL_RIGHT:
        return is_thick_arrow(pixels, layout, box);
    case PART_LEFT_SPEAKER:
    case PART_RIGHT_SPEAKER:
        return is_sounding(pixels, layout, part);
    case PART_MOTION:
    case PART_CIRCLE:
    case PART_LINE:
        return false;
    default:
        return is_filled(pixels, box, 0.5F, 0.5F);
    }
}

static void read_pixels(const struct pixels *pixels, const struct layout *layout,
                        const struct scene *scene, struct lit *lit) {
    memset(lit, 0, sizeof *lit);
    for (unsigned part = 0U; part < PART_COUNT; part++) {
        lit->parts[part] = is_part_filled(pixels, layout, part);
    }
    for (unsigned side = 0U; side < 2U; side++) {
        lit->sticks[side] =
            ways_of(pixels, layout, &layout->parts[PART_LEFT_STICK + side], 11.0F * layout->unit);
        lit->full[side] = is_filled(pixels, &layout->parts[PART_LEFT_TRIGGER + side], 0.5F, 0.12F);
    }
    const struct box *well = &layout->parts[PART_MOTION];
    lit->motion = ways_of(pixels, layout, well, well->width * 0.36F);
    read_pointer(pixels, layout, scene, lit);
}

static bool complain(const char *call, HRESULT result) {
    (void)fprintf(stderr, "gamecheck_test: %s failed, HRESULT 0x%08lX\n", call,
                  (unsigned long)result);
    return false;
}

// Copies the picture and maps the copy. The caller unmaps it.
static bool take_pixels(struct readback *readback, const struct drawing *drawing,
                        struct pixels *pixels) {
    if (readback->copy == NULL) {
        D3D11_TEXTURE2D_DESC description;
        ID3D11Texture2D_GetDesc(drawing->picture, &description);
        description.Usage = D3D11_USAGE_STAGING;
        description.BindFlags = 0U;
        description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        const HRESULT created =
            ID3D11Device_CreateTexture2D(drawing->device, &description, NULL, &readback->copy);
        if (FAILED(created)) {
            return complain("ID3D11Device::CreateTexture2D", created);
        }
    }
    ID3D11DeviceContext_CopyResource(drawing->context, (ID3D11Resource *)readback->copy,
                                     (ID3D11Resource *)drawing->picture);
    D3D11_MAPPED_SUBRESOURCE mapped = {0};
    const HRESULT result = ID3D11DeviceContext_Map(
        drawing->context, (ID3D11Resource *)readback->copy, 0U, D3D11_MAP_READ, 0U, &mapped);
    if (FAILED(result)) {
        return complain("ID3D11DeviceContext::Map", result);
    }
    *pixels = (struct pixels){mapped.pData, mapped.RowPitch, drawing->width, drawing->height};
    return true;
}

static void give_pixels_back(const struct readback *readback, const struct drawing *drawing) {
    ID3D11DeviceContext_Unmap(drawing->context, (ID3D11Resource *)readback->copy, 0U);
}

bool readback_read(struct readback *readback, const struct drawing *drawing,
                   const struct scene *scene, struct lit *lit) {
    struct pixels pixels;
    if (!take_pixels(readback, drawing, &pixels)) {
        return false;
    }
    read_pixels(&pixels, &drawing->layout, scene, lit);
    give_pixels_back(readback, drawing);
    return true;
}

void readback_close(struct readback *readback) {
    if (readback->copy != NULL) {
        (void)ID3D11Texture2D_Release(readback->copy);
        readback->copy = NULL;
    }
}

// ---- The names ------------------------------------------------------------------------------

static void append(char *text, const char *first, const char *second) {
    const size_t used = strlen(text);
    (void)snprintf(text + used, LIT_TEXT_BYTES - used, "%s%s%s", used == 0U ? "" : ", ", first,
                   second);
}

static void append_ways(char *text, const char *name, unsigned ways) {
    static const char *const names[4] = {" up", " right", " down", " left"};
    for (unsigned way = 0U; way < 4U; way++) {
        if ((ways & (1U << way)) != 0U) {
            append(text, name, names[way]);
        }
    }
}

void readback_describe(const struct lit *lit, char *text) {
    text[0] = '\0';
    for (unsigned part = 0U; part < PART_COUNT; part++) {
        char name[GAMECHECK_TEST_NAME_BYTES];
        gamecheck_test_part_name(part, name, sizeof name);
        if (lit->parts[part]) {
            const bool is_trigger = (part == PART_LEFT_TRIGGER || part == PART_RIGHT_TRIGGER) != 0;
            const bool full = (is_trigger && lit->full[part - PART_LEFT_TRIGGER]) != 0;
            append(text, name, full ? " full" : "");
        }
        if (part == PART_LEFT_STICK || part == PART_RIGHT_STICK) {
            append_ways(text, name, lit->sticks[part - PART_LEFT_STICK]);
        }
        if (part == PART_MOTION) {
            append_ways(text, name, lit->motion);
        }
    }
    if (lit->pointer != 0U) {
        char place[64];
        (void)snprintf(place, sizeof place, " %d,%d", lit->pointer_x, lit->pointer_y);
        append(text, lit->pointer == 2U ? "pointer held" : "pointer", place);
    }
    if (text[0] == '\0') {
        append(text, "nothing", "");
    }
}

// ---- The mode --shapes ----------------------------------------------------------------------

// Whether the outermost pixels have the color of the frame, and white where its ticks are.
static bool has_frame(const struct pixels *pixels, const struct layout *layout) {
    const unsigned thick = (unsigned)layout->frame * 2U;
    const unsigned across = (unsigned)roundf((layout->width - (float)thick) / 2.0F);
    const unsigned down = (unsigned)roundf((layout->height - (float)thick) / 2.0F);
    for (unsigned x = 0U; x < pixels->width; x++) {
        const unsigned color = x >= across && x < across + thick ? COLOR_WHITE : COLOR_FRAME;
        if (!is_color(pixels, x, 0U, color) || !is_color(pixels, x, pixels->height - 1U, color)) {
            return false;
        }
    }
    for (unsigned y = 0U; y < pixels->height; y++) {
        const unsigned color = y >= down && y < down + thick ? COLOR_WHITE : COLOR_FRAME;
        if (!is_color(pixels, 0U, y, color) || !is_color(pixels, pixels->width - 1U, y, color)) {
            return false;
        }
    }
    return true;
}

enum state {
    STATE_REST,
    STATE_USED,
    STATE_HELD,
    STATE_POINTER,
    STATE_POINTER_HELD,
    STATE_NO_RATE,
    STATE_COUNT,
};

static const char *const state_names[STATE_COUNT] = {
    "at rest",
    "after use",
    "with all held",
    "with the pointer",
    "with the pointer held",
    "with no frame rate yet",
};

// ---- What no list of lit parts holds --------------------------------------------------------

// The brightest of a place: the ground alone, a gray line, or a white one.
enum light { LIGHT_NONE, LIGHT_GRAY, LIGHT_WHITE };

static enum light light_at(const struct pixels *pixels, float x, float y) {
    if (is_bright(pixels, x, y)) {
        return LIGHT_WHITE;
    }
    // The blue of the gray lines is above this, that of the ground far below.
    return pixel_at(pixels, x, y)[0] > 90 ? LIGHT_GRAY : LIGHT_NONE;
}

static enum light brightest_in(const struct pixels *pixels, const struct box *box) {
    enum light brightest = LIGHT_NONE;
    for (int row = 0; row < (int)box->height; row++) {
        for (int column = 0; column < (int)box->width; column++) {
            const enum light light =
                light_at(pixels, box->left + (float)column, box->top + (float)row);
            brightest = light > brightest ? light : brightest;
        }
    }
    return brightest;
}

// The outline of a part that is not filled: of the arrows of the wheel and of the speakers, which
// are lines alone and have nothing else in their boxes, the brightest pixel of the box; of every
// other part, the pixel in the middle of the upper edge.
static enum light outline_of(const struct pixels *pixels, const struct layout *layout,
                             unsigned part) {
    const struct box *box = &layout->parts[part];
    if ((part >= PART_WHEEL_UP && part <= PART_WHEEL_RIGHT) || part == PART_LEFT_SPEAKER ||
        part == PART_RIGHT_SPEAKER) {
        return brightest_in(pixels, box);
    }
    return light_at(pixels, box->left + floorf(box->width / 2.0F), box->top);
}

// At rest every outline is gray, and after use white: the only trace of a press that was too short
// to be drawn as held.
static unsigned check_outlines(const struct pixels *pixels, const struct layout *layout,
                               enum state state) {
    const enum light wanted = state == STATE_USED ? LIGHT_WHITE : LIGHT_GRAY;
    unsigned problems = 0U;
    for (unsigned part = 0U; part < PART_CIRCLE; part++) {
        if (outline_of(pixels, layout, part) != wanted) {
            char name[GAMECHECK_TEST_NAME_BYTES];
            gamecheck_test_part_name(part, name, sizeof name);
            (void)printf("shapes: %s, %s has no %s outline\n", state_names[state], name,
                         wanted == LIGHT_WHITE ? "white" : "gray");
            problems++;
        }
    }
    return problems;
}

// The circle at its four ends.
static bool has_circle(const struct pixels *pixels, const struct layout *layout) {
    const struct box *box = &layout->parts[PART_CIRCLE];
    const unsigned left = (unsigned)box->left;
    const unsigned top = (unsigned)box->top;
    const unsigned width = (unsigned)box->width;
    const unsigned height = (unsigned)box->height;
    return (is_color(pixels, left + (width / 2U), top, COLOR_FRAME) &&
            is_color(pixels, left + width - 1U, top + (height / 2U), COLOR_FRAME) &&
            is_color(pixels, left + (width / 2U), top + height - 1U, COLOR_FRAME) &&
            is_color(pixels, left, top + (height / 2U), COLOR_FRAME)) != 0;
}

// Anything white in the middle of the circle, where the digits stand.
static bool has_digits(const struct pixels *pixels, const struct layout *layout) {
    const struct box *circle = &layout->parts[PART_CIRCLE];
    const struct box middle = {
        circle->left + floorf(circle->width / 4.0F),
        circle->top + floorf(circle->height / 4.0F),
        floorf(circle->width / 2.0F),
        floorf(circle->height / 2.0F),
    };
    return brightest_in(pixels, &middle) == LIGHT_WHITE;
}

// The running ball at its place on its line.
static bool has_ball(const struct pixels *pixels, const struct layout *layout, float ball) {
    const struct box *box = &layout->parts[PART_LINE];
    const float across = box->left + (box->height / 2.0F) + (ball * (box->width - box->height));
    return is_accent(pixels, across, box->top + (box->height / 2.0F));
}

// Reads what stands in every picture and is no part that lights, and gives the number of problems.
static unsigned check_fixtures(const struct pixels *pixels, const struct layout *layout,
                               const struct scene *scene, enum state state) {
    unsigned problems = 0U;
    if (!has_circle(pixels, layout)) {
        (void)printf("shapes: %s, the circle is not there\n", state_names[state]);
        problems++;
    }
    const bool is_known = scene->frames >= 0;
    if (has_digits(pixels, layout) != is_known) {
        (void)printf("shapes: %s, the digits are %s\n", state_names[state],
                     is_known ? "not there" : "there");
        problems++;
    }
    if (!has_ball(pixels, layout, scene->ball)) {
        (void)printf("shapes: %s, the ball is not at its place\n", state_names[state]);
        problems++;
    }
    if (state == STATE_REST || state == STATE_USED) {
        problems += check_outlines(pixels, layout, state);
    }
    return problems;
}

// ---- The states -----------------------------------------------------------------------------

// The scene of a state, and what has to be read from its picture.
static void make_state(enum state state, const struct layout *layout, struct scene *scene,
                       struct lit *expected) {
    *scene = (struct scene){.ball = 0.3F, .frames = 80};
    memset(expected, 0, sizeof *expected);
    if (state == STATE_POINTER || state == STATE_POINTER_HELD) {
        // Above everything, so it is read wherever it stands.
        scene->has_pointer = true;
        scene->pointer_held = state == STATE_POINTER_HELD;
        scene->pointer_x = floorf(layout->width / 2.0F);
        scene->pointer_y = floorf(layout->height / 2.0F);
        expected->pointer = state == STATE_POINTER_HELD ? 2U : 1U;
        expected->pointer_x = (int)scene->pointer_x;
        expected->pointer_y = (int)scene->pointer_y;
        return;
    }
    if (state == STATE_REST) {
        return;
    }
    if (state == STATE_NO_RATE) {
        scene->frames = -1;
        return;
    }
    const bool held = state == STATE_HELD;
    for (unsigned part = 0U; part < PART_COUNT; part++) {
        scene->marks[part] = held ? MARK_USED | MARK_HELD : MARK_USED;
        expected->parts[part] =
            (held && part != PART_MOTION && part != PART_CIRCLE && part != PART_LINE) != 0;
    }
    for (unsigned side = 0U; side < 2U; side++) {
        scene->stick_moved[side] = true;
        scene->sticks[side].x = held ? 1.0F : 0.0F;
        scene->triggers[side] = held ? 1.0F : 0.0F;
        expected->sticks[side] = held ? LIT_RIGHT : 0U;
        expected->full[side] = held;
    }
    scene->motion.y = held ? 1.0F : 0.0F;
    expected->motion = held ? LIT_UP : 0U;
}

// Draws one state into the texture, reads it and compares. Gives the number of problems.
static unsigned check_state(struct drawing *drawing, struct readback *readback, enum state state) {
    struct scene scene;
    struct lit expected;
    make_state(state, &drawing->layout, &scene, &expected);
    const struct draw_result drawn = draw_scene(drawing, &scene);
    if (drawn.failed_call != NULL) {
        (void)complain(drawn.failed_call, drawn.result);
        return 1U;
    }
    struct pixels pixels;
    if (!take_pixels(readback, drawing, &pixels)) {
        return 1U;
    }
    struct lit lit;
    read_pixels(&pixels, &drawing->layout, &scene, &lit);
    const bool framed = (state != STATE_REST || has_frame(&pixels, &drawing->layout)) != 0;
    unsigned problems = check_fixtures(&pixels, &drawing->layout, &scene, state);
    give_pixels_back(readback, drawing);

    if (!framed) {
        (void)printf("shapes: the outermost pixels are not those of the frame\n");
        problems++;
    }
    char wanted[LIT_TEXT_BYTES];
    char seen[LIT_TEXT_BYTES];
    readback_describe(&expected, wanted);
    readback_describe(&lit, seen);
    if (strcmp(wanted, seen) != 0) {
        (void)printf("shapes: %s, lit should be: %s; it is: %s\n", state_names[state], wanted,
                     seen);
        problems++;
    }
    return problems;
}

static unsigned check_shapes_of(unsigned width, unsigned height) {
    unsigned problems = gamecheck_test_check_size(width, height);
    struct drawing drawing = {0};
    struct readback readback = {NULL};
    const struct draw_result opened = draw_open(&drawing, NULL, width, height);
    if (opened.failed_call != NULL) {
        (void)complain(opened.failed_call, opened.result);
        problems++;
    } else {
        for (enum state state = STATE_REST; state < STATE_COUNT; state++) {
            problems += check_state(&drawing, &readback, state);
        }
    }
    readback_close(&readback);
    draw_close(&drawing);
    (void)printf("shapes: %4u x %4u: %s\n", width, height, problems == 0U ? "passed" : "FAILED");
    return problems;
}

// The largest screen of a supported phone, the same beside the controls of a 4:3 picture, a usual
// monitor, and the monitor of the cases of the harness.
int readback_check_shapes(void) {
    static const unsigned sizes[][2] = {
        {2622U, 1206U},
        {1608U, 1206U},
        {1920U, 1080U},
        {1024U, 512U},
    };
    unsigned problems = 0U;
    for (size_t at = 0U; at < sizeof sizes / sizeof sizes[0]; at++) {
        problems += check_shapes_of(sizes[at][0], sizes[at][1]);
    }
    (void)printf("result: %s\n", problems == 0U ? "pass" : "fail");
    return problems == 0U ? EXIT_SUCCESS : EXIT_FAILURE;
}
