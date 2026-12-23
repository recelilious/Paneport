// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// How the Dock host learns that the session begins to end: the title quit, or the player stopped
// (docs/design/dock-host.md section 4.3).

#ifndef DOCK_SESSION_END_H
#define DOCK_SESSION_END_H

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// Asks once for an event that is set when the session begins to end. NULL when there is none, and
// then nothing tells this process of the end. The handle stays open until the process ends.
typedef HANDLE (*dock_session_end_take)(void);

// The port of the program that ships: a call to the Wine fork, which from then on does not count
// this process among those that keep the session. After the event it gives the process 5 s to end.
// It needs the fork of M8.1. Before that, Wine has the same call with another meaning, and in a
// session of this process alone the event is set at once.
HANDLE dock_session_end_from_ntdll(void);

#endif
