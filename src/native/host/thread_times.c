// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "thread_times.h"

#include <stddef.h>
#include <stdio.h>
#include <string.h>

#include "error.h"

// Whether the text begins with the prefix.
static bool begins_with(const char *text, const char *prefix) {
    return strncmp(text, prefix, strlen(prefix)) == 0;
}

// The names that the threads of Wine, of the libraries bundled with it and of DXMT give themselves:
// the only names that cross the interface, because a program names its threads as it likes and such
// a name can hold anything.
// DXMT cuts a name to 15 characters, so its two threads are on the list both ways.
static const char *const k_listed_names[] = {
    "wine_dinput_worker",
    "wine_mmdevapi_notification",
    "wine_mmdevapi_activate_async",
    "mmdevapi_midi_notify",
    "audio_client_timer",
    "wine_xinput_hid_update",
    "wine_wginput_worker",
    "wine_threadpool_timer_queue",
    "wine_threadpool_timerqueue",
    "wine_threadpool_waitqueue",
    "wine_threadpool_ioqueue",
    "wine_threadpool_worker",
    "wine_rpcrt4_server",
    "wine_rpcrt4_io",
    "wine_rpcrt4_http_timer",
    "wine_sechost_service",
    "wine_wininet_collect_connections",
    "wine_dsound_mixer",
    "wine_dsound_capture",
    "wine_qz_clock_advise",
    "wine_qz_async_reader_io",
    "wine_qz_graph_worker",
    "wine_nsi_notification",
    "wine_wginput_bridge",
    "wine_dmime_message",
    "wine_dmsynth_sink_timing",
    "wine_dmsynth_sink_render",
    "wine_sechost_notify_service_status",
    "wine_sechost_device_notify",
    "wine_speech_recognition_session_worker",
    "wine_explorer_display_settings_restorer",
    "wined3d_cs",
    "wined3d_budget_change_notification",
    "dpwsockx",
    "FAudio_AudioClientThread",
    "FACT Thread",
    "dxmt-encode-thr",
    "dxmt-finish-thr",
    "dxmt-encode-thread",
    "dxmt-finish-thread",
};

// Copies a marked thread's name into a zeroed array of PP_THREAD_TIME_NAME_SIZE bytes when the
// whole name is on the list.
static void copy_listed_name(char *name, const pp_thread_facts_t *facts) {
    if (!facts->is_marked) {
        return;
    }
    for (size_t index = 0U; index < sizeof k_listed_names / sizeof k_listed_names[0]; index++) {
        if (strcmp(facts->name, k_listed_names[index]) == 0) {
            (void)snprintf(name, PP_THREAD_TIME_NAME_SIZE, "%s", facts->name);
            return;
        }
    }
}

// The name of a marked thread only ever tells DXMT's two threads from the other guest threads.
// DXMT names them with the first 15 characters of what it calls them.
static uint32_t guest_group_of(const pp_thread_facts_t *facts) {
    if (strcmp(facts->name, "dxmt-encode-thr") == 0 ||
        strcmp(facts->name, "dxmt-encode-thread") == 0) {
        return PP_THREAD_GROUP_DXMT_ENCODE;
    }
    if (strcmp(facts->name, "dxmt-finish-thr") == 0 ||
        strcmp(facts->name, "dxmt-finish-thread") == 0) {
        return PP_THREAD_GROUP_DXMT_FINISH;
    }
    return facts->base_priority > PP_THREAD_PRIORITY_USER_INITIATED ? PP_THREAD_GROUP_GUEST_HIGHEST
                                                                    : PP_THREAD_GROUP_GUEST;
}

uint32_t pp_thread_group_of(const pp_thread_facts_t *facts) {
    if (facts->is_main) {
        return PP_THREAD_GROUP_MAIN;
    }
    if (facts->is_marked) {
        return guest_group_of(facts);
    }
    if (strcmp(facts->name, "wine.server") == 0) {
        return PP_THREAD_GROUP_WINESERVER;
    }
    if (begins_with(facts->name, "paneport.") || begins_with(facts->name, "wine.")) {
        return PP_THREAD_GROUP_HOST;
    }
    return PP_THREAD_GROUP_OTHER;
}

// The end of the last member of pp_thread_time_t that lies entirely inside size bytes; the end of
// struct_size when none does.
static size_t whole_members(size_t size) {
    static const size_t ends[] = {
        offsetof(pp_thread_time_t, group) + sizeof(uint32_t),
        offsetof(pp_thread_time_t, thread) + sizeof(uint64_t),
        offsetof(pp_thread_time_t, cpu_ns) + sizeof(uint64_t),
        offsetof(pp_thread_time_t, name) + PP_THREAD_TIME_NAME_SIZE,
    };
    size_t end = sizeof(uint32_t);
    for (size_t index = 0U; index < sizeof ends / sizeof ends[0]; index++) {
        if (ends[index] <= size) {
            end = ends[index];
        }
    }
    return end;
}

// Writes the entry of a thread into the caller's array, whose entries are stride bytes apart.
static void write_entry(pp_thread_time_t *threads, size_t stride, uint32_t index,
                        const pp_thread_facts_t *facts) {
    pp_thread_time_t full = {
        .struct_size = (uint32_t)stride,
        .group = pp_thread_group_of(facts),
        .thread = facts->thread,
        .cpu_ns = facts->cpu_ns,
    };
    copy_listed_name(full.name, facts);
    memcpy((unsigned char *)threads + (stride * index), &full, whole_members(stride));
}

pp_status_t pp_thread_times_read(const pp_thread_source_t *source, pp_thread_time_t *threads,
                                 uint32_t capacity, uint32_t *count) {
    pp_error_clear();
    if (count == NULL || (threads == NULL && capacity > 0U)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_threads_read_times needs a count, and an array for a capacity "
                            "above 0.");
    }
    const size_t stride = capacity > 0U ? threads->struct_size : 0U;
    if (capacity > 0U && stride < sizeof(uint32_t)) {
        return pp_error_set(PP_E_INVALID_ARGUMENT,
                            "pp_threads_read_times needs a struct_size of at least 4 in the first "
                            "entry.");
    }

    uint32_t listed = 0U;
    if (!source->open(source->context, &listed)) {
        return pp_error_set(PP_E_SYSTEM, "The system did not list the threads of the process.");
    }
    uint32_t read = 0U;
    for (uint32_t index = 0U; index < listed; index++) {
        pp_thread_facts_t facts = {0};
        if (!source->read(source->context, index, &facts)) {
            continue;
        }
        if (read < capacity) {
            write_entry(threads, stride, read, &facts);
        }
        read++;
    }
    source->close(source->context);
    *count = read;
    return PP_OK;
}
