// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "unseen.h"

#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>

#include "show.h"

// When the input is sent, after the start of the run.
#define INPUT_AFTER_MS 500U
// How long the program may take to end, as the app waits for it.
#define END_WITHIN_MS 500U
// After this much longer the run is given up.
#define GIVE_UP_AFTER_MS 3000U

// Bit 29 of a key message's lparam: Alt is down.
#define WITH_ALT (1UL << 29U)

struct run {
    bool as_quit;
    unsigned milliseconds;
    uint64_t started;
    // When the window was asked to end, or 0 before that.
    uint64_t asked;
    bool sent;
    bool given_up;
    bool seen;
};

static void post_key(HWND window, UINT message, WPARAM key, unsigned scan, unsigned long more) {
    (void)PostMessageW(window, message, key, (LPARAM)(((unsigned long)scan << 16U) | more | 1UL));
}

// Messages to the program's own window, which reach no other and move nothing on the desktop.
// Alt and F10 alone are among them, which Windows makes a command for a menu. A window without a
// menu that is never shown does not stop at that command, so this run does not prove that the
// program swallows it.
static void send_input(HWND window) {
    post_key(window, WM_KEYDOWN, 'W', 0x11U, 0UL);
    post_key(window, WM_KEYUP, 'W', 0x11U, 0UL);
    post_key(window, WM_SYSKEYDOWN, VK_MENU, 0x38U, WITH_ALT);
    post_key(window, WM_SYSKEYUP, VK_MENU, 0x38U, 0UL);
    post_key(window, WM_SYSKEYDOWN, VK_F10, 0x44U, 0UL);
    post_key(window, WM_SYSKEYUP, VK_F10, 0x44U, 0UL);
    (void)PostMessageW(window, WM_SYSCOMMAND, SC_KEYMENU, 0);
    (void)PostMessageW(window, WM_MOUSEMOVE, 0U, MAKELPARAM(123, 45));
    (void)PostMessageW(window, WM_LBUTTONDOWN, MK_LBUTTON, MAKELPARAM(123, 45));
    (void)PostMessageW(window, WM_LBUTTONUP, 0U, MAKELPARAM(123, 45));
    (void)PostMessageW(window, WM_MOUSEWHEEL, MAKEWPARAM(0U, WHEEL_DELTA), 0);
}

// Alt and F4 alone, as the app's Quit sends them. Windows 11 makes no close of them for a window
// that was never shown, so the close that a shown window would get from them follows.
static void send_quit(HWND window) {
    post_key(window, WM_SYSKEYDOWN, VK_MENU, 0x38U, WITH_ALT);
    post_key(window, WM_SYSKEYDOWN, VK_F4, 0x3eU, WITH_ALT);
    post_key(window, WM_SYSKEYUP, VK_F4, 0x3eU, WITH_ALT);
    post_key(window, WM_SYSKEYUP, VK_MENU, 0x38U, 0UL);
    (void)PostMessageW(window, WM_SYSCOMMAND, SC_CLOSE, 0);
}

static void ask_to_end(HWND window, bool as_quit) {
    if (as_quit) {
        send_quit(window);
    } else {
        (void)PostMessageW(window, WM_CLOSE, 0U, 0);
    }
}

static void each_frame(void *context, HWND window, uint64_t now_ms) {
    struct run *run = context;
    run->seen = (run->seen || IsWindowVisible(window) != FALSE) != 0;
    if (!run->sent && !run->as_quit && now_ms - run->started >= INPUT_AFTER_MS) {
        send_input(window);
        run->sent = true;
    }
    if (run->asked == 0U && now_ms - run->started >= run->milliseconds) {
        ask_to_end(window, run->as_quit);
        run->asked = now_ms;
    }
    if (run->asked != 0U && !run->given_up && now_ms - run->asked >= GIVE_UP_AFTER_MS) {
        (void)PostMessageW(window, WM_CLOSE, 0U, 0);
        run->given_up = true;
    }
}

int unseen_run(bool as_quit, unsigned milliseconds) {
    struct run run = {
        .as_quit = as_quit,
        .milliseconds = milliseconds,
        .started = show_now_ms(),
    };
    const struct show_options options = {
        .hidden = true,
        .volume = 0.0F,
        .each_frame = each_frame,
        .context = &run,
    };
    const int shown = show_run(&options);
    const uint64_t ended = show_now_ms();
    if (run.asked == 0U || run.given_up || run.seen || shown != EXIT_SUCCESS) {
        (void)printf("unseen: failed: %s\n",
                     run.seen ? "the window was visible" : "it did not end as it was asked to");
        return EXIT_FAILURE;
    }
    const unsigned long long took = ended - run.asked;
    (void)printf("unseen: ended with 0, %llu ms after %s\n", took,
                 as_quit ? "Alt and F4" : "WM_CLOSE");
    return took <= END_WITHIN_MS ? EXIT_SUCCESS : EXIT_FAILURE;
}
