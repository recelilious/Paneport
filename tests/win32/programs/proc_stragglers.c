// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// proc_stragglers.exe: the end-of-process cases of M8.1 in which a thread does not leave when its
// process ends, because it works in Wine's Unix side where nothing can take it out (S8.1.4,
// docs/design/pseudo-processes.md section 11). The call that works there for as long as it is told
// is made for the harness (checks/thread_places.h), and only the harness's builds of Paneport's
// Wine fork have it. It also counts what an end has left, but not in multi mode. So the program
// fails on Windows, in multi mode and as a build for i686.
//
// The first argument is a role, which the case of that name runs. A parent role starts children by
// running its own path with a child role. Children print nothing, every wait is bounded, and every
// line of a passing run is fixed.
//
//   kill_long_call          Terminates a child with a thread in such a call, and lets the call go a
//                           second after the end; then one whose call goes on until the log names
//                           the thread, 5 seconds after the end, while a third process counts on.
//                           The parent's wait must return at once, the thread may run no code of
//                           the program after its call, and the log may name it only once.
//   self_exit_stragglers    Children that end themselves by ExitProcess: one with a thread in each
//                           place of thread_places.h; one with a thread in a call of half a second,
//                           which the loader's shutdown must wait for; and one with a thread in a
//                           call that goes on, which must end after 2 seconds without the shutdown.
//   output_exit             Ends while a thread of its own is in a call that lasts longer than the
//                           case may take. The harness must see the end of its output nevertheless.
//   session_end_stragglers  Starts a child with a thread in such a call, says that the session can
//                           stop, and goes on until the harness stops it.

#include <stdbool.h>
#include <stddef.h>

#include <windows.h>

#include "child_process.h"
#include "end_cases.h"
#include "test_output.h"
#include "thread_places.h"

#define PROGRAM "proc_stragglers"

// The exit codes of a child that was terminated and of one that ended itself.
#define KILL_CODE 77U
#define EXIT_CODE 41U

// How long a call works at most that the parent lets go, how long the short one works that the
// loader's shutdown waits for, and how long the one works that nobody lets go, in milliseconds.
#define HELD_CALL_MS 120000U
#define SHORT_CALL_MS 500U
#define ENDLESS_CALL_MS 3600000U

// How long the parent holds the first call after the end of its process. The log gets its line
// after 5 seconds, which leaves a slow machine some time.
#define HOLD_MS 1000U

// The least time that a process gives its other threads when it ends itself, somewhat less than the
// 2 seconds of the fork.
#define EXIT_WAIT_MS 1500U

// How far a process that counts must come while the thread of another one is held.
#define COUNTS_MEANWHILE 1000

#define COUNT_OF(table) (sizeof(table) / sizeof(table)[0])

// ---- a thread in a call ----

static struct pp_thread g_call_thread;

// Sends a thread into a call with the report's structure, and waits until the Unix side works.
static bool start_call(struct pp_end_report *report, ULONG flags, ULONG work_ms) {
    report->call.flags = flags;
    report->call.lock_ms = PP_CHILD_END_BOUND_MS;
    report->call.work_ms = work_ms;
    g_call_thread.place = PP_PLACE_WORK;
    g_call_thread.call = &report->call;
    g_call_thread.returned = &report->returned;
    return (pp_thread_start(&g_call_thread) &&
            pp_wait_for_count(g_call_thread.handle, &report->call.state, PP_HARNESS_WORKS)) != 0;
}

static void let_go(struct pp_end_report *report) {
    (void)InterlockedExchange(&report->call.release, 1);
}

// ---- kill_long_call ----

struct long_call {
    ULONG flags;
    const char *line;
};

static const struct long_call k_long_calls[] = {
    {0U, "a child ended at once, and its thread left after the call"},
    {PP_HARNESS_SLEEP | PP_HARNESS_LOCK, "the log named a thread that did not leave, once"},
};

static int child_call(const struct pp_child_self *self) {
    const size_t row = pp_child_row(self);
    if (row >= COUNT_OF(k_long_calls) ||
        !start_call(self->page, k_long_calls[row].flags, HELD_CALL_MS) ||
        !pp_child_self_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    return pp_linger(self);
}

static int child_count(const struct pp_child_self *self) {
    struct pp_end_report *report = self->page;
    if (!pp_child_self_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    while (!pp_child_self_over(self)) {
        (void)InterlockedIncrement(&report->counts);
    }
    return PP_CHILD_EXIT_ORPHAN;
}

// Terminates the child in its call. The parent's wait must return while the call goes on.
static bool kill_in_call(struct pp_test_run *run, const struct pp_child *child) {
    const struct pp_end_report *report = child->page;
    return (pp_child_wait_ready(run, child) && pp_child_kill(run, child, KILL_CODE) &&
            pp_test_check(run, report->call.state == PP_HARNESS_WORKS,
                          "the wait for the child returns while its call goes on")) != 0;
}

// Lets the call of the ended child go. Its thread must leave without running the program again.
static bool end_call(struct pp_test_run *run, const struct pp_child *child,
                     const struct pp_harness_call *before, ULONG late_ends) {
    const struct pp_end_change change = {0U, late_ends};
    struct pp_end_report *report = child->page;
    let_go(report);
    return (pp_end_check(run, before, &change) &&
            pp_test_check(run, report->returned == 0,
                          "the thread runs no code of the program after its call") &&
            pp_end_lock_is_free(run)) != 0;
}

static bool kill_working_call(struct pp_test_run *run, const struct pp_child *child,
                              const struct pp_harness_call *before) {
    if (!kill_in_call(run, child)) {
        return false;
    }
    Sleep(HOLD_MS);
    return end_call(run, child, before, 0U);
}

// Waits until the log has a line more about threads that have not left.
static bool wait_for_log(struct pp_test_run *run, const struct pp_harness_call *before) {
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(PP_CHILD_END_BOUND_MS);
    struct pp_harness_call now;
    while (pp_end_counts(run, &now)) {
        if (now.late_ends != before->late_ends) {
            return true;
        }
        if (pp_ticks_now() >= end) {
            return pp_test_check(run, false, "the log names the thread that has not left");
        }
        Sleep(PP_PLACE_SETTLE_MS);
    }
    return false;
}

static bool goes_on_counting(struct pp_test_run *run, const struct pp_child *child) {
    const struct pp_end_report *report = child->page;
    return pp_test_check(
        run, pp_wait_for_count(child->process, &report->counts, report->counts + COUNTS_MEANWHILE),
        "another process goes on meanwhile");
}

static bool kill_sleeping_call(struct pp_test_run *run, const struct pp_child *child,
                               const struct pp_harness_call *before) {
    struct pp_child other;
    if (!pp_child_start(run, &other, "count-child", (unsigned)COUNT_OF(k_long_calls) + 1U, NULL)) {
        return false;
    }
    const bool good =
        (pp_child_wait_ready(run, &other) && kill_in_call(run, child) &&
         wait_for_log(run, before) && goes_on_counting(run, &other) && pp_work_goes_on(run) &&
         end_call(run, child, before, 1U) && pp_child_kill(run, &other, KILL_CODE)) != 0;
    pp_child_release(&other);
    return good;
}

static void run_kill_long_call(struct pp_test_run *run, unsigned count) {
    (void)count;
    for (size_t row = 0U; row < COUNT_OF(k_long_calls); row++) {
        struct pp_harness_call before;
        struct pp_child child;
        if (!pp_end_wait(run, &before) || !pp_child_start_row(run, &child, "call-child", row)) {
            return;
        }
        bool good = false;
        if (row == 0U) {
            good = kill_working_call(run, &child, &before);
        } else {
            good = kill_sleeping_call(run, &child, &before);
        }
        let_go(child.page);
        pp_child_release(&child);
        if (!good || !pp_work_goes_on(run)) {
            return;
        }
        pp_test_line(run, PROGRAM ": %s", k_long_calls[row].line);
    }
}

// ---- self_exit_stragglers ----

// A thread in each place. The first has the harness's lock and is sure to be there at the end, in a
// callback inside a window procedure. No other one may call back under the lock: whether it had
// come as far as the lock by then would depend on the machine, and with it how many are turned
// back.
static const struct pp_thread k_everywhere[] = {
    {.place = PP_PLACE_NESTED, .stay = pp_stay_compute},
    {.place = PP_PLACE_QUEUE, .stay = pp_stay_wait},
    {.place = PP_PLACE_GUEST, .stay = pp_stay_compute},
    {.place = PP_PLACE_GUEST, .stay = pp_stay_call},
    {.place = PP_PLACE_HEAP},
    {.place = PP_PLACE_EXCEPTION},
    {.place = PP_PLACE_WAIT, .stay = pp_stay_wait},
    {.place = PP_PLACE_SLEEP, .stay = pp_stay_wait},
    {.place = PP_PLACE_SECTION, .stay = pp_stay_wait},
    {.place = PP_PLACE_MESSAGE, .stay = pp_stay_wait},
    {.place = PP_PLACE_HANDLES},
    {.place = PP_PLACE_WINDOWS},
    {.place = PP_PLACE_THREADS},
    {.place = PP_PLACE_PROCEDURE, .stay = pp_stay_compute},
    {.place = PP_PLACE_PROCEDURE, .stay = pp_stay_wait},
    {.place = PP_PLACE_HOOK, .stay = pp_stay_call},
};

// The first of them.
#define TURNED_BACK_EVERYWHERE 1U

static struct pp_thread g_threads[COUNT_OF(k_everywhere)];

static bool start_everywhere(void) {
    for (size_t index = 0U; index < COUNT_OF(k_everywhere); index++) {
        g_threads[index] = k_everywhere[index];
        if (!pp_thread_start(&g_threads[index]) ||
            !pp_thread_wait(&g_threads[index], PP_THREAD_ON_ITS_WAY)) {
            return false;
        }
        // The others need not arrive: the end may find them on their way as well.
        if (index == 0U && !pp_thread_arrive(&g_threads[index])) {
            return false;
        }
    }
    Sleep(PP_PLACE_SETTLE_MS);
    return true;
}

struct self_exit {
    // How long the call of the child's other thread works, or 0 for a thread in each place.
    ULONG call_ms;
    struct pp_end_change change;
    // What the loader's shutdown gets done, and the state of the call when it begins.
    LONG shutdown_work;
    LONG shutdown_state;
    const char *line;
};

static const struct self_exit k_self_exits[] = {
    {
        .change = {TURNED_BACK_EVERYWHERE, 0U},
        .shutdown_work = PP_WORK_ALL,
        .line = "a child with a thread in each place ended itself",
    },
    {
        .call_ms = SHORT_CALL_MS,
        .shutdown_work = PP_WORK_ALL,
        .shutdown_state = PP_HARNESS_WORKED,
        .line = "the loader's shutdown waited for a thread in a short call",
    },
    {
        .call_ms = HELD_CALL_MS,
        .change = {0U, 1U},
        .line = "a child whose thread did not leave ended without the loader's shutdown",
    },
};

static int child_self_exit(const struct pp_child_self *self) {
    const size_t row = pp_child_row(self);
    if (row >= COUNT_OF(k_self_exits) || !pp_shutdown_prepare()) {
        return PP_CHILD_EXIT_SETUP;
    }
    const ULONG call_ms = k_self_exits[row].call_ms;
    if (call_ms == 0U ? !start_everywhere() : !start_call(self->page, 0U, call_ms)) {
        return PP_CHILD_EXIT_SETUP;
    }
    pp_exit_process(self->page, EXIT_CODE);
}

// Checks what the child did on its way out. With a call that goes on it must have waited, and ended
// before the call.
static bool check_way_out(struct pp_test_run *run, const struct self_exit *way,
                          const struct pp_end_report *report) {
    if (way->call_ms == HELD_CALL_MS &&
        (!pp_test_check(run, pp_ticks_now() - report->exit_ticks >= pp_ticks_of_ms(EXIT_WAIT_MS),
                        "the child gives its thread time to leave") ||
         !pp_test_check(run, report->call.state == PP_HARNESS_WORKS,
                        "the child ends while the call goes on"))) {
        return false;
    }
    if (pp_test_check(run,
                      (report->shutdown_work == way->shutdown_work &&
                       report->shutdown_state == way->shutdown_state) != 0,
                      "the loader's shutdown runs after the threads have left, and only then")) {
        return true;
    }
    pp_test_line(run, PROGRAM ": it got to part %ld of its work, from state %ld of the call",
                 report->shutdown_work, report->shutdown_state);
    return false;
}

// Says how far a child came that has not ended in time: a lock that a thread of it took with it can
// stop it in the loader's shutdown, which no limit bounds.
static void print_where_it_stands(struct pp_test_run *run, const struct pp_end_report *report) {
    if (report->exit_ticks == 0) {
        pp_test_line(run, PROGRAM ": the child has not called ExitProcess");
    } else if (report->shutdown_ticks == 0) {
        pp_test_line(run,
                     PROGRAM ": the child called ExitProcess %llu ms ago, and the loader's "
                             "shutdown has not begun",
                     pp_ticks_to_us(pp_ticks_now() - report->exit_ticks) / 1000ULL);
    } else {
        pp_test_line(run,
                     PROGRAM ": the loader's shutdown began %llu ms after ExitProcess and "
                             "stands after part %ld of its work",
                     pp_ticks_to_us(report->shutdown_ticks - report->exit_ticks) / 1000ULL,
                     report->shutdown_work);
    }
}

static bool self_exit(struct pp_test_run *run, size_t row) {
    const struct self_exit *way = &k_self_exits[row];
    struct pp_harness_call before;
    struct pp_child child;
    if (!pp_end_counts(run, &before) || !pp_child_start_row(run, &child, "self-exit-child", row)) {
        return false;
    }
    const bool ended = pp_child_ends_with(run, &child, EXIT_CODE);
    if (!ended && pp_child_runs(&child)) {
        print_where_it_stands(run, child.page);
    }
    const bool good = (ended && check_way_out(run, way, child.page)) != 0;
    // At once, before the log gets a line for this end too.
    let_go(child.page);
    const bool clean = (good && pp_end_check(run, &before, &way->change) &&
                        pp_end_lock_is_free(run) && pp_work_goes_on(run)) != 0;
    pp_child_release(&child);
    if (clean) {
        pp_test_line(run, PROGRAM ": %s", way->line);
    }
    return clean;
}

static void run_self_exit(struct pp_test_run *run, unsigned count) {
    (void)count;
    for (size_t row = 0U; row < COUNT_OF(k_self_exits); row++) {
        if (!self_exit(run, row)) {
            return;
        }
    }
}

// ---- output_exit ----

static void run_output_exit(struct pp_test_run *run, unsigned count) {
    (void)count;
    static struct pp_end_report report;
    if (pp_test_check(run, start_call(&report, PP_HARNESS_SLEEP, ENDLESS_CALL_MS),
                      "a thread is in the call")) {
        pp_test_line(run, PROGRAM ": the program ends with a thread in a long call");
    }
}

// ---- session_end_stragglers ----

static int child_endless(const struct pp_child_self *self) {
    if (!start_call(self->page, PP_HARNESS_SLEEP, ENDLESS_CALL_MS) || !pp_child_self_ready(self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    return pp_linger(self);
}

static void run_session_end(struct pp_test_run *run, unsigned count) {
    (void)count;
    struct pp_child child;
    if (!pp_child_start(run, &child, "endless-child", 1U, NULL)) {
        return;
    }
    if (pp_child_wait_ready(run, &child)) {
        pp_test_line(run, PROGRAM ": the session can stop");
        // Not a wait for the child, whose end may come a moment before this process's.
        Sleep(PP_CHILD_LIFE_MS);
        (void)pp_test_check(run, false, "the harness stops the session");
    }
    pp_child_release(&child);
}

// ---- main ----

int main(int argc, char **argv) {
    static const struct pp_child_role k_children[] = {
        {"call-child", child_call},
        {"count-child", child_count},
        {"self-exit-child", child_self_exit},
        {"endless-child", child_endless},
    };
    static const struct pp_parent_role k_parents[] = {
        {"kill_long_call", run_kill_long_call, 0U},
        {"self_exit_stragglers", run_self_exit, 0U},
        {"output_exit", run_output_exit, 0U},
        {"session_end_stragglers", run_session_end, 0U},
    };
    const struct pp_roles roles = {
        PROGRAM, k_children, COUNT_OF(k_children), k_parents, COUNT_OF(k_parents),
    };
    return pp_run_role(&roles, argc, argv);
}
