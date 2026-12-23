// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

/**
 * @file
 * The Steam group of the host interface (C-0005 section 2), which version 1.21 added: the app
 * hands the host the saved Steam sign-in, which the Dock host takes once through the bridge
 * (paneport/wine_bridge.h, take_steam_token). "The token" is here one secret of the account's name
 * and the refresh token, whose form docs/design/dock-host.md section 5 describes; the host treats
 * it as opaque bytes. It stays in memory. No call here writes it, or its length, to the log or to
 * pp_last_error().
 */

#ifndef PP_STEAM_H
#define PP_STEAM_H

#include <stdint.h>

#include "paneport/common.h"

PP_EXTERN_C_BEGIN

/** The limits of the Steam group. */
enum {
    /** The longest token that pp_steam_set_token() takes, in bytes. */
    PP_STEAM_TOKEN_MAX_BYTES = 16384,
};

/**
 * Gives the host the token for the Dock host, or takes it back with NULL and 0. The host keeps one
 * token. It overwrites its copy with zeros when the Dock host has taken it, when a
 * later call replaces or clears it, when pp_session_start() fails, when the session ends, and in
 * pp_shutdown().
 *
 * The app sets the token before pp_session_start(). Once a session begins, the host refuses a
 * token, also after that session, since a process runs one. Clearing works at any time and returns
 * PP_OK whether or not there was a token, so an app that gives up a launch before
 * pp_session_start() clears the token.
 *
 * Thread rule: [any], and it needs a running host (pp_init()). Memory: the host copies the bytes,
 * and the caller overwrites its own copy after the call.
 *
 * @param token The token's bytes, without a terminating NUL, or NULL to clear.
 * @param size How many bytes the token has, 1 to PP_STEAM_TOKEN_MAX_BYTES, or 0 with NULL.
 * @return PP_OK; PP_E_INVALID_ARGUMENT for a size out of range, for NULL with a size, or for a
 *         token with size 0, after each of which the host keeps the token that it had;
 *         PP_E_SESSION_EXISTS for a token once the launch's session has begun, which the host
 *         does not keep; PP_E_NOT_INITIALIZED without a running host.
 */
PP_EXPORT pp_status_t pp_steam_set_token(const uint8_t *token, uint32_t size);

PP_EXTERN_C_END

#endif /* PP_STEAM_H */
