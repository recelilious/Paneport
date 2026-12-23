// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// speed.exe: how long single operations take, those of the processor whose translation depends on
// the features that FEX finds, and the calls that ask the wineserver. It prints the times and
// judges only that every operation did what it must.

#include "speed_check.h"
#include "test_output.h"

int main(int argc, char **argv) {
    struct pp_test_run run = {"speed", 0U, false};
    int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_test_line(&run, "speed: an %s build", PP_TEST_ARCHITECTURE);
    pp_speed_report(&run, "speed");
    return pp_test_finish(&run, exit_code);
}
