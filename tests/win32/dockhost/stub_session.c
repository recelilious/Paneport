// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The stub client's session without an account (stub_session.h). Each object holds the address of a
// table of functions of our own. Where a function lies in its table is what a caller of the
// interface record (docs/design/dock-interfaces.md) expects, and the functions have the record's
// IDs for names. Each says that it was called, on what, and with which zeros, and never prints a
// path. The scenario <id>_blocks lets the function of that ID block, <id>_faults lets it crash, and
// <id>_none lets one that gives an object give none.
//
// An answer of one byte comes with noise in the other bytes of its register, and one of 32 bits
// with noise in the upper half, as Windows allows.

#include "stub_session.h"

#include <stdlib.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "stub_scenario.h"
#include "test_output.h"

#define USER_NUMBER 7U
#define PIPE_NUMBER 5U
#define BUILD_NUMBER 1700000001U

#define NOISE_BYTE 0xA5A5A5A5A5A5A500U
#define NOISE_HALF 0xA5A5A5A500000000U

// The longest text of a path or of the computer's name, with its zero.
#define TEXT_SIZE 2048U

#define TABLE_ENTRIES 200U

struct object {
    // Points at entries, or at a copy of them.
    const uintptr_t *table;
    uintptr_t entries[TABLE_ENTRIES];
};

static struct object user;
static struct object utilities;
static struct object app_manager;
static struct object app_info;
static struct object cloud;
static const void *client;
static bool is_open;

static void say(const char *text) {
    struct pp_test_run run = {"stub", 0U, false};
    pp_test_line(&run, "stub: %s", text);
}

static bool plays(const char *name) {
    const struct pp_stub_scenario scenario = pp_stub_scenario_read();
    return pp_stub_scenario_is(&scenario, name);
}

// Whether the scenario is this one of the function with this ID.
static bool plays_of(const char *id, const char *what) {
    const struct pp_stub_scenario scenario = pp_stub_scenario_read();
    const size_t length = strlen(id);
    if (strncmp(scenario.name, id, length) != 0) {
        return false;
    }
    return strcmp(scenario.name + length, what) == 0;
}

static uint64_t yes_or_no(bool yes) { return NOISE_BYTE + (yes ? 1U : 0U); }

static uint64_t no_if(bool no) {
    if (no) {
        return yes_or_no(false);
    }
    return yes_or_no(true);
}

static uint64_t half(uint32_t number) { return NOISE_HALF | number; }

static uint64_t number_of(const void *address) { return (uint64_t)(uintptr_t)address; }

// What every function does first. rest is what has to be 0 in the call.
static void enter(const char *id, bool on_object, uint64_t rest) {
    struct pp_test_run run = {"stub", 0U, false};
    pp_test_line(&run, "stub: %s, on the object: %s, with zeros: %s", id,
                 pp_test_verdict(on_object), pp_test_verdict(rest == 0U));
    if (plays_of(id, "_blocks") || plays_of(id, "_blocks_total")) {
        for (;;) {
            Sleep(INFINITE);
        }
    }
    if (plays_of(id, "_faults")) {
        RaiseException(EXCEPTION_ACCESS_VIOLATION, 0U, 0U, NULL);
    }
}

// The two numbers of the session. A function that takes the pipe alone hands on the user's own.
static void check_numbers(uint64_t pipe, uint64_t user_number) {
    bool right = pipe == PIPE_NUMBER;
    if (user_number != USER_NUMBER) {
        right = false;
    }
    struct pp_test_run run = {"stub", 0U, false};
    pp_test_line(&run, "stub: its numbers are those of the session: %s", pp_test_verdict(right));
}

static uint64_t stray_entry(void) {
    say("an entry that no step names is called");
    return 0U;
}

static void *no_access(void) {
    return VirtualAlloc(NULL, 1U, MEM_COMMIT | MEM_RESERVE, PAGE_NOACCESS);
}

// The folder of this library with a text behind it, in UTF-8.
static const char *own_folder(const char *rest) {
    static char folder[TEXT_SIZE];
    wchar_t path[MAX_PATH];
    const DWORD length = GetModuleFileNameW(GetModuleHandleW(L"steamclient64.dll"), path, MAX_PATH);
    if (length == 0U || length >= MAX_PATH) {
        return "";
    }
    wchar_t *end = wcsrchr(path, L'\\');
    if (end != NULL) {
        *end = L'\0';
    }
    const int written = WideCharToMultiByte(CP_UTF8, 0U, path, -1, folder,
                                            (int)(sizeof folder - strlen(rest)), NULL, NULL);
    if (written <= 0) {
        return "";
    }
    memcpy(folder + written - 1, rest, strlen(rest) + 1U);
    return folder;
}

// The same folder in another spelling: with "/", with other cases of its letters, and with a
// separator at its end.
static const char *own_folder_spelled(void) {
    static char folder[TEXT_SIZE];
    const char *own = own_folder("\\");
    size_t index = 0U;
    for (; own[index] != '\0'; index++) {
        const char letter = own[index];
        folder[index] = letter;
        if (letter == '\\') {
            folder[index] = '/';
        } else if (letter >= 'a' && letter <= 'z') {
            folder[index] = (char)(letter - 'a' + 'A');
        }
    }
    folder[index] = '\0';
    return folder;
}

// A text without an end.
static const char *endless(void) {
    static char text[TEXT_SIZE * 2U];
    memset(text, 'a', sizeof text);
    return text;
}

// The client object.
static uint64_t c2(const void *self, uint32_t *pipe, uint64_t second, uint64_t third) {
    enter("c2", self == client, second | third);
    is_open = true;
    *pipe = plays("c2_no_pipe") ? 0U : PIPE_NUMBER;
    return half(plays("c2_no_user") ? 0U : USER_NUMBER);
}

static uint64_t c10(const void *self, uint64_t pipe, uint64_t user_number, uint64_t third) {
    enter("c10", self == client, third);
    check_numbers(pipe, user_number);
    return no_if(plays("c10_no"));
}

static uint64_t c11(const void *self, uint64_t universe, uint64_t second, uint64_t third) {
    enter("c11", self == client, (universe ^ 1U) | second | third);
    if (plays("c11_none")) {
        return 0U;
    }
    if (plays("c11_unreadable")) {
        return number_of(no_access());
    }
    if (plays("c11_long")) {
        return number_of("public, and then more than sixty-three letters, which is no short text");
    }
    if (plays("c11_other")) {
        return number_of("the pub licensed for the stub");
    }
    if (plays("c11_unprintable")) {
        return number_of("public\n");
    }
    return number_of("The stub's pubPublic universe");
}

// Gives an object of a session, or none.
static uint64_t give(const char *id, const struct object *object) {
    return plays_of(id, "_none") ? 0U : number_of(object);
}

static uint64_t c3(const void *self, uint64_t user_number, uint64_t pipe, uint64_t third) {
    enter("c3", self == client, third);
    check_numbers(pipe, user_number);
    return give("c3", &user);
}

static uint64_t c4(const void *self, uint64_t pipe, uint64_t second, uint64_t third) {
    enter("c4", self == client, second | third);
    check_numbers(pipe, USER_NUMBER);
    return give("c4", &utilities);
}

static uint64_t c5(const void *self, uint64_t user_number, uint64_t pipe, uint64_t third) {
    enter("c5", self == client, third);
    check_numbers(pipe, user_number);
    return plays("c5_object") ? number_of(no_access()) : give("c5", &app_info);
}

static uint64_t c6(const void *self, uint64_t user_number, uint64_t pipe, uint64_t third) {
    enter("c6", self == client, third);
    check_numbers(pipe, user_number);
    return give("c6", &cloud);
}

static uint64_t c7(const void *self, uint64_t user_number, uint64_t pipe, uint64_t third) {
    enter("c7", self == client, third);
    check_numbers(pipe, user_number);
    return give("c7", &app_manager);
}

// The messages. Each belongs to a round of c9, counted from 1.
struct planned {
    unsigned turn;
    uint32_t number;
    uint32_t size;
    bool own_user;
};

#define UNKNOWN_EVENT 777777U
#define PLANNED_MAX 8U

static unsigned turn;
static unsigned given;
static unsigned given_back;
static bool is_message_out;

static const struct planned *plan(void) {
    static const struct planned whole[PLANNED_MAX] = {
        {1U, 101U, 0U, false},      {1U, UNKNOWN_EVENT, 40U, true}, {2U, 102U, 8U, true},
        {2U, 103U, 4U, true},       {4U, 1270027U, 528U, true},     {4U, 1080003U, 84U, false},
        {4U, 1270027U, 524U, true},
    };
    static const struct planned unknown[PLANNED_MAX] = {{3U, UNKNOWN_EVENT, 0U, true}};
    static const struct planned negative[PLANNED_MAX] = {{1U, UNKNOWN_EVENT, 0xFFFFFFFFU, true}};
    static const struct planned second_size[PLANNED_MAX] = {
        {1U, 101U, 0U, true},
        {2U, 102U, 5U, true},
    };
    static const struct planned last_size[PLANNED_MAX] = {{5U, 1080003U, 85U, true}};
    static const struct planned none[PLANNED_MAX] = {{0U, 0U, 0U, false}};
    if (plays("events_none")) {
        return none;
    }
    if (plays("events_unknown") || plays("b1_unreadable")) {
        return unknown;
    }
    if (plays("b1_negative")) {
        return negative;
    }
    if (plays("sizes_e2")) {
        return second_size;
    }
    return plays("sizes_e14") ? last_size : whole;
}

static uint64_t c9(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    enter("c9", self == client, first | second | third);
    turn++;
    return NOISE_BYTE;
}

struct message {
    uint32_t user;
    uint32_t number;
    uint64_t data;
    uint32_t size;
};

uint64_t pp_stub_session_message(uint64_t pipe, void *block, uint64_t third, uint64_t fourth) {
    static const unsigned char data[600] = {1U};
    static unsigned next;
    if (pipe != PIPE_NUMBER || (third | fourth) != 0U) {
        say("a message is asked for with a wrong argument");
    }
    if (is_message_out) {
        say("a message is asked for before the last one was given back");
    }
    if (plays("x2_blocks") || plays("x2_faults")) {
        enter("x2", true, 0U);
    }
    if (plays("b1_overrun")) {
        // Four bytes more than the block has, with no message.
        memset(block, 1, 28U);
        return yes_or_no(false);
    }
    const struct planned *planned = plan();
    struct message message = {USER_NUMBER, UNKNOWN_EVENT, number_of(data), 4U};
    if (!plays("x2_endless")) {
        if (next >= PLANNED_MAX || planned[next].turn == 0U || planned[next].turn > turn) {
            return yes_or_no(false);
        }
        message.user = planned[next].own_user ? USER_NUMBER : 0U;
        message.number = planned[next].number;
        message.size = planned[next].size;
        next++;
    }
    if (message.size == 0U) {
        // No data, so the address is none.
        message.data = 0U;
    }
    if (plays("b1_unreadable")) {
        message.data = number_of(no_access());
        message.size = 4U;
    }
    memcpy(block, &message, sizeof message);
    is_message_out = true;
    given++;
    return yes_or_no(true);
}

void pp_stub_session_message_done(uint64_t pipe, uint64_t second, uint64_t third, uint64_t fourth) {
    if (pipe != PIPE_NUMBER || (second | third | fourth) != 0U || !is_message_out) {
        say("a message is given back with a wrong argument, or there was none");
    }
    if (plays("x3_blocks")) {
        enter("x3", true, 0U);
    }
    is_message_out = false;
    given_back++;
}

static uint64_t c12(const void *self, uint64_t pipe, uint64_t user_number, uint64_t third) {
    enter("c12", self == client, third);
    check_numbers(pipe, user_number);
    struct pp_test_run run = {"stub", 0U, false};
    pp_test_line(&run, "stub: messages given %u, given back %u", given, given_back);
    return NOISE_BYTE;
}

static uint64_t c13(const void *self, uint64_t pipe, uint64_t second, uint64_t third) {
    enter("c13", self == client, second | third);
    check_numbers(pipe, USER_NUMBER);
    if (plays("u3_yes_c13_blocks")) {
        Sleep(INFINITE);
    }
    if (plays("c13_no") || plays("u3_yes_c13_no")) {
        return yes_or_no(false);
    }
    is_open = false;
    return yes_or_no(true);
}

// The utilities.
static uint64_t h4(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    enter("h4", self == &utilities, first | second | third);
    if (plays("h4_none")) {
        return 0U;
    }
    if (plays("h4_unended")) {
        return number_of(endless());
    }
    if (plays("h4_other")) {
        return number_of(own_folder("2"));
    }
    if (plays("h4_no_utf8")) {
        return number_of(own_folder("\xFF"));
    }
    return number_of(plays("h4_spelled") ? own_folder_spelled() : own_folder(""));
}

// Memory whose address fits into 32 bits and is below every number of a build.
static uint64_t low_address(void) {
    for (uintptr_t place = 0x10000000U; place < 0x3B000000U; place += 0x1000000U) {
        // NOLINTNEXTLINE(performance-no-int-to-ptr)
        void *wanted = (void *)place;
        const void *memory = VirtualAlloc(wanted, 1U, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (memory != NULL) {
            return number_of(memory);
        }
    }
    say("there is no memory at a low address");
    return 1U;
}

static uint64_t h5(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    enter("h5", self == &utilities, first | second | third);
    if (plays("h5_other")) {
        return 12U;
    }
    if (plays("h5_other_build")) {
        return BUILD_NUMBER + 1U;
    }
    if (plays("h5_wide")) {
        // The right number in its lower half.
        return (1ULL << 40U) + BUILD_NUMBER;
    }
    return plays("h5_address") ? low_address() : BUILD_NUMBER;
}

// The user.
static uint64_t u3(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    enter("u3", self == &user, first | second | third);
    if (plays("u3_yes_c13_blocks") || plays("u3_yes_c13_no")) {
        return yes_or_no(true);
    }
    return yes_or_no(plays("u3_yes"));
}

static uint64_t u4(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    enter("u4", self == &user, first | second | third);
    if (plays("u4_connected")) {
        return half(2U);
    }
    if (plays("u4_signing_in")) {
        return half(3U);
    }
    if (plays("u4_large")) {
        return half(256U);
    }
    return half(plays("u4_off") ? 0U : 1U);
}

static uint64_t u5(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    enter("u5", self == &user, first | second | third);
    return no_if(plays("u4_off"));
}

static uint64_t u15(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    enter("u15", self == &user, first | second | third);
    return yes_or_no(plays("u15_yes"));
}

static uint64_t u16(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    enter("u16", self == &user, first | second | third);
    return half(plays("u16_one") ? 1U : 0U);
}

static uint64_t u20(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    enter("u20", self == &user, first | second | third);
    if (plays("u20_none")) {
        return 0U;
    }
    if (plays("u20_empty")) {
        return number_of("");
    }
    if (plays("u20_same")) {
        return number_of(own_folder("\\"));
    }
    if (plays("u20_beside")) {
        return number_of(own_folder("2\\data"));
    }
    if (plays("u20_above")) {
        return number_of(own_folder("\\data\\..\\..\\other"));
    }
    return number_of(own_folder("\\data\\0"));
}

static char computer[TEXT_SIZE];

static uint64_t u21(const void *self, const char *name, uint64_t second, uint64_t third) {
    enter("u21", self == &user, second | third);
    // The name is a fixed text of the caller, so it may stand in an output.
    struct pp_test_run run = {"stub", 0U, false};
    pp_test_line(&run, "stub: the computer's name: %s", name);
    memcpy(computer, name, strnlen(name, sizeof computer - 1U));
    return NOISE_BYTE;
}

static uint64_t u22(const void *self, char *buffer, uint64_t size, uint64_t third) {
    enter("u22", self == &user, third);
    if (plays("u22_other")) {
        computer[0] = 'P';
    }
    if (plays("u22_longer")) {
        computer[strlen(computer)] = '2';
    }
    if (!plays("u22_silent") && strlen(computer) < size) {
        memcpy(buffer, computer, strlen(computer) + 1U);
    }
    return NOISE_BYTE;
}

// The app manager.
static uint64_t a2(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    enter("a2", self == &app_manager, first | second | third);
    if (plays("a2_many")) {
        return half(256U);
    }
    return half(plays("a2_zero") ? 0U : 1U);
}

static uint64_t a3(const void *self, uint64_t folder, char *buffer, uint64_t size) {
    enter("a3", self == &app_manager, folder);
    if (plays("a3_unended")) {
        memset(buffer, 'a', size);
        return half((uint32_t)size);
    }
    const char *path = own_folder(plays("a3_other") ? "\\data" : "");
    const size_t length = strlen(path);
    if (length < size) {
        memcpy(buffer, path, length + 1U);
    }
    if (plays("a3_length_other")) {
        return half(0U);
    }
    return half((uint32_t)(length + (plays("a3_zero_counted") ? 1U : 0U)));
}

// Makes an object whose table holds nothing but the function for strays. Behind the last entry that
// a caller needs lies an address outside this library, which is nobody's concern.
static void make(struct object *object, unsigned last) {
    for (size_t entry = 0; entry < TABLE_ENTRIES; entry++) {
        object->entries[entry] = (uintptr_t)stray_entry;
    }
    object->entries[last + 1U] = (uintptr_t)GetTickCount64;
    object->table = object->entries;
}

// The scenarios <id>_table, where the table lies on the heap, and <id>_entry, where the last entry
// that a caller needs lies outside this library, or, in <id>_short, in its data, as behind a table
// that is one entry shorter.
static void spoil(const char *id, struct object *object, unsigned last) {
    if (plays_of(id, "_table")) {
        uintptr_t *copy = malloc(sizeof object->entries);
        if (copy != NULL) {
            memcpy(copy, object->entries, sizeof object->entries);
            object->table = copy;
        }
    }
    if (plays_of(id, "_entry")) {
        object->entries[last] = (uintptr_t)GetTickCount64;
    }
    if (plays_of(id, "_short")) {
        object->entries[last] = (uintptr_t)object;
    }
}

void pp_stub_session_fill(uintptr_t *table, const void *object) {
    client = object;
    table[1] = (uintptr_t)c13;
    table[2] = (uintptr_t)c2;
    table[6] = (uintptr_t)c12;
    table[7] = (uintptr_t)c10;
    table[8] = (uintptr_t)c3;
    table[12] = (uintptr_t)c11;
    table[14] = (uintptr_t)c4;
    table[17] = (uintptr_t)c5;
    table[19] = (uintptr_t)c9;
    table[24] = (uintptr_t)c6;
    table[43] = (uintptr_t)c7;

    make(&user, 173U);
    user.entries[4] = (uintptr_t)u3;
    user.entries[5] = (uintptr_t)u4;
    user.entries[6] = (uintptr_t)u5;
    user.entries[74] = (uintptr_t)u20;
    user.entries[92] = (uintptr_t)u15;
    user.entries[131] = (uintptr_t)u16;
    user.entries[172] = (uintptr_t)u21;
    user.entries[173] = (uintptr_t)u22;
    spoil("c3", &user, 173U);

    make(&utilities, 33U);
    utilities.entries[0] = (uintptr_t)h4;
    utilities.entries[33] = (uintptr_t)h5;
    spoil("c4", &utilities, 33U);

    // Nothing of these two is called, so only the place of their tables matters.
    make(&app_info, 0U);
    make(&cloud, 0U);
    spoil("c6", &cloud, 0U);

    make(&app_manager, 76U);
    app_manager.entries[75] = (uintptr_t)a2;
    app_manager.entries[76] = (uintptr_t)a3;
    spoil("c7", &app_manager, 76U);
}

bool pp_stub_session_is_open(void) { return is_open; }
