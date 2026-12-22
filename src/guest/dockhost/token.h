// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The token inside the Dock host, one secret of the account's name and the refresh token, and the
// port through which it comes (docs/design/dock-host.md section 5). payload.h takes it apart. It is
// never written anywhere and never an argument.

#ifndef DOCK_TOKEN_H
#define DOCK_TOKEN_H

#include <stddef.h>

// The longest token that fits, in bytes: as much as the native host keeps.
#define DOCK_TOKEN_CAPACITY 16384U

// The buffer that holds the token. A program has one, the static one of guard.c, so that every way
// out can overwrite it, also while the main thread is stuck in the client's library.
struct dock_token {
    // One byte more than the longest token, so that a zero always follows the token.
    char bytes[DOCK_TOKEN_CAPACITY + 1U];
    size_t length;
};

enum dock_token_result {
    // The token is in the buffer, and whoever held it before holds it no longer.
    DOCK_TOKEN_TAKEN,
    // There is none: the player is not signed in, or it was taken already.
    DOCK_TOKEN_NONE,
    // The way to the token is broken.
    DOCK_TOKEN_FAILED,
};

// Takes the token once and puts it into the buffer, whose other bytes stay zero.
typedef enum dock_token_result (*dock_token_take)(struct dock_token *token);

// Overwrites the whole buffer with zeros, through writes that a compiler may not drop.
void dock_token_wipe(struct dock_token *token);

// The port of the program that ships: the export of the Wine fork's ntdll.
enum dock_token_result dock_token_take_from_ntdll(struct dock_token *token);

#endif
