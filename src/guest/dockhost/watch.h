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

// The caller owns the watch and keeps it, the token and the observer until dock_watch_stop has
// returned.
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
    bool stopping;
};

// Starts the thread, unarmed, and waits until it runs: a new thread needs the loader's lock before
// its first line, and a library that blocks in its load holds that lock. False when Windows gives
// no thread.
bool dock_watch_start(struct dock_watch *watch, struct dock_token *token,
                      const struct dock_observer *observer);

// Ends the process with code when neither this function nor dock_watch_disarm is called within
// milliseconds. The token is overwritten first. The process ends through TerminateProcess, since
// ExitProcess can wait for the loader's lock, which the stuck thread may hold.
void dock_watch_arm(struct dock_watch *watch, DWORD milliseconds, enum dock_exit code);

void dock_watch_disarm(struct dock_watch *watch);

// Ends the thread and waits for it.
void dock_watch_stop(struct dock_watch *watch);

#endif
