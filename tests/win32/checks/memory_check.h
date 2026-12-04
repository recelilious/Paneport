// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The physical memory that Windows reports, and large commits of ordinary memory (stages S6.3.2
// and S6.3.3, docs/design/memory.md sections 3 and 9). In Paneport's single-process mode the
// runtime reports the physical memory that the host derived from the app's memory limit, and
// what the host's budget leaves of it as available; with the host's memory tier open, it puts
// large commits of readable and writable memory in the tier. The first check prints what each
// call reports, which the harness compares with what the host derived from its memory stub. The
// second commits, fills, reads back and frees 256 MiB in blocks, which in the harness's tier
// cases go through the tier. Both also run natively on Windows, where nothing is fixed but the
// agreement of the calls.

#ifndef PP_MEMORY_CHECK_H
#define PP_MEMORY_CHECK_H

#include <stdbool.h>

#include "test_output.h"

// Prints the physical memory that GlobalMemoryStatusEx, GlobalMemoryStatus,
// GetPhysicallyInstalledSystemMemory, the basic and the performance classes of
// NtQuerySystemInformation and GetPerformanceInfo report, a line or two each, and a line that
// says whether they agree: one total in all of them, a page size of 4096 bytes, and available
// memory that is not more than the total. GetPhysicallyInstalledSystemMemory may report more
// than the total, as Windows does for memory that the firmware keeps. Returns whether every check
// passed.
bool pp_memory_report(struct pp_test_run *run, const char *area);

// Commits 256 MiB of readable and writable memory in 16 blocks of 16 MiB: 8 of them in one
// reservation of 128 MiB, committed block by block, and 8 reserved and committed at once. Checks
// that every block starts as zeroes, fills each word with a value of its own, and prints the line
// "<area>: committed 256 MiB in 16 blocks of 16 MiB, 8 of them in one reservation". It reads every
// word back, makes a block read-only and writable again, decommits the reservation's blocks and
// prints "<area>: decommitted 128 MiB of the reservation", commits one of them again, which must
// read as zeroes, releases everything and prints "<area>: freed 256 MiB". With handshake, after
// each of those three lines it waits up to a minute for the file C:\paneport-tests\tier-checked,
// which the harness makes once it has read the tier's counters, and deletes it. Prints one line
// for each group of checks. Returns whether every check passed.
bool pp_memory_tier_blocks(struct pp_test_run *run, const char *area, bool handshake);

#endif
