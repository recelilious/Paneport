// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The log of DXMT in a case with "frame_rate_cap" (S6.6.3): the names and the entry that the
// harness derives from the case, the folder that it makes in the prefix, and the check that the
// log holds the line that DXMT writes when it reads the cap.

#include <limits.h>
#include <stdbool.h>
#include <stdio.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

#include "dxmt_log.h"
#include "pp_check.h"
#include "prefix.h"
#include "shader_cache.h"

static void holds(const char *message, const char *part) {
    if (strstr(message, part) == NULL) {
        (void)fprintf(stderr, "the message \"%s\" does not hold \"%s\"\n", message, part);
        PP_CHECK(false);
    }
}

static void lacks(const char *message, const char *part) {
    if (strstr(message, part) != NULL) {
        (void)fprintf(stderr, "the message \"%s\" holds \"%s\"\n", message, part);
        PP_CHECK(false);
    }
}

// Makes a prefix with the folder paneport-tests on its drive C:, as the harness stages one.
static void make_prefix(char *prefix, size_t size) {
    char error[256];
    PP_CHECK(pp_shader_cache_make(prefix, size, error, sizeof error));
    char path[PATH_MAX];
    PP_CHECK(snprintf(path, sizeof path, "%s/drive_c", prefix) > 0);
    PP_CHECK_EQUAL(mkdir(path, 0755), 0);
    PP_CHECK(snprintf(path, sizeof path, "%s/drive_c/paneport-tests", prefix) > 0);
    PP_CHECK_EQUAL(mkdir(path, 0755), 0);
}

static void remove_prefix(const char *prefix) {
    char error[256];
    PP_CHECK(pp_prefix_remove(prefix, error, sizeof error));
}

// Writes text into the file of the log folder of the prefix.
static void write_log(const char *prefix, const char *name, const char *text) {
    char path[PATH_MAX];
    PP_CHECK(snprintf(path, sizeof path, "%s/%s/%s", prefix, PP_DXMT_LOG_PREFIX_FOLDER, name) > 0);
    FILE *file = fopen(path, "wb");
    PP_CHECK(file != NULL);
    PP_CHECK(fputs(text, file) >= 0);
    PP_CHECK_EQUAL(fclose(file), 0);
}

static void names_and_entry(void) {
    char text[128];
    PP_CHECK(pp_dxmt_log_entry(text, sizeof text));
    PP_CHECK_TEXT(text, "DXMT_LOG_PATH=C:\\paneport-tests\\dxmt-log");
    char tiny[8];
    PP_CHECK(!pp_dxmt_log_entry(tiny, sizeof tiny));
    PP_CHECK(pp_dxmt_log_file_name("d3d11_triangle.exe", text, sizeof text));
    PP_CHECK_TEXT(text, "d3d11_triangle_d3d11.log");
    PP_CHECK(pp_dxmt_log_file_name("Game.EXE", text, sizeof text));
    PP_CHECK_TEXT(text, "Game_d3d11.log");
    PP_CHECK(pp_dxmt_log_file_name("noextension", text, sizeof text));
    PP_CHECK_TEXT(text, "noextension_d3d11.log");
    PP_CHECK(!pp_dxmt_log_file_name("d3d11_triangle.exe", tiny, sizeof tiny));
    PP_CHECK(pp_dxmt_log_line(30U, text, sizeof text));
    PP_CHECK_TEXT(text, "Found config env: d3d11.preferredMaxFrameRate=30");
    PP_CHECK(!pp_dxmt_log_line(30U, tiny, sizeof tiny));
    // The folder as a Windows path is short enough for the variable's read with MAX_PATH.
    PP_CHECK(strlen(PP_DXMT_LOG_WINDOWS_FOLDER) < 200U);
}

static void folder_is_made_clean(void) {
    char prefix[PATH_MAX];
    char error[256];
    make_prefix(prefix, sizeof prefix);
    PP_CHECK(pp_dxmt_log_prepare(prefix, error, sizeof error));
    write_log(prefix, "old_d3d11.log", "info:  old\n");
    // A second preparation keeps the folder and removes what an earlier run left in it.
    PP_CHECK(pp_dxmt_log_prepare(prefix, error, sizeof error));
    char path[PATH_MAX];
    PP_CHECK(snprintf(path, sizeof path, "%s/%s/old_d3d11.log", prefix, PP_DXMT_LOG_PREFIX_FOLDER) >
             0);
    PP_CHECK(access(path, F_OK) != 0);
    remove_prefix(prefix);
    // A prefix without the folder paneport-tests cannot hold the log folder.
    PP_CHECK(pp_shader_cache_make(prefix, sizeof prefix, error, sizeof error));
    PP_CHECK(!pp_dxmt_log_prepare(prefix, error, sizeof error));
    holds(error, "cannot make");
    remove_prefix(prefix);
}

static void line_is_found(void) {
    char prefix[PATH_MAX];
    char error[256];
    char message[512];
    make_prefix(prefix, sizeof prefix);
    PP_CHECK(pp_dxmt_log_prepare(prefix, error, sizeof error));
    write_log(prefix, "d3d11_triangle_d3d11.log",
              "info:  DXMT: something else\r\n"
              "info:  Found config env: d3d11.preferredMaxFrameRate=30\r\n"
              "info:  more\n");
    PP_CHECK(pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 30U, message, sizeof message));
    // The line without a level, and the last line without a line end, count too.
    write_log(prefix, "d3d11_triangle_d3d11.log",
              "Found config env: d3d11.preferredMaxFrameRate=45");
    PP_CHECK(pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 45U, message, sizeof message));
    // DXMT logs the whole value of DXMT_CONFIG: the cap may be one of several entries, in any
    // place, with white space around the entry and a carriage return after it.
    write_log(prefix, "d3d11_triangle_d3d11.log",
              "info:  Found config env: d3d11.preferredMaxFrameRate=30;x=1\n"
              "info:  Found config env: x=1;d3d11.preferredMaxFrameRate=31\n"
              "info:  Found config env: x=1; d3d11.preferredMaxFrameRate = 32 ;y=2\r\n");
    PP_CHECK(pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 30U, message, sizeof message));
    PP_CHECK(pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 31U, message, sizeof message));
    PP_CHECK(pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 32U, message, sizeof message));
    // With the cap twice in a value, the last entry is the one that DXMT uses.
    write_log(prefix, "d3d11_triangle_d3d11.log",
              "info:  Found config env: d3d11.preferredMaxFrameRate=60;"
              "d3d11.preferredMaxFrameRate=30\n");
    PP_CHECK(pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 30U, message, sizeof message));
    PP_CHECK(!pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 60U, message, sizeof message));
    write_log(prefix, "d3d11_triangle_d3d11.log",
              "info:  Found config env: d3d11.preferredMaxFrameRate=30;"
              "d3d11.preferredMaxFrameRate=60\n");
    PP_CHECK(!pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 30U, message, sizeof message));
    // A value without the cap, or with a cap of another option's name, is no line of the cap.
    write_log(prefix, "d3d11_triangle_d3d11.log",
              "info:  Found config env: x=30;d3d11.preferredMaxFrameRateX=30\n");
    PP_CHECK(!pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 30U, message, sizeof message));
    remove_prefix(prefix);
}

static void line_is_missing(void) {
    char prefix[PATH_MAX];
    char error[256];
    char message[512];
    make_prefix(prefix, sizeof prefix);
    PP_CHECK(pp_dxmt_log_prepare(prefix, error, sizeof error));
    // Another cap, a longer number that ends the same way, a number with text on it, text before
    // the message without a space, and the message in the middle of a line are not the line.
    write_log(prefix, "d3d11_triangle_d3d11.log",
              "info:  Found config env: d3d11.preferredMaxFrameRate=60\n"
              "info:  Found config env: d3d11.preferredMaxFrameRate=130\n"
              "info:  xFound config env: d3d11.preferredMaxFrameRate=30\n"
              "info:  Found config env: d3d11.preferredMaxFrameRate=30x\n");
    PP_CHECK(!pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 30U, message, sizeof message));
    holds(message, "drive_c/paneport-tests/dxmt-log/d3d11_triangle_d3d11.log");
    holds(message, "C:\\paneport-tests\\dxmt-log\\d3d11_triangle_d3d11.log");
    holds(message, "\"Found config env: d3d11.preferredMaxFrameRate=30\"");
    // The message names the file and the line, and nothing of the log's content, and no path of
    // the prefix's host folder.
    lacks(message, "=130");
    lacks(message, prefix);
    // A long line that holds the message only in a later part of it does not count.
    char text[2048];
    (void)memset(text, 'x', sizeof text);
    (void)snprintf(text + 700, sizeof text - 700,
                   " Found config env: d3d11.preferredMaxFrameRate=30\n");
    write_log(prefix, "d3d11_triangle_d3d11.log", text);
    PP_CHECK(!pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 30U, message, sizeof message));
    // A line of more than one buffer is not judged by its first part, which here ends exactly with
    // the expected text in the middle of the line.
    const char *wanted = " Found config env: d3d11.preferredMaxFrameRate=30";
    (void)memset(text, 'x', sizeof text);
    (void)memcpy(text + 511U - strlen(wanted), wanted, strlen(wanted));
    text[600] = '\n';
    text[601] = '\0';
    write_log(prefix, "d3d11_triangle_d3d11.log", text);
    PP_CHECK(!pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 30U, message, sizeof message));
    remove_prefix(prefix);
}

// S8.4.1: what the log says last of the scaler, and nothing else of the log.
static void scaler_is_named(void) {
    char prefix[PATH_MAX];
    char error[256];
    char message[512];
    make_prefix(prefix, sizeof prefix);
    PP_CHECK(pp_dxmt_log_prepare(prefix, error, sizeof error));
    PP_CHECK(!pp_dxmt_log_scaler(prefix, "d3d11_triangle.exe", message, sizeof message));
    holds(message, "wrote no log at drive_c/paneport-tests/dxmt-log/d3d11_triangle_d3d11.log");
    write_log(prefix, "d3d11_triangle_d3d11.log",
              "info:  hidden content\n"
              "info:  xMetalFX: spatial scaler, 1x1 to 2x2\n"
              "warn:  MetalFX: d3d11.metalSpatialUpscaleSize is not a size: x\n");
    PP_CHECK(!pp_dxmt_log_scaler(prefix, "d3d11_triangle.exe", message, sizeof message));
    holds(message, "says nothing of a scaler");
    lacks(message, "hidden content");
    lacks(message, prefix);
    write_log(prefix, "d3d11_triangle_d3d11.log",
              "info:  hidden content\n"
              "info:  MetalFX: spatial scaler, 1311x603 to 2622x1206\r\n"
              "info:  more\n");
    PP_CHECK(pp_dxmt_log_scaler(prefix, "d3d11_triangle.exe", message, sizeof message));
    PP_CHECK_TEXT(message, "spatial scaler, 1311x603 to 2622x1206");
    write_log(prefix, "d3d11_triangle_d3d11.log",
              "info:  MetalFX: spatial scaler, 1x1 to 2x2\n"
              "warn:  MetalFX: no spatial scaler, 2x2 to 4x4: no support");
    PP_CHECK(pp_dxmt_log_scaler(prefix, "d3d11_triangle.exe", message, sizeof message));
    PP_CHECK_TEXT(message, "no spatial scaler, 2x2 to 4x4: no support");
    remove_prefix(prefix);
}

static void log_is_missing(void) {
    char prefix[PATH_MAX];
    char error[256];
    char message[512];
    make_prefix(prefix, sizeof prefix);
    PP_CHECK(pp_dxmt_log_prepare(prefix, error, sizeof error));
    PP_CHECK(!pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 30U, message, sizeof message));
    holds(message, "wrote no log at drive_c/paneport-tests/dxmt-log/d3d11_triangle_d3d11.log");
    holds(message, "The folder holds no file.");
    // With another file there, the message names it, so that a different file name shows.
    write_log(prefix, "other_d3d11.log", "info:  hidden content\n");
    PP_CHECK(!pp_dxmt_log_check(prefix, "d3d11_triangle.exe", 30U, message, sizeof message));
    holds(message, "It holds: other_d3d11.log");
    lacks(message, "hidden content");
    remove_prefix(prefix);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"names_and_entry", names_and_entry}, {"folder_is_made_clean", folder_is_made_clean},
        {"line_is_found", line_is_found},     {"line_is_missing", line_is_missing},
        {"log_is_missing", log_is_missing},   {"scaler_is_named", scaler_is_named},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
