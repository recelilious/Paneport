// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The fault trail of test builds: the record of the first faults that reach the guest fault
// handler (signals/fault_trail.h), the texts of its log lines and the table of regions that places
// their addresses (fault_text.h), and the report that the end of a process logs (fault_report.h).
// The record and the texts run on values of the test's own. A fault that the dispatcher itself
// records is planted in test_signal_guest.c.

#include <dlfcn.h>
#include <inttypes.h>
#include <pthread.h>
#include <signal.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "fault_report.h"
#include "fault_text.h"
#include "paneport/host.h"
#include "platform.h"
#include "pp_check.h"
#include "signals/fault_trail.h"
#include "signals/signal_state.h"
#include "signals/signals.h"
#include "test_support.h"

// A recorded fault whose fields all follow from its number, so that a mix of two shows: the number
// in the program counter's low half, the thread in its high half, and the other fields derived.
static pp_guest_fault_t make_fault(uint32_t thread, uint32_t number) {
    const uint64_t counter = ((uint64_t)thread << 32U) | number;
    const pp_guest_fault_t fault = {
        .struct_size = (uint32_t)sizeof(pp_guest_fault_t),
        .route = (thread + number) % 4U,
        .thread_mark = number % 3U,
        .signal = SIGSEGV,
        .code = (int32_t)((thread * 100U) + number),
        .fault_address = counter ^ UINT64_C(0x5a5a5a5a5a5a5a5a),
        .program_counter = counter,
    };
    return fault;
}

// Whether an entry is what make_fault gave a thread's fault, whatever its number.
static bool entry_is_whole(const pp_fault_entry_t *entry) {
    const uint32_t thread = (uint32_t)(entry->program_counter >> 32U);
    const uint32_t number = (uint32_t)(entry->program_counter & UINT32_MAX);
    const pp_guest_fault_t fault = make_fault(thread, number);
    if (entry->route != fault.route || entry->thread_mark != fault.thread_mark) {
        return false;
    }
    if (entry->signal != fault.signal || entry->code != fault.code) {
        return false;
    }
    return entry->fault_address == fault.fault_address;
}

// The first eight faults are kept in the order of their indices, later ones are only counted, and
// an empty trail reads as empty.
static void first_eight_are_kept(void) {
    static pp_fault_trail_t trail;
    pp_fault_trail_snapshot_t snapshot;
    pp_fault_trail_read(&trail, &snapshot);
    PP_CHECK_EQUAL(snapshot.count, 0U);
    PP_CHECK_EQUAL(snapshot.kept, 0U);
    PP_CHECK_EQUAL(snapshot.pending, 0U);

    for (uint32_t number = 1U; number <= 5U; number++) {
        const pp_guest_fault_t fault = make_fault(7U, number);
        pp_fault_trail_record(&trail, &fault);
    }
    pp_fault_trail_read(&trail, &snapshot);
    PP_CHECK_EQUAL(snapshot.count, 5U);
    PP_CHECK_EQUAL(snapshot.kept, 5U);

    for (uint32_t number = 6U; number <= 20U; number++) {
        const pp_guest_fault_t fault = make_fault(7U, number);
        pp_fault_trail_record(&trail, &fault);
    }
    pp_fault_trail_read(&trail, &snapshot);
    PP_CHECK_EQUAL(snapshot.count, 20U);
    PP_CHECK_EQUAL(snapshot.kept, PP_FAULT_TRAIL_SLOTS);
    PP_CHECK_EQUAL(snapshot.pending, 0U);
    for (uint32_t index = 0U; index < PP_FAULT_TRAIL_SLOTS; index++) {
        const pp_guest_fault_t fault = make_fault(7U, index + 1U);
        const pp_fault_entry_t *entry = &snapshot.entries[index];
        PP_CHECK_EQUAL(entry->route, fault.route);
        PP_CHECK_EQUAL(entry->thread_mark, fault.thread_mark);
        PP_CHECK_EQUAL(entry->signal, fault.signal);
        PP_CHECK_EQUAL(entry->code, fault.code);
        PP_CHECK_EQUAL(entry->fault_address, fault.fault_address);
        PP_CHECK_EQUAL(entry->program_counter, fault.program_counter);
    }
}

enum { RECORDING_THREADS = 8, FAULTS_PER_THREAD = 2000 };

typedef struct concurrent_trail_t {
    pp_fault_trail_t trail;
    _Atomic(bool) go;
    _Atomic(bool) done;
    _Atomic(uint64_t) torn;      // Entries that a reader found mixed.
    _Atomic(uint64_t) snapshots; // Reads that the reader made.
} concurrent_trail_t;

static void *record_faults(void *argument) {
    pp_thread_argument_t *self = argument;
    concurrent_trail_t *shared = self->context;
    pp_wait_for_flag(&shared->go);
    for (uint32_t number = 1U; number <= FAULTS_PER_THREAD; number++) {
        const pp_guest_fault_t fault = make_fault(self->number + 1U, number);
        pp_fault_trail_record(&shared->trail, &fault);
    }
    return NULL;
}

// Reads the trail again and again while the faults are recorded, and checks every entry that it
// sees: a slot that is published is whole.
static void *read_trail(void *argument) {
    concurrent_trail_t *shared = argument;
    while (!atomic_load(&shared->done)) {
        pp_fault_trail_snapshot_t snapshot;
        pp_fault_trail_read(&shared->trail, &snapshot);
        for (uint32_t index = 0U; index < snapshot.kept; index++) {
            if (!entry_is_whole(&snapshot.entries[index])) {
                (void)atomic_fetch_add(&shared->torn, 1U);
            }
        }
        (void)atomic_fetch_add(&shared->snapshots, 1U);
    }
    return NULL;
}

// Many threads fault at once: every fault is counted, eight different ones are kept, each of them
// whole, and a reader that runs meanwhile never sees a mixed entry.
static void concurrent_faults_keep_eight_whole_entries(void) {
    static concurrent_trail_t shared;
    pthread_t threads[RECORDING_THREADS];
    pp_thread_argument_t arguments[RECORDING_THREADS];
    pp_start_threads(threads, arguments, RECORDING_THREADS, record_faults, &shared);
    const pthread_t reader = pp_start_thread(read_trail, &shared);
    atomic_store(&shared.go, true);
    pp_join_threads(threads, RECORDING_THREADS);
    atomic_store(&shared.done, true);
    pp_join_thread(reader);

    PP_CHECK_EQUAL(atomic_load(&shared.torn), 0U);
    PP_CHECK(atomic_load(&shared.snapshots) > 0U);
    pp_fault_trail_snapshot_t snapshot;
    pp_fault_trail_read(&shared.trail, &snapshot);
    PP_CHECK_EQUAL(snapshot.count, (uint64_t)RECORDING_THREADS * FAULTS_PER_THREAD);
    PP_CHECK_EQUAL(snapshot.kept, PP_FAULT_TRAIL_SLOTS);
    PP_CHECK_EQUAL(snapshot.pending, 0U);
    for (uint32_t index = 0U; index < snapshot.kept; index++) {
        PP_CHECK(entry_is_whole(&snapshot.entries[index]));
        // A fault is kept once: no other slot holds the same program counter.
        for (uint32_t other = index + 1U; other < snapshot.kept; other++) {
            PP_CHECK(snapshot.entries[index].program_counter !=
                     snapshot.entries[other].program_counter);
        }
    }
}

// The names that the lines use.
static void names_of_signals_routes_and_marks(void) {
    PP_CHECK_TEXT(pp_fault_signal_name(SIGSEGV), "SIGSEGV");
    PP_CHECK_TEXT(pp_fault_signal_name(SIGBUS), "SIGBUS");
    PP_CHECK_TEXT(pp_fault_signal_name(SIGILL), "SIGILL");
    PP_CHECK_TEXT(pp_fault_signal_name(SIGFPE), "SIGFPE");
    PP_CHECK_TEXT(pp_fault_signal_name(SIGTRAP), "SIGTRAP");
    PP_CHECK_TEXT(pp_fault_signal_name(SIGABRT), "SIGABRT");
    PP_CHECK_TEXT(pp_fault_signal_name(0), "an unknown signal");
    PP_CHECK_TEXT(pp_fault_route_name(PP_FAULT_ROUTE_RUNTIME), "runtime");
    PP_CHECK_TEXT(pp_fault_route_name(PP_FAULT_ROUTE_THREAD_MARK), "thread mark");
    PP_CHECK_TEXT(pp_fault_route_name(PP_FAULT_ROUTE_JIT_POOL), "JIT pool");
    PP_CHECK_TEXT(pp_fault_route_name(PP_FAULT_ROUTE_RESERVATION), "reservation");
    PP_CHECK_TEXT(pp_fault_route_name(PP_FAULT_ROUTE_JIT_PROBE), "JIT probe");
    PP_CHECK_TEXT(pp_fault_route_name(99U), "an unknown route");
    PP_CHECK_TEXT(pp_fault_mark_name(PP_THREAD_MARK_NONE), "none");
    PP_CHECK_TEXT(pp_fault_mark_name(PP_THREAD_MARK_GUEST), "guest");
    PP_CHECK_TEXT(pp_fault_mark_name(PP_THREAD_MARK_TRANSLATOR), "translator");
    PP_CHECK_TEXT(pp_fault_mark_name(99U), "an unknown mark");
}

// The table that the following cases use: the host's image, an image that the pool's last region
// holds none of, and two pool regions, the first mapped twice and the second, for images, once.
static void fill_regions(pp_fault_regions_t *regions) {
    memset(regions, 0, sizeof *regions);
    const pp_fault_image_t host = {
        .name = "paneport_host",
        .base = 0x100000000U,
        .size = 0x400000U,
    };
    const pp_fault_image_t wine = {.name = "ntdll.so", .base = 0x100800000U, .size = 0x200000U};
    PP_CHECK(pp_fault_regions_add_image(regions, &host));
    PP_CHECK(pp_fault_regions_add_image(regions, &wine));
    const pp_fault_pool_region_t code = {
        .index = 0U,
        .images = false,
        .execute_base = 0x140000000U,
        .write_base = 0x150000000U,
        .size = 0x8000000U,
    };
    const pp_fault_pool_region_t images = {
        .index = 1U,
        .images = true,
        .execute_base = 0x160000000U,
        .write_base = 0x170000000U,
        .size = 0x4000000U,
    };
    PP_CHECK(pp_fault_regions_add_pool(regions, &code));
    PP_CHECK(pp_fault_regions_add_pool(regions, &images));
}

static void expect_description(const pp_fault_regions_t *regions, uint64_t address,
                               const char *expected) {
    char text[PP_FAULT_LINE_SIZE];
    pp_fault_describe_address(text, sizeof text, regions, address);
    PP_CHECK_TEXT(text, expected);
}

// An address is placed in the image or the view that holds it, at its first and its last byte, and
// nowhere just outside.
static void regions_place_addresses(void) {
    pp_fault_regions_t regions;
    fill_regions(&regions);
    PP_CHECK_EQUAL(regions.count, 6U);
    PP_CHECK_EQUAL(regions.dropped, 0U);
    expect_description(&regions, 0x100000000U, "image paneport_host +0x0");
    expect_description(&regions, 0x1003fffffU, "image paneport_host +0x3fffff");
    expect_description(&regions, 0x100400000U, "no known region");
    expect_description(&regions, 0x100800010U, "image ntdll.so +0x10");
    expect_description(&regions, 0x140001234U, "JIT pool region 0 execute view +0x1234");
    expect_description(&regions, 0x157ffffffU, "JIT pool region 0 write view +0x7ffffff");
    expect_description(&regions, 0x158000000U, "no known region");
    expect_description(&regions, 0x160000000U, "JIT pool region 1 (images) execute view +0x0");
    expect_description(&regions, 0x170000040U, "JIT pool region 1 (images) write view +0x40");
    expect_description(&regions, 0U, "no known region");
    expect_description(&regions, UINT64_MAX, "no known region");
}

// A region that is empty, or finds the table full, is refused and counted, and a pool region that
// is not mapped twice adds one view only.
static void the_table_counts_what_it_refuses(void) {
    static pp_fault_regions_t regions;
    memset(&regions, 0, sizeof regions);
    const pp_fault_pool_region_t once = {
        .index = 3U,
        .images = false,
        .execute_base = 0x140000000U,
        .write_base = 0U,
        .size = 0x1000U,
    };
    PP_CHECK(pp_fault_regions_add_pool(&regions, &once));
    PP_CHECK_EQUAL(regions.count, 1U);
    const pp_fault_pool_region_t same = {
        .index = 4U,
        .images = false,
        .execute_base = 0x150000000U,
        .write_base = 0x150000000U,
        .size = 0x1000U,
    };
    PP_CHECK(pp_fault_regions_add_pool(&regions, &same));
    PP_CHECK_EQUAL(regions.count, 2U);
    const pp_fault_image_t empty = {.name = "none", .base = 0x1000U, .size = 0U};
    PP_CHECK(!pp_fault_regions_add_image(&regions, &empty));
    PP_CHECK_EQUAL(regions.dropped, 1U);
    const pp_fault_image_t long_name = {
        .name = "an-image-file-name-that-is-much-longer-than-the-table-keeps.so",
        .base = 0x200000000U,
        .size = 0x1000U,
    };
    PP_CHECK(pp_fault_regions_add_image(&regions, &long_name));
    expect_description(&regions, 0x200000008U,
                       "image an-image-file-name-that-is-much-longer- +0x8");
    for (uint32_t index = regions.count; index < PP_FAULT_REGION_CAPACITY; index++) {
        const pp_fault_image_t filler = {
            .name = "filler",
            .base = 0x300000000U + ((uint64_t)index * 0x1000U),
            .size = 0x1000U,
        };
        PP_CHECK(pp_fault_regions_add_image(&regions, &filler));
    }
    PP_CHECK_EQUAL(regions.count, PP_FAULT_REGION_CAPACITY);
    const pp_fault_image_t last = {.name = "last", .base = 0x400000000U, .size = 0x1000U};
    PP_CHECK(!pp_fault_regions_add_image(&regions, &last));
    PP_CHECK_EQUAL(regions.dropped, 2U);
}

// The line that logs a pool region at the session's start.
static void pool_region_lines(void) {
    char text[PP_FAULT_LINE_SIZE];
    const pp_fault_pool_region_t twice = {
        .index = 2U,
        .images = false,
        .execute_base = 0x140000000U,
        .write_base = 0x150000000U,
        .size = 0x8000000U,
    };
    pp_fault_format_pool_region(text, sizeof text, &twice);
    PP_CHECK_TEXT(text, "JIT pool region 2: execute 0x0000000140000000, write 0x0000000150000000, "
                        "size 0x8000000.");
    const pp_fault_pool_region_t images = {
        .index = 7U,
        .images = true,
        .execute_base = 0x160000000U,
        .write_base = 0x170000000U,
        .size = 0x4000000U,
    };
    pp_fault_format_pool_region(text, sizeof text, &images);
    PP_CHECK_TEXT(text, "JIT pool region 7: execute 0x0000000160000000, write 0x0000000170000000, "
                        "size 0x4000000, for images.");
    const pp_fault_pool_region_t once = {
        .index = 0U,
        .images = false,
        .execute_base = 0x180000000U,
        .write_base = 0U,
        .size = 0x1000U,
    };
    pp_fault_format_pool_region(text, sizeof text, &once);
    PP_CHECK_TEXT(text, "JIT pool region 0: execute 0x0000000180000000, size 0x1000.");
    const pp_fault_pool_region_t same = {
        .index = 1U,
        .images = true,
        .execute_base = 0x180000000U,
        .write_base = 0x180000000U,
        .size = 0x1000U,
    };
    pp_fault_format_pool_region(text, sizeof text, &same);
    PP_CHECK_TEXT(text, "JIT pool region 1: execute 0x0000000180000000, size 0x1000, for images.");
}

// The counts line, for no fault, for faults that all finished, and for faults that did not.
static void counts_lines(void) {
    char text[PP_FAULT_LINE_SIZE];
    pp_fault_counts_t counts = {.reached = 0U, .handled = 0U, .declined = 0U, .listed = 0U};
    pp_fault_format_counts(text, sizeof text, &counts);
    PP_CHECK_TEXT(text, "Guest faults since the session started: none reached the guest handler.");
    counts = (pp_fault_counts_t){.reached = 12U, .handled = 3U, .declined = 1U, .listed = 8U};
    pp_fault_format_counts(text, sizeof text, &counts);
    PP_CHECK_TEXT(text, "Guest faults since the session started: 12 reached the guest handler (3 "
                        "handled, 1 declined, 8 not finished); 8 listed below.");
    counts = (pp_fault_counts_t){.reached = 2U, .handled = 2U, .declined = 0U, .listed = 2U};
    pp_fault_format_counts(text, sizeof text, &counts);
    PP_CHECK_TEXT(text, "Guest faults since the session started: 2 reached the guest handler (2 "
                        "handled, 0 declined, 0 not finished); 2 listed below.");
}

// The line of a recorded fault, with a program counter in an image and an address in a pool view,
// and with both outside every region.
static void entry_lines(void) {
    pp_fault_regions_t regions;
    fill_regions(&regions);
    char text[PP_FAULT_LINE_SIZE];
    char expected[PP_FAULT_LINE_SIZE];
    const pp_fault_entry_t inside = {
        .route = PP_FAULT_ROUTE_THREAD_MARK,
        .thread_mark = PP_THREAD_MARK_GUEST,
        .signal = SIGSEGV,
        .code = 2,
        .fault_address = 0x170000040U,
        .program_counter = 0x100800abcU,
    };
    pp_fault_format_entry(text, sizeof text, 1U, &inside, &regions);
    PP_CHECK(snprintf(expected, sizeof expected,
                      "Guest fault 1: SIGSEGV (%d), si_code 2, route thread mark, thread mark "
                      "guest, pc 0x0000000100800abc (image ntdll.so +0xabc), address "
                      "0x0000000170000040 (JIT pool region 1 (images) write view +0x40).",
                      SIGSEGV) > 0);
    PP_CHECK_TEXT(text, expected);
    const pp_fault_entry_t outside = {
        .route = PP_FAULT_ROUTE_RESERVATION,
        .thread_mark = PP_THREAD_MARK_NONE,
        .signal = SIGBUS,
        .code = -3,
        .fault_address = 0x7000U,
        .program_counter = 0x140000008U,
    };
    pp_fault_format_entry(text, sizeof text, 8U, &outside, &regions);
    PP_CHECK(snprintf(expected, sizeof expected,
                      "Guest fault 8: SIGBUS (%d), si_code -3, route reservation, thread mark "
                      "none, pc 0x0000000140000008 (JIT pool region 0 execute view +0x8), address "
                      "0x0000000000007000 (no known region).",
                      SIGBUS) > 0);
    PP_CHECK_TEXT(text, expected);
}

// The longest line stays whole: a name of the longest size, the widest numbers and the longest
// descriptions fit the size that the header promises.
static void the_longest_entry_line_fits(void) {
    static pp_fault_regions_t regions;
    memset(&regions, 0, sizeof regions);
    const pp_fault_image_t image = {
        .name = "an-image-file-name-that-is-much-longer-than-the-table-keeps.so",
        .base = 0x100000000U,
        .size = UINT64_MAX - 0x100000000U,
    };
    PP_CHECK(pp_fault_regions_add_image(&regions, &image));
    const pp_fault_entry_t entry = {
        .route = UINT32_MAX,
        .thread_mark = UINT32_MAX,
        .signal = INT32_MIN,
        .code = INT32_MIN,
        .fault_address = UINT64_MAX - 1U,
        .program_counter = UINT64_MAX - 1U,
    };
    char text[PP_FAULT_LINE_SIZE];
    pp_fault_format_entry(text, sizeof text, UINT32_MAX, &entry, &regions);
    const size_t length = strlen(text);
    PP_CHECK(length < sizeof text - 1U);
    PP_CHECK(text[length - 1U] == '.');
}

enum { REPORT_LINES = 24 };

typedef struct report_lines_t {
    char text[REPORT_LINES][512];
    int level[REPORT_LINES];
    _Atomic(uint64_t) count; // The lines of the report that arrived; the event thread stores them.
} report_lines_t;

// Keeps the lines that the report writes: the host's lines about its own start are skipped.
static void keep_report_line(const pp_log_line_t *line, void *user_data) {
    report_lines_t *kept = user_data;
    if (strncmp(line->text, "Guest fault", 11U) != 0 && strncmp(line->text, "JIT pool", 8U) != 0) {
        return;
    }
    const uint64_t at = atomic_load(&kept->count);
    PP_CHECK(at < REPORT_LINES);
    (void)snprintf(kept->text[at], sizeof kept->text[at], "%s", line->text);
    kept->level[at] = (int)line->level;
    (void)atomic_fetch_add(&kept->count, 1U);
}

// The report that a process's end logs: the counts since the session's start, which the guest
// handler's own count of earlier faults does not change, and one line for each recorded fault with
// the regions that the session noted, all at the level it is given.
static void report_logs_counts_and_faults(void) {
    static report_lines_t kept;
    pp_start_host(NULL);
    PP_CHECK_EQUAL(pp_set_log_callback(keep_report_line, &kept), PP_OK);

    pp_fault_report_session_started();
    const pp_fault_image_t image = {.name = "ntdll.so", .base = 0x100800000U, .size = 0x200000U};
    PP_CHECK(pp_fault_report_note_image(&image));
    const pp_fault_pool_region_t pool = {
        .index = 1U,
        .images = true,
        .execute_base = 0x160000000U,
        .write_base = 0x170000000U,
        .size = 0x4000000U,
    };
    PP_CHECK(pp_fault_report_note_pool_region(&pool));

    // No fault yet: one line.
    pp_fault_report_log(PP_LOG_WARNING);
    pp_wait_for_count(&kept.count, 1U);
    PP_CHECK_EQUAL(kept.level[0], PP_LOG_WARNING);
    PP_CHECK_TEXT(kept.text[0],
                  "Guest faults since the session started: none reached the guest handler.");

    // Two faults reach the trail, as the dispatcher's handler records them: one of them has
    // returned, which the counters hold, and one has not.
    pp_guest_fault_t fault = make_fault(1U, 1U);
    fault.route = PP_FAULT_ROUTE_THREAD_MARK;
    fault.thread_mark = PP_THREAD_MARK_GUEST;
    fault.program_counter = 0x100800abcU;
    fault.fault_address = 0x170000040U;
    pp_fault_trail_record(&pp_signal_state.fault_trail, &fault);
    pp_fault_trail_record(&pp_signal_state.fault_trail, &fault);
    (void)atomic_fetch_add(&pp_signal_state.guest_handled_count, 1U);

    pp_fault_report_log(PP_LOG_INFO);
    pp_wait_for_count(&kept.count, 4U);
    PP_CHECK_EQUAL(kept.level[1], PP_LOG_INFO);
    PP_CHECK_TEXT(kept.text[1], "Guest faults since the session started: 2 reached the guest "
                                "handler (1 handled, 0 declined, 1 not finished); 2 listed below.");
    char expected[PP_FAULT_LINE_SIZE];
    for (uint32_t number = 1U; number <= 2U; number++) {
        PP_CHECK(snprintf(expected, sizeof expected,
                          "Guest fault %u: SIGSEGV (%d), si_code 101, route thread mark, thread "
                          "mark guest, pc 0x0000000100800abc (image ntdll.so +0xabc), address "
                          "0x0000000170000040 (JIT pool region 1 (images) write view +0x40).",
                          number, SIGSEGV) > 0);
        PP_CHECK_TEXT(kept.text[number + 1U], expected);
        PP_CHECK_EQUAL(kept.level[number + 1U], PP_LOG_INFO);
    }
}

// The image of the test program takes the bytes from its header to its last segment: a function
// of the program lies inside, and the byte before the header does not.
static void image_extent_holds_its_own_code(void) {
    Dl_info image;
    PP_CHECK(dladdr((const void *)&image_extent_holds_its_own_code, &image) != 0);
    PP_CHECK(image.dli_fbase != NULL);
    uint64_t size = 0U;
    PP_CHECK(pp_platform_image_extent(image.dli_fbase, &size));
    const uint64_t base = (uint64_t)(uintptr_t)image.dli_fbase;
    const uint64_t function = (uint64_t)(uintptr_t)&image_extent_holds_its_own_code;
    PP_CHECK(size >= 0x1000U);
    PP_CHECK(function >= base && function - base < size);
    // Not a header: the extent is unknown, and the output stays as it was.
    uint64_t unchanged = 42U;
    const uint64_t not_an_image[8] = {0U};
    PP_CHECK(!pp_platform_image_extent(not_an_image, &unchanged));
    PP_CHECK_EQUAL(unchanged, 42U);
    PP_CHECK(!pp_platform_image_extent(NULL, &unchanged));
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"first_eight_are_kept", first_eight_are_kept},
        {"concurrent_faults_keep_eight_whole_entries", concurrent_faults_keep_eight_whole_entries},
        {"names_of_signals_routes_and_marks", names_of_signals_routes_and_marks},
        {"regions_place_addresses", regions_place_addresses},
        {"the_table_counts_what_it_refuses", the_table_counts_what_it_refuses},
        {"pool_region_lines", pool_region_lines},
        {"counts_lines", counts_lines},
        {"entry_lines", entry_lines},
        {"the_longest_entry_line_fits", the_longest_entry_line_fits},
        {"report_logs_counts_and_faults", report_logs_counts_and_faults},
        {"image_extent_holds_its_own_code", image_extent_holds_its_own_code},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
