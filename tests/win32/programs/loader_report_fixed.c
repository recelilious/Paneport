// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// loader_report_fixed.exe: the report of loader_report.exe for a program linked at a fixed base
// (stage S7.3.1). The linker leaves out its base relocations and marks the file as stripped of
// them, so no loader can move it: it runs where its headers say, or it does not run. It prints the
// same lines as loader_report.exe, with "none" for the relocation directory. An argument from 0 to
// 255 sets the exit code of a passing run.

#include "loader_check.h"
#include "test_output.h"

int main(int argc, char **argv) {
    struct pp_test_run run = {"loader_report_fixed", 0U, false};
    int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_test_line(&run, "loader_report_fixed: an %s build", PP_TEST_ARCHITECTURE);
    pp_loader_report(&run, "loader", PP_LOADER_FIXED_BASE);
    return pp_test_finish(&run, exit_code);
}
