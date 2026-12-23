// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// SHA-256 (FIPS 180-4), written from the standard. The Dock host has its own, and not that of
// bcrypt.dll, so that no further library runs in the process between the take of the token and
// the check of the client's library.

#ifndef DOCK_SHA256_H
#define DOCK_SHA256_H

#include <stddef.h>
#include <stdint.h>

#define DOCK_SHA256_SIZE 32U
#define DOCK_SHA256_BLOCK 64U

struct dock_sha256 {
    uint32_t state[8];
    // The bytes that do not fill a block yet.
    uint8_t block[DOCK_SHA256_BLOCK];
    size_t filled;
    // How many bytes were added in all.
    uint64_t length;
};

void dock_sha256_start(struct dock_sha256 *hash);

void dock_sha256_add(struct dock_sha256 *hash, const uint8_t *bytes, size_t length);

// Writes the digest. The hash cannot be used again before dock_sha256_start.
void dock_sha256_finish(struct dock_sha256 *hash, uint8_t digest[DOCK_SHA256_SIZE]);

#endif
