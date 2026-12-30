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
//   --shapes
//       draws every look of every part into textures of four sizes, without a window, and reads
//       back that each part is lit when and only when it is there, that none lies on another and
//       that the frame is on the outermost pixels (readback.h)
//   --lit, --idle, --tone
//       run the program with its window and read every picture back, for the macOS harness
//       (watched.h)
//   --window
//       does what gamecheck.exe does, with a window over the whole monitor

#ifndef PP_GAMECHECK_TEST_H
#define PP_GAMECHECK_TEST_H

#define PP_GAMECHECK_TEST_MARK "paneport-gamecheck-test-implementation"

#include <stdbool.h>
#include <stddef.h>

// Whether the arguments ask for the window, which main.c opens.
bool gamecheck_test_wants_window(int argc, char *const *argv);

// Runs the mode that the arguments ask for, on the main thread, and gives the exit code: 0, 1 when
// a check or a call failed, 2 for wrong arguments.
int gamecheck_test_run(int argc, char *const *argv);

// Room for the name of a part.
#define GAMECHECK_TEST_NAME_BYTES 32U

// Writes the name of a part into the caller's text, or prints it without a line feed.
void gamecheck_test_part_name(unsigned part, char *name, size_t size);
void gamecheck_test_print_part(unsigned part);

// Checks the places of all parts in a picture of that size, prints what is wrong and one line for
// the size, and gives the number of problems.
unsigned gamecheck_test_check_size(unsigned width, unsigned height);

#endif
