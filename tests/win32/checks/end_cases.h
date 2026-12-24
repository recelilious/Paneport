// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What proc_states.c and proc_stragglers.c share, the two programs that end processes and threads
// in known places (S8.1.4, docs/design/pseudo-processes.md section 11): what must still work after
// an end, what may be left of it, what a child reports, and the roles. unix_abort.c takes the roles
// and the look at the lock from here. No other program links it, because it needs user32 and gdi32.
//
// In single-process mode a process is gone only when its last thread has left Wine's Unix side,
// which is later than the end that its parent sees. The harness's call of the Wine fork
// (thread_places.h) counts what is left, and a parent looks at the counts before it starts a child
// and after its end. In multi mode the call counts nothing, which fails the first check of the
// counts.

#ifndef PP_END_CASES_H
#define PP_END_CASES_H

#include <stdbool.h>
#include <stddef.h>

#include <windows.h>

#include "child_process.h"
#include "test_output.h"
#include "thread_places.h"

// ---- work with Wine ----

// The parts of the work, in their order.
enum pp_work {
    PP_WORK_NONE,
    PP_WORK_HEAP,
    PP_WORK_WINDOW,
    PP_WORK_DRAWING,
    PP_WORK_FILE,
    PP_WORK_ALL,
};

// Uses heaps, a window, a picture, a file and memory, and returns the last part that worked. done,
// if not NULL, follows it.
enum pp_work pp_work_with_wine(volatile LONG *done);

// Checks that this process can still do all that. The work is done by a thread of its own, since a
// lock that nobody gives back would keep it for ever.
bool pp_work_goes_on(struct pp_test_run *run);

// ---- what is left after an end ----

// Reads the counts, and checks that this Wine has the harness's call and counts.
bool pp_end_counts(struct pp_test_run *run, struct pp_harness_call *counts);

// Waits until every process that has ended is gone, within PP_CHILD_END_BOUND_MS, and reads the
// counts then.
bool pp_end_wait(struct pp_test_run *run, struct pp_harness_call *counts);

// How many callbacks under the lock an end turns back, and how many lines the log gets about
// threads that have not left in time.
struct pp_end_change {
    ULONG turned_back;
    ULONG late_ends;
};

// Does what pp_end_wait does, and checks what has changed since the counts were as before.
bool pp_end_check(struct pp_test_run *run, const struct pp_harness_call *before,
                  const struct pp_end_change *change);

// Checks that the harness's lock can be had within PP_CHILD_END_BOUND_MS.
bool pp_end_lock_is_free(struct pp_test_run *run);

// ---- what a child reports ----

// The page of a child, as both programs use it.
struct pp_end_report {
    // The call of the child's thread, for the cases with one.
    struct pp_harness_call call;
    // Raised by the thread once the call has returned to the program.
    volatile LONG returned;
    // Raised over and over by a child that counts.
    volatile LONG counts;
    // When the child began to end itself, and when the loader's shutdown began its work. 0 before.
    LONGLONG exit_ticks;
    LONGLONG shutdown_ticks;
    // What the loader's shutdown got done, and which state the call was in when it began.
    volatile LONG shutdown_work;
    volatile LONG shutdown_state;
};

_Static_assert(sizeof(struct pp_end_report) <= PP_CHILD_PAGE_BYTES, "the report fits the page");

// Makes the loader's shutdown of this process do the work above and report it. The shutdown begins
// with the callbacks of the fiber-local storage, before it tells the libraries, so a slot of it is
// as good as a library.
bool pp_shutdown_prepare(void);

// Lets the shutdown report there, if the calling thread is the one that ends the process.
void pp_shutdown_report(struct pp_end_report *report);

// Ends this process by ExitProcess, with a report of the shutdown.
__attribute__((noreturn)) void pp_exit_process(struct pp_end_report *report, UINT code);

// Waits, as a child whose threads do what its parent has started it for, and returns the exit code
// of one that nothing has ended.
int pp_linger(const struct pp_child_self *self);

// Starts a child for a row of a table, which it finds with pp_child_row. There are up to ten.
bool pp_child_start_row(struct pp_test_run *run, struct pp_child *child, const char *role,
                        size_t row);
size_t pp_child_row(const struct pp_child_self *self);

// ---- roles ----

struct pp_child_role {
    const char *name;
    int (*run)(const struct pp_child_self *self);
};

// A parent role that takes a count gets it as its second argument, from 1 to count_max. count_max
// is 0 for the others.
struct pp_parent_role {
    const char *name;
    void (*run)(struct pp_test_run *run, unsigned count);
    unsigned long count_max;
};

struct pp_roles {
    const char *program;
    const struct pp_child_role *children;
    size_t child_count;
    const struct pp_parent_role *parents;
    size_t parent_count;
};

// The main of a program: runs the role that its arguments name, and returns the exit code.
int pp_run_role(const struct pp_roles *roles, int argc, char *const *argv);

#endif
