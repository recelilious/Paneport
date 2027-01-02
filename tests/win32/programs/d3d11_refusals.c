// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3d11_refusals.exe: calls of Direct3D 11 and DXGI that Windows refuses politely or answers in a
// way of its own. After each refused call a normal draw on the same device must still give the
// right pixels, which shows that the device lives. Each step has a device of its own, because a
// fault in some of them ends the program or the device. Some steps make windows, which are small
// or hidden and do not take the focus. The arguments name steps; without one, all run.
//
//   refused-textures      texture descriptions that no texture can have, and two that look odd and
//                         are right
//   refused-views         views of levels and slices that the texture does not have, and of buffers
//                         in formats that no buffer has
//   failed-map            what a Map that fails leaves in its answer
//   unissued-queries      occlusion and timestamp queries that were never ended
//   target-without-alpha  blending by the alpha of a B8G8R8X8 target, which counts as 1
//   empty-sampler         a draw with no sampler bound, which filters linearly and clamps
//   mips-without-flag     GenerateMips where Windows ignores it
//   memory-event          the memory budget event without an event or a cookie
//   latency-zero          a maximum frame latency of 0 and one above 16
//   other-buffers         GetBuffer of the buffers after the first
//   staging-surface       the surfaces of staging textures
//   empty-window          a swap chain of a window without an area, and one without a size that
//                         starts in full screen, which takes the display for a moment
//   refused-samples       sample counts that the device does not have
//
// Each step prints a line before it runs, so that a crash names it, and one with its verdict:
// pass, fail, or left out when a call failed and nothing was wrong, or when it did not run. Lines
// that start with "info: " say what Windows does not promise; there is the same number of them on
// every machine.
//
//   --warp         uses Microsoft's software device
//   --wrong-value  the first comparison of the run expects another value, so that the run fails
//   --survive      a step that is wrong or left out does not fail the run; wrong replaces fail

#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11_4.h>
#include <dxgi1_6.h>

#include "d3d11_quads.h"
#include "test_output.h"

// The side of the target of the draw that shows that a device lives.
#define SIDE 48U
#define PIXELS ((size_t)SIDE * SIDE)
// How many wrong values of one step are printed. The others only count.
#define PRINTED_MAX 8U
// How long a query may take.
#define LIMIT_MS 5000U
// A value that no call writes, to see whether one did.
#define UNWRITTEN 0x5A5A5A5AU
// Above D3D11_MAX_MULTISAMPLE_SAMPLE_COUNT, so that no device has it.
#define TOO_MANY_SAMPLES 33U

static const struct pp_quads_color grey = {60U, 60U, 60U, 255U};
static const struct pp_quads_color red = {255U, 0U, 0U, 255U};
static const struct pp_quads_color green = {0U, 255U, 0U, 255U};
static const struct pp_quads_color blue = {0U, 0U, 255U, 255U};
static const struct pp_quads_rect no_texture = {0.0F, 0.0F, 1.0F, 1.0F};

// What a step uses. Its device and the objects for quads are made anew for each step.
struct refusals {
    struct pp_test_run *run;
    struct pp_quads_gpu gpu;
    bool warp;
    bool survive;
    // --wrong-value, until a comparison has used it.
    bool wrong_value;
    const char *step;
    unsigned wrong;
    // The step did not run, for a reason that it printed.
    bool left_out;
    ID3D11VertexShader *quad_shader;
    ID3D11InputLayout *quad_layout;
    ID3D11PixelShader *color_shader;
    // The target and the quad of the draw that shows that the device lives.
    struct pp_quads_texture proof;
    ID3D11Buffer *proof_quad;
};

// ---- Outcomes and comparisons ---------------------------------------------------------------

static bool succeeded(struct refusals *refusals, const char *call, HRESULT result) {
    return pp_quads_succeeded(refusals->run, &refusals->gpu, call, result);
}

// Counts a wrong value of the step, and prints it while the step has printed only a few.
static void wrong(struct refusals *refusals, const char *part, const char *what) {
    char text[256];
    (void)snprintf(text, sizeof text, "refusals: %s: %s: %s", refusals->step, part, what);
    refusals->wrong++;
    if (refusals->wrong <= PRINTED_MAX) {
        (void)pp_test_check(refusals->run, false, text);
    } else {
        refusals->run->failures++;
    }
}

// True once with --wrong-value, for the first comparison of the run.
static bool take_wrong_value(struct refusals *refusals) {
    const bool taken = refusals->wrong_value;
    refusals->wrong_value = false;
    return taken;
}

static void expect_number(struct refusals *refusals, const char *part, uint64_t is,
                          uint64_t wanted) {
    const uint64_t value = take_wrong_value(refusals) ? wanted + 1U : wanted;
    if (is != value) {
        char what[128];
        (void)snprintf(what, sizeof what, "0x%llX, not 0x%llX", (unsigned long long)is,
                       (unsigned long long)value);
        wrong(refusals, part, what);
    }
}

static void expect_result(struct refusals *refusals, const char *part, HRESULT is, HRESULT wanted) {
    expect_number(refusals, part, (uint32_t)is, (uint32_t)wanted);
}

static void expect_failure(struct refusals *refusals, const char *part, HRESULT result) {
    const bool passed = SUCCEEDED(result) != 0;
    if (passed != take_wrong_value(refusals)) {
        char what[64];
        (void)snprintf(what, sizeof what, "HRESULT 0x%08lX is no failure", (unsigned long)result);
        wrong(refusals, part, what);
    }
}

// Compares words in the bits of the mask.
static void expect_words(struct refusals *refusals, const char *part, const uint32_t *is,
                         const uint32_t *wanted, size_t count, uint32_t mask) {
    for (size_t at = 0U; at < count; at++) {
        uint32_t value = wanted[at];
        if (take_wrong_value(refusals)) {
            value ^= 1U;
        }
        if ((is[at] & mask) != (value & mask)) {
            char what[128];
            (void)snprintf(what, sizeof what, "word %u is 0x%08X, not 0x%08X", (unsigned)at,
                           (unsigned)(is[at] & mask), (unsigned)(value & mask));
            wrong(refusals, part, what);
        }
    }
}

static uint32_t pack(struct pp_quads_color color) {
    uint32_t word = 0U;
    memcpy(&word, &color, sizeof word);
    return word;
}

static void color_floats(struct pp_quads_color color, float floats[4]) {
    floats[0] = (float)color.red / 255.0F;
    floats[1] = (float)color.green / 255.0F;
    floats[2] = (float)color.blue / 255.0F;
    floats[3] = (float)color.alpha / 255.0F;
}

// ---- Reading back ---------------------------------------------------------------------------

static bool map_read(struct refusals *refusals, ID3D11Resource *resource, UINT subresource,
                     D3D11_MAPPED_SUBRESOURCE *mapped) {
    return succeeded(refusals, "ID3D11DeviceContext::Map",
                     ID3D11DeviceContext_Map(refusals->gpu.context, resource, subresource,
                                             D3D11_MAP_READ, 0U, mapped));
}

// Reads rows of row_bytes bytes of one level of a 2D texture of one slice, through a staging
// texture, into one block with no gap. After a failure the bytes are 0.
static void read_level(struct refusals *refusals, ID3D11Texture2D *texture, UINT level,
                       size_t row_bytes, size_t rows, void *out) {
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(texture, &description);
    memset(out, 0, row_bytes * rows);
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.MiscFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Texture2D *staging = NULL;
    if (!succeeded(
            refusals, "ID3D11Device::CreateTexture2D (staging)",
            ID3D11Device_CreateTexture2D(refusals->gpu.device, &description, NULL, &staging))) {
        return;
    }
    ID3D11DeviceContext_CopyResource(refusals->gpu.context, (ID3D11Resource *)staging,
                                     (ID3D11Resource *)texture);
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (map_read(refusals, (ID3D11Resource *)staging, level, &mapped)) {
        for (size_t row = 0U; row < rows; row++) {
            memcpy((uint8_t *)out + (row * row_bytes),
                   (const uint8_t *)mapped.pData + (row * mapped.RowPitch), row_bytes);
        }
        ID3D11DeviceContext_Unmap(refusals->gpu.context, (ID3D11Resource *)staging, level);
    }
    PP_QUADS_RELEASE(staging);
}

// ---- Quads ----------------------------------------------------------------------------------

// Makes the shaders and the layout that draw a quad of one color on the step's device, once.
static bool make_quad_objects(struct refusals *refusals) {
    if (refusals->color_shader != NULL) {
        return (refusals->quad_layout != NULL) != 0;
    }
    ID3D10Blob *code =
        pp_quads_compile(refusals->run, &refusals->gpu, pp_quads_hlsl(), "vs_quad", "vs_4_0");
    if (code == NULL) {
        return false;
    }
    if (succeeded(refusals, "ID3D11Device::CreateVertexShader",
                  ID3D11Device_CreateVertexShader(
                      refusals->gpu.device, ID3D10Blob_GetBufferPointer(code),
                      ID3D10Blob_GetBufferSize(code), NULL, &refusals->quad_shader))) {
        refusals->quad_layout =
            pp_quads_layout(refusals->run, &refusals->gpu, code, DXGI_FORMAT_R8G8B8A8_UNORM);
    }
    PP_QUADS_RELEASE(code);
    refusals->color_shader =
        pp_quads_pixel_shader(refusals->run, &refusals->gpu, pp_quads_hlsl(), "ps_color");
    return (refusals->quad_layout != NULL && refusals->color_shader != NULL) != 0;
}

static void set_viewport(ID3D11DeviceContext *context, unsigned width, unsigned height) {
    const D3D11_VIEWPORT viewport = {
        .Width = (float)width,
        .Height = (float)height,
        .MaxDepth = 1.0F,
    };
    ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
}

// Binds what draws quads into a target of width by height pixels.
static void bind_quads(const struct refusals *refusals, ID3D11DeviceContext *context,
                       unsigned width, unsigned height) {
    ID3D11DeviceContext_IASetInputLayout(context, refusals->quad_layout);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
    ID3D11DeviceContext_VSSetShader(context, refusals->quad_shader, NULL, 0U);
    ID3D11DeviceContext_PSSetShader(context, refusals->color_shader, NULL, 0U);
    set_viewport(context, width, height);
}

static ID3D11Buffer *make_quad(struct refusals *refusals, unsigned width, unsigned height,
                               struct pp_quads_rect place, struct pp_quads_color color) {
    struct pp_quads_vertex corners[PP_QUADS_STRIP_VERTICES];
    pp_quads_corners(corners, width, height, place, no_texture, 0.0F, color);
    return pp_quads_buffer(refusals->run, &refusals->gpu, D3D11_USAGE_DEFAULT,
                           D3D11_BIND_VERTEX_BUFFER, sizeof corners, corners);
}

static void draw_quad(ID3D11DeviceContext *context, ID3D11Buffer *quad) {
    const UINT stride = sizeof(struct pp_quads_vertex);
    const UINT offset = 0U;
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &quad, &stride, &offset);
    ID3D11DeviceContext_Draw(context, PP_QUADS_STRIP_VERTICES, 0U);
}

static void clear_target(ID3D11DeviceContext *context, ID3D11RenderTargetView *target,
                         struct pp_quads_color color) {
    float floats[4];
    color_floats(color, floats);
    ID3D11DeviceContext_ClearRenderTargetView(context, target, floats);
}

// A normal draw after what went before: the context's state is cleared, a green quad is drawn on
// grey, and every pixel is compared.
static void still_draws(struct refusals *refusals, const char *part) {
    static const struct pp_quads_rect place = {8.0F, 8.0F, 40.0F, 40.0F};
    static uint32_t is[PIXELS];
    static uint32_t wanted[PIXELS];
    if (!make_quad_objects(refusals)) {
        return;
    }
    if (refusals->proof.texture == NULL) {
        if (!pp_quads_target(refusals->run, &refusals->gpu, SIDE, SIDE, DXGI_FORMAT_R8G8B8A8_UNORM,
                             &refusals->proof)) {
            return;
        }
        refusals->proof_quad = make_quad(refusals, SIDE, SIDE, place, green);
    }
    ID3D11DeviceContext *context = refusals->gpu.context;
    ID3D11DeviceContext_ClearState(context);
    ID3D11DeviceContext_OMSetRenderTargets(context, 1U, &refusals->proof.target, NULL);
    bind_quads(refusals, context, SIDE, SIDE);
    clear_target(context, refusals->proof.target, grey);
    draw_quad(context, refusals->proof_quad);
    for (size_t at = 0U; at < PIXELS; at++) {
        const size_t x = at % SIDE;
        const size_t y = at / SIDE;
        wanted[at] = pack(x >= 8U && x < 40U && y >= 8U && y < 40U ? green : grey);
    }
    read_level(refusals, refusals->proof.texture, 0U, (size_t)SIDE * sizeof is[0], SIDE, is);
    char name[160];
    (void)snprintf(name, sizeof name, "a draw after %s", part);
    expect_words(refusals, name, is, wanted, PIXELS, 0xFFFFFFFFU);
}

// A call that Windows answers with this result, and after which the device still draws.
static void refused(struct refusals *refusals, const char *part, HRESULT result, HRESULT wanted) {
    expect_result(refusals, part, result, wanted);
    still_draws(refusals, part);
}

// ---- Windows --------------------------------------------------------------------------------

#define WINDOW_WIDTH 160
#define WINDOW_HEIGHT 90

static void pump(void) {
    MSG message;
    while (PeekMessageW(&message, NULL, 0U, 0U, PM_REMOVE) != FALSE) {
        (void)TranslateMessage(&message);
        (void)DispatchMessageW(&message);
    }
}

// A small window that is shown without the focus, or, without an area, a popup that is not shown.
static HWND make_window(struct refusals *refusals, bool empty) {
    const WNDCLASSEXW class = {
        .cbSize = sizeof class,
        .lpfnWndProc = DefWindowProcW,
        .hInstance = GetModuleHandleW(NULL),
        .lpszClassName = L"PaneportRefusals",
    };
    static bool registered;
    if (!registered) {
        registered = RegisterClassExW(&class) != 0U;
    }
    HWND window = CreateWindowExW(
        0U, class.lpszClassName, L"refusals", empty ? WS_POPUP : WS_OVERLAPPEDWINDOW, 0, 0,
        empty ? 0 : WINDOW_WIDTH, empty ? 0 : WINDOW_HEIGHT, NULL, NULL, class.hInstance, NULL);
    if (window == NULL) {
        wrong(refusals, "a window", "CreateWindowExW failed");
    } else if (!empty) {
        (void)ShowWindow(window, SW_SHOWNOACTIVATE);
    }
    pump();
    return window;
}

static void close_window(HWND window) {
    if (window != NULL) {
        (void)DestroyWindow(window);
        pump();
    }
}

static IDXGIFactory2 *make_factory(struct refusals *refusals) {
    IDXGIFactory2 *factory = NULL;
    (void)succeeded(refusals, "CreateDXGIFactory1",
                    CreateDXGIFactory1(&IID_IDXGIFactory2, (void **)&factory));
    return factory;
}

// A swap chain through IDXGIFactory::CreateSwapChain.
static HRESULT make_chain(struct refusals *refusals, IDXGIFactory2 *factory, HWND window,
                          DXGI_SWAP_EFFECT effect, UINT buffers, UINT samples,
                          IDXGISwapChain **chain) {
    DXGI_SWAP_CHAIN_DESC description = {
        .BufferDesc = {.Format = DXGI_FORMAT_R8G8B8A8_UNORM},
        .SampleDesc = {.Count = samples, .Quality = 0U},
        .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
        .BufferCount = buffers,
        .OutputWindow = window,
        .Windowed = TRUE,
        .SwapEffect = effect,
    };
    return IDXGIFactory2_CreateSwapChain(factory, (IUnknown *)refusals->gpu.device, &description,
                                         chain);
}

// ---- refused-textures -----------------------------------------------------------------------

// A 2D texture that Windows refuses.
struct texture_case {
    const char *name;
    UINT width;
    UINT height;
    UINT levels;
    UINT slices;
    DXGI_FORMAT format;
    UINT samples;
    D3D11_USAGE usage;
    UINT bind;
    UINT cpu;
    UINT misc;
};

#define SRV ((UINT)D3D11_BIND_SHADER_RESOURCE)
#define RTV ((UINT)D3D11_BIND_RENDER_TARGET)
#define UAV ((UINT)D3D11_BIND_UNORDERED_ACCESS)
#define DSV ((UINT)D3D11_BIND_DEPTH_STENCIL)
#define CUBE ((UINT)D3D11_RESOURCE_MISC_TEXTURECUBE)
#define WRITE ((UINT)D3D11_CPU_ACCESS_WRITE)
#define RGBA DXGI_FORMAT_R8G8B8A8_UNORM

static const struct texture_case texture_cases[] = {
    {"more levels than the size has", 16U, 16U, 6U, 1U, RGBA, 1U, D3D11_USAGE_DEFAULT, SRV, 0U, 0U},
    {"a width above 16384", 16385U, 4U, 1U, 1U, RGBA, 1U, D3D11_USAGE_DEFAULT, SRV, 0U, 0U},
    {
        "a height above 16384",
        4U,
        16385U,
        1U,
        1U,
        RGBA,
        1U,
        D3D11_USAGE_DEFAULT,
        SRV,
        0U,
        0U,
    },
    {
        "an array above 2048",
        4U,
        4U,
        1U,
        2049U,
        RGBA,
        1U,
        D3D11_USAGE_DEFAULT,
        SRV,
        0U,
        0U,
    },
    {
        "a cube with unequal sides",
        16U,
        8U,
        1U,
        6U,
        RGBA,
        1U,
        D3D11_USAGE_DEFAULT,
        SRV,
        0U,
        CUBE,
    },
    {
        "a cube of five faces",
        8U,
        8U,
        1U,
        5U,
        RGBA,
        1U,
        D3D11_USAGE_DEFAULT,
        SRV,
        0U,
        CUBE,
    },
    {
        "two levels with four samples",
        16U,
        16U,
        2U,
        1U,
        RGBA,
        4U,
        D3D11_USAGE_DEFAULT,
        RTV,
        0U,
        0U,
    },
    {
        "BC1 as a target",
        16U,
        16U,
        1U,
        1U,
        DXGI_FORMAT_BC1_UNORM,
        1U,
        D3D11_USAGE_DEFAULT,
        RTV,
        0U,
        0U,
    },
    {
        "BC3 with unordered access",
        16U,
        16U,
        1U,
        1U,
        DXGI_FORMAT_BC3_UNORM,
        1U,
        D3D11_USAGE_DEFAULT,
        UAV,
        0U,
        0U,
    },
    {
        "BC1 with four samples",
        16U,
        16U,
        1U,
        1U,
        DXGI_FORMAT_BC1_UNORM,
        4U,
        D3D11_USAGE_DEFAULT,
        SRV,
        0U,
        0U,
    },
    {
        "dynamic D16_UNORM",
        4U,
        4U,
        1U,
        1U,
        DXGI_FORMAT_D16_UNORM,
        1U,
        D3D11_USAGE_DYNAMIC,
        DSV,
        0U,
        0U,
    },
    {
        "dynamic D32_FLOAT",
        4U,
        4U,
        1U,
        1U,
        DXGI_FORMAT_D32_FLOAT,
        1U,
        D3D11_USAGE_DYNAMIC,
        DSV,
        WRITE,
        0U,
    },
    {
        "dynamic R16_TYPELESS for depth",
        4U,
        4U,
        1U,
        1U,
        DXGI_FORMAT_R16_TYPELESS,
        1U,
        D3D11_USAGE_DYNAMIC,
        DSV,
        WRITE,
        0U,
    },
    {
        "dynamic R32_TYPELESS for depth",
        4U,
        4U,
        1U,
        1U,
        DXGI_FORMAT_R32_TYPELESS,
        1U,
        D3D11_USAGE_DYNAMIC,
        DSV,
        WRITE,
        0U,
    },
    {
        "a color format for depth",
        16U,
        16U,
        1U,
        1U,
        RGBA,
        1U,
        D3D11_USAGE_DEFAULT,
        DSV,
        0U,
        0U,
    },
};

static D3D11_TEXTURE2D_DESC texture_description(const struct texture_case *kind) {
    return (D3D11_TEXTURE2D_DESC){
        .Width = kind->width,
        .Height = kind->height,
        .MipLevels = kind->levels,
        .ArraySize = kind->slices,
        .Format = kind->format,
        .SampleDesc =
            {
                .Count = kind->samples,
                .Quality = 0U,
            },
        .Usage = kind->usage,
        .BindFlags = kind->bind,
        .CPUAccessFlags = kind->cpu,
        .MiscFlags = kind->misc,
    };
}

static void refused_lines_and_volumes(struct refusals *refusals) {
    ID3D11Device *device = refusals->gpu.device;
    const D3D11_TEXTURE1D_DESC lines[3] = {
        {
            16U,
            6U,
            1U,
            RGBA,
            D3D11_USAGE_DEFAULT,
            SRV,
            0U,
            0U,
        },
        {
            16385U,
            1U,
            1U,
            RGBA,
            D3D11_USAGE_DEFAULT,
            SRV,
            0U,
            0U,
        },
        {
            4U,
            1U,
            1U,
            DXGI_FORMAT_D16_UNORM,
            D3D11_USAGE_DYNAMIC,
            DSV,
            WRITE,
            0U,
        },
    };
    static const char *const line_names[3] = {
        "a 1D texture with more levels than its size has",
        "a 1D texture wider than 16384",
        "a dynamic 1D texture of D16_UNORM",
    };
    for (unsigned index = 0U; index < 3U; index++) {
        ID3D11Texture1D *line = NULL;
        const HRESULT result = ID3D11Device_CreateTexture1D(device, &lines[index], NULL, &line);
        PP_QUADS_RELEASE(line);
        refused(refusals, line_names[index], result, E_INVALIDARG);
    }
    const D3D11_TEXTURE3D_DESC volumes[2] = {
        {
            4U,
            4U,
            4U,
            1U,
            DXGI_FORMAT_D24_UNORM_S8_UINT,
            D3D11_USAGE_DEFAULT,
            DSV,
            0U,
            0U,
        },
        {
            2049U,
            4U,
            4U,
            1U,
            RGBA,
            D3D11_USAGE_DEFAULT,
            SRV,
            0U,
            0U,
        },
    };
    static const char *const volume_names[2] = {
        "a 3D texture of D24S8",
        "a 3D texture wider than 2048",
    };
    for (unsigned index = 0U; index < 2U; index++) {
        ID3D11Texture3D *volume = NULL;
        const HRESULT result = ID3D11Device_CreateTexture3D(device, &volumes[index], NULL, &volume);
        PP_QUADS_RELEASE(volume);
        refused(refusals, volume_names[index], result, E_INVALIDARG);
    }
}

// Descriptions that look odd and that Windows takes.
static void taken_textures(struct refusals *refusals) {
    ID3D11Device *device = refusals->gpu.device;
    const D3D11_TEXTURE3D_DESC deep = {
        4U, 4U, 16U, 0U, RGBA, D3D11_USAGE_DEFAULT, SRV, 0U, 0U,
    };
    ID3D11Texture3D *volume = NULL;
    if (succeeded(refusals, "ID3D11Device::CreateTexture3D (all levels)",
                  ID3D11Device_CreateTexture3D(device, &deep, NULL, &volume))) {
        D3D11_TEXTURE3D_DESC is;
        ID3D11Texture3D_GetDesc(volume, &is);
        expect_number(refusals, "the levels of a deep 3D texture", is.MipLevels, 5U);
    }
    PP_QUADS_RELEASE(volume);
    const struct texture_case seven = {
        "a cube of seven faces", 8U, 8U, 1U, 7U, RGBA, 1U, D3D11_USAGE_DEFAULT, SRV, 0U, CUBE,
    };
    D3D11_TEXTURE2D_DESC description = texture_description(&seven);
    ID3D11Texture2D *texture = NULL;
    expect_result(refusals, seven.name,
                  ID3D11Device_CreateTexture2D(device, &description, NULL, &texture), S_OK);
    PP_QUADS_RELEASE(texture);
    const struct texture_case samples = {
        "all levels with four samples",
        16U,
        16U,
        0U,
        1U,
        RGBA,
        4U,
        D3D11_USAGE_DEFAULT,
        RTV,
        0U,
        0U,
    };
    description = texture_description(&samples);
    const HRESULT result = ID3D11Device_CreateTexture2D(device, &description, NULL, &texture);
    pp_test_line(refusals->run, "info: refusals: %s: %s: 0x%08lX", refusals->step, samples.name,
                 (unsigned long)result);
    PP_QUADS_RELEASE(texture);
    still_draws(refusals, samples.name);
}

static void refused_textures(struct refusals *refusals) {
    for (unsigned index = 0U; index < sizeof texture_cases / sizeof texture_cases[0]; index++) {
        const D3D11_TEXTURE2D_DESC description = texture_description(&texture_cases[index]);
        // Microsoft's software device makes textures of any size that fits into memory.
        if (refusals->warp && (description.Width > 16384U || description.Height > 16384U)) {
            continue;
        }
        ID3D11Texture2D *texture = NULL;
        const HRESULT result =
            ID3D11Device_CreateTexture2D(refusals->gpu.device, &description, NULL, &texture);
        PP_QUADS_RELEASE(texture);
        refused(refusals, texture_cases[index].name, result, E_INVALIDARG);
    }
    refused_lines_and_volumes(refusals);
    taken_textures(refusals);
}

// ---- refused-views --------------------------------------------------------------------------

#define VIEWED_LEVELS 3U
#define VIEWED_SLICES 4U

// A view of a texture of three levels and four slices: its first level and count of levels, which
// only a shader resource view has, and its first slice and count of slices.
struct view_case {
    const char *name;
    UINT level;
    UINT levels;
    UINT slice;
    UINT slices;
};

static const struct view_case shader_views[] = {
    {"a shader view of level 3", 3U, 1U, 0U, 1U},
    {"a shader view of four levels", 0U, 4U, 0U, 1U},
    {"a shader view of no level", 0U, 0U, 0U, 1U},
    {"a shader view of slice 4", 0U, 1U, 4U, 1U},
    {"a shader view of five slices", 0U, 1U, 0U, 5U},
    {"a shader view of slices that wrap around", 0U, 1U, 0xFFFFFFFFU, 2U},
};

static const struct view_case output_views[] = {
    {"level 3", 3U, 1U, 0U, 1U},
    {"slice 4", 0U, 1U, 4U, 1U},
    {"three slices from slice 2", 0U, 1U, 2U, 3U},
};

static ID3D11Texture2D *make_viewed(struct refusals *refusals, DXGI_FORMAT format, UINT bind) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = 16U,
        .Height = 16U,
        .MipLevels = VIEWED_LEVELS,
        .ArraySize = VIEWED_SLICES,
        .Format = format,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = bind,
    };
    ID3D11Texture2D *texture = NULL;
    (void)succeeded(
        refusals, "ID3D11Device::CreateTexture2D (viewed)",
        ID3D11Device_CreateTexture2D(refusals->gpu.device, &description, NULL, &texture));
    return texture;
}

static HRESULT try_shader_view(struct refusals *refusals, ID3D11Resource *texture,
                               const struct view_case *kind) {
    const D3D11_SHADER_RESOURCE_VIEW_DESC description = {
        .Format = RGBA,
        .ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2DARRAY,
        .Texture2DArray = {kind->level, kind->levels, kind->slice, kind->slices},
    };
    ID3D11ShaderResourceView *view = NULL;
    const HRESULT result =
        ID3D11Device_CreateShaderResourceView(refusals->gpu.device, texture, &description, &view);
    PP_QUADS_RELEASE(view);
    return result;
}

static HRESULT try_target_view(struct refusals *refusals, ID3D11Resource *texture,
                               const struct view_case *kind) {
    const D3D11_RENDER_TARGET_VIEW_DESC description = {
        .Format = RGBA,
        .ViewDimension = D3D11_RTV_DIMENSION_TEXTURE2DARRAY,
        .Texture2DArray = {kind->level, kind->slice, kind->slices},
    };
    ID3D11RenderTargetView *view = NULL;
    const HRESULT result =
        ID3D11Device_CreateRenderTargetView(refusals->gpu.device, texture, &description, &view);
    PP_QUADS_RELEASE(view);
    return result;
}

static HRESULT try_unordered_view(struct refusals *refusals, ID3D11Resource *texture,
                                  const struct view_case *kind) {
    const D3D11_UNORDERED_ACCESS_VIEW_DESC description = {
        .Format = RGBA,
        .ViewDimension = D3D11_UAV_DIMENSION_TEXTURE2DARRAY,
        .Texture2DArray = {kind->level, kind->slice, kind->slices},
    };
    ID3D11UnorderedAccessView *view = NULL;
    const HRESULT result =
        ID3D11Device_CreateUnorderedAccessView(refusals->gpu.device, texture, &description, &view);
    PP_QUADS_RELEASE(view);
    return result;
}

static HRESULT try_depth_view(struct refusals *refusals, ID3D11Resource *texture,
                              const struct view_case *kind) {
    const D3D11_DEPTH_STENCIL_VIEW_DESC description = {
        .Format = DXGI_FORMAT_D32_FLOAT,
        .ViewDimension = D3D11_DSV_DIMENSION_TEXTURE2DARRAY,
        .Texture2DArray = {kind->level, kind->slice, kind->slices},
    };
    ID3D11DepthStencilView *view = NULL;
    const HRESULT result =
        ID3D11Device_CreateDepthStencilView(refusals->gpu.device, texture, &description, &view);
    PP_QUADS_RELEASE(view);
    return result;
}

typedef HRESULT (*view_try)(struct refusals *refusals, ID3D11Resource *texture,
                            const struct view_case *kind);

// Tries each view of the cases, which must be refused, and the last level and slice, which must be
// taken.
static void try_views(struct refusals *refusals, const char *kind_name, ID3D11Texture2D *texture,
                      view_try make, const struct view_case *cases, size_t count) {
    static const struct view_case last = {"the last level and slice", 2U, 1U, 3U, 1U};
    if (texture == NULL) {
        return;
    }
    char part[96];
    for (size_t index = 0U; index < count; index++) {
        (void)snprintf(part, sizeof part, "%s: %s", kind_name, cases[index].name);
        refused(refusals, part, make(refusals, (ID3D11Resource *)texture, &cases[index]),
                E_INVALIDARG);
    }
    (void)snprintf(part, sizeof part, "%s: %s", kind_name, last.name);
    expect_result(refusals, part, make(refusals, (ID3D11Resource *)texture, &last), S_OK);
}

static void refused_buffer_views(struct refusals *refusals) {
    static const struct {
        const char *name;
        DXGI_FORMAT format;
    } formats[3] = {
        {"a buffer view in D16_UNORM", DXGI_FORMAT_D16_UNORM},
        {"a buffer view in D32_FLOAT", DXGI_FORMAT_D32_FLOAT},
        {"a buffer view in BC1", DXGI_FORMAT_BC1_UNORM},
    };
    ID3D11Buffer *buffer =
        pp_quads_buffer(refusals->run, &refusals->gpu, D3D11_USAGE_DEFAULT, SRV | UAV, 256U, NULL);
    for (unsigned index = 0U; buffer != NULL && index < 3U; index++) {
        const D3D11_SHADER_RESOURCE_VIEW_DESC read = {
            .Format = formats[index].format,
            .ViewDimension = D3D11_SRV_DIMENSION_BUFFER,
            .Buffer = {.FirstElement = 0U, .NumElements = 4U},
        };
        const D3D11_UNORDERED_ACCESS_VIEW_DESC written = {
            .Format = formats[index].format,
            .ViewDimension = D3D11_UAV_DIMENSION_BUFFER,
            .Buffer = {.FirstElement = 0U, .NumElements = 4U},
        };
        ID3D11ShaderResourceView *view = NULL;
        ID3D11UnorderedAccessView *unordered = NULL;
        const HRESULT first = ID3D11Device_CreateShaderResourceView(
            refusals->gpu.device, (ID3D11Resource *)buffer, &read, &view);
        const HRESULT second = ID3D11Device_CreateUnorderedAccessView(
            refusals->gpu.device, (ID3D11Resource *)buffer, &written, &unordered);
        PP_QUADS_RELEASE(view);
        PP_QUADS_RELEASE(unordered);
        refused(refusals, formats[index].name, first, E_INVALIDARG);
        refused(refusals, formats[index].name, second, E_INVALIDARG);
    }
    PP_QUADS_RELEASE(buffer);
}

static void refused_views(struct refusals *refusals) {
    const size_t shader_count = sizeof shader_views / sizeof shader_views[0];
    const size_t output_count = sizeof output_views / sizeof output_views[0];
    ID3D11Texture2D *color = make_viewed(refusals, RGBA, SRV | RTV | UAV);
    ID3D11Texture2D *depth = make_viewed(refusals, DXGI_FORMAT_R32_TYPELESS, DSV);
    try_views(refusals, "shader resource", color, try_shader_view, shader_views, shader_count);
    try_views(refusals, "render target", color, try_target_view, output_views, output_count);
    try_views(refusals, "unordered access", color, try_unordered_view, output_views, output_count);
    try_views(refusals, "depth stencil", depth, try_depth_view, output_views, output_count);
    PP_QUADS_RELEASE(depth);
    PP_QUADS_RELEASE(color);
    refused_buffer_views(refusals);
}

// ---- failed-map -----------------------------------------------------------------------------

// A Map that must fail, which clears the pointer and leaves the pitches.
static void failing_map(struct refusals *refusals, const char *part, ID3D11DeviceContext *context,
                        ID3D11Resource *resource, UINT subresource) {
    D3D11_MAPPED_SUBRESOURCE mapped = {&mapped, UNWRITTEN, UNWRITTEN + 1U};
    const HRESULT result =
        ID3D11DeviceContext_Map(context, resource, subresource, D3D11_MAP_READ, 0U, &mapped);
    expect_result(refusals, part, result, E_INVALIDARG);
    if (SUCCEEDED(result)) {
        ID3D11DeviceContext_Unmap(context, resource, subresource);
    } else {
        expect_number(refusals, part, (uintptr_t)mapped.pData, 0U);
        expect_number(refusals, part, mapped.RowPitch, UNWRITTEN);
        expect_number(refusals, part, mapped.DepthPitch, UNWRITTEN + 1U);
    }
    still_draws(refusals, part);
}

static void failed_map(struct refusals *refusals) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = 4U,
        .Height = 4U,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = RGBA,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_STAGING,
        .CPUAccessFlags = D3D11_CPU_ACCESS_READ,
    };
    const D3D11_BUFFER_DESC read = {
        .ByteWidth = 64U,
        .Usage = D3D11_USAGE_STAGING,
        .CPUAccessFlags = D3D11_CPU_ACCESS_READ,
    };
    ID3D11Texture2D *texture = NULL;
    ID3D11Buffer *staging = NULL;
    ID3D11DeviceContext *deferred = NULL;
    ID3D11Buffer *dynamic = pp_quads_buffer(refusals->run, &refusals->gpu, D3D11_USAGE_DYNAMIC,
                                            D3D11_BIND_VERTEX_BUFFER, 64U, NULL);
    if (dynamic != NULL &&
        succeeded(
            refusals, "ID3D11Device::CreateTexture2D (staging)",
            ID3D11Device_CreateTexture2D(refusals->gpu.device, &description, NULL, &texture)) &&
        succeeded(refusals, "ID3D11Device::CreateBuffer (staging)",
                  ID3D11Device_CreateBuffer(refusals->gpu.device, &read, NULL, &staging)) &&
        succeeded(refusals, "ID3D11Device::CreateDeferredContext",
                  ID3D11Device_CreateDeferredContext(refusals->gpu.device, 0U, &deferred))) {
        failing_map(refusals, "subresource 1 of a staging texture", refusals->gpu.context,
                    (ID3D11Resource *)texture, 1U);
        failing_map(refusals, "subresource 1 of a staging buffer", refusals->gpu.context,
                    (ID3D11Resource *)staging, 1U);
        failing_map(refusals, "a read of a dynamic buffer on a deferred context", deferred,
                    (ID3D11Resource *)dynamic, 0U);
    }
    PP_QUADS_RELEASE(deferred);
    PP_QUADS_RELEASE(staging);
    PP_QUADS_RELEASE(texture);
    PP_QUADS_RELEASE(dynamic);
}

// ---- unissued-queries -----------------------------------------------------------------------

// The pixels of the quad that the queries count.
#define COUNTED_SIDE 32U

static ID3D11Query *make_query(struct refusals *refusals, D3D11_QUERY type) {
    const D3D11_QUERY_DESC description = {type, 0U};
    ID3D11Query *query = NULL;
    (void)succeeded(refusals, "ID3D11Device::CreateQuery",
                    ID3D11Device_CreateQuery(refusals->gpu.device, &description, &query));
    return query;
}

// A query that has not been ended on the immediate context: GetData refuses and writes nothing.
static void expect_unissued(struct refusals *refusals, const char *part, ID3D11Query *query,
                            UINT size) {
    uint64_t data = UNWRITTEN;
    const HRESULT result = ID3D11DeviceContext_GetData(
        refusals->gpu.context, (ID3D11Asynchronous *)query, &data, size, 0U);
    expect_result(refusals, part, result, DXGI_ERROR_INVALID_CALL);
    expect_number(refusals, part, data, UNWRITTEN);
    still_draws(refusals, part);
}

// Waits for the answer of an issued query. Its bytes beyond size are 0.
static uint64_t wait_for_data(struct refusals *refusals, const char *part, ID3D11Query *query,
                              UINT size) {
    const ULONGLONG start = GetTickCount64();
    uint64_t data = 0U;
    for (;;) {
        const HRESULT result = ID3D11DeviceContext_GetData(
            refusals->gpu.context, (ID3D11Asynchronous *)query, &data, size, 0U);
        if (result == S_OK) {
            return data;
        }
        if (result != S_FALSE || GetTickCount64() - start >= LIMIT_MS) {
            expect_result(refusals, part, result, S_OK);
            return data;
        }
        Sleep(1U);
    }
}

static void immediate_queries(struct refusals *refusals) {
    static const struct {
        const char *name;
        D3D11_QUERY type;
        UINT size;
        bool begins;
    } kinds[3] = {
        {"an occlusion query", D3D11_QUERY_OCCLUSION, sizeof(UINT64), true},
        {"an occlusion predicate", D3D11_QUERY_OCCLUSION_PREDICATE, sizeof(BOOL), true},
        {"a timestamp query", D3D11_QUERY_TIMESTAMP, sizeof(UINT64), false},
    };
    for (unsigned index = 0U; index < 3U; index++) {
        ID3D11Query *query = make_query(refusals, kinds[index].type);
        ID3D11Query *ended = make_query(refusals, kinds[index].type);
        if (query != NULL && ended != NULL) {
            expect_unissued(refusals, kinds[index].name, query, kinds[index].size);
            if (kinds[index].begins) {
                ID3D11DeviceContext_Begin(refusals->gpu.context, (ID3D11Asynchronous *)query);
            }
            ID3D11DeviceContext_End(refusals->gpu.context, (ID3D11Asynchronous *)query);
            (void)wait_for_data(refusals, kinds[index].name, query, kinds[index].size);
            // Ended without a begin: Windows begins it then, and nothing is counted.
            ID3D11DeviceContext_End(refusals->gpu.context, (ID3D11Asynchronous *)ended);
            const uint64_t data =
                wait_for_data(refusals, kinds[index].name, ended, kinds[index].size);
            if (kinds[index].begins) {
                expect_number(refusals, "the count of a query that was only ended", data, 0U);
            }
        }
        PP_QUADS_RELEASE(ended);
        PP_QUADS_RELEASE(query);
    }
}

static void recorded_query(struct refusals *refusals) {
    static const char part[] = "a query that a command list records";
    static const struct pp_quads_rect place = {0.0F, 0.0F, 32.0F, 32.0F};
    ID3D11Query *query = make_query(refusals, D3D11_QUERY_OCCLUSION);
    ID3D11DeviceContext *deferred = NULL;
    ID3D11CommandList *list = NULL;
    ID3D11Buffer *quad = NULL;
    // still_draws made the target that the list draws into.
    if (query != NULL && refusals->proof.target != NULL &&
        succeeded(refusals, "ID3D11Device::CreateDeferredContext",
                  ID3D11Device_CreateDeferredContext(refusals->gpu.device, 0U, &deferred))) {
        quad = make_quad(refusals, SIDE, SIDE, place, red);
        ID3D11DeviceContext_OMSetRenderTargets(deferred, 1U, &refusals->proof.target, NULL);
        bind_quads(refusals, deferred, SIDE, SIDE);
        ID3D11DeviceContext_Begin(deferred, (ID3D11Asynchronous *)query);
        draw_quad(deferred, quad);
        ID3D11DeviceContext_End(deferred, (ID3D11Asynchronous *)query);
        if (succeeded(refusals, "ID3D11DeviceContext::FinishCommandList",
                      ID3D11DeviceContext_FinishCommandList(deferred, FALSE, &list))) {
            expect_unissued(refusals, part, query, sizeof(UINT64));
            ID3D11DeviceContext_ExecuteCommandList(refusals->gpu.context, list, FALSE);
            expect_number(refusals, part, wait_for_data(refusals, part, query, sizeof(UINT64)),
                          (uint64_t)COUNTED_SIDE * COUNTED_SIDE);
        }
    }
    PP_QUADS_RELEASE(quad);
    PP_QUADS_RELEASE(list);
    PP_QUADS_RELEASE(deferred);
    PP_QUADS_RELEASE(query);
}

static void unissued_queries(struct refusals *refusals) {
    immediate_queries(refusals);
    recorded_query(refusals);
}

// ---- target-without-alpha -------------------------------------------------------------------

#define BLENDS 4U
#define BAND 12U

// Draws four red bands over blue, each with factors that name the alpha of the target, which was
// cleared to 0 and must count as 1.
static void blend_without_alpha(struct refusals *refusals, DXGI_FORMAT format, const char *part) {
    static const struct {
        D3D11_BLEND source;
        D3D11_BLEND destination;
        // What the band holds, as a word of B8G8R8X8.
        uint32_t wanted;
    } blends[BLENDS] = {
        {D3D11_BLEND_DEST_ALPHA, D3D11_BLEND_ZERO, 0x00FF0000U},
        {D3D11_BLEND_INV_DEST_ALPHA, D3D11_BLEND_ONE, 0x000000FFU},
        {D3D11_BLEND_SRC_ALPHA_SAT, D3D11_BLEND_ONE, 0x000000FFU},
        {D3D11_BLEND_ZERO, D3D11_BLEND_DEST_ALPHA, 0x000000FFU},
    };
    static uint32_t is[PIXELS];
    static uint32_t wanted[PIXELS];
    const struct pp_quads_color clear = {0U, 0U, 255U, 0U};
    struct pp_quads_texture target = {NULL, NULL, NULL};
    if (!pp_quads_target(refusals->run, &refusals->gpu, SIDE, SIDE, format, &target)) {
        return;
    }
    ID3D11DeviceContext *context = refusals->gpu.context;
    ID3D11DeviceContext_OMSetRenderTargets(context, 1U, &target.target, NULL);
    bind_quads(refusals, context, SIDE, SIDE);
    clear_target(context, target.target, clear);
    for (unsigned index = 0U; index < BLENDS; index++) {
        D3D11_BLEND_DESC description;
        memset(&description, 0, sizeof description);
        description.RenderTarget[0] = (D3D11_RENDER_TARGET_BLEND_DESC){
            TRUE,
            blends[index].source,
            blends[index].destination,
            D3D11_BLEND_OP_ADD,
            D3D11_BLEND_ONE,
            D3D11_BLEND_ZERO,
            D3D11_BLEND_OP_ADD,
            D3D11_COLOR_WRITE_ENABLE_ALL,
        };
        const struct pp_quads_rect place = {
            (float)(BAND * index),
            0.0F,
            (float)(BAND * (index + 1U)),
            (float)SIDE,
        };
        ID3D11BlendState *state = NULL;
        ID3D11Buffer *quad = make_quad(refusals, SIDE, SIDE, place, red);
        if (quad != NULL &&
            succeeded(refusals, "ID3D11Device::CreateBlendState",
                      ID3D11Device_CreateBlendState(refusals->gpu.device, &description, &state))) {
            ID3D11DeviceContext_OMSetBlendState(context, state, NULL, 0xFFFFFFFFU);
            draw_quad(context, quad);
        }
        PP_QUADS_RELEASE(state);
        PP_QUADS_RELEASE(quad);
    }
    for (size_t at = 0U; at < PIXELS; at++) {
        wanted[at] = blends[(at % SIDE) / BAND].wanted;
    }
    read_level(refusals, target.texture, 0U, (size_t)SIDE * sizeof is[0], SIDE, is);
    expect_words(refusals, part, is, wanted, PIXELS, 0x00FFFFFFU);
    pp_quads_release_texture(&target);
}

static void target_without_alpha(struct refusals *refusals) {
    if (make_quad_objects(refusals)) {
        blend_without_alpha(refusals, DXGI_FORMAT_B8G8R8X8_UNORM, "B8G8R8X8_UNORM");
        blend_without_alpha(refusals, DXGI_FORMAT_B8G8R8X8_UNORM_SRGB, "B8G8R8X8_UNORM_SRGB");
    }
}

// ---- empty-sampler --------------------------------------------------------------------------

static const char sampled_hlsl[] =
    "Texture2D source : register(t0);\n"
    "SamplerState sampling : register(s0);\n"
    "float4 ps_between(float4 at : SV_POSITION) : SV_TARGET {\n"
    "    return source.Sample(sampling, float2(0.5, 0.5));\n"
    "}\n"
    "float4 ps_beyond(float4 at : SV_POSITION) : SV_TARGET {\n"
    "    return source.Sample(sampling, float2(1.75, 0.5));\n"
    "}\n"
    "float4 ps_level(float4 at : SV_POSITION) : SV_TARGET {\n"
    "    return source.SampleLevel(sampling, float2(0.5, 0.5), 1.0);\n"
    "}\n"
    "float4 ps_levels(float4 at : SV_POSITION) : SV_TARGET {\n"
    "    return source.SampleLevel(sampling, float2(0.5, 0.5), 0.5);\n"
    "}\n";

// Draws the whole proof target with one pixel shader and the texture, without a sampler, and
// compares one pixel of it, each channel within the tolerance.
static void sample_unbound(struct refusals *refusals, const char *entry, const char *part,
                           ID3D11ShaderResourceView *view, ID3D11Buffer *whole,
                           struct pp_quads_color wanted, int tolerance) {
    static uint8_t pixels[PIXELS * 4U];
    ID3D11PixelShader *shader =
        pp_quads_pixel_shader(refusals->run, &refusals->gpu, sampled_hlsl, entry);
    if (shader == NULL) {
        return;
    }
    ID3D11DeviceContext *context = refusals->gpu.context;
    ID3D11SamplerState *none = NULL;
    ID3D11DeviceContext_ClearState(context);
    ID3D11DeviceContext_OMSetRenderTargets(context, 1U, &refusals->proof.target, NULL);
    bind_quads(refusals, context, SIDE, SIDE);
    ID3D11DeviceContext_PSSetShader(context, shader, NULL, 0U);
    ID3D11DeviceContext_PSSetShaderResources(context, 0U, 1U, &view);
    ID3D11DeviceContext_PSSetSamplers(context, 0U, 1U, &none);
    draw_quad(context, whole);
    read_level(refusals, refusals->proof.texture, 0U, (size_t)SIDE * 4U, SIDE, pixels);
    const uint8_t *is = &pixels[((PIXELS / 2U) + (SIDE / 2U)) * 4U];
    uint8_t want[4];
    memcpy(want, &wanted, sizeof want);
    if (take_wrong_value(refusals)) {
        want[0] ^= 0x80U;
    }
    for (unsigned channel = 0U; channel < 4U; channel++) {
        if (abs((int)is[channel] - (int)want[channel]) > tolerance) {
            char what[96];
            (void)snprintf(what, sizeof what, "channel %u is %u, not %u", channel,
                           (unsigned)is[channel], (unsigned)want[channel]);
            wrong(refusals, part, what);
        }
    }
    PP_QUADS_RELEASE(shader);
}

// A texture of the levels, each of one color, and its view.
static bool make_leveled(struct refusals *refusals, UINT width, UINT height, UINT levels,
                         const struct pp_quads_color *colors, struct pp_quads_texture *texture) {
    static uint32_t words[3][64];
    D3D11_SUBRESOURCE_DATA data[3];
    for (UINT level = 0U; level < levels; level++) {
        for (unsigned at = 0U; at < 64U; at++) {
            words[level][at] = pack(colors[level]);
        }
        data[level] = (D3D11_SUBRESOURCE_DATA){words[level], (width >> level) * 4U, 0U};
    }
    const D3D11_TEXTURE2D_DESC description = {
        .Width = width,
        .Height = height,
        .MipLevels = levels,
        .ArraySize = 1U,
        .Format = RGBA,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .BindFlags = SRV,
    };
    return pp_quads_create_texture(refusals->run, &refusals->gpu, &description, data, texture);
}

// Two texels side by side, which are black and grey.
static bool make_pair(struct refusals *refusals, struct pp_quads_texture *texture) {
    static const uint32_t words[2] = {0xFF000000U, 0xFFC8C8C8U};
    return pp_quads_texture_from(refusals->run, &refusals->gpu, 2U, 1U, RGBA, words, 8U, texture);
}

static void empty_sampler(struct refusals *refusals) {
    static const struct pp_quads_rect whole_place = {0.0F, 0.0F, 48.0F, 48.0F};
    const struct pp_quads_color colors[3] = {red, green, blue};
    const struct pp_quads_color half = {100U, 100U, 100U, 255U};
    const struct pp_quads_color last = {200U, 200U, 200U, 255U};
    const struct pp_quads_color mixed = {128U, 128U, 0U, 255U};
    struct pp_quads_texture pair = {NULL, NULL, NULL};
    struct pp_quads_texture leveled = {NULL, NULL, NULL};
    still_draws(refusals, "nothing");
    ID3D11Buffer *whole = make_quad(refusals, SIDE, SIDE, whole_place, grey);
    if (whole != NULL && refusals->proof.target != NULL && make_pair(refusals, &pair) &&
        make_leveled(refusals, 4U, 4U, 3U, colors, &leveled)) {
        sample_unbound(refusals, "ps_between", "between two texels", pair.view, whole, half, 2);
        sample_unbound(refusals, "ps_beyond", "beyond the edge", pair.view, whole, last, 1);
        sample_unbound(refusals, "ps_level", "level 1", leveled.view, whole, green, 1);
        sample_unbound(refusals, "ps_levels", "between two levels", leveled.view, whole, mixed, 3);
    }
    pp_quads_release_texture(&leveled);
    pp_quads_release_texture(&pair);
    PP_QUADS_RELEASE(whole);
}

// ---- mips-without-flag ----------------------------------------------------------------------

#define MIPPED_SIDE 8U

// A texture of 8 by 8 with levels of the format, with first data for each, and its view.
static bool make_mipped(struct refusals *refusals, DXGI_FORMAT format, UINT levels, UINT misc,
                        const D3D11_SUBRESOURCE_DATA *data, struct pp_quads_texture *texture) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = MIPPED_SIDE,
        .Height = MIPPED_SIDE,
        .MipLevels = levels,
        .ArraySize = 1U,
        .Format = format,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .BindFlags = format == DXGI_FORMAT_BC1_UNORM ? SRV : SRV | RTV,
        .MiscFlags = misc,
    };
    *texture = (struct pp_quads_texture){NULL, NULL, NULL};
    return (succeeded(refusals, "ID3D11Device::CreateTexture2D (levels)",
                      ID3D11Device_CreateTexture2D(refusals->gpu.device, &description, data,
                                                   &texture->texture)) &&
            succeeded(refusals, "ID3D11Device::CreateShaderResourceView",
                      ID3D11Device_CreateShaderResourceView(refusals->gpu.device,
                                                            (ID3D11Resource *)texture->texture,
                                                            NULL, &texture->view))) != 0;
}

// Fills the words of three levels with red, green and blue.
static void level_data(uint32_t words[3][MIPPED_SIDE * MIPPED_SIDE],
                       D3D11_SUBRESOURCE_DATA data[3]) {
    const struct pp_quads_color colors[3] = {red, green, blue};
    for (UINT level = 0U; level < 3U; level++) {
        for (unsigned at = 0U; at < MIPPED_SIDE * MIPPED_SIDE; at++) {
            words[level][at] = pack(colors[level]);
        }
        data[level] = (D3D11_SUBRESOURCE_DATA){words[level], (MIPPED_SIDE >> level) * 4U, 0U};
    }
}

// Compares level 1 or 2 of an 8 by 8 texture of four bytes a texel with one word.
static void expect_level(struct refusals *refusals, const char *part, ID3D11Texture2D *texture,
                         UINT level, uint32_t word) {
    uint32_t is[16];
    uint32_t wanted[16];
    const size_t side = MIPPED_SIDE >> level;
    for (size_t at = 0U; at < side * side; at++) {
        wanted[at] = word;
    }
    read_level(refusals, texture, level, side * 4U, side, is);
    expect_words(refusals, part, is, wanted, side * side, 0xFFFFFFFFU);
}

static void generate_for_colors(struct refusals *refusals) {
    static uint32_t words[3][MIPPED_SIDE * MIPPED_SIDE];
    D3D11_SUBRESOURCE_DATA data[3];
    level_data(words, data);
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    if (make_mipped(refusals, RGBA, 3U, 0U, data, &texture)) {
        ID3D11DeviceContext_GenerateMips(refusals->gpu.context, texture.view);
        expect_level(refusals, "without the flag", texture.texture, 1U, pack(green));
        expect_level(refusals, "without the flag", texture.texture, 2U, pack(blue));
        still_draws(refusals, "GenerateMips without the flag");
    }
    pp_quads_release_texture(&texture);
    if (make_mipped(refusals, RGBA, 3U, D3D11_RESOURCE_MISC_GENERATE_MIPS, NULL, &texture)) {
        ID3D11DeviceContext_UpdateSubresource(refusals->gpu.context,
                                              (ID3D11Resource *)texture.texture, 0U, NULL, words[0],
                                              MIPPED_SIDE * 4U, 0U);
        ID3D11DeviceContext_GenerateMips(refusals->gpu.context, texture.view);
        expect_level(refusals, "with the flag", texture.texture, 1U, pack(red));
        expect_level(refusals, "with the flag", texture.texture, 2U, pack(red));
    }
    pp_quads_release_texture(&texture);
}

static void generate_for_blocks(struct refusals *refusals) {
    // Blocks of one color each: red for the four of level 0, green for the one of level 1.
    static const uint32_t first[8] = {
        0xF800F800U, 0U, 0xF800F800U, 0U, 0xF800F800U, 0U, 0xF800F800U, 0U,
    };
    static const uint32_t second[2] = {0x07E007E0U, 0U};
    const D3D11_SUBRESOURCE_DATA data[2] = {{first, 16U, 0U}, {second, 8U, 0U}};
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    if (make_mipped(refusals, DXGI_FORMAT_BC1_UNORM, 2U, 0U, data, &texture)) {
        uint32_t is[2];
        ID3D11DeviceContext_GenerateMips(refusals->gpu.context, texture.view);
        read_level(refusals, texture.texture, 1U, sizeof is, 1U, is);
        expect_words(refusals, "BC1", is, second, 2U, 0xFFFFFFFFU);
        still_draws(refusals, "GenerateMips of BC1");
    }
    pp_quads_release_texture(&texture);
}

// Windows does not promise this texture on every device, so what happens is only printed.
// GenerateMips of it removes Microsoft's software device, so that one leaves it out.
static void generate_for_integers(struct refusals *refusals) {
    static uint32_t words[3][MIPPED_SIDE * MIPPED_SIDE];
    D3D11_SUBRESOURCE_DATA data[3];
    level_data(words, data);
    const D3D11_TEXTURE2D_DESC description = {
        .Width = MIPPED_SIDE,
        .Height = MIPPED_SIDE,
        .MipLevels = 3U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R8G8B8A8_UINT,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .BindFlags = SRV | RTV,
        .MiscFlags = D3D11_RESOURCE_MISC_GENERATE_MIPS,
    };
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    const HRESULT result = refusals->warp
                               ? E_NOTIMPL
                               : ID3D11Device_CreateTexture2D(refusals->gpu.device, &description,
                                                              data, &texture.texture);
    const char *levels = "not tried";
    pp_test_line(refusals->run, "info: refusals: %s: the integer texture with the flag: 0x%08lX",
                 refusals->step, (unsigned long)result);
    if (SUCCEEDED(result) && succeeded(refusals, "ID3D11Device::CreateShaderResourceView",
                                       ID3D11Device_CreateShaderResourceView(
                                           refusals->gpu.device, (ID3D11Resource *)texture.texture,
                                           NULL, &texture.view))) {
        uint32_t is[16];
        ID3D11DeviceContext_GenerateMips(refusals->gpu.context, texture.view);
        read_level(refusals, texture.texture, 1U, 16U, 4U, is);
        levels = is[0] == pack(green) ? "kept" : "changed";
    }
    pp_test_line(refusals->run, "info: refusals: %s: the levels of the integer texture: %s",
                 refusals->step, levels);
    pp_quads_release_texture(&texture);
    still_draws(refusals, "GenerateMips of an integer texture");
}

static void mips_without_flag(struct refusals *refusals) {
    generate_for_colors(refusals);
    generate_for_blocks(refusals);
    generate_for_integers(refusals);
}

// ---- memory-event ---------------------------------------------------------------------------

static IDXGIAdapter3 *device_adapter(struct refusals *refusals) {
    IDXGIDevice *device = NULL;
    IDXGIAdapter *adapter = NULL;
    IDXGIAdapter3 *adapter3 = NULL;
    if (succeeded(refusals, "IDXGIDevice",
                  ID3D11Device_QueryInterface(refusals->gpu.device, &IID_IDXGIDevice,
                                              (void **)&device)) &&
        succeeded(refusals, "IDXGIDevice::GetAdapter", IDXGIDevice_GetAdapter(device, &adapter))) {
        (void)succeeded(
            refusals, "IDXGIAdapter3",
            IDXGIAdapter_QueryInterface(adapter, &IID_IDXGIAdapter3, (void **)&adapter3));
    }
    PP_QUADS_RELEASE(adapter);
    PP_QUADS_RELEASE(device);
    return adapter3;
}

static void budget_events(struct refusals *refusals, IDXGIAdapter3 *adapter, HANDLE event) {
    DWORD cookie = 0U;
    refused(refusals, "the budget event without an event",
            IDXGIAdapter3_RegisterVideoMemoryBudgetChangeNotificationEvent(adapter, NULL, &cookie),
            DXGI_ERROR_INVALID_CALL);
    refused(refusals, "the budget event without a cookie",
            IDXGIAdapter3_RegisterVideoMemoryBudgetChangeNotificationEvent(adapter, event, NULL),
            DXGI_ERROR_INVALID_CALL);
    const HRESULT result =
        IDXGIAdapter3_RegisterVideoMemoryBudgetChangeNotificationEvent(adapter, event, &cookie);
    expect_result(refusals, "the budget event", result, S_OK);
    if (SUCCEEDED(result)) {
        IDXGIAdapter3_UnregisterVideoMemoryBudgetChangeNotification(adapter, cookie);
    }
}

static void memory_event(struct refusals *refusals) {
    IDXGIAdapter3 *adapter = device_adapter(refusals);
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (adapter != NULL && event != NULL) {
        budget_events(refusals, adapter, event);
    }
    if (event != NULL) {
        (void)CloseHandle(event);
    }
    PP_QUADS_RELEASE(adapter);
}

// ---- latency-zero ---------------------------------------------------------------------------

#define LATENCY_FRAMES 30U

static void present_frames(struct refusals *refusals, IDXGISwapChain *chain) {
    LARGE_INTEGER frequency;
    LARGE_INTEGER start;
    LARGE_INTEGER end;
    (void)QueryPerformanceFrequency(&frequency);
    (void)QueryPerformanceCounter(&start);
    for (unsigned frame = 0U; frame < LATENCY_FRAMES; frame++) {
        const HRESULT result = IDXGISwapChain_Present(chain, 0U, 0U);
        pump();
        if (!succeeded(refusals, "IDXGISwapChain::Present", result)) {
            break;
        }
    }
    (void)QueryPerformanceCounter(&end);
    pp_test_line(refusals->run, "info: refusals: %s: %u frames took %.1f ms", refusals->step,
                 LATENCY_FRAMES,
                 (double)(end.QuadPart - start.QuadPart) * 1000.0 / (double)frequency.QuadPart);
}

static void latency_limits(struct refusals *refusals, IDXGIDevice1 *device) {
    UINT latency = 0U;
    expect_result(refusals, "a latency of 16", IDXGIDevice1_SetMaximumFrameLatency(device, 16U),
                  S_OK);
    refused(refusals, "a latency of 17", IDXGIDevice1_SetMaximumFrameLatency(device, 17U),
            DXGI_ERROR_INVALID_CALL);
    expect_result(refusals, "reading the latency",
                  IDXGIDevice1_GetMaximumFrameLatency(device, &latency), S_OK);
    expect_number(refusals, "the latency after 17 was refused", latency, 16U);
    refused(refusals, "reading the latency without a place",
            IDXGIDevice1_GetMaximumFrameLatency(device, NULL), DXGI_ERROR_INVALID_CALL);
}

static void latency_zero(struct refusals *refusals) {
    IDXGIDevice1 *device = NULL;
    IDXGIFactory2 *factory = make_factory(refusals);
    HWND window = make_window(refusals, false);
    IDXGISwapChain *chain = NULL;
    if (factory != NULL && window != NULL &&
        succeeded(refusals, "IDXGIDevice1",
                  ID3D11Device_QueryInterface(refusals->gpu.device, &IID_IDXGIDevice1,
                                              (void **)&device))) {
        latency_limits(refusals, device);
        expect_result(refusals, "a latency of 0", IDXGIDevice1_SetMaximumFrameLatency(device, 0U),
                      S_OK);
        UINT latency = 0U;
        (void)IDXGIDevice1_GetMaximumFrameLatency(device, &latency);
        pp_test_line(refusals->run, "info: refusals: %s: the latency after 0 reads %u",
                     refusals->step, latency);
        if (succeeded(
                refusals, "IDXGIFactory::CreateSwapChain",
                make_chain(refusals, factory, window, DXGI_SWAP_EFFECT_DISCARD, 1U, 1U, &chain))) {
            present_frames(refusals, chain);
        }
        still_draws(refusals, "a latency of 0");
    }
    PP_QUADS_RELEASE(chain);
    ID3D11DeviceContext_ClearState(refusals->gpu.context);
    ID3D11DeviceContext_Flush(refusals->gpu.context);
    PP_QUADS_RELEASE(device);
    PP_QUADS_RELEASE(factory);
    close_window(window);
}

// ---- other-buffers --------------------------------------------------------------------------

struct chain_buffers {
    const char *name;
    DXGI_SWAP_EFFECT effect;
    UINT count;
    // A sequential effect gives every buffer of the count.
    bool sequential;
};

// GetBuffer of an index that Windows refuses. What it leaves in the pointer is only printed.
static void refused_buffer(struct refusals *refusals, const char *name, IDXGISwapChain *chain,
                           UINT index) {
    void *buffer = (void *)&chain;
    const HRESULT result = IDXGISwapChain_GetBuffer(chain, index, &IID_ID3D11Texture2D, &buffer);
    char part[96];
    (void)snprintf(part, sizeof part, "%s: buffer %u", name, (unsigned)index);
    const char *left = "written";
    if (buffer == NULL) {
        left = "cleared";
    } else if (buffer == (void *)&chain) {
        left = "left as it was";
    }
    pp_test_line(refusals->run, "info: refusals: %s: %s: the pointer is %s", refusals->step, part,
                 left);
    if (SUCCEEDED(result)) {
        PP_QUADS_RELEASE(buffer);
    }
    refused(refusals, part, result, DXGI_ERROR_INVALID_CALL);
}

static void chain_of_buffers(struct refusals *refusals, IDXGIFactory2 *factory,
                             const struct chain_buffers *kind) {
    HWND window = make_window(refusals, false);
    IDXGISwapChain *chain = NULL;
    if (window != NULL &&
        succeeded(refusals, "IDXGIFactory::CreateSwapChain",
                  make_chain(refusals, factory, window, kind->effect, kind->count, 1U, &chain))) {
        const UINT given = kind->sequential ? kind->count : 1U;
        for (UINT index = 0U; index < given; index++) {
            ID3D11Texture2D *buffer = NULL;
            char part[96];
            (void)snprintf(part, sizeof part, "%s: buffer %u", kind->name, (unsigned)index);
            expect_result(
                refusals, part,
                IDXGISwapChain_GetBuffer(chain, index, &IID_ID3D11Texture2D, (void **)&buffer),
                S_OK);
            PP_QUADS_RELEASE(buffer);
        }
        if (!kind->sequential) {
            refused_buffer(refusals, kind->name, chain, 1U);
        }
        refused_buffer(refusals, kind->name, chain, kind->count);
    }
    PP_QUADS_RELEASE(chain);
    ID3D11DeviceContext_ClearState(refusals->gpu.context);
    ID3D11DeviceContext_Flush(refusals->gpu.context);
    close_window(window);
}

static void other_buffers(struct refusals *refusals) {
    static const struct chain_buffers kinds[4] = {
        {"sequential", DXGI_SWAP_EFFECT_SEQUENTIAL, 2U, true},
        {"flip sequential", DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL, 3U, true},
        {"discard", DXGI_SWAP_EFFECT_DISCARD, 2U, false},
        {"flip discard", DXGI_SWAP_EFFECT_FLIP_DISCARD, 2U, false},
    };
    IDXGIFactory2 *factory = make_factory(refusals);
    for (unsigned index = 0U; factory != NULL && index < 4U; index++) {
        chain_of_buffers(refusals, factory, &kinds[index]);
    }
    PP_QUADS_RELEASE(factory);
}

// ---- staging-surface ------------------------------------------------------------------------

static void expect_surface(struct refusals *refusals, const char *part, IDXGISurface *surface,
                           UINT side, uint32_t first) {
    DXGI_SURFACE_DESC description;
    memset(&description, 0, sizeof description);
    expect_result(refusals, part, IDXGISurface_GetDesc(surface, &description), S_OK);
    expect_number(refusals, part, description.Width, side);
    expect_number(refusals, part, description.Height, side);
    expect_number(refusals, part, description.Format, RGBA);
    expect_number(refusals, part, description.SampleDesc.Count, 1U);
    DXGI_MAPPED_RECT mapped = {0, NULL};
    if (succeeded(refusals, "IDXGISurface::Map",
                  IDXGISurface_Map(surface, &mapped, DXGI_MAP_READ))) {
        uint32_t is = 0U;
        memcpy(&is, mapped.pBits, sizeof is);
        expect_words(refusals, part, &is, &first, 1U, 0xFFFFFFFFU);
        (void)IDXGISurface_Unmap(surface);
    }
}

static ID3D11Texture2D *make_surfaced(struct refusals *refusals, UINT levels) {
    static uint32_t words[2][16U * 16U];
    for (unsigned at = 0U; at < 16U * 16U; at++) {
        words[0][at] = 0x11223344U;
        words[1][at] = 0x55667788U;
    }
    const D3D11_SUBRESOURCE_DATA data[2] = {{words[0], 64U, 0U}, {words[1], 32U, 0U}};
    const D3D11_TEXTURE2D_DESC description = {
        .Width = 16U,
        .Height = 16U,
        .MipLevels = levels,
        .ArraySize = 1U,
        .Format = RGBA,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_STAGING,
        .CPUAccessFlags = D3D11_CPU_ACCESS_READ,
    };
    ID3D11Texture2D *texture = NULL;
    (void)succeeded(
        refusals, "ID3D11Device::CreateTexture2D (staging)",
        ID3D11Device_CreateTexture2D(refusals->gpu.device, &description, data, &texture));
    return texture;
}

static void staging_surface(struct refusals *refusals) {
    ID3D11Texture2D *texture = make_surfaced(refusals, 1U);
    ID3D11Texture2D *leveled = make_surfaced(refusals, 2U);
    IDXGISurface *surface = NULL;
    IDXGIResource1 *resource = NULL;
    IDXGISurface2 *second = NULL;
    if (texture != NULL &&
        succeeded(refusals, "IDXGISurface",
                  ID3D11Texture2D_QueryInterface(texture, &IID_IDXGISurface, (void **)&surface))) {
        expect_surface(refusals, "the surface of a staging texture", surface, 16U, 0x11223344U);
    }
    if (leveled != NULL &&
        succeeded(
            refusals, "IDXGIResource1",
            ID3D11Texture2D_QueryInterface(leveled, &IID_IDXGIResource1, (void **)&resource)) &&
        succeeded(refusals, "IDXGIResource1::CreateSubresourceSurface",
                  IDXGIResource1_CreateSubresourceSurface(resource, 1U, &second))) {
        expect_surface(refusals, "the surface of level 1", (IDXGISurface *)second, 8U, 0x55667788U);
    }
    PP_QUADS_RELEASE(second);
    PP_QUADS_RELEASE(resource);
    PP_QUADS_RELEASE(surface);
    PP_QUADS_RELEASE(leveled);
    PP_QUADS_RELEASE(texture);
}

// ---- empty-window ---------------------------------------------------------------------------

// The size that a chain says it has.
static DXGI_SWAP_CHAIN_DESC chain_description(struct refusals *refusals, IDXGISwapChain *chain) {
    DXGI_SWAP_CHAIN_DESC description;
    memset(&description, 0, sizeof description);
    (void)succeeded(refusals, "IDXGISwapChain::GetDesc",
                    IDXGISwapChain_GetDesc(chain, &description));
    return description;
}

// A side of a window without an area becomes 8, and the buffer has that size. What a resize of it
// gives is not known.
static void empty_chain(struct refusals *refusals, IDXGISwapChain *chain) {
    const DXGI_SWAP_CHAIN_DESC description = chain_description(refusals, chain);
    expect_number(refusals, "the width of the chain", description.BufferDesc.Width, 8U);
    expect_number(refusals, "the height of the chain", description.BufferDesc.Height, 8U);
    ID3D11Texture2D *buffer = NULL;
    if (succeeded(refusals, "IDXGISwapChain::GetBuffer",
                  IDXGISwapChain_GetBuffer(chain, 0U, &IID_ID3D11Texture2D, (void **)&buffer))) {
        D3D11_TEXTURE2D_DESC texture;
        ID3D11Texture2D_GetDesc(buffer, &texture);
        expect_number(refusals, "the width of its buffer", texture.Width, 8U);
        expect_number(refusals, "the height of its buffer", texture.Height, 8U);
    }
    PP_QUADS_RELEASE(buffer);
    const HRESULT result = IDXGISwapChain_ResizeBuffers(chain, 0U, 0U, 0U, DXGI_FORMAT_UNKNOWN, 0U);
    const DXGI_SWAP_CHAIN_DESC resized = chain_description(refusals, chain);
    pp_test_line(refusals->run, "info: refusals: %s: ResizeBuffers: 0x%08lX, %ux%u", refusals->step,
                 (unsigned long)result, resized.BufferDesc.Width, resized.BufferDesc.Height);
}

// The other way to make a chain, whose size for such a window is only printed.
static void empty_chain_for_window(struct refusals *refusals, IDXGIFactory2 *factory) {
    HWND window = make_window(refusals, true);
    IDXGISwapChain1 *chain = NULL;
    const DXGI_SWAP_CHAIN_DESC1 description = {
        .Format = RGBA,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
        .BufferCount = 2U,
        .SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD,
    };
    DXGI_SWAP_CHAIN_DESC1 is;
    memset(&is, 0, sizeof is);
    const HRESULT result = IDXGIFactory2_CreateSwapChainForHwnd(
        factory, (IUnknown *)refusals->gpu.device, window, &description, NULL, NULL, &chain);
    if (SUCCEEDED(result)) {
        (void)IDXGISwapChain1_GetDesc1(chain, &is);
    }
    pp_test_line(refusals->run, "info: refusals: %s: CreateSwapChainForHwnd: 0x%08lX, %ux%u",
                 refusals->step, (unsigned long)result, is.Width, is.Height);
    PP_QUADS_RELEASE(chain);
    ID3D11DeviceContext_Flush(refusals->gpu.context);
    close_window(window);
}

// A chain without a size that starts in full screen gets the size of the display, not that of the
// window. Windows gives full screen to the window in the foreground only, so the size is compared
// where the chain says that it is in full screen.
static void full_screen_chain(struct refusals *refusals, IDXGIFactory2 *factory) {
    HWND window = make_window(refusals, false);
    if (window == NULL) {
        return;
    }
    (void)ShowWindow(window, SW_SHOW);
    (void)SetForegroundWindow(window);
    pump();
    DXGI_SWAP_CHAIN_DESC description = {
        .BufferDesc = {.Format = RGBA},
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
        .BufferCount = 1U,
        .OutputWindow = window,
        .Windowed = FALSE,
        .SwapEffect = DXGI_SWAP_EFFECT_DISCARD,
    };
    IDXGISwapChain *chain = NULL;
    IDXGIOutput *output = NULL;
    BOOL full = FALSE;
    DXGI_SWAP_CHAIN_DESC is;
    memset(&is, 0, sizeof is);
    const HRESULT result = IDXGIFactory2_CreateSwapChain(factory, (IUnknown *)refusals->gpu.device,
                                                         &description, &chain);
    pump();
    if (SUCCEEDED(result)) {
        (void)IDXGISwapChain_GetFullscreenState(chain, &full, NULL);
        is = chain_description(refusals, chain);
    }
    pp_test_line(refusals->run,
                 "info: refusals: %s: a chain that starts in full screen: 0x%08lX, full %s, %ux%u",
                 refusals->step, (unsigned long)result, full != FALSE ? "yes" : "no",
                 is.BufferDesc.Width, is.BufferDesc.Height);
    if (full != FALSE && succeeded(refusals, "IDXGISwapChain::GetContainingOutput",
                                   IDXGISwapChain_GetContainingOutput(chain, &output))) {
        DXGI_OUTPUT_DESC display;
        memset(&display, 0, sizeof display);
        (void)succeeded(refusals, "IDXGIOutput::GetDesc", IDXGIOutput_GetDesc(output, &display));
        const RECT area = display.DesktopCoordinates;
        expect_number(refusals, "the width in full screen", is.BufferDesc.Width,
                      (uint64_t)(area.right - area.left));
        expect_number(refusals, "the height in full screen", is.BufferDesc.Height,
                      (uint64_t)(area.bottom - area.top));
    }
    PP_QUADS_RELEASE(output);
    // A chain must not be released in full screen.
    if (chain != NULL) {
        (void)IDXGISwapChain_SetFullscreenState(chain, FALSE, NULL);
    }
    PP_QUADS_RELEASE(chain);
    ID3D11DeviceContext_Flush(refusals->gpu.context);
    close_window(window);
}

static void empty_window(struct refusals *refusals) {
    IDXGIFactory2 *factory = make_factory(refusals);
    HWND window = make_window(refusals, true);
    IDXGISwapChain *chain = NULL;
    if (factory != NULL && window != NULL &&
        succeeded(
            refusals, "IDXGIFactory::CreateSwapChain",
            make_chain(refusals, factory, window, DXGI_SWAP_EFFECT_DISCARD, 1U, 1U, &chain))) {
        empty_chain(refusals, chain);
    }
    PP_QUADS_RELEASE(chain);
    ID3D11DeviceContext_Flush(refusals->gpu.context);
    close_window(window);
    if (factory != NULL) {
        empty_chain_for_window(refusals, factory);
        full_screen_chain(refusals, factory);
    }
    PP_QUADS_RELEASE(factory);
    still_draws(refusals, "the chains of empty windows");
}

// ---- refused-samples ------------------------------------------------------------------------

// A count of samples of the format that the device says it does not have, or 0 when it has all.
static UINT missing_count(struct refusals *refusals) {
    static const UINT counts[6] = {3U, 5U, 6U, 7U, 16U, 32U};
    for (unsigned index = 0U; index < 6U; index++) {
        UINT levels = 0U;
        const HRESULT result = ID3D11Device_CheckMultisampleQualityLevels(
            refusals->gpu.device, RGBA, counts[index], &levels);
        if (SUCCEEDED(result) && levels == 0U) {
            return counts[index];
        }
    }
    return 0U;
}

static void sampled_texture(struct refusals *refusals, UINT samples) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = 16U,
        .Height = 16U,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = RGBA,
        .SampleDesc = {.Count = samples, .Quality = 0U},
        .BindFlags = RTV,
    };
    char part[64];
    (void)snprintf(part, sizeof part, "a texture with %u samples", (unsigned)samples);
    ID3D11Texture2D *texture = NULL;
    const HRESULT result =
        ID3D11Device_CreateTexture2D(refusals->gpu.device, &description, NULL, &texture);
    PP_QUADS_RELEASE(texture);
    refused(refusals, part, result, E_INVALIDARG);
}

// A swap chain of a window of its own with that count of samples.
static HRESULT sampled_chain(struct refusals *refusals, IDXGIFactory2 *factory, UINT samples) {
    HWND window = make_window(refusals, false);
    IDXGISwapChain *chain = NULL;
    HRESULT result = E_FAIL;
    if (window != NULL) {
        result =
            make_chain(refusals, factory, window, DXGI_SWAP_EFFECT_DISCARD, 1U, samples, &chain);
    }
    PP_QUADS_RELEASE(chain);
    ID3D11DeviceContext_ClearState(refusals->gpu.context);
    ID3D11DeviceContext_Flush(refusals->gpu.context);
    close_window(window);
    return result;
}

static void refused_chain(struct refusals *refusals, IDXGIFactory2 *factory, UINT samples) {
    char part[64];
    (void)snprintf(part, sizeof part, "a swap chain with %u samples", (unsigned)samples);
    expect_failure(refusals, part, sampled_chain(refusals, factory, samples));
    still_draws(refusals, part);
}

static void refused_samples(struct refusals *refusals) {
    static const DXGI_FORMAT blocks[2] = {DXGI_FORMAT_BC1_UNORM, DXGI_FORMAT_BC3_UNORM};
    for (unsigned index = 0U; index < 2U; index++) {
        UINT levels = UNWRITTEN;
        (void)ID3D11Device_CheckMultisampleQualityLevels(refusals->gpu.device, blocks[index], 4U,
                                                         &levels);
        expect_number(refusals, "the quality levels of four samples of a block format", levels, 0U);
    }
    const UINT missing = missing_count(refusals);
    pp_test_line(refusals->run, "info: refusals: %s: a count that the device lacks: %u",
                 refusals->step, (unsigned)missing);
    IDXGIFactory2 *factory = make_factory(refusals);
    sampled_texture(refusals, TOO_MANY_SAMPLES);
    if (missing != 0U) {
        sampled_texture(refusals, missing);
    }
    if (factory != NULL) {
        expect_result(refusals, "a swap chain with 1 sample", sampled_chain(refusals, factory, 1U),
                      S_OK);
        expect_result(refusals, "a swap chain with 4 samples", sampled_chain(refusals, factory, 4U),
                      S_OK);
        refused_chain(refusals, factory, TOO_MANY_SAMPLES);
        if (missing != 0U) {
            refused_chain(refusals, factory, missing);
        }
        const HRESULT none = sampled_chain(refusals, factory, 0U);
        pp_test_line(refusals->run, "info: refusals: %s: a swap chain with 0 samples: 0x%08lX",
                     refusals->step, (unsigned long)none);
        still_draws(refusals, "a swap chain with 0 samples");
    }
    PP_QUADS_RELEASE(factory);
}

// ---- Steps ----------------------------------------------------------------------------------

struct step {
    const char *name;
    void (*run)(struct refusals *refusals);
};

static const struct step steps[] = {
    {"refused-textures", refused_textures},
    {"refused-views", refused_views},
    {"failed-map", failed_map},
    {"unissued-queries", unissued_queries},
    {"target-without-alpha", target_without_alpha},
    {"empty-sampler", empty_sampler},
    {"mips-without-flag", mips_without_flag},
    {"memory-event", memory_event},
    {"latency-zero", latency_zero},
    {"other-buffers", other_buffers},
    {"staging-surface", staging_surface},
    {"empty-window", empty_window},
    {"refused-samples", refused_samples},
};

#define STEPS (sizeof steps / sizeof steps[0])

static void release_step_objects(struct refusals *refusals) {
    PP_QUADS_RELEASE(refusals->proof_quad);
    pp_quads_release_texture(&refusals->proof);
    PP_QUADS_RELEASE(refusals->color_shader);
    PP_QUADS_RELEASE(refusals->quad_layout);
    PP_QUADS_RELEASE(refusals->quad_shader);
    pp_quads_release_device(&refusals->gpu);
}

static void run_step(struct refusals *refusals, const struct step *step) {
    const unsigned before = refusals->run->failures;
    refusals->step = step->name;
    refusals->wrong = 0U;
    refusals->left_out = false;
    pp_test_line(refusals->run, "refusals: %s: running", step->name);
    if (pp_quads_create_device(refusals->run, &refusals->gpu, refusals->warp, 0U)) {
        step->run(refusals);
        const HRESULT reason = ID3D11Device_GetDeviceRemovedReason(refusals->gpu.device);
        if (reason != S_OK) {
            wrong(refusals, "the device", "it was removed");
        }
    }
    release_step_objects(refusals);
    const char *word = "pass";
    if (refusals->wrong > 0U) {
        word = refusals->survive ? "wrong" : "fail";
    } else if (refusals->left_out || refusals->run->failures > before) {
        word = "left out";
    }
    if (refusals->survive) {
        refusals->run->failures = before;
    }
    pp_test_line(refusals->run, "refusals: %s: %s", step->name, word);
}

// Takes one argument: a switch or the name of a step, whose bit it sets in chosen.
static bool parse_argument(const char *argument, struct refusals *refusals, unsigned *chosen) {
    if (strcmp(argument, "--warp") == 0) {
        refusals->warp = true;
        return true;
    }
    if (strcmp(argument, "--wrong-value") == 0) {
        refusals->wrong_value = true;
        return true;
    }
    if (strcmp(argument, "--survive") == 0) {
        refusals->survive = true;
        return true;
    }
    for (unsigned index = 0U; index < STEPS; index++) {
        if (strcmp(argument, steps[index].name) == 0) {
            *chosen |= 1U << index;
            return true;
        }
    }
    return false;
}

int main(int argc, char **argv) {
    static struct refusals refusals;
    unsigned chosen = 0U;
    for (int index = 1; index < argc; index++) {
        if (!parse_argument(argv[index], &refusals, &chosen)) {
            (void)fprintf(stderr, "d3d11_refusals: unknown argument: %s\n", argv[index]);
            return 2;
        }
    }
    struct pp_test_run run = {"refusals", 0U, false};
    refusals.run = &run;
    pp_test_line(&run, "refusals: an %s build", PP_TEST_ARCHITECTURE);
    for (unsigned index = 0U; index < STEPS; index++) {
        if (chosen == 0U || (chosen & (1U << index)) != 0U) {
            run_step(&refusals, &steps[index]);
        }
    }
    return pp_test_finish(&run, 0);
}
