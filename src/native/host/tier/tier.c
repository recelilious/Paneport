// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "tier.h"

#include <errno.h>
#include <fcntl.h>
#include <limits.h>
#include <pthread.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdio.h>
#include <stdlib.h>
#include <sys/mman.h>
#include <sys/stat.h>
#include <sys/statvfs.h>
#include <unistd.h>

#include "error.h"
#include "platform.h"
#include "signals/signals.h"

// What st_blocks counts in.
#define PP_TIER_STAT_BLOCK_BYTES UINT64_C(512)
#define PP_TIER_FIRST_CAPACITY 64U

// A run of pages of one commit. A commit is one run until a part of its middle is given back.
typedef struct pp_tier_run_t {
    uint64_t start;
    uint64_t size;
    uint64_t file_offset;
    uint64_t reservation; // The commit's guest reservation, which its runs share.
} pp_tier_run_t;

static struct {
    pthread_mutex_t mutex;
    bool open;
    int file;
    uint64_t page_bytes;
    uint64_t free_space_reserve_bytes;
    // Offsets are never used twice, so a new commit reads zeros whether or not the blocks of an
    // old one could be freed. The file is sparse, so its length costs nothing.
    uint64_t next_offset;
    pp_tier_run_t *runs;
    size_t run_count;
    size_t run_capacity;
    pp_tier_stats_t stats;
} s_tier = {.mutex = PTHREAD_MUTEX_INITIALIZER, .file = -1};

static void *as_pointer(uint64_t address) {
    return (void *)(uintptr_t)address; // NOLINT(performance-no-int-to-ptr): guest addresses
}

static uint64_t allocated_bytes_locked(void) {
    struct stat status;
    if (fstat(s_tier.file, &status) != 0 || status.st_blocks < 0) {
        return 0U;
    }
    return (uint64_t)status.st_blocks * PP_TIER_STAT_BLOCK_BYTES;
}

pp_status_t pp_tier_open(const char *directory, uint64_t free_space_reserve_bytes) {
    char path[PATH_MAX];
    if (directory == NULL) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "The memory tier needs a directory.");
    }
    const int length = snprintf(path, sizeof path, "%s/memory-tier.XXXXXX", directory);
    if (length < 0 || (size_t)length >= sizeof path) {
        return pp_error_set(PP_E_INVALID_ARGUMENT, "The path of the memory tier is too long.");
    }
    const long page_bytes = sysconf(_SC_PAGESIZE);

    (void)pthread_mutex_lock(&s_tier.mutex);
    if (s_tier.open) {
        (void)pthread_mutex_unlock(&s_tier.mutex);
        return pp_error_set(PP_E_ALREADY_INITIALIZED, "The memory tier is open already.");
    }
    const int file = mkstemp(path);
    if (file < 0) {
        const int error = errno;
        (void)pthread_mutex_unlock(&s_tier.mutex);
        return pp_error_set(PP_E_IO, "The memory tier's file cannot be created (errno %d).", error);
    }
    if (unlink(path) != 0 || fcntl(file, F_SETFD, FD_CLOEXEC) != 0 || page_bytes <= 0) {
        const int error = errno;
        (void)close(file);
        (void)pthread_mutex_unlock(&s_tier.mutex);
        return pp_error_set(PP_E_IO, "The memory tier's file cannot be prepared (errno %d).",
                            error);
    }
    s_tier.open = true;
    s_tier.file = file;
    s_tier.page_bytes = (uint64_t)page_bytes;
    s_tier.free_space_reserve_bytes = free_space_reserve_bytes;
    s_tier.next_offset = 0U;
    s_tier.stats = (pp_tier_stats_t){0};
    (void)pthread_mutex_unlock(&s_tier.mutex);
    return PP_OK;
}

static bool valid_range_locked(uint64_t address, uint64_t size) {
    const uint64_t mask = s_tier.page_bytes - 1U;
    if (address == 0U || size == 0U || (address & mask) != 0U) {
        return false;
    }
    if ((size & mask) != 0U || address > UINT64_MAX - size) {
        return false;
    }
    return true;
}

static bool overlaps_locked(uint64_t address, uint64_t size) {
    for (size_t index = 0U; index < s_tier.run_count; index++) {
        const pp_tier_run_t *run = &s_tier.runs[index];
        if (run->start < address + size && address < run->start + run->size) {
            return true;
        }
    }
    return false;
}

// Makes room for one more run.
static bool reserve_run_locked(void) {
    if (s_tier.run_count < s_tier.run_capacity) {
        return true;
    }
    const size_t capacity =
        s_tier.run_capacity == 0U ? PP_TIER_FIRST_CAPACITY : s_tier.run_capacity * 2U;
    pp_tier_run_t *runs = realloc(s_tier.runs, capacity * sizeof *runs);
    if (runs == NULL) {
        return false;
    }
    s_tier.runs = runs;
    s_tier.run_capacity = capacity;
    return true;
}

// Whether the volume can take a commit of size bytes: what it has free must cover the commit,
// what earlier commits have not written yet, and the reserve. A write that finds the volume full
// would fault.
static bool has_room_locked(uint64_t size) {
    struct statvfs volume;
    if (fstatvfs(s_tier.file, &volume) != 0) {
        return false;
    }
    uint64_t available = (uint64_t)volume.f_bavail * (uint64_t)volume.f_frsize;
    const uint64_t allocated = allocated_bytes_locked();
    const uint64_t mapped = s_tier.stats.mapped_bytes;
    const uint64_t unwritten = mapped > allocated ? mapped - allocated : 0U;
    if (available < s_tier.free_space_reserve_bytes) {
        return false;
    }
    available -= s_tier.free_space_reserve_bytes;
    if (available < unwritten) {
        return false;
    }
    return size <= available - unwritten;
}

// Turns a range back into reserved memory that nothing can access.
static bool map_inaccessible(uint64_t address, uint64_t size) {
    return mmap(as_pointer(address), (size_t)size, PROT_NONE, MAP_PRIVATE | MAP_FIXED | MAP_ANON,
                -1, 0) != MAP_FAILED;
}

static pp_status_t map_locked(uint64_t address, uint64_t size) {
    if (!s_tier.open) {
        return pp_error_set(PP_E_NOT_INITIALIZED, "The memory tier is not open.");
    }
    if (!valid_range_locked(address, size) || size < PP_TIER_MIN_COMMIT_BYTES ||
        overlaps_locked(address, size)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "A commit of the memory tier needs a page-aligned range of at least "
                            "1 MiB that the tier does not back yet.");
    }
    if (s_tier.stats.commits >= PP_TIER_MAX_COMMITS || !has_room_locked(size) ||
        !reserve_run_locked()) {
        s_tier.stats.refused++;
        return pp_error_set(PP_E_OUT_OF_MEMORY, "The memory tier has no room for the commit.");
    }
    const uint64_t offset = s_tier.next_offset;
    if (offset > (uint64_t)INT64_MAX - size ||
        ftruncate(s_tier.file, (off_t)(offset + size)) != 0) {
        return pp_error_set(PP_E_IO, "The memory tier's file cannot grow (errno %d).", errno);
    }
    uint64_t reservation = 0U;
    const pp_status_t registered = pp_signals_add_reservation(address, size, &reservation);
    if (registered != PP_OK) {
        return registered;
    }
    if (mmap(as_pointer(address), (size_t)size, PROT_READ | PROT_WRITE, MAP_SHARED | MAP_FIXED,
             s_tier.file, (off_t)offset) == MAP_FAILED) {
        const int error = errno;
        // A failed MAP_FIXED may have taken the old mapping away, so reserve the range again.
        (void)map_inaccessible(address, size);
        (void)pp_signals_remove_reservation(reservation);
        return pp_error_set(PP_E_SYSTEM, "The memory tier cannot map a commit (errno %d).", error);
    }
    s_tier.next_offset = offset + size;
    s_tier.runs[s_tier.run_count++] = (pp_tier_run_t){
        .start = address, .size = size, .file_offset = offset, .reservation = reservation};
    s_tier.stats.commits++;
    s_tier.stats.mapped_bytes += size;
    if (s_tier.stats.mapped_bytes > s_tier.stats.peak_mapped_bytes) {
        s_tier.stats.peak_mapped_bytes = s_tier.stats.mapped_bytes;
    }
    return PP_OK;
}

pp_status_t pp_tier_map(uint64_t address, uint64_t size) {
    (void)pthread_mutex_lock(&s_tier.mutex);
    const pp_status_t status = map_locked(address, size);
    (void)pthread_mutex_unlock(&s_tier.mutex);
    return status;
}

// Ends a commit whose last run went.
static void end_commit_if_gone_locked(uint64_t reservation) {
    for (size_t index = 0U; index < s_tier.run_count; index++) {
        if (s_tier.runs[index].reservation == reservation) {
            return;
        }
    }
    (void)pp_signals_remove_reservation(reservation);
    s_tier.stats.commits--;
}

// Gives back [low, high) of the run at index, which holds it. Returns whether the run is gone,
// so that another one has its index now.
static bool cut_run_locked(size_t index, uint64_t low, uint64_t high) {
    const pp_tier_run_t run = s_tier.runs[index];
    if (!pp_platform_punch_hole(s_tier.file, run.file_offset + (low - run.start), high - low)) {
        s_tier.stats.punch_failures++;
    }
    s_tier.stats.mapped_bytes -= high - low;

    const uint64_t head = low - run.start;
    const uint64_t tail = run.start + run.size - high;
    const pp_tier_run_t rest = {.start = high,
                                .size = tail,
                                .file_offset = run.file_offset + (high - run.start),
                                .reservation = run.reservation};
    if (head != 0U) {
        s_tier.runs[index].size = head;
        if (tail != 0U) {
            // pp_tier_unmap made room: only a range inside one run splits it.
            s_tier.runs[s_tier.run_count++] = rest;
        }
        return false;
    }
    if (tail != 0U) {
        s_tier.runs[index] = rest;
        return false;
    }
    s_tier.runs[index] = s_tier.runs[--s_tier.run_count];
    end_commit_if_gone_locked(run.reservation);
    return true;
}

static pp_status_t unmap_locked(uint64_t address, uint64_t size) {
    const uint64_t end = address + size;
    size_t index = 0U;
    while (index < s_tier.run_count) {
        const pp_tier_run_t *run = &s_tier.runs[index];
        const uint64_t low = run->start > address ? run->start : address;
        const uint64_t high = run->start + run->size < end ? run->start + run->size : end;
        if (low >= high) {
            index++;
            continue;
        }
        // The pages leave the file's mapping before their blocks are freed.
        if (!map_inaccessible(low, high - low)) {
            return pp_error_set(PP_E_SYSTEM, "The memory tier cannot unmap pages (errno %d).",
                                errno);
        }
        if (!cut_run_locked(index, low, high)) {
            index++;
        }
    }
    return PP_OK;
}

pp_status_t pp_tier_unmap(uint64_t address, uint64_t size) {
    pp_status_t status = PP_OK;
    (void)pthread_mutex_lock(&s_tier.mutex);
    if (!s_tier.open) {
        status = pp_error_set(PP_E_NOT_INITIALIZED, "The memory tier is not open.");
    } else if (!valid_range_locked(address, size)) {
        status = pp_error_set(PP_E_INVALID_ARGUMENT,
                              "The memory tier gives back page-aligned ranges only.");
    } else if (!reserve_run_locked()) {
        status = pp_error_set(PP_E_OUT_OF_MEMORY, "The memory tier's table cannot grow.");
    } else {
        status = unmap_locked(address, size);
    }
    (void)pthread_mutex_unlock(&s_tier.mutex);
    return status;
}

void pp_tier_close(void) {
    (void)pthread_mutex_lock(&s_tier.mutex);
    if (s_tier.open) {
        // The runs go from the last one, so none moves and none splits.
        while (s_tier.run_count > 0U) {
            const pp_tier_run_t run = s_tier.runs[s_tier.run_count - 1U];
            (void)map_inaccessible(run.start, run.size);
            (void)cut_run_locked(s_tier.run_count - 1U, run.start, run.start + run.size);
        }
        free(s_tier.runs);
        s_tier.runs = NULL;
        s_tier.run_capacity = 0U;
        (void)close(s_tier.file);
        s_tier.file = -1;
        s_tier.open = false;
        s_tier.stats = (pp_tier_stats_t){0};
    }
    (void)pthread_mutex_unlock(&s_tier.mutex);
}

void pp_tier_read_stats(pp_tier_stats_t *stats) {
    (void)pthread_mutex_lock(&s_tier.mutex);
    *stats = s_tier.stats;
    if (s_tier.open) {
        stats->mappings = (uint32_t)s_tier.run_count;
        stats->allocated_bytes = allocated_bytes_locked();
    }
    (void)pthread_mutex_unlock(&s_tier.mutex);
}
