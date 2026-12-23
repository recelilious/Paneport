// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "sections_check.h"

#include <stddef.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_HOST_PAGE 16384U
#define PP_WORDS 2048U
#define PP_THREADS 4U
#define PP_ROUNDS 2000U

typedef uint32_t (*section_function)(uint32_t);

static uint32_t add_seven(uint32_t value) { return value + 7U; }
static uint32_t times_three(uint32_t value) { return value * 3U; }

// Constants with pointers that the loader relocates, and data with the same.
static section_function const k_functions[2] = {add_seven, times_three};
static section_function g_functions[2] = {times_three, add_seven};
static volatile uint32_t g_words[PP_WORDS] = {0x11111111U, 0x22222222U, 0x33333333U};
static volatile uint32_t g_zeros[PP_WORDS];
static volatile uint32_t g_last = 0x44444444U;
static _Thread_local volatile uint32_t t_value = 0x55555555U;
static _Thread_local volatile uint32_t t_zero;

static const IMAGE_NT_HEADERS *headers_of(const uint8_t *base) {
    IMAGE_DOS_HEADER dos;
    memcpy(&dos, base, sizeof dos);
    return (const IMAGE_NT_HEADERS *)(const void *)(base + dos.e_lfanew);
}

static void print_sections(struct pp_test_run *run) {
    const uint8_t *base = (const uint8_t *)GetModuleHandleW(NULL);
    const IMAGE_NT_HEADERS *headers = headers_of(base);
    const IMAGE_SECTION_HEADER *section = IMAGE_FIRST_SECTION(headers);
    unsigned shared = 0;
    DWORD before = 0;
    pp_test_line(run, "sections: base %p, alignment %lu, image %lu bytes", (const void *)base,
                 headers->OptionalHeader.SectionAlignment, headers->OptionalHeader.SizeOfImage);
    for (unsigned index = 0; index < headers->FileHeader.NumberOfSections; index++) {
        MEMORY_BASIC_INFORMATION memory;
        memset(&memory, 0, sizeof memory);
        (void)VirtualQuery(base + section[index].VirtualAddress, &memory, sizeof memory);
        pp_test_line(run, "sections: %.8s at %08lx, %lu bytes, protection %lx",
                     (const char *)section[index].Name, section[index].VirtualAddress,
                     section[index].Misc.VirtualSize, memory.Protect);
        if (index != 0U && before / PP_HOST_PAGE == section[index].VirtualAddress / PP_HOST_PAGE) {
            shared++;
        }
        before = section[index].VirtualAddress + section[index].Misc.VirtualSize - 1U;
    }
    pp_test_line(run, "sections: %u shares a host page with the one before", shared);
}

static bool check_data(void) {
    bool right = g_words[0] == 0x11111111U && g_words[1] == 0x22222222U &&
                 g_words[2] == 0x33333333U && g_last == 0x44444444U;
    for (uint32_t index = 0; index < PP_WORDS; index++) {
        if (g_zeros[index] != 0U || (index > 2U && g_words[index] != 0U)) {
            right = false;
        }
    }
    for (uint32_t index = 0; index < PP_WORDS; index++) {
        g_words[index] = index * 0x9E3779B1U;
        g_zeros[index] = ~index;
    }
    for (uint32_t index = 0; index < PP_WORDS; index++) {
        if (g_words[index] != index * 0x9E3779B1U || g_zeros[index] != ~index) {
            right = false;
        }
    }
    return right;
}

static bool check_pointers(void) {
    if (k_functions[0](5U) != 12U || k_functions[1](5U) != 15U || g_functions[0](5U) != 15U) {
        return false;
    }
    g_functions[0] = add_seven;
    return g_functions[0](5U) == 12U;
}

struct section_worker {
    volatile LONG *turn;
    uint32_t number;
    bool right;
};

static DWORD WINAPI worker_main(void *argument) {
    struct section_worker *worker = argument;
    bool right = t_value == 0x55555555U && t_zero == 0U;
    for (uint32_t round = 0; round < PP_ROUNDS; round++) {
        t_value = (worker->number << 16U) + round;
        t_zero = ~t_value;
        (void)InterlockedIncrement(worker->turn);
        // Each thread changes words of its own, on every page of the data.
        for (uint32_t index = worker->number; index < PP_WORDS; index += 512U) {
            g_words[index] = t_value;
            if (g_words[index] != t_value) {
                right = false;
            }
        }
        if (t_zero != ~((worker->number << 16U) + round)) {
            right = false;
        }
    }
    worker->right = right;
    return 0;
}

static bool check_threads(void) {
    static volatile LONG turns;
    struct section_worker workers[PP_THREADS];
    HANDLE threads[PP_THREADS] = {NULL};
    bool right = true;
    t_value = 1U;
    for (uint32_t index = 0; index < PP_THREADS; index++) {
        workers[index] = (struct section_worker){&turns, index, false};
        threads[index] = CreateThread(NULL, 0, worker_main, &workers[index], 0, NULL);
        if (threads[index] == NULL) {
            right = false;
        }
    }
    for (uint32_t index = 0; index < PP_THREADS; index++) {
        if (threads[index] != NULL) {
            (void)WaitForSingleObject(threads[index], INFINITE);
            (void)CloseHandle(threads[index]);
            if (!workers[index].right) {
                right = false;
            }
        }
    }
    return right && t_value == 1U && turns == (LONG)(PP_THREADS * PP_ROUNDS);
}

void pp_sections_check(struct pp_test_run *run) {
    print_sections(run);
    const bool data = pp_test_check(run, check_data(), "sections: data beside constants");
    pp_test_line(run, "sections: data beside constants: %s", pp_test_verdict(data));
    const bool pointers = pp_test_check(run, check_pointers(), "sections: relocated pointers");
    pp_test_line(run, "sections: relocated pointers: %s", pp_test_verdict(pointers));
    const bool threads = pp_test_check(run, check_threads(), "sections: thread-local data");
    pp_test_line(run, "sections: thread-local data: %s", pp_test_verdict(threads));
}
