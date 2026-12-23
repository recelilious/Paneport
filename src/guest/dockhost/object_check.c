// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "object_check.h"

#include <string.h>

static bool is_readable_region(const MEMORY_BASIC_INFORMATION *region) {
    const DWORD readable = PAGE_READONLY | PAGE_READWRITE | PAGE_WRITECOPY | PAGE_EXECUTE_READ |
                           PAGE_EXECUTE_READWRITE | PAGE_EXECUTE_WRITECOPY;
    if (region->State != MEM_COMMIT || (region->Protect & PAGE_GUARD) != 0U) {
        return false;
    }
    return (region->Protect & readable) != 0U;
}

bool dock_memory_is_readable(uintptr_t address, size_t size) {
    if (address > UINTPTR_MAX - size) {
        return false;
    }
    const uintptr_t end = address + size;
    while (address < end) {
        MEMORY_BASIC_INFORMATION region;
        // An address is a number here, because it may be no address at all.
        // NOLINTNEXTLINE(performance-no-int-to-ptr)
        if (VirtualQuery((const void *)address, &region, sizeof region) != sizeof region ||
            !is_readable_region(&region)) {
            return false;
        }
        const uintptr_t next = (uintptr_t)region.BaseAddress + region.RegionSize;
        if (next <= address) {
            return false;
        }
        address = next;
    }
    return true;
}

// The addresses that the loaded library takes, from the header of its image. Its size is 0 when the
// header is not what it has to be.
struct image {
    uintptr_t start;
    size_t size;
};

static struct image image_of(HMODULE library) {
    const uintptr_t start = (uintptr_t)library;
    const IMAGE_DOS_HEADER *dos = (const IMAGE_DOS_HEADER *)library;
    if (!dock_memory_is_readable(start, sizeof *dos) || dos->e_magic != IMAGE_DOS_SIGNATURE ||
        dos->e_lfanew <= 0) {
        return (struct image){start, 0U};
    }
    const IMAGE_NT_HEADERS64 *headers =
        (const IMAGE_NT_HEADERS64 *)((const char *)library + dos->e_lfanew);
    if (!dock_memory_is_readable((uintptr_t)headers, sizeof *headers) ||
        headers->Signature != IMAGE_NT_SIGNATURE) {
        return (struct image){start, 0U};
    }
    return (struct image){start, headers->OptionalHeader.SizeOfImage};
}

static bool is_in(struct image image, uintptr_t address, size_t size) {
    if (address < image.start || size > image.size) {
        return false;
    }
    return address - image.start <= image.size - size;
}

static struct dock_object_check refuse(enum dock_object_verdict verdict, unsigned entry) {
    return (struct dock_object_check){verdict, entry, NULL};
}

struct dock_object_check dock_object_check(HMODULE library, const void *object, size_t entries) {
    if (!dock_memory_is_readable((uintptr_t)object, sizeof(uintptr_t))) {
        return refuse(DOCK_OBJECT_UNREADABLE, 0U);
    }
    // The object need not be aligned, as nothing is known about it yet.
    uintptr_t address = 0U;
    memcpy(&address, object, sizeof address);
    const struct image image = image_of(library);
    const size_t size = (entries > 0U ? entries : 1U) * sizeof(uintptr_t);
    if (address % sizeof address != 0U || !is_in(image, address, size) ||
        !dock_memory_is_readable(address, size)) {
        return refuse(DOCK_OBJECT_TABLE, 0U);
    }
    // NOLINTNEXTLINE(performance-no-int-to-ptr)
    const uintptr_t *table = (const uintptr_t *)address;
    for (size_t entry = 0; entry < entries; entry++) {
        if (!is_in(image, table[entry], 1U)) {
            return refuse(DOCK_OBJECT_ENTRY, (unsigned)entry);
        }
    }
    return (struct dock_object_check){DOCK_OBJECT_PASSED, 0U, table};
}
