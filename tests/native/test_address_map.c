// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The address map walk of the test builds (src/native/host/address_space.h), which the runtime
// harness uses as the check that does not rely on the fork's own counters (R53NATIVE-1). No page
// may be writable and executable at once by its current protection, in the pool's execute views
// or anywhere else (C-0012 section 3). The executable pages of a view that keep the write bit in
// their maximum protection are counted apart, as a measure: the image region has such pages until
// an image takes them, and no other region may have them. The walk does not take a planted
// region of the first kind for pool memory. The cases plant regions that no healthy session
// maps: first to the function that counts a region, with exact numbers, then to a real walk.

#include <mach/mach.h>
#include <mach/vm_map.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <sys/mman.h>
#include <unistd.h>

#include "address_space.h"
#include "log.h"
#include "pp_check.h"
#include "test_support.h"

#define PAGE UINT64_C(16384)
#define READ_EXECUTE ((int)(VM_PROT_READ | VM_PROT_EXECUTE))
#define READ_WRITE ((int)(VM_PROT_READ | VM_PROT_WRITE))
#define ALL ((int)(VM_PROT_READ | VM_PROT_WRITE | VM_PROT_EXECUTE))

// An address that no region of the test claims, and that is neither in the kernel's shared
// pages nor in an image.
#define PLANTED UINT64_C(0x2f0000000)

static void writable_executable_pages_are_counted(void) {
    pp_address_map_t map = {0};
    pp_address_map_add_region(&map, PLANTED, 4U * PAGE, false, ALL, ALL, 0U, PAGE);
    PP_CHECK_EQUAL(map.wx_pages, 4U);
    PP_CHECK_EQUAL(map.first_wx_address, PLANTED);
    PP_CHECK_EQUAL(map.first_wx_size, 4U * PAGE);

    // A page of the pool's execute view that is writable and executable passes as pool in the
    // counts of executable pages, which is how the walk used to miss it, and is still counted.
    pp_address_map_t pooled = {0};
    pp_address_map_add_region(&pooled, PLANTED, 4U * PAGE, false, ALL, ALL, 4U * PAGE, PAGE);
    PP_CHECK_EQUAL(pooled.exec_pages_pool, 4U);
    PP_CHECK_EQUAL(pooled.exec_pages_other, 0U);
    PP_CHECK_EQUAL(pooled.wx_pages, 4U);

    // Executable but not writable, writable but not executable, and neither, are not counted.
    pp_address_map_t healthy = {0};
    pp_address_map_add_region(&healthy, PLANTED, 4U * PAGE, false, READ_EXECUTE, READ_EXECUTE,
                              4U * PAGE, PAGE);
    pp_address_map_add_region(&healthy, PLANTED + (8U * PAGE), 4U * PAGE, false, READ_WRITE,
                              READ_WRITE, 0U, PAGE);
    pp_address_map_add_region(&healthy, PLANTED + (16U * PAGE), 4U * PAGE, false, 0, ALL, 0U, PAGE);
    PP_CHECK_EQUAL(healthy.wx_pages, 0U);
    PP_CHECK_EQUAL(healthy.first_wx_size, 0U);
    PP_CHECK_EQUAL(healthy.exec_pages, 4U);
    PP_CHECK_EQUAL(healthy.pool_max_writable_pages, 0U);
}

static void writable_maximum_of_a_pool_view_is_counted(void) {
    // A view whose maximum protection still allows writing: the pages count.
    pp_address_map_t map = {0};
    pp_address_map_add_region(&map, PLANTED, 4U * PAGE, false, READ_EXECUTE, ALL, 4U * PAGE, PAGE);
    PP_CHECK_EQUAL(map.pool_max_writable_pages, 4U);
    PP_CHECK_EQUAL(map.wx_pages, 0U);

    // Only the bytes that lie in a view count: ordinary memory has such a maximum, and the
    // pages of the region that are not in a view do not.
    pp_address_map_t partly = {0};
    pp_address_map_add_region(&partly, PLANTED, 4U * PAGE, false, READ_EXECUTE, ALL, 1U * PAGE,
                              PAGE);
    PP_CHECK_EQUAL(partly.pool_max_writable_pages, 1U);
    pp_address_map_t ordinary = {0};
    pp_address_map_add_region(&ordinary, PLANTED, 4U * PAGE, false, READ_EXECUTE, ALL, 0U, PAGE);
    PP_CHECK_EQUAL(ordinary.pool_max_writable_pages, 0U);

    // The data pages of an image in the pool, which the fork makes read-write in place, before
    // it lowers their maximum: readable and writable, not executable, and a maximum that still
    // allows writing and executing. They are not code, so they pass; the same pages made
    // executable are counted.
    pp_address_map_t data = {0};
    pp_address_map_add_region(&data, PLANTED, 4U * PAGE, false, READ_WRITE, ALL, 4U * PAGE, PAGE);
    PP_CHECK_EQUAL(data.pool_max_writable_pages, 0U);
    PP_CHECK_EQUAL(data.wx_pages, 0U);
    PP_CHECK_EQUAL(data.exec_pages, 0U);
    pp_address_map_t made_executable = {0};
    pp_address_map_add_region(&made_executable, PLANTED, 4U * PAGE, false, READ_EXECUTE, ALL,
                              4U * PAGE, PAGE);
    PP_CHECK_EQUAL(made_executable.pool_max_writable_pages, 4U);

    // A view with its maximum lowered, as the pool maps it, does not.
    pp_address_map_t lowered = {0};
    pp_address_map_add_region(&lowered, PLANTED, 4U * PAGE, false, READ_EXECUTE, READ_EXECUTE,
                              4U * PAGE, PAGE);
    PP_CHECK_EQUAL(lowered.pool_max_writable_pages, 0U);
}

// Every run of executable pages that nothing explains is kept with its protection and tag, up to
// the capacity, and a region that the pool, the shared pages or an image explains is not.
static void other_runs_are_kept(void) {
    pp_address_map_t map = {0};
    pp_address_map_add_tagged_region(&map, PLANTED, 4U * PAGE, false, READ_EXECUTE, ALL, 0U, PAGE,
                                     7U);
    // A shared region, and one that the pool covers wholly, leave no run.
    pp_address_map_add_tagged_region(&map, PLANTED + (8U * PAGE), 4U * PAGE, true, READ_EXECUTE,
                                     READ_EXECUTE, 0U, PAGE, 9U);
    pp_address_map_add_tagged_region(&map, PLANTED + (16U * PAGE), 4U * PAGE, false, READ_EXECUTE,
                                     READ_EXECUTE, 4U * PAGE, PAGE, 9U);
    // A region that the pool covers in part leaves the rest as a run of its own.
    pp_address_map_add_tagged_region(&map, PLANTED + (24U * PAGE), 4U * PAGE, false, ALL, ALL,
                                     1U * PAGE, PAGE, 0U);
    PP_CHECK_EQUAL(map.exec_pages_other, 7U);
    PP_CHECK_EQUAL(map.other_runs, 2U);
    PP_CHECK_EQUAL(map.other[0].start, PLANTED);
    PP_CHECK_EQUAL(map.other[0].size, 4U * PAGE);
    PP_CHECK_EQUAL(map.other[0].protection, READ_EXECUTE);
    PP_CHECK_EQUAL(map.other[0].max_protection, ALL);
    PP_CHECK_EQUAL(map.other[0].user_tag, 7U);
    PP_CHECK_EQUAL(map.other[1].start, PLANTED + (24U * PAGE));
    PP_CHECK_EQUAL(map.other[1].protection, ALL);
    PP_CHECK_EQUAL(map.other[1].user_tag, 0U);

    // The untagged function keeps tag 0, and the table stops at its capacity while the counts go
    // on.
    pp_address_map_t many = {0};
    for (uint64_t index = 0U; index < PP_ADDRESS_OTHER_RUNS + 4U; index++) {
        pp_address_map_add_region(&many, PLANTED + (index * 8U * PAGE), 4U * PAGE, false,
                                  READ_EXECUTE, READ_EXECUTE, 0U, PAGE);
    }
    PP_CHECK_EQUAL(many.other_runs, PP_ADDRESS_OTHER_RUNS);
    PP_CHECK_EQUAL(many.exec_pages_other, (PP_ADDRESS_OTHER_RUNS + 4U) * 4U);
    PP_CHECK_EQUAL(many.other[PP_ADDRESS_OTHER_RUNS - 1U].start,
                   PLANTED + ((uint64_t)(PP_ADDRESS_OTHER_RUNS - 1U) * 8U * PAGE));
    PP_CHECK_EQUAL(many.other[0].user_tag, 0U);
}

// Maps memory that is writable and executable at once, as the kernel allows it for a mapping
// that asks to hold JIT code. Returns NULL when this system gives none.
static void *map_writable_executable(size_t size) {
    // The test plants exactly the mapping that the analyzer warns about.
    // NOLINTNEXTLINE(clang-analyzer-security.MmapWriteExec)
    void *memory = mmap(NULL, size, PROT_READ | PROT_WRITE | PROT_EXEC,
                        MAP_PRIVATE | MAP_ANON | MAP_JIT, -1, 0);
    return memory == MAP_FAILED ? NULL : memory;
}

static void walk_finds_a_writable_executable_page(void) {
    pp_start_host(NULL);
    const uint64_t page = (uint64_t)getpagesize();
    const size_t size = (size_t)(4U * page);
    void *memory = map_writable_executable(size);
    if (memory == NULL) {
        (void)puts("Skipped: this system maps no memory that is writable and executable at once.");
        PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
        return;
    }
    // The memory is mapped, but a page that the program has not touched may not be reported as
    // one region of the whole range: compare the walk with and without it.
    pp_address_map_t with_page;
    PP_CHECK(pp_address_map_walk(0U, false, &with_page));
    PP_CHECK_EQUAL(munmap(memory, size), 0);
    pp_address_map_t without_page;
    PP_CHECK(pp_address_map_walk(0U, false, &without_page));
    PP_CHECK(with_page.wx_pages >= without_page.wx_pages + 4U);
    // Executable memory outside the pool, an image and the shared pages is what the walk fails.
    PP_CHECK(with_page.exec_pages_other >= without_page.exec_pages_other + 4U);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
}

typedef struct blocked_log_t {
    _Atomic(bool) open;
    _Atomic(bool) walking;
    _Atomic(bool) walked;
    uint32_t map_lines;
    bool totals;
} blocked_log_t;

// Holds the event thread until the test lets it go, so that the queue stays full.
static void blocked_line(const pp_log_line_t *line, void *user_data) {
    blocked_log_t *log = user_data;
    while (!atomic_load(&log->open)) {
        pp_sleep_milliseconds(1);
    }
    if (strncmp(line->text, "address map: ", strlen("address map: ")) == 0) {
        log->map_lines++;
        if (strstr(line->text, "max_address") != NULL) {
            log->totals = true;
        }
    }
}

static void *walk_and_log(void *argument) {
    const pp_thread_argument_t *thread = argument;
    blocked_log_t *log = thread->context;
    pp_address_map_t map;
    atomic_store(&log->walking, true);
    PP_CHECK(pp_address_map_walk(0U, true, &map));
    atomic_store(&log->walked, true);
    return NULL;
}

// With the queue full, a walk on a thread of its own waits for room, and its lines all arrive.
static void logged_walk_waits_for_room(void) {
    blocked_log_t log = {.open = false};
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_set_log_callback(blocked_line, &log), PP_OK);
    uint32_t filled = 0U;
    while (pp_log(PP_LOG_INFO, "filler") == PP_OK) {
        filled++;
        PP_CHECK(filled < 100000U);
    }
    pthread_t thread;
    pp_thread_argument_t argument;
    pp_start_threads(&thread, &argument, 1U, walk_and_log, &log);
    pp_wait_for_flag(&log.walking);
    pp_sleep_milliseconds(200);
    PP_CHECK(!atomic_load(&log.walked));
    atomic_store(&log.open, true);
    pp_join_thread(thread);
    PP_CHECK_EQUAL(pp_shutdown(), PP_OK);
    PP_CHECK(log.map_lines > 1U);
    PP_CHECK(log.totals);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"writable_executable_pages_are_counted", writable_executable_pages_are_counted},
        {"writable_maximum_of_a_pool_view_is_counted", writable_maximum_of_a_pool_view_is_counted},
        {"other_runs_are_kept", other_runs_are_kept},
        {"walk_finds_a_writable_executable_page", walk_finds_a_writable_executable_page},
        {"logged_walk_waits_for_room", logged_walk_waits_for_room},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
