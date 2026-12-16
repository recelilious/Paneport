// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// smoke.exe: the smoke program of the runtime's L6 stage (S6.0.1). In one run it uses the four
// parts that a small 2D game needs: it shows one borderless window over the primary monitor with
// a rotating Direct3D 11 triangle, plays a 440 Hz tone through WASAPI, reads gamepad slot 0
// through XInput, and prints the memory that Windows reports. The left stick changes how fast the
// triangle turns, and the A button changes its color. The arguments:
//
//   --seconds N        ends after N seconds, from 1 to 3600; the default is 60
//   --tone-seconds N   plays the tone for exactly N seconds, from 1 to 3600, which is N times the
//                      mix format's rate in frames, and then stops the stream. Without it, the tone
//                      plays until the program ends.
//   --hold             keeps the last frame, with the swap chain, until the harness made the file
//                      C:\paneport-tests\read, which says that it read the layer, and for a minute
//                      at most; before that it draws one last frame, reads it back and checks
//                      it, and it holds nothing when the window got WM_CLOSE or a frame failed
//   --pixel-constants  has the pixel shader read the color from the constant buffer, as the vertex
//                      shader does, a draw that the macOS harness loses; at the end of the frames
//                      it draws one last frame, reads it back and checks it as --hold does,
//                      without holding it, and prints a scan of the whole frame on the standard
//                      error
//
// An unknown or malformed argument prints one line on the standard error and exits with 2.
//
// The program ends its frame loop when the file C:\paneport-tests\input-done exists, which the
// harness makes once it has read what it waited for, when --seconds have passed, or when the
// window gets WM_CLOSE.
//
// The order of the main thread: the greeting, the memory report, the window, the device and the
// swap chain, the XInput library, the first frame, the tone, "input: ready", the frames, the hold,
// the end of the tone, the release of everything and the result line. The tone starts after the
// first frame, because the shader compilation is slow on some hosts and the tone must not wait
// for it with an open stream. From "input: ready" to the end of the frames, the program prints
// only the transcript of the gamepad, which every line starts with "input: ". The tone's thread
// never prints: it stores what it did, and the main thread prints it after the frames.
//
// The transcript of slot 0 has the lines of input.c and, after a changed state, what the program
// made of it: the spin level, from the left stick's x value, and the color, from the A button.
// The triangle turns by 90 + 90 * level degrees per second, counterclockwise when positive, from
// -2 to 2, so it turns at 90 degrees per second before any input.
//
// Geometry. As in d3d11_triangle.c, the triangle is equilateral in pixels, with the center of the
// window as its centroid and a circumradius of 45% of the window's shorter side, so that the
// center pixel is inside it at every angle and no corner point of the window is ever covered.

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

// The GUIDs of the headers that follow are defined in this file. The headers of Direct3D come
// before it, because dxguid holds their GUIDs.
#include <initguid.h>

#include <audioclient.h>
#include <mmdeviceapi.h>
#include <mmreg.h>

#include "memory_check.h"
#include "test_output.h"

// The clear color, in 8-bit RGB. The clear call gets it as exact UNORM values.
#define CLEAR_RED 20
#define CLEAR_GREEN 40
#define CLEAR_BLUE 90

// The colors of the triangle, in 8-bit RGB, and the one it starts with. The A button moves to the
// next one, and after the last to the first.
#define PALETTE_SIZE 4U
static const unsigned palette[PALETTE_SIZE][3] = {
    {230U, 120U, 20U},
    {40U, 200U, 90U},
    {70U, 110U, 240U},
    {240U, 220U, 60U},
};

#define DEFAULT_SECONDS 60U
#define MAX_SECONDS 3600U

// How the left stick's x value, from -32768 to 32767, gives the spin level, and the level the
// rate: the rate is SPIN_BASE + (SPIN_STEP * level) degrees per second.
#define STICK_FAST 24576
#define STICK_SLOW 8192
#define SPIN_BASE 90
#define SPIN_STEP 90
#define RADIANS_PER_DEGREE 0.017453292519943295

// The gamepad slot that the program reads, and the bit of the A button.
#define PAD_SLOT 0U
#define BUTTON_A 0x1000U

// The circumradius of the triangle as a share of the window's shorter side, and the swap chain's
// buffers.
#define TRIANGLE_RADIUS_SHARE 0.45F
#define BUFFER_COUNT 2U

// How long --hold waits for the harness, and the pause between two looks.
#define HOLD_MILLISECONDS 60000U
#define HOLD_STEP_MILLISECONDS 20U

#define TONE_HZ 440.0
#define TONE_AMPLITUDE 0.25
#define TWO_PI 6.283185307179586

// The buffer that the stream asks for, in units of 100 ns: 100 ms.
#define TONE_BUFFER_DURATION 1000000

// How long a timed tone may take beyond its own length, the wait of the tone's thread for the
// stream's event, the pause after the stream is empty, in which the device plays what it took
// last, the pause between two looks at the stream's padding, and how long the main thread waits
// for the thread after it asked it to stop.
#define EXTRA_MILLISECONDS 120000U
#define EVENT_MILLISECONDS 100U
#define TAIL_MILLISECONDS 100U
#define POLL_MILLISECONDS 5U
#define JOIN_MILLISECONDS 5000U

// The vertex shader turns the corner by the angle (z and w of the transform hold its cosine and
// sine), scales the two axes to NDC and passes the color of the constant buffer on. The pixel
// shader binds no resource and returns that color, as the one of d3d11_triangle.c binds none.
static const char shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(float2 local : POSITION) {\n"
    "    float2 turned = float2(transform.z * local.x - transform.w * local.y,\n"
    "                           transform.w * local.x + transform.z * local.y);\n"
    "    vs_output output;\n"
    "    output.position = float4(turned * transform.xy, 0.0, 1.0);\n"
    "    output.color = color;\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return input.color;\n"
    "}\n";

// The source of --pixel-constants: the same, except that the pixel shader returns the color of the
// constant buffer, so that it reads a resource as the vertex shader does.
static const char shader_source_pixel_constants[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(float2 local : POSITION) {\n"
    "    float2 turned = float2(transform.z * local.x - transform.w * local.y,\n"
    "                           transform.w * local.x + transform.z * local.y);\n"
    "    vs_output output;\n"
    "    output.position = float4(turned * transform.xy, 0.0, 1.0);\n"
    "    output.color = color;\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return color;\n"
    "}\n";

// The unit triangle that the vertex shader turns and scales, clockwise as the front face is.
static const float triangle_vertices[3][2] = {
    {0.0F, 1.0F},
    {0.8660254F, -0.5F},
    {-0.8660254F, -0.5F},
};

// What the shaders read from the constant buffer: the transform and the color.
struct frame_constants {
    float scale_x;
    float scale_y;
    float cosine;
    float sine;
    float red;
    float green;
    float blue;
    float alpha;
};

_Static_assert(sizeof(struct frame_constants) == 32U, "the constant buffer has two float4");

// XInput's types, declared here with the layout of the SDK's xinput.h, because that header is not
// part of every toolchain, as input.c does. Only XInputGetState is used.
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

typedef DWORD(WINAPI *xinput_get_state_function)(DWORD slot, struct xinput_state *state);

enum sample_kind { SAMPLE_OTHER, SAMPLE_FLOAT32, SAMPLE_INT16 };

static const GUID k_float_subtype = {
    0x00000003,
    0x0000,
    0x0010,
    {0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71},
};

struct options {
    unsigned seconds;
    unsigned tone_seconds;
    bool hold;
    bool pixel_constants;
};

// Everything the program holds apart from the tone, so that one function releases it all. The
// window procedure reaches the struct through the window's user data.
struct app {
    struct pp_test_run *run;
    const struct options *options;
    HWND window;
    bool closed;
    unsigned width;
    unsigned height;
    LONGLONG frequency;
    ID3D11Device *device;
    ID3D11DeviceContext *context;
    IDXGISwapChain *swap_chain;
    ID3D11RenderTargetView *target;
    ID3D11VertexShader *vertex_shader;
    ID3D11PixelShader *pixel_shader;
    ID3D11InputLayout *input_layout;
    ID3D11Buffer *vertex_buffer;
    ID3D11Buffer *constants;
    // The CPU-readable copy of the back buffer; made only with --hold or --pixel-constants.
    ID3D11Texture2D *staging;
    ID3D11RasterizerState *rasterizer;
    xinput_get_state_function get_state;
    // What the transcript remembers of slot 0.
    bool pad_connected;
    struct xinput_gamepad pad_last;
    // The spin level, from -2 to 2, the angle of the triangle in radians, and the palette index.
    int spin_level;
    double angle;
    unsigned color_index;
};

// The tone: a render stream of the default endpoint in its mix format, and the thread that feeds
// it. The thread writes the fields under "results" and the main thread reads them after it joined
// the thread; the thread prints nothing.
struct tone {
    IAudioClient *client;
    IAudioRenderClient *renderer;
    WAVEFORMATEX *format;
    HANDLE event;
    HANDLE stop;
    HANDLE thread;
    bool com_ready;
    UINT32 frames;
    // The frames to write, which is UINT64_MAX for a tone that plays until it is stopped, and the
    // tick count after which the thread gives up.
    uint64_t total;
    ULONGLONG deadline;
    // Results.
    uint64_t written;
    const char *failure;
};

// ---- Arguments ------------------------------------------------------------------------------

static bool bad_argument(const char *problem, const char *argument) {
    (void)fprintf(stderr, "smoke: %s: %s\n", problem, argument);
    return false;
}

// The number of seconds that text spells, or 0 when it is none from 1 to MAX_SECONDS.
static unsigned seconds_of(const char *text) {
    char *end = NULL;
    const unsigned long value = strtoul(text, &end, 10);
    if (end == text || *end != '\0' || value < 1UL || value > MAX_SECONDS) {
        return 0U;
    }
    return (unsigned)value;
}

// Reads the number after --seconds or --tone-seconds, at argv[*index], and moves the index past
// it.
static bool read_seconds_option(int argc, char *const *argv, int *index, struct options *options) {
    const char *name = argv[*index];
    if (*index + 1 >= argc) {
        return bad_argument("missing number after", name);
    }
    const unsigned seconds = seconds_of(argv[*index + 1]);
    if (seconds == 0U) {
        return bad_argument("not a number from 1 to 3600", argv[*index + 1]);
    }
    if (strcmp(name, "--seconds") == 0) {
        options->seconds = seconds;
    } else {
        options->tone_seconds = seconds;
    }
    (*index)++;
    return true;
}

// Fills the options from the arguments. An unknown or malformed argument prints one line on the
// standard error and gives false; main then exits with 2.
static bool parse_options(int argc, char *const *argv, struct options *options) {
    for (int index = 1; index < argc; index++) {
        const char *argument = argv[index];
        if (strcmp(argument, "--seconds") == 0 || strcmp(argument, "--tone-seconds") == 0) {
            if (!read_seconds_option(argc, argv, &index, options)) {
                return false;
            }
        } else if (strcmp(argument, "--hold") == 0) {
            options->hold = true;
        } else if (strcmp(argument, "--pixel-constants") == 0) {
            options->pixel_constants = true;
        } else {
            return bad_argument("unknown argument", argument);
        }
    }
    return true;
}

// ---- Failures and clean-up ------------------------------------------------------------------

// Names the failed call and its HRESULT on the standard error, and the reason that the device
// was removed, if it was. Counts the failure for the result line.
static void report_failure(struct app *app, const char *call, HRESULT result) {
    (void)fprintf(stderr, "smoke: %s failed, HRESULT 0x%08lX\n", call, (unsigned long)result);
    if (app->device != NULL) {
        const HRESULT reason = ID3D11Device_GetDeviceRemovedReason(app->device);
        if (reason != S_OK) {
            (void)fprintf(stderr, "smoke: GetDeviceRemovedReason gives HRESULT 0x%08lX\n",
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
    RELEASE(app->staging);
    RELEASE(app->constants);
    RELEASE(app->vertex_buffer);
    RELEASE(app->input_layout);
    RELEASE(app->pixel_shader);
    RELEASE(app->vertex_shader);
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
        .lpszClassName = L"PaneportSmoke",
    };
    if (RegisterClassW(&window_class) == 0) {
        report_failure(app, "RegisterClassW", HRESULT_FROM_WIN32(GetLastError()));
        return false;
    }
    app->window =
        CreateWindowExW(0U, window_class.lpszClassName, L"Paneport smoke test",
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

// Creates the device at feature level 11_0 and the flip-model swap chain, and checks the level.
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
        .BufferCount = BUFFER_COUNT,
        .OutputWindow = app->window,
        .Windowed = TRUE,
        .SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD,
    };
    if (!succeeded(app, "D3D11CreateDeviceAndSwapChain",
                   D3D11CreateDeviceAndSwapChain(
                       NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0U, levels, 1U, D3D11_SDK_VERSION,
                       &description, &app->swap_chain, &app->device, &achieved, &app->context))) {
        return false;
    }
    return pp_test_check(app->run, achieved == D3D_FEATURE_LEVEL_11_0,
                         "the device has feature level 11_0");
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

// Compiles one entry point of the shader source. A compiler message goes to the standard error.
static bool compile_shader(struct app *app, const char *entry, const char *target,
                           ID3D10Blob **code) {
    ID3D10Blob *messages = NULL;
    const char *source = shader_source;
    size_t length = sizeof shader_source - 1U;
    if (app->options->pixel_constants) {
        source = shader_source_pixel_constants;
        length = sizeof shader_source_pixel_constants - 1U;
    }
    const HRESULT result = D3DCompile(source, length, NULL, NULL, NULL, entry, target,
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
        .ByteWidth = sizeof(struct frame_constants),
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

// The constants of one frame: the size of the triangle on each axis, the angle's cosine and sine,
// and the color of the palette, as the geometry in the file header describes.
static struct frame_constants make_constants(const struct app *app) {
    const float width = (float)app->width;
    const float height = (float)app->height;
    const float shorter = fminf(width, height);
    const float scale = 2.0F * TRIANGLE_RADIUS_SHARE * shorter;
    const unsigned *color = palette[app->color_index];
    return (struct frame_constants){
        .scale_x = scale / width,
        .scale_y = scale / height,
        .cosine = cosf((float)app->angle),
        .sine = sinf((float)app->angle),
        .red = (float)color[0] / 255.0F,
        .green = (float)color[1] / 255.0F,
        .blue = (float)color[2] / 255.0F,
        .alpha = 1.0F,
    };
}

static void draw_triangle(struct app *app) {
    const struct frame_constants constants = make_constants(app);
    const D3D11_VIEWPORT viewport = {
        .Width = (float)app->width,
        .Height = (float)app->height,
        .MaxDepth = 1.0F,
    };
    const UINT stride = sizeof triangle_vertices[0];
    const UINT offset = 0U;
    ID3D11DeviceContext *context = app->context;
    ID3D11DeviceContext_UpdateSubresource(context, (ID3D11Resource *)app->constants, 0U, NULL,
                                          &constants, 0U, 0U);
    ID3D11DeviceContext_IASetInputLayout(context, app->input_layout);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &app->vertex_buffer, &stride, &offset);
    ID3D11DeviceContext_VSSetShader(context, app->vertex_shader, NULL, 0U);
    ID3D11DeviceContext_VSSetConstantBuffers(context, 0U, 1U, &app->constants);
    ID3D11DeviceContext_PSSetShader(context, app->pixel_shader, NULL, 0U);
    if (app->options->pixel_constants) {
        ID3D11DeviceContext_PSSetConstantBuffers(context, 0U, 1U, &app->constants);
    }
    ID3D11DeviceContext_RSSetState(context, app->rasterizer);
    ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
    ID3D11DeviceContext_Draw(context, 3U, 0U);
}

// A texture that the CPU reads, of the size and format of the back buffer.
static bool create_staging(struct app *app) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = app->width,
        .Height = app->height,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_B8G8R8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_STAGING,
        .CPUAccessFlags = D3D11_CPU_ACCESS_READ,
    };
    return succeeded(app, "ID3D11Device::CreateTexture2D (staging)",
                     ID3D11Device_CreateTexture2D(app->device, &description, NULL, &app->staging));
}

// Compares one pixel of the mapped copy, a B8G8R8A8 row after row, with the expected color. The
// alpha byte is not compared, because the window has no alpha.
static bool pixel_matches(const D3D11_MAPPED_SUBRESOURCE *mapped, unsigned x, unsigned y,
                          const unsigned *expected, const char *name) {
    const uint8_t *pixel =
        (const uint8_t *)mapped->pData + ((size_t)y * mapped->RowPitch) + ((size_t)x * 4U);
    if (pixel[2] == expected[0] && pixel[1] == expected[1] && pixel[0] == expected[2]) {
        return true;
    }
    (void)fprintf(stderr, "smoke: last frame: %s pixel (%u, %u) is %u %u %u, not %u %u %u\n", name,
                  x, y, (unsigned)pixel[2], (unsigned)pixel[1], (unsigned)pixel[0], expected[0],
                  expected[1], expected[2]);
    return false;
}

// Checks the center against the triangle's color and the four corners against the clear color.
static bool check_pixels(const struct app *app, const D3D11_MAPPED_SUBRESOURCE *mapped) {
    static const unsigned clear[3] = {CLEAR_RED, CLEAR_GREEN, CLEAR_BLUE};
    const unsigned right = app->width - 1U;
    const unsigned bottom = app->height - 1U;
    bool passed = pixel_matches(mapped, app->width / 2U, app->height / 2U,
                                palette[app->color_index], "center");
    const unsigned corner_x[4] = {0U, right, 0U, right};
    const unsigned corner_y[4] = {0U, 0U, bottom, bottom};
    for (unsigned index = 0U; index < 4U; index++) {
        if (!pixel_matches(mapped, corner_x[index], corner_y[index], clear, "corner")) {
            passed = false;
        }
    }
    return passed;
}

// What the full-frame scan of --pixel-constants found.
struct frame_scan {
    unsigned count;
    unsigned x0;
    unsigned y0;
    unsigned x1;
    unsigned y1;
    unsigned first_x;
    unsigned first_y;
    unsigned first[3];
    unsigned center[3];
};

// The pixel of the mapped copy at (x, y), as B, G, R, A bytes.
static const uint8_t *pixel_at(const D3D11_MAPPED_SUBRESOURCE *mapped, unsigned x, unsigned y) {
    return (const uint8_t *)mapped->pData + ((size_t)y * mapped->RowPitch) + ((size_t)x * 4U);
}

// True when the pixel is not the clear color.
static bool differs_from_clear(const uint8_t *pixel) {
    if (pixel[2] != CLEAR_RED) {
        return true;
    }
    if (pixel[1] != CLEAR_GREEN) {
        return true;
    }
    return pixel[0] != CLEAR_BLUE;
}

// Counts a differing pixel and widens the box. The scan goes row after row, so the first
// differing pixel is the first one counted, and the rows only grow.
static void note_difference(struct frame_scan *scan, const uint8_t *pixel, unsigned x, unsigned y) {
    if (scan->count == 0U) {
        scan->x0 = x;
        scan->y0 = y;
        scan->x1 = x;
        scan->first_x = x;
        scan->first_y = y;
        scan->first[0] = pixel[2];
        scan->first[1] = pixel[1];
        scan->first[2] = pixel[0];
    } else {
        if (x < scan->x0) {
            scan->x0 = x;
        }
        if (x > scan->x1) {
            scan->x1 = x;
        }
    }
    scan->y1 = y;
    scan->count++;
}

// Scans every pixel of the mapped copy against the clear color.
static struct frame_scan scan_frame(const struct app *app, const D3D11_MAPPED_SUBRESOURCE *mapped) {
    struct frame_scan scan = {0};
    for (unsigned y = 0U; y < app->height; y++) {
        for (unsigned x = 0U; x < app->width; x++) {
            const uint8_t *pixel = pixel_at(mapped, x, y);
            if (differs_from_clear(pixel)) {
                note_difference(&scan, pixel, x, y);
            }
        }
    }
    const uint8_t *center = pixel_at(mapped, app->width / 2U, app->height / 2U);
    scan.center[0] = center[2];
    scan.center[1] = center[1];
    scan.center[2] = center[0];
    return scan;
}

// Scans the whole frame and prints one line with what it found. It changes no verdict.
static void report_frame_scan(const struct app *app, const D3D11_MAPPED_SUBRESOURCE *mapped) {
    const struct frame_scan scan = scan_frame(app, mapped);
    if (scan.count == 0U) {
        (void)fprintf(stderr,
                      "smoke: scan: no pixel differs from the clear color, center %u %u %u\n",
                      scan.center[0], scan.center[1], scan.center[2]);
        return;
    }
    (void)fprintf(stderr,
                  "smoke: scan: %u pixels differ from the clear color, box (%u, %u)-(%u, %u), "
                  "center %u %u %u, first %u %u %u at (%u, %u)\n",
                  scan.count, scan.x0, scan.y0, scan.x1, scan.y1, scan.center[0], scan.center[1],
                  scan.center[2], scan.first[0], scan.first[1], scan.first[2], scan.first_x,
                  scan.first_y);
}

// Copies the back buffer, as drawn and not yet presented, to the staging texture, and checks it.
// The frame is read before its Present, like the --self-check of d3d11_triangle.c, so that the
// frame that the harness reads is complete. False only when an API call failed; a mismatch fails a
// check.
static bool read_back_last_frame(struct app *app) {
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
    const bool passed = check_pixels(app, &mapped);
    if (app->options->pixel_constants) {
        report_frame_scan(app, &mapped);
    }
    ID3D11DeviceContext_Unmap(app->context, (ID3D11Resource *)app->staging, 0U);
    (void)pp_test_check(app->run, passed, "the last frame shows the triangle in its color");
    return true;
}

// Clears, draws and presents one frame with a sync interval of 1. The last frame of --hold or
// --pixel-constants is read back before its Present, as the --self-check of d3d11_triangle.c does,
// so that the frame that the harness reads is complete; after the Present a flip-model back buffer
// holds nothing defined.
static bool render_frame(struct app *app, bool last) {
    static const float clear_color[4] = {
        (float)CLEAR_RED / 255.0F,
        (float)CLEAR_GREEN / 255.0F,
        (float)CLEAR_BLUE / 255.0F,
        1.0F,
    };
    ID3D11DeviceContext_OMSetRenderTargets(app->context, 1U, &app->target, NULL);
    ID3D11DeviceContext_ClearRenderTargetView(app->context, app->target, clear_color);
    draw_triangle(app);
    if (last && !read_back_last_frame(app)) {
        return false;
    }
    return succeeded(app, "IDXGISwapChain::Present",
                     IDXGISwapChain_Present(app->swap_chain, 1U, 0U));
}

// ---- Gamepad --------------------------------------------------------------------------------

// Loads the library and finds the function. A library that is missing, or lacks the function, is
// a failed check, and the program then runs without a gamepad.
static void load_xinput(struct app *app) {
    HMODULE library = LoadLibraryA("xinput1_4.dll");
    if (!pp_test_check(app->run, library != NULL, "the XInput library loads")) {
        return;
    }
    app->get_state =
        (xinput_get_state_function)(void (*)(void))GetProcAddress(library, "XInputGetState");
    (void)pp_test_check(app->run, app->get_state != NULL, "the library exports XInputGetState");
}

static bool same_state(const struct xinput_gamepad *left, const struct xinput_gamepad *right) {
    if (left->buttons != right->buttons || left->left_trigger != right->left_trigger ||
        left->right_trigger != right->right_trigger) {
        return false;
    }
    if (left->left_x != right->left_x || left->left_y != right->left_y ||
        left->right_x != right->right_x || left->right_y != right->right_y) {
        return false;
    }
    return true;
}

// The spin level of the left stick's x value.
static int spin_level_of(int left_x) {
    if (left_x >= STICK_FAST) {
        return 2;
    }
    if (left_x >= STICK_SLOW) {
        return 1;
    }
    if (left_x > -STICK_SLOW) {
        return 0;
    }
    if (left_x > -STICK_FAST) {
        return -1;
    }
    return -2;
}

// The rate of a level, in degrees per second.
static int spin_rate_of(int level) { return SPIN_BASE + (SPIN_STEP * level); }

// Prints a changed state of the slot, then, in the same poll, a changed spin level and a press of
// the A button with the color that it chose.
static void report_pad_change(struct app *app, const struct xinput_gamepad *pad) {
    struct pp_test_run *run = app->run;
    const bool was_down = (app->pad_last.buttons & BUTTON_A) != 0U;
    const bool is_down = (pad->buttons & BUTTON_A) != 0U;
    app->pad_last = *pad;
    pp_test_line(run, "input: pad %u buttons=%04x lt=%u rt=%u lx=%d ly=%d rx=%d ry=%d", PAD_SLOT,
                 (unsigned)pad->buttons, (unsigned)pad->left_trigger, (unsigned)pad->right_trigger,
                 (int)pad->left_x, (int)pad->left_y, (int)pad->right_x, (int)pad->right_y);
    const int level = spin_level_of((int)pad->left_x);
    if (level != app->spin_level) {
        app->spin_level = level;
        pp_test_line(run, "input: spin %d degrees per second", spin_rate_of(level));
    }
    if (is_down && !was_down) {
        app->color_index = (app->color_index + 1U) % PALETTE_SIZE;
        const unsigned *color = palette[app->color_index];
        pp_test_line(run, "input: color %u = %u %u %u", app->color_index, color[0], color[1],
                     color[2]);
    }
}

// Reads slot 0 and prints what changed since the last poll. A slot that is not connected is read
// too, which is how a connection is noticed. A new connection starts from the neutral state, so
// that its first state prints only when it is not neutral.
static void poll_pad(struct app *app) {
    if (app->get_state == NULL) {
        return;
    }
    struct xinput_state state = {0};
    if (app->get_state(PAD_SLOT, &state) != ERROR_SUCCESS) {
        if (app->pad_connected) {
            app->pad_connected = false;
            app->pad_last = (struct xinput_gamepad){0};
            pp_test_line(app->run, "input: pad %u gone", PAD_SLOT);
        }
        return;
    }
    if (!app->pad_connected) {
        app->pad_connected = true;
        app->pad_last = (struct xinput_gamepad){0};
        pp_test_line(app->run, "input: pad %u connected", PAD_SLOT);
    }
    if (!same_state(&app->pad_last, &state.gamepad)) {
        report_pad_change(app, &state.gamepad);
    }
}

// ---- Frames ---------------------------------------------------------------------------------

static LONGLONG now_ticks(void) {
    LARGE_INTEGER now;
    (void)QueryPerformanceCounter(&now);
    return now.QuadPart;
}

static bool is_done(void) {
    return GetFileAttributesA("C:\\paneport-tests\\input-done") != INVALID_FILE_ATTRIBUTES;
}

// Turns the triangle by the rate of the spin level for the seconds that a frame took.
static void turn_triangle(struct app *app, double seconds) {
    const double degrees = (double)spin_rate_of(app->spin_level) * seconds;
    app->angle = fmod(app->angle + (degrees * RADIANS_PER_DEGREE), TWO_PI);
}

// Draws frames until the file exists, the time is over or the window is closed, or a call failed.
// Each frame polls the gamepad first, so that a state takes effect in the frame after it. Gives
// true when the loop ended by the file or the time, and false after a close or a failed frame.
static bool run_frames(struct app *app) {
    const LONGLONG start = now_ticks();
    const double limit = (double)app->options->seconds;
    const double frequency = (double)app->frequency;
    LONGLONG previous = start;
    for (;;) {
        pump_messages();
        const LONGLONG now = now_ticks();
        if (app->closed) {
            return false;
        }
        if (((double)(now - start) / frequency) >= limit || is_done()) {
            return true;
        }
        poll_pad(app);
        turn_triangle(app, (double)(now - previous) / frequency);
        previous = now;
        if (!render_frame(app, false)) {
            return false;
        }
    }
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
    (void)pp_test_check(app->run, false, "the harness read the layer");
}

// ---- Tone -----------------------------------------------------------------------------------

// What a sample of the mix format is.
static enum sample_kind kind_of(const WAVEFORMATEX *format) {
    bool floating = format->wFormatTag == WAVE_FORMAT_IEEE_FLOAT;
    bool integer = format->wFormatTag == WAVE_FORMAT_PCM;
    if (format->wFormatTag == WAVE_FORMAT_EXTENSIBLE &&
        format->cbSize >= sizeof(WAVEFORMATEXTENSIBLE) - sizeof(WAVEFORMATEX)) {
        const WAVEFORMATEXTENSIBLE *extensible = (const WAVEFORMATEXTENSIBLE *)(const void *)format;
        floating = memcmp(&extensible->SubFormat, &k_float_subtype, sizeof(GUID)) == 0;
        if (floating) {
            integer = false;
        } else {
            integer = true;
        }
    }
    if (floating && format->wBitsPerSample == 32U) {
        return SAMPLE_FLOAT32;
    }
    if (integer && format->wBitsPerSample == 16U) {
        return SAMPLE_INT16;
    }
    return SAMPLE_OTHER;
}

// The tone's value at a frame, from -TONE_AMPLITUDE to TONE_AMPLITUDE.
static double tone_value(uint64_t frame, uint32_t rate) {
    return TONE_AMPLITUDE * sin(TWO_PI * TONE_HZ * (double)frame / (double)rate);
}

// Writes count frames of the tone from frame first on into the buffer, in the format's kind of
// samples.
static void fill(void *buffer, const WAVEFORMATEX *format, uint64_t first, uint32_t count) {
    const uint32_t channels = format->nChannels;
    const enum sample_kind kind = kind_of(format);
    for (uint32_t frame = 0U; frame < count; frame++) {
        const uint64_t position = first + frame;
        for (uint32_t channel = 0U; channel < channels; channel++) {
            const size_t index = ((size_t)frame * channels) + channel;
            if (kind == SAMPLE_FLOAT32) {
                ((float *)buffer)[index] = (float)tone_value(position, format->nSamplesPerSec);
            } else {
                ((int16_t *)buffer)[index] =
                    (int16_t)(tone_value(position, format->nSamplesPerSec) * 32767.0);
            }
        }
    }
}

// Writes as many of the frames from the written ones on as the buffer takes now. False when a
// call failed.
static bool feed(struct tone *tone) {
    UINT32 padding = 0U;
    if (FAILED(IAudioClient_GetCurrentPadding(tone->client, &padding))) {
        return false;
    }
    const uint64_t room = tone->frames - padding;
    const uint64_t left = tone->total - tone->written;
    const UINT32 count = (UINT32)(room < left ? room : left);
    if (count == 0U) {
        return true;
    }
    BYTE *buffer = NULL;
    if (FAILED(IAudioRenderClient_GetBuffer(tone->renderer, count, &buffer))) {
        return false;
    }
    fill(buffer, tone->format, tone->written, count);
    if (FAILED(IAudioRenderClient_ReleaseBuffer(tone->renderer, count, 0U))) {
        return false;
    }
    tone->written += count;
    return true;
}

// Waits until the device took every frame of the stream's buffer.
static bool drain(const struct tone *tone) {
    for (;;) {
        UINT32 padding = 0U;
        if (FAILED(IAudioClient_GetCurrentPadding(tone->client, &padding))) {
            return false;
        }
        if (padding == 0U) {
            return true;
        }
        if (GetTickCount64() >= tone->deadline) {
            return false;
        }
        Sleep(POLL_MILLISECONDS);
    }
}

// Feeds the stream each time that it asks, until every frame is written, the stop event is set or
// the deadline has passed. Gives what failed, or NULL.
static const char *feed_until_done(struct tone *tone) {
    const HANDLE waits[2] = {tone->event, tone->stop};
    while (tone->written < tone->total && GetTickCount64() < tone->deadline) {
        if (WaitForMultipleObjects(2U, waits, FALSE, EVENT_MILLISECONDS) == WAIT_OBJECT_0 + 1U) {
            return NULL;
        }
        if (!feed(tone)) {
            return "the stream takes every write";
        }
    }
    return NULL;
}

// The tone's thread: fills the buffer before the stream starts, so that it starts without a gap,
// feeds the stream, and for a timed tone waits until the device took the last frame.
static DWORD WINAPI tone_thread(LPVOID parameter) {
    struct tone *tone = parameter;
    if (!feed(tone)) {
        tone->failure = "the first frames are written";
        return 0U;
    }
    if (FAILED(IAudioClient_Start(tone->client))) {
        tone->failure = "the stream starts";
        return 0U;
    }
    tone->failure = feed_until_done(tone);
    if (tone->failure == NULL && tone->written >= tone->total) {
        if (drain(tone)) {
            Sleep(TAIL_MILLISECONDS);
        } else {
            tone->failure = "the device takes every frame";
        }
    }
    if (FAILED(IAudioClient_Stop(tone->client)) && tone->failure == NULL) {
        tone->failure = "the stream stops";
    }
    return 0U;
}

// Activates an audio client on the default render endpoint.
static bool activate_client(struct pp_test_run *run, struct tone *tone) {
    IMMDeviceEnumerator *enumerator = NULL;
    IMMDevice *device = NULL;
    bool activated =
        pp_test_check(run,
                      SUCCEEDED(CoCreateInstance(&CLSID_MMDeviceEnumerator, NULL, CLSCTX_ALL,
                                                 &IID_IMMDeviceEnumerator, (void **)&enumerator)),
                      "the device enumerator is created");
    if (activated) {
        activated = pp_test_check(run,
                                  SUCCEEDED(IMMDeviceEnumerator_GetDefaultAudioEndpoint(
                                      enumerator, eRender, eConsole, &device)),
                                  "there is a default render endpoint");
    }
    if (activated) {
        activated =
            pp_test_check(run,
                          SUCCEEDED(IMMDevice_Activate(device, &IID_IAudioClient, CLSCTX_ALL, NULL,
                                                       (void **)&tone->client)),
                          "the endpoint activates an audio client");
    }
    if (device != NULL) {
        (void)IMMDevice_Release(device);
    }
    if (enumerator != NULL) {
        (void)IMMDeviceEnumerator_Release(enumerator);
    }
    return activated;
}

// Prints the mix format and initializes the client, event-driven, in shared mode.
static bool prepare_stream(struct pp_test_run *run, struct tone *tone) {
    if (!pp_test_check(run, SUCCEEDED(IAudioClient_GetMixFormat(tone->client, &tone->format)),
                       "the audio client has a mix format")) {
        return false;
    }
    const enum sample_kind kind = kind_of(tone->format);
    const char *name = kind == SAMPLE_FLOAT32 ? "float" : "integer";
    pp_test_line(run, "audio: mix format = %lu Hz, %u channels, %u-bit %s",
                 (unsigned long)tone->format->nSamplesPerSec, (unsigned)tone->format->nChannels,
                 (unsigned)tone->format->wBitsPerSample, name);
    if (!pp_test_check(run, kind != SAMPLE_OTHER,
                       "the mix format holds the samples of this program") ||
        !pp_test_check(
            run,
            SUCCEEDED(IAudioClient_Initialize(tone->client, AUDCLNT_SHAREMODE_SHARED,
                                              AUDCLNT_STREAMFLAGS_EVENTCALLBACK,
                                              TONE_BUFFER_DURATION, 0, tone->format, NULL)),
            "the shared stream initializes")) {
        return false;
    }
    tone->event = CreateEventW(NULL, FALSE, FALSE, NULL);
    if (!pp_test_check(run, tone->event != NULL, "the stream's event is created") ||
        !pp_test_check(run, SUCCEEDED(IAudioClient_SetEventHandle(tone->client, tone->event)),
                       "the stream takes an event")) {
        return false;
    }
    if (!pp_test_check(run, SUCCEEDED(IAudioClient_GetBufferSize(tone->client, &tone->frames)),
                       "the stream has a buffer")) {
        return false;
    }
    return pp_test_check(run,
                         SUCCEEDED(IAudioClient_GetService(tone->client, &IID_IAudioRenderClient,
                                                           (void **)&tone->renderer)),
                         "the stream has a render client");
}

// Starts COM and opens the stream. False after a failed check, which has printed its line.
static bool open_tone(struct pp_test_run *run, struct tone *tone) {
    tone->stop = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (!pp_test_check(run, tone->stop != NULL, "the tone's stop event is created")) {
        return false;
    }
    tone->com_ready = SUCCEEDED(CoInitializeEx(NULL, COINIT_MULTITHREADED));
    if (!pp_test_check(run, tone->com_ready, "CoInitializeEx works") ||
        !activate_client(run, tone)) {
        return false;
    }
    return prepare_stream(run, tone);
}

// Opens the stream and starts the thread that plays the tone: for the seconds of --tone-seconds,
// or until it is stopped.
static void start_tone(struct app *app, struct tone *tone) {
    struct pp_test_run *run = app->run;
    if (!open_tone(run, tone)) {
        return;
    }
    const uint64_t rate = tone->format->nSamplesPerSec;
    const unsigned seconds = app->options->tone_seconds;
    tone->total = UINT64_MAX;
    tone->deadline = UINT64_MAX;
    if (seconds != 0U) {
        tone->total = rate * seconds;
        tone->deadline = GetTickCount64() + ((ULONGLONG)seconds * 1000U) + EXTRA_MILLISECONDS;
    }
    tone->thread = CreateThread(NULL, 0U, tone_thread, tone, 0U, NULL);
    (void)pp_test_check(run, tone->thread != NULL, "the tone's thread is created");
}

static void close_tone(struct tone *tone) {
    if (tone->renderer != NULL) {
        (void)IAudioRenderClient_Release(tone->renderer);
    }
    if (tone->client != NULL) {
        (void)IAudioClient_Release(tone->client);
    }
    CoTaskMemFree(tone->format);
    if (tone->event != NULL) {
        (void)CloseHandle(tone->event);
    }
    if (tone->stop != NULL) {
        (void)CloseHandle(tone->stop);
    }
    if (tone->thread != NULL) {
        (void)CloseHandle(tone->thread);
    }
}

// Ends the tone: asks a steady one to stop, waits for the thread, prints what it did and
// releases the stream. A thread that does not end is left alone, with its stream, to the end of
// the process. Gives false for such a thread, and true otherwise.
static bool finish_tone(struct app *app, struct tone *tone) {
    struct pp_test_run *run = app->run;
    if (tone->thread == NULL) {
        close_tone(tone);
        return true;
    }
    const unsigned seconds = app->options->tone_seconds;
    DWORD wait = JOIN_MILLISECONDS;
    if (seconds != 0U) {
        wait += (seconds * 1000U) + EXTRA_MILLISECONDS;
    } else {
        (void)SetEvent(tone->stop);
    }
    if (!pp_test_check(run, WaitForSingleObject(tone->thread, wait) == WAIT_OBJECT_0,
                       "the tone's thread ends")) {
        return false;
    }
    if (tone->failure != NULL) {
        (void)pp_test_check(run, false, tone->failure);
    }
    if (seconds != 0U) {
        const uint64_t rate = tone->format->nSamplesPerSec;
        (void)pp_test_check(run, tone->written == rate * seconds,
                            "every frame of the tone is written");
        pp_test_line(run, "audio: wrote %llu frames of the tone",
                     (unsigned long long)tone->written);
    } else {
        pp_test_line(run, "info: wrote %llu frames of the tone", (unsigned long long)tone->written);
    }
    close_tone(tone);
    return true;
}

// True when the program draws one last frame and checks it: with --hold, which then holds it, and
// with --pixel-constants, which holds nothing.
static bool checks_last_frame(const struct options *options) {
    if (options->hold) {
        return true;
    }
    return options->pixel_constants;
}

// ---- The run --------------------------------------------------------------------------------

// Runs the parts that need the window and the device: the first frame, the tone, the frames and
// the hold, and the end of the tone.
static void run_session(struct app *app, struct tone *tone) {
    pp_test_line(app->run, "smoke: window %ux%u, Direct3D feature level 11_0", app->width,
                 app->height);
    load_xinput(app);
    if (render_frame(app, false)) {
        start_tone(app, tone);
        pp_test_line(app->run, "input: ready");
        if (run_frames(app) && checks_last_frame(app->options) && render_frame(app, true)) {
            hold_last_frame(app);
        }
    }
}

static void run_program(struct app *app, struct tone *tone) {
    LARGE_INTEGER frequency;
    (void)QueryPerformanceFrequency(&frequency);
    app->frequency = frequency.QuadPart;
    bool ready = create_window(app);
    if (ready) {
        ready = create_device(app);
    }
    if (ready) {
        ready = create_target(app);
    }
    if (ready && checks_last_frame(app->options)) {
        ready = create_staging(app);
    }
    if (ready) {
        ready = create_shaders(app);
    }
    if (ready) {
        ready = create_geometry(app);
    }
    if (ready) {
        run_session(app, tone);
    }
    const bool tone_ended = finish_tone(app, tone);
    release_all(app);
    // A thread that did not end may still be inside IAudioClient calls, which need COM.
    if (tone->com_ready && tone_ended) {
        CoUninitialize();
    }
}

int main(int argc, char **argv) {
    struct options options = {DEFAULT_SECONDS, 0U, false, false};
    if (!parse_options(argc, argv, &options)) {
        return 2;
    }
    struct pp_test_run run = {"smoke", 0U, false};
    struct app app = {.run = &run, .options = &options};
    struct tone tone = {.client = NULL};
    pp_test_line(&run, "smoke: an %s build", PP_TEST_ARCHITECTURE);
    (void)pp_memory_report(&run, "memory");
    run_program(&app, &tone);
    return pp_test_finish(&run, 0);
}
