// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// L4: the host's hold on the uncaught-exception handler (C-0005 section 4, docs/design/signals.md
// section 16). An Objective-C exception that nothing catches ends the process, so each case runs
// the part that raises it in a child process of its own program, and its parent checks how the
// child ended, the crash record it left and the files that the stand-in handlers and the log
// callback wrote. A stand-in for the runtime's handler is set before pp_init, as the runtime's is
// on the device. The test needs nothing of the host's interface or of the bridge: it reads the
// handler that the process has through Foundation's own call (uncaught_guard_support.m).
//
// A check that fails in a child aborts it on a thread without a mark, which looks like some of the
// outcomes below, so a child writes checked.txt once its own conditions hold, and its parent
// requires the file.

#include <fcntl.h>
#include <limits.h>
#include <pthread.h>
#include <signal.h>
#include <stdatomic.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <sys/stat.h>
#include <time.h>
#include <unistd.h>

#include "crash_record.h"
#include "log.h"
#include "paneport/host.h"
#include "paneport/session.h"
#include "paneport/testing.h"
#include "pp_check.h"
#include "signal_test_support.h"
#include "signals/signals.h"
#include "test_support.h"
#include "uncaught_guard_support.h"
#include "wine_session.h"

#ifndef FAKE_FORK_PATH
#error "CMake passes the path of the fake fork's module as FAKE_FORK_PATH."
#endif

// The reason of every exception here: it holds a path, which no line or record may show.
#define SECRET_REASON "failed to open /Users/someone/secret-folder/file"

// How long a child's crash record writer holds a write, so that the host event thread delivers the
// guard's log line before the process ends.
#define HOLD_MILLISECONDS 1500L

// The documented singletons of this program (C-0010 section 3): the path that it started with,
// which a case needs to start a child, and what a child's stand-ins and log callback saw.
static const char *s_program;
static const char *s_folder;
static _Atomic(uint64_t) s_ran[PP_GUARD_TEST_HANDLER_CALLING_BACK + 1];
static _Atomic(uint64_t) s_warnings;
static _Atomic(uint64_t) s_markers;

// Child side: a stand-in handler ran. It counts the call and writes the count to a file of the
// folder, because the process ends by abort() once the handler returns.
void pp_guard_test_handler_ran(int which) {
    const uint64_t count = atomic_fetch_add(&s_ran[which], 1U) + 1U;
    char name[32];
    PP_CHECK(snprintf(name, sizeof name, "stand_in_%d.txt", which) > 0);
    pp_write_planted_file(s_folder, name, count);
}

// Child side: keeps the host's lines that the cases look at. An error line about an exception goes
// to log.txt; the warning of the repair and the test's own marker are counted.
static void child_log(const pp_log_line_t *line, void *user_data) {
    (void)user_data;
    if (line->source != PP_LOG_SOURCE_HOST) {
        return;
    }
    if (line->level == PP_LOG_WARNING && strstr(line->text, "uncaught-exception handler") != NULL) {
        (void)atomic_fetch_add(&s_warnings, 1U);
    }
    if (strstr(line->text, "guard test marker") != NULL) {
        (void)atomic_fetch_add(&s_markers, 1U);
    }
    if (line->level == PP_LOG_ERROR && strstr(line->text, "Objective-C exception") != NULL) {
        char path[PATH_MAX];
        PP_CHECK(snprintf(path, sizeof path, "%s/log.txt", s_folder) > 0);
        FILE *file = fopen(path, "a");
        PP_CHECK(file != NULL);
        PP_CHECK(fprintf(file, "%s\n", line->text) > 0);
        PP_CHECK_EQUAL(fclose(file), 0);
    }
}

// The crash record writer's hook: it holds each write between its temporary file and the rename.
static void hold_writer(void) {
    struct timespec pause = {.tv_sec = HOLD_MILLISECONDS / 1000L,
                             .tv_nsec = (HOLD_MILLISECONDS % 1000L) * 1000000L};
    while (nanosleep(&pause, &pause) != 0) {
    }
}

// What a thread raises, and with which mark.
typedef struct raise_t {
    uint32_t mark; // A PP_THREAD_MARK_ value; none for an unmarked thread.
    const char *name;
} raise_t;

static void *raise_on_thread(void *argument) {
    const raise_t *request = argument;
    if (request->mark != PP_THREAD_MARK_NONE) {
        PP_CHECK_EQUAL(pp_signals_mark_thread(request->mark), PP_OK);
    }
    pp_guard_test_raise(request->name, SECRET_REASON);
    return NULL;
}

// Child side: sets the stand-in, if any, and starts the host with the folder for its crash record.
// The host's handler must be the process's from then on.
static void start_host_with(const char *folder, int stand_in) {
    s_folder = folder;
    pp_guard_test_set_handler(stand_in);
    pp_start_host(folder);
    PP_CHECK_EQUAL(pp_set_log_callback(child_log, NULL), PP_OK);
    PP_CHECK_EQUAL(pp_guard_test_handler_kind(), PP_GUARD_TEST_HANDLER_OTHER);
}

// Child side: the child's own conditions hold, and its parent may expect the outcome.
static void declare_checked(const char *folder) {
    pp_write_planted(folder, NULL);
    pp_write_planted_file(folder, "checked.txt", 1U);
}

// Child side: raises on a new thread, which ends the process. A thread that returns means that
// the exception did not end it.
static void raise_and_wait(uint32_t mark, const char *name) {
    raise_t request = {.mark = mark, .name = name};
    pp_run_on_thread(raise_on_thread, &request);
}

// Child side: a thread of the guest or translator kind raises, with the crash record's write held.
static void marked_thread_raises(const char *folder, uint32_t mark, const char *name) {
    start_host_with(folder, PP_GUARD_TEST_HANDLER_A);
    pp_crash_record_test_set_write_hook(hold_writer);
    declare_checked(folder);
    raise_and_wait(mark, name);
}

#define SHORT_NAME "PaneportTestException"

// The name of a hundred bytes, ten digits at a time, so the end that the record keeps shows.
#define LONG_NAME                                                                                  \
    "01234567890123456789012345678901234567890123456789012345678901234567890123456789012345678901" \
    "23456789"

// Child: a thread without a mark raises, with a stand-in handler set before the host started.
static void child_unmarked(const char *folder) {
    start_host_with(folder, PP_GUARD_TEST_HANDLER_A);
    declare_checked(folder);
    raise_and_wait(PP_THREAD_MARK_NONE, SHORT_NAME);
}

// Child: no handler was set before the host started.
static void child_no_found_handler(const char *folder) {
    start_host_with(folder, PP_GUARD_TEST_HANDLER_NONE);
    declare_checked(folder);
    raise_and_wait(PP_THREAD_MARK_NONE, SHORT_NAME);
}

// Child: the handler that was set calls the process's handler back on its thread, here the main
// thread, which has no mark.
static void child_calling_back(const char *folder) {
    start_host_with(folder, PP_GUARD_TEST_HANDLER_CALLING_BACK);
    declare_checked(folder);
    pp_guard_test_raise(SHORT_NAME, SECRET_REASON);
}

static void child_guest(const char *folder) {
    marked_thread_raises(folder, PP_THREAD_MARK_GUEST, SHORT_NAME);
}

static void child_translator(const char *folder) {
    marked_thread_raises(folder, PP_THREAD_MARK_TRANSLATOR, SHORT_NAME);
}

static void child_long_name(const char *folder) {
    marked_thread_raises(folder, PP_THREAD_MARK_GUEST, LONG_NAME);
}

// Child: a name longer than the 255 bytes that the handler copies, ten digits at a time.
static void child_overlong_name(const char *folder) {
    static char name[300];
    for (size_t index = 0U; index + 1U < sizeof name; index++) {
        name[index] = (char)('0' + (index % 10U));
    }
    marked_thread_raises(folder, PP_THREAD_MARK_GUEST, name);
}

// Child side: starts a session against the fake of the Wine fork, whose folders the parent made.
static void start_session(const char *folder) {
    char runtime[PATH_MAX];
    char prefix[PATH_MAX];
    PP_CHECK(snprintf(runtime, sizeof runtime, "%s/runtime", folder) > 0);
    PP_CHECK(snprintf(prefix, sizeof prefix, "%s/prefix", folder) > 0);
    const pp_session_config_t config = {
        .struct_size = (uint32_t)sizeof(pp_session_config_t),
        .architecture = PP_ARCHITECTURE_X86_64,
        .prefix_folder = prefix,
        .runtime_folder = runtime,
        .environment = NULL,
    };
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);
}

// Child: another party replaces the host's handler before the session starts.
static void child_replaced(const char *folder) {
    start_host_with(folder, PP_GUARD_TEST_HANDLER_A);
    pp_guard_test_set_handler(PP_GUARD_TEST_HANDLER_B);
    PP_CHECK_EQUAL(pp_guard_test_handler_kind(), PP_GUARD_TEST_HANDLER_B);
    start_session(folder);
    // The warning comes through the log queue, which the event thread empties in order.
    pp_wait_for_count(&s_warnings, 1U);
    PP_CHECK_EQUAL(pp_guard_test_handler_kind(), PP_GUARD_TEST_HANDLER_OTHER);
    declare_checked(folder);
    raise_and_wait(PP_THREAD_MARK_NONE, SHORT_NAME);
}

// Child: nothing replaces the host's handler.
static void child_untouched(const char *folder) {
    start_host_with(folder, PP_GUARD_TEST_HANDLER_A);
    start_session(folder);
    // A warning would have been queued before the marker, so it would have arrived before it.
    PP_CHECK_EQUAL(pp_log(PP_LOG_INFO, "guard test marker"), PP_OK);
    pp_wait_for_count(&s_markers, 1U);
    PP_CHECK_EQUAL(atomic_load(&s_warnings), 0U);
    PP_CHECK_EQUAL(pp_guard_test_handler_kind(), PP_GUARD_TEST_HANDLER_OTHER);
    declare_checked(folder);
    raise_and_wait(PP_THREAD_MARK_NONE, SHORT_NAME);
}

// The folders of a session: a runtime folder whose ntdll.so is the fake of the Wine fork, and a
// prefix. The parent makes them in the child's folder and takes them away.
static void make_session_folders(const char *folder) {
    static const char *const k_folders[] = {"runtime", "runtime/lib", "runtime/lib/wine",
                                            "runtime/lib/wine/aarch64-unix", "prefix"};
    for (size_t index = 0U; index < sizeof k_folders / sizeof k_folders[0]; index++) {
        char path[PATH_MAX];
        PP_CHECK(snprintf(path, sizeof path, "%s/%s", folder, k_folders[index]) > 0);
        PP_CHECK_EQUAL(mkdir(path, 0755), 0);
    }
    char library[PATH_MAX];
    PP_CHECK(snprintf(library, sizeof library, "%s/runtime/%s", folder,
                      PP_WINE_INSTALL_LIBRARY_PATH) > 0);
    PP_CHECK_EQUAL(symlink(FAKE_FORK_PATH, library), 0);
}

static void remove_session_folders(const char *folder) {
    static const char *const k_folders[] = {"runtime/lib/wine/aarch64-unix", "runtime/lib/wine",
                                            "runtime/lib", "runtime", "prefix"};
    char library[PATH_MAX];
    PP_CHECK(snprintf(library, sizeof library, "%s/runtime/%s", folder,
                      PP_WINE_INSTALL_LIBRARY_PATH) > 0);
    PP_CHECK_EQUAL(unlink(library), 0);
    for (size_t index = 0U; index < sizeof k_folders / sizeof k_folders[0]; index++) {
        char path[PATH_MAX];
        PP_CHECK(snprintf(path, sizeof path, "%s/%s", folder, k_folders[index]) > 0);
        PP_CHECK_EQUAL(rmdir(path), 0);
    }
}

// Parent side: how a child ended and what it left.
typedef struct outcome_t {
    char folder[64];
    pp_test_record_t record;
} outcome_t;

// Runs a child case, which must end by SIGABRT with its conditions checked and a crash record.
static void run_child(const char *child_case, bool with_session, outcome_t *outcome) {
    pp_make_folder(outcome->folder, sizeof outcome->folder);
    if (with_session) {
        make_session_folders(outcome->folder);
    }
    const int status = pp_run_child(s_program, child_case, outcome->folder);
    if (with_session) {
        remove_session_folders(outcome->folder);
    }
    pp_check_ended_by(status, SIGABRT);
    PP_CHECK_EQUAL(pp_read_planted_file(outcome->folder, "checked.txt"), 1U);
    (void)pp_read_planted(outcome->folder);
    pp_read_crash_record(outcome->folder, &outcome->record);
    PP_CHECK_EQUAL(outcome->record.signal, SIGABRT);
}

static bool has_file(const char *folder, const char *name) {
    char path[PATH_MAX];
    PP_CHECK(snprintf(path, sizeof path, "%s/%s", folder, name) > 0);
    return access(path, F_OK) == 0;
}

// How often the stand-in handler ran in the child, from the file that it wrote, or 0.
static uint64_t stand_in_count(const char *folder, int which) {
    char name[32];
    PP_CHECK(snprintf(name, sizeof name, "stand_in_%d.txt", which) > 0);
    if (!has_file(folder, name)) {
        return 0U;
    }
    return pp_read_planted_file(folder, name);
}

// Reads the child's log.txt and removes it; the text is empty when the child wrote none.
static void read_log(const char *folder, char *text, size_t size) {
    text[0] = '\0';
    char path[PATH_MAX];
    PP_CHECK(snprintf(path, sizeof path, "%s/log.txt", folder) > 0);
    FILE *file = fopen(path, "r");
    if (file == NULL) {
        return;
    }
    const size_t length = fread(text, 1U, size - 1U, file);
    text[length] = '\0';
    PP_CHECK_EQUAL(fclose(file), 0);
    pp_remove_file(folder, "log.txt");
}

// The record names nothing of the reason, which holds a path.
static void check_no_reason(const char *text) {
    PP_CHECK(strstr(text, "someone") == NULL);
    PP_CHECK(strstr(text, "secret-folder") == NULL);
}

// A thread without a mark: the handler that the host found runs once, and the runtime ends the app
// after it returns, with the fixed message of an abort.
static void unmarked_thread_reaches_the_found_handler(void) {
    outcome_t outcome;
    run_child("unmarked", false, &outcome);
    PP_CHECK_EQUAL(stand_in_count(outcome.folder, PP_GUARD_TEST_HANDLER_A), 1U);
    PP_CHECK_EQUAL(outcome.record.thread_role, PP_THREAD_ROLE_OTHER);
    PP_CHECK_TEXT(outcome.record.message, PP_TEST_MESSAGE_ABORT);
    pp_remove_record_folder(outcome.folder);
}

// Without a found handler the host's returns at once, and the app ends as it does after any
// handler that returns.
static void no_found_handler_returns_at_once(void) {
    outcome_t outcome;
    run_child("no_found_handler", false, &outcome);
    PP_CHECK_EQUAL(outcome.record.thread_role, PP_THREAD_ROLE_OTHER);
    PP_CHECK_TEXT(outcome.record.message, PP_TEST_MESSAGE_ABORT);
    pp_remove_record_folder(outcome.folder);
}

// A found handler that calls the host's back on its own thread runs once: the host's handler
// returns at once the second time, and does not call the found handler again.
static void calling_back_handler_runs_once(void) {
    outcome_t outcome;
    run_child("calling_back", false, &outcome);
    PP_CHECK_EQUAL(stand_in_count(outcome.folder, PP_GUARD_TEST_HANDLER_CALLING_BACK), 1U);
    PP_CHECK_EQUAL(outcome.record.thread_role, PP_THREAD_ROLE_MAIN);
    PP_CHECK_TEXT(outcome.record.message, PP_TEST_MESSAGE_ABORT);
    pp_remove_record_folder(outcome.folder);
}

// One arm of a marked thread: the found handler is not called, the mark is gone when the SIGABRT
// comes, so the record's role is that of a thread without one, and its message is the name. The log
// line holds the name and nothing of the reason.
static void check_marked_thread(const char *child_case, const char *message,
                                const char *logged_name) {
    outcome_t outcome;
    run_child(child_case, false, &outcome);
    PP_CHECK_EQUAL(stand_in_count(outcome.folder, PP_GUARD_TEST_HANDLER_A), 0U);
    PP_CHECK_EQUAL(outcome.record.thread_role, PP_THREAD_ROLE_OTHER);
    PP_CHECK_TEXT(outcome.record.message, message);
    check_no_reason(outcome.record.message);
    char text[2048];
    read_log(outcome.folder, text, sizeof text);
    PP_CHECK(strstr(text, logged_name) != NULL);
    check_no_reason(text);
    pp_remove_record_folder(outcome.folder);
}

static void guest_thread_ends_the_app(void) {
    check_marked_thread("guest", SHORT_NAME, SHORT_NAME);
}

static void translator_thread_ends_the_app(void) {
    check_marked_thread("translator", SHORT_NAME, SHORT_NAME);
}

// The record keeps "..." and the end of a name that is longer than its message; the log line has
// the whole name.
static void long_name_is_cut(void) {
    check_marked_thread(
        "long_name", "...012345678901234567890123456789012345678901234567890123456789", LONG_NAME);
}

// A name longer than the buffer of the copy loses its end first, then the record cuts what is left.
static void overlong_name_is_cut(void) {
    check_marked_thread("overlong_name",
                        "...567890123456789012345678901234567890123456789012345678901234",
                        "0123456789");
}

// Another handler replaced the host's before the session: pp_session_start sets the host's again,
// keeps the other as the one that it found, and logs a warning.
static void session_start_repairs_a_replaced_handler(void) {
    outcome_t outcome;
    run_child("replaced", true, &outcome);
    PP_CHECK_EQUAL(stand_in_count(outcome.folder, PP_GUARD_TEST_HANDLER_A), 0U);
    PP_CHECK_EQUAL(stand_in_count(outcome.folder, PP_GUARD_TEST_HANDLER_B), 1U);
    PP_CHECK_TEXT(outcome.record.message, PP_TEST_MESSAGE_ABORT);
    pp_remove_record_folder(outcome.folder);
}

// Nothing replaced the host's handler: no warning, and the handler found by pp_init stays.
static void session_start_leaves_its_handler_alone(void) {
    outcome_t outcome;
    run_child("untouched", true, &outcome);
    PP_CHECK_EQUAL(stand_in_count(outcome.folder, PP_GUARD_TEST_HANDLER_A), 1U);
    PP_CHECK_EQUAL(stand_in_count(outcome.folder, PP_GUARD_TEST_HANDLER_B), 0U);
    PP_CHECK_TEXT(outcome.record.message, PP_TEST_MESSAGE_ABORT);
    pp_remove_record_folder(outcome.folder);
}

static void *read_marks(void *argument) {
    (void)argument;
    PP_CHECK_EQUAL(pp_signals_current_mark(), PP_THREAD_MARK_NONE);
    PP_CHECK_EQUAL(pp_signals_mark_thread(PP_THREAD_MARK_GUEST), PP_OK);
    PP_CHECK_EQUAL(pp_signals_current_mark(), PP_THREAD_MARK_GUEST);
    PP_CHECK_EQUAL(pp_signals_mark_thread(PP_THREAD_MARK_TRANSLATOR), PP_OK);
    PP_CHECK_EQUAL(pp_signals_current_mark(), PP_THREAD_MARK_TRANSLATOR);
    PP_CHECK_EQUAL(pp_signals_unmark_thread(), PP_OK);
    PP_CHECK_EQUAL(pp_signals_current_mark(), PP_THREAD_MARK_NONE);
    return NULL;
}

// The read of the calling thread's mark that the handler makes follows the marks of the thread, and
// another thread's mark is not the caller's.
static void current_mark_follows_the_mark(void) {
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_signals_current_mark(), PP_THREAD_MARK_NONE);
    pp_run_on_thread(read_marks, NULL);
    PP_CHECK_EQUAL(pp_signals_current_mark(), PP_THREAD_MARK_NONE);
}

// A pp_init that succeeds leaves the host's handler in the process's place; the handler that was
// there is not the process's any more.
static void init_sets_the_hosts_handler(void) {
    pp_guard_test_set_handler(PP_GUARD_TEST_HANDLER_A);
    PP_CHECK_EQUAL(pp_guard_test_handler_kind(), PP_GUARD_TEST_HANDLER_A);
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_guard_test_handler_kind(), PP_GUARD_TEST_HANDLER_OTHER);
    // A second pp_init fails and changes nothing.
    const pp_init_config_t config = {.struct_size = (uint32_t)sizeof(pp_init_config_t)};
    PP_CHECK_EQUAL(pp_init(&config), PP_E_ALREADY_INITIALIZED);
    PP_CHECK_EQUAL(pp_guard_test_handler_kind(), PP_GUARD_TEST_HANDLER_OTHER);
}

int main(int argc, char **argv) {
    s_program = argv[0];
    static const pp_test_case_t cases[] = {
        {"unmarked_thread_reaches_the_found_handler", unmarked_thread_reaches_the_found_handler},
        {"no_found_handler_returns_at_once", no_found_handler_returns_at_once},
        {"calling_back_handler_runs_once", calling_back_handler_runs_once},
        {"guest_thread_ends_the_app", guest_thread_ends_the_app},
        {"translator_thread_ends_the_app", translator_thread_ends_the_app},
        {"long_name_is_cut", long_name_is_cut},
        {"overlong_name_is_cut", overlong_name_is_cut},
        {"session_start_repairs_a_replaced_handler", session_start_repairs_a_replaced_handler},
        {"session_start_leaves_its_handler_alone", session_start_leaves_its_handler_alone},
        {"current_mark_follows_the_mark", current_mark_follows_the_mark},
        {"init_sets_the_hosts_handler", init_sets_the_hosts_handler},
    };
    static const pp_child_case_t children[] = {
        {"unmarked", child_unmarked},           {"no_found_handler", child_no_found_handler},
        {"calling_back", child_calling_back},   {"guest", child_guest},
        {"translator", child_translator},       {"long_name", child_long_name},
        {"overlong_name", child_overlong_name}, {"replaced", child_replaced},
        {"untouched", child_untouched},
    };
    return pp_signal_test_main(argc, argv, cases, PP_CASE_COUNT(cases), children,
                               PP_CASE_COUNT(children));
}
