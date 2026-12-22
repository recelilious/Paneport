// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// xinput1_3.dll, a stand-in for the XInput library that some games bring in their own folder
// (docs/design/input.md section 5). It is our own code and knows nothing of any controller:
// XInputGetState gives one fixed state for slot 0, which no controller of the host can have, and
// no controller for the other slots. The harness puts it beside input.exe in two cases. In
// input_game_xinput the session names Wine's own library, as the app does for every game, so the
// program must print the host's gamepads and nothing of this library. In
// input_game_xinput_no_override nothing names it, and the program prints the fixed state, which
// shows that the file would win.
//
// It exports the one function that input.exe calls, and it has no version resource: Wine then
// prefers the file in the program's folder to its own library.

#include <windows.h>

// XInput's types, with the layout of the SDK's xinput.h, as programs/input.c declares them.
struct xinput_gamepad {
    WORD buttons;
    BYTE left_trigger;
    BYTE right_trigger;
    SHORT left_x;
    SHORT left_y;
    SHORT right_x;
    SHORT right_y;
};

_Static_assert(sizeof(struct xinput_gamepad) == 12U, "XINPUT_GAMEPAD has 12 bytes");

struct xinput_state {
    DWORD packet;
    struct xinput_gamepad gamepad;
};

// NOLINTNEXTLINE(misc-use-internal-linkage): the library exports it.
__declspec(dllexport) DWORD WINAPI XInputGetState(DWORD slot, struct xinput_state *state) {
    if (slot != 0U) {
        return ERROR_DEVICE_NOT_CONNECTED;
    }
    state->packet = 1U;
    // The two button bits that XInput leaves unused, 0x0400 and 0x0800, which pp_input_submit
    // refuses, so that the state cannot be one of the host's.
    state->gamepad = (struct xinput_gamepad){
        .buttons = 0x0c00U,
        .left_trigger = 1U,
        .right_trigger = 2U,
        .left_x = 3,
        .left_y = 4,
        .right_x = 5,
        .right_y = 6,
    };
    return ERROR_SUCCESS;
}
