// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The guard: the program's one buffer for the token, and what overwrites it when the client's
// library ends the process before the steps can (docs/design/dock-host.md section 7.4). It is a
// best effort. A fail-fast, a TerminateProcess by the library, a library that sets an exception
// filter of its own, and the library's own copy of the token are out of its reach.

#ifndef DOCK_GUARD_H
#define DOCK_GUARD_H

#include "token.h"

// Sets the guard up and returns the buffer, which holds zeros. Called once, from the main thread,
// before anything else runs. From then on the buffer is overwritten
// - when an exception that nobody handles ends the process, whose exit code stays the exception's;
// - when any thread calls ExitProcess.
struct dock_token *dock_guard_start(void);

#endif
