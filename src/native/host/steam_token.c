// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The Steam group of paneport/steam.h (C-0005 section 2). steam_token.h says what it offers the
// rest of the host. Nothing here logs: a line about the token would say more than C-0005 allows
// the moment somebody adds its length to it.

#include "steam_token.h"

#include <pthread.h>
#include <stddef.h>
#include <string.h>

#include "error.h"
#include "host_state.h"
#include "paneport/common.h"
#include "paneport/session.h"
#include "paneport/steam.h"
#include "paneport/wine_bridge.h"

_Static_assert(PP_WINE_STEAM_TOKEN_MAX_BYTES == PP_STEAM_TOKEN_MAX_BYTES,
               "The bridge's longest token differs from the host's.");

// The token: a process-wide singleton (C-0010 section 3). The mutex guards every member, and a
// set, a take and an end each run whole inside it, so a take sees the old token, the new one or
// none, and never a part. The bytes lie in fixed storage, not on the heap, so that no freed block
// can hold a token. Every byte past size is zero.
static struct {
    pthread_mutex_t mutex;
    uint32_t size;
    // The launch's session began, or the host stops: no further token is kept.
    bool closed;
    uint8_t bytes[PP_STEAM_TOKEN_MAX_BYTES];
} s_token = {
    .mutex = PTHREAD_MUTEX_INITIALIZER,
};

// Zeroes the storage. The writes are volatile, so the compiler keeps them although nothing reads
// the storage afterwards. The caller holds the mutex.
static void wipe(void) {
    volatile uint8_t *bytes = s_token.bytes;
    for (size_t index = 0U; index < sizeof s_token.bytes; index++) {
        bytes[index] = 0U;
    }
    s_token.size = 0U;
}

PP_EXPORT pp_status_t pp_steam_set_token(const uint8_t *token, uint32_t size) {
    pp_error_clear();
    if (!pp_host_is_running()) {
        return pp_error_set(PP_E_NOT_INITIALIZED,
                            "pp_steam_set_token needs a running host: call pp_init first.");
    }
    if (token == NULL && size == 0U) {
        pp_steam_token_clear();
        return PP_OK;
    }
    if (token == NULL || size == 0U || size > (uint32_t)PP_STEAM_TOKEN_MAX_BYTES) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_steam_set_token needs a token of 1 to %d bytes, or NULL and 0.",
                            PP_STEAM_TOKEN_MAX_BYTES);
    }

    (void)pthread_mutex_lock(&s_token.mutex);
    const bool closed = s_token.closed;
    if (!closed) {
        wipe();
        memcpy(s_token.bytes, token, size);
        s_token.size = size;
    }
    (void)pthread_mutex_unlock(&s_token.mutex);
    if (closed) {
        return pp_error_set(PP_E_SESSION_EXISTS,
                            "pp_steam_set_token takes a token only before this launch's session "
                            "starts; another session needs a relaunch of the app.");
    }
    return PP_OK;
}

int32_t pp_steam_token_take(char *buffer, uint32_t capacity, uint32_t *size) {
    if (size == NULL) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    *size = 0U;
    if (buffer == NULL && capacity > 0U) {
        return PP_WINE_E_INVALID_ARGUMENT;
    }
    int32_t status = PP_WINE_OK;
    (void)pthread_mutex_lock(&s_token.mutex);
    const uint32_t held = s_token.size;
    if (held > capacity) {
        status = PP_WINE_E_INVALID_ARGUMENT;
    } else if (held > 0U && buffer != NULL) {
        memcpy(buffer, s_token.bytes, held);
        wipe();
    }
    (void)pthread_mutex_unlock(&s_token.mutex);
    *size = held;
    return status;
}

void pp_steam_token_clear(void) {
    (void)pthread_mutex_lock(&s_token.mutex);
    wipe();
    (void)pthread_mutex_unlock(&s_token.mutex);
}

void pp_steam_token_start_failed(void) {
    (void)pthread_mutex_lock(&s_token.mutex);
    if (!s_token.closed) {
        wipe();
    }
    (void)pthread_mutex_unlock(&s_token.mutex);
}

void pp_steam_token_close(void) {
    (void)pthread_mutex_lock(&s_token.mutex);
    s_token.closed = true;
    (void)pthread_mutex_unlock(&s_token.mutex);
}

void pp_steam_token_end(void) {
    (void)pthread_mutex_lock(&s_token.mutex);
    wipe();
    s_token.closed = true;
    (void)pthread_mutex_unlock(&s_token.mutex);
}

#ifdef PANEPORT_TEST_BUILD
bool pp_steam_token_storage_is_zero(void) {
    uint32_t seen = 0U;
    (void)pthread_mutex_lock(&s_token.mutex);
    for (size_t index = 0U; index < sizeof s_token.bytes; index++) {
        seen |= (uint32_t)s_token.bytes[index];
    }
    (void)pthread_mutex_unlock(&s_token.mutex);
    return seen == 0U;
}
#endif
