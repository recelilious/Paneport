// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The log of DXMT in a case with "frame_rate_cap" or "drawable": the folder that DXMT_LOG_PATH
// names, the check that the file holds the line that DXMT logs when it reads the cap, and the
// line that says how it scales the frames (dxmt_log.h).

#include "dxmt_log.h"

#include <ctype.h>
#include <dirent.h>
#include <errno.h>
#include <limits.h>
#include <stdio.h>
#include <string.h>
#include <strings.h>
#include <sys/stat.h>
#include <unistd.h>

// DXMT's logger writes a level, "info:  " for the line of interest here, before each message.
// The message must have a space before it or nothing, and the value of DXMT_CONFIG follows it.
#define PP_DXMT_LOG_SUFFIX "_d3d11.log"
#define PP_DXMT_LOG_MESSAGE "Found config env: "
#define PP_DXMT_LOG_SCALER_MESSAGE "MetalFX: "
#define PP_DXMT_LOG_WITH_SCALER "spatial scaler, "
#define PP_DXMT_LOG_WITHOUT_SCALER "no spatial scaler, "
#define PP_DXMT_LOG_KEY "d3d11.preferredMaxFrameRate"
#define PP_DXMT_LOG_DIGITS 9U
#define PP_DXMT_LOG_FILE_NAMES 8U

// Whether a call of snprintf that returned written wrote its whole output, with room for the end,
// into a buffer of size bytes.
static bool fits(int written, size_t size) {
    if (written <= 0) {
        return false;
    }
    return (size_t)written < size;
}

bool pp_dxmt_log_entry(char *entry, size_t size) {
    const int length =
        snprintf(entry, size, "%s=%s", PP_DXMT_LOG_VARIABLE, PP_DXMT_LOG_WINDOWS_FOLDER);
    return fits(length, size);
}

bool pp_dxmt_log_file_name(const char *program, char *name, size_t size) {
    size_t length = strlen(program);
    if (length >= 4U && strcasecmp(program + length - 4U, ".exe") == 0) {
        length -= 4U;
    }
    const int written = snprintf(name, size, "%.*s%s", (int)length, program, PP_DXMT_LOG_SUFFIX);
    return fits(written, size);
}

bool pp_dxmt_log_line(unsigned cap, char *line, size_t size) {
    const int written = snprintf(line, size, "%s%s=%u", PP_DXMT_LOG_MESSAGE, PP_DXMT_LOG_KEY, cap);
    return fits(written, size);
}

// Writes base, folder and name joined by the separator into path.
static bool log_path(const char *base, const char *separator, const char *folder, const char *name,
                     char *path, size_t size) {
    const int written =
        snprintf(path, size, "%s%s%s%s%s", base, separator, folder, separator, name);
    return fits(written, size);
}

bool pp_dxmt_log_prepare(const char *prefix, char *error, size_t error_size) {
    char folder[PATH_MAX];
    const int written = snprintf(folder, sizeof folder, "%s/%s", prefix, PP_DXMT_LOG_PREFIX_FOLDER);
    if (written <= 0 || (size_t)written >= sizeof folder) {
        (void)snprintf(error, error_size, "the path of the folder of DXMT's log is too long");
        return false;
    }
    if (mkdir(folder, 0755) != 0 && errno != EEXIST) {
        char reason[128] = "unknown error";
        (void)strerror_r(errno, reason, sizeof reason);
        (void)snprintf(error, error_size, "cannot make %s below the prefix: %s",
                       PP_DXMT_LOG_PREFIX_FOLDER, reason);
        return false;
    }
    DIR *directory = opendir(folder);
    if (directory == NULL) {
        char reason[128] = "unknown error";
        (void)strerror_r(errno, reason, sizeof reason);
        (void)snprintf(error, error_size, "cannot read %s below the prefix: %s",
                       PP_DXMT_LOG_PREFIX_FOLDER, reason);
        return false;
    }
    bool clean = true;
    const struct dirent *entry = NULL;
    // The harness reads the folder on one thread, so readdir's static state is no concern.
    while ((entry = readdir(directory)) != NULL) { // NOLINT(concurrency-mt-unsafe)
        char path[PATH_MAX + 1];
        if (strcmp(entry->d_name, ".") == 0 || strcmp(entry->d_name, "..") == 0) {
            continue;
        }
        if (snprintf(path, sizeof path, "%s/%s", folder, entry->d_name) >= (int)sizeof path ||
            unlink(path) != 0) {
            clean = false;
        }
    }
    (void)closedir(directory);
    if (!clean) {
        (void)snprintf(error, error_size, "cannot empty %s below the prefix",
                       PP_DXMT_LOG_PREFIX_FOLDER);
    }
    return clean;
}

// Whether c is white space as DXMT reads its configuration: a space or a tab (a carriage return
// is taken off the end of a line before).
static bool is_white(char c) {
    if (c == ' ') {
        return true;
    }
    return c == '\t';
}

static const char *skip_white(const char *text, const char *end) {
    while (text < end && is_white(*text)) {
        text++;
    }
    return text;
}

// Reads one entry of the value that DXMT logged, length bytes long. When the entry sets the cap, it
// stores the whole number that it gives in *cap, or UINT_MAX when the value is no whole number,
// and returns true.
static bool read_cap_entry(const char *entry, size_t length, unsigned *cap) {
    const size_t key_length = strlen(PP_DXMT_LOG_KEY);
    const char *end = entry + length;
    entry = skip_white(entry, end);
    if ((size_t)(end - entry) < key_length || strncmp(entry, PP_DXMT_LOG_KEY, key_length) != 0) {
        return false;
    }
    entry = skip_white(entry + key_length, end);
    if (entry == end || *entry != '=') {
        return false;
    }
    entry = skip_white(entry + 1, end);
    unsigned value = 0U;
    size_t digits = 0U;
    while (entry < end && digits < PP_DXMT_LOG_DIGITS && isdigit((unsigned char)*entry) != 0) {
        value = (value * 10U) + (unsigned)(*entry - '0');
        digits++;
        entry++;
    }
    *cap = UINT_MAX;
    if (digits > 0U && (entry == end || is_white(*entry))) {
        *cap = value;
    }
    return true;
}

// Whether the line, without its line end, is DXMT's line for the cap: the message after a level
// (nothing or a space before it) with the whole value of DXMT_CONFIG after it, whose entries are
// apart by semicolons, and whose last entry for the cap is the one that DXMT uses and must be the
// expected cap.
static bool is_the_line(const char *text, size_t length, unsigned cap) {
    while (length > 0U && (text[length - 1U] == '\n' || text[length - 1U] == '\r')) {
        length--;
    }
    const size_t message_length = strlen(PP_DXMT_LOG_MESSAGE);
    const char *end = text + length;
    for (const char *at = text; (size_t)(end - at) >= message_length; at++) {
        if (memcmp(at, PP_DXMT_LOG_MESSAGE, message_length) != 0 || (at != text && at[-1] != ' ')) {
            continue;
        }
        bool seen = false;
        unsigned last = 0U;
        const char *entry = at + message_length;
        for (;;) {
            const char *semicolon = memchr(entry, ';', (size_t)(end - entry));
            const char *stop = semicolon == NULL ? end : semicolon;
            unsigned entry_cap = 0U;
            if (read_cap_entry(entry, (size_t)(stop - entry), &entry_cap)) {
                seen = true;
                last = entry_cap;
            }
            if (semicolon == NULL) {
                break;
            }
            entry = semicolon + 1;
        }
        if (!seen) {
            return false;
        }
        return last == cap;
    }
    return false;
}

// A log that is read line by line. A line is judged when it is whole in the buffer: it ends there
// with a line end or with the file. A longer line is never one of the lines looked for, since
// DXMT's are short.
typedef struct log_reader_t {
    char line[512];
    // Whether the last read ended in the middle of a line.
    bool inside;
    // Whether the last read found the end of the file, after which nothing may be read.
    bool at_end;
} log_reader_t;

// Reads the file's next whole line, without its line end, into the reader. Returns false at the
// end.
static bool next_line(FILE *file, log_reader_t *reader) {
    while (!reader->at_end && fgets(reader->line, sizeof reader->line, file) != NULL) {
        const bool began_inside = reader->inside;
        bool is_cut = strchr(reader->line, '\n') == NULL;
        reader->inside = is_cut;
        if (is_cut) {
            const int next = fgetc(file);
            is_cut = next != EOF;
            if (is_cut) {
                (void)ungetc(next, file);
            } else {
                reader->at_end = true;
            }
        }
        if (!began_inside && !is_cut) {
            char *line_end = strpbrk(reader->line, "\r\n");
            if (line_end != NULL) {
                *line_end = '\0';
            }
            return true;
        }
    }
    return false;
}

// Whether one of the file's lines is the line of the cap.
static bool holds_line(FILE *file, unsigned cap) {
    log_reader_t reader = {0};
    while (next_line(file, &reader)) {
        if (is_the_line(reader.line, strlen(reader.line), cap)) {
            return true;
        }
    }
    return false;
}

// Whether text starts with start.
static bool starts_with(const char *text, const char *start) {
    return strncmp(text, start, strlen(start)) == 0;
}

// What a line says of the scaler, or NULL when it is another line: the message comes after a
// level, with nothing or a space before it.
static const char *scaler_text(const char *line) {
    const char *at = strstr(line, PP_DXMT_LOG_SCALER_MESSAGE);
    if (at == NULL || (at != line && at[-1] != ' ')) {
        return NULL;
    }
    at += strlen(PP_DXMT_LOG_SCALER_MESSAGE);
    if (starts_with(at, PP_DXMT_LOG_WITH_SCALER) || starts_with(at, PP_DXMT_LOG_WITHOUT_SCALER)) {
        return at;
    }
    return NULL;
}

// Appends the names of the regular files of the folder to message, for a failure that says the
// log is not there: the names only, and at most PP_DXMT_LOG_FILE_NAMES of them.
static void append_names(const char *folder, char *message, size_t size) {
    DIR *directory = opendir(folder);
    if (directory == NULL) {
        return;
    }
    unsigned count = 0U;
    const struct dirent *entry = NULL;
    // One thread reads the folder, as above.
    while ((entry = readdir(directory)) != NULL && // NOLINT(concurrency-mt-unsafe)
           count < PP_DXMT_LOG_FILE_NAMES) {
        if (entry->d_name[0] == '.') {
            continue;
        }
        const size_t used = strlen(message);
        if (used + 1U < size) {
            (void)snprintf(message + used, size - used, "%s%s", count == 0U ? " It holds: " : ", ",
                           entry->d_name);
        }
        count++;
    }
    (void)closedir(directory);
    if (count == 0U) {
        const size_t used = strlen(message);
        if (used + 1U < size) {
            (void)snprintf(message + used, size - used, " The folder holds no file.");
        }
    }
}

bool pp_dxmt_log_check(const char *prefix, const char *program, unsigned cap, char *message,
                       size_t message_size) {
    char name[NAME_MAX + 1];
    char line[128];
    char folder[PATH_MAX];
    char path[PATH_MAX];
    char below[PATH_MAX];
    char windows[PATH_MAX];
    if (!pp_dxmt_log_file_name(program, name, sizeof name) ||
        !pp_dxmt_log_line(cap, line, sizeof line) ||
        snprintf(folder, sizeof folder, "%s/%s", prefix, PP_DXMT_LOG_PREFIX_FOLDER) >=
            (int)sizeof folder ||
        !log_path(prefix, "/", PP_DXMT_LOG_PREFIX_FOLDER, name, path, sizeof path) ||
        snprintf(below, sizeof below, "%s/%s", PP_DXMT_LOG_PREFIX_FOLDER, name) >=
            (int)sizeof below ||
        snprintf(windows, sizeof windows, "%s\\%s", PP_DXMT_LOG_WINDOWS_FOLDER, name) >=
            (int)sizeof windows) {
        (void)snprintf(message, message_size, "the name of DXMT's log is too long");
        return false;
    }
    FILE *file = fopen(path, "rb");
    if (file == NULL) {
        (void)snprintf(message, message_size,
                       "DXMT wrote no log at %s below the prefix (%s for the program), so the "
                       "line \"%s\" is not there.",
                       below, windows, line);
        append_names(folder, message, message_size);
        return false;
    }
    const bool found = holds_line(file, cap);
    (void)fclose(file);
    if (!found) {
        (void)snprintf(message, message_size,
                       "the log of DXMT at %s below the prefix (%s for the program) holds no line "
                       "\"%s\"; the cap did not reach DXMT, or it read another one",
                       below, windows, line);
    }
    return found;
}

bool pp_dxmt_log_scaler(const char *prefix, const char *program, char *message,
                        size_t message_size) {
    char name[NAME_MAX + 1];
    char path[PATH_MAX];
    if (!pp_dxmt_log_file_name(program, name, sizeof name) ||
        !log_path(prefix, "/", PP_DXMT_LOG_PREFIX_FOLDER, name, path, sizeof path)) {
        (void)snprintf(message, message_size, "the name of DXMT's log is too long");
        return false;
    }
    FILE *file = fopen(path, "rb");
    if (file == NULL) {
        (void)snprintf(message, message_size, "DXMT wrote no log at %s/%s below the prefix",
                       PP_DXMT_LOG_PREFIX_FOLDER, name);
        return false;
    }
    log_reader_t reader = {0};
    bool found = false;
    while (next_line(file, &reader)) {
        const char *text = scaler_text(reader.line);
        if (text != NULL) {
            (void)snprintf(message, message_size, "%s", text);
            found = true;
        }
    }
    (void)fclose(file);
    if (!found) {
        (void)snprintf(message, message_size,
                       "the log of DXMT at %s/%s below the prefix says nothing of a scaler, so it "
                       "did not try to upscale the frames",
                       PP_DXMT_LOG_PREFIX_FOLDER, name);
    }
    return found;
}
