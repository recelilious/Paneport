// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The Vulkan probe of the device test flavor: one row at a time, it finds out whether KosmicKrisp,
// Vulkan on Metal 4, runs on the phone, off screen. The rows M1 to M3 ask Metal alone and need no
// Vulkan header. The rows K0 to K11 drive the driver and are compiled only where the headers of
// the driver's build are at hand (PANEPORT_VULKAN_PROBE). The program depends on nothing of the
// host, so that tests/native/vulkan_probe_tool.c can run the same rows on a Mac.

#ifndef PANEPORT_HOST_VULKAN_PROBE_H
#define PANEPORT_HOST_VULKAN_PROBE_H

#include <stddef.h>
#include <stdint.h>

// The rows.
#define PP_PROBE_M1 1U
#define PP_PROBE_M2 2U
#define PP_PROBE_M3 3U
#define PP_PROBE_K0 10U
#define PP_PROBE_K1 11U
#define PP_PROBE_K2 12U
#define PP_PROBE_K3 13U
#define PP_PROBE_K4 14U
#define PP_PROBE_K5 15U
#define PP_PROBE_K6 16U
#define PP_PROBE_K7 17U
#define PP_PROBE_K8 18U
#define PP_PROBE_K9 19U
#define PP_PROBE_K10 20U
#define PP_PROBE_K11 21U

// A plain map is not to be used: a row that has to read memory imports pages of its own instead.
#define PP_PROBE_FLAG_NO_PLAIN_MAP 1U
// The row starts with a new device: the system may have refused the GPU work of the one before,
// because the app had left the front, and a driver keeps such a device lost.
#define PP_PROBE_FLAG_NEW_DEVICE 2U

// What the call itself can fail with. A row that fails still answers PP_PROBE_DONE.
#define PP_PROBE_DONE 0
#define PP_PROBE_INVALID 1
#define PP_PROBE_BUSY 2

// Runs one row and writes one line into text, NUL-terminated and cut to size: PASS, FAIL or SKIP,
// the facts, the time and the app's footprint. library is the path of the driver's library, used
// from K0 on, and may be NULL for M1 to M3. While the row runs, descriptor 2 appends to the file
// messages, unless that is NULL. One call at a time.
int pp_vulkan_probe(const char *library, const char *messages, uint32_t row, uint32_t flags,
                    char *text, size_t size);

#endif // PANEPORT_HOST_VULKAN_PROBE_H
