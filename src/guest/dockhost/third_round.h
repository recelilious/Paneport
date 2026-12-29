// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The third round of the device test build: steps T6 and T7 of the interface record
// (docs/design/dock-interfaces.md section 14.4), which sign the player's own account in through the
// client's library, ask it a few questions and sign it off again (docs/design/dock-host.md section
// 7.7). This is the one part of the test build that has a token, and it touches a real account at
// Steam, so its whole order stands in one place, third_round.c, from the first call to the last.
//
// It is reached through try.h alone, runs only when a person asked for it, and the program that
// ships does not hold it.

#ifndef DOCK_THIRD_ROUND_H
#define DOCK_THIRD_ROUND_H

#include <stdint.h>
#include <wchar.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "exit_codes.h"
#include "payload.h"
#include "steps.h"
#include "token.h"
#include "watch.h"

// How far the round goes.
enum dock_third_mode {
    // T6: signs in and off.
    DOCK_THIRD_SIGN_IN,
    // T7: the same, and in between what the client says about licenses.
    DOCK_THIRD_LICENSES,
};

// When the token's buffer is overwritten. Nobody knows whether the library copies the texts of U1
// or keeps their address, and only these two ways one after the other can tell.
enum dock_third_wipe {
    // Once the answer to the sign-in is there, which works in either case.
    DOCK_WIPE_AFTER_ANSWER,
    // Right after U1.
    DOCK_WIPE_AFTER_U1,
};

// The secrets of the round. The texts lie in the token's buffer, of which there is no copy, so that
// the watch overwrites all of them with it. The account's ID lies in the token too and is read out
// only for the call that takes it.
struct dock_third_secrets {
    struct dock_token *token;
    struct dock_sign_in texts;
};

struct dock_third_round {
    HMODULE library;
    const wchar_t *client_folder;
    uint64_t build;
    enum dock_third_mode mode;
    enum dock_third_wipe wipe;
    const struct dock_third_secrets *secrets;
};

// The step "token": takes the token once and finds the texts in it, and that it holds an ID. It
// comes before the library is loaded, so that no code of Valve's runs while the token is still on
// its way. Returns DOCK_EXIT_OK, also when the session ends, which the caller has to look at;
// DOCK_EXIT_NO_TOKEN; or DOCK_EXIT_INTERNAL for a token that did not come whole. The buffer is zero
// unless it is there.
enum dock_exit dock_third_round_take_token(const struct dock_host *host, struct dock_watch *watch,
                                           struct dock_token *token,
                                           struct dock_third_secrets *secrets);

// Overwrites the token before anything of the library was called, for a round that ends there.
void dock_third_round_forget(struct dock_watch *watch, const struct dock_third_secrets *secrets);

// Goes through the round and reports it. The secrets are gone when it returns. Returns
// DOCK_EXIT_TRY_DONE when all of it went through, DOCK_EXIT_TRY_ANSWER or
// DOCK_EXIT_CLIENT_INTERFACE as the second round does, DOCK_EXIT_SIGN_IN when Steam refused or
// ended the sign-in, DOCK_EXIT_SIGN_IN_TIMEOUT when it did not answer, DOCK_EXIT_TRY_TIMEOUT when a
// step had no time left for its next call, and DOCK_EXIT_OK when the session ended. The watch ends
// the process when a call takes too long, and 4 s after the session's end.
enum dock_exit dock_third_round_run(const struct dock_host *host, struct dock_watch *watch,
                                    const struct dock_third_round *arguments);

#endif
