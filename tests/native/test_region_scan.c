// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The scan for mappings that are writable and executable at once (src/native/host/region_scan.h),
// which the device test flavor repeats every ten seconds during a run (L5, S5.0.1). The cases
// check the function that decides about one region with regions that no system would map, with
// exact numbers, and then the export against a real walk: a clean process, a planted mapping,
// a capacity below the count, and the arguments that the export refuses. The shipped build must
// not hold the scanner: tests/native/check_not_compiled.cmake checks that.

#include <mach/vm_prot.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <sys/mman.h>
#include <unistd.h>

#include "paneport/testing.h"
#include "pp_check.h"
#include "region_scan.h"

#define PAGE UINT64_C(16384)
#define READ_EXECUTE ((int)(VM_PROT_READ | VM_PROT_EXECUTE))
#define READ_WRITE ((int)(VM_PROT_READ | VM_PROT_WRITE))
#define ALL ((int)(VM_PROT_READ | VM_PROT_WRITE | VM_PROT_EXECUTE))
#define WRITE_EXECUTE ((int)(VM_PROT_WRITE | VM_PROT_EXECUTE))

// An address that no region of the test claims: the function never reads memory.
#define PLANTED UINT64_C(0x2f0000000)

#define CAPACITY 64U

static void a_region_is_a_finding_by_its_current_protection(void) {
    pp_test_region_scan_t scan = {.struct_size = (uint32_t)sizeof scan};
    pp_test_region_range_t ranges[4];
    memset(ranges, 0xAB, sizeof ranges);

    // Writable and executable now: a finding, whatever the maximum is.
    pp_region_scan_add(&scan, ranges, 4U, PLANTED, 4U * PAGE, ALL, ALL);
    PP_CHECK_EQUAL(scan.regions, 1U);
    PP_CHECK_EQUAL(scan.findings, 1U);
    PP_CHECK_EQUAL(scan.kept, 1U);
    PP_CHECK_EQUAL(ranges[0].struct_size, sizeof ranges[0]);
    PP_CHECK_EQUAL(ranges[0].start, PLANTED);
    PP_CHECK_EQUAL(ranges[0].size, 4U * PAGE);
    PP_CHECK_EQUAL(ranges[0].protection, ALL);
    PP_CHECK_EQUAL(ranges[0].max_protection, ALL);
    PP_CHECK_EQUAL(ranges[0].reserved, 0U);
    PP_CHECK_EQUAL(scan.max_both_regions, 1U);
    PP_CHECK_EQUAL(scan.max_both_bytes, 4U * PAGE);

    // Writable and executable without the read bit is one too.
    pp_region_scan_add(&scan, ranges, 4U, PLANTED + (8U * PAGE), PAGE, WRITE_EXECUTE, ALL);
    PP_CHECK_EQUAL(scan.findings, 2U);
    PP_CHECK_EQUAL(ranges[1].protection, WRITE_EXECUTE);

    // Executable only, writable only and nothing: no finding, with any maximum, and the maximum
    // counts as a measure only.
    pp_test_region_scan_t quiet = {.struct_size = (uint32_t)sizeof quiet};
    pp_region_scan_add(&quiet, ranges, 4U, PLANTED, 4U * PAGE, READ_EXECUTE, ALL);
    pp_region_scan_add(&quiet, ranges, 4U, PLANTED + (8U * PAGE), 2U * PAGE, READ_WRITE, ALL);
    pp_region_scan_add(&quiet, ranges, 4U, PLANTED + (16U * PAGE), PAGE, 0, ALL);
    pp_region_scan_add(&quiet, ranges, 4U, PLANTED + (24U * PAGE), PAGE, READ_EXECUTE,
                       READ_EXECUTE);
    pp_region_scan_add(&quiet, ranges, 4U, PLANTED + (32U * PAGE), PAGE, READ_WRITE, READ_WRITE);
    PP_CHECK_EQUAL(quiet.regions, 5U);
    PP_CHECK_EQUAL(quiet.findings, 0U);
    PP_CHECK_EQUAL(quiet.kept, 0U);
    PP_CHECK_EQUAL(quiet.max_both_regions, 3U);
    PP_CHECK_EQUAL(quiet.max_both_bytes, 7U * PAGE);
}

static void the_count_goes_on_past_the_capacity(void) {
    pp_test_region_scan_t scan = {.struct_size = (uint32_t)sizeof scan};
    pp_test_region_range_t ranges[2];
    memset(ranges, 0xAB, sizeof ranges);
    for (uint64_t index = 0U; index < 5U; index++) {
        pp_region_scan_add(&scan, ranges, 2U, PLANTED + (index * 8U * PAGE), PAGE, ALL, ALL);
    }
    PP_CHECK_EQUAL(scan.findings, 5U);
    PP_CHECK_EQUAL(scan.kept, 2U);
    PP_CHECK_EQUAL(ranges[0].start, PLANTED);
    PP_CHECK_EQUAL(ranges[1].start, PLANTED + (8U * PAGE));

    // Without room, and without an array, only the counts are kept.
    pp_test_region_scan_t counted = {.struct_size = (uint32_t)sizeof counted};
    for (uint64_t index = 0U; index < 3U; index++) {
        pp_region_scan_add(&counted, NULL, 0U, PLANTED + (index * 8U * PAGE), PAGE, ALL, ALL);
    }
    PP_CHECK_EQUAL(counted.findings, 3U);
    PP_CHECK_EQUAL(counted.kept, 0U);
}

static void clean_process_has_no_finding(void) {
    pp_test_region_scan_t scan = {.struct_size = (uint32_t)sizeof scan};
    pp_test_region_range_t ranges[CAPACITY];
    PP_CHECK_EQUAL(pp_test_scan_regions(&scan, ranges, CAPACITY), PP_OK);
    PP_CHECK(scan.regions > 10U);
    PP_CHECK_EQUAL(scan.findings, 0U);
    PP_CHECK_EQUAL(scan.kept, 0U);
    // A current protection of both needs a maximum of both, so no maximum count lies below.
    PP_CHECK(scan.max_both_regions >= scan.findings);

    // A second scan of the same process sees about the same: the walk resets its counts.
    pp_test_region_scan_t again = {.struct_size = (uint32_t)sizeof again, .findings = 77U};
    PP_CHECK_EQUAL(pp_test_scan_regions(&again, ranges, CAPACITY), PP_OK);
    PP_CHECK_EQUAL(again.findings, 0U);
    PP_CHECK(again.regions > 10U);
}

// Maps memory that is writable and executable at once, as the kernel allows it for a mapping
// that asks to hold JIT code. Returns NULL when this system gives none.
static void *map_writable_executable(size_t size) {
    // The test plants exactly the mapping that the analyzer warns about.
    // NOLINTNEXTLINE(clang-analyzer-security.MmapWriteExec)
    void *memory = mmap(NULL, size, PROT_READ | PROT_WRITE | PROT_EXEC,
                        MAP_PRIVATE | MAP_ANON | MAP_JIT, -1, 0);
    return memory == MAP_FAILED ? NULL : memory;
}

// The range that holds a page, or NULL.
static const pp_test_region_range_t *range_of(const pp_test_region_range_t *ranges, uint32_t kept,
                                              uint64_t address, uint64_t size) {
    for (uint32_t index = 0U; index < kept; index++) {
        if (ranges[index].start <= address &&
            address + size <= ranges[index].start + ranges[index].size) {
            return &ranges[index];
        }
    }
    return NULL;
}

static void planted_mapping_is_reported(void) {
    const uint64_t page = (uint64_t)getpagesize();
    const size_t size = (size_t)(4U * page);
    void *memory = map_writable_executable(size);
    if (memory == NULL) {
        (void)puts("Skipped: this system maps no memory that is writable and executable at once.");
        return;
    }
    pp_test_region_scan_t scan = {.struct_size = (uint32_t)sizeof scan};
    pp_test_region_range_t ranges[CAPACITY];
    PP_CHECK_EQUAL(pp_test_scan_regions(&scan, ranges, CAPACITY), PP_OK);
    PP_CHECK(scan.findings >= 1U);
    PP_CHECK(scan.kept >= 1U);
    PP_CHECK(scan.kept <= CAPACITY);
    const uint64_t address = (uint64_t)(uintptr_t)memory;
    const pp_test_region_range_t *found = range_of(ranges, scan.kept, address, (uint64_t)size);
    PP_CHECK(found != NULL);
    PP_CHECK_EQUAL(found->struct_size, sizeof *found);
    PP_CHECK_EQUAL(found->protection & WRITE_EXECUTE, WRITE_EXECUTE);
    PP_CHECK_EQUAL(found->max_protection & WRITE_EXECUTE, WRITE_EXECUTE);
    PP_CHECK(scan.max_both_regions >= scan.findings);
    PP_CHECK(scan.max_both_bytes >= (uint64_t)size);

    // Gone with the mapping.
    PP_CHECK_EQUAL(munmap(memory, size), 0);
    pp_test_region_scan_t after = {.struct_size = (uint32_t)sizeof after};
    PP_CHECK_EQUAL(pp_test_scan_regions(&after, ranges, CAPACITY), PP_OK);
    PP_CHECK_EQUAL(after.findings, scan.findings - 1U);
    PP_CHECK(range_of(ranges, after.kept, address, (uint64_t)size) == NULL);
}

static void small_capacity_keeps_the_first_and_counts_all(void) {
    const uint64_t page = (uint64_t)getpagesize();
    const size_t size = (size_t)(7U * page);
    char *memory = map_writable_executable(size);
    if (memory == NULL) {
        (void)puts("Skipped: this system maps no memory that is writable and executable at once.");
        return;
    }
    // Holes keep the kernel from joining the pages into one region: four mappings remain.
    for (size_t hole = 1U; hole < 7U; hole += 2U) {
        PP_CHECK_EQUAL(munmap(memory + (hole * page), (size_t)page), 0);
    }
    pp_test_region_range_t ranges[CAPACITY];
    pp_test_region_scan_t all = {.struct_size = (uint32_t)sizeof all};
    PP_CHECK_EQUAL(pp_test_scan_regions(&all, ranges, CAPACITY), PP_OK);
    PP_CHECK(all.findings >= 4U);
    PP_CHECK_EQUAL(all.kept, all.findings);

    pp_test_region_range_t two[2];
    memset(two, 0xAB, sizeof two);
    pp_test_region_scan_t small = {.struct_size = (uint32_t)sizeof small};
    PP_CHECK_EQUAL(pp_test_scan_regions(&small, two, 2U), PP_OK);
    PP_CHECK_EQUAL(small.findings, all.findings);
    PP_CHECK_EQUAL(small.kept, 2U);
    PP_CHECK_EQUAL(two[0].start, ranges[0].start);
    PP_CHECK_EQUAL(two[1].start, ranges[1].start);

    // Capacity 0 with no array counts alone.
    pp_test_region_scan_t counted = {.struct_size = (uint32_t)sizeof counted};
    PP_CHECK_EQUAL(pp_test_scan_regions(&counted, NULL, 0U), PP_OK);
    PP_CHECK_EQUAL(counted.findings, all.findings);
    PP_CHECK_EQUAL(counted.kept, 0U);

    for (size_t part = 0U; part < 7U; part += 2U) {
        PP_CHECK_EQUAL(munmap(memory + (part * page), (size_t)page), 0);
    }
}

static void arguments_are_checked(void) {
    pp_test_region_range_t ranges[CAPACITY];
    pp_test_region_scan_t scan = {.struct_size = (uint32_t)sizeof scan};
    PP_CHECK_EQUAL(pp_test_scan_regions(NULL, ranges, CAPACITY), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(pp_test_scan_regions(&scan, NULL, CAPACITY), PP_E_INVALID_ARGUMENT);
    pp_test_region_scan_t zero = {0};
    PP_CHECK_EQUAL(pp_test_scan_regions(&zero, ranges, CAPACITY), PP_E_INVALID_ARGUMENT);
    pp_test_region_scan_t small = {.struct_size = (uint32_t)sizeof small - 1U};
    PP_CHECK_EQUAL(pp_test_scan_regions(&small, ranges, CAPACITY), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(small.regions, 0U);
    // A caller that knows a later, larger struct passes.
    pp_test_region_scan_t larger = {.struct_size = (uint32_t)sizeof larger + 8U};
    PP_CHECK_EQUAL(pp_test_scan_regions(&larger, ranges, CAPACITY), PP_OK);
    PP_CHECK(larger.regions > 0U);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"a_region_is_a_finding_by_its_current_protection",
         a_region_is_a_finding_by_its_current_protection},
        {"the_count_goes_on_past_the_capacity", the_count_goes_on_past_the_capacity},
        {"clean_process_has_no_finding", clean_process_has_no_finding},
        {"planted_mapping_is_reported", planted_mapping_is_reported},
        {"small_capacity_keeps_the_first_and_counts_all",
         small_capacity_keeps_the_first_and_counts_all},
        {"arguments_are_checked", arguments_are_checked},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
