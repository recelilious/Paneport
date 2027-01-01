// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// engine_addresses.exe: asks for addresses as games on a browser engine do (NW.js, Electron) and
// says what it got. docs/research/web_engine_games_2027-01.md (sections 2, 3 and 5) describes what
// the engines ask for, and calculates that 64-bit ones are refused on the phone, where all
// processes share one app's addresses. Nobody had measured it.
//
// Every request only reserves (MEM_RESERVE, PAGE_NOACCESS) and nothing is committed. Where a step
// asks for an aligned block, it asks as Chromium 113 does: at three random aligned addresses of 47
// bits first, then for the block and its alignment anywhere, which it frees and asks for again at
// the aligned address inside. The random addresses come from a generator with a fixed seed, so that
// every run asks for the same ones. The second process has a seed of its own, as no two processes
// of an engine draw the same addresses.
//
//   pools-113  two blocks of 16 GiB aligned to 16 GiB, the second with 64 KiB before it: the pools
//              of Chromium's allocator, PartitionAlloc, in versions 113, 125 and 126
//   pools-160  one block of 32 GiB aligned to 32 GiB: the same in Chromium 160
//   pools-100  two blocks of 8 GiB aligned to 8 GiB: the same in Chromium 100
//   cage       4 GiB at a multiple of 4 GiB, as V8 without its sandbox, and then how many more of
//              these fit, at most 32
//   sandbox    1 TiB, then from 512 GiB down by halves to 8 GiB, the first that is given: V8's
//              sandbox, without its guards and its alignment
//   largest    the largest single free block, found by halving between 64 KiB and 1 TiB
//
// A step frees what it took before the next one begins. It prints an "info: " line with what it got
// and how long the requests took, and a line with "given" or "refused". After its own steps the
// program starts itself once as a child, which runs the same steps while the parent holds the two
// pools of pools-113 if it gets them, and else those of pools-100: that is the second process of an
// engine. The lines of the two start with "first: " and "second: ".
//
// A refusal is an answer and never fails the program. It fails only for what is wrong by itself: a
// reservation that is not aligned or lies over another, a free that fails, or a child that does not
// start or end. "--expect phone" asks for that judgement, which the program makes without it too.
//
// There is no i686 build: only 64-bit code can ask for these sizes.

#include <stdarg.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include <windows.h>

#include "child_process.h"
#include "test_output.h"

#define PP_PROGRAM "engine_addresses"
#define PP_CHILD_ROLE "child"

#define PP_KIB 1024ULL
#define PP_GIB (1024ULL * 1024ULL * 1024ULL)
#define PP_TIB (1024ULL * PP_GIB)

// The granularity of Windows' reservations, which is also what Chromium's second pool has before
// it.
#define PP_GRANULARITY (64ULL * PP_KIB)

// The bits of the random addresses, and how often a block is asked for at one of them, and then at
// the address inside a larger block, which another thread may take in between.
#define PP_ADDRESS_BITS 47U
#define PP_HINT_TRIES 3U
#define PP_PLACE_TRIES 3U

// The smallest block that the sandbox step asks for, and how many blocks of 4 GiB the cage step
// takes after the first.
#define PP_SANDBOX_LEAST (8ULL * PP_GIB)
#define PP_CAGE_MORE_MAX 32U

// The most blocks that a process holds at once, and the bytes of the text of an "info: " line.
#define PP_LIVE_MAX 40U
#define PP_DETAIL_MAX 256U

// The seeds of the two processes' random addresses, any numbers but 0.
#define PP_SEED_FIRST 0x9E3779B97F4A7C15ULL
#define PP_SEED_SECOND 0xD1B54A32D192ED03ULL

// How long the child's steps may take, in milliseconds. A refused search can take long. The bound
// is well below the 300 s of the harness's case, so that a child that hangs is named by this
// program.
#define PP_CHILD_RUN_BOUND_MS 120000U

// A reservation that the process holds.
struct block {
    void *base;
    uint64_t length;
};

// One process's requests: how its lines start, the state of its random addresses, and what it
// holds now.
struct asker {
    struct pp_test_run *run;
    const char *who;
    uint64_t random;
    struct block live[PP_LIVE_MAX];
    size_t live_count;
};

// A number of bytes in GiB with one decimal.
struct gib {
    unsigned long long whole;
    unsigned long long tenth;
};

static struct gib in_gib(uint64_t bytes) {
    const uint64_t tenths = (bytes * 10U) / PP_GIB;
    return (struct gib){.whole = tenths / 10U, .tenth = tenths % 10U};
}

// Adds to a text of PP_DETAIL_MAX bytes; what does not fit is cut.
static void append(char *detail, const char *format, ...) __attribute__((format(printf, 2, 3)));

static void append(char *detail, const char *format, ...) {
    const size_t used = strlen(detail);
    va_list arguments;
    va_start(arguments, format);
    (void)vsnprintf(detail + used, PP_DETAIL_MAX - used, format, arguments);
    va_end(arguments);
}

// ---- the requests ----

static uint64_t next_random(uint64_t *state) {
    uint64_t value = *state;
    value ^= value << 13U;
    value ^= value >> 7U;
    value ^= value << 17U;
    *state = value;
    return value;
}

static uint64_t address_of(const void *pointer) { return (uint64_t)(uintptr_t)pointer; }

// The pointer with this value. A cast would hide from the analysis where the pointer came from.
static void *pointer_of(uint64_t address) {
    const uintptr_t value = (uintptr_t)address;
    void *pointer = NULL;
    memcpy((void *)&pointer, &value, sizeof pointer);
    return pointer;
}

static void *ask(void *wanted, uint64_t length) {
    return VirtualAlloc(wanted, (SIZE_T)length, MEM_RESERVE, PAGE_NOACCESS);
}

static void free_block(struct asker *asker, void *base) {
    if (!pp_test_check(asker->run, VirtualFree(base, 0U, MEM_RELEASE) != FALSE,
                       "a free succeeds")) {
        pp_test_line(asker->run, "%s: %s: VirtualFree failed with %lu", PP_PROGRAM, asker->who,
                     GetLastError());
    }
}

static void release_all(struct asker *asker) {
    while (asker->live_count > 0U) {
        asker->live_count--;
        free_block(asker, asker->live[asker->live_count].base);
    }
}

// Notes a reservation, and checks that the part after the first before bytes is aligned and that it
// lies over no other one that the process holds.
static void keep(struct asker *asker, void *base, uint64_t length, uint64_t alignment,
                 uint64_t before) {
    const uint64_t start = address_of(base);
    if (!pp_test_check(asker->run, (start + before) % alignment == 0U,
                       "a reservation is aligned")) {
        pp_test_line(asker->run, "%s: %s: 0x%llx with %llu before it is not aligned to 0x%llx",
                     PP_PROGRAM, asker->who, (unsigned long long)start, (unsigned long long)before,
                     (unsigned long long)alignment);
    }
    for (size_t index = 0U; index < asker->live_count; index++) {
        const uint64_t other = address_of(asker->live[index].base);
        const bool apart =
            (start >= other + asker->live[index].length || other >= start + length) != 0;
        if (!pp_test_check(asker->run, apart, "a reservation lies over no other")) {
            pp_test_line(asker->run, "%s: %s: 0x%llx lies over 0x%llx", PP_PROGRAM, asker->who,
                         (unsigned long long)start, (unsigned long long)other);
        }
    }
    if (pp_test_check(asker->run, asker->live_count < PP_LIVE_MAX,
                      "the list of reservations has room")) {
        asker->live[asker->live_count] = (struct block){.base = base, .length = length};
        asker->live_count++;
    }
}

// Reserves size bytes whose first multiple of alignment lies before bytes after their start, and
// returns that aligned address, or 0 with the error of the last request.
static uint64_t reserve_aligned(struct asker *asker, uint64_t size, uint64_t alignment,
                                uint64_t before, DWORD *error) {
    const uint64_t length = size + before;
    for (unsigned attempt = 0U; attempt < PP_HINT_TRIES; attempt++) {
        uint64_t aligned = next_random(&asker->random) >> (64U - PP_ADDRESS_BITS);
        aligned -= aligned % alignment;
        // The address 0 would leave the choice to the system.
        if (aligned == 0U) {
            aligned = alignment;
        }
        void *base = ask(pointer_of(aligned - before), length);
        if (base != NULL) {
            keep(asker, base, length, alignment, before);
            return address_of(base) + before;
        }
    }
    for (unsigned attempt = 0U; attempt < PP_PLACE_TRIES; attempt++) {
        void *wide = ask(NULL, length + alignment);
        if (wide == NULL) {
            *error = GetLastError();
            return 0U;
        }
        uint64_t aligned = address_of(wide) + before + alignment - 1U;
        aligned -= aligned % alignment;
        free_block(asker, wide);
        void *base = ask(pointer_of(aligned - before), length);
        if (base != NULL) {
            keep(asker, base, length, alignment, before);
            return address_of(base) + before;
        }
        *error = GetLastError();
    }
    return 0U;
}

// Reserves count blocks of size bytes aligned to their size, the second with second_before bytes
// before it, and writes what it got into detail. It stops at the first refusal. The blocks stay.
static bool take_pools(struct asker *asker, unsigned count, uint64_t size, uint64_t second_before,
                       char *detail) {
    detail[0] = '\0';
    for (unsigned index = 0U; index < count; index++) {
        DWORD error = ERROR_SUCCESS;
        const uint64_t before = index == 1U ? second_before : 0U;
        const uint64_t address = reserve_aligned(asker, size, size, before, &error);
        const struct gib wanted = in_gib(size);
        const char *separator = index == 0U ? "" : "; ";
        if (address == 0U) {
            append(detail, "%s%llu.%llu GiB refused, error %lu", separator, wanted.whole,
                   wanted.tenth, error);
            return false;
        }
        const struct gib at = in_gib(address);
        append(detail, "%s%llu.%llu GiB at %llu.%llu GiB", separator, wanted.whole, wanted.tenth,
               at.whole, at.tenth);
    }
    return true;
}

// Whether a block of this size is free anywhere. It is freed at once.
static bool fits(struct asker *asker, uint64_t size) {
    void *base = ask(NULL, size);
    if (base == NULL) {
        return false;
    }
    free_block(asker, base);
    return true;
}

// ---- the steps ----

static void report(struct asker *asker, const char *step, bool given, const char *detail,
                   LONGLONG start) {
    const unsigned long long microseconds = pp_ticks_to_us(pp_ticks_now() - start);
    pp_test_line(asker->run, "info: %s: %s: %s, %llu.%03llu ms", asker->who, step, detail,
                 microseconds / 1000U, microseconds % 1000U);
    pp_test_line(asker->run, "%s: %s: %s", asker->who, step, given ? "given" : "refused");
}

static void pools_step(struct asker *asker, const char *step, unsigned count, uint64_t size,
                       uint64_t second_before) {
    char detail[PP_DETAIL_MAX];
    const LONGLONG start = pp_ticks_now();
    const bool given = take_pools(asker, count, size, second_before, detail);
    report(asker, step, given, detail, start);
    release_all(asker);
}

static void cage_step(struct asker *asker) {
    const uint64_t size = 4U * PP_GIB;
    char detail[PP_DETAIL_MAX] = "";
    DWORD error = ERROR_SUCCESS;
    const LONGLONG start = pp_ticks_now();
    const bool given = reserve_aligned(asker, size, size, 0U, &error) != 0U;
    unsigned more = 0U;
    DWORD ignored = ERROR_SUCCESS;
    while (given && more < PP_CAGE_MORE_MAX &&
           reserve_aligned(asker, size, size, 0U, &ignored) != 0U) {
        more++;
    }
    if (given) {
        append(detail, "4.0 GiB given, and %u more of these", more);
    } else {
        append(detail, "4.0 GiB refused, error %lu", error);
    }
    report(asker, "cage", given, detail, start);
    release_all(asker);
}

static void sandbox_step(struct asker *asker) {
    char detail[PP_DETAIL_MAX] = "";
    DWORD error = ERROR_SUCCESS;
    bool given = false;
    const LONGLONG start = pp_ticks_now();
    for (uint64_t size = PP_TIB; !given && size >= PP_SANDBOX_LEAST; size /= 2U) {
        void *base = ask(NULL, size);
        if (base == NULL) {
            error = GetLastError();
            continue;
        }
        keep(asker, base, size, PP_GRANULARITY, 0U);
        const struct gib got = in_gib(size);
        const struct gib at = in_gib(address_of(base));
        append(detail, "%llu.%llu GiB at %llu.%llu GiB", got.whole, got.tenth, at.whole, at.tenth);
        given = true;
    }
    if (!given) {
        append(detail, "refused from 1024.0 GiB down to 8.0 GiB, error %lu", error);
    }
    report(asker, "sandbox", given, detail, start);
    release_all(asker);
}

static void largest_step(struct asker *asker) {
    char detail[PP_DETAIL_MAX] = "";
    const LONGLONG start = pp_ticks_now();
    uint64_t largest = 0U;
    if (fits(asker, PP_TIB)) {
        largest = PP_TIB;
    } else if (fits(asker, PP_GRANULARITY)) {
        // low fits and high does not, both multiples of the granularity.
        uint64_t low = PP_GRANULARITY;
        uint64_t high = PP_TIB;
        while (high - low > PP_GRANULARITY) {
            uint64_t middle = low + ((high - low) / 2U);
            middle -= middle % PP_GRANULARITY;
            if (fits(asker, middle)) {
                low = middle;
            } else {
                high = middle;
            }
        }
        largest = low;
    }
    const struct gib got = in_gib(largest);
    if (largest == 0U) {
        append(detail, "not even 64 KiB");
    } else {
        append(detail, "%llu.%llu GiB%s", got.whole, got.tenth,
               largest == PP_TIB ? " or more" : "");
    }
    report(asker, "largest", largest != 0U, detail, start);
}

static void run_steps(struct asker *asker) {
    pools_step(asker, "pools-113", 2U, 16U * PP_GIB, PP_GRANULARITY);
    pools_step(asker, "pools-160", 1U, 32U * PP_GIB, 0U);
    pools_step(asker, "pools-100", 2U, 8U * PP_GIB, 0U);
    cage_step(asker);
    sandbox_step(asker);
    largest_step(asker);
}

// ---- the two processes ----

// Takes the pools that the second process is to find taken, and runs the child while they are held.
static void run_beside_pools(struct asker *asker) {
    char detail[PP_DETAIL_MAX];
    const char *held = "pools-113";
    if (!take_pools(asker, 2U, 16U * PP_GIB, PP_GRANULARITY, detail)) {
        release_all(asker);
        held = "pools-100";
        if (!take_pools(asker, 2U, 8U * PP_GIB, 0U, detail)) {
            release_all(asker);
            held = "nothing";
        }
    }
    pp_test_line(asker->run, "info: %s: holds: %s", asker->who, detail);
    pp_test_line(asker->run, "%s: holds: %s", asker->who, held);

    struct pp_child child = {NULL, NULL, NULL, NULL};
    if (pp_child_start(asker->run, &child, PP_CHILD_ROLE, 1U, NULL)) {
        if (pp_child_wait_ready(asker->run, &child)) {
            (void)WaitForSingleObject(child.process, PP_CHILD_RUN_BOUND_MS);
            (void)pp_child_ends_with(asker->run, &child, 0U);
        }
        pp_child_release(&child);
    }
    release_all(asker);
}

// The child prints through the standard output that it got from its parent.
static int run_child(int argc, char **argv) {
    struct pp_test_run run = {.program = PP_PROGRAM};
    struct pp_child_self self;
    if (!pp_child_self_open(&self, PP_PROGRAM, argc, argv) || !pp_child_self_ready(&self)) {
        return PP_CHILD_EXIT_SETUP;
    }
    struct asker asker = {.run = &run, .who = "second", .random = PP_SEED_SECOND};
    run_steps(&asker);
    return run.failures == 0U && !run.output_failed ? 0 : PP_TEST_EXIT_FAILURE;
}

int main(int argc, char **argv) {
    if (argc > 1 && strcmp(argv[1], PP_CHILD_ROLE) == 0) {
        return run_child(argc, argv);
    }
    struct pp_test_run run = {.program = PP_PROGRAM};
    const bool expect_phone =
        (argc == 3 && strcmp(argv[1], "--expect") == 0 && strcmp(argv[2], "phone") == 0) != 0;
    if (!pp_test_check(&run, (argc == 1 || expect_phone) != 0,
                       "the only argument is --expect phone")) {
        return pp_test_finish(&run, 0);
    }
    pp_test_line(&run, "%s: an %s build", PP_PROGRAM, PP_TEST_ARCHITECTURE);
    struct asker asker = {.run = &run, .who = "first", .random = PP_SEED_FIRST};
    run_steps(&asker);
    run_beside_pools(&asker);
    return pp_test_finish(&run, 0);
}
