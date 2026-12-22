// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What a test sees of a run. The program that ships has none and writes no text at all: its exit
// code names the step at which it ended (docs/design/dock-host.md section 6).

#ifndef DOCK_OBSERVER_H
#define DOCK_OBSERVER_H

#include "exit_codes.h"
#include "token.h"

struct dock_observer {
    // A step begins. Called from the main thread.
    void (*step)(const char *name);
    // The run ends with this code, and the token was overwritten. Called once, from the main thread
    // or from the watch, and mostly right before TerminateProcess, so nothing that it writes may
    // wait in a buffer.
    void (*end)(enum dock_exit code, const struct dock_token *token);
};

#endif
