// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The mode --try of the device test build: the harmless first round of a record's facts on a real
// client (docs/design/dock-host.md sections 7.1 and 10). It checks the library, loads it, gets a
// client object and shuts it down. It never asks for the token, so none is in the process.
//
// Nobody knows the hash of the library before the phone has unpacked the verified packages, so in
// this mode alone the app gives the size and the hash, from the verified package. The file is
// checked against them as against a record, and the candidate says how to call it.
//
// The program that ships does not hold this file: there --try is a wrong argument.
// eng/mac/build-dockhost.sh checks that.

#ifndef DOCK_TRY_H
#define DOCK_TRY_H

#include <stdbool.h>
#include <stdint.h>
#include <wchar.h>

#include "client_port.h"
#include "exit_codes.h"
#include "sha256.h"
#include "steps.h"
#include "token.h"

// Whether --try is among the arguments, so that the run is this mode's and not dock_run's.
bool dock_try_wanted(int argc, wchar_t *const *argv);

struct dock_try_arguments {
    const wchar_t *client_folder;
    // What the library has to be, above 0.
    uint64_t size;
    uint8_t sha256[DOCK_SHA256_SIZE];
};

// Reads the arguments of the mode, --try --client <folder> --library <size>:<64 lowercase
// hexadecimal digits> in any order. False when one is unknown, repeated, missing or malformed, and
// --app and --prepare are unknown here.
bool dock_try_read(int argc, wchar_t *const *argv, struct dock_try_arguments *arguments);

// Runs the mode and ends the process as dock_run does, with DOCK_EXIT_TRY_DONE when everything
// went through. It returns the code in the same cases as dock_run. Of the host it uses the limits
// and the observer. candidate is the port that is tried, NULL when there is none, and then every
// library is refused before it is loaded. The token's buffer, which stays empty, is only what the
// watch overwrites at the end.
enum dock_exit dock_try_run(const struct dock_host *host, const struct dock_client_port *candidate,
                            struct dock_token *token, int argc, wchar_t *const *argv);

#endif
