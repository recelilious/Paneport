// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The guard before a call through an object of the client's library (docs/design/dock-host.md
// section 7.5): it compares addresses, reads no code and calls nothing. Only the device test build
// holds it.

#ifndef DOCK_OBJECT_CHECK_H
#define DOCK_OBJECT_CHECK_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

enum dock_object_verdict {
    DOCK_OBJECT_PASSED,
    // The object's first 8 bytes cannot be read.
    DOCK_OBJECT_UNREADABLE,
    // They are no address of a table inside the library.
    DOCK_OBJECT_TABLE,
    // An entry of the table is no address in a section of the library that holds code.
    DOCK_OBJECT_ENTRY,
};

struct dock_object_check {
    enum dock_object_verdict verdict;
    // The first entry that was refused.
    unsigned entry;
    // The object's table when the check passed, or NULL.
    const uintptr_t *table;
};

// Checks the object and the entries of its table from 0 to entries - 1. With no entries it checks
// only the object and that the place of the table is in the library.
struct dock_object_check dock_object_check(HMODULE library, const void *object, size_t entries);

// Whether size bytes from address can be read, by what Windows says of the memory and without a
// touch of it.
bool dock_memory_is_readable(uintptr_t address, size_t size);

#endif
