// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// aligned.exe: memory at an aligned address beside small gaps (L6). An allocator that gives each
// thread a heap, as FEX's does and as games bring their own, asks VirtualAlloc2 for blocks aligned
// to their size, while other blocks come and go. The program takes aligned blocks, small blocks
// and aligned blocks again, frees every second small one, and takes more aligned blocks. Each gap
// that a small block left is in the way of the search and holds no aligned address, so no block may
// come from it. Every block must be aligned and lie apart from all others, and what was written to
// it must stay. The program does this from the top of the address space down and from the bottom
// up. At last it asks from the top down for blocks in free memory with a lower limit inside it: one
// that fits above the limit, and one that would fit only with memory below the limit, which must be
// refused. One thread is enough: the order of the calls alone decides where the blocks go.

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

// The free memory for the lower limit, and how much of it lies above the limit.
#define PP_ALIGNED_HOLE_SIZE ((size_t)64U * 1024U * 1024U)
#define PP_ALIGNED_ROOM ((size_t)32U * 1024U * 1024U)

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

// Asks for a block that meets the requirements, or returns NULL.
static uint8_t *allocate(const struct aligned_state *state, struct aligned_requirements *wanted,
                         size_t size, DWORD direction) {
    struct aligned_parameter parameter = {PP_ALIGNED_ADDRESS_REQUIREMENTS, {0U}};
    parameter.value.pointer = wanted;
    return state->virtual_alloc2(NULL, NULL, size, MEM_RESERVE | MEM_COMMIT | direction,
                                 PAGE_READWRITE, &parameter, 1U);
}

// Takes a block, checks its address and writes its number to both ends. An alignment of 0 asks for
// none.
static bool take(struct aligned_state *state, size_t size, size_t alignment, DWORD direction) {
    struct aligned_requirements requirements = {NULL, NULL, alignment};
    uint8_t *base = allocate(state, &requirements, size, direction);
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

// Asks from the top down for blocks between a lower limit inside free memory and the end of that
// memory: one that fits, and one that is 64 KiB larger than the room above the limit.
static bool run_limit(const struct aligned_state *state) {
    uint8_t *hole =
        VirtualAlloc(NULL, PP_ALIGNED_HOLE_SIZE, MEM_RESERVE | MEM_TOP_DOWN, PAGE_NOACCESS);
    if (hole == NULL) {
        (void)pp_test_check(state->run, false, "aligned: free memory is found");
        return false;
    }
    (void)VirtualFree(hole, 0U, MEM_RELEASE);
    uint8_t *end = hole + PP_ALIGNED_HOLE_SIZE;
    uint8_t *limit = end - PP_ALIGNED_ROOM;
    struct aligned_requirements requirements = {limit, end - 1, 0U};
    uint8_t *inside = allocate(state, &requirements, PP_ALIGNED_ROOM / 2U, MEM_TOP_DOWN);
    bool passed = true;
    if ((uintptr_t)inside < (uintptr_t)limit || (uintptr_t)inside >= (uintptr_t)end) {
        passed = false;
        (void)pp_test_check(state->run, false, "aligned: a block lies between its limits");
    }
    if (inside != NULL) {
        (void)VirtualFree(inside, 0U, MEM_RELEASE);
    }
    const size_t too_large = PP_ALIGNED_ROOM + PP_ALIGNED_SMALL_SIZE;
    uint8_t *outside = allocate(state, &requirements, too_large, MEM_TOP_DOWN);
    if (outside == NULL) {
        return passed;
    }
    (void)pp_test_check(state->run, false,
                        "aligned: a block without room above its lower limit is refused");
    (void)VirtualFree(outside, 0U, MEM_RELEASE);
    return false;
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
        const bool above_limit = run_limit(&upwards);
        pp_test_line(&run, "aligned: a lower limit in free memory, from the top down: %s",
                     pp_test_verdict(above_limit));
    }
    return pp_test_finish(&run, exit_code);
}
