// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S10.1.3: the ownership check of test builds (C-0005 section 4, docs/design/signals.md
// section 11) and the check that each managed callback runs on the host event thread. A stand-in
// handler plays the runtime's part: the check fails, naming its comparison, when a handler is
// installed on SIGUSR1 or on a fault signal after pp_init, and passes otherwise; the same holds
// for SIGTERM, SIGPIPE, and on iOS SIGINT and SIGQUIT, for a change of flags, and for the Mach
// exception ports of the thread that called pp_init and of the task. The process here has no
// runtime, so the host counts it as Mono; the CoreCLR rules have their own program,
// test_signal_runtime.c.

#include <TargetConditionals.h>
#include <mach/mach.h>
#include <pthread.h>
#include <sched.h>
#include <signal.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/wait.h>
#include <time.h>
#include <unistd.h>

#include "event_thread.h"
#include "mach_test_support.h"
#include "paneport/host.h"
#include "paneport/testing.h"
#include "pp_check.h"
#include "signal_test_support.h"
#include "signals/signal_ports.h"
#include "signals/signal_state.h"
#include "signals/signals.h"
#include "test_support.h"

// The documented singleton of this program (C-0010 section 3): the path that the program
// started with, which a case needs to start a child.
static const char *s_program;

static void stand_in_handler(int signal_number) { (void)signal_number; }

static void other_handler(int signal_number) { (void)signal_number; }

// Sets an action and returns the one it replaced.
static struct sigaction set_action(int signal_number, void (*handler)(int), int flags) {
    struct sigaction action;
    memset(&action, 0, sizeof action);
    action.sa_handler = handler;
    action.sa_flags = flags;
    PP_CHECK_EQUAL(sigemptyset(&action.sa_mask), 0);
    struct sigaction previous;
    PP_CHECK_EQUAL(sigaction(signal_number, &action, &previous), 0);
    return previous;
}

static void restore_action(int signal_number, const struct sigaction *previous) {
    PP_CHECK_EQUAL(sigaction(signal_number, previous, NULL), 0);
}

// Checks that the ownership check fails and names the comparison, in its out parameter and in
// the message.
static void check_fails_at(int32_t expected, const char *name) {
    int32_t comparison = -1;
    PP_CHECK_EQUAL(pp_test_signals_check_ownership(&comparison), PP_E_SYSTEM);
    PP_CHECK_EQUAL(comparison, expected);
    PP_CHECK(strstr(pp_last_error(), name) != NULL);
}

// Checks that the ownership check passes; when it does not, prints the comparison that failed
// and the check's message, which names the comparison and, for a port that could not be read,
// the Mach result.
static void check_passes(void) {
    int32_t comparison = -1;
    const pp_status_t status = pp_test_signals_check_ownership(&comparison);
    if (status != PP_OK) {
        (void)fprintf(stderr, "The ownership check returned %d at comparison %d: %s\n", (int)status,
                      (int)comparison, pp_last_error());
    }
    PP_CHECK_EQUAL(status, PP_OK);
    PP_CHECK_EQUAL(comparison, 0);
    PP_CHECK_EQUAL(pp_test_signals_check_ownership(NULL), PP_OK);
}

static void fails_before_init(void) {
    int32_t comparison = -1;
    PP_CHECK_EQUAL(pp_test_signals_check_ownership(&comparison), PP_E_NOT_INITIALIZED);
    PP_CHECK_EQUAL(comparison, 0);
}

static void passes_after_init(void) {
    pp_start_host(NULL);
    check_passes();
}

// A runtime's handler that replaces the dispatcher's on a fault signal fails the check at that
// signal, as before, and the check passes again when the dispatcher's handler is back.
static void fails_when_a_fault_signal_is_replaced(void) {
    pp_start_host(NULL);
    const struct sigaction previous = set_action(SIGSEGV, stand_in_handler, 0);
    check_fails_at(SIGSEGV, "SIGSEGV");
    restore_action(SIGSEGV, &previous);
    check_passes();
}

// The stand-in plays CoreCLR's activation handler, which pp_init found on SIGUSR1: the check
// passes while it stays and fails once another handler takes its place.
static void fails_when_sigusr1_is_replaced(void) {
    (void)set_action(SIGUSR1, stand_in_handler, 0);
    pp_start_host(NULL);
    check_passes();
    const struct sigaction previous = set_action(SIGUSR1, other_handler, 0);
    check_fails_at(SIGUSR1, "SIGUSR1");
    restore_action(SIGUSR1, &previous);
    check_passes();
}

// A handler that appears on SIGUSR1 after pp_init found the default action fails the check too.
static void fails_when_sigusr1_gains_a_handler(void) {
    pp_start_host(NULL);
    check_passes();
    const struct sigaction previous = set_action(SIGUSR1, stand_in_handler, 0);
    check_fails_at(SIGUSR1, "SIGUSR1");
    restore_action(SIGUSR1, &previous);
    check_passes();
}

// The same handler with other flags is another action: the comparison is by handler and flags.
static void fails_when_only_the_flags_change(void) {
    (void)set_action(SIGUSR1, stand_in_handler, 0);
    pp_start_host(NULL);
    const struct sigaction previous = set_action(SIGUSR1, stand_in_handler, SA_RESTART);
    check_fails_at(SIGUSR1, "SIGUSR1");
    restore_action(SIGUSR1, &previous);
    check_passes();
}

static void fails_when_sigterm_changes(void) {
    pp_start_host(NULL);
    const struct sigaction previous = set_action(SIGTERM, stand_in_handler, 0);
    check_fails_at(SIGTERM, "SIGTERM");
    restore_action(SIGTERM, &previous);
    check_passes();
}

static void fails_when_sigpipe_changes(void) {
    (void)set_action(SIGPIPE, SIG_IGN, 0);
    pp_start_host(NULL);
    check_passes();
    const struct sigaction previous = set_action(SIGPIPE, stand_in_handler, 0);
    check_fails_at(SIGPIPE, "SIGPIPE");
    restore_action(SIGPIPE, &previous);
    check_passes();
}

// Wine's server_init_process ignores SIGPIPE, with no flags, in the first guest process, after
// pp_init found it at the default: an ignored SIGPIPE passes whatever its flags, and the check
// passes again with the action that pp_init found.
static void sigpipe_ignored_after_init_passes(void) {
    (void)set_action(SIGPIPE, SIG_DFL, 0);
    pp_start_host(NULL);
    check_passes();
    const struct sigaction previous = set_action(SIGPIPE, SIG_IGN, 0);
    check_passes();
    restore_action(SIGPIPE, &previous);
    check_passes();
    (void)set_action(SIGPIPE, SIG_IGN, SA_RESTART);
    check_passes();
    restore_action(SIGPIPE, &previous);
    check_passes();
}

// The default action after pp_init found SIGPIPE ignored fails the check: it is no longer ignored.
static void fails_when_sigpipe_loses_its_ignore(void) {
    (void)set_action(SIGPIPE, SIG_IGN, 0);
    pp_start_host(NULL);
    const struct sigaction previous = set_action(SIGPIPE, SIG_DFL, 0);
    check_fails_at(SIGPIPE, "SIGPIPE");
    restore_action(SIGPIPE, &previous);
    check_passes();
}

// A handler on SIGPIPE fails the check although pp_init found the default.
static void fails_when_sigpipe_gains_a_handler(void) {
    (void)set_action(SIGPIPE, SIG_DFL, 0);
    pp_start_host(NULL);
    const struct sigaction previous = set_action(SIGPIPE, stand_in_handler, 0);
    check_fails_at(SIGPIPE, "SIGPIPE");
    restore_action(SIGPIPE, &previous);
    check_passes();
}

// SIGPIPE keeps whatever pp_init found on Mono: only CoreCLR needs it ignored
// (test_signal_runtime.c).
static void sigpipe_may_stay_default_on_mono(void) {
    (void)set_action(SIGPIPE, SIG_DFL, 0);
    pp_start_host(NULL);
    check_passes();
}

// SIGINT and SIGQUIT are compared on iOS only: on macOS the .NET class library may install
// handlers for them after pp_init, for console support.
static void sigint_and_sigquit_are_compared_on_ios_only(void) {
    pp_start_host(NULL);
    const int signals[2] = {SIGINT, SIGQUIT};
    for (size_t index = 0U; index < 2U; index++) {
        const struct sigaction previous = set_action(signals[index], stand_in_handler, 0);
#if TARGET_OS_IOS
        check_fails_at(signals[index], signals[index] == SIGINT ? "SIGINT" : "SIGQUIT");
#else
        check_passes();
#endif
        restore_action(signals[index], &previous);
        check_passes();
    }
}

// The facts of the start-up check: the constructor's last-resort handlers, no CoreCLR here, the
// SIGUSR1 handler that pp_init found, and the thread's exception port, which this case sets.
static bool has_last_resort(int signal_number) {
    struct sigaction current;
    PP_CHECK_EQUAL(sigaction(signal_number, NULL, &current), 0);
    if (!pp_signal_has_flag(current.sa_flags, SA_SIGINFO)) {
        return false;
    }
    return current.sa_sigaction == pp_signal_last_resort;
}

static void facts_show_the_start(void) {
    uint32_t expected_last_resort = 0U;
    for (size_t index = 0U; index < PP_SIGNAL_COUNT; index++) {
        if (has_last_resort(pp_test_signal_at(index))) {
            expected_last_resort |= PP_TEST_FACT_LAST_RESORT_AT_LOAD(index);
        }
    }
    PP_CHECK_EQUAL(pp_test_signals_startup_facts(NULL), PP_E_INVALID_ARGUMENT);
    uint32_t facts = 0xFFFFFFFFU;
    PP_CHECK_EQUAL(pp_test_signals_startup_facts(&facts), PP_OK);
    PP_CHECK_EQUAL(facts, expected_last_resort);

    (void)set_action(SIGUSR1, stand_in_handler, 0);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_test_signals_startup_facts(&facts), PP_OK);
    PP_CHECK_EQUAL(facts & 0xFFU, expected_last_resort);
    PP_CHECK((facts & PP_TEST_FACT_SIGUSR1_HANDLER) != 0U);
    PP_CHECK((facts & PP_TEST_FACT_CORECLR) == 0U);
    PP_CHECK_EQUAL(pp_signals_startup_facts(), facts);
}

// The Mach exception ports. A test keeps what the system reported before it changed a port, and
// puts exactly that back, so that a debugger's or a sanitizer's own port stays.
typedef struct saved_ports_t {
    mach_msg_type_number_t count;
    exception_mask_t masks[EXC_TYPES_COUNT];
    mach_port_t ports[EXC_TYPES_COUNT];
    exception_behavior_t behaviors[EXC_TYPES_COUNT];
    thread_state_flavor_t flavors[EXC_TYPES_COUNT];
} saved_ports_t;

// A new port that no thread receives from, with a send right: a port that the check sees as
// another one. A fault that this port took would never be answered, so no case faults while it
// is in place.
static mach_port_t make_port(void) {
    mach_port_t port = MACH_PORT_NULL;
    PP_CHECK_EQUAL(mach_port_allocate(mach_task_self(), MACH_PORT_RIGHT_RECEIVE, &port),
                   KERN_SUCCESS);
    PP_CHECK_EQUAL(mach_port_insert_right(mach_task_self(), port, port, MACH_MSG_TYPE_MAKE_SEND),
                   KERN_SUCCESS);
    return port;
}

static void free_port(mach_port_t port) {
    PP_CHECK_EQUAL(mach_port_deallocate(mach_task_self(), port), KERN_SUCCESS);
    PP_CHECK_EQUAL(mach_port_mod_refs(mach_task_self(), port, MACH_PORT_RIGHT_RECEIVE, -1),
                   KERN_SUCCESS);
}

static void swap_thread_port(mach_port_t port, saved_ports_t *saved) {
    const mach_port_t thread = mach_thread_self();
    saved->count = EXC_TYPES_COUNT;
    PP_CHECK_EQUAL(thread_swap_exception_ports(thread, EXC_MASK_BAD_ACCESS, port, EXCEPTION_DEFAULT,
                                               THREAD_STATE_NONE, saved->masks, &saved->count,
                                               saved->ports, saved->behaviors, saved->flavors),
                   KERN_SUCCESS);
    PP_CHECK_EQUAL(mach_port_deallocate(mach_task_self(), thread), KERN_SUCCESS);
}

static void restore_thread_ports(saved_ports_t *saved) {
    const mach_port_t thread = mach_thread_self();
    if (saved->count == 0U) {
        PP_CHECK_EQUAL(thread_set_exception_ports(thread, EXC_MASK_BAD_ACCESS, MACH_PORT_NULL,
                                                  EXCEPTION_DEFAULT, THREAD_STATE_NONE),
                       KERN_SUCCESS);
    }
    for (mach_msg_type_number_t index = 0U; index < saved->count; index++) {
        PP_CHECK_EQUAL(thread_set_exception_ports(thread, saved->masks[index], saved->ports[index],
                                                  saved->behaviors[index], saved->flavors[index]),
                       KERN_SUCCESS);
        if (MACH_PORT_VALID(saved->ports[index])) {
            PP_CHECK_EQUAL(mach_port_deallocate(mach_task_self(), saved->ports[index]),
                           KERN_SUCCESS);
        }
    }
    PP_CHECK_EQUAL(mach_port_deallocate(mach_task_self(), thread), KERN_SUCCESS);
}

// The kinds that the task's port cases change are the ones that nothing in the window raises on
// arm64: no emulation, arithmetic, breakpoint or software exception occurs there, so no fault can
// go to the port that nobody receives from. BAD_ACCESS is not one of them: a fault in the window
// would hang, so the task's bad-access port stays out of the cases.
static void swap_task_port(exception_mask_t kind, mach_port_t port, saved_ports_t *saved) {
    saved->count = EXC_TYPES_COUNT;
    PP_CHECK_EQUAL(task_swap_exception_ports(mach_task_self(), kind, port, EXCEPTION_DEFAULT,
                                             THREAD_STATE_NONE, saved->masks, &saved->count,
                                             saved->ports, saved->behaviors, saved->flavors),
                   KERN_SUCCESS);
}

static void restore_task_ports(exception_mask_t kind, saved_ports_t *saved) {
    if (saved->count == 0U) {
        PP_CHECK_EQUAL(task_set_exception_ports(mach_task_self(), kind, MACH_PORT_NULL,
                                                EXCEPTION_DEFAULT, THREAD_STATE_NONE),
                       KERN_SUCCESS);
    }
    for (mach_msg_type_number_t index = 0U; index < saved->count; index++) {
        PP_CHECK_EQUAL(task_set_exception_ports(mach_task_self(), saved->masks[index],
                                                saved->ports[index], saved->behaviors[index],
                                                saved->flavors[index]),
                       KERN_SUCCESS);
        if (MACH_PORT_VALID(saved->ports[index])) {
            PP_CHECK_EQUAL(mach_port_deallocate(mach_task_self(), saved->ports[index]),
                           KERN_SUCCESS);
        }
    }
}

// Another port for EXC_MASK_BAD_ACCESS of the thread that called pp_init fails the check, and the
// port that pp_init found, put back, passes it.
static void fails_when_the_thread_port_changes(void) {
    pp_start_host(NULL);
    check_passes();
    const mach_port_t port = make_port();
    saved_ports_t saved;
    swap_thread_port(port, &saved);
    check_fails_at(PP_TEST_OWNERSHIP_THREAD_PORT, "thread that called pp_init");
    restore_thread_ports(&saved);
    check_passes();
    free_port(port);
}

// The same for the task's ports, for each kind that CoreCLR takes and that cannot fault in the
// window: a kind dropped from the check's list passes it and fails here.
static void fails_when_a_task_port_changes(void) {
    static const exception_mask_t k_kinds[] = {
        EXC_MASK_EMULATION,
        EXC_MASK_ARITHMETIC,
        EXC_MASK_BREAKPOINT,
        EXC_MASK_SOFTWARE,
    };
    pp_start_host(NULL);
    check_passes();
    for (size_t index = 0U; index < sizeof k_kinds / sizeof k_kinds[0]; index++) {
        const mach_port_t port = make_port();
        saved_ports_t saved;
        swap_task_port(k_kinds[index], port, &saved);
        check_fails_at(PP_TEST_OWNERSHIP_TASK_PORTS, "task's exception ports");
        restore_task_ports(k_kinds[index], &saved);
        check_passes();
        free_port(port);
    }
}

// A port that exists when pp_init runs, as CoreCLR's does for the main thread, is the one that
// the check compares with: it passes while that port stays, the start-up facts show it, and a
// run of checks neither loses nor gains a send right on it.
static void thread_port_found_by_init_is_kept(void) {
    const mach_port_t port = make_port();
    saved_ports_t saved;
    swap_thread_port(port, &saved);
    pp_start_host(NULL);
    uint32_t facts = 0U;
    PP_CHECK_EQUAL(pp_test_signals_startup_facts(&facts), PP_OK);
    PP_CHECK((facts & PP_TEST_FACT_THREAD_BAD_ACCESS_PORT) != 0U);

    mach_port_urefs_t before = 0U;
    PP_CHECK_EQUAL(mach_port_get_refs(mach_task_self(), port, MACH_PORT_RIGHT_SEND, &before),
                   KERN_SUCCESS);
    for (int round = 0; round < 200; round++) {
        check_passes();
    }
    mach_port_urefs_t after = 0U;
    PP_CHECK_EQUAL(mach_port_get_refs(mach_task_self(), port, MACH_PORT_RIGHT_SEND, &after),
                   KERN_SUCCESS);
    PP_CHECK_EQUAL(after, before);

    // Taking the port away fails the check, and putting it back passes it again.
    saved_ports_t replaced;
    swap_thread_port(MACH_PORT_NULL, &replaced);
    check_fails_at(PP_TEST_OWNERSHIP_THREAD_PORT, "thread that called pp_init");
    restore_thread_ports(&replaced);
    check_passes();
    restore_thread_ports(&saved);
    free_port(port);
}

// A thread that ends leaves nothing to compare, so the check still passes when the thread that
// called pp_init is gone. The thread hands over a send right to its own port, which keeps the
// name valid until the kernel destroys the port and leaves a dead name.
static void *init_and_end(void *argument) {
    pp_start_host(NULL);
    *(mach_port_t *)argument = mach_thread_self();
    return NULL;
}

// The longest wait for the port of an ended thread to die, which leaves room for slow sanitizer
// runs.
#define PP_PORT_DEATH_LIMIT_MILLISECONDS 60000

static mach_port_type_t port_type(mach_port_t port) {
    mach_port_type_t type = 0U;
    PP_CHECK_EQUAL(mach_port_type(mach_task_self(), port, &type), KERN_SUCCESS);
    return type;
}

// pthread_join can return before the kernel has ended the thread, and the kernel destroys the
// thread's port only when it frees the thread (docs/design/signals.md section 8), so a check
// right after the join can meet any step of the thread's end, the port's death in the middle of
// a read among them. The check therefore runs again and again from the join until the port is a
// dead name, and once more on the dead name, and must pass each time. The loop gives each step
// a chance and cannot force one: it meets the port's death in the middle of a read only in a
// few runs out of a hundred, which port_death_during_a_read_counts_as_ended covers every time.
// Each round yields, so that the thread that frees the ended thread gets to run.
static void ended_init_thread_leaves_nothing_to_compare(void) {
    mach_port_t port = MACH_PORT_NULL;
    pp_run_on_thread(init_and_end, &port);
    PP_CHECK(MACH_PORT_VALID(port));
    struct timespec start;
    PP_CHECK_EQUAL(clock_gettime(CLOCK_MONOTONIC, &start), 0);
    uint32_t checks = 0U;
    mach_port_type_t type = port_type(port);
    while ((type & MACH_PORT_TYPE_DEAD_NAME) == 0U) {
        const int64_t elapsed = pp_elapsed_milliseconds(&start);
        if (elapsed >= PP_PORT_DEATH_LIMIT_MILLISECONDS) {
            (void)fprintf(stderr,
                          "The port of the ended thread was not dead after %lld ms and %u checks "
                          "(port type 0x%x).\n",
                          (long long)elapsed, (unsigned)checks, (unsigned)type);
            pp_check_failed(__FILE__, __LINE__, "the port of the ended thread dies in time");
        }
        check_passes();
        checks++;
        (void)sched_yield();
        type = port_type(port);
    }
    check_passes();
    (void)printf("%u checks passed between the join and the port's death.\n", (unsigned)checks);
    PP_CHECK_EQUAL(mach_port_deallocate(mach_task_self(), port), KERN_SUCCESS);
}

// The port's death in the middle of a read, the step that the loop above meets only now and
// then, counts as an ended thread every time. A port of the test's own whose server destroys
// each request unanswered stands in for the recorded thread's port, so that MIG's stub reports
// MIG_SERVER_DIED for each read of it, as for a request that finds its port dead
// (docs/design/signals.md section 8): the check passes, and the server counts one read for
// each check. Once the server has ended, the name is a dead name, the last step of a thread's
// end, and the check passes on it too. The recorded port, put back, passes as before.
static void port_death_during_a_read_counts_as_ended(void) {
    if (!pp_kernel_takes_calls_to_own_port(s_program)) {
        return;
    }
    pp_start_host(NULL);
    check_passes();
    pp_destroying_server_t server;
    const pthread_t thread = pp_start_destroying_server(&server);
    const uint32_t recorded = pp_signal_ports_swap_thread((uint32_t)server.port);
    // check_passes runs the check twice.
    check_passes();
    pp_check_destroyed(&server, "two ownership checks", 2U);
    pp_stop_destroying_server(&server, thread);
    check_passes();
    PP_CHECK_EQUAL(pp_signal_ports_swap_thread(recorded), (uint32_t)server.port);
    PP_CHECK_EQUAL(mach_port_deallocate(mach_task_self(), server.port), KERN_SUCCESS);
    check_passes();
}

static void count_event(const pp_event_t *event, void *user_data) {
    (void)event;
    (void)user_data;
}

static void count_line(const pp_log_line_t *line, void *user_data) {
    (void)line;
    (void)user_data;
}

// Child: the event callback runs on the thread that calls the delivery, which is not the host
// event thread, so the check ends the app with a record.
static void child_event_callback_off_thread(const char *folder) {
    pp_start_host(folder);
    PP_CHECK_EQUAL(pp_set_event_callback(count_event, NULL), PP_OK);
    const pp_event_t event = {
        .struct_size = (uint32_t)sizeof(pp_event_t),
        .kind = 1U,
        .code = 0,
        .handle = 0U,
        .address = 0U,
    };
    pp_event_thread_deliver_from_caller(&event, NULL);
    _exit(3);
}

static void child_log_callback_off_thread(const char *folder) {
    pp_start_host(folder);
    PP_CHECK_EQUAL(pp_set_log_callback(count_line, NULL), PP_OK);
    pp_log_entry_t entry;
    memset(&entry, 0, sizeof entry);
    entry.level = PP_LOG_INFO;
    PP_CHECK(snprintf(entry.text, sizeof entry.text, "off the event thread") > 0);
    pp_event_thread_deliver_from_caller(NULL, &entry);
    _exit(3);
}

// Checks that a child ended by SIGABRT and left the record of a callback off the event thread:
// the record of SIGABRT, written by the thread that called, which is the main thread of a test
// build.
static void check_callback_child(const char *child_case) {
    char folder[64];
    pp_make_folder(folder, sizeof folder);
    const int status = pp_run_child(s_program, child_case, folder);
    pp_check_ended_by(status, SIGABRT);
    pp_test_record_t record;
    pp_read_crash_record(folder, &record);
    PP_CHECK_EQUAL(record.signal, SIGABRT);
    PP_CHECK_EQUAL(record.thread_role, PP_THREAD_ROLE_MAIN);
    PP_CHECK_TEXT(record.message, "A managed callback ran off the host event thread.");
    pp_remove_record_folder(folder);
}

static void event_callback_off_the_event_thread_ends_the_app(void) {
    check_callback_child("event_callback_off_thread");
}

static void log_callback_off_the_event_thread_ends_the_app(void) {
    check_callback_child("log_callback_off_thread");
}

int main(int argc, char **argv) {
    s_program = argv[0];
    if (pp_mach_child_main(argc, argv)) {
        return EXIT_SUCCESS;
    }
    static const pp_test_case_t cases[] = {
        {"fails_before_init", fails_before_init},
        {"passes_after_init", passes_after_init},
        {"fails_when_a_fault_signal_is_replaced", fails_when_a_fault_signal_is_replaced},
        {"fails_when_sigusr1_is_replaced", fails_when_sigusr1_is_replaced},
        {"fails_when_sigusr1_gains_a_handler", fails_when_sigusr1_gains_a_handler},
        {"fails_when_only_the_flags_change", fails_when_only_the_flags_change},
        {"fails_when_sigterm_changes", fails_when_sigterm_changes},
        {"fails_when_sigpipe_changes", fails_when_sigpipe_changes},
        {"sigpipe_may_stay_default_on_mono", sigpipe_may_stay_default_on_mono},
        {"sigpipe_ignored_after_init_passes", sigpipe_ignored_after_init_passes},
        {"fails_when_sigpipe_loses_its_ignore", fails_when_sigpipe_loses_its_ignore},
        {"fails_when_sigpipe_gains_a_handler", fails_when_sigpipe_gains_a_handler},
        {
            "sigint_and_sigquit_are_compared_on_ios_only",
            sigint_and_sigquit_are_compared_on_ios_only,
        },
        {"facts_show_the_start", facts_show_the_start},
        {"fails_when_the_thread_port_changes", fails_when_the_thread_port_changes},
        {"fails_when_a_task_port_changes", fails_when_a_task_port_changes},
        {"thread_port_found_by_init_is_kept", thread_port_found_by_init_is_kept},
        {
            "ended_init_thread_leaves_nothing_to_compare",
            ended_init_thread_leaves_nothing_to_compare,
        },
        {
            "port_death_during_a_read_counts_as_ended",
            port_death_during_a_read_counts_as_ended,
        },
        {
            "event_callback_off_the_event_thread_ends_the_app",
            event_callback_off_the_event_thread_ends_the_app,
        },
        {
            "log_callback_off_the_event_thread_ends_the_app",
            log_callback_off_the_event_thread_ends_the_app,
        },
    };
    static const pp_child_case_t children[] = {
        {"event_callback_off_thread", child_event_callback_off_thread},
        {"log_callback_off_thread", child_log_callback_off_thread},
    };
    return pp_signal_test_main(argc, argv, cases, PP_CASE_COUNT(cases), children,
                               PP_CASE_COUNT(children));
}
