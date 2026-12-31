// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "library.h"

#include "arguments.h"

// How much of the file one read takes.
#define READ_SIZE 16384U

bool dock_library_limit_search(void) {
    // The folders of AddDllDirectory count only with LOAD_LIBRARY_SEARCH_USER_DIRS.
    return SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32 | LOAD_LIBRARY_SEARCH_USER_DIRS) !=
           FALSE;
}

static bool hash_file(HANDLE file, uint8_t digest[DOCK_SHA256_SIZE]) {
    struct dock_sha256 hash;
    dock_sha256_start(&hash);
    uint8_t buffer[READ_SIZE];
    DWORD count = 0;
    do {
        if (ReadFile(file, buffer, READ_SIZE, &count, NULL) == FALSE) {
            return false;
        }
        dock_sha256_add(&hash, buffer, count);
    } while (count > 0U);
    dock_sha256_finish(&hash, digest);
    return true;
}

// The path of the library in folder. False when it does not fit.
static bool make_path(const wchar_t *folder, wchar_t path[MAX_PATH]) {
    const size_t length = wcslen(folder);
    if (length == 0U || length > DOCK_CLIENT_FOLDER_MAX) {
        return false;
    }
    wmemcpy(path, folder, length);
    size_t used = length;
    if (path[used - 1U] != L'\\') {
        path[used] = L'\\';
        used++;
    }
    wmemcpy(path + used, DOCK_LIBRARY_NAME, wcslen(DOCK_LIBRARY_NAME) + 1U);
    return true;
}

enum dock_exit dock_library_open(const wchar_t *folder, const struct dock_record_table *table,
                                 struct dock_library *library) {
    *library = (struct dock_library){.file = INVALID_HANDLE_VALUE};
    wchar_t path[MAX_PATH];
    if (!make_path(folder, path)) {
        return DOCK_EXIT_CLIENT_MISSING;
    }

    library->file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING,
                                FILE_ATTRIBUTE_NORMAL, NULL);
    LARGE_INTEGER size = {.QuadPart = 0};
    if (library->file == INVALID_HANDLE_VALUE || GetFileSizeEx(library->file, &size) == FALSE) {
        return DOCK_EXIT_CLIENT_MISSING;
    }
    library->size = (uint64_t)size.QuadPart;
    library->has_size = true;
    if (!hash_file(library->file, library->sha256)) {
        return DOCK_EXIT_CLIENT_MISSING;
    }
    library->has_sha256 = true;
    const struct dock_record *record = dock_records_find(table, library->size, library->sha256);
    if (record == NULL) {
        return DOCK_EXIT_CLIENT_UNKNOWN;
    }

    // What the library needs comes only from its own folder and system32: at its load through the
    // flags, and at its own later loads through the folder that is added here.
    if (AddDllDirectory(folder) == NULL) {
        library->load_error = GetLastError();
        return DOCK_EXIT_CLIENT_LOAD;
    }
    library->module =
        LoadLibraryExW(path, NULL, LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (library->module == NULL) {
        // Read at once, before another call can change it.
        library->load_error = GetLastError();
        return DOCK_EXIT_CLIENT_LOAD;
    }
    library->record = record;
    return DOCK_EXIT_OK;
}

void dock_library_close(struct dock_library *library) {
    if (library->file != INVALID_HANDLE_VALUE) {
        (void)CloseHandle(library->file);
        library->file = INVALID_HANDLE_VALUE;
    }
}
