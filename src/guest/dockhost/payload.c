// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "payload.h"

#include <stdint.h>
#include <string.h>

static size_t read_length(const char *bytes) {
    size_t length = 0U;
    for (size_t index = 0; index < sizeof(uint32_t); index++) {
        length |= (size_t)(unsigned char)bytes[index] << (8U * index);
    }
    return length;
}

// Whether a text of this length lies here: a zero after it and none inside.
static bool is_text(const char *text, size_t length) {
    return memchr(text, '\0', length + 1U) == text + length;
}

bool dock_payload_read(const struct dock_token *payload, struct dock_sign_in *texts) {
    if (payload->length <= DOCK_PAYLOAD_OVERHEAD || payload->length > DOCK_TOKEN_CAPACITY) {
        return false;
    }
    const size_t name = read_length(payload->bytes);
    const size_t token = read_length(payload->bytes + sizeof(uint32_t));
    // Both are below 2^32 and size_t has 64 bits, so the sum cannot overflow.
    _Static_assert(sizeof(size_t) > sizeof(uint32_t), "the sum of two lengths must fit");
    if (name == 0U || name > DOCK_PAYLOAD_NAME_MAX || token == 0U ||
        name + token + DOCK_PAYLOAD_OVERHEAD != payload->length) {
        return false;
    }
    const char *name_text = payload->bytes + DOCK_PAYLOAD_HEADER;
    const char *token_text = name_text + name + 1U;
    if (!is_text(name_text, name) || !is_text(token_text, token)) {
        return false;
    }
    *texts = (struct dock_sign_in){name_text, token_text};
    return true;
}
