// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The Objective-C side of the uncaught-exception guard's tests. It is compiled with ARC.

#include "uncaught_guard_support.h"

#import <Foundation/Foundation.h>

static void handler_a(NSException *exception) {
    (void)exception;
    pp_guard_test_handler_ran(PP_GUARD_TEST_HANDLER_A);
}

static void handler_b(NSException *exception) {
    (void)exception;
    pp_guard_test_handler_ran(PP_GUARD_TEST_HANDLER_B);
}

// Calls the process's handler with the same exception, on the same thread, as a runtime would
// that chains to the handler that it found when that is the host's.
static void handler_calling_back(NSException *exception) {
    pp_guard_test_handler_ran(PP_GUARD_TEST_HANDLER_CALLING_BACK);
    NSUncaughtExceptionHandler *current = NSGetUncaughtExceptionHandler();
    if (current != NULL && current != handler_calling_back) {
        current(exception);
    }
}

void pp_guard_test_set_handler(int which) {
    switch (which) {
    case PP_GUARD_TEST_HANDLER_A:
        NSSetUncaughtExceptionHandler(handler_a);
        break;
    case PP_GUARD_TEST_HANDLER_B:
        NSSetUncaughtExceptionHandler(handler_b);
        break;
    case PP_GUARD_TEST_HANDLER_CALLING_BACK:
        NSSetUncaughtExceptionHandler(handler_calling_back);
        break;
    default:
        NSSetUncaughtExceptionHandler(NULL);
        break;
    }
}

int pp_guard_test_handler_kind(void) {
    NSUncaughtExceptionHandler *current = NSGetUncaughtExceptionHandler();
    if (current == NULL) {
        return PP_GUARD_TEST_HANDLER_NONE;
    }
    if (current == handler_a) {
        return PP_GUARD_TEST_HANDLER_A;
    }
    if (current == handler_b) {
        return PP_GUARD_TEST_HANDLER_B;
    }
    if (current == handler_calling_back) {
        return PP_GUARD_TEST_HANDLER_CALLING_BACK;
    }
    return PP_GUARD_TEST_HANDLER_OTHER;
}

void pp_guard_test_raise(const char *name, const char *reason) {
    NSString *exception_name = [NSString stringWithUTF8String:name];
    NSString *exception_reason = [NSString stringWithUTF8String:reason];
    NSException *exception = [NSException exceptionWithName:exception_name
                                                     reason:exception_reason
                                                   userInfo:nil];
    [exception raise];
}
