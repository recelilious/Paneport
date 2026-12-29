// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What the second and the third round share (second_round.h, third_round.h): the way to a function
// of the client's library, the verdict on an answer, the fetching of messages, step T4 of the
// interface record (docs/design/dock-interfaces.md section 14.3), and the shutdown.
//
// A function of an object is called through its entry in round_entries.h or account_entries.h and
// in no other way, and only after the guard passed the object. Every answer is compared with the
// one that the record names, and the first other answer ends the round: the caller then goes to the
// shutdown and calls nothing else.
//
// Only the device test build holds this file.

#ifndef DOCK_ROUND_H
#define DOCK_ROUND_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <wchar.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "account_entries.h"
#include "candidate.h"
#include "client_port.h"
#include "exit_codes.h"
#include "report.h"
#include "round_entries.h"
#include "steps.h"
#include "watch.h"

// The interfaces, each of which is an object of the library.
enum dock_holder {
    DOCK_HOLDER_CLIENT,
    DOCK_HOLDER_UTILITIES,
    DOCK_HOLDER_USER,
    DOCK_HOLDER_APP_MANAGER,
    DOCK_HOLDER_APP_INFO,
    // Only fetched. No round calls one of its functions.
    DOCK_HOLDER_CLOUD,
    DOCK_HOLDERS,
};

// The functions that a round can call: those of T4 first, and behind them those that need an
// account.
#define DOCK_ENTRY_NAME(id, holder, position) DOCK_ENTRY_##id,
enum dock_entry {
    DOCK_ROUND_ENTRIES(DOCK_ENTRY_NAME) DOCK_ACCOUNT_ENTRIES(DOCK_ENTRY_NAME) DOCK_ENTRIES,
};

// How many of them are those of T4.
#define DOCK_ENTRY_BYTE(id, holder, position) char id;
struct dock_entries_of_t4 {
    DOCK_ROUND_ENTRIES(DOCK_ENTRY_BYTE)
};
#define DOCK_ENTRIES_OF_T4 (sizeof(struct dock_entries_of_t4))

#define DOCK_EVENT_NAME(id, number, size, other_size) DOCK_EVENT_##id,
enum dock_event {
    DOCK_ROUND_EVENTS(DOCK_EVENT_NAME)
    // A message whose number the record does not name.
    DOCK_EVENT_UNKNOWN,
};

// The room for a path of the library with its zero.
#define DOCK_ROUND_PATH_SIZE 1024U

struct dock_round {
    const struct dock_host *host;
    struct dock_watch *watch;
    struct dock_client client;
    // The client's folder, in the form in which two paths are compared.
    wchar_t folder[DOCK_ROUND_PATH_SIZE];
    uint64_t build;
    // What U21 sets and U22 has to give back.
    const char *computer_name;
    // How many entries this round may call, from the first one on. The guard checks an object's
    // table up to the highest position among them.
    size_t entries;
    struct {
        void *object;
        const uintptr_t *table;
    } interfaces[DOCK_HOLDERS];
    uint32_t user;
    uint32_t pipe;
    // When the calls of this part of the round have to be over, by GetTickCount64.
    ULONGLONG deadline;
    // DOCK_EXIT_OK until something ends the round.
    enum dock_exit code;
    // The answers that support the functions of the shutdown came.
    bool has_session;
    // A3 was asked, and gave the client's folder.
    bool has_folder;
    // The session of the app ends, and with it the round. The token was overwritten.
    bool ending;
    // Whether the line "call" comes only once in each step, for a round that asks in a loop.
    bool calls_once;
    bool called[DOCK_ENTRIES + DOCK_CANDIDATE_EXPORTS];
};

// What a round is made from. The library is loaded, client_folder is the one of the arguments, and
// build is the number of the client's build that Valve's manifest names.
struct dock_round_setup {
    HMODULE library;
    const wchar_t *client_folder;
    uint64_t build;
    const char *computer_name;
    // DOCK_ENTRIES_OF_T4, or DOCK_ENTRIES for a round with an account.
    size_t entries;
};

void dock_round_start(struct dock_round *round, const struct dock_host *host,
                      struct dock_watch *watch, const struct dock_round_setup *setup);

// Goes through step T4 without its shutdown: the steps "exports" to "answers". True when every
// answer was the one that lets the round go on.
bool dock_round_ask_known(struct dock_round *round);

// Runs one step and reports its name and its time. Returns what the step returns.
typedef bool (*dock_round_step_function)(void *context);
bool dock_round_step(struct dock_round *round, const char *name, enum dock_fact time,
                     dock_round_step_function step, void *context);

// Releases the user, closes the pipe and ends the client (C12, C13, C1), when this run had the
// answers that support these three. Otherwise it calls nothing.
void dock_round_shut_down(struct dock_round *round);

// The code of the round: that of what ended it, DOCK_EXIT_OK when the session ended first, or
// DOCK_EXIT_TRY_DONE, and then it reports that nothing ended it.
enum dock_exit dock_round_result(const struct dock_round *round);

// Gives the calls that follow milliseconds together, and room for one call that begins at the end
// of that time. Each has its own limit too, which the watch holds.
void dock_round_give_time(struct dock_round *round, DWORD milliseconds);

// Pauses, and says whether the session of the app ends. Once it does, a pause is only a short
// sleep.
bool dock_round_pause(struct dock_round *round, DWORD milliseconds);

// Whether the session ends, without a pause.
bool dock_round_ends(struct dock_round *round);

// Calls the function of an entry, with the object as its first argument. What it does not take has
// to be 0. An entry that the round may not call, or whose object the guard did not pass, ends the
// process with DOCK_EXIT_INTERNAL, and nothing is called.
uint64_t dock_round_call(struct dock_round *round, enum dock_entry entry, uint64_t first,
                         uint64_t second, uint64_t third);

// The same for I2, the one function that takes four arguments after the object.
uint64_t dock_round_call_with_four(struct dock_round *round, enum dock_entry entry, uint64_t first,
                                   uint64_t second, uint64_t third, uint64_t fourth);

uint64_t dock_round_number_of(const void *address);

// The first byte of an answer of one byte, which is all that counts of it.
bool dock_round_is_yes(uint64_t answer);
bool dock_round_is_no(uint64_t answer);

// Ends the round at an entry, which the report names. The first end counts. When the session ended
// before, that is the end, and the entry changes nothing.
void dock_round_end_at(struct dock_round *round, const char *entry, enum dock_exit code);

// The verdict on an answer that the record knows, "passed" or "refuted", or that it only expects,
// "expected" or "unexpected". A wrong one ends the round with DOCK_EXIT_TRY_ANSWER. Each returns
// right.
bool dock_round_judge_known(struct dock_round *round, enum dock_fact fact, bool right);
bool dock_round_judge_expected(struct dock_round *round, enum dock_fact fact, bool right);

// Reports a number up to 255, and "other" for a larger one, which may be a part of anything.
void dock_round_report_small(enum dock_fact fact, uint32_t value);

// B1 of the record, the block of a message.
struct dock_block {
    uint32_t user;
    uint32_t event;
    uint64_t data;
    uint32_t size;
    uint32_t unused;
};
_Static_assert(sizeof(struct dock_block) == 24U, "the size of B1 in the record");

enum dock_fetch {
    DOCK_FETCH_DONE,
    // There are more messages than one turn takes.
    DOCK_FETCH_TOO_MANY,
    // The library wrote more than the block has.
    DOCK_FETCH_OVERRUN,
    // The function that takes the messages wants no more.
    DOCK_FETCH_STOPPED,
};

// Takes one message, whose data is there only until it returns. False when it wants no more; the
// message is then not given back, since the round ends.
typedef bool (*dock_round_take)(void *context, const struct dock_block *block,
                                enum dock_event event);

// Fetches the messages of one turn, at most 1,000. With to_the_end one more question shows whether
// there are more, and then the answer is DOCK_FETCH_TOO_MANY; without it the rest is left for the
// next turn.
enum dock_fetch dock_round_fetch(struct dock_round *round, bool to_the_end, dock_round_take take,
                                 void *context);

// Whether the message's data can be read in its whole size, and whether that size is one that the
// record gives the event. An unknown event has any size.
bool dock_round_is_readable(const struct dock_block *block);
bool dock_round_has_size(const struct dock_block *block, enum dock_event event);

// The event's ID in the record.
const char *dock_round_event_id(enum dock_event event);

#endif
