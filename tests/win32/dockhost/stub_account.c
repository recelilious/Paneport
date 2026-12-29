// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The stub client's session with an account (stub_account.h). The functions have the interface
// record's IDs for names, and their places are the ones that a caller of the record expects. None
// of them prints a text or a number that it got: it says whether they are the ones of the test.
//
// Without a scenario the sign-in goes well: E5 comes first without the app information and then
// whole, U3 and U4 follow a turn later, the information on the known app comes with the second
// question, and after U19 the state goes back to off over "signing off".

#include "stub_account.h"

#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "stub_scenario.h"
#include "stub_token.h"
#include "test_output.h"

// The app of which the client has information, and the apps of the account.
#define KNOWN_APP 7U
static const uint32_t apps[] = {440U, KNOWN_APP, 4000000000U, 10U, 70U};
#define APPS (sizeof apps / sizeof apps[0])
// The same without the known app, and the number that is expected to be no app.
static const uint32_t other_apps[] = {440U, 4000000000U, 10U, 70U};
#define OTHER_APPS (sizeof other_apps / sizeof other_apps[0])
#define NO_APP 2147483000U
// More apps than the caller's list holds.
#define TOO_MANY_APPS 65537U

// The first turn after those of the session without an account, which has five.
#define TURN_BEFORE_U1 6U

// How long a slow call takes, in milliseconds. One is well within the shortened limit of a call
// (dockhost_test.c), but two of the longer kind or three of the shorter take more than it.
#define SLOW_CALL 2500U
#define SLOW_QUESTION 1500U

// How long after the session's end a late sign-in is complete, in milliseconds.
#define LATE_SIGN_IN 500U

// How long after the start of the connection Steam's late no comes, in milliseconds: after the
// shortened limit of the wait for it (dockhost_test.c).
#define LATE_REFUSAL 1500U

// How long after its first chance a late answer comes, in milliseconds: the name of the known app,
// and the state that says that nobody is signed in.
#define LATE_ANSWER 3000U

// A late message on licenses comes so long after the one before it, and U10 has to come the time of
// the caller's rest after it, less what the clock's steps can hide, in milliseconds.
#define LATE_MESSAGE 600U
#define RESTED 1900U

enum moment {
    BEFORE,
    // After U2 and after U19. The turns are counted anew from each.
    BEGUN,
    LEFT,
};

static enum moment moment;
static unsigned turns;
static unsigned next;
static bool is_early_given;
static unsigned names_asked;
// U7 was asked, after which the client is asked again before U19.
static bool is_looked_at;
// When the session ended, by GetTickCount64, in the scenario with a late sign-in.
static ULONGLONG ended;
// When the last message after U2 or U19 was given, when U19 was called, and when the name of the
// known app was first asked for.
static ULONGLONG last_given;
static ULONGLONG left_at;
static ULONGLONG name_first_asked;
// The texts of U1 were gone when the client, which only kept their address, came to read them.
static bool has_lost_texts;

// The caller's texts, not a copy, so that later calls can say whether they were overwritten.
static const char *callers_texts;
static size_t callers_length;

static void say(const char *text) {
    struct pp_test_run run = {"stub", 0U, false};
    pp_test_line(&run, "stub: %s", text);
}

static void say_whether(const char *what, bool is_so) {
    struct pp_test_run run = {"stub", 0U, false};
    pp_test_line(&run, "stub: %s: %s", what, is_so ? "yes" : "no");
}

// The messages of the account. result is the number of E2 and E3, and the last two are what the
// event's bytes say: E2 whether the client keeps trying, E5 the servers and the app information.
struct planned {
    unsigned turn;
    uint32_t number;
    uint32_t size;
    uint32_t result;
    bool first;
    bool second;
    bool other_user;
    // It comes no sooner than this many milliseconds after the one before it.
    unsigned after;
};

#define PLANNED_MAX 8U
#define E1 101U
#define E2 102U
#define E3 103U
#define E5 1020087U
#define E6 1020094U

struct plan {
    const char *scenario;
    struct planned messages[PLANNED_MAX];
};

// What comes after U2.
static const struct plan begun_plans[] = {
    {
        "e2_refused",
        {
            {.turn = 1U, .number = E1, .size = 0U},
            {.turn = 2U, .number = E2, .size = 8U, .result = 5U},
        },
    },
    // The client goes on by itself, and signs in after all.
    {
        "e2_retries",
        {
            {.turn = 2U, .number = E2, .size = 8U, .result = 84U, .first = true},
            {.turn = 4U, .number = E5, .size = 10U, .first = true, .second = true},
        },
    },
    {
        "e3_refused",
        {
            {.turn = 2U, .number = E3, .size = 4U, .result = 65U},
        },
    },
    // A refusal whose size is not the record's.
    {
        "e2_short",
        {
            {.turn = 2U, .number = E2, .size = 4U, .result = 5U},
        },
    },
    {
        "e3_long",
        {
            {.turn = 2U, .number = E3, .size = 8U, .result = 5U},
        },
    },
    // Without the byte for the servers, so the client is not signed in.
    {
        "e5_part",
        {
            {.turn = 1U, .number = E1, .size = 0U},
            {.turn = 2U, .number = E5, .size = 10U, .second = true},
        },
    },
    {
        "e5_long",
        {
            {.turn = 2U, .number = E5, .size = 12U, .first = true, .second = true},
        },
    },
    // Another size of an event that the round does not read, once with the sign-in and once later.
    {
        "e6_other_size",
        {
            {.turn = 1U, .number = E1, .size = 0U},
            {.turn = 2U, .number = E5, .size = 10U, .first = true},
            {.turn = 3U, .number = E5, .size = 10U, .first = true, .second = true},
            {.turn = 3U, .number = E6, .size = 268U},
            {.turn = 3U, .number = E6, .size = 268U, .after = LATE_MESSAGE},
        },
    },
    {
        "end_in_wait_silent",
        {
            {.turn = 1U, .number = E1, .size = 0U},
        },
    },
    // As the one before, but the harness ends the session.
    {
        "end_by_harness_wait",
        {
            {.turn = 1U, .number = E1, .size = 0U},
        },
    },
    {
        "e5_none",
        {
            {.turn = 1U, .number = E1, .size = 0U},
        },
    },
    {
        "e5_servers_only",
        {
            {.turn = 1U, .number = E1, .size = 0U},
            {.turn = 2U, .number = E5, .size = 10U, .first = true},
        },
    },
    {
        "e5_other_user",
        {
            {
                .turn = 2U,
                .number = E5,
                .size = 10U,
                .first = true,
                .second = true,
                .other_user = true,
            },
        },
    },
    {
        "e5_short",
        {
            {.turn = 2U, .number = E5, .size = 9U, .first = true, .second = true},
        },
    },
    {
        "e3_later_signed_in",
        {
            {.turn = 2U, .number = E5, .size = 10U, .first = true, .second = true},
            {.turn = 5U, .number = E3, .size = 4U, .result = 6U},
        },
    },
    // The message behind the wrong one belongs to the same turn.
    {
        "e3_long_signed_in",
        {
            {.turn = 2U, .number = E5, .size = 10U, .first = true, .second = true},
            {.turn = 5U, .number = E3, .size = 5U, .result = 6U},
            {.turn = 5U, .number = E6, .size = 264U},
        },
    },
    {
        "end_in_wait_late",
        {
            {.turn = 1U, .number = E1, .size = 0U},
        },
    },
    // A no that comes once the wait for the answer is over.
    {
        "e3_late",
        {
            {.turn = 1U, .number = E1, .size = 0U},
            {.turn = 2U, .number = E3, .size = 4U, .result = 84U, .after = LATE_REFUSAL},
        },
    },
    // The connection ends while the caller asks its questions, so the message waits until the
    // caller lets the client work again.
    {
        "e3_in_queue",
        {
            {.turn = 2U, .number = E5, .size = 10U, .first = true, .second = true},
            {.turn = 5U, .number = E3, .size = 4U, .result = 6U},
        },
    },
    {
        "e3_later",
        {
            {.turn = 2U, .number = E5, .size = 10U, .first = true, .second = true},
            {.turn = 3U, .number = E3, .size = 4U, .result = 34U},
        },
    },
    // The whole way, for every other scenario.
    {
        "",
        {
            {.turn = 1U, .number = E1, .size = 0U},
            {.turn = 2U, .number = E5, .size = 10U, .first = true},
            {.turn = 3U, .number = E5, .size = 10U, .first = true, .second = true},
            {.turn = 3U, .number = E6, .size = 264U},
            {.turn = 8U, .number = E6, .size = 264U},
        },
    },
};

// What comes after U19.
static const struct planned left_plan[PLANNED_MAX] = {
    {.turn = 2U, .number = E3, .size = 4U, .result = 1U},
};
static const struct planned long_left_plan[PLANNED_MAX] = {
    {.turn = 1U, .number = E3, .size = 5U, .result = 1U},
    {.turn = 2U, .number = E3, .size = 4U, .result = 1U},
};

// What comes when the client could not read the texts of U1 any more.
static const struct planned lost_plan[PLANNED_MAX] = {
    {.turn = 2U, .number = E2, .size = 8U, .result = 5U},
};

static const struct planned *plan(void) {
    if (moment == LEFT) {
        return pp_stub_plays("e3_long_after_u19") ? long_left_plan : left_plan;
    }
    if (has_lost_texts) {
        return lost_plan;
    }
    size_t index = 0U;
    while (begun_plans[index].scenario[0] != '\0' && !pp_stub_plays(begun_plans[index].scenario)) {
        index++;
    }
    return begun_plans[index].messages;
}

void pp_stub_account_turn(unsigned turn) {
    turns++;
    if (moment == BEFORE) {
        turns = turn;
    }
    // Right before U1, while the client is asked for the answer, and when it is signed in.
    if ((moment == BEFORE && turns == TURN_BEFORE_U1 && pp_stub_plays("end_before_u1")) ||
        (moment == BEGUN && turns == 2U && pp_stub_plays("end_in_wait")) ||
        (moment == BEGUN && turns == 2U && pp_stub_plays("end_in_wait_silent")) ||
        (moment == BEGUN && turns == 2U && pp_stub_plays("end_in_wait_late")) ||
        (moment == BEGUN && turns == 4U && pp_stub_plays("end_signed_in"))) {
        pp_stub_end_session();
        ended = GetTickCount64();
    }
}

// Fills the data of a message. It stays until the next one.
static const void *data_of(const struct planned *planned) {
    static unsigned char data[264];
    memset(data, 0, sizeof data);
    memcpy(data, &planned->result, sizeof planned->result);
    if (planned->number == E5) {
        data[6] = planned->first ? 1U : 0U;
        data[8] = planned->second ? 1U : 0U;
    } else if (planned->number == E2) {
        data[4] = planned->first ? 1U : 0U;
    }
    return data;
}

bool pp_stub_account_message(struct pp_stub_message *message) {
    // The client's own attempt to connect failed while the caller asked its questions.
    static const struct planned early = {.number = E3, .size = 4U, .result = 3U};
    static const struct planned early_long = {.number = E3, .size = 5U, .result = 3U};
    const bool is_long = pp_stub_plays("e3_long_before_u1");
    const struct planned *planned = is_long ? &early_long : &early;
    if (moment == BEFORE) {
        if (turns < TURN_BEFORE_U1) {
            return false;
        }
        // One message after the other without an end, each of an event that the record lacks, as
        // the caller's message already is.
        if (pp_stub_plays("x2_endless_before_u1")) {
            return true;
        }
        const bool is_unreadable = pp_stub_plays("b1_unreadable_before_u1");
        if (is_early_given || !(is_long || is_unreadable || pp_stub_plays("e3_before_u1"))) {
            return false;
        }
        is_early_given = true;
        if (is_unreadable) {
            message->number = E3;
            message->size = 4U;
            message->data = (uint64_t)(uintptr_t)VirtualAlloc(NULL, 1U, MEM_COMMIT | MEM_RESERVE,
                                                              PAGE_NOACCESS);
            return true;
        }
    } else {
        if (next >= PLANNED_MAX) {
            return false;
        }
        planned = &plan()[next];
        if (planned->turn == 0U || planned->turn > turns ||
            (planned->after != 0U && GetTickCount64() - last_given < planned->after)) {
            return false;
        }
        next++;
        last_given = GetTickCount64();
    }
    if (planned->other_user) {
        message->user = 0U;
    }
    message->number = planned->number;
    message->size = planned->size;
    message->data = (uint64_t)(uintptr_t)data_of(planned);
    return true;
}

bool pp_stub_account_has_begun(void) { return moment != BEFORE; }

// Whether Steam or the client itself has refused the sign-in for good by now.
static bool is_refused(void) {
    if (pp_stub_plays("e2_refused") || pp_stub_plays("e3_refused") || pp_stub_plays("e2_short") ||
        pp_stub_plays("e3_long") || has_lost_texts) {
        return turns >= 2U;
    }
    // Here U3 and U4 say so before the caller has fetched the message.
    if (pp_stub_plays("e3_late")) {
        if (next == 1U) {
            return GetTickCount64() - last_given >= LATE_REFUSAL;
        }
        return next > 1U;
    }
    if (pp_stub_plays("e3_in_queue")) {
        return is_looked_at;
    }
    if (pp_stub_plays("u2_refused") || pp_stub_plays("u2_large")) {
        return true;
    }
    return pp_stub_plays("end_in_u2_refused");
}

// Whether the client never comes to say yes.
static bool never_signs_in(void) {
    static const char *const names[] = {
        "u3_stays_no",         "e5_none", "e5_other_user", "e5_part", "end_in_wait_silent",
        "end_by_harness_wait", "e3_late",
    };
    for (size_t index = 0; index < sizeof names / sizeof names[0]; index++) {
        if (pp_stub_plays(names[index])) {
            return true;
        }
    }
    return false;
}

static bool is_in(void) {
    if (moment == LEFT) {
        if (turns < 2U || pp_stub_plays("u3_off_stays")) {
            return true;
        }
        return pp_stub_plays("end_in_wait_late");
    }
    if (is_refused() || never_signs_in()) {
        return false;
    }
    if (pp_stub_plays("end_in_wait_late")) {
        if (ended == 0U) {
            return false;
        }
        return GetTickCount64() - ended >= LATE_SIGN_IN;
    }
    unsigned first = 4U;
    if (pp_stub_plays("e3_later_signed_in") || pp_stub_plays("e3_long_signed_in") ||
        pp_stub_plays("e2_retries")) {
        // Two of these have a message in the turn after which the client says yes, and in the last
        // one the client needs longer.
        first = 5U;
    }
    return turns >= first;
}

bool pp_stub_account_is_in(void) {
    if (moment == BEGUN && is_looked_at && pp_stub_plays("u19_slow")) {
        Sleep(SLOW_CALL);
    }
    if (pp_stub_plays("u4_without_u3")) {
        return false;
    }
    return is_in();
}

uint32_t pp_stub_account_state(void) {
    if (moment == LEFT) {
        if (pp_stub_plays("u4_off_connected")) {
            return 1U;
        }
        if (pp_stub_plays("u4_off_stays") ||
            (pp_stub_plays("u4_off_late") && GetTickCount64() - left_at < LATE_ANSWER)) {
            return 5U;
        }
        return turns < 2U ? 5U : 0U;
    }
    if (pp_stub_plays("u4_stays_3")) {
        return 3U;
    }
    // After a refusal the client goes back to connecting, as before the sign-in.
    if (is_refused()) {
        return 1U;
    }
    return is_in() ? 4U : 3U;
}

// The functions that said since U2 or U19 that they are called.
#define SAID_MAX 8U
static const char *said[SAID_MAX];

static void begin(enum moment now) {
    moment = now;
    turns = 0U;
    next = 0U;
    for (size_t place = 0U; place < SAID_MAX; place++) {
        said[place] = NULL;
    }
}

bool pp_stub_account_says(const char *id) {
    static const char *const in_loops[] = {"c9", "u3", "u4", "i2"};
    bool is_in_loop = false;
    for (size_t index = 0; index < sizeof in_loops / sizeof in_loops[0]; index++) {
        if (strcmp(in_loops[index], id) == 0) {
            is_in_loop = true;
        }
    }
    if (moment == BEFORE || !is_in_loop) {
        return true;
    }
    size_t place = 0U;
    while (place < SAID_MAX && said[place] != NULL) {
        if (strcmp(said[place], id) == 0) {
            return false;
        }
        place++;
    }
    if (place < SAID_MAX) {
        said[place] = id;
    }
    return true;
}

static bool texts_are_gone(void) {
    for (size_t index = 0; index < callers_length; index++) {
        if (((const volatile char *)callers_texts)[index] != '\0') {
            return false;
        }
    }
    return true;
}

static void say_texts(void) {
    if (callers_texts == NULL) {
        say("no text of the caller ever came");
        return;
    }
    say_whether("the caller's name and token are gone", texts_are_gone());
}

void pp_stub_account_release(void) { say_texts(); }

// The user.
static uint64_t u1(const void *self, const char *token, const char *name, uint64_t third) {
    pp_stub_enter("u1", self == pp_stub_session_user(), third);
    char wanted[PP_STUB_ACCOUNT_TOKEN_MAX];
    pp_stub_account_token(wanted);
    say_whether("the token is the one of the test", strcmp(token, wanted) == 0);
    say_whether("the name is the one of the test", strcmp(name, PP_STUB_NAME) == 0);
    SecureZeroMemory(wanted, sizeof wanted);
    // The name lies before the token in the caller's buffer.
    callers_texts = name;
    callers_length = (size_t)(token - name) + strlen(token);
    if (pp_stub_plays("end_in_u1")) {
        pp_stub_end_session();
    }
    if (pp_stub_plays("u2_slow")) {
        Sleep(SLOW_CALL);
    }
    return pp_stub_yes_or_no(true);
}

static uint64_t u2(const void *self, uint64_t account, uint64_t second, uint64_t third) {
    pp_stub_enter("u2", self == pp_stub_session_user(), second | third);
    say_whether("the ID is the one of the test", account == pp_stub_account_id());
    say_texts();
    has_lost_texts = false;
    if (pp_stub_plays("u1_keeps_address")) {
        has_lost_texts = texts_are_gone();
    }
    if (pp_stub_plays("end_in_u2") || pp_stub_plays("end_in_u2_refused")) {
        pp_stub_end_session();
    }
    if (pp_stub_plays("u2_slow")) {
        Sleep(SLOW_CALL);
    }
    begin(BEGUN);
    if (pp_stub_plays("u2_pending")) {
        // No yes, but the client goes on with the sign-in.
        return pp_stub_half(22U);
    }
    if (pp_stub_plays("u2_large")) {
        return pp_stub_half(1000U);
    }
    if (pp_stub_plays("end_in_u2_refused")) {
        return pp_stub_half(84U);
    }
    return pp_stub_half(pp_stub_plays("u2_refused") ? 5U : 1U);
}

static uint64_t u6(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    pp_stub_enter("u6", self == pp_stub_session_user(), first | second | third);
    return pp_stub_yes_or_no(true);
}

static uint64_t u7(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    pp_stub_enter("u7", self == pp_stub_session_user(), first | second | third);
    is_looked_at = true;
    return pp_stub_yes_or_no(false);
}

static uint64_t u10(const void *self, uint64_t app, uint64_t second, uint64_t third) {
    pp_stub_enter("u10", self == pp_stub_session_user(), second | third);
    if (app == KNOWN_APP && pp_stub_plays("e6_other_size")) {
        say_whether("no message on licenses came for two seconds",
                    GetTickCount64() - last_given >= RESTED);
    }
    if (pp_stub_plays("u10_slow")) {
        Sleep(SLOW_QUESTION);
    }
    bool is_there = false;
    for (size_t index = 0; index < APPS; index++) {
        if (apps[index] == app) {
            is_there = true;
        }
    }
    if ((app == KNOWN_APP && pp_stub_plays("u10_known_no")) ||
        (app == apps[APPS - 1U] && pp_stub_plays("u10_list_no"))) {
        is_there = false;
    }
    if (app == NO_APP && pp_stub_plays("u10_other_yes")) {
        is_there = true;
    }
    return pp_stub_yes_or_no(is_there);
}

static uint64_t u11(const void *self, uint32_t *list, uint64_t length, uint64_t flag) {
    const bool counts = list == NULL;
    pp_stub_enter("u11", self == pp_stub_session_user(), (flag ^ 1U) | (counts ? length : 0U));
    say(counts ? "it counts the apps" : "it lists the apps");
    if (counts && pp_stub_plays("end_in_licenses")) {
        pp_stub_end_session();
    }
    if (pp_stub_plays("u11_zero")) {
        return pp_stub_half(0U);
    }
    if (pp_stub_plays("u11_many")) {
        return pp_stub_half(TOO_MANY_APPS);
    }
    const bool lacks_known = pp_stub_plays("u11_without_known");
    const uint32_t *from = lacks_known ? other_apps : apps;
    const size_t count = lacks_known ? OTHER_APPS : APPS;
    if (!counts && length >= count) {
        memcpy(list, from, count * sizeof from[0]);
    }
    // An account that lost an app between the two calls.
    if (!counts && pp_stub_plays("u11_changes")) {
        return pp_stub_half((uint32_t)count - 1U);
    }
    return pp_stub_half((uint32_t)count);
}

static uint64_t u19(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    pp_stub_enter("u19", self == pp_stub_session_user(), first | second | third);
    say_texts();
    if (pp_stub_plays("end_in_u19")) {
        pp_stub_end_session();
    }
    if (pp_stub_plays("end_in_u19_blocks")) {
        pp_stub_end_session();
        for (;;) {
            Sleep(INFINITE);
        }
    }
    if (pp_stub_plays("u19_slow")) {
        Sleep(SLOW_CALL);
    }
    begin(LEFT);
    left_at = GetTickCount64();
    return pp_stub_yes_or_no(true);
}

// The app manager and the app information.
static uint64_t a1(const void *self, uint64_t app, unsigned char *state, uint64_t third) {
    pp_stub_enter("a1", self == pp_stub_session_app_manager(), (app ^ KNOWN_APP) | third);
    const uint32_t flags = pp_stub_plays("a1_unlicensed") ? 0U : 1U;
    const uint64_t owner = pp_stub_account_id();
    memcpy(state + 4U, &flags, sizeof flags);
    if (!pp_stub_plays("a1_neither")) {
        memcpy(state + (pp_stub_plays("a1_place_16") ? 16U : 12U), &owner, sizeof owner);
    }
    return pp_stub_yes_or_no(true);
}

static uint64_t a13(const void *self, uint64_t first, uint64_t second, uint64_t third) {
    pp_stub_enter("a13", self == pp_stub_session_app_manager(), first | second | third);
    if (pp_stub_plays("a13_no")) {
        return pp_stub_yes_or_no(false);
    }
    return pp_stub_yes_or_no(true);
}

static uint64_t i2(const void *self, uint64_t app, const char *key, char *buffer, uint64_t size) {
    static const char known[] = "Steam Client";
    static const char other[] = "Steam";
    const char *name = pp_stub_plays("i2_other") ? other : known;
    const size_t length = strlen(name) + 1U;
    pp_stub_enter("i2", self == pp_stub_session_app_info(), app ^ KNOWN_APP);
    names_asked++;
    if (names_asked == 1U) {
        name_first_asked = GetTickCount64();
    }
    bool is_late = false;
    if (pp_stub_plays("i2_late")) {
        is_late = GetTickCount64() - name_first_asked < LATE_ANSWER;
    }
    // Without the information on the app the wait takes all of its time.
    if (names_asked < 2U || is_late || pp_stub_plays("u10_slow") || pp_stub_plays("i2_empty") ||
        strcmp(key, "common/name") != 0 || size < length) {
        return pp_stub_half(0U);
    }
    memcpy(buffer, name, length);
    return pp_stub_half((uint32_t)length);
}

// What an entry leads to that no step of the round names.
_Noreturn static void forbid(const char *entry) {
    struct pp_test_run run = {"stub", 0U, false};
    pp_test_line(&run, "stub: forbidden entry %s", entry);
    for (;;) {
        (void)TerminateProcess(GetCurrentProcess(), PP_STUB_OWN_CODE);
    }
}

// One function for each entry, so that each can name its own.
#define TEN(ENTRY, tens)                                                                           \
    ENTRY(tens##0)                                                                                 \
    ENTRY(tens##1)                                                                                 \
    ENTRY(tens##2)                                                                                 \
    ENTRY(tens##3)                                                                                 \
    ENTRY(tens##4)                                                                                 \
    ENTRY(tens##5)                                                                                 \
    ENTRY(tens##6)                                                                                 \
    ENTRY(tens##7)                                                                                 \
    ENTRY(tens##8)                                                                                 \
    ENTRY(tens##9)
#define HUNDRED(ENTRY, hundreds)                                                                   \
    TEN(ENTRY, hundreds##0)                                                                        \
    TEN(ENTRY, hundreds##1)                                                                        \
    TEN(ENTRY, hundreds##2)                                                                        \
    TEN(ENTRY, hundreds##3)                                                                        \
    TEN(ENTRY, hundreds##4)                                                                        \
    TEN(ENTRY, hundreds##5)                                                                        \
    TEN(ENTRY, hundreds##6)                                                                        \
    TEN(ENTRY, hundreds##7)                                                                        \
    TEN(ENTRY, hundreds##8)                                                                        \
    TEN(ENTRY, hundreds##9)
#define EVERY(ENTRY) HUNDRED(ENTRY, 0) HUNDRED(ENTRY, 1) HUNDRED(ENTRY, 2)

#define FORBIDDEN_FUNCTION(entry)                                                                  \
    static uint64_t forbidden_##entry(void) { forbid(#entry); }
EVERY(FORBIDDEN_FUNCTION)

#define FORBIDDEN_NAME(entry) forbidden_##entry,
static uint64_t (*const forbidden[])(void) = {EVERY(FORBIDDEN_NAME)};
_Static_assert(sizeof forbidden / sizeof forbidden[0] == PP_STUB_TABLE_ENTRIES,
               "a function for each entry");

static void forbid_strays(struct pp_stub_object *object) {
    for (size_t entry = 0; entry < PP_STUB_TABLE_ENTRIES; entry++) {
        if (pp_stub_session_is_stray(object->entries[entry])) {
            object->entries[entry] = (uintptr_t)forbidden[entry];
        }
    }
}

void pp_stub_account_fill(struct pp_stub_object *user, struct pp_stub_object *app_manager,
                          struct pp_stub_object *app_info) {
    user->entries[1] = (uintptr_t)u2;
    user->entries[3] = (uintptr_t)u19;
    user->entries[9] = (uintptr_t)u6;
    user->entries[56] = (uintptr_t)u1;
    user->entries[137] = (uintptr_t)u7;
    user->entries[181] = (uintptr_t)u10;
    user->entries[182] = (uintptr_t)u11;
    app_manager->entries[40] = (uintptr_t)a13;
    app_manager->entries[71] = (uintptr_t)a1;
    app_info->entries[0] = (uintptr_t)i2;
    forbid_strays(user);
    forbid_strays(app_manager);
    forbid_strays(app_info);
}
