// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// steam_token.exe: the way of the Steam token to the Dock host (S8.2.4). The app gives the native
// host the token before the session, and a program of the session takes it once with an export
// that Paneport's Wine fork adds to ntdll (docs/design/single-process-wine.md section 7.1). The
// harness sets a synthetic token here, which this program computes too. It takes it in three
// calls: one with a buffer that is too small, which learns the size and leaves the token, one that
// gets it, and one that finds none. It prints how long the token is and whether it is the expected
// one, never the token itself, as the Dock host must not.
//
// Windows has no such export, so the program fails there.

#include <stdbool.h>
#include <stdint.h>
#include <string.h>

#include "test_output.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_TOKEN_EXPORT "__wine_paneport_take_steam_token"

// The synthetic payload of the harness (set_steam_token of tests/runtime/harness/single_child.c):
// the lengths of a name and a token, and the two texts, each with a zero after it.
#define PP_TOKEN_HEADER 8U
#define PP_TOKEN_NAME_LENGTH 24U
#define PP_TOKEN_TEXT_LENGTH 1200U
#define PP_TOKEN_SIZE (PP_TOKEN_HEADER + PP_TOKEN_NAME_LENGTH + PP_TOKEN_TEXT_LENGTH + 2U)
#define PP_TOKEN_LETTERS 26U
#define PP_TOKEN_STEP 7U

// The longest token that the host keeps, for which a buffer is always large enough.
#define PP_TOKEN_CAPACITY 16384U
#define PP_TOKEN_SMALL_CAPACITY 16U

// The values of NTSTATUS that the export returns here.
#define PP_TOKEN_SUCCESS 0L
#define PP_TOKEN_BUFFER_TOO_SMALL ((LONG)0xC0000023UL)

typedef LONG(__cdecl *take_steam_token_t)(void *buffer, ULONG capacity, ULONG *size);

// The buffers are static, so that they start as zeros and no stack holds the token.
static uint8_t s_small[PP_TOKEN_SMALL_CAPACITY];
static uint8_t s_token[PP_TOKEN_CAPACITY];

static bool is_zero(const uint8_t *bytes, size_t size) {
    for (size_t index = 0U; index < size; index++) {
        if (bytes[index] != 0U) {
            return false;
        }
    }
    return true;
}

// The byte of the payload at an index.
static uint8_t expected_byte(size_t index) {
    if (index < PP_TOKEN_HEADER) {
        static const uint8_t header[PP_TOKEN_HEADER] = {
            PP_TOKEN_NAME_LENGTH,       0U, 0U, 0U, PP_TOKEN_TEXT_LENGTH & 0xFFU,
            PP_TOKEN_TEXT_LENGTH >> 8U, 0U, 0U,
        };
        return header[index];
    }
    if (index == PP_TOKEN_HEADER + PP_TOKEN_NAME_LENGTH || index == PP_TOKEN_SIZE - 1U) {
        return 0U;
    }
    return (uint8_t)('A' + ((index * PP_TOKEN_STEP) % PP_TOKEN_LETTERS));
}

// Whether the buffer holds the expected token, of size bytes, and nothing after it.
static bool is_expected(ULONG size) {
    if (size != PP_TOKEN_SIZE) {
        return false;
    }
    for (size_t index = 0U; index < PP_TOKEN_SIZE; index++) {
        if (s_token[index] != expected_byte(index)) {
            return false;
        }
    }
    return is_zero(s_token + PP_TOKEN_SIZE, sizeof s_token - PP_TOKEN_SIZE);
}

static void take_the_token(struct pp_test_run *run, take_steam_token_t take) {
    ULONG size = 0U;
    LONG status = take(s_small, PP_TOKEN_SMALL_CAPACITY, &size);
    pp_test_check(run, status == PP_TOKEN_BUFFER_TOO_SMALL, "a small buffer is refused");
    pp_test_check(run, is_zero(s_small, sizeof s_small), "a small buffer gets nothing");
    pp_test_line(run, "steam_token: a buffer of %u bytes: %s, %lu bytes needed",
                 PP_TOKEN_SMALL_CAPACITY,
                 status == PP_TOKEN_BUFFER_TOO_SMALL ? "too small" : "another answer", size);

    size = 0U;
    status = take(s_token, PP_TOKEN_CAPACITY, &size);
    pp_test_check(run, status == PP_TOKEN_SUCCESS, "the token is given out");
    const bool expected =
        pp_test_check(run, is_expected(size), "the token is the one that the harness set");
    pp_test_line(run, "steam_token: the next call: %lu bytes, the expected ones: %s", size,
                 pp_test_verdict(expected));
    SecureZeroMemory(s_token, sizeof s_token);

    size = 1U;
    status = take(s_token, PP_TOKEN_CAPACITY, &size);
    pp_test_check(run, status == PP_TOKEN_SUCCESS, "a call without a token succeeds");
    pp_test_check(run, size == 0U, "the token is given out once");
    pp_test_check(run, is_zero(s_token, sizeof s_token), "a call without a token writes nothing");
    pp_test_line(run, "steam_token: the call after it: %lu bytes", size);
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"steam_token", 0U, false};
    const int exit_code = pp_test_exit_code_argument(&run, argc, argv);
    pp_test_line(&run, "steam_token: an %s build", PP_TEST_ARCHITECTURE);

    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    FARPROC address = ntdll == NULL ? NULL : GetProcAddress(ntdll, PP_TOKEN_EXPORT);
    take_steam_token_t take = NULL;
    memcpy((void *)&take, (const void *)&address, sizeof take);
    pp_test_line(&run, "steam_token: ntdll's %s: %s", PP_TOKEN_EXPORT,
                 take == NULL ? "missing" : "found");
    if (take == NULL) {
        pp_test_check(&run, false, "ntdll has the export");
    } else {
        take_the_token(&run, take);
    }
    return pp_test_finish(&run, exit_code);
}
