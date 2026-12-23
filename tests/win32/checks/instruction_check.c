// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "instruction_check.h"

#include <stddef.h>
#include <stdint.h>
#include <string.h>

#include <immintrin.h>

#define PP_CRC32C_CHECK_VALUE 0xe3069283U // the CRC-32C of "123456789"
#define PP_AES_ROUNDS 10U
#define PP_INSTRUCTION_ROUNDS 1000U

// The lanes of a vector, lane 0 the lowest.
struct lanes {
    uint32_t word[4];
};

static struct lanes lanes_of(__m128i value) {
    struct lanes lanes;
    _mm_storeu_si128((__m128i *)(void *)lanes.word, value);
    return lanes;
}

static __m128i vector_of(const struct lanes *lanes) {
    return _mm_loadu_si128((const __m128i *)(const void *)lanes->word);
}

static bool same_bytes(__m128i value, const unsigned char *expected) {
    unsigned char bytes[16];
    _mm_storeu_si128((__m128i *)(void *)bytes, value);
    return memcmp(bytes, expected, sizeof bytes) == 0;
}

static bool same_lanes(__m128i value, const struct lanes *expected) {
    struct lanes lanes = lanes_of(value);
    return memcmp(&lanes, expected, sizeof lanes) == 0;
}

// The next number of a fixed sequence (a linear congruential generator, its high half).
static uint32_t next_number(uint64_t *state) {
    *state = (*state * UINT64_C(6364136223846793005)) + UINT64_C(1442695040888963407);
    return (uint32_t)(*state >> 32U);
}

static struct lanes next_lanes(uint64_t *state) {
    struct lanes lanes;
    for (size_t lane = 0; lane < 4U; lane++) {
        lanes.word[lane] = next_number(state);
    }
    return lanes;
}

static uint32_t rotate_left(uint32_t value, unsigned count) {
    return (value << count) | (value >> (32U - count));
}

static uint32_t rotate_right(uint32_t value, unsigned count) {
    return (value >> count) | (value << (32U - count));
}

__attribute__((target("sse4.2"))) bool pp_instruction_crc32_works(void) {
    static const unsigned char k_text[9] = {'1', '2', '3', '4', '5', '6', '7', '8', '9'};
    uint32_t bytes = UINT32_MAX;
    for (size_t index = 0; index < sizeof k_text; index++) {
        bytes = _mm_crc32_u8(bytes, k_text[index]);
    }
    uint16_t half = 0;
    uint32_t steps = UINT32_MAX;
    for (size_t index = 0; index < 4U; index++) {
        memcpy(&half, k_text + (index * sizeof half), sizeof half);
        steps = _mm_crc32_u16(steps, half);
    }
    steps = _mm_crc32_u8(steps, k_text[8]);
    uint32_t word = 0;
    uint32_t words = UINT32_MAX;
    for (size_t index = 0; index < 2U; index++) {
        memcpy(&word, k_text + (index * sizeof word), sizeof word);
        words = _mm_crc32_u32(words, word);
    }
    words = _mm_crc32_u8(words, k_text[8]);
    bool works = (~bytes == PP_CRC32C_CHECK_VALUE && ~steps == PP_CRC32C_CHECK_VALUE &&
                  ~words == PP_CRC32C_CHECK_VALUE) != 0;
#ifdef __x86_64__
    uint64_t wide = 0;
    memcpy(&wide, k_text, sizeof wide);
    uint32_t wides = (uint32_t)_mm_crc32_u64(UINT32_MAX, wide);
    wides = _mm_crc32_u8(wides, k_text[8]);
    if (~wides != PP_CRC32C_CHECK_VALUE) {
        works = false;
    }
#endif
    return works;
}

// Fills the 11 round keys as section 5.2 of FIPS 197 describes. The instruction is asked for the
// substituted and rotated word alone, and the round constant is added here, so that a loop works.
__attribute__((target("aes"))) static void expand_key(__m128i key, __m128i *keys) {
    uint32_t constant = 1;
    keys[0] = key;
    for (size_t round = 1; round <= PP_AES_ROUNDS; round++) {
        struct lanes assisted = lanes_of(_mm_aeskeygenassist_si128(keys[round - 1U], 0));
        struct lanes words = lanes_of(keys[round - 1U]);
        uint32_t carried = assisted.word[3] ^ constant;
        for (size_t lane = 0; lane < 4U; lane++) {
            words.word[lane] ^= carried;
            carried = words.word[lane];
        }
        keys[round] = vector_of(&words);
        constant <<= 1U;
        if (constant > 0xffU) {
            constant ^= 0x11bU;
        }
    }
}

__attribute__((target("aes"))) bool pp_instruction_aes_works(void) {
    static const unsigned char k_cipher[16] = {
        0x69, 0xc4, 0xe0, 0xd8, 0x6a, 0x7b, 0x04, 0x30,
        0xd8, 0xcd, 0xb7, 0x80, 0x70, 0xb4, 0xc5, 0x5a,
    };
    unsigned char key[16];
    unsigned char plain[16];
    for (size_t index = 0; index < sizeof key; index++) {
        key[index] = (unsigned char)index;
        plain[index] = (unsigned char)(index * 0x11U);
    }
    __m128i keys[PP_AES_ROUNDS + 1U];
    expand_key(_mm_loadu_si128((const __m128i *)(const void *)key), keys);

    __m128i state = _mm_loadu_si128((const __m128i *)(const void *)plain);
    state = _mm_xor_si128(state, keys[0]);
    for (size_t round = 1; round < PP_AES_ROUNDS; round++) {
        state = _mm_aesenc_si128(state, keys[round]);
    }
    state = _mm_aesenclast_si128(state, keys[PP_AES_ROUNDS]);
    bool encrypts = same_bytes(state, k_cipher);

    // The equivalent inverse cipher (section 5.3.5): the middle round keys go through AESIMC.
    state = _mm_xor_si128(state, keys[PP_AES_ROUNDS]);
    for (size_t round = PP_AES_ROUNDS - 1U; round > 0U; round--) {
        state = _mm_aesdec_si128(state, _mm_aesimc_si128(keys[round]));
    }
    state = _mm_aesdeclast_si128(state, keys[0]);
    return (encrypts && same_bytes(state, plain)) != 0;
}

// The product of two polynomials over GF(2), as four words.
static struct lanes multiply_carryless(uint64_t left, uint64_t right) {
    uint64_t low = 0;
    uint64_t high = 0;
    for (unsigned bit = 0; bit < 64U; bit++) {
        if (((right >> bit) & 1U) == 0U) {
            continue;
        }
        low ^= left << bit;
        if (bit > 0U) {
            high ^= left >> (64U - bit);
        }
    }
    struct lanes product = {
        {(uint32_t)low, (uint32_t)(low >> 32U), (uint32_t)high, (uint32_t)(high >> 32U)},
    };
    return product;
}

static uint64_t half_of(const struct lanes *lanes, size_t half) {
    return lanes->word[half * 2U] | ((uint64_t)lanes->word[(half * 2U) + 1U] << 32U);
}

__attribute__((target("pclmul"))) bool pp_instruction_pclmulqdq_works(void) {
    uint64_t state = 1;
    bool works = true;
    for (unsigned round = 0; round < PP_INSTRUCTION_ROUNDS; round++) {
        struct lanes a = next_lanes(&state);
        struct lanes b = next_lanes(&state);
        __m128i left = vector_of(&a);
        __m128i right = vector_of(&b);
        struct lanes expected[4] = {
            multiply_carryless(half_of(&a, 0), half_of(&b, 0)),
            multiply_carryless(half_of(&a, 1), half_of(&b, 0)),
            multiply_carryless(half_of(&a, 0), half_of(&b, 1)),
            multiply_carryless(half_of(&a, 1), half_of(&b, 1)),
        };
        if ((same_lanes(_mm_clmulepi64_si128(left, right, 0x00), &expected[0]) &&
             same_lanes(_mm_clmulepi64_si128(left, right, 0x01), &expected[1]) &&
             same_lanes(_mm_clmulepi64_si128(left, right, 0x10), &expected[2]) &&
             same_lanes(_mm_clmulepi64_si128(left, right, 0x11), &expected[3])) == 0) {
            works = false;
        }
    }
    return works;
}

static uint32_t choose(uint32_t x, uint32_t y, uint32_t z) { return (x & y) ^ (~x & z); }

static uint32_t parity(uint32_t x, uint32_t y, uint32_t z) { return x ^ y ^ z; }

static uint32_t majority(uint32_t x, uint32_t y, uint32_t z) { return (x & y) ^ (x & z) ^ (y & z); }

// Four rounds of SHA-1 (FIPS 180-4, section 6.1.2) from the state of the instruction: a holds A
// to D from the highest lane down, and b the first word of the schedule with E added already, then
// the next three.
static struct lanes sha1_rounds(const struct lanes *a, const struct lanes *b,
                                uint32_t (*function)(uint32_t, uint32_t, uint32_t),
                                uint32_t constant) {
    uint32_t v[5] = {a->word[3], a->word[2], a->word[1], a->word[0], 0U};
    for (size_t round = 0; round < 4U; round++) {
        uint32_t next = rotate_left(v[0], 5U) + function(v[1], v[2], v[3]) + v[4] + constant +
                        b->word[3U - round];
        v[4] = v[3];
        v[3] = v[2];
        v[2] = rotate_left(v[1], 30U);
        v[1] = v[0];
        v[0] = next;
    }
    struct lanes result = {
        {v[3], v[2], v[1], v[0]},
    };
    return result;
}

__attribute__((target("sha"))) static bool sha1_works(const struct lanes *a,
                                                      const struct lanes *b) {
    __m128i left = vector_of(a);
    __m128i right = vector_of(b);
    struct lanes choose_rounds = sha1_rounds(a, b, choose, 0x5a827999U);
    struct lanes parity_rounds = sha1_rounds(a, b, parity, 0x6ed9eba1U);
    struct lanes majority_rounds = sha1_rounds(a, b, majority, 0x8f1bbcdcU);
    struct lanes last_rounds = sha1_rounds(a, b, parity, 0xca62c1d6U);

    // E of the next four rounds, added to the first word of their schedule.
    struct lanes next_e = *b;
    next_e.word[3] += rotate_left(a->word[3], 30U);

    // The schedule W[t] = ROTL1(W[t-3] ^ W[t-8] ^ W[t-14] ^ W[t-16]), of which SHA1MSG1 computes
    // the last two terms and SHA1MSG2 the first and the rotation. The word with the lowest t is
    // the highest lane.
    struct lanes first = {
        {
            a->word[0] ^ b->word[2],
            a->word[1] ^ b->word[3],
            a->word[2] ^ a->word[0],
            a->word[3] ^ a->word[1],
        },
    };
    struct lanes second;
    second.word[3] = rotate_left(a->word[3] ^ b->word[2], 1U);
    second.word[2] = rotate_left(a->word[2] ^ b->word[1], 1U);
    second.word[1] = rotate_left(a->word[1] ^ b->word[0], 1U);
    second.word[0] = rotate_left(a->word[0] ^ second.word[3], 1U);

    return (same_lanes(_mm_sha1rnds4_epu32(left, right, 0), &choose_rounds) &&
            same_lanes(_mm_sha1rnds4_epu32(left, right, 1), &parity_rounds) &&
            same_lanes(_mm_sha1rnds4_epu32(left, right, 2), &majority_rounds) &&
            same_lanes(_mm_sha1rnds4_epu32(left, right, 3), &last_rounds) &&
            same_lanes(_mm_sha1nexte_epu32(left, right), &next_e) &&
            same_lanes(_mm_sha1msg1_epu32(left, right), &first) &&
            same_lanes(_mm_sha1msg2_epu32(left, right), &second)) != 0;
}

static uint32_t small_sigma0(uint32_t x) {
    return rotate_right(x, 7U) ^ rotate_right(x, 18U) ^ (x >> 3U);
}

static uint32_t small_sigma1(uint32_t x) {
    return rotate_right(x, 17U) ^ rotate_right(x, 19U) ^ (x >> 10U);
}

// Two rounds of SHA-256 (FIPS 180-4, section 6.2.2): c holds C, D, G and H from the highest lane
// down, a holds A, B, E and F, and the two lowest lanes of k the sums of schedule and constant.
static struct lanes sha256_rounds(const struct lanes *c, const struct lanes *a,
                                  const struct lanes *k) {
    uint32_t v[8] = {
        a->word[3], a->word[2], c->word[3], c->word[2],
        a->word[1], a->word[0], c->word[1], c->word[0],
    };
    for (size_t round = 0; round < 2U; round++) {
        uint32_t sum1 = rotate_right(v[4], 6U) ^ rotate_right(v[4], 11U) ^ rotate_right(v[4], 25U);
        uint32_t sum0 = rotate_right(v[0], 2U) ^ rotate_right(v[0], 13U) ^ rotate_right(v[0], 22U);
        uint32_t t1 = v[7] + sum1 + choose(v[4], v[5], v[6]) + k->word[round];
        uint32_t t2 = sum0 + majority(v[0], v[1], v[2]);
        v[7] = v[6];
        v[6] = v[5];
        v[5] = v[4];
        v[4] = v[3] + t1;
        v[3] = v[2];
        v[2] = v[1];
        v[1] = v[0];
        v[0] = t1 + t2;
    }
    struct lanes result = {
        {v[5], v[4], v[1], v[0]},
    };
    return result;
}

__attribute__((target("sha"))) static bool
sha256_works(const struct lanes *a, const struct lanes *b, const struct lanes *k) {
    struct lanes rounds = sha256_rounds(a, b, k);

    // The schedule W[t] = s1(W[t-2]) + W[t-7] + s0(W[t-15]) + W[t-16], of which SHA256MSG1
    // computes the last two terms and SHA256MSG2 adds the first. The word with the lowest t is
    // the lowest lane.
    struct lanes first = {
        {
            a->word[0] + small_sigma0(a->word[1]),
            a->word[1] + small_sigma0(a->word[2]),
            a->word[2] + small_sigma0(a->word[3]),
            a->word[3] + small_sigma0(b->word[0]),
        },
    };
    struct lanes second;
    second.word[0] = a->word[0] + small_sigma1(b->word[2]);
    second.word[1] = a->word[1] + small_sigma1(b->word[3]);
    second.word[2] = a->word[2] + small_sigma1(second.word[0]);
    second.word[3] = a->word[3] + small_sigma1(second.word[1]);

    __m128i left = vector_of(a);
    __m128i right = vector_of(b);
    return (same_lanes(_mm_sha256rnds2_epu32(left, right, vector_of(k)), &rounds) &&
            same_lanes(_mm_sha256msg1_epu32(left, right), &first) &&
            same_lanes(_mm_sha256msg2_epu32(left, right), &second)) != 0;
}

bool pp_instruction_sha_works(void) {
    uint64_t state = 1;
    bool works = true;
    for (unsigned round = 0; round < PP_INSTRUCTION_ROUNDS; round++) {
        struct lanes a = next_lanes(&state);
        struct lanes b = next_lanes(&state);
        struct lanes k = next_lanes(&state);
        if ((sha1_works(&a, &b) && sha256_works(&a, &b, &k)) == 0) {
            works = false;
        }
    }
    return works;
}
