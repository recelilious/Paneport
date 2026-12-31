// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The check and the load of the client's library (docs/design/dock-host.md section 7.1).

#ifndef DOCK_LIBRARY_H
#define DOCK_LIBRARY_H

#include <stdbool.h>
#include <wchar.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "exit_codes.h"
#include "records.h"

// The file name of the library in the client's folder.
#define DOCK_LIBRARY_NAME L"steamclient64.dll"

struct dock_library {
    // The checked file. It stays open until the process ends, so that nobody can write, replace
    // or delete it between the check and the load or while the library is in use.
    HANDLE file;
    HMODULE module;
    // What was found, for a report of the mode of try.h. Each is set once it is known.
    uint64_t size;
    uint8_t sha256[DOCK_SHA256_SIZE];
    bool has_size;
    bool has_sha256;
    // The last error that Windows left when it refused the library, after DOCK_EXIT_CLIENT_LOAD.
    uint32_t load_error;
    const struct dock_record *record;
};

// Limits every later search for a library in this process to system32 and to the folders that
// AddDllDirectory names, so that neither the program's folder, the current folder nor PATH is
// searched. Called before anything else. False when Windows refuses it.
bool dock_library_limit_search(void);

// Checks the library in folder against the table and loads it. Nothing of a file that matches no
// record runs. Returns DOCK_EXIT_OK, DOCK_EXIT_CLIENT_MISSING, DOCK_EXIT_CLIENT_UNKNOWN or
// DOCK_EXIT_CLIENT_LOAD. The file stays open whatever the answer.
enum dock_exit dock_library_open(const wchar_t *folder, const struct dock_record_table *table,
                                 struct dock_library *library);

// Closes the file, for a caller that goes on after a refusal. A library that was loaded stays
// loaded.
void dock_library_close(struct dock_library *library);

#endif
