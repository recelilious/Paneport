// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "try.h"

#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include <tlhelp32.h>

#include "arguments.h"
#include "candidate.h"
#include "faults.h"
#include "library.h"
#include "report.h"
#include "second_round.h"
#include "third_round.h"
#include "watch.h"

#define TRY_ARGUMENT L"--try"
#define SECOND_ROUND_ARGUMENT L"--second-round"
#define THIRD_ROUND_ARGUMENT L"--third-round"

// How long the end of a run may take once its code is decided, in milliseconds: the wait for a line
// that is being written, and the last lines.
#define END_LIMIT (DOCK_REPORT_END_WAIT + 2000U)

static bool has_argument(int argc, wchar_t *const *argv, const wchar_t *wanted) {
    for (int index = 1; index < argc; index++) {
        if (wcscmp(argv[index], wanted) == 0) {
            return true;
        }
    }
    return false;
}

bool dock_try_wanted(int argc, wchar_t *const *argv) {
    if (has_argument(argc, argv, TRY_ARGUMENT) || has_argument(argc, argv, SECOND_ROUND_ARGUMENT)) {
        return true;
    }
    return has_argument(argc, argv, THIRD_ROUND_ARGUMENT);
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

// Reads the decimal digits at the start of text, a number above 0 without a leading zero. Returns
// what follows them, or NULL.
static const wchar_t *read_number(const wchar_t *text, uint64_t *number) {
    uint64_t value = 0U;
    for (; is_digit(*text); text++) {
        const uint64_t digit = (uint64_t)(*text - L'0');
        if ((value == 0U && digit == 0U) || value > (UINT64_MAX - digit) / 10U) {
            return NULL;
        }
        value = (value * 10U) + digit;
    }
    *number = value;
    return value > 0U ? text : NULL;
}

// Reads "<size>:<hash>", a size and 64 lowercase hexadecimal digits.
static bool read_library(const wchar_t *text, struct dock_try_arguments *arguments) {
    uint64_t size = 0U;
    text = read_number(text, &size);
    if (text == NULL || *text != L':') {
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

static bool read_build(const wchar_t *text, struct dock_try_arguments *arguments) {
    const wchar_t *end = read_number(text, &arguments->build);
    if (end == NULL) {
        return false;
    }
    return *end == L'\0';
}

// Reads how far the third round goes. It has no default, since the two differ in what they ask.
static bool read_third(const wchar_t *text, struct dock_try_arguments *arguments) {
    arguments->mode = DOCK_TRY_THIRD;
    if (wcscmp(text, L"sign-in") == 0) {
        arguments->third = DOCK_THIRD_SIGN_IN;
        return true;
    }
    arguments->third = DOCK_THIRD_LICENSES;
    return wcscmp(text, L"licenses") == 0;
}

static bool read_wipe(const wchar_t *text, struct dock_try_arguments *arguments) {
    arguments->has_wipe = true;
    if (wcscmp(text, L"after-u1") == 0) {
        arguments->wipe = DOCK_WIPE_AFTER_U1;
        return true;
    }
    arguments->wipe = DOCK_WIPE_AFTER_ANSWER;
    return wcscmp(text, L"after-answer") == 0;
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
    if (wcscmp(name, L"--build") == 0 && arguments->build == 0U) {
        return read_build(value, arguments);
    }
    if (wcscmp(name, THIRD_ROUND_ARGUMENT) == 0 && arguments->mode == DOCK_TRY_NONE) {
        return read_third(value, arguments);
    }
    if (wcscmp(name, L"--wipe") == 0 && !arguments->has_wipe) {
        return read_wipe(value, arguments);
    }
    return false;
}

// Whether everything is there that the mode needs, and nothing that it does not take.
static bool is_whole(const struct dock_try_arguments *arguments) {
    if (arguments->mode == DOCK_TRY_NONE || arguments->size == 0U ||
        arguments->client_folder == NULL) {
        return false;
    }
    const bool wants_build = arguments->mode != DOCK_TRY_FIRST;
    const bool has_build = arguments->build != 0U;
    // T6 has one way to overwrite the token, the one that works whatever the library keeps.
    bool wants_wipe = false;
    if (arguments->mode == DOCK_TRY_THIRD) {
        wants_wipe = arguments->third == DOCK_THIRD_LICENSES;
    }
    if (has_build != wants_build) {
        return false;
    }
    return arguments->has_wipe == wants_wipe;
}

bool dock_try_read(int argc, wchar_t *const *argv, struct dock_try_arguments *arguments) {
    *arguments = (struct dock_try_arguments){.client_folder = NULL};
    int index = 1;
    while (index < argc) {
        const bool second = wcscmp(argv[index], SECOND_ROUND_ARGUMENT) == 0;
        if (second || wcscmp(argv[index], TRY_ARGUMENT) == 0) {
            if (arguments->mode != DOCK_TRY_NONE) {
                return false;
            }
            arguments->mode = second ? DOCK_TRY_SECOND : DOCK_TRY_FIRST;
            index++;
            continue;
        }
        if (index + 1 >= argc || !take_value(arguments, argv[index], argv[index + 1])) {
            return false;
        }
        index += 2;
    }
    return is_whole(arguments);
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
    const int64_t began = dock_report_clock();
    const enum dock_exit code = dock_library_open(arguments->client_folder, &table, library);
    // The record ends with this function.
    library->record = NULL;
    dock_report_time(DOCK_FACT_TIME_LIBRARY, began);
    if (library->has_size) {
        dock_report_number(DOCK_FACT_LIBRARY_SIZE, library->size);
    }
    if (library->has_sha256) {
        dock_report_sha256(library->sha256);
    }
    // The third round writes neither this line nor a fault (report.h).
    if (code == DOCK_EXIT_CLIENT_LOAD && arguments->mode != DOCK_TRY_THIRD) {
        dock_report_loader_error(library->load_error);
    }
    return code;
}

// The calls of the first round, T1 to T3 of the record, on the loaded library. Each has the whole
// limit.
static enum dock_exit go_through(const struct dock_host *host, struct dock_watch *watch,
                                 const struct dock_library *library) {
    const struct dock_client_port *port = &dock_candidate_port;
    struct dock_client client = {.library = library->module};
    dock_report_step("exports");
    int64_t began = dock_report_clock();
    const bool bound = port->bind(&client);
    dock_report_time(DOCK_FACT_TIME_EXPORTS, began);
    if (!bound) {
        return DOCK_EXIT_CLIENT_INTERFACE;
    }

    dock_watch_arm(watch, host->limits->try_round, DOCK_EXIT_TRY_TIMEOUT);
    dock_report_step("object");
    began = dock_report_clock();
    const bool opened = port->open(&client);
    dock_report_time(DOCK_FACT_TIME_OBJECT, began);
    if (!opened) {
        return DOCK_EXIT_CLIENT_INTERFACE;
    }

    dock_watch_arm(watch, host->limits->try_round, DOCK_EXIT_TRY_TIMEOUT);
    dock_report_step("close");
    began = dock_report_clock();
    const bool closed = port->close(&client);
    dock_report_time(DOCK_FACT_TIME_CLOSE, began);
    if (!closed) {
        return DOCK_EXIT_CLIENT_INTERFACE;
    }

    dock_watch_arm(watch, host->limits->try_round + host->limits->try_wait, DOCK_EXIT_TRY_TIMEOUT);
    dock_report_step("wait");
    began = dock_report_clock();
    Sleep(host->limits->try_wait);
    dock_report_time(DOCK_FACT_TIME_WAIT, began);
    return DOCK_EXIT_TRY_DONE;
}

// The calls of the second round, T4 of the record.
static enum dock_exit go_through_second(const struct dock_host *host, struct dock_watch *watch,
                                        const struct dock_library *library,
                                        const struct dock_try_arguments *arguments) {
    const struct dock_second_round round = {
        .library = library->module,
        .client_folder = arguments->client_folder,
        .build = arguments->build,
    };
    return dock_second_round_run(host, watch, &round);
}

// The steps of the third round before the library: the event of the session's end, and then the
// token. The process ends here when there is no token, or when the session ends.
static void begin_third(const struct dock_host *host, struct dock_watch *watch,
                        struct dock_token *token, const struct dock_try_arguments *arguments,
                        struct dock_third_secrets *secrets) {
    dock_report_word(DOCK_FACT_MODE,
                     arguments->third == DOCK_THIRD_LICENSES ? "licenses" : "sign-in");
    HANDLE session_end = host->take_session_end();
    bool hears_the_end = false;
    if (session_end != NULL) {
        hears_the_end = WaitForSingleObject(session_end, 0U) != WAIT_FAILED;
    }
    dock_watch_follow(watch, session_end, host->limits->sign_off);
    enum dock_exit code = DOCK_EXIT_OK;
    if (!dock_watch_pause(watch, 0U)) {
        code = dock_third_round_take_token(host, watch, token, secrets);
    }
    if (dock_watch_pause(watch, 0U)) {
        dock_report_word(DOCK_FACT_ENDED_AT, "session-end");
        dock_watch_finish(watch, DOCK_EXIT_OK);
    }
    if (code == DOCK_EXIT_OK && !hears_the_end) {
        // Nothing would tell the round that the session ends, and Wine would then end the process
        // with the account signed in.
        dock_third_round_forget(watch, secrets);
        code = DOCK_EXIT_INTERNAL;
    }
    if (code != DOCK_EXIT_OK) {
        dock_watch_finish(watch, code);
    }
}

// The calls of the third round, T6 or T7 of the record, or its end when the library did not load.
static enum dock_exit go_through_third(const struct dock_host *host, struct dock_watch *watch,
                                       const struct dock_library *library,
                                       const struct dock_try_arguments *arguments,
                                       const struct dock_third_secrets *secrets,
                                       enum dock_exit loaded) {
    if (loaded != DOCK_EXIT_OK) {
        dock_third_round_forget(watch, secrets);
        if (dock_watch_pause(watch, 0U)) {
            dock_report_word(DOCK_FACT_ENDED_AT, "session-end");
            return DOCK_EXIT_OK;
        }
        return loaded;
    }
    const struct dock_third_round round = {
        .library = library->module,
        .client_folder = arguments->client_folder,
        .build = arguments->build,
        .mode = arguments->third,
        .wipe = arguments->wipe,
        .secrets = secrets,
    };
    return dock_third_round_run(host, watch, &round);
}

// Chooses the form of the report before the arguments are read, since wrong ones are reported too.
// Two modes at once are wrong arguments, which the first round reports if it is one of them.
static void choose_report(int argc, wchar_t *const *argv) {
    if (has_argument(argc, argv, TRY_ARGUMENT)) {
        return;
    }
    const bool second = has_argument(argc, argv, SECOND_ROUND_ARGUMENT);
    dock_report_choose(second ? DOCK_REPORT_SECOND_ROUND : DOCK_REPORT_THIRD_ROUND);
}

enum dock_exit dock_try_run(const struct dock_host *host, struct dock_token *token, int argc,
                            wchar_t *const *argv) {
    static const struct dock_observer observer = {.end = end_run};
    watcher = host->observer;
    choose_report(argc, argv);
    struct dock_watch watch;
    struct dock_library library = {.file = INVALID_HANDLE_VALUE};
    struct dock_try_arguments arguments;
    struct dock_third_secrets secrets = {.token = token};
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
        if (arguments.mode == DOCK_TRY_THIRD) {
            begin_third(host, &watch, token, &arguments, &secrets);
        } else {
            // Before the library runs. Not in the third round, where the token is in the process
            // and nothing new may run between a fault and its overwriting.
            dock_faults_start();
        }
        dock_report_step("library");
        dock_watch_arm(&watch, host->limits->library, DOCK_EXIT_CLIENT_LOAD_TIMEOUT);
        report_threads(DOCK_FACT_THREADS_BEFORE);
        code = load(&arguments, &library);
        const enum dock_exit loaded = code;
        if (arguments.mode == DOCK_TRY_THIRD) {
            code = go_through_third(host, &watch, &library, &arguments, &secrets, loaded);
        } else if (loaded == DOCK_EXIT_OK) {
            code = arguments.mode == DOCK_TRY_SECOND
                       ? go_through_second(host, &watch, &library, &arguments)
                       : go_through(host, &watch, &library);
        }
        if (loaded != DOCK_EXIT_OK && loaded != DOCK_EXIT_CLIENT_LOAD) {
            // Nothing of the library was loaded, so nothing about the process has changed.
            dock_watch_finish(&watch, code);
        }
        // The code stands. What is left are two questions to Windows, which a library that holds a
        // lock could still keep from being answered.
        dock_watch_arm(&watch, host->limits->try_end, code);
        report_threads(DOCK_FACT_THREADS_AFTER);
        report_modules(host->observer);
    }
    // A loaded library stays loaded, and its file open, until the process is gone.
    dock_watch_finish(&watch, code);
}
