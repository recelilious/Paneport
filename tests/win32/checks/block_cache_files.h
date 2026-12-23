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
// zeros when there is no such file, as in the first run. Returns false when there is a file of
// another size.
bool pp_kept_notes_read(void *notes, size_t size);

// Writes the notes for the next run, and returns whether that worked.
bool pp_kept_notes_write(const void *notes, size_t size);

// Puts the path of a file beside the program into path, and returns whether it fits.
bool pp_beside_program(const char *name, char path[PP_BLOCK_CACHE_PATH_MAX]);

#endif
