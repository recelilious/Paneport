// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The account's ID, which the refresh token itself holds (docs/design/dock-interfaces.md section
// 8). The sign-in wants it beside the token and the name, and the payload of the app holds only
// these two. The ID is as secret as the token: it is in no line of output and in no argument.

#ifndef DOCK_TOKEN_ID_H
#define DOCK_TOKEN_ID_H

#include <stdbool.h>
#include <stdint.h>

// The upper half of the ID of an individual account of the public universe, the only kind that a
// player signs in with: universe 1, kind 1, instance 1.
#define DOCK_ACCOUNT_KIND 0x01100001U

// Reads the ID from a token of the form of RFC 7519: three parts of base64url without padding with
// a dot between two of them, whose middle one is a JSON object with the ID in decimal digits as its
// text "sub". It makes no copy of the token: a few characters at a time pass through a small
// reader, which is overwritten afterwards. False, and an id of 0, when the token has another form,
// when "sub" is missing, is there twice or is no text of 1 to 20 digits, and when it is no ID of an
// individual account of the public universe.
bool dock_token_id_read(const char *token, uint64_t *id);

#endif
