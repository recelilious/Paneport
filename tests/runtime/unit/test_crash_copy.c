// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The parent's handling of a crash record (crash_copy.h), with records that the tests plant in a
// folder of their own: the record moves to a name with the run's number and keeps its bytes, the
// text beside it decodes the layout, a stale record is cleared before a run, and a folder without
// a record gives none.

#include <limits.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

#include "crash_copy.h"
#include "pp_check.h"

static void make_folder(char *folder, size_t size) {
    PP_CHECK(snprintf(folder, size, "/tmp/paneport-crash-XXXXXX") > 0);
    PP_CHECK(mkdtemp(folder) != NULL);
}

static void path_of(char *out, size_t size, const char *folder, const char *name) {
    const int length = snprintf(out, size, "%s/%s", folder, name);
    PP_CHECK(length > 0 && (size_t)length < size);
}

static void write_bytes(const char *folder, const char *name, const unsigned char *bytes,
                        size_t length) {
    char path[PATH_MAX];
    path_of(path, sizeof path, folder, name);
    FILE *file = fopen(path, "wb");
    PP_CHECK(file != NULL);
    PP_CHECK_EQUAL(fwrite(bytes, 1U, length, file), length);
    PP_CHECK_EQUAL(fclose(file), 0);
}

// Reads a file whole into buffer, NUL-terminated; returns its length.
static size_t read_all(const char *folder, const char *name, unsigned char *buffer, size_t size) {
    char path[PATH_MAX];
    path_of(path, sizeof path, folder, name);
    FILE *file = fopen(path, "rb");
    PP_CHECK(file != NULL);
    memset(buffer, 0, size);
    const size_t length = fread(buffer, 1U, size - 1U, file);
    PP_CHECK_EQUAL(fclose(file), 0);
    return length;
}

static bool exists(const char *folder, const char *name) {
    char path[PATH_MAX];
    path_of(path, sizeof path, folder, name);
    return access(path, F_OK) == 0;
}

static void remove_folder(const char *folder) {
    static const char *const names[] = {
        "crash-record.bin",      "crash-record.tmp",      "crash-record-run1.bin",
        "crash-record-run1.txt", "crash-record-run4.bin", "crash-record-run4.txt",
    };
    for (size_t index = 0; index < sizeof names / sizeof names[0]; index++) {
        char path[PATH_MAX];
        path_of(path, sizeof path, folder, names[index]);
        (void)unlink(path);
    }
    PP_CHECK_EQUAL(rmdir(folder), 0);
}

static void put_le(unsigned char *record, size_t offset, size_t size, uint64_t value) {
    for (size_t index = 0; index < size; index++) {
        record[offset + index] = (unsigned char)(value >> (8U * index));
    }
}

// A record of a SIGILL on a guest thread, laid out as native-host.md section 8 has version 2,
// whose fault came inside the guest handler, which a SIGSEGV had opened.
static void plant_record(unsigned char *record) {
    memset(record, 0, PP_CRASH_COPY_RECORD_SIZE);
    static const unsigned char magic[] = {0x50, 0x50, 0x43, 0x52};
    memcpy(record, magic, sizeof magic);
    put_le(record, 4U, 2U, 2U);
    put_le(record, 6U, 2U, 160U);
    put_le(record, 8U, 8U, UINT64_C(1700000000));
    put_le(record, 16U, 4U, 5U);
    put_le(record, 20U, 4U, 4U);
    put_le(record, 24U, 4U, 1U);
    put_le(record, 28U, 4U, 3U);
    put_le(record, 32U, 8U, UINT64_C(0x1122334455667788));
    put_le(record, 40U, 8U, UINT64_C(0x0000000104460abc));
    static const char message[] = "fault in the guest";
    memcpy(record + 64U, message, sizeof message);
    put_le(record, 128U, 8U, UINT64_C(0x0000000104460a00));
    put_le(record, 136U, 4U, 11U);
    put_le(record, 140U, 4U, 2U);
    put_le(record, 144U, 8U, UINT64_C(0x0000000000000108));
    put_le(record, 152U, 8U, UINT64_C(0x0000000300001000));
}

// The same record as version 1 wrote it: 128 bytes, without the link register and first fault.
static void plant_record_version_1(unsigned char *record) {
    plant_record(record);
    put_le(record, 4U, 2U, 1U);
    put_le(record, 6U, 2U, 128U);
}

// Collects the record of the given bytes as run 1 and reads its summary into text.
static void summarize(const unsigned char *bytes, size_t length, char *text, size_t size) {
    char folder[PATH_MAX];
    make_folder(folder, sizeof folder);
    write_bytes(folder, "crash-record.bin", bytes, length);
    bool found = false;
    char name[PP_CRASH_COPY_NAME_SIZE];
    char error[256];
    PP_CHECK(pp_crash_copy_collect(folder, 1U, &found, name, sizeof name, error, sizeof error));
    PP_CHECK(found);
    memset(text, 0, size);
    (void)read_all(folder, "crash-record-run1.txt", (unsigned char *)text, size - 1U);
    remove_folder(folder);
}

static void record_kept_with_run_number(void) {
    char folder[PATH_MAX];
    make_folder(folder, sizeof folder);
    unsigned char record[PP_CRASH_COPY_RECORD_SIZE];
    plant_record(record);
    write_bytes(folder, "crash-record.bin", record, sizeof record);
    bool found = false;
    char name[PP_CRASH_COPY_NAME_SIZE];
    char error[256];
    PP_CHECK(pp_crash_copy_collect(folder, 4U, &found, name, sizeof name, error, sizeof error));
    PP_CHECK(found);
    PP_CHECK_TEXT(name, "crash-record-run4.bin");
    // The bytes are the record's own, and the host's name is free for the next run.
    unsigned char kept[256];
    PP_CHECK_EQUAL(read_all(folder, name, kept, sizeof kept), sizeof record);
    PP_CHECK(memcmp(kept, record, sizeof record) == 0);
    PP_CHECK(!exists(folder, "crash-record.bin"));
    PP_CHECK(exists(folder, "crash-record-run4.txt"));
    remove_folder(folder);
}

static void summary_decoded(void) {
    unsigned char record[PP_CRASH_COPY_RECORD_SIZE];
    plant_record(record);
    char text[1024];
    summarize(record, sizeof record, text, sizeof text);
    PP_CHECK(strstr(text, "version: 2\n") != NULL);
    PP_CHECK(strstr(text, "signal: 4 (SIGILL)\n") != NULL);
    PP_CHECK(strstr(text, "code: 1\n") != NULL);
    PP_CHECK(strstr(text, "thread role: 3 (guest thread)\n") != NULL);
    PP_CHECK(strstr(text, "fault address: 0x1122334455667788\n") != NULL);
    PP_CHECK(strstr(text, "program counter: 0x0000000104460abc\n") != NULL);
    PP_CHECK(strstr(text, "time: 1700000000 s and 5 ns") != NULL);
    PP_CHECK(strstr(text, "test record: no\n") != NULL);
    PP_CHECK(strstr(text, "message: fault in the guest\n") != NULL);
    PP_CHECK(strstr(text, "link register: 0x0000000104460a00\n") != NULL);
    PP_CHECK(strstr(text, "first fault signal: 11 (SIGSEGV)\n") != NULL);
    PP_CHECK(strstr(text, "first fault code: 2\n") != NULL);
    PP_CHECK(strstr(text, "first fault address: 0x0000000000000108\n") != NULL);
    PP_CHECK(strstr(text, "first fault program counter: 0x0000000300001000\n") != NULL);
}

// A record of version 2 whose fault did not come inside a handler names no first fault.
static void summary_without_first_fault(void) {
    unsigned char record[PP_CRASH_COPY_RECORD_SIZE];
    plant_record(record);
    memset(record + 136U, 0, 24U);
    char text[1024];
    summarize(record, sizeof record, text, sizeof text);
    PP_CHECK(strstr(text, "link register: 0x0000000104460a00\n") != NULL);
    PP_CHECK(strstr(text, "first fault: none\n") != NULL);
    PP_CHECK(strstr(text, "first fault signal") == NULL);
}

// A record of version 1, from a build before version 2, still reads, without the new fields.
static void summary_of_version_1(void) {
    unsigned char record[PP_CRASH_COPY_RECORD_SIZE];
    plant_record_version_1(record);
    char text[1024];
    summarize(record, PP_CRASH_COPY_RECORD_SIZE_V1, text, sizeof text);
    PP_CHECK(strstr(text, "version: 1\n") != NULL);
    PP_CHECK(strstr(text, "signal: 4 (SIGILL)\n") != NULL);
    PP_CHECK(strstr(text, "message: fault in the guest\n") != NULL);
    PP_CHECK(strstr(text, "link register") == NULL);
    PP_CHECK(strstr(text, "first fault") == NULL);
}

// A file length or a size field that disagrees with the version, and an unknown version, are
// named, not decoded.
static void summary_of_mismatched_version(void) {
    unsigned char record[PP_CRASH_COPY_RECORD_SIZE];
    plant_record_version_1(record);
    char text[1024];
    summarize(record, sizeof record, text, sizeof text);
    PP_CHECK_TEXT(text, "The file has 160 bytes; a version 1 crash record has exactly 128.\n");
    plant_record(record);
    put_le(record, 6U, 2U, 128U);
    summarize(record, sizeof record, text, sizeof text);
    PP_CHECK_TEXT(text, "The record names a size of 128 bytes; a version 2 record has 160.\n");
    plant_record(record);
    put_le(record, 4U, 2U, 3U);
    summarize(record, sizeof record, text, sizeof text);
    PP_CHECK_TEXT(text, "The record has version 3, not 1 or 2.\n");
}

static void stale_record_cleared(void) {
    char folder[PATH_MAX];
    make_folder(folder, sizeof folder);
    unsigned char record[PP_CRASH_COPY_RECORD_SIZE];
    plant_record(record);
    write_bytes(folder, "crash-record.bin", record, sizeof record);
    write_bytes(folder, "crash-record.tmp", record, 10U);
    char error[256];
    PP_CHECK(pp_crash_copy_clear(folder, error, sizeof error));
    PP_CHECK(!exists(folder, "crash-record.bin"));
    PP_CHECK(!exists(folder, "crash-record.tmp"));
    // Clearing a folder that holds none is not an error.
    PP_CHECK(pp_crash_copy_clear(folder, error, sizeof error));
    // After the clear, the run's collect finds nothing from the run before.
    bool found = true;
    char name[PP_CRASH_COPY_NAME_SIZE];
    PP_CHECK(pp_crash_copy_collect(folder, 2U, &found, name, sizeof name, error, sizeof error));
    PP_CHECK(!found);
    remove_folder(folder);
}

static void no_record_no_file(void) {
    char folder[PATH_MAX];
    make_folder(folder, sizeof folder);
    bool found = true;
    char name[PP_CRASH_COPY_NAME_SIZE] = "untouched";
    char error[256];
    PP_CHECK(pp_crash_copy_collect(folder, 1U, &found, name, sizeof name, error, sizeof error));
    PP_CHECK(!found);
    PP_CHECK_TEXT(name, "untouched");
    PP_CHECK(!exists(folder, "crash-record-run1.bin"));
    PP_CHECK(!exists(folder, "crash-record-run1.txt"));
    remove_folder(folder);
}

// A file of another size is not decoded, but it is kept as it is.
static void odd_sized_record_kept(void) {
    char folder[PATH_MAX];
    make_folder(folder, sizeof folder);
    unsigned char bytes[300];
    memset(bytes, 0x5A, sizeof bytes);
    write_bytes(folder, "crash-record.bin", bytes, sizeof bytes);
    bool found = false;
    char name[PP_CRASH_COPY_NAME_SIZE];
    char error[256];
    PP_CHECK(pp_crash_copy_collect(folder, 1U, &found, name, sizeof name, error, sizeof error));
    PP_CHECK(found);
    unsigned char kept[512];
    PP_CHECK_EQUAL(read_all(folder, name, kept, sizeof kept), sizeof bytes);
    PP_CHECK(memcmp(kept, bytes, sizeof bytes) == 0);
    unsigned char text[256];
    (void)read_all(folder, "crash-record-run1.txt", text, sizeof text);
    PP_CHECK_TEXT((const char *)text, "The record has 300 bytes, not 128 or 160.\n");
    remove_folder(folder);
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"record_kept_with_run_number", record_kept_with_run_number},
        {"summary_decoded", summary_decoded},
        {"summary_without_first_fault", summary_without_first_fault},
        {"summary_of_version_1", summary_of_version_1},
        {"summary_of_mismatched_version", summary_of_mismatched_version},
        {"stale_record_cleared", stale_record_cleared},
        {"no_record_no_file", no_record_no_file},
        {"odd_sized_record_kept", odd_sized_record_kept},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
