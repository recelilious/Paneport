// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "arguments.h"

#include <stddef.h>

// The app ID that text spells in decimal, or 0, which is no app ID. Signs, spaces, leading zeros
// and numbers above 32 bits are refused.
static uint32_t read_app(const wchar_t *text) {
    if (text[0] == L'0') {
        return 0U;
    }
    uint64_t value = 0U;
    for (const wchar_t *digit = text; *digit != L'\0'; digit++) {
        if (*digit < L'0' || *digit > L'9') {
            return 0U;
        }
        value = (value * 10U) + (uint64_t)(*digit - L'0');
        if (value > UINT32_MAX) {
            return 0U;
        }
    }
    return (uint32_t)value;
}

static bool is_drive_letter(wchar_t unit) {
    if (unit >= L'a') {
        return unit <= L'z';
    }
    if (unit >= L'A') {
        return unit <= L'Z';
    }
    return false;
}

// Whether the part of a path that ends at end is "." or "..".
static bool is_relative_part(const wchar_t *part, const wchar_t *end) {
    const ptrdiff_t length = end - part;
    if (length == 1 || length == 2) {
        return wcsncmp(part, L"..", (size_t)length) == 0;
    }
    return false;
}

bool dock_arguments_is_folder(const wchar_t *text) {
    if (!is_drive_letter(text[0]) || text[1] != L':' || text[2] != L'\\') {
        return false;
    }
    const wchar_t *part = text + 3;
    const wchar_t *unit = part;
    for (; *unit != L'\0'; unit++) {
        if ((size_t)(unit - text) >= DOCK_CLIENT_FOLDER_MAX) {
            return false;
        }
        if (*unit < L' ' || wcschr(L"<>:\"/|?*", *unit) != NULL) {
            return false;
        }
        if (*unit == L'\\') {
            if (is_relative_part(part, unit)) {
                return false;
            }
            part = unit + 1;
        }
    }
    if (is_relative_part(part, unit)) {
        return false;
    }
    return true;
}

// Takes one argument that has a value. False when it is unknown, repeated or malformed.
static bool take_value(struct dock_arguments *arguments, const wchar_t *name,
                       const wchar_t *value) {
    if (wcscmp(name, L"--app") == 0 && arguments->app == 0U) {
        arguments->app = read_app(value);
        return arguments->app != 0U;
    }
    if (wcscmp(name, L"--client") == 0 && arguments->client_folder == NULL &&
        dock_arguments_is_folder(value)) {
        arguments->client_folder = value;
        return true;
    }
    return false;
}

bool dock_arguments_read(int argc, wchar_t *const *argv, struct dock_arguments *arguments) {
    *arguments = (struct dock_arguments){0U, NULL, false};
    int index = 1;
    while (index < argc) {
        if (wcscmp(argv[index], L"--prepare") == 0) {
            if (arguments->prepare) {
                return false;
            }
            arguments->prepare = true;
            index++;
            continue;
        }
        if (index + 1 >= argc || !take_value(arguments, argv[index], argv[index + 1])) {
            return false;
        }
        index += 2;
    }
    if (arguments->app == 0U) {
        return false;
    }
    return arguments->client_folder != NULL;
}
