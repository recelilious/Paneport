// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What gamecheck_test.exe has beyond gamecheck.exe. eng/mac/build-gamecheck.sh fails when the
// program that ships holds the mark below, and also when the test program does not.
//
//   --picture <rest|lit> <width> <height> <file>
//       draws one of two scenes into a texture of that size, without a window, and writes its
//       pixels to the file: rows of blue, green, red and alpha, from the top, with nothing else
//   --layout
//       checks the places of all parts at every size that a picture can have on the supported
//       phones, and prints a line for each
//   --parts <width> <height>
//       prints the name and the box of every part
//   --self-test
//       plays every input through the logic, without a window or a device, and checks what lights,
//       what counts and what is said (self_test.h)
//   --unseen <close|quit> <milliseconds>
//       runs the whole program with a window that is never shown and silent beeps, and ends it
//       with WM_CLOSE, or after Alt and F4 alone (unseen.h)
//   --window
//       does what gamecheck.exe does, with a window over the whole monitor

#ifndef PP_GAMECHECK_TEST_H
#define PP_GAMECHECK_TEST_H

#define PP_GAMECHECK_TEST_MARK "paneport-gamecheck-test-implementation"

#include <stdbool.h>

// Whether the arguments ask for the window, which main.c opens.
bool gamecheck_test_wants_window(int argc, char *const *argv);

// Runs the mode that the arguments ask for, on the main thread, and gives the exit code: 0, 1 when
// a check or a call failed, 2 for wrong arguments.
int gamecheck_test_run(int argc, char *const *argv);

// Prints the name of a part, without a line feed.
void gamecheck_test_print_part(unsigned part);

#endif
