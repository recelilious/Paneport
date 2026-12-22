// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The host's uncaught-exception handler (C-0005 section 4, docs/design/signals.md section 16).
// It is compiled with ARC, which only retains and releases the exception's name here: the code
// creates no Objective-C object, and the only messages that the path of a guest or translator
// thread sends are the ones that read the name: class, isKindOfClass:, name, length and getBytes.

#include "uncaught_guard.h"

#import <Foundation/Foundation.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdlib.h>

#include "log.h"
#include "paneport/host.h"
#include "signals/signals.h"

// The bytes of an exception's name that the handler copies. A longer name is cut, and the note of
// the dispatcher keeps the end of what it gets, within the crash record's message.
enum { PP_UNCAUGHT_NAME_SIZE = 256 };

// The handler that the host found, or NULL when it found none: a process-wide singleton (C-0010
// section 3), which pp_init writes once and pp_session_start may write again, on the main thread,
// and every thread that raises an exception reads.
static _Atomic(NSUncaughtExceptionHandler *) s_found;

// Whether the calling thread is inside the call of the handler that the host found. It tells a
// handler that calls the host's back on the same thread from a first call: a per-thread flag that
// only its own thread reads and writes.
static _Thread_local bool t_calling_found;

static void guard_handler(NSException *exception);

// Copies the exception's name as UTF-8 into buffer, which holds size bytes, and ends it with a
// NUL. Returns its length, or 0 when the exception holds no name that converts.
//
// -[NSException name] returns the string that the exception already holds, so it creates no
// object, and -[NSString getBytes:maxLength:usedLength:encoding:options:range:remainingRange:]
// writes into the caller's buffer, never into a new string or array, and copies no more than
// maxLength bytes without splitting a character. Apple documents neither as creating one
// (the first is a property read, the second a copy out of the string). The call
// -getCString:maxLength:encoding:
// would copy nothing at all for a name that does not fit.
// The reason and the user info are never read, because they can hold paths or other personal data
// (C-0010 section 2).
static size_t copy_name(NSException *exception, char *buffer, size_t size) {
    buffer[0] = '\0';
    if ([exception isKindOfClass:[NSException class]] == NO) {
        return 0U;
    }
    NSString *name = exception.name;
    if (name == nil) {
        return 0U;
    }
    NSUInteger used = 0U;
    const BOOL copied = [name getBytes:buffer
                             maxLength:size - 1U
                            usedLength:&used
                              encoding:NSUTF8StringEncoding
                               options:0
                                 range:NSMakeRange(0U, name.length)
                        remainingRange:NULL];
    if (copied == NO) {
        buffer[0] = '\0';
        return 0U;
    }
    buffer[used] = '\0';
    return (size_t)used;
}

// A guest or translator thread: the runtime's handler would run managed code on it and attach it,
// so the handler that the host found is never called. The name goes to the dispatcher as the
// message of the record of the abort that follows on this thread; the mark goes, so that the
// SIGABRT reaches the action that was saved and the app ends with the crash record; the log line
// may be lost.
static void end_the_app(NSException *exception, uint32_t mark) {
    char name[PP_UNCAUGHT_NAME_SIZE];
    const size_t length = copy_name(exception, name, sizeof name);
    (void)pp_log(PP_LOG_ERROR,
                 "An Objective-C exception that nothing caught ended the app on a %s thread: %s",
                 mark == PP_THREAD_MARK_TRANSLATOR ? "translator" : "guest", name);
    pp_signals_note_fatal_text(name, length);
    (void)pp_signals_unmark_thread();
    abort();
}

// A thread without a mark: what happens without the host's handler, so the handler that the host
// found runs, if there is one and it is not the host's own, and not on a second call from the
// found handler itself.
static void call_found(NSException *exception) {
    NSUncaughtExceptionHandler *found = atomic_load_explicit(&s_found, memory_order_acquire);
    if (found == NULL || found == guard_handler || t_calling_found) {
        return;
    }
    t_calling_found = true;
    found(exception);
    t_calling_found = false;
}

static void guard_handler(NSException *exception) {
    const uint32_t mark = pp_signals_current_mark();
    if (mark == PP_THREAD_MARK_NONE) {
        call_found(exception);
        return;
    }
    end_the_app(exception, mark);
}

// Sets the host's handler when the process has another, and keeps that one as the handler that the
// host found. Returns whether it replaced one.
static bool take_over(void) {
    NSUncaughtExceptionHandler *current = NSGetUncaughtExceptionHandler();
    if (current == guard_handler) {
        return false;
    }
    atomic_store_explicit(&s_found, current, memory_order_release);
    NSSetUncaughtExceptionHandler(guard_handler);
    return true;
}

void pp_uncaught_guard_install(void) { (void)take_over(); }

void pp_uncaught_guard_refresh(void) {
    if (take_over()) {
        (void)pp_log(PP_LOG_WARNING,
                     "Another uncaught-exception handler had replaced the host's. The host set "
                     "its own again and keeps the other one as the handler that it found.");
    }
}
