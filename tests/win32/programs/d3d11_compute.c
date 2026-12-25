// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3d11_compute.exe: compute shaders, instances, queries and command lists on Direct3D 11, as a
// 3D engine uses them, with every result read back and compared with what Direct3D's rules give.
// It has no window and no swap chain. The arguments name rows; without one every row but refused
// and predicate runs.
//
//   compute    structured and raw buffers, appending and consuming through a count in a buffer,
//              the counter of an append UAV, atomics in shared memory and in a buffer, typed UAVs,
//              writes into 2D and 3D textures, clears of UAVs, indirect dispatches and constants
//              that change between two dispatches. Each part prints a line before it runs and one
//              with its verdict
//   instances  instanced draws with start locations and data for each instance, SV_VertexID and
//              SV_InstanceID, a base vertex, both index sizes, a strip with a restart index,
//              indirect draws and SV_ClipDistance
//   queries    occlusion, an occlusion predicate, an event and timestamps
//   lists      deferred contexts and command lists, two of them recorded on two threads
//   refused    pipelines that are legal for Direct3D but that a Metal implementation may refuse
//              to build. What such a draw leaves in its half of the target is not judged. A normal
//              draw before it, one after it and one in a later frame must be right, and the process
//              must live. Each step has a device of its own and a name that runs it alone:
//              refused-input, refused-uint, refused-outputs, refused-no-pixel and refused-group.
//              Not run unless named, because a refused pipeline may end the program
//   predicate  draws that SetPredication skips. Not run unless named: DXMT does not implement it
//
// Wine's HLSL compiler knows neither AppendStructuredBuffer and ConsumeStructuredBuffer nor the
// counter methods of RWStructuredBuffer, and InterlockedAdd only as a function, not as a method of
// RWByteAddressBuffer. The shaders here keep to what it knows.
//
//   --warp         uses Microsoft's software device
//   --wrong-value  the first comparison of the run expects another value, so that the run must
//                  fail
//
// Each row prints a line before it draws, so that a crash names it, and one with its verdict.

#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11.h>

#include "d3d11_quads.h"
#include "test_output.h"

// The side of the target of the draws, and of one of its cells.
#define SIDE 64U
#define CELL 8U
#define CELLS_ACROSS (SIDE / CELL)
#define CELLS (CELLS_ACROSS * CELLS_ACROSS)

// How many wrong values of one row are printed. The others only count.
#define PRINTED_FAILURES_MAX 12U

// How long a query may take, and a thread that records a command list.
#define QUERY_LIMIT_MS 10000U
#define THREAD_LIMIT_MS 30000U

// The parts of a constant buffer that places a quad: left, top, right and bottom in pixels, a
// color and a depth.
struct quad_constants {
    float place[4];
    float tint[4];
    float depth[4];
};

// The quad of the constants. Its corners come from SV_VertexID, as a strip of four vertices.
static const char quad_hlsl[] =
    "struct pixel {\n"
    "    float4 position : SV_POSITION;\n"
    "    float4 color : COLOR0;\n"
    "};\n"
    "cbuffer quad : register(b0) {\n"
    "    float4 place;\n"
    "    float4 tint;\n"
    "    float4 depth;\n"
    "};\n"
    "pixel vs_place(uint vertex : SV_VertexID) {\n"
    "    float2 corner = float2(vertex & 1, vertex >> 1);\n"
    "    float2 at = lerp(place.xy, place.zw, corner);\n"
    "    pixel result;\n"
    "    result.position = float4(at.x / 32.0 - 1.0, 1.0 - at.y / 32.0, depth.x, 1.0);\n"
    "    result.color = tint;\n"
    "    return result;\n"
    "}\n"
    "float4 ps_color(pixel input) : SV_TARGET {\n"
    "    return input.color;\n"
    "}\n";

struct options {
    bool warp;
    bool wrong_value;
    unsigned rows;
    // The steps of the row refused that run.
    unsigned steps;
};

// What all rows use.
struct compute {
    struct pp_test_run *run;
    struct pp_quads_gpu gpu;
    struct pp_quads_texture screen;
    ID3D11VertexShader *place_shader;
    ID3D11PixelShader *color_shader;
    ID3D11Buffer *constants;
    bool warp;
    bool wrong_value;
    const char *row;
    unsigned printed;
    unsigned steps;
};

// ---- Comparing ------------------------------------------------------------------------------

static bool succeeded(struct compute *compute, const char *call, HRESULT result) {
    return pp_quads_succeeded(compute->run, &compute->gpu, call, result);
}

// Counts a failure and says whether its line is still to be printed.
static bool may_print(struct compute *compute) {
    if (compute->printed >= PRINTED_FAILURES_MAX) {
        compute->run->failures++;
        return false;
    }
    compute->printed++;
    return true;
}

// For --wrong-value: the first expected value of the run has its lowest bit flipped.
static uint32_t planted(struct compute *compute, uint32_t wanted) {
    if (compute->wrong_value) {
        compute->wrong_value = false;
        return wanted ^ 1U;
    }
    return wanted;
}

static void expect_word(struct compute *compute, const char *part, unsigned index, uint32_t is,
                        uint32_t wanted) {
    const uint32_t expected = planted(compute, wanted);
    if (is == expected || !may_print(compute)) {
        return;
    }
    char what[256];
    (void)snprintf(what, sizeof what, "%s: %s: element %u is %u (0x%08X), not %u (0x%08X)",
                   compute->row, part, index, (unsigned)is, (unsigned)is, (unsigned)expected,
                   (unsigned)expected);
    (void)pp_test_check(compute->run, false, what);
}

static void expect_words(struct compute *compute, const char *part, const uint32_t *is,
                         const uint32_t *wanted, unsigned count) {
    for (unsigned index = 0U; index < count; index++) {
        expect_word(compute, part, index, is[index], wanted[index]);
    }
}

// The bits of a float. The values here are all exact, so that they compare as bits.
static uint32_t bits_of(float value) {
    uint32_t bits = 0U;
    memcpy(&bits, &value, sizeof bits);
    return bits;
}

static bool same_color(struct pp_quads_color first, struct pp_quads_color second) {
    return (first.red == second.red && first.green == second.green && first.blue == second.blue &&
            first.alpha == second.alpha) != 0;
}

// Checks one pixel of a picture of width pixels across.
static void expect_pixel(struct compute *compute, const char *part, const uint8_t *pixels,
                         unsigned width, unsigned x, unsigned y, struct pp_quads_color wanted) {
    struct pp_quads_color is;
    memcpy(&is, pixels + ((((size_t)y * width) + x) * PP_QUADS_PIXEL_BYTES), sizeof is);
    struct pp_quads_color expected = wanted;
    expected.red = (uint8_t)planted(compute, wanted.red);
    if (same_color(is, expected) || !may_print(compute)) {
        return;
    }
    char what[256];
    (void)snprintf(what, sizeof what, "%s: %s: pixel (%u, %u) is %u %u %u %u, not %u %u %u %u",
                   compute->row, part, x, y, (unsigned)is.red, (unsigned)is.green,
                   (unsigned)is.blue, (unsigned)is.alpha, (unsigned)expected.red,
                   (unsigned)expected.green, (unsigned)expected.blue, (unsigned)expected.alpha);
    (void)pp_test_check(compute->run, false, what);
}

// What the clear of the target gives.
static const struct pp_quads_color background = {20U, 40U, 90U, 255U};

// The colors that the cells of the target should have.
struct cells {
    struct pp_quads_color at[CELLS];
};

static struct cells empty_cells(void) {
    struct cells cells;
    for (unsigned index = 0U; index < CELLS; index++) {
        cells.at[index] = background;
    }
    return cells;
}

// Two pixels of each of the first count cells of the target, near opposite corners.
static void expect_first_cells(struct compute *compute, const char *part, const struct cells *cells,
                               unsigned count) {
    static uint8_t pixels[(size_t)SIDE * SIDE * PP_QUADS_PIXEL_BYTES];
    if (!pp_quads_read(compute->run, &compute->gpu, compute->screen.texture, pixels)) {
        return;
    }
    for (unsigned index = 0U; index < count; index++) {
        const unsigned left = (index % CELLS_ACROSS) * CELL;
        const unsigned top = (index / CELLS_ACROSS) * CELL;
        expect_pixel(compute, part, pixels, SIDE, left + 1U, top + 1U, cells->at[index]);
        expect_pixel(compute, part, pixels, SIDE, left + 6U, top + 6U, cells->at[index]);
    }
}

static void expect_cells(struct compute *compute, const char *part, const struct cells *cells) {
    expect_first_cells(compute, part, cells, CELLS);
}

// ---- Resources ------------------------------------------------------------------------------

// A buffer with the views that a shader reads and writes it through; a view that is not asked for
// is NULL.
struct view {
    ID3D11Buffer *buffer;
    ID3D11ShaderResourceView *read;
    ID3D11UnorderedAccessView *write;
};

static void release_view(struct view *view) {
    PP_QUADS_RELEASE(view->write);
    PP_QUADS_RELEASE(view->read);
    PP_QUADS_RELEASE(view->buffer);
}

// A buffer in default memory.
static ID3D11Buffer *make_buffer(struct compute *compute, UINT bytes, UINT bind, UINT misc,
                                 UINT stride, const void *data) {
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = bytes,
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = bind,
        .MiscFlags = misc,
        .StructureByteStride = stride,
    };
    const D3D11_SUBRESOURCE_DATA initial = {.pSysMem = data};
    ID3D11Buffer *buffer = NULL;
    (void)succeeded(compute, "ID3D11Device::CreateBuffer",
                    ID3D11Device_CreateBuffer(compute->gpu.device, &description,
                                              data != NULL ? &initial : NULL, &buffer));
    return buffer;
}

static ID3D11UnorderedAccessView *make_buffer_uav(struct compute *compute, ID3D11Buffer *buffer,
                                                  DXGI_FORMAT format, UINT first, UINT elements,
                                                  UINT flags) {
    const D3D11_UNORDERED_ACCESS_VIEW_DESC description = {
        .Format = format,
        .ViewDimension = D3D11_UAV_DIMENSION_BUFFER,
        .Buffer = {.FirstElement = first, .NumElements = elements, .Flags = flags},
    };
    ID3D11UnorderedAccessView *view = NULL;
    if (buffer != NULL) {
        (void)succeeded(compute, "ID3D11Device::CreateUnorderedAccessView (buffer)",
                        ID3D11Device_CreateUnorderedAccessView(
                            compute->gpu.device, (ID3D11Resource *)buffer, &description, &view));
    }
    return view;
}

// A structured buffer of elements of stride bytes, read and written by shaders. The flags are
// those of its UAV, 0 or D3D11_BUFFER_UAV_FLAG_APPEND.
static bool make_structured(struct compute *compute, UINT elements, UINT stride, const void *data,
                            UINT flags, struct view *view) {
    *view = (struct view){NULL, NULL, NULL};
    view->buffer = make_buffer(compute, elements * stride,
                               (UINT)D3D11_BIND_SHADER_RESOURCE | (UINT)D3D11_BIND_UNORDERED_ACCESS,
                               D3D11_RESOURCE_MISC_BUFFER_STRUCTURED, stride, data);
    if (view->buffer == NULL ||
        !succeeded(compute, "ID3D11Device::CreateShaderResourceView (structured)",
                   ID3D11Device_CreateShaderResourceView(
                       compute->gpu.device, (ID3D11Resource *)view->buffer, NULL, &view->read))) {
        return false;
    }
    view->write = make_buffer_uav(compute, view->buffer, DXGI_FORMAT_UNKNOWN, 0U, elements, flags);
    return view->write != NULL;
}

// A buffer of words that shaders read and write by byte address.
static bool make_raw(struct compute *compute, UINT words, const void *data, struct view *view) {
    *view = (struct view){NULL, NULL, NULL};
    view->buffer = make_buffer(compute, words * (UINT)sizeof(uint32_t),
                               (UINT)D3D11_BIND_SHADER_RESOURCE | (UINT)D3D11_BIND_UNORDERED_ACCESS,
                               D3D11_RESOURCE_MISC_BUFFER_ALLOW_RAW_VIEWS, 0U, data);
    const D3D11_SHADER_RESOURCE_VIEW_DESC description = {
        .Format = DXGI_FORMAT_R32_TYPELESS,
        .ViewDimension = D3D11_SRV_DIMENSION_BUFFEREX,
        .BufferEx =
            {
                .FirstElement = 0U,
                .NumElements = words,
                .Flags = D3D11_BUFFEREX_SRV_FLAG_RAW,
            },
    };
    if (view->buffer == NULL || !succeeded(compute, "ID3D11Device::CreateShaderResourceView (raw)",
                                           ID3D11Device_CreateShaderResourceView(
                                               compute->gpu.device, (ID3D11Resource *)view->buffer,
                                               &description, &view->read))) {
        return false;
    }
    view->write = make_buffer_uav(compute, view->buffer, DXGI_FORMAT_R32_TYPELESS, 0U, words,
                                  D3D11_BUFFER_UAV_FLAG_RAW);
    return view->write != NULL;
}

// Reads the first bytes of a buffer back through a staging buffer. After a failure the bytes keep
// what they held.
static bool read_buffer(struct compute *compute, ID3D11Buffer *buffer, void *data, size_t bytes) {
    D3D11_BUFFER_DESC description;
    ID3D11Buffer_GetDesc(buffer, &description);
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.MiscFlags = 0U;
    description.StructureByteStride = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Buffer *staging = NULL;
    if (!succeeded(compute, "ID3D11Device::CreateBuffer (staging)",
                   ID3D11Device_CreateBuffer(compute->gpu.device, &description, NULL, &staging))) {
        return false;
    }
    ID3D11DeviceContext_CopyResource(compute->gpu.context, (ID3D11Resource *)staging,
                                     (ID3D11Resource *)buffer);
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    const bool read =
        succeeded(compute, "ID3D11DeviceContext::Map (staging buffer)",
                  ID3D11DeviceContext_Map(compute->gpu.context, (ID3D11Resource *)staging, 0U,
                                          D3D11_MAP_READ, 0U, &mapped));
    if (read) {
        memcpy(data, mapped.pData, bytes);
        ID3D11DeviceContext_Unmap(compute->gpu.context, (ID3D11Resource *)staging, 0U);
    }
    PP_QUADS_RELEASE(staging);
    return read;
}

// A 2D texture of four bytes a texel that a compute shader writes, and its UAV.
struct image {
    ID3D11Texture2D *texture;
    ID3D11UnorderedAccessView *write;
};

static void release_image(struct image *image) {
    PP_QUADS_RELEASE(image->write);
    PP_QUADS_RELEASE(image->texture);
}

static bool make_image(struct compute *compute, UINT side, DXGI_FORMAT format, const void *data,
                       struct image *image) {
    *image = (struct image){NULL, NULL};
    const D3D11_TEXTURE2D_DESC description = {
        .Width = side,
        .Height = side,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = format,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_UNORDERED_ACCESS,
    };
    const D3D11_SUBRESOURCE_DATA initial = {data, side * PP_QUADS_PIXEL_BYTES, 0U};
    return (succeeded(compute, "ID3D11Device::CreateTexture2D (UAV)",
                      ID3D11Device_CreateTexture2D(compute->gpu.device, &description,
                                                   data != NULL ? &initial : NULL,
                                                   &image->texture)) &&
            succeeded(compute, "ID3D11Device::CreateUnorderedAccessView (2D)",
                      ID3D11Device_CreateUnorderedAccessView(compute->gpu.device,
                                                             (ID3D11Resource *)image->texture, NULL,
                                                             &image->write))) != 0;
}

static ID3D11ComputeShader *compute_shader(struct compute *compute, const char *source,
                                           const char *entry) {
    ID3D10Blob *code = pp_quads_compile(compute->run, &compute->gpu, source, entry, "cs_5_0");
    ID3D11ComputeShader *shader = NULL;
    if (code != NULL) {
        (void)succeeded(
            compute, "ID3D11Device::CreateComputeShader",
            ID3D11Device_CreateComputeShader(compute->gpu.device, ID3D10Blob_GetBufferPointer(code),
                                             ID3D10Blob_GetBufferSize(code), NULL, &shader));
        PP_QUADS_RELEASE(code);
    }
    return shader;
}

// A vertex shader, and its code for an input layout when the caller asks for it.
static ID3D11VertexShader *vertex_shader(struct compute *compute, const char *source,
                                         const char *entry, ID3D10Blob **kept) {
    ID3D10Blob *code = pp_quads_compile(compute->run, &compute->gpu, source, entry, "vs_5_0");
    ID3D11VertexShader *shader = NULL;
    if (code != NULL) {
        (void)succeeded(
            compute, "ID3D11Device::CreateVertexShader",
            ID3D11Device_CreateVertexShader(compute->gpu.device, ID3D10Blob_GetBufferPointer(code),
                                            ID3D10Blob_GetBufferSize(code), NULL, &shader));
    }
    if (kept != NULL) {
        *kept = code;
    } else {
        PP_QUADS_RELEASE(code);
    }
    return shader;
}

static void dispatch(struct compute *compute, ID3D11ComputeShader *shader, UINT x, UINT y, UINT z) {
    ID3D11DeviceContext_CSSetShader(compute->gpu.context, shader, NULL, 0U);
    ID3D11DeviceContext_Dispatch(compute->gpu.context, x, y, z);
}

static void bind_uav(struct compute *compute, UINT slot, ID3D11UnorderedAccessView *view) {
    ID3D11DeviceContext_CSSetUnorderedAccessViews(compute->gpu.context, slot, 1U, &view, NULL);
}

static void bind_read(struct compute *compute, ID3D11ShaderResourceView *view) {
    ID3D11DeviceContext_CSSetShaderResources(compute->gpu.context, 0U, 1U, &view);
}

// Writes a dynamic buffer, over what it holds.
static bool write_dynamic(struct compute *compute, ID3D11DeviceContext *context,
                          ID3D11Buffer *buffer, const void *data, size_t bytes) {
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (!succeeded(compute, "ID3D11DeviceContext::Map",
                   ID3D11DeviceContext_Map(context, (ID3D11Resource *)buffer, 0U,
                                           D3D11_MAP_WRITE_DISCARD, 0U, &mapped))) {
        return false;
    }
    memcpy(mapped.pData, data, bytes);
    ID3D11DeviceContext_Unmap(context, (ID3D11Resource *)buffer, 0U);
    return true;
}

// ---- compute: buffers -----------------------------------------------------------------------

#define ITEMS 64U

static const char structured_hlsl[] =
    "struct item { uint a; uint b; float scale; uint tag; };\n"
    "struct made { uint sum; uint product; float scaled; uint tag; };\n"
    "cbuffer step : register(b0) { uint first; uint add; uint2 unused; };\n"
    "StructuredBuffer<item> source : register(t0);\n"
    "RWStructuredBuffer<made> result : register(u0);\n"
    "[numthreads(8, 1, 1)]\n"
    "void cs_structured(uint3 at : SV_DispatchThreadID) {\n"
    "    item from = source[at.x];\n"
    "    made to;\n"
    "    to.sum = from.a + from.b + add;\n"
    "    to.product = from.a * from.b;\n"
    "    to.scaled = from.scale * 4.0;\n"
    "    to.tag = from.tag ^ 0xffff;\n"
    "    result[first + at.x] = to;\n"
    "}\n";

struct item {
    uint32_t a;
    uint32_t b;
    float scale;
    uint32_t tag;
};

struct made {
    uint32_t sum;
    uint32_t product;
    float scaled;
    uint32_t tag;
};

#define MADE_WORDS 4U

// Two dispatches that write one half each. The constants change between them.
static void structured_dispatches(struct compute *compute, ID3D11ComputeShader *shader,
                                  ID3D11Buffer *constants) {
    static const uint32_t steps[2][4] = {{0U, 1000U, 0U, 0U}, {ITEMS, 5000U, 0U, 0U}};
    for (unsigned half = 0U; half < 2U; half++) {
        if (!write_dynamic(compute, compute->gpu.context, constants, steps[half],
                           sizeof steps[half])) {
            return;
        }
        ID3D11DeviceContext_CSSetConstantBuffers(compute->gpu.context, 0U, 1U, &constants);
        dispatch(compute, shader, ITEMS / 8U, 1U, 1U);
    }
}

static void structured_buffers(struct compute *compute) {
    struct item items[ITEMS];
    for (unsigned index = 0U; index < ITEMS; index++) {
        items[index] =
            (struct item){(3U * index) + 1U, index + 7U, (float)index * 0.25F, index * 11U};
    }
    struct view source = {NULL, NULL, NULL};
    struct view result = {NULL, NULL, NULL};
    ID3D11ComputeShader *shader = compute_shader(compute, structured_hlsl, "cs_structured");
    ID3D11Buffer *constants =
        pp_quads_buffer(compute->run, &compute->gpu, D3D11_USAGE_DYNAMIC,
                        D3D11_BIND_CONSTANT_BUFFER, 4U * sizeof(uint32_t), NULL);
    static struct made made[2U * ITEMS];
    memset(made, 0, sizeof made);
    if (shader != NULL && constants != NULL &&
        make_structured(compute, ITEMS, sizeof items[0], items, 0U, &source) &&
        make_structured(compute, 2U * ITEMS, sizeof made[0], made, 0U, &result)) {
        bind_read(compute, source.read);
        bind_uav(compute, 0U, result.write);
        structured_dispatches(compute, shader, constants);
        if (read_buffer(compute, result.buffer, made, sizeof made)) {
            for (unsigned index = 0U; index < 2U * ITEMS; index++) {
                const struct item from = items[index % ITEMS];
                const uint32_t add = index < ITEMS ? 1000U : 5000U;
                const uint32_t wanted[MADE_WORDS] = {
                    from.a + from.b + add,
                    from.a * from.b,
                    bits_of(from.scale * 4.0F),
                    from.tag ^ 0xFFFFU,
                };
                const uint32_t is[MADE_WORDS] = {
                    made[index].sum,
                    made[index].product,
                    bits_of(made[index].scaled),
                    made[index].tag,
                };
                char part[64];
                (void)snprintf(part, sizeof part, "structured buffers, structure %u", index);
                expect_words(compute, part, is, wanted, MADE_WORDS);
            }
        }
    }
    release_view(&result);
    release_view(&source);
    PP_QUADS_RELEASE(constants);
    PP_QUADS_RELEASE(shader);
}

static const char raw_hlsl[] = "ByteAddressBuffer source : register(t0);\n"
                               "RWByteAddressBuffer result : register(u0);\n"
                               "RWStructuredBuffer<uint> total : register(u1);\n"
                               "[numthreads(4, 1, 1)]\n"
                               "void cs_raw(uint3 at : SV_DispatchThreadID) {\n"
                               "    uint4 four = source.Load4((15 - at.x) * 16);\n"
                               "    result.Store4(at.x * 16, four + uint4(1, 2, 3, 4));\n"
                               "    InterlockedAdd(total[0], source.Load(at.x * 4));\n"
                               "}\n";

#define RAW_WORDS 64U
#define RAW_UNTOUCHED_AT 64U
#define RAW_RESULT_WORDS 65U
// The threads of cs_raw, each of which adds one word to the sum.
#define RAW_ADDED 16U

static void raw_buffers(struct compute *compute) {
    uint32_t words[RAW_WORDS];
    for (unsigned index = 0U; index < RAW_WORDS; index++) {
        words[index] = 0x1000U + (7U * index);
    }
    uint32_t before[RAW_RESULT_WORDS] = {0U};
    before[RAW_UNTOUCHED_AT] = 0xCAFEU;
    static const uint32_t start = 500U;
    struct view source = {NULL, NULL, NULL};
    struct view result = {NULL, NULL, NULL};
    struct view total = {NULL, NULL, NULL};
    ID3D11ComputeShader *shader = compute_shader(compute, raw_hlsl, "cs_raw");
    if (shader != NULL && make_raw(compute, RAW_WORDS, words, &source) &&
        make_raw(compute, RAW_RESULT_WORDS, before, &result) &&
        make_structured(compute, 1U, sizeof start, &start, 0U, &total)) {
        bind_read(compute, source.read);
        bind_uav(compute, 0U, result.write);
        bind_uav(compute, 1U, total.write);
        dispatch(compute, shader, RAW_ADDED / 4U, 1U, 1U);
        uint32_t wanted[RAW_RESULT_WORDS] = {0U};
        for (unsigned index = 0U; index < RAW_WORDS; index++) {
            wanted[index] = words[((15U - (index / 4U)) * 4U) + (index % 4U)] + (index % 4U) + 1U;
        }
        wanted[RAW_UNTOUCHED_AT] = before[RAW_UNTOUCHED_AT];
        uint32_t is[RAW_RESULT_WORDS] = {0U};
        if (read_buffer(compute, result.buffer, is, sizeof is)) {
            expect_words(compute, "ByteAddressBuffer into RWByteAddressBuffer", is, wanted,
                         RAW_RESULT_WORDS);
        }
        uint32_t sum = start;
        for (unsigned index = 0U; index < RAW_ADDED; index++) {
            sum += words[index];
        }
        uint32_t added = 0U;
        if (read_buffer(compute, total.buffer, &added, sizeof added)) {
            expect_word(compute, "InterlockedAdd of loads from a ByteAddressBuffer", 0U, added,
                        sum);
        }
    }
    release_view(&total);
    release_view(&result);
    release_view(&source);
    PP_QUADS_RELEASE(shader);
}

// Appending and consuming as AppendStructuredBuffer and ConsumeStructuredBuffer do it, with the
// count in a buffer of its own: InterlockedAdd gives each thread its slot.
static const char append_hlsl[] = "RWStructuredBuffer<uint> made : register(u0);\n"
                                  "RWStructuredBuffer<uint> count : register(u1);\n"
                                  "[numthreads(10, 1, 1)]\n"
                                  "void cs_append(uint3 at : SV_DispatchThreadID) {\n"
                                  "    if (at.x % 3 == 0) {\n"
                                  "        uint slot;\n"
                                  "        InterlockedAdd(count[0], 1, slot);\n"
                                  "        made[slot] = at.x;\n"
                                  "    }\n"
                                  "}\n";

// Adding 0xffffffff takes one from the count.
static const char consume_hlsl[] = "RWStructuredBuffer<uint> taken : register(u0);\n"
                                   "RWStructuredBuffer<uint> count : register(u1);\n"
                                   "RWStructuredBuffer<uint> marks : register(u2);\n"
                                   "[numthreads(1, 1, 1)]\n"
                                   "void cs_consume(uint3 at : SV_DispatchThreadID) {\n"
                                   "    uint before;\n"
                                   "    InterlockedAdd(count[0], 0xffffffffu, before);\n"
                                   "    InterlockedAdd(marks[taken[before - 1]], 1);\n"
                                   "}\n";

// The threads of cs_append, and the values that it appends: every third number below them.
#define APPEND_THREADS 100U
#define APPENDED 34U

static void expect_count(struct compute *compute, const struct view *count, uint32_t wanted,
                         const char *part) {
    uint32_t is = UINT32_MAX;
    if (read_buffer(compute, count->buffer, &is, sizeof is)) {
        expect_word(compute, part, 0U, is, wanted);
    }
}

static void consume_appended(struct compute *compute, ID3D11ComputeShader *consume,
                             const struct view *appended, const struct view *count) {
    static const uint32_t none[APPEND_THREADS] = {0U};
    struct view marks = {NULL, NULL, NULL};
    if (make_structured(compute, APPEND_THREADS, sizeof(uint32_t), none, 0U, &marks)) {
        bind_uav(compute, 0U, appended->write);
        bind_uav(compute, 1U, count->write);
        bind_uav(compute, 2U, marks.write);
        dispatch(compute, consume, APPENDED, 1U, 1U);
        expect_count(compute, count, 0U, "the count after consuming");
        uint32_t is[APPEND_THREADS] = {0U};
        uint32_t wanted[APPEND_THREADS] = {0U};
        for (unsigned index = 0U; index < APPEND_THREADS; index++) {
            wanted[index] = index % 3U == 0U ? 1U : 0U;
        }
        if (read_buffer(compute, marks.buffer, is, sizeof is)) {
            expect_words(compute, "times that each value was consumed", is, wanted, APPEND_THREADS);
        }
    }
    release_view(&marks);
}

static void append_and_consume(struct compute *compute) {
    static const uint32_t zero = 0U;
    struct view appended = {NULL, NULL, NULL};
    struct view count = {NULL, NULL, NULL};
    ID3D11ComputeShader *append = compute_shader(compute, append_hlsl, "cs_append");
    ID3D11ComputeShader *consume = compute_shader(compute, consume_hlsl, "cs_consume");
    if (append != NULL && consume != NULL &&
        make_structured(compute, APPEND_THREADS, sizeof(uint32_t), NULL, 0U, &appended) &&
        make_structured(compute, 1U, sizeof zero, &zero, 0U, &count)) {
        bind_uav(compute, 0U, appended.write);
        bind_uav(compute, 1U, count.write);
        dispatch(compute, append, APPEND_THREADS / 10U, 1U, 1U);
        expect_count(compute, &count, APPENDED, "the count after appending");
        consume_appended(compute, consume, &appended, &count);
    }
    release_view(&count);
    release_view(&appended);
    PP_QUADS_RELEASE(consume);
    PP_QUADS_RELEASE(append);
}

// What the counter of an append UAV is after CopyStructureCount into the second word of a buffer
// whose other words must stay.
static void expect_counter(struct compute *compute, ID3D11UnorderedAccessView *view,
                           uint32_t wanted, const char *part) {
    static const uint32_t before[4] = {0xAAAAAAAAU, 0xAAAAAAAAU, 0xAAAAAAAAU, 0xAAAAAAAAU};
    ID3D11Buffer *copy =
        make_buffer(compute, sizeof before, D3D11_BIND_SHADER_RESOURCE, 0U, 0U, before);
    if (copy == NULL) {
        return;
    }
    ID3D11DeviceContext_CopyStructureCount(compute->gpu.context, copy, sizeof before[0], view);
    const uint32_t expected[4] = {before[0], wanted, before[2], before[3]};
    uint32_t is[4] = {0U};
    if (read_buffer(compute, copy, is, sizeof is)) {
        expect_words(compute, part, is, expected, 4U);
    }
    PP_QUADS_RELEASE(copy);
}

// The counter that a UAV with the flag APPEND holds: binding the view sets it, or keeps it with
// -1, and CopyStructureCount reads it. No shader of Wine's compiler can change it.
static void append_counter(struct compute *compute) {
    static const UINT counts[4] = {APPENDED, ~0U, 7U, 0U};
    static const uint32_t wanted[4] = {APPENDED, APPENDED, 7U, 0U};
    static const char *const parts[4] = {
        "CopyStructureCount of a counter set to 34",
        "CopyStructureCount of a counter that binding with -1 keeps",
        "CopyStructureCount of a counter set to 7",
        "CopyStructureCount of a counter set to 0",
    };
    struct view appended = {NULL, NULL, NULL};
    if (make_structured(compute, APPEND_THREADS, sizeof(uint32_t), NULL,
                        D3D11_BUFFER_UAV_FLAG_APPEND, &appended)) {
        for (unsigned index = 0U; index < 4U; index++) {
            ID3D11DeviceContext_CSSetUnorderedAccessViews(compute->gpu.context, 0U, 1U,
                                                          &appended.write, &counts[index]);
            expect_counter(compute, appended.write, wanted[index], parts[index]);
        }
    }
    release_view(&appended);
}

static const char shared_hlsl[] =
    "groupshared uint total;\n"
    "groupshared uint kept[64];\n"
    "RWStructuredBuffer<uint> result : register(u0);\n"
    "[numthreads(64, 1, 1)]\n"
    "void cs_shared(uint3 at : SV_DispatchThreadID, uint3 group : SV_GroupID,\n"
    "               uint index : SV_GroupIndex) {\n"
    "    if (index == 0) {\n"
    "        total = 0;\n"
    "    }\n"
    "    GroupMemoryBarrierWithGroupSync();\n"
    "    InterlockedAdd(total, at.x + 1);\n"
    "    kept[index] = at.x * 3 + 5;\n"
    "    GroupMemoryBarrierWithGroupSync();\n"
    "    result[at.x] = kept[63 - index];\n"
    "    if (index == 0) {\n"
    "        result[256 + group.x] = total;\n"
    "    }\n"
    "    InterlockedAdd(result[260], at.x + 1);\n"
    "}\n";

#define SHARED_GROUPS 4U
#define GROUP_THREADS 64U
#define SHARED_THREADS (SHARED_GROUPS * GROUP_THREADS)
#define SHARED_WORDS (SHARED_THREADS + SHARED_GROUPS + 1U)

static void shared_memory(struct compute *compute) {
    static const uint32_t none[SHARED_WORDS] = {0U};
    struct view result = {NULL, NULL, NULL};
    ID3D11ComputeShader *shader = compute_shader(compute, shared_hlsl, "cs_shared");
    if (shader != NULL &&
        make_structured(compute, SHARED_WORDS, sizeof(uint32_t), none, 0U, &result)) {
        bind_uav(compute, 0U, result.write);
        dispatch(compute, shader, SHARED_GROUPS, 1U, 1U);
        uint32_t wanted[SHARED_WORDS] = {0U};
        for (unsigned index = 0U; index < SHARED_THREADS; index++) {
            const unsigned group = index / GROUP_THREADS;
            const unsigned other =
                (group * GROUP_THREADS) + (GROUP_THREADS - 1U - (index % GROUP_THREADS));
            wanted[index] = (other * 3U) + 5U;
            wanted[SHARED_THREADS + group] += index + 1U;
            wanted[SHARED_WORDS - 1U] += index + 1U;
        }
        uint32_t is[SHARED_WORDS] = {0U};
        if (read_buffer(compute, result.buffer, is, sizeof is)) {
            expect_words(compute, "groupshared memory and InterlockedAdd", is, wanted,
                         SHARED_WORDS);
        }
    }
    release_view(&result);
    PP_QUADS_RELEASE(shader);
}

// ---- compute: textures ----------------------------------------------------------------------

static const char typed_hlsl[] = "RWTexture2D<uint> counts : register(u0);\n"
                                 "RWTexture2D<float> heights : register(u1);\n"
                                 "RWBuffer<float> values : register(u2);\n"
                                 "[numthreads(8, 8, 1)]\n"
                                 "void cs_typed(uint3 at : SV_DispatchThreadID) {\n"
                                 "    counts[at.xy] = counts[at.xy] * 3 + 1;\n"
                                 "    heights[at.xy] = heights[at.xy] * 0.5 + 2.0;\n"
                                 "    values[at.y * 8 + at.x] = values[at.y * 8 + at.x] - 1.5;\n"
                                 "}\n";

#define TYPED_SIDE 8U
#define TYPED_TEXELS (TYPED_SIDE * TYPED_SIDE)

struct typed {
    struct image counts;
    struct image heights;
    ID3D11Buffer *values;
    ID3D11UnorderedAccessView *values_write;
};

// What the two dispatches leave: each one loads what the one before it stored.
static void expect_typed(struct compute *compute, const struct typed *typed) {
    uint32_t counts[TYPED_TEXELS] = {0U};
    float heights[TYPED_TEXELS] = {0.0F};
    float values[TYPED_TEXELS] = {0.0F};
    if (!pp_quads_read(compute->run, &compute->gpu, typed->counts.texture, (uint8_t *)counts) ||
        !pp_quads_read(compute->run, &compute->gpu, typed->heights.texture, (uint8_t *)heights) ||
        !read_buffer(compute, typed->values, values, sizeof values)) {
        return;
    }
    for (unsigned index = 0U; index < TYPED_TEXELS; index++) {
        const uint32_t count = (5U * index) + 2U;
        expect_word(compute, "a loaded and stored R32_UINT texture", index, counts[index],
                    (9U * count) + 4U);
        expect_word(compute, "a loaded and stored R32_FLOAT texture", index,
                    bits_of(heights[index]), bits_of(((float)index * 0.0625F) + 3.0F));
        expect_word(compute, "a loaded and stored R32_FLOAT buffer", index, bits_of(values[index]),
                    bits_of(((float)index * 2.0F) - 2.5F));
    }
}

static void typed_views(struct compute *compute) {
    uint32_t counts[TYPED_TEXELS];
    float heights[TYPED_TEXELS];
    float values[TYPED_TEXELS];
    for (unsigned index = 0U; index < TYPED_TEXELS; index++) {
        counts[index] = (5U * index) + 2U;
        heights[index] = (float)index * 0.25F;
        values[index] = ((float)index * 2.0F) + 0.5F;
    }
    struct typed typed = {{NULL, NULL}, {NULL, NULL}, NULL, NULL};
    ID3D11ComputeShader *shader = compute_shader(compute, typed_hlsl, "cs_typed");
    typed.values = make_buffer(compute, sizeof values, D3D11_BIND_UNORDERED_ACCESS, 0U, 0U, values);
    typed.values_write =
        make_buffer_uav(compute, typed.values, DXGI_FORMAT_R32_FLOAT, 0U, TYPED_TEXELS, 0U);
    if (shader != NULL && typed.values_write != NULL &&
        make_image(compute, TYPED_SIDE, DXGI_FORMAT_R32_UINT, counts, &typed.counts) &&
        make_image(compute, TYPED_SIDE, DXGI_FORMAT_R32_FLOAT, heights, &typed.heights)) {
        bind_uav(compute, 0U, typed.counts.write);
        bind_uav(compute, 1U, typed.heights.write);
        bind_uav(compute, 2U, typed.values_write);
        dispatch(compute, shader, 1U, 1U, 1U);
        dispatch(compute, shader, 1U, 1U, 1U);
        expect_typed(compute, &typed);
    }
    PP_QUADS_RELEASE(typed.values_write);
    PP_QUADS_RELEASE(typed.values);
    release_image(&typed.heights);
    release_image(&typed.counts);
    PP_QUADS_RELEASE(shader);
}

static const char image_hlsl[] =
    "RWTexture2D<unorm float4> image : register(u0);\n"
    "[numthreads(8, 8, 1)]\n"
    "void cs_image(uint3 at : SV_DispatchThreadID) {\n"
    "    image[at.xy] = float4(at.x * 16, at.y * 16, at.x + at.y, 255 - at.x) / 255.0;\n"
    "}\n";

static const char volume_hlsl[] = "RWTexture3D<uint> volume : register(u0);\n"
                                  "[numthreads(4, 4, 4)]\n"
                                  "void cs_volume(uint3 at : SV_DispatchThreadID) {\n"
                                  "    volume[at] = at.x + at.y * 10 + at.z * 100 + 1;\n"
                                  "}\n";

#define IMAGE_SIDE 16U

static void write_2d(struct compute *compute) {
    struct image image = {NULL, NULL};
    ID3D11ComputeShader *shader = compute_shader(compute, image_hlsl, "cs_image");
    if (shader != NULL &&
        make_image(compute, IMAGE_SIDE, DXGI_FORMAT_R8G8B8A8_UNORM, NULL, &image)) {
        bind_uav(compute, 0U, image.write);
        dispatch(compute, shader, IMAGE_SIDE / 8U, IMAGE_SIDE / 8U, 1U);
        static uint8_t pixels[(size_t)IMAGE_SIDE * IMAGE_SIDE * PP_QUADS_PIXEL_BYTES];
        if (pp_quads_read(compute->run, &compute->gpu, image.texture, pixels)) {
            for (unsigned index = 0U; index < IMAGE_SIDE * IMAGE_SIDE; index++) {
                const unsigned x = index % IMAGE_SIDE;
                const unsigned y = index / IMAGE_SIDE;
                const struct pp_quads_color wanted = {
                    (uint8_t)(16U * x),
                    (uint8_t)(16U * y),
                    (uint8_t)(x + y),
                    (uint8_t)(255U - x),
                };
                expect_pixel(compute, "a write into RWTexture2D of R8G8B8A8_UNORM", pixels,
                             IMAGE_SIDE, x, y, wanted);
            }
        }
    }
    release_image(&image);
    PP_QUADS_RELEASE(shader);
}

// A volume whose sides differ, so that swapped axes show.
#define VOLUME_WIDTH 8U
#define VOLUME_HEIGHT 4U
#define VOLUME_DEPTH 4U
#define VOXELS (VOLUME_WIDTH * VOLUME_HEIGHT * VOLUME_DEPTH)

static bool read_volume(struct compute *compute, ID3D11Texture3D *texture, uint32_t *voxels) {
    D3D11_TEXTURE3D_DESC description;
    ID3D11Texture3D_GetDesc(texture, &description);
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Texture3D *staging = NULL;
    if (!succeeded(
            compute, "ID3D11Device::CreateTexture3D (staging)",
            ID3D11Device_CreateTexture3D(compute->gpu.device, &description, NULL, &staging))) {
        return false;
    }
    ID3D11DeviceContext_CopyResource(compute->gpu.context, (ID3D11Resource *)staging,
                                     (ID3D11Resource *)texture);
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    const bool read =
        succeeded(compute, "ID3D11DeviceContext::Map (staging volume)",
                  ID3D11DeviceContext_Map(compute->gpu.context, (ID3D11Resource *)staging, 0U,
                                          D3D11_MAP_READ, 0U, &mapped));
    if (read) {
        for (size_t line = 0U; line < (size_t)VOLUME_HEIGHT * VOLUME_DEPTH; line++) {
            const uint8_t *from = (const uint8_t *)mapped.pData +
                                  ((line / VOLUME_HEIGHT) * mapped.DepthPitch) +
                                  ((line % VOLUME_HEIGHT) * mapped.RowPitch);
            memcpy(voxels + (line * VOLUME_WIDTH), from, VOLUME_WIDTH * sizeof *voxels);
        }
        ID3D11DeviceContext_Unmap(compute->gpu.context, (ID3D11Resource *)staging, 0U);
    }
    PP_QUADS_RELEASE(staging);
    return read;
}

// The writes of a compute shader into a volume, and then a clear of it.
static void use_volume(struct compute *compute, ID3D11ComputeShader *shader,
                       ID3D11Texture3D *texture, ID3D11UnorderedAccessView *view) {
    uint32_t voxels[VOXELS] = {0U};
    bind_uav(compute, 0U, view);
    dispatch(compute, shader, VOLUME_WIDTH / 4U, VOLUME_HEIGHT / 4U, VOLUME_DEPTH / 4U);
    if (read_volume(compute, texture, voxels)) {
        for (unsigned index = 0U; index < VOXELS; index++) {
            const unsigned x = index % VOLUME_WIDTH;
            const unsigned y = (index / VOLUME_WIDTH) % VOLUME_HEIGHT;
            const unsigned z = index / (VOLUME_WIDTH * VOLUME_HEIGHT);
            expect_word(compute, "a write into RWTexture3D", index, voxels[index],
                        x + (10U * y) + (100U * z) + 1U);
        }
    }
    static const UINT nine[4] = {9U, 9U, 9U, 9U};
    ID3D11DeviceContext_ClearUnorderedAccessViewUint(compute->gpu.context, view, nine);
    if (read_volume(compute, texture, voxels)) {
        for (unsigned index = 0U; index < VOXELS; index++) {
            expect_word(compute, "ClearUnorderedAccessViewUint of a volume", index, voxels[index],
                        nine[0]);
        }
    }
}

static void write_3d(struct compute *compute) {
    const D3D11_TEXTURE3D_DESC description = {
        .Width = VOLUME_WIDTH,
        .Height = VOLUME_HEIGHT,
        .Depth = VOLUME_DEPTH,
        .MipLevels = 1U,
        .Format = DXGI_FORMAT_R32_UINT,
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_UNORDERED_ACCESS,
    };
    ID3D11Texture3D *texture = NULL;
    ID3D11UnorderedAccessView *view = NULL;
    ID3D11ComputeShader *shader = compute_shader(compute, volume_hlsl, "cs_volume");
    if (shader != NULL &&
        succeeded(
            compute, "ID3D11Device::CreateTexture3D",
            ID3D11Device_CreateTexture3D(compute->gpu.device, &description, NULL, &texture)) &&
        succeeded(compute, "ID3D11Device::CreateUnorderedAccessView (3D)",
                  ID3D11Device_CreateUnorderedAccessView(compute->gpu.device,
                                                         (ID3D11Resource *)texture, NULL, &view))) {
        use_volume(compute, shader, texture, view);
    }
    PP_QUADS_RELEASE(view);
    PP_QUADS_RELEASE(texture);
    PP_QUADS_RELEASE(shader);
}

// ---- compute: clears ------------------------------------------------------------------------

#define CLEARED_WORDS 16U
#define CLEARED_FIRST 4U
#define CLEARED_COUNT 8U

// A clear of a view that covers a part of a buffer leaves the rest.
static void clear_part_of_buffer(struct compute *compute) {
    uint32_t before[CLEARED_WORDS];
    uint32_t wanted[CLEARED_WORDS];
    static const UINT values[4] = {0x12345678U, 1U, 2U, 3U};
    for (unsigned index = 0U; index < CLEARED_WORDS; index++) {
        before[index] = index + 1U;
        const bool inside = (index >= CLEARED_FIRST && index < CLEARED_FIRST + CLEARED_COUNT) != 0;
        wanted[index] = inside ? values[0] : before[index];
    }
    struct view buffer = {NULL, NULL, NULL};
    ID3D11UnorderedAccessView *part = NULL;
    if (make_structured(compute, CLEARED_WORDS, sizeof(uint32_t), before, 0U, &buffer)) {
        part = make_buffer_uav(compute, buffer.buffer, DXGI_FORMAT_UNKNOWN, CLEARED_FIRST,
                               CLEARED_COUNT, 0U);
    }
    if (part != NULL) {
        ID3D11DeviceContext_ClearUnorderedAccessViewUint(compute->gpu.context, part, values);
        uint32_t is[CLEARED_WORDS] = {0U};
        if (read_buffer(compute, buffer.buffer, is, sizeof is)) {
            expect_words(compute, "ClearUnorderedAccessViewUint of a part of a buffer", is, wanted,
                         CLEARED_WORDS);
        }
    }
    PP_QUADS_RELEASE(part);
    release_view(&buffer);
}

static void clear_raw_buffer(struct compute *compute) {
    static const uint32_t before[CLEARED_WORDS] = {0U};
    static const UINT values[4] = {0xABCD0123U, 1U, 2U, 3U};
    struct view buffer = {NULL, NULL, NULL};
    if (make_raw(compute, CLEARED_WORDS, before, &buffer)) {
        ID3D11DeviceContext_ClearUnorderedAccessViewUint(compute->gpu.context, buffer.write,
                                                         values);
        uint32_t is[CLEARED_WORDS] = {0U};
        if (read_buffer(compute, buffer.buffer, is, sizeof is)) {
            for (unsigned index = 0U; index < CLEARED_WORDS; index++) {
                expect_word(compute, "ClearUnorderedAccessViewUint of a raw buffer", index,
                            is[index], values[0]);
            }
        }
    }
    release_view(&buffer);
}

// A clear of an 8 x 8 texture, with the integer form for R32_UINT and the float form otherwise,
// and the word that every texel must have then.
static void clear_image(struct compute *compute, DXGI_FORMAT format, const float values[4],
                        uint32_t wanted, const char *part) {
    static const UINT integers[4] = {77U, 1U, 2U, 3U};
    struct image image = {NULL, NULL};
    if (make_image(compute, TYPED_SIDE, format, NULL, &image)) {
        if (format == DXGI_FORMAT_R32_UINT) {
            ID3D11DeviceContext_ClearUnorderedAccessViewUint(compute->gpu.context, image.write,
                                                             integers);
        } else {
            ID3D11DeviceContext_ClearUnorderedAccessViewFloat(compute->gpu.context, image.write,
                                                              values);
        }
        uint32_t texels[TYPED_TEXELS] = {0U};
        if (pp_quads_read(compute->run, &compute->gpu, image.texture, (uint8_t *)texels)) {
            for (unsigned index = 0U; index < TYPED_TEXELS; index++) {
                expect_word(compute, part, index, texels[index], wanted);
            }
        }
    }
    release_image(&image);
}

static void clear_views(struct compute *compute) {
    static const float quarter[4] = {0.25F, 1.0F, 1.0F, 1.0F};
    static const float mixed[4] = {0.2F, 0.4F, 0.6F, 0.8F};
    clear_part_of_buffer(compute);
    clear_raw_buffer(compute);
    clear_image(compute, DXGI_FORMAT_R32_UINT, quarter, 77U,
                "ClearUnorderedAccessViewUint of R32_UINT");
    clear_image(compute, DXGI_FORMAT_R32_FLOAT, quarter, bits_of(0.25F),
                "ClearUnorderedAccessViewFloat of R32_FLOAT");
    // 51, 102, 153 and 204, the red byte lowest.
    clear_image(compute, DXGI_FORMAT_R8G8B8A8_UNORM, mixed, 0xCC996633U,
                "ClearUnorderedAccessViewFloat of R8G8B8A8_UNORM");
}

// ---- compute: indirect dispatches -----------------------------------------------------------

static const char mark_hlsl[] = "RWStructuredBuffer<uint> marks : register(u0);\n"
                                "[numthreads(4, 4, 1)]\n"
                                "void cs_mark(uint3 at : SV_DispatchThreadID) {\n"
                                "    uint index = at.x + at.y * 16 + at.z * 256;\n"
                                "    marks[index] = index + 1;\n"
                                "}\n";

static const char arguments_hlsl[] = "RWBuffer<uint> arguments : register(u0);\n"
                                     "[numthreads(1, 1, 1)]\n"
                                     "void cs_arguments() {\n"
                                     "    arguments[0] = 2;\n"
                                     "    arguments[1] = 3;\n"
                                     "    arguments[2] = 1;\n"
                                     "}\n";

#define MARKS 512U

// The threads of x by y by z groups of cs_mark have left their marks, and no other thread.
static void expect_marks(struct compute *compute, const struct view *marks, unsigned x, unsigned y,
                         unsigned z, const char *part) {
    static uint32_t is[MARKS];
    memset(is, 0, sizeof is);
    if (!read_buffer(compute, marks->buffer, is, sizeof is)) {
        return;
    }
    for (unsigned index = 0U; index < MARKS; index++) {
        const bool inside =
            (index % 16U < 4U * x && (index / 16U) % 16U < 4U * y && index / 256U < z) != 0;
        expect_word(compute, part, index, is[index], inside ? index + 1U : 0U);
    }
}

// Arguments of the CPU that start at the fourth word, and then arguments that a compute shader
// writes.
static void dispatch_both_ways(struct compute *compute, ID3D11ComputeShader *mark,
                               ID3D11ComputeShader *write, const struct view *marks,
                               ID3D11Buffer *arguments, ID3D11UnorderedAccessView *view) {
    ID3D11DeviceContext *context = compute->gpu.context;
    static const UINT zero[4] = {0U, 0U, 0U, 0U};
    bind_uav(compute, 0U, marks->write);
    ID3D11DeviceContext_CSSetShader(context, mark, NULL, 0U);
    ID3D11DeviceContext_DispatchIndirect(context, arguments, 3U * sizeof(uint32_t));
    expect_marks(compute, marks, 3U, 2U, 2U, "DispatchIndirect with an offset");
    ID3D11DeviceContext_ClearUnorderedAccessViewUint(context, marks->write, zero);
    bind_uav(compute, 0U, view);
    dispatch(compute, write, 1U, 1U, 1U);
    bind_uav(compute, 0U, marks->write);
    ID3D11DeviceContext_CSSetShader(context, mark, NULL, 0U);
    ID3D11DeviceContext_DispatchIndirect(context, arguments, 0U);
    expect_marks(compute, marks, 2U, 3U, 1U, "DispatchIndirect with arguments of a compute shader");
}

static void indirect_dispatches(struct compute *compute) {
    static const uint32_t counts[6] = {9U, 9U, 9U, 3U, 2U, 2U};
    static const uint32_t none[MARKS] = {0U};
    struct view marks = {NULL, NULL, NULL};
    ID3D11ComputeShader *mark = compute_shader(compute, mark_hlsl, "cs_mark");
    ID3D11ComputeShader *write = compute_shader(compute, arguments_hlsl, "cs_arguments");
    ID3D11Buffer *arguments = make_buffer(compute, sizeof counts, D3D11_BIND_UNORDERED_ACCESS,
                                          D3D11_RESOURCE_MISC_DRAWINDIRECT_ARGS, 0U, counts);
    ID3D11UnorderedAccessView *view =
        make_buffer_uav(compute, arguments, DXGI_FORMAT_R32_UINT, 0U, 6U, 0U);
    if (mark != NULL && write != NULL && view != NULL &&
        make_structured(compute, MARKS, sizeof(uint32_t), none, 0U, &marks)) {
        dispatch_both_ways(compute, mark, write, &marks, arguments, view);
    }
    release_view(&marks);
    PP_QUADS_RELEASE(view);
    PP_QUADS_RELEASE(arguments);
    PP_QUADS_RELEASE(write);
    PP_QUADS_RELEASE(mark);
}

// A part of the row compute. A shader that does not compile fails its part, and the others run.
struct part {
    const char *name;
    void (*run)(struct compute *compute);
};

static const struct part compute_parts[] = {
    {"structured buffers", structured_buffers},
    {"raw buffers", raw_buffers},
    {"append and consume", append_and_consume},
    {"the counter of an append buffer", append_counter},
    {"groupshared memory", shared_memory},
    {"typed views", typed_views},
    {"writes into a 2D texture", write_2d},
    {"writes into a 3D texture", write_3d},
    {"clears of UAVs", clear_views},
    {"indirect dispatches", indirect_dispatches},
};

static void row_compute(struct compute *compute) {
    for (unsigned index = 0U; index < sizeof compute_parts / sizeof compute_parts[0]; index++) {
        const struct part *part = &compute_parts[index];
        const unsigned before = compute->run->failures;
        compute->printed = 0U;
        pp_test_line(compute->run, "compute: compute: %s: dispatching", part->name);
        ID3D11DeviceContext_ClearState(compute->gpu.context);
        part->run(compute);
        pp_test_line(compute->run, "compute: compute: %s: %s", part->name,
                     pp_test_verdict(compute->run->failures == before));
    }
}

// ---- Quads of constants ---------------------------------------------------------------------

// The target, the whole of it as the viewport, on a context.
static void bind_screen(struct compute *compute, ID3D11DeviceContext *context,
                        ID3D11DepthStencilView *depth) {
    ID3D11DeviceContext_OMSetRenderTargets(context, 1U, &compute->screen.target, depth);
    const D3D11_VIEWPORT viewport = {
        .Width = (float)SIDE,
        .Height = (float)SIDE,
        .MaxDepth = 1.0F,
    };
    ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
}

static void clear_screen(struct compute *compute) {
    const float values[4] = {
        (float)background.red / 255.0F,
        (float)background.green / 255.0F,
        (float)background.blue / 255.0F,
        (float)background.alpha / 255.0F,
    };
    ID3D11DeviceContext_ClearRenderTargetView(compute->gpu.context, compute->screen.target, values);
}

// All that a quad of constants needs on a context.
static void bind_quads(struct compute *compute, ID3D11DeviceContext *context,
                       ID3D11Buffer *constants) {
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
    ID3D11DeviceContext_VSSetShader(context, compute->place_shader, NULL, 0U);
    ID3D11DeviceContext_PSSetShader(context, compute->color_shader, NULL, 0U);
    ID3D11DeviceContext_VSSetConstantBuffers(context, 0U, 1U, &constants);
    bind_screen(compute, context, NULL);
}

static struct quad_constants quad_of(struct pp_quads_rect place, struct pp_quads_color color,
                                     float z) {
    return (struct quad_constants){
        .place = {place.left, place.top, place.right, place.bottom},
        .tint =
            {
                (float)color.red / 255.0F,
                (float)color.green / 255.0F,
                (float)color.blue / 255.0F,
                (float)color.alpha / 255.0F,
            },
        .depth = {z, 0.0F, 0.0F, 0.0F},
    };
}

// Writes the constants of a quad and draws it with what is bound.
static void draw_quad(struct compute *compute, ID3D11DeviceContext *context,
                      ID3D11Buffer *constants, struct pp_quads_rect place,
                      struct pp_quads_color color, float z) {
    const struct quad_constants values = quad_of(place, color, z);
    if (write_dynamic(compute, context, constants, &values, sizeof values)) {
        ID3D11DeviceContext_Draw(context, PP_QUADS_STRIP_VERTICES, 0U);
    }
}

static struct pp_quads_rect cell_rect(unsigned index) {
    const unsigned column = index % CELLS_ACROSS;
    const unsigned line = index / CELLS_ACROSS;
    const float left = (float)(column * CELL);
    const float top = (float)(line * CELL);
    return (struct pp_quads_rect){left, top, left + (float)CELL, top + (float)CELL};
}

// ---- instances ------------------------------------------------------------------------------

// Positions are in cells of 8 pixels of the target.
#define CELL_HLSL                                                                                  \
    "struct pixel {\n"                                                                             \
    "    float4 position : SV_POSITION;\n"                                                         \
    "    float4 color : COLOR0;\n"                                                                 \
    "};\n"                                                                                         \
    "float4 at_cell(float2 cell) {\n"                                                              \
    "    return float4(cell.x / 4.0 - 1.0, 1.0 - cell.y / 4.0, 0.0, 1.0);\n"                       \
    "}\n"

static const char instance_hlsl[] = CELL_HLSL
    "pixel vs_instance(float2 corner : POSITION, float2 cell : CELL, float4 color : COLOR,\n"
    "                  float4 tint : TINT) {\n"
    "    pixel result;\n"
    "    result.position = at_cell(cell + corner);\n"
    "    result.color = float4(color.rg, tint.b, 1.0);\n"
    "    return result;\n"
    "}\n";

// Direct3D adds StartVertexLocation, BaseVertexLocation and StartInstanceLocation to the places
// at which the input assembler reads vertex and instance data, but to neither SV_VertexID nor
// SV_InstanceID. SV_InstanceID starts at 0 in every draw. SV_VertexID counts from 0 in a Draw and
// is the value of the index buffer in a DrawIndexed. system_values() proves it: each table has
// other entries at the places that an added start or base would reach.
static const char ids_hlsl[] =
    CELL_HLSL "StructuredBuffer<float2> cells : register(t0);\n"
              "StructuredBuffer<float2> corners : register(t1);\n"
              "pixel vs_ids(uint vertex : SV_VertexID, uint instance : SV_InstanceID) {\n"
              "    pixel result;\n"
              "    result.position = at_cell(cells[instance] + corners[vertex]);\n"
              "    result.color = float4((instance * 60 + 40) / 255.0, 200 / 255.0, 0.0, 1.0);\n"
              "    return result;\n"
              "}\n";

// The strip quad is clipped where x is below 24 pixels and where y is above 40.
static const char clip_hlsl[] =
    "struct clipped {\n"
    "    float4 position : SV_POSITION;\n"
    "    float4 color : COLOR0;\n"
    "    float2 keep : SV_ClipDistance0;\n"
    "};\n"
    "clipped vs_clip(uint vertex : SV_VertexID) {\n"
    "    float2 at = float2(vertex & 1, vertex >> 1) * 32.0 + 16.0;\n"
    "    clipped result;\n"
    "    result.position = float4(at.x / 32.0 - 1.0, 1.0 - at.y / 32.0, 0.0, 1.0);\n"
    "    result.color = float4(1.0, 1.0, 0.0, 1.0);\n"
    "    result.keep = float2(at.x - 24.0, 40.0 - at.y);\n"
    "    return result;\n"
    "}\n";

struct corner {
    float x;
    float y;
};

// The data of one instance: its cell, and its red and green.
struct instance {
    struct corner cell;
    uint8_t color[4];
};

#define INSTANCES 8U

// The vertices: 6 of a list quad three cells too low, which only a wrong start reads, 6 of the
// list quad of a cell, and 4 of the same quad as a strip.
#define LIST_START 6U
#define STRIP_BASE 12U

static const struct corner vertices[16] = {
    {0.0F, 3.0F}, {1.0F, 3.0F}, {0.0F, 4.0F}, {0.0F, 4.0F}, {1.0F, 3.0F}, {1.0F, 4.0F},
    {0.0F, 0.0F}, {1.0F, 0.0F}, {0.0F, 1.0F}, {0.0F, 1.0F}, {1.0F, 0.0F}, {1.0F, 1.0F},
    {0.0F, 0.0F}, {1.0F, 0.0F}, {0.0F, 1.0F}, {1.0F, 1.0F},
};

// Two quads of 2 x 2 cells with a gap of 2 cells between them, as strips.
static const struct corner strip_vertices[8] = {
    {0.0F, 0.0F}, {2.0F, 0.0F}, {0.0F, 2.0F}, {2.0F, 2.0F},
    {4.0F, 0.0F}, {6.0F, 0.0F}, {4.0F, 2.0F}, {6.0F, 2.0F},
};

// The first three indices are left out by a start index. The 16-bit ones count from the base
// vertex 12, the 32-bit ones from -4.
#define START_INDEX 3U
#define QUAD_INDICES 6U
static const uint16_t short_indices[START_INDEX + QUAD_INDICES] = {
    9U, 9U, 9U, 0U, 1U, 2U, 2U, 1U, 3U,
};
static const uint32_t long_indices[START_INDEX + QUAD_INDICES] = {
    0U, 0U, 0U, 16U, 17U, 18U, 18U, 17U, 19U,
};

// Two strips with the restart index between them.
#define STRIP_INDICES 9U
static const uint16_t short_strip[STRIP_INDICES] = {0U, 1U, 2U, 3U, 0xFFFFU, 4U, 5U, 6U, 7U};
static const uint32_t long_strip[STRIP_INDICES] = {0U, 1U, 2U, 3U, 0xFFFFFFFFU, 4U, 5U, 6U, 7U};

struct instancing {
    ID3D11VertexShader *shader;
    ID3D11InputLayout *layout;
    ID3D11Buffer *vertices;
    ID3D11Buffer *strip_vertices;
    ID3D11Buffer *instances;
    ID3D11Buffer *tints;
    ID3D11Buffer *short_indices;
    ID3D11Buffer *long_indices;
    ID3D11Buffer *short_strip;
    ID3D11Buffer *long_strip;
};

static void release_instancing(struct instancing *instancing) {
    PP_QUADS_RELEASE(instancing->long_strip);
    PP_QUADS_RELEASE(instancing->short_strip);
    PP_QUADS_RELEASE(instancing->long_indices);
    PP_QUADS_RELEASE(instancing->short_indices);
    PP_QUADS_RELEASE(instancing->tints);
    PP_QUADS_RELEASE(instancing->instances);
    PP_QUADS_RELEASE(instancing->strip_vertices);
    PP_QUADS_RELEASE(instancing->vertices);
    PP_QUADS_RELEASE(instancing->layout);
    PP_QUADS_RELEASE(instancing->shader);
}

static struct instance instance_of(unsigned index) {
    return (struct instance){
        {(float)index, 0.0F},
        {(uint8_t)(20U + (20U * index)), (uint8_t)(200U - (15U * index)), 0U, 0U},
    };
}

// The color of the instance whose data is entry number data and whose tint is entry number tint.
static struct pp_quads_color instance_color(unsigned data, unsigned tint) {
    const struct instance instance = instance_of(data);
    return (struct pp_quads_color){
        instance.color[0],
        instance.color[1],
        (uint8_t)(30U + (25U * tint)),
        255U,
    };
}

// The cells of a draw of count instances from the start location. The tint advances every
// second instance.
static void add_instances(struct cells *cells, unsigned start, unsigned count) {
    for (unsigned index = 0U; index < count; index++) {
        cells->at[start + index] = instance_color(start + index, start + (index / 2U));
    }
}

static ID3D11InputLayout *instance_layout(struct compute *compute, ID3D10Blob *code) {
    static const D3D11_INPUT_ELEMENT_DESC elements[] = {
        {"POSITION", 0U, DXGI_FORMAT_R32G32_FLOAT, 0U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {"CELL", 0U, DXGI_FORMAT_R32G32_FLOAT, 1U, 0U, D3D11_INPUT_PER_INSTANCE_DATA, 1U},
        {"COLOR", 0U, DXGI_FORMAT_R8G8B8A8_UNORM, 1U, 8U, D3D11_INPUT_PER_INSTANCE_DATA, 1U},
        {"TINT", 0U, DXGI_FORMAT_R8G8B8A8_UNORM, 2U, 0U, D3D11_INPUT_PER_INSTANCE_DATA, 2U},
    };
    ID3D11InputLayout *layout = NULL;
    (void)succeeded(compute, "ID3D11Device::CreateInputLayout (instances)",
                    ID3D11Device_CreateInputLayout(compute->gpu.device, elements, 4U,
                                                   ID3D10Blob_GetBufferPointer(code),
                                                   ID3D10Blob_GetBufferSize(code), &layout));
    return layout;
}

static bool create_instancing(struct compute *compute, struct instancing *made) {
    struct instance data[INSTANCES];
    uint8_t tints[INSTANCES][4];
    for (unsigned index = 0U; index < INSTANCES; index++) {
        data[index] = instance_of(index);
        memset(tints[index], 0, sizeof tints[index]);
        tints[index][2] = (uint8_t)(30U + (25U * index));
    }
    ID3D10Blob *code = NULL;
    made->shader = vertex_shader(compute, instance_hlsl, "vs_instance", &code);
    if (code != NULL) {
        made->layout = instance_layout(compute, code);
        PP_QUADS_RELEASE(code);
    }
    const UINT vertex = D3D11_BIND_VERTEX_BUFFER;
    const UINT index = D3D11_BIND_INDEX_BUFFER;
    made->vertices = make_buffer(compute, sizeof vertices, vertex, 0U, 0U, vertices);
    made->strip_vertices =
        make_buffer(compute, sizeof strip_vertices, vertex, 0U, 0U, strip_vertices);
    made->instances = make_buffer(compute, sizeof data, vertex, 0U, 0U, data);
    made->tints = make_buffer(compute, sizeof tints, vertex, 0U, 0U, tints);
    made->short_indices = make_buffer(compute, sizeof short_indices, index, 0U, 0U, short_indices);
    made->long_indices = make_buffer(compute, sizeof long_indices, index, 0U, 0U, long_indices);
    made->short_strip = make_buffer(compute, sizeof short_strip, index, 0U, 0U, short_strip);
    made->long_strip = make_buffer(compute, sizeof long_strip, index, 0U, 0U, long_strip);
    return (made->shader != NULL && made->layout != NULL && made->vertices != NULL &&
            made->strip_vertices != NULL && made->instances != NULL && made->tints != NULL &&
            made->short_indices != NULL && made->long_indices != NULL &&
            made->short_strip != NULL && made->long_strip != NULL) != 0;
}

// Binds the instanced pipeline with the vertex buffer of single cells and 16-bit indices.
static void bind_instancing(struct compute *compute, const struct instancing *instancing) {
    ID3D11DeviceContext *context = compute->gpu.context;
    ID3D11Buffer *const buffers[3] = {
        instancing->vertices,
        instancing->instances,
        instancing->tints,
    };
    static const UINT strides[3] = {sizeof(struct corner), sizeof(struct instance), 4U};
    static const UINT offsets[3] = {0U, 0U, 0U};
    ID3D11DeviceContext_IASetInputLayout(context, instancing->layout);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 3U, buffers, strides, offsets);
    ID3D11DeviceContext_IASetIndexBuffer(context, instancing->short_indices, DXGI_FORMAT_R16_UINT,
                                         0U);
    ID3D11DeviceContext_VSSetShader(context, instancing->shader, NULL, 0U);
    ID3D11DeviceContext_PSSetShader(context, compute->color_shader, NULL, 0U);
    bind_screen(compute, context, NULL);
}

static void direct_draws(struct compute *compute, const struct instancing *instancing) {
    ID3D11DeviceContext *context = compute->gpu.context;
    struct cells cells = empty_cells();
    bind_instancing(compute, instancing);
    clear_screen(compute);
    ID3D11DeviceContext_DrawInstanced(context, QUAD_INDICES, 4U, LIST_START, 3U);
    add_instances(&cells, 3U, 4U);
    expect_cells(compute, "DrawInstanced with a start vertex and a start instance", &cells);

    cells = empty_cells();
    clear_screen(compute);
    ID3D11DeviceContext_DrawIndexedInstanced(context, QUAD_INDICES, 3U, START_INDEX,
                                             (INT)STRIP_BASE, 2U);
    add_instances(&cells, 2U, 3U);
    expect_cells(compute, "DrawIndexedInstanced with 16-bit indices and a base vertex", &cells);

    cells = empty_cells();
    clear_screen(compute);
    ID3D11DeviceContext_IASetIndexBuffer(context, instancing->long_indices, DXGI_FORMAT_R32_UINT,
                                         0U);
    ID3D11DeviceContext_DrawIndexedInstanced(context, QUAD_INDICES, 2U, START_INDEX, -4, 6U);
    add_instances(&cells, 6U, 2U);
    expect_cells(compute, "DrawIndexedInstanced with 32-bit indices and a negative base vertex",
                 &cells);
}

static void restart_strips(struct compute *compute, const struct instancing *instancing) {
    static const unsigned covered[8] = {0U, 1U, 8U, 9U, 4U, 5U, 12U, 13U};
    ID3D11DeviceContext *context = compute->gpu.context;
    struct cells cells = empty_cells();
    for (unsigned index = 0U; index < 8U; index++) {
        cells.at[covered[index]] = instance_color(0U, 0U);
    }
    bind_instancing(compute, instancing);
    const UINT stride = sizeof(struct corner);
    const UINT offset = 0U;
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &instancing->strip_vertices, &stride,
                                           &offset);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
    clear_screen(compute);
    ID3D11DeviceContext_IASetIndexBuffer(context, instancing->short_strip, DXGI_FORMAT_R16_UINT,
                                         0U);
    ID3D11DeviceContext_DrawIndexed(context, STRIP_INDICES, 0U, 0);
    expect_cells(compute, "a strip with the 16-bit restart index", &cells);
    clear_screen(compute);
    ID3D11DeviceContext_IASetIndexBuffer(context, instancing->long_strip, DXGI_FORMAT_R32_UINT, 0U);
    ID3D11DeviceContext_DrawIndexed(context, STRIP_INDICES, 0U, 0);
    expect_cells(compute, "a strip with the 32-bit restart index", &cells);
}

// The words of the arguments of both indirect draws: DrawInstancedIndirect's four at word 4 and
// DrawIndexedInstancedIndirect's five at word 8.
#define ARGUMENT_WORDS 16U
#define PLAIN_AT (4U * (UINT)sizeof(uint32_t))
#define INDEXED_AT (8U * (UINT)sizeof(uint32_t))

static const char draw_arguments_hlsl[] =
    "RWBuffer<uint> arguments : register(u0);\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_draw_arguments() {\n"
    "    static const uint words[9] = { 6, 2, 6, 0, 6, 1, 3, 12, 7 };\n"
    "    for (uint index = 0; index < 9; index++) {\n"
    "        arguments[4 + index] = words[index];\n"
    "    }\n"
    "}\n";

static void draw_both_indirect(struct compute *compute, ID3D11Buffer *arguments) {
    ID3D11DeviceContext_DrawInstancedIndirect(compute->gpu.context, arguments, PLAIN_AT);
    ID3D11DeviceContext_DrawIndexedInstancedIndirect(compute->gpu.context, arguments, INDEXED_AT);
}

// Arguments that a compute shader writes over those of the CPU.
static void indirect_from_gpu(struct compute *compute, const struct instancing *instancing,
                              ID3D11Buffer *arguments) {
    ID3D11UnorderedAccessView *view =
        make_buffer_uav(compute, arguments, DXGI_FORMAT_R32_UINT, 0U, ARGUMENT_WORDS, 0U);
    ID3D11ComputeShader *shader = compute_shader(compute, draw_arguments_hlsl, "cs_draw_arguments");
    if (view != NULL && shader != NULL) {
        bind_uav(compute, 0U, view);
        dispatch(compute, shader, 1U, 1U, 1U);
        bind_uav(compute, 0U, NULL);
        struct cells cells = empty_cells();
        add_instances(&cells, 0U, 2U);
        add_instances(&cells, 7U, 1U);
        bind_instancing(compute, instancing);
        clear_screen(compute);
        draw_both_indirect(compute, arguments);
        expect_cells(compute, "indirect draws with arguments of a compute shader", &cells);
    }
    PP_QUADS_RELEASE(shader);
    PP_QUADS_RELEASE(view);
}

static void indirect_draws(struct compute *compute, const struct instancing *instancing) {
    // The words that no draw should read are large.
    static const uint32_t words[ARGUMENT_WORDS] = {
        99U, 99U, 99U, 99U, 6U, 3U, 6U, 1U, 6U, 2U, 3U, 12U, 5U, 99U, 99U, 99U,
    };
    ID3D11Buffer *arguments = make_buffer(compute, sizeof words, D3D11_BIND_UNORDERED_ACCESS,
                                          D3D11_RESOURCE_MISC_DRAWINDIRECT_ARGS, 0U, words);
    if (arguments != NULL) {
        struct cells cells = empty_cells();
        add_instances(&cells, 1U, 3U);
        add_instances(&cells, 5U, 2U);
        bind_instancing(compute, instancing);
        clear_screen(compute);
        draw_both_indirect(compute, arguments);
        expect_cells(compute, "DrawInstancedIndirect and DrawIndexedInstancedIndirect", &cells);
        indirect_from_gpu(compute, instancing, arguments);
    }
    PP_QUADS_RELEASE(arguments);
}

// The tables of the part "ids": the cell of each instance, and the corners of each vertex for the
// draw without and with indices.
struct ids {
    ID3D11VertexShader *shader;
    struct view cells;
    struct view list;
    struct view strip;
};

#define ID_CORNERS 16U
// The start locations of the draws of the part: an added one reaches the entries two cells lower.
#define ID_START_VERTEX 9U
#define ID_BASE_VERTEX 8U
#define ID_START_INSTANCE 5U

static bool create_ids(struct compute *compute, struct ids *ids) {
    struct corner cells[INSTANCES];
    for (unsigned index = 0U; index < INSTANCES; index++) {
        cells[index] = (struct corner){(float)index, 0.0F};
    }
    struct corner list[ID_CORNERS] = {{0.0F, 0.0F}};
    struct corner strip[ID_CORNERS] = {{0.0F, 0.0F}};
    for (unsigned index = 0U; index < QUAD_INDICES; index++) {
        list[index] = vertices[LIST_START + index];
        list[ID_START_VERTEX + index] = (struct corner){list[index].x, list[index].y + 2.0F};
    }
    for (unsigned index = 0U; index < PP_QUADS_STRIP_VERTICES; index++) {
        strip[index] = vertices[STRIP_BASE + index];
        strip[ID_BASE_VERTEX + index] = (struct corner){strip[index].x, strip[index].y + 2.0F};
    }
    ids->shader = vertex_shader(compute, ids_hlsl, "vs_ids", NULL);
    return (ids->shader != NULL &&
            make_structured(compute, INSTANCES, sizeof cells[0], cells, 0U, &ids->cells) &&
            make_structured(compute, ID_CORNERS, sizeof list[0], list, 0U, &ids->list) &&
            make_structured(compute, ID_CORNERS, sizeof strip[0], strip, 0U, &ids->strip)) != 0;
}

static void draw_ids(struct compute *compute, const struct ids *ids,
                     const struct instancing *instancing) {
    ID3D11DeviceContext *context = compute->gpu.context;
    ID3D11DeviceContext_ClearState(context);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ID3D11DeviceContext_VSSetShader(context, ids->shader, NULL, 0U);
    ID3D11DeviceContext_PSSetShader(context, compute->color_shader, NULL, 0U);
    bind_screen(compute, context, NULL);
    ID3D11ShaderResourceView *views[2] = {ids->cells.read, ids->list.read};
    ID3D11DeviceContext_VSSetShaderResources(context, 0U, 2U, views);
    struct cells cells = empty_cells();
    for (unsigned index = 0U; index < 3U; index++) {
        cells.at[index] = (struct pp_quads_color){(uint8_t)(40U + (60U * index)), 200U, 0U, 255U};
    }
    clear_screen(compute);
    ID3D11DeviceContext_DrawInstanced(context, QUAD_INDICES, 3U, ID_START_VERTEX,
                                      ID_START_INSTANCE);
    expect_cells(compute, "SV_VertexID and SV_InstanceID of a draw with start locations", &cells);
    views[1] = ids->strip.read;
    ID3D11DeviceContext_VSSetShaderResources(context, 0U, 2U, views);
    ID3D11DeviceContext_IASetIndexBuffer(context, instancing->short_indices, DXGI_FORMAT_R16_UINT,
                                         0U);
    cells.at[2] = background;
    clear_screen(compute);
    ID3D11DeviceContext_DrawIndexedInstanced(context, QUAD_INDICES, 2U, START_INDEX,
                                             (INT)ID_BASE_VERTEX, ID_START_INSTANCE);
    expect_cells(compute, "SV_VertexID and SV_InstanceID of an indexed draw with a base vertex",
                 &cells);
}

static void system_values(struct compute *compute, const struct instancing *instancing) {
    struct ids ids = {NULL, {NULL, NULL, NULL}, {NULL, NULL, NULL}, {NULL, NULL, NULL}};
    if (create_ids(compute, &ids)) {
        draw_ids(compute, &ids, instancing);
    }
    release_view(&ids.strip);
    release_view(&ids.list);
    release_view(&ids.cells);
    PP_QUADS_RELEASE(ids.shader);
}

// Pixels on both sides of each of the two planes.
static void expect_clipped(struct compute *compute) {
    static const unsigned kept[4][2] = {{24U, 16U}, {47U, 16U}, {24U, 39U}, {47U, 39U}};
    static const unsigned cut[6][2] = {
        {23U, 16U}, {23U, 39U}, {16U, 30U}, {24U, 40U}, {47U, 40U}, {30U, 47U},
    };
    static const struct pp_quads_color yellow = {255U, 255U, 0U, 255U};
    static uint8_t pixels[(size_t)SIDE * SIDE * PP_QUADS_PIXEL_BYTES];
    if (!pp_quads_read(compute->run, &compute->gpu, compute->screen.texture, pixels)) {
        return;
    }
    for (unsigned index = 0U; index < 4U; index++) {
        expect_pixel(compute, "SV_ClipDistance, kept", pixels, SIDE, kept[index][0], kept[index][1],
                     yellow);
    }
    for (unsigned index = 0U; index < 6U; index++) {
        expect_pixel(compute, "SV_ClipDistance, clipped", pixels, SIDE, cut[index][0],
                     cut[index][1], background);
    }
}

static void clip_distances(struct compute *compute) {
    ID3D11DeviceContext *context = compute->gpu.context;
    ID3D11VertexShader *shader = vertex_shader(compute, clip_hlsl, "vs_clip", NULL);
    if (shader != NULL) {
        ID3D11DeviceContext_ClearState(context);
        ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
        ID3D11DeviceContext_VSSetShader(context, shader, NULL, 0U);
        ID3D11DeviceContext_PSSetShader(context, compute->color_shader, NULL, 0U);
        bind_screen(compute, context, NULL);
        clear_screen(compute);
        ID3D11DeviceContext_Draw(context, PP_QUADS_STRIP_VERTICES, 0U);
        expect_clipped(compute);
    }
    PP_QUADS_RELEASE(shader);
}

static void row_instances(struct compute *compute) {
    struct instancing instancing = {NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL};
    if (create_instancing(compute, &instancing)) {
        direct_draws(compute, &instancing);
        restart_strips(compute, &instancing);
        indirect_draws(compute, &instancing);
        system_values(compute, &instancing);
        clip_distances(compute);
    }
    release_instancing(&instancing);
}

// ---- queries --------------------------------------------------------------------------------

// Asks until the query has ended, for no longer than the limit.
static bool query_data(struct compute *compute, void *query, void *data, UINT size,
                       const char *name) {
    const ULONGLONG start = GetTickCount64();
    HRESULT result = S_FALSE;
    for (;;) {
        result = ID3D11DeviceContext_GetData(compute->gpu.context, (ID3D11Asynchronous *)query,
                                             data, size, 0U);
        if (result != S_FALSE || GetTickCount64() - start >= QUERY_LIMIT_MS) {
            break;
        }
        Sleep(1U);
    }
    if (result == S_FALSE) {
        char what[128];
        (void)snprintf(what, sizeof what, "%s: %s did not end within %u ms", compute->row, name,
                       QUERY_LIMIT_MS);
        return pp_test_check(compute->run, false, what);
    }
    return succeeded(compute, name, result);
}

static ID3D11Query *make_query(struct compute *compute, D3D11_QUERY type) {
    const D3D11_QUERY_DESC description = {type, 0U};
    ID3D11Query *query = NULL;
    (void)succeeded(compute, "ID3D11Device::CreateQuery",
                    ID3D11Device_CreateQuery(compute->gpu.device, &description, &query));
    return query;
}

static void begin(struct compute *compute, void *query) {
    ID3D11DeviceContext_Begin(compute->gpu.context, (ID3D11Asynchronous *)query);
}

static void end(struct compute *compute, void *query) {
    ID3D11DeviceContext_End(compute->gpu.context, (ID3D11Asynchronous *)query);
}

static const struct pp_quads_color drawn = {230U, 120U, 20U, 255U};

static void quad(struct compute *compute, float left, float top, float right, float bottom,
                 float z) {
    draw_quad(compute, compute->gpu.context, compute->constants,
              (struct pp_quads_rect){left, top, right, bottom}, drawn, z);
}

static void expect_samples(struct compute *compute, ID3D11Query *query, uint32_t wanted,
                           const char *part) {
    UINT64 samples = UINT64_MAX;
    if (query_data(compute, query, &samples, sizeof samples, part)) {
        expect_word(compute, part, 0U, (uint32_t)samples, wanted);
        expect_word(compute, part, 1U, (uint32_t)(samples >> 32U), 0U);
    }
}

// Counts two quads, then a quad half behind a nearer one, then nothing. The nearer quad stays in
// the depth buffer for the predicates.
static void occlusion(struct compute *compute, ID3D11DepthStencilView *depth) {
    ID3D11Query *query = make_query(compute, D3D11_QUERY_OCCLUSION);
    if (query == NULL) {
        return;
    }
    begin(compute, query);
    quad(compute, 0.0F, 0.0F, 16.0F, 16.0F, 0.5F);
    quad(compute, 20.0F, 0.0F, 28.0F, 8.0F, 0.5F);
    end(compute, query);
    expect_samples(compute, query, (16U * 16U) + (8U * 8U), "occlusion of two quads");
    bind_screen(compute, compute->gpu.context, depth);
    ID3D11DeviceContext_ClearDepthStencilView(compute->gpu.context, depth, D3D11_CLEAR_DEPTH, 1.0F,
                                              0U);
    quad(compute, 0.0F, 0.0F, 16.0F, 32.0F, 0.25F);
    begin(compute, query);
    quad(compute, 8.0F, 0.0F, 24.0F, 16.0F, 0.5F);
    end(compute, query);
    expect_samples(compute, query, 8U * 16U, "occlusion with a depth test");
    begin(compute, query);
    end(compute, query);
    expect_samples(compute, query, 0U, "occlusion of no draw");
    PP_QUADS_RELEASE(query);
}

static ID3D11Predicate *make_predicate(struct compute *compute) {
    const D3D11_QUERY_DESC description = {D3D11_QUERY_OCCLUSION_PREDICATE, 0U};
    ID3D11Predicate *predicate = NULL;
    (void)succeeded(compute, "ID3D11Device::CreatePredicate",
                    ID3D11Device_CreatePredicate(compute->gpu.device, &description, &predicate));
    return predicate;
}

static void expect_predicate(struct compute *compute, ID3D11Predicate *predicate, uint32_t wanted,
                             const char *part) {
    BOOL any = 2;
    if (query_data(compute, predicate, &any, sizeof any, part)) {
        expect_word(compute, part, 0U, (uint32_t)any, wanted);
    }
}

// Draws are skipped when the predicate's result equals the value given with it.
static void predicated_draws(struct compute *compute, ID3D11Predicate *hidden,
                             ID3D11Predicate *seen) {
    ID3D11DeviceContext *context = compute->gpu.context;
    bind_screen(compute, context, NULL);
    clear_screen(compute);
    ID3D11Predicate *const predicates[5] = {hidden, hidden, seen, seen, NULL};
    static const BOOL values[5] = {FALSE, TRUE, FALSE, TRUE, FALSE};
    for (unsigned index = 0U; index < 5U; index++) {
        ID3D11DeviceContext_SetPredication(context, predicates[index], values[index]);
        draw_quad(compute, context, compute->constants, cell_rect(index), drawn, 0.0F);
    }
    ID3D11DeviceContext_SetPredication(context, NULL, FALSE);
    struct cells cells = empty_cells();
    cells.at[1] = drawn;
    cells.at[2] = drawn;
    cells.at[4] = drawn;
    expect_cells(compute, "draws under SetPredication, one cell for each", &cells);
}

// Two predicates, one of a quad behind the nearer one of the depth buffer and one of a quad that
// shows, and with skip the draws under SetPredication.
static void predicates(struct compute *compute, ID3D11DepthStencilView *depth, bool skip) {
    ID3D11Predicate *hidden = make_predicate(compute);
    ID3D11Predicate *seen = make_predicate(compute);
    if (hidden != NULL && seen != NULL) {
        bind_screen(compute, compute->gpu.context, depth);
        begin(compute, hidden);
        quad(compute, 0.0F, 0.0F, 8.0F, 8.0F, 0.5F);
        end(compute, hidden);
        begin(compute, seen);
        quad(compute, 40.0F, 40.0F, 48.0F, 48.0F, 0.5F);
        end(compute, seen);
        expect_predicate(compute, hidden, 0U, "a predicate of a hidden draw");
        expect_predicate(compute, seen, 1U, "a predicate of a visible draw");
        if (skip) {
            predicated_draws(compute, hidden, seen);
        }
    }
    PP_QUADS_RELEASE(seen);
    PP_QUADS_RELEASE(hidden);
}

static void event_query(struct compute *compute) {
    ID3D11Query *query = make_query(compute, D3D11_QUERY_EVENT);
    if (query == NULL) {
        return;
    }
    quad(compute, 0.0F, 0.0F, 64.0F, 64.0F, 0.0F);
    end(compute, query);
    BOOL done = FALSE;
    if (query_data(compute, query, &done, sizeof done, "an event query")) {
        expect_word(compute, "an event query", 0U, (uint32_t)done, 1U);
    }
    PP_QUADS_RELEASE(query);
}

// Only that the three queries end and that, on a clock that did not jump, the second time is not
// before the first.
static void read_timestamps(struct compute *compute, ID3D11Query *disjoint, ID3D11Query *first,
                            ID3D11Query *second) {
    // Each starts with a value that fails a check below, so that a GetData that answers and writes
    // nothing does not pass.
    D3D11_QUERY_DATA_TIMESTAMP_DISJOINT clock = {0U, FALSE};
    UINT64 before = UINT64_MAX;
    UINT64 after = 0U;
    if (!query_data(compute, disjoint, &clock, sizeof clock, "a timestamp disjoint query") ||
        !query_data(compute, first, &before, sizeof before, "the first timestamp") ||
        !query_data(compute, second, &after, sizeof after, "the second timestamp")) {
        return;
    }
    pp_test_line(compute->run, "info: timestamps: %llu ticks a second, disjoint %s",
                 (unsigned long long)clock.Frequency, clock.Disjoint ? "yes" : "no");
    if (!clock.Disjoint) {
        expect_word(compute, "a clock that is not disjoint has a frequency", 0U,
                    clock.Frequency != 0U ? 1U : 0U, 1U);
        expect_word(compute, "the second timestamp is not before the first", 0U,
                    after >= before ? 1U : 0U, 1U);
    }
}

static void timestamps(struct compute *compute) {
    ID3D11Query *disjoint = make_query(compute, D3D11_QUERY_TIMESTAMP_DISJOINT);
    ID3D11Query *first = make_query(compute, D3D11_QUERY_TIMESTAMP);
    ID3D11Query *second = make_query(compute, D3D11_QUERY_TIMESTAMP);
    if (disjoint != NULL && first != NULL && second != NULL) {
        begin(compute, disjoint);
        end(compute, first);
        quad(compute, 0.0F, 0.0F, 64.0F, 64.0F, 0.0F);
        end(compute, second);
        end(compute, disjoint);
        read_timestamps(compute, disjoint, first, second);
    }
    PP_QUADS_RELEASE(second);
    PP_QUADS_RELEASE(first);
    PP_QUADS_RELEASE(disjoint);
}

// A depth buffer of the size of the target.
static ID3D11DepthStencilView *make_depth(struct compute *compute) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = SIDE,
        .Height = SIDE,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_D32_FLOAT,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_DEPTH_STENCIL,
    };
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    ID3D11DepthStencilView *depth = NULL;
    if (pp_quads_create_texture(compute->run, &compute->gpu, &description, NULL, &texture)) {
        (void)succeeded(compute, "ID3D11Device::CreateDepthStencilView",
                        ID3D11Device_CreateDepthStencilView(
                            compute->gpu.device, (ID3D11Resource *)texture.texture, NULL, &depth));
    }
    // The view holds its texture.
    pp_quads_release_texture(&texture);
    return depth;
}

static void row_queries(struct compute *compute) {
    bind_quads(compute, compute->gpu.context, compute->constants);
    ID3D11DepthStencilView *depth = make_depth(compute);
    if (depth != NULL) {
        occlusion(compute, depth);
        predicates(compute, depth, false);
        event_query(compute);
        timestamps(compute);
    }
    PP_QUADS_RELEASE(depth);
}

// ---- predicate ------------------------------------------------------------------------------

static void row_predicate(struct compute *compute) {
    bind_quads(compute, compute->gpu.context, compute->constants);
    ID3D11DepthStencilView *depth = make_depth(compute);
    if (depth != NULL) {
        bind_screen(compute, compute->gpu.context, depth);
        ID3D11DeviceContext_ClearDepthStencilView(compute->gpu.context, depth, D3D11_CLEAR_DEPTH,
                                                  1.0F, 0U);
        quad(compute, 0.0F, 0.0F, 16.0F, 32.0F, 0.25F);
        predicates(compute, depth, true);
    }
    PP_QUADS_RELEASE(depth);
}

// ---- lists ----------------------------------------------------------------------------------

static const struct pp_quads_color list_first = {200U, 60U, 20U, 255U};
static const struct pp_quads_color list_second = {30U, 180U, 90U, 255U};
static const struct pp_quads_color list_after = {90U, 20U, 210U, 255U};

// What the parts of the row share: a deferred context, the dynamic constant buffer of the command
// lists, and a blend state that writes no channel, which only the immediate context holds.
struct lists {
    ID3D11DeviceContext *deferred;
    ID3D11Buffer *constants;
    ID3D11BlendState *no_writes;
};

static bool finish(struct compute *compute, ID3D11DeviceContext *context, BOOL restore,
                   ID3D11CommandList **list) {
    return succeeded(compute, "ID3D11DeviceContext::FinishCommandList",
                     ID3D11DeviceContext_FinishCommandList(context, restore, list));
}

// A list that sets its state and draws the first two cells, each after a Map with DISCARD.
static ID3D11CommandList *record_two_cells(struct compute *compute, const struct lists *lists) {
    ID3D11CommandList *list = NULL;
    bind_quads(compute, lists->deferred, lists->constants);
    draw_quad(compute, lists->deferred, lists->constants, cell_rect(0U), list_first, 0.0F);
    draw_quad(compute, lists->deferred, lists->constants, cell_rect(1U), list_second, 0.0F);
    (void)finish(compute, lists->deferred, FALSE, &list);
    return list;
}

// What is bound on a context: 1 for what the program bound, 0 for nothing, 2 for another thing.
static uint32_t bound(const void *is, const void *mine) {
    if (is == NULL) {
        return 0U;
    }
    return is == mine ? 1U : 2U;
}

// Checks what a context has bound: all of it when kept, or the default state.
static void expect_state(struct compute *compute, ID3D11DeviceContext *context,
                         D3D11_PRIMITIVE_TOPOLOGY primitives, const void *constants,
                         const void *blend, bool kept, const char *part) {
    D3D11_PRIMITIVE_TOPOLOGY topology = D3D11_PRIMITIVE_TOPOLOGY_UNDEFINED;
    ID3D11VertexShader *vertex = NULL;
    ID3D11PixelShader *pixel = NULL;
    ID3D11Buffer *buffer = NULL;
    ID3D11RenderTargetView *target = NULL;
    ID3D11BlendState *state = NULL;
    FLOAT factor[4] = {0.0F};
    UINT mask = 0U;
    ID3D11DeviceContext_IAGetPrimitiveTopology(context, &topology);
    ID3D11DeviceContext_VSGetShader(context, &vertex, NULL, NULL);
    ID3D11DeviceContext_PSGetShader(context, &pixel, NULL, NULL);
    ID3D11DeviceContext_VSGetConstantBuffers(context, 0U, 1U, &buffer);
    ID3D11DeviceContext_OMGetRenderTargets(context, 1U, &target, NULL);
    ID3D11DeviceContext_OMGetBlendState(context, &state, factor, &mask);
    const uint32_t wanted = kept ? 1U : 0U;
    const uint32_t is[6] = {
        (uint32_t)topology,
        bound(vertex, compute->place_shader),
        bound(pixel, compute->color_shader),
        bound(buffer, constants),
        bound(target, compute->screen.target),
        bound(state, blend),
    };
    const uint32_t expected[6] = {
        (uint32_t)primitives, wanted, wanted, wanted, wanted, blend != NULL ? wanted : 0U,
    };
    static const char *const names[6] = {
        "the topology",        "the vertex shader", "the pixel shader",
        "the constant buffer", "the target",        "the blend state",
    };
    for (unsigned index = 0U; index < 6U; index++) {
        char what[160];
        (void)snprintf(what, sizeof what, "%s: %s", part, names[index]);
        expect_word(compute, what, 0U, is[index], expected[index]);
    }
    PP_QUADS_RELEASE(vertex);
    PP_QUADS_RELEASE(pixel);
    PP_QUADS_RELEASE(buffer);
    PP_QUADS_RELEASE(target);
    PP_QUADS_RELEASE(state);
}

// With the state restored, the immediate context keeps what it had, and the list took none of it:
// its draws show although the immediate context writes no channel.
static void execute_and_restore(struct compute *compute, const struct lists *lists) {
    ID3D11DeviceContext *context = compute->gpu.context;
    ID3D11CommandList *list = record_two_cells(compute, lists);
    if (list == NULL) {
        return;
    }
    expect_state(compute, lists->deferred, D3D11_PRIMITIVE_TOPOLOGY_UNDEFINED, lists->constants,
                 NULL, false, "the deferred context after FinishCommandList without restore");
    bind_quads(compute, context, compute->constants);
    ID3D11DeviceContext_OMSetBlendState(context, lists->no_writes, NULL, 0xFFFFFFFFU);
    // Another topology than the list's, so that a restored one differs from a leftover one.
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_LINELIST);
    const struct quad_constants own = quad_of(cell_rect(2U), list_after, 0.0F);
    (void)write_dynamic(compute, context, compute->constants, &own, sizeof own);
    clear_screen(compute);
    ID3D11DeviceContext_ExecuteCommandList(context, list, TRUE);
    expect_state(compute, context, D3D11_PRIMITIVE_TOPOLOGY_LINELIST, compute->constants,
                 lists->no_writes, true, "the state after ExecuteCommandList with restore");
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
    ID3D11DeviceContext_Draw(context, PP_QUADS_STRIP_VERTICES, 0U);
    struct cells cells = empty_cells();
    cells.at[0] = list_first;
    cells.at[1] = list_second;
    expect_cells(compute, "a command list, and a draw with the restored blend state", &cells);
    ID3D11DeviceContext_OMSetBlendState(context, NULL, NULL, 0xFFFFFFFFU);
    ID3D11DeviceContext_Draw(context, PP_QUADS_STRIP_VERTICES, 0U);
    cells.at[2] = list_after;
    expect_cells(compute, "a draw with the restored constant buffer", &cells);
    PP_QUADS_RELEASE(list);
}

// Without restore the immediate context is in the default state after the list. The list can be
// executed again.
static void execute_without_restore(struct compute *compute, const struct lists *lists) {
    ID3D11DeviceContext *context = compute->gpu.context;
    ID3D11CommandList *list = record_two_cells(compute, lists);
    if (list == NULL) {
        return;
    }
    struct cells cells = empty_cells();
    cells.at[0] = list_first;
    cells.at[1] = list_second;
    for (unsigned time = 0U; time < 2U; time++) {
        bind_quads(compute, context, compute->constants);
        clear_screen(compute);
        ID3D11DeviceContext_ExecuteCommandList(context, list, FALSE);
        expect_state(compute, context, D3D11_PRIMITIVE_TOPOLOGY_UNDEFINED, compute->constants, NULL,
                     false, "the state after ExecuteCommandList without restore");
        expect_cells(compute, "a command list that is executed twice", &cells);
    }
    PP_QUADS_RELEASE(list);
}

// FinishCommandList with restore keeps the deferred context's state for the next list.
static void keep_deferred_state(struct compute *compute, const struct lists *lists) {
    ID3D11CommandList *first = NULL;
    ID3D11CommandList *second = NULL;
    bind_quads(compute, lists->deferred, lists->constants);
    draw_quad(compute, lists->deferred, lists->constants, cell_rect(0U), list_first, 0.0F);
    if (finish(compute, lists->deferred, TRUE, &first)) {
        expect_state(compute, lists->deferred, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP,
                     lists->constants, NULL, true,
                     "the deferred context after FinishCommandList with restore");
        draw_quad(compute, lists->deferred, lists->constants, cell_rect(1U), list_second, 0.0F);
        if (finish(compute, lists->deferred, FALSE, &second)) {
            clear_screen(compute);
            ID3D11DeviceContext_ExecuteCommandList(compute->gpu.context, first, FALSE);
            ID3D11DeviceContext_ExecuteCommandList(compute->gpu.context, second, FALSE);
            struct cells cells = empty_cells();
            cells.at[0] = list_first;
            cells.at[1] = list_second;
            expect_cells(compute, "a list recorded with the state that the last one kept", &cells);
        }
    }
    PP_QUADS_RELEASE(second);
    PP_QUADS_RELEASE(first);
}

// The cells of each of the two threads: the second starts at the middle of the first one's, so
// that the order of the lists shows.
#define THREAD_CELLS 16U
#define SECOND_FIRST_CELL 8U
#define ROUNDS 4U

// What a thread records, and what came of it. A thread prints nothing.
struct recorder {
    struct compute *compute;
    ID3D11DeviceContext *context;
    ID3D11Buffer *constants;
    ID3D11CommandList *list;
    unsigned number;
    unsigned round;
    HRESULT result;
};

static struct pp_quads_color recorded_color(unsigned number, unsigned round, unsigned index) {
    return (struct pp_quads_color){
        (uint8_t)(number == 0U ? 20U + (13U * index) : 20U),
        (uint8_t)(10U + (50U * round) + (20U * number)),
        (uint8_t)(number == 0U ? 250U : 40U + (13U * index)),
        255U,
    };
}

static DWORD WINAPI record_thread(void *argument) {
    struct recorder *recorder = argument;
    ID3D11DeviceContext *context = recorder->context;
    bind_quads(recorder->compute, context, recorder->constants);
    recorder->result = S_OK;
    for (unsigned index = 0U; index < THREAD_CELLS && SUCCEEDED(recorder->result); index++) {
        const struct quad_constants values =
            quad_of(cell_rect((recorder->number * SECOND_FIRST_CELL) + index),
                    recorded_color(recorder->number, recorder->round, index), 0.0F);
        D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
        recorder->result = ID3D11DeviceContext_Map(context, (ID3D11Resource *)recorder->constants,
                                                   0U, D3D11_MAP_WRITE_DISCARD, 0U, &mapped);
        if (SUCCEEDED(recorder->result)) {
            memcpy(mapped.pData, &values, sizeof values);
            ID3D11DeviceContext_Unmap(context, (ID3D11Resource *)recorder->constants, 0U);
            ID3D11DeviceContext_Draw(context, PP_QUADS_STRIP_VERTICES, 0U);
        }
    }
    if (SUCCEEDED(recorder->result)) {
        recorder->result = ID3D11DeviceContext_FinishCommandList(context, FALSE, &recorder->list);
    }
    return 0U;
}

// Runs the two threads and waits for them. A thread that does not end holds its context, so the
// program ends then.
static bool record_on_threads(struct compute *compute, struct recorder recorders[2]) {
    HANDLE threads[2] = {NULL, NULL};
    unsigned started = 0U;
    for (; started < 2U; started++) {
        threads[started] = CreateThread(NULL, 0U, record_thread, &recorders[started], 0U, NULL);
        if (!pp_test_check(compute->run, threads[started] != NULL, "lists: a thread starts")) {
            break;
        }
    }
    if (started > 0U &&
        WaitForMultipleObjects(started, threads, TRUE, THREAD_LIMIT_MS) != WAIT_OBJECT_0) {
        (void)pp_test_check(compute->run, false, "lists: the threads that record end in time");
        ExitProcess((UINT)pp_test_finish(compute->run, 0));
    }
    for (unsigned index = 0U; index < started; index++) {
        (void)CloseHandle(threads[index]);
    }
    return started == 2U;
}

static void execute_in_order(struct compute *compute, struct recorder recorders[2],
                             unsigned round) {
    if (!succeeded(compute, "recording on the first thread", recorders[0].result) ||
        !succeeded(compute, "recording on the second thread", recorders[1].result)) {
        return;
    }
    clear_screen(compute);
    struct cells cells = empty_cells();
    for (unsigned number = 0U; number < 2U; number++) {
        ID3D11DeviceContext_ExecuteCommandList(compute->gpu.context, recorders[number].list, FALSE);
        for (unsigned index = 0U; index < THREAD_CELLS; index++) {
            cells.at[(number * SECOND_FIRST_CELL) + index] = recorded_color(number, round, index);
        }
    }
    char part[96];
    (void)snprintf(part, sizeof part, "two lists recorded on two threads, round %u", round);
    expect_cells(compute, part, &cells);
}

// Two deferred contexts that write one dynamic constant buffer, each on a thread of its own.
static void two_threads(struct compute *compute, const struct lists *lists) {
    ID3D11DeviceContext *second = NULL;
    if (!succeeded(compute, "ID3D11Device::CreateDeferredContext (second)",
                   ID3D11Device_CreateDeferredContext(compute->gpu.device, 0U, &second))) {
        return;
    }
    for (unsigned round = 0U; round < ROUNDS; round++) {
        struct recorder recorders[2] = {
            {compute, lists->deferred, lists->constants, NULL, 0U, round, E_FAIL},
            {compute, second, lists->constants, NULL, 1U, round, E_FAIL},
        };
        if (record_on_threads(compute, recorders)) {
            execute_in_order(compute, recorders, round);
        }
        PP_QUADS_RELEASE(recorders[0].list);
        PP_QUADS_RELEASE(recorders[1].list);
    }
    PP_QUADS_RELEASE(second);
}

static void row_lists(struct compute *compute) {
    struct lists lists = {NULL, NULL, NULL};
    lists.constants =
        pp_quads_buffer(compute->run, &compute->gpu, D3D11_USAGE_DYNAMIC,
                        D3D11_BIND_CONSTANT_BUFFER, sizeof(struct quad_constants), NULL);
    D3D11_BLEND_DESC description = {0};
    description.RenderTarget[0].RenderTargetWriteMask = 0U;
    if (lists.constants != NULL &&
        succeeded(
            compute, "ID3D11Device::CreateBlendState",
            ID3D11Device_CreateBlendState(compute->gpu.device, &description, &lists.no_writes)) &&
        succeeded(compute, "ID3D11Device::CreateDeferredContext",
                  ID3D11Device_CreateDeferredContext(compute->gpu.device, 0U, &lists.deferred))) {
        execute_and_restore(compute, &lists);
        execute_without_restore(compute, &lists);
        keep_deferred_state(compute, &lists);
        two_threads(compute, &lists);
    }
    PP_QUADS_RELEASE(lists.deferred);
    PP_QUADS_RELEASE(lists.no_writes);
    PP_QUADS_RELEASE(lists.constants);
}

// ---- What all rows use ----------------------------------------------------------------------

// The shaders, the constant buffer and the target of the quads.
static bool create_shared(struct compute *compute) {
    compute->place_shader = vertex_shader(compute, quad_hlsl, "vs_place", NULL);
    compute->color_shader =
        pp_quads_pixel_shader(compute->run, &compute->gpu, quad_hlsl, "ps_color");
    compute->constants =
        pp_quads_buffer(compute->run, &compute->gpu, D3D11_USAGE_DYNAMIC,
                        D3D11_BIND_CONSTANT_BUFFER, sizeof(struct quad_constants), NULL);
    return (pp_quads_target(compute->run, &compute->gpu, SIDE, SIDE, DXGI_FORMAT_R8G8B8A8_UNORM,
                            &compute->screen) &&
            compute->place_shader != NULL && compute->color_shader != NULL &&
            compute->constants != NULL) != 0;
}

static void release_shared(struct compute *compute) {
    if (compute->gpu.context != NULL) {
        ID3D11DeviceContext_ClearState(compute->gpu.context);
    }
    pp_quads_release_texture(&compute->screen);
    PP_QUADS_RELEASE(compute->constants);
    PP_QUADS_RELEASE(compute->color_shader);
    PP_QUADS_RELEASE(compute->place_shader);
}

// ---- refused --------------------------------------------------------------------------------

// The vertex shader of the quad writes no TEXCOORD3.
static const char unwritten_hlsl[] = "struct more {\n"
                                     "    float4 position : SV_POSITION;\n"
                                     "    float4 color : COLOR0;\n"
                                     "    float4 extra : TEXCOORD3;\n"
                                     "};\n"
                                     "float4 ps_unwritten(more input) : SV_TARGET {\n"
                                     "    return input.color + input.extra;\n"
                                     "}\n";

static const char integer_hlsl[] = "uint4 ps_integer(float4 position : SV_POSITION) : SV_TARGET {\n"
                                   "    return uint4(1, 2, 3, 4);\n"
                                   "}\n";

// 1024 threads and 2048 values of 16 bytes, 32 KiB.
static const char largest_hlsl[] =
    "groupshared float4 pool[2048];\n"
    "RWStructuredBuffer<uint> result : register(u0);\n"
    "[numthreads(32, 32, 1)]\n"
    "void cs_largest(uint index : SV_GroupIndex) {\n"
    "    pool[index] = (float4)index;\n"
    "    pool[index + 1024] = (float4)(index + 1);\n"
    "    GroupMemoryBarrierWithGroupSync();\n"
    "    result[index] = (uint)(pool[1023 - index].x + pool[2047 - index].w);\n"
    "}\n";

#define LARGEST_THREADS 1024U

// The draw of a step covers the lower half of the target. The cells above it are judged.
#define JUDGED_CELLS (CELLS / 2U)

static void draw_lower_half(struct compute *compute) {
    quad(compute, 0.0F, (float)SIDE / 2.0F, (float)SIDE, (float)SIDE, 0.0F);
}

static void unwritten_input(struct compute *compute) {
    ID3D11PixelShader *shader =
        pp_quads_pixel_shader(compute->run, &compute->gpu, unwritten_hlsl, "ps_unwritten");
    if (shader != NULL) {
        ID3D11DeviceContext_PSSetShader(compute->gpu.context, shader, NULL, 0U);
        draw_lower_half(compute);
    }
    PP_QUADS_RELEASE(shader);
}

static void integer_output(struct compute *compute) {
    ID3D11PixelShader *shader =
        pp_quads_pixel_shader(compute->run, &compute->gpu, integer_hlsl, "ps_integer");
    if (shader != NULL) {
        ID3D11DeviceContext_PSSetShader(compute->gpu.context, shader, NULL, 0U);
        draw_lower_half(compute);
    }
    PP_QUADS_RELEASE(shader);
}

static void fewer_targets(struct compute *compute) {
    struct pp_quads_texture second = {NULL, NULL, NULL};
    if (pp_quads_target(compute->run, &compute->gpu, SIDE, SIDE, DXGI_FORMAT_R8G8B8A8_UNORM,
                        &second)) {
        ID3D11RenderTargetView *const targets[2] = {compute->screen.target, second.target};
        ID3D11DeviceContext_OMSetRenderTargets(compute->gpu.context, 2U, targets, NULL);
        draw_lower_half(compute);
    }
    pp_quads_release_texture(&second);
}

static void no_pixel_shader(struct compute *compute) {
    ID3D11DeviceContext_PSSetShader(compute->gpu.context, NULL, NULL, 0U);
    draw_lower_half(compute);
}

static void largest_group(struct compute *compute) {
    static const uint32_t none[LARGEST_THREADS] = {0U};
    struct view result = {NULL, NULL, NULL};
    ID3D11ComputeShader *shader = compute_shader(compute, largest_hlsl, "cs_largest");
    if (shader != NULL &&
        make_structured(compute, LARGEST_THREADS, sizeof(uint32_t), none, 0U, &result)) {
        bind_uav(compute, 0U, result.write);
        dispatch(compute, shader, 1U, 1U, 1U);
    }
    release_view(&result);
    PP_QUADS_RELEASE(shader);
}

struct refusal {
    // The argument that runs this step.
    const char *argument;
    const char *name;
    void (*try_it)(struct compute *compute);
};

static const struct refusal refusals[] = {
    {
        "refused-input",
        "a pixel shader input that the vertex shader does not write",
        unwritten_input,
    },
    {
        "refused-uint",
        "a uint output on a UNORM target",
        integer_output,
    },
    {
        "refused-outputs",
        "fewer outputs than bound targets",
        fewer_targets,
    },
    {
        "refused-no-pixel",
        "a vertex shader without a pixel shader on a color target",
        no_pixel_shader,
    },
    {
        "refused-group",
        "a thread group of 1024 threads and 32 KiB",
        largest_group,
    },
};

#define REFUSALS (sizeof refusals / sizeof refusals[0])

// The usual draw of one cell, with all of its state bound again, and its check.
static void normal_draw(struct compute *compute, const char *part, unsigned cell,
                        struct pp_quads_color color) {
    ID3D11DeviceContext_ClearState(compute->gpu.context);
    bind_quads(compute, compute->gpu.context, compute->constants);
    clear_screen(compute);
    draw_quad(compute, compute->gpu.context, compute->constants, cell_rect(cell), color, 0.0F);
    struct cells cells = empty_cells();
    cells.at[cell] = color;
    expect_cells(compute, part, &cells);
}

// Sends all that was recorded to the GPU and waits, for no longer than the limit of a query, until
// it is done, so that what comes next is a later frame.
static bool end_frame(struct compute *compute) {
    ID3D11Query *query = make_query(compute, D3D11_QUERY_EVENT);
    if (query == NULL) {
        return false;
    }
    end(compute, query);
    ID3D11DeviceContext_Flush(compute->gpu.context);
    BOOL done = FALSE;
    const bool ended =
        query_data(compute, query, &done, sizeof done, "the event query after a step");
    PP_QUADS_RELEASE(query);
    return ended;
}

// One step, on its own device: a frame with a normal draw before the pipeline and one after it,
// and a normal draw in a later frame.
static void try_refusal(struct compute *compute, unsigned index) {
    const struct refusal *refusal = &refusals[index];
    const struct pp_quads_color color = {(uint8_t)(40U + (40U * index)), 210U, 70U, 255U};
    ID3D11DeviceContext *context = compute->gpu.context;
    const unsigned before = index;
    const unsigned after = (2U * CELLS_ACROSS) + index;
    bind_quads(compute, context, compute->constants);
    clear_screen(compute);
    draw_quad(compute, context, compute->constants, cell_rect(before), color, 0.0F);
    refusal->try_it(compute);
    bind_quads(compute, context, compute->constants);
    draw_quad(compute, context, compute->constants, cell_rect(after), color, 0.0F);
    struct cells cells = empty_cells();
    cells.at[before] = color;
    cells.at[after] = color;
    expect_first_cells(compute, refusal->name, &cells, JUDGED_CELLS);
    if (end_frame(compute)) {
        char part[128];
        (void)snprintf(part, sizeof part, "%s, a later frame", refusal->name);
        normal_draw(compute, part, CELLS_ACROSS + index, color);
    }
    (void)succeeded(compute, "the device after the step",
                    ID3D11Device_GetDeviceRemovedReason(compute->gpu.device));
}

// Every step makes a device of its own and releases it, so that an error of the GPU in one step
// does not follow into the next, as far as Metal allows that.
static void row_refused(struct compute *compute) {
    for (unsigned index = 0U; index < REFUSALS; index++) {
        if ((compute->steps & (1U << index)) == 0U) {
            continue;
        }
        const unsigned before = compute->run->failures;
        pp_test_line(compute->run, "compute: refused: %s: drawing", refusals[index].name);
        struct compute step = {
            .run = compute->run,
            .warp = compute->warp,
            .wrong_value = compute->wrong_value,
            .row = compute->row,
        };
        if (pp_quads_create_device(step.run, &step.gpu, step.warp, 0U) && create_shared(&step)) {
            try_refusal(&step, index);
        } else {
            (void)pp_test_check(step.run, false, "the device and resources of a step");
        }
        release_shared(&step);
        pp_quads_release_device(&step.gpu);
        compute->wrong_value = step.wrong_value;
        pp_test_line(compute->run, "compute: refused: %s: %s", refusals[index].name,
                     pp_test_verdict(compute->run->failures == before));
    }
}

// ---- Rows and arguments ---------------------------------------------------------------------

static void print_device(struct compute *compute) {
    const unsigned level = (unsigned)compute->gpu.level;
    pp_test_line(compute->run, "info: feature level %u_%u", level >> 12U, (level >> 8U) & 0xFU);
    D3D11_FEATURE_DATA_THREADING threading = {FALSE, FALSE};
    (void)succeeded(compute, "ID3D11Device::CheckFeatureSupport (threading)",
                    ID3D11Device_CheckFeatureSupport(compute->gpu.device, D3D11_FEATURE_THREADING,
                                                     &threading, sizeof threading));
    pp_test_line(compute->run, "info: the driver records command lists itself: %s",
                 threading.DriverCommandLists ? "yes" : "no");
}

struct row {
    const char *name;
    void (*draw)(struct compute *compute);
    bool by_default;
};

static const struct row rows[] = {
    {"compute", row_compute, true},  {"instances", row_instances, true},
    {"queries", row_queries, true},  {"lists", row_lists, true},
    {"refused", row_refused, false}, {"predicate", row_predicate, false},
};

#define ROWS (sizeof rows / sizeof rows[0])

static void run_row(struct compute *compute, const struct row *row) {
    const unsigned before = compute->run->failures;
    compute->row = row->name;
    compute->printed = 0U;
    pp_test_line(compute->run, "compute: %s: drawing", row->name);
    ID3D11DeviceContext_ClearState(compute->gpu.context);
    row->draw(compute);
    (void)succeeded(compute, "the device after the row",
                    ID3D11Device_GetDeviceRemovedReason(compute->gpu.device));
    pp_test_line(compute->run, "compute: %s: %s", row->name,
                 pp_test_verdict(compute->run->failures == before));
}

// Takes the name of a row or of a step of the row refused, or gives false for another one.
static bool parse_name(const char *argument, struct options *options) {
    const char *row = argument;
    if (strcmp(argument, "refused") == 0) {
        options->steps |= (1U << REFUSALS) - 1U;
    }
    for (unsigned index = 0U; index < REFUSALS; index++) {
        if (strcmp(argument, refusals[index].argument) == 0) {
            options->steps |= 1U << index;
            row = "refused";
        }
    }
    for (unsigned index = 0U; index < ROWS; index++) {
        if (strcmp(row, rows[index].name) == 0) {
            options->rows |= 1U << index;
            return true;
        }
    }
    return false;
}

// Takes one argument, or gives false for an unknown one.
static bool parse_argument(const char *argument, struct options *options) {
    if (strcmp(argument, "--warp") == 0) {
        options->warp = true;
    } else if (strcmp(argument, "--wrong-value") == 0) {
        options->wrong_value = true;
    } else {
        return parse_name(argument, options);
    }
    return true;
}

static void run_rows(struct compute *compute, const struct options *options) {
    for (unsigned index = 0U; index < ROWS; index++) {
        const bool named = (options->rows & (1U << index)) != 0U;
        bool chosen = named;
        if (options->rows == 0U) {
            chosen = rows[index].by_default;
        }
        if (chosen) {
            run_row(compute, &rows[index]);
        }
    }
}

int main(int argc, char **argv) {
    struct options options = {false, false, 0U, 0U};
    for (int index = 1; index < argc; index++) {
        if (!parse_argument(argv[index], &options)) {
            (void)fprintf(stderr, "d3d11_compute: unknown argument: %s\n", argv[index]);
            return 2;
        }
    }
    struct pp_test_run run = {"compute", 0U, false};
    pp_test_line(&run, "compute: an %s build", PP_TEST_ARCHITECTURE);
    static struct compute compute;
    compute.run = &run;
    compute.warp = options.warp;
    compute.wrong_value = options.wrong_value;
    compute.steps = options.steps;
    if (pp_quads_create_device(&run, &compute.gpu, options.warp, 0U)) {
        print_device(&compute);
        if (create_shared(&compute)) {
            run_rows(&compute, &options);
        } else {
            (void)pp_test_check(&run, false, "the shaders and resources of all rows");
        }
        release_shared(&compute);
    }
    pp_quads_release_device(&compute.gpu);
    return pp_test_finish(&run, 0);
}
