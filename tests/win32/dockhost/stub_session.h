// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The part of the stub client that plays a session without an account, for the mode --second-round
// (stub_session.c). stub_client.c fills its object's table with it and hands it the two exports for
// messages.

#ifndef PP_STUB_SESSION_H
#define PP_STUB_SESSION_H

#include <stdbool.h>
#include <stdint.h>

// Puts the session's functions into the table of the client object, which is what they expect as
// their first argument.
void pp_stub_session_fill(uintptr_t *table, const void *object);

// Whether a session was made whose pipe is not closed yet.
bool pp_stub_session_is_open(void);

// The two exports for messages while a session is open.
uint64_t pp_stub_session_message(uint64_t pipe, void *block, uint64_t third, uint64_t fourth);
void pp_stub_session_message_done(uint64_t pipe, uint64_t second, uint64_t third, uint64_t fourth);

#endif
