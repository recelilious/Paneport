// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The arguments of dockhost.exe: --app <id> --client <folder> [--prepare], in any order
// (docs/design/dock-host.md section 7.1).

#ifndef DOCK_ARGUMENTS_H
#define DOCK_ARGUMENTS_H

#include <stdbool.h>
#include <stdint.h>
#include <wchar.h>

// The longest client folder that is accepted, in UTF-16 units. With the library's name behind it,
// the path stays below the 260 units that Windows' loader takes without a manifest.
#define DOCK_CLIENT_FOLDER_MAX 200U

struct dock_arguments {
    // The title's app ID, above 0.
    uint32_t app;
    // The client's folder, an absolute path in the caller's argument vector.
    const wchar_t *client_folder;
    // Whether Valve's client is asked to prepare the title's executables (section 8).
    bool prepare;
};

// Reads the arguments behind the program's name. False when one is unknown, repeated, missing or
// malformed; the result is then not to be used.
bool dock_arguments_read(int argc, wchar_t *const *argv, struct dock_arguments *arguments);

// Whether text is a client folder that the program accepts: an absolute path on a drive, "X:\...",
// of at most DOCK_CLIENT_FOLDER_MAX units, with no character that a Windows file name cannot hold
// and no part "." or "..". Network and device paths and forward slashes are refused.
bool dock_arguments_is_folder(const wchar_t *text);

#endif
