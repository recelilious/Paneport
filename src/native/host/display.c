// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The display group of paneport/display.h and the display members of the Wine bridge of
// paneport/wine_bridge.h (C-0005 sections 2 and 3). display_state.h says what it offers the
// rest of the host. The host never touches the layer: it keeps the address and the values the
// app reports, and tells the fork's display handler on the main thread, inside each call, so
// that the fork has stopped using the layer when pp_display_detach returns.

#include "display_state.h"

#include <math.h>
#include <pthread.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "error.h"
#include "host_state.h"
#include "log.h"
#include "paneport/common.h"
#include "paneport/display.h"
#include "paneport/host.h"
#include "paneport/wine_bridge.h"

#define PP_DISPLAY_MIN_SCALE 0.5
#define PP_DISPLAY_MAX_SCALE 8.0
#define PP_DISPLAY_MIN_REFRESH_RATE 1.0
#define PP_DISPLAY_MAX_REFRESH_RATE 1000.0

// What a successful call changes.
typedef enum display_change_t {
    DISPLAY_ATTACH,
    DISPLAY_RESIZE,
    DISPLAY_DETACH,
} display_change_t;

// The attached display and the fork's handler: a process-wide singleton (C-0010 section 3) with
// two mutexes. Lock order: handler_mutex, then values_mutex; never the other way round.
//
// handler_mutex guards the handler and its argument, and the main thread holds it for the whole
// of a change, the handler's call included. That is what makes set_display_handler wait for a
// running handler, and what keeps a change and its call to the handler together.
//
// values_mutex guards values, and is held only to copy them. get_display takes it alone, so the
// handler, which runs under handler_mutex, may call get_display. Only the main thread changes
// the values, and always under both mutexes.
static struct {
    pthread_mutex_t handler_mutex;
    pp_wine_display_handler_t handler;
    void *handler_data;
    // Whether handler is set, for pp_display_driver_loaded, which takes no lock.
    _Atomic(bool) has_handler;
    // Set by the main thread while it runs the handler, so that set_display_handler from inside
    // the handler is refused instead of waiting for itself.
    _Atomic(bool) in_handler;
    pthread_mutex_t values_mutex;
    pp_wine_display_t values;
} s_display = {
    .handler_mutex = PTHREAD_MUTEX_INITIALIZER,
    .values_mutex = PTHREAD_MUTEX_INITIALIZER,
    .values = {.struct_size = (uint32_t)sizeof(pp_wine_display_t)},
};

// Converts a length in points to pixels, rounded to the nearest integer, and checks that it lies
// in 1 to PP_DISPLAY_MAX_PIXELS. The bounds are checked before the conversion, so that a huge
// value never reaches it.
static bool to_pixels(double points, double scale, uint32_t *pixels) {
    const double exact = points * scale;
    if (!(exact >= 0.5 && exact < (double)PP_DISPLAY_MAX_PIXELS + 1.0)) {
        return false;
    }
    const uint32_t rounded = (uint32_t)(exact + 0.5);
    if (rounded < 1U || rounded > (uint32_t)PP_DISPLAY_MAX_PIXELS) {
        return false;
    }
    *pixels = rounded;
    return true;
}

// Checks a size under the rules of pp_display_attach and fills in its pixels. Returns PP_OK, or
// PP_E_INVALID_ARGUMENT with the calling thread's message set, naming function.
static pp_status_t check_size(const char *function, const pp_display_size_t *size, uint32_t *width,
                              uint32_t *height) {
    if (size == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "%s needs a size.", function);
    }
    if (size->struct_size < sizeof(pp_display_size_t)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "%s needs a struct_size of at least %u, not %u.",
                            function, (unsigned)sizeof(pp_display_size_t),
                            (unsigned)size->struct_size);
    }
    if (size->reserved != 0U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "%s needs reserved to be 0.", function);
    }
    if (!isfinite(size->width) || !isfinite(size->height) || !isfinite(size->scale) ||
        !isfinite(size->refresh_rate)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "%s needs finite values.", function);
    }
    if (size->scale < PP_DISPLAY_MIN_SCALE || size->scale > PP_DISPLAY_MAX_SCALE) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "%s needs a scale from 0.5 to 8.", function);
    }
    if (size->refresh_rate < PP_DISPLAY_MIN_REFRESH_RATE ||
        size->refresh_rate > PP_DISPLAY_MAX_REFRESH_RATE) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "%s needs a refresh rate from 1 to 1000 Hz.",
                            function);
    }
    if (!to_pixels(size->width, size->scale, width) ||
        !to_pixels(size->height, size->scale, height)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "%s needs a width and a height of 1 to %d pixels, which is the "
                            "points times the scale, rounded.",
                            function, PP_DISPLAY_MAX_PIXELS);
    }
    return PP_OK;
}

// Applies a change and calls the handler with the display that results, under handler_mutex, so
// that no other thread's set_display_handler returns while the handler runs. Fails without any
// change when an attach finds a layer, or a resize or detach finds none. Main thread.
static pp_status_t apply_change(const char *function, display_change_t change, void *layer,
                                const pp_display_size_t *size, uint32_t width, uint32_t height) {
    (void)pthread_mutex_lock(&s_display.handler_mutex);
    (void)pthread_mutex_lock(&s_display.values_mutex);
    const bool attached = s_display.values.attached != 0U;
    if (change == DISPLAY_ATTACH && attached) {
        (void)pthread_mutex_unlock(&s_display.values_mutex);
        (void)pthread_mutex_unlock(&s_display.handler_mutex);
        return pp_error_set(PP_E_BUSY,
                            "%s found a layer attached already: call pp_display_detach first.",
                            function);
    }
    if (change != DISPLAY_ATTACH && !attached) {
        (void)pthread_mutex_unlock(&s_display.values_mutex);
        (void)pthread_mutex_unlock(&s_display.handler_mutex);
        return pp_error_set(PP_E_NO_DISPLAY, "%s needs an attached layer: call pp_display_attach.",
                            function);
    }

    pp_wine_display_t *values = &s_display.values;
    if (change == DISPLAY_DETACH) {
        values->attached = 0U;
        values->width = 0U;
        values->height = 0U;
        values->scale = 0.0;
        values->refresh_rate = 0.0;
        values->layer = NULL;
    } else {
        values->attached = 1U;
        values->width = width;
        values->height = height;
        values->scale = size->scale;
        values->refresh_rate = size->refresh_rate;
        if (change == DISPLAY_ATTACH) {
            values->layer = layer;
        }
    }
    values->serial++;
    const pp_wine_display_t snapshot = *values;
    (void)pthread_mutex_unlock(&s_display.values_mutex);

    if (s_display.handler != NULL) {
        atomic_store_explicit(&s_display.in_handler, true, memory_order_release);
        s_display.handler(&snapshot, s_display.handler_data);
        atomic_store_explicit(&s_display.in_handler, false, memory_order_release);
    }
    (void)pthread_mutex_unlock(&s_display.handler_mutex);

    if (change == DISPLAY_DETACH) {
        (void)pp_log(PP_LOG_INFO, "The display layer was detached.");
    } else {
        (void)pp_log(PP_LOG_INFO, "The display layer %s: %ux%u pixels at scale %.2f, %.1f Hz.",
                     change == DISPLAY_ATTACH ? "was attached" : "was resized",
                     (unsigned)snapshot.width, (unsigned)snapshot.height, snapshot.scale,
                     snapshot.refresh_rate);
    }
    return PP_OK;
}

PP_EXPORT pp_status_t pp_display_attach(void *layer, const pp_display_size_t *size) {
    pp_error_clear();
    const pp_status_t status = pp_host_check_main_call("pp_display_attach");
    if (status != PP_OK) {
        return status;
    }
    if (layer == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_display_attach needs a layer.");
    }
    uint32_t width = 0U;
    uint32_t height = 0U;
    const pp_status_t checked = check_size("pp_display_attach", size, &width, &height);
    if (checked != PP_OK) {
        return checked;
    }
    return apply_change("pp_display_attach", DISPLAY_ATTACH, layer, size, width, height);
}

PP_EXPORT pp_status_t pp_display_resize(const pp_display_size_t *size) {
    pp_error_clear();
    const pp_status_t status = pp_host_check_main_call("pp_display_resize");
    if (status != PP_OK) {
        return status;
    }
    uint32_t width = 0U;
    uint32_t height = 0U;
    const pp_status_t checked = check_size("pp_display_resize", size, &width, &height);
    if (checked != PP_OK) {
        return checked;
    }
    return apply_change("pp_display_resize", DISPLAY_RESIZE, NULL, size, width, height);
}

PP_EXPORT pp_status_t pp_display_detach(void) {
    pp_error_clear();
    const pp_status_t status = pp_host_check_main_call("pp_display_detach");
    if (status != PP_OK) {
        return status;
    }
    return apply_change("pp_display_detach", DISPLAY_DETACH, NULL, NULL, 0U, 0U);
}

PP_EXPORT pp_status_t pp_display_driver_loaded(uint32_t *loaded) {
    pp_error_clear();
    const pp_status_t status = pp_host_check_main_call("pp_display_driver_loaded");
    if (status != PP_OK) {
        return status;
    }
    if (loaded == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_display_driver_loaded needs a result.");
    }
    // The fork's driver registers its handler when it loads, before it reads the display.
    *loaded = atomic_load_explicit(&s_display.has_handler, memory_order_acquire) ? 1U : 0U;
    return PP_OK;
}

void pp_display_detach_for_shutdown(void) {
    // pp_shutdown has checked the host and the thread, and a failure here only means that no
    // layer is attached, which is no error of the shutdown, so its message goes.
    if (apply_change("pp_shutdown", DISPLAY_DETACH, NULL, NULL, 0U, 0U) != PP_OK) {
        pp_error_clear();
    }
}

int32_t pp_display_bridge_get(pp_wine_display_t *display) {
    if (display == NULL || display->struct_size < sizeof(pp_wine_display_t)) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    // The caller's struct_size stays, because the caller may have a larger struct than ours.
    const uint32_t struct_size = display->struct_size;
    (void)pthread_mutex_lock(&s_display.values_mutex);
    *display = s_display.values;
    (void)pthread_mutex_unlock(&s_display.values_mutex);
    display->struct_size = struct_size;
    return PP_WINE_OK;
}

uint32_t pp_display_refresh_rate(void) {
    (void)pthread_mutex_lock(&s_display.values_mutex);
    const double rate = s_display.values.refresh_rate;
    (void)pthread_mutex_unlock(&s_display.values_mutex);
    // An attached rate lies in 1 to 1000, and a detached one is 0.
    return (uint32_t)(rate + 0.5);
}

int32_t pp_display_bridge_set_handler(pp_wine_display_handler_t handler, void *user_data) {
    // Only the main thread runs the handler, and in_handler is set only while it does, so a
    // main thread that sees it set is inside the handler, which holds the lock that this call
    // would wait for.
    if (pp_host_on_main_thread() &&
        atomic_load_explicit(&s_display.in_handler, memory_order_acquire)) {
        return PP_WINE_E_BUSY;
    }
    (void)pthread_mutex_lock(&s_display.handler_mutex);
    s_display.handler = handler;
    s_display.handler_data = user_data;
    atomic_store_explicit(&s_display.has_handler, handler != NULL, memory_order_release);
    (void)pthread_mutex_unlock(&s_display.handler_mutex);
    return PP_WINE_OK;
}
