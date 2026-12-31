// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The faults of a round: each one is reported as it happens, before anybody can handle it
// (docs/design/dock-host.md section 7.5). Windows' loader catches a fault of a library's start
// code and only says that the load failed, and the program shows no report of its own for one
// that nobody handles. Only the device test build holds this file.

#ifndef DOCK_FAULTS_H
#define DOCK_FAULTS_H

// Puts a vectored exception handler in front, which reports faults (report.h) and changes nothing
// about them. Called once, from the main thread, before the library is opened, and never in the
// third round. Without a handler from Windows the round goes on without it.
void dock_faults_start(void);

#endif
