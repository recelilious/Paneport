// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The function tables of generated code, in the three forms that Windows offers: a table that
// RtlAddFunctionTable registers, a callback that RtlInstallFunctionTableCallback installs, and a
// growable table of RtlAddGrowableFunctionTable and RtlGrowFunctionTable, the form .NET uses.
// Each check generates two functions with real prologues, one with a frame pointer, and a caller
// with a termination handler, builds their unwind data from the documented format, and shows
// three things: RtlLookupFunctionEntry finds each entry; RtlVirtualUnwind, from a callback that a
// generated frame calls, walks through it to the C caller with the saved registers restored; and
// an exception raised below the generated frames reaches a __try block of the C caller above
// them, with the generated caller's registers restored on the way. This file alone with
// seh_check.c is built with -fms-extensions. Only x86-64 programs have the checks: 32-bit Windows
// has no function tables, and eng/mac/build-win32-tests.sh does not compile the file for i686.

#ifndef PP_JIT_UNWIND_CHECK_H
#define PP_JIT_UNWIND_CHECK_H

#include "jit_guard.h"

// The three checks, which run under the guard of jit_guard.h and print failure lines only.
void pp_jit_table_add(struct pp_jit_env *env);
void pp_jit_table_callback(struct pp_jit_env *env);
void pp_jit_table_growable(struct pp_jit_env *env);

#endif
