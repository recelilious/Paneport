// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// sections_large.exe: sections.exe with 24 MiB of code, the shape of a large game, and code that
// runs at the start, in the middle and at the end of it.

#include <stdint.h>

#include "sections_check.h"
#include "seh_check.h"
#include "test_output.h"

uint32_t large_first(void) __asm__("pp_large_first");
uint32_t large_middle(void) __asm__("pp_large_middle");
uint32_t large_last(void) __asm__("pp_large_last");
__asm__(".text\n"
        ".globl pp_large_first\n"
        "pp_large_first:\n"
        "    movl $0x11, %eax\n"
        "    ret\n"
        "    .fill 12587008, 1, 0xCC\n"
        ".globl pp_large_middle\n"
        "pp_large_middle:\n"
        "    movl $0x22, %eax\n"
        "    ret\n"
        "    .fill 12582912, 1, 0xCC\n"
        ".globl pp_large_last\n"
        "pp_large_last:\n"
        "    movl $0x33, %eax\n"
        "    ret\n");

int main(int argc, char **argv) {
    struct pp_test_run run = {"sections_large", 0U, false};
    int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_sections_check(&run);
    const uint32_t sum = large_first() + (large_middle() * 0x100U) + (large_last() * 0x10000U);
    (void)pp_test_check(&run, sum == 0x332211U, "sections: code across 24 MiB");
    (void)pp_seh_basic(&run, "sections");
    (void)pp_seh_extended(&run, "sections");
    return pp_test_finish(&run, exit_code);
}
