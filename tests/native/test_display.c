// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S5.1.5: the display group of paneport/display.h and the display members of the Wine bridge
// (C-0005 sections 2 and 3). The first two cases run against the fake of the Wine fork in
// fake_wine_fork.c, which receives the bridge at the session's start, as the fork does. The other
// cases reach the bridge's two display functions, the very ones that the session's table holds,
// through display_state.h, since a fork would only call them through the table.

#include <dlfcn.h>
#include <limits.h>
#include <math.h>
#include <pthread.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

#include "display_state.h"
#include "paneport/display.h"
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

enum { MAX_CALLS = 16 };

// What a display handler heard: each call's display, and whether the call ran on the thread that
// is recorded as the main thread, the one that called pp_init.
typedef struct recorder_t {
    pthread_t main_thread;
    pp_wine_display_t calls[MAX_CALLS];
    bool on_main_thread[MAX_CALLS];
    uint32_t count;
    // The values of get_display inside the handler agreed with the call's, and set_display_handler
    // inside the handler was refused.
    bool inside_agreed;
    bool inside_refused;
} recorder_t;

static void init_recorder(recorder_t *recorder) {
    memset(recorder, 0, sizeof *recorder);
    recorder->main_thread = pthread_self();
    recorder->inside_agreed = true;
    recorder->inside_refused = true;
}

static void record_display(const pp_wine_display_t *display, void *user_data) {
    recorder_t *recorder = user_data;
    pp_wine_display_t inside = {.struct_size = (uint32_t)sizeof inside};
    // Member by member, because the struct holds doubles and a pointer.
    if (pp_display_bridge_get(&inside) != PP_WINE_OK ||
        inside.struct_size != display->struct_size || inside.attached != display->attached ||
        inside.width != display->width || inside.height != display->height ||
        inside.scale != display->scale || inside.refresh_rate != display->refresh_rate ||
        inside.layer != display->layer || inside.serial != display->serial) {
        recorder->inside_agreed = false;
    }
    if (pp_display_bridge_set_handler(NULL, NULL) != PP_WINE_E_BUSY) {
        recorder->inside_refused = false;
    }
    if (recorder->count < (uint32_t)MAX_CALLS) {
        recorder->calls[recorder->count] = *display;
        recorder->on_main_thread[recorder->count] =
            pthread_equal(pthread_self(), recorder->main_thread) != 0;
    }
    recorder->count++;
}

static pp_display_size_t make_size(double width, double height, double scale, double rate) {
    const pp_display_size_t size = {
        .struct_size = (uint32_t)sizeof(pp_display_size_t),
        .reserved = 0U,
        .width = width,
        .height = height,
        .scale = scale,
        .refresh_rate = rate,
    };
    return size;
}

// Reads the display through the bridge.
static pp_wine_display_t read_display(void) {
    pp_wine_display_t display = {.struct_size = (uint32_t)sizeof(pp_wine_display_t)};
    PP_CHECK_EQUAL(pp_display_bridge_get(&display), PP_WINE_OK);
    return display;
}

// Checks what get_display reports: attached or not, the pixels, the layer and the serial.
static void check_display(uint32_t attached, uint32_t width, uint32_t height, const void *layer,
                          uint64_t serial) {
    const pp_wine_display_t display = read_display();
    PP_CHECK_EQUAL(display.attached, attached);
    PP_CHECK_EQUAL(display.width, width);
    PP_CHECK_EQUAL(display.height, height);
    PP_CHECK(display.layer == layer);
    PP_CHECK_EQUAL(display.serial, serial);
    if (attached == 0U) {
        PP_CHECK(display.scale == 0.0);
        PP_CHECK(display.refresh_rate == 0.0);
    }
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

// Finds a function of the fake that the host loaded, as the host finds the fork's.
static void *find_fake(const fixture_t *fixture, const char *name, void **module) {
    *module = dlopen(fixture->library, RTLD_NOW | RTLD_NOLOAD);
    PP_CHECK(*module != NULL);
    void *symbol = dlsym(*module, name);
    PP_CHECK(symbol != NULL);
    return symbol;
}

static int call_fake(const fixture_t *fixture, const char *name) {
    void *module = NULL;
    void *symbol = find_fake(fixture, name, &module);
    int (*function)(void) = NULL;
    memcpy((void *)&function, (const void *)&symbol, sizeof function);
    const int result = function();
    PP_CHECK_EQUAL(dlclose(module), 0);
    return result;
}

static int read_through_fake(const fixture_t *fixture, pp_wine_display_t *display) {
    void *module = NULL;
    void *symbol = find_fake(fixture, "fake_fork_display_read", &module);
    int (*function)(pp_wine_display_t *) = NULL;
    memcpy((void *)&function, (const void *)&symbol, sizeof function);
    const int result = function(display);
    PP_CHECK_EQUAL(dlclose(module), 0);
    return result;
}

// Copies what the fake's handler heard.
static void fake_report(const fixture_t *fixture, char *text, size_t size) {
    void *module = NULL;
    void *symbol = find_fake(fixture, "fake_fork_display_report", &module);
    const char *(*function)(void) = NULL;
    memcpy((void *)&function, (const void *)&symbol, sizeof function);
    PP_CHECK(snprintf(text, size, "%s", function()) >= 0);
    PP_CHECK_EQUAL(dlclose(module), 0);
}

// The entry that the fake's handler writes for a call, in the form of fake_fork_display_report.
static void expect_entry(char *expected, size_t size, const char *fields, const void *layer,
                         unsigned serial) {
    const size_t length = strlen(expected);
    PP_CHECK(snprintf(expected + length, size - length, "%s layer=%p serial=%u same=1;", fields,
                      layer, serial) > 0);
}

// Attach, resize and detach reach a fork's handler through the bridge that the session gave it,
// in order, with the given values in pixels and the serials that count the calls, and the
// fork's get_display reads the same values (C-0005 sections 2 and 3).
static void changes_reach_the_fork_in_order(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    start_session(&fixture);
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_display_register"), PP_WINE_OK);

    // Registering does not call the handler, and nothing is attached yet.
    char report[1024];
    fake_report(&fixture, report, sizeof report);
    PP_CHECK_TEXT(report, "");
    pp_wine_display_t read = {.struct_size = 0U};
    PP_CHECK_EQUAL(read_through_fake(&fixture, &read), PP_WINE_OK);
    PP_CHECK_EQUAL(read.attached, 0U);
    PP_CHECK_EQUAL(read.serial, 0U);
    PP_CHECK(read.layer == NULL);

    int marker = 0;
    void *const layer = &marker;
    const pp_display_size_t portrait = make_size(390.0, 844.0, 3.0, 120.0);
    const pp_display_size_t landscape = make_size(844.0, 390.0, 3.0, 60.0);
    PP_CHECK_EQUAL(pp_display_attach(layer, &portrait), PP_OK);
    PP_CHECK_EQUAL(read_through_fake(&fixture, &read), PP_WINE_OK);
    PP_CHECK_EQUAL(read.attached, 1U);
    PP_CHECK_EQUAL(read.width, 1170U);
    PP_CHECK_EQUAL(read.height, 2532U);
    PP_CHECK(read.scale == 3.0);
    PP_CHECK(read.refresh_rate == 120.0);
    PP_CHECK(read.layer == layer);
    PP_CHECK_EQUAL(read.serial, 1U);
    PP_CHECK_EQUAL(pp_display_resize(&landscape), PP_OK);
    PP_CHECK_EQUAL(pp_display_detach(), PP_OK);

    char expected[1024] = "";
    expect_entry(expected, sizeof expected, "attached=1 size=1170x2532 scale=3 rate=120", layer,
                 1U);
    expect_entry(expected, sizeof expected, "attached=1 size=2532x1170 scale=3 rate=60", layer, 2U);
    expect_entry(expected, sizeof expected, "attached=0 size=0x0 scale=0 rate=0", NULL, 3U);
    fake_report(&fixture, report, sizeof report);
    PP_CHECK_TEXT(report, expected);

    PP_CHECK_EQUAL(read_through_fake(&fixture, &read), PP_WINE_OK);
    PP_CHECK_EQUAL(read.attached, 0U);
    PP_CHECK_EQUAL(read.serial, 3U);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The fork's library stays loaded after its session ended, so its handler stays registered and
// hears of a display that comes after the session.
static void handler_stays_after_the_session(void) {
    fixture_t fixture;
    make_fixture(&fixture);
    pp_start_host(NULL);
    start_session(&fixture);
    PP_CHECK_EQUAL(call_fake(&fixture, "fake_fork_display_register"), PP_WINE_OK);
    PP_CHECK_EQUAL(pp_session_stop(), PP_OK);

    int marker = 0;
    const pp_display_size_t size = make_size(390.0, 844.0, 3.0, 120.0);
    PP_CHECK_EQUAL(pp_display_attach(&marker, &size), PP_OK);
    char expected[1024] = "";
    expect_entry(expected, sizeof expected, "attached=1 size=1170x2532 scale=3 rate=120", &marker,
                 1U);
    char report[1024];
    fake_report(&fixture, report, sizeof report);
    PP_CHECK_TEXT(report, expected);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// --- The display group ------------------------------------------------------------------------

// What a thread other than the main thread gets from each function, and that nothing changed.
static void *call_from_another_thread(void *argument) {
    recorder_t *recorder = argument;
    const uint32_t calls_before = recorder->count;
    int marker = 0;
    const pp_display_size_t size = make_size(390.0, 844.0, 3.0, 120.0);
    PP_CHECK_EQUAL(pp_display_attach(&marker, &size), PP_E_WRONG_THREAD);
    PP_CHECK(strstr(pp_last_error(), "main thread") != NULL);
    PP_CHECK_EQUAL(pp_display_resize(&size), PP_E_WRONG_THREAD);
    PP_CHECK_EQUAL(pp_display_detach(), PP_E_WRONG_THREAD);
    PP_CHECK_EQUAL(recorder->count, calls_before);
    return NULL;
}

// A call from a thread other than the main thread is refused, also with a layer attached, and
// changes nothing and calls no handler.
static void another_thread_is_refused(void) {
    pp_start_host(NULL);
    recorder_t recorder;
    init_recorder(&recorder);
    PP_CHECK_EQUAL(pp_display_bridge_set_handler(record_display, &recorder), PP_WINE_OK);
    pp_join_thread(pp_start_thread(call_from_another_thread, &recorder));
    check_display(0U, 0U, 0U, NULL, 0U);

    int marker = 0;
    const pp_display_size_t size = make_size(390.0, 844.0, 3.0, 120.0);
    PP_CHECK_EQUAL(pp_display_attach(&marker, &size), PP_OK);
    pp_join_thread(pp_start_thread(call_from_another_thread, &recorder));
    PP_CHECK_EQUAL(recorder.count, 1U);
    check_display(1U, 1170U, 2532U, &marker, 1U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// Before pp_init and after pp_shutdown every function says that the host is not running, and a
// call after pp_shutdown does not reach the handler either.
static void refused_without_a_host(void) {
    int marker = 0;
    const pp_display_size_t size = make_size(390.0, 844.0, 3.0, 120.0);
    PP_CHECK_EQUAL(pp_display_attach(&marker, &size), PP_E_NOT_INITIALIZED);
    PP_CHECK(strstr(pp_last_error(), "pp_init") != NULL);
    PP_CHECK_EQUAL(pp_display_resize(&size), PP_E_NOT_INITIALIZED);
    PP_CHECK_EQUAL(pp_display_detach(), PP_E_NOT_INITIALIZED);

    pp_start_host(NULL);
    recorder_t recorder;
    init_recorder(&recorder);
    PP_CHECK_EQUAL(pp_display_bridge_set_handler(record_display, &recorder), PP_WINE_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK_EQUAL(pp_display_attach(&marker, &size), PP_E_NOT_INITIALIZED);
    PP_CHECK_EQUAL(pp_display_resize(&size), PP_E_NOT_INITIALIZED);
    PP_CHECK_EQUAL(pp_display_detach(), PP_E_NOT_INITIALIZED);
    PP_CHECK_EQUAL(recorder.count, 0U);
}

// Checks that a call with a size that the host must refuse fails with PP_E_INVALID_ARGUMENT and
// a message, whether it attaches or resizes.
static void check_refused(const pp_display_size_t *size, bool attached) {
    int marker = 0;
    pp_status_t status = PP_OK;
    if (attached) {
        status = pp_display_resize(size);
    } else {
        status = pp_display_attach(&marker, size);
    }
    PP_CHECK_EQUAL(status, PP_E_INVALID_ARGUMENT);
    PP_CHECK(pp_last_error()[0] != '\0');
}

// Every argument that the host must refuse, for the attach and for the resize, and each refusal
// leaves the display, its serial and the handler's count as they were.
static void invalid_arguments_change_nothing(void) {
    pp_start_host(NULL);
    recorder_t recorder;
    init_recorder(&recorder);
    PP_CHECK_EQUAL(pp_display_bridge_set_handler(record_display, &recorder), PP_WINE_OK);

    int marker = 0;
    const pp_display_size_t good = make_size(390.0, 844.0, 3.0, 120.0);
    PP_CHECK_EQUAL(pp_display_attach(NULL, &good), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_display_attach(&marker, NULL), PP_E_INVALID_ARGUMENT);

    pp_display_size_t too_small = good;
    too_small.struct_size = (uint32_t)sizeof(pp_display_size_t) - 1U;
    pp_display_size_t reserved = good;
    reserved.reserved = 1U;
    const pp_display_size_t cases[] = {
        too_small,
        reserved,
        make_size(NAN, 844.0, 3.0, 120.0),
        make_size(390.0, INFINITY, 3.0, 120.0),
        make_size(390.0, 844.0, NAN, 120.0),
        make_size(390.0, 844.0, 3.0, NAN),
        make_size(390.0, 844.0, 3.0, -INFINITY),
        make_size(390.0, 844.0, 0.49, 120.0),
        make_size(390.0, 844.0, 8.01, 120.0),
        make_size(390.0, 844.0, 0.0, 120.0),
        make_size(390.0, 844.0, 3.0, 0.99),
        make_size(390.0, 844.0, 3.0, 1000.5),
        make_size(390.0, 844.0, 3.0, 0.0),
        make_size(0.0, 844.0, 3.0, 120.0),
        make_size(390.0, -844.0, 3.0, 120.0),
        // Below one pixel: 0.4 points at scale 1 round to 0.
        make_size(0.4, 844.0, 1.0, 60.0),
        make_size(390.0, 0.49, 1.0, 60.0),
        // Above 16384 pixels once rounded: 16384.5 rounds to 16385, and 5462 times 3 is 16386.
        make_size(16384.5, 844.0, 1.0, 60.0),
        make_size(390.0, 5462.0, 3.0, 60.0),
        make_size(1.0e300, 844.0, 8.0, 60.0),
    };
    for (size_t index = 0U; index < sizeof cases / sizeof cases[0]; index++) {
        check_refused(&cases[index], false);
        check_display(0U, 0U, 0U, NULL, 0U);
    }
    PP_CHECK_EQUAL(recorder.count, 0U);

    PP_CHECK_EQUAL(pp_display_attach(&marker, &good), PP_OK);
    PP_CHECK_EQUAL(pp_display_resize(NULL), PP_E_INVALID_ARGUMENT);
    for (size_t index = 0U; index < sizeof cases / sizeof cases[0]; index++) {
        check_refused(&cases[index], true);
        check_display(1U, 1170U, 2532U, &marker, 1U);
    }
    PP_CHECK_EQUAL(recorder.count, 1U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The pixel size is the points times the scale, rounded to the nearest integer, and the limits
// are inclusive: 1 pixel, 16384 pixels, scale 0.5 and 8, refresh rate 1 and 1000. A struct_size
// above ours is fine.
static void pixels_and_limits(void) {
    pp_start_host(NULL);
    recorder_t recorder;
    init_recorder(&recorder);
    PP_CHECK_EQUAL(pp_display_bridge_set_handler(record_display, &recorder), PP_WINE_OK);
    int marker = 0;

    pp_display_size_t larger = make_size(390.4, 100.5, 3.0, 59.94);
    larger.struct_size += 8U;
    PP_CHECK_EQUAL(pp_display_attach(&marker, &larger), PP_OK);
    check_display(1U, 1171U, 302U, &marker, 1U);
    PP_CHECK(read_display().refresh_rate == 59.94);

    const pp_display_size_t smallest = make_size(2.0, 2.0, 0.5, 1.0);
    PP_CHECK_EQUAL(pp_display_resize(&smallest), PP_OK);
    check_display(1U, 1U, 1U, &marker, 2U);
    const pp_display_size_t one_pixel = make_size(0.5, 0.5, 1.0, 1000.0);
    PP_CHECK_EQUAL(pp_display_resize(&one_pixel), PP_OK);
    check_display(1U, 1U, 1U, &marker, 3U);
    const pp_display_size_t largest = make_size(2048.0, 2048.0, 8.0, 1000.0);
    PP_CHECK_EQUAL(pp_display_resize(&largest), PP_OK);
    check_display(1U, 16384U, 16384U, &marker, 4U);
    PP_CHECK(read_display().scale == 8.0);
    PP_CHECK(read_display().refresh_rate == 1000.0);
    const pp_display_size_t rounded_down = make_size(16384.4, 1.0, 1.0, 60.0);
    PP_CHECK_EQUAL(pp_display_resize(&rounded_down), PP_OK);
    check_display(1U, 16384U, 1U, &marker, 5U);
    PP_CHECK_EQUAL(recorder.count, 5U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// The calls that the state forbids: a second attach is busy, and a resize or a detach without a
// layer has no display. Each refusal changes nothing, and a layer can be attached again after a
// detach, with the serial counting on.
static void busy_and_no_display(void) {
    pp_start_host(NULL);
    recorder_t recorder;
    init_recorder(&recorder);
    PP_CHECK_EQUAL(pp_display_bridge_set_handler(record_display, &recorder), PP_WINE_OK);
    int first = 0;
    int second = 0;
    const pp_display_size_t size = make_size(390.0, 844.0, 3.0, 120.0);
    const pp_display_size_t other = make_size(844.0, 390.0, 2.0, 60.0);

    PP_CHECK_EQUAL(pp_display_resize(&size), PP_E_NO_DISPLAY);
    PP_CHECK(strstr(pp_last_error(), "pp_display_attach") != NULL);
    PP_CHECK_EQUAL(pp_display_detach(), PP_E_NO_DISPLAY);
    PP_CHECK_EQUAL(recorder.count, 0U);
    check_display(0U, 0U, 0U, NULL, 0U);

    PP_CHECK_EQUAL(pp_display_attach(&first, &size), PP_OK);
    PP_CHECK_EQUAL(pp_display_attach(&second, &other), PP_E_BUSY);
    PP_CHECK(strstr(pp_last_error(), "pp_display_detach") != NULL);
    PP_CHECK_EQUAL(recorder.count, 1U);
    check_display(1U, 1170U, 2532U, &first, 1U);

    PP_CHECK_EQUAL(pp_display_detach(), PP_OK);
    PP_CHECK_EQUAL(pp_display_detach(), PP_E_NO_DISPLAY);
    PP_CHECK_EQUAL(pp_display_resize(&other), PP_E_NO_DISPLAY);
    check_display(0U, 0U, 0U, NULL, 2U);

    PP_CHECK_EQUAL(pp_display_attach(&second, &other), PP_OK);
    check_display(1U, 1688U, 780U, &second, 3U);
    PP_CHECK_EQUAL(recorder.count, 3U);

    // The calls came in order, each on the main thread, with the display that it left.
    PP_CHECK_EQUAL(recorder.calls[0].attached, 1U);
    PP_CHECK_EQUAL(recorder.calls[0].serial, 1U);
    PP_CHECK_EQUAL(recorder.calls[1].attached, 0U);
    PP_CHECK_EQUAL(recorder.calls[1].serial, 2U);
    PP_CHECK(recorder.calls[1].layer == NULL);
    PP_CHECK_EQUAL(recorder.calls[2].width, 1688U);
    PP_CHECK(recorder.calls[2].layer == &second);
    for (uint32_t index = 0U; index < recorder.count; index++) {
        PP_CHECK(recorder.on_main_thread[index]);
        PP_CHECK_EQUAL(recorder.calls[index].struct_size, sizeof(pp_wine_display_t));
    }
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// get_display refuses a missing struct and one smaller than version 3's, and leaves a larger
// caller's struct_size and the rest of its struct alone. Inside the handler it reads the display
// of the call, and set_display_handler is refused there, which the recorder checks on each call.
static void display_is_readable_inside_the_handler(void) {
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_display_bridge_get(NULL), PP_WINE_E_INVALID_ARGUMENT);
    pp_wine_display_t small = {.struct_size = (uint32_t)sizeof(pp_wine_display_t) - 1U};
    PP_CHECK_EQUAL(pp_display_bridge_get(&small), PP_WINE_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(small.attached, 0U);

    struct {
        pp_wine_display_t display;
        uint64_t beyond;
    } larger = {.display = {.struct_size = (uint32_t)sizeof larger}, .beyond = 77U};
    PP_CHECK_EQUAL(pp_display_bridge_get(&larger.display), PP_WINE_OK);
    PP_CHECK_EQUAL(larger.display.struct_size, sizeof larger);
    PP_CHECK_EQUAL(larger.beyond, 77U);

    recorder_t recorder;
    init_recorder(&recorder);
    PP_CHECK_EQUAL(pp_display_bridge_set_handler(record_display, &recorder), PP_WINE_OK);
    int marker = 0;
    const pp_display_size_t size = make_size(390.0, 844.0, 3.0, 120.0);
    PP_CHECK_EQUAL(pp_display_attach(&marker, &size), PP_OK);
    PP_CHECK_EQUAL(pp_display_resize(&size), PP_OK);
    PP_CHECK_EQUAL(pp_display_detach(), PP_OK);
    PP_CHECK_EQUAL(recorder.count, 3U);
    PP_CHECK(recorder.inside_agreed);
    PP_CHECK(recorder.inside_refused);
    // Outside the handler the same call works, and a replaced handler is not called again.
    PP_CHECK_EQUAL(pp_display_bridge_set_handler(NULL, NULL), PP_WINE_OK);
    PP_CHECK_EQUAL(pp_display_attach(&marker, &size), PP_OK);
    PP_CHECK_EQUAL(recorder.count, 3U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// Whether the fork's driver has loaded, as the app asks before it detaches for an inactive scene.
static uint32_t driver_loaded(void) {
    uint32_t loaded = 77U;
    PP_CHECK_EQUAL(pp_display_driver_loaded(&loaded), PP_OK);
    return loaded;
}

// The order that would leave a session without a picture: the scene goes inactive before the
// program's first window. The app sees that no driver has loaded and keeps the layer, so the
// driver finds it when it registers and asks; from then on the app detaches and attaches again,
// and the driver hears both.
static void layer_stays_until_the_driver_has_loaded(void) {
    pp_start_host(NULL);
    int marker = 0;
    const pp_display_size_t size = make_size(390.0, 844.0, 3.0, 120.0);
    PP_CHECK_EQUAL(driver_loaded(), 0U);
    PP_CHECK_EQUAL(pp_display_attach(&marker, &size), PP_OK);
    PP_CHECK_EQUAL(driver_loaded(), 0U);

    recorder_t recorder;
    init_recorder(&recorder);
    PP_CHECK_EQUAL(pp_display_bridge_set_handler(record_display, &recorder), PP_WINE_OK);
    PP_CHECK_EQUAL(driver_loaded(), 1U);
    check_display(1U, 1170U, 2532U, &marker, 1U);

    PP_CHECK_EQUAL(pp_display_detach(), PP_OK);
    PP_CHECK_EQUAL(driver_loaded(), 1U);
    PP_CHECK_EQUAL(pp_display_attach(&marker, &size), PP_OK);
    PP_CHECK_EQUAL(recorder.count, 2U);
    PP_CHECK_EQUAL(recorder.calls[0].attached, 0U);
    PP_CHECK_EQUAL(recorder.calls[1].attached, 1U);

    PP_CHECK_EQUAL(pp_display_driver_loaded(NULL), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_display_bridge_set_handler(NULL, NULL), PP_WINE_OK);
    PP_CHECK_EQUAL(driver_loaded(), 0U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    uint32_t untouched = 77U;
    PP_CHECK_EQUAL(pp_display_driver_loaded(&untouched), PP_E_NOT_INITIALIZED);
    PP_CHECK_EQUAL(untouched, 77U);
}

// What the two threads of the waiting test share.
typedef struct wait_context_t {
    recorder_t recorder;
    _Atomic(bool) entered;
    _Atomic(bool) removal_returned;
    _Atomic(bool) removal_returned_inside;
} wait_context_t;

// A handler that stays inside for a while, and notes whether the removal of the handler returned
// meanwhile, which it must not.
static void slow_display_handler(const pp_wine_display_t *display, void *user_data) {
    wait_context_t *context = user_data;
    record_display(display, &context->recorder);
    atomic_store(&context->entered, true);
    for (int round = 0; round < 200; round++) {
        pp_sleep_milliseconds(1);
        if (atomic_load(&context->removal_returned)) {
            atomic_store(&context->removal_returned_inside, true);
        }
    }
}

static void *remove_the_handler(void *argument) {
    wait_context_t *context = argument;
    pp_wait_for_flag(&context->entered);
    PP_CHECK_EQUAL(pp_display_bridge_set_handler(NULL, NULL), PP_WINE_OK);
    atomic_store(&context->removal_returned, true);
    return NULL;
}

// set_display_handler(NULL) from another thread waits for a handler that runs: it returns only
// after the attach that runs the handler has finished, so that the fork may unload its code.
static void removing_the_handler_waits(void) {
    pp_start_host(NULL);
    static wait_context_t context;
    init_recorder(&context.recorder);
    PP_CHECK_EQUAL(pp_display_bridge_set_handler(slow_display_handler, &context), PP_WINE_OK);
    const pthread_t remover = pp_start_thread(remove_the_handler, &context);

    int marker = 0;
    const pp_display_size_t size = make_size(390.0, 844.0, 3.0, 120.0);
    PP_CHECK_EQUAL(pp_display_attach(&marker, &size), PP_OK);
    pp_join_thread(remover);
    PP_CHECK(atomic_load(&context.removal_returned));
    PP_CHECK(!atomic_load(&context.removal_returned_inside));
    PP_CHECK_EQUAL(context.recorder.count, 1U);

    // The handler is gone: a resize reaches nobody.
    PP_CHECK_EQUAL(pp_display_resize(&size), PP_OK);
    PP_CHECK_EQUAL(context.recorder.count, 1U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

// pp_shutdown detaches a layer that is still attached, first: the handler hears the detach, and
// the shutdown still succeeds, without an error message. Without a layer it calls no handler.
static void shutdown_detaches(void) {
    pp_start_host(NULL);
    recorder_t recorder;
    init_recorder(&recorder);
    PP_CHECK_EQUAL(pp_display_bridge_set_handler(record_display, &recorder), PP_WINE_OK);
    int marker = 0;
    const pp_display_size_t size = make_size(390.0, 844.0, 3.0, 120.0);
    PP_CHECK_EQUAL(pp_display_attach(&marker, &size), PP_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK_EQUAL(recorder.count, 2U);
    PP_CHECK_EQUAL(recorder.calls[1].attached, 0U);
    PP_CHECK_EQUAL(recorder.calls[1].serial, 2U);
    PP_CHECK(recorder.calls[1].layer == NULL);
    PP_CHECK(recorder.on_main_thread[1]);
    check_display(0U, 0U, 0U, NULL, 2U);
}

static void shutdown_without_a_layer_calls_nothing(void) {
    pp_start_host(NULL);
    recorder_t recorder;
    init_recorder(&recorder);
    PP_CHECK_EQUAL(pp_display_bridge_set_handler(record_display, &recorder), PP_WINE_OK);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK_EQUAL(recorder.count, 0U);
    PP_CHECK_TEXT(pp_last_error(), "");
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"changes_reach_the_fork_in_order", changes_reach_the_fork_in_order},
        {"handler_stays_after_the_session", handler_stays_after_the_session},
        {"another_thread_is_refused", another_thread_is_refused},
        {"refused_without_a_host", refused_without_a_host},
        {"invalid_arguments_change_nothing", invalid_arguments_change_nothing},
        {"pixels_and_limits", pixels_and_limits},
        {"busy_and_no_display", busy_and_no_display},
        {"display_is_readable_inside_the_handler", display_is_readable_inside_the_handler},
        {"layer_stays_until_the_driver_has_loaded", layer_stays_until_the_driver_has_loaded},
        {"removing_the_handler_waits", removing_the_handler_waits},
        {"shutdown_detaches", shutdown_detaches},
        {"shutdown_without_a_layer_calls_nothing", shutdown_without_a_layer_calls_nothing},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
