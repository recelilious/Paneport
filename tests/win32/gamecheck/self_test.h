// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// gamecheck_test --self-test: plays every key place, button, axis end, trigger, slot and part of
// the mouse through the logic of tracker.h, and the rules of what must not count, without a window
// or a device. After each step it compares the whole list of the parts that are lit, the parts that
// were ever used and the lines that were said with what they should be.

#ifndef PP_GAMECHECK_SELF_TEST_H
#define PP_GAMECHECK_SELF_TEST_H

// Runs all steps on the calling thread and gives the exit code: 0, or 1 when a step found something
// wrong.
int self_test_run(void);

#endif
