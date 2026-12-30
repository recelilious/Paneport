// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// gamecheck.exe: shows a player what arrives inside Windows. README.md describes the picture and
// the parts of the program. This file is built twice, and every other object is the same in both:
// - as it is, for the program that ships, which takes no argument;
// - with PANEPORT_GAMECHECK_TEST, for gamecheck_test.exe, which adds the modes of
//   tests/win32/gamecheck. Only one of them opens the window, so that a start without an argument
//   never covers the desktop of who builds it.

#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>

#include "draw.h"

#ifdef PANEPORT_GAMECHECK_TEST
#include "gamecheck_test.h"
#endif

// How long the running ball takes from one end of its line to the other, and how often the digits
// change, so that they can be read.
#define BALL_SECONDS 2.5
#define DIGITS_PER_SECOND 2

// How long to wait when the window is hidden, where nothing paces the frames.
#define HIDDEN_MILLISECONDS 50U

// What the window procedure and the loop share. The window's user data points to it.
struct window_state {
    bool closed;
};

// The clock of the picture, in the units of QueryPerformanceCounter.
struct clock {
    LONGLONG frequency;
    LONGLONG start;
    // The span that is being counted: since when, and how many frames came in it.
    LONGLONG since;
    unsigned frames;
};

static LRESULT CALLBACK window_procedure(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the window keeps run's pointer as a number.
    struct window_state *state = (struct window_state *)GetWindowLongPtrW(window, GWLP_USERDATA);
    switch (message) {
    case WM_CREATE: {
        // NOLINTNEXTLINE(performance-no-int-to-ptr): the message carries the pointer.
        const CREATESTRUCTW *create = (const CREATESTRUCTW *)lparam;
        (void)SetWindowLongPtrW(window, GWLP_USERDATA, (LONG_PTR)create->lpCreateParams);
        return 0;
    }
    case WM_CLOSE:
        if (state != NULL) {
            state->closed = true;
        }
        return 0;
    case WM_ERASEBKGND:
        return 1;
    case WM_SETCURSOR:
        // The ring of the picture is the pointer.
        (void)SetCursor(NULL);
        return TRUE;
    default:
        return DefWindowProcW(window, message, wparam, lparam);
    }
}

static void pump_messages(void) {
    MSG message;
    while (PeekMessageW(&message, NULL, 0U, 0U, PM_REMOVE) != 0) {
        (void)TranslateMessage(&message);
        (void)DispatchMessageW(&message);
    }
}

static int report(const char *call, HRESULT result) {
    (void)fprintf(stderr, "gamecheck: %s failed, HRESULT 0x%08lX\n", call, (unsigned long)result);
    return EXIT_FAILURE;
}

// One window without a border over the whole monitor.
static HWND create_window(struct window_state *state) {
    const WNDCLASSW window_class = {
        .lpfnWndProc = window_procedure,
        .hInstance = GetModuleHandleW(NULL),
        .lpszClassName = L"PaneportGameCheck",
    };
    if (RegisterClassW(&window_class) == 0) {
        return NULL;
    }
    return CreateWindowExW(0U, window_class.lpszClassName, L"Game check", WS_POPUP | WS_VISIBLE, 0,
                           0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN), NULL,
                           NULL, window_class.hInstance, state);
}

static LONGLONG now(void) {
    LARGE_INTEGER counter;
    (void)QueryPerformanceCounter(&counter);
    return counter.QuadPart;
}

static struct clock start_clock(void) {
    LARGE_INTEGER frequency;
    (void)QueryPerformanceFrequency(&frequency);
    const LONGLONG start = now();
    return (struct clock){.frequency = frequency.QuadPart, .start = start, .since = start};
}

// Moves the ball to where the time says, not by a step for each frame, so that a frame that comes
// late shows as a jump. Also counts the frame.
static void tick(struct clock *clock, struct scene *scene) {
    const LONGLONG time = now();
    const double seconds = (double)(time - clock->start) / (double)clock->frequency;
    const double ways = seconds / BALL_SECONDS;
    const double part = ways - (2.0 * (double)(LONGLONG)(ways / 2.0));
    scene->ball = (float)(part <= 1.0 ? part : 2.0 - part);

    clock->frames++;
    const LONGLONG span = time - clock->since;
    if (span * DIGITS_PER_SECOND >= clock->frequency) {
        const double rate = (double)clock->frames * (double)clock->frequency / (double)span;
        scene->frames = (int)(rate + 0.5);
        clock->since = time;
        clock->frames = 0U;
    }
}

static int show(HWND window, const struct window_state *state) {
    RECT area = {0, 0, 0, 0};
    if (GetClientRect(window, &area) == 0 || area.right <= 0 || area.bottom <= 0) {
        return report("GetClientRect", HRESULT_FROM_WIN32(GetLastError()));
    }
    struct drawing drawing = {0};
    struct scene scene = {.frames = -1};
    struct draw_result result =
        draw_open(&drawing, window, (unsigned)area.right, (unsigned)area.bottom);
    struct clock clock = start_clock();
    while (result.failed_call == NULL && !state->closed) {
        tick(&clock, &scene);
        result = draw_scene(&drawing, &scene);
        if (result.result == DXGI_STATUS_OCCLUDED) {
            Sleep(HIDDEN_MILLISECONDS);
        }
        pump_messages();
    }
    draw_close(&drawing);
    return result.failed_call == NULL ? EXIT_SUCCESS : report(result.failed_call, result.result);
}

static int run(void) {
    struct window_state state = {.closed = false};
    // Windows would otherwise give the program fewer pixels than the monitor has.
    (void)SetProcessDPIAware();
    HWND window = create_window(&state);
    if (window == NULL) {
        return report("CreateWindowExW", HRESULT_FROM_WIN32(GetLastError()));
    }
    const int code = show(window, &state);
    (void)DestroyWindow(window);
    return code;
}

int main(int argc, char **argv) {
#ifdef PANEPORT_GAMECHECK_TEST
    if (!gamecheck_test_wants_window(argc, argv)) {
        return gamecheck_test_run(argc, argv);
    }
#else
    (void)argc;
    (void)argv;
#endif
    return run();
}
