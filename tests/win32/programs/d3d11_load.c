// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3d11_load.exe: what the calls of many small draws cost, as a 2D game makes them when its
// batches break. It shows one borderless window over the primary monitor with a hardware
// Direct3D 11 device and a flip-model swap chain of two B8G8R8A8 buffers, and presents frame after
// frame with a sync interval of 0. Each draw is one textured quad in a cell of a grid: a constant
// buffer is filled with Map WRITE_DISCARD, four vertices go into a dynamic vertex buffer with
// WRITE_NO_OVERWRITE (WRITE_DISCARD when it is full), another of eight textures is bound every
// 8 draws and another of four blend states every 32, and DrawIndexed draws six indices. The
// arguments:
//
//   --frames N   draws N frames, from 120 to 100000; 600 without it
//   --draws N    makes N draws in each frame, from 1 to 100000; 1500 without it
//   --warp       uses Microsoft's software device
//
// The figures are not judged. The first 60 frames count for none of them, because the translator
// and DXMT compile then. "one draw" is the time of the loop over the draws in the median frame,
// divided by the number of draws; "one frame before Present" reaches from the start of a frame to
// the call of Present; "the longest frame" reaches from the end of one Present to the end of the
// next. The one verdict is on the pixels of the last frame, read back before its Present, so that
// the figures are those of draws that arrive; the time of the read is in no figure.
//
// The program follows the messages of its window between two frames, and does not follow its size:
// if the size of the window changes, it goes on drawing at the old size, which the swap chain
// stretches, so that every frame of a run has the same work.

#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11.h>
#include <dxgi.h>

#include "d3d11_quads.h"
#include "test_output.h"

#define DEFAULT_FRAMES 600U
#define DEFAULT_DRAWS 1500U
#define WARMUP_FRAMES 60U
#define FEWEST_FRAMES 120U
#define MOST_COUNT 100000U

// The side of a cell of the grid in pixels, which a quad fills.
#define CELL 16U

#define TEXTURES 8U
#define TEXTURE_SIDE 4U
#define DRAWS_PER_TEXTURE 8U
#define BLEND_STATES 4U
#define DRAWS_PER_BLEND 32U

// The quads that the dynamic vertex buffer holds, so that a frame of the default number of draws
// fills it more than once, and the indices of a quad.
#define BUFFER_QUADS 1024U
#define QUAD_INDICES 6U

// The cells that the check reads, spread over the draws of a frame, and how far a channel may be
// from what the formula gives, for the rounding of the product of a texel and a tint.
#define CHECKED_DRAWS 9U
#define TOLERANCE 2

#define CLEAR_RED 20
#define CLEAR_GREEN 40
#define CLEAR_BLUE 90

// The texels of the textures. Every channel is at least 128, so that no product with a tint comes
// near the clear color in all three.
static const struct pp_quads_color texel_colors[TEXTURES] = {
    {255U, 255U, 255U, 255U}, {255U, 160U, 128U, 255U}, {128U, 255U, 160U, 255U},
    {160U, 128U, 255U, 255U}, {255U, 255U, 128U, 255U}, {128U, 255U, 255U, 255U},
    {255U, 128U, 255U, 255U}, {192U, 192U, 192U, 255U},
};

// The vertex shader passes the quad on and multiplies its color by the tint of the draw. The pixel
// shader is ps_textured of the shared text.
static const char own_hlsl[] =
    "struct vertex {\n"
    "    float4 position : SV_POSITION;\n"
    "    float2 texture_at : TEXCOORD0;\n"
    "    float4 color : COLOR0;\n"
    "};\n"
    "cbuffer draw : register(b0) {\n"
    "    float4 tint;\n"
    "};\n"
    "vertex vs_tinted(float3 position : POSITION, float2 texture_at : TEXCOORD0,\n"
    "                 float4 color : COLOR0) {\n"
    "    vertex result;\n"
    "    result.position = float4(position, 1.0);\n"
    "    result.texture_at = texture_at;\n"
    "    result.color = color * tint;\n"
    "    return result;\n"
    "}\n";

struct options {
    unsigned frames;
    unsigned draws;
    bool warp;
};

// The times of the frames that count, in milliseconds.
struct times {
    // The frames that count, which each of the arrays holds.
    size_t counted;
    double *loop;
    double *before_present;
    double *present;
    double longest;
};

// Everything that the program holds, so that one function releases it all.
struct app {
    struct pp_test_run *run;
    const struct options *options;
    HWND window;
    bool closed;
    unsigned width;
    unsigned height;
    // The cells of the grid across and in all.
    unsigned across;
    unsigned cells;
    // The quads that are written into the vertex buffer since its last WRITE_DISCARD.
    unsigned used_quads;
    LONGLONG frequency;
    struct pp_quads_gpu gpu;
    IDXGISwapChain *swap_chain;
    ID3D11RenderTargetView *target;
    ID3D11VertexShader *vertex_shader;
    ID3D11PixelShader *pixel_shader;
    ID3D11InputLayout *layout;
    ID3D11Buffer *vertices;
    ID3D11Buffer *indices;
    ID3D11Buffer *constants;
    ID3D11SamplerState *sampler;
    ID3D11BlendState *blends[BLEND_STATES];
    struct pp_quads_texture textures[TEXTURES];
    uint8_t *pixels;
    bool pixels_passed;
};

// ---- Arguments ------------------------------------------------------------------------------

// Names the argument that is wrong on the standard error, and gives false, so that main ends with
// exit code 2.
static bool bad_argument(const char *problem, const char *argument) {
    (void)fprintf(stderr, "d3d11_load: %s: %s\n", problem, argument);
    return false;
}

// The number that text spells in digits, or 0, which no option accepts, for anything else and for
// a number above MOST_COUNT.
static unsigned parse_count(const char *text) {
    unsigned value = 0U;
    for (size_t index = 0U; text[index] != '\0'; index++) {
        if (text[index] < '0' || text[index] > '9') {
            return 0U;
        }
        value = (value * 10U) + (unsigned)(text[index] - '0');
        if (value > MOST_COUNT) {
            return 0U;
        }
    }
    return value;
}

// Fills the options from the arguments.
static bool parse_options(int argc, char *const *argv, struct options *options) {
    for (int index = 1; index < argc; index++) {
        const char *argument = argv[index];
        if (strcmp(argument, "--warp") == 0) {
            options->warp = true;
            continue;
        }
        const bool frames = strcmp(argument, "--frames") == 0;
        if (!frames && strcmp(argument, "--draws") != 0) {
            return bad_argument("unknown argument", argument);
        }
        if (index + 1 >= argc) {
            return bad_argument("missing number after", argument);
        }
        index++;
        const unsigned value = parse_count(argv[index]);
        if (value == 0U) {
            return bad_argument("not a number from 1 to 100000", argv[index]);
        }
        if (frames) {
            options->frames = value;
        } else {
            options->draws = value;
        }
    }
    if (options->frames < FEWEST_FRAMES) {
        // The text names the number of FEWEST_FRAMES; change them together.
        return bad_argument("needs at least 120 frames", "--frames");
    }
    return true;
}

// ---- Window ---------------------------------------------------------------------------------

// Notes a request to close the window, which fails the run, and keeps Windows from erasing what
// the swap chain shows.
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

// True when the call succeeded; otherwise names it and counts a failure.
static bool succeeded(struct app *app, const char *call, HRESULT result) {
    return pp_quads_succeeded(app->run, &app->gpu, call, result);
}

// Shows one borderless window over the primary monitor and lays the grid over its client area.
static bool create_window(struct app *app) {
    const WNDCLASSW window_class = {
        .lpfnWndProc = window_procedure,
        .hInstance = GetModuleHandleW(NULL),
        .lpszClassName = L"PaneportD3D11Load",
    };
    if (RegisterClassW(&window_class) == 0) {
        return succeeded(app, "RegisterClassW", HRESULT_FROM_WIN32(GetLastError()));
    }
    app->window =
        CreateWindowExW(0U, window_class.lpszClassName, L"Paneport Direct3D 11 load",
                        WS_POPUP | WS_VISIBLE, 0, 0, GetSystemMetrics(SM_CXSCREEN),
                        GetSystemMetrics(SM_CYSCREEN), NULL, NULL, window_class.hInstance, app);
    if (app->window == NULL) {
        return succeeded(app, "CreateWindowExW", HRESULT_FROM_WIN32(GetLastError()));
    }
    pump_messages();
    RECT area = {0, 0, 0, 0};
    if (GetClientRect(app->window, &area) == 0 || area.right < (LONG)CELL ||
        area.bottom < (LONG)CELL) {
        return pp_test_check(app->run, false, "the window has room for a cell");
    }
    app->width = (unsigned)area.right;
    app->height = (unsigned)area.bottom;
    app->across = app->width / CELL;
    app->cells = app->across * (app->height / CELL);
    return true;
}

// ---- Direct3D -------------------------------------------------------------------------------

// The device with its swap chain, and the view of the back buffer that every frame draws into.
static bool create_device(struct app *app) {
    const D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_0};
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
    const D3D_DRIVER_TYPE type =
        app->options->warp ? D3D_DRIVER_TYPE_WARP : D3D_DRIVER_TYPE_HARDWARE;
    if (!succeeded(app, "D3D11CreateDeviceAndSwapChain",
                   D3D11CreateDeviceAndSwapChain(
                       NULL, type, NULL, 0U, levels, 1U, D3D11_SDK_VERSION, &description,
                       &app->swap_chain, &app->gpu.device, &app->gpu.level, &app->gpu.context))) {
        return false;
    }
    ID3D11Texture2D *back_buffer = NULL;
    if (!succeeded(app, "IDXGISwapChain::GetBuffer",
                   IDXGISwapChain_GetBuffer(app->swap_chain, 0U, &IID_ID3D11Texture2D,
                                            (void **)&back_buffer))) {
        return false;
    }
    const bool created =
        succeeded(app, "ID3D11Device::CreateRenderTargetView",
                  ID3D11Device_CreateRenderTargetView(
                      app->gpu.device, (ID3D11Resource *)back_buffer, NULL, &app->target));
    PP_QUADS_RELEASE(back_buffer);
    return created;
}

// Both shaders and the input layout, which needs the code of the vertex shader.
static bool create_shaders(struct app *app) {
    ID3D10Blob *code = pp_quads_compile(app->run, &app->gpu, own_hlsl, "vs_tinted", "vs_4_0");
    if (code == NULL) {
        return false;
    }
    if (succeeded(app, "ID3D11Device::CreateVertexShader",
                  ID3D11Device_CreateVertexShader(
                      app->gpu.device, ID3D10Blob_GetBufferPointer(code),
                      ID3D10Blob_GetBufferSize(code), NULL, &app->vertex_shader))) {
        app->layout = pp_quads_layout(app->run, &app->gpu, code, DXGI_FORMAT_R8G8B8A8_UNORM);
    }
    PP_QUADS_RELEASE(code);
    app->pixel_shader = pp_quads_pixel_shader(app->run, &app->gpu, pp_quads_hlsl(), "ps_textured");
    return (app->layout != NULL && app->pixel_shader != NULL) != 0;
}

// The dynamic vertex and constant buffers, and the six indices that every quad is drawn with.
static bool create_buffers(struct app *app) {
    static const uint16_t quad[QUAD_INDICES] = {0U, 1U, 2U, 2U, 1U, 3U};
    app->vertices = pp_quads_buffer(
        app->run, &app->gpu, D3D11_USAGE_DYNAMIC, D3D11_BIND_VERTEX_BUFFER,
        (size_t)BUFFER_QUADS * PP_QUADS_STRIP_VERTICES * sizeof(struct pp_quads_vertex), NULL);
    app->indices = pp_quads_buffer(app->run, &app->gpu, D3D11_USAGE_IMMUTABLE,
                                   D3D11_BIND_INDEX_BUFFER, sizeof quad, quad);
    app->constants = pp_quads_buffer(app->run, &app->gpu, D3D11_USAGE_DYNAMIC,
                                     D3D11_BIND_CONSTANT_BUFFER, sizeof(float[4]), NULL);
    // The first quad of the run finds the buffer full, and so discards it, as the first write into
    // a dynamic buffer must.
    app->used_quads = BUFFER_QUADS;
    return (app->vertices != NULL && app->indices != NULL && app->constants != NULL) != 0;
}

// The textures, each of one color, and a sampler that takes the nearest texel.
static bool create_textures(struct app *app) {
    for (unsigned index = 0U; index < TEXTURES; index++) {
        struct pp_quads_color texels[TEXTURE_SIDE * TEXTURE_SIDE];
        for (unsigned texel = 0U; texel < TEXTURE_SIDE * TEXTURE_SIDE; texel++) {
            texels[texel] = texel_colors[index];
        }
        if (!pp_quads_texture_from(app->run, &app->gpu, TEXTURE_SIDE, TEXTURE_SIDE,
                                   DXGI_FORMAT_R8G8B8A8_UNORM, texels,
                                   TEXTURE_SIDE * PP_QUADS_PIXEL_BYTES, &app->textures[index])) {
            return false;
        }
    }
    const D3D11_SAMPLER_DESC sampler = {
        .Filter = D3D11_FILTER_MIN_MAG_MIP_POINT,
        .AddressU = D3D11_TEXTURE_ADDRESS_CLAMP,
        .AddressV = D3D11_TEXTURE_ADDRESS_CLAMP,
        .AddressW = D3D11_TEXTURE_ADDRESS_CLAMP,
        .ComparisonFunc = D3D11_COMPARISON_NEVER,
        .MaxLOD = D3D11_FLOAT32_MAX,
    };
    return succeeded(app, "ID3D11Device::CreateSamplerState",
                     ID3D11Device_CreateSamplerState(app->gpu.device, &sampler, &app->sampler));
}

// Four blend states that differ and that all give the source for an opaque one: off, alpha,
// premultiplied alpha, and on with the factors one and zero. So the color of a cell is that of its
// last draw, whatever was drawn below it.
static bool create_blends(struct app *app) {
    static const struct {
        BOOL enabled;
        D3D11_BLEND source;
        D3D11_BLEND target;
    } states[BLEND_STATES] = {
        {FALSE, D3D11_BLEND_ONE, D3D11_BLEND_ZERO},
        {TRUE, D3D11_BLEND_SRC_ALPHA, D3D11_BLEND_INV_SRC_ALPHA},
        {TRUE, D3D11_BLEND_ONE, D3D11_BLEND_INV_SRC_ALPHA},
        {TRUE, D3D11_BLEND_ONE, D3D11_BLEND_ZERO},
    };
    for (unsigned index = 0U; index < BLEND_STATES; index++) {
        // Only the first target's state is read, as IndependentBlendEnable stays off.
        D3D11_BLEND_DESC description;
        memset(&description, 0, sizeof description);
        description.RenderTarget[0] = (D3D11_RENDER_TARGET_BLEND_DESC){
            .BlendEnable = states[index].enabled,
            .SrcBlend = states[index].source,
            .DestBlend = states[index].target,
            .BlendOp = D3D11_BLEND_OP_ADD,
            .SrcBlendAlpha = D3D11_BLEND_ONE,
            .DestBlendAlpha = D3D11_BLEND_ZERO,
            .BlendOpAlpha = D3D11_BLEND_OP_ADD,
            .RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_ALL,
        };
        if (!succeeded(app, "ID3D11Device::CreateBlendState",
                       ID3D11Device_CreateBlendState(app->gpu.device, &description,
                                                     &app->blends[index]))) {
            return false;
        }
    }
    return true;
}

// Releases every object, the resources first and the device last, and destroys the window.
static void release_all(struct app *app) {
    if (app->gpu.context != NULL) {
        ID3D11DeviceContext_ClearState(app->gpu.context);
    }
    for (unsigned index = 0U; index < TEXTURES; index++) {
        pp_quads_release_texture(&app->textures[index]);
    }
    for (unsigned index = 0U; index < BLEND_STATES; index++) {
        PP_QUADS_RELEASE(app->blends[index]);
    }
    PP_QUADS_RELEASE(app->sampler);
    PP_QUADS_RELEASE(app->constants);
    PP_QUADS_RELEASE(app->indices);
    PP_QUADS_RELEASE(app->vertices);
    PP_QUADS_RELEASE(app->layout);
    PP_QUADS_RELEASE(app->pixel_shader);
    PP_QUADS_RELEASE(app->vertex_shader);
    PP_QUADS_RELEASE(app->target);
    PP_QUADS_RELEASE(app->swap_chain);
    pp_quads_release_device(&app->gpu);
    if (app->window != NULL) {
        (void)DestroyWindow(app->window);
    }
    free(app->pixels);
}

// ---- Draws ----------------------------------------------------------------------------------

// The tint of a draw of a frame. It tells the draws of one cell apart, when a frame has more draws
// than the grid has cells.
static struct pp_quads_color tint_of(unsigned draw) {
    return (struct pp_quads_color){
        (uint8_t)(128U + (draw % 128U)),
        (uint8_t)(255U - (8U * ((draw / 128U) % 16U))),
        (uint8_t)(128U + ((draw * 7U) % 128U)),
        255U,
    };
}

// Puts the tint of a draw into the constant buffer.
static bool write_constants(struct app *app, unsigned draw) {
    const struct pp_quads_color tint = tint_of(draw);
    const float values[4] = {
        (float)tint.red / 255.0F,
        (float)tint.green / 255.0F,
        (float)tint.blue / 255.0F,
        1.0F,
    };
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (!succeeded(app, "ID3D11DeviceContext::Map (constants)",
                   ID3D11DeviceContext_Map(app->gpu.context, (ID3D11Resource *)app->constants, 0U,
                                           D3D11_MAP_WRITE_DISCARD, 0U, &mapped))) {
        return false;
    }
    memcpy(mapped.pData, values, sizeof values);
    ID3D11DeviceContext_Unmap(app->gpu.context, (ID3D11Resource *)app->constants, 0U);
    return true;
}

// Writes the four corners of a draw's cell behind those of the draw before, and gives the first
// vertex of them.
static bool write_quad(struct app *app, unsigned draw, INT *first) {
    D3D11_MAP kind = D3D11_MAP_WRITE_NO_OVERWRITE;
    if (app->used_quads == BUFFER_QUADS) {
        kind = D3D11_MAP_WRITE_DISCARD;
        app->used_quads = 0U;
    }
    const unsigned cell = draw % app->cells;
    const unsigned column = cell % app->across;
    const unsigned row = cell / app->across;
    const float left = (float)(column * CELL);
    const float top = (float)(row * CELL);
    const struct pp_quads_rect place = {left, top, left + (float)CELL, top + (float)CELL};
    const struct pp_quads_rect whole = {0.0F, 0.0F, 1.0F, 1.0F};
    const struct pp_quads_color white = {255U, 255U, 255U, 255U};
    struct pp_quads_vertex corners[PP_QUADS_STRIP_VERTICES];
    pp_quads_corners(corners, app->width, app->height, place, whole, 0.0F, white);
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (!succeeded(app, "ID3D11DeviceContext::Map (vertices)",
                   ID3D11DeviceContext_Map(app->gpu.context, (ID3D11Resource *)app->vertices, 0U,
                                           kind, 0U, &mapped))) {
        return false;
    }
    const size_t vertex = (size_t)app->used_quads * PP_QUADS_STRIP_VERTICES;
    memcpy((struct pp_quads_vertex *)mapped.pData + vertex, corners, sizeof corners);
    ID3D11DeviceContext_Unmap(app->gpu.context, (ID3D11Resource *)app->vertices, 0U);
    *first = (INT)vertex;
    app->used_quads++;
    return true;
}

// The draws of one frame, with the changes of texture and blend state among them.
static bool draw_quads(struct app *app) {
    ID3D11DeviceContext *context = app->gpu.context;
    for (unsigned draw = 0U; draw < app->options->draws; draw++) {
        if (draw % DRAWS_PER_TEXTURE == 0U) {
            const unsigned texture = (draw / DRAWS_PER_TEXTURE) % TEXTURES;
            ID3D11DeviceContext_PSSetShaderResources(context, 0U, 1U, &app->textures[texture].view);
        }
        if (draw % DRAWS_PER_BLEND == 0U) {
            const unsigned blend = (draw / DRAWS_PER_BLEND) % BLEND_STATES;
            ID3D11DeviceContext_OMSetBlendState(context, app->blends[blend], NULL, 0xFFFFFFFFU);
        }
        INT first = 0;
        if (!write_constants(app, draw) || !write_quad(app, draw, &first)) {
            return false;
        }
        ID3D11DeviceContext_DrawIndexed(context, QUAD_INDICES, 0U, first);
    }
    return true;
}

// Clears the back buffer and sets what stays for the whole frame. A flip-model swap chain unbinds
// its back buffer at each Present, so the target is bound again.
static void begin_frame(struct app *app) {
    static const float clear_color[4] = {
        (float)CLEAR_RED / 255.0F,
        (float)CLEAR_GREEN / 255.0F,
        (float)CLEAR_BLUE / 255.0F,
        1.0F,
    };
    const D3D11_VIEWPORT viewport = {
        .Width = (float)app->width,
        .Height = (float)app->height,
        .MaxDepth = 1.0F,
    };
    const UINT stride = sizeof(struct pp_quads_vertex);
    const UINT offset = 0U;
    ID3D11DeviceContext *context = app->gpu.context;
    ID3D11DeviceContext_OMSetRenderTargets(context, 1U, &app->target, NULL);
    ID3D11DeviceContext_ClearRenderTargetView(context, app->target, clear_color);
    ID3D11DeviceContext_IASetInputLayout(context, app->layout);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &app->vertices, &stride, &offset);
    ID3D11DeviceContext_IASetIndexBuffer(context, app->indices, DXGI_FORMAT_R16_UINT, 0U);
    ID3D11DeviceContext_VSSetShader(context, app->vertex_shader, NULL, 0U);
    ID3D11DeviceContext_VSSetConstantBuffers(context, 0U, 1U, &app->constants);
    ID3D11DeviceContext_PSSetShader(context, app->pixel_shader, NULL, 0U);
    ID3D11DeviceContext_PSSetSamplers(context, 0U, 1U, &app->sampler);
    ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
}

// ---- Check ----------------------------------------------------------------------------------

// Whether a channel is what a texel times a tint gives, within the tolerance.
static bool channel_matches(uint8_t got, uint8_t texel, uint8_t tint) {
    const int wanted = (((int)texel * (int)tint) + 127) / 255;
    return abs((int)got - wanted) <= TOLERANCE;
}

// Compares the center of the cell of a draw, in the copy of the B8G8R8A8 back buffer, with the
// color of the last draw of that cell in a frame.
static bool cell_matches(struct app *app, unsigned draw) {
    const unsigned cell = draw % app->cells;
    const unsigned last = cell + (((app->options->draws - 1U - cell) / app->cells) * app->cells);
    const struct pp_quads_color texel = texel_colors[(last / DRAWS_PER_TEXTURE) % TEXTURES];
    const struct pp_quads_color tint = tint_of(last);
    const unsigned x = ((cell % app->across) * CELL) + (CELL / 2U);
    const unsigned y = ((cell / app->across) * CELL) + (CELL / 2U);
    const uint8_t *pixel = app->pixels + ((((size_t)y * app->width) + x) * PP_QUADS_PIXEL_BYTES);
    const bool matches = (channel_matches(pixel[2], texel.red, tint.red) &&
                          channel_matches(pixel[1], texel.green, tint.green) &&
                          channel_matches(pixel[0], texel.blue, tint.blue)) != 0;
    if (!matches) {
        pp_test_line(app->run, "load: cell %u, of draw %u, is %u %u %u at (%u, %u)", cell, last,
                     (unsigned)pixel[2], (unsigned)pixel[1], (unsigned)pixel[0], x, y);
    }
    return matches;
}

// Reads the back buffer, before its Present, and checks cells that are spread over the draws.
// False only when a call failed; a wrong pixel clears pixels_passed.
static bool check_frame(struct app *app) {
    ID3D11Texture2D *back_buffer = NULL;
    if (!succeeded(app, "IDXGISwapChain::GetBuffer",
                   IDXGISwapChain_GetBuffer(app->swap_chain, 0U, &IID_ID3D11Texture2D,
                                            (void **)&back_buffer))) {
        return false;
    }
    const bool read = pp_quads_read(app->run, &app->gpu, back_buffer, app->pixels);
    PP_QUADS_RELEASE(back_buffer);
    if (!read) {
        return false;
    }
    app->pixels_passed = true;
    for (unsigned index = 0U; index < CHECKED_DRAWS; index++) {
        const unsigned long long spread = (unsigned long long)index * (app->options->draws - 1U);
        if (!cell_matches(app, (unsigned)(spread / (CHECKED_DRAWS - 1U)))) {
            app->pixels_passed = false;
        }
    }
    return true;
}

// ---- Frames ---------------------------------------------------------------------------------

static LONGLONG now_ticks(void) {
    LARGE_INTEGER now;
    (void)QueryPerformanceCounter(&now);
    return now.QuadPart;
}

static double milliseconds(const struct app *app, LONGLONG ticks) {
    return ((double)ticks * 1000.0) / (double)app->frequency;
}

// Draws, presents and times one frame, the last one with the check between its draws and its
// Present. previous is the end of the frame before, and becomes that of this one.
static bool run_frame(struct app *app, struct times *times, unsigned frame, LONGLONG *previous) {
    const LONGLONG start = now_ticks();
    begin_frame(app);
    const LONGLONG loop_start = now_ticks();
    if (!draw_quads(app)) {
        return false;
    }
    const LONGLONG drawn = now_ticks();
    if (frame + 1U == app->options->frames && !check_frame(app)) {
        return false;
    }
    const LONGLONG present_start = now_ticks();
    if (!succeeded(app, "IDXGISwapChain::Present",
                   IDXGISwapChain_Present(app->swap_chain, 0U, 0U))) {
        return false;
    }
    const LONGLONG end = now_ticks();
    if (frame >= WARMUP_FRAMES) {
        const unsigned counted = frame - WARMUP_FRAMES;
        times->loop[counted] = milliseconds(app, drawn - loop_start);
        times->before_present[counted] = milliseconds(app, drawn - start);
        times->present[counted] = milliseconds(app, end - present_start);
        // Without the read of the last frame, which lies between drawn and present_start.
        const double whole = milliseconds(app, (end - *previous) - (present_start - drawn));
        if (whole > times->longest) {
            times->longest = whole;
        }
    }
    *previous = end;
    return true;
}

static bool run_frames(struct app *app, struct times *times) {
    LONGLONG previous = now_ticks();
    for (unsigned frame = 0U; frame < app->options->frames; frame++) {
        pump_messages();
        if (app->closed) {
            return pp_test_check(app->run, false, "the window stays open");
        }
        if (!run_frame(app, times, frame, &previous)) {
            return false;
        }
    }
    return true;
}

static int compare_times(const void *left, const void *right) {
    const double a = *(const double *)left;
    const double b = *(const double *)right;
    if (a < b) {
        return -1;
    }
    return a > b ? 1 : 0;
}

// The median of count values, which it sorts in place; 0 for none.
static double median(double *values, size_t count) {
    if (count == 0U) {
        return 0.0;
    }
    qsort(values, count, sizeof values[0], compare_times);
    return (values[(count - 1U) / 2U] + values[count / 2U]) / 2.0;
}

static void report(struct app *app, struct times *times) {
    const size_t counted = times->counted;
    pp_test_line(app->run, "load: one draw, the median frame: %.2f us",
                 (median(times->loop, counted) * 1000.0) / (double)app->options->draws);
    pp_test_line(app->run, "load: one frame before Present, the median: %.2f ms",
                 median(times->before_present, counted));
    pp_test_line(app->run, "load: inside Present, the median: %.2f ms",
                 median(times->present, counted));
    pp_test_line(app->run, "load: the longest frame: %.2f ms", times->longest);
    const bool passed = pp_test_check(app->run, app->pixels_passed,
                                      "the pixels of the last frame are those of its draws");
    pp_test_line(app->run, "load: the pixels of the last frame: %s", pp_test_verdict(passed));
}

// Makes the window and every object of a frame, runs the frames and reports.
static void run_program(struct app *app) {
    const size_t counted = app->options->frames - WARMUP_FRAMES;
    struct times times = {
        counted,
        malloc(counted * sizeof(double)),
        malloc(counted * sizeof(double)),
        malloc(counted * sizeof(double)),
        0.0,
    };
    LARGE_INTEGER frequency;
    (void)QueryPerformanceFrequency(&frequency);
    app->frequency = frequency.QuadPart;
    bool ready = (create_window(app) && create_device(app) && create_shaders(app) &&
                  create_buffers(app) && create_textures(app) && create_blends(app)) != 0;
    if (ready) {
        app->pixels = malloc((size_t)app->width * app->height * PP_QUADS_PIXEL_BYTES);
        ready = pp_test_check(app->run,
                              (app->pixels != NULL && times.loop != NULL &&
                               times.before_present != NULL && times.present != NULL) != 0,
                              "there is memory for the times and the picture");
    }
    if (ready && run_frames(app, &times)) {
        report(app, &times);
    }
    free(times.loop);
    free(times.before_present);
    free(times.present);
    release_all(app);
}

int main(int argc, char **argv) {
    struct options options = {DEFAULT_FRAMES, DEFAULT_DRAWS, false};
    if (!parse_options(argc, argv, &options)) {
        return 2;
    }
    struct pp_test_run run = {"d3d11_load", 0U, false};
    struct app app = {.run = &run, .options = &options};
    pp_test_line(&run, "load: an %s build", PP_TEST_ARCHITECTURE);
    pp_test_line(&run, "load: %u frames of %u draws", options.frames, options.draws);
    run_program(&app);
    return pp_test_finish(&run, 0);
}
