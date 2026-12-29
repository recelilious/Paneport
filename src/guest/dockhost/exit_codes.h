// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The exit codes of dockhost.exe, which are its only report (docs/design/dock-host.md section 6).
// The app maps each to a message for the player, so a number never changes its meaning. A program
// that crashes keeps the NTSTATUS code of its exception.

#ifndef DOCK_EXIT_CODES_H
#define DOCK_EXIT_CODES_H

enum dock_exit {
    // The title ran and ended, or the session did, which the app or the title decided.
    DOCK_EXIT_OK = 0,
    // An argument is missing or malformed.
    DOCK_EXIT_ARGUMENTS = 64,
    // The host had no token.
    DOCK_EXIT_NO_TOKEN = 65,
    // The client's library is not there or cannot be read.
    DOCK_EXIT_CLIENT_MISSING = 66,
    // The library matches no record.
    DOCK_EXIT_CLIENT_UNKNOWN = 67,
    // Windows' loader refused the library.
    DOCK_EXIT_CLIENT_LOAD = 68,
    // The library lacks something that its record names.
    DOCK_EXIT_CLIENT_INTERFACE = 69,
    // Valve refused the sign-in.
    DOCK_EXIT_SIGN_IN = 70,
    // No answer to the sign-in in time.
    DOCK_EXIT_SIGN_IN_TIMEOUT = 71,
    // Valve says that the account may not run the title.
    DOCK_EXIT_NO_LICENSE = 72,
    // Valve says that the account plays elsewhere.
    DOCK_EXIT_IN_USE = 73,
    // The CEG preparation failed.
    DOCK_EXIT_PREPARE = 74,
    // Valve's library refused the launch.
    DOCK_EXIT_LAUNCH = 75,
    // No process of the title appeared in time.
    DOCK_EXIT_LAUNCH_TIMEOUT = 76,
    // Anything else.
    DOCK_EXIT_INTERNAL = 77,
    // The library was not checked and loaded in time.
    DOCK_EXIT_CLIENT_LOAD_TIMEOUT = 78,
    // No answer about the license in time.
    DOCK_EXIT_LICENSE_TIMEOUT = 79,
    // The CEG preparation took too long.
    DOCK_EXIT_PREPARE_TIMEOUT = 80,
    // Only in the device test build (try.h): the round went through.
    DOCK_EXIT_TRY_DONE = 81,
    // Only in the device test build: a call of the round did not end in time, or a step of the
    // third round had no time left for its next call.
    DOCK_EXIT_TRY_TIMEOUT = 82,
    // Only in the device test build: an answer that is not the one of the interface record ended
    // the second round (second_round.h) or the third (third_round.h). The third one also uses the
    // codes of the token and of the sign-in above, and DOCK_EXIT_OK when the session ended.
    DOCK_EXIT_TRY_ANSWER = 83,
};

#endif
