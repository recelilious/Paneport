// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The case-sensitive volume of a case with "case_sensitive_volume" (S6.6.1): the commands that
// make, mount and detach it, the check that it is case-sensitive, and its removal. A script
// stands in for hdiutil, which exists on a Mac only: it logs its arguments, makes the image file
// that "create" names, and fails or plants a file when a flag file next to it says so. As the
// real tool does, it says nothing with -quiet and refuses to make an image that exists and to mount
// at a folder in use; a file named mounted at the mount point stands for the volume. That the
// real commands make a case-sensitive volume is for the runtime job to show.

#include <dirent.h>
#include <limits.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

#include "pp_check.h"
#include "prefix.h"
#include "volume.h"

#define PP_TEST_TEXT 4096U

// A folder of its own for one test, which holds the stand-in tool, its log, its flags, the
// mount point and the folder that TMPDIR names, where the image goes.
typedef struct sandbox_t {
    char folder[PATH_MAX];
    char tool[PATH_MAX];
    char mount[PATH_MAX];
} sandbox_t;

static void join(char *out, size_t size, const char *folder, const char *name) {
    PP_CHECK(snprintf(out, size, "%s/%s", folder, name) < (int)size);
}

static void make_sandbox(sandbox_t *sandbox) {
    const char *base = getenv("TMPDIR"); // NOLINT(concurrency-mt-unsafe)
    if (base == NULL || base[0] != '/') {
        base = "/tmp";
    }
    PP_CHECK(snprintf(sandbox->folder, sizeof sandbox->folder, "%s/paneport-test-volume-XXXXXX",
                      base) < (int)sizeof sandbox->folder);
    PP_CHECK(mkdtemp(sandbox->folder) != NULL);
    char images[PATH_MAX];
    join(images, sizeof images, sandbox->folder, "images");
    PP_CHECK_EQUAL(mkdir(images, 0755), 0);
    // The harness makes the image folder below TMPDIR.
    PP_CHECK_EQUAL(setenv("TMPDIR", images, 1), 0); // NOLINT(concurrency-mt-unsafe)
    join(sandbox->tool, sizeof sandbox->tool, sandbox->folder, "hdiutil");
    join(sandbox->mount, sizeof sandbox->mount, sandbox->folder, "mount");

    FILE *script = fopen(sandbox->tool, "w");
    PP_CHECK(script != NULL);
    PP_CHECK(
        fprintf(script,
                "#!/bin/sh\n"
                "dir='%s'\n"
                "echo \"$@\" >> \"$dir/log\"\n"
                "verb=$1\n"
                "case \" $* \" in *' -quiet '*) exec > /dev/null 2>&1 ;; esac\n"
                "for last; do :; done\n"
                "if [ -e \"$dir/fail-$verb-once\" ]; then rm \"$dir/fail-$verb-once\"; echo "
                "gone >&2\n"
                "  if [ $verb = create ]; then echo half; : > \"$last.sparseimage\"; fi\n"
                "  exit 1; fi\n"
                "if [ -e \"$dir/fail-$verb\" ]; then echo boom >&2; echo \" second line\" >&2; "
                "exit 1; fi\n"
                "case $verb in\n"
                "create) if [ -e \"$last.sparseimage\" ]; then echo File exists >&2; exit 1; fi\n"
                "  : > \"$last.sparseimage\" ;;\n"
                "attach) mp=; while [ $# -gt 0 ]; do\n"
                "  if [ \"$1\" = -mountpoint ]; then mp=$2; fi; shift; done\n"
                "  if [ -e \"$mp/mounted\" ]; then echo Resource busy >&2; exit 1; fi\n"
                "  : > \"$mp/mounted\"\n"
                "  if [ -e \"$dir/mount-and-fail-once\" ]; then rm \"$dir/mount-and-fail-once\"\n"
                "    echo late >&2; exit 1; fi\n"
                "  if [ -e \"$dir/mount-and-fail\" ]; then echo late >&2; exit 1; fi\n"
                "  if [ -e \"$dir/insensitive\" ]; then : > \"$mp/caseprobe\"; fi ;;\n"
                "detach) rm -f \"$2/mounted\" ;;\n"
                "esac\n"
                "exit 0\n",
                sandbox->folder) > 0);
    PP_CHECK_EQUAL(fclose(script), 0);
    PP_CHECK_EQUAL(chmod(sandbox->tool, 0755), 0);
}

static void flag(const sandbox_t *sandbox, const char *name, bool set) {
    char path[PATH_MAX];
    join(path, sizeof path, sandbox->folder, name);
    if (set) {
        FILE *file = fopen(path, "w");
        PP_CHECK(file != NULL);
        PP_CHECK_EQUAL(fclose(file), 0);
    } else {
        PP_CHECK_EQUAL(unlink(path), 0);
    }
}

static void holds(const char *text, const char *part) {
    if (strstr(text, part) == NULL) {
        (void)fprintf(stderr, "\"%s\" does not hold \"%s\"\n", text, part);
        PP_CHECK(false);
    }
}

static void read_log(const sandbox_t *sandbox, char text[PP_TEST_TEXT]) {
    char path[PATH_MAX];
    join(path, sizeof path, sandbox->folder, "log");
    FILE *file = fopen(path, "r");
    PP_CHECK(file != NULL);
    const size_t length = fread(text, 1, PP_TEST_TEXT - 1U, file);
    text[length] = '\0';
    PP_CHECK_EQUAL(fclose(file), 0);
}

static void log_holds(const sandbox_t *sandbox, const char *part) {
    char text[PP_TEST_TEXT];
    read_log(sandbox, text);
    holds(text, part);
}

static unsigned count_of(const char *text, const char *part) {
    unsigned count = 0U;
    for (const char *at = strstr(text, part); at != NULL; at = strstr(at + 1, part)) {
        count++;
    }
    return count;
}

// How often the tool was run with a verb since the sandbox was made.
static unsigned runs_of(const sandbox_t *sandbox, const char *verb_and_option) {
    char text[PP_TEST_TEXT];
    read_log(sandbox, text);
    return count_of(text, verb_and_option);
}

// The check of the volume that the tests use: the folder of a stand-in lies on the machine's own
// volume, which is case-insensitive on a Mac, so the stand-in tool plants a file named caseprobe
// when the test wants the volume refused, and this check refuses a volume that holds one.
static bool stand_in_probe(const char *mount_point, char *error, size_t error_size) {
    char path[PATH_MAX];
    join(path, sizeof path, mount_point, "caseprobe");
    if (access(path, F_OK) == 0) {
        (void)snprintf(error, error_size, "the volume at %s is not case-sensitive", mount_point);
        return false;
    }
    return true;
}

// The looks of a mounted volume that the tests use: a stand-in tool mounts nothing, so what lies at
// its mount point is whatever a test says.
static bool still_mounted(const char *mount_point) {
    (void)mount_point;
    return true;
}

static bool nothing_mounted(const char *mount_point) {
    (void)mount_point;
    return false;
}

static bool attach(pp_volume_t *volume, const sandbox_t *sandbox, char *error, size_t error_size) {
    return pp_volume_attach_probed(volume, sandbox->tool, sandbox->mount, stand_in_probe, NULL,
                                   error, error_size);
}

static bool exists(const char *path) {
    struct stat status;
    return lstat(path, &status) == 0;
}

// How many entries the folder that TMPDIR names holds: the images of volumes that were not
// deleted.
static unsigned images_left(const sandbox_t *sandbox) {
    char images[PATH_MAX];
    join(images, sizeof images, sandbox->folder, "images");
    DIR *folder = opendir(images);
    PP_CHECK(folder != NULL);
    unsigned count = 0;
    // NOLINTBEGIN(concurrency-mt-unsafe): readdir has a buffer of its own only on some systems.
    for (const struct dirent *entry = readdir(folder); entry != NULL; entry = readdir(folder)) {
        if (strcmp(entry->d_name, ".") != 0 && strcmp(entry->d_name, "..") != 0) {
            count++;
        }
    }
    // NOLINTEND(concurrency-mt-unsafe)
    (void)closedir(folder);
    return count;
}

static void finish(const sandbox_t *sandbox) {
    char error[256] = "";
    PP_CHECK(pp_prefix_remove(sandbox->folder, error, sizeof error));
}

static void volume_is_made_and_removed(void) {
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    pp_volume_t volume;
    char error[256] = "";
    PP_CHECK(attach(&volume, &sandbox, error, sizeof error));
    PP_CHECK(volume.attached);
    PP_CHECK(exists(sandbox.mount));
    char image[PATH_MAX];
    PP_CHECK(snprintf(image, sizeof image, "%s/volume.sparseimage", volume.image_folder) <
             (int)sizeof image);
    PP_CHECK(exists(image));
    // The image is made case-sensitive, sparse and of the size that volume.h names, and mounted
    // at the folder without a window of the Finder.
    log_holds(&sandbox, "create -size 512m -fs Case-sensitive APFS -volname PaneportCaseSensitive "
                        "-type SPARSE /");
    log_holds(&sandbox, "attach -mountpoint ");
    log_holds(&sandbox, sandbox.mount);
    log_holds(&sandbox, "-nobrowse -noverify -noautoopen /");
    PP_CHECK(volume.retries[0] == '\0');
    // The probe's files are gone from the volume.
    char probe[PATH_MAX];
    join(probe, sizeof probe, sandbox.mount, "CaseProbe");
    PP_CHECK(!exists(probe));
    join(probe, sizeof probe, sandbox.mount, "caseprobe");
    PP_CHECK(!exists(probe));

    PP_CHECK(pp_volume_detach(&volume, sandbox.tool, error, sizeof error));
    PP_CHECK(!volume.attached);
    PP_CHECK_EQUAL(images_left(&sandbox), 0);
    log_holds(&sandbox, "detach ");
    log_holds(&sandbox, " -force");
    PP_CHECK(volume.note[0] == '\0');
    // A second detach has nothing to do.
    PP_CHECK(pp_volume_detach(&volume, sandbox.tool, error, sizeof error));
    finish(&sandbox);
}

static void volume_refused_when_not_case_sensitive(void) {
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    flag(&sandbox, "insensitive", true);
    pp_volume_t volume;
    char error[256] = "";
    PP_CHECK(!attach(&volume, &sandbox, error, sizeof error));
    holds(error, "is not case-sensitive");
    PP_CHECK(!volume.attached);
    // Only a command that fails is tried again, and none failed.
    PP_CHECK_EQUAL(runs_of(&sandbox, "create -size"), 1);
    PP_CHECK_EQUAL(runs_of(&sandbox, "attach -mountpoint"), 1);
    PP_CHECK(volume.retries[0] == '\0');
    // The volume that was mounted is detached again, and its image goes.
    log_holds(&sandbox, "detach ");
    PP_CHECK_EQUAL(images_left(&sandbox), 0);
    finish(&sandbox);
}

// A command that keeps failing is run three times, and then the case fails with the tool's status
// and words. The two failures before the last have a line each.
static void tool_failure_is_named(void) {
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    pp_volume_t volume;
    char error[512] = "";
    flag(&sandbox, "fail-create", true);
    PP_CHECK(!attach(&volume, &sandbox, error, sizeof error));
    holds(error, "create failed: exited with 1: boom  second line (try 3 of 3)");
    PP_CHECK(strchr(error, '\n') == NULL);
    PP_CHECK_EQUAL(runs_of(&sandbox, "create -size"), 3);
    PP_CHECK_EQUAL(runs_of(&sandbox, "attach -mountpoint"), 0);
    PP_CHECK_EQUAL(count_of(volume.retries, "\n"), 2);
    PP_CHECK_EQUAL(count_of(volume.retries, "    volume: "), 2);
    holds(volume.retries, "boom  second line (try 1 of 3, the next one after 2 s)\n");
    holds(volume.retries, "boom  second line (try 2 of 3, the next one after 4 s)\n");
    PP_CHECK(!volume.attached);
    PP_CHECK_EQUAL(images_left(&sandbox), 0);
    flag(&sandbox, "fail-create", false);

    flag(&sandbox, "fail-attach", true);
    error[0] = '\0';
    PP_CHECK(!attach(&volume, &sandbox, error, sizeof error));
    holds(error, "attach failed: exited with 1: boom  second line (try 3 of 3)");
    PP_CHECK_EQUAL(runs_of(&sandbox, "attach -mountpoint"), 3);
    PP_CHECK_EQUAL(count_of(volume.retries, "\n"), 2);
    PP_CHECK(!volume.attached);
    PP_CHECK_EQUAL(images_left(&sandbox), 0);
    flag(&sandbox, "fail-attach", false);

    // A tool that does not exist is a failure with a message too.
    char missing[PATH_MAX];
    join(missing, sizeof missing, sandbox.folder, "no-such-tool");
    error[0] = '\0';
    PP_CHECK(!pp_volume_attach_probed(&volume, missing, sandbox.mount, stand_in_probe, NULL, error,
                                      sizeof error));
    PP_CHECK(error[0] != '\0');
    PP_CHECK_EQUAL(images_left(&sandbox), 0);
    finish(&sandbox);
}

// A create and an attach that each fail once are tried again and succeed. The image that the failed
// create left, which the tool would refuse to write over, goes before the next try, and each
// failure has a line with the tool's words of both of its outputs.
static void failed_make_is_tried_again(void) {
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    pp_volume_t volume;
    char error[512] = "";
    flag(&sandbox, "fail-create-once", true);
    flag(&sandbox, "fail-attach-once", true);
    PP_CHECK(attach(&volume, &sandbox, error, sizeof error));
    PP_CHECK(volume.attached);
    PP_CHECK(error[0] == '\0');
    PP_CHECK_EQUAL(runs_of(&sandbox, "create -size"), 2);
    PP_CHECK_EQUAL(runs_of(&sandbox, "attach -mountpoint"), 2);
    PP_CHECK_EQUAL(count_of(volume.retries, "\n"), 2);
    holds(volume.retries, "create failed: exited with 1: gone ; its output: half (try 1 of 3, ");
    holds(volume.retries, "attach failed: exited with 1: gone (try 1 of 3, ");
    PP_CHECK(pp_volume_detach(&volume, sandbox.tool, error, sizeof error));
    PP_CHECK_EQUAL(images_left(&sandbox), 0);
    finish(&sandbox);
}

// The look of the three tests below: the stand-in's own mark of a mounted volume.
static bool mark_is_there(const char *mount_point) {
    char mark[PATH_MAX];
    join(mark, sizeof mark, mount_point, "mounted");
    return exists(mark);
}

// An attach that mounts the volume and fails all the same is detached before the next try, which
// would find the mount point in use, and, in the test after this one, after the last try, before
// the image goes.
static void failed_attach_that_mounted_is_detached(void) {
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    pp_volume_t volume;
    char error[512] = "";
    flag(&sandbox, "mount-and-fail-once", true);
    PP_CHECK(pp_volume_attach_probed(&volume, sandbox.tool, sandbox.mount, stand_in_probe,
                                     mark_is_there, error, sizeof error));
    PP_CHECK(volume.attached);
    PP_CHECK_EQUAL(runs_of(&sandbox, "attach -mountpoint"), 2);
    PP_CHECK_EQUAL(runs_of(&sandbox, "detach /"), 1);
    holds(volume.retries, "late (try 1 of 3, mounted and detached, the next one after 2 s)\n");
    PP_CHECK(pp_volume_detach(&volume, sandbox.tool, error, sizeof error));
    PP_CHECK_EQUAL(images_left(&sandbox), 0);
    finish(&sandbox);
}

static void last_failed_attach_that_mounted_is_detached(void) {
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    pp_volume_t volume;
    char error[512] = "";
    flag(&sandbox, "mount-and-fail", true);
    PP_CHECK(!pp_volume_attach_probed(&volume, sandbox.tool, sandbox.mount, stand_in_probe,
                                      mark_is_there, error, sizeof error));
    holds(error, "attach failed: exited with 1: late (try 3 of 3)");
    PP_CHECK_EQUAL(runs_of(&sandbox, "attach -mountpoint"), 3);
    PP_CHECK_EQUAL(runs_of(&sandbox, "detach /"), 3);
    PP_CHECK(!volume.attached);
    PP_CHECK(!mark_is_there(sandbox.mount));
    PP_CHECK_EQUAL(images_left(&sandbox), 0);
    finish(&sandbox);
}

// When what a failed attach mounted cannot be detached, the attach is not tried again, the image
// stays and the error has the words of both, and a later detach finishes the work.
static void failed_attach_that_stays_mounted_keeps_the_image(void) {
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    pp_volume_t volume;
    char error[512] = "";
    flag(&sandbox, "mount-and-fail", true);
    flag(&sandbox, "fail-detach", true);
    PP_CHECK(!pp_volume_attach_probed(&volume, sandbox.tool, sandbox.mount, stand_in_probe,
                                      mark_is_there, error, sizeof error));
    holds(error, "attach failed: exited with 1: late (try 1 of 3); it mounted the volume, which "
                 "could not be detached: first: ");
    holds(error, "detach failed: exited with 1: boom");
    PP_CHECK_EQUAL(runs_of(&sandbox, "attach -mountpoint"), 1);
    PP_CHECK_EQUAL(runs_of(&sandbox, "detach /"), 5);
    PP_CHECK(volume.attached);
    PP_CHECK_EQUAL(images_left(&sandbox), 1);
    flag(&sandbox, "fail-detach", false);
    PP_CHECK(pp_volume_detach(&volume, sandbox.tool, error, sizeof error));
    PP_CHECK(!mark_is_there(sandbox.mount));
    PP_CHECK_EQUAL(images_left(&sandbox), 0);
    finish(&sandbox);
}

// A volume that cannot be detached keeps its image, so that no file of a mounted volume is
// deleted, and a later detach finishes the work. The error has the tool's words and the tries.
static void detach_keeps_the_image_when_it_fails(void) {
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    pp_volume_t volume;
    char error[512] = "";
    PP_CHECK(attach(&volume, &sandbox, error, sizeof error));
    volume.look = still_mounted;
    flag(&sandbox, "fail-detach", true);
    PP_CHECK(!pp_volume_detach(&volume, sandbox.tool, error, sizeof error));
    holds(error, "detach failed");
    holds(error, "boom");
    holds(error, "still mounted after 5 tries");
    PP_CHECK(strchr(error, '\n') == NULL);
    holds(error, "first: ");
    holds(error, "boom  second line; last: ");
    holds(error, "boom  second line (the volume");
    PP_CHECK(volume.note[0] == '\0');
    PP_CHECK(volume.attached);
    PP_CHECK_EQUAL(images_left(&sandbox), 1);
    flag(&sandbox, "fail-detach", false);
    PP_CHECK(pp_volume_detach(&volume, sandbox.tool, error, sizeof error));
    PP_CHECK(!volume.attached);
    PP_CHECK_EQUAL(images_left(&sandbox), 0);
    finish(&sandbox);
}

// A detach that failed once while the unmount had finished is done: the image goes, and the note
// has the tool's words. The tool is not run again.
static void detach_done_when_the_volume_is_gone(void) {
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    pp_volume_t volume;
    char error[512] = "";
    PP_CHECK(attach(&volume, &sandbox, error, sizeof error));
    volume.look = nothing_mounted;
    flag(&sandbox, "fail-detach-once", true);
    PP_CHECK(pp_volume_detach(&volume, sandbox.tool, error, sizeof error));
    PP_CHECK(!volume.attached);
    PP_CHECK_EQUAL(images_left(&sandbox), 0);
    holds(volume.note, "try 1 of 5");
    holds(volume.note, "nothing is mounted at");
    holds(volume.note, sandbox.mount);
    holds(volume.note, "gone");
    PP_CHECK(strchr(volume.note, '\n') == NULL);
    // The next detach has nothing to do, and no note.
    PP_CHECK(pp_volume_detach(&volume, sandbox.tool, error, sizeof error));
    PP_CHECK(volume.note[0] == '\0');
    finish(&sandbox);
}

// A failed try that finds the volume still mounted is tried again, and a later try that works ends
// the detach with no note.
static void detach_tries_again_while_mounted(void) {
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    pp_volume_t volume;
    char error[512] = "";
    PP_CHECK(attach(&volume, &sandbox, error, sizeof error));
    volume.look = still_mounted;
    flag(&sandbox, "fail-detach-once", true);
    PP_CHECK(pp_volume_detach(&volume, sandbox.tool, error, sizeof error));
    PP_CHECK(volume.note[0] == '\0');
    PP_CHECK(!volume.attached);
    PP_CHECK_EQUAL(images_left(&sandbox), 0);
    finish(&sandbox);
}

// The real look: a plain folder holds no volume, and neither does a folder that is missing.
static void look_finds_no_volume_in_a_plain_folder(void) {
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    char folder[PATH_MAX];
    join(folder, sizeof folder, sandbox.folder, "plain");
    PP_CHECK_EQUAL(mkdir(folder, 0755), 0);
    PP_CHECK(!pp_volume_is_mounted(folder));
    char missing[PATH_MAX];
    join(missing, sizeof missing, sandbox.folder, "missing");
    PP_CHECK(!pp_volume_is_mounted(missing));
    finish(&sandbox);
}

static unsigned looks_made;

// Says mounted at the first look and gone at every later one, as a unmount that finishes late does.
static bool gone_after_one_look(const char *mount_point) {
    (void)mount_point;
    looks_made++;
    return looks_made < 2U;
}

// The note and the error keep the words of the first failed try, which is the cause, next to those
// of the last one: the first try fails with "gone", the second with "boom", and then nothing is
// mounted.
static void detach_note_keeps_the_first_words(void) {
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    pp_volume_t volume;
    char error[512] = "";
    PP_CHECK(attach(&volume, &sandbox, error, sizeof error));
    looks_made = 0U;
    volume.look = gone_after_one_look;
    flag(&sandbox, "fail-detach-once", true);
    flag(&sandbox, "fail-detach", true);
    PP_CHECK(pp_volume_detach(&volume, sandbox.tool, error, sizeof error));
    holds(volume.note, "try 2 of 5");
    holds(volume.note, "first: ");
    holds(volume.note, "gone; last: ");
    holds(volume.note, "boom  second line");
    PP_CHECK(strchr(volume.note, '\n') == NULL);
    PP_CHECK(!volume.attached);
    PP_CHECK_EQUAL(images_left(&sandbox), 0);
    flag(&sandbox, "fail-detach", false);
    finish(&sandbox);
}

// The real look says mounted for a volume of its own: /dev is a mount of its own on macOS and on
// Linux. It says gone for a folder whose path runs through a file. That it says mounted for a
// folder that cannot be looked at is not tested here: a run as root can look at every folder.
static void look_finds_a_volume_of_its_own(void) {
    PP_CHECK(pp_volume_is_mounted("/dev"));
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    char file[PATH_MAX];
    join(file, sizeof file, sandbox.folder, "file");
    FILE *handle = fopen(file, "w");
    PP_CHECK(handle != NULL);
    PP_CHECK_EQUAL(fclose(handle), 0);
    char below[PATH_MAX];
    join(below, sizeof below, file, "below");
    PP_CHECK(!pp_volume_is_mounted(below));
    finish(&sandbox);
}

// The real check agrees with what the machine's own folder does with two names of one letter case:
// it passes on a case-sensitive folder and refuses a case-insensitive one, and it leaves no file.
static void probe_tells_names_apart_by_case(void) {
    sandbox_t sandbox;
    make_sandbox(&sandbox);
    char name[PATH_MAX];
    join(name, sizeof name, sandbox.folder, "Name");
    FILE *file = fopen(name, "w");
    PP_CHECK(file != NULL);
    PP_CHECK_EQUAL(fclose(file), 0);
    join(name, sizeof name, sandbox.folder, "name");
    bool sensitive = true;
    if (exists(name)) {
        sensitive = false;
    }
    join(name, sizeof name, sandbox.folder, "Name");
    PP_CHECK_EQUAL(unlink(name), 0);
    char error[256] = "";
    const bool probed = pp_volume_probe_case(sandbox.folder, error, sizeof error);
    PP_CHECK_EQUAL(probed, sensitive);
    if (!sensitive) {
        holds(error, "is not case-sensitive");
    }
    join(name, sizeof name, sandbox.folder, "CaseProbe");
    PP_CHECK(!exists(name));
    join(name, sizeof name, sandbox.folder, "caseprobe");
    PP_CHECK(!exists(name));
    finish(&sandbox);
}

static void detach_without_attach(void) {
    pp_volume_t volume;
    memset(&volume, 0, sizeof volume);
    char error[256] = "";
    PP_CHECK(pp_volume_detach(&volume, "/nonexistent/hdiutil", error, sizeof error));
}

int main(int argc, char **argv) {
    static const pp_test_case_t cases[] = {
        {"volume_is_made_and_removed", volume_is_made_and_removed},
        {"volume_refused_when_not_case_sensitive", volume_refused_when_not_case_sensitive},
        {"tool_failure_is_named", tool_failure_is_named},
        {"failed_make_is_tried_again", failed_make_is_tried_again},
        {"failed_attach_that_mounted_is_detached", failed_attach_that_mounted_is_detached},
        {
            "last_failed_attach_that_mounted_is_detached",
            last_failed_attach_that_mounted_is_detached,
        },
        {
            "failed_attach_that_stays_mounted_keeps_the_image",
            failed_attach_that_stays_mounted_keeps_the_image,
        },
        {"detach_keeps_the_image_when_it_fails", detach_keeps_the_image_when_it_fails},
        {"detach_done_when_the_volume_is_gone", detach_done_when_the_volume_is_gone},
        {"detach_tries_again_while_mounted", detach_tries_again_while_mounted},
        {"look_finds_no_volume_in_a_plain_folder", look_finds_no_volume_in_a_plain_folder},
        {"detach_note_keeps_the_first_words", detach_note_keeps_the_first_words},
        {"look_finds_a_volume_of_its_own", look_finds_a_volume_of_its_own},
        {"detach_without_attach", detach_without_attach},
        {"probe_tells_names_apart_by_case", probe_tells_names_apart_by_case},
    };
    return pp_run_case(argc, argv, cases, PP_CASE_COUNT(cases));
}
