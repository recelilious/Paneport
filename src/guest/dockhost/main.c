// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// dockhost.exe: the first process of a Dock session (docs/design/dock-host.md). This file is
// built three times, and every other object that the programs share is the same in all of them:
// - as it is, for the program that ships;
// - with PANEPORT_DOCK_TRY, for the device test build, which also has the mode of try.h;
// - with PANEPORT_DOCKHOST_TEST, for dockhost_test.exe, which stands on the token port and the
//   records of tests/win32/dockhost instead and has the mode as well.

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include "guard.h"
#include "steps.h"
#include "token.h"

#ifdef PANEPORT_DOCK_TRY
#include "try.h"
#endif

#ifdef PANEPORT_DOCKHOST_TEST
#include "dockhost_test.h"
#else
static enum dock_exit run(struct dock_token *token, int argc, wchar_t *const *argv) {
    static const struct dock_host host = {
        .take_token = dock_token_take_from_ntdll,
        .records = &dock_product_records,
        .limits = &dock_product_limits,
        .observer = NULL,
    };
#ifdef PANEPORT_DOCK_TRY
    // The candidate that the first tries on the iPhone are to confirm. There is none yet, so the
    // mode refuses every library. The session that writes the interface record puts its port here,
    // from a source file that only this build links. Once it is confirmed, it moves with the size
    // and the hash of its library into dock_product_records.
    static const struct dock_client_port *const candidate = NULL;
    if (dock_try_wanted(argc, argv)) {
        return dock_try_run(&host, candidate, token, argc, argv);
    }
#endif
    return dock_run(&host, token, argc, argv);
}
#endif

// The C runtime calls it by name.
// NOLINTNEXTLINE(misc-use-internal-linkage)
int wmain(int argc, wchar_t **argv) {
    // The program is headless: an error of the loader is an exit code and never a window.
    (void)SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX | SEM_NOOPENFILEERRORBOX);
    struct dock_token *token = dock_guard_start();
    // These come back only when no library was loaded. Otherwise the process has ended inside.
#ifdef PANEPORT_DOCKHOST_TEST
    return (int)dock_test_run(token, argc, argv);
#else
    return (int)run(token, argc, argv);
#endif
}
