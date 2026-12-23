// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S4.3.8: the session and process groups of paneport/session.h, run against the fake of the
// Wine fork's Unix library in fake_wine_fork.c, which the host loads from a runtime folder as
// it loads the fork. The fake receives the bridge, the events arrive on the host event thread in
// their order, a program's output arrives line by line before its exit event however it is
// chunked, and the session's rules hold: the JIT state, one session per launch, the check of the
// signal dispatcher, one launched program per session, termination and the stop. A process that the
// host did not launch changes nothing (S8.1.2).

#include <dlfcn.h>
#include <errno.h>
#include <fcntl.h>
#include <limits.h>
#include <pthread.h>
#include <pthread/qos.h>
#include <signal.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <sys/stat.h>
#include <time.h>
#include <unistd.h>

#include "event_thread.h"
#include "fake_wine_fork.h"
#include "guest_output.h"
#include "jit/jit_machine.h"
#include "jit/jit_provider.h"
#include "paneport/frames.h"
#include "paneport/host.h"
#include "paneport/jit.h"
#include "paneport/memory.h"
#include "paneport/session.h"
#include "paneport/testing.h"
#include "paneport/wine_bridge.h"
#include "pp_check.h"
#include "test_support.h"
#include "wine_session.h"

#ifndef FAKE_FORK_PATH
#error "CMake passes the path of the fake fork's module as FAKE_FORK_PATH."
#endif

enum {
    MAX_EVENTS = 16,
    MAX_LINES = 64,
    LINE_SIZE = 512,
    MAX_CLASS_LINES = 8,
    MAX_OTHER_LINES = 8,
};

// How the host's lines about the classes of service of its threads start (thread_qos.c), and the
// two lines that a session with a process makes.
#define CLASS_LINE_PREFIX "The thread class of "
#define WINESERVER_CLASS_LINE "The thread class of the wineserver is user-interactive."
#define GUEST_CLASS_LINE "The thread class of the guest threads is user-initiated."

// How the host's lines about a process that it did not launch start (session.c).
#define OTHER_PROCESS_PREFIX "A Windows process that the host did not launch "

// The kind of the marker event with which settle() waits for the events posted before it.
#define MARKER_EVENT 99U

// What the callbacks saw. lines_before[i] counts the runtime and guest lines that had arrived
// when event i arrived; the marker events are only counted. The lines of the mode flood are
// counted by source, and slow_lines makes the log callback take 20 us a line. sigsegv_errors
// counts the host's error lines that name SIGSEGV.
static struct {
    pthread_mutex_t mutex;
    pthread_cond_t changed;
    pp_event_t events[MAX_EVENTS];
    uint32_t lines_before[MAX_EVENTS];
    uint32_t event_count;
    uint32_t markers;
    bool event_off_thread;
    char lines[MAX_LINES][LINE_SIZE];
    uint32_t sources[MAX_LINES];
    uint64_t processes[MAX_LINES];
    uint32_t line_count;
    bool line_off_thread;
    bool slow_lines;
    uint32_t flood_output;
    uint32_t flood_runtime;
    uint32_t flood_output_at_exit;
    uint32_t sigsegv_errors;
    // The host's lines about the classes of service of its threads (S6.6.4), whole, in the order
    // they arrived.
    char class_lines[MAX_CLASS_LINES][LINE_SIZE];
    uint32_t class_line_count;
    // The host's lines about processes that it did not launch, whole, in the order they arrived.
    char other_lines[MAX_OTHER_LINES][LINE_SIZE];
    uint32_t other_line_count;
} s_seen = {
    .mutex = PTHREAD_MUTEX_INITIALIZER,
    .changed = PTHREAD_COND_INITIALIZER,
};

static void record_event(const pp_event_t *event, void *user_data) {
    (void)user_data;
    (void)pthread_mutex_lock(&s_seen.mutex);
    if (!pp_event_thread_is_current()) {
        s_seen.event_off_thread = true;
    }
    if (event->kind == MARKER_EVENT) {
        s_seen.markers++;
    } else if (s_seen.event_count < (uint32_t)MAX_EVENTS) {
        s_seen.events[s_seen.event_count] = *event;
        s_seen.lines_before[s_seen.event_count] = s_seen.line_count;
        s_seen.event_count++;
    }
    if (event->kind == PP_EVENT_PROCESS_EXITED) {
        s_seen.flood_output_at_exit = s_seen.flood_output;
    }
    (void)pthread_cond_broadcast(&s_seen.changed);
    (void)pthread_mutex_unlock(&s_seen.mutex);
}

// Keeps the lines of the runtime and of the program; the host's own lines vary.
static void record_line(const pp_log_line_t *line, void *user_data) {
    (void)user_data;
    (void)pthread_mutex_lock(&s_seen.mutex);
    if (!pp_event_thread_is_current()) {
        s_seen.line_off_thread = true;
    }
    if (line->source == PP_LOG_SOURCE_HOST && line->level == PP_LOG_ERROR &&
        strstr(line->text, "SIGSEGV") != NULL) {
        s_seen.sigsegv_errors++;
    }
    if (line->source == PP_LOG_SOURCE_HOST &&
        strncmp(line->text, CLASS_LINE_PREFIX, sizeof CLASS_LINE_PREFIX - 1U) == 0 &&
        s_seen.class_line_count < (uint32_t)MAX_CLASS_LINES) {
        (void)snprintf(s_seen.class_lines[s_seen.class_line_count], LINE_SIZE, "%s", line->text);
        s_seen.class_line_count++;
    }
    if (line->source == PP_LOG_SOURCE_HOST &&
        strncmp(line->text, OTHER_PROCESS_PREFIX, sizeof OTHER_PROCESS_PREFIX - 1U) == 0 &&
        s_seen.other_line_count < (uint32_t)MAX_OTHER_LINES) {
        (void)snprintf(s_seen.other_lines[s_seen.other_line_count], LINE_SIZE, "%s", line->text);
        s_seen.other_line_count++;
    }
    if (strcmp(line->text, FAKE_FORK_FLOOD_TEXT) == 0) {
        if (line->source == PP_LOG_SOURCE_GUEST_OUTPUT) {
            s_seen.flood_output++;
        } else if (line->source == PP_LOG_SOURCE_RUNTIME) {
            s_seen.flood_runtime++;
        }
    } else if (line->source != PP_LOG_SOURCE_HOST && s_seen.line_count < (uint32_t)MAX_LINES) {
        (void)snprintf(s_seen.lines[s_seen.line_count], LINE_SIZE, "%s", line->text);
        s_seen.sources[s_seen.line_count] = line->source;
        s_seen.processes[s_seen.line_count] = line->process;
        s_seen.line_count++;
    }
    const bool slow = s_seen.slow_lines;
    (void)pthread_cond_broadcast(&s_seen.changed);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    if (slow) {
        const struct timespec pause = {.tv_sec = 0, .tv_nsec = 20000L};
        (void)nanosleep(&pause, NULL);
    }
}

// Waits up to a minute for an event of the kind, and returns it.
static pp_event_t wait_for_event(uint32_t kind) {
    struct timespec until;
    (void)clock_gettime(CLOCK_REALTIME, &until);
    until.tv_sec += 60;
    pp_event_t found = {.struct_size = 0U};
    (void)pthread_mutex_lock(&s_seen.mutex);
    for (;;) {
        for (uint32_t index = 0U; index < s_seen.event_count && found.struct_size == 0U; index++) {
            if (s_seen.events[index].kind == kind) {
                found = s_seen.events[index];
            }
        }
        if (found.struct_size != 0U ||
            pthread_cond_timedwait(&s_seen.changed, &s_seen.mutex, &until) == ETIMEDOUT) {
            break;
        }
    }
    (void)pthread_mutex_unlock(&s_seen.mutex);
    if (found.struct_size == 0U) {
        pp_check_failed(__FILE__, __LINE__, "the event arrived within a minute");
    }
    return found;
}

// Waits until every event and line posted before the call has arrived: a marker event posted
// after them arrives after them (native-host.md section 5).
static void settle(void) {
    (void)pthread_mutex_lock(&s_seen.mutex);
    const uint32_t expected = s_seen.markers + 1U;
    (void)pthread_mutex_unlock(&s_seen.mutex);
    PP_CHECK_EQUAL(pp_test_post_event(MARKER_EVENT, 0), PP_OK);
    struct timespec until;
    (void)clock_gettime(CLOCK_REALTIME, &until);
    until.tv_sec += 60;
    (void)pthread_mutex_lock(&s_seen.mutex);
    while (s_seen.markers < expected) {
        if (pthread_cond_timedwait(&s_seen.changed, &s_seen.mutex, &until) == ETIMEDOUT) {
            break;
        }
    }
    const uint32_t markers = s_seen.markers;
    (void)pthread_mutex_unlock(&s_seen.mutex);
    PP_CHECK_EQUAL(markers, expected);
}

// The folders that a session needs: a runtime folder whose ntdll.so is the fake, and a prefix.
typedef struct fixture_t {
    char root[PATH_MAX];
    char runtime[PATH_MAX];
    char prefix[PATH_MAX];
    char library[PATH_MAX];
} fixture_t;

// Makes the folders below base, each after the one before it.
static void make_folders(const char *base, const char *const *folders, size_t count) {
    for (size_t index = 0U; index < count; index++) {
        char path[PATH_MAX];
        PP_CHECK(snprintf(path, sizeof path, "%s/%s", base, folders[index]) > 0);
        PP_CHECK_EQUAL(mkdir(path, 0755), 0);
    }
}

static void make_fixture(fixture_t *fixture) {
    pp_make_folder(fixture->runtime, sizeof fixture->runtime);
    pp_make_folder(fixture->prefix, sizeof fixture->prefix);
    PP_CHECK(snprintf(fixture->root, sizeof fixture->root, "%s", fixture->runtime) > 0);
    static const char *const k_folders[] = {"lib", "lib/wine", "lib/wine/aarch64-unix"};
    make_folders(fixture->runtime, k_folders, sizeof k_folders / sizeof k_folders[0]);
    PP_CHECK(snprintf(fixture->library, sizeof fixture->library, "%s/%s", fixture->runtime,
                      PP_WINE_INSTALL_LIBRARY_PATH) > 0);
    PP_CHECK_EQUAL(symlink(FAKE_FORK_PATH, fixture->library), 0);
}

// The app's layout of the runtime: wine/ is the runtime folder, and the fork's library is the
// framework wine_ntdll in the Frameworks/ beside it. The runtime folder also has the install
// layout's library, which the host must not prefer.
static void make_framework_fixture(fixture_t *fixture) {
    pp_make_folder(fixture->root, sizeof fixture->root);
    pp_make_folder(fixture->prefix, sizeof fixture->prefix);
    PP_CHECK(snprintf(fixture->runtime, sizeof fixture->runtime, "%s/wine", fixture->root) > 0);
    static const char *const k_folders[] = {
        "wine",
        "Frameworks",
        "Frameworks/wine_ntdll.framework",
    };
    make_folders(fixture->root, k_folders, sizeof k_folders / sizeof k_folders[0]);
    static const char *const k_install[] = {"lib", "lib/wine", "lib/wine/aarch64-unix"};
    make_folders(fixture->runtime, k_install, sizeof k_install / sizeof k_install[0]);
    char install_library[PATH_MAX];
    PP_CHECK(snprintf(install_library, sizeof install_library, "%s/%s", fixture->runtime,
                      PP_WINE_INSTALL_LIBRARY_PATH) > 0);
    PP_CHECK_EQUAL(symlink(FAKE_FORK_PATH, install_library), 0);
    PP_CHECK(snprintf(fixture->library, sizeof fixture->library, "%s/Frameworks/%s", fixture->root,
                      PP_WINE_FRAMEWORK_LIBRARY) > 0);
    PP_CHECK_EQUAL(symlink(FAKE_FORK_PATH, fixture->library), 0);
}

static pp_session_config_t session_config(const fixture_t *fixture, const char *environment) {
    const pp_session_config_t config = {
        .struct_size = (uint32_t)sizeof(pp_session_config_t),
        .architecture = PP_ARCHITECTURE_X86_64,
        .prefix_folder = fixture->prefix,
        .runtime_folder = fixture->runtime,
        .environment = environment,
    };
    return config;
}

static pp_process_config_t process_config(uint8_t capture_output) {
    const pp_process_config_t config = {
        .struct_size = (uint32_t)sizeof(pp_process_config_t),
        .capture_output = capture_output,
        .program_folder = NULL,
        .program = "C:\\tests\\fake.exe",
        .arguments = "one\0two\0",
    };
    return config;
}

static void start_host(void) {
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_set_event_callback(record_event, NULL), PP_OK);
    PP_CHECK_EQUAL(pp_set_log_callback(record_line, NULL), PP_OK);
}

static void start_session(const fixture_t *fixture, const char *environment) {
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    const pp_session_config_t config = session_config(fixture, environment);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);
}

static uint64_t launch(uint8_t capture_output, pp_status_t expected) {
    const pp_process_config_t config = process_config(capture_output);
    uint64_t process = 0U;
    PP_CHECK_EQUAL(pp_process_launch(&config, &process), expected);
    return process;
}

static void check_state(uint64_t process, uint32_t state, uint32_t exit_code) {
    pp_process_state_t read = {.struct_size = (uint32_t)sizeof(pp_process_state_t)};
    PP_CHECK_EQUAL(pp_process_get_state(process, &read), PP_OK);
    PP_CHECK_EQUAL(read.state, state);
    PP_CHECK_EQUAL(read.exit_code, exit_code);
}

static void stop_host(void) {
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The session needs a running host and the JIT state ready (C-0005 section 2).
static void start_needs_host_and_jit(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    const pp_session_config_t config = session_config(&fixture, NULL);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_NOT_INITIALIZED);
    start_host();
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_JIT_NOT_READY);
    PP_CHECK(strstr(pp_last_error(), "JIT") != NULL);
    PP_CHECK_EQUAL(pp_test_jit_set_ready(2U), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);
    stop_host();
}

// Calls a function of the fake that the host loaded, which takes nothing and returns an int.
static int call_fake(const fixture_t *fixture, const char *name) {
    void *module = dlopen(fixture->library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(module != NULL);
    void *symbol = dlsym(module, name);
    PP_CHECK(symbol != NULL);
    int (*function)(void) = NULL;
    memcpy((void *)&function, (const void *)&symbol, sizeof function);
    const int result = function();
    PP_CHECK_EQUAL(dlclose(module), 0);
    return result;
}

// The fork receives a complete bridge of this version (C-0005 section 3).
static void fork_receives_the_bridge(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, NULL);
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_bridge_ok"), 1);
    // The host gave the server's thread the stack of a main thread, 8 MiB (paneport/wine_bridge.h);
    // the default stack of a thread on Darwin is 512 KiB.
    PP_CHECK(call_fake(&fixture, "fake_fork_server_stack_kib") >= 8 * 1024);
    stop_host();
}

// The events of a process and its session arrive on the event thread, in order.
static void events_arrive_on_event_thread(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, NULL);
    const uint64_t process = launch(1U, PP_OK);
    PP_CHECK(process != 0U);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);

    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 3U);
    PP_CHECK_EQUAL(s_seen.events[0].kind, PP_EVENT_PROCESS_STARTED);
    PP_CHECK_EQUAL(s_seen.events[0].handle, process);
    PP_CHECK_EQUAL(s_seen.events[1].kind, PP_EVENT_PROCESS_EXITED);
    PP_CHECK_EQUAL(s_seen.events[1].handle, process);
    PP_CHECK_EQUAL(s_seen.events[1].code, FAKE_FORK_EXIT_CODE);
    PP_CHECK_EQUAL(s_seen.events[2].kind, PP_EVENT_SESSION_ENDED);
    PP_CHECK_EQUAL(s_seen.events[2].handle, 0U);
    PP_CHECK_EQUAL(s_seen.events[2].code, PP_OK);
    PP_CHECK(!s_seen.event_off_thread);
    PP_CHECK(!s_seen.line_off_thread);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    check_state(process, PP_PROCESS_EXITED, FAKE_FORK_EXIT_CODE);
    // The session ended by itself, so its stop reports no second end.
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    settle();
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 3U);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The program's lines arrive whole, marked with their source and process, before its exit
// event, though the fake writes them in chunks of 1 to 13 bytes.
static void output_lines_arrive_before_the_exit(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, NULL);
    const uint64_t process = launch(1U, PP_OK);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);

    static const char *const k_output[] = {
        "first line", "second line", NULL, NULL, FAKE_FORK_BYTES_LINE, "last line",
    };
    (void)pthread_mutex_lock(&s_seen.mutex);
    uint32_t output = 0U;
    uint32_t errors = 0U;
    uint32_t runtime = 0U;
    for (uint32_t index = 0U; index < s_seen.line_count; index++) {
        const char *text = s_seen.lines[index];
        if (s_seen.sources[index] == PP_LOG_SOURCE_RUNTIME) {
            PP_CHECK_EQUAL(s_seen.processes[index], 0U);
            PP_CHECK(runtime < 2U);
            PP_CHECK_TEXT(text,
                          runtime == 0U ? "fake runtime: process started" : "second runtime line");
            runtime++;
            continue;
        }
        PP_CHECK_EQUAL(s_seen.processes[index], process);
        if (s_seen.sources[index] == PP_LOG_SOURCE_GUEST_ERRORS) {
            PP_CHECK_TEXT(text, "an error line");
            errors++;
            continue;
        }
        PP_CHECK_EQUAL(s_seen.sources[index], PP_LOG_SOURCE_GUEST_OUTPUT);
        PP_CHECK(output < 6U);
        if (k_output[output] != NULL) {
            PP_CHECK_TEXT(text, k_output[output]);
        } else {
            // The line of 600 bytes arrives as a full piece and the rest.
            const size_t expected = output == 2U ? PP_GUEST_LINE_MAX : 600U - PP_GUEST_LINE_MAX;
            PP_CHECK_EQUAL(strlen(text), expected);
            PP_CHECK(strspn(text, "x") == expected);
        }
        output++;
    }
    PP_CHECK_EQUAL(output, 6U);
    PP_CHECK_EQUAL(errors, 1U);
    PP_CHECK_EQUAL(runtime, 2U);
    // Every line came before the exit event.
    PP_CHECK_EQUAL(s_seen.events[1].kind, PP_EVENT_PROCESS_EXITED);
    PP_CHECK_EQUAL(s_seen.lines_before[1], s_seen.line_count);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    stop_host();
}

// A session that ran is the launch's only one, also after it was stopped (C-0004 section 1).
static void second_session_refused(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, NULL);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    const pp_session_config_t config = session_config(&fixture, NULL);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_SESSION_EXISTS);
    PP_CHECK(strstr(pp_last_error(), "relaunch") != NULL);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A runtime that installs a SIGSEGV handler of its own fails the session in test builds, which
// counts as run (C-0005 section 4).
static void replaced_handler_fails_session(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    const pp_session_config_t config = session_config(&fixture, "FAKE_FORK_MODE=sigsegv\0");
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_SYSTEM);
    PP_CHECK(strstr(pp_last_error(), "SIGSEGV") != NULL);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_SESSION_ENDED).code, PP_E_SYSTEM);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_SESSION_EXISTS);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// In single mode Wine sets up its signal handling when a process starts, inside the launch, so
// test builds check the dispatcher again then: a process whose start installs a SIGSEGV handler
// of its own fails the launch, is terminated with exit code 1, and its session ends with
// PP_E_SYSTEM (C-0005 section 4). The launch, which waited for the start, names the signal; the
// report of the start leaves the process to it and logs no error of its own.
static void launch_check_fails_the_session(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=launch_sigsegv\0");
    const uint64_t process = launch(1U, PP_E_SYSTEM);
    PP_CHECK(process != 0U);
    PP_CHECK(strstr(pp_last_error(), "SIGSEGV") != NULL);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_PROCESS_EXITED).code, 1);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_SESSION_ENDED).code, PP_E_SYSTEM);
    check_state(process, PP_PROCESS_EXITED, 1U);
    settle();
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.sigsegv_errors, 0U);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    stop_host();
}

// The check runs when the runtime reports the process's start, before the process can end, so it
// fails the session also for a program that ends before the launch looks at it: the launch fails
// and names the signal, the program keeps its own exit code, since it ended before the launch
// could terminate it, and the session's end carries PP_E_SYSTEM.
static void launch_check_fails_a_quick_program(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=quick_sigsegv\0");
    const uint64_t process = launch(0U, PP_E_SYSTEM);
    PP_CHECK(process != 0U);
    PP_CHECK(strstr(pp_last_error(), "SIGSEGV") != NULL);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_SESSION_ENDED).code, PP_E_SYSTEM);
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 3U);
    PP_CHECK_EQUAL(s_seen.events[0].kind, PP_EVENT_PROCESS_STARTED);
    PP_CHECK_EQUAL(s_seen.events[1].kind, PP_EVENT_PROCESS_EXITED);
    PP_CHECK_EQUAL(s_seen.events[1].code, FAKE_FORK_EXIT_CODE);
    PP_CHECK_EQUAL(s_seen.events[2].kind, PP_EVENT_SESSION_ENDED);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    check_state(process, PP_PROCESS_EXITED, FAKE_FORK_EXIT_CODE);
    settle();
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.sigsegv_errors, 0U);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    stop_host();
}

// The two check points run the whole ownership check, not only the six fault signals: a runtime
// that takes SIGUSR1, one of the signals that only the ownership check compares, fails the
// session start in test builds. A check that went back to the six signals would pass this session.
static void session_start_check_covers_sigusr1(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    const pp_session_config_t config = session_config(&fixture, "FAKE_FORK_MODE=sigusr1\0");
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_SYSTEM);
    PP_CHECK(strstr(pp_last_error(), "SIGUSR1") != NULL);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_SESSION_ENDED).code, PP_E_SYSTEM);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    (void)signal(SIGUSR1, SIG_DFL);
}

// The same at the first guest process's start: the launch fails and names SIGUSR1, the process
// is terminated with exit code 1, and the session ends with PP_E_SYSTEM.
static void launch_check_covers_sigusr1(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=launch_sigusr1\0");
    const uint64_t process = launch(1U, PP_E_SYSTEM);
    PP_CHECK(process != 0U);
    PP_CHECK(strstr(pp_last_error(), "SIGUSR1") != NULL);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_PROCESS_EXITED).code, 1);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_SESSION_ENDED).code, PP_E_SYSTEM);
    check_state(process, PP_PROCESS_EXITED, 1U);
    stop_host();
    (void)signal(SIGUSR1, SIG_DFL);
}

static void plant_sigbus_handler(void *argument) {
    (void)argument;
    struct sigaction action;
    memset(&action, 0, sizeof action);
    action.sa_handler = SIG_IGN;
    (void)sigemptyset(&action.sa_mask);
    PP_CHECK_EQUAL(sigaction(SIGBUS, &action, NULL), 0);
}

// The hook of the test builds runs between the runtime's start and the check, which then names
// the replaced handler: the harness plants its handler there.
static void started_hook_runs_before_check(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    pp_session_set_started_hook(plant_sigbus_handler, NULL);
    const pp_session_config_t config = session_config(&fixture, NULL);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_SYSTEM);
    PP_CHECK(strstr(pp_last_error(), "SIGBUS") != NULL);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_SESSION_ENDED).code, PP_E_SYSTEM);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A runtime that refuses the session fails it, its log line arrives, and the session counts as
// run.
static void runtime_refusal_fails_session(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    const pp_session_config_t config = session_config(&fixture, "FAKE_FORK_MODE=refuse\0");
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_SYSTEM);
    PP_CHECK(strstr(pp_last_error(), "refused") != NULL);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_SESSION_ENDED).code, PP_E_SYSTEM);
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.line_count, 1U);
    PP_CHECK_EQUAL(s_seen.sources[0], PP_LOG_SOURCE_RUNTIME);
    PP_CHECK_TEXT(s_seen.lines[0], "fake runtime: refusing the session");
    (void)pthread_mutex_unlock(&s_seen.mutex);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_SESSION_EXISTS);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A launch needs a running session, a valid configuration, and the session's process slot.
static void launch_needs_a_session(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    (void)launch(1U, PP_E_NO_SESSION);
    start_session(&fixture, "FAKE_FORK_MODE=wait\0");

    uint64_t process = 0U;
    PP_CHECK_EQUAL(pp_process_launch(NULL, &process), PP_E_INVALID_ARGUMENT);
    pp_process_config_t config = process_config(1U);
    PP_CHECK_EQUAL(pp_process_launch(&config, NULL), PP_E_INVALID_ARGUMENT);
    config.struct_size = 4U;
    PP_CHECK_EQUAL(pp_process_launch(&config, &process), PP_E_INVALID_ARGUMENT);
    config = process_config(2U);
    PP_CHECK_EQUAL(pp_process_launch(&config, &process), PP_E_INVALID_ARGUMENT);
    config = process_config(1U);
    config.program = "";
    PP_CHECK_EQUAL(pp_process_launch(&config, &process), PP_E_INVALID_ARGUMENT);
    config = process_config(1U);
    config.program_folder = "relative/folder";
    PP_CHECK_EQUAL(pp_process_launch(&config, &process), PP_E_INVALID_ARGUMENT);
    config.program_folder = "/nonexistent-paneport-folder";
    PP_CHECK_EQUAL(pp_process_launch(&config, &process), PP_E_INVALID_ARGUMENT);
    // An arguments block whose empty string does not come within 32 KiB.
    char arguments[(32U * 1024U) + 1U];
    memset(arguments, 'a', sizeof arguments - 1U);
    arguments[sizeof arguments - 1U] = '\0';
    config = process_config(1U);
    config.arguments = arguments;
    PP_CHECK_EQUAL(pp_process_launch(&config, &process), PP_E_INVALID_ARGUMENT);

    process = launch(1U, PP_OK);
    PP_CHECK(process != 0U);
    check_state(process, PP_PROCESS_RUNNING, 0U);
    (void)launch(1U, PP_E_UNSUPPORTED);
    PP_CHECK_EQUAL(pp_process_terminate(process, 0U), PP_OK);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    stop_host();
}

// The working folder that the fake's launch received, or - for none (fake_wine_fork.c).
static void check_working_folder_of_launch(const fixture_t *fixture, const char *expected) {
    void *module = dlopen(fixture->library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(module != NULL);
    void *symbol = dlsym(module, "fake_fork_launch_report");
    PP_CHECK(symbol != NULL);
    const char *(*function)(void) = NULL;
    memcpy((void *)&function, (const void *)&symbol, sizeof function);
    PP_CHECK_TEXT(function(), expected);
    PP_CHECK_EQUAL(dlclose(module), 0);
}

// A game of an install folder that holds bin/ and data/en/, with a file and two links beside them:
// one that stays in the folder and one that leaves it. The caller's text receives its path.
static void make_game_folder(char *folder, size_t size) {
    pp_make_folder(folder, size);
    static const char *const k_folders[] = {"bin", "data", "data/en"};
    make_folders(folder, k_folders, sizeof k_folders / sizeof k_folders[0]);
    char path[PATH_MAX];
    PP_CHECK(snprintf(path, sizeof path, "%s/file", folder) > 0);
    const int file = open(path, O_CREAT | O_WRONLY | O_CLOEXEC, 0644);
    PP_CHECK(file >= 0);
    PP_CHECK_EQUAL(close(file), 0);
    PP_CHECK(snprintf(path, sizeof path, "%s/inside", folder) > 0);
    PP_CHECK_EQUAL(symlink("data/en", path), 0);
    PP_CHECK(snprintf(path, sizeof path, "%s/outside", folder) > 0);
    PP_CHECK_EQUAL(symlink("/", path), 0);
}

static void launch_in(const fixture_t *fixture, const char *folder, const char *working_folder) {
    start_host();
    start_session(fixture, "FAKE_FORK_MODE=wait\0");
    pp_process_config_t config = process_config(0U);
    config.program_folder = folder;
    config.program = "bin/fake.exe";
    config.working_folder = working_folder;
    uint64_t process = 0U;
    PP_CHECK_EQUAL(pp_process_launch(&config, &process), PP_OK);
    check_working_folder_of_launch(fixture, working_folder);
    PP_CHECK_EQUAL(pp_process_terminate(process, 0U), PP_OK);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    stop_host();
}

static void working_folder_is_the_install_folder(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    char folder[PATH_MAX];
    make_game_folder(folder, sizeof folder);
    launch_in(&fixture, folder, ".");
}

static void working_folder_takes_both_slashes(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    char folder[PATH_MAX];
    make_game_folder(folder, sizeof folder);
    launch_in(&fixture, folder, "data\\en");
}

static void working_folder_follows_a_link_inside(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    char folder[PATH_MAX];
    make_game_folder(folder, sizeof folder);
    launch_in(&fixture, folder, "inside");
}

// A working folder that is not a folder of the program folder is refused before the runtime hears
// of the launch, and a caller of an older version, whose struct ends before the member, still
// launches: what lies past its struct is not read.
static void working_folder_is_checked(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    char folder[PATH_MAX];
    make_game_folder(folder, sizeof folder);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=wait\0");

    pp_process_config_t config = process_config(0U);
    config.program_folder = folder;
    config.program = "bin/fake.exe";
    char too_long[300];
    memset(too_long, 'a', sizeof too_long - 1U);
    too_long[sizeof too_long - 1U] = '\0';
    // Bytes that are no UTF-8 take room too, one unit each.
    char no_text[300];
    memset(no_text, 0x80, sizeof no_text - 1U);
    no_text[sizeof no_text - 1U] = '\0';
    const char *const refused[] = {
        "",       "/",          "/bin",  "bin/",    "data//en", "..",
        "../bin", "data/../..", "bin/.", "./bin",   "C:",       "C:\\bin",
        "\\bin",  "data\\..",   "file",  "missing", "outside",  "outside/tmp",
        too_long, no_text,      "bin.",  "bin ",    "bin./x",   "bin?",
        "b*",     "a|b",        "a<b",   "a>b",     "a\"b",     "a\tb",
    };
    uint64_t process = 0U;
    for (size_t index = 0U; index < sizeof refused / sizeof refused[0]; index++) {
        config.working_folder = refused[index];
        PP_CHECK_EQUAL(pp_process_launch(&config, &process), PP_E_INVALID_ARGUMENT);
        PP_CHECK(strstr(pp_last_error(), "working_folder") != NULL);
    }
    // Without a program folder there is nothing that it could be relative to.
    pp_process_config_t on_drive = process_config(0U);
    on_drive.working_folder = ".";
    PP_CHECK_EQUAL(pp_process_launch(&on_drive, &process), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_launches"), 0);

    // The program's own folder has to fit too, unless the program starts in another one.
    char deep[320];
    (void)snprintf(deep, sizeof deep, "%s/fake.exe", too_long);
    config.program = deep;
    config.working_folder = NULL;
    PP_CHECK_EQUAL(pp_process_launch(&config, &process), PP_E_INVALID_ARGUMENT);
    PP_CHECK(strstr(pp_last_error(), "a program in a folder with a shorter path") != NULL);
    (void)snprintf(deep, sizeof deep, "C:\\%s\\fake.exe", too_long);
    on_drive.program = deep;
    on_drive.working_folder = NULL;
    PP_CHECK_EQUAL(pp_process_launch(&on_drive, &process), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_launches"), 0);

    config.program = "bin/fake.exe";
    config.struct_size = (uint32_t)offsetof(pp_process_config_t, working_folder);
    config.working_folder = "missing";
    PP_CHECK_EQUAL(pp_process_launch(&config, &process), PP_OK);
    check_working_folder_of_launch(&fixture, "-");
    PP_CHECK_EQUAL(pp_process_terminate(process, 0U), PP_OK);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    stop_host();
}

// Termination gives the process the exit code it names, and the session ends after it.
static void terminate_sets_the_exit_code(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=wait\0");
    const uint64_t process = launch(0U, PP_OK);
    PP_CHECK_EQUAL(pp_process_terminate(process, 7U), PP_OK);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_PROCESS_EXITED).code, 7);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    check_state(process, PP_PROCESS_EXITED, 7U);
    // A process that ended is not terminated again: the fake's terminate would refuse it.
    PP_CHECK_EQUAL(pp_process_terminate(process, 8U), PP_OK);
    PP_CHECK_EQUAL(pp_process_terminate(process + 1U, 8U), PP_E_INVALID_ARGUMENT);
    pp_process_state_t state = {.struct_size = (uint32_t)sizeof(pp_process_state_t)};
    PP_CHECK_EQUAL(pp_process_get_state(process + 1U, &state), PP_E_INVALID_ARGUMENT);
    state.struct_size = 4U;
    PP_CHECK_EQUAL(pp_process_get_state(process, &state), PP_E_INVALID_ARGUMENT);
    // A caller that knows 8 bytes of the struct gets no exit code written past them.
    state = (pp_process_state_t){.struct_size = 8U, .state = 0U, .exit_code = 0xFFFFFFFFU};
    PP_CHECK_EQUAL(pp_process_get_state(process, &state), PP_OK);
    PP_CHECK_EQUAL(state.state, PP_PROCESS_EXITED);
    PP_CHECK_EQUAL(state.exit_code, 0xFFFFFFFFU);
    stop_host();
}

// Until the host recorded the process's end, pp_process_get_state asks the runtime's query, whose
// answer here, an end with an exit code that the bridge never reported, differs from the host's
// record; once the bridge reported the end, the host's record answers.
static void get_state_asks_the_fork(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=query_exited\0");
    const uint64_t process = launch(0U, PP_OK);
    check_state(process, PP_PROCESS_EXITED, FAKE_FORK_QUERY_EXIT_CODE);
    PP_CHECK_EQUAL(pp_process_terminate(process, 7U), PP_OK);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_PROCESS_EXITED).code, 7);
    check_state(process, PP_PROCESS_EXITED, 7U);
    stop_host();
}

// Stopping a session ends its running process first; the exit event comes before the session's.
static void stop_ends_a_running_process(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=wait\0");
    const uint64_t process = launch(1U, PP_OK);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 3U);
    PP_CHECK_EQUAL(s_seen.events[1].kind, PP_EVENT_PROCESS_EXITED);
    PP_CHECK_EQUAL(s_seen.events[1].code, FAKE_FORK_STOPPED_EXIT_CODE);
    PP_CHECK_EQUAL(s_seen.events[2].kind, PP_EVENT_SESSION_ENDED);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    check_state(process, PP_PROCESS_EXITED, FAKE_FORK_STOPPED_EXIT_CODE);
    (void)launch(1U, PP_E_NO_SESSION);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A launch on a thread of its own, with or without the capture of the output: what it returned,
// and for a launch that the launch hook holds, whether the stop has returned.
typedef struct held_launch_t {
    _Atomic(bool) in_hook;
    _Atomic(bool) stopped;
    _Atomic(int) status;
    uint8_t capture_output;
    uint64_t process;
} held_launch_t;

static void hold_launch(void *argument) {
    held_launch_t *held = argument;
    atomic_store(&held->in_hook, true);
    pp_wait_for_flag(&held->stopped);
}

static void *launch_held(void *argument) {
    held_launch_t *held = argument;
    const pp_process_config_t config = process_config(held->capture_output);
    atomic_store(&held->status, pp_process_launch(&config, &held->process));
    return NULL;
}

// A stop that overtakes a launch between the start of its output reader and its call into the
// runtime leaves the launch to end its process: the launch fails with PP_E_NO_SESSION, the
// runtime never hears of the process, the launch joins its reader, and the exit event comes
// before the session's end.
static void stop_during_a_launch(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=wait\0");
    held_launch_t held = {.capture_output = 1U, .process = 0U};
    atomic_init(&held.in_hook, false);
    atomic_init(&held.stopped, false);
    atomic_init(&held.status, 1);
    pp_session_set_launch_hook(hold_launch, &held);
    const pthread_t thread = pp_start_thread(launch_held, &held);
    pp_wait_for_flag(&held.in_hook);
    pp_session_set_stop_wait(200U);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    atomic_store(&held.stopped, true);
    pp_join_thread(thread);
    pp_session_set_launch_hook(NULL, NULL);
    PP_CHECK_EQUAL(atomic_load(&held.status), PP_E_NO_SESSION);
    PP_CHECK(held.process != 0U);
    check_state(held.process, PP_PROCESS_EXITED, 1U);
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_launches"), 0);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    settle();
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 2U);
    PP_CHECK_EQUAL(s_seen.events[0].kind, PP_EVENT_PROCESS_EXITED);
    PP_CHECK_EQUAL(s_seen.events[0].code, 1);
    PP_CHECK_EQUAL(s_seen.events[1].kind, PP_EVENT_SESSION_ENDED);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A process that the runtime never reports as ended counts as terminated by the stop, with exit
// code 1, once the stop's wait is over.
static void stop_counts_an_unreported_end(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=silent_exit\0");
    const uint64_t process = launch(1U, PP_OK);
    pp_session_set_stop_wait(200U);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_PROCESS_EXITED).code, 1);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_SESSION_ENDED).code, PP_OK);
    check_state(process, PP_PROCESS_EXITED, 1U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A launch that keeps copies of the pipes' write ends and fails, as the fork's branch for a
// thread that it cannot create did, leaves the reader of the output waiting for an end that never
// comes, and the exit event waits for the reader. pp_session_stop wakes the reader once its wait
// is over, and returns, and the exit event and the session's end follow in their order.
static void stop_wakes_a_reader_without_an_end(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=launch_refuse_keep\0");
    const uint64_t process = launch(1U, PP_E_SYSTEM);
    check_state(process, PP_PROCESS_EXITED, 1U);
    settle();
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 0U);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    pp_session_set_stop_wait(200U);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 2U);
    PP_CHECK_EQUAL(s_seen.events[0].kind, PP_EVENT_PROCESS_EXITED);
    PP_CHECK_EQUAL(s_seen.events[0].code, 1);
    PP_CHECK_EQUAL(s_seen.events[1].kind, PP_EVENT_SESSION_ENDED);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A process that ends before it finishes its start fails the launch, keeps its exit code, and
// never reports a start.
static void failed_start_is_reported(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=fail_start\0");
    const uint64_t process = launch(1U, PP_E_SYSTEM);
    PP_CHECK(process != 0U);
    PP_CHECK(strstr(pp_last_error(), "before it finished its start") != NULL);
    check_state(process, PP_PROCESS_EXITED, FAKE_FORK_START_FAILURE);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 2U);
    PP_CHECK_EQUAL(s_seen.events[0].kind, PP_EVENT_PROCESS_EXITED);
    PP_CHECK_EQUAL(s_seen.events[0].code, FAKE_FORK_START_FAILURE);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    stop_host();
}

// A launch that the runtime refuses fails, and its process counts as ended with exit code 1.
static void launch_refusal_is_reported(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=launch_refuse\0");
    const uint64_t process = launch(1U, PP_E_SYSTEM);
    PP_CHECK(process != 0U);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_PROCESS_EXITED).code, 1);
    check_state(process, PP_PROCESS_EXITED, 1U);
    stop_host();
}

// A runtime may report the end of a process whose launch it then refuses, with an exit code of
// its own, here 0, as the fork's server may for a process whose first thread could not be
// created. The host holds the exit event while the runtime's launch runs, and the refused process
// counts as ended with exit code 1 whatever the runtime reported.
static void check_reported_refusal(uint8_t capture_output) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=launch_refuse_reported\0");
    const uint64_t process = launch(capture_output, PP_E_SYSTEM);
    PP_CHECK(process != 0U);
    PP_CHECK(strstr(pp_last_error(), "refused to launch") != NULL);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_PROCESS_EXITED).code, 1);
    check_state(process, PP_PROCESS_EXITED, 1U);
    settle();
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 1U);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    stop_host();
}

static void refusal_overrides_a_reported_exit(void) { check_reported_refusal(0U); }

// The same with the capture of the output, whose reader ends once the launch returned.
static void refusal_overrides_a_reported_exit_captured(void) { check_reported_refusal(1U); }

// Starts a launch, on a thread of its own, that the runtime keeps inside its launch after it
// reported the process's end with exit code 0 (the fake's mode launch_hold_reported), and waits
// until the runtime's launch holds it there.
static pthread_t start_held_launch(const fixture_t *fixture, held_launch_t *held,
                                   uint8_t capture_output) {
    held->capture_output = capture_output;
    held->process = 0U;
    atomic_init(&held->in_hook, false);
    atomic_init(&held->stopped, false);
    atomic_init(&held->status, 1);
    const pthread_t thread = pp_start_thread(launch_held, held);
    PP_CHECK_EQUAL(call_fake(fixture, "fake_fork_reached_gate"), 1);
    return thread;
}

// A launch thread that the system deschedules inside the runtime's launch, after the runtime's
// report of the process's end, holds the exit event until the launch returns. pp_session_stop
// waits for it a while and returns, and pp_shutdown refuses with PP_E_BUSY until the launch has
// returned: then the process-exited event, with exit code 1 for the refused launch, and the
// session-ended event still arrive, and pp_shutdown stops the host.
static void shutdown_refused_while_a_launch_runs(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=launch_hold_reported\0");
    held_launch_t held;
    const pthread_t thread = start_held_launch(&fixture, &held, 1U);
    pp_session_set_stop_wait(200U);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    settle();
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 0U);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    PP_CHECK_EQUAL(pp_shutdown(), PP_E_BUSY);
    PP_CHECK(strstr(pp_last_error(), "pp_process_launch") != NULL);
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_open_gate"), 1);
    pp_join_thread(thread);
    PP_CHECK_EQUAL(atomic_load(&held.status), PP_E_SYSTEM);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_PROCESS_EXITED).code, 1);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_SESSION_ENDED).code, PP_OK);
    check_state(held.process, PP_PROCESS_EXITED, 1U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// Opens the fake's gate 100 ms after it starts, while pp_session_stop waits.
static void *open_gate_later(void *argument) {
    const fixture_t *fixture = argument;
    pp_sleep_milliseconds(100);
    (void)call_fake(fixture, "fake_fork_open_gate");
    return NULL;
}

// The same launch, whose runtime's launch returns while pp_session_stop waits, here without the
// capture of the output, whose reader the stop would wait for too: the stop waits for the launch,
// so the process-exited event, with exit code 1, and the session-ended event come before the stop
// returns.
static void stop_waits_for_a_launch_in_the_runtime(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=launch_hold_reported\0");
    held_launch_t held;
    const pthread_t thread = start_held_launch(&fixture, &held, 0U);
    const pthread_t opener = pp_start_thread(open_gate_later, &fixture);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    settle();
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 2U);
    PP_CHECK_EQUAL(s_seen.events[0].kind, PP_EVENT_PROCESS_EXITED);
    PP_CHECK_EQUAL(s_seen.events[0].code, 1);
    PP_CHECK_EQUAL(s_seen.events[1].kind, PP_EVENT_SESSION_ENDED);
    PP_CHECK_EQUAL(s_seen.events[1].code, PP_OK);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    pp_join_thread(opener);
    pp_join_thread(thread);
    PP_CHECK_EQUAL(atomic_load(&held.status), PP_E_SYSTEM);
    check_state(held.process, PP_PROCESS_EXITED, 1U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A program that starts and ends before the launch looks at it still started: the launch
// succeeds, and both events and the exit code arrive. This is the launch race, in which the
// process started and ended before the launch saw its start.
static void quick_program_still_started(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=quick\0");
    const uint64_t process = launch(1U, PP_OK);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_PROCESS_EXITED).code, FAKE_FORK_EXIT_CODE);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.events[0].kind, PP_EVENT_PROCESS_STARTED);
    PP_CHECK_EQUAL(s_seen.events[1].kind, PP_EVENT_PROCESS_EXITED);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    check_state(process, PP_PROCESS_EXITED, FAKE_FORK_EXIT_CODE);
    stop_host();
}

// A program and the runtime that write more lines than the log queue holds, faster than the log
// callback takes them, lose none, since the reader and the bridge's log wait for room, and every
// line of the program arrives before its exit event.
static void a_flood_of_lines_loses_none(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    (void)pthread_mutex_lock(&s_seen.mutex);
    s_seen.slow_lines = true;
    (void)pthread_mutex_unlock(&s_seen.mutex);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=flood\0");
    (void)launch(1U, PP_OK);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    settle();
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.flood_output, FAKE_FORK_FLOOD_LINES);
    PP_CHECK_EQUAL(s_seen.flood_runtime, FAKE_FORK_FLOOD_LINES);
    PP_CHECK_EQUAL(s_seen.flood_output_at_exit, FAKE_FORK_FLOOD_LINES);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    stop_host();
}

// The runtime may report a process's end before the process's last line reached its pipe, as the
// fork's server does for a process that it terminates: the exit event still waits for the reader
// of the output, so the line arrives before it.
static void exit_waits_for_the_last_line(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=late_output\0");
    (void)launch(1U, PP_OK);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    (void)pthread_mutex_lock(&s_seen.mutex);
    bool found = false;
    for (uint32_t index = 0U; index < s_seen.line_count; index++) {
        if (strcmp(s_seen.lines[index], FAKE_FORK_LATE_LINE) == 0) {
            found = true;
        }
    }
    PP_CHECK(found);
    PP_CHECK_EQUAL(s_seen.events[1].kind, PP_EVENT_PROCESS_EXITED);
    PP_CHECK_EQUAL(s_seen.lines_before[1], s_seen.line_count);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    stop_host();
}

// The host creates at most four threads for the fork's session: the fake has it create four, and
// the start fails unless the fifth is refused with PP_WINE_E_BUSY.
static void four_threads_at_most(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=five_threads\0");
    stop_host();
}

// A session that stops gets no more threads: the fake's stop asks the bridge for one, as a fork
// might while the host stops its session, and start_thread refuses it with PP_WINE_E_SYSTEM.
static void stopping_session_gets_no_thread(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=late_thread\0");
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_late_thread_status"), 1);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_late_thread_status"), PP_WINE_E_SYSTEM);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A program that never finishes its start fails the launch once the launch's wait for the start
// is over, 120 s, which the test builds shorten: the process is still starting, without an exit
// code, and its exit event follows once the runtime reports its end.
static void unfinished_start_fails_the_launch(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=never_started\0");
    pp_session_set_launch_wait(200U);
    const uint64_t process = launch(0U, PP_E_SYSTEM);
    PP_CHECK(process != 0U);
    PP_CHECK(strstr(pp_last_error(), "did not finish its start") != NULL);
    check_state(process, PP_PROCESS_STARTING, 0U);
    PP_CHECK_EQUAL(pp_process_terminate(process, 5U), PP_OK);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_PROCESS_EXITED).code, 5);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 2U);
    PP_CHECK_EQUAL(s_seen.events[0].kind, PP_EVENT_PROCESS_EXITED);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    check_state(process, PP_PROCESS_EXITED, 5U);
    stop_host();
}

// A start that the runtime reports after the launch's wait for it ended still fails the session
// when it replaced a handler of the dispatcher. No launch is left to fail for it, so the report
// itself logs an error that names the signal and terminates the process with exit code 1.
static void late_start_check_ends_the_process(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=late_sigsegv\0");
    pp_session_set_launch_wait(200U);
    const uint64_t process = launch(0U, PP_E_SYSTEM);
    PP_CHECK(strstr(pp_last_error(), "did not finish its start") != NULL);
    check_state(process, PP_PROCESS_STARTING, 0U);
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_open_gate"), 1);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_PROCESS_EXITED).code, 1);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_SESSION_ENDED).code, PP_E_SYSTEM);
    settle();
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 3U);
    PP_CHECK_EQUAL(s_seen.events[0].kind, PP_EVENT_PROCESS_STARTED);
    PP_CHECK_EQUAL(s_seen.events[1].kind, PP_EVENT_PROCESS_EXITED);
    PP_CHECK_EQUAL(s_seen.events[2].kind, PP_EVENT_SESSION_ENDED);
    PP_CHECK_EQUAL(s_seen.sigsegv_errors, 1U);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    check_state(process, PP_PROCESS_EXITED, 1U);
    stop_host();
}

// The log's two lines about a process that the host did not launch, from the given one on. The
// caller holds the mutex of s_seen.
static void check_other_lines(uint32_t first) {
    char started[LINE_SIZE];
    char ended[LINE_SIZE];
    PP_CHECK(snprintf(started, sizeof started, OTHER_PROCESS_PREFIX "started; its handle is %u.",
                      FAKE_FORK_OTHER_PROCESS) > 0);
    PP_CHECK(snprintf(ended, sizeof ended,
                      OTHER_PROCESS_PREFIX "ended with exit code %u; its handle is %u.",
                      FAKE_FORK_OTHER_EXIT_CODE, FAKE_FORK_OTHER_PROCESS) > 0);
    PP_CHECK_TEXT(s_seen.other_lines[first], started);
    PP_CHECK_TEXT(s_seen.other_lines[first + 1U], ended);
}

// A process that somebody launched through the fork's own entry point, as the test harness does
// with a second program (S8.1.2), before the host's own process and while that one runs. No event
// is about it, its handle names nothing, the host's process goes on, and the session ends as
// without it. The log has a line for its start and one for its end.
static void other_process_changes_nothing(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=wait\0");
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_other_process"), 1);
    const uint64_t process = launch(0U, PP_OK);
    PP_CHECK(process != FAKE_FORK_OTHER_PROCESS);
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_other_process"), 1);
    check_state(process, PP_PROCESS_RUNNING, 0U);
    pp_process_state_t state = {.struct_size = (uint32_t)sizeof(pp_process_state_t)};
    PP_CHECK_EQUAL(pp_process_get_state(FAKE_FORK_OTHER_PROCESS, &state), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_process_terminate(FAKE_FORK_OTHER_PROCESS, 1U), PP_E_INVALID_ARGUMENT);

    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_SESSION_ENDED).code, PP_OK);
    settle();
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 3U);
    PP_CHECK_EQUAL(s_seen.events[0].kind, PP_EVENT_PROCESS_STARTED);
    PP_CHECK_EQUAL(s_seen.events[0].handle, process);
    PP_CHECK_EQUAL(s_seen.events[1].kind, PP_EVENT_PROCESS_EXITED);
    PP_CHECK_EQUAL(s_seen.events[1].handle, process);
    PP_CHECK_EQUAL(s_seen.events[1].code, FAKE_FORK_STOPPED_EXIT_CODE);
    PP_CHECK_EQUAL(s_seen.events[2].kind, PP_EVENT_SESSION_ENDED);
    PP_CHECK_EQUAL(s_seen.other_line_count, 4U);
    check_other_lines(0U);
    check_other_lines(2U);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// Reads the JIT state until it is the one given, for up to a minute.
static void wait_for_jit_state(pp_jit_state_t expected) {
    pp_jit_status_t status = {.struct_size = (uint32_t)sizeof(pp_jit_status_t)};
    for (int round = 0; round < 60000; round++) {
        PP_CHECK_EQUAL(pp_jit_get_state(&status), PP_OK);
        if (status.state == expected || status.state == PP_JIT_STATE_FAILED) {
            break;
        }
        pp_sleep_milliseconds(1);
    }
    PP_CHECK_EQUAL(status.state, expected);
}

// M3.1's JIT state answers the session's precondition by itself: with the macOS backend's
// simulated broker the provider reaches ready, and a session starts without the answer of the
// test builds.
static void start_accepts_the_providers_ready_state(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    // One eighth of 8 GiB leaves room for the default pool (C-0006 section 4).
    PP_CHECK_EQUAL(pp_test_set_memory_stub(UINT64_C(8192) * 1024U * 1024U, 0U), PP_OK);
    PP_CHECK_EQUAL(pp_jit_set_enabler_opened(1U), PP_OK);
    wait_for_jit_state(PP_JIT_STATE_DEBUGGER_ATTACHED);
    PP_CHECK_EQUAL(pp_jit_request_pool(PP_JIT_POOL_DEFAULT_MIB), PP_OK);
    wait_for_jit_state(PP_JIT_STATE_READY);
    const pp_session_config_t config = session_config(&fixture, NULL);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);
    stop_host();
}

// pp_session_start fixes the physical memory size that the session reports to Windows from the
// limit of that moment (S6.3.2), and the governor's status holds it beside the pool's size.
static void session_fixes_the_memory_it_reports(void) {
    const uint64_t mib = UINT64_C(1024) * 1024U;
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_set_memory_stub(8192U * mib, 0U), PP_OK);
    PP_CHECK_EQUAL(pp_jit_set_enabler_opened(1U), PP_OK);
    wait_for_jit_state(PP_JIT_STATE_DEBUGGER_ATTACHED);
    PP_CHECK_EQUAL(pp_jit_request_pool(PP_JIT_POOL_DEFAULT_MIB), PP_OK);
    wait_for_jit_state(PP_JIT_STATE_READY);

    pp_memory_status_t status = {.struct_size = (uint32_t)sizeof(pp_memory_status_t)};
    PP_CHECK_EQUAL(pp_memory_get_status(&status), PP_OK);
    PP_CHECK_EQUAL(status.jit_pool_bytes, PP_JIT_POOL_DEFAULT_MIB * mib);
    PP_CHECK_EQUAL(status.physical_memory_bytes, 0U);

    const pp_session_config_t config = session_config(&fixture, NULL);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);
    // A later limit changes nothing.
    PP_CHECK_EQUAL(pp_test_set_memory_stub(6144U * mib, 0U), PP_OK);
    PP_CHECK_EQUAL(pp_memory_get_status(&status), PP_OK);
    PP_CHECK_EQUAL(status.physical_memory_bytes, 7680U * mib);
    PP_CHECK_EQUAL(status.limit_bytes, 6144U * mib);
    stop_host();
}

// Reads the memory through the fake fork's bridge.
static pp_wine_memory_t fork_memory(const fixture_t *fixture) {
    void *module = dlopen(fixture->library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(module != NULL);
    void *symbol = dlsym(module, "fake_fork_read_memory");
    PP_CHECK(symbol != NULL);
    int (*read_memory)(pp_wine_memory_t *) = NULL;
    memcpy((void *)&read_memory, (const void *)&symbol, sizeof read_memory);
    pp_wine_memory_t memory = {.struct_size = (uint32_t)sizeof(pp_wine_memory_t)};
    PP_CHECK_EQUAL(read_memory(&memory), PP_WINE_OK);
    PP_CHECK_EQUAL(dlclose(module), 0);
    return memory;
}

// The fork reads through the bridge the size that the session fixed, and, at each reading, what
// the budget leaves of it and the limit (S6.3.2, C-0005 section 3). The tier is off.
static void fork_reads_the_memory_it_reports(void) {
    const uint64_t mib = UINT64_C(1024) * 1024U;
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    // A limit of 6,144 MiB, of which the app holds 1,144 MiB.
    PP_CHECK_EQUAL(pp_test_set_memory_stub(5000U * mib, 1144U * mib), PP_OK);
    start_session(&fixture, NULL);
    pp_wine_memory_t memory = fork_memory(&fixture);
    PP_CHECK_EQUAL(memory.physical_memory_bytes, 5632U * mib);
    PP_CHECK_EQUAL(memory.available_physical_bytes, 4488U * mib);
    PP_CHECK_EQUAL(memory.limit_bytes, 6144U * mib);
    PP_CHECK_EQUAL(memory.available_bytes, 5000U * mib);

    // The size stays; what is available follows the budget.
    PP_CHECK_EQUAL(pp_test_set_memory_stub(3000U * mib, 2000U * mib), PP_OK);
    memory = fork_memory(&fixture);
    PP_CHECK_EQUAL(memory.physical_memory_bytes, 5632U * mib);
    PP_CHECK_EQUAL(memory.available_physical_bytes, 3000U * mib);
    PP_CHECK_EQUAL(memory.limit_bytes, 5000U * mib);
    PP_CHECK_EQUAL(memory.available_bytes, 3000U * mib);

    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_memory_argument_checks"), 1);
    stop_host();
}

// Each report_present of the bridge is one present in the ring that pp_frames_read reads, with
// times that do not go back (S6.5.7, C-0005 section 3).
static void fork_reports_presents_into_the_ring(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, NULL);
    uint32_t count = 0U;
    uint64_t first = 0U;
    uint64_t before = 0U;
    PP_CHECK_EQUAL(pp_frames_read(0U, NULL, 0U, &count, &first, &before), PP_OK);

    void *module = dlopen(fixture.library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(module != NULL);
    void *symbol = dlsym(module, "fake_fork_report_presents");
    PP_CHECK(symbol != NULL);
    int (*report)(int) = NULL;
    memcpy((void *)&report, (const void *)&symbol, sizeof report);
    // The fork's wait for a turn comes through the bridge too: three presents at 50 per second are
    // two periods of 20 ms.
    PP_CHECK_EQUAL(pp_frames_set_cap(50U), PP_OK);
    struct timespec start;
    PP_CHECK_EQUAL(clock_gettime(CLOCK_MONOTONIC, &start), 0);
    PP_CHECK_EQUAL(report(3), 1);
    PP_CHECK_EQUAL(pp_frames_set_cap(0U), PP_OK);
    PP_CHECK_EQUAL(dlclose(module), 0);
    const uint64_t start_ns =
        ((uint64_t)start.tv_sec * UINT64_C(1000000000)) + (uint64_t)start.tv_nsec;

    uint64_t times[3] = {0U};
    uint64_t total = 0U;
    PP_CHECK_EQUAL(pp_frames_read(before, times, 3U, &count, &first, &total), PP_OK);
    PP_CHECK_EQUAL(total, before + 3U);
    PP_CHECK_EQUAL(count, 3U);
    PP_CHECK_EQUAL(first, before);
    PP_CHECK(times[0] > 0U);
    PP_CHECK(times[1] >= times[0]);
    PP_CHECK(times[2] >= times[1]);
    PP_CHECK(times[2] - start_ns >= UINT64_C(40000000));
    stop_host();
}

// The fork receives exactly the registry's regions through the bridge's get_jit_pool (C-0005
// section 3, C-0006 section 3): the same number, and for each the addresses of both views and
// the size, in the registry's order.
static void fork_receives_the_pools_regions(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_set_memory_stub(UINT64_C(8192) * 1024U * 1024U, 0U), PP_OK);
    PP_CHECK_EQUAL(pp_jit_set_enabler_opened(1U), PP_OK);
    wait_for_jit_state(PP_JIT_STATE_DEBUGGER_ATTACHED);
    PP_CHECK_EQUAL(pp_jit_request_pool(PP_JIT_POOL_DEFAULT_MIB), PP_OK);
    wait_for_jit_state(PP_JIT_STATE_READY);
    const pp_session_config_t config = session_config(&fixture, NULL);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);

    pp_jit_pool_region_t registry[PP_JIT_MAX_REGIONS];
    uint32_t registry_count = 0U;
    pp_jit_pool_copy(registry, PP_JIT_MAX_REGIONS, &registry_count);
    PP_CHECK_EQUAL(registry_count, 4U);

    void *module = dlopen(fixture.library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(module != NULL);
    void *symbol = dlsym(module, "fake_fork_pool_copy");
    PP_CHECK(symbol != NULL);
    int (*copy)(pp_wine_jit_region_t *, uint32_t) = NULL;
    memcpy((void *)&copy, (const void *)&symbol, sizeof copy);
    pp_wine_jit_region_t received[FAKE_FORK_POOL_CAPACITY];
    memset(received, 0, sizeof received);
    PP_CHECK_EQUAL(copy(received, FAKE_FORK_POOL_CAPACITY), (int)registry_count);
    PP_CHECK_EQUAL(dlclose(module), 0);
    for (uint32_t index = 0U; index < registry_count; index++) {
        PP_CHECK(received[index].exec_address == registry[index].exec_address);
        PP_CHECK(received[index].write_address == registry[index].write_address);
        PP_CHECK(received[index].size == registry[index].size);
        PP_CHECK(received[index].exec_address != received[index].write_address);
    }
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_pool_argument_checks"), 1);
    stop_host();
}

// A host whose JIT state is ready only by the answer of the test builds has no pool, and the fork
// receives no region.
static void fork_receives_no_region_without_a_pool(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, NULL);
    void *module = dlopen(fixture.library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(module != NULL);
    void *symbol = dlsym(module, "fake_fork_pool_copy");
    PP_CHECK(symbol != NULL);
    int (*copy)(pp_wine_jit_region_t *, uint32_t) = NULL;
    memcpy((void *)&copy, (const void *)&symbol, sizeof copy);
    pp_wine_jit_region_t received[FAKE_FORK_POOL_CAPACITY];
    PP_CHECK_EQUAL(copy(received, FAKE_FORK_POOL_CAPACITY), 0);
    PP_CHECK_EQUAL(dlclose(module), 0);
    stop_host();
}

// pp_shutdown refuses while a session runs, which it could not stop afterwards, and leaves the
// host and the session as they were; once the session stopped, the host stops.
static void shutdown_refused_while_a_session_runs(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=wait\0");
    PP_CHECK_EQUAL(pp_shutdown(), PP_E_BUSY);
    PP_CHECK(strstr(pp_last_error(), "pp_session_stop") != NULL);
    const uint64_t process = launch(1U, PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_E_BUSY);
    check_state(process, PP_PROCESS_RUNNING, 0U);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    (void)wait_for_event(PP_EVENT_SESSION_ENDED);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// pp_shutdown after a session that ended by itself first collects it, as pp_session_stop would.
// Here the runtime keeps a copy of the output's write end, so the reader of the output never sees
// its end, and pp_shutdown stops it once the stop's wait is over: the program's lines, the last
// one without a line feed too, its exit event and the session's end all arrive before
// pp_shutdown returns.
static void shutdown_collects_a_session_that_ended(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=kept_output\0");
    const uint64_t process = launch(1U, PP_OK);
    // The fake's server ends after its process, and the session ends with it.
    for (int round = 0; round < 60000 && pp_session_is_active(); round++) {
        pp_sleep_milliseconds(1);
    }
    PP_CHECK(!pp_session_is_active());
    pp_session_set_stop_wait(200U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.event_count, 3U);
    PP_CHECK_EQUAL(s_seen.events[1].kind, PP_EVENT_PROCESS_EXITED);
    PP_CHECK_EQUAL(s_seen.events[1].code, FAKE_FORK_EXIT_CODE);
    PP_CHECK_EQUAL(s_seen.events[2].kind, PP_EVENT_SESSION_ENDED);
    PP_CHECK_EQUAL(s_seen.events[2].code, PP_OK);
    // Six lines of output, one of errors and two of the runtime, all before the exit event.
    PP_CHECK_EQUAL(s_seen.line_count, 9U);
    PP_CHECK_EQUAL(s_seen.lines_before[1], s_seen.line_count);
    bool last_line = false;
    for (uint32_t index = 0U; index < s_seen.line_count; index++) {
        if (strcmp(s_seen.lines[index], "last line") == 0) {
            last_line = true;
        }
    }
    PP_CHECK(last_line);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    check_state(process, PP_PROCESS_EXITED, FAKE_FORK_EXIT_CODE);
}

// A start whose runtime cannot be loaded counts as a session that ran: its end is reported with
// PP_E_IO, and a start with a runtime that loads is refused afterwards.
static void load_failure_counts_as_run(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    PP_CHECK_EQUAL(unlink(fixture.library), 0);
    FILE *file = fopen(fixture.library, "w");
    PP_CHECK(file != NULL);
    PP_CHECK(fputs("not a library\n", file) >= 0);
    PP_CHECK_EQUAL(fclose(file), 0);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    const pp_session_config_t config = session_config(&fixture, NULL);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_IO);
    PP_CHECK_EQUAL(wait_for_event(PP_EVENT_SESSION_ENDED).code, PP_E_IO);
    PP_CHECK_EQUAL(unlink(fixture.library), 0);
    PP_CHECK_EQUAL(symlink(FAKE_FORK_PATH, fixture.library), 0);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_SESSION_EXISTS);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A configuration that is wrong fails with its code and leaves the launch's session unused.
static void configuration_checks(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    PP_CHECK_EQUAL(pp_session_start(NULL), PP_E_INVALID_ARGUMENT);
    pp_session_config_t config = session_config(&fixture, NULL);
    config.struct_size = 4U;
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_INVALID_ARGUMENT);
    config = session_config(&fixture, NULL);
    config.architecture = 0U;
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_INVALID_ARGUMENT);
    config.architecture = 7U;
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_INVALID_ARGUMENT);
    config = session_config(&fixture, NULL);
    config.prefix_folder = "relative/prefix";
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_INVALID_ARGUMENT);
    config.prefix_folder = "/nonexistent-paneport-prefix";
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_INVALID_ARGUMENT);
    config = session_config(&fixture, NULL);
    config.runtime_folder = fixture.prefix;
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_INVALID_ARGUMENT);
    static const char *const k_bad_environments[] = {
        "lower=1\0",
        "=value\0",
        "NO_EQUALS\0",
        "9NAME=1\0",
    };
    for (size_t index = 0U; index < sizeof k_bad_environments / sizeof k_bad_environments[0];
         index++) {
        config = session_config(&fixture, k_bad_environments[index]);
        PP_CHECK_EQUAL(pp_session_start(&config), PP_E_INVALID_ARGUMENT);
    }
    config = session_config(&fixture, "GOOD_NAME_1=value\0OTHER=\0");
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);
    stop_host();
}

// What the fake read of the session's folders, as its report says (fake_wine_fork.c).
static void fake_report(const fixture_t *fixture, char *report, size_t size) {
    void *module = dlopen(fixture->library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(module != NULL);
    void *symbol = dlsym(module, "fake_fork_session_report");
    PP_CHECK(symbol != NULL);
    const char *(*function)(void) = NULL;
    memcpy((void *)&function, (const void *)&symbol, sizeof function);
    PP_CHECK(snprintf(report, size, "%s", function()) > 0);
    PP_CHECK_EQUAL(dlclose(module), 0);
}

// What the fake read of USER in the session's environment (fake_wine_fork.c).
static void fake_user_report(const fixture_t *fixture, char *report, size_t size) {
    void *module = dlopen(fixture->library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(module != NULL);
    void *symbol = dlsym(module, "fake_fork_user_report");
    PP_CHECK(symbol != NULL);
    const char *(*function)(void) = NULL;
    memcpy((void *)&function, (const void *)&symbol, sizeof function);
    PP_CHECK(snprintf(report, size, "%s", function()) > 0);
    PP_CHECK_EQUAL(dlclose(module), 0);
}

// The session's environment holds USER=paneport, the user of the template prefix, when the caller
// gives none: for no environment at all, and beside the caller's other variables, which stay.
// The fork's set_home_dir takes the profile folder's name from it, and the device's account
// would name one that the template lacks.
static void session_sets_the_template_user(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, NULL);
    char report[128];
    fake_user_report(&fixture, report, sizeof report);
    PP_CHECK(strcmp(report, "count=1 value=paneport") == 0);
    stop_host();
}

static void session_keeps_the_callers_other_variables(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "FAKE_FORK_MODE=normal\0OTHER=1\0");
    char report[128];
    fake_user_report(&fixture, report, sizeof report);
    PP_CHECK(strcmp(report, "count=1 value=paneport") == 0);
    stop_host();
}

// A caller that names USER keeps its own, and the host adds no second one.
static void session_keeps_the_callers_user(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, "USER=tester\0");
    char report[128];
    fake_user_report(&fixture, report, sizeof report);
    PP_CHECK(strcmp(report, "count=1 value=tester") == 0);
    stop_host();
}

// What the fake read of the shader cache's variables in the session's environment.
static void fake_shader_report(const fixture_t *fixture, char *report, size_t size) {
    void *module = dlopen(fixture->library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(module != NULL);
    void *symbol = dlsym(module, "fake_fork_shader_report");
    PP_CHECK(symbol != NULL);
    const char *(*function)(void) = NULL;
    memcpy((void *)&function, (const void *)&symbol, sizeof function);
    PP_CHECK(snprintf(report, size, "%s", function()) > 0);
    PP_CHECK_EQUAL(dlclose(module), 0);
}

// Starts a session with the environment and the shader cache folder, and checks the fork's report.
static void check_shader_environment(const char *environment, const char *folder,
                                     const char *expected) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    pp_session_config_t config = session_config(&fixture, environment);
    config.shader_cache_folder = folder;
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);
    char report[PATH_MAX + 128];
    fake_shader_report(&fixture, report, sizeof report);
    PP_CHECK(strcmp(report, expected) == 0);
    stop_host();
}

// With a shader cache folder the session's environment holds DXMT_SHADER_CACHE=1 and the path.
static void session_sets_the_shader_cache(void) {
    check_shader_environment(NULL, "/var/cache/paneport/shaders",
                             "cache=1:1 path=1:/var/cache/paneport/shaders");
}

// Without one it holds DXMT_SHADER_CACHE=0 and no path.
static void session_turns_the_shader_cache_off(void) {
    check_shader_environment(NULL, NULL, "cache=1:0 path=0:-");
}

// So it does for a caller whose struct ends before the member.
static void session_takes_the_older_struct(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    pp_session_config_t config = session_config(&fixture, NULL);
    config.shader_cache_folder = "/var/cache/paneport/shaders";
    config.struct_size = (uint32_t)offsetof(pp_session_config_t, shader_cache_folder);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);
    char report[PATH_MAX + 128];
    fake_shader_report(&fixture, report, sizeof report);
    PP_CHECK(strcmp(report, "cache=1:0 path=0:-") == 0);
    stop_host();
}

// A title's environment never sets either variable: the host drops both entries.
static const char k_shader_block[] =
    "DXMT_SHADER_CACHE=1\0DXMT_SHADER_CACHE_PATH=/title\0OTHER=1\0";

static void session_drops_the_callers_shader_variables(void) {
    check_shader_environment(k_shader_block, NULL, "cache=1:0 path=0:-");
}

static void session_replaces_shader_variables(void) {
    check_shader_environment(k_shader_block, "/var/cache/paneport/shaders",
                             "cache=1:1 path=1:/var/cache/paneport/shaders");
}

// A shader cache folder that is relative or too long fails the start, before a session runs.
static void session_refuses_a_bad_shader_cache_folder(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    pp_session_config_t config = session_config(&fixture, NULL);
    config.shader_cache_folder = "relative/shaders";
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_INVALID_ARGUMENT);
    char long_folder[PATH_MAX + 2];
    memset(long_folder, 'a', sizeof long_folder - 1U);
    long_folder[0] = '/';
    long_folder[sizeof long_folder - 1U] = '\0';
    config.shader_cache_folder = long_folder;
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_INVALID_ARGUMENT);
    config.shader_cache_folder = "/var/cache/paneport/shaders";
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);
    stop_host();
}

// A runtime folder that is a Wine install gives the fork the install layout and no folder: the
// fork finds them from the path of its own library.
static void install_layout_names_no_folder(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    start_session(&fixture, NULL);
    char report[2048];
    fake_report(&fixture, report, sizeof report);
    PP_CHECK(strcmp(report, "layout=0 arch=1 pe=- unix=- nls=-") == 0);
    stop_host();
}

// A session of 32-bit programs starts as any other, and the fork hears of the architecture.
static void architecture_reaches_the_runtime(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    pp_session_config_t config = session_config(&fixture, NULL);
    config.architecture = PP_ARCHITECTURE_I686;
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);
    char report[2048];
    fake_report(&fixture, report, sizeof report);
    PP_CHECK(strcmp(report, "layout=0 arch=2 pe=- unix=- nls=-") == 0);
    stop_host();
}

// A runtime folder with a Frameworks/ folder beside it that holds wine_ntdll.framework gives the
// fork the framework layout, also when the runtime folder holds the install layout's library
// too, and names the three folders: the runtime folder itself, the frameworks and the NLS files.
static void framework_layout_names_the_folders(void) {
    fixture_t fixture;
    make_framework_fixture(&fixture);
    start_host();
    start_session(&fixture, NULL);
    char report[2048];
    fake_report(&fixture, report, sizeof report);
    char expected[2048];
    PP_CHECK(snprintf(expected, sizeof expected,
                      "layout=1 arch=1 pe=%s unix=%s/Frameworks nls=%s/nls", fixture.runtime,
                      fixture.root, fixture.runtime) > 0);
    PP_CHECK(strcmp(report, expected) == 0);
    stop_host();
}

// Slashes at the end of the runtime folder change nothing.
static void runtime_folder_may_end_in_slashes(void) {
    fixture_t fixture;
    make_framework_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    char folder[PATH_MAX];
    PP_CHECK(snprintf(folder, sizeof folder, "%s//", fixture.runtime) > 0);
    pp_session_config_t config = session_config(&fixture, NULL);
    config.runtime_folder = folder;
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);
    char report[2048];
    fake_report(&fixture, report, sizeof report);
    char expected[2048];
    PP_CHECK(snprintf(expected, sizeof expected,
                      "layout=1 arch=1 pe=%s unix=%s/Frameworks nls=%s/nls", fixture.runtime,
                      fixture.root, fixture.runtime) > 0);
    PP_CHECK(strcmp(report, expected) == 0);
    stop_host();
}

static void *start_elsewhere(void *argument) {
    const fixture_t *fixture = argument;
    const pp_session_config_t config = session_config(fixture, NULL);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_E_WRONG_THREAD);
    PP_CHECK_EQUAL(pp_session_stop(), PP_E_WRONG_THREAD);
    return NULL;
}

// Whether the host logged a line about a thread class with exactly this text. The caller holds the
// mutex.
static bool class_line_seen(const char *text) {
    for (uint32_t index = 0U; index < s_seen.class_line_count; index++) {
        if (strcmp(s_seen.class_lines[index], text) == 0) {
            return true;
        }
    }
    return false;
}

// The server's thread and the process's first thread get the class of their roles, as the system
// reports them to the threads themselves, and the host says so in one line for each role (S6.6.4).
// The fake process marks itself as a guest thread, as every thread of the fork does. A thread that
// is made takes the class of the thread that makes it, so the test lowers its own class to the
// lowest before it starts the session: the classes that the two threads then read can only be the
// ones that the host gave them. The test's own class comes back once they are read.
static void threads_get_their_classes(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    qos_class_t own_class = QOS_CLASS_UNSPECIFIED;
    int own_priority = 0;
    PP_CHECK_EQUAL(pthread_get_qos_class_np(pthread_self(), &own_class, &own_priority), 0);
    PP_CHECK_EQUAL(pthread_set_qos_class_self_np(QOS_CLASS_BACKGROUND, 0), 0);
    start_session(&fixture, "FAKE_FORK_MODE=wait\0");
    const uint64_t process = launch(0U, PP_OK);
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_server_qos"), QOS_CLASS_USER_INTERACTIVE);
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_guest_qos"), QOS_CLASS_USER_INITIATED);
    // A thread that had no class goes back to the default one, the nearest that can be set.
    const qos_class_t restored = own_class == QOS_CLASS_UNSPECIFIED ? QOS_CLASS_DEFAULT : own_class;
    PP_CHECK_EQUAL(pthread_set_qos_class_self_np(restored, own_priority), 0);
    PP_CHECK_EQUAL(pp_process_terminate(process, 0U), PP_OK);
    (void)wait_for_event(PP_EVENT_PROCESS_EXITED);
    settle();
    (void)pthread_mutex_lock(&s_seen.mutex);
    PP_CHECK_EQUAL(s_seen.class_line_count, 2U);
    const bool server_line = class_line_seen(WINESERVER_CLASS_LINE);
    const bool guest_line = class_line_seen(GUEST_CLASS_LINE);
    (void)pthread_mutex_unlock(&s_seen.mutex);
    PP_CHECK(server_line);
    PP_CHECK(guest_line);
    stop_host();
}

// Starting and stopping run on the main thread only.
static void wrong_thread(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    pp_join_thread(pp_start_thread(start_elsewhere, &fixture));
    PP_CHECK_EQUAL(pp_session_stop(), PP_E_NO_SESSION);
    start_session(&fixture, NULL);
    stop_host();
}

int main(int argc, char **argv) {
    static const pp_test_case_t k_cases[] = {
        {"start_needs_host_and_jit", start_needs_host_and_jit},
        {"fork_receives_the_bridge", fork_receives_the_bridge},
        {"events_arrive_on_event_thread", events_arrive_on_event_thread},
        {"output_lines_arrive_before_the_exit", output_lines_arrive_before_the_exit},
        {"second_session_refused", second_session_refused},
        {"replaced_handler_fails_session", replaced_handler_fails_session},
        {"launch_check_fails_the_session", launch_check_fails_the_session},
        {"launch_check_fails_a_quick_program", launch_check_fails_a_quick_program},
        {"session_start_check_covers_sigusr1", session_start_check_covers_sigusr1},
        {"launch_check_covers_sigusr1", launch_check_covers_sigusr1},
        {"started_hook_runs_before_check", started_hook_runs_before_check},
        {"runtime_refusal_fails_session", runtime_refusal_fails_session},
        {"launch_needs_a_session", launch_needs_a_session},
        {"terminate_sets_the_exit_code", terminate_sets_the_exit_code},
        {"get_state_asks_the_fork", get_state_asks_the_fork},
        {"stop_ends_a_running_process", stop_ends_a_running_process},
        {"stop_during_a_launch", stop_during_a_launch},
        {"stop_counts_an_unreported_end", stop_counts_an_unreported_end},
        {"stop_wakes_a_reader_without_an_end", stop_wakes_a_reader_without_an_end},
        {"failed_start_is_reported", failed_start_is_reported},
        {"launch_refusal_is_reported", launch_refusal_is_reported},
        {"working_folder_is_the_install_folder", working_folder_is_the_install_folder},
        {"working_folder_takes_both_slashes", working_folder_takes_both_slashes},
        {"working_folder_follows_a_link_inside", working_folder_follows_a_link_inside},
        {"working_folder_is_checked", working_folder_is_checked},
        {"refusal_overrides_a_reported_exit", refusal_overrides_a_reported_exit},
        {"refusal_overrides_a_reported_exit_captured", refusal_overrides_a_reported_exit_captured},
        {"shutdown_refused_while_a_launch_runs", shutdown_refused_while_a_launch_runs},
        {"stop_waits_for_a_launch_in_the_runtime", stop_waits_for_a_launch_in_the_runtime},
        {"quick_program_still_started", quick_program_still_started},
        {"a_flood_of_lines_loses_none", a_flood_of_lines_loses_none},
        {"exit_waits_for_the_last_line", exit_waits_for_the_last_line},
        {"four_threads_at_most", four_threads_at_most},
        {"stopping_session_gets_no_thread", stopping_session_gets_no_thread},
        {"unfinished_start_fails_the_launch", unfinished_start_fails_the_launch},
        {"late_start_check_ends_the_process", late_start_check_ends_the_process},
        {"other_process_changes_nothing", other_process_changes_nothing},
        {"start_accepts_the_providers_ready_state", start_accepts_the_providers_ready_state},
        {"session_fixes_the_memory_it_reports", session_fixes_the_memory_it_reports},
        {"fork_reads_the_memory_it_reports", fork_reads_the_memory_it_reports},
        {"fork_reports_presents_into_the_ring", fork_reports_presents_into_the_ring},
        {"fork_receives_the_pools_regions", fork_receives_the_pools_regions},
        {"fork_receives_no_region_without_a_pool", fork_receives_no_region_without_a_pool},
        {"shutdown_refused_while_a_session_runs", shutdown_refused_while_a_session_runs},
        {"shutdown_collects_a_session_that_ended", shutdown_collects_a_session_that_ended},
        {"load_failure_counts_as_run", load_failure_counts_as_run},
        {"configuration_checks", configuration_checks},
        {"session_sets_the_template_user", session_sets_the_template_user},
        {"session_keeps_the_callers_other_variables", session_keeps_the_callers_other_variables},
        {"session_keeps_the_callers_user", session_keeps_the_callers_user},
        {"session_sets_the_shader_cache", session_sets_the_shader_cache},
        {"session_turns_the_shader_cache_off", session_turns_the_shader_cache_off},
        {"session_takes_the_older_struct", session_takes_the_older_struct},
        {"session_replaces_shader_variables", session_replaces_shader_variables},
        {"session_drops_the_callers_shader_variables", session_drops_the_callers_shader_variables},
        {"session_refuses_a_bad_shader_cache_folder", session_refuses_a_bad_shader_cache_folder},
        {"install_layout_names_no_folder", install_layout_names_no_folder},
        {"architecture_reaches_the_runtime", architecture_reaches_the_runtime},
        {"framework_layout_names_the_folders", framework_layout_names_the_folders},
        {"runtime_folder_may_end_in_slashes", runtime_folder_may_end_in_slashes},
        {"threads_get_their_classes", threads_get_their_classes},
        {"wrong_thread", wrong_thread},
    };
    return pp_run_case(argc, argv, k_cases, PP_CASE_COUNT(k_cases));
}
