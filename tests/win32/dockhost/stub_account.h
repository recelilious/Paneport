// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The part of the stub client that plays a session with an account, for the mode --third-round
// (stub_account.c). It stands on the session without one (stub_session.c), which it changes only in
// a run of that mode, so that the cases of the second round keep every line of their output.

#ifndef PP_STUB_ACCOUNT_H
#define PP_STUB_ACCOUNT_H

#include <stdbool.h>
#include <stdint.h>

#include "stub_session.h"

// Puts the functions of the account into the tables. Every other entry, above all those that the
// interface record says must never be called, leads to a function that names itself and ends the
// process with PP_STUB_OWN_CODE.
void pp_stub_account_fill(struct pp_stub_object *user, struct pp_stub_object *app_manager,
                          struct pp_stub_object *app_info);

// Whether U2 was called, from which moment on U3, U4 and U5 answer for the account.
bool pp_stub_account_has_begun(void);
bool pp_stub_account_is_in(void);
uint32_t pp_stub_account_state(void);

// Whether a function says that it is called. One that is asked in a loop does so once after U2 and
// once after U19, since nobody knows how many turns a wait takes.
bool pp_stub_account_says(const char *id);

// The client got a turn, the one with this number.
void pp_stub_account_turn(unsigned turn);

// Gives the next message of the account, or none.
bool pp_stub_account_message(struct pp_stub_message *message);

// Says at C12 whether the texts that the caller gave to U1 are gone.
void pp_stub_account_release(void);

#endif
