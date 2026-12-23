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
#define PP_PAGE 4096U
#define PP_SHARED_SECTIONS 4U
#define PP_SHARED_VALUE 0x66666660U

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

// Four shared writable sections of a page each, with a section of code and one of constants in
// their middle. A game made with GameMaker counts its running instances in such a section, 24 bytes
// long. The linker sorts them by name, and sections of 4 KiB follow each other, so wherever they
// lie, at least two of the four start off a host page, and one of the second and the third lies in
// the host page of the code, and one of them in that of the constant.
#define PP_SHARED_SECTION(number)                                                                  \
    __asm__(".section .shr" #number ",\"dws\"\n"                                                   \
            ".globl pp_shared_" #number "\n"                                                       \
            "pp_shared_" #number ":\n"                                                             \
            "    .long 0x6666666" #number "\n"                                                     \
            "    .fill 5, 4, 0\n"                                                                  \
            ".text\n");                                                                            \
    extern volatile uint32_t shared_##number[PP_PAGE / sizeof(uint32_t)] __asm__(                  \
        "pp_shared_" #number)

PP_SHARED_SECTION(0);
PP_SHARED_SECTION(1);
uint32_t beside_data(uint32_t value) __asm__("pp_beside_data");
__asm__(".section .shr1x,\"xr\"\n"
        ".globl pp_beside_data\n"
        "pp_beside_data:\n"
#ifdef __x86_64__
        "    leal 0x77(%rcx), %eax\n"
#else
        "    movl 4(%esp), %eax\n"
        "    addl $0x77, %eax\n"
#endif
        "    ret\n"
        ".text\n");
extern const volatile uint32_t constant_beside_data __asm__("pp_constant_beside_data");
__asm__(".section .shr1y,\"dr\"\n"
        ".globl pp_constant_beside_data\n"
        "pp_constant_beside_data:\n"
        "    .long 0x77777777\n"
        ".text\n");
PP_SHARED_SECTION(2);
PP_SHARED_SECTION(3);

static volatile uint32_t *const k_shared[PP_SHARED_SECTIONS] = {
    shared_0,
    shared_1,
    shared_2,
    shared_3,
};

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

static bool in_one_host_page(uintptr_t first, uintptr_t second) {
    return first / PP_HOST_PAGE == second / PP_HOST_PAGE;
}

static bool beside_shared_data(uintptr_t address) {
    if (in_one_host_page(address, (uintptr_t)shared_1)) {
        return true;
    }
    return in_one_host_page(address, (uintptr_t)shared_2);
}

// Where the program's own constants and data meet is the linker's choice, so this constant has data
// that is written in its host page by the order of the sections.
static bool check_constant_beside_data(void) {
    bool right = beside_shared_data((uintptr_t)&constant_beside_data);
    shared_1[5] = 1U;
    shared_2[5] = 1U;
    if (constant_beside_data != 0x77777777U || shared_1[5] != 1U || shared_2[5] != 1U) {
        right = false;
    }
    shared_1[5] = 0U;
    shared_2[5] = 0U;
    return right;
}

static bool check_data(void) {
    bool right = check_constant_beside_data();
    if (g_words[0] != 0x11111111U || g_words[1] != 0x22222222U || g_words[2] != 0x33333333U ||
        g_last != 0x44444444U) {
        right = false;
    }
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

// The linker has to have made the sections as they are meant, or the check would test nothing.
static bool shared_sections_are_meant(void) {
    const uint8_t *base = (const uint8_t *)GetModuleHandleW(NULL);
    const IMAGE_NT_HEADERS *headers = headers_of(base);
    const IMAGE_SECTION_HEADER *section = IMAGE_FIRST_SECTION(headers);
    unsigned shared = 0;
    unsigned off_page = 0;
    for (unsigned index = 0; index < headers->FileHeader.NumberOfSections; index++) {
        const DWORD flags = IMAGE_SCN_MEM_SHARED | IMAGE_SCN_MEM_WRITE;
        if ((section[index].Characteristics & flags) == flags) {
            shared++;
            off_page += section[index].VirtualAddress % PP_HOST_PAGE != 0U ? 1U : 0U;
        }
    }
    if (shared != PP_SHARED_SECTIONS) {
        return false;
    }
    return off_page >= PP_SHARED_SECTIONS / 2U;
}

static bool check_shared(void) {
    const uint32_t words = PP_PAGE / sizeof(uint32_t);
    bool right = shared_sections_are_meant();
    for (uint32_t number = 0; number < PP_SHARED_SECTIONS; number++) {
        for (uint32_t index = 0; index < words; index++) {
            if (k_shared[number][index] != (index == 0U ? PP_SHARED_VALUE + number : 0U)) {
                right = false;
            }
        }
    }
    for (uint32_t number = 0; number < PP_SHARED_SECTIONS; number++) {
        for (uint32_t index = 0; index < words; index++) {
            k_shared[number][index] = (number << 24U) + index;
        }
    }
    for (uint32_t number = 0; number < PP_SHARED_SECTIONS; number++) {
        for (uint32_t index = 0; index < words; index++) {
            if (k_shared[number][index] != (number << 24U) + index) {
                right = false;
            }
        }
    }
    return right;
}

// A translator that watches its code by whole host pages sees each write beside it.
static bool check_code_beside_data(struct pp_test_run *run) {
    LARGE_INTEGER frequency;
    LARGE_INTEGER start;
    LARGE_INTEGER end;
    bool right = beside_shared_data((uintptr_t)beside_data);
    (void)QueryPerformanceFrequency(&frequency);
    (void)QueryPerformanceCounter(&start);
    for (uint32_t round = 0; round < PP_ROUNDS; round++) {
        k_shared[round % PP_SHARED_SECTIONS][round % 512U] = round;
        if (beside_data(round) != round + 0x77U ||
            k_shared[round % PP_SHARED_SECTIONS][round % 512U] != round) {
            right = false;
        }
    }
    (void)QueryPerformanceCounter(&end);
    pp_test_line(run, "sections: %u calls beside writes took %lu us", PP_ROUNDS,
                 (unsigned long)((end.QuadPart - start.QuadPart) * 1000000 / frequency.QuadPart));
    return right;
}

struct section_worker {
    volatile LONG *turn;
    uint32_t number;
    bool right;
};

static DWORD WINAPI worker_main(void *argument) {
    struct section_worker *worker = argument;
    bool right = t_value == 0x55555555U;
    if (t_zero != 0U) {
        right = false;
    }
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
    if (t_value != 1U || turns != (LONG)(PP_THREADS * PP_ROUNDS)) {
        right = false;
    }
    return right;
}

void pp_sections_check(struct pp_test_run *run) {
    print_sections(run);
    const bool data = pp_test_check(run, check_data(), "sections: data beside constants");
    pp_test_line(run, "sections: data beside constants: %s", pp_test_verdict(data));
    const bool pointers = pp_test_check(run, check_pointers(), "sections: relocated pointers");
    pp_test_line(run, "sections: relocated pointers: %s", pp_test_verdict(pointers));
    const bool threads = pp_test_check(run, check_threads(), "sections: thread-local data");
    pp_test_line(run, "sections: thread-local data: %s", pp_test_verdict(threads));
    const bool shared = pp_test_check(run, check_shared(), "sections: shared data off a host page");
    pp_test_line(run, "sections: shared data off a host page: %s", pp_test_verdict(shared));
    const bool code = pp_test_check(run, check_code_beside_data(run), "sections: code beside data");
    pp_test_line(run, "sections: code beside data: %s", pp_test_verdict(code));
}
