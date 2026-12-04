// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The tier's canary (stage M6.3, docs/design/memory.md section 9): the device check that decides
// whether the tier may be turned on. It writes a known pattern through the tier, reads it back,
// gives every page back and records the app's footprint on the way. Test builds only.

#ifndef PANEPORT_HOST_TIER_CANARY_H
#define PANEPORT_HOST_TIER_CANARY_H

#include <stdint.h>

#include "paneport/common.h"
#include "paneport/testing.h"

// The largest commit that the canary makes: a larger run is several commits, as a game's would be.
#define PP_TIER_CANARY_COMMIT_BYTES (UINT64_C(64) << 20U)

// The most that the canary writes in one run.
#define PP_TIER_CANARY_MAX_BYTES (UINT64_C(4) << 30U)

// The block in which the canary counts what did not read back: the iPhone's page.
#define PP_TIER_CANARY_PAGE_BYTES (UINT64_C(16) << 10U)

// Opens the tier in directory, reserves bytes of addresses, commits them through the tier in
// commits of PP_TIER_CANARY_COMMIT_BYTES at most, writes a word that differs at every offset,
// reads it all back, gives every page back, closes the tier and frees the addresses. result
// receives the footprint before the first commit, with every byte written, and after the pages
// were given back, as phys_footprint reports it. bytes is a multiple of 1 MiB from 1 MiB to
// PP_TIER_CANARY_MAX_BYTES. Returns PP_OK, with result filled even when pages did not read back;
// PP_E_INVALID_ARGUMENT; PP_E_BUSY when the tier is open already; PP_E_OUT_OF_MEMORY when the
// addresses cannot be reserved or the tier refuses a commit; or the tier's error. Any thread.
pp_status_t pp_tier_canary(const char *directory, uint64_t bytes,
                           pp_test_memory_tier_canary_t *result);

#endif // PANEPORT_HOST_TIER_CANARY_H
