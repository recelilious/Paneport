// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The names in the calling task's Mach port space, for the case member dead_names_max: a send
// right to a thread's port that nothing gives back stays in the space as a dead name once the
// thread's port dies (docs/design/runtime-macos-harness.md section 5.9). macOS only.

#ifndef PP_HARNESS_PORT_NAMES_H
#define PP_HARNESS_PORT_NAMES_H

#include <stdbool.h>
#include <stdint.h>

// Counts the calling task's port names into names, and into dead_names how many of them are
// dead names (MACH_PORT_TYPE_DEAD_NAME). Returns false, and leaves both untouched, when the task
// cannot list its names. Callable from any thread.
bool pp_port_names_count(uint32_t *names, uint32_t *dead_names);

#endif // PP_HARNESS_PORT_NAMES_H
