// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "candidate.h"

#include <string.h>

#include "report.h"

// Where C1 is in the object's table, which entries of it are checked, and their size (section 6.3
// of the record).
#define C1_POSITION 49U
#define CHECKED_ENTRIES (C1_POSITION + 1U)

// X1: the address of a name and of a 32-bit failure code, and the address of an object or 0.
typedef void *(*create_object)(const char *name, uint32_t *failure);

// C1 takes the object alone. The three arguments after it get 0, so that a neighbor that expects
// one gets no chance value if the position is wrong. Only the lowest byte of the answer counts.
typedef uint8_t (*end_client)(void *object, uint64_t zero, uint64_t also_zero, uint64_t third_zero);

enum { X1, X2, X3, EXPORTS };

static bool bind_exports(struct dock_client *client) {
    static const enum dock_fact facts[EXPORTS] = {
        DOCK_FACT_EXPORT_X1,
        DOCK_FACT_EXPORT_X2,
        DOCK_FACT_EXPORT_X3,
    };
    bool all = true;
    for (size_t index = 0; index < EXPORTS; index++) {
        client->functions[index] =
            GetProcAddress(client->library, dock_candidate_names.exports[index]);
        if (client->functions[index] == NULL) {
            all = false;
        }
        dock_report_word(facts[index], client->functions[index] != NULL ? "found" : "missing");
    }
    return all;
}

static bool open_object(struct dock_client *client) {
    uint32_t failure = 0U;
    client->object = ((create_object)(void (*)(void))client->functions[X1])(
        dock_candidate_names.object, &failure);
    dock_report_word(DOCK_FACT_OBJECT, client->object != NULL ? "given" : "none");
    dock_report_number(DOCK_FACT_FAILURE_CODE, failure);
    return client->object != NULL;
}

static bool is_readable_region(const MEMORY_BASIC_INFORMATION *region) {
    const DWORD readable = PAGE_READONLY | PAGE_READWRITE | PAGE_WRITECOPY | PAGE_EXECUTE_READ |
                           PAGE_EXECUTE_READWRITE | PAGE_EXECUTE_WRITECOPY;
    if (region->State != MEM_COMMIT || (region->Protect & PAGE_GUARD) != 0U) {
        return false;
    }
    return (region->Protect & readable) != 0U;
}

// Whether size bytes from address can be read, by what Windows says of the memory and without a
// touch of it.
static bool is_readable(uintptr_t address, size_t size) {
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
    if (!is_readable(start, sizeof *dos) || dos->e_magic != IMAGE_DOS_SIGNATURE ||
        dos->e_lfanew <= 0) {
        return (struct image){start, 0U};
    }
    const IMAGE_NT_HEADERS64 *headers =
        (const IMAGE_NT_HEADERS64 *)((const char *)library + dos->e_lfanew);
    if (!is_readable((uintptr_t)headers, sizeof *headers) ||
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

// The guard before C1 (docs/design/dock-host.md section 7.5): the object's first 8 bytes have to be
// the address of a table inside the library, and the table's entries 0 to 49 addresses inside it
// too. It only compares addresses, reads no code, and reports what it refuses, without an address.
// Returns the table, or NULL.
static const uintptr_t *check_object(const struct dock_client *client) {
    if (!is_readable((uintptr_t)client->object, sizeof(uintptr_t))) {
        dock_report_word(DOCK_FACT_GUARD, "object");
        return NULL;
    }
    // The object need not be aligned, as nothing is known about it yet.
    uintptr_t address = 0U;
    memcpy(&address, client->object, sizeof address);
    const struct image image = image_of(client->library);
    const size_t size = CHECKED_ENTRIES * sizeof(uintptr_t);
    if (address % sizeof address != 0U || !is_in(image, address, size) ||
        !is_readable(address, size)) {
        dock_report_word(DOCK_FACT_GUARD, "table");
        return NULL;
    }
    // NOLINTNEXTLINE(performance-no-int-to-ptr)
    const uintptr_t *table = (const uintptr_t *)address;
    for (unsigned entry = 0; entry < CHECKED_ENTRIES; entry++) {
        if (!is_in(image, table[entry], 1U)) {
            dock_report_refused_entry(entry);
            return NULL;
        }
    }
    dock_report_word(DOCK_FACT_GUARD, "passed");
    return table;
}

static bool close_object(struct dock_client *client) {
    const uintptr_t *table = check_object(client);
    if (table == NULL) {
        return false;
    }
    // NOLINTNEXTLINE(performance-no-int-to-ptr)
    const end_client end = (end_client)table[C1_POSITION];
    dock_report_number(DOCK_FACT_CLOSE_BYTE, end(client->object, 0U, 0U, 0U));
    return true;
}

const struct dock_client_port dock_candidate_port = {
    .bind = bind_exports,
    .open = open_object,
    .close = close_object,
};
