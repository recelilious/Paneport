// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3d11_draws.exe: the draws of a 2D game on Direct3D 11, with the pixels read back and compared
// with what the formulas of Direct3D give. It has no window and no swap chain: it draws into
// textures of its own. The arguments name rows; without one every row but bc runs.
//
//   textures   texels of a quad in their places, both byte orders, tints, the address modes,
//              triangle lists and strips
//   linear     two texels with a linear filter between them. A row of its own, because DXMT makes a
//              second sampler beside each linear one, for cube maps, with a border color, and
//              Metal's API validation ends the program there on a GPU that has none
//   formats    one texel of each of a few formats, and a draw into an sRGB target
//   blending   the blend states of a 2D engine, the write mask and clip
//   buffers    dynamic vertex and index buffers as a sprite batch fills them, over 120 frames,
//              and constant buffers that change between draws
//   targets    drawing into a texture and sampling it, clears, copies and mip map generation
//   updates    dynamic and default textures that change between draws, and mip levels
//   depth      depth and stencil tests, scissor, viewport and culling
//   bc         block-compressed textures that the program encodes. Not run unless named, because
//              a device without these formats may end the program there
//
//   --warp         uses Microsoft's software device
//   --wrong-color  the first quad that the run draws has another color than the check expects,
//                  so that the run must fail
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

// The side of the main target, and of one of its cells.
#define SIDE 64U
#define CELL 8U
#define CELLS_ACROSS (SIDE / CELL)

// How many wrong pixels of one row are printed. The others only count.
#define PRINTED_FAILURES_MAX 12U

// The frames of the buffers row, the quads of a frame that come from the dynamic buffers and from
// the constant buffers, and the slots and offsets of the dynamic buffers. A frame's first
// SPRITES_BEFORE_DISCARD quads and the others are two fills of the buffers, each in slots from 0.
#define FRAMES 120U
#define SPRITES 7U
#define SPRITES_BEFORE_DISCARD 3U
#define CONSTANT_SPRITES 4U
#define SLOTS 4U
#define BOUND_VERTICES 2U
#define BOUND_INDICES 2U
#define BASE_VERTEX 1U
#define START_INDEX 3U
#define QUAD_INDICES 6U
#define VERTEX_CAPACITY (BOUND_VERTICES + BASE_VERTEX + (SLOTS * PP_QUADS_STRIP_VERTICES))
#define INDEX_CAPACITY (BOUND_INDICES + START_INDEX + (SLOTS * QUAD_INDICES))

// The levels of a texture of 16 x 16, and the largest number of texels of a picture that is made
// here.
#define CHAIN_LEVELS 5U
#define CHAIN_SIDE 16U

// The tolerances of a comparison: exact, a rounded UNORM, and filtering or blending.
#define EXACT 0U
#define ROUNDED 1U
#define MIXED 2U

// The values of the half precision format that the formats row writes.
#define HALF_ONE_EIGHTH 0x3000U
#define HALF_ONE_QUARTER 0x3400U
#define HALF_ONE_HALF 0x3800U
#define HALF_THREE_QUARTERS 0x3A00U

// What the clear gives, with red and blue that differ, so that a swapped order shows.
static const struct pp_quads_color background = {20U, 40U, 90U, 255U};
static const struct pp_quads_color white = {255U, 255U, 255U, 255U};

// Constants of the shaders of the buffers row.
struct sprite_constants {
    float shift[4];
    float tint[4];
};

// The shaders of this program: vs_shifted moves and tints a quad by constants, and ps_cut drops
// the texels below an alpha of one half, as the alpha test of a 2D engine does.
static const char own_hlsl[] =
    "struct vertex {\n"
    "    float4 position : SV_POSITION;\n"
    "    float2 texture_at : TEXCOORD0;\n"
    "    float4 color : COLOR0;\n"
    "};\n"
    "cbuffer sprite : register(b0) {\n"
    "    float4 shift;\n"
    "    float4 tint;\n"
    "};\n"
    "Texture2D source : register(t0);\n"
    "SamplerState sampling : register(s0);\n"
    "vertex vs_shifted(float3 position : POSITION, float2 texture_at : TEXCOORD0,\n"
    "                  float4 color : COLOR0) {\n"
    "    vertex result;\n"
    "    result.position = float4(position.xy + shift.xy, position.z, 1.0);\n"
    "    result.texture_at = texture_at;\n"
    "    result.color = color * tint;\n"
    "    return result;\n"
    "}\n"
    "float4 ps_cut(vertex input) : SV_TARGET {\n"
    "    float4 color = source.Sample(sampling, input.texture_at) * input.color;\n"
    "    clip(color.a - 0.5);\n"
    "    return color;\n"
    "}\n";

struct options {
    bool warp;
    bool wrong_color;
    unsigned rows;
};

// What all rows use.
struct draws {
    struct pp_test_run *run;
    struct pp_quads_gpu gpu;
    ID3D11VertexShader *vertex_shader;
    ID3D11InputLayout *layout;
    // The same layout with the color bytes read as B8G8R8A8.
    ID3D11InputLayout *layout_swapped;
    ID3D11PixelShader *color_shader;
    ID3D11PixelShader *textured_shader;
    ID3D11VertexShader *shifted_shader;
    ID3D11PixelShader *cut_shader;
    ID3D11SamplerState *point;
    ID3D11Buffer *quad;
    struct pp_quads_texture screen;
    // The size of the bound target, which places a quad.
    unsigned width;
    unsigned height;
    bool wrong_color;
    const char *row;
    unsigned printed;
};

// A picture read back, four bytes a pixel, of no more than the main target.
struct picture {
    unsigned width;
    unsigned height;
    bool blue_first;
    uint8_t pixels[(size_t)SIDE * SIDE * PP_QUADS_PIXEL_BYTES];
};

// ---- Comparing ------------------------------------------------------------------------------

static bool succeeded(struct draws *draws, const char *call, HRESULT result) {
    return pp_quads_succeeded(draws->run, &draws->gpu, call, result);
}

// Reads back a texture of the main target's size or smaller.
static bool read_picture(struct draws *draws, ID3D11Texture2D *texture, struct picture *picture) {
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(texture, &description);
    picture->width = description.Width;
    picture->height = description.Height;
    picture->blue_first = (description.Format == DXGI_FORMAT_B8G8R8A8_UNORM) != 0;
    memset(picture->pixels, 0, sizeof picture->pixels);
    if (description.Width > SIDE || description.Height > SIDE) {
        return pp_test_check(draws->run, false, "a picture is no larger than the main target");
    }
    return pp_quads_read(draws->run, &draws->gpu, texture, picture->pixels);
}

static struct pp_quads_color pixel_at(const struct picture *picture, unsigned x, unsigned y) {
    const uint8_t *bytes =
        picture->pixels + ((((size_t)y * picture->width) + x) * PP_QUADS_PIXEL_BYTES);
    if (picture->blue_first) {
        return (struct pp_quads_color){bytes[2], bytes[1], bytes[0], bytes[3]};
    }
    return (struct pp_quads_color){bytes[0], bytes[1], bytes[2], bytes[3]};
}

static bool near_value(unsigned is, unsigned wanted, unsigned tolerance) {
    return (is <= wanted + tolerance && wanted <= is + tolerance) != 0;
}

// Checks one pixel, and names the row's part, the pixel, what it is and what it should be.
static void expect(struct draws *draws, const struct picture *picture, unsigned x, unsigned y,
                   struct pp_quads_color wanted, unsigned tolerance, const char *part) {
    const struct pp_quads_color is = pixel_at(picture, x, y);
    if (near_value(is.red, wanted.red, tolerance) &&
        near_value(is.green, wanted.green, tolerance) &&
        near_value(is.blue, wanted.blue, tolerance) &&
        near_value(is.alpha, wanted.alpha, tolerance)) {
        return;
    }
    if (draws->printed >= PRINTED_FAILURES_MAX) {
        draws->run->failures++;
        return;
    }
    draws->printed++;
    char what[256];
    (void)snprintf(what, sizeof what,
                   "%s: %s: pixel (%u, %u) is %u %u %u %u, not %u %u %u %u within %u", draws->row,
                   part, x, y, (unsigned)is.red, (unsigned)is.green, (unsigned)is.blue,
                   (unsigned)is.alpha, (unsigned)wanted.red, (unsigned)wanted.green,
                   (unsigned)wanted.blue, (unsigned)wanted.alpha, tolerance);
    (void)pp_test_check(draws->run, false, what);
}

// ---- Drawing --------------------------------------------------------------------------------

static struct pp_quads_rect rect(unsigned left, unsigned top, unsigned right, unsigned bottom) {
    return (struct pp_quads_rect){(float)left, (float)top, (float)right, (float)bottom};
}

// The whole of a texture.
static const struct pp_quads_rect whole = {0.0F, 0.0F, 1.0F, 1.0F};

// A cell of the main target, counted row after row.
static struct pp_quads_rect cell(unsigned index) {
    const unsigned left = (index % CELLS_ACROSS) * CELL;
    const unsigned top = (index / CELLS_ACROSS) * CELL;
    return rect(left, top, left + CELL, top + CELL);
}

// For --wrong-color: the first color that goes into a draw has half its green and alpha.
static struct pp_quads_color planted_color(struct draws *draws, struct pp_quads_color color) {
    if (draws->wrong_color) {
        draws->wrong_color = false;
        color.green = (uint8_t)(color.green / 2U);
        color.alpha = (uint8_t)(color.alpha / 2U);
    }
    return color;
}

// Writes vertices into a dynamic buffer, over what it holds.
static bool fill_buffer(struct draws *draws, ID3D11Buffer *buffer, const void *data, size_t bytes) {
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (!succeeded(draws, "ID3D11DeviceContext::Map",
                   ID3D11DeviceContext_Map(draws->gpu.context, (ID3D11Resource *)buffer, 0U,
                                           D3D11_MAP_WRITE_DISCARD, 0U, &mapped))) {
        return false;
    }
    memcpy(mapped.pData, data, bytes);
    ID3D11DeviceContext_Unmap(draws->gpu.context, (ID3D11Resource *)buffer, 0U);
    return true;
}

// Binds the vertex buffer of single quads, from its start.
static void bind_quad_buffer(struct draws *draws) {
    const UINT stride = sizeof(struct pp_quads_vertex);
    const UINT offset = 0U;
    ID3D11DeviceContext_IASetVertexBuffers(draws->gpu.context, 0U, 1U, &draws->quad, &stride,
                                           &offset);
}

// Draws one quad as a triangle list with what is bound, at the depth z.
static void draw_at(struct draws *draws, struct pp_quads_rect place, struct pp_quads_rect texture,
                    float z, struct pp_quads_color color) {
    struct pp_quads_vertex vertices[PP_QUADS_LIST_VERTICES];
    pp_quads_triangles(vertices, draws->width, draws->height, place, texture, z,
                       planted_color(draws, color));
    if (fill_buffer(draws, draws->quad, vertices, sizeof vertices)) {
        bind_quad_buffer(draws);
        ID3D11DeviceContext_Draw(draws->gpu.context, PP_QUADS_LIST_VERTICES, 0U);
    }
}

static void draw(struct draws *draws, struct pp_quads_rect place, struct pp_quads_rect texture,
                 struct pp_quads_color color) {
    draw_at(draws, place, texture, 0.0F, color);
}

// A quad of one color, without a texture.
static void draw_color(struct draws *draws, struct pp_quads_rect place,
                       struct pp_quads_color color) {
    ID3D11DeviceContext_PSSetShader(draws->gpu.context, draws->color_shader, NULL, 0U);
    draw(draws, place, whole, color);
}

// A quad with a texture, its texel times the color.
static void draw_texture(struct draws *draws, ID3D11ShaderResourceView *view,
                         struct pp_quads_rect place, struct pp_quads_rect texture,
                         struct pp_quads_color color) {
    ID3D11DeviceContext_PSSetShader(draws->gpu.context, draws->textured_shader, NULL, 0U);
    ID3D11DeviceContext_PSSetShaderResources(draws->gpu.context, 0U, 1U, &view);
    draw(draws, place, texture, color);
}

static void unbind_texture(struct draws *draws) {
    ID3D11ShaderResourceView *none = NULL;
    ID3D11DeviceContext_PSSetShaderResources(draws->gpu.context, 0U, 1U, &none);
}

// Makes a view the target and the viewport all of it.
static void bind_target(struct draws *draws, ID3D11RenderTargetView *target,
                        ID3D11DepthStencilView *depth, unsigned width, unsigned height) {
    unbind_texture(draws);
    ID3D11DeviceContext_OMSetRenderTargets(draws->gpu.context, 1U, &target, depth);
    const D3D11_VIEWPORT viewport = {
        .Width = (float)width,
        .Height = (float)height,
        .MaxDepth = 1.0F,
    };
    ID3D11DeviceContext_RSSetViewports(draws->gpu.context, 1U, &viewport);
    draws->width = width;
    draws->height = height;
}

static void clear(struct draws *draws, ID3D11RenderTargetView *target,
                  struct pp_quads_color color) {
    const float values[4] = {
        (float)color.red / 255.0F,
        (float)color.green / 255.0F,
        (float)color.blue / 255.0F,
        (float)color.alpha / 255.0F,
    };
    ID3D11DeviceContext_ClearRenderTargetView(draws->gpu.context, target, values);
}

static void bind_screen(struct draws *draws) {
    bind_target(draws, draws->screen.target, NULL, SIDE, SIDE);
}

// Sets the state that every row starts from: the shared shaders, a point sampler that clamps and
// the main target, cleared.
static void start_state(struct draws *draws) {
    ID3D11DeviceContext *context = draws->gpu.context;
    ID3D11DeviceContext_ClearState(context);
    ID3D11DeviceContext_IASetInputLayout(context, draws->layout);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ID3D11DeviceContext_VSSetShader(context, draws->vertex_shader, NULL, 0U);
    ID3D11DeviceContext_PSSetShader(context, draws->textured_shader, NULL, 0U);
    ID3D11DeviceContext_PSSetSamplers(context, 0U, 1U, &draws->point);
    bind_screen(draws);
    clear(draws, draws->screen.target, background);
}

// A sampler with one address mode on every axis, whose mip level lies between the two.
static ID3D11SamplerState *create_sampler(struct draws *draws, D3D11_FILTER filter,
                                          D3D11_TEXTURE_ADDRESS_MODE mode, float min_level,
                                          float max_level) {
    const D3D11_SAMPLER_DESC description = {
        .Filter = filter,
        .AddressU = mode,
        .AddressV = mode,
        .AddressW = mode,
        .MaxAnisotropy = 1U,
        .ComparisonFunc = D3D11_COMPARISON_NEVER,
        .MinLOD = min_level,
        .MaxLOD = max_level,
    };
    ID3D11SamplerState *sampler = NULL;
    (void)succeeded(draws, "ID3D11Device::CreateSamplerState",
                    ID3D11Device_CreateSamplerState(draws->gpu.device, &description, &sampler));
    return sampler;
}

// Binds a sampler made for one part, and releases it: the context keeps it.
static void use_sampler(struct draws *draws, D3D11_FILTER filter, D3D11_TEXTURE_ADDRESS_MODE mode,
                        float min_level, float max_level) {
    ID3D11SamplerState *sampler = create_sampler(draws, filter, mode, min_level, max_level);
    ID3D11DeviceContext_PSSetSamplers(draws->gpu.context, 0U, 1U, &sampler);
    PP_QUADS_RELEASE(sampler);
}

static void use_point_sampler(struct draws *draws) {
    ID3D11DeviceContext_PSSetSamplers(draws->gpu.context, 0U, 1U, &draws->point);
}

// ---- textures -------------------------------------------------------------------------------

// The sixteen texels of the 4 x 4 texture: red and green name the column and the row.
static struct pp_quads_color grid_color(unsigned x, unsigned y) {
    return (struct pp_quads_color){
        (uint8_t)(40U + (60U * x)),
        (uint8_t)(25U + (55U * y)),
        (uint8_t)(11U + (13U * x) + (17U * y)),
        255U,
    };
}

// The 4 x 4 texture, in R8G8B8A8 or B8G8R8A8.
static bool create_grid(struct draws *draws, DXGI_FORMAT format, struct pp_quads_texture *texture) {
    struct pp_quads_color texels[4][4];
    for (unsigned y = 0U; y < 4U; y++) {
        for (unsigned x = 0U; x < 4U; x++) {
            struct pp_quads_color color = grid_color(x, y);
            if (format == DXGI_FORMAT_B8G8R8A8_UNORM) {
                const uint8_t red = color.red;
                color.red = color.blue;
                color.blue = red;
            }
            texels[y][x] = color;
        }
    }
    return pp_quads_texture_from(draws->run, &draws->gpu, 4U, 4U, format, texels,
                                 4U * PP_QUADS_PIXEL_BYTES, texture);
}

// The quad of 32 x 32 pixels in the middle: each texel is 8 pixels, and two of them are read, one
// near each of two opposite corners. Outside of the quad the clear color stays.
static void expect_grid(struct draws *draws, const struct picture *picture, const char *part) {
    for (unsigned y = 0U; y < 4U; y++) {
        for (unsigned x = 0U; x < 4U; x++) {
            const struct pp_quads_color wanted = grid_color(x, y);
            expect(draws, picture, 17U + (8U * x), 17U + (8U * y), wanted, EXACT, part);
            expect(draws, picture, 22U + (8U * x), 22U + (8U * y), wanted, EXACT, part);
        }
    }
    expect(draws, picture, 16U, 16U, grid_color(0U, 0U), EXACT, part);
    expect(draws, picture, 47U, 47U, grid_color(3U, 3U), EXACT, part);
    expect(draws, picture, 15U, 32U, background, EXACT, part);
    expect(draws, picture, 48U, 32U, background, EXACT, part);
    expect(draws, picture, 32U, 15U, background, EXACT, part);
    expect(draws, picture, 32U, 48U, background, EXACT, part);
    expect(draws, picture, 0U, 0U, background, EXACT, part);
    expect(draws, picture, 63U, 63U, background, EXACT, part);
}

// The grid from a texture of one byte order into a target of one.
static void grid_in_formats(struct draws *draws, DXGI_FORMAT texture_format,
                            DXGI_FORMAT target_format, const char *part) {
    struct pp_quads_texture grid = {NULL, NULL, NULL};
    struct pp_quads_texture target = {NULL, NULL, NULL};
    struct picture picture;
    if (create_grid(draws, texture_format, &grid) &&
        pp_quads_target(draws->run, &draws->gpu, SIDE, SIDE, target_format, &target)) {
        bind_target(draws, target.target, NULL, SIDE, SIDE);
        clear(draws, target.target, background);
        draw_texture(draws, grid.view, rect(16U, 16U, 48U, 48U), whole, white);
        if (read_picture(draws, target.texture, &picture)) {
            expect_grid(draws, &picture, part);
        }
    }
    bind_screen(draws);
    pp_quads_release_texture(&target);
    pp_quads_release_texture(&grid);
}

// A texel times a color, with 8 bits for each.
static uint8_t tinted(uint8_t texel, uint8_t tint) {
    return (uint8_t)((((unsigned)texel * tint) + 127U) / 255U);
}

// The grid times a vertex color that the input layout reads in the given byte order.
static void grid_tinted(struct draws *draws, ID3D11InputLayout *layout,
                        struct pp_quads_color read_as, const char *part) {
    const struct pp_quads_color bytes = {255U, 128U, 0U, 255U};
    struct pp_quads_texture grid = {NULL, NULL, NULL};
    struct picture picture;
    if (create_grid(draws, DXGI_FORMAT_R8G8B8A8_UNORM, &grid)) {
        clear(draws, draws->screen.target, background);
        ID3D11DeviceContext_IASetInputLayout(draws->gpu.context, layout);
        draw_texture(draws, grid.view, rect(16U, 16U, 48U, 48U), whole, bytes);
        if (read_picture(draws, draws->screen.texture, &picture)) {
            for (unsigned index = 0U; index < 16U; index++) {
                const struct pp_quads_color texel = grid_color(index % 4U, index / 4U);
                const struct pp_quads_color wanted = {
                    tinted(texel.red, read_as.red),
                    tinted(texel.green, read_as.green),
                    tinted(texel.blue, read_as.blue),
                    tinted(texel.alpha, read_as.alpha),
                };
                expect(draws, &picture, 19U + (8U * (index % 4U)), 19U + (8U * (index / 4U)),
                       wanted, ROUNDED, part);
            }
        }
    }
    ID3D11DeviceContext_IASetInputLayout(draws->gpu.context, draws->layout);
    unbind_texture(draws);
    pp_quads_release_texture(&grid);
}

// Which texel of 4 the address mode picks for the texel number at, from 0 to 7.
static unsigned addressed(D3D11_TEXTURE_ADDRESS_MODE mode, unsigned at) {
    if (mode == D3D11_TEXTURE_ADDRESS_WRAP) {
        return at % 4U;
    }
    if (mode == D3D11_TEXTURE_ADDRESS_MIRROR) {
        return at < 4U ? at : 7U - at;
    }
    return at < 4U ? at : 3U;
}

// Coordinates from 0 to 2 over 32 pixels: 8 texels of 4 pixels across and down.
static void address_mode(struct draws *draws, D3D11_TEXTURE_ADDRESS_MODE mode, const char *part) {
    struct pp_quads_texture grid = {NULL, NULL, NULL};
    struct picture picture;
    if (create_grid(draws, DXGI_FORMAT_R8G8B8A8_UNORM, &grid)) {
        clear(draws, draws->screen.target, background);
        use_sampler(draws, D3D11_FILTER_MIN_MAG_MIP_POINT, mode, 0.0F, 0.0F);
        draw_texture(draws, grid.view, rect(16U, 16U, 48U, 48U),
                     (struct pp_quads_rect){0.0F, 0.0F, 2.0F, 2.0F}, white);
        if (read_picture(draws, draws->screen.texture, &picture)) {
            for (unsigned index = 0U; index < 64U; index++) {
                const unsigned x = index % 8U;
                const unsigned y = index / 8U;
                expect(draws, &picture, 18U + (4U * x), 18U + (4U * y),
                       grid_color(addressed(mode, x), addressed(mode, y)), EXACT, part);
            }
        }
    }
    use_point_sampler(draws);
    unbind_texture(draws);
    pp_quads_release_texture(&grid);
}

// The colors of the quads of the topology part.
static const struct pp_quads_color topology_colors[4] = {
    {230U, 120U, 20U, 255U},
    {30U, 180U, 90U, 255U},
    {90U, 20U, 210U, 255U},
    {240U, 200U, 40U, 255U},
};

// Four quads, two as lists and two as strips. A draw with a start vertex must leave the first of
// each pair out. Both triangles of a quad are read.
static void topologies(struct draws *draws) {
    struct pp_quads_vertex vertices[(2U * PP_QUADS_LIST_VERTICES) + (2U * PP_QUADS_STRIP_VERTICES)];
    pp_quads_triangles(vertices, SIDE, SIDE, rect(0U, 0U, 16U, 16U), whole, 0.0F,
                       topology_colors[0]);
    pp_quads_triangles(vertices + PP_QUADS_LIST_VERTICES, SIDE, SIDE, rect(32U, 0U, 48U, 16U),
                       whole, 0.0F, planted_color(draws, topology_colors[1]));
    struct pp_quads_vertex *strips = vertices + ((size_t)2U * PP_QUADS_LIST_VERTICES);
    pp_quads_corners(strips, SIDE, SIDE, rect(0U, 32U, 16U, 48U), whole, 0.0F, topology_colors[2]);
    pp_quads_corners(strips + PP_QUADS_STRIP_VERTICES, SIDE, SIDE, rect(32U, 32U, 48U, 48U), whole,
                     0.0F, topology_colors[3]);
    ID3D11Buffer *buffer = pp_quads_buffer(draws->run, &draws->gpu, D3D11_USAGE_IMMUTABLE,
                                           D3D11_BIND_VERTEX_BUFFER, sizeof vertices, vertices);
    if (buffer == NULL) {
        return;
    }
    ID3D11DeviceContext *context = draws->gpu.context;
    const UINT stride = sizeof vertices[0];
    const UINT offset = 0U;
    clear(draws, draws->screen.target, background);
    ID3D11DeviceContext_PSSetShader(context, draws->color_shader, NULL, 0U);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &buffer, &stride, &offset);
    ID3D11DeviceContext_Draw(context, PP_QUADS_LIST_VERTICES, PP_QUADS_LIST_VERTICES);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
    ID3D11DeviceContext_Draw(context, PP_QUADS_STRIP_VERTICES,
                             (2U * PP_QUADS_LIST_VERTICES) + PP_QUADS_STRIP_VERTICES);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    struct picture picture;
    if (read_picture(draws, draws->screen.texture, &picture)) {
        expect(draws, &picture, 34U, 2U, topology_colors[1], EXACT, "list from a start vertex");
        expect(draws, &picture, 45U, 13U, topology_colors[1], EXACT, "list from a start vertex");
        expect(draws, &picture, 8U, 8U, background, EXACT, "list from a start vertex, left out");
        expect(draws, &picture, 34U, 34U, topology_colors[3], EXACT, "strip from a start vertex");
        expect(draws, &picture, 45U, 45U, topology_colors[3], EXACT, "strip from a start vertex");
        expect(draws, &picture, 8U, 40U, background, EXACT, "strip from a start vertex, left out");
    }
    PP_QUADS_RELEASE(buffer);
}

static void row_textures(struct draws *draws) {
    grid_in_formats(draws, DXGI_FORMAT_R8G8B8A8_UNORM, DXGI_FORMAT_R8G8B8A8_UNORM,
                    "R8G8B8A8 into R8G8B8A8");
    grid_in_formats(draws, DXGI_FORMAT_B8G8R8A8_UNORM, DXGI_FORMAT_R8G8B8A8_UNORM,
                    "B8G8R8A8 into R8G8B8A8");
    grid_in_formats(draws, DXGI_FORMAT_R8G8B8A8_UNORM, DXGI_FORMAT_B8G8R8A8_UNORM,
                    "R8G8B8A8 into B8G8R8A8");
    grid_in_formats(draws, DXGI_FORMAT_B8G8R8A8_UNORM, DXGI_FORMAT_B8G8R8A8_UNORM,
                    "B8G8R8A8 into B8G8R8A8");
    grid_tinted(draws, draws->layout, (struct pp_quads_color){255U, 128U, 0U, 255U},
                "tint of an R8G8B8A8 vertex color");
    grid_tinted(draws, draws->layout_swapped, (struct pp_quads_color){0U, 128U, 255U, 255U},
                "tint of a B8G8R8A8 vertex color");
    address_mode(draws, D3D11_TEXTURE_ADDRESS_WRAP, "wrap");
    address_mode(draws, D3D11_TEXTURE_ADDRESS_CLAMP, "clamp");
    address_mode(draws, D3D11_TEXTURE_ADDRESS_MIRROR, "mirror");
    topologies(draws);
}

// ---- linear ---------------------------------------------------------------------------------

// Two texels sampled with a linear filter at the middle between them, and a quarter of the way.
static void row_linear(struct draws *draws) {
    const struct pp_quads_color texels[2] = {{200U, 40U, 20U, 255U}, {40U, 160U, 240U, 255U}};
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    struct picture picture;
    if (pp_quads_texture_from(draws->run, &draws->gpu, 2U, 1U, DXGI_FORMAT_R8G8B8A8_UNORM, texels,
                              2U * PP_QUADS_PIXEL_BYTES, &texture)) {
        clear(draws, draws->screen.target, background);
        use_sampler(draws, D3D11_FILTER_MIN_MAG_MIP_LINEAR, D3D11_TEXTURE_ADDRESS_CLAMP, 0.0F,
                    0.0F);
        const struct pp_quads_rect middle = {0.5F, 0.5F, 0.5F, 0.5F};
        const struct pp_quads_rect quarter = {0.375F, 0.5F, 0.375F, 0.5F};
        draw_texture(draws, texture.view, cell(0U), middle, white);
        draw_texture(draws, texture.view, cell(1U), quarter, white);
        if (read_picture(draws, draws->screen.texture, &picture)) {
            expect(draws, &picture, 4U, 4U, (struct pp_quads_color){120U, 100U, 130U, 255U}, MIXED,
                   "linear, the middle");
            expect(draws, &picture, 12U, 4U, (struct pp_quads_color){160U, 70U, 75U, 255U}, MIXED,
                   "linear, a quarter");
        }
    }
    use_point_sampler(draws);
    unbind_texture(draws);
    pp_quads_release_texture(&texture);
}

// ---- formats --------------------------------------------------------------------------------

// One texel of a format, its bytes, and what sampling it into R8G8B8A8_UNORM gives.
struct format_case {
    const char *name;
    DXGI_FORMAT format;
    uint8_t bytes[8];
    unsigned size;
    struct pp_quads_color wanted;
    unsigned tolerance;
};

// R10G10B10A2 of red 800, green 300, blue 100 of 1023 and alpha 2 of 3, little endian.
#define TEXEL_10 (800U | (300U << 10U) | (100U << 20U) | (2U << 30U))
#define BYTE_OF(value, index) ((uint8_t)(((value) >> ((index) * 8U)) & 0xFFU))
#define LITTLE_16(value) BYTE_OF(value, 0U), BYTE_OF(value, 1U)

static const struct format_case format_cases[] = {
    {"A8_UNORM", DXGI_FORMAT_A8_UNORM, {150U}, 1U, {0U, 0U, 0U, 150U}, EXACT},
    {"R8_UNORM", DXGI_FORMAT_R8_UNORM, {200U}, 1U, {200U, 0U, 0U, 255U}, EXACT},
    {"R8G8_UNORM", DXGI_FORMAT_R8G8_UNORM, {180U, 70U}, 2U, {180U, 70U, 0U, 255U}, EXACT},
    {
        "R10G10B10A2_UNORM",
        DXGI_FORMAT_R10G10B10A2_UNORM,
        {
            BYTE_OF(TEXEL_10, 0U),
            BYTE_OF(TEXEL_10, 1U),
            BYTE_OF(TEXEL_10, 2U),
            BYTE_OF(TEXEL_10, 3U),
        },
        4U,
        {199U, 75U, 25U, 170U},
        ROUNDED,
    },
    {
        "R16G16B16A16_FLOAT",
        DXGI_FORMAT_R16G16B16A16_FLOAT,
        {
            LITTLE_16(HALF_THREE_QUARTERS),
            LITTLE_16(HALF_ONE_QUARTER),
            LITTLE_16(HALF_ONE_EIGHTH),
            LITTLE_16(HALF_ONE_HALF),
        },
        8U,
        {191U, 64U, 32U, 128U},
        ROUNDED,
    },
    {
        "B8G8R8X8_UNORM",
        DXGI_FORMAT_B8G8R8X8_UNORM,
        {30U, 90U, 210U, 77U},
        4U,
        {210U, 90U, 30U, 255U},
        EXACT,
    },
    // The stored 188, 128 and 64 are 128, 55 and 13 in linear light; alpha is not converted.
    {
        "R8G8B8A8_UNORM_SRGB",
        DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
        {188U, 128U, 64U, 100U},
        4U,
        {128U, 55U, 13U, 100U},
        ROUNDED,
    },
};

#define FORMAT_CASES (sizeof format_cases / sizeof format_cases[0])

// The other way: a draw of these values into an sRGB target stores the encoded ones.
static void draw_into_srgb(struct draws *draws) {
    const struct pp_quads_color linear = {128U, 55U, 13U, 100U};
    const struct pp_quads_color stored = {188U, 128U, 64U, 100U};
    struct pp_quads_texture target = {NULL, NULL, NULL};
    struct picture picture;
    if (pp_quads_target(draws->run, &draws->gpu, CELL, CELL, DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
                        &target)) {
        bind_target(draws, target.target, NULL, CELL, CELL);
        draw_color(draws, rect(0U, 0U, CELL, CELL), linear);
        if (read_picture(draws, target.texture, &picture)) {
            expect(draws, &picture, 4U, 4U, stored, ROUNDED, "a draw into R8G8B8A8_UNORM_SRGB");
        }
    }
    bind_screen(draws);
    pp_quads_release_texture(&target);
}

static void row_formats(struct draws *draws) {
    struct pp_quads_texture textures[FORMAT_CASES] = {{NULL, NULL, NULL}};
    for (unsigned index = 0U; index < FORMAT_CASES; index++) {
        const struct format_case *format = &format_cases[index];
        if (pp_quads_texture_from(draws->run, &draws->gpu, 1U, 1U, format->format, format->bytes,
                                  format->size, &textures[index])) {
            draw_texture(draws, textures[index].view, cell(index), whole, white);
        }
    }
    struct picture picture;
    if (read_picture(draws, draws->screen.texture, &picture)) {
        for (unsigned index = 0U; index < FORMAT_CASES; index++) {
            expect(draws, &picture, (index * CELL) + 4U, 4U, format_cases[index].wanted,
                   format_cases[index].tolerance, format_cases[index].name);
        }
    }
    unbind_texture(draws);
    for (unsigned index = 0U; index < FORMAT_CASES; index++) {
        pp_quads_release_texture(&textures[index]);
    }
    draw_into_srgb(draws);
}

// ---- blending -------------------------------------------------------------------------------

// The color that the target holds before each draw of the row.
static const struct pp_quads_color destination = {60U, 180U, 120U, 200U};

// One draw over the destination with one blend state.
struct blend_case {
    const char *name;
    D3D11_BLEND source;
    D3D11_BLEND target;
    D3D11_BLEND_OP operation;
    D3D11_BLEND source_alpha;
    D3D11_BLEND target_alpha;
    D3D11_BLEND_OP alpha_operation;
    struct pp_quads_color color;
    struct pp_quads_color wanted;
    unsigned tolerance;
    bool enabled;
    UINT8 mask;
};

#define ALL_CHANNELS ((UINT8)D3D11_COLOR_WRITE_ENABLE_ALL)
#define RED_AND_BLUE                                                                               \
    ((UINT8)((unsigned)D3D11_COLOR_WRITE_ENABLE_RED | (unsigned)D3D11_COLOR_WRITE_ENABLE_BLUE))

static const struct blend_case blend_cases[] = {
    {
        "alpha",
        D3D11_BLEND_SRC_ALPHA,
        D3D11_BLEND_INV_SRC_ALPHA,
        D3D11_BLEND_OP_ADD,
        D3D11_BLEND_ONE,
        D3D11_BLEND_INV_SRC_ALPHA,
        D3D11_BLEND_OP_ADD,
        {220U, 80U, 30U, 102U},
        {124U, 140U, 84U, 222U},
        MIXED,
        true,
        ALL_CHANNELS,
    },
    {
        "premultiplied",
        D3D11_BLEND_ONE,
        D3D11_BLEND_INV_SRC_ALPHA,
        D3D11_BLEND_OP_ADD,
        D3D11_BLEND_ONE,
        D3D11_BLEND_INV_SRC_ALPHA,
        D3D11_BLEND_OP_ADD,
        {110U, 80U, 30U, 102U},
        {146U, 188U, 102U, 222U},
        MIXED,
        true,
        ALL_CHANNELS,
    },
    {
        "additive below the limit",
        D3D11_BLEND_SRC_ALPHA,
        D3D11_BLEND_ONE,
        D3D11_BLEND_OP_ADD,
        D3D11_BLEND_ONE,
        D3D11_BLEND_ONE,
        D3D11_BLEND_OP_ADD,
        {110U, 80U, 30U, 102U},
        {104U, 212U, 132U, 255U},
        MIXED,
        true,
        ALL_CHANNELS,
    },
    {
        "additive above the limit",
        D3D11_BLEND_SRC_ALPHA,
        D3D11_BLEND_ONE,
        D3D11_BLEND_OP_ADD,
        D3D11_BLEND_ZERO,
        D3D11_BLEND_ONE,
        D3D11_BLEND_OP_ADD,
        {250U, 200U, 30U, 255U},
        {255U, 255U, 150U, 200U},
        MIXED,
        true,
        ALL_CHANNELS,
    },
    {
        "multiply",
        D3D11_BLEND_DEST_COLOR,
        D3D11_BLEND_ZERO,
        D3D11_BLEND_OP_ADD,
        D3D11_BLEND_ONE,
        D3D11_BLEND_ZERO,
        D3D11_BLEND_OP_ADD,
        {220U, 80U, 30U, 102U},
        {52U, 56U, 14U, 102U},
        MIXED,
        true,
        ALL_CHANNELS,
    },
    // The factor is 0.2, 0.6, 0.8 and 1.
    {
        "blend factor",
        D3D11_BLEND_BLEND_FACTOR,
        D3D11_BLEND_INV_BLEND_FACTOR,
        D3D11_BLEND_OP_ADD,
        D3D11_BLEND_ONE,
        D3D11_BLEND_ZERO,
        D3D11_BLEND_OP_ADD,
        {220U, 80U, 30U, 102U},
        {92U, 120U, 48U, 102U},
        MIXED,
        true,
        ALL_CHANNELS,
    },
    {
        "an alpha equation of its own",
        D3D11_BLEND_SRC_ALPHA,
        D3D11_BLEND_INV_SRC_ALPHA,
        D3D11_BLEND_OP_ADD,
        D3D11_BLEND_ONE,
        D3D11_BLEND_ONE,
        D3D11_BLEND_OP_REV_SUBTRACT,
        {110U, 80U, 30U, 102U},
        {80U, 140U, 84U, 98U},
        MIXED,
        true,
        ALL_CHANNELS,
    },
    {
        "a write mask of red and blue",
        D3D11_BLEND_ONE,
        D3D11_BLEND_ZERO,
        D3D11_BLEND_OP_ADD,
        D3D11_BLEND_ONE,
        D3D11_BLEND_ZERO,
        D3D11_BLEND_OP_ADD,
        {220U, 80U, 30U, 102U},
        {220U, 180U, 30U, 200U},
        EXACT,
        false,
        RED_AND_BLUE,
    },
    {
        "blending on before it goes off",
        D3D11_BLEND_ONE,
        D3D11_BLEND_ONE,
        D3D11_BLEND_OP_ADD,
        D3D11_BLEND_ONE,
        D3D11_BLEND_ONE,
        D3D11_BLEND_OP_ADD,
        {20U, 30U, 40U, 10U},
        {80U, 210U, 160U, 210U},
        MIXED,
        true,
        ALL_CHANNELS,
    },
    {
        "blending off after it was on",
        D3D11_BLEND_ONE,
        D3D11_BLEND_ONE,
        D3D11_BLEND_OP_ADD,
        D3D11_BLEND_ONE,
        D3D11_BLEND_ONE,
        D3D11_BLEND_OP_ADD,
        {220U, 80U, 30U, 102U},
        {220U, 80U, 30U, 102U},
        EXACT,
        false,
        ALL_CHANNELS,
    },
};

#define BLEND_CASES (sizeof blend_cases / sizeof blend_cases[0])

// Draws the case's quad into its cell with its blend state.
static void blend(struct draws *draws, const struct blend_case *each, unsigned index) {
    D3D11_BLEND_DESC description = {0};
    description.RenderTarget[0] = (D3D11_RENDER_TARGET_BLEND_DESC){
        .BlendEnable = each->enabled ? TRUE : FALSE,
        .SrcBlend = each->source,
        .DestBlend = each->target,
        .BlendOp = each->operation,
        .SrcBlendAlpha = each->source_alpha,
        .DestBlendAlpha = each->target_alpha,
        .BlendOpAlpha = each->alpha_operation,
        .RenderTargetWriteMask = each->mask,
    };
    ID3D11BlendState *state = NULL;
    if (!succeeded(draws, "ID3D11Device::CreateBlendState",
                   ID3D11Device_CreateBlendState(draws->gpu.device, &description, &state))) {
        return;
    }
    const float factor[4] = {0.2F, 0.6F, 0.8F, 1.0F};
    ID3D11DeviceContext_OMSetBlendState(draws->gpu.context, state, factor, 0xFFFFFFFFU);
    draw_color(draws, cell(index), each->color);
    PP_QUADS_RELEASE(state);
}

// Texels of alpha 127 and 128, on either side of one half: clip drops the first.
static void cut_by_alpha(struct draws *draws) {
    const struct pp_quads_color texels[2] = {{220U, 80U, 30U, 127U}, {30U, 90U, 200U, 128U}};
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    struct picture picture;
    if (pp_quads_texture_from(draws->run, &draws->gpu, 2U, 1U, DXGI_FORMAT_R8G8B8A8_UNORM, texels,
                              2U * PP_QUADS_PIXEL_BYTES, &texture)) {
        clear(draws, draws->screen.target, destination);
        ID3D11DeviceContext_PSSetShader(draws->gpu.context, draws->cut_shader, NULL, 0U);
        ID3D11DeviceContext_PSSetShaderResources(draws->gpu.context, 0U, 1U, &texture.view);
        draw(draws, rect(0U, 0U, 16U, 8U), whole, white);
        if (read_picture(draws, draws->screen.texture, &picture)) {
            expect(draws, &picture, 4U, 4U, destination, EXACT, "clip drops alpha 127");
            expect(draws, &picture, 12U, 4U, texels[1], EXACT, "clip keeps alpha 128");
        }
    }
    unbind_texture(draws);
    pp_quads_release_texture(&texture);
}

static void row_blending(struct draws *draws) {
    clear(draws, draws->screen.target, destination);
    for (unsigned index = 0U; index < BLEND_CASES; index++) {
        // The last case is drawn with the default state, which blends nothing, after the one
        // before it left blending on.
        if (index + 1U == BLEND_CASES) {
            ID3D11DeviceContext_OMSetBlendState(draws->gpu.context, NULL, NULL, 0xFFFFFFFFU);
            draw_color(draws, cell(index), blend_cases[index].color);
        } else {
            blend(draws, &blend_cases[index], index);
        }
    }
    struct picture picture;
    if (read_picture(draws, draws->screen.texture, &picture)) {
        for (unsigned index = 0U; index < BLEND_CASES; index++) {
            const struct blend_case *each = &blend_cases[index];
            expect(draws, &picture, ((index % CELLS_ACROSS) * CELL) + 4U,
                   ((index / CELLS_ACROSS) * CELL) + 4U, each->wanted, each->tolerance, each->name);
        }
    }
    cut_by_alpha(draws);
}

// ---- buffers --------------------------------------------------------------------------------

// The buffers of the row. The quad of the constant buffers covers cell 0, which the constants
// move. Index 0 of each pair is 16-bit and index 1 32-bit.
struct batch {
    ID3D11Buffer *vertices;
    ID3D11Buffer *indices[2];
    ID3D11Buffer *cell_quad;
    ID3D11Buffer *dynamic_constants;
    ID3D11Buffer *default_constants;
};

// The cell of a quad in a frame: each frame has other cells, and the quads of one are apart.
static unsigned sprite_cell(unsigned frame, unsigned sprite) {
    return (frame + (7U * sprite)) % (CELLS_ACROSS * CELLS_ACROSS);
}

// The color of a quad in a frame: red stays below blue.
static struct pp_quads_color sprite_color(unsigned frame, unsigned sprite) {
    return (struct pp_quads_color){
        (uint8_t)(20U + (((frame * 7U) + (sprite * 23U)) % 100U)),
        (uint8_t)(30U + (((frame * 3U) + (sprite * 41U)) % 200U)),
        (uint8_t)(130U + (((frame * 5U) + (sprite * 31U)) % 120U)),
        255U,
    };
}

static void release_batch(struct batch *batch) {
    PP_QUADS_RELEASE(batch->vertices);
    PP_QUADS_RELEASE(batch->indices[0]);
    PP_QUADS_RELEASE(batch->indices[1]);
    PP_QUADS_RELEASE(batch->cell_quad);
    PP_QUADS_RELEASE(batch->dynamic_constants);
    PP_QUADS_RELEASE(batch->default_constants);
}

static bool create_batch(struct draws *draws, struct batch *batch) {
    struct pp_quads_vertex corners[PP_QUADS_STRIP_VERTICES];
    pp_quads_corners(corners, SIDE, SIDE, cell(0U), whole, 0.0F, white);
    const struct pp_quads_vertex list[PP_QUADS_LIST_VERTICES] = {
        corners[0], corners[1], corners[2], corners[2], corners[1], corners[3],
    };
    struct pp_test_run *run = draws->run;
    const struct pp_quads_gpu *gpu = &draws->gpu;
    batch->vertices = pp_quads_buffer(run, gpu, D3D11_USAGE_DYNAMIC, D3D11_BIND_VERTEX_BUFFER,
                                      VERTEX_CAPACITY * sizeof(struct pp_quads_vertex), NULL);
    batch->indices[0] = pp_quads_buffer(run, gpu, D3D11_USAGE_DYNAMIC, D3D11_BIND_INDEX_BUFFER,
                                        INDEX_CAPACITY * sizeof(uint16_t), NULL);
    batch->indices[1] = pp_quads_buffer(run, gpu, D3D11_USAGE_DYNAMIC, D3D11_BIND_INDEX_BUFFER,
                                        INDEX_CAPACITY * sizeof(uint32_t), NULL);
    batch->cell_quad = pp_quads_buffer(run, gpu, D3D11_USAGE_IMMUTABLE, D3D11_BIND_VERTEX_BUFFER,
                                       sizeof list, list);
    batch->dynamic_constants =
        pp_quads_buffer(run, gpu, D3D11_USAGE_DYNAMIC, D3D11_BIND_CONSTANT_BUFFER,
                        sizeof(struct sprite_constants), NULL);
    batch->default_constants =
        pp_quads_buffer(run, gpu, D3D11_USAGE_DEFAULT, D3D11_BIND_CONSTANT_BUFFER,
                        sizeof(struct sprite_constants), NULL);
    return (batch->vertices != NULL && batch->indices[0] != NULL && batch->indices[1] != NULL &&
            batch->cell_quad != NULL && batch->dynamic_constants != NULL &&
            batch->default_constants != NULL) != 0;
}

// Writes the four vertices and six indices of a quad into its slot, behind what the buffers hold,
// or with discard into new contents. The indices count from the slot's base vertex.
static bool append_sprite(struct draws *draws, const struct batch *batch, unsigned slot,
                          bool discard, unsigned at_cell, struct pp_quads_color color) {
    static const uint8_t pattern[QUAD_INDICES] = {0U, 1U, 2U, 2U, 1U, 3U};
    const D3D11_MAP type = discard ? D3D11_MAP_WRITE_DISCARD : D3D11_MAP_WRITE_NO_OVERWRITE;
    ID3D11DeviceContext *context = draws->gpu.context;
    ID3D11Buffer *const buffers[3] = {batch->vertices, batch->indices[0], batch->indices[1]};
    D3D11_MAPPED_SUBRESOURCE mapped[3] = {{NULL, 0U, 0U}};
    for (unsigned index = 0U; index < 3U; index++) {
        if (!succeeded(draws, "ID3D11DeviceContext::Map (sprites)",
                       ID3D11DeviceContext_Map(context, (ID3D11Resource *)buffers[index], 0U, type,
                                               0U, &mapped[index]))) {
            return false;
        }
    }
    pp_quads_corners((struct pp_quads_vertex *)mapped[0].pData + BOUND_VERTICES + BASE_VERTEX +
                         ((size_t)slot * PP_QUADS_STRIP_VERTICES),
                     SIDE, SIDE, cell(at_cell), whole, 0.0F, color);
    const size_t first = BOUND_INDICES + START_INDEX + ((size_t)slot * QUAD_INDICES);
    for (unsigned index = 0U; index < QUAD_INDICES; index++) {
        ((uint16_t *)mapped[1].pData)[first + index] = pattern[index];
        ((uint32_t *)mapped[2].pData)[first + index] = pattern[index];
    }
    for (unsigned index = 0U; index < 3U; index++) {
        ID3D11DeviceContext_Unmap(context, (ID3D11Resource *)buffers[index], 0U);
    }
    return true;
}

// Draws the quad of a slot, with 16-bit or 32-bit indices, from buffers bound at an offset.
static void draw_sprite(struct draws *draws, const struct batch *batch, unsigned slot, bool wide) {
    ID3D11DeviceContext *context = draws->gpu.context;
    const UINT stride = sizeof(struct pp_quads_vertex);
    const UINT offset = BOUND_VERTICES * stride;
    const UINT index_size = (UINT)(wide ? sizeof(uint32_t) : sizeof(uint16_t));
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &batch->vertices, &stride, &offset);
    ID3D11DeviceContext_IASetIndexBuffer(context, batch->indices[wide ? 1 : 0],
                                         wide ? DXGI_FORMAT_R32_UINT : DXGI_FORMAT_R16_UINT,
                                         BOUND_INDICES * index_size);
    ID3D11DeviceContext_DrawIndexed(context, QUAD_INDICES, START_INDEX + (slot * QUAD_INDICES),
                                    (INT)(BASE_VERTEX + (slot * PP_QUADS_STRIP_VERTICES)));
}

// The sprites of one frame: two fills of the buffers, each appended to and drawn quad by quad.
static void draw_sprites(struct draws *draws, const struct batch *batch, unsigned frame) {
    ID3D11DeviceContext_VSSetShader(draws->gpu.context, draws->vertex_shader, NULL, 0U);
    ID3D11DeviceContext_PSSetShader(draws->gpu.context, draws->color_shader, NULL, 0U);
    for (unsigned sprite = 0U; sprite < SPRITES; sprite++) {
        const unsigned slot =
            sprite < SPRITES_BEFORE_DISCARD ? sprite : sprite - SPRITES_BEFORE_DISCARD;
        const struct pp_quads_color color = planted_color(draws, sprite_color(frame, sprite));
        if (!append_sprite(draws, batch, slot, slot == 0U, sprite_cell(frame, sprite), color)) {
            return;
        }
        draw_sprite(draws, batch, slot, sprite % 2U != 0U);
    }
}

// The constants that move the quad of cell 0 into a cell and give it a color.
static struct sprite_constants constants_for(unsigned at_cell, struct pp_quads_color color) {
    const float step = (2.0F * (float)CELL) / (float)SIDE;
    const unsigned column = at_cell % CELLS_ACROSS;
    const unsigned line = at_cell / CELLS_ACROSS;
    return (struct sprite_constants){
        .shift = {(float)column * step, -(float)line * step, 0.0F, 0.0F},
        .tint =
            {
                (float)color.red / 255.0F,
                (float)color.green / 255.0F,
                (float)color.blue / 255.0F,
                (float)color.alpha / 255.0F,
            },
    };
}

// The other quads of a frame: the same geometry each time, with constants that change between the
// draws, first through a dynamic buffer and then through UpdateSubresource of a default one.
static void draw_with_constants(struct draws *draws, const struct batch *batch, unsigned frame) {
    ID3D11DeviceContext *context = draws->gpu.context;
    const UINT stride = sizeof(struct pp_quads_vertex);
    const UINT offset = 0U;
    ID3D11DeviceContext_VSSetShader(context, draws->shifted_shader, NULL, 0U);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &batch->cell_quad, &stride, &offset);
    for (unsigned index = 0U; index < CONSTANT_SPRITES; index++) {
        const unsigned sprite = SPRITES + index;
        const struct sprite_constants values =
            constants_for(sprite_cell(frame, sprite), sprite_color(frame, sprite));
        if (index < CONSTANT_SPRITES / 2U) {
            if (!fill_buffer(draws, batch->dynamic_constants, &values, sizeof values)) {
                return;
            }
            ID3D11DeviceContext_VSSetConstantBuffers(context, 0U, 1U, &batch->dynamic_constants);
        } else {
            ID3D11DeviceContext_UpdateSubresource(
                context, (ID3D11Resource *)batch->default_constants, 0U, NULL, &values, 0U, 0U);
            ID3D11DeviceContext_VSSetConstantBuffers(context, 0U, 1U, &batch->default_constants);
        }
        ID3D11DeviceContext_Draw(context, PP_QUADS_LIST_VERTICES, 0U);
    }
}

// What a quad of a frame shows the row to do.
static const char *sprite_kind(unsigned sprite) {
    if (sprite < SPRITES_BEFORE_DISCARD) {
        return "a sprite before the second discard";
    }
    if (sprite < SPRITES) {
        return "a sprite after the second discard";
    }
    if (sprite < SPRITES + (CONSTANT_SPRITES / 2U)) {
        return "a quad with dynamic constants";
    }
    return "a quad with updated constants";
}

// Every cell of the frame's picture: a quad's color in its cell, the clear color elsewhere.
static void expect_frame(struct draws *draws, unsigned frame) {
    struct picture picture;
    if (!read_picture(draws, draws->screen.texture, &picture)) {
        return;
    }
    for (unsigned at = 0U; at < CELLS_ACROSS * CELLS_ACROSS; at++) {
        struct pp_quads_color wanted = background;
        const char *kind = "no quad";
        for (unsigned sprite = 0U; sprite < SPRITES + CONSTANT_SPRITES; sprite++) {
            if (sprite_cell(frame, sprite) == at) {
                wanted = sprite_color(frame, sprite);
                kind = sprite_kind(sprite);
            }
        }
        char part[96];
        (void)snprintf(part, sizeof part, "frame %u, %s", frame, kind);
        const unsigned left = (at % CELLS_ACROSS) * CELL;
        const unsigned top = (at / CELLS_ACROSS) * CELL;
        expect(draws, &picture, left + 1U, top + 1U, wanted, EXACT, part);
        expect(draws, &picture, left + 6U, top + 6U, wanted, EXACT, part);
    }
}

// The frames follow each other without a wait; only a few are read back.
static void row_buffers(struct draws *draws) {
    struct batch batch = {NULL, {NULL, NULL}, NULL, NULL, NULL};
    if (create_batch(draws, &batch)) {
        const unsigned before = draws->run->failures;
        for (unsigned frame = 0U; frame < FRAMES && draws->run->failures == before; frame++) {
            clear(draws, draws->screen.target, background);
            draw_sprites(draws, &batch, frame);
            draw_with_constants(draws, &batch, frame);
            if (frame == 0U || frame == 40U || frame == 41U || frame == 80U ||
                frame + 1U == FRAMES) {
                expect_frame(draws, frame);
            }
            ID3D11DeviceContext_Flush(draws->gpu.context);
        }
    }
    release_batch(&batch);
}

// ---- targets --------------------------------------------------------------------------------

#define OFF_SIDE 16U

static const struct pp_quads_color first_clear = {200U, 60U, 20U, 255U};
static const struct pp_quads_color first_left = {30U, 180U, 90U, 255U};
static const struct pp_quads_color first_corner = {90U, 20U, 210U, 255U};
static const struct pp_quads_color second_clear = {10U, 120U, 220U, 255U};
static const struct pp_quads_color second_bottom = {240U, 200U, 40U, 255U};

// The first content of the drawn texture: a left half and a top right corner over a clear color.
static struct pp_quads_color first_content(unsigned x, unsigned y) {
    if (x < OFF_SIDE / 2U) {
        return first_left;
    }
    return y < OFF_SIDE / 4U ? first_corner : first_clear;
}

static void draw_first_content(struct draws *draws, const struct pp_quads_texture *off) {
    bind_target(draws, off->target, NULL, OFF_SIDE, OFF_SIDE);
    clear(draws, off->target, first_clear);
    draw_color(draws, rect(0U, 0U, 8U, 16U), first_left);
    draw_color(draws, rect(8U, 0U, 16U, 4U), first_corner);
}

// Draws into a texture, samples it, draws other content into it and samples it again. Each cell
// shows the content that the texture had at its draw.
static void sample_twice(struct draws *draws, const struct pp_quads_texture *off) {
    draw_first_content(draws, off);
    bind_screen(draws);
    clear(draws, draws->screen.target, background);
    draw_texture(draws, off->view, rect(0U, 0U, 16U, 16U), whole, white);
    bind_target(draws, off->target, NULL, OFF_SIDE, OFF_SIDE);
    clear(draws, off->target, second_clear);
    draw_color(draws, rect(0U, 8U, 16U, 16U), second_bottom);
    bind_screen(draws);
    draw_texture(draws, off->view, rect(16U, 0U, 32U, 16U), whole, white);
    unbind_texture(draws);
    struct picture picture;
    if (!read_picture(draws, draws->screen.texture, &picture)) {
        return;
    }
    for (unsigned y = 0U; y < OFF_SIDE; y++) {
        for (unsigned x = 0U; x < OFF_SIDE; x++) {
            expect(draws, &picture, x, y, first_content(x, y), EXACT, "the first content");
            expect(draws, &picture, x + 16U, y, y < 8U ? second_clear : second_bottom, EXACT,
                   "the second content");
        }
    }
}

// A clear between two draws removes the first and leaves the second.
static void clear_between_draws(struct draws *draws) {
    struct pp_quads_texture target = {NULL, NULL, NULL};
    struct picture picture;
    if (pp_quads_target(draws->run, &draws->gpu, 32U, 32U, DXGI_FORMAT_R8G8B8A8_UNORM, &target)) {
        bind_target(draws, target.target, NULL, 32U, 32U);
        clear(draws, target.target, background);
        draw_color(draws, rect(0U, 0U, 16U, 16U), first_left);
        clear(draws, target.target, second_clear);
        draw_color(draws, rect(16U, 16U, 32U, 32U), second_bottom);
        if (read_picture(draws, target.texture, &picture)) {
            expect(draws, &picture, 8U, 8U, second_clear, EXACT, "a draw before a clear");
            expect(draws, &picture, 24U, 24U, second_bottom, EXACT, "a draw after a clear");
            expect(draws, &picture, 24U, 8U, second_clear, EXACT, "the clear");
        }
    }
    bind_screen(draws);
    pp_quads_release_texture(&target);
}

// A box of the drawn texture, from (4, 2) to (12, 10), copied to (10, 16) of another one.
static void copy_a_box(struct draws *draws, const struct pp_quads_texture *off) {
    struct pp_quads_texture target = {NULL, NULL, NULL};
    struct picture picture;
    if (pp_quads_target(draws->run, &draws->gpu, 32U, 32U, DXGI_FORMAT_R8G8B8A8_UNORM, &target)) {
        draw_first_content(draws, off);
        bind_screen(draws);
        clear(draws, target.target, background);
        const D3D11_BOX box = {4U, 2U, 0U, 12U, 10U, 1U};
        ID3D11DeviceContext_CopySubresourceRegion(draws->gpu.context,
                                                  (ID3D11Resource *)target.texture, 0U, 10U, 16U,
                                                  0U, (ID3D11Resource *)off->texture, 0U, &box);
        if (read_picture(draws, target.texture, &picture)) {
            for (unsigned y = 14U; y < 26U; y++) {
                for (unsigned x = 8U; x < 20U; x++) {
                    const bool inside = (x >= 10U && x < 18U && y >= 16U && y < 24U) != 0;
                    expect(draws, &picture, x, y,
                           inside ? first_content(x - 6U, y - 14U) : background, EXACT,
                           "a box copied from a drawn texture");
                }
            }
        }
    }
    pp_quads_release_texture(&target);
}

// Draws four quarters into the first level of a texture, generates the others and samples the
// level of 2 x 2, the fourth.
static void generate_mips(struct draws *draws) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = CHAIN_SIDE,
        .Height = CHAIN_SIDE,
        .MipLevels = CHAIN_LEVELS,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = (UINT)D3D11_BIND_RENDER_TARGET | (UINT)D3D11_BIND_SHADER_RESOURCE,
        .MiscFlags = D3D11_RESOURCE_MISC_GENERATE_MIPS,
    };
    const struct pp_quads_color quarters[4] = {
        first_left,
        first_corner,
        first_clear,
        second_bottom,
    };
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    struct picture picture;
    if (pp_quads_create_texture(draws->run, &draws->gpu, &description, NULL, &texture)) {
        bind_target(draws, texture.target, NULL, CHAIN_SIDE, CHAIN_SIDE);
        for (unsigned index = 0U; index < 4U; index++) {
            const unsigned left = (index % 2U) * 8U;
            const unsigned top = (index / 2U) * 8U;
            draw_color(draws, rect(left, top, left + 8U, top + 8U), quarters[index]);
        }
        bind_screen(draws);
        ID3D11DeviceContext_GenerateMips(draws->gpu.context, texture.view);
        clear(draws, draws->screen.target, background);
        use_sampler(draws, D3D11_FILTER_MIN_MAG_MIP_POINT, D3D11_TEXTURE_ADDRESS_CLAMP, 3.0F, 3.0F);
        draw_texture(draws, texture.view, rect(0U, 0U, 16U, 16U), whole, white);
        if (read_picture(draws, draws->screen.texture, &picture)) {
            for (unsigned index = 0U; index < 4U; index++) {
                expect(draws, &picture, 4U + ((index % 2U) * 8U), 4U + ((index / 2U) * 8U),
                       quarters[index], ROUNDED, "a generated level of 2 x 2");
            }
        }
    }
    use_point_sampler(draws);
    unbind_texture(draws);
    pp_quads_release_texture(&texture);
}

static void row_targets(struct draws *draws) {
    struct pp_quads_texture off = {NULL, NULL, NULL};
    if (pp_quads_target(draws->run, &draws->gpu, OFF_SIDE, OFF_SIDE, DXGI_FORMAT_R8G8B8A8_UNORM,
                        &off)) {
        sample_twice(draws, &off);
        clear_between_draws(draws);
        copy_a_box(draws, &off);
        generate_mips(draws);
    }
    pp_quads_release_texture(&off);
}

// ---- updates --------------------------------------------------------------------------------

// The dynamic texture, whose rows are no multiple of a usual pitch.
#define DYNAMIC_WIDTH 13U
#define DYNAMIC_HEIGHT 5U

// The box that UpdateSubresource writes, and the pitch of its source in texels.
#define BOX_LEFT 4U
#define BOX_TOP 6U
#define BOX_RIGHT 11U
#define BOX_BOTTOM 12U
#define SOURCE_PITCH_TEXELS 16U

static struct pp_quads_color dynamic_color(unsigned version, unsigned x, unsigned y) {
    if (version == 0U) {
        return (struct pp_quads_color){
            (uint8_t)(10U + (9U * x)),
            (uint8_t)(20U + (40U * y)),
            (uint8_t)(240U - (5U * x)),
            255U,
        };
    }
    return (struct pp_quads_color){
        (uint8_t)(240U - (9U * x)),
        (uint8_t)(200U - (40U * y)),
        (uint8_t)(10U + (5U * x)),
        255U,
    };
}

static bool write_dynamic(struct draws *draws, ID3D11Texture2D *texture, unsigned version) {
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (!succeeded(draws, "ID3D11DeviceContext::Map (dynamic texture)",
                   ID3D11DeviceContext_Map(draws->gpu.context, (ID3D11Resource *)texture, 0U,
                                           D3D11_MAP_WRITE_DISCARD, 0U, &mapped))) {
        return false;
    }
    for (unsigned y = 0U; y < DYNAMIC_HEIGHT; y++) {
        struct pp_quads_color *row =
            (struct pp_quads_color *)((uint8_t *)mapped.pData + ((size_t)y * mapped.RowPitch));
        for (unsigned x = 0U; x < DYNAMIC_WIDTH; x++) {
            row[x] = dynamic_color(version, x, y);
        }
    }
    ID3D11DeviceContext_Unmap(draws->gpu.context, (ID3D11Resource *)texture, 0U);
    return true;
}

// A draw, a Map with WRITE_DISCARD, a draw: the first shows the old content, the second the new.
static void update_by_map(struct draws *draws) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = DYNAMIC_WIDTH,
        .Height = DYNAMIC_HEIGHT,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DYNAMIC,
        .BindFlags = D3D11_BIND_SHADER_RESOURCE,
        .CPUAccessFlags = D3D11_CPU_ACCESS_WRITE,
    };
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    struct picture picture;
    if (pp_quads_create_texture(draws->run, &draws->gpu, &description, NULL, &texture)) {
        clear(draws, draws->screen.target, background);
        for (unsigned version = 0U; version < 2U; version++) {
            if (write_dynamic(draws, texture.texture, version)) {
                draw_texture(draws, texture.view,
                             rect(0U, version * 16U, DYNAMIC_WIDTH * 2U,
                                  (version * 16U) + (DYNAMIC_HEIGHT * 2U)),
                             whole, white);
            }
        }
        if (read_picture(draws, draws->screen.texture, &picture)) {
            for (unsigned y = 0U; y < DYNAMIC_HEIGHT; y++) {
                for (unsigned x = 0U; x < DYNAMIC_WIDTH; x++) {
                    expect(draws, &picture, (x * 2U) + 1U, (y * 2U) + 1U, dynamic_color(0U, x, y),
                           EXACT, "a dynamic texture before its second Map");
                    expect(draws, &picture, (x * 2U) + 1U, (y * 2U) + 17U, dynamic_color(1U, x, y),
                           EXACT, "a dynamic texture after its second Map");
                }
            }
        }
    }
    unbind_texture(draws);
    pp_quads_release_texture(&texture);
}

static struct pp_quads_color old_texel(unsigned x, unsigned y) {
    return (struct pp_quads_color){
        (uint8_t)(10U + (6U * x)),
        (uint8_t)(20U + (14U * y)),
        (uint8_t)(240U - (7U * x)),
        255U,
    };
}

static struct pp_quads_color new_texel(unsigned x, unsigned y) {
    return (struct pp_quads_color){
        (uint8_t)(240U - (8U * x)),
        (uint8_t)(230U - (13U * y)),
        (uint8_t)(15U + (4U * y)),
        255U,
    };
}

// Every texel of the two draws of update_by_box, each 2 x 2 pixels.
static void expect_box_update(struct draws *draws, const struct picture *picture) {
    for (unsigned y = 0U; y < CHAIN_SIDE; y++) {
        for (unsigned x = 0U; x < CHAIN_SIDE; x++) {
            const bool inside =
                (x >= BOX_LEFT && x < BOX_RIGHT && y >= BOX_TOP && y < BOX_BOTTOM) != 0;
            const struct pp_quads_color after =
                inside ? new_texel(x - BOX_LEFT, y - BOX_TOP) : old_texel(x, y);
            expect(draws, picture, (x * 2U) + 1U, (y * 2U) + 1U, old_texel(x, y), EXACT,
                   "before UpdateSubresource with a box");
            expect(draws, picture, (x * 2U) + 33U, (y * 2U) + 1U, after, EXACT,
                   "after UpdateSubresource with a box");
        }
    }
}

// A draw, UpdateSubresource of a box in the middle from rows further apart than the box is wide,
// a draw.
static void update_by_box(struct draws *draws) {
    struct pp_quads_color texels[CHAIN_SIDE][CHAIN_SIDE];
    struct pp_quads_color source[BOX_BOTTOM - BOX_TOP][SOURCE_PITCH_TEXELS];
    for (unsigned y = 0U; y < CHAIN_SIDE; y++) {
        for (unsigned x = 0U; x < CHAIN_SIDE; x++) {
            texels[y][x] = old_texel(x, y);
        }
    }
    for (unsigned y = 0U; y < BOX_BOTTOM - BOX_TOP; y++) {
        for (unsigned x = 0U; x < SOURCE_PITCH_TEXELS; x++) {
            source[y][x] = new_texel(x, y);
        }
    }
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    struct picture picture;
    if (pp_quads_texture_from(draws->run, &draws->gpu, CHAIN_SIDE, CHAIN_SIDE,
                              DXGI_FORMAT_R8G8B8A8_UNORM, texels, sizeof texels[0], &texture)) {
        clear(draws, draws->screen.target, background);
        draw_texture(draws, texture.view, rect(0U, 0U, 32U, 32U), whole, white);
        const D3D11_BOX box = {BOX_LEFT, BOX_TOP, 0U, BOX_RIGHT, BOX_BOTTOM, 1U};
        ID3D11DeviceContext_UpdateSubresource(draws->gpu.context, (ID3D11Resource *)texture.texture,
                                              0U, &box, source, sizeof source[0], 0U);
        draw_texture(draws, texture.view, rect(32U, 0U, 64U, 32U), whole, white);
        if (read_picture(draws, draws->screen.texture, &picture)) {
            expect_box_update(draws, &picture);
        }
    }
    unbind_texture(draws);
    pp_quads_release_texture(&texture);
}

static const struct pp_quads_color level_colors[CHAIN_LEVELS] = {
    {220U, 60U, 30U, 255U},  {40U, 200U, 110U, 255U}, {90U, 30U, 230U, 255U},
    {250U, 180U, 20U, 255U}, {20U, 130U, 190U, 255U},
};

// A texture of 16 x 16 with a level of its own color down to 1 x 1.
static bool create_level_chain(struct draws *draws, struct pp_quads_texture *texture) {
    static struct pp_quads_color texels[CHAIN_LEVELS][(size_t)CHAIN_SIDE * CHAIN_SIDE];
    D3D11_SUBRESOURCE_DATA data[CHAIN_LEVELS];
    for (unsigned level = 0U; level < CHAIN_LEVELS; level++) {
        const unsigned side = CHAIN_SIDE >> level;
        for (unsigned index = 0U; index < side * side; index++) {
            texels[level][index] = level_colors[level];
        }
        data[level] = (D3D11_SUBRESOURCE_DATA){texels[level], side * PP_QUADS_PIXEL_BYTES, 0U};
    }
    const D3D11_TEXTURE2D_DESC description = {
        .Width = CHAIN_SIDE,
        .Height = CHAIN_SIDE,
        .MipLevels = CHAIN_LEVELS,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_SHADER_RESOURCE,
    };
    return pp_quads_create_texture(draws->run, &draws->gpu, &description, data, texture);
}

// Quads that show the texture at its size, a half and a quarter take the first three levels; a
// view that starts at the second level takes that one and the third.
static void draw_levels(struct draws *draws, const struct pp_quads_texture *texture,
                        ID3D11ShaderResourceView *from_second) {
    struct picture picture;
    clear(draws, draws->screen.target, background);
    use_sampler(draws, D3D11_FILTER_MIN_MAG_MIP_POINT, D3D11_TEXTURE_ADDRESS_CLAMP, 0.0F,
                D3D11_FLOAT32_MAX);
    draw_texture(draws, texture->view, rect(0U, 0U, 16U, 16U), whole, white);
    draw_texture(draws, texture->view, rect(16U, 0U, 24U, 8U), whole, white);
    draw_texture(draws, texture->view, rect(24U, 0U, 28U, 4U), whole, white);
    draw_texture(draws, from_second, rect(32U, 0U, 48U, 16U), whole, white);
    draw_texture(draws, from_second, rect(48U, 0U, 52U, 4U), whole, white);
    if (read_picture(draws, draws->screen.texture, &picture)) {
        expect(draws, &picture, 8U, 8U, level_colors[0], EXACT, "a quad of the texture's size");
        expect(draws, &picture, 20U, 4U, level_colors[1], EXACT, "a quad of a half");
        expect(draws, &picture, 26U, 2U, level_colors[2], EXACT, "a quad of a quarter");
        expect(draws, &picture, 40U, 8U, level_colors[1], EXACT, "a view from the second level");
        expect(draws, &picture, 50U, 2U, level_colors[2], EXACT,
               "a quad of a quarter of a view from the second level");
    }
    use_point_sampler(draws);
    unbind_texture(draws);
}

static void mip_levels(struct draws *draws) {
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    ID3D11ShaderResourceView *from_second = NULL;
    const D3D11_SHADER_RESOURCE_VIEW_DESC description = {
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2D,
        .Texture2D = {.MostDetailedMip = 1U, .MipLevels = CHAIN_LEVELS - 1U},
    };
    if (create_level_chain(draws, &texture) &&
        succeeded(draws, "ID3D11Device::CreateShaderResourceView (from the second level)",
                  ID3D11Device_CreateShaderResourceView(draws->gpu.device,
                                                        (ID3D11Resource *)texture.texture,
                                                        &description, &from_second))) {
        draw_levels(draws, &texture, from_second);
    }
    PP_QUADS_RELEASE(from_second);
    pp_quads_release_texture(&texture);
}

static void row_updates(struct draws *draws) {
    update_by_map(draws);
    update_by_box(draws);
    mip_levels(draws);
}

// ---- depth ----------------------------------------------------------------------------------

static const struct pp_quads_color near_color = {230U, 90U, 20U, 255U};
static const struct pp_quads_color far_color = {30U, 110U, 220U, 255U};
static const struct pp_quads_color third_color = {100U, 210U, 60U, 255U};

// A depth and stencil state: the depth test is LESS, and the stencil test the same for both faces.
struct depth_state {
    bool depth_test;
    bool depth_write;
    bool stencil;
    D3D11_COMPARISON_FUNC compare;
    D3D11_STENCIL_OP pass;
    UINT8 read_mask;
    UINT8 write_mask;
    UINT reference;
};

// Makes the state, binds it with its reference value and releases it: the context keeps it.
static void use_depth_state(struct draws *draws, struct depth_state state) {
    const D3D11_DEPTH_STENCILOP_DESC face = {
        .StencilFailOp = D3D11_STENCIL_OP_KEEP,
        .StencilDepthFailOp = D3D11_STENCIL_OP_KEEP,
        .StencilPassOp = state.pass,
        .StencilFunc = state.compare,
    };
    const D3D11_DEPTH_STENCIL_DESC description = {
        .DepthEnable = state.depth_test ? TRUE : FALSE,
        .DepthWriteMask =
            state.depth_write ? D3D11_DEPTH_WRITE_MASK_ALL : D3D11_DEPTH_WRITE_MASK_ZERO,
        .DepthFunc = D3D11_COMPARISON_LESS,
        .StencilEnable = state.stencil ? TRUE : FALSE,
        .StencilReadMask = state.read_mask,
        .StencilWriteMask = state.write_mask,
        .FrontFace = face,
        .BackFace = face,
    };
    ID3D11DepthStencilState *created = NULL;
    (void)succeeded(
        draws, "ID3D11Device::CreateDepthStencilState",
        ID3D11Device_CreateDepthStencilState(draws->gpu.device, &description, &created));
    ID3D11DeviceContext_OMSetDepthStencilState(draws->gpu.context, created, state.reference);
    PP_QUADS_RELEASE(created);
}

// Depth test and write on, no stencil.
static const struct depth_state depth_writes = {
    true, true, false, D3D11_COMPARISON_ALWAYS, D3D11_STENCIL_OP_KEEP, 0xFFU, 0xFFU, 0U,
};

// The depth test without a write.
static const struct depth_state depth_reads = {
    true, false, false, D3D11_COMPARISON_ALWAYS, D3D11_STENCIL_OP_KEEP, 0xFFU, 0xFFU, 0U,
};

// A stencil test for equality with the reference, without the depth test.
static struct depth_state stencil_equal(UINT reference, UINT8 read_mask) {
    return (struct depth_state){
        false,     false, true,      D3D11_COMPARISON_EQUAL, D3D11_STENCIL_OP_KEEP,
        read_mask, 0xFFU, reference,
    };
}

// Writes depth and the reference into the stencil, through a write mask.
static struct depth_state stencil_replace(UINT reference, UINT8 write_mask) {
    return (struct depth_state){
        true,  true,       true,      D3D11_COMPARISON_ALWAYS, D3D11_STENCIL_OP_REPLACE,
        0xFFU, write_mask, reference,
    };
}

static void clear_depth(struct draws *draws, ID3D11DepthStencilView *view, UINT flags) {
    ID3D11DeviceContext_ClearDepthStencilView(draws->gpu.context, view, flags, 1.0F, 0U);
}

// The color, depth and stencil of the main target, cleared for one part.
static void start_depth_part(struct draws *draws, ID3D11DepthStencilView *view) {
    bind_target(draws, draws->screen.target, view, SIDE, SIDE);
    clear(draws, draws->screen.target, background);
    clear_depth(draws, view, (UINT)D3D11_CLEAR_DEPTH | (UINT)D3D11_CLEAR_STENCIL);
}

static void draw_depth(struct draws *draws, struct pp_quads_rect place, float z,
                       struct pp_quads_color color) {
    ID3D11DeviceContext_PSSetShader(draws->gpu.context, draws->color_shader, NULL, 0U);
    draw_at(draws, place, whole, z, color);
}

// LESS keeps a near quad in front of a far one drawn later, and a quad that writes no depth is
// covered by a farther one.
static void depth_order(struct draws *draws, ID3D11DepthStencilView *view) {
    struct picture picture;
    start_depth_part(draws, view);
    use_depth_state(draws, depth_writes);
    draw_depth(draws, rect(0U, 0U, 16U, 16U), 0.25F, near_color);
    draw_depth(draws, rect(8U, 0U, 24U, 16U), 0.75F, far_color);
    use_depth_state(draws, depth_reads);
    draw_depth(draws, rect(0U, 32U, 16U, 48U), 0.25F, near_color);
    use_depth_state(draws, depth_writes);
    draw_depth(draws, rect(8U, 32U, 24U, 48U), 0.5F, third_color);
    if (read_picture(draws, draws->screen.texture, &picture)) {
        expect(draws, &picture, 4U, 8U, near_color, EXACT, "the near quad");
        expect(draws, &picture, 12U, 8U, near_color, EXACT, "a far quad behind a near one");
        expect(draws, &picture, 20U, 8U, far_color, EXACT, "the far quad");
        expect(draws, &picture, 4U, 40U, near_color, EXACT, "a quad without depth writes");
        expect(draws, &picture, 12U, 40U, third_color, EXACT,
               "a farther quad over one without depth writes");
    }
}

// 0x35 written through the mask 0x0F stores 0x05. It matches 0x05 with every bit, and 0x45
// through the read mask 0x0F, only where it was written.
static void stencil_masks(struct draws *draws, ID3D11DepthStencilView *view) {
    struct picture picture;
    start_depth_part(draws, view);
    use_depth_state(draws, stencil_replace(0x35U, 0x0FU));
    draw_depth(draws, rect(0U, 0U, 32U, 16U), 0.5F, third_color);
    clear(draws, draws->screen.target, background);
    use_depth_state(draws, stencil_equal(0x45U, 0x0FU));
    draw_depth(draws, rect(0U, 0U, 16U, 32U), 0.5F, near_color);
    use_depth_state(draws, stencil_equal(0x05U, 0xFFU));
    draw_depth(draws, rect(16U, 0U, 32U, 32U), 0.5F, far_color);
    if (read_picture(draws, draws->screen.texture, &picture)) {
        expect(draws, &picture, 8U, 8U, near_color, EXACT, "EQUAL through a read mask");
        expect(draws, &picture, 24U, 8U, far_color, EXACT, "EQUAL of a masked write");
        expect(draws, &picture, 8U, 24U, background, EXACT, "EQUAL where nothing was written");
        expect(draws, &picture, 24U, 24U, background, EXACT, "EQUAL where nothing was written");
    }
}

// Writes depth 0.25 and stencil 7 into the square of 16 pixels at the left of a row of pixels.
static void write_square(struct draws *draws, unsigned top) {
    use_depth_state(draws, stencil_replace(7U, 0xFFU));
    draw_depth(draws, rect(0U, top, 16U, top + 16U), 0.25F, third_color);
}

// A clear of the depth alone keeps the stencil, and one of the stencil alone keeps the depth.
static void separate_clears(struct draws *draws, ID3D11DepthStencilView *view) {
    struct picture picture;
    start_depth_part(draws, view);
    write_square(draws, 0U);
    clear_depth(draws, view, D3D11_CLEAR_DEPTH);
    clear(draws, draws->screen.target, background);
    // The stencil still says where the square was; the depth test passes there only if the
    // depth was cleared.
    struct depth_state both = stencil_equal(7U, 0xFFU);
    both.depth_test = true;
    use_depth_state(draws, both);
    draw_depth(draws, rect(0U, 0U, 32U, 16U), 0.5F, near_color);
    if (read_picture(draws, draws->screen.texture, &picture)) {
        expect(draws, &picture, 8U, 8U, near_color, EXACT, "a clear of the depth alone");
        expect(draws, &picture, 24U, 8U, background, EXACT,
               "the stencil after a clear of the depth alone");
    }
    start_depth_part(draws, view);
    write_square(draws, 0U);
    clear_depth(draws, view, D3D11_CLEAR_STENCIL);
    clear(draws, draws->screen.target, background);
    use_depth_state(draws, depth_reads);
    draw_depth(draws, rect(0U, 0U, 32U, 16U), 0.5F, far_color);
    use_depth_state(draws, stencil_equal(7U, 0xFFU));
    draw_depth(draws, rect(0U, 0U, 16U, 16U), 0.5F, near_color);
    if (read_picture(draws, draws->screen.texture, &picture)) {
        expect(draws, &picture, 8U, 8U, background, EXACT,
               "the depth after a clear of the stencil alone, and the cleared stencil");
        expect(draws, &picture, 24U, 8U, far_color, EXACT, "beside the square");
    }
}

// A rasterizer state that culls a side, with or without the scissor test.
static void use_rasterizer(struct draws *draws, D3D11_CULL_MODE cull, bool scissor) {
    const D3D11_RASTERIZER_DESC description = {
        .FillMode = D3D11_FILL_SOLID,
        .CullMode = cull,
        .DepthClipEnable = TRUE,
        .ScissorEnable = scissor ? TRUE : FALSE,
    };
    ID3D11RasterizerState *state = NULL;
    (void)succeeded(draws, "ID3D11Device::CreateRasterizerState",
                    ID3D11Device_CreateRasterizerState(draws->gpu.device, &description, &state));
    ID3D11DeviceContext_RSSetState(draws->gpu.context, state);
    PP_QUADS_RELEASE(state);
}

// A scissor rectangle, its test turned off again while the rectangle stays, and a viewport in a
// part of the target.
static void scissor_and_viewport(struct draws *draws) {
    struct picture picture;
    bind_screen(draws);
    clear(draws, draws->screen.target, background);
    const D3D11_RECT scissor = {10, 12, 30, 28};
    ID3D11DeviceContext_RSSetScissorRects(draws->gpu.context, 1U, &scissor);
    use_rasterizer(draws, D3D11_CULL_BACK, true);
    draw_color(draws, rect(0U, 0U, SIDE, SIDE), near_color);
    use_rasterizer(draws, D3D11_CULL_BACK, false);
    draw_color(draws, rect(40U, 40U, 56U, 56U), far_color);
    const D3D11_VIEWPORT viewport = {32.0F, 8.0F, 16.0F, 24.0F, 0.0F, 1.0F};
    ID3D11DeviceContext_RSSetViewports(draws->gpu.context, 1U, &viewport);
    draw_color(draws, rect(0U, 0U, SIDE, SIDE), third_color);
    if (read_picture(draws, draws->screen.texture, &picture)) {
        expect(draws, &picture, 10U, 12U, near_color, EXACT, "inside the scissor rectangle");
        expect(draws, &picture, 29U, 27U, near_color, EXACT, "inside the scissor rectangle");
        expect(draws, &picture, 9U, 12U, background, EXACT, "left of the scissor rectangle");
        expect(draws, &picture, 10U, 11U, background, EXACT, "above the scissor rectangle");
        expect(draws, &picture, 30U, 27U, background, EXACT, "right of the scissor rectangle");
        expect(draws, &picture, 29U, 28U, background, EXACT, "below the scissor rectangle");
        expect(draws, &picture, 48U, 48U, far_color, EXACT, "with the scissor test off again");
        expect(draws, &picture, 32U, 8U, third_color, EXACT, "inside the viewport");
        expect(draws, &picture, 47U, 31U, third_color, EXACT, "inside the viewport");
        expect(draws, &picture, 31U, 8U, background, EXACT, "left of the viewport");
        expect(draws, &picture, 48U, 31U, background, EXACT, "right of the viewport");
        expect(draws, &picture, 47U, 32U, background, EXACT, "below the viewport");
    }
}

// A quad whose triangles turn counterclockwise, the back: the quad mirrored left to right.
static void draw_back(struct draws *draws, unsigned left, unsigned top,
                      struct pp_quads_color color) {
    const struct pp_quads_rect mirrored = {
        (float)(left + 16U),
        (float)top,
        (float)left,
        (float)(top + 16U),
    };
    ID3D11DeviceContext_PSSetShader(draws->gpu.context, draws->color_shader, NULL, 0U);
    draw(draws, mirrored, whole, color);
}

// A front and a back face under each way of culling: a row of pixels for each.
static void culling(struct draws *draws) {
    static const D3D11_CULL_MODE modes[3] = {D3D11_CULL_BACK, D3D11_CULL_NONE, D3D11_CULL_FRONT};
    static const char *const names[3] = {"culling back faces", "no culling", "culling front faces"};
    struct picture picture;
    bind_screen(draws);
    clear(draws, draws->screen.target, background);
    for (unsigned index = 0U; index < 3U; index++) {
        const unsigned top = index * 16U;
        use_rasterizer(draws, modes[index], false);
        draw_color(draws, rect(0U, top, 16U, top + 16U), near_color);
        draw_back(draws, 32U, top, far_color);
    }
    if (read_picture(draws, draws->screen.texture, &picture)) {
        for (unsigned index = 0U; index < 3U; index++) {
            const unsigned y = (index * 16U) + 8U;
            expect(draws, &picture, 8U, y,
                   modes[index] == D3D11_CULL_FRONT ? background : near_color, EXACT, names[index]);
            expect(draws, &picture, 40U, y,
                   modes[index] == D3D11_CULL_BACK ? background : far_color, EXACT, names[index]);
        }
    }
}

static void row_depth(struct draws *draws) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = SIDE,
        .Height = SIDE,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_D24_UNORM_S8_UINT,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_DEPTH_STENCIL,
    };
    struct pp_quads_texture depth = {NULL, NULL, NULL};
    ID3D11DepthStencilView *view = NULL;
    if (pp_quads_create_texture(draws->run, &draws->gpu, &description, NULL, &depth) &&
        succeeded(draws, "ID3D11Device::CreateDepthStencilView",
                  ID3D11Device_CreateDepthStencilView(
                      draws->gpu.device, (ID3D11Resource *)depth.texture, NULL, &view))) {
        depth_order(draws, view);
        stencil_masks(draws, view);
        separate_clears(draws, view);
        ID3D11DeviceContext_OMSetDepthStencilState(draws->gpu.context, NULL, 0U);
        scissor_and_viewport(draws);
        culling(draws);
        ID3D11DeviceContext_RSSetState(draws->gpu.context, NULL);
    }
    PP_QUADS_RELEASE(view);
    pp_quads_release_texture(&depth);
}

// ---- bc -------------------------------------------------------------------------------------

// The block-compressed formats keep 4 x 4 texels in a block of 8 or 16 bytes, little endian, and
// a field of several texels starts with the texel at the top left, which has the lowest bits, row
// after row. Each block here has two colors, A and B, whose indices pick the two endpoints
// directly, so that every decoder gives the same values.
//
//   BC1  two colors of 5, 6 and 5 bits, red highest, then 16 indices of 2 bits; 0 and 1 are the
//        endpoints in both of the format's modes
//   BC2  16 alphas of 4 bits, then a BC1 block
//   BC4  two bytes, then 16 indices of 3 bits; 0 and 1 are the bytes. BC3 is this for alpha
//        followed by a BC1 block, and BC5 is two of them, for red and green
//   BC6H mode 11 (the 5 bits 00011): two endpoints of 10 bits for each of red, green and blue, in
//        the order red 0, green 0, blue 0, red 1, green 1, blue 1, then 16 indices of 4 bits, of
//        which the first texel's has 3, as its highest bit is taken to be 0. Indices 0 and 15 are
//        the endpoints. A 10-bit value x of 1 to 1022 decodes to the half float 31 x + 15.
//   BC7  mode 6 (6 bits 0 and a 1): red 0, red 1, green 0, green 1, blue 0, blue 1, alpha 0,
//        alpha 1, of 7 bits each, then one more bit for each endpoint, which is the lowest bit of
//        all its channels, then indices as in BC6H

// The texels of B in a block: those right of the diagonal, which a transposed or mirrored block
// moves. Some blocks have A and B swapped, which tells them apart.
static bool is_second(unsigned texel_x, unsigned texel_y, unsigned block_x, unsigned block_y) {
    const bool right_of_diagonal = texel_x % 4U > texel_y % 4U;
    const bool swapped = (block_x + (2U * block_y)) % 3U == 1U;
    return right_of_diagonal != swapped;
}

// Which of the two colors each texel of one block has.
struct selector {
    bool second[16];
};

static struct selector selector_of(unsigned block_x, unsigned block_y) {
    struct selector result;
    for (unsigned index = 0U; index < 16U; index++) {
        result.second[index] = is_second(index % 4U, index / 4U, block_x, block_y);
    }
    return result;
}

// Writes count bits of value into bytes, from the bit at, and returns the bit after them.
static unsigned put_bits(uint8_t *bytes, unsigned at, unsigned count, uint32_t value) {
    for (unsigned bit = 0U; bit < count; bit++) {
        if (((value >> bit) & 1U) != 0U) {
            bytes[(at + bit) / 8U] |= (uint8_t)(1U << ((at + bit) % 8U));
        }
    }
    return at + count;
}

// The two colors of one level, in every encoding.
struct block_colors {
    // Red, green and blue of 5, 6 and 5 bits, for BC1, BC2 and BC3.
    uint8_t color565[2][3];
    // Red and green of BC4 and BC5, and the alpha of BC2 and BC3.
    uint8_t red[2];
    uint8_t green[2];
    // Red, green, blue and alpha of BC7, whose four values of one color share their lowest bit.
    uint8_t rgba[2][4];
    // Red, green and blue of BC6H, of 10 bits.
    uint16_t wide[2][3];
};

// The colors of the levels 0 to 4. The 5-bit values are 0, 4, 8, 12, 16 and 31 and the 6-bit ones
// 0, 16, 32 and 63, whose 8-bit values come out alike from the two usual ways to widen them.
static const struct block_colors block_levels[CHAIN_LEVELS] = {
    {
        {{31U, 16U, 4U}, {4U, 63U, 16U}},
        {200U, 40U},
        {60U, 220U},
        {{220U, 80U, 30U, 254U}, {41U, 161U, 241U, 101U}},
        {{470U, 300U, 200U}, {220U, 480U, 360U}},
    },
    {
        {{16U, 0U, 31U}, {0U, 32U, 8U}},
        {90U, 250U},
        {180U, 30U},
        {{90U, 30U, 200U, 180U}, {250U, 140U, 60U, 254U}},
        {{200U, 450U, 300U}, {490U, 250U, 420U}},
    },
    {
        {{8U, 63U, 0U}, {31U, 0U, 12U}},
        {150U, 10U},
        {25U, 130U},
        {{10U, 200U, 90U, 60U}, {131U, 41U, 171U, 231U}},
        {{400U, 210U, 480U}, {260U, 410U, 230U}},
    },
    {
        {{12U, 32U, 0U}, {0U, 16U, 31U}},
        {240U, 100U},
        {110U, 5U},
        {{180U, 20U, 140U, 200U}, {60U, 220U, 20U, 120U}},
        {{480U, 270U, 340U}, {290U, 390U, 495U}},
    },
    {
        {{31U, 63U, 4U}, {4U, 8U, 16U}},
        {70U, 170U},
        {210U, 80U},
        {{30U, 100U, 250U, 220U}, {201U, 181U, 21U, 41U}},
        {{350U, 440U, 250U}, {460U, 230U, 310U}},
    },
};

static void encode_bc1(uint8_t *block, const struct block_colors *colors,
                       const struct selector *selector) {
    unsigned at = 0U;
    for (unsigned color = 0U; color < 2U; color++) {
        const uint8_t *parts = colors->color565[color];
        at = put_bits(block, at, 5U, parts[2]);
        at = put_bits(block, at, 6U, parts[1]);
        at = put_bits(block, at, 5U, parts[0]);
    }
    for (unsigned index = 0U; index < 16U; index++) {
        at = put_bits(block, at, 2U, selector->second[index] ? 1U : 0U);
    }
}

static void encode_bc4(uint8_t *block, const uint8_t values[2], const struct selector *selector) {
    unsigned at = put_bits(block, 0U, 8U, values[0]);
    at = put_bits(block, at, 8U, values[1]);
    for (unsigned index = 0U; index < 16U; index++) {
        at = put_bits(block, at, 3U, selector->second[index] ? 1U : 0U);
    }
}

static void encode_bc2(uint8_t *block, const struct block_colors *colors,
                       const struct selector *selector) {
    unsigned at = 0U;
    for (unsigned index = 0U; index < 16U; index++) {
        at = put_bits(block, at, 4U, (uint32_t)colors->red[selector->second[index] ? 1 : 0] >> 4U);
    }
    encode_bc1(block + 8, colors, selector);
}

static void encode_bc3(uint8_t *block, const struct block_colors *colors,
                       const struct selector *selector) {
    encode_bc4(block, colors->red, selector);
    encode_bc1(block + 8, colors, selector);
}

static void encode_bc5(uint8_t *block, const struct block_colors *colors,
                       const struct selector *selector) {
    encode_bc4(block, colors->red, selector);
    encode_bc4(block + 8, colors->green, selector);
}

// The 16 indices of 4 bits of BC6H mode 11 and BC7 mode 6. The first texel's index has no highest
// bit, so the endpoint of its color comes first: swap says whether B is endpoint 0.
static void put_wide_indices(uint8_t *block, unsigned at, const struct selector *selector) {
    const bool swap = selector->second[0];
    for (unsigned index = 0U; index < 16U; index++) {
        const uint32_t picked = selector->second[index] != swap ? 15U : 0U;
        at = put_bits(block, at, index == 0U ? 3U : 4U, picked);
    }
}

static void encode_bc6h(uint8_t *block, const struct block_colors *colors,
                        const struct selector *selector) {
    const unsigned first = selector->second[0] ? 1U : 0U;
    unsigned at = put_bits(block, 0U, 5U, 3U);
    for (unsigned end = 0U; end < 2U; end++) {
        for (unsigned channel = 0U; channel < 3U; channel++) {
            at = put_bits(block, at, 10U, colors->wide[first ^ end][channel]);
        }
    }
    put_wide_indices(block, at, selector);
}

static void encode_bc7(uint8_t *block, const struct block_colors *colors,
                       const struct selector *selector) {
    const unsigned first = selector->second[0] ? 1U : 0U;
    unsigned at = put_bits(block, 0U, 7U, 0x40U);
    for (unsigned channel = 0U; channel < 4U; channel++) {
        at = put_bits(block, at, 7U, (uint32_t)colors->rgba[first][channel] >> 1U);
        at = put_bits(block, at, 7U, (uint32_t)colors->rgba[first ^ 1U][channel] >> 1U);
    }
    at = put_bits(block, at, 1U, colors->rgba[first][0] & 1U);
    at = put_bits(block, at, 1U, colors->rgba[first ^ 1U][0] & 1U);
    put_wide_indices(block, at, selector);
}

// What a texel of color number which decodes to, as the shader reads it and before sRGB.
static struct pp_quads_color widened_565(const struct block_colors *colors, unsigned which) {
    const unsigned red = colors->color565[which][0];
    const unsigned green = colors->color565[which][1];
    const unsigned blue = colors->color565[which][2];
    return (struct pp_quads_color){
        (uint8_t)((red << 3U) | (red >> 2U)),
        (uint8_t)((green << 2U) | (green >> 4U)),
        (uint8_t)((blue << 3U) | (blue >> 2U)),
        255U,
    };
}

static struct pp_quads_color texel_bc1(const struct block_colors *colors, unsigned which) {
    return widened_565(colors, which);
}

static struct pp_quads_color texel_bc2(const struct block_colors *colors, unsigned which) {
    struct pp_quads_color color = widened_565(colors, which);
    color.alpha = (uint8_t)(((unsigned)colors->red[which] >> 4U) * 17U);
    return color;
}

static struct pp_quads_color texel_bc3(const struct block_colors *colors, unsigned which) {
    struct pp_quads_color color = widened_565(colors, which);
    color.alpha = colors->red[which];
    return color;
}

static struct pp_quads_color texel_bc4(const struct block_colors *colors, unsigned which) {
    return (struct pp_quads_color){colors->red[which], 0U, 0U, 255U};
}

static struct pp_quads_color texel_bc5(const struct block_colors *colors, unsigned which) {
    return (struct pp_quads_color){colors->red[which], colors->green[which], 0U, 255U};
}

// The 8-bit value of the half float that a 10-bit endpoint decodes to; all here are below 2.
static uint8_t widened_half(unsigned value) {
    const unsigned half = (31U * value) + 15U;
    const int exponent = (int)(half >> 10U) - 15;
    const float decoded = ldexpf(1.0F + ((float)(half & 0x3FFU) / 1024.0F), exponent);
    return decoded >= 1.0F ? 255U : (uint8_t)lroundf(decoded * 255.0F);
}

static struct pp_quads_color texel_bc6h(const struct block_colors *colors, unsigned which) {
    return (struct pp_quads_color){
        widened_half(colors->wide[which][0]),
        widened_half(colors->wide[which][1]),
        widened_half(colors->wide[which][2]),
        255U,
    };
}

static struct pp_quads_color texel_bc7(const struct block_colors *colors, unsigned which) {
    const uint8_t *parts = colors->rgba[which];
    return (struct pp_quads_color){parts[0], parts[1], parts[2], parts[3]};
}

// The linear value of an sRGB one, by the formula of the standard.
static uint8_t from_srgb(uint8_t value) {
    const float stored = (float)value / 255.0F;
    const float linear =
        stored <= 0.04045F ? stored / 12.92F : powf((stored + 0.055F) / 1.055F, 2.4F);
    return (uint8_t)lroundf(linear * 255.0F);
}

struct block_format {
    const char *name;
    DXGI_FORMAT format;
    unsigned block_bytes;
    bool srgb;
    void (*encode)(uint8_t *block, const struct block_colors *colors,
                   const struct selector *selector);
    struct pp_quads_color (*texel)(const struct block_colors *colors, unsigned which);
};

static void encode_bc4_red(uint8_t *block, const struct block_colors *colors,
                           const struct selector *selector) {
    encode_bc4(block, colors->red, selector);
}

static const struct block_format block_formats[] = {
    {"BC1", DXGI_FORMAT_BC1_UNORM, 8U, false, encode_bc1, texel_bc1},
    {"BC1 sRGB", DXGI_FORMAT_BC1_UNORM_SRGB, 8U, true, encode_bc1, texel_bc1},
    {"BC2", DXGI_FORMAT_BC2_UNORM, 16U, false, encode_bc2, texel_bc2},
    {"BC3", DXGI_FORMAT_BC3_UNORM, 16U, false, encode_bc3, texel_bc3},
    {"BC3 sRGB", DXGI_FORMAT_BC3_UNORM_SRGB, 16U, true, encode_bc3, texel_bc3},
    {"BC4", DXGI_FORMAT_BC4_UNORM, 8U, false, encode_bc4_red, texel_bc4},
    {"BC5", DXGI_FORMAT_BC5_UNORM, 16U, false, encode_bc5, texel_bc5},
    {"BC6H", DXGI_FORMAT_BC6H_UF16, 16U, false, encode_bc6h, texel_bc6h},
    {"BC7", DXGI_FORMAT_BC7_UNORM, 16U, false, encode_bc7, texel_bc7},
    {"BC7 sRGB", DXGI_FORMAT_BC7_UNORM_SRGB, 16U, true, encode_bc7, texel_bc7},
};

// The blocks of a level of side texels across, at least one.
static unsigned blocks_across(unsigned side) { return (side + 3U) / 4U; }

// The texture of one format with all its levels.
static bool create_blocks(struct draws *draws, const struct block_format *format,
                          struct pp_quads_texture *texture) {
    static uint8_t blocks[CHAIN_LEVELS][16U * 16U];
    D3D11_SUBRESOURCE_DATA data[CHAIN_LEVELS];
    memset(blocks, 0, sizeof blocks);
    for (unsigned level = 0U; level < CHAIN_LEVELS; level++) {
        const unsigned across = blocks_across(CHAIN_SIDE >> level);
        for (unsigned index = 0U; index < across * across; index++) {
            const struct selector selector = selector_of(index % across, index / across);
            format->encode(blocks[level] + ((size_t)index * format->block_bytes),
                           &block_levels[level], &selector);
        }
        data[level] = (D3D11_SUBRESOURCE_DATA){blocks[level], across * format->block_bytes, 0U};
    }
    const D3D11_TEXTURE2D_DESC description = {
        .Width = CHAIN_SIDE,
        .Height = CHAIN_SIDE,
        .MipLevels = CHAIN_LEVELS,
        .ArraySize = 1U,
        .Format = format->format,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_SHADER_RESOURCE,
    };
    return pp_quads_create_texture(draws->run, &draws->gpu, &description, data, texture);
}

// Every texel of a level, drawn over the main target.
static void expect_level(struct draws *draws, const struct block_format *format, unsigned level,
                         const struct picture *picture) {
    const unsigned side = CHAIN_SIDE >> level;
    const unsigned pixels = SIDE / side;
    char part[64];
    (void)snprintf(part, sizeof part, "%s level %u", format->name, level);
    for (unsigned y = 0U; y < side; y++) {
        for (unsigned x = 0U; x < side; x++) {
            const unsigned which = is_second(x, y, x / 4U, y / 4U) ? 1U : 0U;
            struct pp_quads_color wanted = format->texel(&block_levels[level], which);
            if (format->srgb) {
                wanted.red = from_srgb(wanted.red);
                wanted.green = from_srgb(wanted.green);
                wanted.blue = from_srgb(wanted.blue);
            }
            expect(draws, picture, (x * pixels) + (pixels / 2U), (y * pixels) + (pixels / 2U),
                   wanted, ROUNDED, part);
        }
    }
}

// Samples the first level, the second and the fourth, of 2 x 2 texels.
static void sample_blocks(struct draws *draws, const struct block_format *format) {
    static const unsigned levels[3] = {0U, 1U, 3U};
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    struct picture picture;
    if (create_blocks(draws, format, &texture)) {
        for (unsigned index = 0U; index < 3U; index++) {
            const float level = (float)levels[index];
            use_sampler(draws, D3D11_FILTER_MIN_MAG_MIP_POINT, D3D11_TEXTURE_ADDRESS_CLAMP, level,
                        level);
            clear(draws, draws->screen.target, background);
            draw_texture(draws, texture.view, rect(0U, 0U, SIDE, SIDE), whole, white);
            if (read_picture(draws, draws->screen.texture, &picture)) {
                expect_level(draws, format, levels[index], &picture);
            }
        }
    }
    use_point_sampler(draws);
    unbind_texture(draws);
    pp_quads_release_texture(&texture);
}

static void row_bc(struct draws *draws) {
    for (unsigned index = 0U; index < sizeof block_formats / sizeof block_formats[0]; index++) {
        pp_test_line(draws->run, "draws: bc: %s: drawing", block_formats[index].name);
        sample_blocks(draws, &block_formats[index]);
    }
}

// ---- The device -----------------------------------------------------------------------------

// The shaders, their layouts, the sampler, the buffer of single quads and the main target.
static bool create_shared(struct draws *draws) {
    struct pp_test_run *run = draws->run;
    const struct pp_quads_gpu *gpu = &draws->gpu;
    ID3D10Blob *code = pp_quads_compile(run, gpu, pp_quads_hlsl(), "vs_quad", "vs_4_0");
    ID3D10Blob *shifted = pp_quads_compile(run, gpu, own_hlsl, "vs_shifted", "vs_4_0");
    if (code != NULL && shifted != NULL) {
        (void)succeeded(draws, "ID3D11Device::CreateVertexShader",
                        ID3D11Device_CreateVertexShader(
                            gpu->device, ID3D10Blob_GetBufferPointer(code),
                            ID3D10Blob_GetBufferSize(code), NULL, &draws->vertex_shader));
        (void)succeeded(draws, "ID3D11Device::CreateVertexShader",
                        ID3D11Device_CreateVertexShader(
                            gpu->device, ID3D10Blob_GetBufferPointer(shifted),
                            ID3D10Blob_GetBufferSize(shifted), NULL, &draws->shifted_shader));
        draws->layout = pp_quads_layout(run, gpu, code, DXGI_FORMAT_R8G8B8A8_UNORM);
        draws->layout_swapped = pp_quads_layout(run, gpu, code, DXGI_FORMAT_B8G8R8A8_UNORM);
    }
    PP_QUADS_RELEASE(shifted);
    PP_QUADS_RELEASE(code);
    draws->color_shader = pp_quads_pixel_shader(run, gpu, pp_quads_hlsl(), "ps_color");
    draws->textured_shader = pp_quads_pixel_shader(run, gpu, pp_quads_hlsl(), "ps_textured");
    draws->cut_shader = pp_quads_pixel_shader(run, gpu, own_hlsl, "ps_cut");
    draws->point = create_sampler(draws, D3D11_FILTER_MIN_MAG_MIP_POINT,
                                  D3D11_TEXTURE_ADDRESS_CLAMP, 0.0F, 0.0F);
    draws->quad = pp_quads_buffer(run, gpu, D3D11_USAGE_DYNAMIC, D3D11_BIND_VERTEX_BUFFER,
                                  PP_QUADS_LIST_VERTICES * sizeof(struct pp_quads_vertex), NULL);
    return (pp_quads_target(run, gpu, SIDE, SIDE, DXGI_FORMAT_R8G8B8A8_UNORM, &draws->screen) &&
            draws->vertex_shader != NULL && draws->shifted_shader != NULL &&
            draws->layout != NULL && draws->layout_swapped != NULL && draws->color_shader != NULL &&
            draws->textured_shader != NULL && draws->cut_shader != NULL && draws->point != NULL &&
            draws->quad != NULL) != 0;
}

static void release_shared(struct draws *draws) {
    if (draws->gpu.context != NULL) {
        ID3D11DeviceContext_ClearState(draws->gpu.context);
    }
    pp_quads_release_texture(&draws->screen);
    PP_QUADS_RELEASE(draws->quad);
    PP_QUADS_RELEASE(draws->point);
    PP_QUADS_RELEASE(draws->cut_shader);
    PP_QUADS_RELEASE(draws->textured_shader);
    PP_QUADS_RELEASE(draws->color_shader);
    PP_QUADS_RELEASE(draws->layout_swapped);
    PP_QUADS_RELEASE(draws->layout);
    PP_QUADS_RELEASE(draws->shifted_shader);
    PP_QUADS_RELEASE(draws->vertex_shader);
}

// ---- What the device claims -----------------------------------------------------------------

struct named_format {
    const char *name;
    DXGI_FORMAT format;
};

// One line with, for each format, whether the device claims 2D textures of it and sampling.
static void print_support(struct draws *draws, const char *title,
                          const struct named_format *formats, unsigned count) {
    char line[320];
    size_t used = 0U;
    for (unsigned index = 0U; index < count; index++) {
        UINT support = 0U;
        if (FAILED(ID3D11Device_CheckFormatSupport(draws->gpu.device, formats[index].format,
                                                   &support))) {
            support = 0U;
        }
        const int written =
            snprintf(line + used, sizeof line - used, "%s%s %s/%s", index == 0U ? "" : ", ",
                     formats[index].name,
                     (support & (UINT)D3D11_FORMAT_SUPPORT_TEXTURE2D) != 0U ? "yes" : "no",
                     (support & (UINT)D3D11_FORMAT_SUPPORT_SHADER_SAMPLE) != 0U ? "yes" : "no");
        if (written < 0 || (size_t)written >= sizeof line - used) {
            break;
        }
        used += (size_t)written;
    }
    pp_test_line(draws->run, "info: %s, 2D texture/sampling: %s", title, line);
}

static void print_device(struct draws *draws) {
    static const struct named_format compressed[] = {
        {"BC1", DXGI_FORMAT_BC1_UNORM}, {"BC2", DXGI_FORMAT_BC2_UNORM},
        {"BC3", DXGI_FORMAT_BC3_UNORM}, {"BC4", DXGI_FORMAT_BC4_UNORM},
        {"BC5", DXGI_FORMAT_BC5_UNORM}, {"BC6H", DXGI_FORMAT_BC6H_UF16},
        {"BC7", DXGI_FORMAT_BC7_UNORM},
    };
    static const struct named_format packed[] = {
        {"B5G6R5", DXGI_FORMAT_B5G6R5_UNORM},
        {"B5G5R5A1", DXGI_FORMAT_B5G5R5A1_UNORM},
        {"B4G4R4A4", DXGI_FORMAT_B4G4R4A4_UNORM},
    };
    const unsigned level = (unsigned)draws->gpu.level;
    pp_test_line(draws->run, "info: feature level %u_%u", level >> 12U, (level >> 8U) & 0xFU);
    print_support(draws, "compressed formats", compressed, 7U);
    print_support(draws, "16-bit formats", packed, 3U);
}

// ---- Rows and arguments ---------------------------------------------------------------------

struct row {
    const char *name;
    void (*draw)(struct draws *draws);
    bool by_default;
};

static const struct row rows[] = {
    {"textures", row_textures, true},
    {"linear", row_linear, true},
    {"formats", row_formats, true},
    {"blending", row_blending, true},
    {"buffers", row_buffers, true},
    {"targets", row_targets, true},
    {"updates", row_updates, true},
    {"depth", row_depth, true},
    {"bc", row_bc, false},
};

#define ROWS (sizeof rows / sizeof rows[0])

static void run_row(struct draws *draws, const struct row *row) {
    const unsigned before = draws->run->failures;
    draws->row = row->name;
    draws->printed = 0U;
    pp_test_line(draws->run, "draws: %s: drawing", row->name);
    start_state(draws);
    row->draw(draws);
    const HRESULT removed = ID3D11Device_GetDeviceRemovedReason(draws->gpu.device);
    (void)succeeded(draws, "the device after the row", removed);
    pp_test_line(draws->run, "draws: %s: %s", row->name,
                 pp_test_verdict(draws->run->failures == before));
}

// Takes one argument, or gives false for an unknown one.
static bool parse_argument(const char *argument, struct options *options) {
    if (strcmp(argument, "--warp") == 0) {
        options->warp = true;
    } else if (strcmp(argument, "--wrong-color") == 0) {
        options->wrong_color = true;
    } else {
        for (unsigned index = 0U; index < ROWS; index++) {
            if (strcmp(argument, rows[index].name) == 0) {
                options->rows |= 1U << index;
                return true;
            }
        }
        return false;
    }
    return true;
}

static void run_rows(struct draws *draws, const struct options *options) {
    for (unsigned index = 0U; index < ROWS; index++) {
        const bool named = (options->rows & (1U << index)) != 0U;
        bool chosen = named;
        if (options->rows == 0U) {
            chosen = rows[index].by_default;
        }
        if (chosen) {
            run_row(draws, &rows[index]);
        }
    }
}

int main(int argc, char **argv) {
    struct options options = {false, false, 0U};
    for (int index = 1; index < argc; index++) {
        if (!parse_argument(argv[index], &options)) {
            (void)fprintf(stderr, "d3d11_draws: unknown argument: %s\n", argv[index]);
            return 2;
        }
    }
    struct pp_test_run run = {"draws", 0U, false};
    pp_test_line(&run, "draws: an %s build", PP_TEST_ARCHITECTURE);
    static struct draws draws;
    draws.run = &run;
    draws.wrong_color = options.wrong_color;
    if (pp_quads_create_device(&run, &draws.gpu, options.warp, 0U)) {
        print_device(&draws);
        if (create_shared(&draws)) {
            run_rows(&draws, &options);
        } else {
            (void)pp_test_check(&run, false, "the shaders and resources of all rows");
        }
        release_shared(&draws);
    }
    pp_quads_release_device(&draws.gpu);
    return pp_test_finish(&run, 0);
}
