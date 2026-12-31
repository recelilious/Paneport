// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "devices.h"

// The raw input usage of the mouse on the page of the generic desktop, from the HID usage tables.
// The header that names them is not part of every toolchain's windows.h.
#define USAGE_PAGE_GENERIC 0x01U
#define USAGE_MOUSE 0x02U

struct pads pads_load(void) {
    struct pads pads = {NULL};
    HMODULE library = LoadLibraryA("xinput1_4.dll");
    if (library != NULL) {
        pads.get_state = (DWORD(WINAPI *)(DWORD, struct xinput_state *))(
            void (*)(void))GetProcAddress(library, "XInputGetState");
    }
    return pads;
}

void pads_poll(const struct pads *pads, struct tracker *tracker) {
    if (pads->get_state == NULL) {
        return;
    }
    for (unsigned slot = 0U; slot < TRACKER_SLOTS; slot++) {
        struct xinput_state state = {0};
        const bool connected = pads->get_state(slot, &state) == ERROR_SUCCESS;
        tracker_pad(tracker, slot, connected ? &state.gamepad : NULL);
    }
}

bool motion_register(HWND window) {
    const RAWINPUTDEVICE mouse = {USAGE_PAGE_GENERIC, USAGE_MOUSE, 0U, window};
    return RegisterRawInputDevices(&mouse, 1U, sizeof mouse) != FALSE;
}

void motion_read(LPARAM lparam, struct tracker *tracker, uint64_t now_ms) {
    RAWINPUT raw;
    UINT size = sizeof raw;
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the message carries the handle as a number.
    HRAWINPUT handle = (HRAWINPUT)lparam;
    if (GetRawInputData(handle, RID_INPUT, &raw, &size, sizeof(RAWINPUTHEADER)) == (UINT)-1 ||
        raw.header.dwType != RIM_TYPEMOUSE) {
        return;
    }
    // A position is no motion: it shows with the pointer.
    if ((raw.data.mouse.usFlags & MOUSE_MOVE_ABSOLUTE) == 0U) {
        tracker_motion(tracker, now_ms, raw.data.mouse.lLastX, raw.data.mouse.lLastY);
    }
}
