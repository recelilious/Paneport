// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "shapes.h"

#include <math.h>
#include <stddef.h>

// How far the vertices reach beyond the shape, for the soft edge.
#define AROUND 1.0F

// A round corner is divided into straight lines of about this many pixels, within these limits.
#define BEND_STEP 7.0F
#define LEAST_BEND_STEPS 4.0F
#define MOST_BEND_STEPS 16.0F

struct corners corners_all(float radius) {
    return (struct corners){radius, radius, radius, radius};
}

// Adds a shape with its middle at a place. The vector along is one pixel along its width. The
// rows from first to last, counted from its middle, are drawn.
static void add_turned(struct shapes *shapes, const struct vertex *model, struct point middle,
                       struct point along, float first, float last) {
    static const uint8_t order[SHAPE_VERTICES] = {0U, 1U, 2U, 2U, 1U, 3U};
    if (shapes->count >= SHAPE_LIMIT) {
        return;
    }
    struct vertex *vertices = &shapes->vertices[(size_t)shapes->count * SHAPE_VERTICES];
    for (unsigned index = 0U; index < SHAPE_VERTICES; index++) {
        const unsigned corner = order[index];
        const float reach = model->half_width + AROUND;
        const float across = (corner & 1U) != 0U ? reach : -reach;
        const float down = (corner & 2U) != 0U ? last : first;
        vertices[index] = *model;
        vertices[index].local_x = across;
        vertices[index].local_y = down;
        vertices[index].x = middle.x + (across * along.x) - (down * along.y);
        vertices[index].y = middle.y + (across * along.y) + (down * along.x);
    }
    shapes->count++;
}

static struct vertex model_of(float width, float height, struct corners corners, float stroke,
                              color rgb) {
    return (struct vertex){
        .half_width = width / 2.0F,
        .half_height = height / 2.0F,
        .corners = corners,
        .stroke = stroke,
        .rgba = {(uint8_t)(rgb >> 16U), (uint8_t)(rgb >> 8U), (uint8_t)rgb, 255U},
    };
}

static struct point middle_of(struct box box) {
    return (struct point){box.left + (box.width / 2.0F), box.top + (box.height / 2.0F)};
}

void shapes_add(struct shapes *shapes, struct box box, struct corners corners, float stroke,
                color rgb) {
    const struct vertex model = model_of(box.width, box.height, corners, stroke, rgb);
    const float reach = model.half_height + AROUND;
    add_turned(shapes, &model, middle_of(box), (struct point){1.0F, 0.0F}, -reach, reach);
}

void shapes_add_part(struct shapes *shapes, struct box box, struct corners corners, float from,
                     float to, color rgb) {
    const struct vertex model = model_of(box.width, box.height, corners, SHAPE_FILLED, rgb);
    // A whole row at both ends, because the cut has no soft edge.
    const float first = roundf(from * box.height) - model.half_height;
    const float last = roundf(to * box.height) - model.half_height;
    if (last > first) {
        add_turned(shapes, &model, middle_of(box), (struct point){1.0F, 0.0F}, first, last);
    }
}

void shapes_add_line(struct shapes *shapes, struct point from, struct point to, float thickness,
                     color rgb) {
    const float across = to.x - from.x;
    const float down = to.y - from.y;
    const float length = hypotf(across, down);
    const struct point along =
        length > 0.0F ? (struct point){across / length, down / length} : (struct point){1.0F, 0.0F};
    const struct vertex model =
        model_of(length + thickness, thickness, corners_all(thickness / 2.0F), SHAPE_FILLED, rgb);
    const float reach = model.half_height + AROUND;
    add_turned(shapes, &model, (struct point){(from.x + to.x) / 2.0F, (from.y + to.y) / 2.0F},
               along, -reach, reach);
}

void shapes_add_bend(struct shapes *shapes, struct point from, struct point corner, struct point to,
                     float thickness, color rgb) {
    // A conic with this weight is a quarter of a circle where the two lines stand at a right angle.
    const float weight = 0.70710678F;
    const float length = hypotf(to.x - from.x, to.y - from.y);
    const unsigned steps =
        (unsigned)fminf(fmaxf(length / BEND_STEP, LEAST_BEND_STEPS), MOST_BEND_STEPS);
    struct point last = from;
    for (unsigned step = 1U; step <= steps; step++) {
        const float t = (float)step / (float)steps;
        const float first_share = (1.0F - t) * (1.0F - t);
        const float corner_share = 2.0F * weight * t * (1.0F - t);
        const float last_share = t * t;
        const float sum = first_share + corner_share + last_share;
        const struct point next = {
            ((first_share * from.x) + (corner_share * corner.x) + (last_share * to.x)) / sum,
            ((first_share * from.y) + (corner_share * corner.y) + (last_share * to.y)) / sum,
        };
        shapes_add_line(shapes, last, next, thickness, rgb);
        last = next;
    }
}
