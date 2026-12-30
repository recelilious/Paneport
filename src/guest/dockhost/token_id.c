// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "token_id.h"

#include <stddef.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// The name of the ID in the token's middle part.
static const char id_name[] = "sub";

// The most digits of a 64-bit number.
#define DIGITS_MAX 20U

// How deep the objects and lists of the middle part may lie in one another.
#define DEPTH_MAX 32U

#define END_OF_PART (-1)

// Decodes the middle part byte by byte.
struct reader {
    const char *next;
    // The bits that were decoded and not given out yet, and how many.
    uint32_t bits;
    unsigned count;
    // The byte that comes now, or END_OF_PART.
    int byte;
    // A digit of the part is none of base64url.
    bool is_damaged;
};

// The value of a digit of base64url, or -1.
static int digit_value(char digit) {
    static const char digits[] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
    if (digit == '\0') {
        return -1;
    }
    const char *found = strchr(digits, digit);
    return found == NULL ? -1 : (int)(found - digits);
}

static void advance(struct reader *reader) {
    while (reader->count < 8U) {
        if (*reader->next == '.') {
            reader->byte = END_OF_PART;
            return;
        }
        const int value = digit_value(*reader->next);
        if (value < 0) {
            reader->is_damaged = true;
            reader->byte = END_OF_PART;
            return;
        }
        reader->bits = (reader->bits << 6U) | (uint32_t)value;
        reader->count += 6U;
        reader->next++;
    }
    reader->count -= 8U;
    reader->byte = (int)((reader->bits >> reader->count) & 0xFFU);
}

static void skip_spaces(struct reader *reader) {
    while (reader->byte == ' ' || reader->byte == '\t' || reader->byte == '\n' ||
           reader->byte == '\r') {
        advance(reader);
    }
}

// Goes past one character. False when another one is there.
static bool take(struct reader *reader, char wanted) {
    if (reader->byte != wanted) {
        return false;
    }
    advance(reader);
    return true;
}

// Goes past a text, which begins with its quotation mark. is_name tells whether it is the name of
// the ID. One that is written with an escape is not taken for it, since nobody writes three letters
// so.
static bool pass_text(struct reader *reader, bool *is_name) {
    if (!take(reader, '"')) {
        return false;
    }
    size_t length = 0U;
    bool same = true;
    while (reader->byte != '"') {
        if (reader->byte == END_OF_PART || reader->byte < ' ') {
            return false;
        }
        if (reader->byte == '\\') {
            same = false;
            advance(reader);
            if (reader->byte == END_OF_PART) {
                return false;
            }
        }
        if (length >= sizeof id_name - 1U || reader->byte != id_name[length]) {
            same = false;
        } else {
            length++;
        }
        advance(reader);
    }
    if (length < sizeof id_name - 1U) {
        same = false;
    }
    *is_name = same;
    return take(reader, '"');
}

// Goes past a value, with everything inside it, up to the comma or the bracket behind it. Only the
// brackets and the texts are looked at, which is enough to find where the value ends.
static bool pass_value(struct reader *reader) {
    unsigned depth = 0U;
    bool any = false;
    for (;;) {
        const int byte = reader->byte;
        if (depth == 0U && (byte == ',' || byte == '}')) {
            return any;
        }
        bool ignored = false;
        if (byte == '"') {
            if (!pass_text(reader, &ignored)) {
                return false;
            }
            any = true;
            continue;
        }
        if (byte == END_OF_PART) {
            return false;
        }
        if (byte == '{' || byte == '[') {
            depth++;
        } else if (byte == '}' || byte == ']') {
            if (depth == 0U) {
                return false;
            }
            depth--;
        }
        if (depth > DEPTH_MAX) {
            return false;
        }
        any = true;
        advance(reader);
    }
}

// Reads a text of 1 to 20 digits as a number.
static bool read_digits(struct reader *reader, uint64_t *number) {
    if (!take(reader, '"')) {
        return false;
    }
    uint64_t value = 0U;
    unsigned digits = 0U;
    for (; reader->byte >= '0' && reader->byte <= '9'; digits++) {
        const uint64_t digit = (uint64_t)(reader->byte - '0');
        if (digits == DIGITS_MAX || value > (UINT64_MAX - digit) / 10U) {
            return false;
        }
        value = (value * 10U) + digit;
        advance(reader);
    }
    *number = value;
    // An empty text leaves the ID at 0, which the caller refuses.
    return take(reader, '"');
}

// Reads one name with its value. A second ID in the token is refused, since one of them is wrong.
static bool read_member(struct reader *reader, uint64_t *id) {
    bool is_id = false;
    skip_spaces(reader);
    if (!pass_text(reader, &is_id)) {
        return false;
    }
    skip_spaces(reader);
    if (!take(reader, ':')) {
        return false;
    }
    skip_spaces(reader);
    if (!is_id) {
        return pass_value(reader);
    }
    if (*id != 0U || !read_digits(reader, id)) {
        return false;
    }
    skip_spaces(reader);
    return *id != 0U;
}

// Reads the object of the middle part to its end.
static bool read_object(struct reader *reader, uint64_t *id) {
    advance(reader);
    skip_spaces(reader);
    if (!take(reader, '{')) {
        return false;
    }
    bool more = true;
    while (more) {
        if (!read_member(reader, id)) {
            return false;
        }
        more = take(reader, ',');
    }
    if (!take(reader, '}')) {
        return false;
    }
    skip_spaces(reader);
    if (reader->is_damaged) {
        return false;
    }
    return reader->byte == END_OF_PART;
}

// Goes past the digits of a part. Returns what follows them, or NULL when there are none.
static const char *pass_part(const char *part) {
    const char *end = part;
    while (digit_value(*end) >= 0) {
        end++;
    }
    return end == part ? NULL : end;
}

bool dock_token_id_read(const char *token, uint64_t *id) {
    *id = 0U;
    const char *middle = pass_part(token);
    if (middle == NULL || *middle != '.') {
        return false;
    }
    middle++;
    const char *last = pass_part(middle);
    if (last == NULL || *last != '.') {
        return false;
    }
    last = pass_part(last + 1);
    if (last == NULL || *last != '\0') {
        return false;
    }
    struct reader reader = {.next = middle, .byte = END_OF_PART};
    bool right = read_object(&reader, id);
    if (*id >> 32U != DOCK_ACCOUNT_KIND || (*id & UINT32_MAX) == 0U) {
        right = false;
    }
    SecureZeroMemory(&reader, sizeof reader);
    if (!right) {
        *id = 0U;
    }
    return right;
}
