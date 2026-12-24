// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// What the programs that draw quads with Direct3D 11 share (d3d11_draws.c and d3d11_load.c): the
// vertex, the HLSL text of its shaders, the device, the resources and the readback of a picture.
// Every function is static inline, so that a program that leaves one out gets no warning. A failed
// call is named with its HRESULT and counted in the run that the caller gives.

#ifndef PP_D3D11_QUADS_H
#define PP_D3D11_QUADS_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <string.h>

#ifndef COBJMACROS
#define COBJMACROS
#endif
#include <windows.h>

#include <d3d11.h>
#include <d3dcompiler.h>

#include "test_output.h"

// Releases a COM object and clears its pointer, when there is one.
#define PP_QUADS_RELEASE(object)                                                                   \
    do {                                                                                           \
        if ((object) != NULL) {                                                                    \
            (void)IUnknown_Release((IUnknown *)(object));                                          \
            (object) = NULL;                                                                       \
        }                                                                                          \
    } while (0)

// The bytes of a pixel of every picture that pp_quads_read reads, and the vertices of a quad that
// is drawn as a triangle list and as a strip.
#define PP_QUADS_PIXEL_BYTES 4U
#define PP_QUADS_LIST_VERTICES 6U
#define PP_QUADS_STRIP_VERTICES 4U

// A rectangle: in pixels of the target for a position, from 0 to 1 and beyond for a texture.
struct pp_quads_rect {
    float left;
    float top;
    float right;
    float bottom;
};

// A color in the byte order of R8G8B8A8.
struct pp_quads_color {
    uint8_t red;
    uint8_t green;
    uint8_t blue;
    uint8_t alpha;
};

// What the vertex shaders read: a position in clip space, texture coordinates and a color.
struct pp_quads_vertex {
    float position[3];
    float texture[2];
    struct pp_quads_color color;
};

struct pp_quads_gpu {
    ID3D11Device *device;
    ID3D11DeviceContext *context;
    D3D_FEATURE_LEVEL level;
};

// A texture with the views that its bind flags allow; a view that they do not allow is NULL.
struct pp_quads_texture {
    ID3D11Texture2D *texture;
    ID3D11ShaderResourceView *view;
    ID3D11RenderTargetView *target;
};

// The shaders that the programs share. vs_quad passes the vertex on, ps_color gives its color,
// and ps_textured the texel of t0 through s0 times that color.
static inline const char *pp_quads_hlsl(void) {
    return "struct vertex {\n"
           "    float4 position : SV_POSITION;\n"
           "    float2 texture_at : TEXCOORD0;\n"
           "    float4 color : COLOR0;\n"
           "};\n"
           "Texture2D source : register(t0);\n"
           "SamplerState sampling : register(s0);\n"
           "vertex vs_quad(float3 position : POSITION, float2 texture_at : TEXCOORD0,\n"
           "               float4 color : COLOR0) {\n"
           "    vertex result;\n"
           "    result.position = float4(position, 1.0);\n"
           "    result.texture_at = texture_at;\n"
           "    result.color = color;\n"
           "    return result;\n"
           "}\n"
           "float4 ps_color(vertex input) : SV_TARGET {\n"
           "    return input.color;\n"
           "}\n"
           "float4 ps_textured(vertex input) : SV_TARGET {\n"
           "    return source.Sample(sampling, input.texture_at) * input.color;\n"
           "}\n";
}

// ---- Failures -------------------------------------------------------------------------------

// True when the call succeeded. Otherwise names it, its HRESULT and, when the device was removed,
// the reason, and counts a failure.
static inline bool pp_quads_succeeded(struct pp_test_run *run, const struct pp_quads_gpu *gpu,
                                      const char *call, HRESULT result) {
    if (SUCCEEDED(result)) {
        return true;
    }
    pp_test_line(run, "%s: %s failed, HRESULT 0x%08lX", run->program, call, (unsigned long)result);
    if (gpu->device != NULL) {
        const HRESULT reason = ID3D11Device_GetDeviceRemovedReason(gpu->device);
        if (reason != S_OK) {
            pp_test_line(run, "%s: the device was removed, HRESULT 0x%08lX", run->program,
                         (unsigned long)reason);
        }
    }
    run->failures++;
    return false;
}

// ---- Device and shaders ---------------------------------------------------------------------

// A hardware device of feature level 11_0 at least, or Microsoft's software device with warp.
static inline bool pp_quads_create_device(struct pp_test_run *run, struct pp_quads_gpu *gpu,
                                          bool warp, UINT flags) {
    const D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0};
    const D3D_DRIVER_TYPE type = warp ? D3D_DRIVER_TYPE_WARP : D3D_DRIVER_TYPE_HARDWARE;
    return pp_quads_succeeded(run, gpu, "D3D11CreateDevice",
                              D3D11CreateDevice(NULL, type, NULL, flags, levels, 2U,
                                                D3D11_SDK_VERSION, &gpu->device, &gpu->level,
                                                &gpu->context));
}

static inline void pp_quads_release_device(struct pp_quads_gpu *gpu) {
    if (gpu->context != NULL) {
        ID3D11DeviceContext_ClearState(gpu->context);
        ID3D11DeviceContext_Flush(gpu->context);
    }
    PP_QUADS_RELEASE(gpu->context);
    PP_QUADS_RELEASE(gpu->device);
}

// Compiles one entry point of a shader text, or gives NULL after the compiler's messages.
static inline ID3D10Blob *pp_quads_compile(struct pp_test_run *run, const struct pp_quads_gpu *gpu,
                                           const char *source, const char *entry,
                                           const char *profile) {
    ID3D10Blob *code = NULL;
    ID3D10Blob *messages = NULL;
    const HRESULT result = D3DCompile(source, strlen(source), NULL, NULL, NULL, entry, profile,
                                      D3DCOMPILE_ENABLE_STRICTNESS, 0U, &code, &messages);
    if (messages != NULL) {
        if (FAILED(result)) {
            pp_test_line(run, "%s: %.*s", run->program, (int)ID3D10Blob_GetBufferSize(messages),
                         (const char *)ID3D10Blob_GetBufferPointer(messages));
        }
        PP_QUADS_RELEASE(messages);
    }
    if (!pp_quads_succeeded(run, gpu, "D3DCompile", result)) {
        PP_QUADS_RELEASE(code);
    }
    return code;
}

static inline ID3D11PixelShader *pp_quads_pixel_shader(struct pp_test_run *run,
                                                       const struct pp_quads_gpu *gpu,
                                                       const char *source, const char *entry) {
    ID3D11PixelShader *shader = NULL;
    ID3D10Blob *code = pp_quads_compile(run, gpu, source, entry, "ps_4_0");
    if (code == NULL) {
        return NULL;
    }
    (void)pp_quads_succeeded(
        run, gpu, "ID3D11Device::CreatePixelShader",
        ID3D11Device_CreatePixelShader(gpu->device, ID3D10Blob_GetBufferPointer(code),
                                       ID3D10Blob_GetBufferSize(code), NULL, &shader));
    PP_QUADS_RELEASE(code);
    return shader;
}

// The input layout of struct pp_quads_vertex for the code of a vertex shader. The color bytes are
// read with color_format, so that a program can have them read as B8G8R8A8.
static inline ID3D11InputLayout *pp_quads_layout(struct pp_test_run *run,
                                                 const struct pp_quads_gpu *gpu, ID3D10Blob *code,
                                                 DXGI_FORMAT color_format) {
    const D3D11_INPUT_ELEMENT_DESC elements[] = {
        {
            "POSITION",
            0U,
            DXGI_FORMAT_R32G32B32_FLOAT,
            0U,
            (UINT)offsetof(struct pp_quads_vertex, position),
            D3D11_INPUT_PER_VERTEX_DATA,
            0U,
        },
        {
            "TEXCOORD",
            0U,
            DXGI_FORMAT_R32G32_FLOAT,
            0U,
            (UINT)offsetof(struct pp_quads_vertex, texture),
            D3D11_INPUT_PER_VERTEX_DATA,
            0U,
        },
        {
            "COLOR",
            0U,
            color_format,
            0U,
            (UINT)offsetof(struct pp_quads_vertex, color),
            D3D11_INPUT_PER_VERTEX_DATA,
            0U,
        },
    };
    ID3D11InputLayout *layout = NULL;
    (void)pp_quads_succeeded(
        run, gpu, "ID3D11Device::CreateInputLayout",
        ID3D11Device_CreateInputLayout(gpu->device, elements, 3U, ID3D10Blob_GetBufferPointer(code),
                                       ID3D10Blob_GetBufferSize(code), &layout));
    return layout;
}

// ---- Resources ------------------------------------------------------------------------------

// A buffer of bytes bytes, with the contents of data when there is any. A dynamic one is written
// by the CPU.
static inline ID3D11Buffer *pp_quads_buffer(struct pp_test_run *run, const struct pp_quads_gpu *gpu,
                                            D3D11_USAGE usage, UINT bind, size_t bytes,
                                            const void *data) {
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = (UINT)bytes,
        .Usage = usage,
        .BindFlags = bind,
        .CPUAccessFlags = usage == D3D11_USAGE_DYNAMIC ? (UINT)D3D11_CPU_ACCESS_WRITE : 0U,
    };
    const D3D11_SUBRESOURCE_DATA initial = {.pSysMem = data};
    ID3D11Buffer *buffer = NULL;
    (void)pp_quads_succeeded(run, gpu, "ID3D11Device::CreateBuffer",
                             ID3D11Device_CreateBuffer(gpu->device, &description,
                                                       data != NULL ? &initial : NULL, &buffer));
    return buffer;
}

static inline void pp_quads_release_texture(struct pp_quads_texture *texture) {
    PP_QUADS_RELEASE(texture->target);
    PP_QUADS_RELEASE(texture->view);
    PP_QUADS_RELEASE(texture->texture);
}

// A texture of the description, from data (one entry for each mip level) when there is any, with
// the views of all of it that its bind flags allow. False, and nothing held, after a failed call.
static inline bool pp_quads_create_texture(struct pp_test_run *run, const struct pp_quads_gpu *gpu,
                                           const D3D11_TEXTURE2D_DESC *description,
                                           const D3D11_SUBRESOURCE_DATA *data,
                                           struct pp_quads_texture *texture) {
    *texture = (struct pp_quads_texture){NULL, NULL, NULL};
    bool created = pp_quads_succeeded(
        run, gpu, "ID3D11Device::CreateTexture2D",
        ID3D11Device_CreateTexture2D(gpu->device, description, data, &texture->texture));
    if (created && (description->BindFlags & (UINT)D3D11_BIND_SHADER_RESOURCE) != 0U) {
        created = pp_quads_succeeded(
            run, gpu, "ID3D11Device::CreateShaderResourceView",
            ID3D11Device_CreateShaderResourceView(gpu->device, (ID3D11Resource *)texture->texture,
                                                  NULL, &texture->view));
    }
    if (created && (description->BindFlags & (UINT)D3D11_BIND_RENDER_TARGET) != 0U) {
        created = pp_quads_succeeded(
            run, gpu, "ID3D11Device::CreateRenderTargetView",
            ID3D11Device_CreateRenderTargetView(gpu->device, (ID3D11Resource *)texture->texture,
                                                NULL, &texture->target));
    }
    if (!created) {
        pp_quads_release_texture(texture);
    }
    return created;
}

// A texture of one level that a shader samples, from rows of data that are pitch bytes apart.
static inline bool pp_quads_texture_from(struct pp_test_run *run, const struct pp_quads_gpu *gpu,
                                         unsigned width, unsigned height, DXGI_FORMAT format,
                                         const void *data, unsigned pitch,
                                         struct pp_quads_texture *texture) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = width,
        .Height = height,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = format,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_SHADER_RESOURCE,
    };
    const D3D11_SUBRESOURCE_DATA initial = {data, pitch, 0U};
    return pp_quads_create_texture(run, gpu, &description, &initial, texture);
}

// A texture of one level to draw into and to sample.
static inline bool pp_quads_target(struct pp_test_run *run, const struct pp_quads_gpu *gpu,
                                   unsigned width, unsigned height, DXGI_FORMAT format,
                                   struct pp_quads_texture *texture) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = width,
        .Height = height,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = format,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = (UINT)D3D11_BIND_RENDER_TARGET | (UINT)D3D11_BIND_SHADER_RESOURCE,
    };
    return pp_quads_create_texture(run, gpu, &description, NULL, texture);
}

// Reads the first level of a texture of four bytes a pixel, through a staging texture, into
// pixels, row after row with no gap; pixels holds the width times the height times four bytes.
static inline bool pp_quads_read(struct pp_test_run *run, const struct pp_quads_gpu *gpu,
                                 ID3D11Texture2D *texture, uint8_t *pixels) {
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(texture, &description);
    description.MipLevels = 1U;
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.MiscFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Texture2D *staging = NULL;
    if (!pp_quads_succeeded(
            run, gpu, "ID3D11Device::CreateTexture2D (staging)",
            ID3D11Device_CreateTexture2D(gpu->device, &description, NULL, &staging))) {
        return false;
    }
    ID3D11DeviceContext_CopySubresourceRegion(gpu->context, (ID3D11Resource *)staging, 0U, 0U, 0U,
                                              0U, (ID3D11Resource *)texture, 0U, NULL);
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    const bool read =
        pp_quads_succeeded(run, gpu, "ID3D11DeviceContext::Map (staging)",
                           ID3D11DeviceContext_Map(gpu->context, (ID3D11Resource *)staging, 0U,
                                                   D3D11_MAP_READ, 0U, &mapped));
    if (read) {
        const size_t row_bytes = (size_t)description.Width * PP_QUADS_PIXEL_BYTES;
        for (size_t row = 0U; row < description.Height; row++) {
            memcpy(pixels + (row * row_bytes),
                   (const uint8_t *)mapped.pData + (row * mapped.RowPitch), row_bytes);
        }
        ID3D11DeviceContext_Unmap(gpu->context, (ID3D11Resource *)staging, 0U);
    }
    PP_QUADS_RELEASE(staging);
    return read;
}

// ---- Quads ----------------------------------------------------------------------------------

// The four corners of a quad over a rectangle of pixels of a target of width by height, at the
// depth z: top left, top right, bottom left, bottom right. In this order they are a triangle strip
// whose faces are clockwise on the screen, which Direct3D calls the front.
static inline void pp_quads_corners(struct pp_quads_vertex *vertices, unsigned width,
                                    unsigned height, struct pp_quads_rect place,
                                    struct pp_quads_rect texture, float z,
                                    struct pp_quads_color color) {
    const float left = ((place.left * 2.0F) / (float)width) - 1.0F;
    const float right = ((place.right * 2.0F) / (float)width) - 1.0F;
    const float top = 1.0F - ((place.top * 2.0F) / (float)height);
    const float bottom = 1.0F - ((place.bottom * 2.0F) / (float)height);
    vertices[0] = (struct pp_quads_vertex){{left, top, z}, {texture.left, texture.top}, color};
    vertices[1] = (struct pp_quads_vertex){{right, top, z}, {texture.right, texture.top}, color};
    vertices[2] =
        (struct pp_quads_vertex){{left, bottom, z}, {texture.left, texture.bottom}, color};
    vertices[3] =
        (struct pp_quads_vertex){{right, bottom, z}, {texture.right, texture.bottom}, color};
}

// The same quad as the six vertices of a triangle list.
static inline void pp_quads_triangles(struct pp_quads_vertex *vertices, unsigned width,
                                      unsigned height, struct pp_quads_rect place,
                                      struct pp_quads_rect texture, float z,
                                      struct pp_quads_color color) {
    struct pp_quads_vertex corners[PP_QUADS_STRIP_VERTICES];
    pp_quads_corners(corners, width, height, place, texture, z, color);
    vertices[0] = corners[0];
    vertices[1] = corners[1];
    vertices[2] = corners[2];
    vertices[3] = corners[2];
    vertices[4] = corners[1];
    vertices[5] = corners[3];
}

#endif
