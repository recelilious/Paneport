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

typedef struct pp_volume_t {
    // The temporary folder that holds the image, or "" before pp_volume_attach and after
    // pp_volume_detach.
    char image_folder[PATH_MAX];
    // The folder at which the volume is mounted, as pp_volume_attach got it.
    char mount_point[PATH_MAX];
    // Whether the volume is mounted.
    bool attached;
} pp_volume_t;

// Checks that the volume at mount_point is case-sensitive: two files whose names differ in case
// only must both exist. On failure it writes a message into error and returns false.
bool pp_volume_probe_case(const char *mount_point, char *error, size_t error_size);

// A check of a mounted volume, as pp_volume_probe_case is.
typedef bool (*pp_volume_probe_t)(const char *mount_point, char *error, size_t error_size);

// Makes a case-sensitive volume and mounts it at mount_point, which is made when it is missing.
// tool is PP_VOLUME_TOOL, or a stand-in of the same command line for the tests. After the mount
// it checks the volume: two files whose names differ in case only must both exist. On failure it
// detaches and deletes what it made, writes a message into error and returns false.
bool pp_volume_attach(pp_volume_t *volume, const char *tool, const char *mount_point, char *error,
                      size_t error_size);

// As pp_volume_attach, with the check of the mounted volume given. The tests of the harness pass a
// check of their own, because the folder of a stand-in tool lies on the volume of the machine that
// runs them, which is case-insensitive on a Mac.
bool pp_volume_attach_probed(pp_volume_t *volume, const char *tool, const char *mount_point,
                             pp_volume_probe_t probe, char *error, size_t error_size);

// Detaches the volume, which ends the programs that still use it with errors, and deletes the
// image. A volume that is not attached is left as it is and the call succeeds. On failure it
// writes a message into error and returns false; the image stays, so that nothing deletes files
// that are still mounted.
bool pp_volume_detach(pp_volume_t *volume, const char *tool, char *error, size_t error_size);

#endif
