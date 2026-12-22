// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The client port: the only way in which the Dock host talks to the client's library
// (docs/design/dock-host.md section 7.1). Each record of a supported build names one
// implementation. All of it is called from the main thread.
//
// No function should wait. One that has no answer yet returns DOCK_ANSWER_PENDING or
// DOCK_TITLE_AWAITED, and the steps serve the library's callbacks and ask again. The watch ends
// the process when the step's time is over, whether the library stays silent or blocks.

#ifndef DOCK_CLIENT_PORT_H
#define DOCK_CLIENT_PORT_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

enum dock_answer {
    // The library does not know yet.
    DOCK_ANSWER_PENDING,
    DOCK_ANSWER_YES,
    DOCK_ANSWER_NO,
    // The account plays on another device.
    DOCK_ANSWER_IN_USE,
};

enum dock_title_state {
    // The launch was asked for, and no process of the title runs yet.
    DOCK_TITLE_AWAITED,
    DOCK_TITLE_RUNS,
    DOCK_TITLE_ENDED,
    // The library gave the launch up.
    DOCK_TITLE_REFUSED,
};

// How many functions of a library an implementation can keep.
#define DOCK_CLIENT_FUNCTIONS 16U

// What an implementation keeps between calls. The steps own it, zero it and set library before
// bind, and never look inside.
struct dock_client {
    HMODULE library;
    FARPROC functions[DOCK_CLIENT_FUNCTIONS];
    // An object of the library, if it has one.
    void *object;
    // Whether the implementation made its request for the preparation.
    bool prepare_asked;
    // For whatever else an implementation has to remember.
    const void *note;
};

// A record needs a whole port, and dock_run refuses any other. Only the mode of try.h takes one
// that holds no more than bind, open and close.
struct dock_client_port {
    // Finds everything in the loaded library that the record names. False when something is
    // missing; nothing else of the port is called then.
    bool (*bind)(struct dock_client *client);
    // Gets a client object from the library, once, before anything else is asked of it. False when
    // the library gives none.
    bool (*open)(struct dock_client *client);
    // Hands over the account's name, in UTF-8, and its token. Both end with a zero, lie in one
    // buffer and are overwritten right after the call. DOCK_ANSWER_PENDING when the library took
    // them, and then sign_in_answer is asked.
    enum dock_answer (*sign_in)(struct dock_client *client, const char *name, const char *token);
    enum dock_answer (*sign_in_answer)(struct dock_client *client);
    // Whether the account may run the title. The first call asks, the next ones ask again.
    enum dock_answer (*license)(struct dock_client *client, uint32_t app);
    // Asks the library to prepare the title's executables (section 8). The first call makes the
    // request, the next ones only ask how it stands.
    enum dock_answer (*prepare)(struct dock_client *client, uint32_t app);
    // Asks the library once to launch the title's default option. DOCK_ANSWER_PENDING when it
    // took the request, and then running is asked.
    enum dock_answer (*launch)(struct dock_client *client, uint32_t app);
    enum dock_title_state (*running)(struct dock_client *client, uint32_t app);
    // Serves the library's callbacks.
    void (*pump)(struct dock_client *client);
    // Signs off, once, after a sign-in that the library took.
    void (*sign_off)(struct dock_client *client);
    // Shuts the client object down, once, as the last call after an open that succeeded. False when
    // the library reports a failure.
    bool (*close)(struct dock_client *client);
};

#endif
