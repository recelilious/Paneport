// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S8.1.4: a session whose programs start other programs, against the fake of the Wine fork's Unix
// library in fake_wine_fork.c. The launched program plays a launcher: in the fake's mode launcher
// the session goes on after its end, and the test registers, starts and ends the other processes
// through the fake, as the fork does. The cases check each process's handle, parent and state, the
// order of the events and of the launched program's lines, a table that is full, the stop and the
// session's own end while processes run, an end that the host begins without waiting for it, the
// processes that were left behind, and what the session and the launch tell the fork of the title's
// programs.

#include <dlfcn.h>
#include <errno.h>
#include <limits.h>
#include <pthread.h>
#include <signal.h>
#include <stdatomic.h>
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
#include "paneport/host.h"
#include "paneport/session.h"
#include "paneport/testing.h"
#include "paneport/wine_bridge.h"
#include "pp_check.h"
#include "process_table.h"
#include "test_support.h"
#include "wine_session.h"

#ifndef FAKE_FORK_PATH
#error "CMake passes the path of the fake fork's module as FAKE_FORK_PATH."
#endif

// The environments of the fake's modes.
#define LAUNCHER "FAKE_FORK_MODE=launcher\0"
#define LAUNCHER_SILENT "FAKE_FORK_MODE=launcher_silent\0"
#define LATE_PROCESS "FAKE_FORK_MODE=late_process\0"
#define DOCK_HOST "FAKE_FORK_MODE=dock_host\0"
#define SILENT_EXIT "FAKE_FORK_MODE=silent_exit\0"

// Every process that ends with a code other than 0 is a warning, so a full table gives 128.
enum { MAX_ENTRIES = 512, TEXT_SIZE = 256, MAX_WARNINGS = 256 };

// The kind of the marker event with which settle() waits for what was posted before it.
#define MARKER_EVENT 99U

// What the session must not take for an end that waits for nothing, in milliseconds: well below
// the 30 s for which the host waits for an output, and enough for a slow runner.
#define SOON 15000

// What a callback delivered: an event, or a line of the launched program's output.
typedef struct entry_t {
    bool is_line;
    pp_event_t event;
    uint64_t process;
    uint32_t flags;
    char text[TEXT_SIZE];
} entry_t;

// What the callbacks saw, in their order, without the marker events, and the host's own warnings.
static struct {
    pthread_mutex_t mutex;
    pthread_cond_t changed;
    entry_t entries[MAX_ENTRIES];
    uint32_t count;
    uint32_t markers;
    char warnings[MAX_WARNINGS][TEXT_SIZE];
    uint32_t warning_count;
} s_seen = {
    .mutex = PTHREAD_MUTEX_INITIALIZER,
    .changed = PTHREAD_COND_INITIALIZER,
};

static void record_event(const pp_event_t *event, void *user_data) {
    (void)user_data;
    (void)pthread_mutex_lock(&s_seen.mutex);
    if (event->kind == MARKER_EVENT) {
        s_seen.markers++;
    } else if (s_seen.count < (uint32_t)MAX_ENTRIES) {
        s_seen.entries[s_seen.count].event = *event;
        s_seen.count++;
    }
    (void)pthread_cond_broadcast(&s_seen.changed);
    (void)pthread_mutex_unlock(&s_seen.mutex);
}

static void record_line(const pp_log_line_t *line, void *user_data) {
    (void)user_data;
    (void)pthread_mutex_lock(&s_seen.mutex);
    if (line->source == PP_LOG_SOURCE_GUEST_OUTPUT && s_seen.count < (uint32_t)MAX_ENTRIES) {
        entry_t *entry = &s_seen.entries[s_seen.count];
        entry->is_line = true;
        entry->process = line->process;
        entry->flags = line->flags;
        (void)snprintf(entry->text, sizeof entry->text, "%s", line->text);
        s_seen.count++;
    } else if (line->source == PP_LOG_SOURCE_HOST && line->level == PP_LOG_WARNING &&
               s_seen.warning_count < (uint32_t)MAX_WARNINGS) {
        (void)snprintf(s_seen.warnings[s_seen.warning_count], TEXT_SIZE, "%s", line->text);
        s_seen.warning_count++;
    }
    (void)pthread_cond_broadcast(&s_seen.changed);
    (void)pthread_mutex_unlock(&s_seen.mutex);
}

// Waits up to a minute until at least count events and lines arrived.
static void wait_for(uint32_t count) {
    struct timespec until;
    (void)clock_gettime(CLOCK_REALTIME, &until);
    until.tv_sec += 60;
    (void)pthread_mutex_lock(&s_seen.mutex);
    while (s_seen.count < count) {
        if (pthread_cond_timedwait(&s_seen.changed, &s_seen.mutex, &until) == ETIMEDOUT) {
            break;
        }
    }
    const uint32_t found = s_seen.count;
    (void)pthread_mutex_unlock(&s_seen.mutex);
    if (found < count) {
        pp_check_failed(__FILE__, __LINE__, "the events and lines arrived within a minute");
    }
}

// Waits until every event and line posted before the call has arrived, and checks that there are
// count of them.
static void settle_at(uint32_t count) {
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
    const uint32_t found = s_seen.count;
    (void)pthread_mutex_unlock(&s_seen.mutex);
    PP_CHECK_EQUAL(markers, expected);
    PP_CHECK_EQUAL(found, count);
}

static entry_t entry_at(uint32_t place) {
    (void)pthread_mutex_lock(&s_seen.mutex);
    const uint32_t count = s_seen.count;
    const entry_t entry = s_seen.entries[place];
    (void)pthread_mutex_unlock(&s_seen.mutex);
    PP_CHECK(place < count);
    return entry;
}

// Checks that the entry is an event about the process, which parent started and which has the role.
static void check_event_of(uint32_t role, uint32_t place, uint32_t kind, uint64_t process,
                           uint64_t parent, int64_t code) {
    const entry_t entry = entry_at(place);
    PP_CHECK(!entry.is_line);
    PP_CHECK_EQUAL(entry.event.struct_size, sizeof(pp_event_t));
    PP_CHECK_EQUAL(entry.event.kind, kind);
    PP_CHECK_EQUAL(entry.event.handle, process);
    PP_CHECK_EQUAL(entry.event.parent, parent);
    PP_CHECK_EQUAL(entry.event.code, code);
    PP_CHECK_EQUAL(entry.event.left_behind, 0U);
    PP_CHECK_EQUAL(entry.event.role, role);
}

// The same for a program of the title.
static void check_event(uint32_t place, uint32_t kind, uint64_t process, uint64_t parent,
                        int64_t code) {
    check_event_of(PP_PROGRAM_TITLE, place, kind, process, parent, code);
}

// Checks that the entry is the session's end, after which nothing comes.
static void check_session_end(uint32_t place, pp_status_t code, uint32_t left_behind) {
    const entry_t entry = entry_at(place);
    PP_CHECK(!entry.is_line);
    PP_CHECK_EQUAL(entry.event.kind, PP_EVENT_SESSION_ENDED);
    PP_CHECK_EQUAL(entry.event.handle, 0U);
    PP_CHECK_EQUAL(entry.event.parent, 0U);
    PP_CHECK_EQUAL(entry.event.code, code);
    PP_CHECK_EQUAL(entry.event.left_behind, left_behind);
    PP_CHECK_EQUAL(entry.event.role, 0U);
    settle_at(place + 1U);
}

// Checks that the entry is a line of the launched program's output.
static void check_line(uint32_t place, uint64_t launched, const char *text, uint32_t flags) {
    const entry_t entry = entry_at(place);
    PP_CHECK(entry.is_line);
    PP_CHECK_EQUAL(entry.process, launched);
    PP_CHECK_TEXT(entry.text, text);
    PP_CHECK_EQUAL(entry.flags, flags);
}

// Returns how many of the host's warnings hold the text.
static uint32_t count_warnings(const char *text) {
    uint32_t found = 0U;
    (void)pthread_mutex_lock(&s_seen.mutex);
    for (uint32_t index = 0U; index < s_seen.warning_count; index++) {
        if (strstr(s_seen.warnings[index], text) != NULL) {
            found++;
        }
    }
    (void)pthread_mutex_unlock(&s_seen.mutex);
    return found;
}

// --- The fake of the Wine fork ----------------------------------------------------------------

// A session against the fake: its folders, the fake's functions of fake_wine_fork_exports.h, and
// the launched program.
typedef struct fixture_t {
    char runtime[PATH_MAX];
    char prefix[PATH_MAX];
    char library[PATH_MAX];
    int (*register_process)(uint64_t parent, uint32_t role, uint64_t *process);
    int (*start_process)(uint64_t process);
    int (*end_process)(uint64_t process, uint32_t exit_code);
    int (*leave_process)(uint64_t process);
    int (*refuse_ends)(uint32_t calls, int ended);
    int (*launched_ended)(void);
    int (*end_session)(void);
    int (*write_output)(const char *text);
    int (*close_output)(void);
    int (*late_process_status)(void);
    const char *(*policy_report)(void);
    int (*launch_kind)(void);
    int (*launches)(void);
    int (*stops)(void);
    int (*reached_gate)(void);
    int (*open_gate)(void);
    uint64_t launched;
} fixture_t;

// A runtime folder whose ntdll.so is the fake, and a prefix, as test_session.c makes them.
static void make_fixture(fixture_t *fixture) {
    memset(fixture, 0, sizeof *fixture);
    pp_make_folder(fixture->runtime, sizeof fixture->runtime);
    pp_make_folder(fixture->prefix, sizeof fixture->prefix);
    static const char *const k_folders[] = {"lib", "lib/wine", "lib/wine/aarch64-unix"};
    for (size_t index = 0U; index < sizeof k_folders / sizeof k_folders[0]; index++) {
        char path[PATH_MAX];
        PP_CHECK(snprintf(path, sizeof path, "%s/%s", fixture->runtime, k_folders[index]) > 0);
        PP_CHECK_EQUAL(mkdir(path, 0755), 0);
    }
    PP_CHECK(snprintf(fixture->library, sizeof fixture->library, "%s/%s", fixture->runtime,
                      PP_WINE_INSTALL_LIBRARY_PATH) > 0);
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
        .program = "C:\\tests\\launcher.exe",
    };
    return config;
}

// Finds a function of the loaded fake; function points at the pointer that receives it.
static void find_function(void *module, const char *name, void *function) {
    void *symbol = dlsym(module, name);
    PP_CHECK(symbol != NULL);
    memcpy(function, (const void *)&symbol, sizeof symbol);
}

// Starts the session, which loads the fake, and finds the fake's functions.
static void start_session(fixture_t *fixture, const pp_session_config_t *config) {
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    PP_CHECK_EQUAL(pp_session_start(config), PP_OK);
    void *module = dlopen(fixture->library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(module != NULL);
    find_function(module, "fake_fork_register_process", (void *)&fixture->register_process);
    find_function(module, "fake_fork_start_process", (void *)&fixture->start_process);
    find_function(module, "fake_fork_end_process", (void *)&fixture->end_process);
    find_function(module, "fake_fork_leave_process", (void *)&fixture->leave_process);
    find_function(module, "fake_fork_refuse_ends", (void *)&fixture->refuse_ends);
    find_function(module, "fake_fork_launched_ended", (void *)&fixture->launched_ended);
    find_function(module, "fake_fork_end_session", (void *)&fixture->end_session);
    find_function(module, "fake_fork_write_output", (void *)&fixture->write_output);
    find_function(module, "fake_fork_close_output", (void *)&fixture->close_output);
    find_function(module, "fake_fork_late_process_status", (void *)&fixture->late_process_status);
    find_function(module, "fake_fork_policy_report", (void *)&fixture->policy_report);
    find_function(module, "fake_fork_launch_kind", (void *)&fixture->launch_kind);
    find_function(module, "fake_fork_launches", (void *)&fixture->launches);
    find_function(module, "fake_fork_stops", (void *)&fixture->stops);
    find_function(module, "fake_fork_reached_gate", (void *)&fixture->reached_gate);
    find_function(module, "fake_fork_open_gate", (void *)&fixture->open_gate);
    // The host keeps the module loaded.
    PP_CHECK_EQUAL(dlclose(module), 0);
}

static void start_host(void) {
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_set_event_callback(record_event, NULL), PP_OK);
    PP_CHECK_EQUAL(pp_set_log_callback(record_line, NULL), PP_OK);
}

// Starts the host and a session, and launches the launcher, or the Dock host in the mode of that
// name. Its start is the first event.
static void begin(fixture_t *fixture, const char *environment, uint8_t capture_output) {
    make_fixture(fixture);
    start_host();
    const pp_session_config_t session = session_config(fixture, environment);
    start_session(fixture, &session);
    pp_process_config_t launch = process_config(capture_output);
    if (strcmp(environment, DOCK_HOST) == 0) {
        launch.kind = PP_PROGRAM_DOCK_HOST;
    }
    PP_CHECK_EQUAL(pp_process_launch(&launch, &fixture->launched), PP_OK);
    wait_for(1U);
    check_event_of(launch.kind, 0U, PP_EVENT_PROCESS_STARTED, fixture->launched, 0U, 0);
}

// Has the launcher end with the exit code, and waits until the runtime reported it.
static void end_launcher(const fixture_t *fixture, uint32_t exit_code) {
    PP_CHECK_EQUAL(pp_process_terminate(fixture->launched, exit_code), PP_OK);
    PP_CHECK_EQUAL(fixture->launched_ended(), 1);
}

static uint64_t register_child(const fixture_t *fixture, uint64_t parent) {
    uint64_t process = 0U;
    PP_CHECK_EQUAL(fixture->register_process(parent, PP_WINE_ROLE_TITLE, &process), PP_WINE_OK);
    PP_CHECK(process != 0U);
    return process;
}

// Asks for another program of the title, and returns the status of the bridge.
static int try_to_register(const fixture_t *fixture, uint64_t parent, uint64_t *process) {
    return fixture->register_process(parent, PP_WINE_ROLE_TITLE, process);
}

static uint64_t start_child(const fixture_t *fixture, uint64_t parent) {
    const uint64_t process = register_child(fixture, parent);
    PP_CHECK_EQUAL(fixture->start_process(process), 1);
    return process;
}

static void check_state(uint64_t process, uint32_t state, uint32_t exit_code) {
    pp_process_state_t read = {.struct_size = (uint32_t)sizeof(pp_process_state_t)};
    PP_CHECK_EQUAL(pp_process_get_state(process, &read), PP_OK);
    PP_CHECK_EQUAL(read.state, state);
    PP_CHECK_EQUAL(read.exit_code, exit_code);
}

static void check_unknown(uint64_t process) {
    pp_process_state_t read = {.struct_size = (uint32_t)sizeof(pp_process_state_t)};
    PP_CHECK_EQUAL(pp_process_get_state(process, &read), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_process_terminate(process, 1U), PP_E_INVALID_ARGUMENT);
}

// Stops the session, if it still runs, and the host.
static void finish(void) {
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static struct timespec now(void) {
    struct timespec time;
    PP_CHECK_EQUAL(clock_gettime(CLOCK_MONOTONIC, &time), 0);
    return time;
}

// --- Handles, parents and states --------------------------------------------------------------

// A process that another one starts has a handle and a state of its own, and its events name the
// process that started it, also a child of a child. The launched program's name none.
static void child_has_a_handle_and_a_parent(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    const uint64_t launched = fixture.launched;
    const uint64_t child = register_child(&fixture, launched);
    PP_CHECK(child != launched);
    check_state(child, PP_PROCESS_STARTING, 0U);
    settle_at(1U);
    PP_CHECK_EQUAL(fixture.start_process(child), 1);
    check_state(child, PP_PROCESS_RUNNING, 0U);
    const uint64_t grandchild = start_child(&fixture, child);
    PP_CHECK(grandchild != child);
    PP_CHECK(grandchild != launched);
    PP_CHECK_EQUAL(fixture.end_process(grandchild, 5U), 1);
    settle_at(4U);
    check_event(1U, PP_EVENT_PROCESS_STARTED, child, launched, 0);
    check_event(2U, PP_EVENT_PROCESS_STARTED, grandchild, child, 0);
    check_event(3U, PP_EVENT_PROCESS_EXITED, grandchild, child, 5);
    check_state(grandchild, PP_PROCESS_EXITED, 5U);
    check_state(child, PP_PROCESS_RUNNING, 0U);
    check_state(launched, PP_PROCESS_RUNNING, 0U);
    check_unknown(0U);
    check_unknown(grandchild + 1U);
    end_launcher(&fixture, 4U);
    settle_at(5U);
    check_event(4U, PP_EVENT_PROCESS_EXITED, launched, 0U, 4);
    finish();
    // The records stay after the session.
    check_state(launched, PP_PROCESS_EXITED, 4U);
    check_state(child, PP_PROCESS_EXITED, FAKE_FORK_STOPPED_EXIT_CODE);
}

// Each event about a process says what the process is to the session: the launched program's as the
// launch did, and another one's as the runtime registered it. The runtime knows no other role, and
// a refusal gives no handle away.
static void events_carry_the_role(void) {
    fixture_t fixture;
    begin(&fixture, DOCK_HOST, 0U);
    const uint64_t launched = fixture.launched;
    const uint64_t title = start_child(&fixture, launched);
    uint64_t helper = 99U;
    PP_CHECK_EQUAL(fixture.register_process(title, PP_WINE_ROLE_HELPER + 1U, &helper),
                   PP_WINE_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(helper, 0U);
    PP_CHECK_EQUAL(fixture.register_process(title, PP_WINE_ROLE_HELPER, &helper), PP_WINE_OK);
    PP_CHECK_EQUAL(helper, title + 1U);
    PP_CHECK_EQUAL(fixture.start_process(helper), 1);
    PP_CHECK_EQUAL(fixture.end_process(helper, 5U), 1);
    PP_CHECK_EQUAL(fixture.end_process(title, 6U), 1);
    end_launcher(&fixture, 4U);
    settle_at(6U);
    check_event(1U, PP_EVENT_PROCESS_STARTED, title, launched, 0);
    check_event_of(PP_PROGRAM_HELPER, 2U, PP_EVENT_PROCESS_STARTED, helper, title, 0);
    check_event_of(PP_PROGRAM_HELPER, 3U, PP_EVENT_PROCESS_EXITED, helper, title, 5);
    check_event(4U, PP_EVENT_PROCESS_EXITED, title, launched, 6);
    check_event_of(PP_PROGRAM_DOCK_HOST, 5U, PP_EVENT_PROCESS_EXITED, launched, 0U, 4);
    finish();
}

// A process whose creation fails after the runtime registered it has a process-exited event alone.
static void child_that_never_starts(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    const uint64_t child = register_child(&fixture, fixture.launched);
    PP_CHECK_EQUAL(fixture.end_process(child, 1U), 1);
    settle_at(2U);
    check_event(1U, PP_EVENT_PROCESS_EXITED, child, fixture.launched, 1);
    check_state(child, PP_PROCESS_EXITED, 1U);
    finish();
}

// A report that the runtime should not make, a second end, a start after the end or one about a
// process that the host never gave a handle, changes nothing and posts no event.
static void needless_reports_change_nothing(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    const uint64_t child = start_child(&fixture, fixture.launched);
    PP_CHECK_EQUAL(fixture.end_process(child, 5U), 1);
    settle_at(3U);
    PP_CHECK_EQUAL(fixture.end_process(child, 6U), 0);
    PP_CHECK_EQUAL(fixture.start_process(child), 1);
    PP_CHECK_EQUAL(fixture.start_process(child + 1U), 0);
    PP_CHECK_EQUAL(fixture.end_process(child + 1U, 7U), 0);
    settle_at(3U);
    check_state(child, PP_PROCESS_EXITED, 5U);
    check_unknown(child + 1U);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    wait_for(5U);
    check_event(3U, PP_EVENT_PROCESS_EXITED, fixture.launched, 0U, FAKE_FORK_STOPPED_EXIT_CODE);
    check_session_end(4U, PP_OK, 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// Until the host has recorded a child's end, the runtime's query answers for the child too.
static void state_of_a_child_asks_the_fork(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER_SILENT, 0U);
    const uint64_t child = start_child(&fixture, fixture.launched);
    PP_CHECK_EQUAL(fixture.end_process(child, 21U), 1);
    settle_at(2U);
    check_state(child, PP_PROCESS_EXITED, 21U);
    finish();
}

// A child is terminated by its handle, and the program that started it goes on.
static void terminate_reaches_a_child(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    const uint64_t child = start_child(&fixture, fixture.launched);
    const uint64_t other = start_child(&fixture, fixture.launched);
    PP_CHECK_EQUAL(pp_process_terminate(child, 77U), PP_OK);
    settle_at(4U);
    check_event(3U, PP_EVENT_PROCESS_EXITED, child, fixture.launched, 77);
    check_state(child, PP_PROCESS_EXITED, 77U);
    check_state(other, PP_PROCESS_RUNNING, 0U);
    check_state(fixture.launched, PP_PROCESS_RUNNING, 0U);
    // It has ended already, so nothing happens.
    PP_CHECK_EQUAL(pp_process_terminate(child, 78U), PP_OK);
    settle_at(4U);
    check_state(child, PP_PROCESS_EXITED, 77U);
    finish();
}

// A child ends by itself after the host has looked at its record, and when the runtime is asked for
// the end, nothing is left of it: that is no failure, and the child keeps its own exit code.
static void terminate_meets_an_end(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    const uint64_t child = start_child(&fixture, fixture.launched);
    PP_CHECK_EQUAL(fixture.refuse_ends(1U, 1), 1);
    PP_CHECK_EQUAL(pp_process_terminate(child, 77U), PP_OK);
    settle_at(3U);
    check_event(2U, PP_EVENT_PROCESS_EXITED, child, fixture.launched, (int)FAKE_FORK_OWN_EXIT_CODE);
    check_state(child, PP_PROCESS_EXITED, FAKE_FORK_OWN_EXIT_CODE);
    finish();
}

// The host has made the record of a child, but the runtime does not have its handle yet: the host
// asks for the end again until the runtime knows the child.
static void terminate_asks_again(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    const uint64_t child = register_child(&fixture, fixture.launched);
    PP_CHECK_EQUAL(fixture.refuse_ends(3U, 0), 1);
    PP_CHECK_EQUAL(pp_process_terminate(child, 77U), PP_OK);
    settle_at(2U);
    check_event(1U, PP_EVENT_PROCESS_EXITED, child, fixture.launched, 77);
    check_state(child, PP_PROCESS_EXITED, 77U);
    finish();
}

// A runtime that never gets to know the child: the host gives up after a moment, says so, and the
// child goes on.
static void terminate_gives_up(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    const uint64_t child = start_child(&fixture, fixture.launched);
    PP_CHECK_EQUAL(fixture.refuse_ends(UINT32_MAX, 0), 1);
    PP_CHECK_EQUAL(pp_process_terminate(child, 77U), PP_E_SYSTEM);
    PP_CHECK(strstr(pp_last_error(), "refused to terminate the process") != NULL);
    settle_at(2U);
    check_state(child, PP_PROCESS_RUNNING, 0U);
    PP_CHECK_EQUAL(fixture.refuse_ends(0U, 0), 1);
    finish();
}

// --- The table of processes -------------------------------------------------------------------

// Registers children until the table is full, and returns the handle of the last.
static uint64_t fill_table(const fixture_t *fixture) {
    uint64_t last = 0U;
    for (uint32_t index = 1U; index < PP_PROCESS_TABLE_SIZE; index++) {
        last = register_child(fixture, fixture->launched);
    }
    return last;
}

// A table full of processes that have not ended refuses another one. Once a process has ended, a
// new one takes its record: the handle is new, and the old one names nothing any more.
static void full_table_refuses(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    const uint64_t last = fill_table(&fixture);
    uint64_t refused = 99U;
    PP_CHECK_EQUAL(try_to_register(&fixture, fixture.launched, &refused), PP_WINE_E_BUSY);
    PP_CHECK_EQUAL(refused, 0U);
    settle_at(1U);
    PP_CHECK_EQUAL(count_warnings("could not start another one"), 1U);
    const uint64_t first = last - 60U;
    const uint64_t second = last - 100U;
    PP_CHECK_EQUAL(fixture.end_process(first, 7U), 1);
    PP_CHECK_EQUAL(fixture.end_process(second, 8U), 1);
    check_state(first, PP_PROCESS_EXITED, 7U);
    const uint64_t added = register_child(&fixture, last);
    PP_CHECK_EQUAL(added, last + 1U);
    check_unknown(first);
    check_state(second, PP_PROCESS_EXITED, 8U);
    check_state(added, PP_PROCESS_STARTING, 0U);
    PP_CHECK_EQUAL(register_child(&fixture, added), last + 2U);
    check_unknown(second);
    PP_CHECK_EQUAL(try_to_register(&fixture, added, &refused), PP_WINE_E_BUSY);
    finish();
}

// The launched program's record stays, however many processes come and go after its end.
static void launched_program_stays_known(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    end_launcher(&fixture, 4U);
    for (uint32_t round = 0U; round < 150U; round++) {
        const uint64_t child = start_child(&fixture, fixture.launched);
        PP_CHECK_EQUAL(fixture.end_process(child, 0U), 1);
        settle_at(4U + (round * 2U));
    }
    check_state(fixture.launched, PP_PROCESS_EXITED, 4U);
    check_unknown(fixture.launched + 1U);
    PP_CHECK_EQUAL(pp_process_terminate(fixture.launched, 5U), PP_OK);
    finish();
}

// --- The order of events and lines ------------------------------------------------------------

// The launcher ends while the process that it started still starts: its process-exited event comes
// after the child's start.
static void launcher_waits_for_a_starting_child(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    const uint64_t launched = fixture.launched;
    const uint64_t child = register_child(&fixture, launched);
    end_launcher(&fixture, 4U);
    check_state(launched, PP_PROCESS_EXITED, 4U);
    settle_at(1U);
    PP_CHECK_EQUAL(fixture.start_process(child), 1);
    settle_at(3U);
    check_event(1U, PP_EVENT_PROCESS_STARTED, child, launched, 0);
    check_event(2U, PP_EVENT_PROCESS_EXITED, launched, 0U, 4);
    finish();
}

// The same when the child never starts, and the runtime's failed creation counts as a child for
// the launcher's output too: the event does not wait for the end of an output that stays open.
static void launcher_waits_for_a_failing_child(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 1U);
    const uint64_t launched = fixture.launched;
    const uint64_t child = register_child(&fixture, launched);
    end_launcher(&fixture, 4U);
    settle_at(1U);
    PP_CHECK_EQUAL(fixture.end_process(child, 1U), 1);
    wait_for(3U);
    check_event(1U, PP_EVENT_PROCESS_EXITED, child, launched, 1);
    check_event(2U, PP_EVENT_PROCESS_EXITED, launched, 0U, 4);
    PP_CHECK_EQUAL(fixture.close_output(), 1);
    finish();
}

// The launcher ends before the program that it started, which writes on into the same output. What
// the pipes hold at the launcher's end comes before its event, a line without its line break too,
// and what the other program writes comes after it. The session's end comes after all of it.
static void launcher_ends_before_its_child(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 1U);
    const uint64_t launched = fixture.launched;
    const uint64_t child = start_child(&fixture, launched);
    PP_CHECK_EQUAL(fixture.write_output("before the end\nthe beginning "), 1);
    end_launcher(&fixture, 4U);
    wait_for(5U);
    check_event(1U, PP_EVENT_PROCESS_STARTED, child, launched, 0);
    check_line(2U, launched, "before the end", 0U);
    check_line(3U, launched, "the beginning ", 0U);
    check_event(4U, PP_EVENT_PROCESS_EXITED, launched, 0U, 4);
    PP_CHECK_EQUAL(fixture.write_output("and the rest\nafter the end\n"), 1);
    wait_for(7U);
    check_line(5U, launched, "and the rest", PP_LOG_FLAG_CONTINUATION);
    check_line(6U, launched, "after the end", 0U);
    PP_CHECK_EQUAL(fixture.end_process(child, 6U), 1);
    settle_at(8U);
    check_event(7U, PP_EVENT_PROCESS_EXITED, child, launched, 6);
    // The last lines are still in the pipes, and a copy of the write end stays open.
    PP_CHECK_EQUAL(fixture.write_output("the last line\nwithout a break"), 1);
    PP_CHECK_EQUAL(fixture.end_session(), 1);
    wait_for(11U);
    check_line(8U, launched, "the last line", 0U);
    check_line(9U, launched, "without a break", 0U);
    check_session_end(10U, PP_OK, 0U);
    finish();
}

// A launcher's first child can come just after the runtime reported the launcher's end, on a thread
// that is still on its way out. Until then the event waits for the end of the output, as in a
// session of one program; from then on it does not.
static void first_child_after_the_launchers_end(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 1U);
    const uint64_t launched = fixture.launched;
    end_launcher(&fixture, 4U);
    PP_CHECK_EQUAL(fixture.write_output("the beginning"), 1);
    settle_at(1U);
    const uint64_t child = start_child(&fixture, launched);
    wait_for(4U);
    // The child's start and the line have no order between them.
    uint32_t start = 1U;
    if (entry_at(1U).is_line) {
        start = 2U;
    }
    check_event(start, PP_EVENT_PROCESS_STARTED, child, launched, 0);
    check_line(3U - start, launched, "the beginning", 0U);
    check_event(3U, PP_EVENT_PROCESS_EXITED, launched, 0U, 4);
    finish();
}

// --- The session's end ------------------------------------------------------------------------

// The stop ends every process of the session. It does not wait for an output that a process holds
// open, and the session-ended event comes last.
static void stop_ends_every_process(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 1U);
    const uint64_t launched = fixture.launched;
    const uint64_t child = start_child(&fixture, launched);
    const uint64_t starting = register_child(&fixture, child);
    const struct timespec start = now();
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK(pp_elapsed_milliseconds(&start) < SOON);
    wait_for(6U);
    // The launcher reports its end on a thread of its own, so its place among the three varies, and
    // the program that it started counts as ended before it only if it was not starting any more.
    uint32_t seen = 0U;
    for (uint32_t place = 2U; place < 5U; place++) {
        const entry_t entry = entry_at(place);
        PP_CHECK_EQUAL(entry.event.kind, PP_EVENT_PROCESS_EXITED);
        PP_CHECK_EQUAL(entry.event.code, FAKE_FORK_STOPPED_EXIT_CODE);
        if (entry.event.handle == launched) {
            PP_CHECK_EQUAL(entry.event.parent, 0U);
            seen |= 1U;
        } else if (entry.event.handle == child) {
            PP_CHECK_EQUAL(entry.event.parent, launched);
            seen |= 2U;
        } else {
            PP_CHECK_EQUAL(entry.event.handle, starting);
            PP_CHECK_EQUAL(entry.event.parent, child);
            seen |= 4U;
        }
    }
    PP_CHECK_EQUAL(seen, 7U);
    check_session_end(5U, PP_OK, 0U);
    PP_CHECK_EQUAL(count_warnings("counts as ended"), 0U);
    PP_CHECK_EQUAL(count_warnings("did not end with the session"), 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A process whose end the runtime never reported counts as ended with exit code 1 once the session
// was stopped, in the order of the handles.
static void stop_counts_unreported_ends(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER_SILENT, 0U);
    const uint64_t launched = fixture.launched;
    const uint64_t first = start_child(&fixture, launched);
    const uint64_t second = register_child(&fixture, first);
    end_launcher(&fixture, 4U);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    wait_for(6U);
    check_event(2U, PP_EVENT_PROCESS_EXITED, launched, 0U, 4);
    check_event(3U, PP_EVENT_PROCESS_EXITED, first, launched, 1);
    check_event(4U, PP_EVENT_PROCESS_EXITED, second, first, 1);
    check_session_end(5U, PP_OK, 0U);
    check_state(first, PP_PROCESS_EXITED, 1U);
    PP_CHECK_EQUAL(count_warnings("counts as ended"), 2U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A session that ends by itself says so without a stop, though the runtime owes the ends of two
// processes and a copy of the output stays open.
static void own_end_waits_for_nothing(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER_SILENT, 1U);
    const uint64_t launched = fixture.launched;
    const uint64_t child = start_child(&fixture, launched);
    const uint64_t starting = register_child(&fixture, launched);
    end_launcher(&fixture, 4U);
    settle_at(2U);
    const struct timespec start = now();
    PP_CHECK_EQUAL(fixture.end_session(), 1);
    wait_for(6U);
    PP_CHECK(pp_elapsed_milliseconds(&start) < SOON);
    check_event(2U, PP_EVENT_PROCESS_EXITED, child, launched, 1);
    check_event(3U, PP_EVENT_PROCESS_EXITED, starting, launched, 1);
    check_event(4U, PP_EVENT_PROCESS_EXITED, launched, 0U, 4);
    check_session_end(5U, PP_OK, 0U);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK(pp_elapsed_milliseconds(&start) < SOON);
    settle_at(6U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The session-ended event counts the processes that the runtime left behind, each once, the
// launched program too, and one whose record another process has taken since.
static void left_behind_processes_are_counted(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    const uint64_t launched = fixture.launched;
    const uint64_t gone = start_child(&fixture, launched);
    PP_CHECK_EQUAL(fixture.end_process(gone, 0U), 1);
    const uint64_t last = fill_table(&fixture);
    check_unknown(gone);
    PP_CHECK_EQUAL(fixture.leave_process(gone), 1);
    PP_CHECK_EQUAL(fixture.leave_process(last), 1);
    PP_CHECK_EQUAL(fixture.leave_process(launched), 1);
    PP_CHECK_EQUAL(fixture.leave_process(last), 1);
    // Handles that were never given out.
    PP_CHECK_EQUAL(fixture.leave_process(0U), 1);
    PP_CHECK_EQUAL(fixture.leave_process(last + 1U), 1);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    const uint32_t ends = PP_PROCESS_TABLE_SIZE;
    wait_for(4U + ends);
    check_session_end(3U + ends, PP_OK, 3U);
    PP_CHECK_EQUAL(count_warnings("was left behind"), 3U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The runtime can register a process only while the session runs, for a process that the host
// knows, and with room for the handle.
static void no_process_once_the_stop_began(void) {
    fixture_t fixture;
    begin(&fixture, LATE_PROCESS, 0U);
    PP_CHECK_EQUAL(try_to_register(&fixture, fixture.launched, NULL), PP_WINE_E_INVALID_ARGUMENT);
    uint64_t process = 99U;
    PP_CHECK_EQUAL(try_to_register(&fixture, 0U, &process), PP_WINE_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(process, 0U);
    PP_CHECK_EQUAL(try_to_register(&fixture, fixture.launched + 1U, &process),
                   PP_WINE_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(fixture.late_process_status(), 1);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(fixture.late_process_status(), PP_WINE_E_SYSTEM);
    PP_CHECK_EQUAL(try_to_register(&fixture, fixture.launched, &process), PP_WINE_E_SYSTEM);
    wait_for(3U);
    check_event(1U, PP_EVENT_PROCESS_EXITED, fixture.launched, 0U, FAKE_FORK_STOPPED_EXIT_CODE);
    check_session_end(2U, PP_OK, 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// --- An end that the host begins --------------------------------------------------------------

static void *run_begin_stop(void *argument) {
    pp_status_t *status = argument;
    *status = pp_session_begin_stop();
    return NULL;
}

// Begins the session's end on a thread of its own and returns what the call returned there. The
// thread has ended then, so the call waited for nothing that this thread has yet to do.
static pp_status_t begin_stop_elsewhere(void) {
    pp_status_t status = PP_E_SYSTEM;
    pp_join_thread(pp_start_thread(run_begin_stop, &status));
    return status;
}

// The end of a session that the host begins comes without a pp_session_stop: every process ends,
// and the session-ended event comes last, with the number of those that were left behind. The
// later stop finds nothing to do.
static void begun_end_needs_no_stop(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    const uint64_t launched = fixture.launched;
    const uint64_t child = start_child(&fixture, launched);
    PP_CHECK_EQUAL(fixture.leave_process(child), 1);
    const struct timespec start = now();
    PP_CHECK_EQUAL(begin_stop_elsewhere(), PP_OK);
    wait_for(5U);
    PP_CHECK(pp_elapsed_milliseconds(&start) < SOON);
    // The fake's server ends the other processes once the launcher reported its end.
    check_event(2U, PP_EVENT_PROCESS_EXITED, launched, 0U, FAKE_FORK_STOPPED_EXIT_CODE);
    check_event(3U, PP_EVENT_PROCESS_EXITED, child, launched, FAKE_FORK_STOPPED_EXIT_CODE);
    check_session_end(4U, PP_OK, 1U);
    PP_CHECK_EQUAL(count_warnings("counts as ended"), 0U);
    PP_CHECK_EQUAL(fixture.stops(), 1);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(fixture.stops(), 1);
    settle_at(5U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The same with one program, whose output stays open: its lines and its event come before the
// session's end, which waits for nothing else, and pp_shutdown needs no pp_session_stop either.
static void begun_end_of_one_program(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 1U);
    PP_CHECK_EQUAL(fixture.write_output("a line\nand its rest"), 1);
    const struct timespec start = now();
    PP_CHECK_EQUAL(begin_stop_elsewhere(), PP_OK);
    wait_for(5U);
    PP_CHECK(pp_elapsed_milliseconds(&start) < SOON);
    check_line(1U, fixture.launched, "a line", 0U);
    check_line(2U, fixture.launched, "and its rest", 0U);
    check_event(3U, PP_EVENT_PROCESS_EXITED, fixture.launched, 0U, FAKE_FORK_STOPPED_EXIT_CODE);
    check_session_end(4U, PP_OK, 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// A program whose end the runtime never reported does not hold back an end that the host began: it
// counts as ended with exit code 1.
static void begun_end_waits_for_no_report(void) {
    fixture_t fixture;
    begin(&fixture, SILENT_EXIT, 0U);
    PP_CHECK_EQUAL(begin_stop_elsewhere(), PP_OK);
    wait_for(3U);
    check_event(1U, PP_EVENT_PROCESS_EXITED, fixture.launched, 0U, 1);
    check_session_end(2U, PP_OK, 0U);
    PP_CHECK_EQUAL(count_warnings("counts as ended"), 1U);
    finish();
}

// The call returns while the Dock host still has its time. Until the Dock host ends, the session
// has not ended: no event says so and pp_shutdown refuses, but no program starts any more. A second
// call changes nothing, and the runtime does not hear of it.
static void dock_host_gets_its_time(void) {
    fixture_t fixture;
    begin(&fixture, DOCK_HOST, 0U);
    const uint64_t launched = fixture.launched;
    const uint64_t title = start_child(&fixture, launched);
    PP_CHECK_EQUAL(begin_stop_elsewhere(), PP_OK);
    PP_CHECK_EQUAL(fixture.reached_gate(), 1);
    wait_for(3U);
    check_event(2U, PP_EVENT_PROCESS_EXITED, title, launched, FAKE_FORK_STOPPED_EXIT_CODE);
    check_state(launched, PP_PROCESS_RUNNING, 0U);
    uint64_t late = 99U;
    PP_CHECK_EQUAL(try_to_register(&fixture, launched, &late), PP_WINE_E_SYSTEM);
    PP_CHECK_EQUAL(late, 0U);
    const pp_process_config_t launch = process_config(0U);
    PP_CHECK_EQUAL(pp_process_launch(&launch, &late), PP_E_NO_SESSION);
    PP_CHECK_EQUAL(begin_stop_elsewhere(), PP_OK);
    PP_CHECK_EQUAL(pp_session_begin_stop(), PP_OK);
    PP_CHECK_EQUAL(fixture.stops(), 1);
    PP_CHECK_EQUAL(pp_shutdown(), PP_E_BUSY);
    settle_at(3U);
    PP_CHECK_EQUAL(fixture.open_gate(), 1);
    wait_for(5U);
    check_event_of(PP_PROGRAM_DOCK_HOST, 3U, PP_EVENT_PROCESS_EXITED, launched, 0U,
                   FAKE_FORK_SIGN_OFF_EXIT_CODE);
    check_session_end(4U, PP_OK, 0U);
    finish();
}

// Opens the fake's gate a while after the Dock host reached it, and notes that it does.
typedef struct opener_t {
    const fixture_t *fixture;
    _Atomic(bool) opens;
} opener_t;

static void *open_later(void *argument) {
    opener_t *opener = argument;
    PP_CHECK_EQUAL(opener->fixture->reached_gate(), 1);
    const struct timespec pause = {.tv_sec = 0, .tv_nsec = 100000000};
    (void)nanosleep(&pause, NULL);
    atomic_store(&opener->opens, true);
    PP_CHECK_EQUAL(opener->fixture->open_gate(), 1);
    return NULL;
}

// Has the session end by a stop, alone or after pp_session_begin_stop: it returns once the Dock
// host has had its time, and every event was posted before that.
static void stop_waits_for_the_dock_host(bool begun) {
    fixture_t fixture;
    begin(&fixture, DOCK_HOST, 0U);
    opener_t opener = {.fixture = &fixture};
    atomic_init(&opener.opens, false);
    const pthread_t thread = pp_start_thread(open_later, &opener);
    if (begun) {
        PP_CHECK_EQUAL(pp_session_begin_stop(), PP_OK);
    }
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK(atomic_load(&opener.opens));
    check_state(fixture.launched, PP_PROCESS_EXITED, FAKE_FORK_SIGN_OFF_EXIT_CODE);
    settle_at(3U);
    check_event_of(PP_PROGRAM_DOCK_HOST, 1U, PP_EVENT_PROCESS_EXITED, fixture.launched, 0U,
                   FAKE_FORK_SIGN_OFF_EXIT_CODE);
    check_session_end(2U, PP_OK, 0U);
    pp_join_thread(thread);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void stop_alone_waits_for_the_dock_host(void) { stop_waits_for_the_dock_host(false); }

static void stop_after_a_begun_end_waits(void) { stop_waits_for_the_dock_host(true); }

// There is nothing to end before a session, and nothing left to do once it ended, by itself or by a
// stop: the runtime hears of no further end.
static void begin_stop_outside_a_running_session(void) {
    PP_CHECK_EQUAL(pp_session_begin_stop(), PP_E_NO_SESSION);
    PP_CHECK(strstr(pp_last_error(), "pp_session_begin_stop") != NULL);
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    end_launcher(&fixture, 4U);
    PP_CHECK_EQUAL(fixture.end_session(), 1);
    wait_for(3U);
    PP_CHECK_EQUAL(pp_session_begin_stop(), PP_OK);
    PP_CHECK_EQUAL(fixture.stops(), 0);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_session_begin_stop(), PP_OK);
    PP_CHECK_EQUAL(fixture.stops(), 0);
    check_session_end(2U, PP_OK, 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// Begins the session's end at a point inside another call, and keeps the answer.
static void begin_stop_inside(void *argument) {
    pp_status_t *status = argument;
    *status = begin_stop_elsewhere();
}

// While pp_session_start still runs, the call is refused and the session starts all the same. The
// caller can repeat it then.
static void begin_stop_during_the_start(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    pp_status_t status = PP_OK;
    pp_session_set_started_hook(begin_stop_inside, &status);
    const pp_session_config_t session = session_config(&fixture, LAUNCHER);
    start_session(&fixture, &session);
    pp_session_set_started_hook(NULL, NULL);
    PP_CHECK_EQUAL(status, PP_E_BUSY);
    PP_CHECK_EQUAL(fixture.stops(), 0);
    const pp_process_config_t launch = process_config(0U);
    PP_CHECK_EQUAL(pp_process_launch(&launch, &fixture.launched), PP_OK);
    PP_CHECK_EQUAL(begin_stop_elsewhere(), PP_OK);
    wait_for(3U);
    check_session_end(2U, PP_OK, 0U);
    finish();
}

// An end that begins during pp_process_launch, before the runtime heard of the program, refuses the
// launch: the program counts as ended with exit code 1, and the session ends after it.
static void begin_stop_during_a_launch(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    const pp_session_config_t session = session_config(&fixture, LAUNCHER);
    start_session(&fixture, &session);
    pp_status_t status = PP_E_SYSTEM;
    pp_session_set_launch_hook(begin_stop_inside, &status);
    const pp_process_config_t launch = process_config(1U);
    PP_CHECK_EQUAL(pp_process_launch(&launch, &fixture.launched), PP_E_NO_SESSION);
    pp_session_set_launch_hook(NULL, NULL);
    PP_CHECK_EQUAL(status, PP_OK);
    PP_CHECK_EQUAL(fixture.launches(), 0);
    wait_for(2U);
    check_event(0U, PP_EVENT_PROCESS_EXITED, fixture.launched, 0U, 1);
    check_session_end(1U, PP_OK, 0U);
    finish();
}

enum { ENDERS = 4 };

static void *begin_stop_with_others(void *argument) {
    (void)argument;
    PP_CHECK_EQUAL(pp_session_begin_stop(), PP_OK);
    return NULL;
}

// Several threads begin the end while the main thread stops the session: each call succeeds, and
// the end comes once.
static void many_threads_end_the_session(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    const uint64_t child = start_child(&fixture, fixture.launched);
    pthread_t threads[ENDERS];
    pp_thread_argument_t arguments[ENDERS];
    pp_start_threads(threads, arguments, ENDERS, begin_stop_with_others, NULL);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    pp_join_threads(threads, ENDERS);
    settle_at(5U);
    check_session_end(4U, PP_OK, 0U);
    check_state(child, PP_PROCESS_EXITED, FAKE_FORK_STOPPED_EXIT_CODE);
    check_state(fixture.launched, PP_PROCESS_EXITED, FAKE_FORK_STOPPED_EXIT_CODE);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// --- What the fork hears of the title's programs ----------------------------------------------

// The session hands the title's folder, both lists and the three shares to the fork, and the launch
// its kind.
static void policy_reaches_the_fork(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    pp_session_config_t session = session_config(&fixture, LAUNCHER);
    session.install_folder = "L:\\steamapps\\common\\Name";
    session.blocked_programs = "crash.exe\0tools/report.exe\0";
    session.helper_programs = "redist\\setup.exe\0";
    session.title_share = PP_CODE_SHARE_LARGE;
    session.program_share = PP_CODE_SHARE_SMALL;
    session.helper_share = PP_CODE_SHARE_TINY;
    start_session(&fixture, &session);
    PP_CHECK_TEXT(fixture.policy_report(),
                  "install=L:\\steamapps\\common\\Name blocked=crash.exe;tools/report.exe; "
                  "helpers=redist\\setup.exe; shares=4/2/1");
    pp_process_config_t launch = process_config(0U);
    launch.kind = PP_PROGRAM_DOCK_HOST;
    PP_CHECK_EQUAL(pp_process_launch(&launch, &fixture.launched), PP_OK);
    PP_CHECK_EQUAL(fixture.launch_kind(), PP_PROGRAM_DOCK_HOST);
    finish();
}

// Members past a caller's struct_size count as unset, whatever the memory there holds.
static void older_structs_have_no_policy(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    pp_session_config_t session = session_config(&fixture, LAUNCHER);
    session.struct_size = (uint32_t)offsetof(pp_session_config_t, install_folder);
    session.install_folder = "no Windows path";
    session.blocked_programs = "crash.exe\0";
    session.helper_programs = "setup.exe\0";
    session.title_share = 7U;
    session.program_share = 7U;
    session.helper_share = 7U;
    session.reserved = 7U;
    start_session(&fixture, &session);
    PP_CHECK_TEXT(fixture.policy_report(), "install=- blocked=- helpers=- shares=0/0/0");
    pp_process_config_t launch = process_config(0U);
    launch.kind = 7U;
    launch.reserved = 7U;
    launch.struct_size = (uint32_t)offsetof(pp_process_config_t, working_folder) - 1U;
    PP_CHECK_EQUAL(pp_process_launch(&launch, &fixture.launched), PP_E_INVALID_ARGUMENT);
    // One byte short of the member's end.
    launch.struct_size = (uint32_t)(offsetof(pp_process_config_t, kind) + sizeof launch.kind) - 1U;
    PP_CHECK_EQUAL(pp_process_launch(&launch, &fixture.launched), PP_OK);
    PP_CHECK_EQUAL(fixture.launch_kind(), PP_PROGRAM_TITLE);
    finish();
}

// Each of the last members counts by itself: one whose last byte lies past struct_size is unset,
// and those before it still count.
static void members_count_one_by_one(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    pp_session_config_t session = session_config(&fixture, LAUNCHER);
    session.title_share = PP_CODE_SHARE_MEDIUM;
    session.program_share = PP_CODE_SHARE_TINY;
    session.helper_share = 7U;
    session.reserved = 7U;
    session.struct_size =
        (uint32_t)(offsetof(pp_session_config_t, helper_share) + sizeof session.helper_share) - 1U;
    start_session(&fixture, &session);
    PP_CHECK_TEXT(fixture.policy_report(), "install=- blocked=- helpers=- shares=3/1/0");
    pp_process_config_t launch = process_config(0U);
    launch.kind = PP_PROGRAM_DOCK_HOST;
    launch.reserved = 7U;
    launch.struct_size =
        (uint32_t)(offsetof(pp_process_config_t, reserved) + sizeof launch.reserved) - 1U;
    PP_CHECK_EQUAL(pp_process_launch(&launch, &fixture.launched), PP_OK);
    PP_CHECK_EQUAL(fixture.launch_kind(), PP_PROGRAM_DOCK_HOST);
    finish();
}

// The host knows the four shares and 0, and the reserved members of both structs must be 0, so that
// a later version can give them a meaning.
static void shares_are_checked(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    static const struct {
        const char *member;
        size_t offset;
        uint32_t value;
    } k_refused[] = {
        {"title_share", offsetof(pp_session_config_t, title_share), 5U},
        {"program_share", offsetof(pp_session_config_t, program_share), 6U},
        {"helper_share", offsetof(pp_session_config_t, helper_share), UINT32_MAX},
        {"reserved", offsetof(pp_session_config_t, reserved), 1U},
    };
    for (size_t index = 0U; index < sizeof k_refused / sizeof k_refused[0]; index++) {
        pp_session_config_t session = session_config(&fixture, LAUNCHER);
        memcpy((char *)&session + k_refused[index].offset, &k_refused[index].value,
               sizeof k_refused[index].value);
        PP_CHECK_EQUAL(pp_session_start(&session), PP_E_INVALID_ARGUMENT);
        PP_CHECK(strstr(pp_last_error(), k_refused[index].member) != NULL);
    }
    const pp_session_config_t session = session_config(&fixture, LAUNCHER);
    start_session(&fixture, &session);
    pp_process_config_t launch = process_config(0U);
    launch.reserved = 1U;
    PP_CHECK_EQUAL(pp_process_launch(&launch, &fixture.launched), PP_E_INVALID_ARGUMENT);
    PP_CHECK(strstr(pp_last_error(), "reserved") != NULL);
    finish();
}

// Starts a session with the policy, which must be refused with an error that names the member.
static void refuse_policy(const fixture_t *fixture, const char *install_folder,
                          const char *blocked_programs, const char *helper_programs,
                          const char *member) {
    pp_session_config_t session = session_config(fixture, LAUNCHER);
    session.install_folder = install_folder;
    session.blocked_programs = blocked_programs;
    session.helper_programs = helper_programs;
    PP_CHECK_EQUAL(pp_session_start(&session), PP_E_INVALID_ARGUMENT);
    PP_CHECK(strstr(pp_last_error(), member) != NULL);
}

// The install folder is an absolute Windows path with backslashes, a list of programs needs one and
// ends with an empty string, and a launch takes two kinds of program, of which a helper is none.
static void policy_is_checked(void) {
    enum { LIST_MAX = 32 * 1024 };
    char list[LIST_MAX + 1];
    char folder[PATH_MAX + 1];
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    static const char *const k_folders[] = {
        "", "D", "D:", "Games", "\\Games", "/Games", "D:Games", "D:/Games", "D:\\Games/One", "1:\\",
    };
    for (size_t index = 0U; index < sizeof k_folders / sizeof k_folders[0]; index++) {
        refuse_policy(&fixture, k_folders[index], NULL, NULL, "install_folder");
    }
    (void)snprintf(folder, sizeof folder, "D:\\%0*d", PATH_MAX - 3, 0);
    PP_CHECK_EQUAL(strlen(folder), PATH_MAX);
    refuse_policy(&fixture, folder, NULL, NULL, "install_folder");
    refuse_policy(&fixture, NULL, "crash.exe\0", NULL, "blocked_programs");
    refuse_policy(&fixture, NULL, NULL, "setup.exe\0", "helper_programs");
    // One path that fills the list up to its last byte, so that no empty string ends it.
    memset(list, 'a', sizeof list);
    list[LIST_MAX - 1] = '\0';
    list[LIST_MAX] = '\0';
    refuse_policy(&fixture, "D:\\", list, NULL, "blocked_programs");
    refuse_policy(&fixture, "D:\\", NULL, list, "helper_programs");
    // A path that is one byte shorter fits, and lists that are empty need no folder.
    list[LIST_MAX - 2] = '\0';
    folder[PATH_MAX - 1] = '\0';
    pp_session_config_t session = session_config(&fixture, LAUNCHER);
    session.install_folder = folder;
    session.helper_programs = list;
    session.blocked_programs = "";
    start_session(&fixture, &session);
    pp_process_config_t launch = process_config(0U);
    for (uint32_t kind = PP_PROGRAM_HELPER; kind <= PP_PROGRAM_HELPER + 1U; kind++) {
        launch.kind = kind;
        PP_CHECK_EQUAL(pp_process_launch(&launch, &fixture.launched), PP_E_INVALID_ARGUMENT);
        PP_CHECK(strstr(pp_last_error(), "kind") != NULL);
    }
    launch.kind = PP_PROGRAM_TITLE;
    PP_CHECK_EQUAL(pp_process_launch(&launch, &fixture.launched), PP_OK);
    PP_CHECK_EQUAL(pp_process_launch(&launch, &fixture.launched), PP_E_UNSUPPORTED);
    finish();
}

// Lists that are empty need no install folder.
static void empty_lists_need_no_folder(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    start_host();
    pp_session_config_t session = session_config(&fixture, LAUNCHER);
    session.blocked_programs = "";
    session.helper_programs = "";
    start_session(&fixture, &session);
    PP_CHECK_TEXT(fixture.policy_report(), "install=- blocked= helpers= shares=0/0/0");
    finish();
}

// --- The calls of guest threads ---------------------------------------------------------------

// What the posts of one thread saw of its signal mask.
typedef struct masks_t {
    pthread_t thread;
    _Atomic(uint32_t) posts;
    _Atomic(uint32_t) open;
} masks_t;

static bool blocks_sigusr2(void) {
    sigset_t mask;
    (void)sigemptyset(&mask);
    PP_CHECK_EQUAL(pthread_sigmask(SIG_BLOCK, NULL, &mask), 0);
    return sigismember(&mask, SIGUSR2) == 1;
}

static void look_at_mask(void *argument) {
    masks_t *masks = argument;
    if (pthread_equal(pthread_self(), masks->thread) == 0) {
        return;
    }
    (void)atomic_fetch_add(&masks->posts, 1U);
    if (!blocks_sigusr2()) {
        (void)atomic_fetch_add(&masks->open, 1U);
    }
}

// Checks that the last call posted something, only with the signal of thread control blocked, and
// that it gave the thread its mask back.
static void check_masks(masks_t *masks, bool blocked) {
    PP_CHECK(atomic_exchange(&masks->posts, 0U) > 0U);
    PP_CHECK_EQUAL(atomic_load(&masks->open), 0U);
    PP_CHECK_EQUAL(blocks_sigusr2(), blocked);
}

// The calls that come on guest threads hold off the signal of the fork's thread control while the
// host holds its lock, and leave the thread's mask as they found it. Each of them posts an event
// or a line there, during which the mask is read.
static void guest_calls_hold_off_interruptions(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    sigset_t interruption;
    (void)sigemptyset(&interruption);
    (void)sigaddset(&interruption, SIGUSR2);
    masks_t masks;
    masks.thread = pthread_self();
    atomic_init(&masks.posts, 0U);
    atomic_init(&masks.open, 0U);
    pp_event_thread_set_post_hook(look_at_mask, &masks);
    uint32_t arrived = 1U;
    for (int round = 0; round < 2; round++) {
        const bool blocked = round == 1;
        PP_CHECK_EQUAL(pthread_sigmask(blocked ? SIG_BLOCK : SIG_UNBLOCK, &interruption, NULL), 0);
        const uint64_t child = register_child(&fixture, fixture.launched);
        PP_CHECK_EQUAL(blocks_sigusr2(), blocked);
        PP_CHECK_EQUAL(fixture.start_process(child), 1);
        check_masks(&masks, blocked);
        PP_CHECK_EQUAL(fixture.end_process(child, 0U), 1);
        check_masks(&masks, blocked);
        arrived += 2U;
    }
    // A refusal is logged, which shows the mask of register_process.
    PP_CHECK_EQUAL(pthread_sigmask(SIG_UNBLOCK, &interruption, NULL), 0);
    (void)fill_table(&fixture);
    uint64_t refused = 0U;
    PP_CHECK_EQUAL(try_to_register(&fixture, fixture.launched, &refused), PP_WINE_E_BUSY);
    check_masks(&masks, false);
    pp_event_thread_set_post_hook(NULL, NULL);
    settle_at(arrived);
    finish();
}

static void on_signal(int signal_number) { (void)signal_number; }

// Only the launched program's start sets up signals, so only that one is checked: a handler that
// was replaced since does not fail the session when a child starts.
static void child_start_is_not_checked(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    struct sigaction replacement;
    struct sigaction previous;
    memset(&replacement, 0, sizeof replacement);
    replacement.sa_handler = on_signal;
    (void)sigemptyset(&replacement.sa_mask);
    PP_CHECK_EQUAL(sigaction(SIGSEGV, &replacement, &previous), 0);
    int32_t replaced = 0;
    PP_CHECK_EQUAL(pp_test_signals_check_ownership(&replaced), PP_E_SYSTEM);
    const uint64_t child = start_child(&fixture, fixture.launched);
    PP_CHECK_EQUAL(sigaction(SIGSEGV, &previous, NULL), 0);
    settle_at(2U);
    check_state(child, PP_PROCESS_RUNNING, 0U);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    wait_for(5U);
    check_session_end(4U, PP_OK, 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

enum { STARTERS = 4, STARTED_BY_EACH = 40 };

// Waits up to a minute until the process's process-exited event arrived.
static void wait_for_exit(uint64_t process) {
    struct timespec until;
    (void)clock_gettime(CLOCK_REALTIME, &until);
    until.tv_sec += 60;
    bool exited = false;
    (void)pthread_mutex_lock(&s_seen.mutex);
    while (!exited) {
        for (uint32_t index = 0U; index < s_seen.count; index++) {
            const pp_event_t *event = &s_seen.entries[index].event;
            if (event->kind == PP_EVENT_PROCESS_EXITED && event->handle == process) {
                exited = true;
            }
        }
        if (!exited &&
            pthread_cond_timedwait(&s_seen.changed, &s_seen.mutex, &until) == ETIMEDOUT) {
            break;
        }
    }
    (void)pthread_mutex_unlock(&s_seen.mutex);
    PP_CHECK(exited);
}

// Starts one process after the other, of which one in four fails, and waits for the end of each.
static void *start_many(void *argument) {
    const pp_thread_argument_t *given = argument;
    const fixture_t *fixture = given->context;
    for (uint32_t index = 0U; index < (uint32_t)STARTED_BY_EACH; index++) {
        const uint64_t child = register_child(fixture, fixture->launched);
        if (index % 4U != 0U) {
            PP_CHECK_EQUAL(fixture->start_process(child), 1);
            check_state(child, PP_PROCESS_RUNNING, 0U);
        }
        PP_CHECK_EQUAL(fixture->end_process(child, given->number), 1);
        check_state(child, PP_PROCESS_EXITED, given->number);
        wait_for_exit(child);
    }
    return NULL;
}

// Several threads start processes at once: each process gets a handle of its own, one end, and at
// most one start, which comes first.
static void many_threads_start_processes(void) {
    fixture_t fixture;
    begin(&fixture, LAUNCHER, 0U);
    pthread_t threads[STARTERS];
    pp_thread_argument_t arguments[STARTERS];
    pp_start_threads(threads, arguments, STARTERS, start_many, &fixture);
    pp_join_threads(threads, STARTERS);
    const uint32_t children = (uint32_t)STARTERS * (uint32_t)STARTED_BY_EACH;
    settle_at(1U + children + ((children * 3U) / 4U));
    for (uint64_t child = fixture.launched + 1U; child <= fixture.launched + children; child++) {
        uint32_t starts = 0U;
        uint32_t ends = 0U;
        for (uint32_t place = 1U; place < 1U + children + ((children * 3U) / 4U); place++) {
            const entry_t entry = entry_at(place);
            if (entry.event.handle != child) {
                continue;
            }
            PP_CHECK_EQUAL(entry.event.parent, fixture.launched);
            if (entry.event.kind == PP_EVENT_PROCESS_STARTED) {
                PP_CHECK_EQUAL(ends, 0U);
                starts++;
            } else {
                ends++;
            }
        }
        PP_CHECK(starts <= 1U);
        PP_CHECK_EQUAL(ends, 1U);
    }
    finish();
}

int main(int argc, char **argv) {
    static const pp_test_case_t k_cases[] = {
        {"child_has_a_handle_and_a_parent", child_has_a_handle_and_a_parent},
        {"events_carry_the_role", events_carry_the_role},
        {"child_that_never_starts", child_that_never_starts},
        {"needless_reports_change_nothing", needless_reports_change_nothing},
        {"state_of_a_child_asks_the_fork", state_of_a_child_asks_the_fork},
        {"terminate_reaches_a_child", terminate_reaches_a_child},
        {"terminate_meets_an_end", terminate_meets_an_end},
        {"terminate_asks_again", terminate_asks_again},
        {"terminate_gives_up", terminate_gives_up},
        {"full_table_refuses", full_table_refuses},
        {"launched_program_stays_known", launched_program_stays_known},
        {"launcher_waits_for_a_starting_child", launcher_waits_for_a_starting_child},
        {"launcher_waits_for_a_failing_child", launcher_waits_for_a_failing_child},
        {"launcher_ends_before_its_child", launcher_ends_before_its_child},
        {"first_child_after_the_launchers_end", first_child_after_the_launchers_end},
        {"stop_ends_every_process", stop_ends_every_process},
        {"stop_counts_unreported_ends", stop_counts_unreported_ends},
        {"own_end_waits_for_nothing", own_end_waits_for_nothing},
        {"left_behind_processes_are_counted", left_behind_processes_are_counted},
        {"no_process_once_the_stop_began", no_process_once_the_stop_began},
        {"begun_end_needs_no_stop", begun_end_needs_no_stop},
        {"begun_end_of_one_program", begun_end_of_one_program},
        {"begun_end_waits_for_no_report", begun_end_waits_for_no_report},
        {"dock_host_gets_its_time", dock_host_gets_its_time},
        {"stop_alone_waits_for_the_dock_host", stop_alone_waits_for_the_dock_host},
        {"stop_after_a_begun_end_waits", stop_after_a_begun_end_waits},
        {"begin_stop_outside_a_running_session", begin_stop_outside_a_running_session},
        {"begin_stop_during_the_start", begin_stop_during_the_start},
        {"begin_stop_during_a_launch", begin_stop_during_a_launch},
        {"many_threads_end_the_session", many_threads_end_the_session},
        {"policy_reaches_the_fork", policy_reaches_the_fork},
        {"older_structs_have_no_policy", older_structs_have_no_policy},
        {"members_count_one_by_one", members_count_one_by_one},
        {"shares_are_checked", shares_are_checked},
        {"policy_is_checked", policy_is_checked},
        {"empty_lists_need_no_folder", empty_lists_need_no_folder},
        {"guest_calls_hold_off_interruptions", guest_calls_hold_off_interruptions},
        {"child_start_is_not_checked", child_start_is_not_checked},
        {"many_threads_start_processes", many_threads_start_processes},
    };
    return pp_run_case(argc, argv, k_cases, PP_CASE_COUNT(k_cases));
}
