// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The harness's layer host (S5.1.6, docs/design/display-driver.md): the CAMetalLayer that the
// harness passes through the display API where the app passes the game view's, and the readback
// of the image that was last presented into it. The readback stays here, never in the driver:
// the layer is a subclass that copies the image of each of its drawables in the drawable's
// presented handler, so it sees what the presenting code handed to the system and asks nothing
// of that code. It does not see what the system makes of the image on a screen: the layer is in
// no window, and the GitHub runner composites nothing for it.
//
// The host also counts on which thread the layer was changed, asked for drawables and laid out its
// neighbor, the sentinel (pp_layer_threads_t). The display driver changes the layer and commits
// its transactions only on the process's main thread, and takes drawables only on the threads that
// present, because a commit lays out, on the thread that makes it, every layer of the tree that
// needs layout, and in the app those may belong to managed views (docs/design/display-driver.md
// section 6).

#ifndef PANEPORT_TESTS_LAYER_HOST_H
#define PANEPORT_TESTS_LAYER_HOST_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

// The points at which the host reads an image: the center; one point near each corner, one
// sixteenth of the width and the height away from the edges; and one point near the middle of the
// left, the right, the top and the bottom edge, one thirty-second of the width or the height away
// from it. A case's "image" names the colors of the first PP_LAYER_IMAGE_POINTS, the center and
// the corners.
#define PP_LAYER_POINTS 9U
#define PP_LAYER_IMAGE_POINTS 5U

// The points at which the host reads an image besides those above: the middle of each quarter of
// its middle half, at three or five eighths of the width and one or three quarters of the height,
// in the order upper left, upper right, lower left, lower right. A picture of four quadrants that
// is narrower than the layer shows all four there.
#define PP_LAYER_QUARTERS 4U

// The changes of the layer whose threads the host counts, by their index in pp_layer_threads_t:
// the calls that add a sublayer, and the setters of the properties that a presenter relies on.
#define PP_LAYER_ADD_SUBLAYER 0U
#define PP_LAYER_INSERT_SUBLAYER_AT_INDEX 1U
#define PP_LAYER_INSERT_SUBLAYER_BELOW 2U
#define PP_LAYER_INSERT_SUBLAYER_ABOVE 3U
#define PP_LAYER_SET_DEVICE 4U
#define PP_LAYER_SET_PIXEL_FORMAT 5U
#define PP_LAYER_SET_COLORSPACE 6U
#define PP_LAYER_SET_DRAWABLE_SIZE 7U
#define PP_LAYER_SET_OPAQUE 8U
#define PP_LAYER_SET_FRAMEBUFFER_ONLY 9U
#define PP_LAYER_SET_PRESENTS_WITH_TRANSACTION 10U
#define PP_LAYER_CHANGES 11U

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
    pp_layer_color_t quarters[PP_LAYER_QUARTERS];
} pp_layer_image_t;

// The layer in which the display driver shows the windows above a swapchain's, a sublayer of the
// host's layer (docs/design/display-driver.md section 6).
typedef struct pp_layer_box_t {
    bool shown;
    // Its place, as shares of the layer's width and height, from the top left.
    double left;
    double top;
    double width;
    double height;
    // The color of the pixel in the middle of its image.
    pp_layer_color_t center;
} pp_layer_box_t;

// Where the counted calls ran so far: on the process's main thread (pthread_main_np) or on any
// other. The changes on the main thread include the host's own, when it makes the layer and when
// it resizes it. A call that the system passes on to another counted call counts for both.
typedef struct pp_layer_threads_t {
    // The changes of PP_LAYER_ADD_SUBLAYER to PP_LAYER_SET_PRESENTS_WITH_TRANSACTION.
    uint64_t changes_main[PP_LAYER_CHANGES];
    uint64_t changes_other[PP_LAYER_CHANGES];
    // The layer's nextDrawable.
    uint64_t next_drawable_main;
    uint64_t next_drawable_other;
    // The layout of the sentinel: a sublayer of the layer's root beside the layer, whose delegate
    // Core Animation asks to lay it out when the sentinel needs layout and a transaction that holds
    // the root is committed, on the thread that commits it. The main thread marks the sentinel
    // after each of its own commits (pp_layer_host_mark), so a commit on another thread that holds
    // the root finds it marked nearly always, as it would find an app's view that needs layout.
    // The root is in no window, and whether the system lays out such a tree at a commit is not
    // established. The main thread's own commits find the sentinel marked too, so layouts_main
    // shows it: while that is 0, the system does not, and layouts_other judges nothing.
    uint64_t layouts_main;
    uint64_t layouts_other;
} pp_layer_threads_t;

// A layer host. The main thread makes, resizes, marks and frees it; any thread may present into its
// layer and read its images and counts.
typedef struct pp_layer_host_t pp_layer_host_t;

// Creates a layer of width by height points with the given scale, whose drawables have
// width * scale by height * scale pixels until a presenter changes their size, and the sentinel
// beside it, with an observer of the main run loop that marks the sentinel after Core Animation's
// commit at the end of each turn. Returns NULL with a message in error when the system has no
// Metal device or memory ran out. The caller frees it with pp_layer_host_free. On the main thread,
// as the app makes its layers.
pp_layer_host_t *pp_layer_host_create(double width, double height, double scale, char *error,
                                      size_t error_size);

// Removes the observer and releases the layer and everything that the host made. Passing NULL does
// nothing. On the main thread.
void pp_layer_host_free(pp_layer_host_t *host);

// The CAMetalLayer, which the host owns, as pp_display_attach takes it.
void *pp_layer_host_layer(const pp_layer_host_t *host);

// The name of the Metal device that reads the images back; the host owns the text.
const char *pp_layer_host_device(const pp_layer_host_t *host);

// Changes the layer's size and scale, as the app does when its view changes. On the main thread.
void pp_layer_host_resize(pp_layer_host_t *host, double width, double height, double scale);

// The place of a point of PP_LAYER_POINTS in an image of width by height pixels.
void pp_layer_point(uint32_t index, uint32_t width, uint32_t height, uint32_t *x, uint32_t *y);

// The place of a point of PP_LAYER_QUARTERS in an image of width by height pixels.
void pp_layer_quarter(uint32_t index, uint32_t width, uint32_t height, uint32_t *x, uint32_t *y);

// Reads the last image that was presented.
void pp_layer_host_read(pp_layer_host_t *host, pp_layer_image_t *image);

// Reads the layer of the windows above a swapchain's. On the main thread.
void pp_layer_host_read_box(const pp_layer_host_t *host, pp_layer_box_t *box);

// The selector of a change of PP_LAYER_CHANGES, such as "setDrawableSize:", or "?" past the last.
const char *pp_layer_change_name(uint32_t change);

// Reads where the counted calls ran so far.
void pp_layer_host_threads(const pp_layer_host_t *host, pp_layer_threads_t *threads);

// Marks the sentinel as needing layout, which the main thread's next commit lays out. On the main
// thread, after each wait of the harness's child.
void pp_layer_host_mark(pp_layer_host_t *host);

#endif // PANEPORT_TESTS_LAYER_HOST_H
