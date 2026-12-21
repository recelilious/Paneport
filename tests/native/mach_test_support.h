// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Helpers of the native tests that send a thread's Mach requests to a port of their own: a
// server that destroys each request unanswered, which makes MIG's stub report MIG_SERVER_DIED
// as the death of a thread's port during a request does (docs/design/signals.md section 8),
// and the decision whether the kernel takes such calls on this machine at all (section 10). A
// program that uses them runs the child of that decision as "<program> child calls_own_port",
// which pp_mach_child_main handles before anything else.

#ifndef PANEPORT_TESTS_MACH_TEST_SUPPORT_H
#define PANEPORT_TESTS_MACH_TEST_SUPPORT_H

#include <crt_externs.h>
#include <errno.h>
#include <mach/mach.h>
#include <pthread.h>
#include <signal.h>
#include <spawn.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/types.h>
#include <sys/wait.h>
#include <unistd.h>

#include "pp_check.h"
#include "test_support.h"

// The message ID of the request that stops a destroying server. MIG's requests of thread_act
// have the IDs 3600 and up.
#define PP_STOP_REQUEST_ID 0x53544F50

// The setting with which CI says that its machine has System Integrity Protection disabled.
#define PP_SIP_DISABLED_SETTING "PANEPORT_EXPECT_SIP_DISABLED=1"

// A port of the test's own stands in for a thread's port that dies while a request is on its
// way. Its server destroys each request it receives, unanswered, and the request's reply right
// goes with it, so the kernel sends the caller's reply port a send-once notification, as it
// does when a request finds its port dead; MIG's stub then reports MIG_SERVER_DIED. The server
// counts the requests, and ends at the stop request.
typedef struct pp_destroying_server_t {
    mach_port_t port;
    _Atomic(uint32_t) destroyed;
} pp_destroying_server_t;

typedef struct pp_received_request_t {
    mach_msg_header_t header;
    uint8_t rest[1024];
} pp_received_request_t;

static inline void *pp_destroy_requests(void *argument) {
    pp_destroying_server_t *server = argument;
    // A receive gives up after a minute, so that a call that never returns, or a stop request
    // that never comes, fails the test instead of leaving it to CTest's timeout.
    const mach_msg_option_t options =
        (mach_msg_option_t)((unsigned)MACH_RCV_MSG | (unsigned)MACH_RCV_TIMEOUT);
    for (;;) {
        pp_received_request_t request;
        memset(&request, 0, sizeof request);
        PP_CHECK_EQUAL(mach_msg(&request.header, options, 0U, (mach_msg_size_t)sizeof request,
                                server->port, 60000U, MACH_PORT_NULL),
                       MACH_MSG_SUCCESS);
        if (request.header.msgh_id == PP_STOP_REQUEST_ID) {
            return NULL;
        }
        // Counted first: destroying the request answers the call, so a call that has returned
        // has been counted.
        (void)atomic_fetch_add(&server->destroyed, 1U);
        mach_msg_destroy(&request.header);
    }
}

// Starts a destroying server on a new port, of which the test holds the receive right and one
// send right.
static inline pthread_t pp_start_destroying_server(pp_destroying_server_t *server) {
    const mach_port_t task = mach_task_self();
    memset(server, 0, sizeof *server);
    PP_CHECK_EQUAL(mach_port_allocate(task, MACH_PORT_RIGHT_RECEIVE, &server->port), KERN_SUCCESS);
    PP_CHECK_EQUAL(
        mach_port_insert_right(task, server->port, server->port, MACH_MSG_TYPE_MAKE_SEND),
        KERN_SUCCESS);
    return pp_start_thread(pp_destroy_requests, server);
}

// Sends the server its stop request, a plain message, waits for it to end and destroys the
// receive right, which leaves the send right as a dead name. The caller gives the dead name
// back with mach_port_deallocate.
static inline void pp_stop_destroying_server(pp_destroying_server_t *server, pthread_t thread) {
    mach_msg_header_t stop;
    memset(&stop, 0, sizeof stop);
    stop.msgh_bits = (mach_msg_bits_t)MACH_MSG_TYPE_COPY_SEND;
    stop.msgh_size = (mach_msg_size_t)sizeof stop;
    stop.msgh_remote_port = server->port;
    stop.msgh_id = PP_STOP_REQUEST_ID;
    PP_CHECK_EQUAL(mach_msg(&stop, MACH_SEND_MSG, (mach_msg_size_t)sizeof stop, 0U, MACH_PORT_NULL,
                            MACH_MSG_TIMEOUT_NONE, MACH_PORT_NULL),
                   MACH_MSG_SUCCESS);
    pp_join_thread(thread);
    PP_CHECK_EQUAL(mach_port_mod_refs(mach_task_self(), server->port, MACH_PORT_RIGHT_RECEIVE, -1),
                   KERN_SUCCESS);
}

// Checks that the server has destroyed the expected number of requests so far, one for each
// call made.
static inline void pp_check_destroyed(const pp_destroying_server_t *server, const char *call,
                                      uint32_t expected) {
    const uint32_t destroyed = atomic_load(&server->destroyed);
    if (destroyed != expected) {
        (void)fprintf(stderr, "After %s, %u requests had been destroyed, not %u.\n", call,
                      destroyed, expected);
    }
    PP_CHECK_EQUAL(destroyed, expected);
}

// Runs "<program> child <case>" and returns its wait status, with what it printed in output,
// cut to its size. The child's output stays out of the case's own, whose first line may have
// to be a skip.
static inline int pp_run_child_capturing(const char *program, const char *child_case, char *output,
                                         size_t size) {
    int pipe_ends[2] = {-1, -1};
    PP_CHECK_EQUAL(pipe(pipe_ends), 0);
    posix_spawn_file_actions_t actions;
    PP_CHECK_EQUAL(posix_spawn_file_actions_init(&actions), 0);
    PP_CHECK_EQUAL(posix_spawn_file_actions_adddup2(&actions, pipe_ends[1], STDOUT_FILENO), 0);
    PP_CHECK_EQUAL(posix_spawn_file_actions_adddup2(&actions, pipe_ends[1], STDERR_FILENO), 0);
    PP_CHECK_EQUAL(posix_spawn_file_actions_addclose(&actions, pipe_ends[0]), 0);
    PP_CHECK_EQUAL(posix_spawn_file_actions_addclose(&actions, pipe_ends[1]), 0);
    char *arguments[] = {(char *)program, (char *)"child", (char *)child_case, NULL};
    pid_t child = 0;
    // Apple declares environ for programs only through _NSGetEnviron.
    PP_CHECK_EQUAL(posix_spawn(&child, program, &actions, NULL, arguments, *_NSGetEnviron()), 0);
    PP_CHECK_EQUAL(posix_spawn_file_actions_destroy(&actions), 0);
    PP_CHECK_EQUAL(close(pipe_ends[1]), 0);
    size_t used = 0U;
    for (;;) {
        char chunk[512];
        const ssize_t got = read(pipe_ends[0], chunk, sizeof chunk);
        if (got == 0) {
            break;
        }
        if (got < 0) {
            PP_CHECK_EQUAL(errno, EINTR);
        } else {
            const size_t room = size - 1U - used;
            const size_t kept = (size_t)got < room ? (size_t)got : room;
            memcpy(output + used, chunk, kept);
            used += kept;
        }
    }
    output[used] = '\0';
    PP_CHECK_EQUAL(close(pipe_ends[0]), 0);
    int status = 0;
    PP_CHECK_EQUAL(waitpid(child, &status, 0), child);
    return status;
}

// The child of pp_kernel_takes_calls_to_own_port: one call of thread_suspend itself, not of a
// helper of the host, on a port of the child's own whose server destroys the request.
// thread_suspend and thread_get_exception_ports both belong to MIG's thread_act subsystem,
// whose stubs send their requests the same way.
static inline void pp_child_calls_own_port(void) {
    pp_destroying_server_t server;
    const pthread_t thread = pp_start_destroying_server(&server);
    const kern_return_t result = thread_suspend((thread_act_t)server.port);
    pp_stop_destroying_server(&server, thread);
    PP_CHECK_EQUAL(mach_port_deallocate(mach_task_self(), server.port), KERN_SUCCESS);
    const uint32_t destroyed = atomic_load(&server.destroyed);
    if (destroyed != 1U) {
        (void)fprintf(stderr, "thread_suspend returned %d, and %u requests were destroyed.\n",
                      (int)result, destroyed);
    }
    PP_CHECK_EQUAL(destroyed, 1U);
}

// Runs the child of pp_kernel_takes_calls_to_own_port when argv asks for it, and returns whether
// it did; main then returns EXIT_SUCCESS.
static inline bool pp_mach_child_main(int argc, char **argv) {
    if (argc == 3 && strcmp(argv[1], "child") == 0 && strcmp(argv[2], "calls_own_port") == 0) {
        pp_child_calls_own_port();
        return true;
    }
    return false;
}

// Whether the environment says that the machine has System Integrity Protection disabled. The
// test reads the environment itself before it starts a thread, because POSIX does not require
// getenv to be thread-safe, and clang-tidy's concurrency-mt-unsafe refuses it.
static inline bool pp_sip_said_disabled(void) {
    for (char **entry = *_NSGetEnviron(); *entry != NULL; entry++) {
        if (strcmp(*entry, PP_SIP_DISABLED_SETTING) == 0) {
            return true;
        }
    }
    return false;
}

// Whether the kernel takes a thread's calls to a port of the test's own. MIG's stubs of these
// calls send their requests as kernel-object calls (MACH64_SEND_KOBJECT_CALL), and XNU lets one
// reach a port that is not a kernel object only while System Integrity Protection is disabled;
// elsewhere, and always on iOS, a fatal guard exception ends the caller by SIGKILL
// (docs/design/signals.md section 10). A child of program makes one such call first. Where the
// kernel ends it, the case is skipped, with the reason as the first line of its output, unless
// PANEPORT_EXPECT_SIP_DISABLED is 1, as the native job of CI sets it because its images have
// SIP disabled: the case then fails, so that an image with SIP enabled is noticed. Call it
// before the case starts the host or a thread.
static inline bool pp_kernel_takes_calls_to_own_port(const char *program) {
    const bool sip_disabled = pp_sip_said_disabled();
    char output[4096];
    const int status = pp_run_child_capturing(program, "calls_own_port", output, sizeof output);
    if (WIFEXITED(status) && WEXITSTATUS(status) == EXIT_SUCCESS) {
        return true;
    }
    if (!WIFSIGNALED(status) || WTERMSIG(status) != SIGKILL) {
        (void)fprintf(stderr, "The child ended with the wait status %d, after this output:\n%s",
                      status, output);
        pp_check_failed(__FILE__, __LINE__, "the child ended by SIGKILL");
    }
    if (sip_disabled) {
        (void)fprintf(stderr, "The kernel ended the child at its call, as it does with SIP "
                              "enabled, but the environment sets " PP_SIP_DISABLED_SETTING ".\n");
        pp_check_failed(__FILE__, __LINE__, "a kernel that takes the call with SIP disabled");
    }
    (void)puts("Skipped: the kernel takes calls to a port of the test's own only with System "
               "Integrity Protection disabled.");
    return false;
}

#endif // PANEPORT_TESTS_MACH_TEST_SUPPORT_H
