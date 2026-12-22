// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S2.2.4: the Mach thread control helpers on arm64. A suspended thread has one register
// changed and, once resumed, sees the new value; each call on a thread that has ended gives an
// error, from the thread's join until after its port has died, and so does each call whose
// request is destroyed unanswered, as a port's death destroys one; a thread cannot suspend
// itself (docs/design/signals.md sections 8 and 10).

#include <mach/mach.h>
#include <mach/mig_errors.h>
#include <pthread.h>
#include <sched.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>
#include <unistd.h>

#include "mach_test_support.h"
#include "paneport/host.h"
#include "pp_check.h"
#include "signals/thread_control.h"
#include "test_support.h"

#define NEW_VALUE UINT64_C(0x5EED1234ABCD)

// The threads that ended_thread_fails ends, one after another.
#define ENDING_ROUNDS 500U

// The helpers that send a request on a thread's port, in the order that the cases call them.
enum { CALL_SUSPEND, CALL_GET_STATE, CALL_SET_STATE, CALL_RESUME, CALL_COUNT };

// The documented singleton of this program (C-0010 section 3): the path that the program
// started with, which a case needs to start a child.
static const char *s_program;

typedef struct spin_test_t {
    _Atomic(uint32_t) spinning;
    uint64_t result;
} spin_test_t;

// Sets x9 to 0, tells the test that it spins, spins until x9 is no longer 0, and returns x9.
// Only another thread can end the loop, by writing the register.
static void *spin_on_register(void *argument) {
    spin_test_t *test = argument;
    uint64_t value = 0U;
    __asm__ volatile("mov x9, #0\n"
                     "mov w10, #1\n"
                     "stlr w10, [%1]\n"
                     "1:\n"
                     "cbz x9, 1b\n"
                     "mov %0, x9\n"
                     : "=r"(value)
                     : "r"(&test->spinning)
                     : "x9", "x10", "memory");
    test->result = value;
    return NULL;
}

static void register_change_seen_after_resume(void) {
    spin_test_t test;
    memset(&test, 0, sizeof test);
    const pthread_t thread = pp_start_thread(spin_on_register, &test);
    for (int round = 0; round < 60000 && atomic_load(&test.spinning) == 0U; round++) {
        pp_sleep_milliseconds(1);
    }
    PP_CHECK_EQUAL(atomic_load(&test.spinning), 1U);

    uint32_t port = 0U;
    PP_CHECK_EQUAL(pp_thread_control_open(thread, &port), PP_OK);
    PP_CHECK_EQUAL(pp_thread_control_suspend(port), PP_OK);
    pp_thread_state_t state;
    memset(&state, 0, sizeof state);
    PP_CHECK_EQUAL(pp_thread_control_get_state(port, &state), PP_OK);
    PP_CHECK_EQUAL(state.struct_size, sizeof(pp_thread_state_t));
    PP_CHECK_EQUAL(state.x[9], 0U);
    PP_CHECK(state.pc != 0U && state.sp != 0U);

    state.x[9] = NEW_VALUE;
    PP_CHECK_EQUAL(pp_thread_control_set_state(port, &state), PP_OK);
    pp_thread_state_t again;
    PP_CHECK_EQUAL(pp_thread_control_get_state(port, &again), PP_OK);
    PP_CHECK_EQUAL(again.x[9], NEW_VALUE);
    PP_CHECK_EQUAL(again.pc, state.pc);
    PP_CHECK_EQUAL(again.sp, state.sp);

    PP_CHECK_EQUAL(pp_thread_control_resume(port), PP_OK);
    pp_join_thread(thread);
    PP_CHECK_EQUAL(test.result, NEW_VALUE);
    PP_CHECK_EQUAL(pp_thread_control_close(port), PP_OK);
}

static void *wait_then_end(void *argument) {
    pp_wait_for_flag(argument);
    return NULL;
}

static const char *call_name(uint32_t call) {
    switch (call) {
    case CALL_SUSPEND:
        return "pp_thread_control_suspend";
    case CALL_GET_STATE:
        return "pp_thread_control_get_state";
    case CALL_SET_STATE:
        return "pp_thread_control_set_state";
    default:
        return "pp_thread_control_resume";
    }
}

// Makes one of the calls on a port. The state is empty: set_state sends its write only when
// the read before it succeeds, and the cases call it only where that read fails.
static pp_status_t make_call(uint32_t call, uint32_t port) {
    pp_thread_state_t state;
    memset(&state, 0, sizeof state);
    state.struct_size = (uint32_t)sizeof state;
    switch (call) {
    case CALL_SUSPEND:
        return pp_thread_control_suspend(port);
    case CALL_GET_STATE:
        return pp_thread_control_get_state(port, &state);
    case CALL_SET_STATE:
        return pp_thread_control_set_state(port, &state);
    default:
        return pp_thread_control_resume(port);
    }
}

// Checks that a call failed as an ended thread's; when it did not, prints the call and what it
// found.
static void check_ended(const char *call, pp_status_t status) {
    if (status == PP_OK) {
        (void)fprintf(stderr, "%s succeeded.\n", call);
    } else if (status != PP_E_INVALID_ARGUMENT) {
        (void)fprintf(stderr, "%s found %d: %s\n", call, (int)status, pp_last_error());
    }
    PP_CHECK_EQUAL(status, PP_E_INVALID_ARGUMENT);
}

// The Mach result of a call's failure, which its message gives in parentheses at the end.
static long long reported_result(const char *call) {
    const char *message = pp_last_error();
    const char *parenthesis = strrchr(message, '(');
    char *end = NULL;
    long long result = 0;
    if (parenthesis != NULL) {
        result = strtoll(parenthesis + 1, &end, 10);
    }
    if (end == NULL || end == parenthesis + 1 || *end != ')') {
        (void)fprintf(stderr, "%s gave no Mach result: %s\n", call, message);
        pp_check_failed(__FILE__, __LINE__, "the message ends with a Mach result");
    }
    return result;
}

// Checks that a call failed as an ended thread's with the expected Mach result; when it did
// not, prints the call and its message.
static void check_ended_by(const char *call, pp_status_t status, long long expected) {
    check_ended(call, status);
    const long long result = reported_result(call);
    if (result != expected) {
        (void)fprintf(stderr, "%s found %lld, not %lld: %s\n", call, result, expected,
                      pp_last_error());
    }
    PP_CHECK_EQUAL(result, expected);
}

// Whether the port behind the name has been destroyed, which leaves a dead name.
static bool port_died(uint32_t port) {
    mach_port_type_t type = 0U;
    PP_CHECK_EQUAL(mach_port_type(mach_task_self(), (mach_port_name_t)port, &type), KERN_SUCCESS);
    return (type & MACH_PORT_TYPE_DEAD_NAME) != 0U;
}

// What the calls of one helper on threads that were ending found, by the Mach result.
typedef struct ending_counts_t {
    uint32_t running;    // KERN_SUCCESS: the thread had not yet left libpthread
    uint32_t terminated; // KERN_TERMINATED
    uint32_t no_thread;  // KERN_INVALID_ARGUMENT: the port no longer leads to the thread
    uint32_t port_death; // MIG_SERVER_DIED: the port died while the request was on its way
    uint32_t dead_name;  // MACH_SEND_INVALID_DEST
    uint32_t other;
} ending_counts_t;

// Checks that a call on a thread that is ending failed as an ended thread's, and counts its
// Mach result under the call.
static void count_ended(ending_counts_t *counts, uint32_t call, pp_status_t status) {
    const char *name = call_name(call);
    check_ended(name, status);
    ending_counts_t *count = &counts[call];
    switch (reported_result(name)) {
    case KERN_TERMINATED:
        count->terminated++;
        break;
    case KERN_INVALID_ARGUMENT:
        count->no_thread++;
        break;
    case MIG_SERVER_DIED:
        count->port_death++;
        break;
    case MACH_SEND_INVALID_DEST:
        count->dead_name++;
        break;
    default:
        count->other++;
        break;
    }
}

// Calls on the port of a thread that is ending until the port dies, a suspend first each
// time. pthread_join can return before libpthread hands the thread to the kernel to end, so a
// suspend may still find the thread running, which is then resumed at once. A suspend that
// fails as an ended thread's means that the thread never runs again, so get_state, set_state
// and resume follow it, in an order that turns with each round: each of the four calls can
// meet each step of the kernel's teardown, and set_state never meets a running thread. Every
// call that fails must fail as an ended thread's.
static void call_until_port_dies(uint32_t port, uint32_t round, ending_counts_t *counts) {
    struct timespec start;
    PP_CHECK_EQUAL(clock_gettime(CLOCK_MONOTONIC, &start), 0);
    while (!port_died(port)) {
        PP_CHECK(pp_elapsed_milliseconds(&start) < 60000);
        const pp_status_t suspended = pp_thread_control_suspend(port);
        if (suspended == PP_OK) {
            counts[CALL_SUSPEND].running++;
            const pp_status_t resumed = pp_thread_control_resume(port);
            if (resumed == PP_OK) {
                counts[CALL_RESUME].running++;
            } else {
                count_ended(counts, CALL_RESUME, resumed);
            }
            (void)sched_yield();
        } else {
            count_ended(counts, CALL_SUSPEND, suspended);
            for (uint32_t index = 0U; index < 3U; index++) {
                const uint32_t call = (uint32_t)CALL_GET_STATE + ((round + index) % 3U);
                count_ended(counts, call, make_call(call, port));
            }
        }
    }
}

// The port of a thread that has ended stays a valid name, and every call on it fails: from the
// thread's join, through the kernel's teardown of the thread, to the port's death and after
// it, when the name is a dead name. The rounds give each call many chances to meet each step
// of the teardown, the port's death in the middle of a request among them, as one CI run did
// (docs/design/signals.md section 8).
static void ended_thread_fails(void) {
    ending_counts_t counts[CALL_COUNT];
    memset(counts, 0, sizeof counts);
    for (uint32_t round = 0U; round < ENDING_ROUNDS; round++) {
        _Atomic(bool) end = false;
        const pthread_t thread = pp_start_thread(wait_then_end, &end);
        uint32_t port = 0U;
        PP_CHECK_EQUAL(pp_thread_control_open(thread, &port), PP_OK);
        atomic_store(&end, true);
        pp_join_thread(thread);
        call_until_port_dies(port, round, counts);
        for (uint32_t call = 0U; call < CALL_COUNT; call++) {
            check_ended_by(call_name(call), make_call(call, port), MACH_SEND_INVALID_DEST);
        }
        PP_CHECK_EQUAL(pp_thread_control_close(port), PP_OK);
    }
    (void)printf("%u rounds; what the calls found before the port died:\n", ENDING_ROUNDS);
    for (uint32_t call = 0U; call < CALL_COUNT; call++) {
        const ending_counts_t *count = &counts[call];
        (void)printf("%s: running %u, terminated %u, without its thread %u, at the port's "
                     "death %u, on a dead name %u, other %u\n",
                     call_name(call), count->running, count->terminated, count->no_thread,
                     count->port_death, count->dead_name, count->other);
    }
}

// Each call that sends a request reports a request destroyed unanswered as an ended thread,
// and sends exactly one: set_state sends only its read, which fails.
static void destroyed_request_fails_as_ended(void) {
    if (!pp_kernel_takes_calls_to_own_port(s_program)) {
        return;
    }
    pp_destroying_server_t server;
    const pthread_t thread = pp_start_destroying_server(&server);
    const uint32_t port = (uint32_t)server.port;
    for (uint32_t call = 0U; call < CALL_COUNT; call++) {
        check_ended_by(call_name(call), make_call(call, port), MIG_SERVER_DIED);
        pp_check_destroyed(&server, call_name(call), call + 1U);
    }
    pp_stop_destroying_server(&server, thread);
    PP_CHECK_EQUAL(mach_port_deallocate(mach_task_self(), server.port), KERN_SUCCESS);
}

static void suspending_itself_refused(void) {
    uint32_t port = 0U;
    PP_CHECK_EQUAL(pp_thread_control_open(pthread_self(), &port), PP_OK);
    PP_CHECK_EQUAL(pp_thread_control_suspend(port), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_thread_control_get_state(port, NULL), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_thread_control_set_state(port, NULL), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_thread_control_open(pthread_self(), NULL), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_thread_control_close(port), PP_OK);
}

int main(int argc, char **argv) {
    s_program = argv[0];
    if (pp_mach_child_main(argc, argv)) {
        return EXIT_SUCCESS;
    }
    static const pp_test_case_t cases[] = {
        {"register_change_seen_after_resume", register_change_seen_after_resume},
        {"ended_thread_fails", ended_thread_fails},
        {"destroyed_request_fails_as_ended", destroyed_request_fails_as_ended},
        {"suspending_itself_refused", suspending_itself_refused},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
