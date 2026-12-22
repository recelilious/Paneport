// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The Steam group of paneport/steam.h and the bridge's take_steam_token of paneport/wine_bridge.h
// (C-0005 sections 2 and 3). steam_token.c keeps the refresh token between the app's call and the
// Dock host's, and zeroes it. session.c puts the bridge's member into its table, closes the channel
// when the session begins and ends the token with the session, and host.c ends it in pp_shutdown.

#ifndef PANEPORT_HOST_STEAM_TOKEN_H
#define PANEPORT_HOST_STEAM_TOKEN_H

#include <stdbool.h>
#include <stdint.h>

// The bridge's take_steam_token: copies the token into buffer, gives its size and zeroes the
// host's copy. Any thread. Returns PP_WINE_OK, with size 0 when there is no token, or
// PP_WINE_E_INVALID_ARGUMENT.
int32_t pp_steam_token_take(char *buffer, uint32_t capacity, uint32_t *size);

// Zeroes the token. Whether pp_steam_set_token may set another does not change. Any thread.
void pp_steam_token_clear(void);

// A start of a session failed: zeroes the token, unless a session has begun. A start that is
// refused while another thread's begins would otherwise wipe the token of that session, so one lock
// covers the question and the wipe. A session that began and failed or ended has had its token
// zeroed by pp_steam_token_end. Any thread.
void pp_steam_token_start_failed(void);

// The launch's session begins: the token that is there waits for the Dock host, and
// pp_steam_set_token refuses another. Any thread. This and pp_steam_token_end take only their own
// lock, inside which no other lock is taken, so the caller may hold the session's.
void pp_steam_token_close(void);

// Zeroes the token for good, and closes the channel: the session ended or the host stops, so
// nothing can take a token any more. Any thread.
void pp_steam_token_end(void);

#ifdef PANEPORT_TEST_BUILD
// Whether every byte of the host's storage is zero.
bool pp_steam_token_storage_is_zero(void);
#endif

#endif // PANEPORT_HOST_STEAM_TOKEN_H
