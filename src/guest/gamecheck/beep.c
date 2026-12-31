// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "beep.h"

#include <math.h>

#define TONE_HZ 660.0
// Soft: far below the loudest that the stream can hold.
#define LOUDEST 0.15
// The beep grows and fades over this time, so that it does not click.
#define FADE_MS 10U
#define TWO_PI 6.283185307179586

enum beep_side beep_side_at(uint64_t milliseconds) {
    const uint64_t at = milliseconds % BEEP_CYCLE_MS;
    if (at < BEEP_LENGTH_MS) {
        return BEEP_LEFT;
    }
    if (at >= BEEP_RIGHT_MS && at < BEEP_RIGHT_MS + BEEP_LENGTH_MS) {
        return BEEP_RIGHT;
    }
    return BEEP_NONE;
}

float beep_sample(uint64_t frame, uint32_t rate, enum beep_side side) {
    const uint64_t cycle = (uint64_t)rate * BEEP_CYCLE_MS / 1000U;
    const uint64_t length = (uint64_t)rate * BEEP_LENGTH_MS / 1000U;
    const uint64_t first = side == BEEP_RIGHT ? (uint64_t)rate * BEEP_RIGHT_MS / 1000U : 0U;
    const uint64_t at = cycle == 0U ? 0U : frame % cycle;
    if (side == BEEP_NONE || at < first || at >= first + length) {
        return 0.0F;
    }
    const uint64_t into = at - first;
    const uint64_t to_end = length - into;
    const double fade = (double)rate * FADE_MS / 1000.0;
    const double edge = fmin((double)(into < to_end ? into : to_end) / fade, 1.0);
    return (float)(LOUDEST * edge * sin(TWO_PI * TONE_HZ * (double)into / (double)rate));
}
