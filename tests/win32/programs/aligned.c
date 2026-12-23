// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// aligned.exe: memory at an aligned address beside small gaps (L6). An allocator that gives each
// thread a heap, as FEX's does and as games bring their own, asks VirtualAlloc2 for blocks aligned
// to their size, while other blocks come and go. The program takes aligned blocks, small blocks
// and aligned blocks again, frees every second small one, and takes more aligned blocks. Each gap
// that a small block left is in the way of the search and holds no aligned address, so no block may
// come from it. Every block must be aligned and lie apart from all others, and what was written to
// it must stay. The program does this from the top of the address space down and from the bottom
// up. One thread is enough: the order of the calls alone decides where the blocks go.

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <string.h>

#include <windows.h>

#include "test_output.h"

// The alignment of the large blocks, which is also the size of most of them.
#define PP_ALIGNED_ALIGNMENT ((size_t)16U * 1024U * 1024U)

// The size of a small block, the granularity of Windows.
#define PP_ALIGNED_SMALL_SIZE ((size_t)64U * 1024U)

// How many aligned blocks the program takes each of the three times, and how many small ones.
#define PP_ALIGNED_LARGE_COUNT 4U
#define PP_ALIGNED_SMALL_COUNT 32U
#define PP_ALIGNED_BLOCK_COUNT ((3U * PP_ALIGNED_LARGE_COUNT) + PP_ALIGNED_SMALL_COUNT)

// How many bytes at each end of a block hold its number.
#define PP_ALIGNED_MARK_SIZE 4096U

// The type of the extended parameter of VirtualAlloc2 that carries requirements for the address,
// MemExtendedParameterAddressRequirements, and the two structs of the documentation, which older
// headers lack.
#define PP_ALIGNED_ADDRESS_REQUIREMENTS 1U

struct aligned_requirements {
    void *lowest;
    void *highest;
    size_t alignment;
};

struct aligned_parameter {
    DWORD64 type;
    union {
        DWORD64 number;
        void *pointer;
    } value;
};

typedef void *(WINAPI *virtual_alloc2_function)(HANDLE process, void *base, SIZE_T size,
                                                ULONG allocation_type, ULONG protection,
                                                struct aligned_parameter *parameters, ULONG count);

// A block that the program holds, or a base of NULL.
struct aligned_block {
    uint8_t *base;
    size_t size;
    uint8_t number;
};

struct aligned_state {
    struct pp_test_run *run;
    virtual_alloc2_function virtual_alloc2;
    struct aligned_block blocks[PP_ALIGNED_BLOCK_COUNT];
    unsigned count;
};

static virtual_alloc2_function find_virtual_alloc2(void) {
    HMODULE kernelbase = GetModuleHandleA("kernelbase.dll");
    FARPROC address = kernelbase == NULL ? NULL : GetProcAddress(kernelbase, "VirtualAlloc2");
    virtual_alloc2_function function = NULL;
    if (address != NULL) {
        memcpy((void *)&function, (const void *)&address, sizeof function);
    }
    return function;
}

// Whether the block lies apart from every block that the program holds.
static bool lies_apart(const struct aligned_state *state, const uint8_t *base, size_t size) {
    for (unsigned index = 0U; index < state->count; index++) {
        const struct aligned_block *other = &state->blocks[index];
        if (other->base != NULL && (uintptr_t)base < (uintptr_t)other->base + other->size &&
            (uintptr_t)other->base < (uintptr_t)base + size) {
            return false;
        }
    }
    return true;
}

// Takes a block, checks its address and writes its number to both ends. An alignment of 0 asks for
// none.
static bool take(struct aligned_state *state, size_t size, size_t alignment, DWORD direction) {
    struct aligned_requirements requirements = {NULL, NULL, alignment};
    struct aligned_parameter parameter = {PP_ALIGNED_ADDRESS_REQUIREMENTS, {0U}};
    parameter.value.pointer = &requirements;
    uint8_t *base = state->virtual_alloc2(NULL, NULL, size, MEM_RESERVE | MEM_COMMIT | direction,
                                          PAGE_READWRITE, &parameter, 1U);
    if (base == NULL) {
        (void)pp_test_check(state->run, false, "aligned: a block is allocated");
        return false;
    }
    const size_t offset = alignment == 0U ? 0U : (uintptr_t)base % alignment;
    if (!pp_test_check(state->run, offset == 0U, "aligned: a block has its alignment") ||
        !pp_test_check(state->run, lies_apart(state, base, size),
                       "aligned: a block lies apart from the others")) {
        return false; // the block may lie over another one, so it is not freed either
    }
    struct aligned_block *block = &state->blocks[state->count];
    block->base = base;
    block->size = size;
    block->number = (uint8_t)(state->count + 1U);
    state->count++;
    memset(base, block->number, PP_ALIGNED_MARK_SIZE);
    memset(base + size - PP_ALIGNED_MARK_SIZE, block->number, PP_ALIGNED_MARK_SIZE);
    return true;
}

static bool take_large(struct aligned_state *state, DWORD direction) {
    for (unsigned index = 0U; index < PP_ALIGNED_LARGE_COUNT; index++) {
        // one of the blocks is larger than its alignment
        const size_t size = index == 1U ? (2U * PP_ALIGNED_ALIGNMENT) + PP_ALIGNED_SMALL_SIZE
                                        : PP_ALIGNED_ALIGNMENT;
        if (!take(state, size, PP_ALIGNED_ALIGNMENT, direction)) {
            return false;
        }
    }
    return true;
}

// Whether both ends of the block still hold its number.
static bool is_marked(const struct aligned_block *block) {
    const uint8_t *end = block->base + block->size - PP_ALIGNED_MARK_SIZE;
    for (size_t index = 0U; index < PP_ALIGNED_MARK_SIZE; index++) {
        if (block->base[index] != block->number || end[index] != block->number) {
            return false;
        }
    }
    return true;
}

static bool give_back(struct aligned_state *state, struct aligned_block *block) {
    const bool marked = is_marked(block);
    const bool freed = VirtualFree(block->base, 0U, MEM_RELEASE) != 0;
    block->base = NULL;
    if (!pp_test_check(state->run, marked, "aligned: a block keeps what was written to it")) {
        return false;
    }
    return pp_test_check(state->run, freed, "aligned: a block is freed");
}

static bool run_direction(struct aligned_state *state, DWORD direction) {
    if (!take_large(state, direction)) {
        return false;
    }
    const unsigned first_small = state->count;
    for (unsigned index = 0U; index < PP_ALIGNED_SMALL_COUNT; index++) {
        if (!take(state, PP_ALIGNED_SMALL_SIZE, 0U, direction)) {
            return false;
        }
    }
    if (!take_large(state, direction)) {
        return false;
    }
    for (unsigned index = 1U; index < PP_ALIGNED_SMALL_COUNT; index += 2U) {
        if (!give_back(state, &state->blocks[first_small + index])) {
            return false;
        }
    }
    if (!take_large(state, direction)) {
        return false;
    }
    bool passed = true;
    for (unsigned index = 0U; index < state->count; index++) {
        if (state->blocks[index].base != NULL && !give_back(state, &state->blocks[index])) {
            passed = false;
        }
    }
    return passed;
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"aligned", 0U, false};
    const int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_test_line(&run, "aligned: an %s build", PP_TEST_ARCHITECTURE);
    virtual_alloc2_function virtual_alloc2 = find_virtual_alloc2();
    if (virtual_alloc2 == NULL) {
        (void)pp_test_check(&run, false, "aligned: kernelbase has VirtualAlloc2");
    } else {
        struct aligned_state down = {&run, virtual_alloc2, {{NULL, 0U, 0U}}, 0U};
        const bool from_top = run_direction(&down, MEM_TOP_DOWN);
        pp_test_line(&run, "aligned: blocks beside gaps, from the top down: %s",
                     pp_test_verdict(from_top));
        struct aligned_state upwards = {&run, virtual_alloc2, {{NULL, 0U, 0U}}, 0U};
        const bool from_bottom = run_direction(&upwards, 0U);
        pp_test_line(&run, "aligned: blocks beside gaps, from the bottom up: %s",
                     pp_test_verdict(from_bottom));
    }
    return pp_test_finish(&run, exit_code);
}
