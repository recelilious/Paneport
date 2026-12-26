// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "address_space.h"

#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include <mach/mach.h>
#include <mach/vm_map.h>

#ifdef PANEPORT_TEST_BUILD
#include <stdarg.h>
#include <string.h>

#include <dlfcn.h>
#include <mach-o/dyld.h>
#include <mach-o/loader.h>
#include <unistd.h>

#include "event_thread.h"
#include "host_state.h"
#include "jit/jit_machine.h"
#include "jit/jit_map.h"
#include "jit/jit_provider.h"
#include "log.h"
#endif

// The reserved range: a process-wide singleton (C-0010 section 3), written once by the first
// call of pp_address_space_reserve_early and read by the session's start.
static atomic_flag s_reserve_called = ATOMIC_FLAG_INIT;
static _Atomic(uint64_t) s_reserved_size;

void pp_address_space_reserve_early(void) {
    if (atomic_flag_test_and_set(&s_reserve_called)) {
        return;
    }
    for (uint64_t size = PP_ADDRESS_EXE_SIZE; size >= PP_ADDRESS_EXE_MIN_SIZE;
         size -= PP_ADDRESS_EXE_MIN_SIZE) {
        // A fixed mapping that replaces nothing: it fails when any page of the range is taken.
        // Its maximum protection is read and write: the fork replaces the range with the
        // mapping of its image, and native code never lives here (it goes to the pool), so the
        // range can never become executable, nor writable and executable at once.
        vm_address_t address = (vm_address_t)PP_ADDRESS_EXE_BASE;
        const kern_return_t result = vm_map(
            mach_task_self(), &address, (vm_size_t)size, 0U, VM_FLAGS_FIXED, MEMORY_OBJECT_NULL, 0U,
            FALSE, VM_PROT_NONE, VM_PROT_READ | VM_PROT_WRITE, VM_INHERIT_NONE);
        if (result == KERN_SUCCESS) {
            atomic_store(&s_reserved_size, size);
            return;
        }
    }
}

bool pp_address_space_reservation(uint64_t *address, uint64_t *size) {
    const uint64_t reserved = atomic_load(&s_reserved_size);
    *address = reserved == 0U ? 0U : PP_ADDRESS_EXE_BASE;
    *size = reserved;
    return reserved != 0U;
}

#ifdef PANEPORT_TEST_BUILD

// Where the page zero of a 64-bit process ends: nothing is mapped below, and nothing can be.
#define PP_ADDRESS_LOW_END (UINT64_C(4) * 1024U * 1024U * 1024U)

// The range in which the kernel maps the pages that it shares with every process, below
// 64 GiB: their executable part counts as shared memory.
#define PP_ADDRESS_KERNEL_SHARED_START (UINT64_C(63) * 1024U * 1024U * 1024U)
#define PP_ADDRESS_KERNEL_SHARED_END (UINT64_C(64) * 1024U * 1024U * 1024U)

// How deep the walk follows the maps that the system shares between processes.
#define PP_ADDRESS_WALK_DEPTH 16U

// What the tests set for the session: a process-wide singleton (C-0010 section 3).
static _Atomic(uint64_t) s_session_limit;
static _Atomic(uint64_t) s_session_budget;

void pp_address_space_set_session_limits(uint64_t limit, uint64_t budget) {
    atomic_store(&s_session_limit, limit);
    atomic_store(&s_session_budget, budget);
}

void pp_address_space_session_limits(uint64_t *limit, uint64_t *budget) {
    *limit = atomic_load(&s_session_limit);
    *budget = atomic_load(&s_session_budget);
}

// The bytes that two ranges share.
static uint64_t overlap(uint64_t start, uint64_t end, uint64_t other_start, uint64_t other_end) {
    const uint64_t low = start > other_start ? start : other_start;
    const uint64_t high = end < other_end ? end : other_end;
    return high > low ? high - low : 0U;
}

// The bytes of a range that the segments of one Mach-O image cover. The image's slide is the
// distance of its header from the address that its first mapped segment names.
static uint64_t image_overlap(const struct mach_header_64 *header, uint64_t start, uint64_t end) {
    if (header == NULL || header->magic != MH_MAGIC_64) {
        return 0U;
    }
    uint64_t covered = 0U;
    uint64_t slide = 0U;
    bool slide_known = false;
    const struct load_command *command = (const struct load_command *)(header + 1);
    for (uint32_t index = 0U; index < header->ncmds; index++) {
        if (command->cmd == LC_SEGMENT_64) {
            struct segment_command_64 segment;
            memcpy(&segment, command, sizeof segment);
            if (!slide_known && segment.fileoff == 0U && segment.filesize != 0U) {
                slide = (uint64_t)(uintptr_t)header - segment.vmaddr;
                slide_known = true;
            }
            if (slide_known && segment.vmsize != 0U) {
                const uint64_t base = segment.vmaddr + slide;
                covered += overlap(start, end, base, base + segment.vmsize);
            }
        }
        const void *next = (const char *)command + command->cmdsize;
        command = next;
    }
    return covered;
}

// The bytes of a range that the images cover that the system's loader lists.
static uint64_t images_overlap(uint64_t start, uint64_t end) {
    uint64_t covered = 0U;
    const uint32_t count = _dyld_image_count();
    for (uint32_t index = 0U; index < count; index++) {
        covered +=
            image_overlap((const struct mach_header_64 *)_dyld_get_image_header(index), start, end);
    }
    const uint64_t size = end - start;
    return covered < size ? covered : size;
}

// The bytes of a range that the execute views of the JIT code pool cover, and the bytes of those
// that lie in a view that keeps the debugger's maximum protection (an image region's).
typedef struct pool_bytes_t {
    uint64_t pool;
    uint64_t kept;
} pool_bytes_t;

static pool_bytes_t pool_overlap(const pp_jit_pool_region_t *regions, uint32_t count,
                                 uint64_t start, uint64_t end) {
    pool_bytes_t bytes = {0U, 0U};
    for (uint32_t index = 0U; index < count; index++) {
        const uint64_t covered = overlap(start, end, regions[index].exec_address,
                                         regions[index].exec_address + regions[index].size);
        bytes.pool += covered;
        bytes.kept += regions[index].view_max_kept ? covered : 0U;
    }
    return bytes;
}

// Counts the executable pages of one region by where they lie. pool is how many bytes of the
// region lie in an execute view of the pool.
static void count_executable(pp_address_map_t *map, uint64_t start, uint64_t size, bool shared,
                             int protection, int max_protection, uint64_t pool, uint64_t page_size,
                             uint32_t user_tag) {
    const uint64_t end = start + size;
    uint64_t rest = size - pool;
    uint64_t in_shared = 0U;
    uint64_t in_images = 0U;
    if (shared ||
        (start >= PP_ADDRESS_KERNEL_SHARED_START && end <= PP_ADDRESS_KERNEL_SHARED_END)) {
        in_shared = rest;
    } else {
        in_images = images_overlap(start, end);
        in_images = in_images < rest ? in_images : rest;
    }
    rest -= in_shared + in_images;
    map->exec_pages += size / page_size;
    map->exec_pages_pool += pool / page_size;
    map->exec_pages_shared += in_shared / page_size;
    map->exec_pages_images += in_images / page_size;
    map->exec_pages_other += rest / page_size;
    if (rest != 0U && map->first_other_size == 0U) {
        map->first_other_address = start;
        map->first_other_size = size;
    }
    // Every run, not only the first, goes into the evidence: one region's address says too
    // little about what maps executable memory outside the pool and the images.
    if (rest != 0U && map->other_runs < PP_ADDRESS_OTHER_RUNS) {
        map->other[map->other_runs].start = start;
        map->other[map->other_runs].size = size;
        map->other[map->other_runs].protection = (int32_t)protection;
        map->other[map->other_runs].max_protection = (int32_t)max_protection;
        map->other[map->other_runs].user_tag = user_tag;
        map->other_runs++;
    }
}

void pp_address_map_add_tagged_region(pp_address_map_t *map, uint64_t start, uint64_t size,
                                      bool shared, int protection, int max_protection,
                                      uint64_t pool, uint64_t kept, uint64_t page_size,
                                      uint32_t user_tag) {
    const bool writable = ((unsigned)protection & (unsigned)VM_PROT_WRITE) != 0U;
    const bool executable = ((unsigned)protection & (unsigned)VM_PROT_EXECUTE) != 0U;
    if (executable) {
        count_executable(map, start, size, shared, protection, max_protection, pool, page_size,
                         user_tag);
    }
    // C-0006 section 3 step 4: no mapping is writable and executable at once. The walk counts these
    // pages by their current protection, wherever they lie, the pool's execute views included,
    // because it is the only check that does not take the fork's word for it. The maximum
    // protection is no part of the rule (C-0012 section 3).
    if (writable && executable) {
        map->wx_pages += size / page_size;
        if (map->first_wx_size == 0U) {
            map->first_wx_address = start;
            map->first_wx_size = size;
        }
    }
    // The execute views of the pool's regions of generated code have their maximum protection
    // lowered (jit_map.c), and the fork lowers that of the image regions' pages as it gives them
    // to an image, so that nothing can make a page that runs code writable later. What this
    // counts is the executable pages that still have the write bit in their maximum, and the
    // part of them that lies in a view that keeps the debugger's maximum: the pages of the image
    // regions that no image has taken. A harness compares the two, and the difference, which is
    // the pages of a view that should have lost its maximum, must be none. It is a measure, no
    // failure by itself, as the current protection is what C-0012 section 3 counts.
    if (executable && ((unsigned)max_protection & (unsigned)VM_PROT_WRITE) != 0U) {
        map->pool_max_writable_pages += pool / page_size;
        map->pool_kept_max_writable_pages += kept / page_size;
    }
    // The data pages of an image in an image region are read-write in place, not executable,
    // and the fork lowers their maximum to read-write as well, so that they never run code again.
    // A page that is not executable now and whose maximum still allows it is one that the system
    // refused to lower, or that nobody did.
    if (!executable && ((unsigned)max_protection & (unsigned)VM_PROT_EXECUTE) != 0U) {
        map->pool_kept_data_max_exec_pages += kept / page_size;
    }
}

void pp_address_map_add_region(pp_address_map_t *map, uint64_t start, uint64_t size, bool shared,
                               int protection, int max_protection, uint64_t pool, uint64_t kept,
                               uint64_t page_size) {
    pp_address_map_add_tagged_region(map, start, size, shared, protection, max_protection, pool,
                                     kept, page_size, 0U);
}

// Counts the free addresses between the end of the last region and the start of this one.
static void count_free(pp_address_map_t *map, uint64_t from, uint64_t to, uint64_t limit) {
    const uint64_t free_bytes = overlap(from, to, PP_ADDRESS_LOW_END, limit);
    map->free_below_limit += free_bytes;
    if (free_bytes > map->largest_free_below_limit) {
        map->largest_free_below_limit = free_bytes;
    }
}

// A run of regions with the same protection and the same sharing, which the log names in one
// line.
typedef struct run_t {
    uint64_t start;
    uint64_t end;
    vm_prot_t protection;
    bool shared;
} run_t;

// Logs a line of the map. The walk's lines can outnumber the log queue, so it waits for room, as
// the runtime's diagnostics do, except on the main thread, which a callback may need, and on the
// event thread, which empties the queue: there a line is dropped when the queue is full.
__attribute__((format(printf, 1, 2))) static void log_map_line(const char *format, ...) {
    pp_log_entry_t entry;
    va_list arguments;
    va_start(arguments, format);
    pp_log_format(&entry, PP_LOG_INFO, format, arguments);
    va_end(arguments);
    if (pp_host_on_main_thread() || pp_event_thread_is_current()) {
        (void)pp_event_thread_post_log(&entry);
    } else {
        (void)pp_event_thread_post_log_waiting(&entry);
    }
}

static void log_run(const run_t *run) {
    if (run->end == run->start) {
        return;
    }
    log_map_line("address map: %012llx-%012llx %c%c%c %llu KiB%s", (unsigned long long)run->start,
                 (unsigned long long)run->end,
                 ((unsigned)run->protection & (unsigned)VM_PROT_READ) != 0U ? 'r' : '-',
                 ((unsigned)run->protection & (unsigned)VM_PROT_WRITE) != 0U ? 'w' : '-',
                 ((unsigned)run->protection & (unsigned)VM_PROT_EXECUTE) != 0U ? 'x' : '-',
                 (unsigned long long)((run->end - run->start) / 1024U),
                 run->shared ? " shared" : "");
}

// The file name of the image that holds an address, or "none"; the directories stay out of the
// log (C-0010 section 2: a path in the app's container holds identifiers).
static const char *image_name(uint64_t address) {
    Dl_info info;
    // dladdr only looks the address up; nothing reads through the pointer.
    const void *pointer = (const void *)(uintptr_t)address; // NOLINT(performance-no-int-to-ptr)
    if (dladdr(pointer, &info) == 0 || info.dli_fname == NULL) {
        return "none";
    }
    const char *slash = strrchr(info.dli_fname, '/');
    return slash == NULL ? info.dli_fname : slash + 1;
}

static char protection_letter(int protection, vm_prot_t bit, char letter) {
    return ((unsigned)protection & (unsigned)bit) != 0U ? letter : '-';
}

// One line for each kept run of executable pages that nothing explains, before the totals.
static void log_other_runs(const pp_address_map_t *map) {
    for (uint32_t index = 0U; index < map->other_runs; index++) {
        const int protection = (int)map->other[index].protection;
        const int maximum = (int)map->other[index].max_protection;
        log_map_line("address map other: %012llx-%012llx %c%c%c/%c%c%c %llu KiB tag %u image %s",
                     (unsigned long long)map->other[index].start,
                     (unsigned long long)(map->other[index].start + map->other[index].size),
                     protection_letter(protection, VM_PROT_READ, 'r'),
                     protection_letter(protection, VM_PROT_WRITE, 'w'),
                     protection_letter(protection, VM_PROT_EXECUTE, 'x'),
                     protection_letter(maximum, VM_PROT_READ, 'r'),
                     protection_letter(maximum, VM_PROT_WRITE, 'w'),
                     protection_letter(maximum, VM_PROT_EXECUTE, 'x'),
                     (unsigned long long)(map->other[index].size / 1024U),
                     (unsigned)map->other[index].user_tag, image_name(map->other[index].start));
    }
}

// Adds a region to the current run, or logs the run and starts another.
static void extend_run(run_t *run, uint64_t start, uint64_t size, vm_prot_t protection,
                       bool shared) {
    if (run->end == start && run->protection == protection && run->shared == shared &&
        run->end != run->start) {
        run->end = start + size;
        return;
    }
    log_run(run);
    run->start = start;
    run->end = start + size;
    run->protection = protection;
    run->shared = shared;
}

bool pp_address_map_walk(uint64_t limit, bool log_regions, pp_address_map_t *map) {
    memset(map, 0, sizeof *map);
    task_vm_info_data_t task;
    mach_msg_type_number_t task_count = TASK_VM_INFO_COUNT;
    memset(&task, 0, sizeof task);
    if (task_info(mach_task_self(), TASK_VM_INFO, (task_info_t)&task, &task_count) ==
        KERN_SUCCESS) {
        map->max_address = task.max_address;
    }
    const uint64_t free_limit = limit != 0U ? limit : map->max_address;
    const uint64_t page_size = (uint64_t)getpagesize();
    // The pool's views, copied once: the caller walks when the session is quiet, so they do not
    // change. The registry's own capacity: a diagnostic plan registers more regions than a
    // session's.
    pp_jit_pool_region_t pool_regions[PP_JIT_REGISTRY_REGIONS];
    uint32_t pool_count = 0U;
    pp_jit_pool_copy(pool_regions, PP_JIT_REGISTRY_REGIONS, &pool_count);
    pool_count = pool_count < PP_JIT_REGISTRY_REGIONS ? pool_count : PP_JIT_REGISTRY_REGIONS;
    run_t run = {0U, 0U, VM_PROT_NONE, false};
    uint64_t last_end = 0U;
    vm_address_t address = 0U;
    for (;;) {
        vm_size_t size = 0U;
        natural_t depth = PP_ADDRESS_WALK_DEPTH;
        struct vm_region_submap_info_64 info;
        mach_msg_type_number_t count = VM_REGION_SUBMAP_INFO_COUNT_64;
        const kern_return_t result = vm_region_recurse_64(mach_task_self(), &address, &size, &depth,
                                                          (vm_region_recurse_info_t)&info, &count);
        if (result != KERN_SUCCESS) {
            // The walk is over when no region lies at or above the address.
            if (result != KERN_INVALID_ADDRESS) {
                return false;
            }
            break;
        }
        const uint64_t start = (uint64_t)address;
        const bool shared = depth != 0U;
        map->regions++;
        count_free(map, last_end, start, free_limit);
        // The bytes in the pool's execute views, and in the view that keeps its maximum, for every
        // region: the pages of that view that are not executable are the data of an image.
        const pool_bytes_t pool =
            pool_overlap(pool_regions, pool_count, start, start + (uint64_t)size);
        pp_address_map_add_tagged_region(map, start, (uint64_t)size, shared, (int)info.protection,
                                         (int)info.max_protection, pool.pool, pool.kept, page_size,
                                         (uint32_t)info.user_tag);
        if (log_regions) {
            extend_run(&run, start, (uint64_t)size, info.protection, shared);
        }
        last_end = start + (uint64_t)size;
        address += size;
    }
    map->highest_end = last_end;
    count_free(map, last_end, free_limit, free_limit);
    if (log_regions) {
        log_run(&run);
        log_other_runs(map);
        log_map_line(
            "address map: max_address %llx highest_end %llx regions %llu "
            "free_below_limit %llu largest_free %llu exec_pages %llu pool %llu "
            "images %llu shared %llu other %llu wx %llu pool_max_writable %llu "
            "pool_kept_max_writable %llu pool_kept_data_max_exec %llu",
            (unsigned long long)map->max_address, (unsigned long long)map->highest_end,
            (unsigned long long)map->regions, (unsigned long long)map->free_below_limit,
            (unsigned long long)map->largest_free_below_limit, (unsigned long long)map->exec_pages,
            (unsigned long long)map->exec_pages_pool, (unsigned long long)map->exec_pages_images,
            (unsigned long long)map->exec_pages_shared, (unsigned long long)map->exec_pages_other,
            (unsigned long long)map->wx_pages, (unsigned long long)map->pool_max_writable_pages,
            (unsigned long long)map->pool_kept_max_writable_pages,
            (unsigned long long)map->pool_kept_data_max_exec_pages);
    }
    return true;
}

#endif // PANEPORT_TEST_BUILD
