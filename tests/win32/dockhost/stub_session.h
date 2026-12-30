// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The part of the stub client that plays a session without an account, for the mode --second-round
// (stub_session.c). stub_client.c fills its object's table with it and hands it the two exports for
// messages. The third round has the same session, and stub_account.c adds the account to it.

#ifndef PP_STUB_SESSION_H
#define PP_STUB_SESSION_H

#include <stdbool.h>
#include <stdint.h>

// More entries than the highest position that the interface record names for any of its interfaces.
#define PP_STUB_TABLE_ENTRIES 300U

struct pp_stub_object {
    // Points at entries, or at a copy of them.
    const uintptr_t *table;
    uintptr_t entries[PP_STUB_TABLE_ENTRIES];
};

// The block of a message, as the caller reads it.
struct pp_stub_message {
    uint32_t user;
    uint32_t number;
    uint64_t data;
    uint32_t size;
};

// Whether the case's scenario is this one.
bool pp_stub_plays(const char *name);

// Ends the session, as the Wine fork does when the title quits or the player stops (stub_client.c).
void pp_stub_end_session(void);

// What every function does first: it says that it was called, on what, and whether rest, which is
// what has to be 0 in the call, is 0.
void pp_stub_enter(const char *id, bool on_object, uint64_t rest);

// An answer of one byte and one of 32 bits, with noise in the rest of the register.
uint64_t pp_stub_yes_or_no(bool yes);
uint64_t pp_stub_half(uint32_t number);

// The objects of the session, and whether an entry of a table is one that no step names.
const void *pp_stub_session_user(void);
const void *pp_stub_session_app_manager(void);
const void *pp_stub_session_app_info(void);
bool pp_stub_session_is_stray(uintptr_t entry);

// Puts the session's functions into the table of the client object, which is what they expect as
// their first argument.
void pp_stub_session_fill(uintptr_t *table, const void *object);

// Whether a session was made whose pipe is not closed yet.
bool pp_stub_session_is_open(void);

// The two exports for messages while a session is open.
uint64_t pp_stub_session_message(uint64_t pipe, void *block, uint64_t third, uint64_t fourth);
void pp_stub_session_message_done(uint64_t pipe, uint64_t second, uint64_t third, uint64_t fourth);

#endif
