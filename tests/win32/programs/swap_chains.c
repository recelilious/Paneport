// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// swap_chains.exe: the ways in which an engine makes and uses its swap chain when it does not call
// D3D11CreateDeviceAndSwapChain. It makes a Direct3D 11 device, shows a window with a client area
// of 320 x 180, clears the back buffer to colors that it reads back before it presents, and checks
// what DXGI answers. The arguments name rows; without one made, waitable, presents, sizes, flags
// and device run.
//
//   made        CreateSwapChainForHwnd and IDXGIFactory::CreateSwapChain with both flip effects,
//               two and three buffers, four formats and an sRGB view, and what the chain gives back
//   waitable    a chain with a frame latency waitable object that each frame waits for, and the
//               frame latency of the device for a chain without one
//   presents    sync intervals, Present1, the test present, tearing, the present count and the
//               frame statistics
//   sizes       ResizeBuffers with other sizes, formats and counts of buffers
//   flags       ResizeBuffers with other flags: it keeps new ones, and it refuses to add or take
//               the frame latency object or tearing, which a chain keeps for its life
//   strict      what ResizeBuffers holds to on Windows: it is refused while the program holds a
//               buffer or a view of one. Only when named: DXMT does not refuse it
//               (docs/design/graphics-dxmt.md section 7)
//   target      ResizeTarget in a window. Only when named: Windows activates the window, which
//               takes the focus
//   device      the factories, adapters, device and context interfaces and features that an engine
//               asks for
//   fullscreen  SetFullscreenState and the display modes. Only when named: it takes the display
//   borderless  a window without a frame over the whole monitor. Only when named: it covers the
//               screen
//
//   --warp      uses Microsoft's software device
//
// Each row prints a line before it runs, so that a crash names it, and one with its verdict. Lines
// that start with "info: " differ from machine to machine; there is the same number of them on
// every one.

#include <math.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11_1.h>
#include <d3d11_4.h>
#include <dxgi1_6.h>

#include "d3d11_quads.h"
#include "test_output.h"

// The client area of the window.
#define WIDTH 320U
#define HEIGHT 180U

// The frames of a chain that is only tried, and of the waitable one before and after its resize.
#define FRAMES 4U
#define WAITED_FRAMES 60U
#define WAITED_AFTER_RESIZE 5U

// How long a frame may wait for the waitable object.
#define WAIT_LIMIT_MILLISECONDS 1000U

// The default frame latency of a device, as Microsoft documents it.
#define DEVICE_LATENCY 3U

// How far a channel that is read back may be from the wanted value: a rounded UNORM of 8 bits.
#define CHANNEL_TOLERANCE (1.5F / 255.0F)

#define CHANNELS 4U
#define PIXEL_BYTES_MAX 8U

// DXGI_PRESENT_TEST. The macro of llvm-mingw's dxgi.h ends in a suffix that clang-tidy refuses,
// with no line that a comment could name.
#define TEST_PRESENT 0x1U

// An index that no list of adapters reaches.
#define PAST_THE_ADAPTERS 64U

// The two clear colors that the frames take in turn, so that a frame that was not cleared shows.
static const float clear_colors[2][CHANNELS] = {
    {0.2F, 0.4F, 0.6F, 1.0F},
    {0.6F, 0.2F, 0.4F, 1.0F},
};

// How a swap chain is asked for.
struct chain_kind {
    const char *name;
    // Through IDXGIFactory::CreateSwapChain in place of CreateSwapChainForHwnd.
    bool older_call;
    DXGI_SWAP_EFFECT effect;
    UINT buffers;
    DXGI_FORMAT format;
    // The format of the render target view, or unknown for the buffer's own.
    DXGI_FORMAT view_format;
    UINT flags;
};

// A swap chain with the view of its first buffer, which is kept from frame to frame.
struct chain {
    IDXGISwapChain1 *swap;
    ID3D11RenderTargetView *target;
    DXGI_FORMAT view_format;
    unsigned frames;
};

struct client {
    unsigned width;
    unsigned height;
};

// What all rows use.
struct chains {
    struct pp_test_run *run;
    struct pp_quads_gpu gpu;
    IDXGIFactory2 *factory;
    HWND window;
    const char *row;
};

// What the last WM_SIZE said, and how many came.
static struct client g_sized;
static unsigned g_size_messages;

// ---- Checks ---------------------------------------------------------------------------------

// Counts a failure unless passed, and names the row, the place and what had to be true.
static bool expect(struct chains *chains, bool passed, const char *place, const char *what) {
    if (!passed) {
        char line[256];
        (void)snprintf(line, sizeof line, "%s: %s: %s", chains->row, place, what);
        (void)pp_test_check(chains->run, false, line);
    }
    return passed;
}

static bool expect_number(struct chains *chains, const char *place, const char *what,
                          uint64_t value, uint64_t wanted) {
    char line[160];
    (void)snprintf(line, sizeof line, "%s is %llu, not %llu", what, (unsigned long long)value,
                   (unsigned long long)wanted);
    return expect(chains, value == wanted, place, line);
}

static bool expect_result(struct chains *chains, const char *place, const char *call,
                          HRESULT result, HRESULT wanted) {
    char line[160];
    (void)snprintf(line, sizeof line, "%s gave 0x%08lX, not 0x%08lX", call, (unsigned long)result,
                   (unsigned long)wanted);
    return expect(chains, result == wanted, place, line);
}

static bool succeeded(struct chains *chains, const char *place, const char *call, HRESULT result) {
    char line[200];
    (void)snprintf(line, sizeof line, "%s: %s: %s", chains->row, place, call);
    return pp_quads_succeeded(chains->run, &chains->gpu, line, result);
}

// Whether two interface pointers belong to one object, which COM answers with IUnknown.
static bool same_object(void *first, void *second) {
    IUnknown *one = NULL;
    IUnknown *other = NULL;
    const bool same =
        (SUCCEEDED(IUnknown_QueryInterface((IUnknown *)first, &IID_IUnknown, (void **)&one)) &&
         SUCCEEDED(IUnknown_QueryInterface((IUnknown *)second, &IID_IUnknown, (void **)&other)) &&
         one != NULL && one == other) != 0;
    PP_QUADS_RELEASE(one);
    PP_QUADS_RELEASE(other);
    return same;
}

// An interface that every Windows 10 system has, or NULL after a failure.
static void *required(struct chains *chains, void *object, REFIID id, const char *name) {
    void *found = NULL;
    (void)succeeded(chains, name, "QueryInterface",
                    IUnknown_QueryInterface((IUnknown *)object, id, &found));
    return found;
}

static void require_interface(struct chains *chains, void *object, REFIID id, const char *name) {
    void *found = required(chains, object, id, name);
    PP_QUADS_RELEASE(found);
}

// ---- The window -----------------------------------------------------------------------------

static LRESULT CALLBACK window_proc(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    if (message == WM_SIZE) {
        g_sized = (struct client){LOWORD(lparam), HIWORD(lparam)};
        g_size_messages++;
    }
    return DefWindowProcW(window, message, wparam, lparam);
}

static void pump(void) {
    MSG message;
    while (PeekMessageW(&message, NULL, 0U, 0U, PM_REMOVE) != FALSE) {
        (void)TranslateMessage(&message);
        (void)DispatchMessageW(&message);
    }
}

// A window that is shown without the focus, so that a run of the default rows on a desktop
// disturbs nobody.
static HWND make_window(void) {
    const WNDCLASSEXW class = {
        .cbSize = sizeof class,
        .lpfnWndProc = window_proc,
        .hInstance = GetModuleHandleW(NULL),
        .lpszClassName = L"PaneportSwapChains",
    };
    RECT area = {0, 0, (LONG)WIDTH, (LONG)HEIGHT};
    if (RegisterClassExW(&class) == 0U ||
        AdjustWindowRect(&area, WS_OVERLAPPEDWINDOW, FALSE) == FALSE) {
        return NULL;
    }
    HWND window = CreateWindowExW(0U, class.lpszClassName, L"swap chains", WS_OVERLAPPEDWINDOW,
                                  CW_USEDEFAULT, CW_USEDEFAULT, (int)(area.right - area.left),
                                  (int)(area.bottom - area.top), NULL, NULL, class.hInstance, NULL);
    if (window != NULL) {
        (void)ShowWindow(window, SW_SHOWNOACTIVATE);
        pump();
    }
    return window;
}

static struct client client_of(HWND window) {
    RECT area = {0, 0, 0, 0};
    (void)GetClientRect(window, &area);
    return (struct client){(unsigned)area.right, (unsigned)area.bottom};
}

static void expect_client(struct chains *chains, const char *place, struct client wanted) {
    const struct client client = client_of(chains->window);
    (void)expect_number(chains, place, "the client width", client.width, wanted.width);
    (void)expect_number(chains, place, "the client height", client.height, wanted.height);
}

// ---- Pixels ---------------------------------------------------------------------------------

static float half_value(uint16_t bits) {
    const uint32_t wide = bits;
    const int exponent = (int)((wide >> 10U) & 0x1FU);
    const int mantissa = (int)(wide & 0x3FFU);
    const float value = exponent == 0 ? ldexpf((float)mantissa, -24)
                                      : ldexpf((float)(mantissa + 1024), exponent - 25);
    return (wide & 0x8000U) != 0U ? -value : value;
}

// The channels of a pixel as red, green, blue and alpha.
static void decode(DXGI_FORMAT format, const uint8_t *bytes, float *values) {
    if (format == DXGI_FORMAT_R16G16B16A16_FLOAT) {
        uint16_t halves[CHANNELS];
        memcpy(halves, bytes, sizeof halves);
        for (unsigned index = 0U; index < CHANNELS; index++) {
            values[index] = half_value(halves[index]);
        }
    } else if (format == DXGI_FORMAT_R10G10B10A2_UNORM) {
        uint32_t packed = 0U;
        memcpy(&packed, bytes, sizeof packed);
        values[0] = (float)(packed & 0x3FFU) / 1023.0F;
        values[1] = (float)((packed >> 10U) & 0x3FFU) / 1023.0F;
        values[2] = (float)((packed >> 20U) & 0x3FFU) / 1023.0F;
        values[3] = (float)(packed >> 30U) / 3.0F;
    } else {
        const bool blue_first = format == DXGI_FORMAT_B8G8R8A8_UNORM;
        values[0] = (float)bytes[blue_first ? 2 : 0] / 255.0F;
        values[1] = (float)bytes[1] / 255.0F;
        values[2] = (float)bytes[blue_first ? 0 : 2] / 255.0F;
        values[3] = (float)bytes[3] / 255.0F;
    }
}

// What a UNORM buffer holds after a clear through the view: an sRGB view encodes the colors.
static void stored_color(DXGI_FORMAT view_format, const float *color, float *stored) {
    const bool srgb = (view_format == DXGI_FORMAT_R8G8B8A8_UNORM_SRGB ||
                       view_format == DXGI_FORMAT_B8G8R8A8_UNORM_SRGB) != 0;
    for (unsigned index = 0U; index < CHANNELS; index++) {
        const float value = color[index];
        stored[index] = value;
        if (srgb && index < 3U) {
            stored[index] =
                value <= 0.0031308F ? value * 12.92F : (1.055F * powf(value, 1.0F / 2.4F)) - 0.055F;
        }
    }
}

// Copies the middle pixel of the texture out through a staging texture of one texel.
static bool read_middle(struct chains *chains, const char *place, ID3D11Texture2D *texture,
                        uint8_t *bytes) {
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(texture, &description);
    const UINT x = description.Width / 2U;
    const UINT y = description.Height / 2U;
    const size_t size = description.Format == DXGI_FORMAT_R16G16B16A16_FLOAT ? PIXEL_BYTES_MAX : 4U;
    description.Width = 1U;
    description.Height = 1U;
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.MiscFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Texture2D *staging = NULL;
    if (!succeeded(
            chains, place, "CreateTexture2D (staging)",
            ID3D11Device_CreateTexture2D(chains->gpu.device, &description, NULL, &staging))) {
        return false;
    }
    const D3D11_BOX box = {x, y, 0U, x + 1U, y + 1U, 1U};
    ID3D11DeviceContext_CopySubresourceRegion(chains->gpu.context, (ID3D11Resource *)staging, 0U,
                                              0U, 0U, 0U, (ID3D11Resource *)texture, 0U, &box);
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    const bool read =
        succeeded(chains, place, "Map (staging)",
                  ID3D11DeviceContext_Map(chains->gpu.context, (ID3D11Resource *)staging, 0U,
                                          D3D11_MAP_READ, 0U, &mapped));
    if (read) {
        memcpy(bytes, mapped.pData, size);
        ID3D11DeviceContext_Unmap(chains->gpu.context, (ID3D11Resource *)staging, 0U);
    }
    PP_QUADS_RELEASE(staging);
    return read;
}

static ID3D11Texture2D *first_buffer(struct chains *chains, const char *place,
                                     const struct chain *chain) {
    ID3D11Texture2D *buffer = NULL;
    (void)succeeded(
        chains, place, "GetBuffer",
        IDXGISwapChain1_GetBuffer(chain->swap, 0U, &IID_ID3D11Texture2D, (void **)&buffer));
    return buffer;
}

static void check_pixel(struct chains *chains, const char *place, const struct chain *chain,
                        const float *color) {
    ID3D11Texture2D *buffer = first_buffer(chains, place, chain);
    if (buffer == NULL) {
        return;
    }
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(buffer, &description);
    uint8_t bytes[PIXEL_BYTES_MAX] = {0U};
    if (read_middle(chains, place, buffer, bytes)) {
        float values[CHANNELS];
        float wanted[CHANNELS];
        decode(description.Format, bytes, values);
        stored_color(chain->view_format, color, wanted);
        for (unsigned index = 0U; index < CHANNELS; index++) {
            char line[160];
            (void)snprintf(line, sizeof line,
                           "frame %u: channel %u of the middle pixel is %.4f, not %.4f",
                           chain->frames, index, (double)values[index], (double)wanted[index]);
            (void)expect(chains, fabsf(values[index] - wanted[index]) <= CHANNEL_TOLERANCE, place,
                         line);
        }
    }
    PP_QUADS_RELEASE(buffer);
}

// ---- Chains ---------------------------------------------------------------------------------

static bool make_target(struct chains *chains, const char *place, struct chain *chain) {
    ID3D11Texture2D *buffer = first_buffer(chains, place, chain);
    if (buffer == NULL) {
        return false;
    }
    const D3D11_RENDER_TARGET_VIEW_DESC view = {
        .Format = chain->view_format,
        .ViewDimension = D3D11_RTV_DIMENSION_TEXTURE2D,
    };
    const bool made =
        succeeded(chains, place, "CreateRenderTargetView",
                  ID3D11Device_CreateRenderTargetView(
                      chains->gpu.device, (ID3D11Resource *)buffer,
                      chain->view_format == DXGI_FORMAT_UNKNOWN ? NULL : &view, &chain->target));
    PP_QUADS_RELEASE(buffer);
    return made;
}

// Releases the view and everything that the context still holds of the buffers, which Direct3D
// asks for before a resize and before the next chain of the window.
static void drop_target(struct chains *chains, struct chain *chain) {
    PP_QUADS_RELEASE(chain->target);
    ID3D11DeviceContext_ClearState(chains->gpu.context);
    ID3D11DeviceContext_Flush(chains->gpu.context);
}

static void close_chain(struct chains *chains, struct chain *chain) {
    PP_QUADS_RELEASE(chain->target);
    ID3D11DeviceContext_ClearState(chains->gpu.context);
    PP_QUADS_RELEASE(chain->swap);
    ID3D11DeviceContext_Flush(chains->gpu.context);
    pump();
}

static HRESULT create_older(struct chains *chains, const struct chain_kind *kind,
                            struct chain *chain) {
    DXGI_SWAP_CHAIN_DESC description = {
        .BufferDesc = {.Width = WIDTH, .Height = HEIGHT, .Format = kind->format},
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
        .BufferCount = kind->buffers,
        .OutputWindow = chains->window,
        .Windowed = TRUE,
        .SwapEffect = kind->effect,
        .Flags = kind->flags,
    };
    IDXGISwapChain *older = NULL;
    HRESULT result = IDXGIFactory2_CreateSwapChain(chains->factory, (IUnknown *)chains->gpu.device,
                                                   &description, &older);
    if (SUCCEEDED(result)) {
        result = IDXGISwapChain_QueryInterface(older, &IID_IDXGISwapChain1, (void **)&chain->swap);
    }
    PP_QUADS_RELEASE(older);
    return result;
}

static bool open_chain(struct chains *chains, const struct chain_kind *kind, struct chain *chain) {
    *chain = (struct chain){NULL, NULL, kind->view_format, 0U};
    HRESULT result = S_OK;
    if (kind->older_call) {
        result = create_older(chains, kind, chain);
    } else {
        const DXGI_SWAP_CHAIN_DESC1 description = {
            .Width = WIDTH,
            .Height = HEIGHT,
            .Format = kind->format,
            .SampleDesc = {.Count = 1U, .Quality = 0U},
            .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
            .BufferCount = kind->buffers,
            .SwapEffect = kind->effect,
            .Flags = kind->flags,
        };
        result = IDXGIFactory2_CreateSwapChainForHwnd(
            chains->factory, (IUnknown *)chains->gpu.device, chains->window, &description, NULL,
            NULL, &chain->swap);
    }
    if (!succeeded(chains, kind->name, "making the swap chain", result) ||
        !make_target(chains, kind->name, chain)) {
        close_chain(chains, chain);
        return false;
    }
    return true;
}

// Clears the back buffer through the view that the chain keeps, and reads it back.
static void draw(struct chains *chains, const char *place, struct chain *chain) {
    const float *color = clear_colors[chain->frames % 2U];
    ID3D11DeviceContext_OMSetRenderTargets(chains->gpu.context, 1U, &chain->target, NULL);
    ID3D11DeviceContext_ClearRenderTargetView(chains->gpu.context, chain->target, color);
    check_pixel(chains, place, chain, color);
    chain->frames++;
}

// The window of a case is in view, so only S_OK is right. On a desktop that is locked or not shown
// Windows answers DXGI_STATUS_OCCLUDED, and the run fails there.
static bool present(struct chains *chains, const char *place, struct chain *chain, UINT interval,
                    UINT flags) {
    draw(chains, place, chain);
    const HRESULT result = IDXGISwapChain1_Present(chain->swap, interval, flags);
    pump();
    return expect_result(chains, place, "Present", result, S_OK);
}

static void present_frames(struct chains *chains, const char *place, struct chain *chain,
                           unsigned count) {
    for (unsigned frame = 0U; frame < count && chain->target != NULL; frame++) {
        if (!present(chains, place, chain, 1U, 0U)) {
            return;
        }
    }
}

// What the chain says of its buffers, by GetDesc and by the first buffer itself.
static void expect_buffers(struct chains *chains, const char *place, const struct chain *chain,
                           const struct chain_kind *wanted, struct client size) {
    DXGI_SWAP_CHAIN_DESC description;
    memset(&description, 0, sizeof description);
    if (succeeded(chains, place, "GetDesc", IDXGISwapChain1_GetDesc(chain->swap, &description))) {
        (void)expect_number(chains, place, "GetDesc's width", description.BufferDesc.Width,
                            size.width);
        (void)expect_number(chains, place, "GetDesc's height", description.BufferDesc.Height,
                            size.height);
        (void)expect_number(chains, place, "GetDesc's format", description.BufferDesc.Format,
                            wanted->format);
        (void)expect_number(chains, place, "GetDesc's buffer count", description.BufferCount,
                            wanted->buffers);
        (void)expect_number(chains, place, "GetDesc's swap effect", description.SwapEffect,
                            wanted->effect);
        (void)expect_number(chains, place, "GetDesc's flags", description.Flags, wanted->flags);
        (void)expect_number(chains, place, "GetDesc's sample count", description.SampleDesc.Count,
                            1U);
        (void)expect(chains, description.OutputWindow == chains->window, place,
                     "GetDesc names the window");
    }
    ID3D11Texture2D *buffer = first_buffer(chains, place, chain);
    if (buffer == NULL) {
        return;
    }
    D3D11_TEXTURE2D_DESC texture;
    ID3D11Texture2D_GetDesc(buffer, &texture);
    (void)expect_number(chains, place, "the buffer's width", texture.Width, size.width);
    (void)expect_number(chains, place, "the buffer's height", texture.Height, size.height);
    (void)expect_number(chains, place, "the buffer's format", texture.Format, wanted->format);
    (void)expect(chains, (texture.BindFlags & (UINT)D3D11_BIND_RENDER_TARGET) != 0U, place,
                 "the buffer is a render target");
    PP_QUADS_RELEASE(buffer);
}

// ---- made -----------------------------------------------------------------------------------

static void check_answers(struct chains *chains, const struct chain_kind *kind,
                          const struct chain *chain) {
    const char *place = kind->name;
    const struct client size = {WIDTH, HEIGHT};
    expect_buffers(chains, place, chain, kind, size);

    DXGI_SWAP_CHAIN_DESC1 description;
    memset(&description, 0, sizeof description);
    if (succeeded(chains, place, "GetDesc1", IDXGISwapChain1_GetDesc1(chain->swap, &description))) {
        (void)expect_number(chains, place, "GetDesc1's width", description.Width, WIDTH);
        (void)expect_number(chains, place, "GetDesc1's height", description.Height, HEIGHT);
        (void)expect_number(chains, place, "GetDesc1's format", description.Format, kind->format);
        (void)expect_number(chains, place, "GetDesc1's buffer count", description.BufferCount,
                            kind->buffers);
        (void)expect_number(chains, place, "GetDesc1's swap effect", description.SwapEffect,
                            kind->effect);
        (void)expect(chains, (description.BufferUsage & DXGI_USAGE_RENDER_TARGET_OUTPUT) != 0U,
                     place, "GetDesc1 gives the usage as a render target");
    }
    HWND window = NULL;
    if (succeeded(chains, place, "GetHwnd", IDXGISwapChain1_GetHwnd(chain->swap, &window))) {
        (void)expect(chains, window == chains->window, place, "GetHwnd names the window");
    }
    ID3D11Device *device = NULL;
    if (succeeded(chains, place, "GetDevice",
                  IDXGISwapChain1_GetDevice(chain->swap, &IID_ID3D11Device, (void **)&device))) {
        (void)expect(chains, same_object(device, chains->gpu.device), place,
                     "GetDevice gives the device that made the chain");
    }
    PP_QUADS_RELEASE(device);
}

static void row_made(struct chains *chains) {
    static const struct chain_kind kinds[] = {
        {
            "for hwnd, discard, 2 buffers, R8G8B8A8",
            false,
            DXGI_SWAP_EFFECT_FLIP_DISCARD,
            2U,
            DXGI_FORMAT_R8G8B8A8_UNORM,
            DXGI_FORMAT_UNKNOWN,
            0U,
        },
        {
            "for hwnd, discard, 3 buffers, B8G8R8A8",
            false,
            DXGI_SWAP_EFFECT_FLIP_DISCARD,
            3U,
            DXGI_FORMAT_B8G8R8A8_UNORM,
            DXGI_FORMAT_UNKNOWN,
            0U,
        },
        {
            "for hwnd, sequential, 2 buffers, R10G10B10A2",
            false,
            DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL,
            2U,
            DXGI_FORMAT_R10G10B10A2_UNORM,
            DXGI_FORMAT_UNKNOWN,
            0U,
        },
        {
            "for hwnd, sequential, 3 buffers, R16G16B16A16",
            false,
            DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL,
            3U,
            DXGI_FORMAT_R16G16B16A16_FLOAT,
            DXGI_FORMAT_UNKNOWN,
            0U,
        },
        {
            "older call, discard, 2 buffers, B8G8R8A8",
            true,
            DXGI_SWAP_EFFECT_FLIP_DISCARD,
            2U,
            DXGI_FORMAT_B8G8R8A8_UNORM,
            DXGI_FORMAT_UNKNOWN,
            0U,
        },
        {
            "older call, sequential, 3 buffers, R8G8B8A8",
            true,
            DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL,
            3U,
            DXGI_FORMAT_R8G8B8A8_UNORM,
            DXGI_FORMAT_UNKNOWN,
            0U,
        },
        {
            "older call, discard, 3 buffers, R10G10B10A2",
            true,
            DXGI_SWAP_EFFECT_FLIP_DISCARD,
            3U,
            DXGI_FORMAT_R10G10B10A2_UNORM,
            DXGI_FORMAT_UNKNOWN,
            0U,
        },
        {
            "older call, sequential, 2 buffers, R16G16B16A16",
            true,
            DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL,
            2U,
            DXGI_FORMAT_R16G16B16A16_FLOAT,
            DXGI_FORMAT_UNKNOWN,
            0U,
        },
        {
            "for hwnd, sRGB view of R8G8B8A8",
            false,
            DXGI_SWAP_EFFECT_FLIP_DISCARD,
            2U,
            DXGI_FORMAT_R8G8B8A8_UNORM,
            DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
            0U,
        },
        {
            "older call, sRGB view of B8G8R8A8",
            true,
            DXGI_SWAP_EFFECT_FLIP_DISCARD,
            2U,
            DXGI_FORMAT_B8G8R8A8_UNORM,
            DXGI_FORMAT_B8G8R8A8_UNORM_SRGB,
            0U,
        },
    };
    for (size_t index = 0U; index < sizeof kinds / sizeof kinds[0]; index++) {
        struct chain chain;
        if (!open_chain(chains, &kinds[index], &chain)) {
            continue;
        }
        check_answers(chains, &kinds[index], &chain);
        present_frames(chains, kinds[index].name, &chain, FRAMES);
        close_chain(chains, &chain);
    }
}

// ---- waitable -------------------------------------------------------------------------------

// Frames that each wait for the object before they draw. The first wait that fails ends them.
static void waited_frames(struct chains *chains, const char *place, struct chain *chain,
                          HANDLE object, unsigned count) {
    for (unsigned frame = 0U; frame < count && chain->target != NULL; frame++) {
        const DWORD waited = WaitForSingleObjectEx(object, WAIT_LIMIT_MILLISECONDS, TRUE);
        char line[120];
        (void)snprintf(line, sizeof line, "the wait before frame %u gave 0x%lX, not 0x%lX", frame,
                       (unsigned long)waited, (unsigned long)WAIT_OBJECT_0);
        if (!expect(chains, waited == WAIT_OBJECT_0, place, line) ||
            !present(chains, place, chain, 1U, 0U)) {
            return;
        }
    }
}

static void expect_latency(struct chains *chains, const char *place, IDXGISwapChain2 *swap,
                           UINT wanted) {
    UINT latency = 0U;
    if (succeeded(chains, place, "GetMaximumFrameLatency",
                  IDXGISwapChain2_GetMaximumFrameLatency(swap, &latency))) {
        (void)expect_number(chains, place, "the frame latency of the chain", latency, wanted);
    }
}

static void resize_waitable(struct chains *chains, const struct chain_kind *kind,
                            struct chain *chain, HANDLE object) {
    drop_target(chains, chain);
    if (succeeded(chains, kind->name, "ResizeBuffers",
                  IDXGISwapChain1_ResizeBuffers(chain->swap, 0U, 0U, 0U, DXGI_FORMAT_UNKNOWN,
                                                kind->flags)) &&
        make_target(chains, kind->name, chain)) {
        waited_frames(chains, "after ResizeBuffers", chain, object, WAITED_AFTER_RESIZE);
    }
}

static void waitable_chain(struct chains *chains) {
    static const struct chain_kind kind = {
        "waitable chain",
        false,
        DXGI_SWAP_EFFECT_FLIP_DISCARD,
        2U,
        DXGI_FORMAT_R8G8B8A8_UNORM,
        DXGI_FORMAT_UNKNOWN,
        DXGI_SWAP_CHAIN_FLAG_FRAME_LATENCY_WAITABLE_OBJECT,
    };
    struct chain chain;
    if (!open_chain(chains, &kind, &chain)) {
        return;
    }
    IDXGISwapChain2 *swap = required(chains, chain.swap, &IID_IDXGISwapChain2, "IDXGISwapChain2");
    if (swap != NULL) {
        expect_latency(chains, kind.name, swap, 1U);
        (void)succeeded(chains, kind.name, "SetMaximumFrameLatency",
                        IDXGISwapChain2_SetMaximumFrameLatency(swap, 2U));
        expect_latency(chains, kind.name, swap, 2U);
        HANDLE object = IDXGISwapChain2_GetFrameLatencyWaitableObject(swap);
        if (expect(chains, object != NULL, kind.name, "there is a waitable object")) {
            waited_frames(chains, kind.name, &chain, object, WAITED_FRAMES);
            resize_waitable(chains, &kind, &chain, object);
            (void)CloseHandle(object);
        }
    }
    PP_QUADS_RELEASE(swap);
    close_chain(chains, &chain);
}

// Sets the frame latency of the device and reads it back. False after a failed call.
static bool device_latency(struct chains *chains, IDXGIDevice1 *device, UINT asked, UINT *latency) {
    const char *place = "IDXGIDevice1";
    return (succeeded(chains, place, "SetMaximumFrameLatency",
                      IDXGIDevice1_SetMaximumFrameLatency(device, asked)) &&
            succeeded(chains, place, "GetMaximumFrameLatency",
                      IDXGIDevice1_GetMaximumFrameLatency(device, latency))) != 0;
}

static void row_waitable(struct chains *chains) {
    static const struct chain_kind plain = {
        "chain without a waitable object",
        false,
        DXGI_SWAP_EFFECT_FLIP_DISCARD,
        2U,
        DXGI_FORMAT_R8G8B8A8_UNORM,
        DXGI_FORMAT_UNKNOWN,
        0U,
    };
    waitable_chain(chains);
    IDXGIDevice1 *device = required(chains, chains->gpu.device, &IID_IDXGIDevice1, "IDXGIDevice1");
    struct chain chain;
    if (device != NULL && open_chain(chains, &plain, &chain)) {
        UINT latency = 0U;
        if (device_latency(chains, device, 1U, &latency)) {
            (void)expect_number(chains, plain.name, "the frame latency of the device", latency, 1U);
        }
        present_frames(chains, plain.name, &chain, FRAMES);
        // Zero puts the default back, which the documentation names as 3. Windows 11 answers the
        // call that reads it with 0.
        if (device_latency(chains, device, 0U, &latency)) {
            (void)expect(chains, (latency == 0U || latency == DEVICE_LATENCY) != 0, plain.name,
                         "the frame latency after 0 is the default");
        }
        close_chain(chains, &chain);
    }
    PP_QUADS_RELEASE(device);
}

// ---- presents -------------------------------------------------------------------------------

static bool tearing_allowed(struct chains *chains) {
    BOOL allowed = FALSE;
    IDXGIFactory5 *factory = required(chains, chains->factory, &IID_IDXGIFactory5, "IDXGIFactory5");
    if (factory != NULL) {
        (void)succeeded(chains, "IDXGIFactory5", "CheckFeatureSupport",
                        IDXGIFactory5_CheckFeatureSupport(
                            factory, DXGI_FEATURE_PRESENT_ALLOW_TEARING, &allowed, sizeof allowed));
    }
    PP_QUADS_RELEASE(factory);
    pp_test_line(chains->run, "info: chains: presents: tearing is %s",
                 allowed != FALSE ? "allowed" : "not allowed");
    return allowed != FALSE;
}

static void expect_count(struct chains *chains, const char *place, const struct chain *chain,
                         UINT wanted) {
    UINT count = 0U;
    if (succeeded(chains, place, "GetLastPresentCount",
                  IDXGISwapChain1_GetLastPresentCount(chain->swap, &count))) {
        (void)expect_number(chains, place, "the present count", count, wanted);
    }
}

// The test present shows nothing. Microsoft's page of GetLastPresentCount counts every call of
// Present, and Windows 11 leaves this one out, so both answers pass. Returns the count that the
// later presents add to.
static UINT present_test(struct chains *chains, const struct chain *chain, UINT presents) {
    const char *place = "test present";
    (void)expect_result(chains, place, "Present",
                        IDXGISwapChain1_Present(chain->swap, 0U, TEST_PRESENT), S_OK);
    UINT count = 0U;
    if (!succeeded(chains, place, "GetLastPresentCount",
                   IDXGISwapChain1_GetLastPresentCount(chain->swap, &count))) {
        return presents;
    }
    char line[120];
    (void)snprintf(line, sizeof line, "the present count is %u, not %u or one more", count,
                   presents);
    return expect(chains, (count == presents || count == presents + 1U) != 0, place, line)
               ? count
               : presents;
}

// Present and Present1 in the ways that engines call them. Returns how many of them present.
static UINT present_each_way(struct chains *chains, struct chain *chain, bool tearing) {
    UINT presents = 0U;
    static const char *const places[] = {"interval 0", "interval 1", "interval 2"};
    for (UINT interval = 0U; interval < 3U; interval++) {
        for (unsigned frame = 0U; frame < FRAMES; frame++) {
            (void)present(chains, places[interval], chain, interval, 0U);
            presents++;
        }
    }
    const DXGI_PRESENT_PARAMETERS whole = {0U, NULL, NULL, NULL};
    for (unsigned frame = 0U; frame < FRAMES; frame++) {
        draw(chains, "Present1", chain);
        (void)expect_result(chains, "Present1", "Present1",
                            IDXGISwapChain1_Present1(chain->swap, 1U, 0U, &whole), S_OK);
        pump();
        presents++;
    }
    expect_count(chains, "after Present1", chain, presents);
    presents = present_test(chains, chain, presents);
    for (unsigned frame = 0U; tearing && frame < FRAMES; frame++) {
        (void)present(chains, "tearing", chain, 0U, DXGI_PRESENT_ALLOW_TEARING);
        presents++;
    }
    return presents;
}

static void check_statistics(struct chains *chains, const struct chain *chain, UINT presents) {
    const char *place = "frame statistics";
    DXGI_FRAME_STATISTICS statistics;
    memset(&statistics, 0, sizeof statistics);
    // The first call after a chain is made may say that the figures are disjoint.
    (void)IDXGISwapChain1_GetFrameStatistics(chain->swap, &statistics);
    const HRESULT result = IDXGISwapChain1_GetFrameStatistics(chain->swap, &statistics);
    const char *named = "failed";
    if (result == S_OK) {
        named = "S_OK";
        (void)expect(chains, statistics.PresentCount <= presents, place,
                     "no more presents are done than were made");
    } else if (result == DXGI_ERROR_FRAME_STATISTICS_DISJOINT) {
        named = "DXGI_ERROR_FRAME_STATISTICS_DISJOINT";
    } else {
        (void)expect_result(chains, place, "GetFrameStatistics", result, S_OK);
    }
    pp_test_line(chains->run, "info: chains: presents: frame statistics: %s", named);
}

static void row_presents(struct chains *chains) {
    const bool tearing = tearing_allowed(chains);
    const struct chain_kind kind = {
        "chain of the presents",
        false,
        DXGI_SWAP_EFFECT_FLIP_DISCARD,
        2U,
        DXGI_FORMAT_R8G8B8A8_UNORM,
        DXGI_FORMAT_UNKNOWN,
        tearing ? (UINT)DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING : 0U,
    };
    struct chain chain;
    if (!open_chain(chains, &kind, &chain)) {
        pp_test_line(chains->run, "info: chains: presents: frame statistics: failed");
        return;
    }
    expect_count(chains, "a new chain", &chain, 0U);
    const UINT presents = present_each_way(chains, &chain, tearing);
    expect_count(chains, "after all presents", &chain, presents);
    check_statistics(chains, &chain, presents);
    close_chain(chains, &chain);
}

// ---- sizes ----------------------------------------------------------------------------------

// Resizes the buffers as asked, checks what they became and draws into them.
static void resize_to(struct chains *chains, const char *place, struct chain *chain,
                      struct client asked_size, DXGI_FORMAT asked_format,
                      const struct chain_kind *asked_kind, const struct chain_kind *wanted,
                      struct client size) {
    drop_target(chains, chain);
    if (!succeeded(chains, place, "ResizeBuffers",
                   IDXGISwapChain1_ResizeBuffers(chain->swap, asked_kind->buffers, asked_size.width,
                                                 asked_size.height, asked_format,
                                                 asked_kind->flags))) {
        return;
    }
    expect_buffers(chains, place, chain, wanted, size);
    if (make_target(chains, place, chain)) {
        present_frames(chains, place, chain, FRAMES);
    }
}

// The refusal that Direct3D documents while the program still holds a buffer or a view of one.
static void resize_while_held(struct chains *chains, struct chain *chain,
                              const struct chain_kind *kind, struct client size) {
    ID3D11DeviceContext_ClearState(chains->gpu.context);
    ID3D11DeviceContext_Flush(chains->gpu.context);
    (void)expect_result(
        chains, "a view is held", "ResizeBuffers",
        IDXGISwapChain1_ResizeBuffers(chain->swap, 0U, 128U, 72U, DXGI_FORMAT_UNKNOWN, kind->flags),
        DXGI_ERROR_INVALID_CALL);
    drop_target(chains, chain);
    ID3D11Texture2D *buffer = first_buffer(chains, "a buffer is held", chain);
    if (buffer != NULL) {
        (void)expect_result(chains, "a buffer is held", "ResizeBuffers",
                            IDXGISwapChain1_ResizeBuffers(chain->swap, 0U, 128U, 72U,
                                                          DXGI_FORMAT_UNKNOWN, kind->flags),
                            DXGI_ERROR_INVALID_CALL);
    }
    PP_QUADS_RELEASE(buffer);
    expect_buffers(chains, "after the refused calls", chain, kind, size);
    if (make_target(chains, "after the refused calls", chain)) {
        present_frames(chains, "after the refused calls", chain, FRAMES);
    }
}

// In a window ResizeTarget gives the window the client area of the mode.
static void resize_target(struct chains *chains, const char *place, struct chain *chain,
                          const struct chain_kind *kind, struct client size) {
    const DXGI_MODE_DESC mode = {
        .Width = size.width,
        .Height = size.height,
        .Format = kind->format,
    };
    drop_target(chains, chain);
    g_size_messages = 0U;
    if (!succeeded(chains, place, "ResizeTarget",
                   IDXGISwapChain1_ResizeTarget(chain->swap, &mode))) {
        return;
    }
    pump();
    (void)expect(chains, g_size_messages > 0U, place, "WM_SIZE arrived");
    (void)expect_number(chains, place, "the width of WM_SIZE", g_sized.width, size.width);
    (void)expect_number(chains, place, "the height of WM_SIZE", g_sized.height, size.height);
    expect_client(chains, place, size);
    const struct client none = {0U, 0U};
    resize_to(chains, place, chain, none, DXGI_FORMAT_UNKNOWN, kind, kind, size);
}

static void row_sizes(struct chains *chains) {
    static const struct chain_kind first = {
        "chain of the sizes", false, DXGI_SWAP_EFFECT_FLIP_DISCARD, 2U, DXGI_FORMAT_R8G8B8A8_UNORM,
        DXGI_FORMAT_UNKNOWN,  0U,
    };
    struct chain chain;
    if (!open_chain(chains, &first, &chain)) {
        return;
    }
    present_frames(chains, first.name, &chain, FRAMES);
    const struct client none = {0U, 0U};
    const struct client window_size = {WIDTH, HEIGHT};

    struct chain_kind kind = first;
    kind.buffers = 3U;
    const struct client larger = {400U, 224U};
    resize_to(chains, "3 buffers of 400 x 224", &chain, larger, kind.format, &kind, &kind, larger);

    // A count of 0 keeps the count.
    struct chain_kind asked = kind;
    asked.buffers = 0U;
    kind.format = DXGI_FORMAT_B8G8R8A8_UNORM;
    const struct client smaller = {256U, 144U};
    resize_to(chains, "another format", &chain, smaller, kind.format, &asked, &kind, smaller);

    resize_to(chains, "all zero", &chain, none, DXGI_FORMAT_UNKNOWN, &asked, &kind, window_size);

    kind.buffers = 2U;
    kind.format = DXGI_FORMAT_R10G10B10A2_UNORM;
    resize_to(chains, "2 buffers again", &chain, none, kind.format, &kind, &kind, window_size);
    close_chain(chains, &chain);
}

// ---- flags ----------------------------------------------------------------------------------

// A call that asks for a flag that the chain was not made with and cannot get. The chain stays as
// it was.
static void refuse_flag(struct chains *chains, const char *place, struct chain *chain,
                        const struct chain_kind *kind, UINT flag, struct client size) {
    drop_target(chains, chain);
    (void)expect_result(chains, place, "ResizeBuffers",
                        IDXGISwapChain1_ResizeBuffers(chain->swap, 0U, 128U, 72U,
                                                      DXGI_FORMAT_UNKNOWN, kind->flags | flag),
                        E_INVALIDARG);
    expect_buffers(chains, place, chain, kind, size);
    if (make_target(chains, place, chain)) {
        present_frames(chains, place, chain, FRAMES);
    }
}

static void row_flags(struct chains *chains) {
    struct chain_kind kind = {
        "chain of the flags", false, DXGI_SWAP_EFFECT_FLIP_DISCARD, 2U, DXGI_FORMAT_R8G8B8A8_UNORM,
        DXGI_FORMAT_UNKNOWN,  0U,
    };
    struct chain chain;
    if (!open_chain(chains, &kind, &chain)) {
        return;
    }
    present_frames(chains, kind.name, &chain, FRAMES);
    const struct client none = {0U, 0U};
    const struct client window_size = {WIDTH, HEIGHT};
    kind.flags = DXGI_SWAP_CHAIN_FLAG_ALLOW_MODE_SWITCH;
    resize_to(chains, "new flags", &chain, none, kind.format, &kind, &kind, window_size);
    refuse_flag(chains, "a frame latency object", &chain, &kind,
                DXGI_SWAP_CHAIN_FLAG_FRAME_LATENCY_WAITABLE_OBJECT, window_size);
    refuse_flag(chains, "tearing", &chain, &kind, DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING, window_size);
    kind.flags = 0U;
    resize_to(chains, "no flags", &chain, none, kind.format, &kind, &kind, window_size);
    close_chain(chains, &chain);
}

// ---- strict ---------------------------------------------------------------------------------

static void row_strict(struct chains *chains) {
    const struct chain_kind kind = {
        "chain of the refusals",
        false,
        DXGI_SWAP_EFFECT_FLIP_DISCARD,
        2U,
        DXGI_FORMAT_R8G8B8A8_UNORM,
        DXGI_FORMAT_UNKNOWN,
        0U,
    };
    struct chain chain;
    if (!open_chain(chains, &kind, &chain)) {
        return;
    }
    present_frames(chains, kind.name, &chain, FRAMES);
    const struct client window_size = {WIDTH, HEIGHT};
    resize_while_held(chains, &chain, &kind, window_size);
    close_chain(chains, &chain);
}

// ---- target ---------------------------------------------------------------------------------

static void row_target(struct chains *chains) {
    static const struct chain_kind kind = {
        "chain of the target", false, DXGI_SWAP_EFFECT_FLIP_DISCARD, 2U, DXGI_FORMAT_R8G8B8A8_UNORM,
        DXGI_FORMAT_UNKNOWN,   0U,
    };
    struct chain chain;
    if (!open_chain(chains, &kind, &chain)) {
        return;
    }
    present_frames(chains, kind.name, &chain, FRAMES);
    const struct client smaller = {240U, 135U};
    const struct client window_size = {WIDTH, HEIGHT};
    resize_target(chains, "ResizeTarget to 240 x 135", &chain, &kind, smaller);
    resize_target(chains, "ResizeTarget back", &chain, &kind, window_size);
    close_chain(chains, &chain);
}

// ---- device ---------------------------------------------------------------------------------

static const char *yes_no(BOOL value) { return value != FALSE ? "yes" : "no"; }

// The adapter by preference: without one the list is that of EnumAdapters1.
static void check_preference(struct chains *chains, IDXGIFactory6 *factory) {
    const char *place = "EnumAdapterByGpuPreference";
    IDXGIAdapter1 *first = NULL;
    IDXGIAdapter1 *unspecified = NULL;
    IDXGIAdapter1 *fast = NULL;
    IDXGIAdapter1 *past = NULL;
    DXGI_ADAPTER_DESC1 one;
    DXGI_ADAPTER_DESC1 other;
    memset(&one, 0, sizeof one);
    memset(&other, 0, sizeof other);
    if (succeeded(chains, place, "EnumAdapters1",
                  IDXGIFactory6_EnumAdapters1(factory, 0U, &first)) &&
        succeeded(
            chains, place, "no preference",
            IDXGIFactory6_EnumAdapterByGpuPreference(factory, 0U, DXGI_GPU_PREFERENCE_UNSPECIFIED,
                                                     &IID_IDXGIAdapter1, (void **)&unspecified)) &&
        succeeded(chains, place, "GetDesc1", IDXGIAdapter1_GetDesc1(first, &one)) &&
        succeeded(chains, place, "GetDesc1", IDXGIAdapter1_GetDesc1(unspecified, &other))) {
        (void)expect(chains,
                     memcmp(&one.AdapterLuid, &other.AdapterLuid, sizeof one.AdapterLuid) == 0,
                     place, "without a preference the first adapter is the same");
    }
    (void)succeeded(chains, place, "high performance",
                    IDXGIFactory6_EnumAdapterByGpuPreference(factory, 0U,
                                                             DXGI_GPU_PREFERENCE_HIGH_PERFORMANCE,
                                                             &IID_IDXGIAdapter1, (void **)&fast));
    (void)expect_result(chains, place, "past the list",
                        IDXGIFactory6_EnumAdapterByGpuPreference(
                            factory, PAST_THE_ADAPTERS, DXGI_GPU_PREFERENCE_UNSPECIFIED,
                            &IID_IDXGIAdapter1, (void **)&past),
                        DXGI_ERROR_NOT_FOUND);
    PP_QUADS_RELEASE(past);
    PP_QUADS_RELEASE(fast);
    PP_QUADS_RELEASE(unspecified);
    PP_QUADS_RELEASE(first);
}

static void check_factories(struct chains *chains) {
    IDXGIFactory1 *first = NULL;
    IDXGIFactory2 *second = NULL;
    (void)succeeded(chains, "factories", "CreateDXGIFactory1",
                    CreateDXGIFactory1(&IID_IDXGIFactory1, (void **)&first));
    (void)succeeded(chains, "factories", "CreateDXGIFactory2",
                    CreateDXGIFactory2(0U, &IID_IDXGIFactory2, (void **)&second));
    if (first != NULL) {
        require_interface(chains, first, &IID_IDXGIFactory4, "IDXGIFactory4");
        require_interface(chains, first, &IID_IDXGIFactory5, "IDXGIFactory5");
        IDXGIFactory6 *sixth = required(chains, first, &IID_IDXGIFactory6, "IDXGIFactory6");
        if (sixth != NULL) {
            check_preference(chains, sixth);
        }
        PP_QUADS_RELEASE(sixth);
    }
    PP_QUADS_RELEASE(second);
    PP_QUADS_RELEASE(first);
}

static void check_memory(struct chains *chains) {
    IDXGIDevice *device = required(chains, chains->gpu.device, &IID_IDXGIDevice, "IDXGIDevice");
    IDXGIAdapter *adapter = NULL;
    IDXGIAdapter3 *third = NULL;
    DXGI_QUERY_VIDEO_MEMORY_INFO memory;
    memset(&memory, 0, sizeof memory);
    if (device != NULL &&
        succeeded(chains, "adapter", "GetAdapter", IDXGIDevice_GetAdapter(device, &adapter))) {
        third = required(chains, adapter, &IID_IDXGIAdapter3, "IDXGIAdapter3");
    }
    if (third != NULL && succeeded(chains, "IDXGIAdapter3", "QueryVideoMemoryInfo",
                                   IDXGIAdapter3_QueryVideoMemoryInfo(
                                       third, 0U, DXGI_MEMORY_SEGMENT_GROUP_LOCAL, &memory))) {
        (void)expect(chains, memory.Budget > 0U, "IDXGIAdapter3", "the budget is above 0");
    }
    pp_test_line(chains->run, "info: chains: device: video memory budget %llu MiB, usage %llu MiB",
                 (unsigned long long)(memory.Budget >> 20U),
                 (unsigned long long)(memory.CurrentUsage >> 20U));
    PP_QUADS_RELEASE(third);
    PP_QUADS_RELEASE(adapter);
    PP_QUADS_RELEASE(device);
}

static void check_protection(struct chains *chains) {
    const char *place = "ID3D11Multithread";
    ID3D11Multithread *threads =
        required(chains, chains->gpu.context, &IID_ID3D11Multithread, place);
    if (threads == NULL) {
        return;
    }
    // Microsoft names no default, so the protection is cleared first.
    (void)ID3D11Multithread_SetMultithreadProtected(threads, FALSE);
    (void)expect(chains, ID3D11Multithread_SetMultithreadProtected(threads, TRUE) == FALSE, place,
                 "setting it gives that it was off");
    (void)expect(chains, ID3D11Multithread_GetMultithreadProtected(threads) != FALSE, place,
                 "the protection is on after it was set");
    ID3D11Multithread_Enter(threads);
    ID3D11Multithread_Leave(threads);
    (void)expect(chains, ID3D11Multithread_SetMultithreadProtected(threads, FALSE) != FALSE, place,
                 "clearing it gives that it was on");
    (void)expect(chains, ID3D11Multithread_GetMultithreadProtected(threads) == FALSE, place,
                 "the protection is off after it was cleared");
    PP_QUADS_RELEASE(threads);
}

static void check_interfaces(struct chains *chains) {
    ID3D11Device *device = chains->gpu.device;
    require_interface(chains, device, &IID_ID3D11Device1, "ID3D11Device1");
    require_interface(chains, device, &IID_ID3D11Device2, "ID3D11Device2");
    require_interface(chains, device, &IID_ID3D11Device3, "ID3D11Device3");
    require_interface(chains, device, &IID_ID3D11Device4, "ID3D11Device4");
    require_interface(chains, device, &IID_ID3D11Device5, "ID3D11Device5");
    require_interface(chains, chains->gpu.context, &IID_ID3D11DeviceContext1,
                      "ID3D11DeviceContext1");
    check_protection(chains);
    ID3DUserDefinedAnnotation *marks = required(
        chains, chains->gpu.context, &IID_ID3DUserDefinedAnnotation, "ID3DUserDefinedAnnotation");
    if (marks != NULL) {
        (void)ID3DUserDefinedAnnotation_BeginEvent(marks, L"a frame");
        ID3DUserDefinedAnnotation_SetMarker(marks, L"a mark");
        (void)ID3DUserDefinedAnnotation_EndEvent(marks);
    }
    PP_QUADS_RELEASE(marks);
}

static bool feature(struct chains *chains, const char *name, D3D11_FEATURE which, void *data,
                    UINT size) {
    return succeeded(chains, name, "CheckFeatureSupport",
                     ID3D11Device_CheckFeatureSupport(chains->gpu.device, which, data, size));
}

// What these structures say depends on the driver; that they are answered does not.
static void check_features(struct chains *chains) {
    D3D11_FEATURE_DATA_THREADING threading = {FALSE, FALSE};
    (void)feature(chains, "THREADING", D3D11_FEATURE_THREADING, &threading, sizeof threading);
    pp_test_line(chains->run, "info: chains: device: concurrent creates %s, command lists %s",
                 yes_no(threading.DriverConcurrentCreates), yes_no(threading.DriverCommandLists));

    D3D11_FEATURE_DATA_D3D11_OPTIONS options;
    memset(&options, 0, sizeof options);
    (void)feature(chains, "D3D11_OPTIONS", D3D11_FEATURE_D3D11_OPTIONS, &options, sizeof options);
    pp_test_line(chains->run,
                 "info: chains: device: logic operations %s, constant buffer offsets %s, "
                 "constant buffers without overwrite %s",
                 yes_no(options.OutputMergerLogicOp), yes_no(options.ConstantBufferOffsetting),
                 yes_no(options.MapNoOverwriteOnDynamicConstantBuffer));

    D3D11_FEATURE_DATA_D3D11_OPTIONS1 options1;
    memset(&options1, 0, sizeof options1);
    (void)feature(chains, "D3D11_OPTIONS1", D3D11_FEATURE_D3D11_OPTIONS1, &options1,
                  sizeof options1);
    pp_test_line(chains->run, "info: chains: device: tiled resources tier %d, min and max %s",
                 (int)options1.TiledResourcesTier, yes_no(options1.MinMaxFiltering));

    D3D11_FEATURE_DATA_D3D11_OPTIONS2 options2;
    memset(&options2, 0, sizeof options2);
    (void)feature(chains, "D3D11_OPTIONS2", D3D11_FEATURE_D3D11_OPTIONS2, &options2,
                  sizeof options2);
    pp_test_line(chains->run, "info: chains: device: unified memory %s, typed UAV loads %s",
                 yes_no(options2.UnifiedMemoryArchitecture),
                 yes_no(options2.TypedUAVLoadAdditionalFormats));

    D3D11_FEATURE_DATA_D3D11_OPTIONS3 options3 = {FALSE};
    (void)feature(chains, "D3D11_OPTIONS3", D3D11_FEATURE_D3D11_OPTIONS3, &options3,
                  sizeof options3);
    pp_test_line(chains->run, "info: chains: device: array index from any shader %s",
                 yes_no(options3.VPAndRTArrayIndexFromAnyShaderFeedingRasterizer));
}

// What feature level 11_0 requires of the formats of the chains and of their sRGB views.
static void check_formats(struct chains *chains) {
    const UINT drawn =
        (UINT)D3D11_FORMAT_SUPPORT_TEXTURE2D | (UINT)D3D11_FORMAT_SUPPORT_SHADER_SAMPLE |
        (UINT)D3D11_FORMAT_SUPPORT_RENDER_TARGET | (UINT)D3D11_FORMAT_SUPPORT_BLENDABLE;
    const UINT shown = drawn | (UINT)D3D11_FORMAT_SUPPORT_DISPLAY;
    const struct {
        const char *name;
        DXGI_FORMAT format;
        UINT wanted;
    } formats[] = {
        {"R8G8B8A8_UNORM", DXGI_FORMAT_R8G8B8A8_UNORM, shown},
        {"B8G8R8A8_UNORM", DXGI_FORMAT_B8G8R8A8_UNORM, shown},
        {"R10G10B10A2_UNORM", DXGI_FORMAT_R10G10B10A2_UNORM, shown},
        {"R16G16B16A16_FLOAT", DXGI_FORMAT_R16G16B16A16_FLOAT, shown},
        {"R8G8B8A8_UNORM_SRGB", DXGI_FORMAT_R8G8B8A8_UNORM_SRGB, drawn},
        {"B8G8R8A8_UNORM_SRGB", DXGI_FORMAT_B8G8R8A8_UNORM_SRGB, drawn},
    };
    for (size_t index = 0U; index < sizeof formats / sizeof formats[0]; index++) {
        D3D11_FEATURE_DATA_FORMAT_SUPPORT support = {formats[index].format, 0U};
        if (feature(chains, formats[index].name, D3D11_FEATURE_FORMAT_SUPPORT, &support,
                    sizeof support)) {
            char line[120];
            (void)snprintf(line, sizeof line, "the format support is 0x%X, which lacks 0x%X",
                           support.OutFormatSupport,
                           formats[index].wanted & ~support.OutFormatSupport);
            (void)expect(
                chains, (support.OutFormatSupport & formats[index].wanted) == formats[index].wanted,
                formats[index].name, line);
        }
    }
}

static void row_device(struct chains *chains) {
    check_factories(chains);
    check_memory(chains);
    check_interfaces(chains);
    check_features(chains);
    check_formats(chains);
}

// ---- fullscreen -----------------------------------------------------------------------------

static bool lists_size(const DXGI_MODE_DESC *modes, UINT count, UINT width, UINT height) {
    for (UINT index = 0U; index < count; index++) {
        if (modes[index].Width == width && modes[index].Height == height) {
            return true;
        }
    }
    return false;
}

// The closest mode to a size must be one of the list, and that to the desktop's size must have it.
static void check_closest(struct chains *chains, IDXGIOutput *output, const DXGI_MODE_DESC *modes,
                          UINT count, struct client desktop) {
    const char *place = "FindClosestMatchingMode";
    const struct client asked_sizes[] = {desktop, {1280U, 720U}};
    for (size_t index = 0U; index < 2U; index++) {
        const DXGI_MODE_DESC asked_mode = {
            .Width = asked_sizes[index].width,
            .Height = asked_sizes[index].height,
            .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        };
        DXGI_MODE_DESC closest;
        memset(&closest, 0, sizeof closest);
        if (!succeeded(chains, place, "FindClosestMatchingMode",
                       IDXGIOutput_FindClosestMatchingMode(output, &asked_mode, &closest, NULL))) {
            continue;
        }
        (void)expect(chains, lists_size(modes, count, closest.Width, closest.Height), place,
                     "the mode that it gives is in the list");
        if (index == 0U) {
            (void)expect_number(chains, place, "the width for the desktop's size", closest.Width,
                                desktop.width);
            (void)expect_number(chains, place, "the height for the desktop's size", closest.Height,
                                desktop.height);
        }
    }
}

// The display that holds the chain: its size and its modes.
static struct client check_output(struct chains *chains, const struct chain *chain) {
    const char *place = "the output";
    struct client desktop = {0U, 0U};
    IDXGIOutput *output = NULL;
    DXGI_OUTPUT_DESC description;
    memset(&description, 0, sizeof description);
    UINT count = 0U;
    if (succeeded(chains, place, "GetContainingOutput",
                  IDXGISwapChain1_GetContainingOutput(chain->swap, &output)) &&
        succeeded(chains, place, "GetDesc", IDXGIOutput_GetDesc(output, &description))) {
        const RECT area = description.DesktopCoordinates;
        desktop =
            (struct client){(unsigned)(area.right - area.left), (unsigned)(area.bottom - area.top)};
        (void)succeeded(
            chains, place, "GetDisplayModeList (count)",
            IDXGIOutput_GetDisplayModeList(output, DXGI_FORMAT_R8G8B8A8_UNORM, 0U, &count, NULL));
    }
    pp_test_line(chains->run, "info: chains: fullscreen: a display of %u x %u with %u modes",
                 desktop.width, desktop.height, count);
    DXGI_MODE_DESC *modes = count > 0U ? calloc(count, sizeof *modes) : NULL;
    if (expect(chains, modes != NULL, place, "there is a list of modes") &&
        succeeded(chains, place, "GetDisplayModeList",
                  IDXGIOutput_GetDisplayModeList(output, DXGI_FORMAT_R8G8B8A8_UNORM, 0U, &count,
                                                 modes))) {
        (void)expect(chains, lists_size(modes, count, desktop.width, desktop.height), place,
                     "the list holds the desktop's size");
        check_closest(chains, output, modes, count, desktop);
    }
    free(modes);
    PP_QUADS_RELEASE(output);
    return desktop;
}

static void expect_state(struct chains *chains, const char *place, const struct chain *chain,
                         bool wanted) {
    BOOL full = FALSE;
    IDXGIOutput *output = NULL;
    if (succeeded(chains, place, "GetFullscreenState",
                  IDXGISwapChain1_GetFullscreenState(chain->swap, &full, &output))) {
        (void)expect(chains, (full != FALSE) == (wanted ? TRUE : FALSE), place,
                     "GetFullscreenState says which");
        (void)expect(chains, (output != NULL) == (wanted ? TRUE : FALSE), place,
                     "GetFullscreenState names a display in full screen only");
    }
    PP_QUADS_RELEASE(output);
}

// Changes the state and resizes the buffers, which a flip chain needs before its next present.
static void change_state(struct chains *chains, const char *place, struct chain *chain,
                         const struct chain_kind *kind, bool full, struct client size) {
    drop_target(chains, chain);
    if (!succeeded(chains, place, "SetFullscreenState",
                   IDXGISwapChain1_SetFullscreenState(chain->swap, full ? TRUE : FALSE, NULL))) {
        return;
    }
    pump();
    expect_state(chains, place, chain, full);
    expect_client(chains, place, size);
    const struct client none = {0U, 0U};
    resize_to(chains, place, chain, none, DXGI_FORMAT_UNKNOWN, kind, kind, size);
}

static void row_fullscreen(struct chains *chains) {
    static const struct chain_kind kind = {
        "chain in full screen",
        false,
        DXGI_SWAP_EFFECT_FLIP_DISCARD,
        2U,
        DXGI_FORMAT_R8G8B8A8_UNORM,
        DXGI_FORMAT_UNKNOWN,
        // Without the flag that allows a mode switch the display keeps its mode, so the window
        // and its buffers must get the size of the desktop.
        0U,
    };
    // Windows gives full screen to the window in the foreground only.
    (void)ShowWindow(chains->window, SW_SHOW);
    (void)SetForegroundWindow(chains->window);
    pump();
    struct chain chain;
    if (!open_chain(chains, &kind, &chain)) {
        pp_test_line(chains->run, "info: chains: fullscreen: a display of 0 x 0 with 0 modes");
        return;
    }
    const struct client desktop = check_output(chains, &chain);
    const struct client window_size = {WIDTH, HEIGHT};
    present_frames(chains, "before full screen", &chain, FRAMES);
    change_state(chains, "full screen", &chain, &kind, true, desktop);
    change_state(chains, "back in the window", &chain, &kind, false, window_size);
    // A chain must not be released in full screen, whatever failed above.
    (void)IDXGISwapChain1_SetFullscreenState(chain.swap, FALSE, NULL);
    close_chain(chains, &chain);
}

// ---- borderless -----------------------------------------------------------------------------

static void cover_monitor(struct chains *chains, struct chain *chain, const struct chain_kind *kind,
                          const RECT *monitor) {
    const char *place = "over the monitor";
    const struct client size = {
        (unsigned)(monitor->right - monitor->left),
        (unsigned)(monitor->bottom - monitor->top),
    };
    const DWORD style = (DWORD)GetWindowLongPtrW(chains->window, GWL_STYLE);
    g_size_messages = 0U;
    (void)SetWindowLongPtrW(chains->window, GWL_STYLE,
                            (LONG_PTR)((style & ~(DWORD)WS_OVERLAPPEDWINDOW) | (DWORD)WS_POPUP));
    (void)expect(chains,
                 SetWindowPos(chains->window, HWND_TOP, (int)monitor->left, (int)monitor->top,
                              (int)size.width, (int)size.height,
                              SWP_FRAMECHANGED | SWP_SHOWWINDOW) != FALSE,
                 place, "SetWindowPos succeeds");
    pump();
    (void)expect(chains, g_size_messages > 0U, place, "WM_SIZE arrived");
    (void)expect_number(chains, place, "the width of WM_SIZE", g_sized.width, size.width);
    (void)expect_number(chains, place, "the height of WM_SIZE", g_sized.height, size.height);
    expect_client(chains, place, size);
    POINT corner = {0, 0};
    (void)ClientToScreen(chains->window, &corner);
    (void)expect(chains, (corner.x == monitor->left && corner.y == monitor->top) != 0, place,
                 "the client area starts at the monitor's corner");
    resize_to(chains, place, chain, g_sized, DXGI_FORMAT_UNKNOWN, kind, kind, size);
}

static void row_borderless(struct chains *chains) {
    static const struct chain_kind kind = {
        "chain of the borderless window",
        false,
        DXGI_SWAP_EFFECT_FLIP_DISCARD,
        2U,
        DXGI_FORMAT_B8G8R8A8_UNORM,
        DXGI_FORMAT_UNKNOWN,
        0U,
    };
    (void)ShowWindow(chains->window, SW_SHOW);
    pump();
    MONITORINFO info = {.cbSize = sizeof info};
    const bool found = GetMonitorInfoW(MonitorFromWindow(chains->window, MONITOR_DEFAULTTONEAREST),
                                       &info) != FALSE;
    pp_test_line(chains->run, "info: chains: borderless: a monitor of %ld x %ld",
                 info.rcMonitor.right - info.rcMonitor.left,
                 info.rcMonitor.bottom - info.rcMonitor.top);
    struct chain chain;
    if (!expect(chains, found, "the monitor", "GetMonitorInfoW succeeds") ||
        !open_chain(chains, &kind, &chain)) {
        return;
    }
    present_frames(chains, "in the frame", &chain, FRAMES);
    const LONG_PTR style = GetWindowLongPtrW(chains->window, GWL_STYLE);
    RECT place = {0, 0, 0, 0};
    (void)GetWindowRect(chains->window, &place);
    cover_monitor(chains, &chain, &kind, &info.rcMonitor);
    (void)SetWindowLongPtrW(chains->window, GWL_STYLE, style);
    (void)SetWindowPos(chains->window, HWND_TOP, (int)place.left, (int)place.top,
                       (int)(place.right - place.left), (int)(place.bottom - place.top),
                       SWP_FRAMECHANGED);
    pump();
    const struct client window_size = {WIDTH, HEIGHT};
    const struct client none = {0U, 0U};
    expect_client(chains, "back in the frame", window_size);
    resize_to(chains, "back in the frame", &chain, none, DXGI_FORMAT_UNKNOWN, &kind, &kind,
              window_size);
    close_chain(chains, &chain);
}

// ---- The run --------------------------------------------------------------------------------

struct row {
    const char *name;
    void (*run)(struct chains *chains);
    bool by_default;
};

static const struct row rows[] = {
    {"made", row_made, true},
    {"waitable", row_waitable, true},
    {"presents", row_presents, true},
    {"sizes", row_sizes, true},
    {"flags", row_flags, true},
    {"strict", row_strict, false},
    {"target", row_target, false},
    {"device", row_device, true},
    {"fullscreen", row_fullscreen, false},
    {"borderless", row_borderless, false},
};

#define ROWS (sizeof rows / sizeof rows[0])

// Fills the chosen rows from the arguments; without a name the default ones are chosen.
static bool parse_arguments(int argc, char *const *argv, bool *warp, bool *chosen) {
    bool named = false;
    for (int index = 1; index < argc; index++) {
        if (strcmp(argv[index], "--warp") == 0) {
            *warp = true;
            continue;
        }
        size_t row = 0U;
        while (row < ROWS && strcmp(argv[index], rows[row].name) != 0) {
            row++;
        }
        if (row == ROWS) {
            (void)fprintf(stderr, "swap_chains: unknown argument: %s\n", argv[index]);
            return false;
        }
        chosen[row] = true;
        named = true;
    }
    for (size_t row = 0U; row < ROWS && !named; row++) {
        chosen[row] = rows[row].by_default;
    }
    return true;
}

// The factory of the device's adapter, which is where an engine that made its device first goes.
static IDXGIFactory2 *factory_of(struct chains *chains) {
    IDXGIDevice *device = required(chains, chains->gpu.device, &IID_IDXGIDevice, "IDXGIDevice");
    IDXGIAdapter *adapter = NULL;
    IDXGIFactory2 *factory = NULL;
    if (device != NULL &&
        succeeded(chains, "adapter", "GetAdapter", IDXGIDevice_GetAdapter(device, &adapter))) {
        (void)succeeded(chains, "adapter", "GetParent",
                        IDXGIAdapter_GetParent(adapter, &IID_IDXGIFactory2, (void **)&factory));
    }
    PP_QUADS_RELEASE(adapter);
    PP_QUADS_RELEASE(device);
    return factory;
}

static void run_rows(struct chains *chains, const bool *chosen) {
    for (size_t index = 0U; index < ROWS; index++) {
        if (!chosen[index]) {
            continue;
        }
        const unsigned failures = chains->run->failures;
        chains->row = rows[index].name;
        pp_test_line(chains->run, "chains: %s: drawing", chains->row);
        rows[index].run(chains);
        pp_test_line(chains->run, "chains: %s: %s", chains->row,
                     pp_test_verdict(chains->run->failures == failures));
    }
}

int main(int argc, char **argv) {
    bool warp = false;
    bool chosen[ROWS] = {false};
    if (!parse_arguments(argc, argv, &warp, chosen)) {
        return 2;
    }
    struct pp_test_run run = {"swap_chains", 0U, false};
    pp_test_line(&run, "chains: an %s build", PP_TEST_ARCHITECTURE);
    // As engines do, so that the window, the monitor and the display modes are in one unit.
    (void)SetProcessDPIAware();

    struct chains chains = {.run = &run, .row = "start"};
    chains.window = make_window();
    if (expect(&chains, chains.window != NULL, "the window", "it is made") &&
        pp_quads_create_device(&run, &chains.gpu, warp, 0U)) {
        pp_test_line(&run, "info: chains: feature level 0x%X", (unsigned)chains.gpu.level);
        chains.factory = factory_of(&chains);
        if (chains.factory != NULL) {
            expect_client(&chains, "the window", (struct client){WIDTH, HEIGHT});
            run_rows(&chains, chosen);
        }
    }
    PP_QUADS_RELEASE(chains.factory);
    pp_quads_release_device(&chains.gpu);
    if (chains.window != NULL) {
        (void)DestroyWindow(chains.window);
    }
    return pp_test_finish(&run, 0);
}
