// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "new_code.h"

#include <stddef.h>
#include <string.h>

#include <windows.h>

#define CODE_BYTES ((SIZE_T)64U * 1024U)
#define FUNCTIONS 16U
#define FUNCTION_BYTES 16U

static volatile LONG g_value;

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
        start[0] = 0xB8U; // mov eax, value
        memcpy(start + 1, &value, sizeof(value));
        start[1U + sizeof(value)] = 0xC3U; // ret
        LONG (*function)(void) = NULL;
        memcpy((void *)&function, (const void *)&start, sizeof(function));
        good = function() == value;
    }
    return (VirtualFree(code, 0U, MEM_RELEASE) != FALSE && good) != 0;
}
