// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The audio group of paneport/audio.h and the audio members of the Wine bridge of
// paneport/wine_bridge.h (C-0005 sections 2 and 3). audio_state.h says what it offers the rest
// of the host. The host never touches an audio unit: it keeps the value that the app reports and
// tells the fork's audio handler on the main thread, inside the call that changes it, so that the
// fork has stopped its output when pp_audio_set_active returns.

#include "audio_state.h"

#include <pthread.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "error.h"
#include "host_state.h"
#include "log.h"
#include "paneport/audio.h"
#include "paneport/common.h"
#include "paneport/host.h"
#include "paneport/wine_bridge.h"

// Whether audio is active, and the fork's handler: a process-wide singleton (C-0010 section 3).
// handler_mutex guards the handler and its argument, and the main thread holds it for the whole
// of a change, the handler's call included, which is what makes set_audio_handler wait for a
// running handler. active is atomic, so that get_audio_active takes no lock, also inside the
// handler; only the main thread writes it, under handler_mutex.
static struct {
    pthread_mutex_t handler_mutex;
    pp_wine_audio_handler_t handler;
    void *handler_data;
    // Set by the main thread while it runs the handler, so that set_audio_handler from inside the
    // handler is refused instead of waiting for itself.
    _Atomic(bool) in_handler;
    _Atomic(uint32_t) active;
} s_audio = {
    .handler_mutex = PTHREAD_MUTEX_INITIALIZER,
    .active = 1U,
};

PP_EXPORT pp_status_t pp_audio_set_active(uint8_t active) {
    pp_error_clear();
    const pp_status_t status = pp_host_check_main_call("pp_audio_set_active");
    if (status != PP_OK) {
        return status;
    }
    if (active > 1U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "pp_audio_set_active needs 0 or 1, not %u.",
                            (unsigned)active);
    }

    (void)pthread_mutex_lock(&s_audio.handler_mutex);
    const bool changed =
        atomic_load_explicit(&s_audio.active, memory_order_relaxed) != (uint32_t)active;
    if (changed) {
        atomic_store_explicit(&s_audio.active, (uint32_t)active, memory_order_release);
        if (s_audio.handler != NULL) {
            atomic_store_explicit(&s_audio.in_handler, true, memory_order_release);
            s_audio.handler((uint32_t)active, s_audio.handler_data);
            atomic_store_explicit(&s_audio.in_handler, false, memory_order_release);
        }
    }
    (void)pthread_mutex_unlock(&s_audio.handler_mutex);

    if (changed) {
        (void)pp_log(PP_LOG_INFO, active != 0U ? "Audio is active again." : "Audio is paused.");
    }
    return PP_OK;
}

uint32_t pp_audio_bridge_get_active(void) {
    return atomic_load_explicit(&s_audio.active, memory_order_acquire);
}

int32_t pp_audio_bridge_set_handler(pp_wine_audio_handler_t handler, void *user_data) {
    // Only the main thread runs the handler, and in_handler is set only while it does, so a main
    // thread that sees it set is inside the handler, which holds the lock that this call would
    // wait for.
    if (pp_host_on_main_thread() &&
        atomic_load_explicit(&s_audio.in_handler, memory_order_acquire)) {
        return PP_WINE_E_BUSY;
    }
    (void)pthread_mutex_lock(&s_audio.handler_mutex);
    s_audio.handler = handler;
    s_audio.handler_data = user_data;
    (void)pthread_mutex_unlock(&s_audio.handler_mutex);
    return PP_WINE_OK;
}
