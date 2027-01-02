// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Runs every row of the Vulkan probe on a Mac, as the page of the device test flavor does, and
// prints the lines. It is not part of the CMake build: the trial workflow compiles it together
// with the files of src/native/host/vulkan. With a second library, K10 and K11 run with it first,
// as the rows K10f and K11f. PP_PROBE_ROWS, such as ",K4,K9,", keeps the run to those rows,
// and PP_PROBE_NEW_DEVICE gives every row a new device, as after the app was away.
//
//   vulkan_probe_tool <library> [<second library>]

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "vulkan/vulkan_probe.h"

static int run(const char *id, const char *library, uint32_t row, uint32_t *flags) {
    static char text[4096];
    const char *const wanted = getenv("PP_PROBE_ROWS");
    char name[16];
    (void)snprintf(name, sizeof name, ",%s,", id);
    if (wanted != NULL && strstr(wanted, name) == NULL) {
        return 0;
    }
    printf("%s start\n", id);
    (void)fflush(stdout);
    const int result = pp_vulkan_probe(library, NULL, row, *flags, text, sizeof text);
    if (result != PP_PROBE_DONE) {
        printf("%s refused %d\n", id, result);
        return 1;
    }
    printf("%s %s\n", id, text);
    (void)fflush(stdout);
    // After a map that cannot be used, the later rows read through imported memory.
    if (row == PP_PROBE_K4 && strncmp(text, "PASS", 4U) != 0) {
        *flags |= PP_PROBE_FLAG_NO_PLAIN_MAP;
    }
    return 0;
}

int main(int argc, char **argv) {
    if (argc < 2 || argc > 3) {
        (void)fprintf(stderr, "usage: vulkan_probe_tool <library> [<second library>]\n");
        return 2;
    }
    static const struct {
        const char *id;
        uint32_t row;
    } rows[] = {
        {"M1", PP_PROBE_M1}, {"M2", PP_PROBE_M2}, {"M3", PP_PROBE_M3}, {"K0", PP_PROBE_K0},
        {"K1", PP_PROBE_K1}, {"K2", PP_PROBE_K2}, {"K3", PP_PROBE_K3}, {"K4", PP_PROBE_K4},
        {"K9", PP_PROBE_K9}, {"K5", PP_PROBE_K5}, {"K6", PP_PROBE_K6}, {"K7", PP_PROBE_K7},
    };
    static const struct {
        const char *id;
        uint32_t row;
    } last[] = {{"K10", PP_PROBE_K10}, {"K11", PP_PROBE_K11}, {"K8", PP_PROBE_K8}};
    uint32_t flags = getenv("PP_PROBE_NEW_DEVICE") != NULL ? PP_PROBE_FLAG_NEW_DEVICE : 0U;
    int failures = 0;
    for (size_t i = 0U; i < sizeof rows / sizeof rows[0]; i++) {
        failures += run(rows[i].id, argv[1], rows[i].row, &flags);
    }
    if (argc == 3) {
        failures += run("K10f", argv[2], PP_PROBE_K10, &flags);
        failures += run("K11f", argv[2], PP_PROBE_K11, &flags);
    }
    for (size_t i = 0U; i < sizeof last / sizeof last[0]; i++) {
        failures += run(last[i].id, argv[1], last[i].row, &flags);
    }
    return failures == 0 ? 0 : 1;
}
