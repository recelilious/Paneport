// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The shader cache folder of a case with "shader_cache": the temporary folder that is made and
// removed, the listing of its files, and the comparison that tells whether a run changed them.

#include <limits.h>
#include <stdbool.h>
#include <stdio.h>
#include <string.h>
#include <sys/stat.h>
#include <sys/time.h>
#include <unistd.h>

#include "pp_check.h"
#include "prefix.h"
#include "shader_cache.h"

static void holds(const char *message, const char *part) {
    if (strstr(message, part) == NULL) {
        (void)fprintf(stderr, "the message \"%s\" does not hold \"%s\"\n", message, part);
        PP_CHECK(false);
    }
}

// Writes text into the file below folder, making its parent folder first when name has one.
static void write_file(const char *folder, const char *name, const char *text) {
    char path[PATH_MAX];
    PP_CHECK(snprintf(path, sizeof path, "%s/%s", folder, name) > 0);
    char *slash = strrchr(path, '/');
    *slash = '\0';
    (void)mkdir(path, 0755);
    *slash = '/';
    FILE *file = fopen(path, "wb");
    PP_CHECK(file != NULL);
    PP_CHECK(fputs(text, file) >= 0);
    PP_CHECK_EQUAL(fclose(file), 0);
}

// Sets the modification time of a file below folder to the given second.
static void touch(const char *folder, const char *name, long seconds) {
    char path[PATH_MAX];
    PP_CHECK(snprintf(path, sizeof path, "%s/%s", folder, name) > 0);
    const struct timeval times[2] = {{seconds, 0}, {seconds, 0}};
    PP_CHECK_EQUAL(utimes(path, times), 0);
}

static void make_and_remove(void) {
    char folder[PATH_MAX];
    char error[256] = "";
    PP_CHECK(pp_shader_cache_make(folder, sizeof folder, error, sizeof error));
    PP_CHECK(folder[0] == '/');
    pp_shader_cache_t listed;
    PP_CHECK(pp_shader_cache_read(folder, &listed, error, sizeof error));
    PP_CHECK_EQUAL(listed.count, 0);
    PP_CHECK(!pp_shader_cache_has_library(folder, &listed));
    pp_shader_cache_free(&listed);
    write_file(folder, "a.bin", "data");
    PP_CHECK(pp_prefix_remove(folder, error, sizeof error));
    struct stat status;
    PP_CHECK(stat(folder, &status) != 0);
    PP_CHECK(!pp_shader_cache_read(folder, &listed, error, sizeof error));
    holds(error, "cannot open");
}

static void libraries_are_found(void) {
    char folder[PATH_MAX];
    char error[256] = "";
    PP_CHECK(pp_shader_cache_make(folder, sizeof folder, error, sizeof error));
    write_file(folder, "empty.db", "no entry, MTL B");
    // What SQLite makes for a connection is not listed.
    write_file(folder, "empty.db-shm", "MTLB");
    write_file(folder, "empty.db-wal", "");
    pp_shader_cache_t listed;
    PP_CHECK(pp_shader_cache_read(folder, &listed, error, sizeof error));
    PP_CHECK_EQUAL(listed.count, 1);
    PP_CHECK(!pp_shader_cache_has_library(folder, &listed));
    pp_shader_cache_free(&listed);
    write_file(folder, "below/entry.db-wal", "key MMTLB value");
    PP_CHECK(pp_shader_cache_read(folder, &listed, error, sizeof error));
    PP_CHECK_EQUAL(listed.count, 2);
    PP_CHECK_TEXT(listed.files[0].path, "below/entry.db-wal");
    PP_CHECK_TEXT(listed.files[1].path, "empty.db");
    PP_CHECK(pp_shader_cache_has_library(folder, &listed));
    pp_shader_cache_free(&listed);
    PP_CHECK(pp_prefix_remove(folder, error, sizeof error));
}

static void changes_are_named(void) {
    char folder[PATH_MAX];
    char error[256] = "";
    char message[256] = "";
    PP_CHECK(pp_shader_cache_make(folder, sizeof folder, error, sizeof error));
    write_file(folder, "a.bin", "one");
    touch(folder, "a.bin", 1000000000L);
    pp_shader_cache_t first;
    pp_shader_cache_t later;
    PP_CHECK(pp_shader_cache_read(folder, &first, error, sizeof error));

    PP_CHECK(pp_shader_cache_read(folder, &later, error, sizeof error));
    PP_CHECK(pp_shader_cache_same(&first, &later, message, sizeof message));
    pp_shader_cache_free(&later);

    touch(folder, "a.bin", 1000000001L);
    PP_CHECK(pp_shader_cache_read(folder, &later, error, sizeof error));
    PP_CHECK(!pp_shader_cache_same(&first, &later, message, sizeof message));
    holds(message, "changed the shader cache file a.bin");
    pp_shader_cache_free(&later);

    write_file(folder, "a.bin", "longer");
    touch(folder, "a.bin", 1000000000L);
    PP_CHECK(pp_shader_cache_read(folder, &later, error, sizeof error));
    PP_CHECK(!pp_shader_cache_same(&first, &later, message, sizeof message));
    holds(message, "6 bytes");
    pp_shader_cache_free(&later);

    write_file(folder, "a.bin", "one");
    touch(folder, "a.bin", 1000000000L);
    write_file(folder, "b.bin", "new");
    PP_CHECK(pp_shader_cache_read(folder, &later, error, sizeof error));
    PP_CHECK(!pp_shader_cache_same(&first, &later, message, sizeof message));
    holds(message, "added the shader cache file b.bin");
    PP_CHECK(!pp_shader_cache_same(&later, &first, message, sizeof message));
    holds(message, "removed the shader cache file b.bin");
    pp_shader_cache_free(&later);
    pp_shader_cache_free(&first);
    PP_CHECK(pp_prefix_remove(folder, error, sizeof error));
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"make_and_remove", make_and_remove},
        {"libraries_are_found", libraries_are_found},
        {"changes_are_named", changes_are_named},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
