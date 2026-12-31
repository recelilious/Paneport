// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// screen_sizes.exe: a game that switches to one of the usual full-screen sizes (S8.4.9,
// docs/design/display-driver.md sections 3 and 6). The rows are list (the modes that
// EnumDisplaySettingsW gives), windows (640x480 and a window that GDI paints), depths (16 and 8
// bits), swapchain (Direct3D 11 in full screen at 1280x720), ddraw (DirectDraw 7 at 640x480) and
// back (the monitor's own size again).
//
// Each row prints "sizes: <row>: ..." before it runs and "sizes: <row>: pass" or "fail" after it.
// A check that fails prints what came instead, and the program goes on. A row that shows a picture
// prints a line that starts with "input: " once it is there, and keeps it until a click of the
// right button. It prints the left button's presses and releases in client coordinates, so that a
// harness can compare the layer and the places of its touches with what the program meant.
//
// A picture has a border of BORDER pixels around one color and a mark in the middle of the upper
// and the lower border, which shows whether it lies in the middle. DirectDraw's pictures are four
// quadrants of four colors.
//
// The arguments:
//
//   --seconds N   ends after N seconds, from 1 to 3600; the default is 60
//   --demo        for a run by hand: each picture stays for five seconds
//
// Without --demo the program also goes on when the file C:\paneport-tests\input-done exists.

#include <stdarg.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11.h>
#include <ddraw.h>
#include <dxgi.h>

#include "test_output.h"

#define DEFAULT_SECONDS 60U
#define MAX_SECONDS 3600U
#define DEMO_PICTURE_MILLISECONDS 5000U
#define STEP_MILLISECONDS 16U

// Wider than a thirty-second of the highest picture, where the harness looks for it.
#define BORDER 40
#define MARK 64

// More modes than the driver lists for any monitor: each size at two rates and three depths.
#define MODES_MAX 1024U

// The swap chain's size, and the place of its window before it goes full screen.
#define CHAIN_WIDTH 1280
#define CHAIN_HEIGHT 720
#define CHAIN_LEFT 100
#define CHAIN_TOP 40
#define CHAIN_FRAMES 4U

#define PALETTE_ENTRIES 256U
#define QUADRANTS 4U
#define BYTES_PER_PIXEL 4U

struct color {
    uint8_t red;
    uint8_t green;
    uint8_t blue;
};

static const struct color border_color = {240U, 220U, 40U};
static const struct color mark_color = {40U, 200U, 220U};

static const struct color windows_color = {200U, 60U, 40U};
static const struct color depths_color = {40U, 160U, 90U};
static const struct color chain_color = {60U, 90U, 200U};
static const struct color back_color = {170U, 70U, 160U};

// The quadrants from the upper left to the lower right one. Those of 16 bits have channels of 0 and
// 255 alone, which every format keeps.
static const struct color colors_16[QUADRANTS] = {
    {255U, 0U, 0U},
    {0U, 255U, 0U},
    {0U, 0U, 255U},
    {255U, 255U, 255U},
};
static const struct color colors_8[QUADRANTS] = {
    {240U, 160U, 0U},
    {0U, 144U, 96U},
    {96U, 48U, 192U},
    {208U, 208U, 208U},
};

struct size {
    DWORD width;
    DWORD height;
};

// The usual sizes that a game asks for.
static const struct size usual_sizes[] = {
    {640U, 480U}, {800U, 600U}, {1024U, 768U}, {1280U, 720U}, {1280U, 1024U},
};
#define USUAL_SIZES (sizeof usual_sizes / sizeof usual_sizes[0])

// Everything the program holds. The window procedure reaches the struct through the user data of
// its window.
struct app {
    struct pp_test_run *run;
    const char *row;
    bool demo;
    // When the run is over, as GetTickCount64 counts.
    ULONGLONG end;
    // A click of the right button ended in one of the windows.
    bool next;
    bool closed;
    // The WM_DISPLAYCHANGE messages of the program's windows since the last change, and what the
    // last one said.
    unsigned changes;
    struct size changed_size;
    UINT changed_bits;
    // The monitor as it was at the start.
    struct size monitor;
    // The window that GDI paints, and the color inside its border.
    HWND popup;
    struct color inside;
};

struct chain {
    HWND window;
    ID3D11Device *device;
    ID3D11DeviceContext *context;
    IDXGISwapChain *swap;
    uint8_t *pixels;
};

struct surfaces {
    IDirectDrawSurface7 *primary;
    IDirectDrawSurface7 *back;
    IDirectDrawPalette *palette;
    DWORD bits;
    // Whether a frame has failed, so that it is said once.
    bool failed;
};

// Draws the next frame of the picture that is shown. Returns false after a failure.
typedef bool (*frame_function)(struct app *app, void *context);

#define RELEASE(pointer)                                                                           \
    do {                                                                                           \
        if ((pointer) != NULL) {                                                                   \
            (void)IUnknown_Release((IUnknown *)(pointer));                                         \
            (pointer) = NULL;                                                                      \
        }                                                                                          \
    } while (0)

// ---- Checks ---------------------------------------------------------------------------------

// Counts a failure unless passed, and prints the row and the text.
static bool expect(struct app *app, bool passed, const char *format, ...) {
    if (!passed) {
        char text[200];
        va_list arguments;
        va_start(arguments, format);
        (void)vsnprintf(text, sizeof text, format, arguments);
        va_end(arguments);
        app->run->failures++;
        pp_test_line(app->run, "sizes: %s: check failed: %s", app->row, text);
    }
    return passed;
}

static bool expect_number(struct app *app, const char *what, long value, long wanted) {
    return expect(app, value == wanted, "%s is %ld, not %ld", what, value, wanted);
}

static bool expect_size(struct app *app, const char *what, struct size value, struct size wanted) {
    const bool same = (value.width == wanted.width && value.height == wanted.height) != 0;
    return expect(app, same, "%s is %lux%lu, not %lux%lu", what, value.width, value.height,
                  wanted.width, wanted.height);
}

static bool succeeded(struct app *app, const char *call, HRESULT result) {
    return expect(app, SUCCEEDED(result), "%s gave HRESULT 0x%08lX", call, (unsigned long)result);
}

static struct size size_of_rect(const RECT *rect) {
    return (struct size){(DWORD)(rect->right - rect->left), (DWORD)(rect->bottom - rect->top)};
}

// The monitor's size as three calls give it.
static void expect_monitor(struct app *app, struct size wanted) {
    const struct size metrics = {
        (DWORD)GetSystemMetrics(SM_CXSCREEN),
        (DWORD)GetSystemMetrics(SM_CYSCREEN),
    };
    (void)expect_size(app, "GetSystemMetrics", metrics, wanted);
    MONITORINFO info = {.cbSize = sizeof info};
    const POINT origin = {0, 0};
    if (expect(app, GetMonitorInfoW(MonitorFromPoint(origin, MONITOR_DEFAULTTOPRIMARY), &info) != 0,
               "GetMonitorInfoW works")) {
        (void)expect_size(app, "GetMonitorInfoW", size_of_rect(&info.rcMonitor), wanted);
    }
    DEVMODEW mode = {.dmSize = sizeof mode};
    if (expect(app, EnumDisplaySettingsW(NULL, ENUM_CURRENT_SETTINGS, &mode) != 0,
               "EnumDisplaySettingsW gives the current mode")) {
        const struct size current = {mode.dmPelsWidth, mode.dmPelsHeight};
        (void)expect_size(app, "the current mode", current, wanted);
    }
}

// What GetDeviceCaps says of the screen's depth: the bits of a pixel, and a palette with 8 alone.
static void expect_depth(struct app *app, DWORD bits) {
    HDC screen = GetDC(NULL);
    if (!expect(app, screen != NULL, "GetDC gives the screen")) {
        return;
    }
    (void)expect_number(app, "GetDeviceCaps( BITSPIXEL )", GetDeviceCaps(screen, BITSPIXEL),
                        (long)bits);
    const DWORD raster = (DWORD)GetDeviceCaps(screen, RASTERCAPS);
    const DWORD palette = raster & (DWORD)RC_PALETTE;
    (void)expect(app, palette == (bits == 8U ? (DWORD)RC_PALETTE : 0U),
                 "RC_PALETTE is %s with %lu bits", palette != 0U ? "set" : "not set", bits);
    (void)ReleaseDC(NULL, screen);
}

// ---- The windows ----------------------------------------------------------------------------

static void fill(HDC context, RECT area, const struct color *color) {
    HBRUSH brush = CreateSolidBrush(RGB(color->red, color->green, color->blue));
    (void)FillRect(context, &area, brush);
    (void)DeleteObject(brush);
}

static void paint_popup(const struct app *app, HDC context, int width, int height) {
    const int mark = (width - MARK) / 2;
    fill(context, (RECT){0, 0, width, height}, &border_color);
    fill(context, (RECT){BORDER, BORDER, width - BORDER, height - BORDER}, &app->inside);
    fill(context, (RECT){mark, 0, mark + MARK, BORDER}, &mark_color);
    fill(context, (RECT){mark, height - BORDER, mark + MARK, height}, &mark_color);
}

static LRESULT CALLBACK window_procedure(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the window keeps main's pointer as a number.
    struct app *app = (struct app *)GetWindowLongPtrW(window, GWLP_USERDATA);
    if (message == WM_NCCREATE) {
        // NOLINTNEXTLINE(performance-no-int-to-ptr): the message carries the pointer.
        const CREATESTRUCTW *create = (const CREATESTRUCTW *)lparam;
        (void)SetWindowLongPtrW(window, GWLP_USERDATA, (LONG_PTR)create->lpCreateParams);
    }
    if (app == NULL) {
        return DefWindowProcW(window, message, wparam, lparam);
    }
    // The coordinates are signed 16-bit halves.
    const int x = (int)(short)LOWORD((DWORD_PTR)lparam);
    const int y = (int)(short)HIWORD((DWORD_PTR)lparam);
    switch (message) {
    case WM_DISPLAYCHANGE:
        // Every top-level window hears of a change; the popup is there from the first to the last.
        if (window == app->popup) {
            app->changes++;
            app->changed_bits = (UINT)wparam;
            app->changed_size = (struct size){LOWORD((DWORD_PTR)lparam), HIWORD((DWORD_PTR)lparam)};
        }
        return 0;
    case WM_LBUTTONDOWN:
        (void)SetCapture(window);
        pp_test_line(app->run, "input: button left down x=%d y=%d", x, y);
        return 0;
    case WM_LBUTTONUP:
        (void)ReleaseCapture();
        pp_test_line(app->run, "input: button left up x=%d y=%d", x, y);
        return 0;
    case WM_RBUTTONDOWN:
        return 0;
    case WM_RBUTTONUP:
        app->next = true;
        return 0;
    case WM_CLOSE:
        app->closed = true;
        return 0;
    case WM_ERASEBKGND:
        return 1;
    case WM_PAINT: {
        PAINTSTRUCT paint;
        HDC context = BeginPaint(window, &paint);
        // Direct3D and DirectDraw paint the other windows.
        RECT area = {0, 0, 0, 0};
        if (window == app->popup && GetClientRect(window, &area) != 0) {
            paint_popup(app, context, area.right, area.bottom);
        }
        (void)EndPaint(window, &paint);
        return 0;
    }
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

static HWND make_window(struct app *app, DWORD style, int left, int top, int width, int height) {
    RECT outer = {0, 0, width, height};
    (void)AdjustWindowRectEx(&outer, style, FALSE, 0U);
    HWND window = CreateWindowExW(0U, L"PaneportScreenSizes", L"Paneport screen sizes test", style,
                                  left, top, outer.right - outer.left, outer.bottom - outer.top,
                                  NULL, NULL, GetModuleHandleW(NULL), app);
    (void)expect(app, window != NULL, "CreateWindowExW works");
    return window;
}

static bool create_popup(struct app *app) {
    const WNDCLASSW window_class = {
        .lpfnWndProc = window_procedure,
        .hInstance = GetModuleHandleW(NULL),
        .lpszClassName = L"PaneportScreenSizes",
    };
    if (!expect(app, RegisterClassW(&window_class) != 0, "RegisterClassW works")) {
        return false;
    }
    app->popup =
        make_window(app, WS_POPUP, 0, 0, (int)app->monitor.width, (int)app->monitor.height);
    return app->popup != NULL;
}

// Lets the popup cover a monitor of the size, and paints it.
static void cover(struct app *app, struct size size, const struct color *inside) {
    app->inside = *inside;
    (void)expect(app,
                 SetWindowPos(app->popup, HWND_TOP, 0, 0, (int)size.width, (int)size.height,
                              SWP_SHOWWINDOW) != 0,
                 "SetWindowPos works");
    (void)SetForegroundWindow(app->popup);
    (void)InvalidateRect(app->popup, NULL, FALSE);
    (void)UpdateWindow(app->popup);
    (void)GdiFlush();
    pump_messages();
    RECT area = {0, 0, 0, 0};
    (void)GetClientRect(app->popup, &area);
    (void)expect_size(app, "the client area", size_of_rect(&area), size);
}

// ---- The mode -------------------------------------------------------------------------------

static void expect_change(struct app *app, struct size size, DWORD bits) {
    pump_messages();
    if (expect(app, app->changes > 0U, "WM_DISPLAYCHANGE arrived")) {
        (void)expect_size(app, "WM_DISPLAYCHANGE", app->changed_size, size);
        (void)expect_number(app, "the depth of WM_DISPLAYCHANGE", (long)app->changed_bits,
                            (long)bits);
    }
    expect_monitor(app, size);
}

// Changes the mode as a game does that goes full screen.
static void change_mode(struct app *app, DWORD width, DWORD height, DWORD bits) {
    DEVMODEW mode = {.dmSize = sizeof mode};
    mode.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_BITSPERPEL;
    mode.dmPelsWidth = width;
    mode.dmPelsHeight = height;
    mode.dmBitsPerPel = bits;
    app->changes = 0U;
    (void)expect_number(app, "ChangeDisplaySettingsExW",
                        ChangeDisplaySettingsExW(NULL, &mode, NULL, CDS_FULLSCREEN, NULL),
                        DISP_CHANGE_SUCCESSFUL);
    expect_change(app, (struct size){width, height}, bits);
}

static void restore_mode(struct app *app) {
    app->changes = 0U;
    (void)expect_number(app, "ChangeDisplaySettingsExW( NULL )",
                        ChangeDisplaySettingsExW(NULL, NULL, NULL, 0U, NULL),
                        DISP_CHANGE_SUCCESSFUL);
    expect_change(app, app->monitor, 32U);
}

// ---- The wait -------------------------------------------------------------------------------

static bool is_over(const struct app *app) {
    return (GetTickCount64() >= app->end ||
            GetFileAttributesA("C:\\paneport-tests\\input-done") != INVALID_FILE_ATTRIBUTES) != 0;
}

// Says that a picture is shown and keeps it until a click of the right button, the end of the run
// or, for --demo, the picture's time. frame may be NULL for a picture that GDI keeps.
static void show(struct app *app, const char *line, frame_function frame, void *context) {
    bool drawing = (frame == NULL || frame(app, context)) != 0;
    app->next = false;
    pp_test_line(app->run, "input: %s", line);
    const ULONGLONG start = GetTickCount64();
    while (!app->next && !app->closed && !is_over(app)) {
        pump_messages();
        if (app->demo && GetTickCount64() - start >= DEMO_PICTURE_MILLISECONDS) {
            return;
        }
        if (drawing && frame != NULL) {
            drawing = frame(app, context);
        }
        (void)MsgWaitForMultipleObjectsEx(0U, NULL, STEP_MILLISECONDS, QS_ALLINPUT,
                                          MWMO_INPUTAVAILABLE);
    }
}

// ---- list -----------------------------------------------------------------------------------

static bool same_mode(const DEVMODEW *left, const DEVMODEW *right) {
    return (left->dmPelsWidth == right->dmPelsWidth && left->dmPelsHeight == right->dmPelsHeight &&
            left->dmBitsPerPel == right->dmBitsPerPel &&
            left->dmDisplayFrequency == right->dmDisplayFrequency) != 0;
}

static bool has_mode(const DEVMODEW *modes, size_t count, const DEVMODEW *wanted) {
    for (size_t index = 0U; index < count; index++) {
        if (same_mode(&modes[index], wanted)) {
            return true;
        }
    }
    return false;
}

// No mode is larger than the monitor, and none is listed twice.
static void check_modes(struct app *app, const DEVMODEW *modes, size_t count) {
    for (size_t index = 0U; index < count; index++) {
        const DEVMODEW *mode = &modes[index];
        const bool twice = has_mode(modes, index, mode);
        const bool larger = (mode->dmPelsWidth > app->monitor.width ||
                             mode->dmPelsHeight > app->monitor.height) != 0;
        (void)expect(app, (!twice && !larger) != 0,
                     "the mode %lux%lu with %lu bits at %lu Hz is %s", mode->dmPelsWidth,
                     mode->dmPelsHeight, mode->dmBitsPerPel, mode->dmDisplayFrequency,
                     twice ? "listed twice" : "larger than the monitor");
    }
}

// Each usual size that fits into the monitor is there with 8, 16 and 32 bits at 60 Hz.
static void check_usual_sizes(struct app *app, const DEVMODEW *modes, size_t count) {
    static const DWORD depths[] = {8U, 16U, 32U};
    for (size_t size = 0U; size < USUAL_SIZES; size++) {
        const struct size *usual = &usual_sizes[size];
        if (usual->width > app->monitor.width || usual->height > app->monitor.height) {
            continue;
        }
        for (size_t depth = 0U; depth < sizeof depths / sizeof depths[0]; depth++) {
            const DEVMODEW wanted = {
                .dmPelsWidth = usual->width,
                .dmPelsHeight = usual->height,
                .dmBitsPerPel = depths[depth],
                .dmDisplayFrequency = 60U,
            };
            (void)expect(app, has_mode(modes, count, &wanted),
                         "there is no %lux%lu with %lu bits at 60 Hz", usual->width, usual->height,
                         depths[depth]);
        }
    }
}

static void row_list(struct app *app) {
    static DEVMODEW modes[MODES_MAX];
    size_t count = 0U;
    DEVMODEW mode = {.dmSize = sizeof mode};
    while (count < MODES_MAX && EnumDisplaySettingsW(NULL, (DWORD)count, &mode) != 0) {
        modes[count] = mode;
        count++;
        mode.dmSize = sizeof mode;
    }
    (void)expect(app, count < MODES_MAX, "the list of modes ends");
    pp_test_line(app->run, "sizes: list: the monitor is %lux%lu", app->monitor.width,
                 app->monitor.height);
    expect_monitor(app, app->monitor);
    check_modes(app, modes, count);
    check_usual_sizes(app, modes, count);
    DEVMODEW current = {.dmSize = sizeof current};
    if (expect(app, EnumDisplaySettingsW(NULL, ENUM_CURRENT_SETTINGS, &current) != 0,
               "EnumDisplaySettingsW gives the current mode")) {
        (void)expect_number(app, "the current depth", (long)current.dmBitsPerPel, 32);
        (void)expect(app, has_mode(modes, count, &current), "the current mode is in the list");
    }
    DEVMODEW registry = {.dmSize = sizeof registry};
    if (expect(app, EnumDisplaySettingsW(NULL, ENUM_REGISTRY_SETTINGS, &registry) != 0,
               "EnumDisplaySettingsW gives the registry's mode")) {
        const struct size own = {registry.dmPelsWidth, registry.dmPelsHeight};
        (void)expect_size(app, "the registry's mode", own, app->monitor);
    }
}

// ---- windows and depths ---------------------------------------------------------------------

static void row_windows(struct app *app) {
    const struct size size = {640U, 480U};
    change_mode(app, size.width, size.height, 32U);
    expect_depth(app, 32U);
    cover(app, size, &windows_color);
    // The first picture: the line that a harness waits for before its first touch.
    show(app, "ready", NULL, NULL);
}

static void row_depths(struct app *app) {
    const struct size size = {640U, 480U};
    change_mode(app, size.width, size.height, 16U);
    expect_depth(app, 16U);
    change_mode(app, size.width, size.height, 8U);
    expect_depth(app, 8U);
    cover(app, size, &depths_color);
    show(app, "shown depths", NULL, NULL);
}

// ---- swapchain ------------------------------------------------------------------------------

static const struct color *chain_pixel(int x, int y) {
    const bool beside =
        (x < BORDER || y < BORDER || x >= CHAIN_WIDTH - BORDER || y >= CHAIN_HEIGHT - BORDER) != 0;
    if (!beside) {
        return &chain_color;
    }
    const int mark = (CHAIN_WIDTH - MARK) / 2;
    const bool marked =
        ((y < BORDER || y >= CHAIN_HEIGHT - BORDER) && x >= mark && x < mark + MARK) != 0;
    return marked ? &mark_color : &border_color;
}

static bool make_chain_pixels(struct app *app, struct chain *chain) {
    chain->pixels = malloc((size_t)CHAIN_WIDTH * CHAIN_HEIGHT * BYTES_PER_PIXEL);
    if (!expect(app, chain->pixels != NULL, "there is memory for the picture")) {
        return false;
    }
    uint8_t *pixel = chain->pixels;
    if (pixel == NULL) {
        return false;
    }
    for (int y = 0; y < CHAIN_HEIGHT; y++) {
        for (int x = 0; x < CHAIN_WIDTH; x++) {
            const struct color *color = chain_pixel(x, y);
            pixel[0] = color->blue;
            pixel[1] = color->green;
            pixel[2] = color->red;
            pixel[3] = 255U;
            pixel += BYTES_PER_PIXEL;
        }
    }
    return true;
}

static bool create_chain(struct app *app, struct chain *chain) {
    chain->window = make_window(app, WS_OVERLAPPEDWINDOW | WS_VISIBLE, CHAIN_LEFT, CHAIN_TOP,
                                CHAIN_WIDTH, CHAIN_HEIGHT);
    if (chain->window == NULL || !make_chain_pixels(app, chain)) {
        return false;
    }
    (void)SetForegroundWindow(chain->window);
    pump_messages();
    const D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_0};
    D3D_FEATURE_LEVEL achieved = D3D_FEATURE_LEVEL_11_0;
    const DXGI_SWAP_CHAIN_DESC description = {
        .BufferDesc =
            {
                .Width = CHAIN_WIDTH,
                .Height = CHAIN_HEIGHT,
                .Format = DXGI_FORMAT_B8G8R8A8_UNORM,
            },
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
        .BufferCount = 2U,
        .OutputWindow = chain->window,
        .Windowed = TRUE,
        .SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD,
        // Without this flag the display keeps its mode in full screen.
        .Flags = DXGI_SWAP_CHAIN_FLAG_ALLOW_MODE_SWITCH,
    };
    return succeeded(app, "D3D11CreateDeviceAndSwapChain",
                     D3D11CreateDeviceAndSwapChain(
                         NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0U, levels, 1U, D3D11_SDK_VERSION,
                         &description, &chain->swap, &chain->device, &achieved, &chain->context));
}

static bool present_chain(struct app *app, void *context) {
    struct chain *chain = context;
    ID3D11Texture2D *back_buffer = NULL;
    if (!succeeded(app, "IDXGISwapChain::GetBuffer",
                   IDXGISwapChain_GetBuffer(chain->swap, 0U, &IID_ID3D11Texture2D,
                                            (void **)&back_buffer))) {
        return false;
    }
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(back_buffer, &description);
    const struct size buffer = {description.Width, description.Height};
    const struct size wanted = {CHAIN_WIDTH, CHAIN_HEIGHT};
    const bool fits = expect_size(app, "the back buffer", buffer, wanted);
    if (fits) {
        ID3D11DeviceContext_UpdateSubresource(chain->context, (ID3D11Resource *)back_buffer, 0U,
                                              NULL, chain->pixels, CHAIN_WIDTH * BYTES_PER_PIXEL,
                                              0U);
    }
    RELEASE(back_buffer);
    return (fits && succeeded(app, "IDXGISwapChain::Present",
                              IDXGISwapChain_Present(chain->swap, 1U, 0U))) != 0;
}

// Goes full screen as a game does: the window's size first, then the state, then the buffers.
static bool enter_full_screen(struct app *app, struct chain *chain) {
    const DXGI_MODE_DESC mode = {
        .Width = CHAIN_WIDTH,
        .Height = CHAIN_HEIGHT,
        .Format = DXGI_FORMAT_B8G8R8A8_UNORM,
    };
    (void)succeeded(app, "IDXGISwapChain::ResizeTarget",
                    IDXGISwapChain_ResizeTarget(chain->swap, &mode));
    pump_messages();
    (void)succeeded(app, "IDXGISwapChain::SetFullscreenState",
                    IDXGISwapChain_SetFullscreenState(chain->swap, TRUE, NULL));
    pump_messages();
    BOOL full = FALSE;
    (void)succeeded(app, "IDXGISwapChain::GetFullscreenState",
                    IDXGISwapChain_GetFullscreenState(chain->swap, &full, NULL));
    (void)expect(app, full != FALSE, "the full-screen state is on");
    const struct size size = {CHAIN_WIDTH, CHAIN_HEIGHT};
    expect_monitor(app, size);
    RECT area = {0, 0, 0, 0};
    (void)GetClientRect(chain->window, &area);
    (void)expect_size(app, "the client area", size_of_rect(&area), size);
    return succeeded(app, "IDXGISwapChain::ResizeBuffers",
                     IDXGISwapChain_ResizeBuffers(chain->swap, 0U, 0U, 0U, DXGI_FORMAT_UNKNOWN,
                                                  DXGI_SWAP_CHAIN_FLAG_ALLOW_MODE_SWITCH));
}

static void release_chain(struct chain *chain) {
    if (chain->swap != NULL) {
        // A chain must not be released in full screen.
        (void)IDXGISwapChain_SetFullscreenState(chain->swap, FALSE, NULL);
    }
    if (chain->context != NULL) {
        ID3D11DeviceContext_ClearState(chain->context);
        ID3D11DeviceContext_Flush(chain->context);
    }
    RELEASE(chain->context);
    RELEASE(chain->swap);
    RELEASE(chain->device);
    free(chain->pixels);
    chain->pixels = NULL;
    if (chain->window != NULL) {
        (void)DestroyWindow(chain->window);
        chain->window = NULL;
    }
}

static void row_swapchain(struct app *app) {
    restore_mode(app);
    // A window above the swap chain's would show over its picture.
    (void)ShowWindow(app->popup, SW_HIDE);
    struct chain chain = {0};
    if (create_chain(app, &chain)) {
        unsigned frame = 0U;
        while (frame < CHAIN_FRAMES && present_chain(app, &chain)) {
            frame++;
        }
        (void)enter_full_screen(app, &chain);
    }
    show(app, "shown swapchain", chain.swap != NULL ? present_chain : NULL, &chain);
    release_chain(&chain);
    pump_messages();
    expect_monitor(app, app->monitor);
}

// ---- ddraw ----------------------------------------------------------------------------------

// The quadrants of a locked surface: the colors of 16 bits, or the palette's entries 1 to 4.
static void write_quadrants(const DDSURFACEDESC2 *locked, DWORD bits) {
    for (DWORD y = 0U; y < locked->dwHeight; y++) {
        uint8_t *line = (uint8_t *)locked->lpSurface + ((size_t)y * (size_t)locked->lPitch);
        for (DWORD x = 0U; x < locked->dwWidth; x++) {
            const size_t quadrant =
                (x >= locked->dwWidth / 2U ? 1U : 0U) + (y >= locked->dwHeight / 2U ? 2U : 0U);
            if (bits == 8U) {
                line[x] = (uint8_t)(quadrant + 1U);
            } else {
                const struct color *color = &colors_16[quadrant];
                const unsigned red = color->red;
                const unsigned green = color->green;
                const unsigned blue = color->blue;
                ((uint16_t *)line)[x] =
                    (uint16_t)(((red >> 3U) << 11U) | ((green >> 2U) << 5U) | (blue >> 3U));
            }
        }
    }
}

// Writes the picture into the back buffer and flips. A DirectDraw 7 surface waits in Lock by
// default.
static bool flip_quadrants(struct app *app, void *context) {
    struct surfaces *surfaces = context;
    if (surfaces->failed) {
        return false;
    }
    DDSURFACEDESC2 locked = {.dwSize = sizeof locked};
    surfaces->failed = true;
    if (!succeeded(app, "IDirectDrawSurface7::Lock",
                   IDirectDrawSurface7_Lock(surfaces->back, NULL, &locked, 0U, NULL))) {
        return false;
    }
    const struct size surface = {locked.dwWidth, locked.dwHeight};
    const struct size wanted = {640U, 480U};
    const DDPIXELFORMAT *format = &locked.ddpfPixelFormat;
    const bool fits =
        (expect_size(app, "the surface", surface, wanted) &&
         expect_number(app, "the bits of the surface", (long)format->dwRGBBitCount,
                       (long)surfaces->bits) &&
         (surfaces->bits == 8U ||
          expect_number(app, "the green mask", (long)format->dwGBitMask, 0x7E0))) != 0;
    if (fits) {
        write_quadrants(&locked, surfaces->bits);
    }
    const bool unlocked = succeeded(app, "IDirectDrawSurface7::Unlock",
                                    IDirectDrawSurface7_Unlock(surfaces->back, NULL));
    if (!fits || !unlocked ||
        !succeeded(app, "IDirectDrawSurface7::Flip",
                   IDirectDrawSurface7_Flip(surfaces->primary, NULL, DDFLIP_WAIT))) {
        return false;
    }
    surfaces->failed = false;
    return true;
}

static bool set_palette(struct app *app, IDirectDraw7 *ddraw, struct surfaces *surfaces) {
    PALETTEENTRY entries[PALETTE_ENTRIES];
    memset(entries, 0, sizeof entries);
    for (size_t index = 0U; index < QUADRANTS; index++) {
        entries[index + 1U].peRed = colors_8[index].red;
        entries[index + 1U].peGreen = colors_8[index].green;
        entries[index + 1U].peBlue = colors_8[index].blue;
    }
    return (succeeded(app, "IDirectDraw7::CreatePalette",
                      IDirectDraw7_CreatePalette(ddraw, DDPCAPS_8BIT | DDPCAPS_ALLOW256, entries,
                                                 &surfaces->palette, NULL)) &&
            succeeded(app, "IDirectDrawSurface7::SetPalette",
                      IDirectDrawSurface7_SetPalette(surfaces->primary, surfaces->palette))) != 0;
}

// The primary surface with its one back buffer, and with 8 bits its palette.
static bool make_surfaces(struct app *app, IDirectDraw7 *ddraw, struct surfaces *surfaces) {
    DDSURFACEDESC2 description = {.dwSize = sizeof description};
    description.dwFlags = (DWORD)DDSD_CAPS | (DWORD)DDSD_BACKBUFFERCOUNT;
    description.ddsCaps.dwCaps = DDSCAPS_PRIMARYSURFACE | DDSCAPS_FLIP | DDSCAPS_COMPLEX;
    description.dwBackBufferCount = 1U;
    DDSCAPS2 caps = {.dwCaps = DDSCAPS_BACKBUFFER};
    return (succeeded(app, "IDirectDraw7::CreateSurface",
                      IDirectDraw7_CreateSurface(ddraw, &description, &surfaces->primary, NULL)) &&
            succeeded(app, "IDirectDrawSurface7::GetAttachedSurface",
                      IDirectDrawSurface7_GetAttachedSurface(surfaces->primary, &caps,
                                                             &surfaces->back)) &&
            (surfaces->bits != 8U || set_palette(app, ddraw, surfaces))) != 0;
}

static void show_depth(struct app *app, IDirectDraw7 *ddraw, DWORD bits) {
    (void)succeeded(app, "IDirectDraw7::SetDisplayMode",
                    IDirectDraw7_SetDisplayMode(ddraw, 640U, 480U, bits, 0U, 0U));
    pump_messages();
    const struct size size = {640U, 480U};
    expect_monitor(app, size);
    expect_depth(app, bits);
    DDSURFACEDESC2 mode = {.dwSize = sizeof mode};
    if (succeeded(app, "IDirectDraw7::GetDisplayMode", IDirectDraw7_GetDisplayMode(ddraw, &mode))) {
        const struct size given = {mode.dwWidth, mode.dwHeight};
        (void)expect_size(app, "DirectDraw's mode", given, size);
        (void)expect_number(app, "DirectDraw's depth", (long)mode.ddpfPixelFormat.dwRGBBitCount,
                            (long)bits);
    }
    struct surfaces surfaces = {.bits = bits};
    const bool made = make_surfaces(app, ddraw, &surfaces);
    char line[32];
    (void)snprintf(line, sizeof line, "shown ddraw %lu", bits);
    show(app, line, made ? flip_quadrants : NULL, &surfaces);
    RELEASE(surfaces.back);
    RELEASE(surfaces.primary);
    RELEASE(surfaces.palette);
}

static void row_ddraw(struct app *app) {
    (void)ShowWindow(app->popup, SW_HIDE);
    HWND window = make_window(app, WS_POPUP | WS_VISIBLE, 0, 0, (int)app->monitor.width,
                              (int)app->monitor.height);
    IDirectDraw7 *ddraw = NULL;
    if (window != NULL &&
        succeeded(app, "DirectDrawCreateEx",
                  DirectDrawCreateEx(NULL, (void **)&ddraw, &IID_IDirectDraw7, NULL)) &&
        succeeded(
            app, "IDirectDraw7::SetCooperativeLevel",
            IDirectDraw7_SetCooperativeLevel(ddraw, window, DDSCL_EXCLUSIVE | DDSCL_FULLSCREEN))) {
        show_depth(app, ddraw, 16U);
        show_depth(app, ddraw, 8U);
        (void)succeeded(app, "IDirectDraw7::RestoreDisplayMode",
                        IDirectDraw7_RestoreDisplayMode(ddraw));
        (void)succeeded(app, "IDirectDraw7::SetCooperativeLevel",
                        IDirectDraw7_SetCooperativeLevel(ddraw, window, DDSCL_NORMAL));
    } else {
        // The pictures are missed, and whoever waits for them must go on.
        show(app, "shown ddraw 16", NULL, NULL);
        show(app, "shown ddraw 8", NULL, NULL);
    }
    RELEASE(ddraw);
    if (window != NULL) {
        (void)DestroyWindow(window);
    }
    pump_messages();
    expect_monitor(app, app->monitor);
}

// ---- back -----------------------------------------------------------------------------------

static void row_back(struct app *app) {
    change_mode(app, 800U, 600U, 16U);
    restore_mode(app);
    expect_depth(app, 32U);
    cover(app, app->monitor, &back_color);
    show(app, "shown back", NULL, NULL);
}

// ---- The run --------------------------------------------------------------------------------

struct row {
    const char *name;
    const char *does;
    void (*run)(struct app *app);
};

static const struct row rows[] = {
    {"list", "checking", row_list},      {"windows", "switching", row_windows},
    {"depths", "switching", row_depths}, {"swapchain", "switching", row_swapchain},
    {"ddraw", "switching", row_ddraw},   {"back", "switching", row_back},
};

#define ROWS (sizeof rows / sizeof rows[0])

static void run_rows(struct app *app) {
    for (size_t index = 0U; index < ROWS && !app->closed; index++) {
        const unsigned failures = app->run->failures;
        app->row = rows[index].name;
        pp_test_line(app->run, "sizes: %s: %s", app->row, rows[index].does);
        rows[index].run(app);
        pp_test_line(app->run, "sizes: %s: %s", app->row,
                     pp_test_verdict(app->run->failures == failures));
    }
}

static bool parse_arguments(int argc, char *const *argv, bool *demo, unsigned *seconds) {
    for (int index = 1; index < argc; index++) {
        if (strcmp(argv[index], "--demo") == 0) {
            *demo = true;
            continue;
        }
        if (strcmp(argv[index], "--seconds") != 0 || index + 1 >= argc) {
            return false;
        }
        index++;
        char *end = NULL;
        const unsigned long value = strtoul(argv[index], &end, 10);
        if (end == argv[index] || *end != '\0' || value == 0U || value > MAX_SECONDS) {
            return false;
        }
        *seconds = (unsigned)value;
    }
    return true;
}

int main(int argc, char **argv) {
    bool demo = false;
    unsigned seconds = DEFAULT_SECONDS;
    if (!parse_arguments(argc, argv, &demo, &seconds)) {
        (void)fprintf(stderr, "screen_sizes: the arguments are --seconds <1 to 3600> and --demo\n");
        return 2;
    }
    if (demo) {
        // Every picture has its time.
        seconds = MAX_SECONDS;
    }
    struct pp_test_run run = {"screen_sizes", 0U, false};
    pp_test_line(&run, "sizes: an %s build", PP_TEST_ARCHITECTURE);
    // As games do, so that the windows, the monitor and the modes are in one unit.
    (void)SetProcessDPIAware();

    struct app app = {
        .run = &run,
        .row = "start",
        .demo = demo,
        .end = GetTickCount64() + ((ULONGLONG)seconds * 1000U),
        .monitor = {(DWORD)GetSystemMetrics(SM_CXSCREEN), (DWORD)GetSystemMetrics(SM_CYSCREEN)},
    };
    if (create_popup(&app)) {
        run_rows(&app);
        // A row that failed on its way may have left another mode.
        (void)ChangeDisplaySettingsExW(NULL, NULL, NULL, 0U, NULL);
        (void)DestroyWindow(app.popup);
    }
    return pp_test_finish(&run, 0);
}
