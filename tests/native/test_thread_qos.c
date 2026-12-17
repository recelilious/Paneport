// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S6.6.4: the classes of service of the host's thread roles (src/native/host/thread_qos.c). The
// session test checks that the host applies them to the threads that the fork starts and marks.

#include <pthread.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "paneport/host.h"
#include "paneport/testing.h"
#include "platform.h"
#include "pp_check.h"
#include "test_support.h"
#include "thread_qos.h"

enum { MAX_LINES = 8, LINE_SIZE = 160, APPLY_THREADS = 6, APPLY_ROUNDS = 25 };

#define WINESERVER_LINE "The thread class of the wineserver is user-interactive."
#define GUEST_LINE "The thread class of the guest threads is user-initiated."
#define MARKER_LINE "the last line of thread_qos"

// Every role has a name and a class that a thread can ask for, the wineserver and the guest
// threads have the classes that the stage decided on, and the wineserver, which answers the guest
// threads' calls, never ranks below them.
static void table_gives_each_role_its_class(void) {
    PP_CHECK_EQUAL(pp_thread_qos_class_of(PP_QOS_ROLE_WINESERVER), PP_QOS_USER_INTERACTIVE);
    PP_CHECK_EQUAL(pp_thread_qos_class_of(PP_QOS_ROLE_GUEST), PP_QOS_USER_INITIATED);
    for (int role = 0; role < PP_QOS_ROLE_COUNT; role++) {
        const pp_qos_role_t known = (pp_qos_role_t)role;
        PP_CHECK(pp_thread_qos_role_name(known)[0] != '\0');
        PP_CHECK(pp_thread_qos_class_of(known) != PP_QOS_UNSPECIFIED);
        PP_CHECK(strcmp(pp_thread_qos_class_name(pp_thread_qos_class_of(known)), "unknown") != 0);
    }
    PP_CHECK(pp_thread_qos_class_of(PP_QOS_ROLE_WINESERVER) >=
             pp_thread_qos_class_of(PP_QOS_ROLE_GUEST));
    PP_CHECK_TEXT(pp_thread_qos_role_name(PP_QOS_ROLE_WINESERVER), "the wineserver");
    PP_CHECK_TEXT(pp_thread_qos_role_name(PP_QOS_ROLE_GUEST), "the guest threads");
    PP_CHECK_TEXT(pp_thread_qos_class_name(PP_QOS_USER_INTERACTIVE), "user-interactive");
    PP_CHECK_TEXT(pp_thread_qos_class_name(PP_QOS_USER_INITIATED), "user-initiated");
    // A value that is no role gets no class, and no name that a line could mistake for a role's.
    PP_CHECK_EQUAL(pp_thread_qos_class_of(PP_QOS_ROLE_COUNT), PP_QOS_UNSPECIFIED);
    PP_CHECK_TEXT(pp_thread_qos_role_name(PP_QOS_ROLE_COUNT), "an unknown role");
}

// What apply_in_a_thread reports: the class of its thread before and after the call, and the
// call's answer.
typedef struct apply_probe_t {
    pp_qos_role_t role;
    bool applied;
    pp_qos_class_t before;
    pp_qos_class_t after;
} apply_probe_t;

static void *apply_in_a_thread(void *argument) {
    apply_probe_t *probe = argument;
    // The thread starts from a class that no role has, so that a class which it only inherited
    // from the test's thread does not pass for the role's.
    PP_CHECK(pp_platform_set_thread_qos(PP_QOS_BACKGROUND));
    probe->before = pp_platform_thread_qos();
    probe->applied = pp_thread_qos_apply(probe->role);
    probe->after = pp_platform_thread_qos();
    return NULL;
}

// A thread that applies a role has the role's class afterwards, as the system reports it, and the
// thread that started it keeps its own.
static void apply_gives_the_calling_thread_its_class(void) {
    const pp_qos_class_t own_class = pp_platform_thread_qos();
    for (int role = 0; role < PP_QOS_ROLE_COUNT; role++) {
        apply_probe_t probe = {.role = (pp_qos_role_t)role};
        pp_join_thread(pp_start_thread(apply_in_a_thread, &probe));
        PP_CHECK_EQUAL(probe.before, PP_QOS_BACKGROUND);
        PP_CHECK(probe.applied);
        PP_CHECK_EQUAL(probe.after, pp_thread_qos_class_of(probe.role));
    }
    PP_CHECK_EQUAL(pp_platform_thread_qos(), own_class);
    // A value that is no role changes nothing and says so.
    PP_CHECK(!pp_thread_qos_apply(PP_QOS_ROLE_COUNT));
    PP_CHECK_EQUAL(pp_platform_thread_qos(), own_class);
}

// The lines about thread classes that the log callback kept. The event thread writes the texts,
// and marker says that every line logged before the marker line has arrived.
typedef struct class_lines_t {
    char texts[MAX_LINES][LINE_SIZE];
    int32_t levels[MAX_LINES];
    _Atomic(uint64_t) count;
    _Atomic(uint64_t) marker;
} class_lines_t;

static void keep_class_line(const pp_log_line_t *line, void *user_data) {
    class_lines_t *kept = user_data;
    if (strcmp(line->text, MARKER_LINE) == 0) {
        atomic_store(&kept->marker, 1U);
        return;
    }
    // The host's other lines, such as its start, are not the test's.
    if (strncmp(line->text, "The thread class of ", 20U) != 0 &&
        strncmp(line->text, "The system refused the thread class", 35U) != 0) {
        return;
    }
    const uint64_t index = atomic_load(&kept->count);
    if (index < (uint64_t)MAX_LINES) {
        (void)snprintf(kept->texts[index], LINE_SIZE, "%s", line->text);
        kept->levels[index] = line->level;
    }
    atomic_store(&kept->count, index + 1U);
}

// Gives the thread the class of a role many times, as a game does when it starts its threads:
// half of the threads take the wineserver's role and half the guest's.
static void *apply_many_times(void *argument) {
    const pp_thread_argument_t *thread = argument;
    const pp_qos_role_t role = (pp_qos_role_t)(thread->number % (uint32_t)PP_QOS_ROLE_COUNT);
    for (int round = 0; round < APPLY_ROUNDS; round++) {
        PP_CHECK(pp_thread_qos_apply(role));
    }
    return NULL;
}

// Whatever the number of threads and calls, the host logs one line for each role, at the level
// PP_LOG_INFO, that says the class that the role got.
static void apply_logs_each_role_once(void) {
    class_lines_t kept;
    memset(&kept, 0, sizeof kept);
    atomic_init(&kept.count, 0U);
    atomic_init(&kept.marker, 0U);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_set_log_callback(keep_class_line, &kept), PP_OK);
    pthread_t threads[APPLY_THREADS];
    pp_thread_argument_t arguments[APPLY_THREADS];
    pp_start_threads(threads, arguments, (size_t)APPLY_THREADS, apply_many_times, NULL);
    pp_join_threads(threads, (size_t)APPLY_THREADS);
    // The queue keeps the order in which the lines were logged, so the marker arrives last.
    PP_CHECK_EQUAL(pp_test_log(PP_LOG_INFO, MARKER_LINE), PP_OK);
    pp_wait_for_count(&kept.marker, 1U);
    PP_CHECK_EQUAL(atomic_load(&kept.count), (uint64_t)PP_QOS_ROLE_COUNT);
    bool server_line = false;
    bool guest_line = false;
    for (uint64_t index = 0U; index < (uint64_t)PP_QOS_ROLE_COUNT; index++) {
        PP_CHECK_EQUAL(kept.levels[index], PP_LOG_INFO);
        if (strcmp(kept.texts[index], WINESERVER_LINE) == 0) {
            server_line = true;
        }
        if (strcmp(kept.texts[index], GUEST_LINE) == 0) {
            guest_line = true;
        }
    }
    PP_CHECK(server_line);
    PP_CHECK(guest_line);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A line that the log refuses is given back, and the next thread of the role says it, so a line
// that was dropped does not leave the role without one. Here the log refuses the line of the
// first thread because the host has not started; the second thread says it, and the third finds
// it said.
static void apply_says_again_a_line_that_the_log_refused(void) {
    apply_probe_t unlogged = {.role = PP_QOS_ROLE_GUEST};
    pp_join_thread(pp_start_thread(apply_in_a_thread, &unlogged));
    PP_CHECK(unlogged.applied);
    PP_CHECK_EQUAL(unlogged.after, pp_thread_qos_class_of(PP_QOS_ROLE_GUEST));

    class_lines_t kept;
    memset(&kept, 0, sizeof kept);
    atomic_init(&kept.count, 0U);
    atomic_init(&kept.marker, 0U);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_set_log_callback(keep_class_line, &kept), PP_OK);
    for (int thread = 0; thread < 2; thread++) {
        apply_probe_t probe = {.role = PP_QOS_ROLE_GUEST};
        pp_join_thread(pp_start_thread(apply_in_a_thread, &probe));
        PP_CHECK(probe.applied);
    }
    PP_CHECK_EQUAL(pp_test_log(PP_LOG_INFO, MARKER_LINE), PP_OK);
    pp_wait_for_count(&kept.marker, 1U);
    PP_CHECK_EQUAL(atomic_load(&kept.count), (uint64_t)1U);
    PP_CHECK_TEXT(kept.texts[0], GUEST_LINE);
    PP_CHECK_EQUAL(kept.levels[0], PP_LOG_INFO);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"table_gives_each_role_its_class", table_gives_each_role_its_class},
        {"apply_gives_the_calling_thread_its_class", apply_gives_the_calling_thread_its_class},
        {"apply_logs_each_role_once", apply_logs_each_role_once},
        {"apply_says_again_a_line_that_the_log_refused",
         apply_says_again_a_line_that_the_log_refused},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
