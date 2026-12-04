// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The shader cache folder of a case with "shader_cache": one temporary folder that every run of
// the case gives its session as shader_cache_folder, which the harness deletes afterwards, and
// the check that the later runs found the entries of the first. DXMT keeps the cache in an SQLite
// database with a write-ahead log. A run that found its entries writes nothing, so the database
// and the log keep their sizes and modification times. SQLite's shared memory file (-shm) and an
// empty log (-wal) come and go with each connection, so they are not listed. Every function here
// runs on the harness's only thread.

#ifndef PP_HARNESS_SHADER_CACHE_H
#define PP_HARNESS_SHADER_CACHE_H

#include <stdbool.h>
#include <stddef.h>
#include <sys/types.h>
#include <time.h>

// One file of the folder: its path below the folder, its size and its modification time.
typedef struct pp_shader_cache_file_t {
    char *path;
    off_t size;
    struct timespec modified;
} pp_shader_cache_file_t;

// What a folder held at one time: its regular files without those that SQLite makes for a
// connection, sorted by path.
typedef struct pp_shader_cache_t {
    pp_shader_cache_file_t *files;
    size_t count;
} pp_shader_cache_t;

// Makes a new, empty folder with a name of its own below the system's temporary folder (TMPDIR,
// else /tmp) and writes its absolute path into path. On failure it writes a message into error.
bool pp_shader_cache_make(char *path, size_t path_size, char *error, size_t error_size);

// Lists the regular files below folder, which is read without following symbolic links. The
// caller frees the result with pp_shader_cache_free. On failure it writes a message into error
// and leaves nothing to free.
bool pp_shader_cache_read(const char *folder, pp_shader_cache_t *result, char *error,
                          size_t error_size);

void pp_shader_cache_free(pp_shader_cache_t *value);

// Whether at least one of the files of the folder holds a compiled Metal library, by the four
// bytes "MTLB" at its start: a database without entries holds none.
bool pp_shader_cache_has_library(const char *folder, const pp_shader_cache_t *value);

// Whether later holds the files of first, each with its size and modification time, and no other.
// When it does not, it writes a message that names the first difference into message.
bool pp_shader_cache_same(const pp_shader_cache_t *first, const pp_shader_cache_t *later,
                          char *message, size_t message_size);

#endif
