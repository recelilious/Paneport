// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The log of DXMT in a case with "frame_rate_cap": the folder that DXMT_LOG_PATH names, and the
// check that the file holds the line that DXMT logs when it reads the cap (dxmt_log.h).

#include "dxmt_log.h"

#include <dirent.h>
#include <errno.h>
#include <limits.h>
#include <stdio.h>
#include <string.h>
#include <strings.h>
#include <sys/stat.h>
#include <unistd.h>

// DXMT's logger writes a level, "info:  " for the line of interest here, before each message.
// Whatever the level's spelling, the line must end with the message and have a space before it.
#define PP_DXMT_LOG_SUFFIX "_d3d11.log"
#define PP_DXMT_LOG_MESSAGE "Found config env: d3d11.preferredMaxFrameRate="
#define PP_DXMT_LOG_FILE_NAMES 8U

bool pp_dxmt_log_entry(char *entry, size_t size) {
    const int length =
        snprintf(entry, size, "%s=%s", PP_DXMT_LOG_VARIABLE, PP_DXMT_LOG_WINDOWS_FOLDER);
    return length > 0 && (size_t)length < size;
}

bool pp_dxmt_log_file_name(const char *program, char *name, size_t size) {
    size_t length = strlen(program);
    if (length >= 4U && strcasecmp(program + length - 4U, ".exe") == 0) {
        length -= 4U;
    }
    const int written = snprintf(name, size, "%.*s%s", (int)length, program, PP_DXMT_LOG_SUFFIX);
    return written > 0 && (size_t)written < size;
}

bool pp_dxmt_log_line(unsigned cap, char *line, size_t size) {
    const int written = snprintf(line, size, "%s%u", PP_DXMT_LOG_MESSAGE, cap);
    return written > 0 && (size_t)written < size;
}

// Writes base, folder and name joined by the separator into path.
static bool log_path(const char *base, const char *separator, const char *folder, const char *name,
                     char *path, size_t size) {
    const int written =
        snprintf(path, size, "%s%s%s%s%s", base, separator, folder, separator, name);
    return written > 0 && (size_t)written < size;
}

bool pp_dxmt_log_prepare(const char *prefix, char *error, size_t error_size) {
    char folder[PATH_MAX];
    const int written = snprintf(folder, sizeof folder, "%s/%s", prefix, PP_DXMT_LOG_PREFIX_FOLDER);
    if (written <= 0 || (size_t)written >= sizeof folder) {
        (void)snprintf(error, error_size, "the path of the folder of DXMT's log is too long");
        return false;
    }
    if (mkdir(folder, 0755) != 0 && errno != EEXIST) {
        (void)snprintf(error, error_size, "cannot make %s below the prefix: %s",
                       PP_DXMT_LOG_PREFIX_FOLDER, strerror(errno));
        return false;
    }
    DIR *directory = opendir(folder);
    if (directory == NULL) {
        (void)snprintf(error, error_size, "cannot read %s below the prefix: %s",
                       PP_DXMT_LOG_PREFIX_FOLDER, strerror(errno));
        return false;
    }
    bool clean = true;
    const struct dirent *entry = NULL;
    while ((entry = readdir(directory)) != NULL) {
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

// Whether the line, without its line end, is the message after a level: it ends with the message
// and has a space before it, or nothing.
static bool is_the_line(const char *text, size_t length, const char *expected) {
    const size_t wanted = strlen(expected);
    while (length > 0U && (text[length - 1U] == '\n' || text[length - 1U] == '\r')) {
        length--;
    }
    if (length < wanted || memcmp(text + length - wanted, expected, wanted) != 0) {
        return false;
    }
    return length == wanted || text[length - wanted - 1U] == ' ';
}

// Reads the file's lines and says whether one of them is the expected line. A line longer than
// the buffer is judged by its first part and its last, as one that ends in the expected line
// cannot be long.
static bool holds_line(FILE *file, const char *expected) {
    char buffer[512];
    bool at_start = true;
    while (fgets(buffer, sizeof buffer, file) != NULL) {
        const size_t length = strlen(buffer);
        const bool complete = length > 0U && buffer[length - 1U] == '\n';
        if (at_start && is_the_line(buffer, length, expected)) {
            return true;
        }
        at_start = complete;
    }
    return false;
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
    while ((entry = readdir(directory)) != NULL && count < PP_DXMT_LOG_FILE_NAMES) {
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
    const bool found = holds_line(file, line);
    (void)fclose(file);
    if (!found) {
        (void)snprintf(message, message_size,
                       "the log of DXMT at %s below the prefix (%s for the program) holds no line "
                       "\"%s\"; the cap did not reach DXMT, or it read another one",
                       below, windows, line);
    }
    return found;
}
