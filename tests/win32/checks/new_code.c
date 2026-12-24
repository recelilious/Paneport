// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "new_code.h"

#include <stddef.h>
#include <string.h>

#include <windows.h>

#define CODE_BYTES ((SIZE_T)64U * 1024U)
#define FUNCTIONS 16U
#define FUNCTION_BYTES 32U
#define FUNCTIONS_OF_PROCESS 0x100000L
#define MARKS 16U

static volatile LONG g_value;

// FEX's cache of translated blocks takes functions that differ only in a constant for one block. So
// each function starts with instructions of its own, one for every two bits of its number: nop,
// clc, stc or cmc, which change at most the carry flag.
static const unsigned char k_marks[] = {0x90U, 0xF8U, 0xF9U, 0xF5U};

static void write_function(unsigned char start[FUNCTION_BYTES], LONG value) {
    for (unsigned index = 0U; index < MARKS; index++) {
        start[index] = k_marks[((ULONG)value >> (2U * index)) & 3U];
    }
    start[MARKS] = 0xB8U; // mov eax, value
    memcpy(start + MARKS + 1U, &value, sizeof(value));
    start[MARKS + 1U + sizeof(value)] = 0xC3U; // ret
}

void pp_new_code_of_process(unsigned number) {
    (void)InterlockedExchange(&g_value, (LONG)number * FUNCTIONS_OF_PROCESS);
}

bool pp_run_new_code(void) {
    unsigned char *code =
        VirtualAlloc(NULL, CODE_BYTES, MEM_RESERVE | MEM_COMMIT, PAGE_EXECUTE_READWRITE);
    if (code == NULL) {
        return false;
    }
    bool good = true;
    for (size_t index = 0U; index < FUNCTIONS && good; index++) {
        unsigned char *start = code + (index * FUNCTION_BYTES);
        const LONG value = InterlockedIncrement(&g_value);
        write_function(start, value);
        LONG (*function)(void) = NULL;
        memcpy((void *)&function, (const void *)&start, sizeof(function));
        good = function() == value;
    }
    return (VirtualFree(code, 0U, MEM_RELEASE) != FALSE && good) != 0;
}
