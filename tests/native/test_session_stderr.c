// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The session's end of the capture of descriptor 2 in test builds (session.c, stderr_capture.h):
// the session calls pp_stderr_capture_stop on every way out of it, so that descriptor 2 is the
// launch's again once the session is over. The program links the host as the framework compiles it
// for the device's test flavor, with PANEPORT_STDERR_CAPTURE, and runs the session against the fake
// of the Wine fork (fake_wine_fork.c). Each case runs in a forked child, which gives itself a
// temporary file as descriptor 2 before the session, because the capture replaces descriptor 2 and
// would swallow the runner's own messages; the child reports a failure through a pipe of its own.
// The cases cover the three ways out: the stop (pp_session_stop), the fork's threads ending by
// themselves, and a start that fails once the capture began.

#include <errno.h>
#include <limits.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <sys/wait.h>
#include <unistd.h>

#include "paneport/host.h"
#include "paneport/session.h"
#include "paneport/testing.h"
#include "pp_check.h"
#include "test_support.h"
#include "wine_session.h"

#ifndef FAKE_FORK_PATH
#error "CMake passes the path of the fake fork's module as FAKE_FORK_PATH."
#endif

// What the child knows: the descriptor of the temporary file that is its descriptor 2 before the
// session, and the descriptor through which it reports a failure.
typedef struct child_t {
    int original_fd;
    int report_fd;
} child_t;

// Ends the child with a report when the condition does not hold. A PP_CHECK in the child would
// print to descriptor 2, which is the capture's pipe by then.
static void child_check(const child_t *child, bool condition, const char *what) {
    if (!condition) {
        (void)write(child->report_fd, what, strlen(what));
        (void)write(child->report_fd, "\n", 1U);
        _exit(1);
    }
}

// Whether descriptor 2 is open on the temporary file, a regular file with its own flags, not on
// the capture's pipe.
static bool descriptor_2_is_original(const child_t *child) {
    struct stat now;
    struct stat original;
    if (fstat(STDERR_FILENO, &now) != 0 || fstat(child->original_fd, &original) != 0) {
        return false;
    }
    return S_ISREG(now.st_mode) != 0 && now.st_ino == original.st_ino &&
           now.st_dev == original.st_dev;
}

// Whether descriptor 2 is the capture's pipe.
static bool descriptor_2_is_captured(void) {
    struct stat now;
    if (fstat(STDERR_FILENO, &now) != 0) {
        return false;
    }
    return S_ISFIFO(now.st_mode) != 0;
}

// Waits up to a minute for descriptor 2 to be the original, as a session that ends by itself gives
// it back on a thread of its own.
static bool wait_for_original(const child_t *child) {
    for (int round = 0; round < 60000 && !descriptor_2_is_original(child); round++) {
        pp_sleep_milliseconds(1);
    }
    return descriptor_2_is_original(child);
}

// A folder for the prefix and a runtime folder whose library is the fake fork, or a file that is
// no library.
typedef struct fixture_t {
    char runtime[PATH_MAX];
    char prefix[PATH_MAX];
} fixture_t;

static void make_fixture(fixture_t *fixture, bool loadable) {
    pp_make_folder(fixture->runtime, sizeof fixture->runtime);
    pp_make_folder(fixture->prefix, sizeof fixture->prefix);
    static const char *const k_folders[] = {"lib", "lib/wine", "lib/wine/aarch64-unix"};
    for (size_t index = 0U; index < sizeof k_folders / sizeof k_folders[0]; index++) {
        char path[PATH_MAX];
        PP_CHECK(snprintf(path, sizeof path, "%s/%s", fixture->runtime, k_folders[index]) > 0);
        PP_CHECK_EQUAL(mkdir(path, 0755), 0);
    }
    char library[PATH_MAX];
    PP_CHECK(snprintf(library, sizeof library, "%s/%s", fixture->runtime,
                      PP_WINE_INSTALL_LIBRARY_PATH) > 0);
    if (loadable) {
        PP_CHECK_EQUAL(symlink(FAKE_FORK_PATH, library), 0);
    } else {
        FILE *file = fopen(library, "w");
        PP_CHECK(file != NULL);
        PP_CHECK(fputs("not a library\n", file) >= 0);
        PP_CHECK_EQUAL(fclose(file), 0);
    }
}

static void ignore_event(const pp_event_t *event, void *user_data) {
    (void)event;
    (void)user_data;
}

static void ignore_line(const pp_log_line_t *line, void *user_data) {
    (void)line;
    (void)user_data;
}

// Starts the host with callbacks that keep nothing, and the session in the fake fork's mode.
static pp_status_t start_session(const fixture_t *fixture, const char *environment) {
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_set_event_callback(ignore_event, NULL), PP_OK);
    PP_CHECK_EQUAL(pp_set_log_callback(ignore_line, NULL), PP_OK);
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    const pp_session_config_t config = {
        .struct_size = (uint32_t)sizeof(pp_session_config_t),
        .architecture = PP_ARCHITECTURE_X86_64,
        .prefix_folder = fixture->prefix,
        .runtime_folder = fixture->runtime,
        .environment = environment,
    };
    return pp_session_start(&config);
}

static pp_status_t launch(void) {
    const pp_process_config_t config = {
        .struct_size = (uint32_t)sizeof(pp_process_config_t),
        .capture_output = 1U,
        .program_folder = NULL,
        .program = "C:\\tests\\fake.exe",
        .arguments = "one\0two\0",
    };
    uint64_t process = 0U;
    return pp_process_launch(&config, &process);
}

// Forks a child that makes a temporary file its descriptor 2 and runs body; the parent shows what
// the child reported when it failed.
static void run_child(void (*body)(const child_t *child)) {
    int results[2];
    PP_CHECK_EQUAL(pipe(results), 0);
    const pid_t pid = fork();
    PP_CHECK(pid >= 0);
    if (pid == 0) {
        (void)close(results[0]);
        (void)alarm(120U);
        FILE *const file = tmpfile();
        PP_CHECK(file != NULL);
        const child_t child = {.original_fd = fileno(file), .report_fd = results[1]};
        PP_CHECK_EQUAL(dup2(child.original_fd, STDERR_FILENO), STDERR_FILENO);
        body(&child);
        _exit(0);
    }
    (void)close(results[1]);
    char report[1024];
    size_t used = 0U;
    for (;;) {
        const ssize_t count = read(results[0], report + used, sizeof report - 1U - used);
        if (count <= 0) {
            break;
        }
        used += (size_t)count;
    }
    report[used] = '\0';
    (void)close(results[0]);
    int status = 0;
    PP_CHECK_EQUAL(waitpid(pid, &status, 0), pid);
    if (used > 0U) {
        (void)fprintf(stderr, "The child reported: %s", report);
    }
    PP_CHECK(WIFEXITED(status));
    PP_CHECK_EQUAL(WEXITSTATUS(status), 0);
}

static void stop_body(const child_t *child) {
    fixture_t fixture;
    make_fixture(&fixture, true);
    child_check(child, start_session(&fixture, "FAKE_FORK_MODE=wait\0") == PP_OK,
                "the session did not start");
    child_check(child, descriptor_2_is_captured(), "descriptor 2 is not captured while it runs");
    child_check(child, launch() == PP_OK, "the launch failed");
    child_check(child, pp_session_stop() == PP_OK, "the stop failed");
    // pp_session_stop returns once the session is over, so the capture has ended with it, and
    // nothing but its own call after the fork's threads ended could have given descriptor 2 back.
    child_check(child, descriptor_2_is_original(child), "the stop left descriptor 2 captured");
    child_check(child, pp_shutdown() == PP_OK, "the shutdown failed");
    child_check(child, descriptor_2_is_original(child), "the shutdown changed descriptor 2");
}

// The stop gives descriptor 2 back, and it does so itself, not through the fork's threads, which
// the session's stop ends before it waits for the runtime's last reports.
static void the_stop_ends_the_capture(void) { run_child(stop_body); }

static void by_itself_body(const child_t *child) {
    fixture_t fixture;
    make_fixture(&fixture, true);
    child_check(child, start_session(&fixture, "FAKE_FORK_MODE=normal\0") == PP_OK,
                "the session did not start");
    child_check(child, launch() == PP_OK, "the launch failed");
    // The fake's process ends and its server with it: nothing calls the session's stop.
    child_check(child, wait_for_original(child),
                "the session ended by itself with descriptor 2 "
                "still captured");
    child_check(child, pp_shutdown() == PP_OK, "the shutdown failed");
    child_check(child, descriptor_2_is_original(child), "the shutdown changed descriptor 2");
}

// A session whose threads end by themselves gives descriptor 2 back without a stop.
static void a_session_that_ends_by_itself_ends_the_capture(void) { run_child(by_itself_body); }

static void failed_start_body(const child_t *child) {
    fixture_t fixture;
    make_fixture(&fixture, false);
    child_check(child, start_session(&fixture, NULL) == PP_E_IO,
                "the start did not fail as expected");
    child_check(child, descriptor_2_is_original(child),
                "the failed start left descriptor 2 captured");
    child_check(child, pp_shutdown() == PP_OK, "the shutdown failed");
}

// A start whose runtime cannot be loaded began the capture before it failed, and gives
// descriptor 2 back.
static void a_failed_start_ends_the_capture(void) { run_child(failed_start_body); }

int main(int argc, char **argv) {
    static const pp_test_case_t k_cases[] = {
        {"the_stop_ends_the_capture", the_stop_ends_the_capture},
        {
            "a_session_that_ends_by_itself_ends_the_capture",
            a_session_that_ends_by_itself_ends_the_capture,
        },
        {"a_failed_start_ends_the_capture", a_failed_start_ends_the_capture},
    };
    return pp_run_case(argc, argv, k_cases, PP_CASE_COUNT(k_cases));
}
