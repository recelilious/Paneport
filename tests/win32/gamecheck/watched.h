// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The modes in which the program runs with its window, as the one that ships does, while every
// picture is read back (readback.h): what the macOS harness runs on a display. Each ends with the
// line "result: pass" when the program ends with 0.

#ifndef PP_GAMECHECK_WATCHED_H
#define PP_GAMECHECK_WATCHED_H

enum watched_mode {
    // --lit: without sound. It prints "input: ready" once it has the focus, "input: lit ..." with
    // the names of all that is lit whenever that changes, and ends when the harness has made its
    // file.
    WATCHED_INPUT,
    // --idle: with the beeps, and no input. It ends once both speakers were seen lit, or once the
    // program said "sound does not move on", and then prints "lit over the run: ..." with all that
    // was lit in any picture.
    WATCHED_IDLE,
    // --tone: as --idle, with two seconds of the tone that the harness checks in place of the
    // beeps. It ends once that has been played.
    WATCHED_TONE,
};

// Runs a mode on the main thread and gives the exit code.
int watched_run(enum watched_mode mode);

#endif
