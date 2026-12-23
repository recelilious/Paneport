// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// flags_fault.exe: that the carry and the direction flag survive a memory fault which a handler
// repairs (S7.0.4). A translator may hold them in another form than the processor's and has to
// turn them back when an instruction in the middle of its code faults. Each check sets a flag,
// touches a page that a vectored handler makes accessible, and uses the flag. An i686 build also
// loads from an address inside the instruction and counts how often the one before it ran.

#include <stdint.h>
#include <string.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// The page around the middle of the area lies inside it, also where pages have 16 KiB.
#define PP_AREA_BYTES 0x10000U
#define PP_AREA_MIDDLE 0x8000U
#define PP_PAGE_BYTES 0x4000U
#define PP_NUMBER 7

static unsigned char area[PP_AREA_BYTES];
static unsigned char *page;
static unsigned faults;

static LONG CALLBACK open_page(EXCEPTION_POINTERS *exception) {
    if (exception->ExceptionRecord->ExceptionCode != EXCEPTION_ACCESS_VIOLATION) {
        return EXCEPTION_CONTINUE_SEARCH;
    }
    faults++;
    DWORD old = 0;
    return VirtualProtect(page, PP_PAGE_BYTES, PAGE_READWRITE, &old) ? EXCEPTION_CONTINUE_EXECUTION
                                                                     : EXCEPTION_CONTINUE_SEARCH;
}

static int *prepare(DWORD protection) {
    int *number = (int *)(void *)(area + PP_AREA_MIDDLE);
    *number = PP_NUMBER;
    DWORD old = 0;
    (void)VirtualProtect(page, PP_PAGE_BYTES, protection, &old);
    faults = 0U;
    return number;
}

static void report(struct pp_test_run *run, bool right, const char *what) {
    const bool passed = (right && faults == 1U) != 0;
    pp_test_check(run, passed, what);
    pp_test_line(run, "flags_fault: %s: %s", what, pp_test_verdict(passed));
}

// Adds or subtracts so that there is a carry or none, loads from the page and takes the carry in.
static void check_load(struct pp_test_run *run) {
    static const uint32_t lefts[2] = {5U, 0xFFFFFFFFU};
    bool right = true;
    unsigned all_faults = 0U;
    for (unsigned index = 0U; index < 2U; index++) {
        uint32_t left = lefts[index];
        uint32_t high = 0U;
        int loaded = 0;
        const int *number = prepare(PAGE_NOACCESS);
        __asm__ volatile("addl $2, %0\n\t"
                         "movl (%3), %2\n\t"
                         "adcl $0, %1"
                         : "+r"(left), "+r"(high), "=&r"(loaded)
                         : "r"(number)
                         : "cc", "memory");
        right = (right && high == index && loaded == PP_NUMBER) != 0;
        all_faults += faults;
    }
    faults = all_faults / 2U;
    report(run, right, "the carry of an addition over a load");
}

static void check_adc(struct pp_test_run *run) {
    uint32_t low = 0xFFFFFFFFU;
    uint32_t high = 1U;
    const int *number = prepare(PAGE_NOACCESS);
    __asm__ volatile("addl $2, %0\n\t"
                     "adcl (%2), %1"
                     : "+r"(low), "+r"(high)
                     : "r"(number)
                     : "cc", "memory");
    report(run, high == PP_NUMBER + 2U, "an addition of two parts, the second from the page");
}

static void check_sbb(struct pp_test_run *run) {
    uint32_t low = 1U;
    uint32_t high = 100U;
    const int *number = prepare(PAGE_NOACCESS);
    __asm__ volatile("subl $2, %0\n\t"
                     "sbbl (%2), %1"
                     : "+r"(low), "+r"(high)
                     : "r"(number)
                     : "cc", "memory");
    report(run, high == 100U - PP_NUMBER - 1U,
           "a subtraction of two parts, the second from the page");
}

static void check_increment(struct pp_test_run *run) {
    uint32_t low = 0xFFFFFFFFU;
    uint32_t high = 0U;
    int *number = prepare(PAGE_READONLY);
    __asm__ volatile("addl $2, %0\n\t"
                     "incl (%2)\n\t"
                     "adcl $0, %1"
                     : "+r"(low), "+r"(high)
                     : "r"(number)
                     : "cc", "memory");
    report(run, (high == 1U && *number == PP_NUMBER + 1) != 0,
           "the carry over an increment on a read-only page");
}

static void check_direction(struct pp_test_run *run) {
    static const char source[] = "abcd";
    char target[] = "....";
    const char *from = source + 3;
    char *to = target + 3;
    int loaded = 0;
    const int *number = prepare(PAGE_NOACCESS);
    __asm__ volatile("std\n\t"
                     "movl (%3), %2\n\t"
                     "movsb\n\t"
                     "movsb\n\t"
                     "cld"
                     : "+S"(from), "+D"(to), "=&r"(loaded)
                     : "r"(number)
                     : "cc", "memory");
    report(run, (from == source + 1 && memcmp(target, "..cd", 4U) == 0) != 0,
           "a copy downwards after a load");
}

#ifdef __i386__
static void check_address(struct pp_test_run *run) {
    int loaded = 0;
    int count = 0;
    (void)prepare(PAGE_NOACCESS);
    __asm__ volatile("incl %1\n\t"
                     "movl %c2, %0"
                     : "=a"(loaded), "+c"(count)
                     : "i"(area + PP_AREA_MIDDLE)
                     : "cc", "memory");
    report(run, (loaded == PP_NUMBER && count == 1) != 0,
           "a load from an address inside the instruction");
}
#endif

int main(int argc, char **argv) {
    struct pp_test_run run = {"flags_fault", 0U, false};
    const int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_test_line(&run, "flags_fault: an %s build", PP_TEST_ARCHITECTURE);

    unsigned char *middle = area + PP_AREA_MIDDLE;
    page = middle - ((uintptr_t)middle % PP_PAGE_BYTES);
    void *handler = AddVectoredExceptionHandler(1U, open_page);
    pp_test_check(&run, handler != NULL, "a handler");
    if (handler != NULL) {
        check_load(&run);
        check_adc(&run);
        check_sbb(&run);
        check_increment(&run);
        check_direction(&run);
#ifdef __i386__
        check_address(&run);
#endif
    }
    return pp_test_finish(&run, exit_code);
}
