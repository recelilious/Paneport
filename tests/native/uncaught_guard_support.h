// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The Objective-C side of the uncaught-exception guard's tests (test_uncaught_guard.c), which is
// plain C: stand-ins for the handler that the runtime sets, a read of the handler that the process
// has, and the raising of an exception that nothing catches. Everything is implemented in
// uncaught_guard_support.m with Foundation's own calls, so the test needs nothing of the host's
// interface or of the bridge.

#ifndef PANEPORT_TESTS_UNCAUGHT_GUARD_SUPPORT_H
#define PANEPORT_TESTS_UNCAUGHT_GUARD_SUPPORT_H

// The handlers that the support knows. The stand-ins stand for the runtime's handler.
enum {
    PP_GUARD_TEST_HANDLER_NONE = 0,         // No handler.
    PP_GUARD_TEST_HANDLER_A = 1,            // A stand-in that returns.
    PP_GUARD_TEST_HANDLER_B = 2,            // A second one, as another party's.
    PP_GUARD_TEST_HANDLER_CALLING_BACK = 3, // One that calls the process's handler on its thread.
    PP_GUARD_TEST_HANDLER_OTHER = 99,       // Any other handler: the host's, in these tests.
};

// Sets the process's handler to a stand-in, or to none for PP_GUARD_TEST_HANDLER_NONE.
void pp_guard_test_set_handler(int which);

// Returns which of the handlers above the process has.
int pp_guard_test_handler_kind(void);

// Raises an Objective-C exception that nothing catches, with the given name, and a reason that
// holds a path, which no log line or record may show. It does not return.
void pp_guard_test_raise(const char *name, const char *reason);

// Implemented by the test program: a stand-in handler ran, on the thread that raised the
// exception.
void pp_guard_test_handler_ran(int which);

#endif // PANEPORT_TESTS_UNCAUGHT_GUARD_SUPPORT_H
