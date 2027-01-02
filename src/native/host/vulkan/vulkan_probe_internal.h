// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What the probe's files share: the answer of a row while it is put together.

#ifndef PANEPORT_HOST_VULKAN_PROBE_INTERNAL_H
#define PANEPORT_HOST_VULKAN_PROBE_INTERNAL_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "vulkan/vulkan_probe.h"

#define PP_PROBE_FACTS 3000U

typedef struct pp_probe_t {
    bool failed;
    bool skipped;
    size_t used;
    char facts[PP_PROBE_FACTS];
} pp_probe_t;

// Appends words to the row's line.
void pp_probe_fact(pp_probe_t *probe, const char *format, ...)
    __attribute__((format(printf, 2, 3)));

// The same, and the row is a FAIL.
void pp_probe_fail(pp_probe_t *probe, const char *format, ...)
    __attribute__((format(printf, 2, 3)));

// The same, and the row is a SKIP unless something failed.
void pp_probe_skip(pp_probe_t *probe, const char *format, ...)
    __attribute__((format(printf, 2, 3)));

// The app's footprint in bytes, as the system counts it against the memory limit; 0 if unknown.
uint64_t pp_probe_footprint(void);

// The bytes that the process's Metal device counts as its own (vulkan_probe_metal.m).
uint64_t pp_probe_metal_allocated(void);

// Milliseconds of a clock that only goes forward.
double pp_probe_now_ms(void);

// The rows of Metal alone (vulkan_probe_metal.m). Returns whether the row passed.
bool pp_probe_metal_row(uint32_t row, pp_probe_t *probe);

// The rows K0 to K11 (vulkan_probe_vk.c).
void pp_probe_vulkan_row(const char *library, uint32_t row, uint32_t flags, pp_probe_t *probe);

#endif // PANEPORT_HOST_VULKAN_PROBE_INTERNAL_H
