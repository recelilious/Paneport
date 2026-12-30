// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "watched.h"

#include <math.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "readback.h"
#include "show.h"

// The file with which the harness ends the program once it has played its script
// (PP_INPUT_DONE_FILE of tests/runtime/harness/input_script.h).
#define DONE_FILE L"C:\\paneport-tests\\input-done"

// The tone that the harness checks (PP_AUDIO_TONE_HZ and PP_AUDIO_TONE_SECONDS of
// tests/runtime/harness/audio_capture.h), as loud as that of tone.exe, and how much of the stream
// is written before the run ends. The buffer of the stream holds less than the difference.
#define TONE_HZ 440.0
#define TONE_SECONDS 2U
#define TONE_AMPLITUDE 0.25
#define TONE_WRITTEN_MS 2600U
#define TWO_PI 6.283185307179586

// When a run is given up that did not end by itself: the harness sees what was lit and fails it.
#define INPUT_LIMIT_MS 180000U
#define SOUND_LIMIT_MS 30000U

struct watch {
    enum watched_mode mode;
    struct readback readback;
    unsigned pictures;
    bool is_ready;
    bool failed;
    // Whether the program said that its sound does not move on.
    bool stood;
    uint64_t started;
    // What was lit in any picture, and the names that were printed last.
    struct lit ever;
    char shown[LIT_TEXT_BYTES];
};

// How far the stream of the tone has been written, in milliseconds, as its thread says.
static volatile LONG tone_written_ms;

static float tone_sample(uint64_t frame, uint32_t rate, enum beep_side side) {
    (void)side;
    (void)InterlockedExchange(&tone_written_ms, (LONG)(frame * 1000U / rate));
    if (frame >= (uint64_t)rate * TONE_SECONDS) {
        return 0.0F;
    }
    return (float)(TONE_AMPLITUDE * sin(TWO_PI * TONE_HZ * (double)frame / (double)rate));
}

static void add(struct lit *ever, const struct lit *lit) {
    for (unsigned part = 0U; part < PART_COUNT; part++) {
        ever->parts[part] = (ever->parts[part] || lit->parts[part]) != 0;
    }
    for (unsigned side = 0U; side < 2U; side++) {
        ever->sticks[side] |= lit->sticks[side];
        ever->full[side] = (ever->full[side] || lit->full[side]) != 0;
    }
    ever->motion |= lit->motion;
    if (lit->pointer > ever->pointer) {
        ever->pointer = lit->pointer;
        ever->pointer_x = lit->pointer_x;
        ever->pointer_y = lit->pointer_y;
    }
}

// Reads each picture, and with input prints what is lit whenever that has changed.
static void drawn(void *context, const struct drawing *drawing, const struct scene *scene) {
    struct watch *watch = context;
    struct lit lit;
    watch->pictures++;
    if (!readback_read(&watch->readback, drawing, scene, &lit)) {
        watch->failed = true;
        return;
    }
    add(&watch->ever, &lit);
    if (watch->mode != WATCHED_INPUT || !watch->is_ready) {
        return;
    }
    char names[LIT_TEXT_BYTES];
    readback_describe(&lit, names);
    if (strcmp(names, watch->shown) != 0) {
        (void)printf("input: lit %s\n", names);
        (void)fflush(stdout);
        memcpy(watch->shown, names, sizeof names);
    }
}

// Takes each line that the program prints.
static void said(void *context, const char *line) {
    struct watch *watch = context;
    watch->stood = (watch->stood || strcmp(line, "sound does not move on") == 0) != 0;
}

// Says that the program takes input, once it has shown a picture and has the focus, and ends it
// when the harness is done.
static void watch_input(struct watch *watch, HWND window, uint64_t run_ms) {
    if (!watch->is_ready && watch->pictures > 0U) {
        if (GetFocus() == window) {
            watch->is_ready = true;
            (void)printf("input: ready\n");
            (void)fflush(stdout);
        } else {
            (void)SetForegroundWindow(window);
            (void)SetActiveWindow(window);
            (void)SetFocus(window);
        }
    }
    if (GetFileAttributesW(DONE_FILE) != INVALID_FILE_ATTRIBUTES || run_ms >= INPUT_LIMIT_MS) {
        (void)PostMessageW(window, WM_CLOSE, 0U, 0);
    }
}

static void each_frame(void *context, HWND window, uint64_t now_ms) {
    struct watch *watch = context;
    if (watch->started == 0U) {
        watch->started = now_ms;
    }
    const uint64_t run_ms = now_ms - watch->started;
    bool is_done = watch->failed;
    if (watch->mode == WATCHED_INPUT) {
        watch_input(watch, window, run_ms);
    } else if (watch->mode == WATCHED_IDLE) {
        // Both beeps were seen, or the program said that nothing is played.
        is_done =
            (is_done || watch->stood ||
             (watch->ever.parts[PART_LEFT_SPEAKER] && watch->ever.parts[PART_RIGHT_SPEAKER])) != 0;
    } else {
        is_done = (is_done || InterlockedCompareExchange(&tone_written_ms, 0, 0) >=
                                  (LONG)TONE_WRITTEN_MS) != 0;
    }
    if (is_done || (watch->mode != WATCHED_INPUT && run_ms >= SOUND_LIMIT_MS)) {
        (void)PostMessageW(window, WM_CLOSE, 0U, 0);
    }
}

int watched_run(enum watched_mode mode) {
    struct watch *watch = calloc(1U, sizeof *watch);
    if (watch == NULL) {
        return EXIT_FAILURE;
    }
    watch->mode = mode;
    // The names before the first change.
    (void)snprintf(watch->shown, sizeof watch->shown, "nothing");
    const struct show_options options = {
        .volume = 1.0F,
        .silent = mode == WATCHED_INPUT,
        // A line that comes by the time would stand at another place in each run.
        .sums_at_end_only = true,
        .sample = mode == WATCHED_TONE ? tone_sample : NULL,
        .each_frame = each_frame,
        .drawn = drawn,
        .said = said,
        .context = watch,
    };
    int code = show_run(&options);
    readback_close(&watch->readback);
    if (watch->failed) {
        code = EXIT_FAILURE;
    }
    if (mode != WATCHED_INPUT) {
        char names[LIT_TEXT_BYTES];
        readback_describe(&watch->ever, names);
        (void)printf("lit over the run: %s\n", names);
    }
    if (code == EXIT_SUCCESS) {
        (void)printf("result: pass\n");
    }
    free(watch);
    return code;
}
