// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The mode --try of the device test build: the harmless first round of the interface record on a
// real client (docs/design/dock-host.md sections 7.5 and 10). It checks the library, loads it, gets
// a client object, shuts it down, waits, and ends the process. It never asks for the token, so none
// is in the process. What it finds out goes to the standard output (report.h).
//
// Nobody knows the hash of the library before the phone has unpacked the verified packages, so in
// this mode alone the app gives the size and the hash, from the verified package. The file is
// checked against them as against a record, and the candidate port (candidate.h) says how to call
// it.
//
// The program that ships does not hold this file: there --try is a wrong argument.
// eng/mac/build-dockhost.sh checks that.

#ifndef DOCK_TRY_H
#define DOCK_TRY_H

#include <stdbool.h>
#include <stdint.h>
#include <wchar.h>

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
// and the observer, whose step it never calls. The token's buffer, which stays empty, is only what
// is overwritten at the end.
enum dock_exit dock_try_run(const struct dock_host *host, struct dock_token *token, int argc,
                            wchar_t *const *argv);

#endif
