// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// fixed_hold.exe: the child of fixed_pair.exe (S8.1.7), a program linked at a fixed base, with no
// base relocations, so that no loader can move it: it runs at the base that its headers name, or
// it does not run. Two instances of it at the same time need the same range of the address space
// twice, which Windows and Wine, with a real process for each, give them, and which the
// runtime's single-process mode, with one address space for every image, does not
// (docs/design/pseudo-processes.md section 5). It prints nothing in any role, because its
// standard output may be its parent's; it reports through its exit code and the events that its
// parent made.
//
//   fixed_hold probe
//       Checks that the image runs at its preferred base and exits with 0.
//   fixed_hold hold <ready event> <release event>
//       Checks the base, sets the named event "ready", waits for the named event "release", 60
//       seconds at most, and exits with 0.
//
// Exit codes other than 0: 1 for arguments that no role takes, 2 when the image does not run at
// the base of its headers, 3 when the headers cannot be read, 4 when an event cannot be opened or
// set, 5 when the release does not come in time.

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_HOLD_WAIT_MS 60000U
#define PP_HOLD_PATH_MAX 1024U
#define PP_HOLD_HEADER_BYTES 4096U
#define PP_HOLD_USAGE 1
#define PP_HOLD_WRONG_BASE 2
#define PP_HOLD_NO_HEADERS 3
#define PP_HOLD_NO_EVENT 4
#define PP_HOLD_NO_RELEASE 5

// The base that the headers in the program's file name, in *base; false when the file or its
// headers cannot be read. The file is read, not the mapped image, because Windows writes the
// base that it chose into the headers of an image that it moved.
static bool preferred_base(uint64_t *base) {
    wchar_t path[PP_HOLD_PATH_MAX];
    const DWORD length = GetModuleFileNameW(NULL, path, PP_HOLD_PATH_MAX);
    if (length == 0U || length >= PP_HOLD_PATH_MAX) {
        return false;
    }
    HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0U, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    unsigned char bytes[PP_HOLD_HEADER_BYTES];
    DWORD done = 0U;
    const bool read = ReadFile(file, bytes, (DWORD)sizeof bytes, &done, NULL) != FALSE;
    (void)CloseHandle(file);
    if (!read || done < sizeof(IMAGE_DOS_HEADER)) {
        return false;
    }
    IMAGE_DOS_HEADER dos;
    memcpy(&dos, bytes, sizeof dos);
    if (dos.e_magic != IMAGE_DOS_SIGNATURE || dos.e_lfanew < 0) {
        return false;
    }
    const size_t offset = (size_t)dos.e_lfanew;
#ifdef __x86_64__
    IMAGE_NT_HEADERS64 headers;
    const uint16_t magic = IMAGE_NT_OPTIONAL_HDR64_MAGIC;
#else
    IMAGE_NT_HEADERS32 headers;
    const uint16_t magic = IMAGE_NT_OPTIONAL_HDR32_MAGIC;
#endif
    if (offset > done || done - offset < sizeof headers) {
        return false;
    }
    memcpy(&headers, bytes + offset, sizeof headers);
    if (headers.Signature != IMAGE_NT_SIGNATURE || headers.OptionalHeader.Magic != magic) {
        return false;
    }
    *base = headers.OptionalHeader.ImageBase;
    return true;
}

// 0 when the image runs at the base of its headers, else the exit code that says why not.
static int check_base(void) {
    uint64_t base = 0U;
    if (!preferred_base(&base)) {
        return PP_HOLD_NO_HEADERS;
    }
    const uint64_t loaded = (uint64_t)(uintptr_t)GetModuleHandleW(NULL);
    if (loaded != base) {
        return PP_HOLD_WRONG_BASE;
    }
    return 0;
}

static void close_handle(HANDLE handle) {
    if (handle != NULL) {
        (void)CloseHandle(handle);
    }
}

// The events of the "hold" role: sets the first, waits for the second.
static int hold(const char *ready_name, const char *release_name) {
    HANDLE ready = OpenEventA(EVENT_MODIFY_STATE, FALSE, ready_name);
    HANDLE release = OpenEventA(SYNCHRONIZE, FALSE, release_name);
    int code = PP_HOLD_NO_EVENT;
    if (ready != NULL && release != NULL && SetEvent(ready) != FALSE) {
        code = PP_HOLD_NO_RELEASE;
        if (WaitForSingleObject(release, PP_HOLD_WAIT_MS) == WAIT_OBJECT_0) {
            code = 0;
        }
    }
    close_handle(release);
    close_handle(ready);
    return code;
}

int main(int argc, char **argv) {
    const bool probe = (argc == 2 && strcmp(argv[1], "probe") == 0) != 0;
    const bool holder = (argc == 4 && strcmp(argv[1], "hold") == 0) != 0;
    if (!probe && !holder) {
        return PP_HOLD_USAGE;
    }
    const int base_code = check_base();
    if (base_code != 0) {
        return base_code;
    }
    if (probe) {
        return 0;
    }
    return hold(argv[2], argv[3]);
}
