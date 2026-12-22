// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The test build of the Dock host: dock_run over a token of the tests, records of the stub client
// and shortened limits. main.c calls it when it is built with PANEPORT_DOCKHOST_TEST.

#ifndef PP_DOCKHOST_TEST_H
#define PP_DOCKHOST_TEST_H

#include <wchar.h>

#include "exit_codes.h"
#include "token.h"

// Lays out the client's folder that --client names for the case's scenario, runs the Dock host
// with the arguments, checks what it left behind and returns its exit code. The token's buffer is
// main's.
enum dock_exit dock_test_run(struct dock_token *token, int argc, wchar_t *const *argv);

#endif
