// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The third round, in the order in which it runs. Read it from dock_third_round_run at the end of
// this file, which holds the whole order, up through the steps:
//
//   T4        every answer of the second round again, in this process
//   sign-in   the queue emptied, U1, U2, the wait for E5
//   signed-in U3 and U4 until both say so, U5, U7, A13
//   licenses  only in the mode of that name: the wait, I2, U10, U11, A1
//   sign-off  U3 and U4 until they are plain, U19, the wait until nobody is signed in
//   shutdown  C12, C13, C1
//
// Six rules hold in all of it:
// - U1 and U2 are called only when every answer of T4 was right in this process and nothing ends.
// - U19 is called only right after U3 said yes and U4 gave 4. T4 had U3 say no before, so the
//   answer changed with the sign-in.
// - Once U2 was called, every way out goes through the step "sign-off", whatever U2 answered and
//   whatever ended the round, and a sign-in that is still on its way gets a short time there. So
//   nobody stays signed in who could be signed off.
// - From the step "sign-in" on a call has its whole limit, whatever the ones before it took. The
//   steps look at their own time between two calls, so that they end by way of the sign-off. Only a
//   call that does not come back lets the watch end the process.
// - The token is overwritten at the latest when the sign-in is decided, and always before the
//   sign-off and the shutdown. Once the session ends, the watch overwrites it at once.
// - No name, no ID, no list and no number that could come from one is reported.

#include "third_round.h"

#include <stdbool.h>
#include <string.h>

#include "report.h"
#include "round.h"
#include "token_id.h"

// The pause between two turns of the event loop, in milliseconds.
#define TURN_PAUSE 15U

// How long no message about licenses may come before a no of U10 counts, in milliseconds.
#define LICENSES_REST 2000U

// What U2 answers when the sign-in was started, and what U4 gives for one that is complete.
#define RESULT_OK 1U
#define STATE_SIGNED_IN 4U
// The largest state of U4 in which nobody is signed in: 0 off, 1 connecting, 2 connected.
#define STATE_NOBODY 2U

// The bytes of E5 that say that the client is connected to Steam's servers and that the app
// information is there.
#define SERVERS_BYTE 6U
#define APP_INFORMATION_BYTE 8U

// Where E2 says whether the client keeps trying.
#define RETRIES_OFFSET 4U

// An app that every account is expected to hold, with the name that it is expected to have: Steam's
// own entry. Neither is in the record, so another answer is reported and refutes nothing.
#define KNOWN_APP 7U
#define KNOWN_NAME "Steam Client"
#define NAME_KEY "common/name"
// A number that is expected to be no app.
#define NO_APP 2147483000U

// The room for the known app's name, for the block B2, and for the list of apps.
#define APP_NAME_SIZE 256U
#define APP_STATE_SIZE 256U
#define APPS_MAX 65536U

// B2: where the ownership flags are, the flag for a license, and the two places at which the
// owner's ID may lie.
#define FLAGS_OFFSET 4U
#define FLAG_OWNED 1U
#define OWNER_OFFSET 12U
#define ALIGNED_OWNER_OFFSET 16U

// The third argument of U11, which the record gives without a reason.
#define LIST_FLAG 1U

// What the round makes of the messages.
enum phase {
    // Before U1. Nothing that comes here answers the sign-in.
    PHASE_BEFORE,
    // After U2, until its answer is there.
    PHASE_SIGNING_IN,
    PHASE_SIGNED_IN,
    // After U19, when the connection is meant to end.
    PHASE_SIGNED_OFF,
};

// What was seen of E5, from nothing to a complete sign-in.
enum seen {
    SEEN_NONE,
    SEEN_OTHER_USER,
    SEEN_PART,
    SEEN_SERVERS,
    SEEN_COMPLETE,
};

struct third {
    struct dock_round round;
    enum dock_third_wipe wipe;
    const struct dock_third_secrets *secrets;
    enum phase phase;
    enum seen seen;
    // When the time of the step is over, by GetTickCount64.
    ULONGLONG step_until;
    // E2 and E3 that came before U1 and were dropped.
    uint32_t dropped;
    // Whether messages were asked for since T4, whether one came, and whether the record knows one.
    bool is_served;
    bool any_message;
    bool any_known;
    // A message was not what the record says: its data could not be read, or an event that the
    // round reads had another size. That ends the round.
    bool has_wrong_message;
    // The library wrote past the block of a message, so none is asked for any more.
    bool has_overrun;
    // An event of the record that the round does not read, and whose size was another one.
    bool has_other_size;
    enum dock_event other_size;
    // The E2 or E3 that came before the sign-in was complete.
    bool is_refused;
    enum dock_event refusal;
    uint32_t refusal_result;
    bool refusal_retries;
    // The E3 that came after a complete sign-in, or the E2 or E3 that came when the sign-in was
    // decided already. Both before U19.
    bool has_later_end;
    uint32_t later_end;
    // When E6 came last, or the sign-in was complete, by GetTickCount64.
    ULONGLONG licenses_moved;
    // U2 was called. From then on somebody may be signed in, whatever it answered.
    bool is_started;
    // The step "sign-off" has begun, so nothing answers the sign-in any more.
    bool is_leaving;
};

// Overwrites the token's buffer. The report names the first moment at which this happened. Once the
// session ends, the watch was first.
static void forget(struct dock_watch *watch, const struct dock_third_secrets *secrets,
                   const char *moment) {
    dock_token_wipe(secrets->token);
    dock_report_word(DOCK_FACT_TOKEN_WIPED, dock_watch_pause(watch, 0U) ? "session-end" : moment);
}

static void forget_in_round(const struct third *third, const char *moment) {
    forget(third->round.watch, third->secrets, moment);
}

void dock_third_round_forget(struct dock_watch *watch, const struct dock_third_secrets *secrets) {
    forget(watch, secrets, "before-u1");
}

// Judges what came with the token.
static enum dock_exit read_token(enum dock_token_result result,
                                 struct dock_third_secrets *secrets) {
    switch (result) {
    case DOCK_TOKEN_TAKEN:
        break;
    case DOCK_TOKEN_NONE:
        dock_report_word(DOCK_FACT_TOKEN, "none");
        return DOCK_EXIT_NO_TOKEN;
    case DOCK_TOKEN_FAILED:
    default:
        dock_report_word(DOCK_FACT_TOKEN, "failed");
        return DOCK_EXIT_INTERNAL;
    }
    if (!dock_payload_read(secrets->token, &secrets->texts)) {
        dock_report_word(DOCK_FACT_TOKEN, "damaged");
        return DOCK_EXIT_INTERNAL;
    }
    uint64_t account = 0U;
    const bool has_id = dock_token_id_read(secrets->texts.token, &account);
    SecureZeroMemory(&account, sizeof account);
    if (!has_id) {
        dock_report_word(DOCK_FACT_TOKEN, "no-id");
        return DOCK_EXIT_INTERNAL;
    }
    dock_report_word(DOCK_FACT_TOKEN, "taken");
    return DOCK_EXIT_OK;
}

enum dock_exit dock_third_round_take_token(const struct dock_host *host, struct dock_watch *watch,
                                           struct dock_token *token,
                                           struct dock_third_secrets *secrets) {
    *secrets = (struct dock_third_secrets){.token = token};
    dock_report_step("token");
    const int64_t began = dock_report_clock();
    const enum dock_token_result result = host->take_token(token);
    enum dock_exit code = DOCK_EXIT_OK;
    // The watch overwrites the buffer when the session ends, and the token may have come after
    // that.
    if (dock_watch_pause(watch, 0U)) {
        forget(watch, secrets, "session-end");
    } else {
        code = read_token(result, secrets);
        if (result != DOCK_TOKEN_NONE && code != DOCK_EXIT_OK) {
            forget(watch, secrets, "before-u1");
        }
    }
    dock_report_time(DOCK_FACT_TIME_TOKEN, began);
    return code;
}

// Whether the round reads the data of an event. Another size of one of these ends the round.
static bool is_read(enum dock_event event) {
    switch (event) {
    case DOCK_EVENT_E2:
    case DOCK_EVENT_E3:
    case DOCK_EVENT_E5:
        return true;
    default:
        return false;
    }
}

// Copies a part of a message's data, whose size and place were checked.
static uint32_t read_number(const struct dock_block *block) {
    uint32_t number = 0U;
    // NOLINTNEXTLINE(performance-no-int-to-ptr)
    memcpy(&number, (const void *)(uintptr_t)block->data, sizeof number);
    return number;
}

static bool read_yes(const struct dock_block *block, size_t offset) {
    // NOLINTNEXTLINE(performance-no-int-to-ptr)
    return *((const volatile unsigned char *)(uintptr_t)block->data + offset) != 0U;
}

// E5 comes more than once. The sign-in is complete with both of its bytes in one message.
static void read_state(struct third *third, const struct dock_block *block) {
    enum seen seen = SEEN_PART;
    if (read_yes(block, SERVERS_BYTE)) {
        seen = read_yes(block, APP_INFORMATION_BYTE) ? SEEN_COMPLETE : SEEN_SERVERS;
    }
    if (seen > third->seen) {
        third->seen = seen;
    }
    if (seen == SEEN_COMPLETE && third->phase == PHASE_SIGNING_IN) {
        third->phase = PHASE_SIGNED_IN;
        third->licenses_moved = GetTickCount64();
    }
}

// E2 or E3 for this user. The first one before the sign-in is decided answers it. The number of one
// that comes later is kept all the same: after some of Steam's answers no new try may follow for a
// day, whatever ended this one. After U19 the connection is meant to end, and an E2 after a
// complete sign-in only says that the client tries to connect again.
static void read_end(struct third *third, const struct dock_block *block, enum dock_event event) {
    if (third->phase == PHASE_SIGNING_IN && !third->is_refused && !third->is_leaving) {
        third->is_refused = true;
        third->refusal = event;
        third->refusal_result = read_number(block);
        if (event == DOCK_EVENT_E2) {
            third->refusal_retries = read_yes(block, RETRIES_OFFSET);
        }
        return;
    }
    if (third->phase == PHASE_SIGNED_OFF || third->has_later_end ||
        (third->phase == PHASE_SIGNED_IN && event != DOCK_EVENT_E3)) {
        return;
    }
    third->has_later_end = true;
    third->later_end = read_number(block);
}

static void refuse_message(struct third *third, enum dock_fact fact) {
    third->has_wrong_message = true;
    (void)dock_round_judge_known(&third->round, fact, false);
}

// Takes one message. The size decides before the data is read. A wrong one ends the round, but not
// the fetching: it is given back like any other, because the sign-off needs the ones behind it.
static bool take_message(void *context, const struct dock_block *block, enum dock_event event) {
    struct third *third = context;
    third->any_message = true;
    if (!dock_round_is_readable(block)) {
        refuse_message(third, DOCK_FACT_ANSWER_B1_IN);
        return true;
    }
    if (event == DOCK_EVENT_UNKNOWN) {
        return true;
    }
    third->any_known = true;
    if (!dock_round_has_size(block, event)) {
        if (is_read(event)) {
            dock_report_id(DOCK_FACT_SIZE_EVENT_IN, dock_round_event_id(event));
            refuse_message(third, DOCK_FACT_ANSWER_SIZES_IN);
        } else {
            third->has_other_size = true;
            third->other_size = event;
        }
        // Only the coming of E6 counts. Were one of another size passed over here, U10 and U11
        // could be asked while the licenses are still on their way.
        if (event != DOCK_EVENT_E6) {
            return true;
        }
    }
    if (third->phase == PHASE_BEFORE) {
        // Nothing answers a sign-in that has not begun. An E2 or E3 here belongs to the client's
        // own attempts to connect.
        if (event == DOCK_EVENT_E2 || event == DOCK_EVENT_E3) {
            third->dropped++;
        }
        return true;
    }
    if (block->user != third->round.user) {
        if (event == DOCK_EVENT_E5 && third->seen < SEEN_OTHER_USER) {
            third->seen = SEEN_OTHER_USER;
        }
        return true;
    }
    if (event == DOCK_EVENT_E5) {
        read_state(third, block);
    } else if (event == DOCK_EVENT_E6) {
        third->licenses_moved = GetTickCount64();
    } else if (is_read(event)) {
        read_end(third, block, event);
    }
    return true;
}

// Lets the client work and fetches its messages. False once a message was wrong, which ends the
// round. to_the_end demands that none is left afterwards.
static bool serve(struct third *third, bool to_the_end) {
    struct dock_round *round = &third->round;
    third->is_served = true;
    (void)dock_round_call(round, DOCK_ENTRY_C9, 0U, 0U, 0U);
    if (third->has_overrun) {
        return false;
    }
    switch (dock_round_fetch(round, to_the_end, take_message, third)) {
    case DOCK_FETCH_TOO_MANY:
        // The next turn takes the rest, and the limit of the wait stands.
        if (to_the_end) {
            return dock_round_judge_expected(round, DOCK_FACT_ANSWER_X2_IN, false);
        }
        break;
    case DOCK_FETCH_OVERRUN:
        // The next message could be longer still, and overwrite what is this program's own.
        third->has_overrun = true;
        return dock_round_judge_known(round, DOCK_FACT_ANSWER_B1_IN, false);
    case DOCK_FETCH_DONE:
    case DOCK_FETCH_STOPPED:
    default:
        break;
    }
    if (third->has_wrong_message) {
        return false;
    }
    return true;
}

// One turn of a wait: serves the client, and pauses. False when the wait for an answer is over,
// because a message ended the round, because the session ends, or because the connection of a
// complete sign-in did. The way out takes its turns whatever this says.
static bool turn(struct third *third) {
    struct dock_round *round = &third->round;
    bool goes_on = serve(third, false);
    if (third->has_later_end) {
        dock_round_report_small(DOCK_FACT_LATER_END, third->later_end);
        if (third->phase == PHASE_SIGNED_IN) {
            dock_round_end_at(round, "e3", DOCK_EXIT_SIGN_IN);
        }
        goes_on = false;
    }
    if (dock_round_pause(round, TURN_PAUSE)) {
        goes_on = false;
    }
    return goes_on;
}

// Begins the wait of a step and says when it is over. The step as a whole has the time of one call
// more, for what it asks after the wait.
static ULONGLONG begin_wait(struct third *third, DWORD wait) {
    const ULONGLONG until = GetTickCount64() + wait;
    third->step_until = until + third->round.host->limits->try_round;
    return until;
}

// Whether a step may make its next call. Not once the session ends, since the sign-off needs what
// is left of the time, and not when the time of the step is over, which ends the round.
static bool may_ask(struct third *third) {
    struct dock_round *round = &third->round;
    if (dock_round_ends(round)) {
        return false;
    }
    if (GetTickCount64() < third->step_until) {
        return true;
    }
    dock_round_end_at(round, "time", DOCK_EXIT_TRY_TIMEOUT);
    return false;
}

static bool ask_user(struct third *third, enum dock_entry entry) {
    return dock_round_is_yes(dock_round_call(&third->round, entry, 0U, 0U, 0U));
}

static void report_yes_or_no(enum dock_fact fact, bool yes) {
    dock_report_word(fact, yes ? "yes" : "no");
}

// What U3 and U4 say.
struct standing {
    bool is_in;
    uint32_t state;
};

static struct standing ask_standing(struct third *third) {
    struct standing standing;
    standing.is_in = ask_user(third, DOCK_ENTRY_U3);
    standing.state = (uint32_t)dock_round_call(&third->round, DOCK_ENTRY_U4, 0U, 0U, 0U);
    return standing;
}

static bool is_signed_in(struct standing standing) {
    if (!standing.is_in) {
        return false;
    }
    return standing.state == STATE_SIGNED_IN;
}

// The client may stay connected without an account, as T4 allows it too.
static bool is_nobody(struct standing standing) {
    if (standing.is_in) {
        return false;
    }
    return standing.state <= STATE_NOBODY;
}

// Reports how the wait for the answer ended, and ends the round unless the sign-in is complete.
// When something else ended the wait, that stands, and the sign-in gets no verdict.
static bool judge_sign_in(struct third *third) {
    static const char *const seen_words[] = {
        [SEEN_NONE] = "none",       [SEEN_OTHER_USER] = "other-user", [SEEN_PART] = "part",
        [SEEN_SERVERS] = "servers", [SEEN_COMPLETE] = "complete",
    };
    struct dock_round *round = &third->round;
    dock_report_word(DOCK_FACT_E5_SEEN, seen_words[third->seen]);
    if (third->is_refused) {
        dock_report_id(DOCK_FACT_REFUSAL, dock_round_event_id(third->refusal));
        dock_round_report_small(DOCK_FACT_REFUSAL_RESULT, third->refusal_result);
        const char *retries = third->refusal_retries ? "yes" : "no";
        dock_report_word(DOCK_FACT_REFUSAL_RETRIES,
                         third->refusal == DOCK_EVENT_E2 ? retries : "none");
        dock_report_word(DOCK_FACT_ANSWER_E5, "unexpected");
        dock_round_end_at(round, "e5", DOCK_EXIT_SIGN_IN);
        return false;
    }
    dock_report_word(DOCK_FACT_REFUSAL, "none");
    dock_report_word(DOCK_FACT_REFUSAL_RESULT, "none");
    dock_report_word(DOCK_FACT_REFUSAL_RETRIES, "none");
    if (third->phase == PHASE_SIGNED_IN) {
        return dock_round_judge_known(round, DOCK_FACT_ANSWER_E5, true);
    }
    if (round->code == DOCK_EXIT_OK && !dock_round_ends(round)) {
        dock_report_word(DOCK_FACT_ANSWER_E5, "open");
        dock_round_end_at(round, "e5", DOCK_EXIT_SIGN_IN_TIMEOUT);
    }
    return false;
}

// Waits for the answer to U2: a complete E5, an E2 or E3 before it, or the end of the limit. False
// when something else ended the round.
static bool await_sign_in(struct third *third) {
    const ULONGLONG until = begin_wait(third, third->round.host->limits->sign_in);
    bool is_asked = false;
    while (third->phase == PHASE_SIGNING_IN && !third->is_refused && GetTickCount64() < until) {
        if (!turn(third)) {
            return false;
        }
        if (!is_asked) {
            is_asked = true;
            report_yes_or_no(DOCK_FACT_VALUE_U6, ask_user(third, DOCK_ENTRY_U6));
        }
    }
    return true;
}

// The step "sign-in". Only here do the token, the name and the ID go to the library.
static bool sign_in(void *context) {
    struct third *third = context;
    struct dock_round *round = &third->round;
    const struct dock_third_secrets *secrets = third->secrets;

    // The client may have tried to connect by itself since T4. Its E2 or E3 has to be gone before
    // U1, or it would read as Steam's answer to this sign-in.
    const bool is_empty = serve(third, true);
    dock_report_number(DOCK_FACT_EVENTS_DROPPED, third->dropped);
    if (!is_empty) {
        return false;
    }
    (void)dock_round_judge_expected(round, DOCK_FACT_ANSWER_X2_IN, true);

    // From the session's end on nothing starts any more. If it comes between this look and the
    // call, the library gets two empty texts, since the watch overwrote them.
    uint64_t account = 0U;
    const bool has_id = dock_token_id_read(secrets->texts.token, &account);
    if (dock_round_ends(round)) {
        SecureZeroMemory(&account, sizeof account);
        return false;
    }
    if (!has_id) {
        // The step "token" read it from the same buffer, so only a fault of this program gets here.
        dock_watch_finish(round->watch, DOCK_EXIT_INTERNAL);
    }
    (void)dock_round_call(round, DOCK_ENTRY_U1, dock_round_number_of(secrets->texts.token),
                          dock_round_number_of(secrets->texts.name), 0U);
    if (third->wipe == DOCK_WIPE_AFTER_U1) {
        forget_in_round(third, "after-u1");
    }

    // A sign-in must not start with texts that the watch overwrote during U1, nor right before the
    // process ends.
    if (dock_round_ends(round)) {
        SecureZeroMemory(&account, sizeof account);
        return false;
    }
    third->phase = PHASE_SIGNING_IN;
    third->is_started = true;
    const uint32_t result = (uint32_t)dock_round_call(round, DOCK_ENTRY_U2, account, 0U, 0U);
    SecureZeroMemory(&account, sizeof account);
    dock_round_report_small(DOCK_FACT_VALUE_U2, result);
    if (result != RESULT_OK) {
        forget_in_round(third, "after-answer");
        // The number says why, and it refutes U2 only if Paneport's own service can sign in then.
        dock_report_word(DOCK_FACT_REFUSAL, "u2");
        dock_round_report_small(DOCK_FACT_REFUSAL_RESULT, result);
        dock_report_word(DOCK_FACT_REFUSAL_RETRIES, "none");
        dock_report_word(DOCK_FACT_ANSWER_U2, "unexpected");
        dock_round_end_at(round, "u2", DOCK_EXIT_SIGN_IN);
        return false;
    }
    dock_report_word(DOCK_FACT_ANSWER_U2, "passed");

    const bool goes_on = await_sign_in(third);
    forget_in_round(third, "after-answer");
    if (!judge_sign_in(third)) {
        return false;
    }
    return goes_on;
}

// The step "signed-in": U3 and U4 have to say so too, within their time. Then three questions whose
// answers are only written down.
static bool confirm_sign_in(void *context) {
    struct third *third = context;
    struct dock_round *round = &third->round;
    const ULONGLONG until = begin_wait(third, round->host->limits->settle);
    struct standing standing = ask_standing(third);
    while (!is_signed_in(standing) && GetTickCount64() < until) {
        if (!turn(third)) {
            return false;
        }
        standing = ask_standing(third);
    }
    dock_round_report_small(DOCK_FACT_VALUE_U4_IN, standing.state);
    const bool is_in = dock_round_judge_known(round, DOCK_FACT_ANSWER_U3_IN, standing.is_in);
    if (!dock_round_judge_known(round, DOCK_FACT_ANSWER_U4_IN, standing.state == STATE_SIGNED_IN) ||
        !is_in || !may_ask(third)) {
        return false;
    }
    report_yes_or_no(DOCK_FACT_VALUE_U5_IN, ask_user(third, DOCK_ENTRY_U5));
    if (!may_ask(third)) {
        return false;
    }
    report_yes_or_no(DOCK_FACT_VALUE_U7, ask_user(third, DOCK_ENTRY_U7));
    if (!round->has_folder) {
        // A3 lies above A13, and only its answer supports it.
        dock_report_word(DOCK_FACT_VALUE_A13, "not-asked");
        return true;
    }
    if (!may_ask(third)) {
        return false;
    }
    report_yes_or_no(DOCK_FACT_VALUE_A13, ask_user(third, DOCK_ENTRY_A13));
    return true;
}

static bool has_app(struct third *third, uint32_t app) {
    return dock_round_is_yes(dock_round_call(&third->round, DOCK_ENTRY_U10, app, 0U, 0U));
}

// Asks for the known app's name. The length is 0 while the client knows nothing about the app.
static uint32_t ask_name(struct third *third, char name[APP_NAME_SIZE]) {
    return (uint32_t)dock_round_call_with_four(&third->round, DOCK_ENTRY_I2, KNOWN_APP,
                                               dock_round_number_of(NAME_KEY),
                                               dock_round_number_of(name), APP_NAME_SIZE);
}

// Waits until the client has information on the known app and no message about licenses has come
// for a while. False when something ended the round.
static bool await_licenses(struct third *third) {
    char name[APP_NAME_SIZE] = "";
    const ULONGLONG until = begin_wait(third, third->round.host->limits->licenses);
    uint32_t length = ask_name(third, name);
    bool rests = false;
    while (!(rests && length != 0U) && GetTickCount64() < until) {
        if (!turn(third)) {
            SecureZeroMemory(name, sizeof name);
            return false;
        }
        if (length == 0U) {
            length = ask_name(third, name);
        }
        rests = GetTickCount64() - third->licenses_moved >= LICENSES_REST;
    }
    report_yes_or_no(DOCK_FACT_LICENSES_REST, rests);
    const char *verdict = "open";
    if (length != 0U) {
        verdict = strncmp(name, KNOWN_NAME, sizeof name) == 0 ? "expected" : "unexpected";
    }
    dock_report_word(DOCK_FACT_ANSWER_I2, verdict);
    SecureZeroMemory(name, sizeof name);
    return true;
}

// Compares the list of the account's apps with what U10 says. Nothing of the list, not even its
// length, is reported.
static bool judge_list(struct third *third, const uint32_t apps[APPS_MAX], uint32_t count) {
    bool holds_known = false;
    for (uint32_t index = 0U; index < count; index++) {
        if (apps[index] == KNOWN_APP) {
            holds_known = true;
        }
    }
    dock_report_word(DOCK_FACT_ANSWER_U11_KNOWN, holds_known ? "expected" : "unexpected");
    // Each of the three is asked, so that a wrong answer leaves no doubt about the others.
    const uint32_t places[] = {0U, count / 2U, count - 1U};
    bool all = true;
    for (size_t index = 0; index < sizeof places / sizeof places[0]; index++) {
        if (!may_ask(third)) {
            return false;
        }
        if (!has_app(third, apps[places[index]])) {
            all = false;
        }
    }
    return dock_round_judge_known(&third->round, DOCK_FACT_ANSWER_U10_LIST, all);
}

// U11 counts without a list, and has to come to the same number with one.
static bool ask_list(struct third *third) {
    static uint32_t apps[APPS_MAX];
    struct dock_round *round = &third->round;
    const uint32_t count = (uint32_t)dock_round_call(round, DOCK_ENTRY_U11, 0U, 0U, LIST_FLAG);
    if (count > APPS_MAX) {
        // More than the list holds, so nothing can be compared, and what is not confirmed ends the
        // round. It does not refute the entry.
        return dock_round_judge_expected(round, DOCK_FACT_ANSWER_U11, false);
    }
    if (count == 0U) {
        return dock_round_judge_known(round, DOCK_FACT_ANSWER_U11, false);
    }
    if (!may_ask(third)) {
        return false;
    }
    const uint32_t listed = (uint32_t)dock_round_call(
        round, DOCK_ENTRY_U11, dock_round_number_of(apps), APPS_MAX, LIST_FLAG);
    bool right = dock_round_judge_known(round, DOCK_FACT_ANSWER_U11, listed == count);
    if (right) {
        right = judge_list(third, apps, count);
    }
    SecureZeroMemory(apps, sizeof apps);
    return right;
}

// Whether the ID of an individual account stands at a place of B2, by its upper half alone.
static bool is_owner_at(const unsigned char *state, size_t offset) {
    uint64_t owner = 0U;
    memcpy(&owner, state + offset, sizeof owner);
    const bool is_owner = owner >> 32U == DOCK_ACCOUNT_KIND;
    SecureZeroMemory(&owner, sizeof owner);
    return is_owner;
}

// A1 for the known app. The layout of its block is the most doubtful one of the record, so what it
// says is written down and ends nothing. False when the step may not ask any more.
static bool ask_app_state(struct third *third) {
    if (!third->round.has_folder) {
        dock_report_word(DOCK_FACT_ANSWER_A1, "open");
        return true;
    }
    if (!may_ask(third)) {
        return false;
    }
    unsigned char state[APP_STATE_SIZE] = {0U};
    const bool given = dock_round_is_yes(
        dock_round_call(&third->round, DOCK_ENTRY_A1, KNOWN_APP, dock_round_number_of(state), 0U));
    uint32_t flags = 0U;
    memcpy(&flags, state + FLAGS_OFFSET, sizeof flags);
    dock_report_word(DOCK_FACT_ANSWER_A1,
                     given && (flags & FLAG_OWNED) != 0U ? "expected" : "unexpected");
    const bool is_early = is_owner_at(state, OWNER_OFFSET);
    const bool is_aligned = is_owner_at(state, ALIGNED_OWNER_OFFSET);
    const char *layout = is_aligned ? "place-16" : "neither";
    if (is_early) {
        layout = is_aligned ? "both" : "place-12";
    }
    dock_report_word(DOCK_FACT_LAYOUT_A1, layout);
    SecureZeroMemory(state, sizeof state);
    return true;
}

// The step "licenses". What the client says about the known app is only written down, since nobody
// has confirmed that every account holds it. The answers that need no such guess judge the
// positions.
static bool ask_licenses(void *context) {
    struct third *third = context;
    struct dock_round *round = &third->round;
    if (!await_licenses(third) || !may_ask(third)) {
        return false;
    }
    dock_report_word(DOCK_FACT_ANSWER_U10_KNOWN,
                     has_app(third, KNOWN_APP) ? "expected" : "unexpected");
    if (!may_ask(third)) {
        return false;
    }
    bool is_refused = true;
    if (has_app(third, NO_APP)) {
        is_refused = false;
    }
    if (!dock_round_judge_known(round, DOCK_FACT_ANSWER_U10_OTHER, is_refused) || !may_ask(third) ||
        !ask_list(third)) {
        return false;
    }
    return ask_app_state(third);
}

// How long an undecided sign-in may take once the session ends. The process has limits->sign_off
// from that moment on: a quarter for this, half for U19 and its wait, and so a quarter at least for
// the shutdown.
static DWORD settle_share(const struct third *third) {
    return third->round.host->limits->sign_off / 4U;
}

// When U19 and its wait have to be over, in milliseconds after the session's end. Asked right
// before U19: when the session has ended by then, their half begins now, but no later than the
// quarter before it is over.
static DWORD sign_off_share(const struct third *third) {
    const DWORD passed = dock_watch_since_end(third->round.watch);
    const DWORD settling = settle_share(third);
    return (passed < settling ? passed : settling) + (third->round.host->limits->sign_off / 2U);
}

// Whether a wait of the way out is over: at its limit, or share milliseconds after the session's
// end.
static bool is_over(struct third *third, ULONGLONG until, DWORD share) {
    if (GetTickCount64() >= until) {
        return true;
    }
    if (!dock_round_ends(&third->round)) {
        return false;
    }
    return dock_watch_since_end(third->round.watch) >= share;
}

// Asks U3 and U4 until they say plainly whether somebody is signed in, and gives what they said
// last. Whatever ended the round, the answer to the sign-in may still be on its way, and then the
// account would be signed in a moment after the client was left. With a no and a state of 0, 1 or 2
// none is, and to go on waiting would only let the client begin one. But what made the two say so,
// Steam's no or the end of the connection, also waits in the queue, and its number has to be read.
// So such a no counts when it still stands after one more turn.
static struct standing settle(struct third *third) {
    const ULONGLONG until = GetTickCount64() + third->round.host->limits->settle;
    struct standing standing = ask_standing(third);
    bool was_nobody = false;
    while (!is_signed_in(standing) && !(was_nobody && is_nobody(standing)) &&
           !is_over(third, until, settle_share(third))) {
        was_nobody = is_nobody(standing);
        (void)turn(third);
        standing = ask_standing(third);
    }
    return standing;
}

// Waits after U19 until U3 and U4 say that nobody is signed in, and gives what they said last. No
// message cuts this short: the end of the connection is what it waits for.
static struct standing await_sign_off(struct third *third, DWORD share) {
    const ULONGLONG until = GetTickCount64() + third->round.host->limits->sign_off_try;
    for (;;) {
        (void)turn(third);
        const struct standing standing = ask_standing(third);
        if (is_nobody(standing) || is_over(third, until, share)) {
            return standing;
        }
    }
}

// The step "sign-off", the only place with U19. Every way out leads here once U2 was called: after
// a complete sign-in, a refusal, also one by U2 itself, no answer in time, a wrong message, a step
// without time, and the end of the session.
static bool sign_off(void *context) {
    struct third *third = context;
    struct dock_round *round = &third->round;

    third->is_leaving = true;
    const struct standing before = settle(third);
    dock_report_word(DOCK_FACT_LATER_END, "none");
    // The step "signed-in" judged these two if the round got there. Otherwise a no settles nothing.
    dock_round_report_small(DOCK_FACT_VALUE_U4_IN, before.state);
    dock_report_word(DOCK_FACT_ANSWER_U3_IN, before.is_in ? "passed" : "open");
    dock_report_word(DOCK_FACT_ANSWER_U4_IN, before.state == STATE_SIGNED_IN ? "passed" : "open");
    if (!is_signed_in(before)) {
        dock_report_word(DOCK_FACT_SIGN_OFF, "left-out");
        if (round->code == DOCK_EXIT_OK && !dock_round_ends(round)) {
            // Everything before went through, and now the two do not say any more that somebody is
            // signed in.
            dock_round_report_small(DOCK_FACT_VALUE_U4_OFF, before.state);
            (void)dock_round_judge_expected(round, DOCK_FACT_ANSWER_U3_OFF, false);
        }
        return false;
    }

    const DWORD share = sign_off_share(third);
    third->phase = PHASE_SIGNED_OFF;
    (void)dock_round_call(round, DOCK_ENTRY_U19, 0U, 0U, 0U);
    const struct standing after = await_sign_off(third, share);
    dock_report_word(DOCK_FACT_SIGN_OFF, is_nobody(after) ? "whole" : "part");
    dock_round_report_small(DOCK_FACT_VALUE_U4_OFF, after.state);
    bool is_out = true;
    if (after.is_in) {
        is_out = false;
    }
    (void)dock_round_judge_known(round, DOCK_FACT_ANSWER_U3_OFF, is_out);
    if (after.state != 0U && after.state <= STATE_NOBODY) {
        dock_report_word(DOCK_FACT_ANSWER_U4_OFF, "unexpected");
        return is_out;
    }
    if (!dock_round_judge_known(round, DOCK_FACT_ANSWER_U4_OFF, after.state == 0U)) {
        return false;
    }
    return is_out;
}

// What the messages since T4 say about the block and the sizes, once all of them are in.
static void report_messages(const struct third *third) {
    dock_report_word(DOCK_FACT_ANSWER_B1_IN, third->any_message ? "passed" : "open");
    if (third->has_other_size) {
        dock_report_id(DOCK_FACT_SIZE_EVENT_IN, dock_round_event_id(third->other_size));
        dock_report_word(DOCK_FACT_ANSWER_SIZES_IN, "unexpected");
        return;
    }
    dock_report_word(DOCK_FACT_ANSWER_SIZES_IN, third->any_known ? "passed" : "open");
    dock_report_word(DOCK_FACT_SIZE_EVENT_IN, "none");
}

enum dock_exit dock_third_round_run(const struct dock_host *host, struct dock_watch *watch,
                                    const struct dock_third_round *arguments) {
    const struct dock_round_setup setup = {
        .library = arguments->library,
        .client_folder = arguments->client_folder,
        .build = arguments->build,
        // Signed in, the client may tell Steam this name, so it is the one that Paneport's own
        // service uses.
        .computer_name = "Paneport (iPhone)",
        .entries = DOCK_ENTRIES,
    };
    struct third third = {.wipe = arguments->wipe, .secrets = arguments->secrets};
    struct dock_round *round = &third.round;
    dock_round_start(round, host, watch, &setup);

    // T4: every answer has to be right in this process. Among them are the build of the client and
    // the name that U22 gives back, which stands above the positions of U1, U2 and U19.
    const bool is_known = dock_round_ask_known(round);
    // From here on the round asks in loops, and a report has a limit of lines. And somebody may be
    // signed in, whom only an orderly end signs off: a call that got too little time because the
    // ones before it were slow would let the watch end the process.
    round->calls_once = true;
    round->shares_time = false;

    if (is_known && !dock_round_ends(round) &&
        dock_round_step(round, "sign-in", DOCK_FACT_TIME_SIGN_IN, sign_in, &third) &&
        !dock_round_ends(round) &&
        dock_round_step(round, "signed-in", DOCK_FACT_TIME_SIGNED_IN, confirm_sign_in, &third) &&
        !dock_round_ends(round) && arguments->mode == DOCK_THIRD_LICENSES) {
        (void)dock_round_step(round, "licenses", DOCK_FACT_TIME_LICENSES, ask_licenses, &third);
    }

    // The way out, whatever happened. No call of the library follows before the token is gone.
    forget_in_round(&third, "before-u1");
    if (third.is_started) {
        (void)dock_round_step(round, "sign-off", DOCK_FACT_TIME_SIGN_OFF, sign_off, &third);
    } else {
        dock_report_word(DOCK_FACT_SIGN_OFF, "left-out");
    }
    if (third.is_served) {
        report_messages(&third);
    }
    dock_round_shut_down(round);
    return dock_round_result(round);
}
