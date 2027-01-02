// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What the programs that kill children share (S8.1.7, docs/design/pseudo-processes.md section 11):
// time, the calls that a thread makes, a pseudo-random moment, the start and the end of a child,
// and the page and the event through which a child reports. proc_d3d11.c, proc_audio.c,
// proc_input.c, proc_list.c, proc_pool.c, proc_remote.c, proc_suspend.c and proc_window.c use it,
// and so does constant_rows.c, whose children end by themselves;
// in_turn.c, whose children are other programs, takes only the time and the release of a child;
// procs.c, fixed_pair.c, proc_end.c and proc_leftovers.c are older and carry helpers of their own.
//
// A parent starts a child by running its own path with a child role, its process id and a number
// that no other child of the run has. A child prints nothing, because its standard output may be
// the parent's: it reports through its exit code and through a page of memory that both map. The
// names of the shared objects hold the program, the parent's process id and the child's number, so
// that no two runs and no two children meet.
//
// Every wait is bounded, and every bound is generous: passing it means that something hung, never
// that a machine was slow. Time is read from QueryPerformanceCounter, whose ticks all processes
// share, and not from the tick count, which Wine reads from data that the wineserver writes and
// which can come late on a loaded machine. What was measured appears only in the lines of a
// failure and in those that start with "info: ", so that a passing run prints the same other lines
// every time.
//
// A loaded machine can also stall a single call for longer than any call should take. So one slow
// call fails nothing, and more than PP_CHILD_SLOW_CALLS do: a call that waits for what an ended
// child held is slow after every end, and a stall is not.
//
// A function that takes a run prints when a check fails, so one thread at a time calls those
// (test_output.h). The others run on any thread.

#ifndef PP_CHILD_PROCESS_H
#define PP_CHILD_PROCESS_H

#include <stdbool.h>
#include <stddef.h>

#include <windows.h>

#include "test_output.h"

// How long a child may take to end once it was terminated or has called ExitProcess, how long the
// set-up of a child may take, and how long a counter may take to reach its next value, in
// milliseconds.
#define PP_CHILD_END_BOUND_MS 30000U
#define PP_CHILD_SETUP_BOUND_MS 60000U
#define PP_CHILD_COUNT_BOUND_MS 30000U

// A call that takes longer than this many milliseconds is slow, and how many calls of a thread may
// be slow. Every parent ends more children than that.
#define PP_CHILD_CALL_BOUND_MS 10000U
#define PP_CHILD_SLOW_CALLS 2U

// How long a child lives when nothing ends it, in milliseconds. It ends sooner when its parent
// does.
#define PP_CHILD_LIFE_MS 300000U

// The exit codes of a child that did not end in the way that its case wants: its arguments or its
// set-up were wrong, or nothing ended it.
#define PP_CHILD_EXIT_SETUP 3
#define PP_CHILD_EXIT_ORPHAN 4

// The bytes of the page that a program and its child use as they like, which start as zeroes. The
// page's other bytes hold what pp_child_self_fail writes.
#define PP_CHILD_PAGE_BYTES 3840U

// ---- time ----

// The ticks of QueryPerformanceCounter now, how many ticks a time has, and how many microseconds
// a number of ticks takes.
LONGLONG pp_ticks_now(void);
LONGLONG pp_ticks_of_us(unsigned long long microseconds);
LONGLONG pp_ticks_of_ms(unsigned long long milliseconds);
unsigned long long pp_ticks_to_us(LONGLONG ticks);

// Waits until the counter has reached the value, within PP_CHILD_COUNT_BOUND_MS. The writer is the
// thread or the process that raises the counter: its end ends the wait, because the counter then
// stands still.
bool pp_wait_for_count(HANDLE writer, const volatile LONG *counter, LONG value);

// ---- the calls of a thread ----

// The calls that a thread has made: when the last one began, how many were slow, the longest, and
// the first that failed. The names are string constants, and NULL while there is none. One thread
// writes it, and another reads it only after that thread's end.
struct pp_calls {
    LONGLONG start;
    unsigned slow;
    LONGLONG longest_ticks;
    const char *longest;
    const char *failed;
    HRESULT result;
};

// Makes the call, an expression of the type HRESULT, and notes it under the name. The value is
// whether the call succeeded. The comma is a sequence point, so the time starts before the call.
#define PP_CALL(calls, name, call) (pp_calls_begin(calls), pp_calls_note(calls, name, call))

// The two halves of PP_CALL, for what is not one expression: the start of a call, and its end with
// its result. The second returns whether the call succeeded.
void pp_calls_begin(struct pp_calls *calls);
bool pp_calls_note(struct pp_calls *calls, const char *name, HRESULT result);

// Checks that no call failed and that no more than PP_CHILD_SLOW_CALLS were slow, and names the
// call that failed first or the longest.
bool pp_calls_check(struct pp_test_run *run, const struct pp_calls *calls);

// ---- a pseudo-random moment ----

// Waits for a pseudo-random part of the time, from none of it to nearly all, so that children are
// ended at different moments. The state starts as any number but 0, and a program starts it with a
// constant, so that all its runs pick the same parts. The wait looks at the time without a pause,
// because Sleep is too coarse for times below some milliseconds.
void pp_wait_part_of(unsigned *state, unsigned long long microseconds);

// ---- the parent's side of a child ----

// A child, its page and the event that it sets when it is ready. A child that was not started, or
// was released, is all zeroes. The parent owns the handles and the view until the release.
struct pp_child {
    HANDLE process;
    HANDLE section;
    HANDLE ready;
    void *page;
};

// Starts this program again as "<own path>" <role> <own process id> <number> <option>, after making
// the page and the event for it. The option is one word, or NULL for none. Returns whether the
// child started; after a failure there is nothing to release.
bool pp_child_start(struct pp_test_run *run, struct pp_child *child, const char *role,
                    unsigned number, const char *option);

// The same for a start that may fail: returns ERROR_SUCCESS, or the error of CreateProcess without
// a failed check. A page, an event or a command line that cannot be made is a failed check here
// too.
DWORD pp_child_try_start(struct pp_test_run *run, struct pp_child *child, const char *role,
                         unsigned number, const char *option);

// Waits until the child says that it is ready, within PP_CHILD_SETUP_BOUND_MS. A child that ends
// first ends the wait at once, and its exit code goes into the failure's lines.
bool pp_child_wait_ready(struct pp_test_run *run, const struct pp_child *child);

// Whether the child has not ended yet.
bool pp_child_runs(const struct pp_child *child);

// Waits for the child's end within PP_CHILD_END_BOUND_MS, and checks its exit code.
bool pp_child_ends_with(struct pp_test_run *run, const struct pp_child *child, DWORD code);

// Terminates the child with the exit code, and then does what pp_child_ends_with does.
bool pp_child_kill(struct pp_test_run *run, const struct pp_child *child, DWORD code);

// Ends the child if it still runs, waits for that within the bound, and closes what belongs to it.
// Every path of a parent comes here, so that a failed check leaves no child behind.
void pp_child_release(struct pp_child *child);

// ---- the child's own side ----

// What a child role starts with: its parent, the page, the event and the option, which is an empty
// text when there is none. It belongs to the child until its process ends, which closes it.
struct pp_child_self {
    HANDLE parent;
    HANDLE section;
    HANDLE ready;
    void *page;
    const char *option;
    LONGLONG end;
};

// Opens the child's side from the arguments that pp_child_start gave it, for the program of that
// name. Returns false when an argument or an object is not there; the child then ends with
// PP_CHILD_EXIT_SETUP.
bool pp_child_self_open(struct pp_child_self *self, const char *program, int argc,
                        char *const *argv);

// Tells the parent that the child is ready.
bool pp_child_self_ready(const struct pp_child_self *self);

// Writes the call that failed into the page, where the parent finds it when it misses the child's
// report or its exit code, and returns PP_CHILD_EXIT_SETUP for the child to end with.
int pp_child_self_fail(const struct pp_child_self *self, const struct pp_calls *calls);

// Whether the parent has ended or the child's time is over. A child that works in a loop looks at
// this, and then ends with PP_CHILD_EXIT_ORPHAN.
bool pp_child_self_over(const struct pp_child_self *self);

#endif
