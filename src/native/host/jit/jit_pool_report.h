// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Test builds of the framework only (PANEPORT_FAULT_TRAIL, fault_report.h): the log of the JIT
// pool's regions at the session start, so that an address in a fault line of the host, or in a line
// of the Wine runtime's own stderr, can be placed in the pool.

#ifndef PANEPORT_HOST_JIT_POOL_REPORT_H
#define PANEPORT_HOST_JIT_POOL_REPORT_H

// Logs one line for each region of the pool (fault_text.h, pp_fault_format_pool_region): its
// index, the base of its executable view, the base of its writable alias when the region is mapped
// twice, its size, and whether it is for images (layout D2, jit.md section 6). Each region goes
// into the table of regions of fault_report.h too. Logs nothing for a pool that does not exist. The
// session's start calls it once the JIT state is ready, after pp_fault_report_session_started.
void pp_jit_pool_report(void);

#endif // PANEPORT_HOST_JIT_POOL_REPORT_H
