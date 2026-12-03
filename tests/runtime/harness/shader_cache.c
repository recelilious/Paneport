// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "shader_cache.h"

#include <dirent.h>
#include <errno.h>
#include <limits.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

// The deepest folder that the listing enters, and the most files that it lists.
#define PP_SHADER_CACHE_DEPTH 16U
#define PP_SHADER_CACHE_FILES 100000U

#ifdef __APPLE__
#define PP_MODIFIED(status) ((status)->st_mtimespec)
#else
#define PP_MODIFIED(status) ((status)->st_mtim)
#endif

static void describe(char *error, size_t error_size, const char *what, const char *path) {
    char reason[128] = "unknown error";
    (void)strerror_r(errno, reason, sizeof reason);
    (void)snprintf(error, error_size, "cannot %s %s: %s", what, path, reason);
}

bool pp_shader_cache_make(char *path, size_t path_size, char *error, size_t error_size) {
    const char *base = getenv("TMPDIR"); // NOLINT(concurrency-mt-unsafe)
    if (base == NULL || base[0] != '/') {
        base = "/tmp";
    }
    const int length = snprintf(path, path_size, "%s/paneport-shader-cache-XXXXXX", base);
    if (length <= 0 || (size_t)length >= path_size) {
        (void)snprintf(error, error_size, "the temporary folder's path is too long");
        return false;
    }
    if (mkdtemp(path) == NULL) {
        describe(error, error_size, "make a folder in", base);
        return false;
    }
    return true;
}

static bool add_file(pp_shader_cache_t *result, const char *path, const struct stat *status,
                     char *error, size_t error_size) {
    if (result->count == PP_SHADER_CACHE_FILES) {
        (void)snprintf(error, error_size, "the shader cache holds more than %u files",
                       PP_SHADER_CACHE_FILES);
        return false;
    }
    pp_shader_cache_file_t *grown =
        realloc((void *)result->files, (result->count + 1U) * sizeof *result->files);
    char *copy = strdup(path);
    if (grown == NULL || copy == NULL) {
        result->files = grown == NULL ? result->files : grown;
        free(copy);
        (void)snprintf(error, error_size, "out of memory");
        return false;
    }
    result->files = grown;
    result->files[result->count] = (pp_shader_cache_file_t){
        .path = copy, .size = status->st_size, .modified = PP_MODIFIED(status)};
    result->count++;
    return true;
}

static bool ends_with(const char *text, const char *end) {
    const size_t length = strlen(text);
    const size_t end_length = strlen(end);
    return length >= end_length && strcmp(text + length - end_length, end) == 0;
}

// Whether the file is one that SQLite makes for a connection and that holds no entry.
static bool is_connection_file(const char *name, const struct stat *status) {
    return ends_with(name, "-shm") || (ends_with(name, "-wal") && status->st_size == 0);
}

// Lists the folder at base, whose part below the cache is relative, into result.
static bool walk(const char *base, const char *relative, unsigned depth, pp_shader_cache_t *result,
                 char *error, size_t error_size) {
    char folder[PATH_MAX];
    const int length =
        snprintf(folder, sizeof folder, "%s%s%s", base, relative[0] == '\0' ? "" : "/", relative);
    if (length <= 0 || (size_t)length >= sizeof folder || depth > PP_SHADER_CACHE_DEPTH) {
        (void)snprintf(error, error_size, "the shader cache's paths are too long or too deep");
        return false;
    }
    DIR *directory = opendir(folder);
    if (directory == NULL) {
        describe(error, error_size, "open", folder);
        return false;
    }
    bool listed = true;
    // The harness has one thread, so readdir's static state is no concern.
    for (struct dirent *entry = readdir(directory);             // NOLINT(concurrency-mt-unsafe)
         listed && entry != NULL; entry = readdir(directory)) { // NOLINT(concurrency-mt-unsafe)
        if (strcmp(entry->d_name, ".") == 0 || strcmp(entry->d_name, "..") == 0) {
            continue;
        }
        char entry_relative[PATH_MAX];
        char entry_path[PATH_MAX];
        const int first = snprintf(entry_relative, sizeof entry_relative, "%s%s%s", relative,
                                   relative[0] == '\0' ? "" : "/", entry->d_name);
        const int second = snprintf(entry_path, sizeof entry_path, "%s/%s", base, entry_relative);
        struct stat status;
        if (first <= 0 || (size_t)first >= sizeof entry_relative || second <= 0 ||
            (size_t)second >= sizeof entry_path) {
            (void)snprintf(error, error_size, "the shader cache's paths are too long");
            listed = false;
        } else if (lstat(entry_path, &status) != 0) {
            describe(error, error_size, "read", entry_path);
            listed = false;
        } else if (S_ISDIR(status.st_mode)) {
            listed = walk(base, entry_relative, depth + 1U, result, error, error_size);
        } else if (S_ISREG(status.st_mode) && !is_connection_file(entry->d_name, &status)) {
            listed = add_file(result, entry_relative, &status, error, error_size);
        }
    }
    (void)closedir(directory);
    return listed;
}

static int by_path(const void *left, const void *right) {
    const pp_shader_cache_file_t *first = left;
    const pp_shader_cache_file_t *second = right;
    return strcmp(first->path, second->path);
}

bool pp_shader_cache_read(const char *folder, pp_shader_cache_t *result, char *error,
                          size_t error_size) {
    memset(result, 0, sizeof *result);
    if (!walk(folder, "", 0U, result, error, error_size)) {
        pp_shader_cache_free(result);
        return false;
    }
    if (result->count > 1U) {
        qsort(result->files, result->count, sizeof *result->files, by_path);
    }
    return true;
}

void pp_shader_cache_free(pp_shader_cache_t *value) {
    for (size_t index = 0; index < value->count; index++) {
        free(value->files[index].path);
    }
    free((void *)value->files);
    memset(value, 0, sizeof *value);
}

// Whether the file holds the four bytes that start a compiled Metal library.
static bool holds_library(const char *path) {
    static const char k_magic[4] = {'M', 'T', 'L', 'B'};
    FILE *file = fopen(path, "rb");
    if (file == NULL) {
        return false;
    }
    size_t matched = 0;
    int byte = getc(file);
    while (byte != EOF && matched < sizeof k_magic) {
        if (byte == k_magic[matched]) {
            matched++;
        } else {
            matched = byte == k_magic[0] ? 1U : 0U;
        }
        byte = getc(file);
    }
    (void)fclose(file);
    return matched == sizeof k_magic;
}

bool pp_shader_cache_has_library(const char *folder, const pp_shader_cache_t *value) {
    for (size_t index = 0; index < value->count; index++) {
        char path[PATH_MAX];
        const int length = snprintf(path, sizeof path, "%s/%s", folder, value->files[index].path);
        if (length > 0 && (size_t)length < sizeof path && holds_library(path)) {
            return true;
        }
    }
    return false;
}

bool pp_shader_cache_same(const pp_shader_cache_t *first, const pp_shader_cache_t *later,
                          char *message, size_t message_size) {
    size_t left = 0;
    size_t right = 0;
    while (left < first->count || right < later->count) {
        const int order = left == first->count ? 1
                          : right == later->count
                              ? -1
                              : strcmp(first->files[left].path, later->files[right].path);
        if (order < 0) {
            (void)snprintf(message, message_size, "the run removed the shader cache file %s",
                           first->files[left].path);
            return false;
        }
        if (order > 0) {
            (void)snprintf(message, message_size, "the run added the shader cache file %s",
                           later->files[right].path);
            return false;
        }
        const pp_shader_cache_file_t *was = &first->files[left];
        const pp_shader_cache_file_t *now = &later->files[right];
        if (was->size != now->size || was->modified.tv_sec != now->modified.tv_sec ||
            was->modified.tv_nsec != now->modified.tv_nsec) {
            (void)snprintf(message, message_size,
                           "the run changed the shader cache file %s: %lld bytes at %lld.%09ld, "
                           "then %lld bytes at %lld.%09ld",
                           was->path, (long long)was->size, (long long)was->modified.tv_sec,
                           was->modified.tv_nsec, (long long)now->size,
                           (long long)now->modified.tv_sec, now->modified.tv_nsec);
            return false;
        }
        left++;
        right++;
    }
    return true;
}
