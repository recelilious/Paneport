// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The harness's layer host (S5.1.6, docs/design/display-driver.md): the CAMetalLayer that the
// harness passes through the display API where the app passes the game view's, and the readback
// of the image that was last presented into it. The readback stays here, never in the driver: it
// composites the layer with a CARenderer into a texture of its own, so it sees what a screen
// would show and asks nothing of the code that presents. No window and no screen is involved.

#ifndef PANEPORT_TESTS_LAYER_HOST_H
#define PANEPORT_TESTS_LAYER_HOST_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

// The points at which a case reads the layer: the center, and one point near each corner, one
// sixteenth of the width and the height away from the edges.
#define PP_LAYER_POINTS 5U

// A color that was read, in sRGB, with 8 bits for each channel.
typedef struct pp_layer_color_t {
    uint8_t red;
    uint8_t green;
    uint8_t blue;
    uint8_t alpha;
} pp_layer_color_t;

// A layer host. One thread at a time uses it.
typedef struct pp_layer_host_t pp_layer_host_t;

// Creates a layer of width by height points with the given scale, whose drawables have
// width * scale by height * scale pixels. Returns NULL with a message in error when the system
// has no Metal device or memory ran out. The caller frees it with pp_layer_host_free.
pp_layer_host_t *pp_layer_host_create(double width, double height, double scale, char *error,
                                      size_t error_size);

// Releases the layer and everything that the host made. Passing NULL does nothing.
void pp_layer_host_free(pp_layer_host_t *host);

// The CAMetalLayer, which the host owns, as pp_display_attach takes it.
void *pp_layer_host_layer(const pp_layer_host_t *host);

// The name of the Metal device that reads the layer back; the host owns the text.
const char *pp_layer_host_device(const pp_layer_host_t *host);

// Changes the layer's size and scale, as the app does when its view changes.
void pp_layer_host_resize(pp_layer_host_t *host, double width, double height, double scale);

// The place of a point of PP_LAYER_POINTS in an image of width by height pixels.
void pp_layer_point(uint32_t index, uint32_t width, uint32_t height, uint32_t *x, uint32_t *y);

// Composites the layer and reads the color at each of the fixed points. Returns false with a
// message in error when the system refused the work. A layer that nothing was presented into
// reads as black with the alpha 0.
bool pp_layer_host_read(pp_layer_host_t *host, pp_layer_color_t colors[PP_LAYER_POINTS],
                        char *error, size_t error_size);

#endif // PANEPORT_TESTS_LAYER_HOST_H
