// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// missing_dll.exe: a game that does not start because a DLL that it imports is missing. It imports
// paneport_absent.dll, calls its one function and prints the answer.
//
// The case missing_dll runs it without the library. The loader then ends the process before its
// first line with STATUS_DLL_NOT_FOUND, 0xC0000135, and Wine prints on the standard error that
// the library was not found and which program needs it. The app names the cause of a game that
// does not start from that line, so the case holds its text. With the library beside it the
// program prints the answer and exits with 0, which shows that nothing but the missing file
// keeps it from running.

#include "test_output.h"

// The function of libraries/paneport_absent.c.
__declspec(dllimport) int paneport_absent_answer(void);

int main(void) {
    struct pp_test_run run = {"missing_dll", 0U, false};
    pp_test_line(&run, "missing_dll: the answer is %d", paneport_absent_answer());
    return pp_test_finish(&run, 0);
}
