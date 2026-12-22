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
    CONDITION_VARIABLE changed;
    HANDLE thread;
    struct dock_token *token;
    // NULL in the program that ships.
    const struct dock_observer *observer;
    // When the process ends, by GetTickCount64, and with which code.
    ULONGLONG deadline;
    enum dock_exit code;
    bool running;
    bool armed;
};

// Starts the thread, unarmed, and waits until it runs: a new thread needs the loader's lock before
// its first line, and a library that blocks in its load holds that lock. False when Windows gives
// no thread.
bool dock_watch_start(struct dock_watch *watch, struct dock_token *token,
                      const struct dock_observer *observer);

// Ends the process with code when neither this function, dock_watch_disarm nor dock_watch_finish is
// called within milliseconds. The token is overwritten first. The process ends through
// TerminateProcess, since ExitProcess can wait for the loader's lock, which the stuck thread may
// hold.
void dock_watch_arm(struct dock_watch *watch, DWORD milliseconds, enum dock_exit code);

void dock_watch_disarm(struct dock_watch *watch);

// Ends the process with code from the calling thread, as the watch does when a limit is over: the
// token is overwritten, the observer hears of the end, and TerminateProcess follows. It is the only
// way out once a library may have been loaded. Ending the watch's thread, or returning to the C
// runtime, would run the library's code for the end of a thread or of the process, which can block
// for ever or end the process with a code of its own. The two threads cannot both report an end.
_Noreturn void dock_watch_finish(struct dock_watch *watch, enum dock_exit code);

#endif
