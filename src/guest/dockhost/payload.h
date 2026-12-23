// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The payload that takes the token's way: the account's name and the refresh token as one secret
// (docs/design/dock-host.md section 5). The app makes it in src/Paneport.Steam/DockSteamHandoff.cs,
// the native host carries it as opaque bytes, and only this file takes it apart:
//
//   4 bytes  the length of the name, little-endian
//   4 bytes  the length of the token, little-endian
//   n bytes  the name in UTF-8, and a zero byte
//   t bytes  the token, and a zero byte

#ifndef DOCK_PAYLOAD_H
#define DOCK_PAYLOAD_H

#include <stdbool.h>

#include "token.h"

// The two lengths in front of the texts, and everything but the texts.
#define DOCK_PAYLOAD_HEADER 8U
#define DOCK_PAYLOAD_OVERHEAD (DOCK_PAYLOAD_HEADER + 2U)

// The longest name in bytes. An account name of Steam has at most 64 characters, and a character
// of UTF-8 at most 4 bytes, so a longer one is no name.
#define DOCK_PAYLOAD_NAME_MAX 256U

// Both texts where they lie in the token's buffer, each with a zero after it. There is no copy, so
// overwriting the buffer overwrites both.
struct dock_sign_in {
    const char *name;
    const char *token;
};

// Finds the texts. False when the payload is not exactly of the form above: a length of 0, lengths
// that do not add up to the size, a name that is too long, a zero inside a text or none after it.
bool dock_payload_read(const struct dock_token *payload, struct dock_sign_in *texts);

#endif
