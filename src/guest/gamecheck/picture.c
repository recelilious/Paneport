// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "picture.h"

#include <math.h>
#include <stddef.h>
#include <string.h>

#include "strokes.h"

// The three looks of a part, from dim to bright: it never came, it came before, it is there now.
// The line gets thicker with the second and the part is filled with the third, so that nobody has
// to tell two colors apart. The accent is only on what moves: the dots of the sticks, the ball of
// the mouse, the pointer and the running ball.
#define COLOR_DIM_LINE 0x707078U
#define COLOR_DIM_TEXT 0xacacb4U
#define COLOR_BRIGHT 0xffffffU
#define COLOR_ON_BRIGHT 0x0a0a0cU
#define COLOR_FRAME 0xb0b0b6U
#define COLOR_ACCENT 0x64d2ffU

// The thickness of the lines, in points of the design.
#define DIM_LINE 0.7F
#define BRIGHT_LINE 1.3F
#define TEXT_LINE 1.1F
#define SMALL_TEXT_LINE 0.85F

// One frame that is being drawn.
struct canvas {
    struct shapes *shapes;
    const struct layout *layout;
    const struct scene *scene;
};

static bool is_held(const struct canvas *canvas, unsigned part) {
    return (canvas->scene->marks[part] & MARK_HELD) != 0U;
}

static bool is_used(const struct canvas *canvas, unsigned part) {
    return (canvas->scene->marks[part] & (MARK_HELD | MARK_USED)) != 0U;
}

static float size_of(const struct canvas *canvas, float points) {
    return points * canvas->layout->unit;
}

// A thickness: whole pixels, so that all lines of a kind look the same, and one at the least.
static float line_of(const struct canvas *canvas, float points) {
    return fmaxf(roundf(size_of(canvas, points)), 1.0F);
}

static struct point middle_of(struct box box) {
    return (struct point){box.left + (box.width / 2.0F), box.top + (box.height / 2.0F)};
}

// The color of what stands on a part.
static color text_on(const struct canvas *canvas, unsigned part) {
    if (is_held(canvas, part)) {
        return COLOR_ON_BRIGHT;
    }
    return is_used(canvas, part) ? COLOR_BRIGHT : COLOR_DIM_TEXT;
}

// Draws the body of a part in one of its three looks.
static void add_body(const struct canvas *canvas, unsigned part, struct corners corners) {
    const struct box box = canvas->layout->parts[part];
    if (is_held(canvas, part)) {
        shapes_add(canvas->shapes, box, corners, SHAPE_FILLED, COLOR_BRIGHT);
    } else if (is_used(canvas, part)) {
        shapes_add(canvas->shapes, box, corners, line_of(canvas, BRIGHT_LINE), COLOR_BRIGHT);
    } else {
        shapes_add(canvas->shapes, box, corners, line_of(canvas, DIM_LINE), COLOR_DIM_LINE);
    }
}

static void add_round_body(const struct canvas *canvas, unsigned part) {
    add_body(canvas, part, corners_all(canvas->layout->parts[part].width / 2.0F));
}

static void add_text(const struct canvas *canvas, const char *text, struct point middle,
                     float height, float thickness, color rgb) {
    strokes_add(canvas->shapes, text, middle,
                (struct writing){
                    .height = size_of(canvas, height),
                    .thickness = fmaxf(size_of(canvas, thickness), 1.0F),
                    .rgb = rgb,
                });
}

static void add_dot(const struct canvas *canvas, struct point middle, float diameter, color rgb) {
    const struct box box = {
        middle.x - (diameter / 2.0F),
        middle.y - (diameter / 2.0F),
        diameter,
        diameter,
    };
    shapes_add(canvas->shapes, box, corners_all(diameter / 2.0F), SHAPE_FILLED, rgb);
}

static void add_ring(const struct canvas *canvas, struct box box, float line, color rgb) {
    shapes_add(canvas->shapes, box, corners_all(box.width / 2.0F), line, rgb);
}

// A thin line on the outermost pixels of the picture and a tick in the middle of each side: one
// that is missing says that the picture is cut there. The corners have none, because the screen of
// the phone is round there.
static void add_frame(const struct canvas *canvas) {
    const struct layout *layout = canvas->layout;
    const float thick = layout->frame * 2.0F;
    const float across = roundf((layout->width - thick) / 2.0F);
    const float down = roundf((layout->height - thick) / 2.0F);
    const struct box ticks[4] = {
        {across, 0.0F, thick, layout->tick},
        {across, layout->height - layout->tick, thick, layout->tick},
        {0.0F, down, layout->tick, thick},
        {layout->width - layout->tick, down, layout->tick, thick},
    };
    const struct box picture = {0.0F, 0.0F, layout->width, layout->height};
    shapes_add(canvas->shapes, picture, corners_all(0.0F), layout->frame, COLOR_FRAME);
    for (size_t at = 0U; at < 4U; at++) {
        shapes_add(canvas->shapes, ticks[at], corners_all(0.0F), SHAPE_FILLED, COLOR_BRIGHT);
    }
}

static void add_key(const struct canvas *canvas, unsigned part) {
    const char *label = layout_key(part)->label;
    const struct point middle = middle_of(canvas->layout->parts[part]);
    const color rgb = text_on(canvas, part);
    add_body(canvas, part, corners_all(size_of(canvas, 3.6F)));
    if (label[0] == 'F' && label[1] >= '1' && label[1] <= '9') {
        add_text(canvas, label, middle, 6.6F, SMALL_TEXT_LINE, rgb);
    } else if (strlen(label) > 1U) {
        add_text(canvas, label, middle, strlen(label) > 3U ? 5.6F : 6.0F, SMALL_TEXT_LINE, rgb);
    } else {
        add_text(canvas, label, middle, 9.4F, TEXT_LINE, rgb);
    }
}

// The outline of the gamepad, from the middle of its box, in points: the right half. The left one
// mirrors it.
static const struct path_point gamepad_outline[] = {
    {0, 0, 0},     {70, 0, 15}, {87, 27, 16}, {72, 107, 13},
    {48, 107, 12}, {38, 84, 9}, {0, 84, 0},   {PATH_END, 0, 0},
};

static void add_outline_of_gamepad(const struct canvas *canvas) {
    const struct box box = canvas->layout->gamepad;
    const float unit = canvas->layout->unit;
    const struct point origin = {box.left + (box.width / 2.0F), box.top};
    const struct writing line = {
        .thickness = line_of(canvas, DIM_LINE),
        .rgb = COLOR_DIM_LINE,
    };
    strokes_add_path(canvas->shapes, gamepad_outline, origin, (struct point){unit, unit}, line);
    strokes_add_path(canvas->shapes, gamepad_outline, origin, (struct point){-unit, unit}, line);
}

// A stick: its ring is its own button, and the dot goes where the stick is pushed.
static void add_stick(const struct canvas *canvas, unsigned part, unsigned side) {
    const struct box box = canvas->layout->parts[part];
    const struct push push = canvas->scene->sticks[side];
    const float dot = size_of(canvas, 11.0F);
    const float reach = ((box.width - dot) / 2.0F) - line_of(canvas, BRIGHT_LINE);
    // A push into a corner of the square that XInput allows stays on the ring.
    const float length = fmaxf(hypotf(push.x, push.y), 1.0F);
    const struct point middle = middle_of(box);
    const struct point place = {
        middle.x + (push.x / length * reach),
        middle.y - (push.y / length * reach),
    };
    add_round_body(canvas, part);
    if (is_held(canvas, part)) {
        // On the bright ground, a dark edge keeps the dot apart.
        add_dot(canvas, place, dot + (2.0F * line_of(canvas, BRIGHT_LINE)), COLOR_ON_BRIGHT);
    }
    add_dot(canvas, place, dot, canvas->scene->stick_moved[side] ? COLOR_ACCENT : COLOR_DIM_LINE);
}

// A trigger fills from its lower edge, as far as it is pulled.
static void add_trigger(const struct canvas *canvas, unsigned part, unsigned side) {
    const struct box box = canvas->layout->parts[part];
    const float pull = canvas->scene->triggers[side];
    const struct corners corners = {
        size_of(canvas, 9.0F),
        size_of(canvas, 9.0F),
        size_of(canvas, 3.0F),
        size_of(canvas, 3.0F),
    };
    const bool is_known = is_used(canvas, part);
    if (pull > 0.0F) {
        shapes_add_part(canvas->shapes, box, corners, 1.0F - pull, 1.0F, COLOR_BRIGHT);
    }
    shapes_add(canvas->shapes, box, corners, line_of(canvas, is_known ? BRIGHT_LINE : DIM_LINE),
               is_known ? COLOR_BRIGHT : COLOR_DIM_LINE);
    const color empty = is_known ? COLOR_BRIGHT : COLOR_DIM_TEXT;
    add_text(canvas, side == 0U ? "LT" : "RT", middle_of(box), 7.0F, 1.0F,
             pull > 0.5F ? COLOR_ON_BRIGHT : empty);
}

// The four arms of the d-pad, each with a round outer end.
static void add_directions(const struct canvas *canvas) {
    const float outer = size_of(canvas, 3.5F);
    const float inner = size_of(canvas, 1.0F);
    const struct corners corners[4] = {
        {outer, outer, inner, inner},
        {inner, outer, outer, inner},
        {inner, inner, outer, outer},
        {outer, inner, inner, outer},
    };
    for (unsigned way = 0U; way < 4U; way++) {
        add_body(canvas, PART_PAD_UP + way, corners[way]);
    }
}

static void add_gamepad(const struct canvas *canvas) {
    static const char *const letters[4] = {"A", "B", "X", "Y"};
    const struct box *parts = canvas->layout->parts;
    add_outline_of_gamepad(canvas);
    add_trigger(canvas, PART_LEFT_TRIGGER, 0U);
    add_trigger(canvas, PART_RIGHT_TRIGGER, 1U);
    for (unsigned side = 0U; side < 2U; side++) {
        const unsigned part = PART_LEFT_SHOULDER + side;
        add_body(canvas, part, corners_all(size_of(canvas, 4.5F)));
        add_text(canvas, side == 0U ? "LB" : "RB", middle_of(parts[part]), 6.0F, SMALL_TEXT_LINE,
                 text_on(canvas, part));
        add_stick(canvas, PART_LEFT_STICK + side, side);
    }
    add_directions(canvas);
    for (unsigned at = 0U; at < 4U; at++) {
        const unsigned part = PART_PAD_A + at;
        add_round_body(canvas, part);
        add_text(canvas, letters[at], middle_of(parts[part]), 7.4F, 1.0F, text_on(canvas, part));
    }
    for (unsigned at = 0U; at < 2U; at++) {
        const unsigned part = PART_PAD_VIEW + at;
        add_body(canvas, part, corners_all(parts[part].height / 2.0F));
        add_text(canvas, at == 0U ? STROKE_VIEW : STROKE_MENU, middle_of(parts[part]), 7.0F, 0.7F,
                 text_on(canvas, part));
    }
    for (unsigned part = PART_FIRST_SLOT; part <= PART_LAST_SLOT; part++) {
        add_round_body(canvas, part);
    }
}

// An arrow of the wheel: a small angle that points away from the wheel.
static void add_wheel_arrow(const struct canvas *canvas, unsigned part, struct point way) {
    const struct box box = canvas->layout->parts[part];
    const struct point middle = middle_of(box);
    const float half = fminf(box.width, box.height) / 2.0F;
    const float side = fmaxf(box.width, box.height) / 2.0F;
    const bool held = is_held(canvas, part);
    const bool used = is_used(canvas, part);
    const float quiet = used ? BRIGHT_LINE : DIM_LINE;
    const float thickness = line_of(canvas, held ? 2.6F : quiet);
    const float inset = thickness / 2.0F;
    const struct point tip = {
        middle.x + (way.x * (half - inset)),
        middle.y + (way.y * (half - inset)),
    };
    for (int hand = -1; hand <= 1; hand += 2) {
        const float across = (float)hand * (side - inset);
        const struct point end = {
            middle.x - (way.x * (half - inset)) + (way.y * across),
            middle.y - (way.y * (half - inset)) + (way.x * across),
        };
        shapes_add_line(canvas->shapes, end, tip, thickness, used ? COLOR_BRIGHT : COLOR_DIM_TEXT);
    }
}

static void add_mouse(const struct canvas *canvas) {
    const struct layout *layout = canvas->layout;
    const struct box body = layout->mouse;
    const float shoulder = body.width * 0.28F;
    const float base = body.width * 0.5F;
    shapes_add(canvas->shapes, body, (struct corners){shoulder, shoulder, base, base},
               line_of(canvas, DIM_LINE), COLOR_DIM_LINE);

    // The outer corner of a button follows the edge of the mouse. A radius ends at half the width.
    const float outer = layout->parts[PART_MOUSE_LEFT].width / 2.0F;
    const float inner = size_of(canvas, 2.5F);
    add_body(canvas, PART_MOUSE_LEFT, (struct corners){outer, inner, inner, inner});
    add_body(canvas, PART_MOUSE_RIGHT, (struct corners){inner, outer, inner, inner});
    add_round_body(canvas, PART_MOUSE_MIDDLE);
    add_round_body(canvas, PART_MOUSE_FORWARD);
    add_round_body(canvas, PART_MOUSE_BACK);

    add_wheel_arrow(canvas, PART_WHEEL_UP, (struct point){0.0F, -1.0F});
    add_wheel_arrow(canvas, PART_WHEEL_DOWN, (struct point){0.0F, 1.0F});
    add_wheel_arrow(canvas, PART_WHEEL_LEFT, (struct point){-1.0F, 0.0F});
    add_wheel_arrow(canvas, PART_WHEEL_RIGHT, (struct point){1.0F, 0.0F});

    // The room of the ball, and the ball where the last motion took it.
    const struct box well = layout->parts[PART_MOTION];
    const bool used = is_used(canvas, PART_MOTION);
    const struct push motion = canvas->scene->motion;
    const float ball = well.width * 0.36F;
    const float length = fmaxf(hypotf(motion.x, motion.y), 1.0F);
    const float reach = ((well.width - ball) / 2.0F) - line_of(canvas, BRIGHT_LINE);
    const struct point middle = middle_of(well);
    const struct point place = {
        middle.x + (motion.x / length * reach),
        middle.y - (motion.y / length * reach),
    };
    add_ring(canvas, well, line_of(canvas, used ? BRIGHT_LINE : DIM_LINE),
             used ? COLOR_BRIGHT : COLOR_DIM_LINE);
    add_dot(canvas, place, ball, used ? COLOR_ACCENT : COLOR_DIM_LINE);
}

// A speaker that sounds to one side. The path goes to the right, and the left one mirrors it.
static const struct path_point speaker_body[] = {
    {0, 14, 0}, {0, 9, 2},  {7, 9, 1},  {16, 1, 2},       {16, 27, 2},
    {7, 19, 1}, {0, 19, 2}, {0, 14, 0}, {PATH_END, 0, 0},
};
static const struct path_point speaker_waves[] = {
    {20, 9, 0}, {24, 14, 6},  {20, 19, 0}, {PATH_UP, 0, 0},
    {24, 4, 0}, {32, 14, 12}, {24, 24, 0}, {PATH_END, 0, 0},
};

static void add_speaker(const struct canvas *canvas, unsigned part, bool is_left) {
    const struct box box = canvas->layout->parts[part];
    const float unit = canvas->layout->unit;
    const bool held = is_held(canvas, part);
    const bool used = is_used(canvas, part);
    const struct point origin = {is_left ? box.left + box.width : box.left, box.top - unit};
    const struct point scale = {is_left ? -unit : unit, unit};
    const struct writing line = {
        .thickness = line_of(canvas, used ? BRIGHT_LINE : DIM_LINE),
        .rgb = used ? COLOR_BRIGHT : COLOR_DIM_TEXT,
    };
    if (held) {
        // Fills the body with lines from its back to its front.
        const struct writing fill = {.thickness = unit * 2.0F, .rgb = COLOR_BRIGHT};
        for (signed char step = 0; step <= 14; step++) {
            const signed char open = step < 7 ? 0 : (signed char)((step - 6) * 8 / 9);
            const signed char across = (signed char)(step + 1);
            const struct path_point column[] = {
                {across, (signed char)(10 - open), 0},
                {across, (signed char)(18 + open), 0},
                {PATH_END, 0, 0},
            };
            strokes_add_path(canvas->shapes, column, origin, scale, fill);
        }
        const struct writing loud = {.thickness = line_of(canvas, 2.2F), .rgb = COLOR_BRIGHT};
        strokes_add_path(canvas->shapes, speaker_waves, origin, scale, loud);
    }
    strokes_add_path(canvas->shapes, speaker_body, origin, scale, line);
    if (!held) {
        strokes_add_path(canvas->shapes, speaker_waves, origin, scale, line);
    }
}

// The one true circle of the picture, with the frames of the last second in it.
static void add_circle(const struct canvas *canvas) {
    const struct box box = canvas->layout->parts[PART_CIRCLE];
    add_ring(canvas, box, line_of(canvas, BRIGHT_LINE), COLOR_FRAME);
    int rest = canvas->scene->frames;
    if (rest < 0) {
        return;
    }
    rest = rest > 999 ? 999 : rest;
    char digits[4] = {0};
    size_t from = 3U;
    do {
        from--;
        digits[from] = (char)('0' + (rest % 10));
        rest /= 10;
    } while (rest > 0);
    const float height = box.width / canvas->layout->unit * 0.29F;
    add_text(canvas, &digits[from], middle_of(box), height, height * 0.1F, COLOR_BRIGHT);
}

// The ball that runs along its line.
static void add_ball(const struct canvas *canvas) {
    const struct box box = canvas->layout->parts[PART_LINE];
    const float line = line_of(canvas, DIM_LINE);
    const struct box rail = {box.left, roundf(middle_of(box).y - (line / 2.0F)), box.width, line};
    const float across =
        box.left + (box.height / 2.0F) + (canvas->scene->ball * (box.width - box.height));
    shapes_add(canvas->shapes, rail, corners_all(line / 2.0F), SHAPE_FILLED, COLOR_DIM_LINE);
    add_dot(canvas, (struct point){across, middle_of(box).y}, box.height, COLOR_ACCENT);
}

// The pointer lies above everything: a ring with a dark edge, so that it is seen on a bright key
// too, and filled while a button of the mouse is held.
static void add_pointer(const struct canvas *canvas) {
    const struct scene *scene = canvas->scene;
    if (!scene->has_pointer) {
        return;
    }
    const struct point place = {scene->pointer_x, scene->pointer_y};
    const float size = size_of(canvas, 22.0F);
    const float line = line_of(canvas, 2.0F);
    const struct box box = {place.x - (size / 2.0F), place.y - (size / 2.0F), size, size};
    const struct box edge = {
        box.left - line,
        box.top - line,
        size + (2.0F * line),
        size + (2.0F * line),
    };
    add_ring(canvas, edge, 3.0F * line, COLOR_ON_BRIGHT);
    if (scene->pointer_held) {
        add_dot(canvas, place, size, COLOR_ACCENT);
    } else {
        add_ring(canvas, box, line, COLOR_ACCENT);
        add_dot(canvas, place, line * 1.5F, COLOR_ACCENT);
    }
}

void picture_make(struct shapes *shapes, const struct layout *layout, const struct scene *scene) {
    const struct canvas canvas = {shapes, layout, scene};
    shapes->count = 0U;
    add_frame(&canvas);
    for (unsigned part = PART_FIRST_KEY; part < KEY_COUNT; part++) {
        add_key(&canvas, part);
    }
    add_gamepad(&canvas);
    add_mouse(&canvas);
    add_circle(&canvas);
    add_speaker(&canvas, PART_LEFT_SPEAKER, true);
    add_speaker(&canvas, PART_RIGHT_SPEAKER, false);
    add_ball(&canvas);
    add_pointer(&canvas);
}
