// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The file-backed tier of guest memory (stage S6.3.3, docs/design/memory.md section 9): large
// writable commits live in a shared mapping of an unlinked file. iOS is reported to write the
// dirty pages of such a mapping back to the file instead of charging them to the app, which is
// not yet verified on device. Nothing in the app opens the tier: it stays off until a device
// check confirms that.
//
// The caller owns the address space. It reserves a range, and the tier puts pages of its file
// over parts of it and later takes them back. The process has one tier, behind one mutex. Every
// function may run on any thread, never in a signal handler.

#ifndef PANEPORT_HOST_TIER_H
#define PANEPORT_HOST_TIER_H

#include <stdint.h>

#include "paneport/common.h"

// The smallest commit that the tier takes: smaller ones stay anonymous memory.
#define PP_TIER_MIN_COMMIT_BYTES (UINT64_C(1) << 20U)

// How many commits can be live in the tier at once. Each holds one guest reservation of the
// signal dispatcher, whose table has room for these beside the others (signals.h).
#define PP_TIER_MAX_COMMITS 512U

// The free space that the tier leaves on the volume, beyond what its commits can still write.
#define PP_TIER_FREE_SPACE_RESERVE_BYTES (UINT64_C(1) << 30U)

typedef struct pp_tier_stats_t {
    uint64_t mapped_bytes;      // The bytes that the tier backs now.
    uint64_t peak_mapped_bytes; // The most it backed since it was opened.
    uint64_t allocated_bytes;   // What its file takes on the volume now.
    uint32_t commits;           // The commits of which some part is still mapped.
    uint32_t mappings;          // The runs of pages they are in: more once parts were given back.
    uint32_t refused;           // The commits refused for lack of room.
    uint32_t punch_failures;    // The runs whose blocks the system did not free.
} pp_tier_stats_t;

// Opens the tier: creates its backing file in directory and unlinks it at once, so that nothing
// remains after the process ends (C-0004 section 4). A commit is refused unless the volume
// keeps free_space_reserve_bytes free. Returns PP_OK; PP_E_INVALID_ARGUMENT for a NULL or too
// long directory; PP_E_ALREADY_INITIALIZED; PP_E_IO when the file cannot be created or
// unlinked.
pp_status_t pp_tier_open(const char *directory, uint64_t free_space_reserve_bytes);

// Gives every mapped page back, as pp_tier_unmap does, and closes the file. The caller makes
// sure that no thread still uses the tier's pages. Without an open tier it does nothing.
void pp_tier_close(void);

// Puts fresh, zeroed, readable and writable pages of the file at [address, address + size),
// which the caller has reserved, and registers the range as a guest reservation. address and
// size are multiples of the page size, size is at least PP_TIER_MIN_COMMIT_BYTES, and the range
// holds no page of the tier. Returns PP_OK; PP_E_NOT_INITIALIZED; PP_E_INVALID_ARGUMENT;
// PP_E_OUT_OF_MEMORY when the tier holds as many commits as it can, the volume has no room, or a
// table is full; PP_E_IO when the file cannot grow; PP_E_SYSTEM when the system refuses the
// mapping. After any error the caller commits the range as anonymous memory instead; after
// PP_E_SYSTEM the range is inaccessible anonymous memory if the system allowed that much.
pp_status_t pp_tier_map(uint64_t address, uint64_t size);

// Gives back the tier's pages inside [address, address + size): each becomes inaccessible
// anonymous memory, still reserved, and its blocks in the file are freed. Pages of the range
// that are not the tier's are left as they are, so a caller may pass a whole range that mixes
// both. Returns PP_OK; PP_E_NOT_INITIALIZED; PP_E_INVALID_ARGUMENT; PP_E_OUT_OF_MEMORY when
// the table cannot grow, with nothing changed; PP_E_SYSTEM when the system refuses a mapping,
// with the pages before it given back.
pp_status_t pp_tier_unmap(uint64_t address, uint64_t size);

// Reads the counters. All are 0 while the tier is closed. stats must not be NULL.
void pp_tier_read_stats(pp_tier_stats_t *stats);

#endif // PANEPORT_HOST_TIER_H
