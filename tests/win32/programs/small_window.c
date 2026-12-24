// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// small_window.exe: a game whose window is smaller than the monitor (L8,
// docs/design/display-driver.md section 6). The window has a caption and a client area of 640x360,
// as a game's has that starts in a window, and a Direct3D 11 swap chain fills the client area with
// one color inside a border of BORDER pixels of another. The program goes through the stages
//
//   window      640x360 with a caption
//   box         the same, with a plain GDI window without a caption above it, as a message box is
//   closed      the same without the box
//   tall        256x384 with a caption
//   full        borderless over the whole monitor
//   window      640x360 with a caption again
//
// and prints the left button's presses and releases in client coordinates, so that a harness can
// compare the picture in the layer and the places of its touches with what the program meant. The
// window that gets a press keeps the mouse until the release, as a window that is dragged does.
// Every such line starts with "input: ".
//
// The arguments:
//
//   --seconds N   ends after N seconds, from 1 to 3600; the default is 60
//   --demo        for a run by hand: each stage lasts ten seconds, and the frame has a mark where
//                 the pointer is
//
// Without --demo a click of the right button starts the next stage, and the program ends when the
// file C:\paneport-tests\input-done exists.

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11.h>
#include <dxgi.h>

#include "test_output.h"

#define DEFAULT_SECONDS 60U
#define MAX_SECONDS 3600U
#define DEMO_STAGE_MILLISECONDS 10000U

// The outer window's place on the monitor, away from its corner, so that a picture that starts at
// the corner of the monitor or of the outer window is seen.
#define WINDOW_LEFT 100
#define WINDOW_TOP 40

#define BORDER 8U
#define MARK 6
#define BYTES_PER_PIXEL 4U

struct color {
    uint8_t red;
    uint8_t green;
    uint8_t blue;
};

static const struct color border_color = {240U, 220U, 40U};
static const struct color box_color = {40U, 200U, 220U};
static const struct color mark_color = {255U, 255U, 255U};

// A window above the program's own, from the corner of that one's client area.
struct box {
    int left;
    int top;
    int width;
    int height;
};

// One inside the window, whose middle is not that of the window's height, and one that stands out
// of it to the right and below, as a message box in the middle of the monitor can.
static const struct box near_box = {200, 60, 240, 200};
static const struct box far_box = {600, 300, 240, 120};

struct stage {
    // The size of the client area; 0 for the whole monitor.
    int width;
    int height;
    const struct box *box;
    struct color inside;
};

static const struct stage stages[] = {
    {640, 360, NULL, {200U, 60U, 40U}}, {640, 360, &near_box, {200U, 60U, 40U}},
    {640, 360, NULL, {200U, 60U, 40U}}, {640, 360, &far_box, {200U, 60U, 40U}},
    {640, 360, NULL, {200U, 60U, 40U}}, {256, 384, NULL, {40U, 160U, 90U}},
    {0, 0, NULL, {60U, 90U, 200U}},     {640, 360, NULL, {200U, 60U, 40U}},
};
#define STAGES (sizeof stages / sizeof stages[0])

struct options {
    unsigned seconds;
    bool demo;
};

// Everything the program holds. The window procedures reach the struct through the user data of
// their window.
struct app {
    struct pp_test_run *run;
    HWND window;
    HWND box;
    size_t stage;
    // A click of the right button ended in one of the windows.
    bool next;
    bool closed;
    // The pointer's last place in the client area.
    int pointer_x;
    int pointer_y;
    UINT width;
    UINT height;
    ID3D11Device *device;
    ID3D11DeviceContext *context;
    IDXGISwapChain *swap_chain;
    uint8_t *pixels;
};

#define RELEASE(pointer)                                                                           \
    do {                                                                                           \
        if ((pointer) != NULL) {                                                                   \
            (void)IUnknown_Release((IUnknown *)(pointer));                                         \
            (pointer) = NULL;                                                                      \
        }                                                                                          \
    } while (0)

// True when the call succeeded; otherwise names it with its HRESULT and counts the failure.
static bool succeeded(struct app *app, const char *call, HRESULT result) {
    if (FAILED(result)) {
        pp_test_line(app->run, "small_window: %s failed, HRESULT 0x%08lX", call,
                     (unsigned long)result);
        app->run->failures++;
        return false;
    }
    return true;
}

// ---- The windows ----------------------------------------------------------------------------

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
    const char *name = window == app->box ? "input: box button left" : "input: button left";
    switch (message) {
    case WM_MOUSEMOVE:
        if (window == app->window) {
            app->pointer_x = x;
            app->pointer_y = y;
        }
        return 0;
    case WM_LBUTTONDOWN:
        (void)SetCapture(window);
        pp_test_line(app->run, "%s down x=%d y=%d", name, x, y);
        return 0;
    case WM_LBUTTONUP:
        (void)ReleaseCapture();
        pp_test_line(app->run, "%s up x=%d y=%d", name, x, y);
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
        // The swap chain paints the other window.
        if (window == app->box) {
            RECT area = {0, 0, 0, 0};
            (void)GetClientRect(window, &area);
            HBRUSH brush = CreateSolidBrush(RGB(box_color.red, box_color.green, box_color.blue));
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

static void pump_messages(void) {
    MSG message;
    while (PeekMessageW(&message, NULL, 0U, 0U, PM_REMOVE) != 0) {
        (void)TranslateMessage(&message);
        (void)DispatchMessageW(&message);
    }
}

// Whether the window's client area has the size of the stage.
static bool has_size(const struct app *app, int width, int height) {
    RECT area = {0, 0, 0, 0};
    if (GetClientRect(app->window, &area) == 0) {
        return false;
    }
    return (area.right == width && area.bottom == height) != 0;
}

// Gives the window the style, the place and the client size of the stage.
static bool place_window(struct app *app, const struct stage *stage) {
    const bool full = stage->width == 0;
    const int width = full ? GetSystemMetrics(SM_CXSCREEN) : stage->width;
    const int height = full ? GetSystemMetrics(SM_CYSCREEN) : stage->height;
    const DWORD style = full ? WS_POPUP : WS_OVERLAPPEDWINDOW;
    RECT outer = {0, 0, width, height};
    if (AdjustWindowRectEx(&outer, style, FALSE, 0U) == 0) {
        return pp_test_check(app->run, false, "AdjustWindowRectEx works");
    }
    (void)SetWindowLongPtrW(app->window, GWL_STYLE, (LONG_PTR)(style | WS_VISIBLE));
    const bool placed =
        SetWindowPos(app->window, NULL, full ? 0 : WINDOW_LEFT, full ? 0 : WINDOW_TOP,
                     outer.right - outer.left, outer.bottom - outer.top,
                     SWP_NOZORDER | SWP_FRAMECHANGED | SWP_SHOWWINDOW) != 0;
    pump_messages();
    if (!pp_test_check(app->run, placed, "SetWindowPos works") ||
        !pp_test_check(app->run, has_size(app, width, height),
                       "the window has the size of the stage")) {
        return false;
    }
    app->width = (UINT)width;
    app->height = (UINT)height;
    return true;
}

static bool create_windows(struct app *app) {
    const WNDCLASSW window_class = {
        .lpfnWndProc = window_procedure,
        .hInstance = GetModuleHandleW(NULL),
        .lpszClassName = L"PaneportSmallWindow",
    };
    if (!pp_test_check(app->run, RegisterClassW(&window_class) != 0, "RegisterClassW works")) {
        return false;
    }
    app->window = CreateWindowExW(0U, window_class.lpszClassName, L"Paneport small window test",
                                  WS_OVERLAPPEDWINDOW, WINDOW_LEFT, WINDOW_TOP, 640, 360, NULL,
                                  NULL, window_class.hInstance, app);
    if (!pp_test_check(app->run, app->window != NULL, "CreateWindowExW works")) {
        return false;
    }
    return place_window(app, &stages[0]);
}

// Shows the box above the window, or takes it away for NULL.
static bool show_box(struct app *app, const struct box *box) {
    if (box == NULL) {
        (void)DestroyWindow(app->box);
        app->box = NULL;
        pump_messages();
        return true;
    }
    POINT corner = {box->left, box->top};
    (void)ClientToScreen(app->window, &corner);
    app->box =
        CreateWindowExW(0U, L"PaneportSmallWindow", L"Paneport box", WS_POPUP, corner.x, corner.y,
                        box->width, box->height, app->window, NULL, GetModuleHandleW(NULL), app);
    if (!pp_test_check(app->run, app->box != NULL, "CreateWindowExW makes the box")) {
        return false;
    }
    // Shown once app->box is set, so that its procedure knows which window it is.
    (void)ShowWindow(app->box, SW_SHOW);
    (void)UpdateWindow(app->box);
    pump_messages();
    return true;
}

// ---- The picture ----------------------------------------------------------------------------

static bool create_device(struct app *app) {
    const D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_0};
    D3D_FEATURE_LEVEL achieved = D3D_FEATURE_LEVEL_11_0;
    const DXGI_SWAP_CHAIN_DESC description = {
        .BufferDesc =
            {
                .Width = app->width,
                .Height = app->height,
                .Format = DXGI_FORMAT_B8G8R8A8_UNORM,
            },
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
        .BufferCount = 2U,
        .OutputWindow = app->window,
        .Windowed = TRUE,
        .SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD,
    };
    return succeeded(app, "D3D11CreateDeviceAndSwapChain",
                     D3D11CreateDeviceAndSwapChain(
                         NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0U, levels, 1U, D3D11_SDK_VERSION,
                         &description, &app->swap_chain, &app->device, &achieved, &app->context));
}

static void set_pixel(uint8_t *pixel, const struct color *color) {
    pixel[0] = color->blue;
    pixel[1] = color->green;
    pixel[2] = color->red;
    pixel[3] = 255U;
}

// Makes the pixels of the stage's picture: its color, inside the border.
static bool make_picture(struct app *app) {
    free(app->pixels);
    app->pixels = malloc((size_t)app->width * app->height * BYTES_PER_PIXEL);
    if (app->pixels == NULL) {
        return pp_test_check(app->run, false, "there is memory for the picture");
    }
    for (UINT y = 0U; y < app->height; y++) {
        for (UINT x = 0U; x < app->width; x++) {
            const bool beside = (x < BORDER || y < BORDER || x >= app->width - BORDER ||
                                 y >= app->height - BORDER) != 0;
            set_pixel(app->pixels + ((((size_t)y * app->width) + x) * BYTES_PER_PIXEL),
                      beside ? &border_color : &stages[app->stage].inside);
        }
    }
    return true;
}

// The first pixel of a mark around a place, so that the mark lies inside the size.
static UINT mark_start(int place, UINT size) {
    const int last = (int)size - MARK;
    const int start = place - (MARK / 2);
    if (start < 0) {
        return 0U;
    }
    return (UINT)(start > last ? last : start);
}

// For --demo: a square at the pointer, over the frame.
static void draw_mark(struct app *app, ID3D11Resource *back_buffer) {
    uint8_t square[MARK * MARK * BYTES_PER_PIXEL];
    for (size_t index = 0U; index < (size_t)MARK * MARK; index++) {
        set_pixel(square + (index * BYTES_PER_PIXEL), &mark_color);
    }
    const UINT left = mark_start(app->pointer_x, app->width);
    const UINT top = mark_start(app->pointer_y, app->height);
    const D3D11_BOX place = {
        .left = left,
        .top = top,
        .front = 0U,
        .right = left + MARK,
        .bottom = top + MARK,
        .back = 1U,
    };
    ID3D11DeviceContext_UpdateSubresource(app->context, back_buffer, 0U, &place, square,
                                          MARK * BYTES_PER_PIXEL, 0U);
}

static bool present_frame(struct app *app, bool mark) {
    ID3D11Texture2D *back_buffer = NULL;
    if (!succeeded(app, "IDXGISwapChain::GetBuffer",
                   IDXGISwapChain_GetBuffer(app->swap_chain, 0U, &IID_ID3D11Texture2D,
                                            (void **)&back_buffer))) {
        return false;
    }
    ID3D11DeviceContext_UpdateSubresource(app->context, (ID3D11Resource *)back_buffer, 0U, NULL,
                                          app->pixels, app->width * BYTES_PER_PIXEL, 0U);
    if (mark) {
        draw_mark(app, (ID3D11Resource *)back_buffer);
    }
    RELEASE(back_buffer);
    return succeeded(app, "IDXGISwapChain::Present",
                     IDXGISwapChain_Present(app->swap_chain, 1U, 0U));
}

// ---- The stages -----------------------------------------------------------------------------

// Goes to the next stage and says so. The box alone changes nothing of the window.
static bool start_next_stage(struct app *app) {
    if (app->stage + 1U >= STAGES) {
        return pp_test_check(app->run, false, "there is another stage");
    }
    const struct stage *before = &stages[app->stage];
    app->stage++;
    const struct stage *stage = &stages[app->stage];
    if (stage->box != before->box) {
        if (!show_box(app, stage->box)) {
            return false;
        }
        const char *what = stage->box == NULL ? "box closed" : "box shown";
        pp_test_line(app->run, "input: %s", stage->box == &far_box ? "far box shown" : what);
        return true;
    }
    if (!place_window(app, stage) || !make_picture(app) ||
        !succeeded(app, "IDXGISwapChain::ResizeBuffers",
                   IDXGISwapChain_ResizeBuffers(app->swap_chain, 0U, app->width, app->height,
                                                DXGI_FORMAT_UNKNOWN, 0U))) {
        return false;
    }
    pp_test_line(app->run, "input: window %ux%u", app->width, app->height);
    return true;
}

static bool harness_is_done(void) {
    return GetFileAttributesA("C:\\paneport-tests\\input-done") != INVALID_FILE_ATTRIBUTES;
}

static void run_stages(struct app *app, const struct options *options) {
    const ULONGLONG start = GetTickCount64();
    ULONGLONG stage_start = start;
    bool ready = false;
    while (!app->closed) {
        pump_messages();
        const ULONGLONG now = GetTickCount64();
        if (options->demo && now - stage_start >= DEMO_STAGE_MILLISECONDS) {
            if (app->stage + 1U == STAGES) {
                return;
            }
            app->next = true;
        }
        if (app->next) {
            app->next = false;
            stage_start = now;
            if (!start_next_stage(app)) {
                return;
            }
        }
        if (!present_frame(app, options->demo)) {
            return;
        }
        if (!ready) {
            ready = true;
            pp_test_line(app->run, "input: ready");
        }
        if (now - start >= (ULONGLONG)options->seconds * 1000U || harness_is_done()) {
            return;
        }
    }
}

static void release_all(struct app *app) {
    if (app->context != NULL) {
        ID3D11DeviceContext_ClearState(app->context);
        ID3D11DeviceContext_Flush(app->context);
    }
    RELEASE(app->context);
    RELEASE(app->swap_chain);
    RELEASE(app->device);
    free(app->pixels);
    app->pixels = NULL;
    if (app->box != NULL) {
        (void)DestroyWindow(app->box);
        app->box = NULL;
    }
    if (app->window != NULL) {
        (void)DestroyWindow(app->window);
        app->window = NULL;
    }
}

static bool parse_options(int argc, char *const *argv, struct options *options) {
    for (int index = 1; index < argc; index++) {
        if (strcmp(argv[index], "--demo") == 0) {
            options->demo = true;
            continue;
        }
        if (strcmp(argv[index], "--seconds") != 0 || index + 1 >= argc) {
            return false;
        }
        index++;
        char *end = NULL;
        const unsigned long seconds = strtoul(argv[index], &end, 10);
        if (end == argv[index] || *end != '\0' || seconds == 0U || seconds > MAX_SECONDS) {
            return false;
        }
        options->seconds = (unsigned)seconds;
    }
    return true;
}

int main(int argc, char **argv) {
    struct options options = {DEFAULT_SECONDS, false};
    if (!parse_options(argc, argv, &options)) {
        (void)fprintf(stderr, "small_window: the arguments are --seconds <1 to 3600> and --demo\n");
        return 2;
    }
    if (options.demo) {
        // Every stage has its time.
        options.seconds = MAX_SECONDS;
    }
    struct pp_test_run run = {"small_window", 0U, false};
    struct app app = {.run = &run};
    if (create_windows(&app) && make_picture(&app) && create_device(&app)) {
        run_stages(&app, &options);
    }
    release_all(&app);
    return pp_test_finish(&run, 0);
}
