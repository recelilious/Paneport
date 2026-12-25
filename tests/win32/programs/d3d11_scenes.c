// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3d11_scenes.exe: how a 3D engine draws a lit scene on Direct3D 11, with the pixels read back
// and compared with what Direct3D's rules give. It has no window and no swap chain: it draws into
// textures of its own. The arguments name rows; without one every row runs, in this order.
//
//   views   typeless color textures with UNORM and sRGB views, and four render targets of
//           different formats at once, with a blend state of their own each
//   mips    mip map generation of an sRGB texture and of an array, a draw into one level of one
//           slice, a cube map drawn face by face and sampled by direction, and a 3D table
//   shadow  shadow maps as typeless depth textures that are sampled with comparisons, also with
//           reversed depth, a read-only depth view and a depth bias
//   linear  what needs a linear filter: comparisons over four texels, a 3D table between its
//           texels, a cube map across an edge and a sample between two mip levels. A row of its
//           own, because DXMT makes a sampler with a border color beside each linear one, and
//           Metal's API validation ends the program there on a GPU that has none
//   msaa    four samples a pixel: a triangle edge with depth, resolves and reads of each sample
//
//   --warp  uses Microsoft's software device
//
// Each row prints a line before it draws, so that a crash names it, and one with its verdict.

#include <math.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11.h>

#include "d3d11_quads.h"
#include "test_output.h"

// The side of the largest target, and of one of its cells.
#define SIDE 64U
#define CELL 8U
#define CELLS_ACROSS (SIDE / CELL)

// The side of a shadow map and of the target that judges it, and of the multisampled targets.
#define MAP_SIDE 16U
#define MS_SIDE 16U
#define SAMPLES 4U

// The side of the textures with mip levels, their levels and the slices of the arrays.
#define CHAIN_SIDE 8U
#define CHAIN_LEVELS 4U
#define SLICES 3U
#define FACES 6U
#define TABLE_SIDE 16U

// The largest number of bytes of a pixel that is read back.
#define WIDE_PIXEL_BYTES 8U

// How many wrong values of one row are printed. The others only count.
#define PRINTED_FAILURES_MAX 12U

// The tolerances of a comparison: exact, a rounded value, and filtering or blending.
#define EXACT 0U
#define ROUNDED 1U
#define MIXED 2U

// The depth bias that moves a depth of one half by a quarter: in units of 2^-24 for 24-bit and
// for 32-bit float depth at one half, and of 2^-16 for 16-bit depth.
#define BIAS_FINE ((INT)(1U << 22U))
#define BIAS_COARSE ((INT)(1U << 14U))

// What the clear gives, with red and blue that differ, so that a swapped order shows.
static const struct pp_quads_color background = {20U, 40U, 90U, 255U};

// The shaders of this program. The registers of a kind are shared by entry points that do not
// use them together.
static const char own_hlsl[] =
    "struct vertex {\n"
    "    float4 position : SV_POSITION;\n"
    "    float2 texture_at : TEXCOORD0;\n"
    "    float4 color : COLOR0;\n"
    "};\n"
    "cbuffer values : register(b0) {\n"
    "    float4 first;\n"
    "    float4 second;\n"
    "    float4 third;\n"
    "    float4 fourth;\n"
    "};\n"
    "SamplerState sampling : register(s0);\n"
    "SamplerComparisonState less_equal : register(s1);\n"
    "SamplerComparisonState greater_equal : register(s2);\n"
    "Texture2D<float> depth_map : register(t0);\n"
    "Texture2D plain : register(t0);\n"
    "Texture2DArray layers : register(t0);\n"
    "TextureCube cube : register(t0);\n"
    "Texture3D table : register(t0);\n"
    "Texture2DMS<float4> color_samples : register(t0);\n"
    "Texture2DMS<float> depth_samples : register(t0);\n"
    "float4 ps_compare(vertex input) : SV_TARGET {\n"
    "    float2 at = input.texture_at;\n"
    "    return float4(depth_map.SampleCmpLevelZero(less_equal, at, first.x),\n"
    "                  depth_map.SampleCmpLevelZero(less_equal, at, first.y),\n"
    "                  depth_map.SampleCmpLevelZero(greater_equal, at, first.x),\n"
    "                  depth_map.SampleCmpLevelZero(greater_equal, at, first.y));\n"
    "}\n"
    "float4 ps_compare_at(vertex input) : SV_TARGET {\n"
    "    float low = depth_map.SampleCmpLevelZero(less_equal, first.xy, first.z);\n"
    "    float high = depth_map.SampleCmpLevelZero(greater_equal, first.xy, first.z);\n"
    "    return float4(low, high, 0.0, 1.0);\n"
    "}\n"
    "float4 ps_depth(vertex input) : SV_TARGET {\n"
    "    float depth = depth_map.Sample(sampling, input.texture_at);\n"
    "    return float4(depth, depth, depth, 1.0);\n"
    "}\n"
    "float4 ps_plain(vertex input) : SV_TARGET {\n"
    "    return plain.SampleLevel(sampling, first.xy, first.w);\n"
    "}\n"
    "float4 ps_layers(vertex input) : SV_TARGET {\n"
    "    return layers.SampleLevel(sampling, first.xyz, first.w);\n"
    "}\n"
    "float4 ps_cube(vertex input) : SV_TARGET {\n"
    "    return cube.SampleLevel(sampling, first.xyz, first.w);\n"
    "}\n"
    "float4 ps_table(vertex input) : SV_TARGET {\n"
    "    return table.SampleLevel(sampling, first.xyz, 0.0);\n"
    "}\n"
    "struct targets {\n"
    "    float4 a : SV_TARGET0;\n"
    "    float4 b : SV_TARGET1;\n"
    "    float4 c : SV_TARGET2;\n"
    "    float4 d : SV_TARGET3;\n"
    "};\n"
    "targets ps_targets(vertex input) {\n"
    "    targets result;\n"
    "    result.a = first;\n"
    "    result.b = second;\n"
    "    result.c = third;\n"
    "    result.d = fourth;\n"
    "    return result;\n"
    "}\n"
    "float4 ps_color_samples(vertex input) : SV_TARGET {\n"
    "    int2 at = int2(input.position.xy);\n"
    "    return color_samples.Load(int2(at.x % 16, at.y), at.x / 16);\n"
    "}\n"
    "float4 ps_depth_samples(vertex input) : SV_TARGET {\n"
    "    int2 at = int2(input.position.xy);\n"
    "    float depth = depth_samples.Load(int2(at.x % 16, at.y), at.x / 16);\n"
    "    return float4(depth, depth, depth, 1.0);\n"
    "}\n";

enum shader {
    SHADER_COLOR,
    SHADER_COMPARE,
    SHADER_COMPARE_AT,
    SHADER_DEPTH,
    SHADER_PLAIN,
    SHADER_LAYERS,
    SHADER_CUBE,
    SHADER_TABLE,
    SHADER_TARGETS,
    SHADER_COLOR_SAMPLES,
    SHADER_DEPTH_SAMPLES,
    SHADERS,
};

static const char *const shader_entries[SHADERS] = {
    "ps_color", "ps_compare", "ps_compare_at", "ps_depth",         "ps_plain",         "ps_layers",
    "ps_cube",  "ps_table",   "ps_targets",    "ps_color_samples", "ps_depth_samples",
};

// What all rows use.
struct scenes {
    struct pp_test_run *run;
    struct pp_quads_gpu gpu;
    ID3D11VertexShader *vertex_shader;
    ID3D11InputLayout *layout;
    ID3D11PixelShader *shaders[SHADERS];
    ID3D11SamplerState *point;
    ID3D11Buffer *vertices;
    ID3D11Buffer *values;
    // The target that sampled values are drawn into, and the bytes of the last readback.
    struct pp_quads_texture screen;
    // A target of the size of a shadow map, for a draw that has a depth view of it bound.
    struct pp_quads_texture map_screen;
    uint8_t pixels[(size_t)SIDE * SIDE * WIDE_PIXEL_BYTES];
    unsigned pixel_bytes;
    unsigned pixels_across;
    // The size of the bound target, which places a quad.
    unsigned width;
    unsigned height;
    const char *row;
    unsigned printed;
};

// ---- Comparing ------------------------------------------------------------------------------

static bool succeeded(struct scenes *scenes, const char *call, HRESULT result) {
    return pp_quads_succeeded(scenes->run, &scenes->gpu, call, result);
}

// Counts a failure, and prints it while the row has printed only a few.
static void fail(struct scenes *scenes, const char *what) {
    if (scenes->printed >= PRINTED_FAILURES_MAX) {
        scenes->run->failures++;
        return;
    }
    scenes->printed++;
    (void)pp_test_check(scenes->run, false, what);
}

// Reads back one subresource of a 2D texture into scenes->pixels, row after row with no gap.
static bool read_back(struct scenes *scenes, ID3D11Texture2D *texture, unsigned subresource,
                      unsigned pixel_bytes) {
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(texture, &description);
    const unsigned level = subresource % description.MipLevels;
    description.Width >>= level;
    description.Height >>= level;
    description.MipLevels = 1U;
    description.ArraySize = 1U;
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.MiscFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    memset(scenes->pixels, 0, sizeof scenes->pixels);
    scenes->pixel_bytes = pixel_bytes;
    scenes->pixels_across = description.Width;
    ID3D11Texture2D *staging = NULL;
    if (!succeeded(
            scenes, "ID3D11Device::CreateTexture2D (staging)",
            ID3D11Device_CreateTexture2D(scenes->gpu.device, &description, NULL, &staging))) {
        return false;
    }
    ID3D11DeviceContext *context = scenes->gpu.context;
    ID3D11DeviceContext_CopySubresourceRegion(context, (ID3D11Resource *)staging, 0U, 0U, 0U, 0U,
                                              (ID3D11Resource *)texture, subresource, NULL);
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    const bool read = succeeded(scenes, "ID3D11DeviceContext::Map (staging)",
                                ID3D11DeviceContext_Map(context, (ID3D11Resource *)staging, 0U,
                                                        D3D11_MAP_READ, 0U, &mapped));
    if (read) {
        const size_t row_bytes = (size_t)description.Width * pixel_bytes;
        for (size_t row = 0U; row < description.Height; row++) {
            memcpy(scenes->pixels + (row * row_bytes),
                   (const uint8_t *)mapped.pData + (row * mapped.RowPitch), row_bytes);
        }
        ID3D11DeviceContext_Unmap(context, (ID3D11Resource *)staging, 0U);
    }
    PP_QUADS_RELEASE(staging);
    return read;
}

static const uint8_t *pixel_at(const struct scenes *scenes, unsigned x, unsigned y) {
    return scenes->pixels +
           ((((size_t)y * scenes->pixels_across) + x) * (size_t)scenes->pixel_bytes);
}

// The four bytes of a pixel of the last readback, in the order in which memory holds them.
static struct pp_quads_color bytes_at(const struct scenes *scenes, unsigned x, unsigned y) {
    const uint8_t *bytes = pixel_at(scenes, x, y);
    return (struct pp_quads_color){bytes[0], bytes[1], bytes[2], bytes[3]};
}

static bool near_value(unsigned is, unsigned wanted, unsigned tolerance) {
    return (is <= wanted + tolerance && wanted <= is + tolerance) != 0;
}

// Checks the bytes of one pixel of the last readback, and names the part, the pixel, what it is
// and what it should be.
static void expect(struct scenes *scenes, unsigned x, unsigned y, struct pp_quads_color wanted,
                   unsigned tolerance, const char *part) {
    const struct pp_quads_color is = bytes_at(scenes, x, y);
    if (near_value(is.red, wanted.red, tolerance) &&
        near_value(is.green, wanted.green, tolerance) &&
        near_value(is.blue, wanted.blue, tolerance) &&
        near_value(is.alpha, wanted.alpha, tolerance)) {
        return;
    }
    char what[256];
    (void)snprintf(what, sizeof what,
                   "%s: %s: pixel (%u, %u) is %u %u %u %u, not %u %u %u %u within %u", scenes->row,
                   part, x, y, (unsigned)is.red, (unsigned)is.green, (unsigned)is.blue,
                   (unsigned)is.alpha, (unsigned)wanted.red, (unsigned)wanted.green,
                   (unsigned)wanted.blue, (unsigned)wanted.alpha, tolerance);
    fail(scenes, what);
}

// Checks a packed pixel of 32 or 64 bits, which must be exact.
static void expect_packed(struct scenes *scenes, unsigned x, unsigned y, uint64_t wanted,
                          const char *part) {
    uint64_t is = 0U;
    memcpy(&is, pixel_at(scenes, x, y), scenes->pixel_bytes);
    if (is == wanted) {
        return;
    }
    char what[256];
    (void)snprintf(what, sizeof what, "%s: %s: pixel (%u, %u) is 0x%016llX, not 0x%016llX",
                   scenes->row, part, x, y, (unsigned long long)is, (unsigned long long)wanted);
    fail(scenes, what);
}

// ---- Resources ------------------------------------------------------------------------------

static D3D11_TEXTURE2D_DESC describe(unsigned side, unsigned levels, unsigned slices,
                                     DXGI_FORMAT format, UINT bind) {
    return (D3D11_TEXTURE2D_DESC){
        .Width = side,
        .Height = side,
        .MipLevels = levels,
        .ArraySize = slices,
        .Format = format,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = bind,
    };
}

static ID3D11Texture2D *create_texture(struct scenes *scenes,
                                       const D3D11_TEXTURE2D_DESC *description,
                                       const D3D11_SUBRESOURCE_DATA *data) {
    ID3D11Texture2D *texture = NULL;
    (void)succeeded(scenes, "ID3D11Device::CreateTexture2D",
                    ID3D11Device_CreateTexture2D(scenes->gpu.device, description, data, &texture));
    return texture;
}

// A shader resource view of the description, or of the whole resource without one.
static ID3D11ShaderResourceView *create_view(struct scenes *scenes, void *resource,
                                             const D3D11_SHADER_RESOURCE_VIEW_DESC *description) {
    ID3D11ShaderResourceView *view = NULL;
    if (resource != NULL) {
        (void)succeeded(scenes, "ID3D11Device::CreateShaderResourceView",
                        ID3D11Device_CreateShaderResourceView(
                            scenes->gpu.device, (ID3D11Resource *)resource, description, &view));
    }
    return view;
}

static ID3D11RenderTargetView *create_target(struct scenes *scenes, ID3D11Texture2D *texture,
                                             const D3D11_RENDER_TARGET_VIEW_DESC *description) {
    ID3D11RenderTargetView *target = NULL;
    if (texture != NULL) {
        (void)succeeded(scenes, "ID3D11Device::CreateRenderTargetView",
                        ID3D11Device_CreateRenderTargetView(
                            scenes->gpu.device, (ID3D11Resource *)texture, description, &target));
    }
    return target;
}

// A view of one level of one slice of an array, to draw into.
static ID3D11RenderTargetView *create_slice_target(struct scenes *scenes, ID3D11Texture2D *texture,
                                                   unsigned level, unsigned slice) {
    const D3D11_RENDER_TARGET_VIEW_DESC description = {
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .ViewDimension = D3D11_RTV_DIMENSION_TEXTURE2DARRAY,
        .Texture2DArray = {.MipSlice = level, .FirstArraySlice = slice, .ArraySize = 1U},
    };
    return create_target(scenes, texture, &description);
}

static ID3D11SamplerState *create_sampler(struct scenes *scenes, D3D11_FILTER filter,
                                          D3D11_COMPARISON_FUNC comparison) {
    const D3D11_SAMPLER_DESC description = {
        .Filter = filter,
        .AddressU = D3D11_TEXTURE_ADDRESS_CLAMP,
        .AddressV = D3D11_TEXTURE_ADDRESS_CLAMP,
        .AddressW = D3D11_TEXTURE_ADDRESS_CLAMP,
        .MaxAnisotropy = 1U,
        .ComparisonFunc = comparison,
        .MaxLOD = D3D11_FLOAT32_MAX,
    };
    ID3D11SamplerState *sampler = NULL;
    (void)succeeded(scenes, "ID3D11Device::CreateSamplerState",
                    ID3D11Device_CreateSamplerState(scenes->gpu.device, &description, &sampler));
    return sampler;
}

// ---- Drawing --------------------------------------------------------------------------------

static struct pp_quads_rect rect(unsigned left, unsigned top, unsigned right, unsigned bottom) {
    return (struct pp_quads_rect){(float)left, (float)top, (float)right, (float)bottom};
}

static const struct pp_quads_rect whole = {0.0F, 0.0F, 1.0F, 1.0F};

static void bind_view(struct scenes *scenes, ID3D11ShaderResourceView *view) {
    ID3D11DeviceContext_PSSetShaderResources(scenes->gpu.context, 0U, 1U, &view);
}

static void use_shader(struct scenes *scenes, enum shader shader) {
    ID3D11DeviceContext_PSSetShader(scenes->gpu.context, scenes->shaders[shader], NULL, 0U);
}

// Makes views the targets and the viewport all of them. No texture stays bound to the shader, so
// that none is read and written at once.
static void bind_targets(struct scenes *scenes, unsigned count,
                         ID3D11RenderTargetView *const *targets, ID3D11DepthStencilView *depth,
                         unsigned side) {
    bind_view(scenes, NULL);
    ID3D11DeviceContext_OMSetRenderTargets(scenes->gpu.context, count, targets, depth);
    const D3D11_VIEWPORT viewport = {
        .Width = (float)side,
        .Height = (float)side,
        .MaxDepth = 1.0F,
    };
    ID3D11DeviceContext_RSSetViewports(scenes->gpu.context, 1U, &viewport);
    scenes->width = side;
    scenes->height = side;
}

static void clear(struct scenes *scenes, ID3D11RenderTargetView *target, float red, float green,
                  float blue, float alpha) {
    const float values[4] = {red, green, blue, alpha};
    if (target != NULL) {
        ID3D11DeviceContext_ClearRenderTargetView(scenes->gpu.context, target, values);
    }
}

static void clear_to_background(struct scenes *scenes, ID3D11RenderTargetView *target) {
    clear(scenes, target, (float)background.red / 255.0F, (float)background.green / 255.0F,
          (float)background.blue / 255.0F, (float)background.alpha / 255.0F);
}

static void set_values(struct scenes *scenes, const float values[16]) {
    ID3D11DeviceContext_UpdateSubresource(scenes->gpu.context, (ID3D11Resource *)scenes->values, 0U,
                                          NULL, values, 0U, 0U);
}

static void set_first(struct scenes *scenes, float x, float y, float z, float w) {
    const float values[16] = {x, y, z, w};
    set_values(scenes, values);
}

static void draw_vertices(struct scenes *scenes, const struct pp_quads_vertex *vertices,
                          unsigned count) {
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    ID3D11DeviceContext *context = scenes->gpu.context;
    if (!succeeded(scenes, "ID3D11DeviceContext::Map",
                   ID3D11DeviceContext_Map(context, (ID3D11Resource *)scenes->vertices, 0U,
                                           D3D11_MAP_WRITE_DISCARD, 0U, &mapped))) {
        return;
    }
    memcpy(mapped.pData, vertices, count * sizeof vertices[0]);
    ID3D11DeviceContext_Unmap(context, (ID3D11Resource *)scenes->vertices, 0U);
    ID3D11DeviceContext_Draw(context, count, 0U);
}

// Draws one quad with what is bound, at the depth z.
static void draw_quad(struct scenes *scenes, struct pp_quads_rect place, float z,
                      struct pp_quads_color color) {
    struct pp_quads_vertex vertices[PP_QUADS_LIST_VERTICES];
    pp_quads_triangles(vertices, scenes->width, scenes->height, place, whole, z, color);
    draw_vertices(scenes, vertices, PP_QUADS_LIST_VERTICES);
}

// A quad over the whole target with what is bound.
static void draw_all(struct scenes *scenes) {
    draw_quad(scenes, rect(0U, 0U, scenes->width, scenes->height), 0.0F, background);
}

static struct pp_quads_rect cell(unsigned index) {
    const unsigned left = (index % CELLS_ACROSS) * CELL;
    const unsigned top = (index / CELLS_ACROSS) * CELL;
    return rect(left, top, left + CELL, top + CELL);
}

// Draws into a cell of the screen what the bound shader gives for four values.
static void draw_cell(struct scenes *scenes, unsigned index, float x, float y, float z, float w) {
    set_first(scenes, x, y, z, w);
    draw_quad(scenes, cell(index), 0.0F, background);
}

// Makes the screen the target, cleared, with a texture and the shader that samples it.
static void start_cells(struct scenes *scenes, ID3D11ShaderResourceView *view, enum shader shader) {
    bind_targets(scenes, 1U, &scenes->screen.target, NULL, SIDE);
    clear_to_background(scenes, scenes->screen.target);
    use_shader(scenes, shader);
    bind_view(scenes, view);
}

static bool read_screen(struct scenes *scenes) {
    return read_back(scenes, scenes->screen.texture, 0U, PP_QUADS_PIXEL_BYTES);
}

// Checks the middle of a cell of the screen, after read_screen.
static void expect_cell(struct scenes *scenes, unsigned index, struct pp_quads_color wanted,
                        unsigned tolerance, const char *part) {
    expect(scenes, ((index % CELLS_ACROSS) * CELL) + (CELL / 2U),
           ((index / CELLS_ACROSS) * CELL) + (CELL / 2U), wanted, tolerance, part);
}

// ---- views ----------------------------------------------------------------------------------

// The sRGB value of a linear one, and the other way, by the formulas of the standard.
static uint8_t to_srgb(float linear) {
    const float stored =
        linear <= 0.0031308F ? linear * 12.92F : (1.055F * powf(linear, 1.0F / 2.4F)) - 0.055F;
    return (uint8_t)lroundf(stored * 255.0F);
}

static float from_srgb(uint8_t value) {
    const float stored = (float)value / 255.0F;
    return stored <= 0.04045F ? stored / 12.92F : powf((stored + 0.055F) / 1.055F, 2.4F);
}

// The bytes that a texel of this color has in memory.
static struct pp_quads_color in_memory(struct pp_quads_color color, bool blue_first) {
    if (blue_first) {
        return (struct pp_quads_color){color.blue, color.green, color.red, color.alpha};
    }
    return color;
}

struct color_family {
    const char *name;
    DXGI_FORMAT typeless;
    DXGI_FORMAT unorm;
    DXGI_FORMAT srgb;
    bool blue_first;
};

struct color_views {
    ID3D11Texture2D *texture;
    ID3D11RenderTargetView *target;
    ID3D11RenderTargetView *target_srgb;
    ID3D11ShaderResourceView *view;
    ID3D11ShaderResourceView *view_srgb;
};

static bool create_color_views(struct scenes *scenes, const struct color_family *family,
                               struct color_views *views) {
    const D3D11_TEXTURE2D_DESC description =
        describe(CHAIN_SIDE, 1U, 1U, family->typeless,
                 (UINT)D3D11_BIND_RENDER_TARGET | (UINT)D3D11_BIND_SHADER_RESOURCE);
    views->texture = create_texture(scenes, &description, NULL);
    D3D11_RENDER_TARGET_VIEW_DESC target = {
        .Format = family->unorm,
        .ViewDimension = D3D11_RTV_DIMENSION_TEXTURE2D,
    };
    views->target = create_target(scenes, views->texture, &target);
    target.Format = family->srgb;
    views->target_srgb = create_target(scenes, views->texture, &target);
    D3D11_SHADER_RESOURCE_VIEW_DESC view = {
        .Format = family->unorm,
        .ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2D,
        .Texture2D = {.MipLevels = 1U},
    };
    views->view = create_view(scenes, views->texture, &view);
    view.Format = family->srgb;
    views->view_srgb = create_view(scenes, views->texture, &view);
    return (views->target != NULL && views->target_srgb != NULL && views->view != NULL &&
            views->view_srgb != NULL) != 0;
}

static void release_color_views(struct color_views *views) {
    PP_QUADS_RELEASE(views->view_srgb);
    PP_QUADS_RELEASE(views->view);
    PP_QUADS_RELEASE(views->target_srgb);
    PP_QUADS_RELEASE(views->target);
    PP_QUADS_RELEASE(views->texture);
}

// Reads the texture itself and checks the bytes of one texel.
static void expect_texel(struct scenes *scenes, const struct color_views *views,
                         struct pp_quads_color wanted, unsigned tolerance,
                         const struct color_family *family, const char *what) {
    char part[96];
    (void)snprintf(part, sizeof part, "%s, %s", family->name, what);
    if (read_back(scenes, views->texture, 0U, PP_QUADS_PIXEL_BYTES)) {
        expect(scenes, 3U, 3U, in_memory(wanted, family->blue_first), tolerance, part);
    }
}

// Draws and clears through both target views and reads the bytes that they leave.
static void draw_through_views(struct scenes *scenes, const struct color_family *family,
                               const struct color_views *views) {
    const struct pp_quads_color drawn = {200U, 100U, 50U, 128U};
    const struct pp_quads_color encoded = {
        to_srgb(200.0F / 255.0F),
        to_srgb(100.0F / 255.0F),
        to_srgb(50.0F / 255.0F),
        128U,
    };
    use_shader(scenes, SHADER_COLOR);
    bind_targets(scenes, 1U, &views->target, NULL, CHAIN_SIDE);
    draw_quad(scenes, rect(0U, 0U, CHAIN_SIDE, CHAIN_SIDE), 0.0F, drawn);
    expect_texel(scenes, views, drawn, EXACT, family, "a draw through the UNORM view");
    bind_targets(scenes, 1U, &views->target_srgb, NULL, CHAIN_SIDE);
    draw_quad(scenes, rect(0U, 0U, CHAIN_SIDE, CHAIN_SIDE), 0.0F, drawn);
    expect_texel(scenes, views, encoded, ROUNDED, family, "a draw through the sRGB view");
    clear(scenes, views->target_srgb, 0.5F, 0.25F, 0.0F, 0.5F);
    expect_texel(scenes, views, (struct pp_quads_color){to_srgb(0.5F), to_srgb(0.25F), 0U, 128U},
                 ROUNDED, family, "a clear through the sRGB view");
}

// Adds a fifth of full light to a gray of 128 through each view: the sRGB view adds in linear
// light and the UNORM view adds the stored values.
static void blend_through_views(struct scenes *scenes, const struct color_family *family,
                                const struct color_views *views) {
    D3D11_BLEND_DESC description = {0};
    description.RenderTarget[0] = (D3D11_RENDER_TARGET_BLEND_DESC){
        .BlendEnable = TRUE,
        .SrcBlend = D3D11_BLEND_ONE,
        .DestBlend = D3D11_BLEND_ONE,
        .BlendOp = D3D11_BLEND_OP_ADD,
        .SrcBlendAlpha = D3D11_BLEND_ONE,
        .DestBlendAlpha = D3D11_BLEND_ZERO,
        .BlendOpAlpha = D3D11_BLEND_OP_ADD,
        .RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_ALL,
    };
    ID3D11BlendState *add = NULL;
    if (!succeeded(scenes, "ID3D11Device::CreateBlendState",
                   ID3D11Device_CreateBlendState(scenes->gpu.device, &description, &add))) {
        return;
    }
    const float gray = 128.0F / 255.0F;
    const struct pp_quads_color source = {51U, 51U, 51U, 255U};
    const uint8_t linear = to_srgb(from_srgb(128U) + 0.2F);
    ID3D11RenderTargetView *const targets[2] = {views->target_srgb, views->target};
    const struct pp_quads_color wanted[2] = {
        {linear, linear, linear, 255U},
        {179U, 179U, 179U, 255U},
    };
    static const char *const names[2] = {
        "a blend through the sRGB view",
        "a blend through the UNORM view",
    };
    use_shader(scenes, SHADER_COLOR);
    for (unsigned index = 0U; index < 2U; index++) {
        clear(scenes, views->target, gray, gray, gray, 1.0F);
        bind_targets(scenes, 1U, &targets[index], NULL, CHAIN_SIDE);
        ID3D11DeviceContext_OMSetBlendState(scenes->gpu.context, add, NULL, 0xFFFFFFFFU);
        draw_quad(scenes, rect(0U, 0U, CHAIN_SIDE, CHAIN_SIDE), 0.0F, source);
        ID3D11DeviceContext_OMSetBlendState(scenes->gpu.context, NULL, NULL, 0xFFFFFFFFU);
        expect_texel(scenes, views, wanted[index], ROUNDED, family, names[index]);
    }
    PP_QUADS_RELEASE(add);
}

// The same stored bytes, sampled through each shader resource view.
static void sample_through_views(struct scenes *scenes, const struct color_family *family,
                                 const struct color_views *views) {
    const struct pp_quads_color stored = {188U, 137U, 64U, 128U};
    struct pp_quads_color texels[(size_t)CHAIN_SIDE * CHAIN_SIDE];
    for (unsigned index = 0U; index < CHAIN_SIDE * CHAIN_SIDE; index++) {
        texels[index] = in_memory(stored, family->blue_first);
    }
    bind_view(scenes, NULL);
    ID3D11DeviceContext_UpdateSubresource(scenes->gpu.context, (ID3D11Resource *)views->texture, 0U,
                                          NULL, texels, CHAIN_SIDE * PP_QUADS_PIXEL_BYTES, 0U);
    start_cells(scenes, views->view, SHADER_PLAIN);
    draw_cell(scenes, 0U, 0.5F, 0.5F, 0.0F, 0.0F);
    bind_view(scenes, views->view_srgb);
    draw_cell(scenes, 1U, 0.5F, 0.5F, 0.0F, 0.0F);
    if (read_screen(scenes)) {
        const struct pp_quads_color linear = {
            (uint8_t)lroundf(from_srgb(stored.red) * 255.0F),
            (uint8_t)lroundf(from_srgb(stored.green) * 255.0F),
            (uint8_t)lroundf(from_srgb(stored.blue) * 255.0F),
            stored.alpha,
        };
        char part[96];
        (void)snprintf(part, sizeof part, "%s, sampled through the UNORM view", family->name);
        expect_cell(scenes, 0U, stored, EXACT, part);
        (void)snprintf(part, sizeof part, "%s, sampled through the sRGB view", family->name);
        expect_cell(scenes, 1U, linear, ROUNDED, part);
    }
}

static void color_family_views(struct scenes *scenes, const struct color_family *family) {
    struct color_views views = {NULL, NULL, NULL, NULL, NULL};
    if (create_color_views(scenes, family, &views)) {
        draw_through_views(scenes, family, &views);
        blend_through_views(scenes, family, &views);
        sample_through_views(scenes, family, &views);
    }
    release_color_views(&views);
}

#define GBUFFERS 4U

struct gbuffers {
    ID3D11Texture2D *textures[GBUFFERS];
    ID3D11RenderTargetView *targets[GBUFFERS];
};

static bool create_gbuffers(struct scenes *scenes, struct gbuffers *buffers) {
    static const DXGI_FORMAT formats[GBUFFERS] = {
        DXGI_FORMAT_R8G8B8A8_UNORM,
        DXGI_FORMAT_R10G10B10A2_UNORM,
        DXGI_FORMAT_R16G16B16A16_FLOAT,
        DXGI_FORMAT_R11G11B10_FLOAT,
    };
    bool created = true;
    for (unsigned index = 0U; index < GBUFFERS; index++) {
        const D3D11_TEXTURE2D_DESC description =
            describe(CHAIN_SIDE, 1U, 1U, formats[index], D3D11_BIND_RENDER_TARGET);
        buffers->textures[index] = create_texture(scenes, &description, NULL);
        buffers->targets[index] = create_target(scenes, buffers->textures[index], NULL);
        created = (created && buffers->targets[index] != NULL) != 0;
    }
    return created;
}

// What the four targets hold after a draw, in their own encodings.
struct gbuffer_texels {
    struct pp_quads_color first;
    uint64_t second;
    uint64_t third;
    uint64_t fourth;
};

static uint64_t pack_1010102(uint64_t red, uint64_t green, uint64_t blue, uint64_t alpha) {
    return red | (green << 10U) | (blue << 20U) | (alpha << 30U);
}

static uint64_t pack_halves(uint64_t red, uint64_t green, uint64_t blue, uint64_t alpha) {
    return red | (green << 16U) | (blue << 32U) | (alpha << 48U);
}

static uint64_t pack_111110(uint64_t red, uint64_t green, uint64_t blue) {
    return red | (green << 11U) | (blue << 22U);
}

static void expect_gbuffers(struct scenes *scenes, const struct gbuffers *buffers,
                            const struct gbuffer_texels *wanted, const char *what) {
    char part[96];
    if (read_back(scenes, buffers->textures[0], 0U, 4U)) {
        (void)snprintf(part, sizeof part, "R8G8B8A8, %s", what);
        expect(scenes, 3U, 3U, wanted->first, ROUNDED, part);
    }
    if (read_back(scenes, buffers->textures[1], 0U, 4U)) {
        (void)snprintf(part, sizeof part, "R10G10B10A2, %s", what);
        expect_packed(scenes, 3U, 3U, wanted->second, part);
    }
    if (read_back(scenes, buffers->textures[2], 0U, 8U)) {
        (void)snprintf(part, sizeof part, "R16G16B16A16_FLOAT, %s", what);
        expect_packed(scenes, 3U, 3U, wanted->third, part);
    }
    if (read_back(scenes, buffers->textures[3], 0U, 4U)) {
        (void)snprintf(part, sizeof part, "R11G11B10_FLOAT, %s", what);
        expect_packed(scenes, 3U, 3U, wanted->fourth, part);
    }
}

// Adds to the first and the fourth target, writes red and blue alone into the second and
// multiplies the colors of the third.
static ID3D11BlendState *create_independent_blend(struct scenes *scenes) {
    const D3D11_RENDER_TARGET_BLEND_DESC add = {
        TRUE,
        D3D11_BLEND_ONE,
        D3D11_BLEND_ONE,
        D3D11_BLEND_OP_ADD,
        D3D11_BLEND_ONE,
        D3D11_BLEND_ONE,
        D3D11_BLEND_OP_ADD,
        D3D11_COLOR_WRITE_ENABLE_ALL,
    };
    D3D11_BLEND_DESC description = {0};
    description.IndependentBlendEnable = TRUE;
    for (unsigned index = 0U; index < GBUFFERS; index++) {
        description.RenderTarget[index] = add;
    }
    description.RenderTarget[1].BlendEnable = FALSE;
    description.RenderTarget[1].RenderTargetWriteMask =
        (UINT8)((UINT)D3D11_COLOR_WRITE_ENABLE_RED | (UINT)D3D11_COLOR_WRITE_ENABLE_BLUE);
    description.RenderTarget[2].SrcBlend = D3D11_BLEND_DEST_COLOR;
    description.RenderTarget[2].DestBlend = D3D11_BLEND_ZERO;
    ID3D11BlendState *state = NULL;
    (void)succeeded(scenes, "ID3D11Device::CreateBlendState",
                    ID3D11Device_CreateBlendState(scenes->gpu.device, &description, &state));
    return state;
}

static void four_targets(struct scenes *scenes) {
    // One row for each target: what the shader writes into it.
    static const float outputs[16] = {
        0.2F,
        0.4F,
        0.6F,
        0.8F,
        300.0F / 1023.0F,
        600.0F / 1023.0F,
        900.0F / 1023.0F,
        2.0F / 3.0F,
        1.5F,
        -2.0F,
        0.25F,
        8.0F,
        1.5F,
        0.25F,
        4.0F,
        1.0F,
    };
    const struct gbuffer_texels written = {
        {51U, 102U, 153U, 204U},
        pack_1010102(300U, 600U, 900U, 2U),
        pack_halves(0x3E00U, 0xC000U, 0x3400U, 0x4800U),
        pack_111110(0x3E0U, 0x340U, 0x220U),
    };
    const struct gbuffer_texels blended = {
        {71U, 142U, 213U, 255U},
        pack_1010102(300U, 200U, 900U, 1U),
        pack_halves(0x4200U, 0xBC00U, 0x3C00U, 0x4880U),
        pack_111110(0x400U, 0x3A0U, 0x224U),
    };
    struct gbuffers buffers = {{NULL}, {NULL}};
    ID3D11BlendState *blend = create_independent_blend(scenes);
    if (create_gbuffers(scenes, &buffers) && blend != NULL) {
        bind_targets(scenes, GBUFFERS, buffers.targets, NULL, CHAIN_SIDE);
        use_shader(scenes, SHADER_TARGETS);
        set_values(scenes, outputs);
        draw_all(scenes);
        expect_gbuffers(scenes, &buffers, &written, "one of four targets");
        clear(scenes, buffers.targets[0], 20.0F / 255.0F, 40.0F / 255.0F, 60.0F / 255.0F,
              80.0F / 255.0F);
        clear(scenes, buffers.targets[1], 100.0F / 1023.0F, 200.0F / 1023.0F, 400.0F / 1023.0F,
              1.0F / 3.0F);
        clear(scenes, buffers.targets[2], 2.0F, 0.5F, 4.0F, 1.0F);
        clear(scenes, buffers.targets[3], 0.5F, 0.5F, 0.5F, 1.0F);
        ID3D11DeviceContext_OMSetBlendState(scenes->gpu.context, blend, NULL, 0xFFFFFFFFU);
        draw_all(scenes);
        ID3D11DeviceContext_OMSetBlendState(scenes->gpu.context, NULL, NULL, 0xFFFFFFFFU);
        expect_gbuffers(scenes, &buffers, &blended, "with its own blend state");
        bind_targets(scenes, 0U, NULL, NULL, CHAIN_SIDE);
    }
    PP_QUADS_RELEASE(blend);
    for (unsigned index = 0U; index < GBUFFERS; index++) {
        PP_QUADS_RELEASE(buffers.targets[index]);
        PP_QUADS_RELEASE(buffers.textures[index]);
    }
}

static void row_views(struct scenes *scenes) {
    static const struct color_family families[2] = {
        {
            "R8G8B8A8",
            DXGI_FORMAT_R8G8B8A8_TYPELESS,
            DXGI_FORMAT_R8G8B8A8_UNORM,
            DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
            false,
        },
        {
            "B8G8R8A8",
            DXGI_FORMAT_B8G8R8A8_TYPELESS,
            DXGI_FORMAT_B8G8R8A8_UNORM,
            DXGI_FORMAT_B8G8R8A8_UNORM_SRGB,
            true,
        },
    };
    color_family_views(scenes, &families[0]);
    color_family_views(scenes, &families[1]);
    four_targets(scenes);
}

// ---- mips -----------------------------------------------------------------------------------

// A color that names a number, for slices, levels and faces.
static struct pp_quads_color numbered(unsigned major, unsigned minor) {
    return (struct pp_quads_color){
        (uint8_t)(30U + (36U * major)),
        (uint8_t)(20U + (60U * minor)),
        (uint8_t)(210U - (30U * major)),
        255U,
    };
}

// A checkerboard of black and white in sRGB: half of the light of every texel of a smaller level
// is linear one half, which is stored as 188, and the alpha, which is linear, is 128.
static void srgb_mips(struct scenes *scenes) {
    D3D11_TEXTURE2D_DESC description =
        describe(CHAIN_SIDE, CHAIN_LEVELS, 1U, DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
                 (UINT)D3D11_BIND_RENDER_TARGET | (UINT)D3D11_BIND_SHADER_RESOURCE);
    description.MiscFlags = D3D11_RESOURCE_MISC_GENERATE_MIPS;
    ID3D11Texture2D *texture = create_texture(scenes, &description, NULL);
    ID3D11ShaderResourceView *view = create_view(scenes, texture, NULL);
    if (view != NULL) {
        uint8_t texels[CHAIN_SIDE][CHAIN_SIDE][PP_QUADS_PIXEL_BYTES];
        for (unsigned y = 0U; y < CHAIN_SIDE; y++) {
            for (unsigned x = 0U; x < CHAIN_SIDE; x++) {
                memset(texels[y][x], (x + y) % 2U == 0U ? 255 : 0, PP_QUADS_PIXEL_BYTES);
            }
        }
        ID3D11DeviceContext_UpdateSubresource(scenes->gpu.context, (ID3D11Resource *)texture, 0U,
                                              NULL, texels, sizeof texels[0], 0U);
        ID3D11DeviceContext_GenerateMips(scenes->gpu.context, view);
        const struct pp_quads_color half = {188U, 188U, 188U, 128U};
        if (read_back(scenes, texture, 1U, 4U)) {
            expect(scenes, 0U, 0U, half, MIXED, "sRGB mips, level 1");
            expect(scenes, 3U, 2U, half, MIXED, "sRGB mips, level 1");
        }
        if (read_back(scenes, texture, CHAIN_LEVELS - 1U, 4U)) {
            expect(scenes, 0U, 0U, half, MIXED, "sRGB mips, the last level");
        }
        start_cells(scenes, view, SHADER_PLAIN);
        draw_cell(scenes, 0U, 0.5F, 0.5F, 0.0F, 1.0F);
        if (read_screen(scenes)) {
            expect_cell(scenes, 0U, (struct pp_quads_color){128U, 128U, 128U, 128U}, MIXED,
                        "sRGB mips, level 1 as it is sampled");
        }
    }
    PP_QUADS_RELEASE(view);
    PP_QUADS_RELEASE(texture);
}

// Each slice has one color in its left half and another in its right half.
static void array_mips(struct scenes *scenes) {
    D3D11_TEXTURE2D_DESC description =
        describe(CHAIN_SIDE, CHAIN_LEVELS, SLICES, DXGI_FORMAT_R8G8B8A8_UNORM,
                 (UINT)D3D11_BIND_RENDER_TARGET | (UINT)D3D11_BIND_SHADER_RESOURCE);
    description.MiscFlags = D3D11_RESOURCE_MISC_GENERATE_MIPS;
    ID3D11Texture2D *texture = create_texture(scenes, &description, NULL);
    ID3D11ShaderResourceView *view = create_view(scenes, texture, NULL);
    if (view != NULL) {
        for (unsigned slice = 0U; slice < SLICES; slice++) {
            struct pp_quads_color texels[CHAIN_SIDE][CHAIN_SIDE];
            for (unsigned y = 0U; y < CHAIN_SIDE; y++) {
                for (unsigned x = 0U; x < CHAIN_SIDE; x++) {
                    texels[y][x] = numbered(slice, x < (CHAIN_SIDE / 2U) ? 0U : 2U);
                }
            }
            ID3D11DeviceContext_UpdateSubresource(scenes->gpu.context, (ID3D11Resource *)texture,
                                                  slice * CHAIN_LEVELS, NULL, texels,
                                                  sizeof texels[0], 0U);
        }
        ID3D11DeviceContext_GenerateMips(scenes->gpu.context, view);
        start_cells(scenes, view, SHADER_LAYERS);
        for (unsigned slice = 0U; slice < SLICES; slice++) {
            draw_cell(scenes, slice * 3U, 0.25F, 0.5F, (float)slice, 1.0F);
            draw_cell(scenes, (slice * 3U) + 1U, 0.75F, 0.5F, (float)slice, 2.0F);
            draw_cell(scenes, (slice * 3U) + 2U, 0.5F, 0.5F, (float)slice, 3.0F);
        }
        if (read_screen(scenes)) {
            for (unsigned slice = 0U; slice < SLICES; slice++) {
                expect_cell(scenes, slice * 3U, numbered(slice, 0U), ROUNDED, "array, level 1");
                expect_cell(scenes, (slice * 3U) + 1U, numbered(slice, 2U), ROUNDED,
                            "array, level 2");
                expect_cell(scenes, (slice * 3U) + 2U, numbered(slice, 1U), MIXED,
                            "array, the last level");
            }
        }
    }
    PP_QUADS_RELEASE(view);
    PP_QUADS_RELEASE(texture);
}

// An array whose every level of every slice has a color of its own.
static ID3D11Texture2D *create_numbered_array(struct scenes *scenes) {
    static struct pp_quads_color texels[SLICES][CHAIN_LEVELS][(size_t)CHAIN_SIDE * CHAIN_SIDE];
    D3D11_SUBRESOURCE_DATA data[(size_t)SLICES * CHAIN_LEVELS];
    for (unsigned slice = 0U; slice < SLICES; slice++) {
        for (unsigned level = 0U; level < CHAIN_LEVELS; level++) {
            for (unsigned index = 0U; index < CHAIN_SIDE * CHAIN_SIDE; index++) {
                texels[slice][level][index] = numbered(slice, level);
            }
            data[(slice * CHAIN_LEVELS) + level] = (D3D11_SUBRESOURCE_DATA){
                texels[slice][level],
                (CHAIN_SIDE >> level) * PP_QUADS_PIXEL_BYTES,
                0U,
            };
        }
    }
    const D3D11_TEXTURE2D_DESC description =
        describe(CHAIN_SIDE, CHAIN_LEVELS, SLICES, DXGI_FORMAT_R8G8B8A8_UNORM,
                 (UINT)D3D11_BIND_RENDER_TARGET | (UINT)D3D11_BIND_SHADER_RESOURCE);
    return create_texture(scenes, &description, data);
}

// Draws a color into level 2 of slice 1. Then draws level 1 of slice 2 from a view of its level
// 0 alone, as a chain of smaller pictures is made for a glow.
static void one_level_of_one_slice(struct scenes *scenes) {
    const struct pp_quads_color drawn = {250U, 240U, 10U, 255U};
    ID3D11Texture2D *texture = create_numbered_array(scenes);
    ID3D11RenderTargetView *one = create_slice_target(scenes, texture, 2U, 1U);
    ID3D11RenderTargetView *next = create_slice_target(scenes, texture, 1U, 2U);
    const D3D11_SHADER_RESOURCE_VIEW_DESC source = {
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2DARRAY,
        .Texture2DArray = {.MipLevels = 1U, .FirstArraySlice = 2U, .ArraySize = 1U},
    };
    ID3D11ShaderResourceView *above = create_view(scenes, texture, &source);
    ID3D11ShaderResourceView *view = create_view(scenes, texture, NULL);
    if (one != NULL && next != NULL && above != NULL && view != NULL) {
        bind_targets(scenes, 1U, &one, NULL, CHAIN_SIDE >> 2U);
        use_shader(scenes, SHADER_COLOR);
        draw_quad(scenes, rect(0U, 0U, scenes->width, scenes->height), 0.0F, drawn);
        bind_targets(scenes, 1U, &next, NULL, CHAIN_SIDE >> 1U);
        use_shader(scenes, SHADER_LAYERS);
        bind_view(scenes, above);
        set_first(scenes, 0.5F, 0.5F, 0.0F, 0.0F);
        draw_all(scenes);
        start_cells(scenes, view, SHADER_LAYERS);
        for (unsigned index = 0U; index < SLICES * CHAIN_LEVELS; index++) {
            const unsigned slice = index / CHAIN_LEVELS;
            const unsigned level = index % CHAIN_LEVELS;
            draw_cell(scenes, index, 0.5F, 0.5F, (float)slice, (float)level);
        }
        if (read_screen(scenes)) {
            for (unsigned index = 0U; index < SLICES * CHAIN_LEVELS; index++) {
                const unsigned slice = index / CHAIN_LEVELS;
                const unsigned level = index % CHAIN_LEVELS;
                struct pp_quads_color wanted = numbered(slice, level);
                if (slice == 1U && level == 2U) {
                    wanted = drawn;
                }
                if (slice == 2U && level == 1U) {
                    wanted = numbered(2U, 0U);
                }
                char part[64];
                (void)snprintf(part, sizeof part, "one level drawn, slice %u level %u", slice,
                               level);
                expect_cell(scenes, index, wanted, EXACT, part);
            }
        }
    }
    PP_QUADS_RELEASE(view);
    PP_QUADS_RELEASE(above);
    PP_QUADS_RELEASE(next);
    PP_QUADS_RELEASE(one);
    PP_QUADS_RELEASE(texture);
}

// The direction that reaches the place (u, v) of a face, by Direct3D's rules for cube maps.
static void direction(unsigned face, float u, float v, float result[3]) {
    const float right = (2.0F * u) - 1.0F;
    const float down = (2.0F * v) - 1.0F;
    const float directions[FACES][3] = {
        {1.0F, -down, -right}, {-1.0F, -down, right}, {right, 1.0F, down},
        {right, -1.0F, -down}, {right, -down, 1.0F},  {-right, -down, -1.0F},
    };
    memcpy(result, directions[face], sizeof directions[face]);
}

// Draws the four quarters of each face in four colors.
static void draw_faces(struct scenes *scenes, ID3D11Texture2D *texture) {
    use_shader(scenes, SHADER_COLOR);
    for (unsigned face = 0U; face < FACES; face++) {
        ID3D11RenderTargetView *target = create_slice_target(scenes, texture, 0U, face);
        if (target != NULL) {
            bind_targets(scenes, 1U, &target, NULL, CHAIN_SIDE);
            for (unsigned quarter = 0U; quarter < 4U; quarter++) {
                const unsigned left = (quarter % 2U) * (CHAIN_SIDE / 2U);
                const unsigned top = (quarter / 2U) * (CHAIN_SIDE / 2U);
                draw_quad(scenes,
                          rect(left, top, left + (CHAIN_SIDE / 2U), top + (CHAIN_SIDE / 2U)), 0.0F,
                          numbered(face, quarter));
            }
            bind_targets(scenes, 0U, NULL, NULL, CHAIN_SIDE);
        }
        PP_QUADS_RELEASE(target);
    }
}

// Every quarter of every face by its direction, then the middle of every face at the last level,
// which is the mean of the four colors.
static void sample_faces(struct scenes *scenes, ID3D11ShaderResourceView *view) {
    start_cells(scenes, view, SHADER_CUBE);
    for (unsigned index = 0U; index < FACES * 4U; index++) {
        float to[3];
        direction(index / 4U, (index % 2U) == 0U ? 0.25F : 0.75F,
                  ((index / 2U) % 2U) == 0U ? 0.25F : 0.75F, to);
        draw_cell(scenes, index, to[0], to[1], to[2], 0.0F);
    }
    for (unsigned face = 0U; face < FACES; face++) {
        float to[3];
        direction(face, 0.5F, 0.5F, to);
        draw_cell(scenes, (FACES * 4U) + face, to[0], to[1], to[2], (float)(CHAIN_LEVELS - 1U));
    }
    if (!read_screen(scenes)) {
        return;
    }
    for (unsigned index = 0U; index < FACES * 4U; index++) {
        char part[64];
        (void)snprintf(part, sizeof part, "cube map, face %u quarter %u", index / 4U, index % 4U);
        expect_cell(scenes, index, numbered(index / 4U, index % 4U), EXACT, part);
    }
    for (unsigned face = 0U; face < FACES; face++) {
        struct pp_quads_color mean = numbered(face, 0U);
        mean.green = (uint8_t)(mean.green + 90U);
        char part[64];
        (void)snprintf(part, sizeof part, "cube map, the last level of face %u", face);
        expect_cell(scenes, (FACES * 4U) + face, mean, MIXED, part);
    }
}

static void cube_map(struct scenes *scenes) {
    D3D11_TEXTURE2D_DESC description =
        describe(CHAIN_SIDE, CHAIN_LEVELS, FACES, DXGI_FORMAT_R8G8B8A8_UNORM,
                 (UINT)D3D11_BIND_RENDER_TARGET | (UINT)D3D11_BIND_SHADER_RESOURCE);
    description.MiscFlags =
        (UINT)D3D11_RESOURCE_MISC_TEXTURECUBE | (UINT)D3D11_RESOURCE_MISC_GENERATE_MIPS;
    ID3D11Texture2D *texture = create_texture(scenes, &description, NULL);
    ID3D11ShaderResourceView *view = create_view(scenes, texture, NULL);
    if (view != NULL) {
        draw_faces(scenes, texture);
        ID3D11DeviceContext_GenerateMips(scenes->gpu.context, view);
        sample_faces(scenes, view);
    }
    PP_QUADS_RELEASE(view);
    PP_QUADS_RELEASE(texture);
}

// The table of color grading: red names the column, green the row from the other end, and blue is
// the square of the depth, which is not a straight line between its texels.
static ID3D11ShaderResourceView *create_table(struct scenes *scenes) {
    static struct pp_quads_color texels[TABLE_SIDE][TABLE_SIDE][TABLE_SIDE];
    for (unsigned z = 0U; z < TABLE_SIDE; z++) {
        for (unsigned y = 0U; y < TABLE_SIDE; y++) {
            for (unsigned x = 0U; x < TABLE_SIDE; x++) {
                texels[z][y][x] = (struct pp_quads_color){
                    (uint8_t)(17U * x),
                    (uint8_t)(17U * (TABLE_SIDE - 1U - y)),
                    (uint8_t)(z * z),
                    255U,
                };
            }
        }
    }
    const D3D11_TEXTURE3D_DESC description = {
        .Width = TABLE_SIDE,
        .Height = TABLE_SIDE,
        .Depth = TABLE_SIDE,
        .MipLevels = 1U,
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_SHADER_RESOURCE,
    };
    const D3D11_SUBRESOURCE_DATA data = {texels, sizeof texels[0][0], sizeof texels[0]};
    ID3D11Texture3D *texture = NULL;
    (void)succeeded(
        scenes, "ID3D11Device::CreateTexture3D",
        ID3D11Device_CreateTexture3D(scenes->gpu.device, &description, &data, &texture));
    ID3D11ShaderResourceView *view = create_view(scenes, texture, NULL);
    PP_QUADS_RELEASE(texture);
    return view;
}

// A place in the table, in texels from the middle of the first one, and its color.
struct table_point {
    float x;
    float y;
    float z;
    struct pp_quads_color color;
};

static void sample_table(struct scenes *scenes, const struct table_point *points, unsigned count,
                         unsigned tolerance, const char *part) {
    ID3D11ShaderResourceView *view = create_table(scenes);
    if (view == NULL) {
        return;
    }
    const float side = (float)TABLE_SIDE;
    start_cells(scenes, view, SHADER_TABLE);
    for (unsigned index = 0U; index < count; index++) {
        draw_cell(scenes, index, (points[index].x + 0.5F) / side, (points[index].y + 0.5F) / side,
                  (points[index].z + 0.5F) / side, 0.0F);
    }
    if (read_screen(scenes)) {
        for (unsigned index = 0U; index < count; index++) {
            expect_cell(scenes, index, points[index].color, tolerance, part);
        }
    }
    bind_view(scenes, NULL);
    PP_QUADS_RELEASE(view);
}

static void row_mips(struct scenes *scenes) {
    static const struct table_point centers[] = {
        {0.0F, 0.0F, 0.0F, {0U, 255U, 0U, 255U}},
        {3.0F, 5.0F, 7.0F, {51U, 170U, 49U, 255U}},
        {12.0F, 1.0F, 9.0F, {204U, 238U, 81U, 255U}},
        {15.0F, 15.0F, 15.0F, {255U, 0U, 225U, 255U}},
    };
    srgb_mips(scenes);
    array_mips(scenes);
    one_level_of_one_slice(scenes);
    cube_map(scenes);
    sample_table(scenes, centers, 4U, EXACT, "3D table at its texels");
}

// ---- shadow ---------------------------------------------------------------------------------

struct depth_format {
    const char *name;
    DXGI_FORMAT typeless;
    DXGI_FORMAT depth;
    DXGI_FORMAT sampled;
    UINT read_only;
    INT bias;
};

static const struct depth_format depth_formats[] = {
    {
        "R32",
        DXGI_FORMAT_R32_TYPELESS,
        DXGI_FORMAT_D32_FLOAT,
        DXGI_FORMAT_R32_FLOAT,
        D3D11_DSV_READ_ONLY_DEPTH,
        BIAS_FINE,
    },
    {
        "R24G8",
        DXGI_FORMAT_R24G8_TYPELESS,
        DXGI_FORMAT_D24_UNORM_S8_UINT,
        DXGI_FORMAT_R24_UNORM_X8_TYPELESS,
        (UINT)D3D11_DSV_READ_ONLY_DEPTH | (UINT)D3D11_DSV_READ_ONLY_STENCIL,
        BIAS_FINE,
    },
    {
        "R16",
        DXGI_FORMAT_R16_TYPELESS,
        DXGI_FORMAT_D16_UNORM,
        DXGI_FORMAT_R16_UNORM,
        D3D11_DSV_READ_ONLY_DEPTH,
        BIAS_COARSE,
    },
};

#define DEPTH_FORMATS (sizeof depth_formats / sizeof depth_formats[0])

struct shadow_map {
    ID3D11Texture2D *texture;
    ID3D11DepthStencilView *depth;
    ID3D11DepthStencilView *read_only;
    ID3D11ShaderResourceView *view;
};

static ID3D11DepthStencilView *create_depth_view(struct scenes *scenes, ID3D11Texture2D *texture,
                                                 DXGI_FORMAT format, UINT flags) {
    const D3D11_DEPTH_STENCIL_VIEW_DESC description = {
        .Format = format,
        .ViewDimension = D3D11_DSV_DIMENSION_TEXTURE2D,
        .Flags = flags,
    };
    ID3D11DepthStencilView *view = NULL;
    if (texture != NULL) {
        (void)succeeded(scenes, "ID3D11Device::CreateDepthStencilView",
                        ID3D11Device_CreateDepthStencilView(
                            scenes->gpu.device, (ID3D11Resource *)texture, &description, &view));
    }
    return view;
}

static bool create_shadow_map(struct scenes *scenes, const struct depth_format *format,
                              struct shadow_map *map) {
    const D3D11_TEXTURE2D_DESC description =
        describe(MAP_SIDE, 1U, 1U, format->typeless,
                 (UINT)D3D11_BIND_DEPTH_STENCIL | (UINT)D3D11_BIND_SHADER_RESOURCE);
    map->texture = create_texture(scenes, &description, NULL);
    map->depth = create_depth_view(scenes, map->texture, format->depth, 0U);
    map->read_only = create_depth_view(scenes, map->texture, format->depth, format->read_only);
    const D3D11_SHADER_RESOURCE_VIEW_DESC view = {
        .Format = format->sampled,
        .ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2D,
        .Texture2D = {.MipLevels = 1U},
    };
    map->view = create_view(scenes, map->texture, &view);
    return (map->depth != NULL && map->read_only != NULL && map->view != NULL) != 0;
}

static void release_shadow_map(struct shadow_map *map) {
    PP_QUADS_RELEASE(map->view);
    PP_QUADS_RELEASE(map->read_only);
    PP_QUADS_RELEASE(map->depth);
    PP_QUADS_RELEASE(map->texture);
}

static void use_depth_test(struct scenes *scenes, D3D11_COMPARISON_FUNC comparison, bool writes) {
    const D3D11_DEPTH_STENCIL_DESC description = {
        .DepthEnable = TRUE,
        .DepthWriteMask = writes ? D3D11_DEPTH_WRITE_MASK_ALL : D3D11_DEPTH_WRITE_MASK_ZERO,
        .DepthFunc = comparison,
    };
    ID3D11DepthStencilState *state = NULL;
    (void)succeeded(scenes, "ID3D11Device::CreateDepthStencilState",
                    ID3D11Device_CreateDepthStencilState(scenes->gpu.device, &description, &state));
    ID3D11DeviceContext_OMSetDepthStencilState(scenes->gpu.context, state, 0U);
    PP_QUADS_RELEASE(state);
}

static void use_bias(struct scenes *scenes, INT bias) {
    const D3D11_RASTERIZER_DESC description = {
        .FillMode = D3D11_FILL_SOLID,
        .CullMode = D3D11_CULL_BACK,
        .DepthBias = bias,
        .DepthClipEnable = TRUE,
    };
    ID3D11RasterizerState *state = NULL;
    (void)succeeded(scenes, "ID3D11Device::CreateRasterizerState",
                    ID3D11Device_CreateRasterizerState(scenes->gpu.device, &description, &state));
    ID3D11DeviceContext_RSSetState(scenes->gpu.context, state);
    PP_QUADS_RELEASE(state);
}

// The pass that draws a shadow map, without a pixel shader. The left half is at depth one half.
// Without a bias a quad over all of it lies farther, so it stays in the right half alone. With a
// bias, the left half is drawn with it and moved by a quarter, and the right half without.
static void draw_map(struct scenes *scenes, const struct shadow_map *map, bool reversed, INT bias) {
    ID3D11DeviceContext *context = scenes->gpu.context;
    bind_targets(scenes, 0U, NULL, map->depth, MAP_SIDE);
    ID3D11DeviceContext_PSSetShader(context, NULL, NULL, 0U);
    ID3D11DeviceContext_ClearDepthStencilView(context, map->depth,
                                              (UINT)D3D11_CLEAR_DEPTH | (UINT)D3D11_CLEAR_STENCIL,
                                              reversed ? 0.0F : 1.0F, 0U);
    use_depth_test(scenes, reversed ? D3D11_COMPARISON_GREATER_EQUAL : D3D11_COMPARISON_LESS_EQUAL,
                   true);
    if (bias != 0) {
        use_bias(scenes, reversed ? -bias : bias);
        draw_quad(scenes, rect(0U, 0U, MAP_SIDE / 2U, MAP_SIDE), 0.5F, background);
        ID3D11DeviceContext_RSSetState(context, NULL);
        draw_quad(scenes, rect(MAP_SIDE / 2U, 0U, MAP_SIDE, MAP_SIDE), 0.5F, background);
    } else {
        const float farther = reversed ? 0.25F : 0.75F;
        draw_quad(scenes, rect(0U, 0U, MAP_SIDE / 2U, MAP_SIDE), 0.5F, background);
        draw_quad(scenes, rect(0U, 0U, MAP_SIDE, MAP_SIDE), farther, background);
    }
    ID3D11DeviceContext_OMSetDepthStencilState(context, NULL, 0U);
    bind_targets(scenes, 0U, NULL, NULL, MAP_SIDE);
}

// What the comparisons of 0.375 and 0.625 give against a stored depth: LESS_EQUAL in red and
// green, GREATER_EQUAL in blue and alpha.
static struct pp_quads_color compared(float stored) {
    return (struct pp_quads_color){
        0.375F <= stored ? 255U : 0U,
        0.625F <= stored ? 255U : 0U,
        0.375F >= stored ? 255U : 0U,
        0.625F >= stored ? 255U : 0U,
    };
}

static struct pp_quads_color gray(float depth) {
    const uint8_t value = (uint8_t)lroundf(depth * 255.0F);
    return (struct pp_quads_color){value, value, value, 255U};
}

// Samples the map with comparisons and as it is, over a target of its size.
static void judge_map(struct scenes *scenes, const struct shadow_map *map, float left, float right,
                      const char *part) {
    char name[96];
    bind_targets(scenes, 1U, &scenes->screen.target, NULL, MAP_SIDE);
    bind_view(scenes, map->view);
    use_shader(scenes, SHADER_COMPARE);
    set_first(scenes, 0.375F, 0.625F, 0.0F, 0.0F);
    draw_all(scenes);
    if (read_screen(scenes)) {
        (void)snprintf(name, sizeof name, "%s, comparisons", part);
        expect(scenes, 3U, 8U, compared(left), EXACT, name);
        expect(scenes, 12U, 8U, compared(right), EXACT, name);
    }
    use_shader(scenes, SHADER_DEPTH);
    draw_all(scenes);
    if (read_screen(scenes)) {
        (void)snprintf(name, sizeof name, "%s, the depth as sampled", part);
        expect(scenes, 3U, 8U, gray(left), ROUNDED, name);
        expect(scenes, 12U, 8U, gray(right), ROUNDED, name);
    }
}

// The depth test against the map through its read-only view, while the shader samples the map.
// The quad lies between the two halves, so it passes in the right half alone.
static void read_only_map(struct scenes *scenes, const struct shadow_map *map, bool reversed,
                          const char *part) {
    bind_targets(scenes, 1U, &scenes->map_screen.target, map->read_only, MAP_SIDE);
    clear_to_background(scenes, scenes->map_screen.target);
    bind_view(scenes, map->view);
    use_shader(scenes, SHADER_DEPTH);
    use_depth_test(scenes, reversed ? D3D11_COMPARISON_GREATER_EQUAL : D3D11_COMPARISON_LESS_EQUAL,
                   false);
    draw_quad(scenes, rect(0U, 0U, MAP_SIDE, MAP_SIDE), reversed ? 0.375F : 0.625F, background);
    ID3D11DeviceContext_OMSetDepthStencilState(scenes->gpu.context, NULL, 0U);
    bind_targets(scenes, 0U, NULL, NULL, MAP_SIDE);
    if (read_back(scenes, scenes->map_screen.texture, 0U, PP_QUADS_PIXEL_BYTES)) {
        expect(scenes, 3U, 8U, background, EXACT, part);
        expect(scenes, 12U, 8U, gray(reversed ? 0.25F : 0.75F), ROUNDED, part);
    }
}

static void shadow_passes(struct scenes *scenes, const struct depth_format *format,
                          const struct shadow_map *map, bool reversed) {
    const char *const way = reversed ? "reversed depth" : "forward depth";
    const float farther = reversed ? 0.25F : 0.75F;
    char part[96];
    draw_map(scenes, map, reversed, 0);
    (void)snprintf(part, sizeof part, "%s, %s", format->name, way);
    judge_map(scenes, map, 0.5F, farther, part);
    (void)snprintf(part, sizeof part, "%s, %s, a read-only depth view", format->name, way);
    read_only_map(scenes, map, reversed, part);
    draw_map(scenes, map, reversed, format->bias);
    (void)snprintf(part, sizeof part, "%s, %s, a depth bias", format->name, way);
    judge_map(scenes, map, farther, 0.5F, part);
}

// Binds the two comparison samplers of one filter at s1 and s2.
static void use_comparisons(struct scenes *scenes, D3D11_FILTER filter) {
    ID3D11SamplerState *samplers[2] = {
        create_sampler(scenes, filter, D3D11_COMPARISON_LESS_EQUAL),
        create_sampler(scenes, filter, D3D11_COMPARISON_GREATER_EQUAL),
    };
    ID3D11DeviceContext_PSSetSamplers(scenes->gpu.context, 1U, 2U, samplers);
    PP_QUADS_RELEASE(samplers[0]);
    PP_QUADS_RELEASE(samplers[1]);
}

static void row_shadow(struct scenes *scenes) {
    use_comparisons(scenes, D3D11_FILTER_COMPARISON_MIN_MAG_MIP_POINT);
    for (unsigned index = 0U; index < DEPTH_FORMATS; index++) {
        struct shadow_map map = {NULL, NULL, NULL, NULL};
        if (create_shadow_map(scenes, &depth_formats[index], &map)) {
            shadow_passes(scenes, &depth_formats[index], &map, false);
            shadow_passes(scenes, &depth_formats[index], &map, true);
        }
        release_shadow_map(&map);
    }
}

// ---- linear ---------------------------------------------------------------------------------

// Comparisons with a linear filter at places across the edge between the halves of a map, against
// 0.625: the part of the four nearest texels that passes.
static void filtered_comparisons(struct scenes *scenes, const struct depth_format *format) {
    static const float places[4] = {4.5F, 7.75F, 8.0F, 12.5F};
    static const uint8_t passing[4] = {0U, 64U, 128U, 255U};
    struct shadow_map map = {NULL, NULL, NULL, NULL};
    if (create_shadow_map(scenes, format, &map)) {
        draw_map(scenes, &map, false, 0);
        start_cells(scenes, map.view, SHADER_COMPARE_AT);
        for (unsigned index = 0U; index < 4U; index++) {
            draw_cell(scenes, index, places[index] / (float)MAP_SIDE, 8.5F / (float)MAP_SIDE,
                      0.625F, 0.0F);
        }
        if (read_screen(scenes)) {
            char part[64];
            (void)snprintf(part, sizeof part, "%s, a linear comparison", format->name);
            for (unsigned index = 0U; index < 4U; index++) {
                const struct pp_quads_color wanted = {
                    passing[index],
                    (uint8_t)(255U - passing[index]),
                    0U,
                    255U,
                };
                expect_cell(scenes, index, wanted, MIXED, part);
            }
        }
        bind_view(scenes, NULL);
    }
    release_shadow_map(&map);
}

// A cube map of one color a face, sampled at the middle of each face and on two of its edges,
// where the filter takes half of each face.
static void filtered_cube(struct scenes *scenes) {
    static struct pp_quads_color texels[FACES][16];
    D3D11_SUBRESOURCE_DATA data[FACES];
    for (unsigned face = 0U; face < FACES; face++) {
        for (unsigned index = 0U; index < 16U; index++) {
            texels[face][index] = numbered(face, 1U);
        }
        data[face] = (D3D11_SUBRESOURCE_DATA){
            texels[face],
            4U * PP_QUADS_PIXEL_BYTES,
            0U,
        };
    }
    D3D11_TEXTURE2D_DESC description =
        describe(4U, 1U, FACES, DXGI_FORMAT_R8G8B8A8_UNORM, D3D11_BIND_SHADER_RESOURCE);
    description.MiscFlags = D3D11_RESOURCE_MISC_TEXTURECUBE;
    ID3D11Texture2D *texture = create_texture(scenes, &description, data);
    ID3D11ShaderResourceView *view = create_view(scenes, texture, NULL);
    if (view != NULL) {
        start_cells(scenes, view, SHADER_CUBE);
        for (unsigned face = 0U; face < FACES; face++) {
            float to[3];
            direction(face, 0.5F, 0.5F, to);
            draw_cell(scenes, face, to[0], to[1], to[2], 0.0F);
        }
        draw_cell(scenes, FACES, 1.0F, 0.0F, 1.0F, 0.0F);
        draw_cell(scenes, FACES + 1U, 0.0F, 1.0F, 1.0F, 0.0F);
        if (read_screen(scenes)) {
            for (unsigned face = 0U; face < FACES; face++) {
                expect_cell(scenes, face, numbered(face, 1U), ROUNDED, "cube map, a face");
            }
            // numbered() is a straight line in the face, so the mean of the faces 0 and 4 is the
            // color of face 2, and that of the faces 2 and 4 the color of face 3.
            expect_cell(scenes, FACES, numbered(2U, 1U), MIXED, "cube map, the edge of +X and +Z");
            expect_cell(scenes, FACES + 1U, numbered(3U, 1U), MIXED,
                        "cube map, the edge of +Y and +Z");
        }
        bind_view(scenes, NULL);
    }
    PP_QUADS_RELEASE(view);
    PP_QUADS_RELEASE(texture);
}

// A sample between two levels of one color each, as trilinear filtering takes it.
static void between_levels(struct scenes *scenes) {
    const struct pp_quads_color large[4] = {
        {200U, 40U, 20U, 255U},
        {200U, 40U, 20U, 255U},
        {200U, 40U, 20U, 255U},
        {200U, 40U, 20U, 255U},
    };
    const struct pp_quads_color small = {40U, 160U, 240U, 255U};
    const D3D11_SUBRESOURCE_DATA data[2] = {
        {large, 2U * PP_QUADS_PIXEL_BYTES, 0U},
        {&small, PP_QUADS_PIXEL_BYTES, 0U},
    };
    const D3D11_TEXTURE2D_DESC description =
        describe(2U, 2U, 1U, DXGI_FORMAT_R8G8B8A8_UNORM, D3D11_BIND_SHADER_RESOURCE);
    ID3D11Texture2D *texture = create_texture(scenes, &description, data);
    ID3D11ShaderResourceView *view = create_view(scenes, texture, NULL);
    if (view != NULL) {
        start_cells(scenes, view, SHADER_PLAIN);
        draw_cell(scenes, 0U, 0.5F, 0.5F, 0.0F, 0.5F);
        draw_cell(scenes, 1U, 0.5F, 0.5F, 0.0F, 0.25F);
        if (read_screen(scenes)) {
            expect_cell(scenes, 0U, (struct pp_quads_color){120U, 100U, 130U, 255U}, MIXED,
                        "halfway between two levels");
            expect_cell(scenes, 1U, (struct pp_quads_color){160U, 70U, 75U, 255U}, MIXED,
                        "a quarter of the way between two levels");
        }
        bind_view(scenes, NULL);
    }
    PP_QUADS_RELEASE(view);
    PP_QUADS_RELEASE(texture);
}

static void row_linear(struct scenes *scenes) {
    static const struct table_point between[] = {
        {3.5F, 5.0F, 7.0F, {60U, 170U, 49U, 255U}},
        {3.25F, 5.0F, 7.0F, {55U, 170U, 49U, 255U}},
        {3.5F, 5.5F, 7.5F, {60U, 162U, 57U, 255U}},
        {-0.5F, 15.5F, 15.5F, {0U, 0U, 225U, 255U}},
    };
    ID3D11SamplerState *linear =
        create_sampler(scenes, D3D11_FILTER_MIN_MAG_MIP_LINEAR, D3D11_COMPARISON_NEVER);
    ID3D11DeviceContext_PSSetSamplers(scenes->gpu.context, 0U, 1U, &linear);
    PP_QUADS_RELEASE(linear);
    use_comparisons(scenes, D3D11_FILTER_COMPARISON_MIN_MAG_LINEAR_MIP_POINT);
    for (unsigned index = 0U; index < DEPTH_FORMATS; index++) {
        filtered_comparisons(scenes, &depth_formats[index]);
    }
    sample_table(scenes, between, 4U, MIXED, "3D table between its texels");
    filtered_cube(scenes);
    between_levels(scenes);
}

// ---- msaa -----------------------------------------------------------------------------------

// The number of quality levels of four samples, which must not be 0 at feature level 11_0.
static UINT quality_levels(struct scenes *scenes, DXGI_FORMAT format, const char *name) {
    UINT levels = 0U;
    (void)succeeded(
        scenes, "ID3D11Device::CheckMultisampleQualityLevels",
        ID3D11Device_CheckMultisampleQualityLevels(scenes->gpu.device, format, SAMPLES, &levels));
    if (levels == 0U) {
        char what[128];
        (void)snprintf(what, sizeof what, "%s: %s has no 4 samples", scenes->row, name);
        fail(scenes, what);
    }
    return levels;
}

static void ask_quality_levels(struct scenes *scenes) {
    const UINT color = quality_levels(scenes, DXGI_FORMAT_R8G8B8A8_UNORM, "R8G8B8A8");
    const UINT srgb = quality_levels(scenes, DXGI_FORMAT_R8G8B8A8_UNORM_SRGB, "R8G8B8A8 sRGB");
    const UINT wide = quality_levels(scenes, DXGI_FORMAT_R16G16B16A16_FLOAT, "R16G16B16A16_FLOAT");
    const UINT packed = quality_levels(scenes, DXGI_FORMAT_R11G11B10_FLOAT, "R11G11B10_FLOAT");
    const UINT depth = quality_levels(scenes, DXGI_FORMAT_D24_UNORM_S8_UINT, "D24S8");
    const UINT depth_float = quality_levels(scenes, DXGI_FORMAT_D32_FLOAT, "D32");
    pp_test_line(scenes->run,
                 "info: quality levels of 4 samples: R8G8B8A8 %u, sRGB %u, R16G16B16A16_FLOAT %u, "
                 "R11G11B10_FLOAT %u, D24S8 %u, D32 %u",
                 color, srgb, wide, packed, depth, depth_float);
}

#define MS_TARGETS 3U

// The multisampled targets of a forward renderer, the textures that they resolve into, and a
// depth buffer that can be read.
struct ms_scene {
    ID3D11Texture2D *textures[MS_TARGETS];
    ID3D11RenderTargetView *targets[MS_TARGETS];
    ID3D11Texture2D *resolved[MS_TARGETS];
    ID3D11ShaderResourceView *color_view;
    ID3D11Texture2D *depth_texture;
    ID3D11DepthStencilView *depth;
    ID3D11ShaderResourceView *depth_view;
};

struct ms_format {
    DXGI_FORMAT texture;
    DXGI_FORMAT view;
    unsigned pixel_bytes;
};

static const struct ms_format ms_formats[MS_TARGETS] = {
    {DXGI_FORMAT_R8G8B8A8_UNORM, DXGI_FORMAT_R8G8B8A8_UNORM, 4U},
    {DXGI_FORMAT_R8G8B8A8_TYPELESS, DXGI_FORMAT_R8G8B8A8_UNORM_SRGB, 4U},
    {DXGI_FORMAT_R16G16B16A16_FLOAT, DXGI_FORMAT_R16G16B16A16_FLOAT, 8U},
};

static bool create_ms_colors(struct scenes *scenes, struct ms_scene *scene) {
    bool created = true;
    for (unsigned index = 0U; index < MS_TARGETS; index++) {
        D3D11_TEXTURE2D_DESC description =
            describe(MS_SIDE, 1U, 1U, ms_formats[index].texture,
                     (UINT)D3D11_BIND_RENDER_TARGET | (UINT)D3D11_BIND_SHADER_RESOURCE);
        scene->resolved[index] = create_texture(scenes, &description, NULL);
        description.SampleDesc.Count = SAMPLES;
        scene->textures[index] = create_texture(scenes, &description, NULL);
        const D3D11_RENDER_TARGET_VIEW_DESC target = {
            .Format = ms_formats[index].view,
            .ViewDimension = D3D11_RTV_DIMENSION_TEXTURE2DMS,
        };
        scene->targets[index] = create_target(scenes, scene->textures[index], &target);
        created = (created && scene->targets[index] != NULL && scene->resolved[index] != NULL) != 0;
    }
    const D3D11_SHADER_RESOURCE_VIEW_DESC view = {
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2DMS,
    };
    scene->color_view = create_view(scenes, scene->textures[0], &view);
    return (created && scene->color_view != NULL) != 0;
}

static bool create_ms_depth(struct scenes *scenes, struct ms_scene *scene) {
    D3D11_TEXTURE2D_DESC description =
        describe(MS_SIDE, 1U, 1U, DXGI_FORMAT_R24G8_TYPELESS,
                 (UINT)D3D11_BIND_DEPTH_STENCIL | (UINT)D3D11_BIND_SHADER_RESOURCE);
    description.SampleDesc.Count = SAMPLES;
    scene->depth_texture = create_texture(scenes, &description, NULL);
    const D3D11_DEPTH_STENCIL_VIEW_DESC depth = {
        .Format = DXGI_FORMAT_D24_UNORM_S8_UINT,
        .ViewDimension = D3D11_DSV_DIMENSION_TEXTURE2DMS,
    };
    if (scene->depth_texture != NULL) {
        (void)succeeded(scenes, "ID3D11Device::CreateDepthStencilView",
                        ID3D11Device_CreateDepthStencilView(scenes->gpu.device,
                                                            (ID3D11Resource *)scene->depth_texture,
                                                            &depth, &scene->depth));
    }
    const D3D11_SHADER_RESOURCE_VIEW_DESC view = {
        .Format = DXGI_FORMAT_R24_UNORM_X8_TYPELESS,
        .ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2DMS,
    };
    scene->depth_view = create_view(scenes, scene->depth_texture, &view);
    return (scene->depth != NULL && scene->depth_view != NULL) != 0;
}

static void release_ms_scene(struct ms_scene *scene) {
    PP_QUADS_RELEASE(scene->depth_view);
    PP_QUADS_RELEASE(scene->depth);
    PP_QUADS_RELEASE(scene->depth_texture);
    PP_QUADS_RELEASE(scene->color_view);
    for (unsigned index = 0U; index < MS_TARGETS; index++) {
        PP_QUADS_RELEASE(scene->targets[index]);
        PP_QUADS_RELEASE(scene->textures[index]);
        PP_QUADS_RELEASE(scene->resolved[index]);
    }
}

// The colors of the near triangle and of the quad behind it, for each of the three targets: a
// row of the constants for each.
static const float triangle_colors[16] = {
    220.0F / 255.0F,
    80.0F / 255.0F,
    20.0F / 255.0F,
    1.0F,
    1.0F,
    1.0F,
    1.0F,
    1.0F,
    4.0F,
    8.0F,
    0.0F,
    1.0F,
};
static const float behind_colors[16] = {
    20.0F / 255.0F, 40.0F / 255.0F, 180.0F / 255.0F, 1.0F, 0.0F, 0.0F, 0.0F, 1.0F, 0.0F, 0.0F,
    8.0F,           1.0F,
};

// A triangle under the diagonal at depth 0.25, then a quad over all at 0.5, which the depth test
// keeps out of the samples of the triangle.
static void draw_edge(struct scenes *scenes, const struct ms_scene *scene) {
    bind_targets(scenes, MS_TARGETS, scene->targets, scene->depth, MS_SIDE);
    ID3D11DeviceContext_ClearDepthStencilView(scenes->gpu.context, scene->depth,
                                              (UINT)D3D11_CLEAR_DEPTH | (UINT)D3D11_CLEAR_STENCIL,
                                              1.0F, 0U);
    for (unsigned index = 0U; index < MS_TARGETS; index++) {
        clear_to_background(scenes, scene->targets[index]);
    }
    use_shader(scenes, SHADER_TARGETS);
    const struct pp_quads_vertex triangle[3] = {
        {{-1.0F, 1.0F, 0.25F}, {0.0F, 0.0F}, {0U, 0U, 0U, 0U}},
        {{1.0F, -1.0F, 0.25F}, {0.0F, 0.0F}, {0U, 0U, 0U, 0U}},
        {{-1.0F, -1.0F, 0.25F}, {0.0F, 0.0F}, {0U, 0U, 0U, 0U}},
    };
    set_values(scenes, triangle_colors);
    draw_vertices(scenes, triangle, 3U);
    set_values(scenes, behind_colors);
    draw_quad(scenes, rect(0U, 0U, MS_SIDE, MS_SIDE), 0.5F, background);
    bind_targets(scenes, 0U, NULL, NULL, MS_SIDE);
}

// The color of a sample of the first target: the triangle's or the quad's behind it.
static struct pp_quads_color sample_color(bool covered) {
    return covered ? (struct pp_quads_color){220U, 80U, 20U, 255U}
                   : (struct pp_quads_color){20U, 40U, 180U, 255U};
}

// Draws every sample of every pixel into a target of four times the width, one sample index
// after another, and counts the samples of each diagonal pixel that the triangle covers.
static void read_color_samples(struct scenes *scenes, const struct ms_scene *scene,
                               unsigned covered[MS_SIDE], bool samples[MS_SIDE][SAMPLES]) {
    bind_targets(scenes, 1U, &scenes->screen.target, NULL, SIDE);
    use_shader(scenes, SHADER_COLOR_SAMPLES);
    bind_view(scenes, scene->color_view);
    draw_quad(scenes, rect(0U, 0U, SIDE, MS_SIDE), 0.0F, background);
    if (!read_screen(scenes)) {
        return;
    }
    for (unsigned sample = 0U; sample < SAMPLES; sample++) {
        const unsigned left = sample * MS_SIDE;
        expect(scenes, left + 2U, 12U, sample_color(true), ROUNDED, "a sample inside");
        expect(scenes, left + 12U, 2U, sample_color(false), ROUNDED, "a sample outside");
        for (unsigned at = 0U; at < MS_SIDE; at++) {
            const bool inside = bytes_at(scenes, left + at, at).red > 120U;
            expect(scenes, left + at, at, sample_color(inside), ROUNDED, "a sample on the edge");
            samples[at][sample] = inside;
            covered[at] += inside ? 1U : 0U;
        }
    }
}

// The depth of each sample must be the depth of what its color shows.
static void read_depth_samples(struct scenes *scenes, const struct ms_scene *scene,
                               bool samples[MS_SIDE][SAMPLES]) {
    bind_targets(scenes, 1U, &scenes->screen.target, NULL, SIDE);
    use_shader(scenes, SHADER_DEPTH_SAMPLES);
    bind_view(scenes, scene->depth_view);
    draw_quad(scenes, rect(0U, 0U, SIDE, MS_SIDE), 0.0F, background);
    if (!read_screen(scenes)) {
        return;
    }
    for (unsigned sample = 0U; sample < SAMPLES; sample++) {
        for (unsigned at = 0U; at < MS_SIDE; at++) {
            expect(scenes, (sample * MS_SIDE) + at, at, gray(samples[at][sample] ? 0.25F : 0.5F),
                   ROUNDED, "the depth of a sample");
        }
    }
}

static float half_value(unsigned half) {
    const int exponent = (int)((half >> 10U) & 0x1FU);
    const float fraction = (float)(half & 0x3FFU) / 1024.0F;
    const float size =
        exponent == 0 ? ldexpf(fraction, -14) : ldexpf(1.0F + fraction, exponent - 15);
    return (half & 0x8000U) != 0U ? -size : size;
}

// One pixel of the resolved float target against the mean of its samples.
static void expect_wide(struct scenes *scenes, unsigned x, unsigned y, unsigned covered) {
    uint16_t halves[4];
    memcpy(halves, pixel_at(scenes, x, y), sizeof halves);
    const float wanted[4] = {
        (float)covered,
        2.0F * (float)covered,
        8.0F - (2.0F * (float)covered),
        1.0F,
    };
    bool close = true;
    for (unsigned channel = 0U; channel < 4U; channel++) {
        close = (close && fabsf(half_value(halves[channel]) - wanted[channel]) <= 0.02F) != 0;
    }
    if (close) {
        return;
    }
    char what[256];
    (void)snprintf(
        what, sizeof what,
        "%s: resolved R16G16B16A16_FLOAT: pixel (%u, %u) is %g %g %g %g, not %g %g %g %g",
        scenes->row, x, y, (double)half_value(halves[0]), (double)half_value(halves[1]),
        (double)half_value(halves[2]), (double)half_value(halves[3]), (double)wanted[0],
        (double)wanted[1], (double)wanted[2], (double)wanted[3]);
    fail(scenes, what);
}

// The mean of the two colors of the first target, by the number of covered samples.
static struct pp_quads_color mean_color(unsigned covered) {
    const struct pp_quads_color inside = sample_color(true);
    const struct pp_quads_color outside = sample_color(false);
    const unsigned other = SAMPLES - covered;
    return (struct pp_quads_color){
        (uint8_t)(((covered * inside.red) + (other * outside.red) + 2U) / SAMPLES),
        (uint8_t)(((covered * inside.green) + (other * outside.green) + 2U) / SAMPLES),
        (uint8_t)(((covered * inside.blue) + (other * outside.blue) + 2U) / SAMPLES),
        255U,
    };
}

// The mean of the sRGB target is taken of the light, not of the stored values.
static struct pp_quads_color mean_light(unsigned covered) {
    const uint8_t value = to_srgb((float)covered / (float)SAMPLES);
    return (struct pp_quads_color){value, value, value, 255U};
}

static void resolve(struct scenes *scenes, const struct ms_scene *scene, unsigned index) {
    ID3D11DeviceContext_ResolveSubresource(
        scenes->gpu.context, (ID3D11Resource *)scene->resolved[index], 0U,
        (ID3D11Resource *)scene->textures[index], 0U, ms_formats[index].view);
}

static void check_resolves(struct scenes *scenes, const struct ms_scene *scene,
                           const unsigned covered[MS_SIDE]) {
    for (unsigned index = 0U; index < MS_TARGETS; index++) {
        resolve(scenes, scene, index);
        if (!read_back(scenes, scene->resolved[index], 0U, ms_formats[index].pixel_bytes)) {
            continue;
        }
        for (unsigned at = 0U; at < MS_SIDE; at++) {
            if (index == 0U) {
                expect(scenes, at, at, mean_color(covered[at]), MIXED, "resolved R8G8B8A8 edge");
            } else if (index == 1U) {
                expect(scenes, at, at, mean_light(covered[at]), MIXED, "resolved sRGB edge");
            } else {
                expect_wide(scenes, at, at, covered[at]);
            }
        }
        if (index == 0U) {
            expect(scenes, 2U, 12U, sample_color(true), ROUNDED, "resolved inside");
            expect(scenes, 12U, 2U, sample_color(false), ROUNDED, "resolved outside");
        }
    }
}

static void row_msaa(struct scenes *scenes) {
    struct ms_scene scene = {{NULL}, {NULL}, {NULL}, NULL, NULL, NULL, NULL};
    ask_quality_levels(scenes);
    const bool colors = create_ms_colors(scenes, &scene);
    if (create_ms_depth(scenes, &scene) && colors) {
        unsigned covered[MS_SIDE] = {0U};
        bool samples[MS_SIDE][SAMPLES] = {{false}};
        draw_edge(scenes, &scene);
        read_color_samples(scenes, &scene, covered, samples);
        // The diagonal goes through the middle of its pixels, so a pattern that spreads its
        // samples has some on each side.
        for (unsigned at = 0U; at < MS_SIDE; at++) {
            if (covered[at] == 0U || covered[at] == SAMPLES) {
                char what[128];
                (void)snprintf(what, sizeof what, "%s: %u of 4 samples of pixel (%u, %u) covered",
                               scenes->row, covered[at], at, at);
                fail(scenes, what);
            }
        }
        read_depth_samples(scenes, &scene, samples);
        bind_view(scenes, NULL);
        check_resolves(scenes, &scene, covered);
    }
    release_ms_scene(&scene);
}

// ---- The device -----------------------------------------------------------------------------

static void create_shaders(struct scenes *scenes) {
    struct pp_test_run *run = scenes->run;
    const struct pp_quads_gpu *gpu = &scenes->gpu;
    for (unsigned index = 0U; index < SHADERS; index++) {
        const char *source = index == SHADER_COLOR ? pp_quads_hlsl() : own_hlsl;
        ID3D10Blob *code = pp_quads_compile(run, gpu, source, shader_entries[index], "ps_5_0");
        if (code != NULL) {
            (void)succeeded(scenes, "ID3D11Device::CreatePixelShader",
                            ID3D11Device_CreatePixelShader(
                                gpu->device, ID3D10Blob_GetBufferPointer(code),
                                ID3D10Blob_GetBufferSize(code), NULL, &scenes->shaders[index]));
        }
        PP_QUADS_RELEASE(code);
    }
}

// The shaders, the input layout, the point sampler, the buffers and the screen.
static bool create_shared(struct scenes *scenes) {
    struct pp_test_run *run = scenes->run;
    const struct pp_quads_gpu *gpu = &scenes->gpu;
    ID3D10Blob *code = pp_quads_compile(run, gpu, pp_quads_hlsl(), "vs_quad", "vs_5_0");
    if (code != NULL) {
        (void)succeeded(scenes, "ID3D11Device::CreateVertexShader",
                        ID3D11Device_CreateVertexShader(
                            gpu->device, ID3D10Blob_GetBufferPointer(code),
                            ID3D10Blob_GetBufferSize(code), NULL, &scenes->vertex_shader));
        scenes->layout = pp_quads_layout(run, gpu, code, DXGI_FORMAT_R8G8B8A8_UNORM);
    }
    PP_QUADS_RELEASE(code);
    create_shaders(scenes);
    scenes->point = create_sampler(scenes, D3D11_FILTER_MIN_MAG_MIP_POINT, D3D11_COMPARISON_NEVER);
    scenes->vertices =
        pp_quads_buffer(run, gpu, D3D11_USAGE_DYNAMIC, D3D11_BIND_VERTEX_BUFFER,
                        PP_QUADS_LIST_VERTICES * sizeof(struct pp_quads_vertex), NULL);
    scenes->values = pp_quads_buffer(run, gpu, D3D11_USAGE_DEFAULT, D3D11_BIND_CONSTANT_BUFFER,
                                     16U * sizeof(float), NULL);
    bool created =
        pp_quads_target(run, gpu, SIDE, SIDE, DXGI_FORMAT_R8G8B8A8_UNORM, &scenes->screen);
    created = (pp_quads_target(run, gpu, MAP_SIDE, MAP_SIDE, DXGI_FORMAT_R8G8B8A8_UNORM,
                               &scenes->map_screen) &&
               created) != 0;
    for (unsigned index = 0U; index < SHADERS; index++) {
        created = (created && scenes->shaders[index] != NULL) != 0;
    }
    return (created && scenes->vertex_shader != NULL && scenes->layout != NULL &&
            scenes->point != NULL && scenes->vertices != NULL && scenes->values != NULL) != 0;
}

static void release_shared(struct scenes *scenes) {
    if (scenes->gpu.context != NULL) {
        ID3D11DeviceContext_ClearState(scenes->gpu.context);
    }
    pp_quads_release_texture(&scenes->map_screen);
    pp_quads_release_texture(&scenes->screen);
    PP_QUADS_RELEASE(scenes->values);
    PP_QUADS_RELEASE(scenes->vertices);
    PP_QUADS_RELEASE(scenes->point);
    for (unsigned index = 0U; index < SHADERS; index++) {
        PP_QUADS_RELEASE(scenes->shaders[index]);
    }
    PP_QUADS_RELEASE(scenes->layout);
    PP_QUADS_RELEASE(scenes->vertex_shader);
}

// The state that every row starts from: no state of the row before, the vertex buffer, the
// constants and a point sampler at s0.
static void start_state(struct scenes *scenes) {
    ID3D11DeviceContext *context = scenes->gpu.context;
    const UINT stride = sizeof(struct pp_quads_vertex);
    const UINT offset = 0U;
    ID3D11DeviceContext_ClearState(context);
    ID3D11DeviceContext_IASetInputLayout(context, scenes->layout);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &scenes->vertices, &stride, &offset);
    ID3D11DeviceContext_VSSetShader(context, scenes->vertex_shader, NULL, 0U);
    ID3D11DeviceContext_PSSetConstantBuffers(context, 0U, 1U, &scenes->values);
    ID3D11DeviceContext_PSSetSamplers(context, 0U, 1U, &scenes->point);
}

// ---- Rows and arguments ---------------------------------------------------------------------

struct row {
    const char *name;
    void (*draw)(struct scenes *scenes);
};

// The shadow row comes after those that need less of the device, so that their verdicts are out
// when it ends the program.
static const struct row rows[] = {
    {"views", row_views},   {"mips", row_mips}, {"shadow", row_shadow},
    {"linear", row_linear}, {"msaa", row_msaa},
};

#define ROWS (sizeof rows / sizeof rows[0])

static void run_row(struct scenes *scenes, const struct row *row) {
    const unsigned before = scenes->run->failures;
    scenes->row = row->name;
    scenes->printed = 0U;
    pp_test_line(scenes->run, "scenes: %s: drawing", row->name);
    start_state(scenes);
    row->draw(scenes);
    const HRESULT removed = ID3D11Device_GetDeviceRemovedReason(scenes->gpu.device);
    (void)succeeded(scenes, "the device after the row", removed);
    pp_test_line(scenes->run, "scenes: %s: %s", row->name,
                 pp_test_verdict(scenes->run->failures == before));
}

struct options {
    bool warp;
    unsigned rows;
};

// Takes one argument, or gives false for an unknown one.
static bool parse_argument(const char *argument, struct options *options) {
    if (strcmp(argument, "--warp") == 0) {
        options->warp = true;
        return true;
    }
    for (unsigned index = 0U; index < ROWS; index++) {
        if (strcmp(argument, rows[index].name) == 0) {
            options->rows |= 1U << index;
            return true;
        }
    }
    return false;
}

int main(int argc, char **argv) {
    struct options options = {false, 0U};
    for (int index = 1; index < argc; index++) {
        if (!parse_argument(argv[index], &options)) {
            (void)fprintf(stderr, "d3d11_scenes: unknown argument: %s\n", argv[index]);
            return 2;
        }
    }
    struct pp_test_run run = {"scenes", 0U, false};
    pp_test_line(&run, "scenes: an %s build", PP_TEST_ARCHITECTURE);
    static struct scenes scenes;
    scenes.run = &run;
    if (pp_quads_create_device(&run, &scenes.gpu, options.warp, 0U)) {
        const unsigned level = (unsigned)scenes.gpu.level;
        pp_test_line(&run, "info: feature level %u_%u", level >> 12U, (level >> 8U) & 0xFU);
        if (create_shared(&scenes)) {
            for (unsigned index = 0U; index < ROWS; index++) {
                if (options.rows == 0U || (options.rows & (1U << index)) != 0U) {
                    run_row(&scenes, &rows[index]);
                }
            }
        } else {
            (void)pp_test_check(&run, false, "the shaders and resources of all rows");
        }
        release_shared(&scenes);
    }
    pp_quads_release_device(&scenes.gpu);
    return pp_test_finish(&run, 0);
}
