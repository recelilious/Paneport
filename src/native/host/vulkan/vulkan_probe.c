// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The part of the probe that every test build has: the call, the line of a row and the switch of
// descriptor 2 (vulkan_probe.h).

// Test code that runs on demand and is never merged: the checks of clang-tidy are off here.
// NOLINTBEGIN

#include "vulkan/vulkan_probe.h"

#include <fcntl.h>
#include <pthread.h>
#include <stdarg.h>
#include <stdio.h>
#include <string.h>
#include <time.h>
#include <unistd.h>

#include <mach/mach.h>

#include "vulkan/vulkan_probe_internal.h"

static pthread_mutex_t s_busy = PTHREAD_MUTEX_INITIALIZER;

static void append(pp_probe_t *probe, const char *format, va_list arguments) {
    if (probe->used + 2U >= sizeof probe->facts) {
        return;
    }
    if (probe->used > 0U) {
        probe->facts[probe->used] = ' ';
        probe->used++;
    }
    const size_t room = sizeof probe->facts - probe->used;
    const int written = vsnprintf(probe->facts + probe->used, room, format, arguments);
    if (written > 0) {
        probe->used += (size_t)written < room ? (size_t)written : room - 1U;
    }
    probe->facts[probe->used] = '\0';
}

void pp_probe_fact(pp_probe_t *probe, const char *format, ...) {
    va_list arguments;
    va_start(arguments, format);
    append(probe, format, arguments);
    va_end(arguments);
}

void pp_probe_fail(pp_probe_t *probe, const char *format, ...) {
    probe->failed = true;
    va_list arguments;
    va_start(arguments, format);
    append(probe, format, arguments);
    va_end(arguments);
}

void pp_probe_skip(pp_probe_t *probe, const char *format, ...) {
    probe->skipped = true;
    va_list arguments;
    va_start(arguments, format);
    append(probe, format, arguments);
    va_end(arguments);
}

uint64_t pp_probe_footprint(void) {
    task_vm_info_data_t info;
    mach_msg_type_number_t count = TASK_VM_INFO_COUNT;
    if (task_info(mach_task_self(), TASK_VM_INFO, (task_info_t)&info, &count) != KERN_SUCCESS) {
        return 0U;
    }
    return info.phys_footprint;
}

double pp_probe_now_ms(void) {
    struct timespec now;
    clock_gettime(CLOCK_MONOTONIC, &now);
    return ((double)now.tv_sec * 1000.0) + ((double)now.tv_nsec / 1000000.0);
}

// Switches descriptor 2 to the file, and returns what it was, or -1 when it stays.
static int redirect(const char *messages) {
    if (messages == NULL) {
        return -1;
    }
    const int file = open(messages, O_WRONLY | O_APPEND | O_CREAT, 0644);
    if (file < 0) {
        return -1;
    }
    (void)fflush(stderr);
    const int before = dup(STDERR_FILENO);
    if (before >= 0 && dup2(file, STDERR_FILENO) < 0) {
        close(before);
        close(file);
        return -1;
    }
    close(file);
    return before;
}

static void restore(int before) {
    if (before < 0) {
        return;
    }
    (void)fflush(stderr);
    (void)dup2(before, STDERR_FILENO);
    close(before);
}

static bool known_row(uint32_t row) {
    return (row >= PP_PROBE_M1 && row <= PP_PROBE_M3) ||
           (row >= PP_PROBE_K0 && row <= PP_PROBE_K11);
}

int pp_vulkan_probe(const char *library, const char *messages, uint32_t row, uint32_t flags,
                    char *text, size_t size) {
    if (text == NULL || size == 0U || !known_row(row) || (row >= PP_PROBE_K0 && library == NULL)) {
        return PP_PROBE_INVALID;
    }
    if (pthread_mutex_trylock(&s_busy) != 0) {
        return PP_PROBE_BUSY;
    }
    static pp_probe_t probe;
    memset(&probe, 0, sizeof probe);
    const int before = redirect(messages);
    const double start = pp_probe_now_ms();
    if (row <= PP_PROBE_M3) {
        (void)pp_probe_metal_row(row, &probe);
    } else {
#ifdef PANEPORT_VULKAN_PROBE
        pp_probe_vulkan_row(library, row, flags, &probe);
#else
        (void)flags;
        pp_probe_skip(&probe, "not built in");
#endif
    }
    const double elapsed = pp_probe_now_ms() - start;
    restore(before);

    const char *status = probe.failed ? "FAIL" : probe.skipped ? "SKIP" : "PASS";
    (void)snprintf(text, size, "%s %s ms=%.0f footprint_mb=%llu", status, probe.facts, elapsed,
                   (unsigned long long)(pp_probe_footprint() >> 20));
    // The page reads the file line by line, and dlerror and the like may hold line feeds.
    for (char *at = text; *at != '\0'; at++) {
        if (*at == '\n' || *at == '\r') {
            *at = ' ';
        }
    }
    (void)pthread_mutex_unlock(&s_busy);
    return PP_PROBE_DONE;
}

// NOLINTEND
