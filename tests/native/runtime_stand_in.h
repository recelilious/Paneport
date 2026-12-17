// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The stand-in for the CoreCLR hosting function that the host looks up with dlsym when pp_init
// runs (src/native/host/signals/signal_install.c). A test program that defines it, with default
// visibility, makes the host count its process as a CoreCLR host (test_signal_runtime.c). It
// starts nothing. It is declared here so that the program's one definition counts as part of an
// interface, which the process's symbol table exposes to the lookup.

#ifndef PANEPORT_TESTS_RUNTIME_STAND_IN_H
#define PANEPORT_TESTS_RUNTIME_STAND_IN_H

__attribute__((visibility("default"), used)) int coreclr_initialize(void);

#endif // PANEPORT_TESTS_RUNTIME_STAND_IN_H
