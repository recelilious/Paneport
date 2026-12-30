// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The token of the third round's cases, a refresh token of nobody with the form of a real one:
// three parts of base64url, the middle one with the ID of an account that nobody is known to have,
// near the top of the range. The test build makes it at run time and the stub client makes it again
// to compare, so that neither the token nor the ID stands in the source, where the scans for
// secrets and personal data would find them. tools/RunDockHostCases.cs builds the same parts and
// refuses an output that holds one of them.

#ifndef PP_STUB_TOKEN_H
#define PP_STUB_TOKEN_H

#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

// The two halves of the ID: an individual account of the public universe, and its number.
#define PP_STUB_ACCOUNT_KIND 0x01100001U
#define PP_STUB_ACCOUNT_NUMBER 0xFFFFFFF0U

#define PP_STUB_ACCOUNT_TOKEN_MAX 128U

static inline uint64_t pp_stub_account_id(void) {
    return ((uint64_t)PP_STUB_ACCOUNT_KIND << 32U) | PP_STUB_ACCOUNT_NUMBER;
}

// Writes a text as base64url without padding, and a zero. Returns where the zero is.
static inline char *pp_stub_encode(char *out, const char *text) {
    static const char digits[] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
    uint32_t bits = 0U;
    unsigned count = 0U;
    for (; *text != '\0'; text++) {
        bits = (bits << 8U) | (unsigned char)*text;
        count += 8U;
        while (count >= 6U) {
            count -= 6U;
            *out = digits[(bits >> count) & 63U];
            out++;
        }
    }
    if (count > 0U) {
        *out = digits[(bits << (6U - count)) & 63U];
        out++;
    }
    *out = '\0';
    return out;
}

// Writes a token whose middle part is this text.
static inline void pp_stub_token_of(char *out, const char *middle) {
    out = pp_stub_encode(out, "{\"typ\":\"none\"}");
    *out = '.';
    out = pp_stub_encode(out + 1, middle);
    *out = '.';
    (void)pp_stub_encode(out + 1, "paneport-test-signature");
}

static inline void pp_stub_account_token(char out[PP_STUB_ACCOUNT_TOKEN_MAX]) {
    char middle[48];
    (void)snprintf(middle, sizeof middle, "{\"sub\":\"%llu\"}",
                   (unsigned long long)pp_stub_account_id());
    pp_stub_token_of(out, middle);
}

#endif
