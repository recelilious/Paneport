// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3d10_draws.exe: what games of Direct3D 10 do, with every picture and value read back and
// compared with what Direct3D's documentation gives. The arguments name rows; without one the
// rows up to effect run, and with --survive the row gaps as well.
//
//   device   D3D10CreateDevice, a clear and its read back
//   quads    textures, blending, depth and stencil
//   buffers  a dynamic vertex buffer, written anew between draws
//   queries  event queries
//   block    the state block of d3d10.dll
//   effect   the effect framework of d3d10.dll, with shaders that it compiles
//   gaps     what DXMT, by its source, gets wrong or leaves out
//   window   D3D10CreateDeviceAndSwapChain, Present and ResizeBuffers. It opens a window and
//            runs only when it is named
//
// Each step has a device of its own and ends in pass or fail, a gap step in pass, left out or
// wrong.
//
//   --warp         asks for Microsoft's software device
//   --wrong-value  the first comparison of the run that counts expects another value, so that
//                  the run must fail
//   --survive      the gap steps never fail the run

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d10_1.h>

#include "d3d11_quads.h"
#include "test_output.h"

// The side of the target and of the staging texture, and the pixels of a picture.
#define SIDE 64U
#define PIXELS ((size_t)SIDE * SIDE)
// The objects that a step can hold until its end.
#define HELD 64U

#define RELEASE(object) PP_QUADS_RELEASE(object)
// Names a call that failed with its own text.
#define TRY(g, call) succeeded((g), #call, (call))

// The run, the step that runs, and the device of the step with what its quads need.
struct gpu {
    struct pp_test_run *run;
    D3D10_DRIVER_TYPE type;
    bool wrong_value;
    bool survive;
    const char *row;
    const char *step;
    bool gap;
    bool refused;
    unsigned wrong;
    ID3D10Device *device;
    ID3D10Texture2D *texture;
    ID3D10Texture2D *staging;
    ID3D10RenderTargetView *target;
    ID3D10VertexShader *vertex;
    ID3D10PixelShader *color;
    ID3D10PixelShader *textured;
    ID3D10InputLayout *layout;
    ID3D10Buffer *vertices;
    ID3D10Buffer *constants;
    ID3D10SamplerState *nearest;
    // The size of the target that quads are drawn into.
    unsigned width;
    unsigned height;
    // Released at the end of the step, the last first.
    IUnknown *held[HELD];
    unsigned holding;
    HWND window;
};

static const struct pp_quads_color background = {20U, 40U, 90U, 255U};
static const struct pp_quads_color red = {255U, 0U, 0U, 255U};
static const struct pp_quads_color green = {0U, 255U, 0U, 255U};
static const struct pp_quads_color blue = {0U, 0U, 255U, 255U};
static const struct pp_quads_color white = {255U, 255U, 255U, 255U};
static const struct pp_quads_color cyan = {0U, 255U, 255U, 255U};
static const struct pp_quads_color half_red = {255U, 0U, 0U, 128U};

static const char quads_hlsl[] =
    "cbuffer values : register(b0) { float4 place; float4 tint; };\n"
    "Texture2D picture : register(t0);\n"
    "SamplerState nearest : register(s0);\n"
    "struct shaded { float4 position : SV_POSITION; float2 at : TEXCOORD0; float4 color : COLOR0; "
    "};\n"
    "shaded vs_quad(float3 position : POSITION, float2 at : TEXCOORD0, float4 color : COLOR0) {\n"
    "    shaded result;\n"
    "    result.position = float4(position.xy * place.xy + place.zw, position.z, 1.0);\n"
    "    result.at = at;\n"
    "    result.color = color * tint;\n"
    "    return result;\n"
    "}\n"
    "float4 ps_color(shaded input) : SV_TARGET { return input.color; }\n"
    "float4 ps_textured(shaded input) : SV_TARGET {\n"
    "    return picture.Sample(nearest, input.at) * input.color;\n"
    "}\n"
    "float4 ps_green(shaded input) : SV_TARGET { return float4(0.0, 1.0, 0.0, 1.0); }\n";

// ---- Outcomes -------------------------------------------------------------------------------

// Whether a wrong value counts as a failure of the run: not in a gap step with --survive.
static bool counted(const struct gpu *g) { return (g->gap && g->survive) == 0; }

static void report(struct gpu *g, const char *text) {
    char what[256];
    (void)snprintf(what, sizeof what, "%s: %s: %s", g->row, g->step, text);
    g->wrong++;
    if (counted(g)) {
        (void)pp_test_check(g->run, false, what);
    } else {
        (void)fprintf(stderr, "d3d10: %s\n", what);
    }
}

static bool succeeded(struct gpu *g, const char *call, HRESULT result) {
    if (SUCCEEDED(result)) {
        return true;
    }
    char what[192];
    (void)snprintf(what, sizeof what, "0x%08lX from %s", (unsigned long)result, call);
    report(g, what);
    return false;
}

// True once, for the comparison that --wrong-value gives another value.
static bool planted(struct gpu *g) {
    const bool plant = (g->wrong_value && counted(g)) != 0;
    g->wrong_value = (g->wrong_value && !plant) != 0;
    return plant;
}

static void expect_value(struct gpu *g, const char *what, unsigned long long is,
                         unsigned long long wanted) {
    wanted ^= planted(g) ? 1U : 0U;
    if (is != wanted) {
        char text[192];
        (void)snprintf(text, sizeof text, "%s: %llu, not %llu", what, is, wanted);
        report(g, text);
    }
}

// Each byte within the tolerance. One line names the first that is not.
static bool expect_bytes(struct gpu *g, const char *what, const uint8_t *is, const uint8_t *wanted,
                         size_t count, int tolerance) {
    const bool plant = planted(g);
    for (size_t index = 0U; index < count; index++) {
        const int value = (int)((unsigned)wanted[index] ^ (plant && index == 0U ? 128U : 0U));
        if ((int)is[index] - value > tolerance || value - (int)is[index] > tolerance) {
            char text[192];
            (void)snprintf(text, sizeof text, "%s: byte %u is %u, not %d", what, (unsigned)index,
                           is[index], value);
            report(g, text);
            return false;
        }
    }
    return true;
}

// Keeps a reference until the end of the step.
static void *keep(struct gpu *g, void *object) {
    if (object != NULL && g->holding < HELD) {
        g->held[g->holding++] = (IUnknown *)object;
    }
    return object;
}

// ---- Pictures -------------------------------------------------------------------------------

// The picture that the target should have. A skipped pixel is not judged.
static struct {
    struct pp_quads_color at[PIXELS];
    bool skipped[PIXELS];
} picture;

static uint8_t read_pixels[PIXELS * 4U];

static void picture_clear(struct pp_quads_color color) {
    for (size_t at = 0U; at < PIXELS; at++) {
        picture.at[at] = color;
        picture.skipped[at] = false;
    }
}

static struct pp_quads_rect box(float left, float top, float right, float bottom) {
    return (struct pp_quads_rect){left, top, right, bottom};
}

// A rectangle of whole pixels. The pixels closer to its edge than margin, inside or outside, are
// not judged.
static void paint(struct pp_quads_rect rect, struct pp_quads_color color, int margin) {
    for (int at = 0; at < (int)PIXELS; at++) {
        const int x = at % (int)SIDE;
        const int y = at / (int)SIDE;
        const int inside_x = x - (int)rect.left < (int)rect.right - 1 - x ? x - (int)rect.left
                                                                          : (int)rect.right - 1 - x;
        const int inside_y = y - (int)rect.top < (int)rect.bottom - 1 - y
                                 ? y - (int)rect.top
                                 : (int)rect.bottom - 1 - y;
        const int inside = inside_x < inside_y ? inside_x : inside_y;
        if (inside >= margin) {
            picture.at[at] = color;
            picture.skipped[at] = false;
        } else if (inside >= -margin) {
            picture.skipped[at] = true;
        }
    }
}

// Copies the top left of the staging texture into read_pixels, row after row with no gap.
static bool map_staging(struct gpu *g, unsigned width, unsigned height) {
    D3D10_MAPPED_TEXTURE2D mapped = {NULL, 0U};
    if (!TRY(g, ID3D10Texture2D_Map(g->staging, 0U, D3D10_MAP_READ, 0U, &mapped))) {
        return false;
    }
    const size_t row_bytes = (size_t)width * 4U;
    for (size_t row = 0U; row < height; row++) {
        memcpy(read_pixels + (row * row_bytes),
               (const uint8_t *)mapped.pData + (row * mapped.RowPitch), row_bytes);
    }
    ID3D10Texture2D_Unmap(g->staging, 0U);
    return true;
}

// Reads width by height texels from (left, top) of a texture, through the staging texture.
static bool read_back(struct gpu *g, ID3D10Texture2D *texture, unsigned left, unsigned top,
                      unsigned width, unsigned height) {
    const D3D10_BOX part = {left, top, 0U, left + width, top + height, 1U};
    ID3D10Device_CopySubresourceRegion(g->device, (ID3D10Resource *)g->staging, 0U, 0U, 0U, 0U,
                                       (ID3D10Resource *)texture, 0U, &part);
    return map_staging(g, width, height);
}

// Compares the pixels that were read with the picture. One line names the first wrong pixel.
static void compare_picture(struct gpu *g, const char *part, int tolerance) {
    for (unsigned at = 0U; at < PIXELS; at++) {
        char what[64];
        (void)snprintf(what, sizeof what, "%s: pixel (%u, %u)", part, at % SIDE, at / SIDE);
        if (!picture.skipped[at] &&
            !expect_bytes(g, what, read_pixels + ((size_t)at * 4U),
                          (const uint8_t *)&picture.at[at], 4U, tolerance)) {
            return;
        }
    }
}

// Judges the 64 by 64 pixels of a texture from (left, top) on.
static void expect_picture(struct gpu *g, const char *part, ID3D10Texture2D *texture, unsigned left,
                           unsigned top, int tolerance) {
    if (read_back(g, texture, left, top, SIDE, SIDE)) {
        compare_picture(g, part, tolerance);
    }
}

static void show(struct gpu *g, const char *part, int tolerance) {
    expect_picture(g, part, g->texture, 0U, 0U, tolerance);
}

// ---- Device and resources -------------------------------------------------------------------

static void floats_of(struct pp_quads_color color, float floats[4]) {
    floats[0] = (float)color.red / 255.0F;
    floats[1] = (float)color.green / 255.0F;
    floats[2] = (float)color.blue / 255.0F;
    floats[3] = (float)color.alpha / 255.0F;
}

static void clear(struct gpu *g, ID3D10RenderTargetView *target, struct pp_quads_color color) {
    float floats[4];
    floats_of(color, floats);
    ID3D10Device_ClearRenderTargetView(g->device, target, floats);
}

// A square texture of one level and one sample, with its first texels when there are any.
static ID3D10Texture2D *square(struct gpu *g, UINT side, DXGI_FORMAT format, D3D10_USAGE usage,
                               UINT bind, const void *data) {
    const UINT access = usage == D3D10_USAGE_STAGING ? (UINT)D3D10_CPU_ACCESS_READ : 0U;
    const D3D10_TEXTURE2D_DESC description = {
        side, side, 1U, 1U, format, {1U, 0U}, usage, bind, access, 0U,
    };
    const D3D10_SUBRESOURCE_DATA initial = {data, side * 4U, 0U};
    ID3D10Texture2D *texture = NULL;
    (void)TRY(g, ID3D10Device_CreateTexture2D(g->device, &description,
                                              data != NULL ? &initial : NULL, &texture));
    return keep(g, texture);
}

static ID3D10Texture2D *plain(struct gpu *g, UINT side, UINT bind, const void *data) {
    return square(g, side, DXGI_FORMAT_R8G8B8A8_UNORM, D3D10_USAGE_DEFAULT, bind, data);
}

static ID3D10ShaderResourceView *view_of(struct gpu *g, ID3D10Texture2D *texture) {
    ID3D10ShaderResourceView *view = NULL;
    if (texture != NULL) {
        (void)TRY(g, ID3D10Device_CreateShaderResourceView(g->device, (ID3D10Resource *)texture,
                                                           NULL, &view));
    }
    return keep(g, view);
}

static ID3D10Buffer *buffer_of(struct gpu *g, D3D10_USAGE usage, UINT bind, UINT bytes,
                               const void *data) {
    const D3D10_BUFFER_DESC description = {
        bytes, usage, bind, usage == D3D10_USAGE_DYNAMIC ? (UINT)D3D10_CPU_ACCESS_WRITE : 0U, 0U,
    };
    const D3D10_SUBRESOURCE_DATA initial = {data, 0U, 0U};
    ID3D10Buffer *buffer = NULL;
    (void)TRY(g, ID3D10Device_CreateBuffer(g->device, &description, data != NULL ? &initial : NULL,
                                           &buffer));
    return keep(g, buffer);
}

// A blend state that writes all channels. One that blends takes the same factors for alpha as
// ONE and ZERO.
static ID3D10BlendState *blend_of(struct gpu *g, BOOL blending, D3D10_BLEND source,
                                  D3D10_BLEND destination) {
    D3D10_BLEND_DESC description;
    memset(&description, 0, sizeof description);
    description.RenderTargetWriteMask[0] = D3D10_COLOR_WRITE_ENABLE_ALL;
    if (blending) {
        description.BlendEnable[0] = TRUE;
        description.SrcBlend = source;
        description.DestBlend = destination;
        description.BlendOp = D3D10_BLEND_OP_ADD;
        description.SrcBlendAlpha = D3D10_BLEND_ONE;
        description.DestBlendAlpha = D3D10_BLEND_ZERO;
        description.BlendOpAlpha = D3D10_BLEND_OP_ADD;
    }
    ID3D10BlendState *state = NULL;
    (void)TRY(g, ID3D10Device_CreateBlendState(g->device, &description, &state));
    return keep(g, state);
}

// Depth LESS with writes, and a stencil test that both faces share.
static ID3D10DepthStencilState *stencil_of(struct gpu *g, BOOL depth, D3D10_STENCIL_OP pass,
                                           D3D10_COMPARISON_FUNC test) {
    const D3D10_DEPTH_STENCILOP_DESC face = {
        D3D10_STENCIL_OP_KEEP,
        D3D10_STENCIL_OP_KEEP,
        pass,
        test,
    };
    const D3D10_DEPTH_STENCIL_DESC description = {
        depth, D3D10_DEPTH_WRITE_MASK_ALL, D3D10_COMPARISON_LESS, TRUE, 0xFFU, 0xFFU, face, face,
    };
    ID3D10DepthStencilState *state = NULL;
    (void)TRY(g, ID3D10Device_CreateDepthStencilState(g->device, &description, &state));
    return keep(g, state);
}

// Prints a compiler's messages and releases them.
static void messages_of(struct gpu *g, HRESULT result, ID3D10Blob *messages) {
    if (FAILED(result) && messages != NULL) {
        pp_test_line(g->run, "info: %.*s", (int)ID3D10Blob_GetBufferSize(messages),
                     (const char *)ID3D10Blob_GetBufferPointer(messages));
    }
    RELEASE(messages);
}

static ID3D10Blob *compile(struct gpu *g, const char *entry, const char *profile) {
    ID3D10Blob *code = NULL;
    ID3D10Blob *messages = NULL;
    const HRESULT result =
        D3D10CompileShader(quads_hlsl, strlen(quads_hlsl), NULL, NULL, NULL, entry, profile,
                           D3D10_SHADER_ENABLE_STRICTNESS, &code, &messages);
    messages_of(g, result, messages);
    (void)succeeded(g, entry, result);
    return keep(g, code);
}

static ID3D10PixelShader *pixel_of(struct gpu *g, const char *entry) {
    ID3D10PixelShader *shader = NULL;
    ID3D10Blob *code = compile(g, entry, "ps_4_0");
    if (code != NULL) {
        (void)TRY(g, ID3D10Device_CreatePixelShader(g->device, ID3D10Blob_GetBufferPointer(code),
                                                    ID3D10Blob_GetBufferSize(code), &shader));
    }
    return keep(g, shader);
}

static ID3D10InputLayout *layout_of(struct gpu *g, const D3D10_INPUT_ELEMENT_DESC *elements,
                                    UINT count, const void *code, SIZE_T size) {
    ID3D10InputLayout *layout = NULL;
    (void)TRY(g, ID3D10Device_CreateInputLayout(g->device, elements, count, code, size, &layout));
    return keep(g, layout);
}

// Writes count bytes over a dynamic buffer from an offset on.
static void write_buffer(struct gpu *g, ID3D10Buffer *buffer, D3D10_MAP map, size_t offset,
                         const void *data, size_t count) {
    void *mapped = NULL;
    if (buffer != NULL && TRY(g, ID3D10Buffer_Map(buffer, map, 0U, &mapped))) {
        memcpy((uint8_t *)mapped + offset, data, count);
        ID3D10Buffer_Unmap(buffer);
    }
}

// The constants of the quads: the scale and offset of the position, and the color's factor.
static void set_values(struct gpu *g, float right, float down, struct pp_quads_color tint) {
    float values[8] = {1.0F, 1.0F, right, down};
    floats_of(tint, values + 4);
    write_buffer(g, g->constants, D3D10_MAP_WRITE_DISCARD, 0U, values, sizeof values);
}

// The strip of a quad over a rectangle of pixels of the target, with the whole texture on it.
static void corners_of(const struct gpu *g, struct pp_quads_vertex *corners,
                       struct pp_quads_rect place, float z, struct pp_quads_color color) {
    pp_quads_corners(corners, g->width, g->height, place, box(0.0F, 0.0F, 1.0F, 1.0F), z, color);
}

static void upload_quad(struct gpu *g, struct pp_quads_rect place, float z,
                        struct pp_quads_color color) {
    struct pp_quads_vertex corners[4];
    corners_of(g, corners, place, z, color);
    write_buffer(g, g->vertices, D3D10_MAP_WRITE_DISCARD, 0U, corners, sizeof corners);
}

static void draw_quad(struct gpu *g, struct pp_quads_rect place, float z,
                      struct pp_quads_color color) {
    upload_quad(g, place, z, color);
    ID3D10Device_Draw(g->device, 4U, 0U);
}

static void set_viewport(struct gpu *g, INT left, INT top, UINT width, UINT height) {
    const D3D10_VIEWPORT viewport = {left, top, width, height, 0.0F, 1.0F};
    ID3D10Device_RSSetViewports(g->device, 1U, &viewport);
}

// Binds all that a quad needs, with a pixel shader and the texture that it samples.
static void use_quads(struct gpu *g, ID3D10PixelShader *shader, ID3D10ShaderResourceView *view) {
    const UINT stride = sizeof(struct pp_quads_vertex);
    const UINT offset = 0U;
    ID3D10Device_IASetInputLayout(g->device, g->layout);
    ID3D10Device_IASetVertexBuffers(g->device, 0U, 1U, &g->vertices, &stride, &offset);
    ID3D10Device_IASetPrimitiveTopology(g->device, D3D10_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
    ID3D10Device_VSSetShader(g->device, g->vertex);
    ID3D10Device_VSSetConstantBuffers(g->device, 0U, 1U, &g->constants);
    ID3D10Device_PSSetShader(g->device, shader);
    ID3D10Device_PSSetShaderResources(g->device, 0U, 1U, &view);
    ID3D10Device_PSSetSamplers(g->device, 0U, 1U, &g->nearest);
    ID3D10Device_OMSetRenderTargets(g->device, 1U, &g->target, NULL);
    set_viewport(g, 0, 0, g->width, g->height);
    set_values(g, 0.0F, 0.0F, white);
}

// One element of struct pp_quads_vertex.
#define ELEMENT(name, format, member)                                                              \
    {name,                                                                                         \
     0U,                                                                                           \
     format,                                                                                       \
     0U,                                                                                           \
     (UINT)offsetof(struct pp_quads_vertex, member),                                               \
     D3D10_INPUT_PER_VERTEX_DATA,                                                                  \
     0U}

static const D3D10_INPUT_ELEMENT_DESC quad_elements[] = {
    ELEMENT("POSITION", DXGI_FORMAT_R32G32B32_FLOAT, position),
    ELEMENT("TEXCOORD", DXGI_FORMAT_R32G32_FLOAT, texture),
    ELEMENT("COLOR", DXGI_FORMAT_R8G8B8A8_UNORM, color),
};

// The resources of a step on a device, whose reference it takes.
static bool gpu_make(struct gpu *g, ID3D10Device *device) {
    const unsigned before = g->wrong;
    g->device = device;
    g->width = SIDE;
    g->height = SIDE;
    g->texture = plain(g, SIDE, D3D10_BIND_RENDER_TARGET, NULL);
    (void)TRY(g, ID3D10Device_CreateRenderTargetView(device, (ID3D10Resource *)g->texture, NULL,
                                                     &g->target));
    (void)keep(g, g->target);
    g->staging = square(g, SIDE, DXGI_FORMAT_R8G8B8A8_UNORM, D3D10_USAGE_STAGING, 0U, NULL);
    ID3D10Blob *code = compile(g, "vs_quad", "vs_4_0");
    if (code != NULL) {
        (void)TRY(g, ID3D10Device_CreateVertexShader(device, ID3D10Blob_GetBufferPointer(code),
                                                     ID3D10Blob_GetBufferSize(code), &g->vertex));
        (void)keep(g, g->vertex);
        g->layout = layout_of(g, quad_elements, 3U, ID3D10Blob_GetBufferPointer(code),
                              ID3D10Blob_GetBufferSize(code));
    }
    g->color = pixel_of(g, "ps_color");
    g->textured = pixel_of(g, "ps_textured");
    g->vertices = buffer_of(g, D3D10_USAGE_DYNAMIC, D3D10_BIND_VERTEX_BUFFER,
                            16U * sizeof(struct pp_quads_vertex), NULL);
    g->constants = buffer_of(g, D3D10_USAGE_DYNAMIC, D3D10_BIND_CONSTANT_BUFFER, 32U, NULL);
    const D3D10_SAMPLER_DESC sampler = {
        .Filter = D3D10_FILTER_MIN_MAG_MIP_POINT,
        .AddressU = D3D10_TEXTURE_ADDRESS_CLAMP,
        .AddressV = D3D10_TEXTURE_ADDRESS_CLAMP,
        .AddressW = D3D10_TEXTURE_ADDRESS_CLAMP,
        .MaxAnisotropy = 1U,
        .ComparisonFunc = D3D10_COMPARISON_NEVER,
        .MaxLOD = D3D10_FLOAT32_MAX,
    };
    (void)TRY(g, ID3D10Device_CreateSamplerState(device, &sampler, &g->nearest));
    (void)keep(g, g->nearest);
    return g->wrong == before;
}

// The read back waits for all that was drawn. DXMT frees the shaders of a device that is released
// under the threads that still compile them (docs/design/graphics-dxmt.md).
static void gpu_free(struct gpu *g) {
    if (g->device != NULL) {
        if (g->texture != NULL && g->staging != NULL) {
            (void)read_back(g, g->texture, 0U, 0U, 1U, 1U);
        }
        ID3D10Device_ClearState(g->device);
    }
    while (g->holding > 0U) {
        g->holding--;
        RELEASE(g->held[g->holding]);
    }
    RELEASE(g->device);
    if (g->window != NULL) {
        (void)DestroyWindow(g->window);
        g->window = NULL;
    }
}

// Waits for the data of a query. False after another answer than S_OK or after the limit.
static bool wait_data(struct gpu *g, void *query, void *data, UINT size, unsigned seconds) {
    const ULONGLONG end = GetTickCount64() + ((ULONGLONG)seconds * 1000U);
    HRESULT result = S_FALSE;
    for (;;) {
        result = ID3D10Asynchronous_GetData((ID3D10Asynchronous *)query, data, size, 0U);
        if (result != S_FALSE || GetTickCount64() > end) {
            break;
        }
        Sleep(1U);
    }
    if (result != S_OK) {
        (void)succeeded(g, "GetData", result == S_FALSE ? E_PENDING : result);
    }
    return result == S_OK;
}

static ID3D10Query *query_of(struct gpu *g, D3D10_QUERY kind) {
    const D3D10_QUERY_DESC description = {kind, 0U};
    ID3D10Query *query = NULL;
    (void)TRY(g, ID3D10Device_CreateQuery(g->device, &description, &query));
    return keep(g, query);
}

// ---- The row device -------------------------------------------------------------------------

// A clear fills the whole view, and n/255 is stored as n.
static void create_10(struct gpu *g) {
    const struct pp_quads_color color = {51U, 102U, 153U, 255U};
    expect_value(g, "the creation flags", ID3D10Device_GetCreationFlags(g->device), 0U);
    clear(g, g->target, color);
    ID3D10Device_CopyResource(g->device, (ID3D10Resource *)g->staging,
                              (ID3D10Resource *)g->texture);
    picture_clear(color);
    if (map_staging(g, SIDE, SIDE)) {
        compare_picture(g, "the clear", 1);
    }
}

// ---- The row quads --------------------------------------------------------------------------

// Point sampling gives the texel that holds the coordinate. The constants move the quad.
static void textured(struct gpu *g) {
    const struct pp_quads_color texels[4] = {red, green, blue, white};
    ID3D10ShaderResourceView *view = view_of(g, plain(g, 2U, D3D10_BIND_SHADER_RESOURCE, texels));
    use_quads(g, g->textured, view);
    set_values(g, 0.5F, -0.5F, white);
    clear(g, g->target, background);
    draw_quad(g, box(0.0F, 0.0F, 16.0F, 16.0F), 0.5F, white);
    picture_clear(background);
    for (unsigned index = 0U; index < 4U; index++) {
        const float left = index % 2U == 0U ? 16.0F : 24.0F;
        const float top = index < 2U ? 16.0F : 24.0F;
        paint(box(left, top, left + 8.0F, top + 8.0F), texels[index], 1);
    }
    show(g, "the texels", 1);
}

// Source over destination by the blend equation, and the source's alpha. A description that is
// all zero but for the write mask blends nothing.
static void blend(struct gpu *g) {
    const struct pp_quads_rect mixed = {8.0F, 8.0F, 24.0F, 24.0F};
    const struct pp_quads_rect opaque = {32.0F, 8.0F, 48.0F, 24.0F};
    const float factor[4] = {0.0F, 0.0F, 0.0F, 0.0F};
    ID3D10BlendState *over = blend_of(g, TRUE, D3D10_BLEND_SRC_ALPHA, D3D10_BLEND_INV_SRC_ALPHA);
    ID3D10BlendState *off = blend_of(g, FALSE, D3D10_BLEND_ZERO, D3D10_BLEND_ZERO);
    use_quads(g, g->color, NULL);
    clear(g, g->target, blue);
    ID3D10Device_OMSetBlendState(g->device, over, factor, 0xFFFFFFFFU);
    draw_quad(g, mixed, 0.5F, half_red);
    ID3D10Device_OMSetBlendState(g->device, off, factor, 0xFFFFFFFFU);
    draw_quad(g, opaque, 0.5F, half_red);
    picture_clear(blue);
    paint(mixed, (struct pp_quads_color){128U, 0U, 127U, 128U}, 0);
    paint(opaque, half_red, 0);
    show(g, "the blended quads", 2);
}

// A near quad keeps a far one away by LESS, and its REPLACE leaves 1 in the stencil, where the
// EQUAL test then lets a third quad through.
static void depth_stencil(struct gpu *g) {
    ID3D10Texture2D *texture = square(g, SIDE, DXGI_FORMAT_D24_UNORM_S8_UINT, D3D10_USAGE_DEFAULT,
                                      D3D10_BIND_DEPTH_STENCIL, NULL);
    ID3D10DepthStencilView *view = NULL;
    (void)TRY(
        g, ID3D10Device_CreateDepthStencilView(g->device, (ID3D10Resource *)texture, NULL, &view));
    (void)keep(g, view);
    ID3D10DepthStencilState *write =
        stencil_of(g, TRUE, D3D10_STENCIL_OP_REPLACE, D3D10_COMPARISON_ALWAYS);
    ID3D10DepthStencilState *match =
        stencil_of(g, FALSE, D3D10_STENCIL_OP_KEEP, D3D10_COMPARISON_EQUAL);
    const struct pp_quads_rect near_place = {8.0F, 8.0F, 24.0F, 24.0F};
    const struct pp_quads_rect far_place = {8.0F, 8.0F, 40.0F, 40.0F};
    use_quads(g, g->color, NULL);
    clear(g, g->target, background);
    ID3D10Device_ClearDepthStencilView(
        g->device, view, (UINT)D3D10_CLEAR_DEPTH | (UINT)D3D10_CLEAR_STENCIL, 1.0F, 0U);
    ID3D10Device_OMSetRenderTargets(g->device, 1U, &g->target, view);
    ID3D10Device_OMSetDepthStencilState(g->device, write, 1U);
    draw_quad(g, near_place, 0.25F, green);
    ID3D10Device_OMSetDepthStencilState(g->device, NULL, 0U);
    draw_quad(g, far_place, 0.75F, red);
    picture_clear(background);
    paint(far_place, red, 0);
    paint(near_place, green, 0);
    show(g, "depth", 1);
    ID3D10Device_OMSetDepthStencilState(g->device, match, 1U);
    draw_quad(g, box(0.0F, 0.0F, 64.0F, 64.0F), 0.5F, white);
    paint(near_place, white, 0);
    show(g, "stencil", 1);
}

// ---- The row buffers ------------------------------------------------------------------------

// Eight cells in two rows, four in each.
static struct pp_quads_rect cell(unsigned index) {
    const float left = 4.0F + (16.0F * (float)(index % 4U));
    const float top = index < 4U ? 8.0F : 40.0F;
    return box(left, top, left + 8.0F, top + 8.0F);
}

// A DISCARD never changes what an earlier draw reads, and NO_OVERWRITE writes only bytes that no
// draw reads yet. The second four quads take the offsets of the first.
static void ring(struct gpu *g) {
    const struct pp_quads_color colors[4] = {red, green, blue, white};
    use_quads(g, g->color, NULL);
    for (unsigned frame = 0U; frame < 3U; frame++) {
        clear(g, g->target, background);
        picture_clear(background);
        for (unsigned quad = 0U; quad < 8U; quad++) {
            const struct pp_quads_color color = colors[(quad + frame + (quad / 4U)) % 4U];
            struct pp_quads_vertex corners[4];
            corners_of(g, corners, cell(quad), 0.5F, color);
            write_buffer(g, g->vertices,
                         quad % 4U == 0U ? D3D10_MAP_WRITE_DISCARD : D3D10_MAP_WRITE_NO_OVERWRITE,
                         (size_t)(quad % 4U) * sizeof corners, corners, sizeof corners);
            ID3D10Device_Draw(g->device, 4U, (quad % 4U) * 4U);
            paint(cell(quad), color, 0);
        }
        show(g, "a frame of the ring", 1);
    }
}

// ---- The row queries ------------------------------------------------------------------------

static void event(struct gpu *g) {
    ID3D10Query *query = query_of(g, D3D10_QUERY_EVENT);
    BOOL done = FALSE;
    if (query == NULL) {
        return;
    }
    ID3D10Query_End(query);
    ID3D10Device_Flush(g->device);
    if (wait_data(g, query, &done, sizeof done, 10U)) {
        expect_value(g, "the event", done != FALSE, 1U);
    }
}

// ---- The row block --------------------------------------------------------------------------

// Apply puts back what Capture took, even after ClearState: the draw after it is as before.
static void block(struct gpu *g) {
    D3D10_STATE_BLOCK_MASK mask;
    ID3D10StateBlock *stored = NULL;
    ID3D10BlendState *before = blend_of(g, FALSE, D3D10_BLEND_ZERO, D3D10_BLEND_ZERO);
    ID3D10BlendState *other = blend_of(g, TRUE, D3D10_BLEND_ONE, D3D10_BLEND_ZERO);
    ID3D10PixelShader *greens = pixel_of(g, "ps_green");
    (void)TRY(g, D3D10StateBlockMaskEnableAll(&mask));
    if (!TRY(g, D3D10CreateStateBlock(g->device, &mask, &stored))) {
        return;
    }
    (void)keep(g, stored);
    const float factor[4] = {0.0F, 0.0F, 0.0F, 0.0F};
    const D3D10_RECT scissor = {0, 0, 64, 64};
    use_quads(g, g->color, NULL);
    set_viewport(g, 32, 32, 32U, 32U);
    ID3D10Device_RSSetScissorRects(g->device, 1U, &scissor);
    ID3D10Device_OMSetBlendState(g->device, before, factor, 0xFFFFFFFFU);
    upload_quad(g, box(0.0F, 0.0F, 64.0F, 64.0F), 0.5F, red);
    (void)TRY(g, ID3D10StateBlock_Capture(stored));
    clear(g, g->target, background);
    set_viewport(g, 0, 0, 32U, 64U);
    ID3D10Device_PSSetShader(g->device, greens);
    ID3D10Device_OMSetBlendState(g->device, other, factor, 0xFFFFFFFFU);
    ID3D10Device_Draw(g->device, 4U, 0U);
    ID3D10Device_ClearState(g->device);
    (void)TRY(g, ID3D10StateBlock_Apply(stored));
    ID3D10PixelShader *shader = NULL;
    ID3D10BlendState *blending = NULL;
    float factor_now[4];
    UINT sample_mask = 0U;
    UINT one = 1U;
    D3D10_VIEWPORT viewport = {0};
    ID3D10Device_PSGetShader(g->device, &shader);
    ID3D10Device_OMGetBlendState(g->device, &blending, factor_now, &sample_mask);
    ID3D10Device_RSGetViewports(g->device, &one, &viewport);
    expect_value(g, "the captured pixel shader is back", shader == g->color, 1U);
    expect_value(g, "the captured blend state is back", blending == before, 1U);
    expect_value(g, "the viewport's left", (unsigned)viewport.TopLeftX, 32U);
    expect_value(g, "the viewport's width", viewport.Width, 32U);
    RELEASE(blending);
    RELEASE(shader);
    ID3D10Device_Draw(g->device, 4U, 0U);
    picture_clear(background);
    paint(box(0.0F, 0.0F, 32.0F, 64.0F), green, 0);
    paint(box(32.0F, 32.0F, 64.0F, 64.0F), red, 0);
    show(g, "the two draws", 1);
}

// ---- The row effect -------------------------------------------------------------------------

static const char effect_hlsl[] =
    "cbuffer frame { float4x4 place; float4 tint; float weight; };\n"
    "Texture2D picture;\n"
    "SamplerState nearest { Filter = MIN_MAG_MIP_POINT; AddressU = Clamp; AddressV = Clamp; };\n"
    "BlendState off { BlendEnable[0] = FALSE; RenderTargetWriteMask[0] = 0x0F; };\n"
    "BlendState add { BlendEnable[0] = TRUE; RenderTargetWriteMask[0] = 0x0F;\n"
    "    SrcBlend = ONE; DestBlend = ONE; BlendOp = ADD;\n"
    "    SrcBlendAlpha = ONE; DestBlendAlpha = ONE; BlendOpAlpha = ADD; };\n"
    "DepthStencilState flat_depth { DepthEnable = FALSE; };\n"
    "RasterizerState both_sides { CullMode = NONE; };\n"
    "struct shaded { float4 position : SV_POSITION; float2 at : TEXCOORD0; };\n"
    "shaded vs_main(float3 position : POSITION, float2 at : TEXCOORD0) {\n"
    "    shaded result = { mul(float4(position, 1.0), place), at };\n"
    "    return result;\n"
    "}\n"
    "float4 ps_picture(shaded i) : SV_TARGET { return picture.Sample(nearest, i.at) * tint; }\n"
    "float4 ps_weight(shaded i) : SV_TARGET { return float4(weight, 0.0, 0.0, 0.0); }\n"
    "technique10 draw {\n"
    "    pass first {\n"
    "        SetVertexShader(CompileShader(vs_4_0, vs_main())); SetGeometryShader(NULL);\n"
    "        SetPixelShader(CompileShader(ps_4_0, ps_picture()));\n"
    "        SetBlendState(off, float4(0.0, 0.0, 0.0, 0.0), 0xFFFFFFFF);\n"
    "        SetDepthStencilState(flat_depth, 0); SetRasterizerState(both_sides); }\n"
    "    pass second {\n"
    "        SetVertexShader(CompileShader(vs_4_0, vs_main())); SetGeometryShader(NULL);\n"
    "        SetPixelShader(CompileShader(ps_4_0, ps_weight()));\n"
    "        SetBlendState(add, float4(0.0, 0.0, 0.0, 0.0), 0xFFFFFFFF);\n"
    "        SetDepthStencilState(flat_depth, 0); SetRasterizerState(both_sides); }\n"
    "}\n";

static ID3D10EffectVariable *variable(ID3D10Effect *effect, const char *name) {
    return ID3D10Effect_GetVariableByName(effect, name);
}

static ID3D10EffectPass *pass_of(ID3D10Effect *effect, UINT index) {
    return ID3D10EffectTechnique_GetPassByIndex(ID3D10Effect_GetTechniqueByName(effect, "draw"),
                                                index);
}

// Compiles and creates the effect, sets its variables and binds a quad that covers clip space
// for the layout of the first pass, over a cleared target. NULL when there is nothing to draw.
static ID3D10Effect *make_effect(struct gpu *g) {
    char source[sizeof effect_hlsl];
    ID3D10Blob *code = NULL;
    ID3D10Blob *messages = NULL;
    ID3D10Effect *effect = NULL;
    memcpy(source, effect_hlsl, sizeof effect_hlsl);
    const HRESULT result =
        D3D10CompileEffectFromMemory(source, strlen(source), "effect", NULL, NULL,
                                     D3D10_SHADER_ENABLE_STRICTNESS, 0U, &code, &messages);
    messages_of(g, result, messages);
    if (succeeded(g, "D3D10CompileEffectFromMemory", result)) {
        (void)TRY(g, D3D10CreateEffectFromMemory(ID3D10Blob_GetBufferPointer(code),
                                                 ID3D10Blob_GetBufferSize(code), 0U, g->device,
                                                 NULL, &effect));
    }
    RELEASE(code);
    D3D10_PASS_DESC pass = {0};
    if (keep(g, effect) == NULL || !TRY(g, ID3D10EffectPass_GetDesc(pass_of(effect, 0U), &pass))) {
        return NULL;
    }
    ID3D10InputLayout *layout =
        layout_of(g, quad_elements, 2U, pass.pIAInputSignature, pass.IAInputSignatureSize);
    const struct pp_quads_color texel = {200U, 100U, 50U, 255U};
    const struct pp_quads_color texels[4] = {texel, texel, texel, texel};
    // A quarter of the size, moved to the lower right: the rows of a matrix for mul(vector, it).
    float place[16] = {
        0.25F, 0.0F, 0.0F, 0.0F, 0.0F,  0.25F, 0.0F, 0.0F,
        0.0F,  0.0F, 1.0F, 0.0F, 0.25F, -0.5F, 0.0F, 1.0F,
    };
    float tint[4] = {1.0F, 0.0F, 1.0F, 1.0F};
    (void)ID3D10EffectMatrixVariable_SetMatrix(
        ID3D10EffectVariable_AsMatrix(variable(effect, "place")), place);
    (void)ID3D10EffectVectorVariable_SetFloatVector(
        ID3D10EffectVariable_AsVector(variable(effect, "tint")), tint);
    (void)ID3D10EffectShaderResourceVariable_SetResource(
        ID3D10EffectVariable_AsShaderResource(variable(effect, "picture")),
        view_of(g, plain(g, 2U, D3D10_BIND_SHADER_RESOURCE, texels)));
    (void)ID3D10EffectScalarVariable_SetFloat(
        ID3D10EffectVariable_AsScalar(variable(effect, "weight")), 40.0F / 255.0F);
    use_quads(g, g->color, NULL);
    ID3D10Device_IASetInputLayout(g->device, layout);
    upload_quad(g, box(0.0F, 0.0F, 64.0F, 64.0F), 0.5F, white);
    clear(g, g->target, background);
    picture_clear(background);
    return effect;
}

// Pass one gives the texel times the tint, pass two adds the weight to the red. A matrix that
// is read the wrong way round puts the quad elsewhere.
static void draw(struct gpu *g) {
    const struct pp_quads_color colors[2] = {{200U, 0U, 50U, 255U}, {240U, 0U, 50U, 255U}};
    ID3D10Effect *effect = make_effect(g);
    for (UINT index = 0U; index < 2U && effect != NULL; index++) {
        if (TRY(g, ID3D10EffectPass_Apply(pass_of(effect, index), 0U))) {
            ID3D10Device_Draw(g->device, 4U, 0U);
        }
        paint(box(32.0F, 40.0F, 48.0F, 56.0F), colors[index], 0);
        show(g, index == 0U ? "pass one" : "pass two", 2);
    }
}

// ---- The row gaps ---------------------------------------------------------------------------

// An IUnknown of our own that counts its references. It lives as long as the program, since an
// object that is never destroyed keeps its reference.
struct counter {
    IUnknown unknown;
    LONG count;
};

static HRESULT STDMETHODCALLTYPE counter_query(IUnknown *self, REFIID iid, void **object) {
    *object = IsEqualGUID(iid, &IID_IUnknown) ? self : NULL;
    if (*object == NULL) {
        return E_NOINTERFACE;
    }
    (void)IUnknown_AddRef(self);
    return S_OK;
}

static ULONG STDMETHODCALLTYPE counter_add(IUnknown *self) {
    return (ULONG)InterlockedIncrement(&((struct counter *)self)->count);
}

static ULONG STDMETHODCALLTYPE counter_release(IUnknown *self) {
    return (ULONG)InterlockedDecrement(&((struct counter *)self)->count);
}

static IUnknownVtbl counter_table = {counter_query, counter_add, counter_release};

// The device releases a private interface when the object that holds it is destroyed.
static void gap_view_released(struct gpu *g) {
    static struct counter counters[3];
    static const GUID key = {0x7d1c9a52, 0x2f43, 0x4e0b, {0x9a, 0x6e, 1, 2, 3, 4, 5, 6}};
    ID3D10Texture2D *textures[2] = {NULL, NULL};
    ID3D10RenderTargetView *view = NULL;
    D3D10_TEXTURE2D_DESC description;
    ID3D10Texture2D_GetDesc(g->texture, &description);
    for (unsigned index = 0U; index < 3U; index++) {
        counters[index] = (struct counter){{&counter_table}, 1};
    }
    if (TRY(g, ID3D10Device_CreateTexture2D(g->device, &description, NULL, &textures[0])) &&
        TRY(g, ID3D10Device_CreateTexture2D(g->device, &description, NULL, &textures[1])) &&
        TRY(g, ID3D10Device_CreateRenderTargetView(g->device, (ID3D10Resource *)textures[0], NULL,
                                                   &view))) {
        (void)TRY(g,
                  ID3D10Texture2D_SetPrivateDataInterface(textures[0], &key, &counters[0].unknown));
        (void)TRY(g,
                  ID3D10RenderTargetView_SetPrivateDataInterface(view, &key, &counters[1].unknown));
        (void)TRY(g,
                  ID3D10Texture2D_SetPrivateDataInterface(textures[1], &key, &counters[2].unknown));
    }
    RELEASE(view);
    RELEASE(textures[0]);
    RELEASE(textures[1]);
    ID3D10Device_ClearState(g->device);
    ID3D10Device_Flush(g->device);
    pp_test_line(g->run,
                 "info: gap-view-released: references: the texture %ld, its view %ld, a texture "
                 "without a view %ld",
                 counters[0].count, counters[1].count, counters[2].count);
    expect_value(g, "the control, a texture without a view", (unsigned long)counters[2].count, 1U);
    expect_value(g, "the references on the texture", (unsigned long)counters[0].count, 1U);
    expect_value(g, "the references on the view", (unsigned long)counters[1].count, 1U);
}

// A predicate of a quad that was drawn is true.
static void gap_predicate(struct gpu *g) {
    const D3D10_QUERY_DESC description = {D3D10_QUERY_OCCLUSION_PREDICATE, 0U};
    ID3D10Predicate *predicate = NULL;
    const HRESULT result = ID3D10Device_CreatePredicate(g->device, &description, &predicate);
    BOOL drawn = FALSE;
    pp_test_line(g->run, "info: gap-predicate: CreatePredicate gave 0x%08lX",
                 (unsigned long)result);
    if (FAILED(result) || predicate == NULL) {
        g->refused = true;
        if (counted(g)) {
            (void)pp_test_check(g->run, false, "gap-predicate: there is no predicate");
        }
        return;
    }
    (void)keep(g, predicate);
    use_quads(g, g->color, NULL);
    ID3D10Predicate_Begin(predicate);
    draw_quad(g, box(0.0F, 0.0F, 32.0F, 32.0F), 0.5F, red);
    ID3D10Predicate_End(predicate);
    if (wait_data(g, predicate, &drawn, sizeof drawn, 10U)) {
        expect_value(g, "the predicate", drawn != FALSE, 1U);
    }
}

// The structure of Direct3D 10 has 8 counters, and a quad counts 4 vertices, 2 triangles and a
// pixel shader run for each pixel. The buffer is larger than any answer.
static void gap_statistics(struct gpu *g) {
    ID3D10Query *query = query_of(g, D3D10_QUERY_PIPELINE_STATISTICS);
    const UINT size = sizeof(D3D10_QUERY_DATA_PIPELINE_STATISTICS);
    D3D10_QUERY_DATA_PIPELINE_STATISTICS data[4] = {{0U}};
    if (query == NULL) {
        return;
    }
    pp_test_line(g->run, "info: gap-statistics: GetDataSize %u, the structure %u",
                 ID3D10Query_GetDataSize(query), size);
    expect_value(g, "GetDataSize", ID3D10Query_GetDataSize(query), size);
    use_quads(g, g->color, NULL);
    ID3D10Query_Begin(query);
    draw_quad(g, box(0.0F, 0.0F, 32.0F, 32.0F), 0.5F, red);
    ID3D10Query_End(query);
    if (wait_data(g, query, data, size, 2U)) {
        expect_value(g, "the vertices", data[0].IAVertices, 4U);
        expect_value(g, "the primitives", data[0].IAPrimitives, 2U);
        expect_value(g, "1024 pixel shader runs or more", data[0].PSInvocations >= 1024U, 1U);
    }
}

// ---- The row window -------------------------------------------------------------------------

// A borderless window of 256 by 128 with a swap chain as old games make it, and its device in
// place of the step's own.
static IDXGISwapChain *make_window(struct gpu *g) {
    gpu_free(g);
    const WNDCLASSW kind = {
        .lpfnWndProc = DefWindowProcW,
        .hInstance = GetModuleHandleW(NULL),
        .lpszClassName = L"d3d10_draws",
    };
    (void)RegisterClassW(&kind);
    g->window = CreateWindowExW(0U, kind.lpszClassName, kind.lpszClassName, WS_POPUP | WS_VISIBLE,
                                0, 0, 256, 128, NULL, NULL, kind.hInstance, NULL);
    DXGI_SWAP_CHAIN_DESC description = {
        .BufferDesc = {.Width = 256U, .Height = 128U, .Format = DXGI_FORMAT_R8G8B8A8_UNORM},
        .SampleDesc = {1U, 0U},
        .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
        .BufferCount = 1U,
        .OutputWindow = g->window,
        .Windowed = TRUE,
        .SwapEffect = DXGI_SWAP_EFFECT_DISCARD,
    };
    IDXGISwapChain *chain = NULL;
    ID3D10Device *device = NULL;
    if (g->window == NULL ||
        !TRY(g, D3D10CreateDeviceAndSwapChain(NULL, g->type, NULL, 0U, D3D10_SDK_VERSION,
                                              &description, &chain, &device))) {
        return NULL;
    }
    (void)keep(g, chain);
    return gpu_make(g, device) ? chain : NULL;
}

// Draws one frame with a quad near the far corner, judges the back buffer before Present, after
// which its contents are undefined, and presents.
static void window_frame(struct gpu *g, IDXGISwapChain *chain, unsigned width, unsigned height,
                         struct pp_quads_color color) {
    ID3D10Texture2D *back = NULL;
    ID3D10RenderTargetView *target = NULL;
    D3D10_TEXTURE2D_DESC description = {0};
    if (TRY(g, IDXGISwapChain_GetBuffer(chain, 0U, &IID_ID3D10Texture2D, (void **)&back))) {
        ID3D10Texture2D_GetDesc(back, &description);
    }
    expect_value(g, "the width of the back buffer", description.Width, width);
    expect_value(g, "the height of the back buffer", description.Height, height);
    if (back != NULL && TRY(g, ID3D10Device_CreateRenderTargetView(
                                   g->device, (ID3D10Resource *)back, NULL, &target))) {
        g->width = width;
        g->height = height;
        use_quads(g, g->color, NULL);
        ID3D10Device_OMSetRenderTargets(g->device, 1U, &target, NULL);
        clear(g, target, background);
        draw_quad(g,
                  box((float)width - 20.0F, (float)height - 20.0F, (float)width - 4.0F,
                      (float)height - 4.0F),
                  0.5F, color);
        picture_clear(background);
        paint(box(44.0F, 44.0F, 60.0F, 60.0F), color, 0);
        expect_picture(g, "the far corner", back, width - SIDE, height - SIDE, 1);
        ID3D10Device_OMSetRenderTargets(g->device, 0U, NULL, NULL);
    }
    RELEASE(target);
    RELEASE(back);
    const HRESULT shown = IDXGISwapChain_Present(chain, 0U, 0U);
    MSG message;
    while (PeekMessageW(&message, NULL, 0U, 0U, PM_REMOVE) != 0) {
        (void)DispatchMessageW(&message);
    }
    if (shown != DXGI_STATUS_OCCLUDED) {
        (void)succeeded(g, "Present", shown);
    }
}

// Frames on the window, then ResizeBuffers, which needs every reference on the buffers back, and
// a frame of the new size.
static void window_present(struct gpu *g) {
    const struct pp_quads_color colors[3] = {red, green, cyan};
    IDXGISwapChain *chain = make_window(g);
    if (chain == NULL) {
        return;
    }
    for (unsigned frame = 0U; frame < 3U; frame++) {
        window_frame(g, chain, 256U, 128U, colors[frame]);
    }
    ID3D10Device_ClearState(g->device);
    (void)TRY(g,
              IDXGISwapChain_ResizeBuffers(chain, 1U, 320U, 192U, DXGI_FORMAT_R8G8B8A8_UNORM, 0U));
    window_frame(g, chain, 320U, 192U, green);
}

// ---- Rows and arguments ---------------------------------------------------------------------

static const char *const rows[] = {
    "device", "quads", "buffers", "queries", "block", "effect", "gaps", "window",
};

#define ROWS (sizeof rows / sizeof rows[0])
#define GAPS_ROW 6U

static const struct {
    unsigned row;
    const char *name;
    void (*run)(struct gpu *g);
} steps[] = {
    {0U, "create-10", create_10},
    {1U, "textured", textured},
    {1U, "blend", blend},
    {1U, "depth-stencil", depth_stencil},
    {2U, "ring", ring},
    {3U, "event", event},
    {4U, "block", block},
    {5U, "draw", draw},
    {GAPS_ROW, "gap-view-released", gap_view_released},
    {GAPS_ROW, "gap-predicate", gap_predicate},
    {GAPS_ROW, "gap-statistics", gap_statistics},
    {GAPS_ROW + 1U, "present", window_present},
};

static void run_step(struct gpu *g, unsigned row, const char *name, void (*step)(struct gpu *)) {
    const unsigned before = g->run->failures;
    g->row = rows[row];
    g->step = name;
    g->gap = row == GAPS_ROW;
    g->refused = false;
    g->wrong = 0U;
    pp_test_line(g->run, "d3d10: %s: %s: drawing", g->row, g->step);
    ID3D10Device *device = NULL;
    if (TRY(g, D3D10CreateDevice(NULL, g->type, NULL, 0U, D3D10_SDK_VERSION, &device)) &&
        gpu_make(g, device)) {
        step(g);
    }
    if (g->device != NULL) {
        (void)succeeded(g, "the device after the step",
                        ID3D10Device_GetDeviceRemovedReason(g->device));
    }
    gpu_free(g);
    const char *word = "pass";
    if (g->wrong > 0U || (!g->gap && g->run->failures > before)) {
        word = g->gap ? "wrong" : "fail";
    } else if (g->refused) {
        word = "left out";
    }
    pp_test_line(g->run, "d3d10: %s: %s: %s", g->row, g->step, word);
}

// Takes one argument, or gives false for an unknown one.
static bool parse_argument(const char *argument, struct gpu *g, unsigned *chosen) {
    if (strcmp(argument, "--warp") == 0) {
        g->type = D3D10_DRIVER_TYPE_WARP;
    } else if (strcmp(argument, "--wrong-value") == 0) {
        g->wrong_value = true;
    } else if (strcmp(argument, "--survive") == 0) {
        g->survive = true;
    } else {
        for (unsigned index = 0U; index < ROWS; index++) {
            if (strcmp(argument, rows[index]) == 0) {
                *chosen |= 1U << index;
                return true;
            }
        }
        return false;
    }
    return true;
}

int main(int argc, char **argv) {
    static struct gpu g;
    g.type = D3D10_DRIVER_TYPE_HARDWARE;
    unsigned chosen = 0U;
    for (int index = 1; index < argc; index++) {
        if (!parse_argument(argv[index], &g, &chosen)) {
            (void)fprintf(stderr, "d3d10_draws: unknown argument: %s\n", argv[index]);
            return 2;
        }
    }
    if (chosen == 0U) {
        chosen = (1U << GAPS_ROW) - 1U;
        chosen |= g.survive ? 1U << GAPS_ROW : 0U;
    }
    struct pp_test_run run = {"d3d10", 0U, false};
    pp_test_line(&run, "d3d10: an %s build", PP_TEST_ARCHITECTURE);
    g.run = &run;
    for (size_t index = 0U; index < sizeof steps / sizeof steps[0]; index++) {
        if ((chosen & (1U << steps[index].row)) != 0U) {
            run_step(&g, steps[index].row, steps[index].name, steps[index].run);
        }
    }
    return pp_test_finish(&run, 0);
}
