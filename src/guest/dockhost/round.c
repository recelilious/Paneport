// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "round.h"

#include <string.h>

#include "object_check.h"

// The rounds of the event loop in T4, the pause between two of them in milliseconds, and the most
// messages that one of them takes.
#define EVENT_ROUNDS 5U
#define EVENT_PAUSE 15U
#define MESSAGES_MAX 1000U

// The room for a name that the library gives, with its zero.
#define NAME_SIZE 64U

// Memory is readable or not by whole pages.
#define PAGE_BYTES 4096U

// The largest number of a value that is reported as it is.
#define SMALL_MAX 255U

// Between which numbers one looks like the version of a build of the client, a time in seconds.
#define BUILD_FIRST 1000000000U
#define BUILD_LAST 2000000000U

// The number of the universe that C11 is asked for.
#define PUBLIC_UNIVERSE 1U

static const struct {
    const char *id;
    enum dock_holder holder;
    unsigned position;
} entries[] = {
#define ENTRY_ROW(id, holder, position) {#id, DOCK_HOLDER_##holder, position},
    DOCK_ROUND_ENTRIES(ENTRY_ROW) DOCK_ACCOUNT_ENTRIES(ENTRY_ROW)};
_Static_assert(sizeof entries / sizeof entries[0] == DOCK_ENTRIES, "a row for each entry");

static const struct {
    const char *id;
    uint32_t number;
    uint32_t size;
    uint32_t other_size;
} known_events[DOCK_EVENT_UNKNOWN] = {
#define EVENT_ROW(id, number, size, other_size) {#id, number, size, other_size},
    DOCK_ROUND_EVENTS(EVENT_ROW)};

// Every function gets four arguments, the first of which is the object for a function of an object.
// On 64-bit Windows a function ignores what it does not know, and the caller sees to it that this
// is 0. Of the answer only the bytes count that the record names.
typedef uint64_t (*library_function)(uint64_t first, uint64_t second, uint64_t third,
                                     uint64_t fourth);
typedef uint64_t (*longer_function)(uint64_t first, uint64_t second, uint64_t third,
                                    uint64_t fourth, uint64_t fifth);

// Gives the next call its time: its own limit, or what is left of the time that it shares with
// others. A shutdown after an end of the round keeps the code of that end. Once the session ends,
// the watch has a limit of its own, which this does not move.
static void arm(const struct dock_round *round) {
    DWORD limit = round->host->limits->try_round;
    if (round->shares_time) {
        const ULONGLONG now = GetTickCount64();
        const ULONGLONG left = round->deadline > now ? round->deadline - now : 0U;
        if (left < limit) {
            limit = (DWORD)left;
        }
    }
    dock_watch_arm(round->watch, limit,
                   round->code == DOCK_EXIT_OK ? DOCK_EXIT_TRY_TIMEOUT : round->code);
}

// Gives the calls that follow one time together, until shares_time is cleared. A late one gets only
// what is left, and then the watch ends the process, so this is for calls before anybody can be
// signed in.
static void share_time(struct dock_round *round) {
    round->deadline = GetTickCount64() + round->host->limits->second_round;
    round->shares_time = true;
}

bool dock_round_pause(struct dock_round *round, DWORD milliseconds) {
    if (round->ending) {
        // The watch's own pause would come back at once now, and a loop would run without one.
        Sleep(milliseconds);
        return true;
    }
    if (dock_watch_pause(round->watch, milliseconds)) {
        round->ending = true;
        dock_report_word(DOCK_FACT_ENDED_AT, "session-end");
    }
    return round->ending;
}

bool dock_round_ends(struct dock_round *round) { return dock_round_pause(round, 0U); }

uint64_t dock_round_number_of(const void *address) { return (uint64_t)(uintptr_t)address; }

// Reports that a function is called now. slot is its place in round->called.
static void report_call(struct dock_round *round, size_t slot, const char *id) {
    if (!round->calls_once || !round->called[slot]) {
        dock_report_call(id);
    }
    round->called[slot] = true;
}

// Gets ready for the call of an entry, and returns the address of its function.
static uintptr_t prepare_call(struct dock_round *round, enum dock_entry entry) {
    if ((size_t)entry >= round->entries || round->interfaces[entries[entry].holder].table == NULL) {
        // Only a fault of this program gets here. A wrong call could cost the account something.
        dock_watch_finish(round->watch, DOCK_EXIT_INTERNAL);
    }
    report_call(round, (size_t)entry, entries[entry].id);
    arm(round);
    return round->interfaces[entries[entry].holder].table[entries[entry].position];
}

uint64_t dock_round_call(struct dock_round *round, enum dock_entry entry, uint64_t first,
                         uint64_t second, uint64_t third) {
    const uintptr_t address = prepare_call(round, entry);
    const uint64_t object = dock_round_number_of(round->interfaces[entries[entry].holder].object);
    // NOLINTNEXTLINE(performance-no-int-to-ptr)
    return ((library_function)address)(object, first, second, third);
}

uint64_t dock_round_call_with_four(struct dock_round *round, enum dock_entry entry, uint64_t first,
                                   uint64_t second, uint64_t third, uint64_t fourth) {
    const uintptr_t address = prepare_call(round, entry);
    const uint64_t object = dock_round_number_of(round->interfaces[entries[entry].holder].object);
    // NOLINTNEXTLINE(performance-no-int-to-ptr)
    return ((longer_function)address)(object, first, second, third, fourth);
}

// Calls X2 or X3.
static uint64_t call_export(const struct dock_round *round, enum dock_candidate_export function,
                            uint64_t first, uint64_t second) {
    arm(round);
    return ((library_function)(void (*)(void))round->client.functions[function])(first, second, 0U,
                                                                                 0U);
}

bool dock_round_is_yes(uint64_t answer) { return (answer & 0xFFU) != 0U; }

bool dock_round_is_no(uint64_t answer) { return (answer & 0xFFU) == 0U; }

void dock_round_end_at(struct dock_round *round, const char *entry, enum dock_exit code) {
    // An answer can be wrong because the session ends, and then that is what ended the round.
    if (round->code != DOCK_EXIT_OK || dock_round_ends(round)) {
        return;
    }
    dock_report_word(DOCK_FACT_ENDED_AT, entry);
    round->code = code;
}

// The same for an entry whose fact is reported.
static void end_at_fact(struct dock_round *round, enum dock_fact fact, enum dock_exit code) {
    static const char answer[] = "answer-";
    const char *name = dock_report_name(fact);
    if (strncmp(name, answer, sizeof answer - 1U) == 0) {
        name += sizeof answer - 1U;
    }
    dock_round_end_at(round, name, code);
}

bool dock_round_judge_known(struct dock_round *round, enum dock_fact fact, bool right) {
    dock_report_word(fact, right ? "passed" : "refuted");
    if (!right) {
        end_at_fact(round, fact, DOCK_EXIT_TRY_ANSWER);
    }
    return right;
}

bool dock_round_judge_expected(struct dock_round *round, enum dock_fact fact, bool right) {
    dock_report_word(fact, right ? "expected" : "unexpected");
    if (!right) {
        end_at_fact(round, fact, DOCK_EXIT_TRY_ANSWER);
    }
    return right;
}

void dock_round_report_small(enum dock_fact fact, uint32_t value) {
    if (value <= SMALL_MAX) {
        dock_report_number(fact, value);
    } else {
        dock_report_word(fact, "other");
    }
}

// How many entries of an interface's table the guard has to pass: up to the highest position that
// the round uses.
static size_t entries_of(const struct dock_round *round, enum dock_holder holder) {
    size_t count = 0U;
    for (size_t index = 0; index < round->entries; index++) {
        if (entries[index].holder == holder && entries[index].position >= count) {
            count = entries[index].position + 1U;
        }
    }
    return count;
}

// Takes an object for an interface when the guard passes it.
static bool take_object(struct dock_round *round, enum dock_holder holder, void *object,
                        enum dock_fact fact) {
    const struct dock_object_check check =
        dock_object_check(round->client.library, object, entries_of(round, holder));
    dock_report_object(fact, &check);
    if (check.table == NULL) {
        end_at_fact(round, fact, DOCK_EXIT_CLIENT_INTERFACE);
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
static bool read_path(const char *text, wchar_t path[DOCK_ROUND_PATH_SIZE]) {
    if (MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, text, -1, path,
                            (int)DOCK_ROUND_PATH_SIZE) <= 0) {
        return false;
    }
    tidy_path(path);
    return true;
}

// Whether the text is the client's folder. NULL stands for a text that could not be read.
static bool is_client_folder(const struct dock_round *round, const char *text) {
    wchar_t path[DOCK_ROUND_PATH_SIZE];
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
static bool is_below_client_folder(const struct dock_round *round, const char *text) {
    wchar_t path[DOCK_ROUND_PATH_SIZE];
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

static bool open_session(void *context) {
    struct dock_round *round = context;
    // More room than the record names, in case the library writes more.
    uint32_t pipe[4] = {0U};
    round->user =
        (uint32_t)dock_round_call(round, DOCK_ENTRY_C2, dock_round_number_of(pipe), 0U, 0U);
    round->pipe = pipe[0];
    bool given = round->user != 0U;
    if (round->pipe == 0U) {
        given = false;
    }
    if (!dock_round_judge_known(round, DOCK_FACT_ANSWER_C2, given)) {
        return false;
    }
    // Here the pipe comes first.
    if (!dock_round_judge_expected(round, DOCK_FACT_ANSWER_C10,
                                   dock_round_is_yes(dock_round_call(
                                       round, DOCK_ENTRY_C10, round->pipe, round->user, 0U)))) {
        return false;
    }
    if (!dock_round_judge_known(round, DOCK_FACT_ANSWER_C11,
                                names_public_universe(dock_round_call(round, DOCK_ENTRY_C11,
                                                                      PUBLIC_UNIVERSE, 0U, 0U)))) {
        return false;
    }
    return dock_round_judge_expected(
        round, DOCK_FACT_ANSWER_C1_OPEN,
        dock_round_is_no(dock_round_call(round, DOCK_ENTRY_C1, 0U, 0U, 0U)));
}

static bool get_interfaces(void *context) {
    struct dock_round *round = context;
    static const struct {
        enum dock_entry entry;
        enum dock_holder holder;
        enum dock_fact answer;
        enum dock_fact guard;
        bool takes_user;
    } rows[] = {
        {DOCK_ENTRY_C3, DOCK_HOLDER_USER, DOCK_FACT_ANSWER_C3, DOCK_FACT_GUARD_C3, true},
        {DOCK_ENTRY_C4, DOCK_HOLDER_UTILITIES, DOCK_FACT_ANSWER_C4, DOCK_FACT_GUARD_C4, false},
        {DOCK_ENTRY_C5, DOCK_HOLDER_APP_INFO, DOCK_FACT_ANSWER_C5, DOCK_FACT_GUARD_C5, true},
        {DOCK_ENTRY_C6, DOCK_HOLDER_CLOUD, DOCK_FACT_ANSWER_C6, DOCK_FACT_GUARD_C6, true},
        {DOCK_ENTRY_C7, DOCK_HOLDER_APP_MANAGER, DOCK_FACT_ANSWER_C7, DOCK_FACT_GUARD_C7, true},
    };
    for (size_t index = 0; index < sizeof rows / sizeof rows[0]; index++) {
        const uint64_t object =
            rows[index].takes_user
                ? dock_round_call(round, rows[index].entry, round->user, round->pipe, 0U)
                : dock_round_call(round, rows[index].entry, round->pipe, 0U, 0U);
        // NOLINTNEXTLINE(performance-no-int-to-ptr)
        void *address = (void *)(uintptr_t)object;
        if (!dock_round_judge_known(round, rows[index].answer, address != NULL) ||
            !take_object(round, rows[index].holder, address, rows[index].guard)) {
            return false;
        }
    }
    return true;
}

#define ROOM_BYTE 0xC5U

// B1 with room behind it that has to stay as it is.
struct message {
    struct dock_block block;
    unsigned char room[40];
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

bool dock_round_is_readable(const struct dock_block *block) {
    if (block->size == 0U) {
        return true;
    }
    return dock_memory_is_readable((uintptr_t)block->data, block->size);
}

static enum dock_event event_of(const struct dock_block *block) {
    size_t event = 0U;
    while (event < DOCK_EVENT_UNKNOWN && known_events[event].number != block->event) {
        event++;
    }
    return (enum dock_event)event;
}

bool dock_round_has_size(const struct dock_block *block, enum dock_event event) {
    if (event == DOCK_EVENT_UNKNOWN || block->size == known_events[event].size) {
        return true;
    }
    return block->size == known_events[event].other_size;
}

const char *dock_round_event_id(enum dock_event event) { return known_events[event].id; }

enum dock_fetch dock_round_fetch(struct dock_round *round, bool to_the_end, dock_round_take take,
                                 void *context) {
    for (unsigned count = 0U;; count++) {
        if (count == MESSAGES_MAX && !to_the_end) {
            return DOCK_FETCH_TOO_MANY;
        }
        struct message message = {.block = {.user = 0U}};
        memset(message.room, ROOM_BYTE, sizeof message.room);
        if (count == 0U) {
            report_call(round, DOCK_ENTRIES + DOCK_CANDIDATE_X2, "X2");
        }
        const bool given = dock_round_is_yes(call_export(round, DOCK_CANDIDATE_X2, round->pipe,
                                                         dock_round_number_of(&message.block)));
        if (!is_room_left(&message)) {
            return DOCK_FETCH_OVERRUN;
        }
        if (!given) {
            return DOCK_FETCH_DONE;
        }
        if (count == MESSAGES_MAX) {
            return DOCK_FETCH_TOO_MANY;
        }
        if (!take(context, &message.block, event_of(&message.block))) {
            return DOCK_FETCH_STOPPED;
        }
        if (count == 0U) {
            report_call(round, DOCK_ENTRIES + DOCK_CANDIDATE_X3, "X3");
        }
        (void)call_export(round, DOCK_CANDIDATE_X3, round->pipe, 0U);
    }
}

// What T4 counts of the messages.
struct events {
    struct dock_round *round;
    uint32_t all;
    uint32_t known;
    uint32_t own_user;
    // E1, E2 and E3, the first ones of the table.
    uint32_t connection[3];
};

// Counts a message and compares its size with the record's. The data is only asked for being
// readable, and never read. False when it ends the round.
static bool count_message(void *context, const struct dock_block *block, enum dock_event event) {
    struct events *events = context;
    events->all++;
    if (block->user == events->round->user) {
        events->own_user++;
    }
    if (!dock_round_is_readable(block)) {
        return dock_round_judge_known(events->round, DOCK_FACT_ANSWER_B1, false);
    }
    if (event == DOCK_EVENT_UNKNOWN) {
        return true;
    }
    events->known++;
    if ((size_t)event < sizeof events->connection / sizeof events->connection[0]) {
        events->connection[event]++;
    }
    if (!dock_round_has_size(block, event)) {
        dock_report_word(DOCK_FACT_ANSWER_B1, "passed");
        dock_report_id(DOCK_FACT_SIZE_EVENT, dock_round_event_id(event));
        return dock_round_judge_known(events->round, DOCK_FACT_ANSWER_SIZES, false);
    }
    return true;
}

// Fetches every message that there is. False when something ends the round.
static bool count_messages(struct dock_round *round, struct events *events) {
    switch (dock_round_fetch(round, true, count_message, events)) {
    case DOCK_FETCH_DONE:
        return true;
    case DOCK_FETCH_TOO_MANY:
        return dock_round_judge_expected(round, DOCK_FACT_ANSWER_X2, false);
    case DOCK_FETCH_OVERRUN:
        return dock_round_judge_known(round, DOCK_FACT_ANSWER_B1, false);
    case DOCK_FETCH_STOPPED:
    default:
        return false;
    }
}

static bool fetch_events(void *context) {
    struct dock_round *round = context;
    struct events events = {.round = round};
    bool done = true;
    for (unsigned turn = 0U; done && turn < EVENT_ROUNDS; turn++) {
        if (turn > 0U) {
            Sleep(EVENT_PAUSE);
        }
        (void)dock_round_call(round, DOCK_ENTRY_C9, 0U, 0U, 0U);
        done = count_messages(round, &events);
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
    (void)dock_round_judge_expected(round, DOCK_FACT_ANSWER_X2, true);
    dock_report_word(DOCK_FACT_ANSWER_B1, events.all > 0U ? "passed" : "open");
    dock_report_word(DOCK_FACT_ANSWER_SIZES, events.known > 0U ? "passed" : "open");
    dock_report_word(DOCK_FACT_SIZE_EVENT, "none");
    return true;
}

static bool ask_utilities(struct dock_round *round) {
    char text[DOCK_ROUND_PATH_SIZE];
    const bool readable =
        read_text(dock_round_call(round, DOCK_ENTRY_H4, 0U, 0U, 0U), text, sizeof text);
    if (!dock_round_judge_known(round, DOCK_FACT_ANSWER_H4,
                                is_client_folder(round, readable ? text : NULL))) {
        return false;
    }
    const uint64_t build = dock_round_call(round, DOCK_ENTRY_H5, 0U, 0U, 0U);
    // Only the number that the app gave is written out, because any other may be anything, such as
    // a part of an address. One from the seconds of 2001 to 2033 looks like the version of a build.
    if (build == round->build && build <= UINT32_MAX) {
        dock_report_number(DOCK_FACT_VALUE_H5, build);
    } else if (build >= BUILD_FIRST && build <= BUILD_LAST) {
        dock_report_word(DOCK_FACT_VALUE_H5, "other-build");
    } else {
        dock_report_word(DOCK_FACT_VALUE_H5, "other");
    }
    return dock_round_judge_expected(round, DOCK_FACT_ANSWER_H5, build == round->build);
}

static bool ask_user_folder(struct dock_round *round) {
    char text[DOCK_ROUND_PATH_SIZE];
    if (!read_text(dock_round_call(round, DOCK_ENTRY_U20, 0U, 0U, 0U), text, sizeof text)) {
        return dock_round_judge_expected(round, DOCK_FACT_ANSWER_U20, false);
    }
    if (text[0] == '\0') {
        dock_report_word(DOCK_FACT_ANSWER_U20, "open");
        return true;
    }
    return dock_round_judge_expected(round, DOCK_FACT_ANSWER_U20,
                                     is_below_client_folder(round, text));
}

static bool ask_user(struct dock_round *round) {
    if (!dock_round_judge_known(
            round, DOCK_FACT_ANSWER_U3,
            dock_round_is_no(dock_round_call(round, DOCK_ENTRY_U3, 0U, 0U, 0U)))) {
        return false;
    }
    const uint32_t state = (uint32_t)dock_round_call(round, DOCK_ENTRY_U4, 0U, 0U, 0U);
    dock_round_report_small(DOCK_FACT_VALUE_U4, state);
    if (state == 2U) {
        // Connected. The client may connect by itself without anybody signing in, which U3 has just
        // denied. This is the one unexpected answer that does not end the round.
        dock_report_word(DOCK_FACT_ANSWER_U4, "unexpected");
    } else if (!dock_round_judge_known(round, DOCK_FACT_ANSWER_U4, state <= 1U)) {
        return false;
    }
    dock_report_word(DOCK_FACT_VALUE_U5,
                     dock_round_is_yes(dock_round_call(round, DOCK_ENTRY_U5, 0U, 0U, 0U)) ? "yes"
                                                                                          : "no");
    if (!dock_round_judge_known(
            round, DOCK_FACT_ANSWER_U15,
            dock_round_is_no(dock_round_call(round, DOCK_ENTRY_U15, 0U, 0U, 0U)))) {
        return false;
    }
    const uint32_t titles = (uint32_t)dock_round_call(round, DOCK_ENTRY_U16, 0U, 0U, 0U);
    dock_round_report_small(DOCK_FACT_VALUE_U16, titles);
    if (!dock_round_judge_known(round, DOCK_FACT_ANSWER_U16, titles == 0U) ||
        !ask_user_folder(round)) {
        return false;
    }
    (void)dock_round_call(round, DOCK_ENTRY_U21, dock_round_number_of(round->computer_name), 0U,
                          0U);
    // The library hears of less room than there is.
    char name[NAME_SIZE * 2U] = "";
    (void)dock_round_call(round, DOCK_ENTRY_U22, dock_round_number_of(name), NAME_SIZE, 0U);
    return dock_round_judge_known(round, DOCK_FACT_ANSWER_U22,
                                  strncmp(name, round->computer_name, NAME_SIZE) == 0);
}

static bool ask_app_manager(struct dock_round *round) {
    const uint32_t folders = (uint32_t)dock_round_call(round, DOCK_ENTRY_A2, 0U, 0U, 0U);
    dock_round_report_small(DOCK_FACT_VALUE_A2, folders);
    if (folders > SMALL_MAX) {
        return dock_round_judge_expected(round, DOCK_FACT_ANSWER_A2, false);
    }
    dock_report_word(DOCK_FACT_ANSWER_A2, "open");
    if (folders == 0U) {
        return true;
    }
    char path[DOCK_ROUND_PATH_SIZE * 2U] = "";
    const uint32_t length = (uint32_t)dock_round_call(
        round, DOCK_ENTRY_A3, 0U, dock_round_number_of(path), DOCK_ROUND_PATH_SIZE);
    const size_t written = strnlen(path, DOCK_ROUND_PATH_SIZE);
    const char *counted = "other";
    if (length == written) {
        counted = "text";
    } else if (length == written + 1U) {
        counted = "text-and-zero";
    }
    dock_report_word(DOCK_FACT_LENGTH_A3, counted);
    round->has_folder = dock_round_judge_expected(
        round, DOCK_FACT_ANSWER_A3,
        is_client_folder(round, written < DOCK_ROUND_PATH_SIZE ? path : NULL));
    return round->has_folder;
}

static bool ask_answers(void *context) {
    struct dock_round *round = context;
    if (!ask_utilities(round) || !ask_user(round)) {
        return false;
    }
    return ask_app_manager(round);
}

static bool find_exports(void *context) {
    struct dock_round *round = context;
    return dock_candidate_port.bind(&round->client);
}

static bool get_client_object(void *context) {
    struct dock_round *round = context;
    dock_report_call("X1");
    arm(round);
    if (!dock_candidate_port.open(&round->client)) {
        return false;
    }
    return take_object(round, DOCK_HOLDER_CLIENT, round->client.object, DOCK_FACT_GUARD_X1);
}

static bool release(void *context) {
    struct dock_round *round = context;
    // Here the pipe comes first.
    (void)dock_round_call(round, DOCK_ENTRY_C12, round->pipe, round->user, 0U);
    const bool closed =
        dock_round_is_yes(dock_round_call(round, DOCK_ENTRY_C13, round->pipe, 0U, 0U));
    if (!dock_round_judge_expected(round, DOCK_FACT_ANSWER_C13, closed)) {
        dock_report_word(DOCK_FACT_SHUTDOWN, "part");
        return false;
    }
    const bool ended = dock_round_is_yes(dock_round_call(round, DOCK_ENTRY_C1, 0U, 0U, 0U));
    dock_report_word(DOCK_FACT_SHUTDOWN, "whole");
    return dock_round_judge_expected(round, DOCK_FACT_ANSWER_C1_CLOSED, ended);
}

bool dock_round_step(struct dock_round *round, const char *name, enum dock_fact time,
                     dock_round_step_function step, void *context) {
    memset(round->called, 0, sizeof round->called);
    dock_report_step(name);
    const int64_t began = dock_report_clock();
    const bool done = step(context);
    dock_report_time(time, began);
    return done;
}

void dock_round_start(struct dock_round *round, const struct dock_host *host,
                      struct dock_watch *watch, const struct dock_round_setup *setup) {
    *round = (struct dock_round){
        .host = host,
        .watch = watch,
        .client = {.library = setup->library},
        .build = setup->build,
        .computer_name = setup->computer_name,
        .entries = setup->entries,
        .code = DOCK_EXIT_OK,
    };
    // The arguments hold no longer folder than DOCK_CLIENT_FOLDER_MAX.
    (void)wcsncpy(round->folder, setup->client_folder, DOCK_ROUND_PATH_SIZE - 1U);
    tidy_path(round->folder);
}

// The end of a round whose library lacks something, unless the session ended first. The guard's
// verdict and its place are reported already when it was the guard.
static bool lacks_interface(struct dock_round *round) {
    if (round->code == DOCK_EXIT_OK && !dock_round_ends(round)) {
        round->code = DOCK_EXIT_CLIENT_INTERFACE;
    }
    return false;
}

bool dock_round_ask_known(struct dock_round *round) {
    static const struct {
        const char *name;
        enum dock_fact time;
        dock_round_step_function step;
    } steps[] = {
        {"interfaces", DOCK_FACT_TIME_INTERFACES, get_interfaces},
        {"events", DOCK_FACT_TIME_EVENTS, fetch_events},
        {"answers", DOCK_FACT_TIME_ANSWERS, ask_answers},
    };
    if (dock_round_ends(round)) {
        return false;
    }
    if (!dock_round_step(round, "exports", DOCK_FACT_TIME_EXPORTS, find_exports, round)) {
        return lacks_interface(round);
    }
    share_time(round);
    if (dock_round_ends(round) ||
        !dock_round_step(round, "object", DOCK_FACT_TIME_OBJECT, get_client_object, round)) {
        dock_report_word(DOCK_FACT_SHUTDOWN, "left-out");
        return lacks_interface(round);
    }
    share_time(round);
    // Only this step supports the functions of the shutdown: C11 the lower positions, and the no of
    // C1 its own. The yes of C1 after C13 is what confirms it.
    if (dock_round_ends(round) ||
        !dock_round_step(round, "session", DOCK_FACT_TIME_SESSION, open_session, round)) {
        dock_report_word(DOCK_FACT_SHUTDOWN, "left-out");
        return false;
    }
    round->has_session = true;
    for (size_t index = 0; index < sizeof steps / sizeof steps[0]; index++) {
        if (dock_round_ends(round) || !dock_round_step(round, steps[index].name, steps[index].time,
                                                       steps[index].step, round)) {
            return false;
        }
    }
    return true;
}

void dock_round_shut_down(struct dock_round *round) {
    if (round->has_session) {
        (void)dock_round_step(round, "shutdown", DOCK_FACT_TIME_SHUTDOWN, release, round);
    }
}

enum dock_exit dock_round_result(const struct dock_round *round) {
    if (round->code != DOCK_EXIT_OK || round->ending) {
        return round->code;
    }
    dock_report_word(DOCK_FACT_ENDED_AT, "none");
    return DOCK_EXIT_TRY_DONE;
}
