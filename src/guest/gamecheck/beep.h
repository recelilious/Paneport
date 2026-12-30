// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// The sound of the check: a short soft beep on the left, then one on the right, every two seconds.
// The thread that plays it and the logic that lights the speakers both read the times from here.
// No call of Windows; any thread.

#ifndef GAMECHECK_BEEP_H
#define GAMECHECK_BEEP_H

#include <stdint.h>

// Every cycle begins with the left beep; the right one follows after a pause.
#define BEEP_CYCLE_MS 2000U
#define BEEP_LENGTH_MS 180U
#define BEEP_RIGHT_MS 400U

enum beep_side { BEEP_NONE, BEEP_LEFT, BEEP_RIGHT };

// The side that sounds at a time of the stream, in milliseconds from its start.
enum beep_side beep_side_at(uint64_t milliseconds);

// The sample of one frame of the stream for the channel of one side, from -1 to 1. It is 0 where
// that side is silent. The rate is in frames a second.
float beep_sample(uint64_t frame, uint32_t rate, enum beep_side side);

#endif
