// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The processor times of the process's threads (src/native/host/thread_times.c and
// thread_times_darwin.c, paneport/threads.h): the group of each thread and the walk, over planted
// threads, and the reading of the process's own.

#include <mach/mach.h>
#include <pthread.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <time.h>

#include "paneport/host.h"
#include "paneport/threads.h"
#include "platform.h"
#include "pp_check.h"
#include "signals/signals.h"
#include "test_support.h"
#include "thread_times.h"

enum { ROOM = 256, PLANTED = 4, READINGS = 100 };

#define BURN_NS UINT64_C(50000000)
// The system's two clocks of a thread's time round apart.
#define SLACK_NS UINT64_C(1000000)

typedef struct grouped_t {
    const char *name;
    int32_t priority;
    bool is_main;
    bool is_marked;
    uint32_t group;
} grouped_t;

static const grouped_t k_grouped[] = {
    {"", 31, true, false, PP_THREAD_GROUP_MAIN},
    {"wine.server", 47, true, true, PP_THREAD_GROUP_MAIN},
    {"dxmt-encode-thread", 47, false, true, PP_THREAD_GROUP_DXMT_ENCODE},
    {"dxmt-finish-thread", 20, false, true, PP_THREAD_GROUP_DXMT_FINISH},
    {"dxmt-encode-thr", 47, false, true, PP_THREAD_GROUP_DXMT_ENCODE},
    {"dxmt-finish-thr", 20, false, true, PP_THREAD_GROUP_DXMT_FINISH},
    {"dxmt-encode-thread-2", 31, false, true, PP_THREAD_GROUP_GUEST},
    {"dxmt-encode", 31, false, true, PP_THREAD_GROUP_GUEST},
    {"dxmt-encode-th", 31, false, true, PP_THREAD_GROUP_GUEST},
    {"dxmt-encode-thr", 47, false, false, PP_THREAD_GROUP_OTHER},
    {"DXMT-encode-thread", 31, false, true, PP_THREAD_GROUP_GUEST},
    {"", 4, false, true, PP_THREAD_GROUP_GUEST},
    {"", 37, false, true, PP_THREAD_GROUP_GUEST},
    {"", 38, false, true, PP_THREAD_GROUP_GUEST_HIGHEST},
    {"", 46, false, true, PP_THREAD_GROUP_GUEST_HIGHEST},
    {"", 47, false, true, PP_THREAD_GROUP_GUEST_HIGHEST},
    {"wine.server", 31, false, true, PP_THREAD_GROUP_GUEST},
    {"paneport.x", 47, false, true, PP_THREAD_GROUP_GUEST_HIGHEST},
    {"wine.server", 47, false, false, PP_THREAD_GROUP_WINESERVER},
    {"wine.reaper", 37, false, false, PP_THREAD_GROUP_HOST},
    {"wine.server2", 31, false, false, PP_THREAD_GROUP_HOST},
    {"paneport.host-events", 31, false, false, PP_THREAD_GROUP_HOST},
    {"paneport", 31, false, false, PP_THREAD_GROUP_OTHER},
    {"Wine.server", 31, false, false, PP_THREAD_GROUP_OTHER},
    {"dxmt-encode-thread", 47, false, false, PP_THREAD_GROUP_OTHER},
    {"", 47, false, false, PP_THREAD_GROUP_OTHER},
    {"com.apple.main-thread", 31, false, false, PP_THREAD_GROUP_OTHER},
};

static void names_and_priorities_pick_the_group(void) {
    for (size_t index = 0U; index < sizeof k_grouped / sizeof k_grouped[0]; index++) {
        const grouped_t *row = &k_grouped[index];
        pp_thread_facts_t facts = {
            .base_priority = row->priority,
            .is_main = row->is_main,
            .is_marked = row->is_marked,
        };
        (void)snprintf(facts.name, sizeof facts.name, "%s", row->name);
        PP_CHECK_EQUAL(pp_thread_group_of(&facts), row->group);
    }
}

// A planted source of PLANTED threads with the identifiers from 101 on. The thread at ended_at
// has ended since the listing. With named set, the second thread is a guest thread with a name of
// the list.
typedef struct planted_t {
    bool lists;
    bool named;
    uint32_t ended_at;
    int opened;
    int closed;
} planted_t;

static bool open_planted(void *context, uint32_t *count) {
    planted_t *planted = context;
    planted->opened++;
    *count = PLANTED;
    return planted->lists;
}

static bool read_planted(void *context, uint32_t index, pp_thread_facts_t *facts) {
    const planted_t *planted = context;
    PP_CHECK(index < (uint32_t)PLANTED);
    PP_CHECK_EQUAL(planted->closed, 0);
    facts->thread = 101U + index;
    facts->cpu_ns = 1000U * (uint64_t)(index + 1U);
    facts->is_main = index == 0U;
    if (planted->named && index == 1U) {
        facts->is_marked = true;
        (void)snprintf(facts->name, sizeof facts->name, "%s", "wine_dinput_worker");
    }
    // A read that fails may have filled a part.
    return index != planted->ended_at;
}

static void close_planted(void *context) { ((planted_t *)context)->closed++; }

static pp_status_t read_from(planted_t *planted, pp_thread_time_t *threads, uint32_t capacity,
                             uint32_t *count) {
    const pp_thread_source_t source = {
        .context = planted,
        .open = open_planted,
        .read = read_planted,
        .close = close_planted,
    };
    return pp_thread_times_read(&source, threads, capacity, count);
}

static void planted_list_skips_an_ended_thread(void) {
    planted_t planted = {.lists = true, .ended_at = 1U};
    pp_thread_time_t threads[PLANTED] = {{.struct_size = (uint32_t)sizeof(pp_thread_time_t)}};
    uint32_t count = 0U;
    PP_CHECK_EQUAL(read_from(&planted, threads, PLANTED, &count), PP_OK);
    PP_CHECK_EQUAL(count, 3U);
    PP_CHECK_EQUAL(planted.opened, 1);
    PP_CHECK_EQUAL(planted.closed, 1);
    PP_CHECK_EQUAL(threads[0].group, PP_THREAD_GROUP_MAIN);
    PP_CHECK_EQUAL(threads[0].thread, 101U);
    PP_CHECK_EQUAL(threads[0].cpu_ns, 1000U);
    PP_CHECK_EQUAL(threads[1].group, PP_THREAD_GROUP_OTHER);
    PP_CHECK_EQUAL(threads[1].thread, 103U);
    PP_CHECK_EQUAL(threads[1].cpu_ns, 3000U);
    PP_CHECK_EQUAL(threads[2].thread, 104U);
    PP_CHECK_EQUAL(threads[2].struct_size, sizeof(pp_thread_time_t));
    PP_CHECK_EQUAL(threads[3].thread, 0U);
}

static void failed_listing_is_reported(void) {
    planted_t planted = {.lists = false};
    uint32_t count = 77U;
    PP_CHECK_EQUAL(read_from(&planted, NULL, 0U, &count), PP_E_SYSTEM);
    PP_CHECK(pp_last_error()[0] != '\0');
    PP_CHECK_EQUAL(planted.opened, 1);
    PP_CHECK_EQUAL(planted.closed, 0);
    PP_CHECK_EQUAL(count, 77U);
}

// Reads the planted threads into entries stride bytes apart and checks each byte of the array: the
// written ones hold the first written members of each entry, and the rest stay as they were.
static void check_stride(uint32_t stride, size_t written) {
    enum { BYTES = 256, ENTRIES = 3 };
    _Alignas(pp_thread_time_t) unsigned char bytes[BYTES];
    memset(bytes, 0xAB, sizeof bytes);
    memcpy(bytes, &stride, sizeof stride);
    planted_t planted = {.lists = true, .named = true, .ended_at = PLANTED};
    uint32_t count = 0U;
    PP_CHECK_EQUAL(read_from(&planted, (pp_thread_time_t *)bytes, ENTRIES, &count), PP_OK);
    PP_CHECK_EQUAL(count, PLANTED);
    for (size_t index = 0U; index < ENTRIES; index++) {
        pp_thread_time_t expected = {
            .struct_size = stride,
            .group = index == 0U ? PP_THREAD_GROUP_MAIN : PP_THREAD_GROUP_OTHER,
            .thread = 101U + index,
            .cpu_ns = 1000U * (uint64_t)(index + 1U),
        };
        if (index == 1U) {
            expected.group = PP_THREAD_GROUP_GUEST;
            (void)snprintf(expected.name, sizeof expected.name, "%s", "wine_dinput_worker");
        }
        PP_CHECK(memcmp(bytes + (index * stride), &expected, written) == 0);
        for (size_t offset = written; offset < stride; offset++) {
            PP_CHECK_EQUAL(bytes[(index * stride) + offset], 0xAB);
        }
    }
    for (size_t offset = (size_t)ENTRIES * stride; offset < sizeof bytes; offset++) {
        PP_CHECK_EQUAL(bytes[offset], 0xAB);
    }
}

static void entries_follow_struct_size(void) {
    const size_t whole = sizeof(pp_thread_time_t);
    check_stride((uint32_t)whole, whole);
    check_stride(4U, 4U);
    check_stride(8U, offsetof(pp_thread_time_t, thread));
    check_stride(12U, offsetof(pp_thread_time_t, thread));
    check_stride(16U, offsetof(pp_thread_time_t, cpu_ns));
    check_stride(20U, offsetof(pp_thread_time_t, cpu_ns));
    // The name of version 1.26 is written whole or not at all.
    check_stride(24U, offsetof(pp_thread_time_t, name));
    check_stride((uint32_t)whole - 1U, offsetof(pp_thread_time_t, name));
    check_stride((uint32_t)whole + 16U, whole);

    // Without room, only the count comes back.
    planted_t planted = {.lists = true, .ended_at = PLANTED};
    uint32_t count = 0U;
    PP_CHECK_EQUAL(read_from(&planted, NULL, 0U, &count), PP_OK);
    PP_CHECK_EQUAL(count, PLANTED);
    PP_CHECK_EQUAL(planted.closed, 1);
}

typedef struct named_t {
    const char *name;
    bool marked;
    const char *crosses;
} named_t;

static const named_t k_named[] = {
    {"wine_dinput_worker", true, "wine_dinput_worker"},
    {"wine_mmdevapi_activate_async", true, "wine_mmdevapi_activate_async"},
    {"audio_client_timer", true, "audio_client_timer"},
    {"dxmt-encode-thr", true, "dxmt-encode-thr"},
    {"dxmt-finish-thread", true, "dxmt-finish-thread"},
    {"wine_wginput_bridge", true, "wine_wginput_bridge"},
    {"FAudio_AudioClientThread", true, "FAudio_AudioClientThread"},
    {"FACT Thread", true, "FACT Thread"},
    // The longest name of the list just fits.
    {"wine_explorer_display_settings_restorer", true, "wine_explorer_display_settings_restorer"},
    {"wine_dinput_worker", false, ""},
    {"dxmt-encode-thr", false, ""},
    {"Wine_dinput_worker", true, ""},
    {"wine_dinput_worker2", true, ""},
    {"wine_dinput", true, ""},
    {"GameThread", true, ""},
    {"", true, ""},
};

static bool open_one(void *context, uint32_t *count) {
    (void)context;
    *count = 1U;
    return true;
}

static bool read_one(void *context, uint32_t index, pp_thread_facts_t *facts) {
    const named_t *row = context;
    PP_CHECK_EQUAL(index, 0U);
    facts->is_marked = row->marked;
    (void)snprintf(facts->name, sizeof facts->name, "%s", row->name);
    return true;
}

static void close_one(void *context) { (void)context; }

static void only_listed_names_of_marked_threads_cross(void) {
    for (size_t index = 0U; index < sizeof k_named / sizeof k_named[0]; index++) {
        named_t row = k_named[index];
        const pp_thread_source_t source = {
            .context = &row,
            .open = open_one,
            .read = read_one,
            .close = close_one,
        };
        pp_thread_time_t thread = {.struct_size = (uint32_t)sizeof(pp_thread_time_t)};
        memset(thread.name, 'x', sizeof thread.name);
        uint32_t count = 0U;
        PP_CHECK_EQUAL(pp_thread_times_read(&source, &thread, 1U, &count), PP_OK);
        PP_CHECK_TEXT(thread.name, row.crosses);
        // Nothing of another name is left behind the NUL.
        for (size_t offset = strlen(row.crosses); offset < sizeof thread.name; offset++) {
            PP_CHECK_EQUAL(thread.name[offset], '\0');
        }
    }
}

static void invalid_arguments(void) {
    planted_t planted = {.lists = true, .ended_at = PLANTED};
    pp_thread_time_t thread = {.struct_size = 3U, .thread = 9U};
    uint32_t count = 77U;
    PP_CHECK_EQUAL(read_from(&planted, &thread, 1U, NULL), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(read_from(&planted, NULL, 1U, &count), PP_E_INVALID_ARGUMENT);
    PP_CHECK_EQUAL(read_from(&planted, &thread, 1U, &count), PP_E_INVALID_ARGUMENT);
    PP_CHECK(pp_last_error()[0] != '\0');
    PP_CHECK_EQUAL(planted.opened, 0);
    PP_CHECK_EQUAL(count, 77U);
    PP_CHECK_EQUAL(thread.thread, 9U);
    // An array without room is not looked at.
    PP_CHECK_EQUAL(read_from(&planted, &thread, 0U, &count), PP_OK);
    PP_CHECK_EQUAL(thread.thread, 9U);
}

static uint64_t own_cpu_ns(void) {
    struct timespec now;
    PP_CHECK_EQUAL(clock_gettime(CLOCK_THREAD_CPUTIME_ID, &now), 0);
    return ((uint64_t)now.tv_sec * UINT64_C(1000000000)) + (uint64_t)now.tv_nsec;
}

// A thread that takes its name and mark, uses processor time, and stays until it is released.
typedef struct worker_t {
    const char *name;
    bool marked;
    uint64_t burn_ns;
    _Atomic(bool) ready;
    _Atomic(bool) release;
    uint64_t before_ns; // Its time before ready.
    uint64_t after_ns;  // Its time after release.
    pthread_t thread;
    uint64_t identifier;
} worker_t;

static void *work(void *argument) {
    worker_t *worker = argument;
    pp_platform_name_thread(worker->name);
    if (worker->marked) {
        PP_CHECK_EQUAL(pp_signals_mark_thread(PP_THREAD_MARK_GUEST), PP_OK);
    }
    while (own_cpu_ns() < worker->burn_ns) {
    }
    worker->before_ns = own_cpu_ns();
    atomic_store(&worker->ready, true);
    pp_wait_for_flag(&worker->release);
    worker->after_ns = own_cpu_ns();
    return NULL;
}

static void start_worker(worker_t *worker) {
    worker->thread = pp_start_thread(work, worker);
    pp_wait_for_flag(&worker->ready);
    PP_CHECK_EQUAL(pthread_threadid_np(worker->thread, &worker->identifier), 0);
}

static void end_worker(worker_t *worker) {
    atomic_store(&worker->release, true);
    pp_join_thread(worker->thread);
}

// The whole of one reading of the process's threads.
typedef struct reading_t {
    pp_thread_time_t threads[ROOM];
    uint32_t count;
} reading_t;

static void take_reading(reading_t *reading) {
    reading->threads[0].struct_size = (uint32_t)sizeof(pp_thread_time_t);
    PP_CHECK_EQUAL(pp_threads_read_times(reading->threads, ROOM, &reading->count), PP_OK);
    PP_CHECK(reading->count > 0U && reading->count <= (uint32_t)ROOM);
}

static const pp_thread_time_t *entry_of(const reading_t *reading, uint64_t identifier) {
    const pp_thread_time_t *found = NULL;
    for (uint32_t index = 0U; index < reading->count; index++) {
        if (reading->threads[index].thread == identifier) {
            found = &reading->threads[index];
        }
    }
    PP_CHECK(found != NULL);
    return found;
}

// The hosted runners hold every thread to a base priority below that of the highest class, so no
// case here expects PP_THREAD_GROUP_GUEST_HIGHEST.
static void real_threads_are_read(void) {
    worker_t burner = {.name = "paneport.test", .burn_ns = BURN_NS};
    worker_t guest = {.name = "wine.server", .marked = true};
    start_worker(&burner);
    start_worker(&guest);
    // The system counts a thread's time when it leaves the processor, as a waiting thread does.
    pp_sleep_milliseconds(10);
    uint64_t own = 0U;
    PP_CHECK_EQUAL(pthread_threadid_np(NULL, &own), 0);

    reading_t first;
    take_reading(&first);
    reading_t second;
    take_reading(&second);

    const pp_thread_time_t *burned = entry_of(&first, burner.identifier);
    PP_CHECK_EQUAL(burned->group, PP_THREAD_GROUP_HOST);
    PP_CHECK_EQUAL(entry_of(&first, guest.identifier)->group, PP_THREAD_GROUP_GUEST);
    PP_CHECK_EQUAL(entry_of(&first, own)->group, PP_THREAD_GROUP_MAIN);
    // Neither name is on the list.
    PP_CHECK_TEXT(entry_of(&first, guest.identifier)->name, "");
    PP_CHECK_TEXT(burned->name, "");
    for (uint32_t index = 0U; index < first.count; index++) {
        const pp_thread_time_t *thread = &first.threads[index];
        PP_CHECK((thread->group == PP_THREAD_GROUP_MAIN) == (thread->thread == own));
    }
    const pp_thread_time_t *again = entry_of(&second, burner.identifier);
    PP_CHECK(again->cpu_ns >= burned->cpu_ns);
    PP_CHECK(entry_of(&second, own)->cpu_ns >= entry_of(&first, own)->cpu_ns);

    end_worker(&burner);
    end_worker(&guest);
    PP_CHECK(burned->cpu_ns + SLACK_NS >= burner.before_ns);
    PP_CHECK(again->cpu_ns <= burner.after_ns + SLACK_NS);
}

static mach_port_urefs_t send_rights(mach_port_t port) {
    mach_port_urefs_t rights = 0U;
    PP_CHECK_EQUAL(mach_port_get_refs(mach_task_self(), port, MACH_PORT_RIGHT_SEND, &rights),
                   KERN_SUCCESS);
    return rights;
}

// A reading gives back the send right that the listing gave for each port, also for the threads
// past the caller's capacity.
static void no_port_is_left(void) {
    worker_t worker = {.name = "paneport.test"};
    start_worker(&worker);
    // pthread_mach_thread_np adds no right, unlike mach_thread_self.
    const mach_port_t port = pthread_mach_thread_np(worker.thread);
    const mach_port_urefs_t before = send_rights(port);
    for (int reading = 0; reading < READINGS; reading++) {
        pp_thread_time_t thread = {.struct_size = (uint32_t)sizeof(pp_thread_time_t)};
        uint32_t count = 0U;
        PP_CHECK_EQUAL(pp_threads_read_times(&thread, 1U, &count), PP_OK);
        PP_CHECK(count >= 2U);
    }
    PP_CHECK(send_rights(port) <= before);
    end_worker(&worker);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"names_and_priorities_pick_the_group", names_and_priorities_pick_the_group},
        {"planted_list_skips_an_ended_thread", planted_list_skips_an_ended_thread},
        {"failed_listing_is_reported", failed_listing_is_reported},
        {"entries_follow_struct_size", entries_follow_struct_size},
        {"only_listed_names_of_marked_threads_cross", only_listed_names_of_marked_threads_cross},
        {"invalid_arguments", invalid_arguments},
        {"real_threads_are_read", real_threads_are_read},
        {"no_port_is_left", no_port_is_left},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
