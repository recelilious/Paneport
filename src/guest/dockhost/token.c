// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "token.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// The export of the Wine fork's ntdll that takes the token from the native host (S8.2.4). A success
// with a size of 0 means that there is no token, or that it was taken before. This name and this
// type are the only places that depend on the export.
#define NTDLL_EXPORT "__wine_paneport_take_steam_token"

typedef LONG(__cdecl *ntdll_take)(void *buffer, ULONG capacity, ULONG *size);

void dock_token_wipe(struct dock_token *token) { SecureZeroMemory(token, sizeof *token); }

enum dock_token_result dock_token_take_from_ntdll(struct dock_token *token) {
    dock_token_wipe(token);
    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    if (ntdll == NULL) {
        return DOCK_TOKEN_FAILED;
    }
    // Through a function type without parameters, which casts to any other one.
    ntdll_take take = (ntdll_take)(void (*)(void))GetProcAddress(ntdll, NTDLL_EXPORT);
    if (take == NULL) {
        return DOCK_TOKEN_FAILED;
    }
    ULONG size = 0U;
    const LONG status = take(token->bytes, DOCK_TOKEN_CAPACITY, &size);
    if (status == 0 && size > 0U && size <= DOCK_TOKEN_CAPACITY) {
        token->length = size;
        return DOCK_TOKEN_TAKEN;
    }
    dock_token_wipe(token);
    if (status == 0 && size == 0U) {
        return DOCK_TOKEN_NONE;
    }
    return DOCK_TOKEN_FAILED;
}
