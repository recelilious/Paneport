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

// The index holds at least 100 bytes for each block, and the start of a process alone runs hundreds
// of blocks.
#define PP_KEPT_INDEX_MIN ((uint64_t)16384)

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
    // Makes an empty file when there is none. The last error would tell the two apart, but a file
    // that FEX fails to open while it compiles changes that of a 64-bit program.
    HANDLE file = CreateFileA(path, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_ALWAYS, 0U, NULL);
    if (file == INVALID_HANDLE_VALUE) {
        return false;
    }
    const DWORD found = GetFileSize(file, NULL);
    DWORD read = 0;
    bool complete = found == 0U;
    if (found == size && ReadFile(file, notes, (DWORD)size, &read, NULL) != FALSE) {
        complete = read == size;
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

const char *pp_kept_cache_argument(int *argc, char *const *argv) {
    if (*argc < 3 || strcmp(argv[*argc - 2], "--kept") != 0) {
        return NULL;
    }
    *argc -= 2;
    return argv[*argc + 1];
}

bool pp_kept_cache_begin(struct pp_test_run *run, const char *folder, struct pp_kept_cache *cache) {
    if (folder == NULL) {
        return false;
    }
    if (!pp_test_check(run, pp_kept_notes_read(&cache->notes, sizeof cache->notes),
                       "cache: the notes of the run before") ||
        !pp_test_check(run, pp_block_cache_find(folder, &cache->files),
                       "cache: FEX has its files in the folder")) {
        return false;
    }
    cache->index_at_start = pp_block_cache_size(cache->files.index);
    (void)pp_test_check(run, cache->index_at_start >= cache->notes.index_size,
                        "cache: what the run before left is still there");
    return true;
}

void pp_kept_cache_end(struct pp_test_run *run, struct pp_kept_cache *cache) {
    (void)pp_test_check(run, pp_block_cache_settle(&cache->files),
                        "cache: FEX writes its blocks within a minute");
    const uint64_t index = pp_block_cache_size(cache->files.index);
    const uint64_t grown = index - cache->index_at_start;
    // The prefix of the first run is fresh, so that all of the index is from this run. How much of
    // it FEX writes before the program reads its size depends on timing.
    bool right = index >= PP_KEPT_INDEX_MIN;
    if (cache->notes.runs != 0U) {
        right = grown < cache->notes.index_size / 2U;
    }
    if (!pp_test_check(run, right,
                       "cache: the first run fills it, and a later one finds its blocks there")) {
        pp_test_line(run, "cache: the index had %llu bytes and has %llu",
                     (unsigned long long)cache->index_at_start, (unsigned long long)index);
    }
    cache->notes.runs++;
    cache->notes.index_size = (uint32_t)index;
    (void)pp_test_check(run, pp_kept_notes_write(&cache->notes, sizeof cache->notes),
                        "cache: the notes for the next run");
}
