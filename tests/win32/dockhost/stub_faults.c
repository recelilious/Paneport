// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "stub_faults.h"

#include <stddef.h>
#include <stdint.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// The length of each of the two instructions below that touch an address, and of a breakpoint.
#define MOVE_BYTES 2U
#define BREAKPOINT_BYTES 1U

// What ExceptionInformation[0] of an access violation says of a fetch.
#define WANTED_TO_RUN 8U

// Wine's code for a call of a function that it does not have.
#define MISSING_FUNCTION_CODE 0x80000100U

// One more than a report takes faults.
#define REPEATS 9U

static void read_at(const void *address) {
    unsigned char value = 0U;
    __asm__ volatile("movb (%%rcx), %%al" : "=a"(value) : "c"(address));
    (void)value;
}

static void write_at(void *address) {
    __asm__ volatile("movb %%al, (%%rcx)" : : "a"(0), "c"(address) : "memory");
}

// Calls what stands at the address as a function with one argument.
static void call_at(const void *address, const void *argument) {
    void (*function)(const void *) = NULL;
    memcpy((void *)&function, (const void *)&address, sizeof function);
    function(argument);
}

// Never copied into a caller, so that each call faults at the same place.
__attribute__((noinline)) void pp_stub_write_nowhere(void) { write_at(NULL); }

void pp_stub_call_nothing(void) {
    // Read at the call, so that no compiler knows that there is nothing to call.
    static const void *volatile nowhere;
    call_at(nowhere, NULL);
}

__attribute__((naked)) void pp_stub_jump_nowhere(void) {
    __asm__("xorl %eax, %eax\n\t"
            "jmpq *%rax");
}

// NOLINTNEXTLINE(misc-no-recursion)
static int go_deeper(volatile int depth) {
    volatile char room[256];
    room[0] = (char)depth;
    if (depth < 0) {
        return 0;
    }
    return go_deeper(depth + 1) + room[0];
}

void pp_stub_overflow(void) { (void)go_deeper(0); }

// Goes on behind whatever pp_stub_fault_often did.
static LONG CALLBACK go_on(EXCEPTION_POINTERS *exception) {
    const EXCEPTION_RECORD *record = exception->ExceptionRecord;
    CONTEXT *context = exception->ContextRecord;
    if (record->ExceptionCode == (DWORD)EXCEPTION_ACCESS_VIOLATION) {
        if (record->ExceptionInformation[0] == WANTED_TO_RUN) {
            // There is no instruction to step over, so this returns to the caller.
            // NOLINTNEXTLINE(performance-no-int-to-ptr)
            context->Rip = *(const DWORD64 *)context->Rsp;
            context->Rsp += sizeof(DWORD64);
        } else {
            context->Rip += MOVE_BYTES;
        }
    } else if (record->ExceptionCode == (DWORD)EXCEPTION_BREAKPOINT) {
        context->Rip += BREAKPOINT_BYTES;
    }
    // A raised one goes on behind the call that raised it.
    return EXCEPTION_CONTINUE_EXECUTION;
}

void pp_stub_fault_often(void) {
    static unsigned char data[MOVE_BYTES];
    // mov al, [rcx] and ret, in memory of no image.
    static const unsigned char reads[] = {0x8AU, 0x01U, 0xC3U};
    static const DWORD no_faults[] = {
        0xE06D7363U, 0x406D1388U, 0x40010006U, 0x4001000AU, (DWORD)EXCEPTION_GUARD_PAGE,
    };
    unsigned char *closed = VirtualAlloc(NULL, 1U, MEM_COMMIT | MEM_RESERVE, PAGE_NOACCESS);
    unsigned char *code =
        VirtualAlloc(NULL, sizeof reads, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    void *handler = AddVectoredExceptionHandler(0U, go_on);
    if (closed == NULL || code == NULL || handler == NULL) {
        return;
    }
    memcpy(code, reads, sizeof reads);
    (void)FlushInstructionCache(GetCurrentProcess(), code, sizeof reads);

    for (size_t index = 0; index < sizeof no_faults / sizeof no_faults[0]; index++) {
        RaiseException(no_faults[index], 0U, 0U, NULL);
    }
    // The eight that a report takes, one of each kind. The first one happens again and again.
    for (unsigned count = 0U; count < REPEATS; count++) {
        pp_stub_write_nowhere();
    }
    read_at(closed);
    write_at(closed);
    call_at(data, NULL);
    pp_stub_call_nothing();
    call_at(code, NULL);
    __asm__ volatile("int3");
    RaiseException(MISSING_FUNCTION_CODE, 0U, 0U, NULL);
    // And two more.
    read_at(NULL);
    __asm__ volatile("int3");

    (void)RemoveVectoredExceptionHandler(handler);
    (void)VirtualFree(code, 0U, MEM_RELEASE);
    (void)VirtualFree(closed, 0U, MEM_RELEASE);
}
