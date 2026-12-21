// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "volume.h"

#include <errno.h>
#include <fcntl.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

#include "child.h"
#include "prefix.h"

#define PP_VOLUME_NAME "PaneportCaseSensitive"
// The image's file name is this and ".sparseimage", which hdiutil adds.
#define PP_VOLUME_IMAGE "volume"
#define PP_VOLUME_MAKE_SECONDS 300U
#define PP_VOLUME_MOUNT_SECONDS 120U
#define PP_VOLUME_OUTPUT_LIMIT 65536U
// A detach that fails is tried again, as long as the programs that used it are still closing
// their files, with a pause of 1, 2, 3 and 4 seconds before the second to the fifth try. Each try
// may itself wait PP_VOLUME_MOUNT_SECONDS for the system, so the pause stays short.
#define PP_VOLUME_DETACH_TRIES 5U
#define PP_VOLUME_WORDS_SIZE 512U

extern char **environ;

static void describe(char *error, size_t error_size, const char *what, const char *path,
                     int reason) {
    char text[128] = "unknown error";
    (void)strerror_r(reason, text, sizeof text);
    (void)snprintf(error, error_size, "cannot %s %s: %s", what, path, text);
}

// Puts a text on one line, so that a message is one line of the log and of the summary table, and
// cuts the white space off its end.
static void on_one_line(char *text) {
    size_t length = 0U;
    for (; text[length] != '\0'; length++) {
        if (text[length] == '\n' || text[length] == '\r') {
            text[length] = ' ';
        }
    }
    while (length > 0U && text[length - 1U] == ' ') {
        text[--length] = '\0';
    }
}

// Runs the tool with the arguments after its name. A failure writes the tool's own words into
// error, from its error output, or from its standard output when that is empty, on one line.
static bool run_tool(const char *tool, char *const arguments[], unsigned timeout_seconds,
                     char *error, size_t error_size) {
    pp_child_result_t result;
    memset(&result, 0, sizeof result);
    const bool started =
        pp_child_run(arguments, environ, NULL, timeout_seconds, PP_VOLUME_OUTPUT_LIMIT, &result);
    bool succeeded = false;
    if (started && result.exited && result.exit_code == 0) {
        succeeded = true;
    }
    if (!succeeded) {
        const char *tail = "";
        if (result.errors != NULL && result.errors_length > 0U) {
            tail = result.errors;
        } else if (result.output != NULL && result.output_length > 0U) {
            tail = result.output;
        }
        (void)snprintf(error, error_size, "%s %s failed: %s: %.200s", tool, arguments[1],
                       result.message, tail);
        on_one_line(error);
    }
    pp_child_result_free(&result);
    return succeeded;
}

// Makes the temporary folder for the image.
static bool make_image_folder(pp_volume_t *volume, char *error, size_t error_size) {
    const char *base = getenv("TMPDIR"); // NOLINT(concurrency-mt-unsafe)
    if (base == NULL || base[0] != '/') {
        base = "/tmp";
    }
    const int length = snprintf(volume->image_folder, sizeof volume->image_folder,
                                "%s/paneport-volume-XXXXXX", base);
    if (length <= 0 || (size_t)length >= sizeof volume->image_folder) {
        (void)snprintf(error, error_size, "the temporary folder's path is too long");
        return false;
    }
    if (mkdtemp(volume->image_folder) == NULL) {
        describe(error, error_size, "make a folder in", base, errno);
        volume->image_folder[0] = '\0';
        return false;
    }
    return true;
}

// Whether the volume at mount_point tells two names that differ in case only apart, which only a
// case-sensitive volume does: a folder of a case-insensitive volume has one file of them.
bool pp_volume_probe_case(const char *mount_point, char *error, size_t error_size) {
    char upper[PATH_MAX];
    char lower[PATH_MAX];
    if (snprintf(upper, sizeof upper, "%s/CaseProbe", mount_point) >= (int)sizeof upper ||
        snprintf(lower, sizeof lower, "%s/caseprobe", mount_point) >= (int)sizeof lower) {
        (void)snprintf(error, error_size, "the mount point's path is too long");
        return false;
    }
    const int first = open(upper, O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC, 0600);
    if (first < 0) {
        describe(error, error_size, "make a file in", mount_point, errno);
        return false;
    }
    (void)close(first);
    const int second = open(lower, O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC, 0600);
    const int reason = errno;
    if (second >= 0) {
        (void)close(second);
        (void)unlink(lower);
    }
    (void)unlink(upper);
    if (second < 0) {
        (void)snprintf(error, error_size, "the volume at %s is not case-sensitive (%s)",
                       mount_point, reason == EEXIST ? "caseprobe is CaseProbe" : "cannot probe");
        return false;
    }
    return true;
}

static bool make_mount_point(const char *mount_point, char *error, size_t error_size) {
    if (mkdir(mount_point, 0755) != 0 && errno != EEXIST) {
        describe(error, error_size, "make", mount_point, errno);
        return false;
    }
    return true;
}

// Makes and mounts the image: the volume's content is empty and writable by the user.
static bool make_and_mount(pp_volume_t *volume, const char *tool, char *error, size_t error_size) {
    char image[PATH_MAX];
    char base[PATH_MAX];
    char size[16];
    if (snprintf(base, sizeof base, "%s/" PP_VOLUME_IMAGE, volume->image_folder) >=
            (int)sizeof base ||
        snprintf(image, sizeof image, "%s.sparseimage", base) >= (int)sizeof image) {
        (void)snprintf(error, error_size, "the image's path is too long");
        return false;
    }
    (void)snprintf(size, sizeof size, "%um", PP_VOLUME_SIZE_MIB);
    char *const create[] = {
        (char *)tool, "create",       "-size", size,     "-fs",    "Case-sensitive APFS",
        "-volname",   PP_VOLUME_NAME, "-type", "SPARSE", "-quiet", base,
        NULL,
    };
    char *const attach[] = {
        (char *)tool, "attach",    "-mountpoint", (char *)volume->mount_point,
        "-nobrowse",  "-noverify", "-noautoopen", "-quiet",
        image,        NULL,
    };
    if (!run_tool(tool, create, PP_VOLUME_MAKE_SECONDS, error, error_size) ||
        !run_tool(tool, attach, PP_VOLUME_MOUNT_SECONDS, error, error_size)) {
        return false;
    }
    volume->attached = true;
    return true;
}

bool pp_volume_attach_probed(pp_volume_t *volume, const char *tool, const char *mount_point,
                             pp_volume_probe_t probe, char *error, size_t error_size) {
    memset(volume, 0, sizeof *volume);
    if (strlen(mount_point) >= sizeof volume->mount_point) {
        (void)snprintf(error, error_size, "the mount point's path is too long");
        return false;
    }
    (void)snprintf(volume->mount_point, sizeof volume->mount_point, "%s", mount_point);
    if (!make_mount_point(mount_point, error, error_size) ||
        !make_image_folder(volume, error, error_size)) {
        return false;
    }
    if (make_and_mount(volume, tool, error, error_size) && probe(mount_point, error, error_size)) {
        return true;
    }
    // What was made goes again, and the first message stays the one that is reported.
    char ignored[256];
    (void)pp_volume_detach(volume, tool, ignored, sizeof ignored);
    return false;
}

bool pp_volume_is_mounted(const char *mount_point) {
    struct stat mounted;
    if (stat(mount_point, &mounted) != 0) {
        return errno != ENOENT && errno != ENOTDIR;
    }
    char parent[PATH_MAX];
    struct stat outer;
    if (snprintf(parent, sizeof parent, "%s/..", mount_point) >= (int)sizeof parent ||
        stat(parent, &outer) != 0) {
        return true;
    }
    return mounted.st_dev != outer.st_dev;
}

// What the tool said at the first failed try and at the last one, as "first: ...; last: ...", or
// the words alone when they are the same try.
static void both_words(char *text, size_t text_size, const char *first, const char *last,
                       unsigned tries) {
    if (tries <= 1U) {
        (void)snprintf(text, text_size, "%.200s", last);
    } else {
        (void)snprintf(text, text_size, "first: %.200s; last: %.200s", first, last);
    }
}

// Detaches the volume. The tool is run without -quiet, so that a failure has its words. A try that
// fails while nothing is mounted at the mount point any more is done: the unmount finished
// although the tool reported an error, as when it waited too long for the system, and every later
// try would fail because there is nothing to detach. The words of the first failed try, which are
// the cause, and of the last one go into the note then, and into the error of a detach that fails.
static bool detach_volume(pp_volume_t *volume, const char *tool, char *error, size_t error_size) {
    char *const detach[] = {(char *)tool, "detach", volume->mount_point, "-force", NULL};
    const pp_volume_look_t look = volume->look != NULL ? volume->look : pp_volume_is_mounted;
    char first[PP_VOLUME_WORDS_SIZE] = "";
    char words[PP_VOLUME_WORDS_SIZE] = "";
    char both[PP_VOLUME_WORDS_SIZE] = "";
    unsigned tries = 1U;
    for (; tries <= PP_VOLUME_DETACH_TRIES; tries++) {
        if (tries > 1U) {
            (void)sleep(tries - 1U); // NOLINT(concurrency-mt-unsafe)
        }
        if (run_tool(tool, detach, PP_VOLUME_MOUNT_SECONDS, words, sizeof words)) {
            return true;
        }
        if (tries == 1U) {
            (void)snprintf(first, sizeof first, "%s", words);
        }
        if (!look(volume->mount_point)) {
            both_words(both, sizeof both, first, words, tries);
            (void)snprintf(volume->note, sizeof volume->note,
                           "the detach failed at try %u of %u but nothing is mounted at %.300s any "
                           "more, so it counts as done: %s",
                           tries, PP_VOLUME_DETACH_TRIES, volume->mount_point, both);
            on_one_line(volume->note);
            return true;
        }
    }
    both_words(both, sizeof both, first, words, PP_VOLUME_DETACH_TRIES);
    (void)snprintf(error, error_size, "%s (the volume is still mounted after %u tries)", both,
                   PP_VOLUME_DETACH_TRIES);
    return false;
}

bool pp_volume_detach(pp_volume_t *volume, const char *tool, char *error, size_t error_size) {
    volume->note[0] = '\0';
    if (volume->attached) {
        if (!detach_volume(volume, tool, error, error_size)) {
            return false;
        }
        volume->attached = false;
    }
    if (volume->image_folder[0] != '\0') {
        if (!pp_prefix_remove(volume->image_folder, error, error_size)) {
            return false;
        }
        volume->image_folder[0] = '\0';
    }
    return true;
}

bool pp_volume_attach(pp_volume_t *volume, const char *tool, const char *mount_point, char *error,
                      size_t error_size) {
    return pp_volume_attach_probed(volume, tool, mount_point, pp_volume_probe_case, error,
                                   error_size);
}
