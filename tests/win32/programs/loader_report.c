// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// loader_report.exe: where the program wants to be mapped and where the loader mapped it (stage
// S7.3.1). It reads its own headers, from its file and from its image, and prints the machine
// type, the preferred base, whether it carries base relocations and whether the loader mapped it
// at its preferred base. This build carries relocations, so a loader may move it; the build of
// loader_report_fixed.exe carries none. An i686 build is large address aware and also uses memory
// above 2 GiB. An argument from 0 to 255 sets the exit code of a passing run.

#include "loader_check.h"
#include "test_output.h"

int main(int argc, char **argv) {
    struct pp_test_run run = {"loader_report", 0U, false};
    int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_test_line(&run, "loader_report: an %s build", PP_TEST_ARCHITECTURE);
    pp_loader_report(&run, "loader", PP_LOADER_RELOCATABLE);
    return pp_test_finish(&run, exit_code);
}
