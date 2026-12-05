// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S6.2.2: the audio group of paneport/audio.h and the audio members of the Wine bridge
// (C-0005 sections 2 and 3). The first two cases run against the fake of the Wine fork in
// fake_wine_fork.c, which receives the bridge at the session's start, as the fork does, and keeps
// a fake output. The other cases reach the bridge's two audio functions, the very ones that the
// session's table holds, through audio_state.h, with a fake output of their own.

#include <dlfcn.h>
#include <limits.h>
#include <pthread.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

#include "audio_state.h"
#include "paneport/audio.h"
#include "paneport/host.h"
#include "paneport/session.h"
#include "paneport/testing.h"
#include "paneport/wine_bridge.h"
#include "pp_check.h"
#include "test_support.h"
#include "wine_session.h"

#ifndef FAKE_FORK_PATH
#error "CMake passes the path of the fake fork's module as FAKE_FORK_PATH."
#endif

// A fake audio output, as the fork's driver keeps one: it stops when audio pauses and starts again
// when it resumes.
typedef struct output_t {
    pthread_t main_thread;
    bool running;
    unsigned stops;
    unsigned starts;
    // Every call came on the main thread, read the value it was given, and had
    // set_audio_handler refused from inside it.
    bool on_main_thread;
    bool inside_agreed;
    bool inside_refused;
} output_t;

static void init_output(output_t *output) {
    memset(output, 0, sizeof *output);
    output->main_thread = pthread_self();
    output->running = true;
    output->on_main_thread = true;
    output->inside_agreed = true;
    output->inside_refused = true;
}

static void drive_output(uint32_t active, void *user_data) {
    output_t *output = user_data;
    output->on_main_thread =
        output->on_main_thread && pthread_equal(pthread_self(), output->main_thread) != 0;
    output->inside_agreed = output->inside_agreed && pp_audio_bridge_get_active() == active;
    output->inside_refused =
        output->inside_refused && pp_audio_bridge_set_handler(NULL, NULL) == PP_WINE_E_BUSY;
    if (active == 0U) {
        output->running = false;
        output->stops++;
    } else {
        output->running = true;
        output->starts++;
    }
}

// Checks the output's state, how often it stopped and started, and that every call was as the
// header says.
static void check_output(const output_t *output, bool running, unsigned stops, unsigned starts) {
    PP_CHECK_EQUAL(output->running, running);
    PP_CHECK_EQUAL(output->stops, stops);
    PP_CHECK_EQUAL(output->starts, starts);
    PP_CHECK(output->on_main_thread);
    PP_CHECK(output->inside_agreed);
    PP_CHECK(output->inside_refused);
}

// --- The fake of the Wine fork ----------------------------------------------------------------

typedef struct fixture_t {
    char runtime[PATH_MAX];
    char prefix[PATH_MAX];
    char library[PATH_MAX];
} fixture_t;

// A runtime folder whose ntdll.so is the fake, and a prefix, as test_session.c makes them.
static void make_fixture(fixture_t *fixture) {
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

static void start_session(const fixture_t *fixture) {
    PP_CHECK_EQUAL(pp_test_jit_set_ready(1U), PP_OK);
    const pp_session_config_t config = {
        .struct_size = (uint32_t)sizeof(pp_session_config_t),
        .architecture = PP_ARCHITECTURE_X86_64,
        .prefix_folder = fixture->prefix,
        .runtime_folder = fixture->runtime,
        .environment = NULL,
    };
    PP_CHECK_EQUAL(pp_session_start(&config), PP_OK);
}

static void *find_fake(const fixture_t *fixture, const char *name, void **module) {
    *module = dlopen(fixture->library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(*module != NULL);
    void *symbol = dlsym(*module, name);
    PP_CHECK(symbol != NULL);
    return symbol;
}

static int register_in_fake(const fixture_t *fixture) {
    void *module = NULL;
    void *symbol = find_fake(fixture, "fake_fork_audio_register", &module);
    int (*function)(void) = NULL;
    memcpy((void *)&function, (const void *)&symbol, sizeof function);
    const int result = function();
    PP_CHECK_EQUAL(dlclose(module), 0);
    return result;
}

static void fake_report(const fixture_t *fixture, char *text, size_t size) {
    void *module = NULL;
    void *symbol = find_fake(fixture, "fake_fork_audio_report", &module);
    const char *(*function)(void) = NULL;
    memcpy((void *)&function, (const void *)&symbol, sizeof function);
    PP_CHECK(snprintf(text, size, "%s", function()) >= 0);
    PP_CHECK_EQUAL(dlclose(module), 0);
}

// Inactive stops the fork's output and active starts it again, through the bridge that the session
// gave the fork, and a call with the value already in force reaches nobody.
static void changes_reach_the_fork(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    start_session(&fixture);
    PP_CHECK_EQUAL(register_in_fake(&fixture), PP_WINE_OK);

    // Registering does not call the handler, and audio is active from the start.
    char report[256];
    fake_report(&fixture, report, sizeof report);
    PP_CHECK_TEXT(report, "");
    PP_CHECK_EQUAL(pp_audio_set_active(1U), PP_OK);
    fake_report(&fixture, report, sizeof report);
    PP_CHECK_TEXT(report, "");

    PP_CHECK_EQUAL(pp_audio_set_active(0U), PP_OK);
    PP_CHECK_EQUAL(pp_audio_set_active(0U), PP_OK);
    PP_CHECK_EQUAL(pp_audio_set_active(1U), PP_OK);
    PP_CHECK_EQUAL(pp_audio_set_active(1U), PP_OK);
    fake_report(&fixture, report, sizeof report);
    PP_CHECK_TEXT(report, "stop read=0;start read=1;");
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The fork's library stays loaded after its session ended, so its handler stays registered.
static void handler_stays_after_the_session(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    start_session(&fixture);
    PP_CHECK_EQUAL(register_in_fake(&fixture), PP_WINE_OK);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);

    PP_CHECK_EQUAL(pp_audio_set_active(0U), PP_OK);
    char report[256];
    fake_report(&fixture, report, sizeof report);
    PP_CHECK_TEXT(report, "stop read=0;");
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// --- The audio group ------------------------------------------------------------------------

// Inactive stops the output, active restarts it, repeated calls change nothing, and a handler that
// was removed hears nothing more.
static void output_stops_and_restarts(void) {
    pp_start_host(NULL);
    output_t output;
    init_output(&output);
    PP_CHECK_EQUAL(pp_audio_bridge_get_active(), 1U);
    PP_CHECK_EQUAL(pp_audio_bridge_set_handler(drive_output, &output), PP_WINE_OK);
    check_output(&output, true, 0U, 0U);

    PP_CHECK_EQUAL(pp_audio_set_active(1U), PP_OK);
    check_output(&output, true, 0U, 0U);
    PP_CHECK_EQUAL(pp_audio_set_active(0U), PP_OK);
    check_output(&output, false, 1U, 0U);
    PP_CHECK_EQUAL(pp_audio_bridge_get_active(), 0U);
    PP_CHECK_EQUAL(pp_audio_set_active(0U), PP_OK);
    check_output(&output, false, 1U, 0U);
    PP_CHECK_EQUAL(pp_audio_set_active(1U), PP_OK);
    check_output(&output, true, 1U, 1U);
    PP_CHECK_EQUAL(pp_audio_bridge_get_active(), 1U);
    PP_CHECK_EQUAL(pp_audio_set_active(1U), PP_OK);
    check_output(&output, true, 1U, 1U);

    PP_CHECK_EQUAL(pp_audio_bridge_set_handler(NULL, NULL), PP_WINE_OK);
    PP_CHECK_EQUAL(pp_audio_set_active(0U), PP_OK);
    check_output(&output, true, 1U, 1U);
    PP_CHECK_EQUAL(pp_audio_bridge_get_active(), 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void *call_from_another_thread(void *argument) {
    (void)argument;
    PP_CHECK_EQUAL(pp_audio_set_active(0U), PP_E_WRONG_THREAD);
    PP_CHECK(strstr(pp_last_error(), "main thread") != NULL);
    return NULL;
}

// The calls that the rules refuse change nothing and reach no handler: before pp_init and after
// pp_shutdown, from another thread, and with a value other than 0 or 1.
static void refused_calls_change_nothing(void) {
    PP_CHECK_EQUAL(pp_audio_set_active(0U), PP_E_NOT_INITIALIZED);
    PP_CHECK(strstr(pp_last_error(), "pp_init") != NULL);
    PP_CHECK_EQUAL(pp_audio_bridge_get_active(), 1U);

    pp_start_host(NULL);
    output_t output;
    init_output(&output);
    PP_CHECK_EQUAL(pp_audio_bridge_set_handler(drive_output, &output), PP_WINE_OK);
    pp_join_thread(pp_start_thread(call_from_another_thread, NULL));
    PP_CHECK_EQUAL(pp_audio_set_active(2U), PP_E_INVALID_ARGUMENT);
    PP_CHECK(pp_last_error()[0] != '\0');
    PP_CHECK_EQUAL(pp_audio_set_active(255U), PP_E_INVALID_ARGUMENT);
    check_output(&output, true, 0U, 0U);
    PP_CHECK_EQUAL(pp_audio_bridge_get_active(), 1U);

    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK_EQUAL(pp_audio_set_active(0U), PP_E_NOT_INITIALIZED);
    check_output(&output, true, 0U, 0U);
}

// What the two threads of the waiting test share.
typedef struct wait_context_t {
    _Atomic(bool) entered;
    _Atomic(bool) removal_returned;
    _Atomic(bool) removal_returned_inside;
    _Atomic(uint64_t) readers;
} wait_context_t;

// A handler that stays inside for a while, and notes whether the removal of the handler returned
// meanwhile, which it must not.
static void slow_audio_handler(uint32_t active, void *user_data) {
    (void)active;
    wait_context_t *context = user_data;
    atomic_store(&context->entered, true);
    for (int round = 0; round < 200; round++) {
        pp_sleep_milliseconds(1);
        if (atomic_load(&context->removal_returned)) {
            atomic_store(&context->removal_returned_inside, true);
        }
    }
}

// Reads the value while the handler runs, as a stream that starts on another thread would, and
// then removes the handler.
static void *read_and_remove(void *argument) {
    wait_context_t *context = argument;
    pp_wait_for_flag(&context->entered);
    if (pp_audio_bridge_get_active() == 0U) {
        atomic_fetch_add(&context->readers, 1U);
    }
    PP_CHECK_EQUAL(pp_audio_bridge_set_handler(NULL, NULL), PP_WINE_OK);
    atomic_store(&context->removal_returned, true);
    return NULL;
}

// set_audio_handler(NULL) from another thread waits for a handler that runs, while
// get_audio_active does not wait.
static void removing_the_handler_waits(void) {
    pp_start_host(NULL);
    static wait_context_t context;
    PP_CHECK_EQUAL(pp_audio_bridge_set_handler(slow_audio_handler, &context), PP_WINE_OK);
    const pthread_t remover = pp_start_thread(read_and_remove, &context);

    PP_CHECK_EQUAL(pp_audio_set_active(0U), PP_OK);
    pp_join_thread(remover);
    PP_CHECK_EQUAL(atomic_load(&context.readers), 1U);
    PP_CHECK(atomic_load(&context.removal_returned));
    PP_CHECK(!atomic_load(&context.removal_returned_inside));
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"changes_reach_the_fork", changes_reach_the_fork},
        {"handler_stays_after_the_session", handler_stays_after_the_session},
        {"output_stops_and_restarts", output_stops_and_restarts},
        {"refused_calls_change_nothing", refused_calls_change_nothing},
        {"removing_the_handler_waits", removing_the_handler_waits},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
