// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// x87_fault.exe: what the x87 and MMX registers hold when a handler takes a memory fault and the
// program goes on (S7.0.4). A translator may keep these registers in its own code and write them
// back late, and then a program goes on with old values and computes wrongly without an error.
// Each check loads values, touches a page that a vectored handler makes accessible, and compares
// the result. An i686 build also compares what the handler found in its context, which the
// handlers of 32-bit programs read from FloatSave.

#include <stdint.h>
#include <string.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_FAULT_PAGE_BYTES 0x10000U
#define PP_FAULT_ADDEND 0.25
#define PP_FAULT_NUMBER 7
#define PP_X87_REGISTERS "st", "st(1)", "st(2)", "st(3)", "st(4)", "st(5)", "st(6)", "st(7)"

struct fault_page {
    int number;
    int unused;
    double addend;
    double stored;
};

static struct fault_page *page;
static unsigned faults;

#ifdef __i386__
// The first bytes of ST(0) and ST(1), or of MM0, as the handler found them, and the tags.
static uint64_t handler_first;
static uint64_t handler_second;
static unsigned handler_tags;
#endif

static LONG CALLBACK open_page(EXCEPTION_POINTERS *exception) {
    if (exception->ExceptionRecord->ExceptionCode != EXCEPTION_ACCESS_VIOLATION) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    faults++;
#ifdef __i386__
    // Each register has ten bytes there, the significand first.
    const FLOATING_SAVE_AREA *area = &exception->ContextRecord->FloatSave;
    memcpy(&handler_first, area->RegisterArea, sizeof handler_first);
    memcpy(&handler_second, area->RegisterArea + 10, sizeof handler_second);
    handler_tags = area->TagWord & 0xFFFFU;
#endif
    // A handler may use the unit itself. The registers of the program come from the context.
    __asm__ volatile("fninit");
    DWORD old = 0;
    return VirtualProtect(page, PP_FAULT_PAGE_BYTES, PAGE_READWRITE, &old)
               ? EXCEPTION_CONTINUE_EXECUTION
               : EXCEPTION_CONTINUE_SEARCH;
}

static void close_page(void) {
    DWORD old = 0;
    (void)VirtualProtect(page, PP_FAULT_PAGE_BYTES, PAGE_NOACCESS, &old);
    faults = 0;
}

static void report(struct pp_test_run *run, bool passed, const char *what) {
    const bool once = faults == 1U;
    pp_test_check(run, once, what);
    pp_test_check(run, passed, what);
    pp_test_line(run, "x87_fault: %s: %s", what, pp_test_verdict((once && passed) != 0));
}

#ifdef __i386__
static void report_context(struct pp_test_run *run, uint64_t first, uint64_t second, unsigned tags,
                           const char *what) {
    const bool passed =
        (handler_first == first && handler_second == second && handler_tags == tags) != 0;
    pp_test_check(run, passed, what);
    pp_test_line(run, "x87_fault: %s: %s", what, pp_test_verdict(passed));
}
#endif

static void check_integer_load(struct pp_test_run *run) {
    const double lower = 1.5;
    const double upper = 10.0;
    double first = 0.0;
    double second = 0.0;
    int number = 0;
    close_page();
    __asm__ volatile("fninit\n\t"
                     "fldl %3\n\t"
                     "fldl %4\n\t"
                     "movl (%5), %2\n\t"
                     "fstpl %0\n\t"
                     "fstpl %1"
                     : "=m"(first), "=m"(second), "=&r"(number)
                     : "m"(lower), "m"(upper), "r"(&page->number)
                     : "memory", PP_X87_REGISTERS);
    report(run, (first == upper && second == lower && number == PP_FAULT_NUMBER) != 0,
           "two held values over an integer load");
#ifdef __i386__
    // 10 and 1.5 as the unit keeps them, in the two registers below the top.
    report_context(run, 0xA000000000000000U, 0xC000000000000000U, 0x0FFFU,
                   "the handler finds both, the last one first");
#endif
}

static void check_add(struct pp_test_run *run) {
    const double held = 1.5;
    double sum = 0.0;
    close_page();
    __asm__ volatile("fninit\n\t"
                     "fldl %1\n\t"
                     "faddl (%2)\n\t"
                     "fstpl %0"
                     : "=m"(sum)
                     : "m"(held), "r"(&page->addend)
                     : "memory", PP_X87_REGISTERS);
    report(run, sum == held + PP_FAULT_ADDEND, "an addition from the page");
}

static void check_store(struct pp_test_run *run) {
    const double held = 1.5;
    const double other = 10.0;
    double left = 0.0;
    close_page();
    __asm__ volatile("fninit\n\t"
                     "fldl %1\n\t"
                     "fldl %2\n\t"
                     "fxch\n\t"
                     "fstpl (%3)\n\t"
                     "fstpl %0"
                     : "=m"(left)
                     : "m"(held), "m"(other), "r"(&page->stored)
                     : "memory", PP_X87_REGISTERS);
    report(run, (left == other && page->stored == held) != 0, "a store after an exchange");
}

static void check_mmx(struct pp_test_run *run) {
    const uint64_t held = 0x1122334455667788U;
    uint64_t kept = 0U;
    int number = 0;
    close_page();
    __asm__ volatile("fninit\n\t"
                     "movq %2, %%mm0\n\t"
                     "movl (%3), %1\n\t"
                     "movq %%mm0, %0\n\t"
                     "emms"
                     : "=m"(kept), "=&r"(number)
                     : "m"(held), "r"(&page->number)
                     : "memory", "mm0", PP_X87_REGISTERS);
    report(run, (kept == held && number == PP_FAULT_NUMBER) != 0,
           "an MMX value over an integer load");
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"x87_fault", 0U, false};
    const int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_test_line(&run, "x87_fault: an %s build", PP_TEST_ARCHITECTURE);

    page = VirtualAlloc(NULL, PP_FAULT_PAGE_BYTES, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    void *handler = AddVectoredExceptionHandler(1U, open_page);
    pp_test_check(&run, (page != NULL && handler != NULL) != 0, "a page and a handler");
    if (page != NULL && handler != NULL) {
        page->number = PP_FAULT_NUMBER;
        page->addend = PP_FAULT_ADDEND;
        check_integer_load(&run);
        check_add(&run);
        check_store(&run);
        check_mmx(&run);
    }
    return pp_test_finish(&run, exit_code);
}
