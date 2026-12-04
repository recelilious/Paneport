// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "crash_copy.h"

#include <errno.h>
#include <inttypes.h>
#include <limits.h>
#include <signal.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <unistd.h>

static bool join(char *out, size_t size, const char *folder, const char *name) {
    const int length = snprintf(out, size, "%s/%s", folder, name);
    if (length <= 0) {
        return false;
    }
    return (size_t)length < size;
}

static bool remove_one(const char *folder, const char *name, char *error, size_t error_size) {
    char path[PATH_MAX];
    if (!join(path, sizeof path, folder, name)) {
        (void)snprintf(error, error_size, "the path of %s is too long", name);
        return false;
    }
    if (unlink(path) != 0 && errno != ENOENT) {
        char reason[128] = "unknown error";
        (void)strerror_r(errno, reason, sizeof reason);
        (void)snprintf(error, error_size, "cannot remove the old %s: %s", name, reason);
        return false;
    }
    return true;
}

bool pp_crash_copy_clear(const char *folder, char *error, size_t error_size) {
    if (!remove_one(folder, PP_CRASH_COPY_SOURCE_NAME, error, error_size)) {
        return false;
    }
    return remove_one(folder, PP_CRASH_COPY_TEMPORARY_NAME, error, error_size);
}

static uint64_t read_le(const unsigned char *bytes, size_t offset, size_t size) {
    uint64_t value = 0U;
    for (size_t index = 0; index < size; index++) {
        value |= (uint64_t)bytes[offset + index] << (8U * index);
    }
    return value;
}

static const char *signal_name(int number) {
    switch (number) {
    case 0:
        return "none, a test record";
    case SIGILL:
        return "SIGILL";
    case SIGTRAP:
        return "SIGTRAP";
    case SIGABRT:
        return "SIGABRT";
    case SIGBUS:
        return "SIGBUS";
    case SIGFPE:
        return "SIGFPE";
    case SIGSEGV:
        return "SIGSEGV";
    default:
        return "another signal";
    }
}

static const char *role_name(uint32_t role) {
    switch (role) {
    case 0U:
        return "other";
    case 1U:
        return "main";
    case 2U:
        return "host event thread";
    case 3U:
        return "guest thread";
    case 4U:
        return "translator thread";
    default:
        return "unknown";
    }
}

// The record's size for its version: 128 bytes for version 1, 160 for version 2; 0 for another.
static size_t size_of_version(uint64_t version) {
    if (version == 1U) {
        return PP_CRASH_COPY_RECORD_SIZE_V1;
    }
    if (version == 2U) {
        return PP_CRASH_COPY_RECORD_SIZE;
    }
    return 0U;
}

// Appends what version 2 adds: the link register and the fault that the guest or probe handler
// was called for when the record's fault came inside it, or none.
static void describe_version_2(const unsigned char *bytes, char *text, size_t size) {
    const size_t used = strlen(text);
    if (used >= size) {
        return;
    }
    const int first = (int)(int32_t)read_le(bytes, 136U, 4U);
    if (first == 0) {
        (void)snprintf(text + used, size - used,
                       "link register: 0x%016" PRIx64 "\n"
                       "first fault: none\n",
                       read_le(bytes, 128U, 8U));
        return;
    }
    (void)snprintf(text + used, size - used,
                   "link register: 0x%016" PRIx64 "\n"
                   "first fault signal: %d (%s)\n"
                   "first fault code: %d\n"
                   "first fault address: 0x%016" PRIx64 "\n"
                   "first fault program counter: 0x%016" PRIx64 "\n",
                   read_le(bytes, 128U, 8U), first, signal_name(first),
                   (int)(int32_t)read_le(bytes, 140U, 4U), read_le(bytes, 144U, 8U),
                   read_le(bytes, 152U, 8U));
}

void pp_crash_copy_describe(const unsigned char *bytes, size_t length, char *text, size_t size) {
    if (length != PP_CRASH_COPY_RECORD_SIZE_V1 && length != PP_CRASH_COPY_RECORD_SIZE) {
        (void)snprintf(text, size, "The record has %zu bytes, not %u or %u.\n", length,
                       PP_CRASH_COPY_RECORD_SIZE_V1, PP_CRASH_COPY_RECORD_SIZE);
        return;
    }
    if (memcmp(bytes, "PPCR", 4U) != 0) {
        (void)snprintf(text, size, "The record does not start with the magic PPCR.\n");
        return;
    }
    const uint64_t version = read_le(bytes, 4U, 2U);
    const size_t expected = size_of_version(version);
    if (expected == 0U) {
        (void)snprintf(text, size, "The record has version %" PRIu64 ", not 1 or 2.\n", version);
        return;
    }
    // The size field and the file's length are named apart, so that the summary says which of
    // them disagrees with the version.
    const uint64_t named_size = read_le(bytes, 6U, 2U);
    if (named_size != expected) {
        (void)snprintf(text, size,
                       "The record names a size of %" PRIu64 " bytes; a version %" PRIu64
                       " record has %zu.\n",
                       named_size, version, expected);
        return;
    }
    if (length != expected) {
        (void)snprintf(text, size,
                       "The file has %zu bytes; a version %" PRIu64
                       " crash record has exactly %zu.\n",
                       length, version, expected);
        return;
    }
    const int number = (int)(int32_t)read_le(bytes, 20U, 4U);
    const int code = (int)(int32_t)read_le(bytes, 24U, 4U);
    const uint32_t role = (uint32_t)read_le(bytes, 28U, 4U);
    char message[PP_CRASH_COPY_MESSAGE_END];
    size_t used = 0;
    // The message is text that a fault wrote: only printable ASCII goes into the summary.
    for (size_t index = 64U; index < PP_CRASH_COPY_MESSAGE_END && bytes[index] != 0U; index++) {
        message[used] = '.';
        if (bytes[index] >= 0x20U && bytes[index] < 0x7FU) {
            message[used] = (char)bytes[index];
        }
        used++;
    }
    message[used] = '\0';
    (void)snprintf(text, size,
                   "version: %" PRIu64 "\n"
                   "time: %" PRId64 " s and %" PRIu64 " ns since 1970-01-01 UTC\n"
                   "signal: %d (%s)\n"
                   "code: %d\n"
                   "thread role: %" PRIu32 " (%s)\n"
                   "fault address: 0x%016" PRIx64 "\n"
                   "program counter: 0x%016" PRIx64 "\n"
                   "test record: %s\n"
                   "message: %s\n",
                   version, (int64_t)read_le(bytes, 8U, 8U), read_le(bytes, 16U, 4U), number,
                   signal_name(number), code, role, role_name(role), read_le(bytes, 32U, 8U),
                   read_le(bytes, 40U, 8U), (bytes[48] & 1U) != 0U ? "yes" : "no", message);
    if (version == 2U) {
        describe_version_2(bytes, text, size);
    }
}

// Reads the file's first size bytes, and its whole size. Returns false when it cannot.
static bool read_file(const char *path, unsigned char *bytes, size_t size, size_t *head_length,
                      size_t *full_length) {
    FILE *file = fopen(path, "rb");
    if (file == NULL) {
        return false;
    }
    *head_length = fread(bytes, 1U, size, file);
    long end = -1;
    if (ferror(file) == 0 && fseek(file, 0, SEEK_END) == 0) {
        end = ftell(file);
    }
    (void)fclose(file);
    if (end < 0) {
        return false;
    }
    *full_length = (size_t)end;
    return true;
}

bool pp_crash_copy_collect(const char *folder, unsigned run, bool *found, char *name,
                           size_t name_size, char *error, size_t error_size) {
    *found = false;
    char source[PATH_MAX];
    if (!join(source, sizeof source, folder, PP_CRASH_COPY_SOURCE_NAME)) {
        (void)snprintf(error, error_size, "the path of the crash record is too long");
        return false;
    }
    if (access(source, F_OK) != 0) {
        return true;
    }
    char kept[PP_CRASH_COPY_NAME_SIZE];
    char summary_name[PP_CRASH_COPY_NAME_SIZE];
    char kept_path[PATH_MAX];
    char summary_path[PATH_MAX];
    const int kept_length = snprintf(kept, sizeof kept, "crash-record-run%u.bin", run);
    const int summary_length =
        snprintf(summary_name, sizeof summary_name, "crash-record-run%u.txt", run);
    if (kept_length <= 0 || (size_t)kept_length >= sizeof kept || summary_length <= 0 ||
        (size_t)summary_length >= sizeof summary_name || (size_t)kept_length >= name_size ||
        !join(kept_path, sizeof kept_path, folder, kept) ||
        !join(summary_path, sizeof summary_path, folder, summary_name)) {
        (void)snprintf(error, error_size, "the name of the crash record of run %u is too long",
                       run);
        return false;
    }
    // The bytes are read before the file moves, for the summary. The file itself moves whole, so
    // that a record of any size keeps its bytes.
    unsigned char head[PP_CRASH_COPY_RECORD_SIZE + 1U];
    size_t head_length = 0;
    size_t full_length = 0;
    const bool readable = read_file(source, head, sizeof head, &head_length, &full_length);
    if (rename(source, kept_path) != 0) {
        char reason[128] = "unknown error";
        (void)strerror_r(errno, reason, sizeof reason);
        (void)snprintf(error, error_size, "cannot keep the crash record as %s: %s", kept, reason);
        return false;
    }
    *found = true;
    (void)snprintf(name, name_size, "%s", kept);
    char text[1024];
    if (readable) {
        pp_crash_copy_describe(head, full_length, text, sizeof text);
    } else {
        (void)snprintf(text, sizeof text, "The record could not be read.\n");
    }
    FILE *file = fopen(summary_path, "wb");
    if (file == NULL || fputs(text, file) < 0 || fclose(file) != 0) {
        (void)snprintf(error, error_size, "cannot write %s", summary_name);
        return false;
    }
    return true;
}
