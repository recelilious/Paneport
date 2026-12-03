// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The harness's layer host (S5.1.6, docs/design/display-driver.md): the CAMetalLayer that the
// harness passes through the display API where the app passes the game view's, and the readback
// of the image that was last presented into it. The readback stays here, never in the driver:
// the layer is a subclass that copies the image of each of its drawables in the drawable's
// presented handler, so it sees what the presenting code handed to the system and asks nothing
// of that code. It does not see what the system makes of the image on a screen: the layer is in
// no window, and the GitHub runner composites nothing for it.

#ifndef PANEPORT_TESTS_LAYER_HOST_H
#define PANEPORT_TESTS_LAYER_HOST_H

#include <stddef.h>
#include <stdint.h>

// The points at which a case reads an image: the center, and one point near each corner, one
// sixteenth of the width and the height away from the edges.
#define PP_LAYER_POINTS 5U

// A color that was read, in sRGB, with 8 bits for each channel.
typedef struct pp_layer_color_t {
    uint8_t red;
    uint8_t green;
    uint8_t blue;
    uint8_t alpha;
} pp_layer_color_t;

// The last image that was presented.
typedef struct pp_layer_image_t {
    // How many images arrived since the host was created; 0 when none did, and the rest is 0 then.
    uint32_t count;
    // The size of the image's drawable, in pixels.
    uint32_t width;
    uint32_t height;
    // When the system showed it, in seconds of its clock; 0 when it showed it on no screen.
    double presented_time;
    pp_layer_color_t colors[PP_LAYER_POINTS];
} pp_layer_image_t;

// A layer host. One thread at a time uses it; any thread may present into its layer.
typedef struct pp_layer_host_t pp_layer_host_t;

// Creates a layer of width by height points with the given scale, whose drawables have
// width * scale by height * scale pixels until a presenter changes their size. Returns NULL with
// a message in error when the system has no Metal device or memory ran out. The caller frees it
// with pp_layer_host_free.
pp_layer_host_t *pp_layer_host_create(double width, double height, double scale, char *error,
                                      size_t error_size);

// Releases the layer and everything that the host made. Passing NULL does nothing.
void pp_layer_host_free(pp_layer_host_t *host);

// The CAMetalLayer, which the host owns, as pp_display_attach takes it.
void *pp_layer_host_layer(const pp_layer_host_t *host);

// The name of the Metal device that reads the images back; the host owns the text.
const char *pp_layer_host_device(const pp_layer_host_t *host);

// Changes the layer's size and scale, as the app does when its view changes.
void pp_layer_host_resize(pp_layer_host_t *host, double width, double height, double scale);

// The place of a point of PP_LAYER_POINTS in an image of width by height pixels.
void pp_layer_point(uint32_t index, uint32_t width, uint32_t height, uint32_t *x, uint32_t *y);

// Reads the last image that was presented.
void pp_layer_host_read(pp_layer_host_t *host, pp_layer_image_t *image);

#endif // PANEPORT_TESTS_LAYER_HOST_H
