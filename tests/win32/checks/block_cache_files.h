// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The files of FEX's cache of translated blocks, for the programs whose cases run them more than
// once in one prefix with FEX_DISKCACHE=1 (stage L6): where the files are, how large they are,
// when FEX has written what it has to write, and the notes that a run leaves for the next one.
// FEX keeps one pair of files for each set of its options, "RWCacheDB_<digits>.foz" with the
// blocks and "RWCacheDB_<digits>_idx.foz" with their index, in a sub-folder named after the
// processor and the build of FEX. It deletes every other sub-folder, so the folder that
// FEX_DISKCACHEPATH names holds nothing else. The program gets it as an argument.

#ifndef PP_BLOCK_CACHE_FILES_H
#define PP_BLOCK_CACHE_FILES_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "test_output.h"

#define PP_BLOCK_CACHE_PATH_MAX 260

// The paths of the two files.
struct pp_block_cache {
    char data[PP_BLOCK_CACHE_PATH_MAX];
    char index[PP_BLOCK_CACHE_PATH_MAX];
};

// Finds the pair of files below folder, which has no backslash at its end. Returns whether there
// is one and no second.
bool pp_block_cache_find(const char *folder, struct pp_block_cache *cache);

// The size of a file, or 0 for one that cannot be read.
uint64_t pp_block_cache_size(const char *file);

// Waits until FEX has written every block that it has to write: a thread of FEX's own writes
// them, and what still waits when the process ends is lost. Returns false when the files still
// grow after a minute.
bool pp_block_cache_settle(const struct pp_block_cache *cache);

// Reads the notes that the run before left in a file beside the program, or fills them with
// zeros when there is no such file or an empty one, as in the first run. Returns false when there
// is a file of another size.
bool pp_kept_notes_read(void *notes, size_t size);

// Writes the notes for the next run, and returns whether that worked.
bool pp_kept_notes_write(const void *notes, size_t size);

// Puts the path of a file beside the program into path, and returns whether it fits.
bool pp_beside_program(const char *name, char path[PP_BLOCK_CACHE_PATH_MAX]);

// For a program that has its own checks and runs twice with the cache. Without a look at the
// cache, such a case would also pass when FEX had lost it and compiled everything again.
struct pp_kept_cache {
    struct pp_block_cache files;
    uint64_t index_at_start;
    struct {
        uint32_t runs;
        uint32_t index_size;
    } notes;
};

// Takes "--kept <folder>" off the end of the arguments, and returns the folder, or NULL when the
// arguments do not end in it.
const char *pp_kept_cache_argument(int *argc, char *const *argv);

// Called before the program's checks. Without a folder it does nothing and returns false. In a
// later run the cache must still hold what the run before left in it.
bool pp_kept_cache_begin(struct pp_test_run *run, const char *folder, struct pp_kept_cache *cache);

// Called after the program's checks when pp_kept_cache_begin returned true. The first run must
// have filled the cache, and a later run must have found most of its blocks there.
void pp_kept_cache_end(struct pp_test_run *run, struct pp_kept_cache *cache);

#endif
