// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_states.exe: the end-of-process cases of M8.1 that end a thread in a known place and look at
// what it leaves behind (S8.1.4, docs/design/pseudo-processes.md section 11).
// checks/thread_places.h says which places there are and takes the threads there. Some need a call
// that only the harness's builds of Paneport's Wine fork have and that counts what an end has left,
// but not in multi mode. So the program fails on Windows, in multi mode and as a build for i686.
//
// The first argument is a role, which the case of that name runs. A parent role starts children by
// running its own path with a child role. Children print nothing, every wait is bounded, and every
// line of a passing run is fixed, but for the measured numbers in those that start with "info: ".
//
//   kill_in_callback       Terminates children with a thread in a window procedure, in a hook, or
//                          in a callback that Wine's Unix side makes under a lock, where the thread
//                          computes, waits or makes system calls. A callback under the lock must be
//                          turned back, so that the lock is free afterwards.
//   exit_in_callback       Children that end themselves in a callback under the lock, by
//                          ExitProcess and by TerminateProcess, and one in which only the thread
//                          ends there, by ExitThread. The lock must be free each time, and only the
//                          last child may come to the loader's shutdown.
//   terminate_thread_lock  Ends threads of the program itself by TerminateThread, in each place
//                          where Windows would leave no lock behind either. The program must go on
//                          with its work, and nobody may be left who has to join a thread.
//   kill_matrix N          Terminates N children, 1 to 5000, at pseudo-random moments, while others
//                          run: every fourth while it starts, and the others with four threads that
//                          go to places over and over, which the child's number picks. Nothing may
//                          be left of any of them, and how much more memory and how many more
//                          descriptors the Unix process may have follows their number.

#include <stdbool.h>
#include <stddef.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include <windows.h>

#include "child_process.h"
#include "end_cases.h"
#include "test_output.h"
#include "thread_places.h"

#define PROGRAM "proc_states"

// The exit codes of the children and the threads that end as they should.
#define KILL_CODE 77U
#define EXIT_CODE 41U
#define TERMINATE_CODE 42U
#define THREAD_CODE 43U
#define NORMAL_CODE 44U

// The longest time after which a thread that is always busy is ended.
#define BUSY_WAIT_US 2000U

// The matrix: how many children run at a time, how many threads each has, and the longest waits
// before the kill of a child whose threads have started and of one that still starts, of which the
// second is about what a start takes on a fast machine. The first children end before anything is
// measured, so that what Wine keeps for good is there by then.
#define MATRIX_WIDTH 4U
#define MATRIX_THREADS 4U
#define MATRIX_WAIT_US 20000U
#define MATRIX_START_US 120000U
#define MATRIX_WARM_UP 16U
#define MATRIX_MAX 5000U

// How much more the Unix process may hold after the last child than after the warm-up. The memory
// that each child may leave is far less than the 1.4 MiB or so that it had.
#define MORE_DESCRIPTORS 4U
#define MORE_MEMORY_KIB 8192U
#define MORE_MEMORY_KIB_EACH 128U

// Where the pseudo-random moments start, so that every run picks the same ones.
#define SEED 0x2545F491U

#define COUNT_OF(table) (sizeof(table) / sizeof(table)[0])

// The threads of this process, which use the memory until it ends.
static struct pp_thread g_threads[MATRIX_THREADS];

// ---- kill_in_callback ----

struct callback_kill {
    enum pp_place place;
    pp_stay_t stay;
    // How many callbacks under the lock the end turns back.
    ULONG turned_back;
    const char *what;
};

static const struct callback_kill k_callback_kills[] = {
    {PP_PLACE_PROCEDURE, pp_stay_compute, 0U, "computed in a window procedure"},
    {PP_PLACE_PROCEDURE, pp_stay_wait, 0U, "waited in a window procedure"},
    {PP_PLACE_HOOK, pp_stay_compute, 0U, "computed in a hook"},
    {PP_PLACE_HOOK, pp_stay_call, 0U, "made system calls in a hook"},
    {PP_PLACE_LOCK, pp_stay_compute, 1U, "computed in a callback under a lock"},
    {PP_PLACE_NESTED, pp_stay_compute, 1U, "computed in one inside a window procedure"},
    {PP_PLACE_NESTED, pp_stay_wait, 1U, "waited in one inside a window procedure"},
    {PP_PLACE_NESTED, pp_stay_call, 1U, "made system calls in one inside a window procedure"},
};

static int child_callback(const struct pp_child_self *self) {
    const size_t row = pp_child_row(self);
    if (row >= COUNT_OF(k_callback_kills)) {
        return PP_CHILD_EXIT_SETUP;
    }
    struct pp_thread *thread = &g_threads[0];
    thread->place = k_callback_kills[row].place;
    thread->stay = k_callback_kills[row].stay;
    if (!pp_thread_start(thread) || !pp_thread_arrive(thread) || !pp_child_self_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    return pp_linger(self);
}

static bool kill_in_callback(struct pp_test_run *run, size_t row) {
    const struct callback_kill *kill = &k_callback_kills[row];
    const struct pp_end_change change = {kill->turned_back, 0U};
    struct pp_harness_call before;
    struct pp_child child;
    if (!pp_end_counts(run, &before) || !pp_child_start_row(run, &child, "callback-child", row)) {
        return false;
    }
    const bool good = (pp_child_wait_ready(run, &child) && pp_child_kill(run, &child, KILL_CODE) &&
                       pp_end_check(run, &before, &change) && pp_end_lock_is_free(run) &&
                       pp_work_goes_on(run)) != 0;
    pp_child_release(&child);
    if (good) {
        pp_test_line(run, PROGRAM ": the parent went on after a thread that %s", kill->what);
    }
    return good;
}

static void run_kill_in_callback(struct pp_test_run *run, unsigned count) {
    (void)count;
    for (size_t row = 0U; row < COUNT_OF(k_callback_kills); row++) {
        if (!kill_in_callback(run, row)) {
            return;
        }
    }
}

// ---- exit_in_callback ----

static struct pp_end_report *g_report;

static void exit_there(struct pp_thread *thread) {
    (void)thread;
    pp_exit_process(g_report, EXIT_CODE);
}

static void terminate_there(struct pp_thread *thread) {
    (void)thread;
    pp_shutdown_report(g_report);
    (void)TerminateProcess(GetCurrentProcess(), TERMINATE_CODE);
}

static void exit_thread_there(struct pp_thread *thread) {
    (void)thread;
    ExitThread(THREAD_CODE);
}

struct callback_exit {
    pp_stay_t stay;
    DWORD code;
    // What the loader's shutdown gets done.
    LONG shutdown_work;
    const char *line;
};

static const struct callback_exit k_callback_exits[] = {
    {exit_there, EXIT_CODE, PP_WORK_NONE, "ExitProcess in a callback under a lock ended the child"},
    {terminate_there, TERMINATE_CODE, PP_WORK_NONE, "TerminateProcess there ended the child"},
    {exit_thread_there, NORMAL_CODE, PP_WORK_ALL, "ExitThread there ended the thread alone"},
};

// Waits until no thread of this process is left to be joined but as many as before.
static bool threads_are_joined(ULONG before) {
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_END_BOUND_MS);
    struct pp_harness_call now;
    while (pp_harness_count(&now, false)) {
        if (now.threads <= before) {
            return true;
        }
        if (pp_ticks_now() >= end) {
            return false;
        }
        Sleep(1U);
    }
    return false;
}

static int child_exit(const struct pp_child_self *self) {
    const size_t row = pp_child_row(self);
    struct pp_harness_call before;
    g_report = self->page;
    if (row >= COUNT_OF(k_callback_exits) || !pp_shutdown_prepare() ||
        !pp_harness_count(&before, false)) {
        return PP_CHILD_EXIT_SETUP;
    }
    struct pp_thread *thread = &g_threads[0];
    thread->place = PP_PLACE_LOCK;
    thread->stay = k_callback_exits[row].stay;
    if (!pp_thread_start(thread)) {
        return PP_CHILD_EXIT_SETUP;
    }
    // Only the child whose thread ends alone comes further.
    DWORD code = 0U;
    struct pp_harness_call call = {.flags = PP_HARNESS_LOCK, .lock_ms = PP_CHILD_END_BOUND_MS};
    if (WaitForSingleObject(thread->handle, PP_CHILD_END_BOUND_MS) != WAIT_OBJECT_0 ||
        GetExitCodeThread(thread->handle, &code) == FALSE || code != THREAD_CODE ||
        !pp_harness_make(&call) || !threads_are_joined(before.threads)) {
        return PP_CHILD_EXIT_SETUP;
    }
    pp_exit_process(g_report, NORMAL_CODE);
}

static bool exit_in_callback(struct pp_test_run *run, size_t row) {
    const struct callback_exit *way = &k_callback_exits[row];
    const struct pp_end_change change = {1U, 0U};
    struct pp_harness_call before;
    struct pp_child child;
    if (!pp_end_counts(run, &before) || !pp_child_start_row(run, &child, "exit-child", row)) {
        return false;
    }
    const struct pp_end_report *report = child.page;
    const bool good =
        (pp_child_ends_with(run, &child, way->code) &&
         pp_test_check(run, report->shutdown_work == way->shutdown_work,
                       "the loader's shutdown runs in the child that ends normally only") &&
         pp_end_check(run, &before, &change) && pp_end_lock_is_free(run) && pp_work_goes_on(run)) !=
        0;
    pp_child_release(&child);
    if (good) {
        pp_test_line(run, PROGRAM ": %s", way->line);
    }
    return good;
}

static void run_exit_in_callback(struct pp_test_run *run, unsigned count) {
    (void)count;
    for (size_t row = 0U; row < COUNT_OF(k_callback_exits); row++) {
        if (!exit_in_callback(run, row)) {
            return;
        }
    }
}

// ---- terminate_thread_lock ----

struct termination {
    enum pp_place place;
    pp_stay_t stay;
    bool suspended;
    // How many callbacks under the lock are turned back.
    ULONG turned_back;
    // How many threads end there. One that is always busy is ended at pseudo-random moments.
    unsigned rounds;
    const char *what;
};

// Without the places at which a thread leaves something behind on Windows as well: the heap and the
// exceptions, whose locks belong to the program's own DLLs, and the start of a thread, which
// CreateThread makes suspended and then resumes.
static const struct termination k_terminations[] = {
    {PP_PLACE_GUEST, pp_stay_compute, false, 0U, 1U, "computed"},
    {PP_PLACE_GUEST, pp_stay_compute, true, 0U, 1U, "was suspended"},
    {PP_PLACE_GUEST, pp_stay_call, false, 0U, 10U, "made system calls"},
    {PP_PLACE_WAIT, pp_stay_wait, false, 0U, 1U, "waited for an object"},
    {PP_PLACE_SLEEP, pp_stay_wait, false, 0U, 1U, "slept"},
    {PP_PLACE_SECTION, pp_stay_wait, false, 0U, 1U, "waited for a critical section"},
    {PP_PLACE_MESSAGE, pp_stay_wait, false, 0U, 1U, "waited for a message"},
    {PP_PLACE_HANDLES, NULL, false, 0U, 20U, "opened and closed handles"},
    {PP_PLACE_WINDOWS, NULL, false, 0U, 20U, "made and moved windows"},
    {PP_PLACE_PROCEDURE, pp_stay_compute, false, 0U, 1U, "computed in a window procedure"},
    {PP_PLACE_PROCEDURE, pp_stay_wait, false, 0U, 1U, "waited in a window procedure"},
    {PP_PLACE_HOOK, pp_stay_call, false, 0U, 1U, "made system calls in a hook"},
    {PP_PLACE_LOCK, pp_stay_compute, false, 1U, 1U, "computed in a callback under a lock"},
    {PP_PLACE_NESTED, pp_stay_wait, false, 1U, 1U, "waited in one inside a window procedure"},
    {PP_PLACE_WORK, NULL, false, 0U, 20U, "worked in short calls of the Unix side"},
};

// Takes a thread of this process to its place and ends it there.
static bool terminate_one(struct pp_test_run *run, const struct termination *way,
                          unsigned *random) {
    struct pp_thread *thread = &g_threads[0];
    memset(thread, 0, sizeof *thread);
    thread->place = way->place;
    thread->stay = way->stay;
    if (!pp_test_check(run, (pp_thread_start(thread) && pp_thread_arrive(thread)) != 0,
                       "a thread gets to its place")) {
        return false;
    }
    if (way->rounds > 1U) {
        pp_wait_part_of(random, BUSY_WAIT_US);
    }
    if (way->suspended && !pp_test_check(run, SuspendThread(thread->handle) != (DWORD)-1,
                                         "the thread is suspended")) {
        return false;
    }
    DWORD code = 0U;
    const bool ended =
        (TerminateThread(thread->handle, THREAD_CODE) != FALSE &&
         WaitForSingleObject(thread->handle, PP_CHILD_END_BOUND_MS) == WAIT_OBJECT_0 &&
         GetExitCodeThread(thread->handle, &code) != FALSE && code == THREAD_CODE) != 0;
    (void)CloseHandle(thread->handle);
    return pp_test_check(run, ended, "the thread ends with its exit code");
}

static bool terminate_and_go_on(struct pp_test_run *run, size_t row, ULONG threads) {
    const struct termination *way = &k_terminations[row];
    const struct pp_end_change change = {way->turned_back, 0U};
    unsigned random = SEED + (unsigned)row;
    struct pp_harness_call before;
    if (!pp_end_counts(run, &before)) {
        return false;
    }
    for (unsigned round = 0U; round < way->rounds; round++) {
        // After its join a thread uses its memory no more, so the next one can have it.
        if (!terminate_one(run, way, &random) ||
            !pp_test_check(run, threads_are_joined(threads), "nobody is left to join the thread")) {
            return false;
        }
    }
    if (!pp_end_check(run, &before, &change) || !pp_end_lock_is_free(run) ||
        !pp_work_goes_on(run)) {
        return false;
    }
    pp_test_line(run, PROGRAM ": the process went on after a thread that %s", way->what);
    return true;
}

static void run_terminate_thread(struct pp_test_run *run, unsigned count) {
    (void)count;
    // Wine joins a thread that ends by itself when the next one ends, so one more than this thread
    // is there after the first work, and after each later one.
    struct pp_harness_call counts;
    if (!pp_work_goes_on(run) || !pp_end_counts(run, &counts)) {
        return;
    }
    for (size_t row = 0U; row < COUNT_OF(k_terminations); row++) {
        if (!terminate_and_go_on(run, row, counts.threads)) {
            return;
        }
    }
}

// ---- kill_matrix ----

// Without the critical section and the queue, from which no thread of these children comes back.
static const enum pp_place k_matrix_places[] = {
    PP_PLACE_GUEST,   PP_PLACE_HEAP,    PP_PLACE_EXCEPTION, PP_PLACE_WAIT,      PP_PLACE_SLEEP,
    PP_PLACE_HANDLES, PP_PLACE_WINDOWS, PP_PLACE_THREADS,   PP_PLACE_PROCEDURE, PP_PLACE_HOOK,
    PP_PLACE_LOCK,    PP_PLACE_NESTED,  PP_PLACE_QUEUE,     PP_PLACE_WORK,
};

// The option is the child's number, which picks where its threads go: the first to one place after
// another, and the others a step further each, which changes too.
static int child_matrix(const struct pp_child_self *self) {
    const unsigned long number = strtoul(self->option, NULL, 10);
    const size_t step = 1U + ((number / COUNT_OF(k_matrix_places)) % (MATRIX_THREADS - 1U));
    for (size_t index = 0U; index < MATRIX_THREADS; index++) {
        struct pp_thread *thread = &g_threads[index];
        thread->place = k_matrix_places[(number + (index * step)) % COUNT_OF(k_matrix_places)];
        if (!pp_thread_start(thread)) {
            return PP_CHILD_EXIT_SETUP;
        }
    }
    return pp_child_self_ready(self) ? pp_linger(self) : PP_CHILD_EXIT_SETUP;
}

// What the ends of the children share: the state of their pseudo-random moments, and how many of
// them came before the child was ready.
struct matrix {
    unsigned random;
    unsigned not_ready;
};

// Terminates the child after a pseudo-random part of the time.
static bool end_matrix_child(struct pp_test_run *run, struct pp_child *child, unsigned within_us,
                             struct matrix *matrix) {
    pp_wait_part_of(&matrix->random, within_us);
    const bool good = pp_child_kill(run, child, KILL_CODE);
    // The event stays as it is, because its child has ended.
    if (WaitForSingleObject(child->ready, 0U) == WAIT_TIMEOUT) {
        matrix->not_ready++;
    }
    pp_child_release(child);
    return good;
}

// Starts the child with the number. Every fourth ends here, before anything else happens: once
// others have started or ended, it would be ready.
static bool start_matrix_child(struct pp_test_run *run, struct pp_child *child, unsigned number,
                               struct matrix *matrix) {
    char option[16];
    (void)snprintf(option, sizeof option, "%u", number);
    return (pp_child_start(run, child, "matrix-child", number, option) &&
            (number % 4U != 0U || end_matrix_child(run, child, MATRIX_START_US, matrix))) != 0;
}

// Ends the children with the numbers from first on. Those that do not end at their start end after
// the starts of the next MATRIX_WIDTH - 1, with their threads on the way to their places or there.
static bool end_children(struct pp_test_run *run, unsigned first, unsigned count,
                         struct matrix *matrix) {
    struct pp_child children[MATRIX_WIDTH];
    memset(children, 0, sizeof children);
    bool good = true;
    unsigned started = 0U;
    for (unsigned ended = 0U; good && ended < count; ended++) {
        while (good && started < count && started - ended < MATRIX_WIDTH) {
            good =
                start_matrix_child(run, &children[started % MATRIX_WIDTH], first + started, matrix);
            started++;
        }
        struct pp_child *child = &children[ended % MATRIX_WIDTH];
        if (good && child->process != NULL) {
            good = (pp_child_wait_ready(run, child) &&
                    end_matrix_child(run, child, MATRIX_WAIT_US, matrix)) != 0;
        }
    }
    for (size_t index = 0U; index < MATRIX_WIDTH; index++) {
        pp_child_release(&children[index]);
    }
    return good;
}

// Checks that nothing is left of the children but counts: how many callbacks were turned back is
// another number in every run.
static bool matrix_is_clean(struct pp_test_run *run, const struct pp_harness_call *before) {
    struct pp_harness_call now;
    return (pp_end_wait(run, &now) &&
            pp_test_check(run, now.late_ends == before->late_ends,
                          "every thread of an ended process has left in time") &&
            pp_end_lock_is_free(run) && pp_work_goes_on(run)) != 0;
}

static bool measure(struct pp_test_run *run, struct pp_harness_call *counts) {
    return pp_test_check(run, pp_harness_count(counts, true), "the harness's call measures");
}

// Checks what the Unix process holds after the last child against what it held after the warm-up.
static bool check_growth(struct pp_test_run *run, const struct pp_harness_call *start,
                         const struct pp_harness_call *end, unsigned warm_up, unsigned count) {
    pp_test_line(
        run, "info: %lu descriptors and %lu KiB after %u children, %lu and %lu KiB after %u",
        start->descriptors, start->memory_kib, warm_up, end->descriptors, end->memory_kib, count);
    const ULONG more_kib = MORE_MEMORY_KIB + (MORE_MEMORY_KIB_EACH * (count - warm_up));
    const bool closed =
        pp_test_check(run, end->descriptors <= start->descriptors + MORE_DESCRIPTORS,
                      "the descriptors of the ended processes are closed");
    const bool freed = pp_test_check(run, end->memory_kib <= start->memory_kib + more_kib,
                                     "the memory of the ended processes is free");
    return (closed && freed) != 0;
}

static void run_kill_matrix(struct pp_test_run *run, unsigned count) {
    const unsigned warm_up = count < MATRIX_WARM_UP ? count : MATRIX_WARM_UP;
    struct matrix matrix = {.random = SEED};
    struct pp_harness_call before;
    struct pp_harness_call start;
    struct pp_harness_call end;
    if (!pp_end_counts(run, &before) || !end_children(run, 1U, warm_up, &matrix) ||
        !matrix_is_clean(run, &before) || !measure(run, &start) ||
        !end_children(run, 1U + warm_up, count - warm_up, &matrix) ||
        !matrix_is_clean(run, &before) || !measure(run, &end)) {
        return;
    }
    pp_test_line(run, "info: %u of %u children ended before they were ready", matrix.not_ready,
                 count);
    if (check_growth(run, &start, &end, warm_up, count)) {
        pp_test_line(run, PROGRAM ": nothing was left of any child");
    }
}

// ---- main ----

int main(int argc, char **argv) {
    static const struct pp_child_role k_children[] = {
        {"callback-child", child_callback},
        {"exit-child", child_exit},
        {"matrix-child", child_matrix},
    };
    static const struct pp_parent_role k_parents[] = {
        {"kill_in_callback", run_kill_in_callback, 0U},
        {"exit_in_callback", run_exit_in_callback, 0U},
        {"terminate_thread_lock", run_terminate_thread, 0U},
        {"kill_matrix", run_kill_matrix, MATRIX_MAX},
    };
    const struct pp_roles roles = {
        PROGRAM, k_children, COUNT_OF(k_children), k_parents, COUNT_OF(k_parents),
    };
    return pp_run_role(&roles, argc, argv);
}
