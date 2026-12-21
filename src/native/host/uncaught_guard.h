// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The host's hold on the process's uncaught-exception handler (C-0005 section 4, "The host holds
// the uncaught-exception handler"; docs/design/signals.md section 16). The handler is the one
// that NSSetUncaughtExceptionHandler sets, and it runs on the thread that raised an Objective-C
// exception that nothing caught. The host's handler keeps the handler that it found, calls it on
// a thread without a mark, and on a guest or translator thread notes the exception's name, takes
// the thread's mark away and calls abort(), so that the runtime never attaches the thread and the
// app ends with the crash record of C-0005 section 2.
//
// Nothing here is exported, and the host's interface and the bridge do not change. The parts are
// uncaught_guard.m on Apple platforms and uncaught_guard_stub.c, which does nothing, elsewhere.

#ifndef PANEPORT_HOST_UNCAUGHT_GUARD_H
#define PANEPORT_HOST_UNCAUGHT_GUARD_H

// Sets the host's handler and keeps the handler that was set as the one that it found, which may
// be none. pp_init calls it once, on the main thread, as the last step of a pp_init that succeeds.
void pp_uncaught_guard_install(void);

// Sets the host's handler again if another has replaced it since, keeps the replacing handler as
// the one that it found, and logs a warning. It does nothing when the host's handler is still the
// process's. pp_session_start calls it on the main thread before it starts the session; it is the
// only repair, and the host does not look at the handler at any other time.
void pp_uncaught_guard_refresh(void);

#endif // PANEPORT_HOST_UNCAUGHT_GUARD_H
