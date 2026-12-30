// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Plays the beeps of beep.h through WASAPI on a thread of its own, in the mix format of the default
// device, and says how far the stream has played. The calls below belong on one other thread.

#ifndef GAMECHECK_SOUND_H
#define GAMECHECK_SOUND_H

#include <stdint.h>

#include "tracker.h"

struct sound;

// Starts the thread. The volume scales the beeps, from 0 for none to 1. Gives NULL when the thread
// cannot be made. The caller ends it with sound_stop.
struct sound *sound_start(float volume);

// What the stream does now, and how much of it the device has played, in milliseconds.
void sound_read(struct sound *sound, enum sound_state *state, uint64_t *played_ms);

// Stops the thread and gives everything back. A thread that does not end soon, as inside a call of
// Windows, is left with what it holds to the end of the process. NULL does nothing.
void sound_stop(struct sound *sound);

#endif
