// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "candidate.h"

// docs/design/dock-interfaces.md sections 6.1 and 6.2. build-dockhost.sh looks for each of them in
// the device test build and in the program that ships, which must have none.
const struct dock_candidate_names dock_candidate_names = {
    .exports = {"CreateInterface", "Steam_BGetCallback", "Steam_FreeLastCallback"},
    .object = "CLIENTENGINE_INTERFACE_VERSION005",
};
