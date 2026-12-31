// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The handler runs on the thread that faults, perhaps inside a library's start code with the
// loader's lock held by this thread or another one, and perhaps with little stack left. So it takes
// no lock but the report's, keeps nothing large on the stack and asks nothing of the loader.

#include "faults.h"

#include <stdbool.h>
#include <stdint.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "object_check.h"
#include "report.h"

// The top four bits of the codes with which Windows names an error.
#define ERROR_CODES 0xCU
// Wine's code for a call of a function that it does not have.
#define MISSING_FUNCTION_CODE 0x80000100U

// Below this address lies what a null pointer gives.
#define LOW_ADDRESSES 0x10000U

// What ExceptionInformation[0] of an access violation says that the instruction wanted.
#define WANTED_TO_WRITE 1U
#define WANTED_TO_RUN 8U

// A name of an image with its zero, and room for one character more than a line takes, so that a
// longer name is not cut to another one.
#define NAME_ROOM (DOCK_REPORT_MODULE_NAME_MAX + 2U)

// The program's own image, which has no exports to name it, and its name from the start.
static const void *own_image;
static wchar_t own_name[NAME_ROOM];

// Taken while the handler runs, so that a fault of its own does not call it again without end.
static volatile LONG busy;
// Set once the report takes no further fault, so that a library that lives on faults costs nothing.
static bool full;

static bool is_fault(DWORD code) {
    if (code >> 28U == ERROR_CODES) {
        return true;
    }
    if (code == (DWORD)EXCEPTION_BREAKPOINT) {
        return true;
    }
    return code == MISSING_FUNCTION_CODE;
}

// Whether size bytes at the offset lie in an image of this many bytes.
static bool is_inside(size_t image_size, size_t offset, size_t size) {
    if (offset >= image_size) {
        return false;
    }
    return size <= image_size - offset;
}

// Copies the name that the image at base gives itself in its export directory, from memory and
// only where that can be read. The name stays empty when there is none.
static void read_export_name(const unsigned char *base, wchar_t name[NAME_ROOM]) {
    const IMAGE_DOS_HEADER *dos = (const IMAGE_DOS_HEADER *)base;
    if (!dock_memory_is_readable((uintptr_t)base, sizeof *dos) ||
        dos->e_magic != IMAGE_DOS_SIGNATURE || dos->e_lfanew <= 0) {
        return;
    }
    const IMAGE_NT_HEADERS64 *headers = (const IMAGE_NT_HEADERS64 *)(base + dos->e_lfanew);
    if (!dock_memory_is_readable((uintptr_t)headers, sizeof *headers) ||
        headers->Signature != IMAGE_NT_SIGNATURE ||
        headers->OptionalHeader.Magic != IMAGE_NT_OPTIONAL_HDR64_MAGIC ||
        headers->OptionalHeader.NumberOfRvaAndSizes <= IMAGE_DIRECTORY_ENTRY_EXPORT) {
        return;
    }
    const size_t image_size = headers->OptionalHeader.SizeOfImage;
    const IMAGE_DATA_DIRECTORY *directory =
        &headers->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_EXPORT];
    const size_t at = directory->VirtualAddress;
    if (at == 0U || !is_inside(image_size, at, sizeof(IMAGE_EXPORT_DIRECTORY)) ||
        !dock_memory_is_readable((uintptr_t)(base + at), sizeof(IMAGE_EXPORT_DIRECTORY))) {
        return;
    }
    const size_t text = ((const IMAGE_EXPORT_DIRECTORY *)(base + at))->Name;
    if (text == 0U) {
        return;
    }
    for (size_t index = 0; index <= DOCK_REPORT_MODULE_NAME_MAX; index++) {
        if (!is_inside(image_size, text + index, 1U) ||
            !dock_memory_is_readable((uintptr_t)(base + text + index), 1U)) {
            name[0] = L'\0';
            return;
        }
        name[index] = (wchar_t)base[text + index];
        if (name[index] == L'\0') {
            return;
        }
    }
}

// Reports a fault at this place: the image that holds the address, by what Windows says of the
// memory and not by the loader, and how far into it the address lies. False once the report takes
// no further fault.
static bool report_at(DWORD code, const char *access, uintptr_t address) {
    wchar_t name[NAME_ROOM] = {0};
    const wchar_t *module = L"none";
    uint32_t offset = 0U;
    MEMORY_BASIC_INFORMATION region;
    // An address is a number here, because it may be no address at all.
    // NOLINTNEXTLINE(performance-no-int-to-ptr)
    if (VirtualQuery((const void *)address, &region, sizeof region) == sizeof region &&
        region.Type == MEM_IMAGE) {
        offset = (uint32_t)(address - (uintptr_t)region.AllocationBase);
        if (region.AllocationBase == own_image) {
            module = own_name;
        } else {
            read_export_name(region.AllocationBase, name);
            module = name;
        }
    }
    return dock_report_fault(code, access, module, offset);
}

// The return address at the top of the stack, or 0 when the stack cannot be read.
static uintptr_t return_address(const CONTEXT *context) {
    const uintptr_t top = (uintptr_t)context->Rsp;
    uintptr_t address = 0U;
    if (dock_memory_is_readable(top, sizeof address)) {
        // NOLINTNEXTLINE(performance-no-int-to-ptr)
        memcpy(&address, (const void *)top, sizeof address);
    }
    return address;
}

static bool report_fault(const EXCEPTION_RECORD *record, const CONTEXT *context) {
    const DWORD code = record->ExceptionCode;
    const uintptr_t instruction = (uintptr_t)record->ExceptionAddress;
    // Only these two say what was wanted, and one that a program raised itself does not.
    if ((code != (DWORD)EXCEPTION_ACCESS_VIOLATION && code != (DWORD)EXCEPTION_IN_PAGE_ERROR) ||
        record->NumberParameters < 2U) {
        return report_at(code, "other", instruction);
    }
    const ULONG_PTR wanted = record->ExceptionInformation[0];
    const ULONG_PTR address = record->ExceptionInformation[1];
    const bool low = address < LOW_ADDRESSES;
    // A fault at the instruction's own address is a failed fetch, whatever an emulator calls it.
    if (wanted == WANTED_TO_RUN || address == instruction) {
        // The instruction lies nowhere, so the place is that of the call.
        return report_at(code, low ? "run-low" : "run", return_address(context));
    }
    if (wanted == WANTED_TO_WRITE) {
        return report_at(code, low ? "write-low" : "write", instruction);
    }
    return report_at(code, low ? "read-low" : "read", instruction);
}

static LONG WINAPI on_exception(EXCEPTION_POINTERS *exception) {
    const EXCEPTION_RECORD *record = exception->ExceptionRecord;
    if (is_fault(record->ExceptionCode) && InterlockedExchange(&busy, 1) == 0) {
        // A library may handle its fault and go on, so the thread keeps its last error.
        const DWORD error = GetLastError();
        if (!full && !report_fault(record, exception->ContextRecord)) {
            full = true;
        }
        SetLastError(error);
        (void)InterlockedExchange(&busy, 0);
    }
    return EXCEPTION_CONTINUE_SEARCH;
}

void dock_faults_start(void) {
    own_image = GetModuleHandleW(NULL);
    wchar_t path[MAX_PATH];
    const DWORD length = GetModuleFileNameW(NULL, path, MAX_PATH);
    if (length > 0U && length < MAX_PATH) {
        const wchar_t *name = path + length;
        while (name > path && name[-1] != L'\\' && name[-1] != L'/') {
            name--;
        }
        // The last place of own_name keeps its zero.
        (void)wcsncpy(own_name, name, NAME_ROOM - 1U);
    }
    (void)AddVectoredExceptionHandler(1U, on_exception);
}
