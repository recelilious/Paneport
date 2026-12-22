// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The guard on systems that are not Apple's, which have no Objective-C exceptions and no
// uncaught-exception handler of Foundation's: it does nothing. The host builds for Apple platforms
// only, so src/native/CMakeLists.txt lists this file for the other branch, which the project
// refuses to configure; it keeps the guard's two calls defined where the host's C parts are
// checked without Apple's headers.

#include "uncaught_guard.h"

void pp_uncaught_guard_install(void) {}

void pp_uncaught_guard_refresh(void) {}
