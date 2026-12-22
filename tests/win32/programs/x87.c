// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// x87.exe: how precisely the x87 unit computes (S8.4.3). The unit's registers hold 64 bits of a
// number's significand, and a double 53, so 1 + 2^-60 - 1 is 2^-60 on the unit and 0 where a
// translator computes with doubles instead, as FEX does with its option X87ReducedPrecision. The
// program prints which of the two it found and calls neither a failure: the harness's cases expect
// one each, which shows that the option of a title's entry reaches the translator. A sum that is
// exact in both precisions must be right in either.

#include <math.h>

#include "test_output.h"

// Adds tiny to one and takes one away again, on the unit's stack, at the full precision that
// fninit sets. The operands come from memory, so the compiler cannot compute the result itself.
static double small_part_that_survives(double one, double tiny) {
    double result = 0.0;
    __asm__ volatile("fninit\n\t"
                     "fldl %1\n\t"
                     "faddl %2\n\t"
                     "fsubl %1\n\t"
                     "fstpl %0"
                     : "=m"(result)
                     : "m"(one), "m"(tiny)
                     : "st", "st(1)", "st(2)", "st(3)", "st(4)", "st(5)", "st(6)", "st(7)");
    return result;
}

// Adds the whole numbers from 1 to count on the unit's stack, which both precisions hold exactly.
static double sum_of_numbers(int count) {
    double sum = 0.0;
    for (int number = 1; number <= count; number++) {
        const double next = (double)number;
        __asm__ volatile("fldl %0\n\t"
                         "faddl %1\n\t"
                         "fstpl %0"
                         : "+m"(sum)
                         : "m"(next)
                         : "st", "st(1)", "st(2)", "st(3)", "st(4)", "st(5)", "st(6)", "st(7)");
    }
    return sum;
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"x87", 0U, false};
    int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_test_line(&run, "x87: an %s build", PP_TEST_ARCHITECTURE);

    const double tiny = ldexp(1.0, -60);
    const double survived = small_part_that_survives(1.0, tiny);
    pp_test_check(&run, (survived == tiny || survived == 0.0) != 0,
                  "1 + 2^-60 - 1 is 2^-60 or 0 on the x87 unit");
    pp_test_line(&run, "x87: the unit keeps %s of a significand",
                 survived == tiny ? "64 bits" : "53 bits");

    const int count = 100000;
    const bool exact = sum_of_numbers(count) == 5000050000.0;
    pp_test_check(&run, exact, "the sum of the numbers from 1 to 100000 is 5000050000");
    pp_test_line(&run, "x87: the sum of whole numbers is exact: %s", pp_test_verdict(exact));
    return pp_test_finish(&run, exit_code);
}
