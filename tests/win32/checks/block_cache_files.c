// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "block_cache_files.h"

#include <stdio.h>
#include <string.h>

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#define PP_NOTES_FILE "kept-notes.bin"
#define PP_INDEX_END "_idx.foz"
#define PP_DATA_END ".foz"

#define PP_SETTLE_STEP_MS 50U
#define PP_SETTLE_QUIET_STEPS 10U
#define PP_SETTLE_STEPS 1200U

// Finds the one entry that a pattern matches, a folder or a file as asked, and puts its path into
// found. Returns false for none and for a second one.
static bool find_one(const char *folder, const char *pattern, bool want_folder,
                     char found[PP_BLOCK_CACHE_PATH_MAX]) {
    char search[PP_BLOCK_CACHE_PATH_MAX];
    int length = snprintf(search, sizeof search, "%s\\%s", folder, pattern);
    if (length < 0 || (size_t)length >= sizeof search) {
        return false;
    }
    WIN32_FIND_DATAA entry;
    HANDLE find = FindFirstFileA(search, &entry);
    if (find == INVALID_HANDLE_VALUE) {
        return false;
    }
    unsigned count = 0;
    bool usable = true;
    do {
        const bool is_folder = (entry.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0U;
        if (is_folder != want_folder || entry.cFileName[0] == '.') {
            continue;
        }
        count++;
        length = snprintf(found, PP_BLOCK_CACHE_PATH_MAX, "%s\\%s", folder, entry.cFileName);
        if (length < 0 || length >= PP_BLOCK_CACHE_PATH_MAX) {
            usable = false;
        }
    } while (FindNextFileA(find, &entry) != FALSE);
    (void)FindClose(find);
    if (count != 1U) {
        usable = false;
    }
    return usable;
}

bool pp_block_cache_find(const char *folder, struct pp_block_cache *cache) {
    char files[PP_BLOCK_CACHE_PATH_MAX];
    if (!find_one(folder, "*", true, files) ||
        !find_one(files, "RWCacheDB_*" PP_INDEX_END, false, cache->index)) {
        return false;
    }
    // The other file has the same name without "_idx".
    const size_t length = strlen(cache->index) - strlen(PP_INDEX_END);
    memcpy(cache->data, cache->index, length);
    memcpy(cache->data + length, PP_DATA_END, sizeof PP_DATA_END);
    return GetFileAttributesA(cache->data) != INVALID_FILE_ATTRIBUTES;
}

uint64_t pp_block_cache_size(const char *file) {
    WIN32_FILE_ATTRIBUTE_DATA data;
    if (GetFileAttributesExA(file, GetFileExInfoStandard, &data) == FALSE) {
        return 0U;
    }
    return ((uint64_t)data.nFileSizeHigh << 32U) | data.nFileSizeLow;
}

bool pp_block_cache_settle(const struct pp_block_cache *cache) {
    uint64_t data = 0;
    uint64_t index = 0;
    unsigned quiet = 0;
    for (unsigned step = 0; step < PP_SETTLE_STEPS; step++) {
        const uint64_t data_now = pp_block_cache_size(cache->data);
        const uint64_t index_now = pp_block_cache_size(cache->index);
        quiet = data_now == data && index_now == index ? quiet + 1U : 0U;
        if (quiet == PP_SETTLE_QUIET_STEPS) {
            return true;
        }
        data = data_now;
        index = index_now;
        Sleep(PP_SETTLE_STEP_MS);
    }
    return false;
}

bool pp_beside_program(const char *name, char path[PP_BLOCK_CACHE_PATH_MAX]) {
    const DWORD length = GetModuleFileNameA(NULL, path, PP_BLOCK_CACHE_PATH_MAX);
    if (length == 0U || length >= PP_BLOCK_CACHE_PATH_MAX) {
        return false;
    }
    char *end = strrchr(path, '\\');
    if (end == NULL) {
        return false;
    }
    end++;
    const size_t room = PP_BLOCK_CACHE_PATH_MAX - (size_t)(end - path);
    const int written = snprintf(end, room, "%s", name);
    if (written < 0) {
        return false;
    }
    return (size_t)written < room;
}

bool pp_kept_notes_read(void *notes, size_t size) {
    memset(notes, 0, size);
    char path[PP_BLOCK_CACHE_PATH_MAX];
    if (!pp_beside_program(PP_NOTES_FILE, path)) {
        return false;
    }
    if (GetFileAttributesA(path) == INVALID_FILE_ATTRIBUTES) {
        return GetLastError() == ERROR_FILE_NOT_FOUND;
    }
    HANDLE file = CreateFileA(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0U, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    DWORD read = 0;
    bool complete = pp_block_cache_size(path) == size;
    if (ReadFile(file, notes, (DWORD)size, &read, NULL) == FALSE || read != size) {
        complete = false;
    }
    (void)CloseHandle(file);
    return complete;
}

bool pp_kept_notes_write(const void *notes, size_t size) {
    char path[PP_BLOCK_CACHE_PATH_MAX];
    if (!pp_beside_program(PP_NOTES_FILE, path)) {
        return false;
    }
    HANDLE file = CreateFileA(path, GENERIC_WRITE, 0U, NULL, CREATE_ALWAYS, 0U, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    DWORD written = 0;
    bool complete = true;
    if (WriteFile(file, notes, (DWORD)size, &written, NULL) == FALSE || written != size) {
        complete = false;
    }
    if (CloseHandle(file) == FALSE) {
        complete = false;
    }
    return complete;
}
