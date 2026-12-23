// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The second round of the device test build: step T4 of the interface record
// (docs/design/dock-interfaces.md section 14.3), a session of the client without an account
// (docs/design/dock-host.md section 7.6). It asks the functions of round_entries.h in the order of
// T4 and compares each answer with the one that the record names. The first other answer ends the
// round. After it only the session is released, its pipe closed and the client ended, and that only
// if this run had the answers before that support these three functions.
//
// It is reached through try.h alone. The program that ships does not hold it.

#ifndef DOCK_SECOND_ROUND_H
#define DOCK_SECOND_ROUND_H

#include <stdint.h>
#include <wchar.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "exit_codes.h"
#include "steps.h"
#include "watch.h"

struct dock_second_round {
    // The loaded library, the client's folder as the arguments named it, and the number of the
    // client's build that Valve's manifest names.
    HMODULE library;
    const wchar_t *client_folder;
    uint64_t build;
};

// Goes through the round and reports it. Returns DOCK_EXIT_TRY_DONE, DOCK_EXIT_TRY_ANSWER or
// DOCK_EXIT_CLIENT_INTERFACE. The watch ends the process when a call or the whole round takes too
// long.
enum dock_exit dock_second_round_run(const struct dock_host *host, struct dock_watch *watch,
                                     const struct dock_second_round *arguments);

#endif
