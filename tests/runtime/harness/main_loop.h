// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The waits of the harness child's main thread (docs/design/runtime-macos-harness.md section 5.1).
// The Wine fork's display driver changes the layer only on the process's main thread, in jobs that
// it posts to the main dispatch queue and never waits for (docs/design/display-driver.md section
// 6), and the app's main thread serves that queue in UIKit's run loop. Nothing turns the run loop
// of the child's main thread by itself, so the child waits through this function wherever it
// would sleep, and the driver's jobs run in those waits.

#ifndef PP_HARNESS_MAIN_LOOP_H
#define PP_HARNESS_MAIN_LOOP_H

// Waits for the given number of nanoseconds, and returns at once for 0 or less. On the process's
// main thread (pthread_main_np) it runs the main run loop in its default mode until the time has
// passed, with an autorelease pool around each run, so that the blocks on the main dispatch queue,
// the run loop's observers and Core Animation's commits of the main thread's transactions run
// meanwhile. On any other thread it sleeps.
void pp_main_loop_wait(long nanoseconds);

#endif // PP_HARNESS_MAIN_LOOP_H
