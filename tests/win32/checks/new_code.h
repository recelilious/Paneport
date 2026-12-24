// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Machine code that is new to a translator, for the programs that look for hangs in it: to run it,
// the translator needs its locks.

#ifndef PP_NEW_CODE_H
#define PP_NEW_CODE_H

#include <stdbool.h>

// Writes sixteen functions into memory of its own and calls each once. No function was there before
// in this process: each returns another value and has other instructions. Returns whether all
// returned theirs. Any number of threads may call it at once.
bool pp_run_new_code(void);

// Makes the functions of this process others than those of a process with another number, from 0 to
// 2047, which matters to a translator that keeps its work in files. Called before the first call
// of the function above; without it the number is 0.
void pp_new_code_of_process(unsigned number);

#endif
