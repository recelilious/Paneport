// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The steps of the Dock host, in their fixed order (docs/design/dock-host.md section 4.3).

#ifndef DOCK_STEPS_H
#define DOCK_STEPS_H

#include <wchar.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "exit_codes.h"
#include "observer.h"
#include "records.h"
#include "session_end.h"
#include "token.h"

// How long each step may take, in milliseconds. The watch holds these limits.
struct dock_limits {
    // The check and the load of the library, and getting a client object.
    DWORD library;
    DWORD sign_in;
    DWORD license;
    DWORD prepare;
    DWORD launch;
    // The sign-off and the shutting down of the client object together, and everything that is left
    // once the session ends. Wine gives the process 5 s then (session_end.h).
    DWORD sign_off;
    // Each call of a round of try.h.
    DWORD try_round;
    // The questions to Windows at the end of a round of try.h.
    DWORD try_end;
    // The second round from its first session on, and the same part of the third. Its calls have
    // try_round each.
    DWORD second_round;
    // The third round: how long U3 and U4 may take to follow a complete sign-in, and once more
    // before the sign-off while they are undecided; how long the client may take to learn about the
    // account's licenses; and how long the sign-off may take while the session goes on, so that the
    // round can tell how long it really takes.
    DWORD settle;
    DWORD licenses;
    DWORD sign_off_try;
    // How long the first round waits after the shutdown, to see whether the process lives on.
    DWORD try_wait;
};

// The limits of the program that ships.
extern const struct dock_limits dock_product_limits;

// What the steps stand on. The program that ships and the test build differ only in this.
struct dock_host {
    dock_token_take take_token;
    // Asked once, before the token. Of the modes of try.h only --third-round asks, since the others
    // have neither a token nor an account to sign off.
    dock_session_end_take take_session_end;
    const struct dock_record_table *records;
    const struct dock_limits *limits;
    // NULL in the program that ships.
    const struct dock_observer *observer;
};

// Runs the steps with the arguments of the process and ends the process with the exit code
// (dock_watch_finish). It returns the code only when the arguments are wrong or Windows refuses
// what comes before the first step; no library was loaded then, and the token was not asked for.
// The token's buffer is zero in either case.
enum dock_exit dock_run(const struct dock_host *host, struct dock_token *token, int argc,
                        wchar_t *const *argv);

#endif
