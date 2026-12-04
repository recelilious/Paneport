// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// tier.exe: large commits of readable and writable memory (stage S6.3.3). It commits 256 MiB in
// blocks of 16 MiB, fills them, reads them back, changes the protection of one, decommits and
// frees them. In the harness's tier cases the runtime puts the blocks in the host's memory tier,
// or tries to and falls back to ordinary memory, and the harness checks the tier's counters at the
// program's lines. With the argument --handshake the program waits for the harness to read them
// while the blocks are committed.

#include <stdbool.h>
#include <string.h>

#include "memory_check.h"
#include "test_output.h"

int main(int argc, char **argv) {
    struct pp_test_run run = {"tier", 0U, false};
    pp_test_line(&run, "tier: an %s build", PP_TEST_ARCHITECTURE);
    if (argc == 1) {
        pp_memory_tier_blocks(&run, "tier", false);
    } else if (argc == 2 && strcmp(argv[1], "--handshake") == 0) {
        pp_memory_tier_blocks(&run, "tier", true);
    } else {
        pp_test_check(&run, false, "the only argument is --handshake");
    }
    return pp_test_finish(&run, 0);
}
