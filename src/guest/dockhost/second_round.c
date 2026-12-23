// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "second_round.h"

#include <stdbool.h>
#include <stddef.h>
#include <string.h>

#include "candidate.h"
#include "object_check.h"
#include "report.h"
#include "round_entries.h"

// The rounds of the event loop, the pause between two of them in milliseconds, and the most
// messages that one of them takes.
#define EVENT_ROUNDS 5U
#define EVENT_PAUSE 15U
#define MESSAGES_MAX 1000U

// The room for a text of the library with its zero: a name, and a path.
#define NAME_SIZE 64U
#define PATH_SIZE 1024U

// Memory is readable or not by whole pages.
#define PAGE_BYTES 4096U

// The largest number of a value that is reported as it is.
#define SMALL_MAX 255U

// Between which numbers one looks like the version of a build of the client, a time in seconds.
#define BUILD_FIRST 1000000000U
#define BUILD_LAST 2000000000U

// The number of the universe that C11 is asked for.
#define PUBLIC_UNIVERSE 1U

// What U21 sets and U22 has to give back.
static const char computer_name[] = "paneport-second-round";

enum holder {
    CLIENT,
    UTILITIES,
    USER,
    APP_MANAGER,
    // These two are only fetched. The round calls none of their functions.
    APP_INFO,
    CLOUD,
    INTERFACES,
};

#define ENTRY_NAME(id, holder, position) ENTRY_##id,
enum entry { DOCK_ROUND_ENTRIES(ENTRY_NAME) ENTRIES };

static const struct {
    const char *id;
    enum holder holder;
    unsigned position;
} entries[ENTRIES] = {
#define ENTRY_ROW(id, holder, position) {#id, holder, position},
    DOCK_ROUND_ENTRIES(ENTRY_ROW)};

static const struct event {
    const char *id;
    uint32_t number;
    uint32_t size;
    uint32_t other_size;
} known_events[] = {
#define EVENT_ROW(id, number, size, other_size) {#id, number, size, other_size},
    DOCK_ROUND_EVENTS(EVENT_ROW)};

// Every function gets four arguments, the first of which is the object for a function of an object.
// On 64-bit Windows a function ignores what it does not know, and the caller sees to it that this
// is 0. Of the answer only the bytes count that the record names.
typedef uint64_t (*library_function)(uint64_t first, uint64_t second, uint64_t third,
                                     uint64_t fourth);

struct round {
    const struct dock_host *host;
    struct dock_watch *watch;
    struct dock_client client;
    // The client's folder in the form of read_path.
    wchar_t folder[PATH_SIZE];
    uint64_t build;
    struct {
        void *object;
        const uintptr_t *table;
    } interfaces[INTERFACES];
    uint32_t user;
    uint32_t pipe;
    // When the whole round has to be over, by GetTickCount64.
    ULONGLONG deadline;
    // DOCK_EXIT_OK until something ends the round.
    enum dock_exit code;
};

// Gives the next call its time: its own limit, or what is left of the whole round's. A shutdown
// after an end of the round keeps the code of that end.
static void arm(const struct round *round) {
    const ULONGLONG now = GetTickCount64();
    const ULONGLONG left = round->deadline > now ? round->deadline - now : 0U;
    DWORD limit = round->host->limits->try_round;
    if (left < limit) {
        limit = (DWORD)left;
    }
    dock_watch_arm(round->watch, limit,
                   round->code == DOCK_EXIT_OK ? DOCK_EXIT_TRY_TIMEOUT : round->code);
}

static uint64_t number_of(const void *address) { return (uint64_t)(uintptr_t)address; }

// Calls a function of an object that the guard passed.
static uint64_t call(const struct round *round, enum entry entry, uint64_t first, uint64_t second,
                     uint64_t third) {
    const enum holder holder = entries[entry].holder;
    const uintptr_t address = round->interfaces[holder].table[entries[entry].position];
    dock_report_call(entries[entry].id);
    arm(round);
    // NOLINTNEXTLINE(performance-no-int-to-ptr)
    return ((library_function)address)(number_of(round->interfaces[holder].object), first, second,
                                       third);
}

// Calls X2 or X3.
static uint64_t call_export(const struct round *round, enum dock_candidate_export function,
                            uint64_t first, uint64_t second) {
    arm(round);
    return ((library_function)(void (*)(void))round->client.functions[function])(first, second, 0U,
                                                                                 0U);
}

// The first byte of an answer of one byte, which is all that counts of it.
static bool is_yes(uint64_t answer) { return (answer & 0xFFU) != 0U; }

static bool is_no(uint64_t answer) { return (answer & 0xFFU) == 0U; }

// The first of what ends the round counts, for the report and for the code.
static void end_at(struct round *round, enum dock_fact fact, enum dock_exit code) {
    static const char answer[] = "answer-";
    const char *name = dock_report_name(fact);
    if (strncmp(name, answer, sizeof answer - 1U) == 0) {
        name += sizeof answer - 1U;
    }
    dock_report_word(DOCK_FACT_ENDED_AT, name);
    if (round->code == DOCK_EXIT_OK) {
        round->code = code;
    }
}

// The verdict on an answer that the record knows. Another one ends the round. Returns right.
static bool judge_known(struct round *round, enum dock_fact fact, bool right) {
    dock_report_word(fact, right ? "passed" : "refuted");
    if (!right) {
        end_at(round, fact, DOCK_EXIT_TRY_ANSWER);
    }
    return right;
}

// The same for an answer that the record only expects, so that another one may as well refute the
// expectation.
static bool judge_expected(struct round *round, enum dock_fact fact, bool right) {
    dock_report_word(fact, right ? "expected" : "unexpected");
    if (!right) {
        end_at(round, fact, DOCK_EXIT_TRY_ANSWER);
    }
    return right;
}

static void report_small(enum dock_fact fact, uint32_t value) {
    if (value <= SMALL_MAX) {
        dock_report_number(fact, value);
    } else {
        dock_report_word(fact, "other");
    }
}

// How many entries of an interface's table the guard has to pass: up to the highest position that
// the round uses.
static size_t entries_of(enum holder holder) {
    size_t count = 0U;
    for (size_t index = 0; index < ENTRIES; index++) {
        if (entries[index].holder == holder && entries[index].position >= count) {
            count = entries[index].position + 1U;
        }
    }
    return count;
}

// Takes an object for an interface when the guard passes it.
static bool take_object(struct round *round, enum holder holder, void *object,
                        enum dock_fact fact) {
    const struct dock_object_check check =
        dock_object_check(round->client.library, object, entries_of(holder));
    dock_report_object(fact, &check);
    if (check.table == NULL) {
        end_at(round, fact, DOCK_EXIT_CLIENT_INTERFACE);
        return false;
    }
    round->interfaces[holder].object = object;
    round->interfaces[holder].table = check.table;
    return true;
}

// Copies a text of the library. False when it cannot be read or has no zero within size bytes.
static bool read_text(uint64_t address, char *copy, size_t size) {
    for (size_t index = 0; index < size; index++) {
        const uintptr_t place = (uintptr_t)address + index;
        if ((index == 0U || place % PAGE_BYTES == 0U) && !dock_memory_is_readable(place, 1U)) {
            return false;
        }
        // NOLINTNEXTLINE(performance-no-int-to-ptr)
        copy[index] = *(const char *)place;
        if (copy[index] == '\0') {
            return true;
        }
    }
    return false;
}

// Brings a path into the form in which two are compared: "\" for "/", and none at the end.
static void tidy_path(wchar_t *path) {
    size_t length = 0U;
    for (; path[length] != L'\0'; length++) {
        if (path[length] == L'/') {
            path[length] = L'\\';
        }
    }
    if (length > 0U && path[length - 1U] == L'\\') {
        path[length - 1U] = L'\0';
    }
}

// Reads a text as a path in UTF-8. False when it is none.
static bool read_path(const char *text, wchar_t path[PATH_SIZE]) {
    if (MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, text, -1, path, (int)PATH_SIZE) <= 0) {
        return false;
    }
    tidy_path(path);
    return true;
}

// Whether the text is the client's folder. NULL stands for a text that could not be read.
static bool is_client_folder(const struct round *round, const char *text) {
    wchar_t path[PATH_SIZE];
    if (text == NULL || !read_path(text, path)) {
        return false;
    }
    return CompareStringOrdinal(path, -1, round->folder, -1, TRUE) == CSTR_EQUAL;
}

// Whether no part of the path is "..", which leads out of the folder before it.
static bool stays_inside(const wchar_t *path) {
    const wchar_t *part = path;
    while (part != NULL) {
        if (part[0] == L'.' && part[1] == L'.' && (part[2] == L'\\' || part[2] == L'\0')) {
            return false;
        }
        part = wcschr(part, L'\\');
        if (part != NULL) {
            part++;
        }
    }
    return true;
}

// Whether the text is a folder below the client's folder.
static bool is_below_client_folder(const struct round *round, const char *text) {
    wchar_t path[PATH_SIZE];
    const size_t length = wcslen(round->folder);
    if (!read_path(text, path) || wcslen(path) <= length + 1U || path[length] != L'\\') {
        return false;
    }
    if (CompareStringOrdinal(path, (int)length, round->folder, (int)length, TRUE) != CSTR_EQUAL) {
        return false;
    }
    return stays_inside(path + length + 1U);
}

// Whether the text at address is short, printable and names the public universe.
static bool names_public_universe(uint64_t address) {
    static const char wanted[] = "public";
    char name[NAME_SIZE];
    if (!read_text(address, name, sizeof name)) {
        return false;
    }
    bool found = false;
    size_t matched = 0U;
    for (const char *letter = name; *letter != '\0'; letter++) {
        if (*letter < ' ' || *letter > '~') {
            return false;
        }
        const char lower = (char)(*letter >= 'A' && *letter <= 'Z' ? *letter - 'A' + 'a' : *letter);
        if (lower != wanted[matched]) {
            // No letter comes twice in the word, so a new match can only begin here.
            matched = 0U;
        }
        if (lower == wanted[matched]) {
            matched++;
        }
        if (matched == sizeof wanted - 1U) {
            found = true;
            matched = 0U;
        }
    }
    return found;
}

static bool open_session(struct round *round) {
    // More room than the record names, in case the library writes more.
    uint32_t pipe[4] = {0U};
    round->user = (uint32_t)call(round, ENTRY_C2, number_of(pipe), 0U, 0U);
    round->pipe = pipe[0];
    bool given = round->user != 0U;
    if (round->pipe == 0U) {
        given = false;
    }
    if (!judge_known(round, DOCK_FACT_ANSWER_C2, given)) {
        return false;
    }
    // Here the pipe comes first.
    if (!judge_expected(round, DOCK_FACT_ANSWER_C10,
                        is_yes(call(round, ENTRY_C10, round->pipe, round->user, 0U)))) {
        return false;
    }
    if (!judge_known(round, DOCK_FACT_ANSWER_C11,
                     names_public_universe(call(round, ENTRY_C11, PUBLIC_UNIVERSE, 0U, 0U)))) {
        return false;
    }
    return judge_expected(round, DOCK_FACT_ANSWER_C1_OPEN,
                          is_no(call(round, ENTRY_C1, 0U, 0U, 0U)));
}

static bool get_interfaces(struct round *round) {
    static const struct {
        enum entry entry;
        enum holder holder;
        enum dock_fact answer;
        enum dock_fact guard;
        bool takes_user;
    } rows[] = {
        {ENTRY_C3, USER, DOCK_FACT_ANSWER_C3, DOCK_FACT_GUARD_C3, true},
        {ENTRY_C4, UTILITIES, DOCK_FACT_ANSWER_C4, DOCK_FACT_GUARD_C4, false},
        {ENTRY_C5, APP_INFO, DOCK_FACT_ANSWER_C5, DOCK_FACT_GUARD_C5, true},
        {ENTRY_C6, CLOUD, DOCK_FACT_ANSWER_C6, DOCK_FACT_GUARD_C6, true},
        {ENTRY_C7, APP_MANAGER, DOCK_FACT_ANSWER_C7, DOCK_FACT_GUARD_C7, true},
    };
    for (size_t index = 0; index < sizeof rows / sizeof rows[0]; index++) {
        const uint64_t object = rows[index].takes_user
                                    ? call(round, rows[index].entry, round->user, round->pipe, 0U)
                                    : call(round, rows[index].entry, round->pipe, 0U, 0U);
        // NOLINTNEXTLINE(performance-no-int-to-ptr)
        void *address = (void *)(uintptr_t)object;
        if (!judge_known(round, rows[index].answer, address != NULL) ||
            !take_object(round, rows[index].holder, address, rows[index].guard)) {
            return false;
        }
    }
    return true;
}

// B1, the message block, and room behind it that has to stay as it is.
struct block {
    uint32_t user;
    uint32_t event;
    uint64_t data;
    uint32_t size;
    uint32_t unused;
};
_Static_assert(sizeof(struct block) == 24U, "the size of B1 in the record");

#define ROOM_BYTE 0xC5U

struct message {
    struct block block;
    unsigned char room[40];
};

struct events {
    uint32_t all;
    uint32_t known;
    uint32_t own_user;
    // E1, E2 and E3, the first ones of the table.
    uint32_t connection[3];
};

// Whether the library left the room behind the block alone.
static bool is_room_left(const struct message *message) {
    for (size_t index = 0; index < sizeof message->room; index++) {
        if (message->room[index] != ROOM_BYTE) {
            return false;
        }
    }
    return true;
}

// Counts a message and compares its size with the record's. The data is only asked for being
// readable, and never read. False when it ends the round.
static bool take_message(struct round *round, struct events *events, const struct block *block) {
    events->all++;
    if (block->user == round->user) {
        events->own_user++;
    }
    if (block->size > 0U && !dock_memory_is_readable((uintptr_t)block->data, block->size)) {
        return judge_known(round, DOCK_FACT_ANSWER_B1, false);
    }
    for (size_t index = 0; index < sizeof known_events / sizeof known_events[0]; index++) {
        const struct event *event = &known_events[index];
        if (event->number != block->event) {
            continue;
        }
        events->known++;
        if (index < sizeof events->connection / sizeof events->connection[0]) {
            events->connection[index]++;
        }
        if (block->size != event->size && block->size != event->other_size) {
            dock_report_word(DOCK_FACT_ANSWER_B1, "passed");
            dock_report_id(DOCK_FACT_SIZE_EVENT, event->id);
            return judge_known(round, DOCK_FACT_ANSWER_SIZES, false);
        }
    }
    return true;
}

// Fetches every message that there is. False when something ends the round.
static bool fetch_messages(struct round *round, struct events *events) {
    for (unsigned count = 0U;; count++) {
        struct message message = {.block = {.user = 0U}};
        memset(message.room, ROOM_BYTE, sizeof message.room);
        if (count == 0U) {
            dock_report_call("X2");
        }
        const bool given =
            is_yes(call_export(round, DOCK_CANDIDATE_X2, round->pipe, number_of(&message.block)));
        if (!is_room_left(&message)) {
            return judge_known(round, DOCK_FACT_ANSWER_B1, false);
        }
        if (!given) {
            return true;
        }
        if (count == MESSAGES_MAX) {
            return judge_expected(round, DOCK_FACT_ANSWER_X2, false);
        }
        if (!take_message(round, events, &message.block)) {
            return false;
        }
        if (count == 0U) {
            dock_report_call("X3");
        }
        (void)call_export(round, DOCK_CANDIDATE_X3, round->pipe, 0U);
    }
}

static bool fetch_events(struct round *round) {
    struct events events = {.all = 0U};
    bool done = true;
    for (unsigned turn = 0U; done && turn < EVENT_ROUNDS; turn++) {
        if (turn > 0U) {
            Sleep(EVENT_PAUSE);
        }
        (void)call(round, ENTRY_C9, 0U, 0U, 0U);
        done = fetch_messages(round, &events);
    }
    dock_report_number(DOCK_FACT_EVENTS, events.all);
    dock_report_number(DOCK_FACT_EVENTS_KNOWN, events.known);
    dock_report_number(DOCK_FACT_EVENTS_OWN_USER, events.own_user);
    dock_report_number(DOCK_FACT_EVENTS_E1, events.connection[0]);
    dock_report_number(DOCK_FACT_EVENTS_E2, events.connection[1]);
    dock_report_number(DOCK_FACT_EVENTS_E3, events.connection[2]);
    if (!done) {
        return false;
    }
    (void)judge_expected(round, DOCK_FACT_ANSWER_X2, true);
    dock_report_word(DOCK_FACT_ANSWER_B1, events.all > 0U ? "passed" : "open");
    dock_report_word(DOCK_FACT_ANSWER_SIZES, events.known > 0U ? "passed" : "open");
    dock_report_word(DOCK_FACT_SIZE_EVENT, "none");
    return true;
}

static bool ask_utilities(struct round *round) {
    char text[PATH_SIZE];
    const bool readable = read_text(call(round, ENTRY_H4, 0U, 0U, 0U), text, sizeof text);
    if (!judge_known(round, DOCK_FACT_ANSWER_H4, is_client_folder(round, readable ? text : NULL))) {
        return false;
    }
    const uint64_t build = call(round, ENTRY_H5, 0U, 0U, 0U);
    // Only the number that the app gave is written out, because any other may be anything, such as
    // a part of an address. One from the seconds of 2001 to 2033 looks like the version of a build.
    if (build == round->build && build <= UINT32_MAX) {
        dock_report_number(DOCK_FACT_VALUE_H5, build);
    } else if (build >= BUILD_FIRST && build <= BUILD_LAST) {
        dock_report_word(DOCK_FACT_VALUE_H5, "other-build");
    } else {
        dock_report_word(DOCK_FACT_VALUE_H5, "other");
    }
    return judge_expected(round, DOCK_FACT_ANSWER_H5, build == round->build);
}

static bool ask_user_folder(struct round *round) {
    char text[PATH_SIZE];
    if (!read_text(call(round, ENTRY_U20, 0U, 0U, 0U), text, sizeof text)) {
        return judge_expected(round, DOCK_FACT_ANSWER_U20, false);
    }
    if (text[0] == '\0') {
        dock_report_word(DOCK_FACT_ANSWER_U20, "open");
        return true;
    }
    return judge_expected(round, DOCK_FACT_ANSWER_U20, is_below_client_folder(round, text));
}

static bool ask_user(struct round *round) {
    if (!judge_known(round, DOCK_FACT_ANSWER_U3, is_no(call(round, ENTRY_U3, 0U, 0U, 0U)))) {
        return false;
    }
    const uint32_t state = (uint32_t)call(round, ENTRY_U4, 0U, 0U, 0U);
    report_small(DOCK_FACT_VALUE_U4, state);
    if (state == 2U) {
        // Connected. The client may connect by itself without anybody signing in, which U3 has just
        // denied. This is the one unexpected answer that does not end the round.
        dock_report_word(DOCK_FACT_ANSWER_U4, "unexpected");
    } else if (!judge_known(round, DOCK_FACT_ANSWER_U4, state <= 1U)) {
        return false;
    }
    dock_report_word(DOCK_FACT_VALUE_U5, is_yes(call(round, ENTRY_U5, 0U, 0U, 0U)) ? "yes" : "no");
    if (!judge_known(round, DOCK_FACT_ANSWER_U15, is_no(call(round, ENTRY_U15, 0U, 0U, 0U)))) {
        return false;
    }
    const uint32_t titles = (uint32_t)call(round, ENTRY_U16, 0U, 0U, 0U);
    report_small(DOCK_FACT_VALUE_U16, titles);
    if (!judge_known(round, DOCK_FACT_ANSWER_U16, titles == 0U) || !ask_user_folder(round)) {
        return false;
    }
    (void)call(round, ENTRY_U21, number_of(computer_name), 0U, 0U);
    // The library hears of less room than there is.
    char name[NAME_SIZE * 2U] = "";
    (void)call(round, ENTRY_U22, number_of(name), NAME_SIZE, 0U);
    return judge_known(round, DOCK_FACT_ANSWER_U22,
                       strncmp(name, computer_name, sizeof computer_name) == 0);
}

static bool ask_app_manager(struct round *round) {
    const uint32_t folders = (uint32_t)call(round, ENTRY_A2, 0U, 0U, 0U);
    report_small(DOCK_FACT_VALUE_A2, folders);
    if (folders > SMALL_MAX) {
        return judge_expected(round, DOCK_FACT_ANSWER_A2, false);
    }
    dock_report_word(DOCK_FACT_ANSWER_A2, "open");
    if (folders == 0U) {
        return true;
    }
    char path[PATH_SIZE * 2U] = "";
    const uint32_t length = (uint32_t)call(round, ENTRY_A3, 0U, number_of(path), PATH_SIZE);
    const size_t written = strnlen(path, PATH_SIZE);
    const char *counted = "other";
    if (length == written) {
        counted = "text";
    } else if (length == written + 1U) {
        counted = "text-and-zero";
    }
    dock_report_word(DOCK_FACT_LENGTH_A3, counted);
    return judge_expected(round, DOCK_FACT_ANSWER_A3,
                          is_client_folder(round, written < PATH_SIZE ? path : NULL));
}

static bool ask_answers(struct round *round) {
    if (!ask_utilities(round) || !ask_user(round)) {
        return false;
    }
    return ask_app_manager(round);
}

// Releases the user, closes the pipe and ends the client.
static bool shut_down(struct round *round) {
    // Here the pipe comes first.
    (void)call(round, ENTRY_C12, round->pipe, round->user, 0U);
    if (!judge_expected(round, DOCK_FACT_ANSWER_C13,
                        is_yes(call(round, ENTRY_C13, round->pipe, 0U, 0U)))) {
        dock_report_word(DOCK_FACT_SHUTDOWN, "part");
        return false;
    }
    const bool ended = is_yes(call(round, ENTRY_C1, 0U, 0U, 0U));
    dock_report_word(DOCK_FACT_SHUTDOWN, "whole");
    return judge_expected(round, DOCK_FACT_ANSWER_C1_CLOSED, ended);
}

static bool run_step(struct round *round, const char *name, enum dock_fact time,
                     bool (*step)(struct round *round)) {
    dock_report_step(name);
    const int64_t began = dock_report_clock();
    const bool done = step(round);
    dock_report_time(time, began);
    return done;
}

static bool find_exports(struct round *round) { return dock_candidate_port.bind(&round->client); }

static bool get_client_object(struct round *round) {
    dock_report_call("X1");
    arm(round);
    if (!dock_candidate_port.open(&round->client)) {
        return false;
    }
    return take_object(round, CLIENT, round->client.object, DOCK_FACT_GUARD_X1);
}

enum dock_exit dock_second_round_run(const struct dock_host *host, struct dock_watch *watch,
                                     const struct dock_second_round *arguments) {
    struct round round = {
        .host = host,
        .watch = watch,
        .client = {.library = arguments->library},
        .build = arguments->build,
        .code = DOCK_EXIT_OK,
    };
    // The arguments hold no longer folder than DOCK_CLIENT_FOLDER_MAX.
    (void)wcsncpy(round.folder, arguments->client_folder, PATH_SIZE - 1U);
    tidy_path(round.folder);

    if (!run_step(&round, "exports", DOCK_FACT_TIME_EXPORTS, find_exports)) {
        return DOCK_EXIT_CLIENT_INTERFACE;
    }
    round.deadline = GetTickCount64() + host->limits->second_round;
    if (!run_step(&round, "object", DOCK_FACT_TIME_OBJECT, get_client_object)) {
        dock_report_word(DOCK_FACT_SHUTDOWN, "left-out");
        return DOCK_EXIT_CLIENT_INTERFACE;
    }
    round.deadline = GetTickCount64() + host->limits->second_round;
    // Only this step supports the functions of the shutdown: C11 the lower positions, and the no of
    // C1 its own. The yes of C1 after C13 is what confirms it.
    if (!run_step(&round, "session", DOCK_FACT_TIME_SESSION, open_session)) {
        dock_report_word(DOCK_FACT_SHUTDOWN, "left-out");
        return round.code;
    }
    if (run_step(&round, "interfaces", DOCK_FACT_TIME_INTERFACES, get_interfaces) &&
        run_step(&round, "events", DOCK_FACT_TIME_EVENTS, fetch_events)) {
        (void)run_step(&round, "answers", DOCK_FACT_TIME_ANSWERS, ask_answers);
    }
    (void)run_step(&round, "shutdown", DOCK_FACT_TIME_SHUTDOWN, shut_down);
    if (round.code != DOCK_EXIT_OK) {
        return round.code;
    }
    dock_report_word(DOCK_FACT_ENDED_AT, "none");
    return DOCK_EXIT_TRY_DONE;
}
