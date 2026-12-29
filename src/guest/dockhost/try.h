// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The modes of the device test build, which make the rounds of the interface record on a real
// client (docs/design/dock-host.md section 10):
//
// - --try, the harmless first round (section 7.5): it checks the library, loads it, gets a client
//   object, shuts it down, waits, and ends the process.
// - --second-round, a session without an account (section 7.6, second_round.h).
// - --third-round, a session with the player's own account (section 7.7, third_round.h).
//
// The first two never ask for the token, so none is in the process. The third takes it, and asks
// for the event of the session's end as dock_run does. What a round finds out goes to the standard
// output (report.h).
//
// Nobody knows the hash of the library before the phone has unpacked the verified packages, so in
// these modes alone the app gives the size and the hash, from the verified package. The file is
// checked against them as against a record, and the candidate port (candidate.h) says how to call
// it.
//
// The program that ships does not hold this file: there each mode is a wrong argument.
// eng/mac/build-dockhost.sh checks that.

#ifndef DOCK_TRY_H
#define DOCK_TRY_H

#include <stdbool.h>
#include <stdint.h>
#include <wchar.h>

#include "exit_codes.h"
#include "sha256.h"
#include "steps.h"
#include "third_round.h"
#include "token.h"

// Whether --try, --second-round or --third-round is among the arguments, so that the run is not
// dock_run's.
bool dock_try_wanted(int argc, wchar_t *const *argv);

enum dock_try_mode {
    DOCK_TRY_NONE,
    DOCK_TRY_FIRST,
    DOCK_TRY_SECOND,
    DOCK_TRY_THIRD,
};

struct dock_try_arguments {
    enum dock_try_mode mode;
    // Only in the third round. has_wipe is set when --wipe was given.
    enum dock_third_mode third;
    enum dock_third_wipe wipe;
    bool has_wipe;
    const wchar_t *client_folder;
    // What the library has to be, above 0.
    uint64_t size;
    uint8_t sha256[DOCK_SHA256_SIZE];
    // The number of the client's build, above 0, in the second and the third round. The first has
    // none.
    uint64_t build;
};

// Reads the arguments of a mode in any order: --try --client <folder> --library <size>:<64
// lowercase hexadecimal digits>, or --second-round with the same two and --build <number>, or
// --third-round sign-in with the same three, or --third-round licenses with these and --wipe
// after-u1 or --wipe after-answer. False when one is unknown, repeated, missing or malformed. --app
// and --prepare are unknown here, --build is wrong beside --try, and --wipe with any other mode.
bool dock_try_read(int argc, wchar_t *const *argv, struct dock_try_arguments *arguments);

// Runs the mode and ends the process as dock_run does, with DOCK_EXIT_TRY_DONE when everything
// went through. It returns the code in the same cases as dock_run. Of the host it uses the limits
// and the observer, whose step it never calls, and for the third round the two ports to the token
// and to the session's end. In the first two the token's buffer stays empty and is only what is
// overwritten at the end.
enum dock_exit dock_try_run(const struct dock_host *host, struct dock_token *token, int argc,
                            wchar_t *const *argv);

#endif
