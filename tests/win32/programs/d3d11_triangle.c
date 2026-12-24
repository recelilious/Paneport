// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3d11_triangle.exe: the Direct3D 11 test program of the runtime (S5.2.4). It shows one
// borderless window over the primary monitor, creates a hardware device of feature level 11_0 and
// a flip-model swap chain on it, and draws frame after frame: it clears to one color and draws
// one rotating triangle of another color through a vertex buffer, an input layout, a constant
// buffer and a vertex and a pixel shader that it compiles at run time with D3DCompile. The
// arguments:
//
//   --frames N     draws N frames; the angle of a frame comes from its index, so a run is the same
//                  on every machine
//   --seconds N    draws for N seconds; the angle comes from the time. The default is 10 seconds.
//                  Exactly one of the two options is in force.
//   --until-ended  draws until the harness ends the process, for a minute at most, in place of
//                  --frames and --seconds. The result line comes before the frames, once every
//                  object is made. It goes with --clear-only and --no-vsync only.
//   --clear-only   draws no triangle and creates no shader
//   --self-check   reads the back buffer of the last frame, before its Present, through a staging
//                  texture, and compares the center pixel with the triangle color (the clear
//                  color with --clear-only) and the corners, and the points 2% in from them, with
//                  the clear color
//   --no-vsync     presents with a sync interval of 0 instead of 1
//   --hold         keeps the last frame, with the swap chain, until the harness made the file
//                  C:\paneport-tests\read, which says that it read the layer, and for a minute at
//                  most
//   --old-swap-chain
//                  asks for the swap chain of older engines in place of the flip-model one: one
//                  R8G8B8A8 buffer, DXGI_SWAP_EFFECT_DISCARD and the flag that allows a mode
//                  switch, windowed. The self-check reads the pixels in the order of that format,
//                  and everything else is the same.
//   --resize-to WxH  after 10 frames, sets the window to a client area of W by H pixels with
//                  SetWindowPos, which the program then follows as it follows a turn of the
//                  device: the last frame is drawn, and with --self-check checked, at that size,
//                  and the run checks with GetDesc that the buffers have it. At least 12 frames
//                  with --frames.
//
// The program follows the size of its window. WM_SIZE records the new client size, and the next
// frame, when it differs from the size of the back buffer, releases the views of the back buffer,
// calls ResizeBuffers (the same buffer count, the new size, the format and flags of the swap
// chain), makes the render target view, the staging texture and the viewport again, and prints
// "resized the swap chain to <width>x<height>". The first WM_SIZE, at the window's creation, has
// the size that the swap chain is made at and changes nothing. A failed ResizeBuffers ends the
// program with exit code 3, the only call that has this code: any other failed call exits with 1.
//
// The program is told whether it is active. WM_ACTIVATEAPP sets a flag that is true before the
// first message, so that a run on a system that never sends the message counts every frame, and
// each change to inactive counts one inactive period. The program does not pause and draws the
// same on every frame; the flag only decides which frames the third line of frame rates leaves
// out. A frame is hidden when the program was inactive at its start or at its end, when the flag
// changed while the messages of the frame were pumped, or when it is the first frame after a
// return to active; every other frame is timed "while active". A frame of 1 s or more that was
// counted as active is moved to the hidden frames when the next pump brings a change of the flag.
//
// The lines that say what the program did, such as "self-check = passed", are the same on every
// run of the same arguments. The lines that start with "info: " (the window size, heartbeats,
// frame rates) vary from machine to machine and run to run; an expected output cannot hold them.
//
// Geometry. The triangle is equilateral in pixels, with the center of the screen as its centroid
// and a circumradius R of 45% of the shorter side m of the window; the vertex shader rotates it
// there and scales the two axes to the window, so the shape holds at any aspect ratio. Its
// inscribed circle has the radius R / 2 = 0.225 m around the center, so the center pixel is
// inside at every angle. The triangle is inside the circle of radius R = 0.45 m around the
// center. The nearest of the points that must stay clear, the pixel 2% in from a corner, is at
// least sqrt(2) * (0.48 m - 0.5) = 0.679 m - 0.71 pixels from the center, which is more than R
// for every m of 4 or more.

#include <math.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11.h>
#include <d3dcompiler.h>
#include <dxgi.h>

#include "test_output.h"

// The colors, in 8-bit RGB. The shader and the clear call get them as exact UNORM values, so a
// read back pixel must equal them.
#define CLEAR_RED 20
#define CLEAR_GREEN 40
#define CLEAR_BLUE 90
#define TRIANGLE_RED 230
#define TRIANGLE_GREEN 120
#define TRIANGLE_BLUE 20

#define STRINGIZE_VALUE(value) #value
#define STRINGIZE(value) STRINGIZE_VALUE(value)

// The triangle color as an HLSL expression of the three 8-bit values, each divided by 255.
#define HLSL_UNORM(value) STRINGIZE(value) ".0 / 255.0"
#define TRIANGLE_HLSL                                                                              \
    "float4(" HLSL_UNORM(TRIANGLE_RED) ", " HLSL_UNORM(TRIANGLE_GREEN) ", " HLSL_UNORM(            \
        TRIANGLE_BLUE) ", 1.0)"

// Seconds that a run lasts when no option says otherwise, and the gap between two heartbeats.
#define DEFAULT_SECONDS 10U

// How long --until-ended draws when nothing ends the program.
#define UNTIL_ENDED_SECONDS 60U
#define HEARTBEAT_SECONDS 10.0

// A frame of this many microseconds or more is a stall, such as the time that iOS holds the
// process in the background. Where the driver sends no WM_ACTIVATEAPP on a detach, the program
// cannot tell a hidden period from a stall, and the period is one long frame. The second 1% low
// leaves these frames out.
#define LONG_FRAME_MICROSECONDS 1000000U

// The triangle turns by this many radians per frame when a frame count is given, and by this
// many radians per second when a duration is given.
#define RADIANS_PER_FRAME 0.02F
#define RADIANS_PER_SECOND 1.5F

// The circumradius of the triangle as a share of the window's shorter side, and the swap chain's
// buffers: the flip-model one and, with --old-swap-chain, the old one.
#define TRIANGLE_RADIUS_SHARE 0.45F
#define BUFFER_COUNT 2U
#define OLD_BUFFER_COUNT 1U

// --resize-to: the frames drawn before the window is resized, the fewest frames that a run with
// --frames then needs (the resize, and a few frames at the new size, the last of which the
// self-check reads), the largest side that the option takes, and the exit code of a failed
// ResizeBuffers.
#define RESIZE_AFTER_FRAMES 10U
#define RESIZE_FEWEST_FRAMES 12U
#define RESIZE_MAX_SIDE 16384U
#define EXIT_RESIZE_FAILED 3

// The frame times that the statistics use: the capacity starts small, doubles when it is full,
// and stops at the maximum, after which a frame still counts but is not timed.
#define FRAME_TIMES_FIRST_CAPACITY 4096U
#define FRAME_TIMES_MAX 1048576U

// The vertex shader turns the corner by the angle (z and w of the constants hold its cosine and
// sine) and scales the two axes to NDC; the pixel shader returns one constant color.
static const char shader_source[] =
    "cbuffer Transform : register(b0) { float4 transform; };\n"
    "float4 vs_main(float2 local : POSITION) : SV_POSITION {\n"
    "    float2 turned = float2(transform.z * local.x - transform.w * local.y,\n"
    "                           transform.w * local.x + transform.z * local.y);\n"
    "    return float4(turned * transform.xy, 0.0, 1.0);\n"
    "}\n"
    "float4 ps_main(float4 position : SV_POSITION) : SV_TARGET {\n"
    "    return " TRIANGLE_HLSL ";\n"
    "}\n";

// The unit triangle that the vertex shader turns and scales, clockwise as the front face is.
static const float triangle_vertices[3][2] = {
    {0.0F, 1.0F},
    {0.8660254F, -0.5F},
    {-0.8660254F, -0.5F},
};

// How long --hold waits for the harness, and the pause between two looks.
#define HOLD_MILLISECONDS 60000U
#define HOLD_STEP_MILLISECONDS 20U

// What the vertex shader reads from its constant buffer.
struct transform {
    float scale_x;
    float scale_y;
    float cosine;
    float sine;
};

struct options {
    unsigned frames;
    unsigned seconds;
    bool until_ended;
    bool clear_only;
    bool self_check;
    bool no_vsync;
    bool hold;
    bool old_swap_chain;
    unsigned resize_width;
    unsigned resize_height;
};

// The frame times, in microseconds, in a growable array with a maximum capacity.
struct frame_times {
    uint32_t *values;
    size_t count;
    size_t capacity;
};

struct frame_stats {
    double median_fps;
    double low_fps;
    size_t samples;
    // The same 1% low over the frames shorter than LONG_FRAME_MICROSECONDS, and what it leaves
    // out: the number of those frames and their summed time in seconds.
    double short_low_fps;
    size_t short_samples;
    size_t long_frames;
    double long_seconds;
};

// Everything the program holds, so that one function releases it all. The window procedure
// reaches the struct through the window's user data.
struct app {
    struct pp_test_run *run;
    const struct options *options;
    HWND window;
    bool closed;
    bool self_check_passed;
    unsigned width;
    unsigned height;
    // The client size that the last WM_SIZE reported, 0 before the first.
    unsigned wanted_width;
    unsigned wanted_height;
    unsigned resizes;
    bool resize_failed;
    // Whether the program is active: true before the first WM_ACTIVATEAPP. The number of changes
    // of the flag, the number of changes to inactive, and the frames that were hidden with their
    // summed time in microseconds.
    bool active;
    unsigned activity_changes;
    unsigned inactive_periods;
    unsigned hidden_frames;
    double hidden_microseconds;
    LONGLONG frequency;
    ID3D11Device *device;
    ID3D11DeviceContext *context;
    IDXGISwapChain *swap_chain;
    ID3D11RenderTargetView *target;
    ID3D11Texture2D *staging;
    ID3D11VertexShader *vertex_shader;
    ID3D11PixelShader *pixel_shader;
    ID3D11InputLayout *input_layout;
    ID3D11Buffer *vertex_buffer;
    ID3D11Buffer *constants;
    ID3D11RasterizerState *rasterizer;
};

// The format of the back buffer, and of the staging texture that the self-check reads.
static DXGI_FORMAT buffer_format(const struct options *options) {
    return options->old_swap_chain ? DXGI_FORMAT_R8G8B8A8_UNORM : DXGI_FORMAT_B8G8R8A8_UNORM;
}

// ---- Arguments ------------------------------------------------------------------------------

static bool bad_argument(const char *problem, const char *argument) {
    (void)fprintf(stderr, "d3d11_triangle: %s: %s\n", problem, argument);
    return false;
}

// The number that text spells with one to nine digits, or 0, which no option accepts.
static unsigned parse_count(const char *text) {
    const size_t length = strlen(text);
    if (length == 0U || length > 9U) {
        return 0U;
    }
    unsigned value = 0U;
    for (size_t index = 0U; index < length; index++) {
        if (text[index] < '0' || text[index] > '9') {
            return 0U;
        }
        value = (value * 10U) + (unsigned)(text[index] - '0');
    }
    return value;
}

// Reads the number after --frames or --seconds, at argv[*index], and moves the index past it.
// Each of the two options is given once, and the two do not go together.
static bool parse_count_option(int argc, char *const *argv, int *index, struct options *options) {
    const char *name = argv[*index];
    if (options->frames != 0U || options->seconds != 0U) {
        return bad_argument("exactly one of --frames and --seconds, once", name);
    }
    if (*index + 1 >= argc) {
        return bad_argument("missing number after", name);
    }
    const unsigned value = parse_count(argv[*index + 1]);
    if (value == 0U) {
        return bad_argument("not a number from 1 to 999999999", argv[*index + 1]);
    }
    if (strcmp(name, "--frames") == 0) {
        options->frames = value;
    } else {
        options->seconds = value;
    }
    (*index)++;
    return true;
}

// Reads the size after --resize-to, at argv[*index], as <width>x<height>, each from 1 to
// RESIZE_MAX_SIDE, and moves the index past it.
static bool parse_size_option(int argc, char *const *argv, int *index, struct options *options) {
    if (options->resize_width != 0U) {
        return bad_argument("--resize-to is given once", argv[*index]);
    }
    if (*index + 1 >= argc) {
        return bad_argument("missing size after", argv[*index]);
    }
    const char *text = argv[*index + 1];
    const char *separator = strchr(text, 'x');
    char width_text[16];
    const size_t width_length = separator == NULL ? 0U : (size_t)(separator - text);
    if (width_length == 0U || width_length >= sizeof width_text) {
        return bad_argument("not a size, <width>x<height>", text);
    }
    memcpy(width_text, text, width_length);
    width_text[width_length] = '\0';
    const unsigned width = parse_count(width_text);
    const unsigned height = parse_count(separator + 1);
    if (width == 0U || height == 0U || width > RESIZE_MAX_SIDE || height > RESIZE_MAX_SIDE) {
        return bad_argument("not a size from 1x1 to 16384x16384", text);
    }
    options->resize_width = width;
    options->resize_height = height;
    (*index)++;
    return true;
}

// Takes an option that stands alone, without a value. False for any other argument.
static bool parse_switch(const char *argument, struct options *options) {
    if (strcmp(argument, "--until-ended") == 0) {
        options->until_ended = true;
    } else if (strcmp(argument, "--clear-only") == 0) {
        options->clear_only = true;
    } else if (strcmp(argument, "--self-check") == 0) {
        options->self_check = true;
    } else if (strcmp(argument, "--no-vsync") == 0) {
        options->no_vsync = true;
    } else if (strcmp(argument, "--hold") == 0) {
        options->hold = true;
    } else if (strcmp(argument, "--old-swap-chain") == 0) {
        options->old_swap_chain = true;
    } else {
        return false;
    }
    return true;
}

// Fills the options from the arguments. An unknown or malformed argument prints one line on the
// standard error and gives false; main then exits with 2.
static bool parse_options(int argc, char *const *argv, struct options *options) {
    for (int index = 1; index < argc; index++) {
        const char *argument = argv[index];
        if (strcmp(argument, "--frames") == 0 || strcmp(argument, "--seconds") == 0) {
            if (!parse_count_option(argc, argv, &index, options)) {
                return false;
            }
        } else if (strcmp(argument, "--resize-to") == 0) {
            if (!parse_size_option(argc, argv, &index, options)) {
                return false;
            }
        } else if (!parse_switch(argument, options)) {
            return bad_argument("unknown argument", argument);
        }
    }
    if (options->until_ended) {
        if (options->frames != 0U || options->seconds != 0U || options->self_check ||
            options->hold || options->old_swap_chain || options->resize_width != 0U) {
            return bad_argument("goes with --clear-only and --no-vsync only", "--until-ended");
        }
        options->seconds = UNTIL_ENDED_SECONDS;
    }
    if (options->frames == 0U && options->seconds == 0U) {
        options->seconds = DEFAULT_SECONDS;
    }
    if (options->resize_width != 0U && options->frames != 0U &&
        options->frames < RESIZE_FEWEST_FRAMES) {
        // The text names the number of RESIZE_FEWEST_FRAMES; change them together.
        return bad_argument("--resize-to needs --frames of at least 12", "--frames");
    }
    return true;
}

// ---- Frame times ----------------------------------------------------------------------------

// Adds one frame time. Beyond the maximum capacity the frame is not kept. False when memory ran
// out.
static bool frame_times_add(struct frame_times *times, uint32_t microseconds) {
    if (times->count == times->capacity) {
        if (times->capacity >= FRAME_TIMES_MAX) {
            return true;
        }
        size_t capacity = FRAME_TIMES_FIRST_CAPACITY;
        if (times->capacity != 0U) {
            capacity = times->capacity * 2U;
        }
        uint32_t *grown = realloc(times->values, capacity * sizeof *grown);
        if (grown == NULL) {
            return false;
        }
        times->values = grown;
        times->capacity = capacity;
    }
    times->values[times->count] = microseconds;
    times->count++;
    return true;
}

static int compare_times(const void *left, const void *right) {
    const uint32_t a = *(const uint32_t *)left;
    const uint32_t b = *(const uint32_t *)right;
    if (a == b) {
        return 0;
    }
    return a < b ? -1 : 1;
}

// The average rate of the slowest 1% of the first count of the sorted times, at least one frame:
// the number of those frames divided by their summed time. Zero when count is 0.
static double low_frame_rate(const uint32_t *sorted, size_t count) {
    if (count == 0U) {
        return 0.0;
    }
    size_t slowest = count / 100U;
    if (slowest < 1U) {
        slowest = 1U;
    }
    double slowest_sum = 0.0;
    for (size_t index = count - slowest; index < count; index++) {
        slowest_sum += (double)sorted[index];
    }
    return ((double)slowest * 1000000.0) / slowest_sum;
}

// The median frame rate, and the 1% low frame rate: the average rate of the slowest 1% of the
// frames, at least one frame, which is the number of those frames divided by their summed time.
// The 1% low over all frames is the metric of C-0011 section 1; it is kept as it is. A frame that
// spans a trip to the background is one frame of many seconds and decides it, so the same
// calculation also runs over the frames shorter than LONG_FRAME_MICROSECONDS, and the stats say
// how many frames that leaves out and how long they took. The times are sorted in place. False
// when there are none.
static bool compute_frame_stats(struct frame_times *times, struct frame_stats *stats) {
    const size_t count = times->count;
    if (count == 0U) {
        return false;
    }
    qsort(times->values, count, sizeof times->values[0], compare_times);
    const size_t lower_index = (count - 1U) / 2U;
    const size_t upper_index = count / 2U;
    const double lower = (double)times->values[lower_index];
    const double upper = (double)times->values[upper_index];
    const double middle = (lower + upper) / 2.0;
    size_t short_count = count;
    double long_microseconds = 0.0;
    while (short_count > 0U && times->values[short_count - 1U] >= LONG_FRAME_MICROSECONDS) {
        short_count--;
        long_microseconds += (double)times->values[short_count];
    }
    stats->median_fps = 1000000.0 / middle;
    stats->low_fps = low_frame_rate(times->values, count);
    stats->samples = count;
    stats->short_low_fps = low_frame_rate(times->values, short_count);
    stats->short_samples = short_count;
    stats->long_frames = count - short_count;
    stats->long_seconds = long_microseconds / 1000000.0;
    return true;
}

// ---- Failures and clean-up ------------------------------------------------------------------

// Names the failed call and its HRESULT on the standard error, and the reason that the device
// was removed, if it was. Counts the failure for the result line.
static void report_failure(struct app *app, const char *call, HRESULT result) {
    (void)fprintf(stderr, "d3d11_triangle: %s failed, HRESULT 0x%08lX\n", call,
                  (unsigned long)result);
    if (app->device != NULL) {
        const HRESULT reason = ID3D11Device_GetDeviceRemovedReason(app->device);
        if (reason != S_OK) {
            (void)fprintf(stderr, "d3d11_triangle: GetDeviceRemovedReason gives HRESULT 0x%08lX\n",
                          (unsigned long)reason);
        }
    }
    app->run->failures++;
}

// True when the call succeeded; otherwise reports it.
static bool succeeded(struct app *app, const char *call, HRESULT result) {
    if (FAILED(result)) {
        report_failure(app, call, result);
        return false;
    }
    return true;
}

static void release_object(void *object) {
    if (object != NULL) {
        (void)IUnknown_Release((IUnknown *)object);
    }
}

#define RELEASE(pointer)                                                                           \
    do {                                                                                           \
        release_object(pointer);                                                                   \
        (pointer) = NULL;                                                                          \
    } while (0)

// Releases every object, the views and the resources first and the device and the swap chain
// last, and destroys the window.
static void release_all(struct app *app) {
    if (app->context != NULL) {
        ID3D11DeviceContext_ClearState(app->context);
        ID3D11DeviceContext_Flush(app->context);
    }
    RELEASE(app->rasterizer);
    RELEASE(app->constants);
    RELEASE(app->vertex_buffer);
    RELEASE(app->input_layout);
    RELEASE(app->pixel_shader);
    RELEASE(app->vertex_shader);
    RELEASE(app->staging);
    RELEASE(app->target);
    RELEASE(app->context);
    RELEASE(app->swap_chain);
    RELEASE(app->device);
    if (app->window != NULL) {
        (void)DestroyWindow(app->window);
        app->window = NULL;
    }
}

// ---- Window ---------------------------------------------------------------------------------

// Notes what WM_ACTIVATEAPP said. A message that repeats the state changes nothing.
static void note_activity(struct app *app, bool active) {
    if (app->active == active) {
        return;
    }
    app->active = active;
    app->activity_changes++;
    if (!active) {
        app->inactive_periods++;
    }
}

static LRESULT CALLBACK window_procedure(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the window keeps main's pointer as a number.
    struct app *app = (struct app *)GetWindowLongPtrW(window, GWLP_USERDATA);
    switch (message) {
    case WM_CREATE: {
        // NOLINTNEXTLINE(performance-no-int-to-ptr): the message carries the pointer.
        const CREATESTRUCTW *create = (const CREATESTRUCTW *)lparam;
        (void)SetWindowLongPtrW(window, GWLP_USERDATA, (LONG_PTR)create->lpCreateParams);
        return 0;
    }
    case WM_CLOSE:
        if (app != NULL) {
            app->closed = true;
        }
        return 0;
    case WM_SIZE:
        // The client size is the low and the high word. A minimized window and a size of zero
        // change nothing.
        if (app != NULL && wparam != (WPARAM)SIZE_MINIMIZED) {
            const unsigned width = (unsigned)LOWORD((DWORD_PTR)lparam);
            const unsigned height = (unsigned)HIWORD((DWORD_PTR)lparam);
            if (width != 0U && height != 0U) {
                app->wanted_width = width;
                app->wanted_height = height;
            }
        }
        return 0;
    case WM_ACTIVATEAPP:
        if (app != NULL) {
            note_activity(app, wparam != 0U);
        }
        return 0;
    case WM_ERASEBKGND:
        return 1;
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

// Shows one borderless window over the primary monitor and reads the size of its client area.
static bool create_window(struct app *app) {
    const WNDCLASSW window_class = {
        .lpfnWndProc = window_procedure,
        .hInstance = GetModuleHandleW(NULL),
        .lpszClassName = L"PaneportD3D11Triangle",
    };
    if (RegisterClassW(&window_class) == 0) {
        report_failure(app, "RegisterClassW", HRESULT_FROM_WIN32(GetLastError()));
        return false;
    }
    app->window =
        CreateWindowExW(0U, window_class.lpszClassName, L"Paneport Direct3D 11 test",
                        WS_POPUP | WS_VISIBLE, 0, 0, GetSystemMetrics(SM_CXSCREEN),
                        GetSystemMetrics(SM_CYSCREEN), NULL, NULL, window_class.hInstance, app);
    if (app->window == NULL) {
        report_failure(app, "CreateWindowExW", HRESULT_FROM_WIN32(GetLastError()));
        return false;
    }
    pump_messages();
    RECT area = {0, 0, 0, 0};
    if (GetClientRect(app->window, &area) == 0 || area.right <= 0 || area.bottom <= 0) {
        report_failure(app, "GetClientRect", HRESULT_FROM_WIN32(GetLastError()));
        return false;
    }
    app->width = (unsigned)area.right;
    app->height = (unsigned)area.bottom;
    return true;
}

// ---- Direct3D -------------------------------------------------------------------------------

static bool create_device(struct app *app) {
    const D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_0};
    D3D_FEATURE_LEVEL achieved = D3D_FEATURE_LEVEL_11_0;
    DXGI_SWAP_CHAIN_DESC description = {
        .BufferDesc =
            {
                .Width = app->width,
                .Height = app->height,
                .Format = buffer_format(app->options),
            },
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
        .BufferCount = BUFFER_COUNT,
        .OutputWindow = app->window,
        .Windowed = TRUE,
        .SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD,
    };
    if (app->options->old_swap_chain) {
        description.BufferCount = OLD_BUFFER_COUNT;
        description.SwapEffect = DXGI_SWAP_EFFECT_DISCARD;
        description.Flags = DXGI_SWAP_CHAIN_FLAG_ALLOW_MODE_SWITCH;
    }
    return succeeded(app, "D3D11CreateDeviceAndSwapChain",
                     D3D11CreateDeviceAndSwapChain(
                         NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0U, levels, 1U, D3D11_SDK_VERSION,
                         &description, &app->swap_chain, &app->device, &achieved, &app->context));
}

static bool create_target(struct app *app) {
    ID3D11Texture2D *back_buffer = NULL;
    if (!succeeded(app, "IDXGISwapChain::GetBuffer",
                   IDXGISwapChain_GetBuffer(app->swap_chain, 0U, &IID_ID3D11Texture2D,
                                            (void **)&back_buffer))) {
        return false;
    }
    const bool created =
        succeeded(app, "ID3D11Device::CreateRenderTargetView",
                  ID3D11Device_CreateRenderTargetView(app->device, (ID3D11Resource *)back_buffer,
                                                      NULL, &app->target));
    RELEASE(back_buffer);
    return created;
}

// A texture that the CPU reads, of the size and format of the back buffer.
static bool create_staging(struct app *app) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = app->width,
        .Height = app->height,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = buffer_format(app->options),
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_STAGING,
        .CPUAccessFlags = D3D11_CPU_ACCESS_READ,
    };
    return succeeded(app, "ID3D11Device::CreateTexture2D (staging)",
                     ID3D11Device_CreateTexture2D(app->device, &description, NULL, &app->staging));
}

// Compiles one entry point of the shader source. A compiler message goes to the standard error.
static bool compile_shader(struct app *app, const char *entry, const char *target,
                           ID3D10Blob **code) {
    ID3D10Blob *messages = NULL;
    const HRESULT result =
        D3DCompile(shader_source, sizeof shader_source - 1U, NULL, NULL, NULL, entry, target,
                   D3DCOMPILE_ENABLE_STRICTNESS, 0U, code, &messages);
    if (messages != NULL) {
        (void)fprintf(stderr, "%.*s\n", (int)ID3D10Blob_GetBufferSize(messages),
                      (const char *)ID3D10Blob_GetBufferPointer(messages));
        RELEASE(messages);
    }
    return succeeded(app, "D3DCompile", result);
}

// Creates both shaders and the input layout, which needs the bytecode of the vertex shader.
static bool create_shaders(struct app *app) {
    ID3D10Blob *vertex_code = NULL;
    ID3D10Blob *pixel_code = NULL;
    bool created = compile_shader(app, "vs_main", "vs_4_0", &vertex_code);
    if (created) {
        created = compile_shader(app, "ps_main", "ps_4_0", &pixel_code);
    }
    if (created) {
        created = succeeded(app, "ID3D11Device::CreateVertexShader",
                            ID3D11Device_CreateVertexShader(
                                app->device, ID3D10Blob_GetBufferPointer(vertex_code),
                                ID3D10Blob_GetBufferSize(vertex_code), NULL, &app->vertex_shader));
    }
    if (created) {
        created = succeeded(app, "ID3D11Device::CreatePixelShader",
                            ID3D11Device_CreatePixelShader(
                                app->device, ID3D10Blob_GetBufferPointer(pixel_code),
                                ID3D10Blob_GetBufferSize(pixel_code), NULL, &app->pixel_shader));
    }
    if (created) {
        const D3D11_INPUT_ELEMENT_DESC elements[] = {
            {"POSITION", 0U, DXGI_FORMAT_R32G32_FLOAT, 0U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        };
        created = succeeded(app, "ID3D11Device::CreateInputLayout",
                            ID3D11Device_CreateInputLayout(
                                app->device, elements, 1U, ID3D10Blob_GetBufferPointer(vertex_code),
                                ID3D10Blob_GetBufferSize(vertex_code), &app->input_layout));
    }
    RELEASE(pixel_code);
    RELEASE(vertex_code);
    return created;
}

// The vertex buffer, the constant buffer and a rasterizer state that culls nothing.
static bool create_geometry(struct app *app) {
    const D3D11_BUFFER_DESC vertex_description = {
        .ByteWidth = sizeof triangle_vertices,
        .Usage = D3D11_USAGE_IMMUTABLE,
        .BindFlags = D3D11_BIND_VERTEX_BUFFER,
    };
    const D3D11_SUBRESOURCE_DATA vertex_data = {.pSysMem = triangle_vertices};
    if (!succeeded(app, "ID3D11Device::CreateBuffer (vertices)",
                   ID3D11Device_CreateBuffer(app->device, &vertex_description, &vertex_data,
                                             &app->vertex_buffer))) {
        return false;
    }
    const D3D11_BUFFER_DESC constants_description = {
        .ByteWidth = sizeof(struct transform),
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_CONSTANT_BUFFER,
    };
    if (!succeeded(app, "ID3D11Device::CreateBuffer (constants)",
                   ID3D11Device_CreateBuffer(app->device, &constants_description, NULL,
                                             &app->constants))) {
        return false;
    }
    const D3D11_RASTERIZER_DESC rasterizer_description = {
        .FillMode = D3D11_FILL_SOLID,
        .CullMode = D3D11_CULL_NONE,
        .DepthClipEnable = TRUE,
    };
    return succeeded(
        app, "ID3D11Device::CreateRasterizerState",
        ID3D11Device_CreateRasterizerState(app->device, &rasterizer_description, &app->rasterizer));
}

// The transform of one frame: the size of the triangle on each axis and the angle's cosine and
// sine, as the geometry in the file header describes.
static struct transform make_transform(const struct app *app, float angle) {
    const float width = (float)app->width;
    const float height = (float)app->height;
    const float shorter = fminf(width, height);
    const float scale = 2.0F * TRIANGLE_RADIUS_SHARE * shorter;
    return (struct transform){
        .scale_x = scale / width,
        .scale_y = scale / height,
        .cosine = cosf(angle),
        .sine = sinf(angle),
    };
}

static void draw_triangle(struct app *app, float angle) {
    const struct transform transform = make_transform(app, angle);
    const D3D11_VIEWPORT viewport = {
        .Width = (float)app->width,
        .Height = (float)app->height,
        .MaxDepth = 1.0F,
    };
    const UINT stride = sizeof triangle_vertices[0];
    const UINT offset = 0U;
    ID3D11DeviceContext *context = app->context;
    ID3D11DeviceContext_UpdateSubresource(context, (ID3D11Resource *)app->constants, 0U, NULL,
                                          &transform, 0U, 0U);
    ID3D11DeviceContext_IASetInputLayout(context, app->input_layout);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &app->vertex_buffer, &stride, &offset);
    ID3D11DeviceContext_VSSetShader(context, app->vertex_shader, NULL, 0U);
    ID3D11DeviceContext_VSSetConstantBuffers(context, 0U, 1U, &app->constants);
    ID3D11DeviceContext_PSSetShader(context, app->pixel_shader, NULL, 0U);
    ID3D11DeviceContext_RSSetState(context, app->rasterizer);
    ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
    ID3D11DeviceContext_Draw(context, 3U, 0U);
}

// ---- Self-check -----------------------------------------------------------------------------

// Compares one pixel of the mapped copy, row after row in the format of the back buffer, with the
// expected color; red_at is the byte of a pixel that holds red, 0 in R8G8B8A8 and 2 in B8G8R8A8,
// and blue is at the other of the two. The alpha byte is not compared, because the window has no
// alpha.
static bool pixel_matches(const D3D11_MAPPED_SUBRESOURCE *mapped, unsigned red_at, unsigned x,
                          unsigned y, unsigned red, unsigned green, unsigned blue,
                          const char *name) {
    const uint8_t *pixel =
        (const uint8_t *)mapped->pData + ((size_t)y * mapped->RowPitch) + ((size_t)x * 4U);
    const unsigned blue_at = 2U - red_at;
    if (pixel[red_at] == red && pixel[1] == green && pixel[blue_at] == blue) {
        return true;
    }
    (void)fprintf(stderr,
                  "d3d11_triangle: self-check: %s pixel (%u, %u) is %u %u %u, not %u %u %u\n", name,
                  x, y, (unsigned)pixel[red_at], (unsigned)pixel[1], (unsigned)pixel[blue_at], red,
                  green, blue);
    return false;
}

// Checks the center and the eight points that stay clear against the mapped copy of the back
// buffer.
static bool check_pixels(const struct app *app, const D3D11_MAPPED_SUBRESOURCE *mapped) {
    const unsigned right = app->width - 1U;
    const unsigned bottom = app->height - 1U;
    const unsigned inset_x = (app->width * 2U) / 100U;
    const unsigned inset_y = (app->height * 2U) / 100U;
    const bool clear_only = app->options->clear_only;
    const unsigned red_at = app->options->old_swap_chain ? 0U : 2U;
    bool passed = pixel_matches(mapped, red_at, app->width / 2U, app->height / 2U,
                                clear_only ? CLEAR_RED : TRIANGLE_RED,
                                clear_only ? CLEAR_GREEN : TRIANGLE_GREEN,
                                clear_only ? CLEAR_BLUE : TRIANGLE_BLUE, "center");
    const unsigned corner_x[4] = {0U, right, 0U, right};
    const unsigned corner_y[4] = {0U, 0U, bottom, bottom};
    const unsigned inset_corner_x[4] = {inset_x, right - inset_x, inset_x, right - inset_x};
    const unsigned inset_corner_y[4] = {inset_y, inset_y, bottom - inset_y, bottom - inset_y};
    for (unsigned index = 0U; index < 4U; index++) {
        if (!pixel_matches(mapped, red_at, corner_x[index], corner_y[index], CLEAR_RED, CLEAR_GREEN,
                           CLEAR_BLUE, "corner")) {
            passed = false;
        }
        if (!pixel_matches(mapped, red_at, inset_corner_x[index], inset_corner_y[index], CLEAR_RED,
                           CLEAR_GREEN, CLEAR_BLUE, "inset corner")) {
            passed = false;
        }
    }
    return passed;
}

// Copies the back buffer, as drawn and not yet presented, to the staging texture, and checks it.
// False only when an API call failed; a mismatch fails a check and sets self_check_passed.
static bool run_self_check(struct app *app) {
    ID3D11Texture2D *back_buffer = NULL;
    if (!succeeded(app, "IDXGISwapChain::GetBuffer",
                   IDXGISwapChain_GetBuffer(app->swap_chain, 0U, &IID_ID3D11Texture2D,
                                            (void **)&back_buffer))) {
        return false;
    }
    ID3D11DeviceContext_CopyResource(app->context, (ID3D11Resource *)app->staging,
                                     (ID3D11Resource *)back_buffer);
    RELEASE(back_buffer);
    D3D11_MAPPED_SUBRESOURCE mapped = {0};
    if (!succeeded(app, "ID3D11DeviceContext::Map",
                   ID3D11DeviceContext_Map(app->context, (ID3D11Resource *)app->staging, 0U,
                                           D3D11_MAP_READ, 0U, &mapped))) {
        return false;
    }
    app->self_check_passed = check_pixels(app, &mapped);
    ID3D11DeviceContext_Unmap(app->context, (ID3D11Resource *)app->staging, 0U);
    return true;
}

// ---- Resizing ---------------------------------------------------------------------------------

// Makes the staging texture again at the size of the back buffer.
static bool remake_staging(struct app *app) {
    RELEASE(app->staging);
    return create_staging(app);
}

// Follows the window: when the last WM_SIZE named a size other than the back buffer's, releases
// every reference to the back buffer, resizes the buffers, and makes the view and the staging
// texture of the new size. The viewport and the transform read app->width and app->height at each
// draw. False after a failed call, which also marks the resize as failed.
static bool follow_window_size(struct app *app) {
    if (app->wanted_width == 0U ||
        (app->wanted_width == app->width && app->wanted_height == app->height)) {
        return true;
    }
    const unsigned width = app->wanted_width;
    const unsigned height = app->wanted_height;
    // The context holds the view, and the view holds the back buffer.
    ID3D11DeviceContext_ClearState(app->context);
    ID3D11DeviceContext_Flush(app->context);
    RELEASE(app->target);
    DXGI_SWAP_CHAIN_DESC description;
    HRESULT result = IDXGISwapChain_GetDesc(app->swap_chain, &description);
    if (SUCCEEDED(result)) {
        result = IDXGISwapChain_ResizeBuffers(app->swap_chain, 0U, width, height,
                                              DXGI_FORMAT_UNKNOWN, description.Flags);
    }
    if (FAILED(result)) {
        report_failure(app, "IDXGISwapChain::ResizeBuffers", result);
        app->resize_failed = true;
        return false;
    }
    app->width = width;
    app->height = height;
    app->resizes++;
    if (!create_target(app)) {
        return false;
    }
    if (app->options->self_check && !remake_staging(app)) {
        return false;
    }
    pp_test_line(app->run, "d3d11_triangle: resized the swap chain to %ux%u", width, height);
    return true;
}

// For --resize-to: sets the window to the client size of the option, and checks that the window
// took it, so that the next frame resizes the swap chain.
static bool request_window_resize(struct app *app) {
    const unsigned width = app->options->resize_width;
    const unsigned height = app->options->resize_height;
    if (SetWindowPos(app->window, NULL, 0, 0, (int)width, (int)height,
                     SWP_NOZORDER | SWP_NOACTIVATE) == 0) {
        report_failure(app, "SetWindowPos", HRESULT_FROM_WIN32(GetLastError()));
        return false;
    }
    pump_messages();
    RECT area = {0, 0, 0, 0};
    if (GetClientRect(app->window, &area) == 0 || (unsigned)area.right != width ||
        (unsigned)area.bottom != height) {
        (void)fprintf(stderr, "d3d11_triangle: the window's client area is %ldx%ld, not %ux%u\n",
                      (long)area.right, (long)area.bottom, width, height);
        app->run->failures++;
        return false;
    }
    return true;
}

// ---- Frames ---------------------------------------------------------------------------------

static LONGLONG now_ticks(void) {
    LARGE_INTEGER now;
    (void)QueryPerformanceCounter(&now);
    return now.QuadPart;
}

// Draws and presents one frame. The self-check of the last frame reads the back buffer before
// the Present, after which a flip-model back buffer holds nothing defined.
static bool render_frame(struct app *app, float angle, bool last) {
    static const float clear_color[4] = {
        (float)CLEAR_RED / 255.0F,
        (float)CLEAR_GREEN / 255.0F,
        (float)CLEAR_BLUE / 255.0F,
        1.0F,
    };
    ID3D11DeviceContext_OMSetRenderTargets(app->context, 1U, &app->target, NULL);
    ID3D11DeviceContext_ClearRenderTargetView(app->context, app->target, clear_color);
    if (!app->options->clear_only) {
        draw_triangle(app, angle);
    }
    if (last && app->options->self_check && !run_self_check(app)) {
        return false;
    }
    const UINT interval = app->options->no_vsync ? 0U : 1U;
    return succeeded(app, "IDXGISwapChain::Present",
                     IDXGISwapChain_Present(app->swap_chain, interval, 0U));
}

// A frame is the last one when the count is reached, or when the time is up; at least one is
// drawn.
static bool is_last_frame(const struct options *options, unsigned frame, double elapsed) {
    if (options->frames != 0U) {
        return frame + 1U >= options->frames;
    }
    return elapsed >= (double)options->seconds;
}

static float angle_of(const struct options *options, unsigned frame, double elapsed) {
    if (options->frames != 0U) {
        return (float)frame * RADIANS_PER_FRAME;
    }
    return (float)elapsed * RADIANS_PER_SECOND;
}

// The time since the previous frame, in microseconds, between 1 and the largest uint32_t.
static uint32_t frame_microseconds(const struct app *app, LONGLONG ticks) {
    const double microseconds = ((double)ticks * 1000000.0) / (double)app->frequency;
    if (microseconds < 1.0) {
        return 1U;
    }
    if (microseconds > (double)UINT32_MAX) {
        return UINT32_MAX;
    }
    return (uint32_t)microseconds;
}

// What run_frames knows of the program's activity at the start of the frame that is running:
// whether it was active, the number of changes of the flag then, and whether the frame before
// ended with a return to active, and the time of that frame if it was counted as active (else 0).
struct frame_mark {
    bool active;
    unsigned changes;
    bool returned;
    uint32_t counted_microseconds;
};

// A frame is hidden when the program was inactive at its start or at its end, when the flag
// changed while its messages were pumped, or when it is the first frame after a return to active.
static bool frame_is_hidden(const struct app *app, const struct frame_mark *mark) {
    if (!mark->active || !app->active || mark->returned) {
        return true;
    }
    return app->activity_changes != mark->changes;
}

// Takes the end of one frame as the start of the next.
static void mark_frame_end(const struct app *app, struct frame_mark *mark, bool hidden,
                           uint32_t microseconds) {
    mark->counted_microseconds = 0U;
    if (!hidden) {
        mark->counted_microseconds = microseconds;
    }
    mark->returned = false;
    if (app->active && app->activity_changes != mark->changes) {
        mark->returned = true;
    }
    mark->active = app->active;
    mark->changes = app->activity_changes;
}

// A frame that spans a stall can end before the messages of the change reach the program: they are
// pumped by the next frame. When the flag changed in that pump and the frame before was counted as
// active and took LONG_FRAME_MICROSECONDS or more, it is moved to the hidden frames. A shorter
// frame is kept, as a change on a frame boundary is the normal case of a return.
static void hide_stalled_frame(struct app *app, struct frame_times *active,
                               struct frame_mark *mark) {
    const uint32_t microseconds = mark->counted_microseconds;
    if (app->activity_changes == mark->changes || microseconds < LONG_FRAME_MICROSECONDS ||
        active->count == 0U || active->count >= FRAME_TIMES_MAX ||
        active->values[active->count - 1U] != microseconds) {
        return;
    }
    active->count--;
    app->hidden_frames++;
    app->hidden_microseconds += (double)microseconds;
    mark->counted_microseconds = 0U;
}

// Counts one frame: every frame goes into the times of all frames; a hidden frame is only added
// to the tally of hidden frames, and any other frame also to the times of the frames while
// active. The tally and the times agree only below FRAME_TIMES_MAX frames; a longer run stops
// storing. False when memory ran out.
static bool record_frame(struct app *app, struct frame_times *all, struct frame_times *active,
                         uint32_t microseconds, bool hidden) {
    if (!frame_times_add(all, microseconds)) {
        return false;
    }
    if (hidden) {
        app->hidden_frames++;
        app->hidden_microseconds += (double)microseconds;
        return true;
    }
    return frame_times_add(active, microseconds);
}

// Draws the frames until the count or the time is reached, times each, and prints a heartbeat
// line when the run passes a multiple of 10 seconds. A gap of more than 10 seconds, such as a
// trip to the background, gives one line when the next frame ends, not one per frame: the
// threshold moves on past the current time. So the lines that are printed, not the 10-second
// steps that elapsed, are the heartbeats; each carries its own time and frame count, and the
// reader of the lines (RunWatch.cs, EvidenceReport.cs) counts lines. False after a failed call, a
// closed window or a lack of memory. A second set of times keeps the frames that were not hidden
// (see frame_is_hidden).
static bool run_frames(struct app *app, struct frame_times *times, struct frame_times *active_times,
                       unsigned *frames_done) {
    const struct options *options = app->options;
    const LONGLONG start = now_ticks();
    LONGLONG previous = start;
    double next_heartbeat = HEARTBEAT_SECONDS;
    unsigned frame = 0U;
    struct frame_mark mark = {app->active, app->activity_changes, false, 0U};
    for (;;) {
        pump_messages();
        hide_stalled_frame(app, active_times, &mark);
        if (app->closed) {
            (void)fprintf(stderr, "d3d11_triangle: the window was closed\n");
            app->run->failures++;
            return false;
        }
        if (app->options->resize_width != 0U && frame == RESIZE_AFTER_FRAMES &&
            !request_window_resize(app)) {
            return false;
        }
        if (!follow_window_size(app)) {
            return false;
        }
        const double elapsed = (double)(now_ticks() - start) / (double)app->frequency;
        const bool last = is_last_frame(options, frame, elapsed);
        if (!render_frame(app, angle_of(options, frame, elapsed), last)) {
            return false;
        }
        const LONGLONG finished = now_ticks();
        const bool hidden = frame_is_hidden(app, &mark);
        const uint32_t microseconds = frame_microseconds(app, finished - previous);
        if (!record_frame(app, times, active_times, microseconds, hidden)) {
            (void)fprintf(stderr, "d3d11_triangle: out of memory for the frame times\n");
            app->run->failures++;
            return false;
        }
        mark_frame_end(app, &mark, hidden, microseconds);
        previous = finished;
        frame++;
        *frames_done = frame;
        const double total = (double)(finished - start) / (double)app->frequency;
        if (total >= next_heartbeat) {
            pp_test_line(app->run, "info: heartbeat after %.0f seconds, %u frames", total, frame);
            do {
                next_heartbeat += HEARTBEAT_SECONDS;
            } while (next_heartbeat <= total);
        }
        if (last) {
            return true;
        }
    }
}

// Prints the third line of frame rates, over the frames that were not hidden, and what it leaves
// out. Its own line, and without "info: median", which EvidenceReport.cs reads in the first. With
// no frame timed it says so, as the line of the frames below 1 s does. A run that is told nothing
// of its activity has no hidden frame, and the line has the rates of the first.
static void report_while_active(const struct app *app, const struct frame_stats *active) {
    const double hidden_seconds = app->hidden_microseconds / 1000000.0;
    if (active->samples == 0U) {
        pp_test_line(app->run,
                     "info: while active, no frame timed; %u frames and %.1f s hidden in %u "
                     "inactive periods",
                     app->hidden_frames, hidden_seconds, app->inactive_periods);
    } else {
        pp_test_line(app->run,
                     "info: while active, median %.1f fps, 1%% low %.1f fps, %u frames timed; "
                     "%u frames and %.1f s hidden in %u inactive periods",
                     active->median_fps, active->low_fps, (unsigned)active->samples,
                     app->hidden_frames, hidden_seconds, app->inactive_periods);
    }
}

// Prints what the run did: the lines of the deterministic part, then the varying ones.
static void report_run(struct app *app, const struct frame_stats *stats,
                       const struct frame_stats *active, unsigned frames_done) {
    struct pp_test_run *run = app->run;
    if (app->options->self_check) {
        pp_test_check(run, app->self_check_passed, "the self-check pixels are as expected");
        pp_test_line(run, "d3d11_triangle: self-check = %s",
                     app->self_check_passed ? "passed" : "failed");
    }
    if (app->options->resize_width != 0U) {
        DXGI_SWAP_CHAIN_DESC description = {0};
        const HRESULT result = IDXGISwapChain_GetDesc(app->swap_chain, &description);
        const bool followed = SUCCEEDED(result) && app->resizes >= 1U &&
                              description.BufferDesc.Width == app->options->resize_width &&
                              description.BufferDesc.Height == app->options->resize_height &&
                              app->width == app->options->resize_width &&
                              app->height == app->options->resize_height;
        pp_test_check(run, followed, "the buffers followed the window");
        pp_test_line(run, "d3d11_triangle: resize = %s", followed ? "passed" : "failed");
    }
    if (app->options->frames != 0U) {
        pp_test_line(run, "d3d11_triangle: frames = %u", frames_done);
    } else {
        pp_test_line(run, "info: frames = %u", frames_done);
    }
    pp_test_line(run, "info: median %.1f fps, 1%% low %.1f fps, %u frames timed", stats->median_fps,
                 stats->low_fps, (unsigned)stats->samples);
    // Its own line: the line above is read by EvidenceReport.cs, which keeps its format.
    if (stats->short_samples == 0U) {
        pp_test_line(run, "info: below 1 s: no frame, %u frames of 1 s or more left out, %.1f s",
                     (unsigned)stats->long_frames, stats->long_seconds);
    } else {
        pp_test_line(run,
                     "info: below 1 s: 1%% low %.1f fps, %u frames timed, %u of 1 s or more "
                     "left out, %.1f s",
                     stats->short_low_fps, (unsigned)stats->short_samples,
                     (unsigned)stats->long_frames, stats->long_seconds);
    }
    report_while_active(app, active);
}

// With --hold, keeps the last frame until the harness read the layer. The harness knows the start
// of the line (tests/runtime/harness/single_child.c).
static void hold_last_frame(struct app *app) {
    if (!app->options->hold) {
        return;
    }
    pp_test_line(app->run, "info: the last frame stays until the harness read the layer");
    for (unsigned waited = 0U; waited < HOLD_MILLISECONDS; waited += HOLD_STEP_MILLISECONDS) {
        pump_messages();
        if (GetFileAttributesA("C:\\paneport-tests\\read") != INVALID_FILE_ATTRIBUTES) {
            return;
        }
        Sleep(HOLD_STEP_MILLISECONDS);
    }
    pp_test_check(app->run, false, "the harness read the layer");
}

// Creates the window, the device and every object a frame needs, runs the frames and reports.
static void run_program(struct app *app) {
    const struct options *options = app->options;
    struct frame_times times = {NULL, 0U, 0U};
    struct frame_times active_times = {NULL, 0U, 0U};
    LARGE_INTEGER frequency;
    (void)QueryPerformanceFrequency(&frequency);
    app->frequency = frequency.QuadPart;
    app->self_check_passed = true;

    bool ready = create_window(app);
    if (ready) {
        ready = create_device(app);
    }
    if (ready) {
        ready = create_target(app);
    }
    if (ready && options->self_check) {
        ready = create_staging(app);
    }
    if (ready && !options->clear_only) {
        ready = create_shaders(app);
        if (ready) {
            ready = create_geometry(app);
        }
    }
    if (ready) {
        pp_test_line(app->run, "info: window %ux%u", app->width, app->height);
    }
    if (ready && options->until_ended) {
        // The harness ends the process from here on, so the result of the checks comes first.
        (void)pp_test_finish(app->run, 0);
    }
    unsigned frames_done = 0U;
    struct frame_stats stats = {0.0, 0.0, 0U, 0.0, 0U, 0U, 0.0};
    struct frame_stats active_stats = {0.0, 0.0, 0U, 0.0, 0U, 0U, 0.0};
    if (ready && run_frames(app, &times, &active_times, &frames_done) &&
        compute_frame_stats(&times, &stats)) {
        // False when every frame was hidden; the stats then keep their zero samples.
        (void)compute_frame_stats(&active_times, &active_stats);
        report_run(app, &stats, &active_stats, frames_done);
        hold_last_frame(app);
    }
    free(active_times.values);
    free(times.values);
    release_all(app);
}

int main(int argc, char **argv) {
    struct options options = {0U, 0U, false, false, false, false, false, false, 0U, 0U};
    if (!parse_options(argc, argv, &options)) {
        return 2;
    }
    struct pp_test_run run = {"d3d11_triangle", 0U, false};
    struct app app = {.run = &run, .options = &options, .active = true};
    pp_test_line(&run, "d3d11_triangle: an %s build", PP_TEST_ARCHITECTURE);
    if (options.frames != 0U) {
        pp_test_line(&run, "d3d11_triangle: %s, %u frames, vsync %s",
                     options.clear_only ? "clear only" : "triangle", options.frames,
                     options.no_vsync ? "off" : "on");
    } else if (options.until_ended) {
        pp_test_line(&run, "d3d11_triangle: %s, until the harness ends it, vsync %s",
                     options.clear_only ? "clear only" : "triangle",
                     options.no_vsync ? "off" : "on");
    } else {
        pp_test_line(&run, "d3d11_triangle: %s, %u seconds, vsync %s",
                     options.clear_only ? "clear only" : "triangle", options.seconds,
                     options.no_vsync ? "off" : "on");
    }
    run_program(&app);
    const int code = pp_test_finish(&run, 0);
    if (app.resize_failed) {
        return EXIT_RESIZE_FAILED;
    }
    return code;
}
