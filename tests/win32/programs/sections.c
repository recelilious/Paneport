// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// sections.exe: a small program with the checks for sections of 4 KiB and for exceptions. Its i686
// build leaves out the exceptions, whose check has none (eng/mac/build-win32-tests.sh).

#include "sections_check.h"
#include "seh_check.h"
#include "test_output.h"

int main(int argc, char **argv) {
    struct pp_test_run run = {"sections", 0U, false};
    int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_sections_check(&run);
#ifdef __x86_64__
    (void)pp_seh_basic(&run, "sections");
    (void)pp_seh_extended(&run, "sections");
#endif
    return pp_test_finish(&run, exit_code);
}
