// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Machine code that is new to a translator, for the programs that look for hangs in it: to run it,
// the translator needs its locks.

#ifndef PP_NEW_CODE_H
#define PP_NEW_CODE_H

#include <stdbool.h>

// Writes sixteen functions into memory of its own and calls each once. No function was there before
// in this process, as each returns another value. Returns whether all returned theirs. Any number
// of threads may call it at once.
bool pp_run_new_code(void);

#endif
