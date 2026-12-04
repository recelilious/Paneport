// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "tier/tier_canary.h"

#include <stddef.h>
#include <stdint.h>
#include <sys/mman.h>

#include "error.h"
#include "platform.h"
#include "tier/tier.h"

// An odd multiplier, so that the words of one run all differ.
#define PP_TIER_CANARY_MULTIPLIER UINT64_C(0x9E3779B97F4A7C15)

// The word that the canary writes at index: a page that reads back another page's words, or
// zeros, is told apart.
static uint64_t pattern(uint64_t index) { return (index + 1U) * PP_TIER_CANARY_MULTIPLIER; }

static uint64_t footprint_now(void) {
    uint64_t bytes = 0U;
    return pp_platform_footprint(&bytes) ? bytes : 0U;
}

// Commits the range through the tier and writes every word of it.
static pp_status_t fill(uint64_t *words, uint64_t bytes, pp_test_memory_tier_canary_t *result) {
    const uint64_t base = (uint64_t)(uintptr_t)words;
    for (uint64_t offset = 0U; offset < bytes; offset += PP_TIER_CANARY_COMMIT_BYTES) {
        const uint64_t rest = bytes - offset;
        const uint64_t size =
            rest < PP_TIER_CANARY_COMMIT_BYTES ? rest : PP_TIER_CANARY_COMMIT_BYTES;
        const pp_status_t status = pp_tier_map(base + offset, size);
        if (status != PP_OK) {
            return status;
        }
        result->commits++;
    }
    const uint64_t count = bytes / sizeof(uint64_t);
    for (uint64_t index = 0U; index < count; index++) {
        words[index] = pattern(index);
    }
    result->bytes = bytes;
    return PP_OK;
}

// Counts the pages of PP_TIER_CANARY_PAGE_BYTES in which a word does not read back.
static uint64_t count_mismatches(const volatile uint64_t *words, uint64_t bytes) {
    const uint64_t page_words = PP_TIER_CANARY_PAGE_BYTES / sizeof(uint64_t);
    const uint64_t count = bytes / sizeof(uint64_t);
    uint64_t pages = 0U;
    for (uint64_t first = 0U; first < count; first += page_words) {
        for (uint64_t index = first; index < first + page_words && index < count; index++) {
            if (words[index] != pattern(index)) {
                pages++;
                break;
            }
        }
    }
    return pages;
}

pp_status_t pp_tier_canary(const char *directory, uint64_t bytes,
                           pp_test_memory_tier_canary_t *result) {
    if (directory == NULL || result == NULL ||
        result->struct_size < sizeof(pp_test_memory_tier_canary_t) ||
        bytes < PP_TIER_MIN_COMMIT_BYTES || bytes > PP_TIER_CANARY_MAX_BYTES ||
        bytes % PP_TIER_MIN_COMMIT_BYTES != 0U) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "The tier's canary needs a folder, its result and a multiple of 1 MiB "
                            "from 1 MiB to 4 GiB.");
    }
    pp_status_t status = pp_tier_open(directory, PP_TIER_FREE_SPACE_RESERVE_BYTES);
    if (status == PP_E_ALREADY_INITIALIZED) {
        return pp_error_set(PP_E_BUSY, "The memory tier is open: the canary needs it to itself.");
    }
    if (status != PP_OK) {
        return status;
    }
    void *range = mmap(NULL, (size_t)bytes, PROT_NONE, MAP_PRIVATE | MAP_ANON, -1, 0);
    if (range == MAP_FAILED) {
        pp_tier_close();
        return pp_error_set(PP_E_OUT_OF_MEMORY, "The canary cannot reserve %llu bytes.",
                            (unsigned long long)bytes);
    }
    uint64_t *words = range;

    *result = (pp_test_memory_tier_canary_t){
        .struct_size = (uint32_t)sizeof(pp_test_memory_tier_canary_t),
        .footprint_before_bytes = footprint_now(),
    };
    status = fill(words, bytes, result);
    if (status == PP_OK) {
        result->footprint_filled_bytes = footprint_now();
        pp_tier_stats_t filled;
        pp_tier_read_stats(&filled);
        result->allocated_bytes = filled.allocated_bytes;
        result->mismatched_pages = count_mismatches(words, bytes);
    }
    const pp_status_t given_back = pp_tier_unmap((uint64_t)(uintptr_t)range, bytes);
    result->footprint_after_bytes = footprint_now();
    pp_tier_stats_t after;
    pp_tier_read_stats(&after);
    result->mapped_after_bytes = after.mapped_bytes;
    // The tier takes back what is still its own before the addresses go.
    pp_tier_close();
    (void)munmap(range, (size_t)bytes);
    if (status != PP_OK) {
        return status;
    }
    return given_back;
}
