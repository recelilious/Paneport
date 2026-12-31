// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The run of the program: its window and its loop. main.c holds it. The program that ships runs it
// as shown below; the test program also runs it unseen and unheard.

#ifndef GAMECHECK_SHOW_H
#define GAMECHECK_SHOW_H

#include <stdbool.h>
#include <stdint.h>
#include <windows.h>

#include "sound.h"

struct drawing;
struct scene;

struct show_options {
    // The window is never shown, and nothing comes to it but what is sent to it.
    bool hidden;
    // How loud the beeps are, from 0 to 1.
    float volume;
    // No sound is started, and nothing is said of it.
    bool silent;
    // The line with the sums comes at the end alone, not every 30 seconds too.
    bool sums_at_end_only;
    // What the sound plays in place of the beeps, when it is not NULL.
    sound_sample sample;
    // Called before each frame, on the thread of the window, when it is not NULL.
    void (*each_frame)(void *context, HWND window, uint64_t now_ms);
    // Called for each picture before it is shown (draw.h), when it is not NULL.
    void (*drawn)(void *context, const struct drawing *drawing, const struct scene *scene);
    // Called for each line that is printed, without its beginning, on the thread of the window,
    // when it is not NULL.
    void (*said)(void *context, const char *line);
    // What all three are called with.
    void *context;
};

// Opens the window over the primary monitor and runs until it gets WM_CLOSE or a call of Direct3D
// fails. Gives the exit code of the program.
int show_run(const struct show_options *options);

// The time of the clock that show_run uses, in milliseconds. Any thread.
uint64_t show_now_ms(void);

#endif
