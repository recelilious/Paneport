// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The case-sensitive volume of a case with "case_sensitive_volume" (stage S6.6.1). The default
// volume of a Mac is case-insensitive, so Wine finds a name of another letter case through the
// host's own matching and never scans a folder, as it does on iOS, whose volume is
// case-sensitive. The harness makes a volume that is case-sensitive: a sparse disk image with a
// case-sensitive APFS volume, which hdiutil makes and mounts at a folder of the run's prefix, so
// that the program sees it as a folder of drive C: with no drive to map. The image lives in a
// temporary folder, and detaching the volume deletes it. Nothing is downloaded. Every function
// here runs on the harness's only thread.

#ifndef PP_HARNESS_VOLUME_H
#define PP_HARNESS_VOLUME_H

#include <limits.h>
#include <stdbool.h>
#include <stddef.h>

// The tool that makes, mounts and detaches disk images on macOS.
#define PP_VOLUME_TOOL "/usr/bin/hdiutil"

// The folder of the program's drive C: at which the volume is mounted, below
// C:\paneport-tests. The cases name it as C:\paneport-tests\volume.
#define PP_VOLUME_FOLDER "volume"

// The size of the image's volume in MiB. A sparse image holds only what is written to it, and
// the 10,000 files of the benchmark take 40 to 80 MiB of it.
#define PP_VOLUME_SIZE_MIB 512U

// Whether a volume is still mounted at mount_point. A test passes a stand-in, because the folder of
// a stand-in tool has no volume of its own.
typedef bool (*pp_volume_look_t)(const char *mount_point);

typedef struct pp_volume_t {
    // The temporary folder that holds the image, or "" before pp_volume_attach and after
    // pp_volume_detach.
    char image_folder[PATH_MAX];
    // The folder at which the volume is mounted, as pp_volume_attach got it.
    char mount_point[PATH_MAX];
    // Whether the volume is mounted.
    bool attached;
    // What is asked when an attach or a detach has failed, or NULL for pp_volume_is_mounted.
    pp_volume_look_t look;
    // Set by pp_volume_detach, or "": what the harness prints under the case, for a detach that
    // failed and still counted as done because nothing was mounted any more.
    char note[1024];
    // Set by pp_volume_attach, or "": a whole line "    volume: ..." for each failed try to make or
    // to mount the image that was followed by another try, which the harness prints as it is. It
    // has room for the four lines that there can be.
    char retries[2560];
} pp_volume_t;

// Checks that the volume at mount_point is case-sensitive: two files whose names differ in case
// only must both exist. On failure it writes a message into error and returns false.
bool pp_volume_probe_case(const char *mount_point, char *error, size_t error_size);

// A check of a mounted volume, as pp_volume_probe_case is.
typedef bool (*pp_volume_probe_t)(const char *mount_point, char *error, size_t error_size);

// Makes a case-sensitive volume and mounts it at mount_point, which is made when it is missing.
// tool is PP_VOLUME_TOOL, or a stand-in of the same command line for the tests. After the mount
// it checks the volume: two files whose names differ in case only must both exist. A command that
// fails is run up to two more times, each after a pause, and volume->retries says so, whether or
// not the call succeeds; a volume that fails the check is not made again. On failure it detaches
// and deletes what it made, also a volume that a failed attach has mounted all the same, writes a
// message into error and returns false. When what a failed attach mounted cannot be detached, there
// is no other try, the image stays, volume->attached is true and the message says so; a later
// pp_volume_detach finishes the work.
bool pp_volume_attach(pp_volume_t *volume, const char *tool, const char *mount_point, char *error,
                      size_t error_size);

// As pp_volume_attach, with the check of the mounted volume and volume->look given. The tests of
// the harness pass a check of their own, because the folder of a stand-in tool lies on the volume
// of the machine that runs them, which is case-insensitive on a Mac.
bool pp_volume_attach_probed(pp_volume_t *volume, const char *tool, const char *mount_point,
                             pp_volume_probe_t probe, pp_volume_look_t look, char *error,
                             size_t error_size);

// Whether a volume is mounted at mount_point: its device differs from that of the folder that holds
// it. The device is compared, and not the name of a mount in statfs, because the mount point may
// lie below a link such as /var, which is /private/var, and a name would have to be resolved first.
// A mount point that is missing is not mounted; one that cannot be looked at counts as mounted.
bool pp_volume_is_mounted(const char *mount_point);

// Detaches the volume, which ends the programs that still use it with errors, and deletes the
// image. A volume that is not attached is left as it is and the call succeeds. A failed try is
// repeated after a longer pause each time; when one has failed and no volume is mounted any more,
// the detach is done and volume->note holds what the tool said. On failure it writes a message into
// error, with the tool's words and the number of tries, and returns false; the image stays, so
// that nothing deletes files that are still mounted.
bool pp_volume_detach(pp_volume_t *volume, const char *tool, char *error, size_t error_size);

#endif
