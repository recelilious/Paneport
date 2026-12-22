// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Code that a program generates, patches and faults in at run time, as games with a JIT compiler
// (Mono, .NET, script engines) do. Under the runtime their code runs through FEX, x86-64 code
// inside Wine's ARM64EC environment and 32-bit code in its WoW64 one, where a stale translation, a
// missed invalidation or wrong unwind data shows as a crash that nobody can explain on a phone;
// each check here shows one such behaviour on one line and names exactly what failed. The checks
// are, in their order: patch-flush, patch-noflush, patch-call, page-span, protect-cycle,
// exec-fault, span-fault, cross-thread-flush, cross-thread-noflush, fault-context, table-add,
// table-callback, table-growable, suspend-context, reserve-commit, near-alloc, syscall-write and
// apc-write; tests/win32/README.md describes them. An i686 program has all but the three table
// checks and near-alloc, which mean nothing in 32 bits.

#ifndef PP_JIT_CHECK_H
#define PP_JIT_CHECK_H

#include "test_output.h"

// Runs the checks that the arguments select: none runs them all, "--only <names>" runs those of
// the comma-separated list and "--skip <names>" all others, and each check that is not run prints
// "<area>: <name>: skipped". Anything else fails a check. Each check runs on a worker thread of
// its own under the guard of jit_guard.h and prints one line. Returns true when a check hung, that
// is made no progress for 75 s: its thread still runs, beside the checks that followed it, so the
// program must end through pp_jit_end_process once it has printed its result line.
bool pp_jit_run(struct pp_test_run *run, const char *area, int argc, char *const *argv);

// Ends the process at once with the exit code, through TerminateProcess.
void pp_jit_end_process(int exit_code);

#endif
