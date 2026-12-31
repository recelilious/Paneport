// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What does not come as a plain window message: the gamepads, which XInput is asked for, and the
// relative motion of the mouse, which comes as raw input. Both are handed to the tracker. All calls
// belong on the thread of the window.

#ifndef GAMECHECK_DEVICES_H
#define GAMECHECK_DEVICES_H

#include <stdbool.h>
#include <stdint.h>
#include <windows.h>

#include "tracker.h"

// The state of XInput, with the layout of the SDK's xinput.h, which is not part of every toolchain.
struct xinput_state {
    DWORD packet;
    struct pad_reading gamepad;
};

_Static_assert(sizeof(struct pad_reading) == 12U, "XINPUT_GAMEPAD has 12 bytes");

struct pads {
    // Nothing when Windows has no XInput; the program then runs without gamepads.
    DWORD(WINAPI *get_state)(DWORD slot, struct xinput_state *state);
};

// Loads XInput by name, so that a Windows without it can still run the program. The library stays
// loaded until the process ends.
struct pads pads_load(void);

// Asks for every slot and hands each answer to the tracker.
void pads_poll(const struct pads *pads, struct tracker *tracker);

// Asks for the raw input of the mouse for this window. False when Windows refuses.
bool motion_register(HWND window);

// Reads a WM_INPUT message by its lparam and hands a relative motion to the tracker.
void motion_read(LPARAM lparam, struct tracker *tracker, uint64_t now_ms);

#endif
