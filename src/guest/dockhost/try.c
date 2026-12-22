// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "try.h"

#include <string.h>

#include "arguments.h"
#include "client_port.h"
#include "library.h"
#include "watch.h"

#define TRY_ARGUMENT L"--try"

bool dock_try_wanted(int argc, wchar_t *const *argv) {
    for (int index = 1; index < argc; index++) {
        if (wcscmp(argv[index], TRY_ARGUMENT) == 0) {
            return true;
        }
    }
    return false;
}

static bool is_digit(wchar_t unit) {
    if (unit < L'0') {
        return false;
    }
    return unit <= L'9';
}

// The value of a lowercase hexadecimal digit, or 16.
static uint8_t hex_value(wchar_t unit) {
    if (is_digit(unit)) {
        return (uint8_t)(unit - L'0');
    }
    if (unit >= L'a' && unit <= L'f') {
        return (uint8_t)(unit - L'a' + 10);
    }
    return 16U;
}

// Reads "<size>:<hash>", a decimal size above 0 without a leading zero and 64 lowercase
// hexadecimal digits.
static bool read_library(const wchar_t *text, struct dock_try_arguments *arguments) {
    uint64_t size = 0U;
    for (; is_digit(*text); text++) {
        const uint64_t digit = (uint64_t)(*text - L'0');
        if ((size == 0U && digit == 0U) || size > (UINT64_MAX - digit) / 10U) {
            return false;
        }
        size = (size * 10U) + digit;
    }
    if (size == 0U || *text != L':') {
        return false;
    }
    text++;
    for (size_t index = 0; index < DOCK_SHA256_SIZE; index++) {
        const uint8_t high = hex_value(text[0]);
        if (high > 15U) {
            return false;
        }
        const uint8_t low = hex_value(text[1]);
        if (low > 15U) {
            return false;
        }
        arguments->sha256[index] = (uint8_t)((high * 16U) + low);
        text += 2;
    }
    arguments->size = size;
    return *text == L'\0';
}

// Takes one argument that has a value. False when it is unknown, repeated or malformed.
static bool take_value(struct dock_try_arguments *arguments, const wchar_t *name,
                       const wchar_t *value) {
    if (wcscmp(name, L"--client") == 0 && arguments->client_folder == NULL &&
        dock_arguments_is_folder(value)) {
        arguments->client_folder = value;
        return true;
    }
    if (wcscmp(name, L"--library") == 0 && arguments->size == 0U) {
        return read_library(value, arguments);
    }
    return false;
}

bool dock_try_read(int argc, wchar_t *const *argv, struct dock_try_arguments *arguments) {
    *arguments = (struct dock_try_arguments){.client_folder = NULL};
    bool asked = false;
    int index = 1;
    while (index < argc) {
        if (wcscmp(argv[index], TRY_ARGUMENT) == 0) {
            if (asked) {
                return false;
            }
            asked = true;
            index++;
            continue;
        }
        if (index + 1 >= argc || !take_value(arguments, argv[index], argv[index + 1])) {
            return false;
        }
        index += 2;
    }
    if (!asked || arguments->size == 0U) {
        return false;
    }
    return arguments->client_folder != NULL;
}

static void begin(const struct dock_host *host, const char *name) {
    if (host->observer != NULL) {
        host->observer->step(name);
    }
}

static enum dock_exit go_through(const struct dock_host *host,
                                 const struct dock_record_table *table, struct dock_watch *watch,
                                 const wchar_t *client_folder, struct dock_library *library) {
    begin(host, "library");
    dock_watch_arm(watch, host->limits->library, DOCK_EXIT_CLIENT_LOAD_TIMEOUT);
    const enum dock_exit code = dock_library_open(client_folder, table, library);
    if (code != DOCK_EXIT_OK) {
        return code;
    }
    const struct dock_client_port *port = library->record->port;
    struct dock_client client = {.library = library->module};
    if (!port->bind(&client)) {
        return DOCK_EXIT_CLIENT_INTERFACE;
    }
    // One limit for the two calls.
    dock_watch_arm(watch, host->limits->try_round, DOCK_EXIT_TRY_TIMEOUT);
    begin(host, "open");
    if (!port->open(&client)) {
        return DOCK_EXIT_CLIENT_INTERFACE;
    }
    begin(host, "close");
    if (!port->close(&client)) {
        return DOCK_EXIT_CLIENT_INTERFACE;
    }
    return DOCK_EXIT_TRY_DONE;
}

enum dock_exit dock_try_run(const struct dock_host *host, const struct dock_client_port *candidate,
                            struct dock_token *token, int argc, wchar_t *const *argv) {
    struct dock_watch watch;
    struct dock_library library = {.file = INVALID_HANDLE_VALUE};
    struct dock_try_arguments arguments;
    enum dock_exit code = DOCK_EXIT_INTERNAL;
    const bool limited = dock_library_limit_search();
    begin(host, "arguments of the first round");
    if (!dock_try_read(argc, argv, &arguments)) {
        code = DOCK_EXIT_ARGUMENTS;
    } else if (limited && dock_watch_start(&watch, token, host->observer)) {
        // The file is checked as against a record: the size and the hash come from the app, the
        // functions from the candidate. Without a candidate the table is empty and nothing loads.
        struct dock_record record = {.size = arguments.size, .port = candidate};
        memcpy(record.sha256, arguments.sha256, sizeof record.sha256);
        const struct dock_record_table table = {&record, candidate != NULL ? 1U : 0U};
        code = go_through(host, &table, &watch, arguments.client_folder, &library);
        // The library stays loaded and its file open until the process is gone.
        dock_watch_finish(&watch, code);
    }
    if (host->observer != NULL) {
        host->observer->end(code, token);
    }
    return code;
}
