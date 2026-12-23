// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Exceptions without a handler frame of our own. seh_check.c needs __try, which clang cannot
// compile for i686-w64-mingw32, so these checks catch every exception with a vectored handler, and
// use the frames of Windows' own functions where they need a frame-based handler. They are the same
// for x86-64 and i686.
//
// Each fault is one instruction in inline assembly, which first writes down its own address, so
// that the handler can compare it with what the exception names and can continue right after it.

#ifndef PP_VECTORED_CHECK_H
#define PP_VECTORED_CHECK_H

#include "test_output.h"

// Prints one line for each of these, "<area>: <what>: pass" or fail, and returns whether all
// passed:
//
// - a read of an unmapped address, which the handler skips;
// - a write to a read-only page, which the handler makes writable, and one to reserved memory,
// which
//   it commits;
// - a guard page, which raises one exception and no second;
// - an integer divide by zero, an illegal instruction, a breakpoint and a single step;
// - the general registers in the context, which the handler reads and changes;
// - RaiseException with as many arguments as an exception can carry;
// - IsBadReadPtr and IsBadWritePtr, which catch their fault with a frame of their own, and the
// filter
//   of SetUnhandledExceptionFilter, each after the vectored handler let the fault through;
// - a fault on a second thread;
// - the order of three vectored handlers, and the removal of two of them;
// - for i686 only, a write to a read-only page above 2 GiB. The program has to be linked large
//   address aware.
//
// An exception that no check expects prints a line that describes it and the result line, and ends
// the process with PP_TEST_EXIT_FAILURE. The checks install process-wide handlers and keep their
// state in one place, so they run on one thread at a time, and not under a debugger, which would
// get the exceptions first.
bool pp_vectored_check(struct pp_test_run *run, const char *area);

#endif
