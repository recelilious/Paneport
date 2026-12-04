// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Threads and synchronization: interlocked updates from several threads, a critical section,
// events, the clocks that the shared user data backs, misaligned accesses from a second thread,
// and a worker that is suspended, has its context changed and is resumed. The last one is what a
// debugger or a game's own crash handler does, and under Wine with FEX it crosses the emulator's
// view of the thread's registers.

#ifndef PP_THREADS_CHECK_H
#define PP_THREADS_CHECK_H

#include "test_output.h"

// Runs the seven checks. With detailed set, it prints one line per check, with its counts;
// otherwise one line, "<area>: interlocked, critical section, events, clocks, unaligned access,
// suspend with context and suspend in a syscall loop: pass", or fail. Returns whether every
// check passed.
bool pp_threads_report(struct pp_test_run *run, const char *area, bool detailed);

// The stress form of the syscall-loop check, for the case threads_stress: the thread that loops
// on a syscall is suspended 10000 times, with its context read, while it and a second thread add
// to a counter that crosses 16 bytes with a locked instruction, which faults on the host under
// FEX. Suspensions then meet the thread on its way through FEX's fault handler and the host's
// signal dispatcher as well as through Wine's syscall dispatcher. Prints one line, and returns
// whether every step passed and no addition was lost.
bool pp_threads_stress(struct pp_test_run *run, const char *area);

#endif
