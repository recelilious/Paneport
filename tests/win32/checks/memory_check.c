// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "memory_check.h"

#include <stddef.h>
#include <stdint.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// GetPerformanceInfo as kernel32's K32GetPerformanceInfo, which needs no import library of its
// own.
#define PSAPI_VERSION 2
#include <psapi.h>

// The page size of x86-64 and i686 Windows, which every call must report.
#define PP_MEMORY_PAGE 4096U

// The classes of NtQuerySystemInformation that the report reads.
#define PP_MEMORY_BASIC_CLASS 0
#define PP_MEMORY_PERFORMANCE_CLASS 2

// The performance class's buffer, larger than SYSTEM_PERFORMANCE_INFORMATION of any version of
// Windows, and the offsets of the fields that the report reads, which are the same for x86-64 and
// i686: AvailablePages and TotalCommitLimit, after a LARGE_INTEGER, three more and three ULONGs.
#define PP_MEMORY_PERFORMANCE_SIZE 1024U
#define PP_MEMORY_AVAILABLE_PAGES 44U
#define PP_MEMORY_COMMIT_LIMIT 52U

// One block of the tier check in MiB and in bytes, how many blocks the reservation holds and how
// many there are in all, the size of the reservation, and the memory that the check commits, and
// that it decommits in the reservation, in MiB.
#define PP_MEMORY_BLOCK_MIB 16U
#define PP_MEMORY_BLOCK_BYTES ((SIZE_T)PP_MEMORY_BLOCK_MIB * 1024U * 1024U)
#define PP_MEMORY_RESERVED_BLOCKS 8U
#define PP_MEMORY_BLOCKS 16U
#define PP_MEMORY_RESERVATION_BYTES (PP_MEMORY_BLOCK_BYTES * PP_MEMORY_RESERVED_BLOCKS)
#define PP_MEMORY_BLOCK_WORDS (PP_MEMORY_BLOCK_BYTES / sizeof(uint64_t))
#define PP_MEMORY_TOTAL_MIB 256U
#define PP_MEMORY_RESERVED_MIB 128U

// The file that the harness makes once it has read the tier's counters at one of the check's
// lines, how long the check waits for it, and how often it looks. The check deletes it, so that
// the next line waits for a file of its own.
#define PP_MEMORY_HANDSHAKE_FILE "C:\\paneport-tests\\tier-checked"
#define PP_MEMORY_HANDSHAKE_MS 60000U
#define PP_MEMORY_POLL_MS 20U

// SYSTEM_BASIC_INFORMATION, which the headers keep opaque, with the fields that Windows documents
// for it. It is 64 bytes on x86-64 and 44 on i686, the sizes that the class takes.
struct basic_information {
    ULONG reserved;
    ULONG timer_resolution;
    ULONG page_size;
    ULONG physical_pages;
    ULONG lowest_physical_page;
    ULONG highest_physical_page;
    ULONG allocation_granularity;
    ULONG_PTR lowest_user_address;
    ULONG_PTR highest_user_address;
    ULONG_PTR active_processors;
    CCHAR processors;
};

#ifdef _WIN64
_Static_assert(sizeof(struct basic_information) == 64U, "the basic class takes 64 bytes");
#else
_Static_assert(sizeof(struct basic_information) == 44U, "the basic class takes 44 bytes");
#endif

// The syscall export, declared here so that no header of the native interface is needed.
DECLSPEC_IMPORT LONG NTAPI NtQuerySystemInformation(int information_class, void *information,
                                                    ULONG length, ULONG *returned);

// What the calls of the report gave.
struct memory_readings {
    MEMORYSTATUSEX status;
    MEMORYSTATUS legacy_status;
    ULONGLONG installed_kib;
    struct basic_information basic;
    ULONG available_pages;
    ULONG commit_limit;
    PERFORMANCE_INFORMATION performance;
};

// Reads a ULONG of the performance class's buffer at offset.
static ULONG performance_field(const unsigned char *buffer, size_t offset) {
    ULONG value = 0U;
    memcpy(&value, buffer + offset, sizeof value);
    return value;
}

// Makes each call and checks that it succeeded. Returns whether all did.
static bool read_memory(struct pp_test_run *run, struct memory_readings *readings) {
    const unsigned failures = run->failures;
    readings->status.dwLength = sizeof readings->status;
    pp_test_check(run, GlobalMemoryStatusEx(&readings->status) != 0,
                  "GlobalMemoryStatusEx succeeds");
    readings->legacy_status.dwLength = sizeof readings->legacy_status;
    GlobalMemoryStatus(&readings->legacy_status);
    pp_test_check(run, GetPhysicallyInstalledSystemMemory(&readings->installed_kib) != 0,
                  "GetPhysicallyInstalledSystemMemory succeeds");
    ULONG returned = 0U;
    const LONG basic_status = NtQuerySystemInformation(PP_MEMORY_BASIC_CLASS, &readings->basic,
                                                       sizeof readings->basic, &returned);
    pp_test_check(run, basic_status == 0, "NtQuerySystemInformation gives the basic class");
    pp_test_check(run, returned == sizeof readings->basic,
                  "NtQuerySystemInformation fills the basic class");
    // ULONGLONG elements, so that the buffer is aligned for the LARGE_INTEGER at its start.
    ULONGLONG performance[PP_MEMORY_PERFORMANCE_SIZE / sizeof(ULONGLONG)] = {0U};
    pp_test_check(run,
                  NtQuerySystemInformation(PP_MEMORY_PERFORMANCE_CLASS, performance,
                                           sizeof performance, &returned) == 0,
                  "NtQuerySystemInformation gives the performance class");
    readings->available_pages =
        performance_field((const unsigned char *)performance, PP_MEMORY_AVAILABLE_PAGES);
    readings->commit_limit =
        performance_field((const unsigned char *)performance, PP_MEMORY_COMMIT_LIMIT);
    readings->performance.cb = sizeof readings->performance;
    pp_test_check(run,
                  GetPerformanceInfo(&readings->performance, sizeof readings->performance) != 0,
                  "GetPerformanceInfo succeeds");
    return run->failures == failures;
}

// Prints what the calls gave.
static void print_memory(struct pp_test_run *run, const char *area,
                         const struct memory_readings *readings) {
    const MEMORYSTATUSEX *status = &readings->status;
    pp_test_line(run, "%s: GlobalMemoryStatusEx: physical %llu bytes, available %llu, load %lu%%",
                 area, (unsigned long long)status->ullTotalPhys,
                 (unsigned long long)status->ullAvailPhys, (unsigned long)status->dwMemoryLoad);
    pp_test_line(run, "%s: GlobalMemoryStatusEx: page file %llu bytes, available %llu", area,
                 (unsigned long long)status->ullTotalPageFile,
                 (unsigned long long)status->ullAvailPageFile);
    pp_test_line(run, "%s: GlobalMemoryStatus: physical %llu bytes, available %llu", area,
                 (unsigned long long)readings->legacy_status.dwTotalPhys,
                 (unsigned long long)readings->legacy_status.dwAvailPhys);
    pp_test_line(run, "%s: GetPhysicallyInstalledSystemMemory: %llu KiB", area,
                 (unsigned long long)readings->installed_kib);
    pp_test_line(run, "%s: SystemBasicInformation: %lu physical pages of %lu bytes", area,
                 (unsigned long)readings->basic.physical_pages,
                 (unsigned long)readings->basic.page_size);
    pp_test_line(run, "%s: SystemPerformanceInformation: %lu available pages, commit limit %lu",
                 area, (unsigned long)readings->available_pages,
                 (unsigned long)readings->commit_limit);
    pp_test_line(run, "%s: GetPerformanceInfo: %llu physical pages, %llu available, of %llu bytes",
                 area, (unsigned long long)readings->performance.PhysicalTotal,
                 (unsigned long long)readings->performance.PhysicalAvailable,
                 (unsigned long long)readings->performance.PageSize);
}

// Checks that the calls agree. Returns whether they do.
static bool memory_agrees(struct pp_test_run *run, const struct memory_readings *readings) {
    const ULONGLONG total = readings->status.ullTotalPhys;
    const ULONGLONG pages = readings->basic.physical_pages;
    const unsigned failures = run->failures;
    pp_test_check(run, readings->basic.page_size == PP_MEMORY_PAGE,
                  "the basic class's page size is 4096 bytes");
    pp_test_check(run, readings->performance.PageSize == PP_MEMORY_PAGE,
                  "GetPerformanceInfo's page size is 4096 bytes");
    pp_test_check(run, total > 0U, "GlobalMemoryStatusEx reports physical memory");
    pp_test_check(run, total == pages * PP_MEMORY_PAGE,
                  "GlobalMemoryStatusEx reports the basic class's physical pages");
    pp_test_check(run, readings->performance.PhysicalTotal == pages,
                  "GetPerformanceInfo reports the basic class's physical pages");
#ifdef _WIN64
    pp_test_check(run, readings->legacy_status.dwTotalPhys == total,
                  "GlobalMemoryStatus reports the total of GlobalMemoryStatusEx");
#else
    pp_test_check(run, readings->legacy_status.dwTotalPhys <= total,
                  "GlobalMemoryStatus reports no more than GlobalMemoryStatusEx");
#endif
    pp_test_check(run, readings->installed_kib * 1024U >= total,
                  "GetPhysicallyInstalledSystemMemory reports at least the total");
    pp_test_check(run, readings->status.ullAvailPhys <= total,
                  "GlobalMemoryStatusEx reports no more available memory than the total");
    pp_test_check(run, readings->available_pages <= pages,
                  "the performance class reports no more available pages than the total");
    pp_test_check(run, readings->performance.PhysicalAvailable <= pages,
                  "GetPerformanceInfo reports no more available pages than the total");
    pp_test_check(run, readings->status.dwMemoryLoad <= 100U, "the memory load is a percentage");
    return run->failures == failures;
}

bool pp_memory_report(struct pp_test_run *run, const char *area) {
    struct memory_readings readings;
    memset(&readings, 0, sizeof readings);
    const unsigned failures = run->failures;
    (void)read_memory(run, &readings);
    print_memory(run, area, &readings);
    (void)memory_agrees(run, &readings);
    const bool passed = run->failures == failures;
    pp_test_line(run, "%s: the calls agree on the physical memory: %s", area,
                 pp_test_verdict(passed));
    return passed;
}

// The value of word index of block block: the block's number above bit 40, so that every word of
// the 256 MiB differs from every other.
static uint64_t word_value(size_t block, size_t index) {
    return ((uint64_t)(block + 1U) << 40U) | (uint64_t)index;
}

// Whether a block holds only zeroes.
static bool block_is_zero(const uint64_t *words) {
    for (size_t index = 0U; index < PP_MEMORY_BLOCK_WORDS; index++) {
        if (words[index] != 0U) {
            return false;
        }
    }
    return true;
}

// How many words of a block do not hold their value.
static size_t block_mismatches(const uint64_t *words, size_t block) {
    size_t mismatches = 0U;
    for (size_t index = 0U; index < PP_MEMORY_BLOCK_WORDS; index++) {
        if (words[index] != word_value(block, index)) {
            mismatches++;
        }
    }
    return mismatches;
}

// Commits the 16 blocks into blocks: the reservation's first, block by block, then those that are
// reserved and committed at once. Returns the reservation, or NULL when it could not be made; a
// block that could not be committed stays NULL.
static uint8_t *commit_blocks(uint64_t *blocks[PP_MEMORY_BLOCKS]) {
    uint8_t *reservation =
        VirtualAlloc(NULL, PP_MEMORY_RESERVATION_BYTES, MEM_RESERVE, PAGE_READWRITE);
    for (size_t block = 0U; block < PP_MEMORY_BLOCKS; block++) {
        if (block < PP_MEMORY_RESERVED_BLOCKS) {
            blocks[block] = reservation == NULL
                                ? NULL
                                : VirtualAlloc(reservation + (block * PP_MEMORY_BLOCK_BYTES),
                                               PP_MEMORY_BLOCK_BYTES, MEM_COMMIT, PAGE_READWRITE);
        } else {
            blocks[block] =
                VirtualAlloc(NULL, PP_MEMORY_BLOCK_BYTES, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
        }
    }
    return reservation;
}

// Releases the reservation and the other blocks. Returns whether every release succeeded.
static bool release_blocks(uint8_t *reservation, uint64_t *blocks[PP_MEMORY_BLOCKS]) {
    bool released = true;
    if (reservation != NULL && VirtualFree(reservation, 0U, MEM_RELEASE) == 0) {
        released = false;
    }
    for (size_t block = PP_MEMORY_RESERVED_BLOCKS; block < PP_MEMORY_BLOCKS; block++) {
        if (blocks[block] != NULL && VirtualFree(blocks[block], 0U, MEM_RELEASE) == 0) {
            released = false;
        }
    }
    return released;
}

// With handshake, waits up to PP_MEMORY_HANDSHAKE_MS for the harness's file, which says that the
// harness has read the tier's counters at the line just printed, and deletes it.
static void wait_for_harness(struct pp_test_run *run, bool handshake) {
    if (!handshake) {
        return;
    }
    const ULONGLONG start = GetTickCount64();
    bool came = true;
    while (GetFileAttributesA(PP_MEMORY_HANDSHAKE_FILE) == INVALID_FILE_ATTRIBUTES) {
        if (GetTickCount64() - start >= PP_MEMORY_HANDSHAKE_MS) {
            came = false;
            break;
        }
        Sleep(PP_MEMORY_POLL_MS);
    }
    if (pp_test_check(run, came, "the harness reads the tier's counters within a minute")) {
        pp_test_check(run, DeleteFileA(PP_MEMORY_HANDSHAKE_FILE) != 0,
                      "the harness's file can be deleted");
    }
}

// Reads every word back. Returns whether all held their values.
static bool read_back(struct pp_test_run *run, const char *area,
                      uint64_t *const blocks[PP_MEMORY_BLOCKS]) {
    size_t mismatches = 0U;
    for (size_t block = 0U; block < PP_MEMORY_BLOCKS; block++) {
        mismatches += block_mismatches(blocks[block], block);
    }
    if (mismatches != 0U) {
        pp_test_line(run, "%s: %llu words did not read back", area, (unsigned long long)mismatches);
    }
    const bool passed = pp_test_check(run, mismatches == 0U, "every word reads back");
    pp_test_line(run, "%s: every word read back what was written: %s", area,
                 pp_test_verdict(passed));
    return passed;
}

// Makes the last block read-only and writable again, and writes one word in it. Returns whether
// the protections were reported and the words kept.
static bool protect_block(struct pp_test_run *run, const char *area,
                          uint64_t *const blocks[PP_MEMORY_BLOCKS]) {
    const size_t block = PP_MEMORY_BLOCKS - 1U;
    uint64_t *words = blocks[block];
    const unsigned failures = run->failures;
    DWORD old_protection = 0U;
    pp_test_check(run,
                  VirtualProtect(words, PP_MEMORY_BLOCK_BYTES, PAGE_READONLY, &old_protection) != 0,
                  "VirtualProtect makes a block read-only");
    pp_test_check(run, old_protection == PAGE_READWRITE,
                  "VirtualProtect reports that the block was writable");
    MEMORY_BASIC_INFORMATION information;
    memset(&information, 0, sizeof information);
    pp_test_check(run, VirtualQuery(words, &information, sizeof information) != 0U,
                  "VirtualQuery describes the read-only block");
    pp_test_check(run, information.Protect == PAGE_READONLY,
                  "VirtualQuery reports the block as read-only");
    pp_test_check(run, information.RegionSize == PP_MEMORY_BLOCK_BYTES,
                  "VirtualQuery reports the read-only block as one region");
    pp_test_check(run, block_mismatches(words, block) == 0U, "the read-only block keeps its words");
    pp_test_check(
        run, VirtualProtect(words, PP_MEMORY_BLOCK_BYTES, PAGE_READWRITE, &old_protection) != 0,
        "VirtualProtect makes the block writable again");
    pp_test_check(run, old_protection == PAGE_READONLY,
                  "VirtualProtect reports that the block was read-only");
    words[PP_MEMORY_BLOCK_WORDS / 2U] = word_value(block, 0U);
    pp_test_check(run, words[PP_MEMORY_BLOCK_WORDS / 2U] == word_value(block, 0U),
                  "the block takes a write again");
    words[PP_MEMORY_BLOCK_WORDS / 2U] = word_value(block, PP_MEMORY_BLOCK_WORDS / 2U);
    const bool passed = run->failures == failures;
    pp_test_line(run, "%s: a block made read-only and then writable kept its words: %s", area,
                 pp_test_verdict(passed));
    return passed;
}

// Decommits the reservation's blocks and prints "<area>: decommitted 128 MiB of the reservation",
// at which the harness reads the tier's counters, then commits the reservation's first block
// again, which must read as zeroes. Returns whether every call succeeded and the block was zeroes.
static bool decommit_blocks(struct pp_test_run *run, const char *area,
                            uint64_t *const blocks[PP_MEMORY_BLOCKS], bool handshake) {
    const unsigned failures = run->failures;
    bool decommitted = true;
    for (size_t block = 0U; block < PP_MEMORY_RESERVED_BLOCKS; block++) {
        if (VirtualFree(blocks[block], PP_MEMORY_BLOCK_BYTES, MEM_DECOMMIT) == 0) {
            decommitted = false;
        }
    }
    pp_test_check(run, decommitted, "VirtualFree decommits the reservation's blocks");
    pp_test_line(run, "%s: decommitted %u MiB of the reservation", area, PP_MEMORY_RESERVED_MIB);
    wait_for_harness(run, handshake);
    MEMORY_BASIC_INFORMATION information;
    memset(&information, 0, sizeof information);
    pp_test_check(run, VirtualQuery(blocks[0], &information, sizeof information) != 0U,
                  "VirtualQuery describes the reservation");
    pp_test_check(run, information.State == MEM_RESERVE,
                  "VirtualQuery reports the reservation as reserved");
    pp_test_check(run, information.RegionSize == PP_MEMORY_RESERVATION_BYTES,
                  "VirtualQuery reports the reservation as one region");
    uint64_t *again = VirtualAlloc(blocks[0], PP_MEMORY_BLOCK_BYTES, MEM_COMMIT, PAGE_READWRITE);
    pp_test_check(run, again == blocks[0], "VirtualAlloc commits a block again");
    if (again == blocks[0]) {
        pp_test_check(run, block_is_zero(again), "the block committed again is zeroes");
        again[0] = word_value(0U, 0U);
        pp_test_check(run, again[0] == word_value(0U, 0U),
                      "the block committed again takes a write");
    }
    const bool passed = run->failures == failures;
    pp_test_line(run, "%s: a block decommitted and committed again reads as zeroes: %s", area,
                 pp_test_verdict(passed));
    return passed;
}

// Checks that every block was committed and starts as zeroes, and fills it. Returns whether all
// were.
static bool fill_blocks(struct pp_test_run *run, uint64_t *const blocks[PP_MEMORY_BLOCKS]) {
    const unsigned failures = run->failures;
    bool committed = true;
    bool zero = true;
    for (size_t block = 0U; block < PP_MEMORY_BLOCKS; block++) {
        uint64_t *words = blocks[block];
        if (words == NULL) {
            committed = false;
            continue;
        }
        if (!block_is_zero(words)) {
            zero = false;
        }
        for (size_t index = 0U; index < PP_MEMORY_BLOCK_WORDS; index++) {
            words[index] = word_value(block, index);
        }
    }
    pp_test_check(run, committed, "VirtualAlloc commits every block");
    pp_test_check(run, zero, "every block starts as zeroes");
    return run->failures == failures;
}

bool pp_memory_tier_blocks(struct pp_test_run *run, const char *area, bool handshake) {
    uint64_t *blocks[PP_MEMORY_BLOCKS] = {NULL};
    const unsigned failures = run->failures;
    uint8_t *reservation = commit_blocks(blocks);
    const bool reserved = pp_test_check(run, reservation != NULL, "VirtualAlloc reserves 128 MiB");
    if (!fill_blocks(run, blocks) || !reserved) {
        (void)release_blocks(reservation, blocks);
        return false;
    }
    pp_test_line(run, "%s: committed %u MiB in %u blocks of %u MiB, %u of them in one reservation",
                 area, PP_MEMORY_TOTAL_MIB, PP_MEMORY_BLOCKS, PP_MEMORY_BLOCK_MIB,
                 PP_MEMORY_RESERVED_BLOCKS);
    wait_for_harness(run, handshake);
    (void)read_back(run, area, blocks);
    (void)protect_block(run, area, blocks);
    (void)decommit_blocks(run, area, blocks, handshake);
    pp_test_check(run, release_blocks(reservation, blocks), "VirtualFree releases every block");
    pp_test_line(run, "%s: freed %u MiB", area, PP_MEMORY_TOTAL_MIB);
    wait_for_harness(run, handshake);
    return run->failures == failures;
}
