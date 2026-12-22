// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The ring of present times behind pp_frames_read of paneport/frames.h.

#ifndef PANEPORT_HOST_FRAMES_H
#define PANEPORT_HOST_FRAMES_H

#include <stdint.h>

#include "paneport/frames.h"

// Records a present now. Any thread, at any time; it takes no lock, never waits and allocates
// nothing, so the runtime's present path may call it through the Wine bridge. A cap holds the
// presenting thread earlier, in pp_frame_pacer_wait (frame_pacer.h).
void pp_frames_record_present(void);

// Records a present with a given time, for tests.
void pp_frames_record(uint64_t time_ns);

// The two halves of pp_frames_record, for tests that must hold a writer between them: take a
// sequence number, then publish a time under it. A caller that takes a number publishes it once.
uint64_t pp_frames_take(void);
void pp_frames_publish(uint64_t sequence, uint64_t time_ns);

#endif // PANEPORT_HOST_FRAMES_H
