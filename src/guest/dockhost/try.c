// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "try.h"

#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include <tlhelp32.h>

#include "arguments.h"
#include "candidate.h"
#include "library.h"
#include "report.h"
#include "watch.h"

#define TRY_ARGUMENT L"--try"

// How long the end of a run may take once its code is decided, in milliseconds: the wait for a line
// that is being written, and the last lines.
#define END_LIMIT (DOCK_REPORT_END_WAIT + 2000U)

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

// What the run started with, for the watch, which knows only the observer.
static const struct dock_observer *watcher;

// A second watch, which knows no observer and writes nothing. The end of a run reports, and an
// output that nobody reads could hold up that report for ever, on the main thread as well as on the
// first watch. This one then ends the process with the code that was decided.
static struct dock_watch last_watch;

static void end_run(enum dock_exit code, const struct dock_token *token) {
    dock_watch_arm(&last_watch, END_LIMIT, code);
    dock_report_end(code);
    if (watcher != NULL) {
        watcher->end(code, token);
    }
}

// The time in milliseconds, from a clock that only counts up.
static int64_t now(void) {
    LARGE_INTEGER ticks = {.QuadPart = 0};
    LARGE_INTEGER frequency = {.QuadPart = 1};
    (void)QueryPerformanceCounter(&ticks);
    (void)QueryPerformanceFrequency(&frequency);
    return (ticks.QuadPart / frequency.QuadPart * 1000) +
           (ticks.QuadPart % frequency.QuadPart * 1000 / frequency.QuadPart);
}

static void report_time(enum dock_fact fact, int64_t began) {
    dock_report_number(fact, (uint64_t)(now() - began));
}

// How many threads this process has. The fact stays open when Windows does not say.
static void report_threads(enum dock_fact fact) {
    HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0U);
    if (snapshot == INVALID_HANDLE_VALUE) {
        return;
    }
    THREADENTRY32 thread = {.dwSize = sizeof thread};
    const DWORD process = GetCurrentProcessId();
    uint64_t count = 0U;
    for (BOOL more = Thread32First(snapshot, &thread); more != FALSE;
         more = Thread32Next(snapshot, &thread)) {
        if (thread.th32OwnerProcessID == process) {
            count++;
        }
    }
    (void)CloseHandle(snapshot);
    if (count > 0U) {
        dock_report_number(fact, count);
    }
}

// The loaded modules: how many, and then the names of the first ones.
static void report_modules(const struct dock_observer *observer) {
    HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE, 0U);
    if (snapshot == INVALID_HANDLE_VALUE) {
        return;
    }
    MODULEENTRY32W module = {.dwSize = sizeof module};
    uint64_t count = 0U;
    for (BOOL more = Module32FirstW(snapshot, &module); more != FALSE;
         more = Module32NextW(snapshot, &module)) {
        count++;
    }
    if (count > 0U) {
        dock_report_number(DOCK_FACT_MODULES, count);
    }
    uint64_t named = 0U;
    for (BOOL more = Module32FirstW(snapshot, &module);
         more != FALSE && named < DOCK_REPORT_MODULES_MAX;
         more = Module32NextW(snapshot, &module)) {
        if (observer == NULL || observer->names_module == NULL ||
            observer->names_module(module.szModule)) {
            dock_report_module(module.szModule);
            named++;
        }
    }
    (void)CloseHandle(snapshot);
}

static enum dock_exit load(const struct dock_try_arguments *arguments,
                           struct dock_library *library) {
    // The file is checked as against a record: the size and the hash come from the app, the
    // functions from the candidate port.
    struct dock_record record = {.size = arguments->size, .port = &dock_candidate_port};
    memcpy(record.sha256, arguments->sha256, sizeof record.sha256);
    const struct dock_record_table table = {&record, 1U};
    const int64_t began = now();
    const enum dock_exit code = dock_library_open(arguments->client_folder, &table, library);
    // The record ends with this function.
    library->record = NULL;
    report_time(DOCK_FACT_TIME_LIBRARY, began);
    if (library->has_size) {
        dock_report_number(DOCK_FACT_LIBRARY_SIZE, library->size);
    }
    if (library->has_sha256) {
        dock_report_sha256(library->sha256);
    }
    return code;
}

// The calls of the round, T1 to T3 of the record, on the loaded library. Each has the whole limit.
static enum dock_exit go_through(const struct dock_host *host, struct dock_watch *watch,
                                 const struct dock_library *library) {
    const struct dock_client_port *port = &dock_candidate_port;
    struct dock_client client = {.library = library->module};
    dock_report_step("exports");
    int64_t began = now();
    const bool bound = port->bind(&client);
    report_time(DOCK_FACT_TIME_EXPORTS, began);
    if (!bound) {
        return DOCK_EXIT_CLIENT_INTERFACE;
    }

    dock_watch_arm(watch, host->limits->try_round, DOCK_EXIT_TRY_TIMEOUT);
    dock_report_step("object");
    began = now();
    const bool opened = port->open(&client);
    report_time(DOCK_FACT_TIME_OBJECT, began);
    if (!opened) {
        return DOCK_EXIT_CLIENT_INTERFACE;
    }

    dock_watch_arm(watch, host->limits->try_round, DOCK_EXIT_TRY_TIMEOUT);
    dock_report_step("close");
    began = now();
    const bool closed = port->close(&client);
    report_time(DOCK_FACT_TIME_CLOSE, began);
    if (!closed) {
        return DOCK_EXIT_CLIENT_INTERFACE;
    }

    dock_watch_arm(watch, host->limits->try_round + host->limits->try_wait, DOCK_EXIT_TRY_TIMEOUT);
    dock_report_step("wait");
    began = now();
    Sleep(host->limits->try_wait);
    report_time(DOCK_FACT_TIME_WAIT, began);
    return DOCK_EXIT_TRY_DONE;
}

enum dock_exit dock_try_run(const struct dock_host *host, struct dock_token *token, int argc,
                            wchar_t *const *argv) {
    static const struct dock_observer observer = {.end = end_run};
    watcher = host->observer;
    struct dock_watch watch;
    struct dock_library library = {.file = INVALID_HANDLE_VALUE};
    struct dock_try_arguments arguments;
    enum dock_exit code = DOCK_EXIT_INTERNAL;
    const bool limited = dock_library_limit_search();
    // Both watches run before the first line, since that one can get stuck too.
    if (!dock_watch_start(&last_watch, token, NULL)) {
        return code;
    }
    if (!dock_watch_start(&watch, token, &observer)) {
        end_run(code, token);
        return code;
    }
    dock_watch_arm(&watch, host->limits->library, DOCK_EXIT_CLIENT_LOAD_TIMEOUT);
    dock_report_begin();
    dock_report_step("arguments");
    if (!dock_try_read(argc, argv, &arguments)) {
        code = DOCK_EXIT_ARGUMENTS;
    } else if (limited) {
        dock_report_step("library");
        dock_watch_arm(&watch, host->limits->library, DOCK_EXIT_CLIENT_LOAD_TIMEOUT);
        report_threads(DOCK_FACT_THREADS_BEFORE);
        code = load(&arguments, &library);
        if (code == DOCK_EXIT_OK) {
            code = go_through(host, &watch, &library);
        } else if (code != DOCK_EXIT_CLIENT_LOAD) {
            // Nothing of the library was loaded, so nothing about the process has changed.
            dock_watch_finish(&watch, code);
        }
        // The code stands. What is left are two questions to Windows, which a library that holds a
        // lock could still keep from being answered.
        dock_watch_arm(&watch, host->limits->sign_off, code);
        report_threads(DOCK_FACT_THREADS_AFTER);
        report_modules(host->observer);
    }
    // A loaded library stays loaded, and its file open, until the process is gone.
    dock_watch_finish(&watch, code);
}
