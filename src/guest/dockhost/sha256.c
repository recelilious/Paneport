// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "sha256.h"

#include <string.h>

// FIPS 180-4 section 4.2.2: the first 32 bits of the fractional parts of the cube roots of the
// first 64 primes.
static const uint32_t round_constants[64] = {
    0x428a2f98U, 0x71374491U, 0xb5c0fbcfU, 0xe9b5dba5U, 0x3956c25bU, 0x59f111f1U, 0x923f82a4U,
    0xab1c5ed5U, 0xd807aa98U, 0x12835b01U, 0x243185beU, 0x550c7dc3U, 0x72be5d74U, 0x80deb1feU,
    0x9bdc06a7U, 0xc19bf174U, 0xe49b69c1U, 0xefbe4786U, 0x0fc19dc6U, 0x240ca1ccU, 0x2de92c6fU,
    0x4a7484aaU, 0x5cb0a9dcU, 0x76f988daU, 0x983e5152U, 0xa831c66dU, 0xb00327c8U, 0xbf597fc7U,
    0xc6e00bf3U, 0xd5a79147U, 0x06ca6351U, 0x14292967U, 0x27b70a85U, 0x2e1b2138U, 0x4d2c6dfcU,
    0x53380d13U, 0x650a7354U, 0x766a0abbU, 0x81c2c92eU, 0x92722c85U, 0xa2bfe8a1U, 0xa81a664bU,
    0xc24b8b70U, 0xc76c51a3U, 0xd192e819U, 0xd6990624U, 0xf40e3585U, 0x106aa070U, 0x19a4c116U,
    0x1e376c08U, 0x2748774cU, 0x34b0bcb5U, 0x391c0cb3U, 0x4ed8aa4aU, 0x5b9cca4fU, 0x682e6ff3U,
    0x748f82eeU, 0x78a5636fU, 0x84c87814U, 0x8cc70208U, 0x90befffaU, 0xa4506cebU, 0xbef9a3f7U,
    0xc67178f2U,
};

static uint32_t rotate_right(uint32_t value, unsigned count) {
    return (value >> count) | (value << (32U - count));
}

static uint32_t read_big_endian(const uint8_t *bytes) {
    return ((uint32_t)bytes[0] << 24U) | ((uint32_t)bytes[1] << 16U) | ((uint32_t)bytes[2] << 8U) |
           (uint32_t)bytes[3];
}

static void write_big_endian(uint8_t *bytes, uint32_t value) {
    for (size_t index = 0; index < 4U; index++) {
        bytes[index] = (uint8_t)(value >> (24U - (8U * index)));
    }
}

// The hash computation of FIPS 180-4 section 6.2.2 for one block. a to h of the standard are
// work[0] to work[7].
static void add_block(uint32_t state[8], const uint8_t block[DOCK_SHA256_BLOCK]) {
    uint32_t schedule[64];
    for (size_t index = 0; index < 16U; index++) {
        schedule[index] = read_big_endian(block + (4U * index));
    }
    for (size_t index = 16U; index < 64U; index++) {
        const uint32_t early = schedule[index - 15U];
        const uint32_t late = schedule[index - 2U];
        const uint32_t sigma0 = rotate_right(early, 7U) ^ rotate_right(early, 18U) ^ (early >> 3U);
        const uint32_t sigma1 = rotate_right(late, 17U) ^ rotate_right(late, 19U) ^ (late >> 10U);
        schedule[index] = schedule[index - 16U] + sigma0 + schedule[index - 7U] + sigma1;
    }

    uint32_t work[8];
    memcpy(work, state, sizeof work);
    for (size_t index = 0; index < 64U; index++) {
        const uint32_t sum1 =
            rotate_right(work[4], 6U) ^ rotate_right(work[4], 11U) ^ rotate_right(work[4], 25U);
        const uint32_t choice = (work[4] & work[5]) ^ (~work[4] & work[6]);
        const uint32_t first = work[7] + sum1 + choice + round_constants[index] + schedule[index];
        const uint32_t sum0 =
            rotate_right(work[0], 2U) ^ rotate_right(work[0], 13U) ^ rotate_right(work[0], 22U);
        const uint32_t majority = (work[0] & work[1]) ^ (work[0] & work[2]) ^ (work[1] & work[2]);
        memmove(work + 1, work, 7U * sizeof work[0]);
        work[4] += first;
        work[0] = first + sum0 + majority;
    }
    for (size_t index = 0; index < 8U; index++) {
        state[index] += work[index];
    }
}

void dock_sha256_start(struct dock_sha256 *hash) {
    // FIPS 180-4 section 5.3.3.
    static const uint32_t initial[8] = {
        0x6a09e667U, 0xbb67ae85U, 0x3c6ef372U, 0xa54ff53aU,
        0x510e527fU, 0x9b05688cU, 0x1f83d9abU, 0x5be0cd19U,
    };
    memset(hash, 0, sizeof *hash);
    memcpy(hash->state, initial, sizeof initial);
}

void dock_sha256_add(struct dock_sha256 *hash, const uint8_t *bytes, size_t length) {
    hash->length += length;
    while (length > 0U) {
        size_t part = DOCK_SHA256_BLOCK - hash->filled;
        if (part > length) {
            part = length;
        }
        memcpy(hash->block + hash->filled, bytes, part);
        hash->filled += part;
        bytes += part;
        length -= part;
        if (hash->filled == DOCK_SHA256_BLOCK) {
            add_block(hash->state, hash->block);
            hash->filled = 0U;
        }
    }
}

void dock_sha256_finish(struct dock_sha256 *hash, uint8_t digest[DOCK_SHA256_SIZE]) {
    // FIPS 180-4 section 5.1.1: a one bit, zeros up to 56 bytes of a block, and the length in bits.
    static const uint8_t padding[DOCK_SHA256_BLOCK] = {0x80U};
    const uint64_t bits = hash->length * 8U;
    uint8_t length[8];
    write_big_endian(length, (uint32_t)(bits >> 32U));
    write_big_endian(length + 4, (uint32_t)bits);
    size_t end = 56U;
    if (hash->filled >= 56U) {
        end += DOCK_SHA256_BLOCK;
    }
    dock_sha256_add(hash, padding, end - hash->filled);
    dock_sha256_add(hash, length, sizeof length);
    for (size_t index = 0; index < 8U; index++) {
        write_big_endian(digest + (4U * index), hash->state[index]);
    }
}
