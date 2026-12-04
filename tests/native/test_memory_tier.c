// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// S6.3.3: the host's side of the file-backed tier. Commits read back what was written, pages
// given back become inaccessible reserved memory and free their blocks, and the counters return
// to zero. The test exports of version 1.11 open, read and close it, and run its canary.

#include <signal.h>
#include <stdatomic.h>
#include <stdint.h>
#include <string.h>
#include <sys/mman.h>
#include <unistd.h>

#include "paneport/testing.h"
#include "paneport/wine_bridge.h"
#include "signals/signals.h"
#include "test_support.h"
#include "tier/tier.h"

#define MIB (UINT64_C(1024) * 1024U)

// A folder of the test's own with an open tier, and a reserved range to commit in.
typedef struct tier_test_t {
    char folder[64];
    uint8_t *base;
    uint64_t size;
} tier_test_t;

static tier_test_t open_tier(uint64_t size) {
    tier_test_t test = {.size = size};
    pp_make_folder(test.folder, sizeof test.folder);
    PP_CHECK_EQUAL(pp_tier_open(test.folder, 0U), PP_OK);
    void *base = mmap(NULL, (size_t)size, PROT_NONE, MAP_PRIVATE | MAP_ANON, -1, 0);
    PP_CHECK(base != MAP_FAILED);
    test.base = base;
    return test;
}

static void close_tier(tier_test_t *test) {
    pp_tier_close();
    PP_CHECK_EQUAL(munmap(test->base, (size_t)test->size), 0);
    PP_CHECK_EQUAL(rmdir(test->folder), 0);
}

static uint64_t address_at(const tier_test_t *test, uint64_t offset) {
    return (uint64_t)(uintptr_t)(test->base + offset);
}

static pp_tier_stats_t stats_now(void) {
    pp_tier_stats_t stats;
    pp_tier_read_stats(&stats);
    return stats;
}

static bool holds(const uint8_t *bytes, uint8_t value, uint64_t size) {
    for (uint64_t index = 0U; index < size; index++) {
        if (bytes[index] != value) {
            return false;
        }
    }
    return true;
}

// The backing file has no name while the tier is open, so its folder can be removed.
static void file_is_unlinked(void) {
    char folder[64];
    pp_make_folder(folder, sizeof folder);
    PP_CHECK_EQUAL(pp_tier_open(folder, 0U), PP_OK);
    PP_CHECK_EQUAL(rmdir(folder), 0);
    PP_CHECK_EQUAL(pp_tier_open(folder, 0U), PP_E_ALREADY_INITIALIZED);
    pp_tier_close();
    pp_tier_close();
    PP_CHECK_EQUAL(pp_tier_open(folder, 0U), PP_E_IO);
}

// Blocks are committed, filled, read back, given back and committed again.
static void commits_read_back_and_free(void) {
    const uint64_t block = 8U * MIB;
    tier_test_t test = open_tier(8U * block);
    for (uint64_t index = 0U; index < 8U; index++) {
        PP_CHECK_EQUAL(pp_tier_map(address_at(&test, index * block), block), PP_OK);
        PP_CHECK(holds(test.base + (index * block), 0U, block));
        memset(test.base + (index * block), (int)(index + 1U), (size_t)block);
    }
    for (uint64_t index = 0U; index < 8U; index++) {
        PP_CHECK(holds(test.base + (index * block), (uint8_t)(index + 1U), block));
    }
    pp_tier_stats_t stats = stats_now();
    PP_CHECK_EQUAL(stats.mapped_bytes, 8U * block);
    PP_CHECK_EQUAL(stats.commits, 8U);
    PP_CHECK_EQUAL(stats.mappings, 8U);

    for (uint64_t index = 0U; index < 8U; index++) {
        PP_CHECK_EQUAL(pp_tier_unmap(address_at(&test, index * block), block), PP_OK);
    }
    stats = stats_now();
    PP_CHECK_EQUAL(stats.mapped_bytes, 0U);
    PP_CHECK_EQUAL(stats.commits, 0U);
    PP_CHECK_EQUAL(stats.mappings, 0U);
    PP_CHECK_EQUAL(stats.peak_mapped_bytes, 8U * block);
    PP_CHECK_EQUAL(stats.punch_failures, 0U);

    // A range committed again reads zeros.
    PP_CHECK_EQUAL(pp_tier_map(address_at(&test, 0U), block), PP_OK);
    PP_CHECK(holds(test.base, 0U, block));
    close_tier(&test);
    PP_CHECK_EQUAL(stats_now().mapped_bytes, 0U);
}

// A part of the middle splits a commit, and one call can span several commits and pages that
// are not the tier's.
static void partial_unmap_splits_commits(void) {
    tier_test_t test = open_tier(16U * MIB);
    PP_CHECK_EQUAL(pp_tier_map(address_at(&test, 0U), 4U * MIB), PP_OK);
    memset(test.base, 0x5A, (size_t)(4U * MIB));

    PP_CHECK_EQUAL(pp_tier_unmap(address_at(&test, MIB), MIB), PP_OK);
    pp_tier_stats_t stats = stats_now();
    PP_CHECK_EQUAL(stats.mapped_bytes, 3U * MIB);
    PP_CHECK_EQUAL(stats.commits, 1U);
    PP_CHECK_EQUAL(stats.mappings, 2U);
    PP_CHECK(holds(test.base, 0x5A, MIB));
    PP_CHECK(holds(test.base + (2U * MIB), 0x5A, 2U * MIB));

    // The hole takes a new commit, which reads zeros.
    PP_CHECK_EQUAL(pp_tier_map(address_at(&test, MIB), MIB), PP_OK);
    PP_CHECK(holds(test.base + MIB, 0U, MIB));
    PP_CHECK_EQUAL(pp_tier_map(address_at(&test, 8U * MIB), 2U * MIB), PP_OK);
    memset(test.base + (8U * MIB), 0x33, (size_t)(2U * MIB));

    // The head of the first commit, all of the second, and the tail of the first.
    PP_CHECK_EQUAL(pp_tier_unmap(address_at(&test, 0U), 3U * MIB), PP_OK);
    stats = stats_now();
    PP_CHECK_EQUAL(stats.mapped_bytes, 3U * MIB);
    PP_CHECK_EQUAL(stats.commits, 2U);
    PP_CHECK(holds(test.base + (3U * MIB), 0x5A, MIB));
    PP_CHECK(holds(test.base + (8U * MIB), 0x33, 2U * MIB));

    PP_CHECK_EQUAL(pp_tier_unmap(address_at(&test, 0U), test.size), PP_OK);
    stats = stats_now();
    PP_CHECK_EQUAL(stats.mapped_bytes, 0U);
    PP_CHECK_EQUAL(stats.commits, 0U);
    PP_CHECK_EQUAL(stats.mappings, 0U);
    close_tier(&test);
}

// Pages given back free their blocks in the file.
static void unmap_frees_blocks(void) {
    const uint64_t size = 32U * MIB;
    tier_test_t test = open_tier(size);
    PP_CHECK_EQUAL(pp_tier_map(address_at(&test, 0U), size), PP_OK);
    memset(test.base, 0xC3, (size_t)size);
    PP_CHECK_EQUAL(msync(test.base, (size_t)size, MS_SYNC), 0);
    const uint64_t written = stats_now().allocated_bytes;
    PP_CHECK(written >= size);

    PP_CHECK_EQUAL(pp_tier_unmap(address_at(&test, 0U), size), PP_OK);
    PP_CHECK_EQUAL(stats_now().punch_failures, 0U);
    PP_CHECK(stats_now().allocated_bytes < written - (size / 2U));
    close_tier(&test);
}

typedef struct fault_record_t {
    _Atomic(uint32_t) faults;
    _Atomic(uint32_t) route;
    size_t page;
} fault_record_t;

// Makes the faulting page readable, so that the read runs again. Only mprotect and atomics.
static uint32_t open_the_page(pp_guest_fault_t *fault, void *user_data) {
    fault_record_t *record = user_data;
    atomic_store(&record->route, fault->route);
    (void)atomic_fetch_add(&record->faults, 1U);
    const uintptr_t page = (uintptr_t)fault->fault_address & ~(uintptr_t)(record->page - 1U);
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the address of the fault
    if (mprotect((void *)page, record->page, PROT_READ) != 0) {
        return PP_GUEST_FAULT_DECLINED;
    }
    return PP_GUEST_FAULT_HANDLED;
}

// A fault in a page that was given back takes the guest path by the commit's reservation, which
// goes once the whole commit went.
static void released_pages_fault_to_the_guest(void) {
    pp_start_host(NULL);
    tier_test_t test = open_tier(4U * MIB);
    PP_CHECK_EQUAL(pp_tier_map(address_at(&test, 0U), 2U * MIB), PP_OK);
    test.base[0] = 1U;
    PP_CHECK_EQUAL(pp_tier_unmap(address_at(&test, 0U), MIB), PP_OK);

    fault_record_t record = {.page = (size_t)sysconf(_SC_PAGESIZE)};
    PP_CHECK_EQUAL(pp_signals_set_guest_handler(open_the_page, &record), PP_OK);
    const volatile uint8_t *released = test.base;
    PP_CHECK_EQUAL(released[0], 0U);
    PP_CHECK_EQUAL(atomic_load(&record.faults), 1U);
    PP_CHECK_EQUAL(atomic_load(&record.route), PP_FAULT_ROUTE_RESERVATION);
    PP_CHECK_EQUAL(pp_signals_set_guest_handler(NULL, NULL), PP_OK);

    // Every slot of the table is free again after the rest of the commit went.
    PP_CHECK_EQUAL(pp_tier_unmap(address_at(&test, MIB), MIB), PP_OK);
    uint64_t handle = 0U;
    for (uint32_t index = 0U; index < PP_SIGNAL_RESERVATIONS; index++) {
        PP_CHECK_EQUAL(
            pp_signals_add_reservation(UINT64_C(0x10000) * (index + 1U), 0x1000U, &handle), PP_OK);
    }
    // A full table refuses a commit and leaves the range as it was.
    PP_CHECK_EQUAL(pp_tier_map(address_at(&test, 0U), MIB), PP_E_OUT_OF_MEMORY);
    PP_CHECK_EQUAL(stats_now().mapped_bytes, 0U);
    close_tier(&test);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

static void refusals(void) {
    PP_CHECK_EQUAL(pp_tier_map(MIB, MIB), PP_E_NOT_INITIALIZED);
    PP_CHECK_EQUAL(pp_tier_unmap(MIB, MIB), PP_E_NOT_INITIALIZED);
    PP_CHECK_EQUAL(pp_tier_open(NULL, 0U), PP_E_INVALID_ARGUMENT);

    const uint64_t size = (uint64_t)(PP_TIER_MAX_COMMITS + 1U) * MIB;
    tier_test_t test = open_tier(size);
    const uint64_t base = address_at(&test, 0U);
    PP_CHECK_EQUAL(pp_tier_map(0U, MIB), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_tier_map(base + 1U, MIB), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_tier_map(base, MIB + 1U), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_tier_map(base, MIB / 2U), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_tier_unmap(base + 1U, MIB), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_tier_unmap(base, 0U), PP_E_INVALID_ARGUMENT);

    for (uint32_t index = 0U; index < PP_TIER_MAX_COMMITS; index++) {
        PP_CHECK_EQUAL(pp_tier_map(base + (index * MIB), MIB), PP_OK);
    }
    PP_CHECK_EQUAL(pp_tier_map(base + (PP_TIER_MAX_COMMITS * MIB), MIB), PP_E_OUT_OF_MEMORY);
    PP_CHECK_EQUAL(pp_tier_map(base, MIB), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(stats_now().commits, PP_TIER_MAX_COMMITS);
    PP_CHECK_EQUAL(stats_now().refused, 1U);
    close_tier(&test);

    // No volume keeps this much free.
    char folder[64];
    pp_make_folder(folder, sizeof folder);
    PP_CHECK_EQUAL(pp_tier_open(folder, UINT64_MAX), PP_OK);
    void *range = mmap(NULL, (size_t)MIB, PROT_NONE, MAP_PRIVATE | MAP_ANON, -1, 0);
    PP_CHECK(range != MAP_FAILED);
    PP_CHECK_EQUAL(pp_tier_map((uint64_t)(uintptr_t)range, MIB), PP_E_OUT_OF_MEMORY);
    PP_CHECK_EQUAL(stats_now().refused, 1U);
    pp_tier_close();
    PP_CHECK_EQUAL(munmap(range, (size_t)MIB), 0);
    PP_CHECK_EQUAL(rmdir(folder), 0);
}

#define THREADS 4U
#define THREAD_BYTES (2U * MIB)
#define ROUNDS 50U

static void *commit_and_give_back(void *argument) {
    const pp_thread_argument_t *thread = argument;
    const tier_test_t *test = thread->context;
    uint8_t *own = test->base + (thread->number * THREAD_BYTES);
    const uint64_t address = (uint64_t)(uintptr_t)own;
    const uint8_t value = (uint8_t)(thread->number + 1U);
    for (uint32_t round = 0U; round < ROUNDS; round++) {
        PP_CHECK_EQUAL(pp_tier_map(address, 2U * MIB), PP_OK);
        memset(own, value, 4096U);
        PP_CHECK(holds(own, value, 4096U));
        PP_CHECK_EQUAL(pp_tier_unmap(address, MIB), PP_OK);
        (void)stats_now();
        PP_CHECK_EQUAL(pp_tier_unmap(address + MIB, MIB), PP_OK);
    }
    return NULL;
}

static void commits_from_many_threads(void) {
    tier_test_t test = open_tier(THREADS * THREAD_BYTES);
    pthread_t threads[THREADS];
    pp_thread_argument_t arguments[THREADS];
    pp_start_threads(threads, arguments, THREADS, commit_and_give_back, &test);
    pp_join_threads(threads, THREADS);
    PP_CHECK_EQUAL(stats_now().mapped_bytes, 0U);
    PP_CHECK_EQUAL(stats_now().commits, 0U);
    close_tier(&test);
}

// The test exports open, read and close the tier as the runtime harness does, and a tier opened
// with a reserve that no volume keeps refuses every commit.
static void exports_open_read_and_close(void) {
    char folder[64];
    pp_make_folder(folder, sizeof folder);
    void *range = mmap(NULL, (size_t)(2U * MIB), PROT_NONE, MAP_PRIVATE | MAP_ANON, -1, 0);
    PP_CHECK(range != MAP_FAILED);
    const uint64_t base = (uint64_t)(uintptr_t)range;
    PP_CHECK_EQUAL(pp_test_memory_tier_open(NULL, 0U), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_memory_tier_open(folder, 0U), PP_OK);
    PP_CHECK_EQUAL(pp_test_memory_tier_open(folder, 0U), PP_E_BUSY);
    PP_CHECK_EQUAL(pp_tier_map(base, 2U * MIB), PP_OK);

    uint64_t mapped = 0U;
    uint32_t commits = 0U;
    uint32_t refused = 1U;
    uint32_t punch_failures = 1U;
    PP_CHECK_EQUAL(pp_test_memory_tier_read(&mapped, &commits, &refused, &punch_failures), PP_OK);
    PP_CHECK_EQUAL(mapped, 2U * MIB);
    PP_CHECK_EQUAL(commits, 1U);
    PP_CHECK_EQUAL(refused, 0U);
    PP_CHECK_EQUAL(punch_failures, 0U);
    PP_CHECK_EQUAL(pp_test_memory_tier_read(NULL, NULL, NULL, NULL), PP_OK);

    // Closing gives the pages back and zeroes the counters, and a second close does nothing.
    PP_CHECK_EQUAL(pp_test_memory_tier_close(), PP_OK);
    PP_CHECK_EQUAL(pp_test_memory_tier_read(&mapped, &commits, NULL, NULL), PP_OK);
    PP_CHECK_EQUAL(mapped, 0U);
    PP_CHECK_EQUAL(commits, 0U);
    PP_CHECK_EQUAL(pp_test_memory_tier_close(), PP_OK);

    PP_CHECK_EQUAL(pp_test_memory_tier_open(folder, UINT64_MAX), PP_OK);
    PP_CHECK_EQUAL(pp_tier_map(base, 2U * MIB), PP_E_OUT_OF_MEMORY);
    PP_CHECK_EQUAL(pp_test_memory_tier_read(&mapped, &commits, &refused, NULL), PP_OK);
    PP_CHECK_EQUAL(mapped, 0U);
    PP_CHECK_EQUAL(refused, 1U);
    PP_CHECK_EQUAL(pp_test_memory_tier_close(), PP_OK);
    PP_CHECK_EQUAL(munmap(range, (size_t)(2U * MIB)), 0);
    PP_CHECK_EQUAL(rmdir(folder), 0);
}

// The canary writes through the tier in commits of 64 MiB at most, reads every page back, gives
// everything back and closes the tier, so that it can run again.
static void canary_reads_back(void) {
    char folder[64];
    pp_make_folder(folder, sizeof folder);
    pp_test_memory_tier_canary_t result = {.struct_size = (uint32_t)sizeof result};
    PP_CHECK_EQUAL(pp_test_memory_tier_canary(folder, 72U * MIB, &result), PP_OK);
    PP_CHECK_EQUAL(result.struct_size, sizeof result);
    PP_CHECK_EQUAL(result.commits, 2U);
    PP_CHECK_EQUAL(result.bytes, 72U * MIB);
    PP_CHECK_EQUAL(result.mismatched_pages, 0U);
    PP_CHECK_EQUAL(result.mapped_after_bytes, 0U);
    PP_CHECK(result.footprint_before_bytes > 0U);
    PP_CHECK(result.footprint_filled_bytes > 0U);
    PP_CHECK(result.footprint_after_bytes > 0U);
    PP_CHECK_EQUAL(stats_now().mapped_bytes, 0U);

    PP_CHECK_EQUAL(pp_test_memory_tier_canary(folder, MIB, &result), PP_OK);
    PP_CHECK_EQUAL(result.commits, 1U);
    PP_CHECK_EQUAL(result.mismatched_pages, 0U);
    PP_CHECK_EQUAL(rmdir(folder), 0);
}

// The canary refuses what it cannot run, and a tier that is open already.
static void canary_refusals(void) {
    char folder[64];
    pp_make_folder(folder, sizeof folder);
    pp_test_memory_tier_canary_t result = {.struct_size = (uint32_t)sizeof result};
    PP_CHECK_EQUAL(pp_test_memory_tier_canary(NULL, MIB, &result), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_memory_tier_canary(folder, MIB, NULL), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_memory_tier_canary(folder, 0U, &result), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_memory_tier_canary(folder, MIB + 4096U, &result), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_memory_tier_canary(folder, 8192U * MIB, &result), PP_E_INVALID_ARGUMENT);
    pp_test_memory_tier_canary_t small = {.struct_size = (uint32_t)sizeof small - 1U};
    PP_CHECK_EQUAL(pp_test_memory_tier_canary(folder, MIB, &small), PP_E_INVALID_ARGUMENT);

    PP_CHECK_EQUAL(pp_tier_open(folder, 0U), PP_OK);
    PP_CHECK_EQUAL(pp_test_memory_tier_canary(folder, MIB, &result), PP_E_BUSY);
    pp_tier_close();
    PP_CHECK_EQUAL(rmdir(folder), 0);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"file_is_unlinked", file_is_unlinked},
        {"commits_read_back_and_free", commits_read_back_and_free},
        {"partial_unmap_splits_commits", partial_unmap_splits_commits},
        {"unmap_frees_blocks", unmap_frees_blocks},
        {"released_pages_fault_to_the_guest", released_pages_fault_to_the_guest},
        {"refusals", refusals},
        {"commits_from_many_threads", commits_from_many_threads},
        {"exports_open_read_and_close", exports_open_read_and_close},
        {"canary_reads_back", canary_reads_back},
        {"canary_refusals", canary_refusals},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
