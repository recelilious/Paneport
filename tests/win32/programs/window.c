// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// window.exe, the test program of the display driver (S5.1.6, docs/design/display-driver.md): it
// prints the desktop's size and modes, shows one borderless window over the whole monitor, fills
// it with one color, and fills it again with another after the monitor changed. The harness
// reads its lines, reads the image out of the layer, resizes the display and detaches it.
//
// Its argument says who follows it. With "follow", the harness does: the program waits for the
// resize, and then for the file C:\paneport-tests\detached, which says that the display is gone,
// and paints once more without one. "wrong-color" does the same and paints another color than its
// lines say, for the planted case. "repaint" paints the first image again and again until the
// harness ends the program. Without an argument it shows each color for five seconds, for
// a run by hand.
//
// It also prints the messages that tell it whether it has the focus, as the driver sends them when
// the layer is detached and attached (docs/design/display-driver.md section 4): "window: app
// activated" and "window: app deactivated" for WM_ACTIVATEAPP, "window: activate <state>" for
// WM_ACTIVATE, and "window: focus set" and "window: focus lost". The harness waits for them.

#include <stdbool.h>
#include <stdlib.h>
#include <string.h>
#include <windows.h>

#include "test_output.h"

// How long the program waits for a step of the harness, and how often it looks, in milliseconds.
#define WAIT_MILLISECONDS 60000U
#define STEP_MILLISECONDS 20U

// How many modes the program prints, at most.
#define MODES_MAX 128U

// The window's state: the color that it paints, as the number of its image. The program has one
// window and one thread, so this is a local of main that the window procedure reaches.
struct picture {
    struct pp_test_run *run;
    unsigned number;
    COLORREF color;
    bool resized;
    bool wrong_color;
};

static COLORREF color_of(unsigned number) {
    if (number == 1U) {
        return RGB(200, 30, 60);
    }
    return number == 2U ? RGB(20, 120, 220) : RGB(40, 200, 80);
}

static LRESULT CALLBACK window_procedure(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the window keeps main's pointer as a number.
    struct picture *picture = (struct picture *)GetWindowLongPtrW(window, GWLP_USERDATA);
    switch (message) {
    case WM_CREATE: {
        // NOLINTNEXTLINE(performance-no-int-to-ptr): the message carries the pointer.
        const CREATESTRUCTW *create = (const CREATESTRUCTW *)lparam;
        (void)SetWindowLongPtrW(window, GWLP_USERDATA, (LONG_PTR)create->lpCreateParams);
        return 0;
    }
    case WM_SIZE:
        if (picture != NULL) {
            picture->resized = true;
        }
        return 0;
    case WM_ACTIVATEAPP:
        if (picture != NULL) {
            pp_test_line(picture->run, "%s",
                         wparam != 0U ? "window: app activated" : "window: app deactivated");
        }
        return 0;
    case WM_ACTIVATE:
        if (picture != NULL) {
            pp_test_line(picture->run, "window: activate %u", (unsigned)LOWORD(wparam));
        }
        // The default procedure sets the focus on an activation.
        return DefWindowProcW(window, message, wparam, lparam);
    case WM_SETFOCUS:
        if (picture != NULL) {
            pp_test_line(picture->run, "window: focus set");
        }
        return 0;
    case WM_KILLFOCUS:
        if (picture != NULL) {
            pp_test_line(picture->run, "window: focus lost");
        }
        return 0;
    case WM_ERASEBKGND:
        return 1;
    case WM_PAINT: {
        PAINTSTRUCT paint;
        HDC context = BeginPaint(window, &paint);
        RECT area;
        if (picture != NULL && GetClientRect(window, &area)) {
            HBRUSH brush =
                CreateSolidBrush(picture->wrong_color ? RGB(120, 120, 0) : picture->color);
            (void)FillRect(context, &area, brush);
            (void)DeleteObject(brush);
        }
        (void)EndPaint(window, &paint);
        return 0;
    }
    default:
        return DefWindowProcW(window, message, wparam, lparam);
    }
}

// Handles the messages that wait.
static void pump(void) {
    MSG message;
    while (PeekMessageW(&message, NULL, 0, 0, PM_REMOVE)) {
        (void)TranslateMessage(&message);
        (void)DispatchMessageW(&message);
    }
}

// Handles messages until the condition holds, or the time is over. Waits in steps, because the
// condition may be a file or a flag that no message announces.
static bool wait_until(bool (*condition)(const struct picture *), const struct picture *picture,
                       DWORD milliseconds) {
    for (DWORD waited = 0U; waited < milliseconds; waited += STEP_MILLISECONDS) {
        pump();
        if (condition(picture)) {
            return true;
        }
        (void)MsgWaitForMultipleObjectsEx(0U, NULL, STEP_MILLISECONDS, QS_ALLINPUT,
                                          MWMO_INPUTAVAILABLE);
    }
    pump();
    return condition(picture);
}

static bool is_detached(const struct picture *picture) {
    (void)picture;
    return GetFileAttributesA("C:\\paneport-tests\\detached") != INVALID_FILE_ATTRIBUTES;
}

// The resize came, or the harness gave up on it.
static bool is_resized(const struct picture *picture) {
    if (picture->resized) {
        return true;
    }
    return is_detached(picture);
}

static bool never(const struct picture *picture) {
    (void)picture;
    return false;
}

// Paints the picture's color now, and says so once GDI gave the pixels to the driver.
static void paint(struct pp_test_run *run, HWND window, struct picture *picture, unsigned number) {
    picture->number = number;
    picture->color = color_of(number);
    (void)InvalidateRect(window, NULL, FALSE);
    (void)UpdateWindow(window);
    (void)GdiFlush();
    pp_test_line(run, "window: painted %u with %u %u %u", number,
                 (unsigned)GetRValue(picture->color), (unsigned)GetGValue(picture->color),
                 (unsigned)GetBValue(picture->color));
}

// Paints without a pause until the harness ends the process, for a minute at most.
static void repaint_until_ended(HWND window) {
    const ULONGLONG end = GetTickCount64() + WAIT_MILLISECONDS;
    while (GetTickCount64() < end) {
        (void)InvalidateRect(window, NULL, FALSE);
        (void)UpdateWindow(window);
        (void)GdiFlush();
        pump();
    }
}

static void report_client(struct pp_test_run *run, HWND window) {
    RECT area = {0, 0, 0, 0};
    pp_test_check(run, GetClientRect(window, &area) != 0, "GetClientRect works");
    pp_test_line(run, "window: client %ldx%ld", area.right - area.left, area.bottom - area.top);
}

static int compare_modes(const void *left, const void *right) {
    const DEVMODEW *a = left;
    const DEVMODEW *b = right;
    if (a->dmPelsWidth != b->dmPelsWidth) {
        return a->dmPelsWidth < b->dmPelsWidth ? 1 : -1;
    }
    if (a->dmPelsHeight != b->dmPelsHeight) {
        return a->dmPelsHeight < b->dmPelsHeight ? 1 : -1;
    }
    if (a->dmDisplayFrequency != b->dmDisplayFrequency) {
        return a->dmDisplayFrequency < b->dmDisplayFrequency ? 1 : -1;
    }
    return 0;
}

// Prints the monitor's size, the current mode and the 32-bit modes, the largest first.
static void report_display(struct pp_test_run *run) {
    MONITORINFO monitor = {.cbSize = sizeof monitor};
    const POINT origin = {0, 0};
    pp_test_check(
        run, GetMonitorInfoW(MonitorFromPoint(origin, MONITOR_DEFAULTTOPRIMARY), &monitor) != 0,
        "GetMonitorInfoW works");
    pp_test_line(run, "display: monitor %ldx%ld", monitor.rcMonitor.right - monitor.rcMonitor.left,
                 monitor.rcMonitor.bottom - monitor.rcMonitor.top);
    pp_test_line(run, "display: screen metrics %dx%d", GetSystemMetrics(SM_CXSCREEN),
                 GetSystemMetrics(SM_CYSCREEN));
    DEVMODEW current = {.dmSize = sizeof current};
    pp_test_check(run, EnumDisplaySettingsW(NULL, ENUM_CURRENT_SETTINGS, &current) != 0,
                  "EnumDisplaySettingsW gives the current mode");
    pp_test_line(run, "display: current %lux%lu, %lu Hz, %lu bits", current.dmPelsWidth,
                 current.dmPelsHeight, current.dmDisplayFrequency, current.dmBitsPerPel);
    static DEVMODEW modes[MODES_MAX];
    unsigned count = 0U;
    DEVMODEW mode = {.dmSize = sizeof mode};
    for (DWORD index = 0U; EnumDisplaySettingsW(NULL, index, &mode) != 0; index++) {
        if (mode.dmBitsPerPel == 32U && count < MODES_MAX) {
            modes[count] = mode;
            count++;
        }
        mode.dmSize = sizeof mode;
    }
    qsort(modes, count, sizeof modes[0], compare_modes);
    pp_test_line(run, "display: %u modes", count);
    for (unsigned index = 0U; index < count; index++) {
        pp_test_line(run, "display: mode %lux%lu, %lu Hz", modes[index].dmPelsWidth,
                     modes[index].dmPelsHeight, modes[index].dmDisplayFrequency);
    }
}

int main(int argc, char **argv) {
    struct pp_test_run run = {"window", 0U, false};
    const char *argument = argc > 1 ? argv[1] : "";
    const bool wrong_color = strcmp(argument, "wrong-color") == 0;
    bool follow = strcmp(argument, "follow") == 0;
    if (wrong_color) {
        follow = true;
    }
    const bool repaint = strcmp(argument, "repaint") == 0;
    if (!follow && !repaint) {
        pp_test_check(&run, strlen(argument) == 0U,
                      "the argument is follow, wrong-color or repaint, or there is none");
    }
    report_display(&run);

    struct picture picture = {&run, 1U, color_of(1U), false, wrong_color};
    const WNDCLASSW class = {
        .lpfnWndProc = window_procedure,
        .hInstance = GetModuleHandleW(NULL),
        .lpszClassName = L"PaneportWindow",
    };
    pp_test_check(&run, RegisterClassW(&class) != 0, "RegisterClassW works");
    HWND window =
        CreateWindowExW(0U, class.lpszClassName, L"Paneport window test", WS_POPUP | WS_VISIBLE, 0,
                        0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN), NULL, NULL,
                        class.hInstance, &picture);
    if (!pp_test_check(&run, window != NULL, "CreateWindowExW works")) {
        return pp_test_finish(&run, 0);
    }
    pp_test_check(&run, GetAncestor(window, GA_ROOT) == window, "the window is its own root");
    pump();
    picture.resized = false;
    report_client(&run, window);
    paint(&run, window, &picture, 1U);
    if (repaint) {
        // The harness ends the process from here on, so the result of the checks comes first.
        (void)pp_test_finish(&run, 0);
        repaint_until_ended(window);
        return 1;
    }

    if (follow) {
        (void)wait_until(is_resized, &picture, WAIT_MILLISECONDS);
        pp_test_check(&run, picture.resized, "the window changed its size after the display did");
    } else {
        (void)wait_until(never, &picture, 5000U);
    }
    report_client(&run, window);
    paint(&run, window, &picture, 2U);
    report_display(&run);

    if (follow) {
        pp_test_check(&run, wait_until(is_detached, &picture, WAIT_MILLISECONDS),
                      "the harness detached the display");
        // Without a display the window stays and paints into nothing.
        paint(&run, window, &picture, 3U);
        report_client(&run, window);
    } else {
        (void)wait_until(never, &picture, 5000U);
    }
    pp_test_check(&run, DestroyWindow(window) != 0, "DestroyWindow works");
    return pp_test_finish(&run, 0);
}
