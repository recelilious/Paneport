// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The scan for mappings that are writable and executable at once (stage L5, S5.0.1), which the
// device test flavor repeats every ten seconds beside a running session, and at every change of
// the JIT state. C-0012 section 3 passes the phase 1 gate only when no mapping is both by its
// current protection; the maximum protection is a measure. The scan is the cheap sibling of the
// address map walk (address_space.h): it keeps no counts of where executable pages lie, so it
// needs neither the image list of the loader nor the pool's registry, it logs nothing and it
// allocates nothing. Only test builds compile this file: a build check
// (tests/native/check_not_compiled.cmake) fails when the shipped build's list of sources holds the
// scanner, or its objects hold it or define its symbols. It does not read the framework itself.

#ifndef PANEPORT_HOST_REGION_SCAN_H
#define PANEPORT_HOST_REGION_SCAN_H

#include <stdbool.h>
#include <stdint.h>

#include "paneport/testing.h"

// Adds one region to a scan: counts it, counts it as a finding when its current protection is
// writable and executable, writes the finding to ranges while the capacity lasts, and counts it
// in the measure when its maximum protection allows both. protection and max_protection are the
// system's VM_PROT_ bits, which are the PP_TEST_REGION_ bits. The walk calls it for every
// region; the tests call it with regions that no system would map. ranges may be NULL when
// capacity is 0.
void pp_region_scan_add(pp_test_region_scan_t *scan, pp_test_region_range_t *ranges,
                        uint32_t capacity, uint64_t start, uint64_t size, int protection,
                        int max_protection);

// Walks every region of the task, the submaps that the system shares between processes
// included, and adds each to the scan, which it resets first except for its struct_size. Any
// thread. Returns false when the system refuses the walk.
bool pp_region_scan_walk(pp_test_region_scan_t *scan, pp_test_region_range_t *ranges,
                         uint32_t capacity);

#endif // PANEPORT_HOST_REGION_SCAN_H
