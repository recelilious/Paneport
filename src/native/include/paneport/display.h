// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

/**
 * @file
 * The display group of the host interface (C-0005 section 2), which version 1.8 added: the app
 * hands the game view's CAMetalLayer to the host, and reports the layer's size, scale and
 * refresh rate, so that the Wine fork's display driver and the graphics layers can present
 * into it. The host keeps the values and tells the fork through the bridge (paneport/wine_bridge.h,
 * get_display and set_display_handler).
 *
 * Thread rules as in paneport/host.h: every function here is marked [main] and fails with
 * PP_E_WRONG_THREAD elsewhere, and needs a running host (pp_init()). A layer may be attached
 * after pp_init with or without a session, and a session reads what is attached. On every
 * successful call the host calls the fork's display handler on the calling thread before the
 * call returns, so that after pp_display_detach() returns the fork no longer uses the layer.
 * A call that fails changes nothing and calls no handler.
 */

#ifndef PP_DISPLAY_H
#define PP_DISPLAY_H

#include <stdint.h>

#include "paneport/common.h"

PP_EXTERN_C_BEGIN

/** The status code of the display group. */
enum {
    /** The call needs an attached layer: pp_display_resize() or pp_display_detach() found none. */
    PP_E_NO_DISPLAY = -14,
};

/** The limits that the display functions check. */
enum {
    /** The largest width or height in pixels, which is points times scale rounded to an integer. */
    PP_DISPLAY_MAX_PIXELS = 16384,
};

/**
 * The size of the layer in the game view, as the app lays it: the whole view, or a part of it for
 * a game whose picture has another shape than the screen's. The host never reads the layer, so
 * these values are the only source of the display's size.
 */
typedef struct pp_display_size_t {
    /** sizeof(pp_display_size_t) in the caller. Must cover every member of this version. */
    uint32_t struct_size;
    /** Must be 0. */
    uint32_t reserved;
    /** The width in points. */
    double width;
    /** The height in points. */
    double height;
    /** The pixels per point, from 0.5 to 8. */
    double scale;
    /** The highest refresh rate that the screen does, in Hz, from 1 to 1000. */
    double refresh_rate;
} pp_display_size_t;

/**
 * Hands the game view's layer to the host. The host calls the fork's display handler before it
 * returns, with the size in pixels (points times scale, rounded to the nearest integer).
 *
 * The caller keeps the layer alive, and gives it to no other owner, until pp_display_detach()
 * returned. The host never touches the layer itself; the graphics layers present into it.
 *
 * The fork's display driver changes the layer, and commits its transactions, only on the main
 * thread, in jobs on the main dispatch queue, so the main thread serves that queue while a layer is
 * attached; the fork's other threads only take drawables from the layer and present them. The
 * layer still has no managed delegate and is not a view's own backing layer, as a second guard:
 * Core Animation calls the delegate or the view on the thread that changes the layer.
 *
 * Thread rule: [main]. Memory: the caller owns the layer and size; the host keeps the layer's
 * address and the values, not size.
 *
 * @param layer A CAMetalLayer, as a pointer. Must not be NULL.
 * @param size The layer's size. Must not be NULL; struct_size must cover every member of this
 *             version, reserved must be 0, every value must be finite, scale must be 0.5 to 8,
 *             refresh_rate 1 to 1000, and width and height must give 1 to
 *             PP_DISPLAY_MAX_PIXELS pixels.
 * @return PP_OK; PP_E_INVALID_ARGUMENT; PP_E_BUSY when a layer is attached already;
 *         PP_E_NOT_INITIALIZED; PP_E_WRONG_THREAD.
 */
PP_EXPORT pp_status_t pp_display_attach(void *layer, const pp_display_size_t *size);

/**
 * Reports a new size, scale or refresh rate of the attached layer, such as after a rotation. The
 * host calls the fork's display handler before it returns. The layer stays the same.
 *
 * Thread rule: [main]. Memory: the caller owns size; the host copies the values.
 *
 * @param size The new size, under the rules of pp_display_attach().
 * @return PP_OK; PP_E_INVALID_ARGUMENT; PP_E_NO_DISPLAY when no layer is attached;
 *         PP_E_NOT_INITIALIZED; PP_E_WRONG_THREAD.
 */
PP_EXPORT pp_status_t pp_display_resize(const pp_display_size_t *size);

/**
 * Takes the layer back. The host calls the fork's display handler, which reports that nothing
 * is attached, before it returns, so that the fork no longer uses the layer afterwards. The
 * caller may release the layer once the call returned. pp_shutdown() detaches a layer that is
 * still attached, first.
 *
 * Thread rule: [main]. Memory: none.
 *
 * @return PP_OK; PP_E_NO_DISPLAY when no layer is attached; PP_E_NOT_INITIALIZED;
 *         PP_E_WRONG_THREAD.
 */
PP_EXPORT pp_status_t pp_display_detach(void);

/**
 * Tells whether the fork's display driver has loaded in this launch. The fork asks for the
 * display once, at the program's first window, and a session that finds no layer attached then
 * keeps the driver without a picture until it ends. Until the driver has loaded nothing uses the
 * layer, so an app whose scene goes inactive keeps it attached. The driver registers a moment
 * before it reads the display, so the app waits a little longer after this function first says 1.
 * Version 1.15 added it.
 *
 * Thread rule: [main]. Memory: the caller owns loaded.
 *
 * @param loaded Receives 1 when a driver has registered for changes of the display, else 0. Not
 *               written on failure. Must not be NULL.
 * @return PP_OK; PP_E_INVALID_ARGUMENT; PP_E_NOT_INITIALIZED; PP_E_WRONG_THREAD.
 */
PP_EXPORT pp_status_t pp_display_driver_loaded(uint32_t *loaded);

PP_EXTERN_C_END

#endif /* PP_DISPLAY_H */
