// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#include "draw.h"

#include <d3dcompiler.h>
#include <stddef.h>
#include <stdlib.h>
#include <string.h>

#include "picture.h"

#define BUFFER_COUNT 2U

// The places come in pixels already divided by the size of the picture, so no shader reads a
// constant buffer. The pixel shader measures how far a pixel is from the edge of a rectangle with
// round corners, below 0 inside, and lets the edge fade over one pixel. A line is what lies inside
// the shape and outside the same shape made smaller by its thickness.
static const char shader_source[] =
    "struct vs_input {\n"
    "    float2 position : POSITION;\n"
    "    float2 local : TEXCOORD0;\n"
    "    float2 half_size : TEXCOORD1;\n"
    "    float4 corners : TEXCOORD2;\n"
    "    float stroke : TEXCOORD3;\n"
    "    float4 color : COLOR;\n"
    "};\n"
    "struct vs_output {\n"
    "    float4 position : SV_POSITION;\n"
    "    float4 shape : TEXCOORD0;\n"
    "    float4 corners : TEXCOORD1;\n"
    "    float stroke : TEXCOORD2;\n"
    "    float4 color : COLOR;\n"
    "};\n"
    "vs_output vs_main(vs_input input) {\n"
    "    vs_output output;\n"
    "    output.position = float4(input.position, 0.0, 1.0);\n"
    "    output.shape = float4(input.local, input.half_size);\n"
    "    output.corners = input.corners;\n"
    "    output.stroke = input.stroke;\n"
    "    output.color = input.color;\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    float2 local = input.shape.xy;\n"
    "    float2 sides = local.x < 0.0 ? input.corners.xw : input.corners.yz;\n"
    "    float radius = local.y < 0.0 ? sides.x : sides.y;\n"
    "    float2 beyond = abs(local) - input.shape.zw + radius;\n"
    "    float edge = length(max(beyond, 0.0)) + min(max(beyond.x, beyond.y), 0.0) - radius;\n"
    "    edge = max(edge, -edge - input.stroke);\n"
    "    return float4(input.color.rgb, input.color.a * saturate(0.5 - edge));\n"
    "}\n";

#define SUCCESS ((struct draw_result){NULL, S_OK})

static struct draw_result result_of(const char *call, HRESULT result) {
    return (struct draw_result){FAILED(result) ? call : NULL, result};
}

static bool is_failure(struct draw_result result) { return result.failed_call != NULL; }

static void release_object(void *object) {
    if (object != NULL) {
        (void)IUnknown_Release((IUnknown *)object);
    }
}

// ---- What the picture is drawn into ---------------------------------------------------------

// DXGI would otherwise take Alt+Enter and change the swap chain to full screen, and a player of
// this program tries every key. Where the call fails, the program runs as before, so its result
// does not matter.
static void keep_alt_enter(struct drawing *drawing, HWND window) {
    IDXGIFactory *factory = NULL;
    if (SUCCEEDED(
            IDXGISwapChain_GetParent(drawing->swap_chain, &IID_IDXGIFactory, (void **)&factory))) {
        (void)IDXGIFactory_MakeWindowAssociation(factory, window, DXGI_MWA_NO_ALT_ENTER);
        (void)IDXGIFactory_Release(factory);
    }
}

// The device and a flip swap chain over the whole window.
static struct draw_result open_window(struct drawing *drawing, HWND window) {
    const D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_0};
    const DXGI_SWAP_CHAIN_DESC description = {
        .BufferDesc =
            {
                .Width = drawing->width,
                .Height = drawing->height,
                .Format = DXGI_FORMAT_B8G8R8A8_UNORM,
            },
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
        .BufferCount = BUFFER_COUNT,
        .OutputWindow = window,
        .Windowed = TRUE,
        .SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD,
    };
    const struct draw_result opened = result_of(
        "D3D11CreateDeviceAndSwapChain",
        D3D11CreateDeviceAndSwapChain(NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0U, levels, 1U,
                                      D3D11_SDK_VERSION, &description, &drawing->swap_chain,
                                      &drawing->device, NULL, &drawing->context));
    if (is_failure(opened)) {
        return opened;
    }
    keep_alt_enter(drawing, window);
    return result_of("IDXGISwapChain::GetBuffer",
                     IDXGISwapChain_GetBuffer(drawing->swap_chain, 0U, &IID_ID3D11Texture2D,
                                              (void **)&drawing->picture));
}

// The device and a texture of the same format.
static struct draw_result open_texture(struct drawing *drawing) {
    const D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_0};
    const D3D11_TEXTURE2D_DESC description = {
        .Width = drawing->width,
        .Height = drawing->height,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_B8G8R8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_RENDER_TARGET,
    };
    const struct draw_result opened =
        result_of("D3D11CreateDevice",
                  D3D11CreateDevice(NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0U, levels, 1U,
                                    D3D11_SDK_VERSION, &drawing->device, NULL, &drawing->context));
    if (is_failure(opened)) {
        return opened;
    }
    return result_of(
        "ID3D11Device::CreateTexture2D",
        ID3D11Device_CreateTexture2D(drawing->device, &description, NULL, &drawing->picture));
}

// ---- The fixed objects ----------------------------------------------------------------------

static struct draw_result compile(const char *entry, const char *target, ID3D10Blob **code) {
    return result_of("D3DCompile",
                     D3DCompile(shader_source, sizeof shader_source - 1U, NULL, NULL, NULL, entry,
                                target, D3DCOMPILE_ENABLE_STRICTNESS, 0U, code, NULL));
}

// The layout of struct vertex.
static struct draw_result create_input_layout(struct drawing *drawing, ID3D10Blob *code) {
    const D3D11_INPUT_ELEMENT_DESC elements[] = {
        {
            "POSITION",
            0U,
            DXGI_FORMAT_R32G32_FLOAT,
            0U,
            offsetof(struct vertex, x),
            D3D11_INPUT_PER_VERTEX_DATA,
            0U,
        },
        {
            "TEXCOORD",
            0U,
            DXGI_FORMAT_R32G32_FLOAT,
            0U,
            offsetof(struct vertex, local_x),
            D3D11_INPUT_PER_VERTEX_DATA,
            0U,
        },
        {
            "TEXCOORD",
            1U,
            DXGI_FORMAT_R32G32_FLOAT,
            0U,
            offsetof(struct vertex, half_width),
            D3D11_INPUT_PER_VERTEX_DATA,
            0U,
        },
        {
            "TEXCOORD",
            2U,
            DXGI_FORMAT_R32G32B32A32_FLOAT,
            0U,
            offsetof(struct vertex, corners),
            D3D11_INPUT_PER_VERTEX_DATA,
            0U,
        },
        {
            "TEXCOORD",
            3U,
            DXGI_FORMAT_R32_FLOAT,
            0U,
            offsetof(struct vertex, stroke),
            D3D11_INPUT_PER_VERTEX_DATA,
            0U,
        },
        {
            "COLOR",
            0U,
            DXGI_FORMAT_R8G8B8A8_UNORM,
            0U,
            offsetof(struct vertex, rgba),
            D3D11_INPUT_PER_VERTEX_DATA,
            0U,
        },
    };
    return result_of("ID3D11Device::CreateInputLayout",
                     ID3D11Device_CreateInputLayout(
                         drawing->device, elements, (UINT)(sizeof elements / sizeof elements[0]),
                         ID3D10Blob_GetBufferPointer(code), ID3D10Blob_GetBufferSize(code),
                         &drawing->input_layout));
}

static struct draw_result create_vertex_shader(struct drawing *drawing) {
    ID3D10Blob *code = NULL;
    struct draw_result result = compile("vs_main", "vs_4_0", &code);
    if (!is_failure(result)) {
        result = result_of("ID3D11Device::CreateVertexShader",
                           ID3D11Device_CreateVertexShader(
                               drawing->device, ID3D10Blob_GetBufferPointer(code),
                               ID3D10Blob_GetBufferSize(code), NULL, &drawing->vertex_shader));
    }
    if (!is_failure(result)) {
        result = create_input_layout(drawing, code);
    }
    release_object(code);
    return result;
}

static struct draw_result create_pixel_shader(struct drawing *drawing) {
    ID3D10Blob *code = NULL;
    struct draw_result result = compile("ps_main", "ps_4_0", &code);
    if (!is_failure(result)) {
        result = result_of("ID3D11Device::CreatePixelShader",
                           ID3D11Device_CreatePixelShader(
                               drawing->device, ID3D10Blob_GetBufferPointer(code),
                               ID3D10Blob_GetBufferSize(code), NULL, &drawing->pixel_shader));
    }
    release_object(code);
    return result;
}

// The vertex buffer, which every frame writes anew, the blending of the soft edges and a rasterizer
// state that culls nothing.
static struct draw_result create_states(struct drawing *drawing) {
    const D3D11_BUFFER_DESC vertices = {
        .ByteWidth = SHAPE_LIMIT * SHAPE_VERTICES * (UINT)sizeof(struct vertex),
        .Usage = D3D11_USAGE_DYNAMIC,
        .BindFlags = D3D11_BIND_VERTEX_BUFFER,
        .CPUAccessFlags = D3D11_CPU_ACCESS_WRITE,
    };
    D3D11_BLEND_DESC blend = {0};
    blend.RenderTarget[0] = (D3D11_RENDER_TARGET_BLEND_DESC){
        .BlendEnable = TRUE,
        .SrcBlend = D3D11_BLEND_SRC_ALPHA,
        .DestBlend = D3D11_BLEND_INV_SRC_ALPHA,
        .BlendOp = D3D11_BLEND_OP_ADD,
        .SrcBlendAlpha = D3D11_BLEND_ONE,
        .DestBlendAlpha = D3D11_BLEND_INV_SRC_ALPHA,
        .BlendOpAlpha = D3D11_BLEND_OP_ADD,
        .RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_ALL,
    };
    const D3D11_RASTERIZER_DESC rasterizer = {
        .FillMode = D3D11_FILL_SOLID,
        .CullMode = D3D11_CULL_NONE,
        .DepthClipEnable = TRUE,
    };
    struct draw_result result =
        result_of("ID3D11Device::CreateBuffer",
                  ID3D11Device_CreateBuffer(drawing->device, &vertices, NULL, &drawing->vertices));
    if (!is_failure(result)) {
        result = result_of("ID3D11Device::CreateBlendState",
                           ID3D11Device_CreateBlendState(drawing->device, &blend, &drawing->blend));
    }
    if (!is_failure(result)) {
        result = result_of(
            "ID3D11Device::CreateRasterizerState",
            ID3D11Device_CreateRasterizerState(drawing->device, &rasterizer, &drawing->rasterizer));
    }
    return result;
}

struct draw_result draw_open(struct drawing *drawing, HWND window, unsigned width,
                             unsigned height) {
    *drawing = (struct drawing){.width = width, .height = height};
    layout_make(&drawing->layout, width, height);
    drawing->shapes.vertices = calloc((size_t)SHAPE_LIMIT * SHAPE_VERTICES, sizeof(struct vertex));
    if (drawing->shapes.vertices == NULL) {
        return (struct draw_result){"calloc", E_OUTOFMEMORY};
    }
    struct draw_result result =
        window != NULL ? open_window(drawing, window) : open_texture(drawing);
    if (!is_failure(result)) {
        result = result_of("ID3D11Device::CreateRenderTargetView",
                           ID3D11Device_CreateRenderTargetView(drawing->device,
                                                               (ID3D11Resource *)drawing->picture,
                                                               NULL, &drawing->target));
    }
    if (!is_failure(result)) {
        result = create_vertex_shader(drawing);
    }
    if (!is_failure(result)) {
        result = create_pixel_shader(drawing);
    }
    if (!is_failure(result)) {
        result = create_states(drawing);
    }
    return result;
}

// ---- A frame --------------------------------------------------------------------------------

// Copies the vertices into the buffer, with their places as Direct3D counts them: from -1 to 1,
// upwards.
static struct draw_result upload(struct drawing *drawing) {
    D3D11_MAPPED_SUBRESOURCE mapped = {0};
    ID3D11Resource *buffer = (ID3D11Resource *)drawing->vertices;
    const unsigned count = drawing->shapes.count * SHAPE_VERTICES;
    const float across = 2.0F / (float)drawing->width;
    const float down = 2.0F / (float)drawing->height;
    for (unsigned at = 0U; at < count; at++) {
        struct vertex *vertex = &drawing->shapes.vertices[at];
        vertex->x = (vertex->x * across) - 1.0F;
        vertex->y = 1.0F - (vertex->y * down);
    }
    const struct draw_result result = result_of(
        "ID3D11DeviceContext::Map", ID3D11DeviceContext_Map(drawing->context, buffer, 0U,
                                                            D3D11_MAP_WRITE_DISCARD, 0U, &mapped));
    if (!is_failure(result)) {
        memcpy(mapped.pData, drawing->shapes.vertices, count * sizeof(struct vertex));
        ID3D11DeviceContext_Unmap(drawing->context, buffer, 0U);
    }
    return result;
}

struct draw_result draw_scene(struct drawing *drawing, const struct scene *scene) {
    const float ground[4] = {
        (float)(COLOR_GROUND >> 16U & 0xffU) / 255.0F,
        (float)(COLOR_GROUND >> 8U & 0xffU) / 255.0F,
        (float)(COLOR_GROUND & 0xffU) / 255.0F,
        1.0F,
    };
    const D3D11_VIEWPORT viewport = {
        .Width = (float)drawing->width,
        .Height = (float)drawing->height,
        .MaxDepth = 1.0F,
    };
    const UINT stride = sizeof(struct vertex);
    const UINT offset = 0U;
    ID3D11DeviceContext *context = drawing->context;
    picture_make(&drawing->shapes, &drawing->layout, scene);
    const struct draw_result uploaded = upload(drawing);
    if (is_failure(uploaded)) {
        return uploaded;
    }
    // A flip swap chain takes its buffer away with every frame that it shows.
    ID3D11DeviceContext_OMSetRenderTargets(context, 1U, &drawing->target, NULL);
    ID3D11DeviceContext_ClearRenderTargetView(context, drawing->target, ground);
    ID3D11DeviceContext_OMSetBlendState(context, drawing->blend, NULL, 0xffffffffU);
    ID3D11DeviceContext_RSSetState(context, drawing->rasterizer);
    ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
    ID3D11DeviceContext_IASetInputLayout(context, drawing->input_layout);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &drawing->vertices, &stride, &offset);
    ID3D11DeviceContext_VSSetShader(context, drawing->vertex_shader, NULL, 0U);
    ID3D11DeviceContext_PSSetShader(context, drawing->pixel_shader, NULL, 0U);
    ID3D11DeviceContext_Draw(context, drawing->shapes.count * SHAPE_VERTICES, 0U);
    if (drawing->drawn != NULL) {
        drawing->drawn(drawing->drawn_context, drawing, scene);
    }
    if (drawing->swap_chain == NULL) {
        return SUCCESS;
    }
    return result_of("IDXGISwapChain::Present",
                     IDXGISwapChain_Present(drawing->swap_chain, 1U, 0U));
}

void draw_close(struct drawing *drawing) {
    if (drawing->context != NULL) {
        ID3D11DeviceContext_ClearState(drawing->context);
        ID3D11DeviceContext_Flush(drawing->context);
    }
    release_object(drawing->rasterizer);
    release_object(drawing->blend);
    release_object(drawing->vertices);
    release_object(drawing->input_layout);
    release_object(drawing->pixel_shader);
    release_object(drawing->vertex_shader);
    release_object(drawing->target);
    release_object(drawing->picture);
    release_object(drawing->swap_chain);
    release_object(drawing->context);
    release_object(drawing->device);
    free(drawing->shapes.vertices);
    *drawing = (struct drawing){0};
}
