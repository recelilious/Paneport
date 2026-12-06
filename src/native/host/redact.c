// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "redact.h"

#include <stdbool.h>
#include <string.h>

#include "log.h"

static bool is_separator(char c) {
    switch (c) {
    case '/':
    case '\\':
        return true;
    default:
        return false;
    }
}

static bool is_space(char c) {
    switch (c) {
    case ' ':
    case '\t':
    case '\n':
    case '\r':
    case '\v':
    case '\f':
        return true;
    default:
        return false;
    }
}

size_t pp_redact_paths(const char *text, size_t length, char *out, size_t out_size) {
    if (out_size == 0U) {
        return 0U;
    }
    // The start of the first word that holds a separator, and the last separator of the text.
    size_t word_start = length;
    size_t last_separator = length;
    size_t current_word = 0U;
    bool in_word = false;
    for (size_t index = 0U; index < length; index++) {
        if (is_space(text[index])) {
            in_word = false;
            continue;
        }
        if (!in_word) {
            in_word = true;
            current_word = index;
        }
        if (is_separator(text[index])) {
            if (word_start == length) {
                word_start = current_word;
            }
            last_separator = index;
        }
    }

    // Without a separator the text stays whole; with one, what lies between the word's start and
    // the last separator goes, and the file name and what follows it stay.
    size_t head = length;
    size_t tail_start = length;
    if (last_separator != length) {
        head = word_start;
        tail_start = last_separator + 1U;
    }
    const size_t tail = length - tail_start;

    size_t written = 0U;
    const size_t room = out_size - 1U;
    if (head > room) {
        written = pp_utf8_cut(text, room);
        memcpy(out, text, written);
        out[written] = '\0';
        return written;
    }
    memcpy(out, text, head);
    written = head;
    size_t take = tail;
    if (take > room - written) {
        take = pp_utf8_cut(text + tail_start, room - written);
    }
    memcpy(out + written, text + tail_start, take);
    written += take;
    out[written] = '\0';
    return written;
}
