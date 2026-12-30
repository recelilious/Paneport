// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The watch: a thread that holds the time limits of the steps (docs/design/dock-host.md section
// 4.3). A limit that the main thread checked between two calls would not hold while the client's
// library blocks it, or while Windows' loader does not come back.

#ifndef DOCK_WATCH_H
#define DOCK_WATCH_H

#include <stdbool.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "exit_codes.h"
#include "observer.h"
#include "token.h"

// The caller owns the watch and keeps it, the token and the observer until the process ends.
struct dock_watch {
    SRWLOCK lock;
    CONDITION_VARIABLE started;
    // Wakes the thread, so that it looks at the deadline again.
    HANDLE wake;
    HANDLE thread;
    struct dock_token *token;
    // NULL in the program that ships.
    const struct dock_observer *observer;
    // When the process ends, by GetTickCount64, and with which code.
    ULONGLONG deadline;
    enum dock_exit code;
    bool running;
    bool armed;
    // The event of session_end.h, or NULL, and how long the process may take after it.
    HANDLE session_end;
    DWORD end_limit;
    // The session ends, and when it did, by GetTickCount64. From then on the deadline and the code
    // stand.
    bool ending;
    ULONGLONG ended;
    // The code was decided by dock_watch_leave, and the last calls have their limit.
    bool leaving;
};

// Starts the thread, unarmed, and waits until it runs: a new thread needs the loader's lock before
// its first line, and a library that blocks in its load holds that lock. False when Windows gives
// no thread or no event for it.
bool dock_watch_start(struct dock_watch *watch, struct dock_token *token,
                      const struct dock_observer *observer);

// Ends the process with code when neither this function, dock_watch_disarm nor dock_watch_finish is
// called within milliseconds. The token is overwritten first. The process ends through
// TerminateProcess, since ExitProcess can wait for the loader's lock, which the stuck thread may
// hold.
void dock_watch_arm(struct dock_watch *watch, DWORD milliseconds, enum dock_exit code);

void dock_watch_disarm(struct dock_watch *watch);

// Follows the event of session_end.h, which may be set already. Once it is set, the token is
// overwritten at once, whatever the main thread does, and the process ends within milliseconds.
// dock_watch_arm and dock_watch_disarm change nothing after that. Its code is DOCK_EXIT_OK, unless
// dock_watch_leave decided another one before. Without an event nothing changes.
void dock_watch_follow(struct dock_watch *watch, HANDLE session_end, DWORD milliseconds);

// Pauses for milliseconds, or until the session ends. True when it ends, and then the token was
// overwritten.
bool dock_watch_pause(struct dock_watch *watch, DWORD milliseconds);

// How long ago the session ended, in milliseconds, and 0 while it goes on. The main thread can be
// inside a call at that moment, so what it still wants to do has to fit into what is left.
DWORD dock_watch_since_end(struct dock_watch *watch);

// Decides the code of the process, before its last calls into the library, which get milliseconds
// together. Returns the code that stands: DOCK_EXIT_OK when the session ends already, whose limit
// then goes on, and otherwise the one that was given, also when the session ends later.
enum dock_exit dock_watch_leave(struct dock_watch *watch, DWORD milliseconds, enum dock_exit code);

// Ends the process with code from the calling thread, as the watch does when a limit is over: the
// token is overwritten, the observer hears of the end, and TerminateProcess follows. It is the only
// way out once a library may have been loaded. Ending the watch's thread, or returning to the C
// runtime, would run the library's code for the end of a thread or of the process, which can block
// for ever or end the process with a code of its own. The two threads cannot both report an end.
_Noreturn void dock_watch_finish(struct dock_watch *watch, enum dock_exit code);

#endif
