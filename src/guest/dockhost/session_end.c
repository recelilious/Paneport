// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "session_end.h"

// ProcessWineMakeProcessSystem of Wine's include/winternl.h. Windows knows no such class and
// refuses it. This number and this type are the only places that depend on the call.
#define MAKE_PROCESS_SYSTEM 1000

typedef LONG(NTAPI *ntdll_set_information)(HANDLE process, int what, void *information, ULONG size);

HANDLE dock_session_end_from_ntdll(void) {
    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    if (ntdll == NULL) {
        return NULL;
    }
    ntdll_set_information set =
        (ntdll_set_information)(void (*)(void))GetProcAddress(ntdll, "NtSetInformationProcess");
    if (set == NULL) {
        return NULL;
    }
    HANDLE event = NULL;
    if (set(GetCurrentProcess(), MAKE_PROCESS_SYSTEM, (void *)&event, sizeof event) != 0) {
        return NULL;
    }
    return event;
}
