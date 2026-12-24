// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The pace of the presents behind pp_frames_set_cap of paneport/frames.h: when a present may go
// out, so that a session presents no more often than its frame rate cap allows.

#ifndef PANEPORT_HOST_FRAME_PACER_H
#define PANEPORT_HOST_FRAME_PACER_H

#include <stdint.h>

// How many threads may wait for a turn at once. More than one is rare: only the swapchain that has
// the layer gets drawables.
#define PP_FRAME_PACER_THREADS 4U

// When a present that is ready at now_ns goes out, in the same clock, after the present that was
// due at last_due_ns, which is 0 when there was none. period_ns is the least time between two
// presents. The result is now_ns for a present that need not wait. It is at most one period after
// now_ns, and one more for each other thread that waits, up to PP_FRAME_PACER_THREADS of them.
// *due_ns receives the time to pass as last_due_ns for the next present: a present that is late by
// less than a period keeps the beat, so that small delays do not add up and lower the rate, and
// one that is later starts a new beat, so that no burst makes up for a pause.
uint64_t pp_frame_pacer_next(uint64_t last_due_ns, uint64_t period_ns, uint64_t now_ns,
                             uint64_t *due_ns);

// Holds the calling thread until its next present may go out under the cap that paces, the
// session's own one or without it the governor's heat cap, and returns at once without either. Any
// thread; it takes no lock and allocates nothing, so a thread may end inside it. Threads that
// present at once share the cap. The runtime calls it through the Wine bridge before it takes a
// drawable.
void pp_frame_pacer_wait(void);

// Returns the session's own cap (pp_frames_set_cap), 0 for none. Any thread.
uint32_t pp_frame_pacer_cap(void);

// Sets the governor's heat cap, in frames per second; 0 for none. Any thread.
void pp_frame_pacer_set_thermal_cap(uint32_t frames_per_second);

#endif // PANEPORT_HOST_FRAME_PACER_H
