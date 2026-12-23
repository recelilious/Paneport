// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "guard.h"

#include <stddef.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

// Whether the process is ending, from ntdll. It is documented, but kernel32 does not have it.
#define NTDLL_ENDING "RtlDllShutdownInProgress"

typedef BOOLEAN(NTAPI *ntdll_ending)(void);

// Static, so that the callbacks below find it whatever became of the main thread's stack.
static struct dock_token buffer;

static DWORD slot = FLS_OUT_OF_INDEXES;
static ntdll_ending ending;

// Only overwrites the token. The exception goes on to Windows, which ends the process with its
// status as the exit code.
static LONG WINAPI on_exception(EXCEPTION_POINTERS *exception) {
    (void)exception;
    dock_token_wipe(&buffer);
    return EXCEPTION_CONTINUE_SEARCH;
}

// Runs in the thread that called ExitProcess, before the libraries hear of the end, and also when
// a thread ends by itself, while the token may still be needed.
static void NTAPI on_slot(void *value) {
    (void)value;
    if (ending != NULL && ending()) {
        dock_token_wipe(&buffer);
    }
}

// Windows calls it for the program itself: for each new thread, and last of all when the process
// ends through ExitProcess. Wine calls it for new threads but not at the end, as its loader's
// source shows; there the slot does the work.
static void NTAPI on_loader(void *image, DWORD reason, void *reserved) {
    (void)image;
    (void)reserved;
    if (reason == DLL_THREAD_ATTACH && slot != FLS_OUT_OF_INDEXES) {
        (void)FlsSetValue(slot, &buffer);
    } else if (reason == DLL_PROCESS_DETACH) {
        dock_token_wipe(&buffer);
    }
}

// The C runtime's list of the program's callbacks lies between its .CRT$XLA and .CRT$XLZ.
__attribute__((section(".CRT$XLF"),
               used)) static void(NTAPI *const loader_entry)(void *, DWORD, void *) = on_loader;

// Without the TLS directory, which the C runtime links only into a program that refers to it,
// Windows would never call on_loader and nothing would tell. build-dockhost.sh checks for it.
// The name is the linker's.
// NOLINTNEXTLINE(bugprone-reserved-identifier,cert-dcl37-c,cert-dcl51-cpp)
extern const IMAGE_TLS_DIRECTORY _tls_used;
__attribute__((used)) static const IMAGE_TLS_DIRECTORY *const directory = &_tls_used;

struct dock_token *dock_guard_start(void) {
    dock_token_wipe(&buffer);
    (void)SetUnhandledExceptionFilter(on_exception);
    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    if (ntdll != NULL) {
        ending = (ntdll_ending)(void (*)(void))GetProcAddress(ntdll, NTDLL_ENDING);
    }
    // Threads that start later get their value in on_loader.
    slot = FlsAlloc(on_slot);
    if (slot != FLS_OUT_OF_INDEXES) {
        (void)FlsSetValue(slot, &buffer);
    }
    return &buffer;
}
