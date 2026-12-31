// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// gamecheck.exe: shows a player what arrives inside Windows. README.md describes the picture and
// the parts of the program. This file is built twice, and every other object is the same in both:
// - as it is, for the program that ships, which takes no argument;
// - with PANEPORT_GAMECHECK_TEST, for gamecheck_test.exe, which adds the modes of
//   tests/win32/gamecheck. Only one of them shows the window, so that a start without an argument
//   never covers the desktop of who builds it.

#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>

#include "devices.h"
#include "draw.h"
#include "show.h"
#include "sound.h"
#include "tracker.h"

#ifdef PANEPORT_GAMECHECK_TEST
#include "gamecheck_test.h"
#endif

// Every line that the program prints begins with this.
#define LINE_BEGINNING "gamecheck: "
// The longest line with its beginning and its line feed.
#define LINE_MAX_BYTES 256U

// How long the running ball takes from one end of its line to the other, and how often the digits
// change, so that they can be read.
#define BALL_SECONDS 2.5
#define DIGITS_PER_SECOND 2

// How long to wait after a frame when nothing paces them: while the window is covered, and in a
// window that is never shown.
#define COVERED_MILLISECONDS 50U
#define HIDDEN_MILLISECONDS 15U

// The clock of the picture, in the units of QueryPerformanceCounter.
struct clock {
    LONGLONG frequency;
    LONGLONG start;
    // The span that is being counted: since when, and how many frames came in it.
    LONGLONG since;
    unsigned frames;
    // When the last frame was shown, or 0 before the first.
    LONGLONG shown;
};

// Everything of one run. The window's user data points to it.
struct program {
    const struct show_options *options;
    HWND window;
    bool closed;
    struct tracker tracker;
    struct clock clock;
    struct drawing drawing;
    struct pads pads;
    // Nothing before the first picture, and when the thread of the sound cannot be made.
    struct sound *sound;
    bool ready;
};

// ---- The lines ------------------------------------------------------------------------------

// Writes one line with WriteFile, so that it does not wait in a buffer of the C library.
static void print_line(void *context, const char *line) {
    const struct program *program = context;
    if (program->options->said != NULL) {
        program->options->said(program->options->context, line);
    }
    char text[LINE_MAX_BYTES];
    const int length = snprintf(text, sizeof text, LINE_BEGINNING "%s\n", line);
    if (length > 0 && (size_t)length < sizeof text) {
        DWORD written = 0U;
        (void)WriteFile(GetStdHandle(STD_OUTPUT_HANDLE), text, (DWORD)length, &written, NULL);
    }
}

static int report(const char *call, HRESULT result) {
    (void)fprintf(stderr, LINE_BEGINNING "%s failed, HRESULT 0x%08lX\n", call,
                  (unsigned long)result);
    return EXIT_FAILURE;
}

// ---- The clock ------------------------------------------------------------------------------

static LONGLONG now(void) {
    LARGE_INTEGER counter;
    (void)QueryPerformanceCounter(&counter);
    return counter.QuadPart;
}

static LONGLONG frequency_of_clock(void) {
    LARGE_INTEGER frequency;
    (void)QueryPerformanceFrequency(&frequency);
    return frequency.QuadPart;
}

uint64_t show_now_ms(void) { return (uint64_t)(now() / (frequency_of_clock() / 1000)); }

static struct clock start_clock(void) {
    const LONGLONG start = now();
    return (struct clock){.frequency = frequency_of_clock(), .start = start, .since = start};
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

// How long ago the frame before this one was shown, in microseconds, or 0 for the first.
static uint64_t time_of_frame(struct clock *clock) {
    const LONGLONG time = now();
    const LONGLONG span = clock->shown == 0 ? 0 : time - clock->shown;
    clock->shown = time;
    return (uint64_t)(span * 1000000 / clock->frequency);
}

// ---- The window -----------------------------------------------------------------------------

// What the window answers once the tracker has seen the message.
static LRESULT answer(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    switch (message) {
    case WM_KEYDOWN:
    case WM_KEYUP:
    case WM_MOUSEMOVE:
    case WM_LBUTTONDOWN:
    case WM_LBUTTONUP:
    case WM_RBUTTONDOWN:
    case WM_RBUTTONUP:
    case WM_MBUTTONDOWN:
    case WM_MBUTTONUP:
    case WM_MOUSEWHEEL:
    case WM_MOUSEHWHEEL:
        return 0;
    case WM_XBUTTONDOWN:
    case WM_XBUTTONUP:
        // The documentation asks for TRUE here, not 0.
        return TRUE;
    default:
        // The keys with Alt stay with Windows, so that Alt+F4 closes the window.
        return DefWindowProcW(window, message, wparam, lparam);
    }
}

static LRESULT CALLBACK window_procedure(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    if (message == WM_CREATE) {
        // NOLINTNEXTLINE(performance-no-int-to-ptr): the message carries the pointer.
        const CREATESTRUCTW *create = (const CREATESTRUCTW *)lparam;
        (void)SetWindowLongPtrW(window, GWLP_USERDATA, (LONG_PTR)create->lpCreateParams);
        return 0;
    }
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the window keeps show_run's pointer as a number.
    struct program *program = (struct program *)GetWindowLongPtrW(window, GWLP_USERDATA);
    if (program == NULL) {
        return DefWindowProcW(window, message, wparam, lparam);
    }
    switch (message) {
    case WM_CLOSE:
        program->closed = true;
        return 0;
    case WM_ERASEBKGND:
        return 1;
    case WM_SETCURSOR:
        // The ring of the picture is the pointer.
        (void)SetCursor(NULL);
        return TRUE;
    case WM_SYSCOMMAND:
        // Alt or F10 alone would stop the program in a menu that it does not have.
        if ((wparam & 0xfff0U) == SC_KEYMENU) {
            return 0;
        }
        break;
    case WM_INPUT:
        // The default handling, below, cleans up after raw input.
        motion_read(lparam, &program->tracker, show_now_ms());
        break;
    default:
        tracker_message(&program->tracker, show_now_ms(), message, wparam, lparam);
        break;
    }
    return answer(window, message, wparam, lparam);
}

static void pump_messages(void) {
    MSG message;
    while (PeekMessageW(&message, NULL, 0U, 0U, PM_REMOVE) != 0) {
        (void)DispatchMessageW(&message);
    }
}

// One window without a border over the whole monitor.
static HWND create_window(struct program *program) {
    const WNDCLASSW window_class = {
        .lpfnWndProc = window_procedure,
        .hInstance = GetModuleHandleW(NULL),
        .lpszClassName = L"PaneportGameCheck",
    };
    if (RegisterClassW(&window_class) == 0) {
        return NULL;
    }
    const DWORD style = program->options->hidden ? WS_POPUP : WS_POPUP | WS_VISIBLE;
    return CreateWindowExW(0U, window_class.lpszClassName, L"Game check", style, 0, 0,
                           GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN), NULL, NULL,
                           window_class.hInstance, program);
}

// ---- The loop -------------------------------------------------------------------------------

// The first picture is there: from here on the pointer's moves count, and the sound begins.
static void become_ready(struct program *program) {
    POINT place = {0, 0};
    const bool has_place =
        (GetCursorPos(&place) != FALSE && ScreenToClient(program->window, &place) != FALSE) != 0;
    tracker_ready(&program->tracker, has_place, place.x, place.y);
    if (!program->options->silent) {
        program->sound = sound_start(program->options->volume, program->options->sample);
    }
    program->ready = true;
}

// Hands the tracker what no message brings.
static void look_around(struct program *program, uint64_t now_ms) {
    pads_poll(&program->pads, &program->tracker);
    if (program->ready && !program->options->silent) {
        enum sound_state state = SOUND_FAILED;
        uint64_t played_ms = 0U;
        if (program->sound != NULL) {
            sound_read(program->sound, &state, &played_ms);
        }
        tracker_sound(&program->tracker, now_ms, state, played_ms);
    }
    tracker_tick(&program->tracker, now_ms);
}

// Draws one frame and shows it.
static struct draw_result draw_frame(struct program *program) {
    tick(&program->clock, &program->tracker.scene);
    const struct draw_result result = draw_scene(&program->drawing, &program->tracker.scene);
    if (result.failed_call != NULL) {
        return result;
    }
    if (result.result == S_OK) {
        tracker_picture(&program->tracker, time_of_frame(&program->clock));
    } else if (result.result == DXGI_STATUS_OCCLUDED) {
        Sleep(COVERED_MILLISECONDS);
    }
    if (program->options->hidden) {
        Sleep(HIDDEN_MILLISECONDS);
    }
    if (!program->ready) {
        become_ready(program);
    }
    return result;
}

static struct draw_result run_frames(struct program *program, struct draw_result result) {
    while (result.failed_call == NULL) {
        const uint64_t now_ms = show_now_ms();
        if (program->options->each_frame != NULL) {
            program->options->each_frame(program->options->context, program->window, now_ms);
        }
        pump_messages();
        if (program->closed) {
            break;
        }
        look_around(program, now_ms);
        result = draw_frame(program);
    }
    return result;
}

static int show(struct program *program) {
    RECT area = {0, 0, 0, 0};
    if (GetClientRect(program->window, &area) == 0 || area.right <= 0 || area.bottom <= 0) {
        return report("GetClientRect", HRESULT_FROM_WIN32(GetLastError()));
    }
    // Without raw input the program still shows everything but the ball of the mouse.
    if (!motion_register(program->window)) {
        (void)report("RegisterRawInputDevices", HRESULT_FROM_WIN32(GetLastError()));
    }
    program->pads = pads_load();
    const struct draw_result opened =
        draw_open(&program->drawing, program->window, (unsigned)area.right, (unsigned)area.bottom);
    program->drawing.drawn = program->options->drawn;
    program->drawing.drawn_context = program->options->context;
    program->clock = start_clock();
    const struct draw_result result = run_frames(program, opened);
    sound_stop(program->sound);
    tracker_end(&program->tracker);
    draw_close(&program->drawing);
    return result.failed_call == NULL ? EXIT_SUCCESS : report(result.failed_call, result.result);
}

int show_run(const struct show_options *options) {
    // The times of the frames make it too large for the stack of a careful program.
    struct program *program = calloc(1U, sizeof *program);
    if (program == NULL) {
        return report("calloc", E_OUTOFMEMORY);
    }
    program->options = options;
    tracker_start(&program->tracker, show_now_ms(), print_line, program);
    if (options->sums_at_end_only) {
        program->tracker.next_sums_at = UINT64_MAX;
    }
    // Windows would otherwise give the program fewer pixels than the monitor has.
    (void)SetProcessDPIAware();
    int code = EXIT_FAILURE;
    program->window = create_window(program);
    if (program->window == NULL) {
        code = report("CreateWindowExW", HRESULT_FROM_WIN32(GetLastError()));
    } else {
        code = show(program);
        (void)DestroyWindow(program->window);
    }
    free(program);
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
    const struct show_options options = {.volume = 1.0F};
    return show_run(&options);
}
