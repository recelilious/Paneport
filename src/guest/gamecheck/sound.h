// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Plays the beeps of beep.h through WASAPI on a thread of its own, in the mix format of the default
// device, and says how far the stream has played. The calls below belong on one other thread.

#ifndef GAMECHECK_SOUND_H
#define GAMECHECK_SOUND_H

#include <stdbool.h>
#include <stdint.h>

#include "beep.h"
#include "tracker.h"

struct sound;

// The sample of one frame of the stream for one channel, as beep_sample gives it. It is called on
// the thread of the sound.
typedef float (*sound_sample)(uint64_t frame, uint32_t rate, enum beep_side side);

// How the frames of a stream lie in its buffer: interleaved, each sample a 32-bit float or a
// 16-bit integer.
struct sound_format {
    unsigned channels;
    uint32_t rate;
    bool is_float;
};

// Writes count frames into the buffer, from the frame of the stream that is called first: the left
// beep into the first channel, the right one into the second, when the format has one, and silence
// into every other. The samples are scaled by the volume. No call of Windows; any thread.
void sound_fill(const struct sound_format *format, float volume, sound_sample sample,
                uint64_t first, void *buffer, uint32_t count);

// Starts the thread. The volume scales the samples, from 0 for none to 1. With no sample it plays
// the beeps of beep.h. Gives NULL when the thread cannot be made. The caller ends it with
// sound_stop.
struct sound *sound_start(float volume, sound_sample sample);

// What the stream does now, and how much of it the device has played, in milliseconds.
void sound_read(struct sound *sound, enum sound_state *state, uint64_t *played_ms);

// Stops the thread and gives everything back. A thread that does not end soon, as inside a call of
// Windows, is left with what it holds to the end of the process. NULL does nothing.
void sound_stop(struct sound *sound);

#endif
