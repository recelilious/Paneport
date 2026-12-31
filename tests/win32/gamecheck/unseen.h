// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// gamecheck_test --unseen: runs the whole program, with its window, its loop, its gamepads and its
// thread of sound, so that nobody sees or hears it: the window is never shown and the beeps are
// silent. It sends input to its own window alone, ends it, and checks that the program ended well
// and soon.

#ifndef PP_GAMECHECK_UNSEEN_H
#define PP_GAMECHECK_UNSEEN_H

#include <stdbool.h>

// Runs on the calling thread for that many milliseconds and then ends the window. Without as_quit
// it sends keys, the mouse and a wheel on the way and ends with WM_CLOSE. With as_quit it sends
// nothing but Alt and F4, as the app's Quit does, so that no line for a key may come. Gives the
// exit code: 0, or 1 when something was wrong.
int unseen_run(bool as_quit, unsigned milliseconds);

#endif
