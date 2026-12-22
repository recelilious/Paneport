// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The session and process groups of paneport/session.h and the Wine bridge of
// paneport/wine_bridge.h (C-0005 sections 2 and 3). session.c loads the Wine fork's Unix library
// from the runtime folder, finds the entry points that the fork's header include/wine/paneport.h
// declares, passes the fork the bridge, and keeps the state of the launch's one session and of its
// processes, whose records process_table.h holds. docs/design/single-process-wine.md section 8 and
// docs/design/native-host.md section 5 describe it.

#ifndef PANEPORT_HOST_WINE_SESSION_H
#define PANEPORT_HOST_WINE_SESSION_H

#include <limits.h>
#include <stdbool.h>
#include <stdint.h>

// Where the fork's Unix library lies: ntdll's Unix side, which exports the entry points. The
// runtime has one of two layouts (docs/design/runtime-ios.md section 2). In the app's framework
// layout the runtime folder is the bundle's wine/ folder, and the library is the framework
// wine_ntdll in the folder Frameworks/ beside it. In the install layout of a Wine build, which the
// harness uses, the runtime folder is the install and the library lies in it. The host looks for
// the framework layout first.
#define PP_WINE_FRAMEWORKS_FOLDER "Frameworks"
#define PP_WINE_FRAMEWORK_LIBRARY "wine_ntdll.framework/wine_ntdll"
#define PP_WINE_INSTALL_LIBRARY_PATH "lib/wine/aarch64-unix/ntdll.so"

// The paths that a runtime folder gives, found by pp_wine_find_runtime. In the framework layout
// pe_folder is the runtime folder itself, unix_folder the Frameworks/ folder beside it and
// nls_folder its nls/ folder; in the install layout the three are empty.
typedef struct pp_wine_runtime_t {
    bool framework_layout;
    char library[PATH_MAX];
    char pe_folder[PATH_MAX];
    char unix_folder[PATH_MAX];
    char nls_folder[PATH_MAX];
} pp_wine_runtime_t;

// Finds the fork's library for a runtime folder, the framework layout first, and fills in the
// paths; false when neither layout has a library there, or when a path is too long.
bool pp_wine_find_runtime(const char *runtime_folder, pp_wine_runtime_t *runtime);

// Returns whether the launch's session is starting, running or stopping, or a pp_process_launch
// is still inside the runtime, which posts the program's end once it returns, so that
// pp_shutdown refuses to stop the host under either. Any thread.
bool pp_session_is_active(void);

// Collects a session that ended by itself as pp_session_stop does, unless pp_session_stop did:
// joins the threads that the host created for it, waits up to 30 s for the runtime's report of the
// launched program's end and, unless a program of the session has started another one, for the
// reader of its output, stops a reader whose pipes stay open, and posts the program's lines, the
// ends of the processes and the session's end that were still to come. Nothing when no session
// ended. The main thread; the caller is pp_shutdown, before it stops the event thread.
void pp_session_collect(void);

#ifdef PANEPORT_TEST_BUILD
// A function of a test that the session runs at a point of its own, with its argument.
typedef void (*pp_session_hook_t)(void *argument);

// Test builds only: sets a hook that pp_session_start runs after the fork started the session
// and before the check of the signal dispatcher, so that a test can plant a handler of its own
// there, or no hook for NULL. Any thread, before pp_session_start.
void pp_session_set_started_hook(pp_session_hook_t hook, void *argument);

// Test builds only: sets a hook that pp_process_launch runs after it started the reader of the
// program's output and before its last check that the session runs, or no hook for NULL, so that
// a test can stop the session there. Any thread, before pp_process_launch.
void pp_session_set_launch_hook(pp_session_hook_t hook, void *argument);

// Test builds only: sets how long pp_session_stop waits for the end of the launched program and of
// the reader of its output, in milliseconds, instead of 30 s, or 30 s again for 0, so that a test
// of a runtime that never reports them ends quickly. Any thread, before pp_session_stop.
void pp_session_set_stop_wait(uint32_t milliseconds);

// Test builds only: sets how long pp_process_launch waits for the process to finish its start,
// in milliseconds, instead of 120 s, or 120 s again for 0, so that a test of a program that never
// finishes its start ends quickly. Any thread, before pp_process_launch.
void pp_session_set_launch_wait(uint32_t milliseconds);
#endif

#endif // PANEPORT_HOST_WINE_SESSION_H
