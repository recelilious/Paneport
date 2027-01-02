// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3d11_rules.exe: what a shader reads and writes at the edges of Direct3D 11's rules, with every
// picture and buffer read back and compared with what Windows gives. It has no window and no swap
// chain: it draws into textures of its own. The arguments name rows or the steps of the row ask;
// without one the first six rows run.
//
//   float3        Buffer<float3> and its uint and int forms: the views, a start beyond the first
//                 element, reads past the end, the number of elements, and what
//                 CheckFormatSupport promises for the formats of three numbers
//   vertices-end  vertex attributes past the end of their vertex buffer, and from a slot without a
//                 buffer: zeros, and the default of a number that the format does not have
//   atomics-end   atomics past the end of a view, which leave the memory as it is
//   bias-lod      the MipLODBias of a sampler with SampleGrad and CalculateLevelOfDetail
//   clear-uav     ClearUnorderedAccessViewUint and Float on textures and buffers
//   constants-update  a default constant buffer that UpdateSubresource fills before each of many
//                 draws, in one pass, around a command list that runs twice and around copies, and
//                 rows behind the end of it and of a dynamic one. It prints the time of the many,
//                 which nothing judges
//   numbers       what the compiler makes of a - b and a -= b when the two have different types, of
//                 one value used with two types, and of a negated value that is stored
//   ask           what only a run on another GPU can answer. Not run unless named, and each step
//                 has a device of its own and a name that runs it alone: nan (NaN in min, max and
//                 saturate), constants-end (constants past the end), gather (offsets beyond -8
//                 to 7), bias-depth (the depth bias of 24-bit depth, alone and with a slope and
//                 a clamp, and when only the state or the topology changes), vertices-far and
//                 atomics-unbound (far past the end and without a view, each followed by an
//                 ordinary draw or dispatch that must be right)
//   vertices-stages  the vertex pulling of geometry and tessellation pipelines past the end of a
//                 buffer. Not run unless named, because it needs Metal's mesh pipelines
//
// Each step ends in one of three words. pass: everything judged is right. wrong: something judged
// is not. left out: the compiler cannot build a shader of the step, or nothing was drawn. The
// compiler of Wine has no CalculateLevelOfDetail, no GetDimensions of a buffer, no atomic methods
// of a raw buffer and no append, consume or counter, so the parts that need them are left out under
// Wine.
//
//   --warp         uses Microsoft's software device
//   --wrong-value  the first comparison of the run expects another value, so that the run must fail
//   --survive      a step may be wrong or left out without failing the run

#include <math.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11_1.h>

#include "d3d11_quads.h"
#include "test_output.h"

// How many wrong values of one step are printed.
#define PRINTED_FAILURES_MAX 8U

// The points of a draw of vertices, one pixel each.
#define POINTS 8U
// The size of a vertex buffer: DXMT allocates 256 bytes at least, so only past 256 bytes do the
// bytes behind a buffer show.
#define VERTEX_BYTES 256U
#define VERTEX_WORDS 64U
// The parts into which DXMT cuts a page of 16 KiB for a dynamic buffer of at most 256 bytes. A
// discard takes the next part, and after the last one a page that the GPU no longer uses.
#define PAGE_PARTS 64U

// The elements of a buffer of the atomics: the views hold four, from 0 or from 4.
#define ATOMIC_ELEMENTS 12U
#define ATOMIC_VIEWED 4U

// The side of the texture with mip levels and of the target that asks for a level.
#define MIP_SIDE 64U
#define MIP_LEVELS 7U
#define LEVEL_SIDE 16U

// The textures of the clears.
#define CLEAR_SIDE 4U
#define CLEAR_LEVELS 2U
#define CLEAR_SLICES 2U
#define CLEAR_SUBRESOURCES (CLEAR_LEVELS * CLEAR_SLICES)
#define CLEAR_BUFFER_WORDS 16U

// The side of the textures that are gathered from, and the texel at which the gathered square
// starts without an offset.
#define GATHER_SIDE 128U
#define GATHER_AT 64U

// The columns of the depth targets and their rows.
#define DEPTH_COLUMNS 3U
#define DEPTH_ROWS 4U
#define DEPTH_BIAS 100000

#define RELEASE(object) PP_QUADS_RELEASE(object)

struct rules {
    struct pp_test_run *run;
    struct pp_quads_gpu gpu;
    bool warp;
    bool wrong_value;
    bool survive;
    const char *row;
    const char *step;
    // The wrong values of the step, and those of them that were printed.
    unsigned wrong;
    unsigned printed;
    // The shaders of the step that the compiler cannot build, and its draws that drew nothing.
    unsigned lacking;
    unsigned missing;
};

// ---- Outcomes -------------------------------------------------------------------------------

// Counts one wrong value of the step and says which. Where it does not count for the run, the line
// goes to the error output, so that the standard output holds one line for each step.
static void report(struct rules *rules, const char *what) {
    rules->wrong++;
    if (!rules->survive) {
        rules->run->failures++;
    }
    if (rules->printed >= PRINTED_FAILURES_MAX) {
        return;
    }
    rules->printed++;
    if (rules->survive) {
        (void)fprintf(stderr, "rules: %s: %s: %s\n", rules->row, rules->step, what);
    } else {
        pp_test_line(rules->run, "rules: %s: %s: %s", rules->row, rules->step, what);
    }
}

static bool made(struct rules *rules, const char *call, HRESULT result) {
    if (SUCCEEDED(result)) {
        return true;
    }
    char text[160];
    (void)snprintf(text, sizeof text, "%s failed, HRESULT 0x%08lX", call, (unsigned long)result);
    report(rules, text);
    return false;
}

// True once, when the run is to fail: the comparison that asks then expects another value.
static bool planted(struct rules *rules) {
    const bool plant = rules->wrong_value;
    rules->wrong_value = false;
    return plant;
}

static void expect_words(struct rules *rules, const char *part, const uint32_t *is,
                         const uint32_t *wanted, size_t count) {
    for (size_t index = 0U; index < count; index++) {
        const uint32_t expected = wanted[index] ^ (planted(rules) ? 1U : 0U);
        if (is[index] != expected) {
            char text[200];
            (void)snprintf(text, sizeof text, "%s: word %u is 0x%08X, not 0x%08X", part,
                           (unsigned)index, (unsigned)is[index], (unsigned)expected);
            report(rules, text);
        }
    }
}

// Compares floats within tolerance. A NaN is never right.
static void expect_floats(struct rules *rules, const char *part, const float *is,
                          const float *wanted, size_t count, float tolerance) {
    for (size_t index = 0U; index < count; index++) {
        const float expected = wanted[index] + (planted(rules) ? 1.0F : 0.0F);
        if (!(fabsf(is[index] - expected) <= tolerance)) {
            char text[200];
            (void)snprintf(text, sizeof text, "%s: value %u is %.9g, not %.9g", part,
                           (unsigned)index, (double)is[index], (double)expected);
            report(rules, text);
        }
    }
}

static uint32_t bits_of(float value) {
    uint32_t bits = 0U;
    memcpy(&bits, &value, sizeof bits);
    return bits;
}

// ---- Shaders and resources ------------------------------------------------------------------

// Compiles one entry point, or gives NULL. may_lack says that the compiler of Wine is known to have
// no way to build it: the step is then left out and not wrong.
static ID3D10Blob *compile(struct rules *rules, const char *source, const char *entry,
                           const char *profile, bool may_lack) {
    ID3D10Blob *code = NULL;
    ID3D10Blob *messages = NULL;
    const HRESULT result = D3DCompile(source, strlen(source), NULL, NULL, NULL, entry, profile,
                                      D3DCOMPILE_ENABLE_STRICTNESS, 0U, &code, &messages);
    if (FAILED(result)) {
        if (messages != NULL) {
            (void)fprintf(stderr, "rules: %s: %.*s\n", entry,
                          (int)ID3D10Blob_GetBufferSize(messages),
                          (const char *)ID3D10Blob_GetBufferPointer(messages));
        }
        if (may_lack) {
            rules->lacking++;
        } else {
            (void)made(rules, entry, result);
        }
        RELEASE(code);
    }
    RELEASE(messages);
    return code;
}

static ID3D11ComputeShader *compute_shader(struct rules *rules, const char *source,
                                           const char *entry, bool may_lack) {
    ID3D11ComputeShader *shader = NULL;
    ID3D10Blob *code = compile(rules, source, entry, "cs_5_0", may_lack);
    if (code != NULL) {
        (void)made(rules, "CreateComputeShader",
                   ID3D11Device_CreateComputeShader(rules->gpu.device,
                                                    ID3D10Blob_GetBufferPointer(code),
                                                    ID3D10Blob_GetBufferSize(code), NULL, &shader));
    }
    RELEASE(code);
    return shader;
}

static ID3D11PixelShader *pixel_shader(struct rules *rules, const char *source, const char *entry,
                                       bool may_lack) {
    ID3D11PixelShader *shader = NULL;
    ID3D10Blob *code = compile(rules, source, entry, "ps_5_0", may_lack);
    if (code != NULL) {
        (void)made(rules, "CreatePixelShader",
                   ID3D11Device_CreatePixelShader(rules->gpu.device,
                                                  ID3D10Blob_GetBufferPointer(code),
                                                  ID3D10Blob_GetBufferSize(code), NULL, &shader));
    }
    RELEASE(code);
    return shader;
}

static ID3D11VertexShader *vertex_shader(struct rules *rules, const char *source, const char *entry,
                                         ID3D10Blob **kept) {
    ID3D11VertexShader *shader = NULL;
    ID3D10Blob *code = compile(rules, source, entry, "vs_5_0", false);
    if (code != NULL) {
        (void)made(rules, "CreateVertexShader",
                   ID3D11Device_CreateVertexShader(rules->gpu.device,
                                                   ID3D10Blob_GetBufferPointer(code),
                                                   ID3D10Blob_GetBufferSize(code), NULL, &shader));
    }
    if (kept != NULL) {
        *kept = code;
    } else {
        RELEASE(code);
    }
    return shader;
}

static ID3D11Buffer *make_buffer(struct rules *rules, const D3D11_BUFFER_DESC *description,
                                 const void *data) {
    const D3D11_SUBRESOURCE_DATA initial = {.pSysMem = data};
    ID3D11Buffer *buffer = NULL;
    (void)made(rules, "CreateBuffer",
               ID3D11Device_CreateBuffer(rules->gpu.device, description,
                                         data != NULL ? &initial : NULL, &buffer));
    return buffer;
}

static ID3D11Buffer *plain_buffer(struct rules *rules, UINT bind, UINT bytes, const void *data) {
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = bytes,
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = bind,
    };
    return make_buffer(rules, &description, data);
}

// Writes bytes into a dynamic buffer, which gives it other memory than before.
static void discard(struct rules *rules, ID3D11Buffer *buffer, const void *data, size_t bytes) {
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (made(rules, "Map (discard)",
             ID3D11DeviceContext_Map(rules->gpu.context, (ID3D11Resource *)buffer, 0U,
                                     D3D11_MAP_WRITE_DISCARD, 0U, &mapped))) {
        memcpy(mapped.pData, data, bytes);
        ID3D11DeviceContext_Unmap(rules->gpu.context, (ID3D11Resource *)buffer, 0U);
    }
}

// Reads the first bytes of a buffer through a staging buffer.
static bool read_buffer(struct rules *rules, ID3D11Buffer *buffer, void *data, UINT bytes) {
    D3D11_BUFFER_DESC description;
    ID3D11Buffer_GetDesc(buffer, &description);
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.MiscFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Buffer *staging = make_buffer(rules, &description, NULL);
    if (staging == NULL) {
        return false;
    }
    ID3D11DeviceContext_CopyResource(rules->gpu.context, (ID3D11Resource *)staging,
                                     (ID3D11Resource *)buffer);
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    const bool read = made(rules, "Map (staging buffer)",
                           ID3D11DeviceContext_Map(rules->gpu.context, (ID3D11Resource *)staging,
                                                   0U, D3D11_MAP_READ, 0U, &mapped));
    if (read) {
        memcpy(data, mapped.pData, bytes);
        ID3D11DeviceContext_Unmap(rules->gpu.context, (ID3D11Resource *)staging, 0U);
    }
    RELEASE(staging);
    return read;
}

// Discards a buffer once for each part of a page, each time with floats that no data has.
static void write_markers(struct rules *rules, ID3D11Buffer *buffer, UINT bytes) {
    float markers[VERTEX_WORDS];
    for (unsigned round = 0U; round < PAGE_PARTS; round++) {
        for (unsigned index = 0U; index < VERTEX_WORDS; index++) {
            markers[index] = (float)(1000U + (round * VERTEX_WORDS) + index);
        }
        discard(rules, buffer, markers, bytes);
    }
}

// A dynamic buffer of at most VERTEX_BYTES that holds data and that has floats which are not zero
// behind it, so that a read past its end which DXMT does not stop gives a wrong value. The first
// round of markers writes the parts of one page and moves on to another. The read waits for the
// GPU, without which DXMT does not use the first page again, and the second round brings the first
// page back. The data then lies in its second part, with the markers of the first round behind it
// and one of the second before it, where a view that starts at the page would look.
static ID3D11Buffer *marked_buffer(struct rules *rules, UINT bind, UINT bytes, const void *data) {
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = bytes,
        .Usage = D3D11_USAGE_DYNAMIC,
        .BindFlags = bind,
        .CPUAccessFlags = D3D11_CPU_ACCESS_WRITE,
    };
    ID3D11Buffer *buffer = make_buffer(rules, &description, NULL);
    if (buffer == NULL) {
        return NULL;
    }
    write_markers(rules, buffer, bytes);
    uint32_t waited = 0U;
    (void)read_buffer(rules, buffer, &waited, sizeof waited);
    write_markers(rules, buffer, bytes);
    discard(rules, buffer, data, bytes);
    return buffer;
}

// Reads every subresource of a 2D texture, rows of row_bytes without a gap, one subresource after
// the other. A texture that may not be in the view of a shader has no other way out.
static bool read_texture(struct rules *rules, ID3D11Texture2D *texture, size_t texel_bytes,
                         uint8_t *data) {
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(texture, &description);
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.MiscFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Texture2D *staging = NULL;
    if (!made(rules, "CreateTexture2D (staging)",
              ID3D11Device_CreateTexture2D(rules->gpu.device, &description, NULL, &staging))) {
        return false;
    }
    ID3D11DeviceContext_CopyResource(rules->gpu.context, (ID3D11Resource *)staging,
                                     (ID3D11Resource *)texture);
    bool read = true;
    size_t done = 0U;
    for (UINT slice = 0U; slice < description.ArraySize; slice++) {
        for (UINT level = 0U; level < description.MipLevels; level++) {
            const UINT subresource = level + (slice * description.MipLevels);
            const UINT width = description.Width >> level;
            const UINT height = description.Height >> level;
            const size_t row_bytes = (size_t)width * texel_bytes;
            D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
            if (!made(rules, "Map (staging texture)",
                      ID3D11DeviceContext_Map(rules->gpu.context, (ID3D11Resource *)staging,
                                              subresource, D3D11_MAP_READ, 0U, &mapped))) {
                read = false;
                continue;
            }
            for (size_t row = 0U; row < height; row++) {
                memcpy(data + done, (const uint8_t *)mapped.pData + (row * mapped.RowPitch),
                       row_bytes);
                done += row_bytes;
            }
            ID3D11DeviceContext_Unmap(rules->gpu.context, (ID3D11Resource *)staging, subresource);
        }
    }
    RELEASE(staging);
    return read;
}

// A structured buffer of words that a compute shader writes into, with its view. They start as
// 0xEEEEEEEE, so that a word which no shader wrote shows.
struct results {
    ID3D11Buffer *buffer;
    ID3D11UnorderedAccessView *view;
};

#define RESULT_WORDS 64U

static bool make_results(struct rules *rules, struct results *results) {
    *results = (struct results){NULL, NULL};
    uint32_t empty[RESULT_WORDS];
    memset(empty, 0xEE, sizeof empty);
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = sizeof empty,
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_UNORDERED_ACCESS,
        .MiscFlags = D3D11_RESOURCE_MISC_BUFFER_STRUCTURED,
        .StructureByteStride = sizeof(uint32_t),
    };
    results->buffer = make_buffer(rules, &description, empty);
    return (results->buffer != NULL &&
            made(rules, "CreateUnorderedAccessView (results)",
                 ID3D11Device_CreateUnorderedAccessView(rules->gpu.device,
                                                        (ID3D11Resource *)results->buffer, NULL,
                                                        &results->view))) != 0;
}

static void release_results(struct results *results) {
    RELEASE(results->view);
    RELEASE(results->buffer);
}

static void set_uav(struct rules *rules, UINT slot, ID3D11UnorderedAccessView *view) {
    ID3D11DeviceContext_CSSetUnorderedAccessViews(rules->gpu.context, slot, 1U, &view, NULL);
}

static void dispatch(struct rules *rules, ID3D11ComputeShader *shader, UINT groups) {
    ID3D11DeviceContext_CSSetShader(rules->gpu.context, shader, NULL, 0U);
    ID3D11DeviceContext_Dispatch(rules->gpu.context, groups, 1U, 1U);
}

// A constant buffer of 16 bytes that holds four words.
static ID3D11Buffer *four_words(struct rules *rules, uint32_t x, uint32_t y, uint32_t z,
                                uint32_t w) {
    const uint32_t words[4] = {x, y, z, w};
    return plain_buffer(rules, D3D11_BIND_CONSTANT_BUFFER, sizeof words, words);
}

static ID3D11SamplerState *make_sampler(struct rules *rules,
                                        const D3D11_SAMPLER_DESC *description) {
    ID3D11SamplerState *sampler = NULL;
    (void)made(rules, "CreateSamplerState",
               ID3D11Device_CreateSamplerState(rules->gpu.device, description, &sampler));
    return sampler;
}

static ID3D11ShaderResourceView *make_view(struct rules *rules, void *resource,
                                           const D3D11_SHADER_RESOURCE_VIEW_DESC *description) {
    ID3D11ShaderResourceView *view = NULL;
    (void)made(rules, "CreateShaderResourceView",
               ID3D11Device_CreateShaderResourceView(rules->gpu.device, (ID3D11Resource *)resource,
                                                     description, &view));
    return view;
}

// ---- float3 ---------------------------------------------------------------------------------

// Every entry reads four elements through a view of three numbers, once as three numbers and once
// as four, which shows what w is. 0x55555556 times three is 2 in 32 bits: a shader that
// multiplies the index without a check for that reads inside the buffer.
static const char float3_hlsl[] =
    "RWStructuredBuffer<uint> results : register(u0);\n"
    "Buffer<float3> three_f : register(t0);\n"
    "Buffer<float4> four_f : register(t1);\n"
    "Buffer<uint3> three_u : register(t0);\n"
    "Buffer<uint4> four_u : register(t1);\n"
    "Buffer<int3> three_i : register(t0);\n"
    "Buffer<int4> four_i : register(t1);\n"
    "cbuffer picked : register(b0) {\n"
    "    uint4 picks;\n"
    "};\n"
    "void put(uint at, uint3 three, uint4 four) {\n"
    "    results[at] = three.x;\n"
    "    results[at + 1] = three.y;\n"
    "    results[at + 2] = three.z;\n"
    "    results[at + 3] = four.x;\n"
    "    results[at + 4] = four.y;\n"
    "    results[at + 5] = four.z;\n"
    "    results[at + 6] = four.w;\n"
    "}\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_float(uint3 id : SV_DispatchThreadID) {\n"
    "    uint element = picks[id.x];\n"
    "    put(id.x * 7, asuint(three_f[element]), asuint(four_f[element]));\n"
    "}\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_uint(uint3 id : SV_DispatchThreadID) {\n"
    "    uint element = picks[id.x];\n"
    "    put(id.x * 7, three_u[element], four_u[element]);\n"
    "}\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_int(uint3 id : SV_DispatchThreadID) {\n"
    "    uint element = picks[id.x];\n"
    "    put(id.x * 7, asuint(three_i[element]), asuint(four_i[element]));\n"
    "}\n";

#define THREE_NUMBERS 12U
#define THREE_ELEMENTS 3U
#define THREE_READS 4U
#define THREE_WORDS 7U

struct three_kind {
    const char *entry;
    DXGI_FORMAT format;
    // The bits of the first number and the step to the next, so that no number is zero.
    uint32_t first;
    uint32_t step;
    uint32_t one;
};

static const struct three_kind three_kinds[3] = {
    // 100.0, then 101.0 and so on: the step of one in a float of this size.
    {"cs_float", DXGI_FORMAT_R32G32B32_FLOAT, 0x42C80000U, 0x00020000U, 0x3F800000U},
    {"cs_uint", DXGI_FORMAT_R32G32B32_UINT, 200U, 1U, 1U},
    {"cs_int", DXGI_FORMAT_R32G32B32_SINT, (uint32_t)-300, (uint32_t)-1, 1U},
};

// Reads the four elements of one view, NULL for none, and compares them. The view starts at
// element first of numbers and holds THREE_ELEMENTS.
static void read_three(struct rules *rules, const char *part, const struct three_kind *kind,
                       ID3D11ComputeShader *shader, ID3D11ShaderResourceView *view,
                       const uint32_t *numbers, unsigned first) {
    static const uint32_t picks[THREE_READS] = {0U, 2U, 3U, 0x55555556U};
    ID3D11DeviceContext *context = rules->gpu.context;
    ID3D11Buffer *constants = four_words(rules, picks[0], picks[1], picks[2], picks[3]);
    struct results results;
    if (constants != NULL && make_results(rules, &results)) {
        ID3D11ShaderResourceView *views[2] = {view, view};
        ID3D11DeviceContext_CSSetShaderResources(context, 0U, 2U, views);
        ID3D11DeviceContext_CSSetConstantBuffers(context, 0U, 1U, &constants);
        set_uav(rules, 0U, results.view);
        dispatch(rules, shader, THREE_READS);
        uint32_t is[THREE_READS * THREE_WORDS] = {0U};
        uint32_t wanted[THREE_READS * THREE_WORDS] = {0U};
        for (unsigned read = 0U; read < THREE_READS; read++) {
            uint32_t *record = &wanted[(size_t)read * THREE_WORDS];
            // Past the end of a view the three numbers are 0 and w is still 1.
            record[6] = view != NULL ? kind->one : 0U;
            if (view != NULL && picks[read] < THREE_ELEMENTS) {
                const uint32_t *element = &numbers[(size_t)(first + picks[read]) * 3U];
                memcpy(record, element, 3U * sizeof *element);
                memcpy(&record[3], element, 3U * sizeof *element);
            }
        }
        if (read_buffer(rules, results.buffer, is, sizeof is)) {
            expect_words(rules, part, is, wanted, (size_t)THREE_READS * THREE_WORDS);
        }
        release_results(&results);
    }
    RELEASE(constants);
}

static ID3D11ShaderResourceView *three_view(struct rules *rules, ID3D11Buffer *buffer,
                                            DXGI_FORMAT format, UINT first) {
    const D3D11_SHADER_RESOURCE_VIEW_DESC description = {
        .Format = format,
        .ViewDimension = D3D11_SRV_DIMENSION_BUFFER,
        .Buffer = {.FirstElement = first, .NumElements = THREE_ELEMENTS},
    };
    return buffer != NULL ? make_view(rules, buffer, &description) : NULL;
}

// The reads through one format, from a buffer that the CPU writes when dynamic.
static void read_kind(struct rules *rules, const struct three_kind *kind, bool dynamic) {
    uint32_t numbers[THREE_NUMBERS];
    for (unsigned index = 0U; index < THREE_NUMBERS; index++) {
        numbers[index] = kind->first + (index * kind->step);
    }
    ID3D11ComputeShader *shader = compute_shader(rules, float3_hlsl, kind->entry, false);
    ID3D11Buffer *buffer =
        dynamic ? marked_buffer(rules, D3D11_BIND_SHADER_RESOURCE, sizeof numbers, numbers)
                : plain_buffer(rules, D3D11_BIND_SHADER_RESOURCE, sizeof numbers, numbers);
    for (unsigned first = 0U; first < 2U && shader != NULL && buffer != NULL; first++) {
        ID3D11ShaderResourceView *view = three_view(rules, buffer, kind->format, first);
        if (view != NULL) {
            read_three(rules, first == 0U ? "from element 0" : "from element 1", kind, shader, view,
                       numbers, first);
        }
        RELEASE(view);
    }
    RELEASE(buffer);
    RELEASE(shader);
}

static void float3_float(struct rules *rules) { read_kind(rules, &three_kinds[0], false); }

static void float3_uint(struct rules *rules) { read_kind(rules, &three_kinds[1], false); }

static void float3_sint(struct rules *rules) { read_kind(rules, &three_kinds[2], false); }

// A dynamic buffer that was discarded before lies somewhere else in the memory of DXMT, and the
// view must start there.
static void float3_dynamic(struct rules *rules) { read_kind(rules, &three_kinds[0], true); }

static void float3_unbound(struct rules *rules) {
    ID3D11ComputeShader *shader = compute_shader(rules, float3_hlsl, "cs_float", false);
    if (shader != NULL) {
        read_three(rules, "without a view", &three_kinds[0], shader, NULL, NULL, 0U);
    }
    RELEASE(shader);
}

// Apart from the reads, because the compiler of Wine cannot build it.
static const char count_hlsl[] = "RWStructuredBuffer<uint> results : register(u0);\n"
                                 "Buffer<float3> three_f : register(t0);\n"
                                 "[numthreads(1, 1, 1)]\n"
                                 "void cs_count() {\n"
                                 "    uint count;\n"
                                 "    three_f.GetDimensions(count);\n"
                                 "    results[0] = count;\n"
                                 "}\n";

// Reads the number of elements of a view, NULL for none, and compares it.
static void read_count(struct rules *rules, const char *part, ID3D11ComputeShader *shader,
                       ID3D11ShaderResourceView *view, uint32_t wanted) {
    struct results results;
    if (make_results(rules, &results)) {
        ID3D11DeviceContext_CSSetShaderResources(rules->gpu.context, 0U, 1U, &view);
        set_uav(rules, 0U, results.view);
        dispatch(rules, shader, 1U);
        uint32_t is = 0U;
        if (read_buffer(rules, results.buffer, &is, sizeof is)) {
            expect_words(rules, part, &is, &wanted, 1U);
        }
    }
    release_results(&results);
}

// A view of three numbers counts its elements and not its numbers.
static void float3_count(struct rules *rules) {
    static const uint32_t numbers[THREE_NUMBERS] = {0U};
    ID3D11ComputeShader *shader = compute_shader(rules, count_hlsl, "cs_count", true);
    ID3D11Buffer *buffer =
        shader != NULL ? plain_buffer(rules, D3D11_BIND_SHADER_RESOURCE, sizeof numbers, numbers)
                       : NULL;
    ID3D11ShaderResourceView *view = three_view(rules, buffer, DXGI_FORMAT_R32G32B32_FLOAT, 1U);
    if (view != NULL) {
        read_count(rules, "of a view", shader, view, THREE_ELEMENTS);
        read_count(rules, "without a view", shader, NULL, 0U);
    }
    RELEASE(view);
    RELEASE(buffer);
    RELEASE(shader);
}

// ---- Vertices -------------------------------------------------------------------------------

// A draw of points: vertex i lands on pixel i of a target of POINTS by 1, and its color is the
// attribute. SV_VertexID and SV_InstanceID start at 0 whatever the draw starts at. The geometry and
// tessellation shaders hand the point on.
static const char vertices_hlsl[] =
    "struct point_out {\n"
    "    float4 position : SV_POSITION;\n"
    "    float4 value : VALUE;\n"
    "};\n"
    "point_out place(uint id, float4 value) {\n"
    "    point_out result;\n"
    "    result.position = float4((id + 0.5) / 4.0 - 1.0, 0.0, 0.0, 1.0);\n"
    "    result.value = value;\n"
    "    return result;\n"
    "}\n"
    "point_out vs_value(float4 value : VALUE, uint id : SV_VertexID) {\n"
    "    return place(id, value);\n"
    "}\n"
    "point_out vs_uint(uint4 value : VALUE, uint id : SV_VertexID) {\n"
    "    return place(id, float4(value));\n"
    "}\n"
    "point_out vs_instance(float4 value : VALUE, uint id : SV_InstanceID) {\n"
    "    return place(id, value);\n"
    "}\n"
    "float4 ps_value(point_out input) : SV_TARGET {\n"
    "    return input.value;\n"
    "}\n"
    "[maxvertexcount(1)]\n"
    "void gs_point(point point_out input[1], inout PointStream<point_out> output) {\n"
    "    output.Append(input[0]);\n"
    "}\n"
    "struct factors {\n"
    "    float edges[3] : SV_TessFactor;\n"
    "    float inside : SV_InsideTessFactor;\n"
    "};\n"
    "factors hs_factors() {\n"
    "    factors result;\n"
    "    result.edges[0] = 1.0;\n"
    "    result.edges[1] = 1.0;\n"
    "    result.edges[2] = 1.0;\n"
    "    result.inside = 1.0;\n"
    "    return result;\n"
    "}\n"
    "[domain(\"tri\")]\n"
    "[partitioning(\"integer\")]\n"
    "[outputtopology(\"point\")]\n"
    "[outputcontrolpoints(1)]\n"
    "[patchconstantfunc(\"hs_factors\")]\n"
    "point_out hs_point(InputPatch<point_out, 1> patch, uint id : SV_OutputControlPointID) {\n"
    "    return patch[0];\n"
    "}\n"
    "[domain(\"tri\")]\n"
    "point_out ds_point(factors given, float3 at : SV_DomainLocation,\n"
    "                   const OutputPatch<point_out, 1> patch) {\n"
    "    return patch[0];\n"
    "}\n";

// What a draw of points asks for. A stride and offset without a buffer is a slot without one.
struct fetch {
    const char *part;
    DXGI_FORMAT format;
    // Which vertex shader reads it: 0 floats, 1 uints, 2 floats for each instance.
    unsigned reader;
    UINT stride;
    UINT offset;
    // The first vertex or instance that is read.
    UINT start;
    UINT count;
    bool no_buffer;
    bool indexed;
};

// The pipeline of the draws: the shaders, one input layout at a time, the buffers and the target.
struct points {
    ID3D11VertexShader *readers[3];
    ID3D10Blob *codes[3];
    ID3D11PixelShader *color;
    ID3D11Buffer *vertices;
    ID3D11Buffer *indices;
    ID3D11Texture2D *texture;
    ID3D11RenderTargetView *target;
    ID3D11RasterizerState *solid;
    // The bytes of the vertex buffer, from which the wanted values are decoded.
    uint8_t bytes[VERTEX_BYTES];
};

static void release_points(struct points *points) {
    RELEASE(points->solid);
    RELEASE(points->target);
    RELEASE(points->texture);
    RELEASE(points->indices);
    RELEASE(points->vertices);
    RELEASE(points->color);
    for (unsigned index = 0U; index < 3U; index++) {
        RELEASE(points->codes[index]);
        RELEASE(points->readers[index]);
    }
}

static bool make_points(struct rules *rules, struct points *points) {
    static const char *const entries[3] = {"vs_value", "vs_uint", "vs_instance"};
    static const uint32_t indices[POINTS] = {0U, 1U, 2U, 3U, 4U, 5U, 6U, 7U};
    memset(points, 0, sizeof *points);
    for (unsigned index = 0U; index < 3U; index++) {
        points->readers[index] =
            vertex_shader(rules, vertices_hlsl, entries[index], &points->codes[index]);
        if (points->readers[index] == NULL) {
            return false;
        }
    }
    points->color = pixel_shader(rules, vertices_hlsl, "ps_value", false);
    float values[VERTEX_WORDS];
    for (unsigned index = 0U; index < VERTEX_WORDS; index++) {
        values[index] = (float)(index + 1U);
    }
    memcpy(points->bytes, values, sizeof points->bytes);
    points->vertices =
        marked_buffer(rules, D3D11_BIND_VERTEX_BUFFER, sizeof points->bytes, points->bytes);
    points->indices = plain_buffer(rules, D3D11_BIND_INDEX_BUFFER, sizeof indices, indices);
    const D3D11_TEXTURE2D_DESC description = {
        .Width = POINTS,
        .Height = 1U,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R32G32B32A32_FLOAT,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_RENDER_TARGET,
    };
    const D3D11_RASTERIZER_DESC raster = {
        .FillMode = D3D11_FILL_SOLID,
        .CullMode = D3D11_CULL_NONE,
        .DepthClipEnable = TRUE,
    };
    return (points->color != NULL && points->vertices != NULL && points->indices != NULL &&
            made(rules, "CreateTexture2D",
                 ID3D11Device_CreateTexture2D(rules->gpu.device, &description, NULL,
                                              &points->texture)) &&
            made(rules, "CreateRenderTargetView",
                 ID3D11Device_CreateRenderTargetView(rules->gpu.device,
                                                     (ID3D11Resource *)points->texture, NULL,
                                                     &points->target)) &&
            made(rules, "CreateRasterizerState",
                 ID3D11Device_CreateRasterizerState(rules->gpu.device, &raster, &points->solid))) !=
           0;
}

static unsigned format_numbers(DXGI_FORMAT format) {
    switch (format) {
    case DXGI_FORMAT_R32G32B32A32_FLOAT:
    case DXGI_FORMAT_R8G8B8A8_UNORM:
    case DXGI_FORMAT_R10G10B10A2_UINT:
        return 4U;
    case DXGI_FORMAT_R32G32B32_FLOAT:
    case DXGI_FORMAT_B8G8R8X8_UNORM:
        return 3U;
    case DXGI_FORMAT_R32G32_FLOAT:
        return 2U;
    default:
        return 1U;
    }
}

static unsigned format_bytes(DXGI_FORMAT format) {
    switch (format) {
    case DXGI_FORMAT_R8G8B8A8_UNORM:
    case DXGI_FORMAT_R10G10B10A2_UINT:
    case DXGI_FORMAT_B8G8R8X8_UNORM:
        return 4U;
    default:
        return 4U * format_numbers(format);
    }
}

// What vertex number of a fetch reads. Past the end, and without a buffer, the numbers that the
// format has are 0 and the others keep their default, 0, 0, 0, 1.
static void wanted_vertex(const struct points *points, const struct fetch *fetch, unsigned vertex,
                          float wanted[4]) {
    const unsigned numbers = format_numbers(fetch->format);
    for (unsigned at = 0U; at < 4U; at++) {
        wanted[at] = at == 3U && numbers < 4U ? 1.0F : 0.0F;
    }
    const uint64_t place = ((uint64_t)fetch->stride * vertex) + fetch->offset;
    if (fetch->no_buffer || place + format_bytes(fetch->format) > VERTEX_BYTES) {
        for (unsigned at = 0U; at < numbers; at++) {
            wanted[at] = 0.0F;
        }
        return;
    }
    const uint8_t *from = &points->bytes[place];
    for (unsigned at = 0U; at < numbers; at++) {
        if (fetch->format == DXGI_FORMAT_R8G8B8A8_UNORM) {
            wanted[at] = (float)from[at] / 255.0F;
        } else if (fetch->format == DXGI_FORMAT_B8G8R8X8_UNORM) {
            // Blue comes first. The fourth byte means nothing, and w keeps its default of 1.
            wanted[at] = (float)from[2U - at] / 255.0F;
        } else if (fetch->format == DXGI_FORMAT_R10G10B10A2_UINT) {
            uint32_t packed = 0U;
            memcpy(&packed, from, sizeof packed);
            wanted[at] = (float)((packed >> (at * 10U)) & (at == 3U ? 3U : 1023U));
        } else if (fetch->format == DXGI_FORMAT_R32_UINT) {
            uint32_t value = 0U;
            memcpy(&value, from, sizeof value);
            wanted[at] = (float)value;
        } else {
            memcpy(&wanted[at], from + ((size_t)at * 4U), sizeof wanted[at]);
        }
    }
}

// Binds the pipeline of a fetch but its geometry and tessellation shaders, and draws it into the
// pixels from first_pixel on.
static bool draw_fetch(struct rules *rules, const struct points *points, const struct fetch *fetch,
                       unsigned first_pixel) {
    ID3D11DeviceContext *context = rules->gpu.context;
    const D3D11_INPUT_CLASSIFICATION rate =
        fetch->reader == 2U ? D3D11_INPUT_PER_INSTANCE_DATA : D3D11_INPUT_PER_VERTEX_DATA;
    // Slot 1, so that slot 0 stays empty and a mistake between the two shows.
    const D3D11_INPUT_ELEMENT_DESC element = {
        "VALUE", 0U, fetch->format, 1U, 0U, rate, fetch->reader == 2U ? 1U : 0U,
    };
    ID3D11InputLayout *layout = NULL;
    if (!made(rules, "CreateInputLayout",
              ID3D11Device_CreateInputLayout(
                  rules->gpu.device, &element, 1U,
                  ID3D10Blob_GetBufferPointer(points->codes[fetch->reader]),
                  ID3D10Blob_GetBufferSize(points->codes[fetch->reader]), &layout))) {
        return false;
    }
    ID3D11Buffer *bound = fetch->no_buffer ? NULL : points->vertices;
    const D3D11_VIEWPORT viewport = {(float)first_pixel, 0.0F, (float)POINTS, 1.0F, 0.0F, 1.0F};
    ID3D11DeviceContext_IASetInputLayout(context, layout);
    ID3D11DeviceContext_IASetVertexBuffers(context, 1U, 1U, &bound, &fetch->stride, &fetch->offset);
    ID3D11DeviceContext_IASetIndexBuffer(context, points->indices, DXGI_FORMAT_R32_UINT, 0U);
    ID3D11DeviceContext_VSSetShader(context, points->readers[fetch->reader], NULL, 0U);
    ID3D11DeviceContext_PSSetShader(context, points->color, NULL, 0U);
    ID3D11DeviceContext_RSSetState(context, points->solid);
    ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
    ID3D11DeviceContext_OMSetRenderTargets(context, 1U, &points->target, NULL);
    if (fetch->reader == 2U) {
        ID3D11DeviceContext_DrawInstanced(context, 1U, fetch->count, 0U, fetch->start);
    } else if (fetch->indexed) {
        ID3D11DeviceContext_DrawIndexed(context, fetch->count, 0U, (INT)fetch->start);
    } else {
        ID3D11DeviceContext_Draw(context, fetch->count, fetch->start);
    }
    RELEASE(layout);
    return true;
}

static void clear_points(struct rules *rules, const struct points *points) {
    static const float untouched[4] = {-7.0F, -7.0F, -7.0F, -7.0F};
    ID3D11DeviceContext_ClearRenderTargetView(rules->gpu.context, points->target, untouched);
}

// Compares the pixels of a fetch, from first_pixel on. A draw that changed no pixel counts as left
// out and not as wrong.
static void judge_fetch(struct rules *rules, const struct points *points, const struct fetch *fetch,
                        const float *pixels, unsigned first_pixel) {
    bool drawn = false;
    for (unsigned at = 0U; at < fetch->count * 4U; at++) {
        drawn = (drawn || pixels[(first_pixel * 4U) + at] != -7.0F) != 0;
    }
    if (!drawn) {
        rules->missing++;
        return;
    }
    for (unsigned point = 0U; point < fetch->count; point++) {
        float wanted[4];
        // An index is added to the start in 32 bits, as the vertex number of a draw is.
        wanted_vertex(points, fetch, fetch->start + point, wanted);
        expect_floats(rules, fetch->part, &pixels[(size_t)(first_pixel + point) * 4U], wanted, 4U,
                      0.001F);
    }
}

static bool read_points(struct rules *rules, const struct points *points, float *pixels) {
    return read_texture(rules, points->texture, 16U, (uint8_t *)pixels);
}

static void run_fetches(struct rules *rules, const struct fetch *fetches, size_t count) {
    struct points points;
    if (make_points(rules, &points)) {
        ID3D11DeviceContext_IASetPrimitiveTopology(rules->gpu.context,
                                                   D3D11_PRIMITIVE_TOPOLOGY_POINTLIST);
        for (size_t index = 0U; index < count; index++) {
            float pixels[POINTS * 4U] = {0.0F};
            clear_points(rules, &points);
            if (draw_fetch(rules, &points, &fetches[index], 0U) &&
                read_points(rules, &points, pixels)) {
                judge_fetch(rules, &points, &fetches[index], pixels, 0U);
            }
        }
    }
    release_points(&points);
}

#define FETCHES(table) (table), sizeof(table) / sizeof(table)[0]

#define FLOAT4 DXGI_FORMAT_R32G32B32A32_FLOAT
#define FLOAT3 DXGI_FORMAT_R32G32B32_FLOAT
#define FLOAT2 DXGI_FORMAT_R32G32_FLOAT

// 256 bytes hold 16 elements of 16 bytes.
static void vertices_float4(struct rules *rules) {
    static const struct fetch fetches[] = {
        {"FLOAT4", FLOAT4, 0U, 16U, 0U, 13U, 6U, false, false},
    };
    run_fetches(rules, FETCHES(fetches));
}

// Elements 19 and 20 of 12 bytes end inside 256 bytes, element 21 starts inside and ends outside.
static void vertices_float3(struct rules *rules) {
    static const struct fetch fetches[] = {
        {"FLOAT3", FLOAT3, 0U, 12U, 0U, 19U, 4U, false, false},
        {"FLOAT3 of 16 bytes", FLOAT3, 0U, 16U, 0U, 14U, 4U, false, false},
    };
    run_fetches(rules, FETCHES(fetches));
}

static void vertices_narrow(struct rules *rules) {
    static const struct fetch fetches[] = {
        {"FLOAT2", FLOAT2, 0U, 8U, 0U, 30U, 4U, false, false},
        {"FLOAT", DXGI_FORMAT_R32_FLOAT, 0U, 4U, 0U, 62U, 4U, false, false},
        {"R8G8B8A8_UNORM", DXGI_FORMAT_R8G8B8A8_UNORM, 0U, 4U, 0U, 62U, 4U, false, false},
        {"R32_UINT", DXGI_FORMAT_R32_UINT, 1U, 4U, 0U, 62U, 4U, false, false},
        {"R10G10B10A2_UINT", DXGI_FORMAT_R10G10B10A2_UINT, 1U, 4U, 0U, 62U, 4U, false, false},
        {"B8G8R8X8_UNORM", DXGI_FORMAT_B8G8R8X8_UNORM, 0U, 4U, 0U, 62U, 4U, false, false},
    };
    run_fetches(rules, FETCHES(fetches));
}

// An offset near and past the end, and a stride of 0, which reads one element for every vertex.
static void vertices_offsets(struct rules *rules) {
    static const struct fetch fetches[] = {
        {"offset 224", FLOAT4, 0U, 16U, 224U, 0U, 4U, false, false},
        {"offset at the end", FLOAT4, 0U, 16U, 256U, 0U, 2U, false, false},
        {"offset past the end", FLOAT3, 0U, 12U, 4096U, 0U, 2U, false, false},
        {"stride 0", FLOAT4, 0U, 0U, 16U, 5U, 3U, false, false},
        {"stride 0 past the end", FLOAT4, 0U, 0U, 256U, 0U, 3U, false, false},
    };
    run_fetches(rules, FETCHES(fetches));
}

// Only floats: of a uint attribute without a buffer, a GPU gives a w of 1 and Microsoft's software
// device 0.
static void vertices_no_buffer(struct rules *rules) {
    static const struct fetch fetches[] = {
        {"FLOAT4 without a buffer", FLOAT4, 0U, 16U, 0U, 0U, 2U, true, false},
        {"FLOAT3 without a buffer", FLOAT3, 0U, 12U, 0U, 0U, 2U, true, false},
        {"FLOAT2 without a buffer", FLOAT2, 0U, 0U, 0U, 0U, 2U, true, false},
    };
    run_fetches(rules, FETCHES(fetches));
}

// The data of the instances, and vertices behind the base vertex of an indexed draw.
static void vertices_draws(struct rules *rules) {
    static const struct fetch fetches[] = {
        {"instances", FLOAT4, 2U, 16U, 0U, 14U, 4U, false, false},
        {"indexed", FLOAT3, 0U, 12U, 0U, 19U, 4U, false, true},
    };
    run_fetches(rules, FETCHES(fetches));
}

// ---- Vertices through geometry and tessellation ----------------------------------------------

static void draw_through_stage(struct rules *rules, bool tessellation) {
    static const struct fetch fetches[] = {
        {"FLOAT4", FLOAT4, 0U, 16U, 0U, 13U, 6U, false, false},
        {"FLOAT3", FLOAT3, 0U, 12U, 0U, 19U, 4U, false, true},
        {"without a buffer", FLOAT3, 0U, 12U, 0U, 0U, 2U, true, false},
    };
    ID3D11Device *device = rules->gpu.device;
    ID3D11DeviceContext *context = rules->gpu.context;
    ID3D11GeometryShader *geometry = NULL;
    ID3D11HullShader *hull = NULL;
    ID3D11DomainShader *domain = NULL;
    ID3D10Blob *first = compile(rules, vertices_hlsl, tessellation ? "hs_point" : "gs_point",
                                tessellation ? "hs_5_0" : "gs_5_0", false);
    ID3D10Blob *second =
        tessellation ? compile(rules, vertices_hlsl, "ds_point", "ds_5_0", false) : NULL;
    bool ready = first != NULL;
    if (ready && tessellation) {
        ready =
            (second != NULL &&
             made(rules, "CreateHullShader",
                  ID3D11Device_CreateHullShader(device, ID3D10Blob_GetBufferPointer(first),
                                                ID3D10Blob_GetBufferSize(first), NULL, &hull)) &&
             made(rules, "CreateDomainShader",
                  ID3D11Device_CreateDomainShader(device, ID3D10Blob_GetBufferPointer(second),
                                                  ID3D10Blob_GetBufferSize(second), NULL,
                                                  &domain))) != 0;
    } else if (ready) {
        ready = made(rules, "CreateGeometryShader",
                     ID3D11Device_CreateGeometryShader(device, ID3D10Blob_GetBufferPointer(first),
                                                       ID3D10Blob_GetBufferSize(first), NULL,
                                                       &geometry));
    }
    struct points points;
    if (ready && make_points(rules, &points)) {
        ID3D11DeviceContext_IASetPrimitiveTopology(
            context, tessellation ? D3D11_PRIMITIVE_TOPOLOGY_1_CONTROL_POINT_PATCHLIST
                                  : D3D11_PRIMITIVE_TOPOLOGY_POINTLIST);
        ID3D11DeviceContext_GSSetShader(context, geometry, NULL, 0U);
        ID3D11DeviceContext_HSSetShader(context, hull, NULL, 0U);
        ID3D11DeviceContext_DSSetShader(context, domain, NULL, 0U);
        for (size_t index = 0U; index < sizeof fetches / sizeof fetches[0]; index++) {
            float pixels[POINTS * 4U] = {0.0F};
            clear_points(rules, &points);
            if (draw_fetch(rules, &points, &fetches[index], 0U) &&
                read_points(rules, &points, pixels)) {
                judge_fetch(rules, &points, &fetches[index], pixels, 0U);
            }
        }
    }
    if (ready) {
        release_points(&points);
    }
    RELEASE(domain);
    RELEASE(hull);
    RELEASE(geometry);
    RELEASE(second);
    RELEASE(first);
}

static void stages_geometry(struct rules *rules) { draw_through_stage(rules, false); }

static void stages_tessellation(struct rules *rules) { draw_through_stage(rules, true); }

// ---- Atomics --------------------------------------------------------------------------------

// The same eight atomics on elements 0 to 7 of a view that holds four: elements 4 to 7 lie behind
// it. The compare values of elements 1 and 5 are what the buffers hold there, so that a compare
// exchange that goes through changes them.
static const char atomics_hlsl[] =
    "RWBuffer<uint> typed : register(u0);\n"
    "RWStructuredBuffer<uint> results : register(u1);\n"
    "struct pair {\n"
    "    uint kept;\n"
    "    uint counted;\n"
    "};\n"
    "RWStructuredBuffer<pair> pairs : register(u2);\n"
    "cbuffer given : register(b0) {\n"
    "    uint4 base;\n"
    "};\n"
    "#define ATOMICS \\\n"
    "    uint was = 0; \\\n"
    "    InterlockedAdd(AT(0), 5, was); \\\n"
    "    results[0] = was; \\\n"
    "    InterlockedCompareExchange(AT(1), base.x + 1, 77, was); \\\n"
    "    results[1] = was; \\\n"
    "    InterlockedCompareExchange(AT(2), 9999, 78, was); \\\n"
    "    results[2] = was; \\\n"
    "    InterlockedAdd(AT(3), 1); \\\n"
    "    InterlockedAdd(AT(4), 5, was); \\\n"
    "    results[3] = was; \\\n"
    "    InterlockedCompareExchange(AT(5), base.x + 5, 79, was); \\\n"
    "    results[4] = was; \\\n"
    "    InterlockedAdd(AT(6), 1); \\\n"
    "    InterlockedExchange(AT(7), 80, was); \\\n"
    "    results[5] = was;\n"
    "#define AT(i) typed[i]\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_typed() {\n"
    "    ATOMICS\n"
    "}\n"
    "#undef AT\n"
    "#define AT(i) pairs[i].counted\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_structured() {\n"
    "    ATOMICS\n"
    "}\n";

// Microsoft's compiler alone has these methods.
static const char raw_hlsl[] = "RWByteAddressBuffer raw : register(u3);\n"
                               "RWStructuredBuffer<uint> results : register(u1);\n"
                               "cbuffer given : register(b0) {\n"
                               "    uint4 base;\n"
                               "};\n"
                               "[numthreads(1, 1, 1)]\n"
                               "void cs_raw() {\n"
                               "    uint was = 0;\n"
                               "    raw.InterlockedAdd(0, 5, was);\n"
                               "    results[0] = was;\n"
                               "    raw.InterlockedCompareExchange(4, base.x + 1, 77, was);\n"
                               "    results[1] = was;\n"
                               "    raw.InterlockedCompareExchange(8, 9999, 78, was);\n"
                               "    results[2] = was;\n"
                               "    raw.InterlockedAdd(12, 1);\n"
                               "    raw.InterlockedAdd(16, 5, was);\n"
                               "    results[3] = was;\n"
                               "    raw.InterlockedCompareExchange(20, base.x + 5, 79, was);\n"
                               "    results[4] = was;\n"
                               "    raw.InterlockedAdd(24, 1);\n"
                               "    raw.InterlockedExchange(28, 80, was);\n"
                               "    results[5] = was;\n"
                               "}\n";

enum atomic_kind { ATOMIC_TYPED, ATOMIC_STRUCTURED, ATOMIC_RAW };

// A buffer of ATOMIC_ELEMENTS whose counted word of element i is 10 + i, with a view of
// ATOMIC_VIEWED elements from first on.
struct atomic_target {
    ID3D11Buffer *buffer;
    ID3D11UnorderedAccessView *view;
    // The words of each element; the counted one is the last.
    unsigned words;
};

static void release_atomic(struct atomic_target *target) {
    RELEASE(target->view);
    RELEASE(target->buffer);
}

static void atomic_words(uint32_t *words, unsigned stride) {
    for (unsigned element = 0U; element < ATOMIC_ELEMENTS; element++) {
        for (unsigned word = 0U; word < stride; word++) {
            words[(element * stride) + word] = word + 1U == stride ? 10U + element : 500U + element;
        }
    }
}

static bool make_atomic(struct rules *rules, enum atomic_kind kind, UINT first,
                        struct atomic_target *target) {
    *target = (struct atomic_target){NULL, NULL, kind == ATOMIC_STRUCTURED ? 2U : 1U};
    uint32_t words[ATOMIC_ELEMENTS * 2U];
    atomic_words(words, target->words);
    D3D11_BUFFER_DESC description = {
        .ByteWidth = ATOMIC_ELEMENTS * target->words * 4U,
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_UNORDERED_ACCESS,
    };
    D3D11_UNORDERED_ACCESS_VIEW_DESC view = {
        .Format = DXGI_FORMAT_R32_UINT,
        .ViewDimension = D3D11_UAV_DIMENSION_BUFFER,
        .Buffer = {.FirstElement = first, .NumElements = ATOMIC_VIEWED, .Flags = 0U},
    };
    if (kind == ATOMIC_STRUCTURED) {
        description.MiscFlags = D3D11_RESOURCE_MISC_BUFFER_STRUCTURED;
        description.StructureByteStride = 8U;
        view.Format = DXGI_FORMAT_UNKNOWN;
    } else if (kind == ATOMIC_RAW) {
        description.MiscFlags = D3D11_RESOURCE_MISC_BUFFER_ALLOW_RAW_VIEWS;
        view.Format = DXGI_FORMAT_R32_TYPELESS;
        view.Buffer.Flags = D3D11_BUFFER_UAV_FLAG_RAW;
    }
    target->buffer = make_buffer(rules, &description, words);
    return (target->buffer != NULL && made(rules, "CreateUnorderedAccessView",
                                           ID3D11Device_CreateUnorderedAccessView(
                                               rules->gpu.device, (ID3D11Resource *)target->buffer,
                                               &view, &target->view))) != 0;
}

// What the atomics of atomics_hlsl leave in the counted words, for a view from first on.
static void atomic_outcome(uint32_t *words, unsigned stride, unsigned first) {
    atomic_words(words, stride);
    uint32_t *counted = &words[(first * stride) + stride - 1U];
    counted[0] += 5U;
    counted[stride] = 77U;
    counted[(size_t)stride * 3U] += 1U;
}

static void atomics_from(struct rules *rules, enum atomic_kind kind, ID3D11ComputeShader *shader,
                         unsigned first) {
    ID3D11DeviceContext *context = rules->gpu.context;
    struct atomic_target target = {NULL, NULL, 1U};
    struct results results = {NULL, NULL};
    // The counted word of element 0 of the view, from which the compare values follow.
    ID3D11Buffer *constants = four_words(rules, 10U + first, 0U, 0U, 0U);
    if (constants != NULL && make_atomic(rules, kind, first, &target) &&
        make_results(rules, &results)) {
        static const UINT slots[3] = {0U, 2U, 3U};
        ID3D11DeviceContext_CSSetConstantBuffers(context, 0U, 1U, &constants);
        set_uav(rules, slots[kind], target.view);
        set_uav(rules, 1U, results.view);
        dispatch(rules, shader, 1U);
        uint32_t is[ATOMIC_ELEMENTS * 2U] = {0U};
        uint32_t wanted[ATOMIC_ELEMENTS * 2U] = {0U};
        atomic_outcome(wanted, target.words, first);
        if (read_buffer(rules, target.buffer, is, ATOMIC_ELEMENTS * target.words * 4U)) {
            expect_words(rules, first == 0U ? "memory, view from 0" : "memory, view from 4", is,
                         wanted, (size_t)ATOMIC_ELEMENTS * target.words);
        }
        // The atomics inside the view give the old values. What one past the end gives is only
        // printed: Direct3D leaves it open.
        uint32_t returned[6] = {0U};
        const uint32_t inside[3] = {10U + first, 11U + first, 12U + first};
        if (read_buffer(rules, results.buffer, returned, sizeof returned)) {
            expect_words(rules, "returned inside", returned, inside, 3U);
            pp_test_line(rules->run,
                         "info: rules: %s: %s: view from %u: past the end gave %u %u %u",
                         rules->row, rules->step, first, (unsigned)returned[3],
                         (unsigned)returned[4], (unsigned)returned[5]);
        }
        ID3D11DeviceContext_ClearState(context);
        release_results(&results);
    }
    release_atomic(&target);
    RELEASE(constants);
}

static void atomics_of(struct rules *rules, enum atomic_kind kind, const char *source,
                       const char *entry) {
    ID3D11ComputeShader *shader = compute_shader(rules, source, entry, kind == ATOMIC_RAW);
    if (shader != NULL) {
        atomics_from(rules, kind, shader, 0U);
        atomics_from(rules, kind, shader, 4U);
    }
    RELEASE(shader);
}

static void atomics_typed(struct rules *rules) {
    atomics_of(rules, ATOMIC_TYPED, atomics_hlsl, "cs_typed");
}

static void atomics_structured(struct rules *rules) {
    atomics_of(rules, ATOMIC_STRUCTURED, atomics_hlsl, "cs_structured");
}

static void atomics_raw(struct rules *rules) { atomics_of(rules, ATOMIC_RAW, raw_hlsl, "cs_raw"); }

// ---- MipLODBias -----------------------------------------------------------------------------

// The gradients of cs_grad and the coordinates of ps_level give level 2 of a texture of 64 texels:
// four texels for each step. ps_level has a source of its own, because Wine's compiler refuses a
// whole source that calls a method which it lacks.
static const char bias_hlsl[] =
    "Texture2D<float> levels : register(t0);\n"
    "SamplerState sampling : register(s0);\n"
    "RWStructuredBuffer<uint> results : register(u0);\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_grad() {\n"
    "    float2 across = float2(4.0 / 64.0, 0.0);\n"
    "    float2 down = float2(0.0, 4.0 / 64.0);\n"
    "    results[0] = asuint(levels.SampleGrad(sampling, float2(0.5, 0.5), across, down));\n"
    "}\n";

static const char level_hlsl[] =
    "Texture2D<float> levels : register(t0);\n"
    "SamplerState sampling : register(s0);\n"
    "struct covered {\n"
    "    float4 position : SV_POSITION;\n"
    "    float2 at : TEXCOORD0;\n"
    "};\n"
    "covered vs_covered(uint id : SV_VertexID) {\n"
    "    float2 corner = float2((id << 1) & 2, id & 2);\n"
    "    covered result;\n"
    "    result.position = float4(corner.x * 2.0 - 1.0, 1.0 - corner.y * 2.0, 0.0, 1.0);\n"
    "    result.at = corner;\n"
    "    return result;\n"
    "}\n"
    "float4 ps_level(covered input) : SV_TARGET {\n"
    "    return float4(levels.CalculateLevelOfDetail(sampling, input.at),\n"
    "                  levels.CalculateLevelOfDetailUnclamped(sampling, input.at), 0.0, 1.0);\n"
    "}\n";

struct bias_case {
    const char *part;
    float bias;
    float lowest;
    float highest;
    // The level that SampleGrad reads and that CalculateLevelOfDetail gives, and the one that
    // CalculateLevelOfDetailUnclamped gives.
    float clamped;
    float unclamped;
};

static const struct bias_case bias_cases[] = {
    {"bias -1", -1.0F, 0.0F, D3D11_FLOAT32_MAX, 1.0F, 1.0F},
    {"bias 0", 0.0F, 0.0F, D3D11_FLOAT32_MAX, 2.0F, 2.0F},
    {"bias 1", 1.0F, 0.0F, D3D11_FLOAT32_MAX, 3.0F, 3.0F},
    {"bias 1 with MaxLOD 2", 1.0F, 0.0F, 2.0F, 2.0F, 3.0F},
    {"bias -1 with MinLOD 2", -1.0F, 2.0F, D3D11_FLOAT32_MAX, 2.0F, 1.0F},
};

#define BIAS_CASES (sizeof bias_cases / sizeof bias_cases[0])

// A texture of 64 texels whose level i holds i.
static ID3D11ShaderResourceView *numbered_levels(struct rules *rules) {
    static float texels[MIP_SIDE * MIP_SIDE];
    ID3D11Texture2D *texture = NULL;
    const D3D11_TEXTURE2D_DESC description = {
        .Width = MIP_SIDE,
        .Height = MIP_SIDE,
        .MipLevels = MIP_LEVELS,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R32_FLOAT,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_SHADER_RESOURCE,
    };
    if (!made(rules, "CreateTexture2D",
              ID3D11Device_CreateTexture2D(rules->gpu.device, &description, NULL, &texture))) {
        return NULL;
    }
    for (unsigned level = 0U; level < MIP_LEVELS; level++) {
        for (unsigned index = 0U; index < MIP_SIDE * MIP_SIDE; index++) {
            texels[index] = (float)level;
        }
        ID3D11DeviceContext_UpdateSubresource(rules->gpu.context, (ID3D11Resource *)texture, level,
                                              NULL, texels, (MIP_SIDE >> level) * 4U, 0U);
    }
    ID3D11ShaderResourceView *view = make_view(rules, texture, NULL);
    RELEASE(texture);
    return view;
}

static ID3D11SamplerState *bias_sampler(struct rules *rules, const struct bias_case *bias,
                                        D3D11_FILTER filter) {
    const D3D11_SAMPLER_DESC description = {
        .Filter = filter,
        .AddressU = D3D11_TEXTURE_ADDRESS_CLAMP,
        .AddressV = D3D11_TEXTURE_ADDRESS_CLAMP,
        .AddressW = D3D11_TEXTURE_ADDRESS_CLAMP,
        .MipLODBias = bias->bias,
        .MaxAnisotropy = 1U,
        .ComparisonFunc = D3D11_COMPARISON_NEVER,
        .MinLOD = bias->lowest,
        .MaxLOD = bias->highest,
    };
    return make_sampler(rules, &description);
}

static void bias_grad(struct rules *rules) {
    ID3D11DeviceContext *context = rules->gpu.context;
    ID3D11ComputeShader *shader = compute_shader(rules, bias_hlsl, "cs_grad", false);
    ID3D11ShaderResourceView *view = shader != NULL ? numbered_levels(rules) : NULL;
    for (size_t index = 0U; index < BIAS_CASES && view != NULL; index++) {
        ID3D11SamplerState *sampler =
            bias_sampler(rules, &bias_cases[index], D3D11_FILTER_MIN_MAG_MIP_POINT);
        struct results results = {NULL, NULL};
        if (sampler != NULL && make_results(rules, &results)) {
            ID3D11DeviceContext_CSSetShaderResources(context, 0U, 1U, &view);
            ID3D11DeviceContext_CSSetSamplers(context, 0U, 1U, &sampler);
            set_uav(rules, 0U, results.view);
            dispatch(rules, shader, 1U);
            float is = -1.0F;
            if (read_buffer(rules, results.buffer, &is, sizeof is)) {
                expect_floats(rules, bias_cases[index].part, &is, &bias_cases[index].clamped, 1U,
                              0.01F);
            }
        }
        release_results(&results);
        RELEASE(sampler);
    }
    RELEASE(view);
    RELEASE(shader);
}

// A target of R32G32B32A32_FLOAT of side by side texels, with its view.
struct floats_target {
    ID3D11Texture2D *texture;
    ID3D11RenderTargetView *view;
};

static bool make_floats_target(struct rules *rules, UINT side, struct floats_target *target) {
    *target = (struct floats_target){NULL, NULL};
    const D3D11_TEXTURE2D_DESC description = {
        .Width = side,
        .Height = side,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R32G32B32A32_FLOAT,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_RENDER_TARGET,
    };
    return (made(rules, "CreateTexture2D",
                 ID3D11Device_CreateTexture2D(rules->gpu.device, &description, NULL,
                                              &target->texture)) &&
            made(rules, "CreateRenderTargetView",
                 ID3D11Device_CreateRenderTargetView(
                     rules->gpu.device, (ID3D11Resource *)target->texture, NULL, &target->view))) !=
           0;
}

static void release_floats_target(struct floats_target *target) {
    RELEASE(target->view);
    RELEASE(target->texture);
}

// Draws one triangle that covers the whole of targets of side texels.
static void draw_covering(struct rules *rules, ID3D11VertexShader *vertices,
                          ID3D11PixelShader *pixels, UINT count,
                          ID3D11RenderTargetView *const *targets, UINT side) {
    ID3D11DeviceContext *context = rules->gpu.context;
    const D3D11_VIEWPORT viewport = {0.0F, 0.0F, (float)side, (float)side, 0.0F, 1.0F};
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ID3D11DeviceContext_VSSetShader(context, vertices, NULL, 0U);
    ID3D11DeviceContext_PSSetShader(context, pixels, NULL, 0U);
    ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
    ID3D11DeviceContext_OMSetRenderTargets(context, count, targets, NULL);
    ID3D11DeviceContext_Draw(context, 3U, 0U);
}

static void bias_level(struct rules *rules) {
    ID3D11DeviceContext *context = rules->gpu.context;
    ID3D11PixelShader *pixels = pixel_shader(rules, level_hlsl, "ps_level", true);
    ID3D11VertexShader *vertices =
        pixels != NULL ? vertex_shader(rules, level_hlsl, "vs_covered", NULL) : NULL;
    ID3D11ShaderResourceView *view = vertices != NULL ? numbered_levels(rules) : NULL;
    struct floats_target target = {NULL, NULL};
    const bool ready = (view != NULL && make_floats_target(rules, LEVEL_SIDE, &target)) != 0;
    for (size_t index = 0U; index < BIAS_CASES && ready; index++) {
        ID3D11SamplerState *sampler =
            bias_sampler(rules, &bias_cases[index], D3D11_FILTER_MIN_MAG_MIP_LINEAR);
        if (sampler != NULL) {
            static float texels[LEVEL_SIDE * LEVEL_SIDE * 4U];
            ID3D11DeviceContext_PSSetShaderResources(context, 0U, 1U, &view);
            ID3D11DeviceContext_PSSetSamplers(context, 0U, 1U, &sampler);
            draw_covering(rules, vertices, pixels, 1U, &target.view, LEVEL_SIDE);
            const float wanted[2] = {bias_cases[index].clamped, bias_cases[index].unclamped};
            if (read_texture(rules, target.texture, 16U, (uint8_t *)texels)) {
                const size_t middle = (size_t)((LEVEL_SIDE * LEVEL_SIDE) + LEVEL_SIDE) / 2U;
                expect_floats(rules, bias_cases[index].part, &texels[middle * 4U], wanted, 2U,
                              0.02F);
            }
        }
        RELEASE(sampler);
    }
    release_floats_target(&target);
    RELEASE(view);
    RELEASE(vertices);
    RELEASE(pixels);
}

// ---- float3: what CheckFormatSupport promises -----------------------------------------------

// What a texture of three numbers is asked to do, when CheckFormatSupport promises it.
static const char support_hlsl[] =
    "Texture2D<float4> texels : register(t0);\n"
    "SamplerState nearest : register(s0);\n"
    "RWStructuredBuffer<uint> results : register(u0);\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_sample() {\n"
    "    float4 texel = texels.SampleLevel(nearest, float2(0.5, 0.5), 0.0);\n"
    "    results[0] = asuint(texel.x);\n"
    "    results[1] = asuint(texel.y);\n"
    "    results[2] = asuint(texel.z);\n"
    "}\n"
    "float4 vs_covered(uint id : SV_VertexID) : SV_POSITION {\n"
    "    float2 corner = float2((id << 1) & 2, id & 2);\n"
    "    return float4(corner.x * 2.0 - 1.0, 1.0 - corner.y * 2.0, 0.0, 1.0);\n"
    "}\n"
    "float4 ps_added() : SV_TARGET {\n"
    "    return float4(4.0, 5.0, 6.0, 0.0);\n"
    "}\n";

#define SUPPORT_SIDE 4U
#define SUPPORT_LEVELS 3U
// The texels of all levels: 16, 4 and 1.
#define SUPPORT_TEXELS 21U
// Where level 1 starts.
#define SUPPORT_NEXT 16U

struct three_texture {
    ID3D11Texture2D *texture;
    ID3D11ShaderResourceView *view;
    ID3D11RenderTargetView *target;
};

static void release_three(struct three_texture *three) {
    RELEASE(three->target);
    RELEASE(three->view);
    RELEASE(three->texture);
}

// A texture of levels levels whose texels all hold the three words of texel.
static bool make_three(struct rules *rules, DXGI_FORMAT format, UINT levels, UINT bind, UINT misc,
                       const uint32_t texel[3], struct three_texture *three) {
    *three = (struct three_texture){NULL, NULL, NULL};
    uint32_t data[SUPPORT_SIDE * SUPPORT_SIDE * 3U];
    for (unsigned index = 0U; index < SUPPORT_SIDE * SUPPORT_SIDE; index++) {
        memcpy(&data[(size_t)index * 3U], texel, 3U * sizeof *texel);
    }
    D3D11_SUBRESOURCE_DATA initial[SUPPORT_LEVELS];
    for (UINT level = 0U; level < levels; level++) {
        initial[level] = (D3D11_SUBRESOURCE_DATA){data, (SUPPORT_SIDE >> level) * 12U, 0U};
    }
    const D3D11_TEXTURE2D_DESC description = {
        .Width = SUPPORT_SIDE,
        .Height = SUPPORT_SIDE,
        .MipLevels = levels,
        .ArraySize = 1U,
        .Format = format,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = bind,
        .MiscFlags = misc,
    };
    bool complete = made(
        rules, "CreateTexture2D (three numbers)",
        ID3D11Device_CreateTexture2D(rules->gpu.device, &description, initial, &three->texture));
    if (complete && (bind & (UINT)D3D11_BIND_SHADER_RESOURCE) != 0U) {
        three->view = make_view(rules, three->texture, NULL);
        complete = three->view != NULL;
    }
    if (complete && (bind & (UINT)D3D11_BIND_RENDER_TARGET) != 0U) {
        complete =
            made(rules, "CreateRenderTargetView",
                 ID3D11Device_CreateRenderTargetView(
                     rules->gpu.device, (ID3D11Resource *)three->texture, NULL, &three->target));
    }
    return complete;
}

// Compares count texels of the texture from texel first on with one value.
static void expect_three(struct rules *rules, const char *part, struct three_texture *three,
                         unsigned first, unsigned count, const uint32_t texel[3]) {
    uint32_t words[SUPPORT_TEXELS * 3U] = {0U};
    if (read_texture(rules, three->texture, 12U, (uint8_t *)words)) {
        for (unsigned index = first; index < first + count; index++) {
            expect_words(rules, part, &words[(size_t)index * 3U], texel, 3U);
        }
    }
}

static const float one_two_three[4] = {1.0F, 2.0F, 3.0F, 0.0F};

// A clear of a render target, and with blended an addition of 4, 5, 6 to it.
static void try_target(struct rules *rules, const struct three_kind *kind, bool blended) {
    const uint32_t zero[3] = {0U, 0U, 0U};
    uint32_t wanted[3];
    for (unsigned at = 0U; at < 3U; at++) {
        const float value = one_two_three[at] + (blended ? (float)(4U + at) : 0.0F);
        wanted[at] = kind->format == DXGI_FORMAT_R32G32B32_FLOAT ? bits_of(value) : at + 1U;
    }
    struct three_texture three;
    if (make_three(rules, kind->format, 1U, D3D11_BIND_RENDER_TARGET, 0U, zero, &three)) {
        ID3D11DeviceContext *context = rules->gpu.context;
        ID3D11DeviceContext_ClearRenderTargetView(context, three.target, one_two_three);
        if (blended) {
            // Every target gets values that are valid, though only the first is used.
            D3D11_BLEND_DESC description = {.AlphaToCoverageEnable = FALSE};
            for (unsigned index = 0U; index < 8U; index++) {
                description.RenderTarget[index] = (D3D11_RENDER_TARGET_BLEND_DESC){
                    .BlendEnable = TRUE,
                    .SrcBlend = D3D11_BLEND_ONE,
                    .DestBlend = D3D11_BLEND_ONE,
                    .BlendOp = D3D11_BLEND_OP_ADD,
                    .SrcBlendAlpha = D3D11_BLEND_ONE,
                    .DestBlendAlpha = D3D11_BLEND_ZERO,
                    .BlendOpAlpha = D3D11_BLEND_OP_ADD,
                    .RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_ALL,
                };
            }
            ID3D11BlendState *adding = NULL;
            ID3D11VertexShader *vertices = vertex_shader(rules, support_hlsl, "vs_covered", NULL);
            ID3D11PixelShader *pixels = pixel_shader(rules, support_hlsl, "ps_added", false);
            if (vertices != NULL && pixels != NULL &&
                made(rules, "CreateBlendState",
                     ID3D11Device_CreateBlendState(rules->gpu.device, &description, &adding))) {
                ID3D11DeviceContext_OMSetBlendState(context, adding, NULL, 0xFFFFFFFFU);
                draw_covering(rules, vertices, pixels, 1U, &three.target, SUPPORT_SIDE);
                ID3D11DeviceContext_OMSetBlendState(context, NULL, NULL, 0xFFFFFFFFU);
            }
            RELEASE(adding);
            RELEASE(pixels);
            RELEASE(vertices);
        }
        ID3D11DeviceContext_OMSetRenderTargets(context, 0U, NULL, NULL);
        expect_three(rules, blended ? "a promised blend" : "a promised render target", &three, 0U,
                     SUPPORT_SIDE * SUPPORT_SIDE, wanted);
    }
    release_three(&three);
}

// A point sample in a compute shader.
static void try_sample(struct rules *rules) {
    uint32_t texel[3];
    for (unsigned at = 0U; at < 3U; at++) {
        texel[at] = bits_of(one_two_three[at]);
    }
    const D3D11_SAMPLER_DESC point = {
        .Filter = D3D11_FILTER_MIN_MAG_MIP_POINT,
        .AddressU = D3D11_TEXTURE_ADDRESS_CLAMP,
        .AddressV = D3D11_TEXTURE_ADDRESS_CLAMP,
        .AddressW = D3D11_TEXTURE_ADDRESS_CLAMP,
        .MaxAnisotropy = 1U,
        .ComparisonFunc = D3D11_COMPARISON_NEVER,
        .MaxLOD = D3D11_FLOAT32_MAX,
    };
    ID3D11ComputeShader *shader = compute_shader(rules, support_hlsl, "cs_sample", false);
    ID3D11SamplerState *sampler = make_sampler(rules, &point);
    struct results results = {NULL, NULL};
    struct three_texture three = {NULL, NULL, NULL};
    if (shader != NULL && sampler != NULL && make_results(rules, &results) &&
        make_three(rules, DXGI_FORMAT_R32G32B32_FLOAT, 1U, D3D11_BIND_SHADER_RESOURCE, 0U, texel,
                   &three)) {
        ID3D11DeviceContext_CSSetShaderResources(rules->gpu.context, 0U, 1U, &three.view);
        ID3D11DeviceContext_CSSetSamplers(rules->gpu.context, 0U, 1U, &sampler);
        set_uav(rules, 0U, results.view);
        dispatch(rules, shader, 1U);
        uint32_t is[3] = {0U};
        if (read_buffer(rules, results.buffer, is, sizeof is)) {
            expect_words(rules, "a promised sample", is, texel, 3U);
        }
        ID3D11DeviceContext_ClearState(rules->gpu.context);
    }
    release_three(&three);
    release_results(&results);
    RELEASE(sampler);
    RELEASE(shader);
}

// A level below the first, written by UpdateSubresource, and with autogen by GenerateMips.
static void try_mips(struct rules *rules, const struct three_kind *kind, bool autogen) {
    const uint32_t first[3] = {kind->one, kind->one, kind->one};
    const uint32_t next[3] = {kind->first, kind->first, kind->first};
    const UINT bind = autogen ? (UINT)D3D11_BIND_SHADER_RESOURCE | (UINT)D3D11_BIND_RENDER_TARGET
                              : (UINT)D3D11_BIND_SHADER_RESOURCE;
    struct three_texture three;
    if (make_three(rules, kind->format, SUPPORT_LEVELS, bind,
                   autogen ? (UINT)D3D11_RESOURCE_MISC_GENERATE_MIPS : 0U, first, &three)) {
        if (autogen) {
            ID3D11DeviceContext_GenerateMips(rules->gpu.context, three.view);
            expect_three(rules, "promised mip generation", &three, SUPPORT_NEXT, 4U, first);
        } else {
            uint32_t data[4U * 3U];
            for (unsigned index = 0U; index < 4U; index++) {
                memcpy(&data[(size_t)index * 3U], next, sizeof next);
            }
            ID3D11DeviceContext_UpdateSubresource(
                rules->gpu.context, (ID3D11Resource *)three.texture, 1U, NULL, data, 24U, 0U);
            expect_three(rules, "a promised mip level", &three, SUPPORT_NEXT, 4U, next);
        }
    }
    release_three(&three);
}

// Windows promises the buffer and its uses for the formats of three numbers. What it promises a
// texture of them differs between a GPU and Microsoft's software device, so the step holds every
// device to its own promise: what CheckFormatSupport says must work.
static void float3_support(struct rules *rules) {
    const UINT promised = (UINT)D3D11_FORMAT_SUPPORT_BUFFER |
                          (UINT)D3D11_FORMAT_SUPPORT_IA_VERTEX_BUFFER |
                          (UINT)D3D11_FORMAT_SUPPORT_SHADER_LOAD;
    for (unsigned index = 0U; index < 3U; index++) {
        const struct three_kind *kind = &three_kinds[index];
        UINT support = 0U;
        if (!made(rules, "CheckFormatSupport",
                  ID3D11Device_CheckFormatSupport(rules->gpu.device, kind->format, &support))) {
            continue;
        }
        const uint32_t is = support & promised;
        const uint32_t wanted = promised;
        expect_words(rules, "the buffer", &is, &wanted, 1U);
        pp_test_line(rules->run, "info: rules: %s: %s: format %u has 0x%X", rules->row, rules->step,
                     (unsigned)kind->format, (unsigned)support);
        if ((support & (UINT)D3D11_FORMAT_SUPPORT_RENDER_TARGET) != 0U) {
            try_target(rules, kind, false);
        }
        if ((support & (UINT)D3D11_FORMAT_SUPPORT_BLENDABLE) != 0U) {
            try_target(rules, kind, true);
        }
        if ((support & (UINT)D3D11_FORMAT_SUPPORT_SHADER_SAMPLE) != 0U &&
            kind->format == DXGI_FORMAT_R32G32B32_FLOAT) {
            try_sample(rules);
        }
        if ((support & (UINT)D3D11_FORMAT_SUPPORT_MIP) != 0U) {
            try_mips(rules, kind, false);
        }
        if ((support & (UINT)D3D11_FORMAT_SUPPORT_MIP_AUTOGEN) != 0U) {
            try_mips(rules, kind, true);
        }
    }
}

// ---- Clears of unordered access views -------------------------------------------------------

// A format with what the two clears give it: the integers are the bits of the channels and the
// floats are converted to the format. Both wanted texels are the bytes in memory. No integer is
// wider than its channel, because a GPU and Microsoft's software device differ there.
struct clear_format {
    DXGI_FORMAT format;
    unsigned texel_bytes;
    UINT integers[4];
    uint32_t integer_texel[2];
    float floats[4];
    uint32_t float_texel[2];
};

static const struct clear_format clear_formats[4] = {
    {
        DXGI_FORMAT_R8G8B8A8_UNORM,
        4U,
        {0x11U, 0x22U, 0x33U, 0x44U},
        {0x44332211U, 0U},
        {1.0F, 0.2F, 0.4F, 0.0F},
        {0x006633FFU, 0U},
    },
    {
        DXGI_FORMAT_R16G16B16A16_FLOAT,
        8U,
        {0x3C00U, 0x4000U, 0xC000U, 0x3800U},
        {0x40003C00U, 0x3800C000U},
        {1.0F, -2.0F, 0.5F, 1024.0F},
        {0xC0003C00U, 0x64003800U},
    },
    {
        DXGI_FORMAT_R32_FLOAT,
        4U,
        {0x3FC00000U, 7U, 8U, 9U},
        {0x3FC00000U, 0U},
        {2.5F, 7.0F, 8.0F, 9.0F},
        {0x40200000U, 0U},
    },
    {
        // 11 bits for red and green and 10 for blue: 1, 0.5 and 2. Only zeros for the integers:
        // of other values a GPU gives 0 where Microsoft's software device writes their bits.
        DXGI_FORMAT_R11G11B10_FLOAT,
        4U,
        {0U, 0U, 0U, 0U},
        {0U, 0U},
        {1.0F, 0.5F, 2.0F, 0.0F},
        {0x801C03C0U, 0U},
    },
};

// The bytes of all subresources of a clear texture of the widest format.
#define CLEAR_BYTES                                                                                \
    (CLEAR_SLICES * ((CLEAR_SIDE * CLEAR_SIDE) + (CLEAR_SIDE * CLEAR_SIDE / 4U)) * 8U)

struct clear_texture {
    ID3D11Texture2D *texture;
    // What the texture should hold.
    uint8_t wanted[CLEAR_BYTES];
    unsigned texel_bytes;
    size_t bytes;
};

// Where subresource level of slice starts in the bytes that read_texture gives.
static size_t clear_start(const struct clear_texture *texture, unsigned level, unsigned slice) {
    const size_t first = (size_t)CLEAR_SIDE * CLEAR_SIDE * texture->texel_bytes;
    const size_t whole = first + (first / 4U);
    return (slice * whole) + (level == 0U ? 0U : first);
}

static void paint_wanted(struct clear_texture *texture, unsigned level, unsigned slice,
                         const uint32_t texel[2]) {
    const size_t side = CLEAR_SIDE >> level;
    const size_t start = clear_start(texture, level, slice);
    for (size_t index = 0U; index < side * side; index++) {
        memcpy(&texture->wanted[start + (index * texture->texel_bytes)], texel,
               texture->texel_bytes);
    }
}

// A view of slices slices of one level, from the slice first on; slices 0 is a view of a 2D
// texture without an array.
static ID3D11UnorderedAccessView *clear_view(struct rules *rules, ID3D11Texture2D *texture,
                                             DXGI_FORMAT format, UINT level, UINT first,
                                             UINT slices) {
    D3D11_UNORDERED_ACCESS_VIEW_DESC description = {
        .Format = format,
        .ViewDimension = D3D11_UAV_DIMENSION_TEXTURE2DARRAY,
        .Texture2DArray = {.MipSlice = level, .FirstArraySlice = first, .ArraySize = slices},
    };
    if (slices == 0U) {
        description.ViewDimension = D3D11_UAV_DIMENSION_TEXTURE2D;
    }
    ID3D11UnorderedAccessView *view = NULL;
    (void)made(rules, "CreateUnorderedAccessView",
               ID3D11Device_CreateUnorderedAccessView(rules->gpu.device, (ID3D11Resource *)texture,
                                                      &description, &view));
    return view;
}

// One clear of one view, and what the texture should hold after it.
static void clear_slices(struct rules *rules, const struct clear_format *format,
                         struct clear_texture *texture, bool integers, UINT level, UINT first,
                         UINT slices) {
    ID3D11UnorderedAccessView *view =
        clear_view(rules, texture->texture, format->format, level, first, slices);
    if (view == NULL) {
        return;
    }
    if (integers) {
        ID3D11DeviceContext_ClearUnorderedAccessViewUint(rules->gpu.context, view,
                                                         format->integers);
    } else {
        ID3D11DeviceContext_ClearUnorderedAccessViewFloat(rules->gpu.context, view, format->floats);
    }
    const unsigned count = slices == 0U ? 1U : slices;
    for (unsigned slice = first; slice < first + count; slice++) {
        paint_wanted(texture, level, slice, integers ? format->integer_texel : format->float_texel);
    }
    RELEASE(view);
}

static bool make_clear_texture(struct rules *rules, const struct clear_format *format, UINT levels,
                               UINT slices, struct clear_texture *texture) {
    texture->texture = NULL;
    texture->texel_bytes = format->texel_bytes;
    texture->bytes = 0U;
    static uint8_t filled[CLEAR_BYTES];
    memset(filled, 0xAB, sizeof filled);
    memset(texture->wanted, 0xAB, sizeof texture->wanted);
    D3D11_SUBRESOURCE_DATA initial[CLEAR_SUBRESOURCES];
    for (UINT index = 0U; index < levels * slices; index++) {
        const UINT side = CLEAR_SIDE >> (index % levels);
        initial[index] = (D3D11_SUBRESOURCE_DATA){filled, side * format->texel_bytes, 0U};
        texture->bytes += (size_t)side * side * format->texel_bytes;
    }
    const D3D11_TEXTURE2D_DESC description = {
        .Width = CLEAR_SIDE,
        .Height = CLEAR_SIDE,
        .MipLevels = levels,
        .ArraySize = slices,
        .Format = format->format,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_UNORDERED_ACCESS,
    };
    return made(
        rules, "CreateTexture2D",
        ID3D11Device_CreateTexture2D(rules->gpu.device, &description, initial, &texture->texture));
}

static void judge_clear(struct rules *rules, const char *part, struct clear_texture *texture) {
    static uint8_t bytes[CLEAR_BYTES];
    if (read_texture(rules, texture->texture, texture->texel_bytes, bytes)) {
        static uint32_t is[CLEAR_BYTES / 4U];
        static uint32_t wanted[CLEAR_BYTES / 4U];
        memcpy(is, bytes, texture->bytes);
        memcpy(wanted, texture->wanted, texture->bytes);
        expect_words(rules, part, is, wanted, texture->bytes / 4U);
    }
    RELEASE(texture->texture);
}

// Both clears of one format: of a texture without an array, of a whole level of an array and of one
// slice of one level, with the rest untouched.
static void clear_format_of(struct rules *rules, const struct clear_format *format) {
    UINT support = 0U;
    if (FAILED(ID3D11Device_CheckFormatSupport(rules->gpu.device, format->format, &support)) ||
        (support & (UINT)D3D11_FORMAT_SUPPORT_TYPED_UNORDERED_ACCESS_VIEW) == 0U) {
        report(rules, "the format has no typed unordered access view");
        return;
    }
    static struct clear_texture texture;
    for (unsigned round = 0U; round < 2U; round++) {
        const bool integers = round == 0U;
        if (make_clear_texture(rules, format, 1U, 1U, &texture)) {
            clear_slices(rules, format, &texture, integers, 0U, 0U, 0U);
            judge_clear(rules, integers ? "Uint, 2D" : "Float, 2D", &texture);
        }
        if (make_clear_texture(rules, format, CLEAR_LEVELS, CLEAR_SLICES, &texture)) {
            clear_slices(rules, format, &texture, integers, 0U, 0U, CLEAR_SLICES);
            clear_slices(rules, format, &texture, round != 0U, 1U, 1U, 1U);
            judge_clear(
                rules, integers ? "Uint level 0, Float one slice" : "Float level 0, Uint one slice",
                &texture);
        }
    }
}

static void clear_rgba8(struct rules *rules) { clear_format_of(rules, &clear_formats[0]); }

static void clear_rgba16f(struct rules *rules) { clear_format_of(rules, &clear_formats[1]); }

static void clear_r32f(struct rules *rules) { clear_format_of(rules, &clear_formats[2]); }

static void clear_r11g11b10f(struct rules *rules) { clear_format_of(rules, &clear_formats[3]); }

// A clear through one view of a buffer of bytes bytes, which the integers or the floats go to. The
// words of the view, count of them from first on, must take the per words of element in turn, and
// the others stay as they were.
struct buffer_clear {
    const char *part;
    UINT bytes;
    UINT misc;
    UINT stride;
    D3D11_UNORDERED_ACCESS_VIEW_DESC view;
    // NULL for a clear with floats.
    const UINT *integers;
    const float *floats;
    unsigned first;
    unsigned count;
    const uint32_t *element;
    unsigned per;
};

static void clear_buffer(struct rules *rules, const struct buffer_clear *clear) {
    uint32_t filled[CLEAR_BUFFER_WORDS];
    uint32_t wanted[CLEAR_BUFFER_WORDS];
    memset(filled, 0xAB, sizeof filled);
    memset(wanted, 0xAB, sizeof wanted);
    for (unsigned index = 0U; index < clear->count; index++) {
        wanted[clear->first + index] = clear->element[index % clear->per];
    }
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = clear->bytes,
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_UNORDERED_ACCESS,
        .MiscFlags = clear->misc,
        .StructureByteStride = clear->stride,
    };
    ID3D11Buffer *buffer = make_buffer(rules, &description, filled);
    ID3D11UnorderedAccessView *view = NULL;
    if (buffer != NULL &&
        made(rules, "CreateUnorderedAccessView",
             ID3D11Device_CreateUnorderedAccessView(rules->gpu.device, (ID3D11Resource *)buffer,
                                                    &clear->view, &view))) {
        if (clear->integers != NULL) {
            ID3D11DeviceContext_ClearUnorderedAccessViewUint(rules->gpu.context, view,
                                                             clear->integers);
        } else {
            ID3D11DeviceContext_ClearUnorderedAccessViewFloat(rules->gpu.context, view,
                                                              clear->floats);
        }
        uint32_t is[CLEAR_BUFFER_WORDS] = {0U};
        if (read_buffer(rules, buffer, is, clear->bytes)) {
            expect_words(rules, clear->part, is, wanted, clear->bytes / 4U);
        }
    }
    RELEASE(view);
    RELEASE(buffer);
}

// Elements 2 to 5 of typed views of three formats.
static void clear_typed(struct rules *rules) {
    for (unsigned index = 0U; index < 3U * 2U; index++) {
        const struct clear_format *format = &clear_formats[index / 2U];
        const bool integers = index % 2U == 0U;
        const unsigned per = format->texel_bytes / 4U;
        const struct buffer_clear clear = {
            .part = integers ? "Uint" : "Float",
            .bytes = CLEAR_BUFFER_WORDS * 4U,
            .view =
                {
                    .Format = format->format,
                    .ViewDimension = D3D11_UAV_DIMENSION_BUFFER,
                    .Buffer =
                        {
                            .FirstElement = 2U,
                            .NumElements = 4U,
                            .Flags = 0U,
                        },
                },
            .integers = integers ? format->integers : NULL,
            .floats = format->floats,
            .first = 2U * per,
            .count = 4U * per,
            .element = integers ? format->integer_texel : format->float_texel,
            .per = per,
        };
        clear_buffer(rules, &clear);
    }
}

// A raw and a structured view take the first of the four words for all of their words.
// ClearUnorderedAccessViewFloat takes neither view, so only the integers are tried. The raw view
// holds 8 words from word 4 on, the structured one structures 1 and 2 of 12 bytes.
static void clear_raw(struct rules *rules) {
    static const UINT integers[4] = {0x89ABCDEFU, 1U, 2U, 3U};
    const struct buffer_clear clear = {
        .part = "Uint",
        .bytes = CLEAR_BUFFER_WORDS * 4U,
        .misc = D3D11_RESOURCE_MISC_BUFFER_ALLOW_RAW_VIEWS,
        .view =
            {
                .Format = DXGI_FORMAT_R32_TYPELESS,
                .ViewDimension = D3D11_UAV_DIMENSION_BUFFER,
                .Buffer =
                    {
                        .FirstElement = 4U,
                        .NumElements = 8U,
                        .Flags = D3D11_BUFFER_UAV_FLAG_RAW,
                    },
            },
        .integers = integers,
        .first = 4U,
        .count = 8U,
        .element = integers,
        .per = 1U,
    };
    clear_buffer(rules, &clear);
}

static void clear_structured(struct rules *rules) {
    static const UINT integers[4] = {0x76543210U, 1U, 2U, 3U};
    const struct buffer_clear clear = {
        .part = "Uint",
        .bytes = 48U,
        .misc = D3D11_RESOURCE_MISC_BUFFER_STRUCTURED,
        .stride = 12U,
        .view =
            {
                .Format = DXGI_FORMAT_UNKNOWN,
                .ViewDimension = D3D11_UAV_DIMENSION_BUFFER,
                .Buffer =
                    {
                        .FirstElement = 1U,
                        .NumElements = 2U,
                        .Flags = 0U,
                    },
            },
        .integers = integers,
        .first = 3U,
        .count = 6U,
        .element = integers,
        .per = 1U,
    };
    clear_buffer(rules, &clear);
}

// ---- constants-update -----------------------------------------------------------------------

// Each draw fills one pixel, which its viewport holds, with the color of the constant buffer. The
// corners are chosen and not computed, for the reason that stands at depth_hlsl.
static const char updates_hlsl[] = "cbuffer given : register(b0) {\n"
                                   "    float4 color;\n"
                                   "};\n"
                                   "float4 vs_pixel(uint id : SV_VertexID) : SV_POSITION {\n"
                                   "    float x = (id & 1) != 0 ? 1.0 : -1.0;\n"
                                   "    float y = (id & 2) != 0 ? -1.0 : 1.0;\n"
                                   "    return float4(x, y, 0.5, 1.0);\n"
                                   "}\n"
                                   "float4 ps_given() : SV_Target {\n"
                                   "    return color;\n"
                                   "}\n";

// Each draw adds to its color a row behind the end of the buffer. The shader computes which, and
// what lies there are the next parts of the page that DXMT cuts up, with the colors of other draws.
static const char behind_hlsl[] = "cbuffer given : register(b0) {\n"
                                  "    float4 rows[64];\n"
                                  "};\n"
                                  "float4 ps_behind(float4 position : SV_POSITION) : SV_Target {\n"
                                  "    uint part = 1 + (uint(position.x) & 1);\n"
                                  "    return rows[0] + rows[part * 16];\n"
                                  "}\n";

// A square target, one pixel for each draw. DXMT puts up to 64 updates into a page once this buffer
// had 64 pieces of memory of its own, so each step goes through such pieces and through pages.
#define UPDATE_SIDE 64U
#define UPDATE_PIXELS 4096U

struct updates {
    ID3D11VertexShader *vertices;
    ID3D11PixelShader *color;
    ID3D11RasterizerState *solid;
    ID3D11Buffer *constants;
    struct floats_target target;
};

static void release_updates(struct updates *updates) {
    release_floats_target(&updates->target);
    RELEASE(updates->constants);
    RELEASE(updates->solid);
    RELEASE(updates->color);
    RELEASE(updates->vertices);
}

static bool make_updates(struct rules *rules, struct updates *updates) {
    const D3D11_RASTERIZER_DESC raster = {
        .FillMode = D3D11_FILL_SOLID,
        .CullMode = D3D11_CULL_NONE,
        .DepthClipEnable = TRUE,
    };
    memset(updates, 0, sizeof *updates);
    updates->vertices = vertex_shader(rules, updates_hlsl, "vs_pixel", NULL);
    updates->color = pixel_shader(rules, updates_hlsl, "ps_given", false);
    updates->constants = four_words(rules, 0U, 0U, 0U, 0U);
    return (updates->vertices != NULL && updates->color != NULL && updates->constants != NULL &&
            make_floats_target(rules, UPDATE_SIDE, &updates->target) &&
            made(rules, "CreateRasterizerState",
                 ID3D11Device_CreateRasterizerState(rules->gpu.device, &raster,
                                                    &updates->solid))) != 0;
}

static void bind_updates(ID3D11DeviceContext *context, const struct updates *updates) {
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
    ID3D11DeviceContext_VSSetShader(context, updates->vertices, NULL, 0U);
    ID3D11DeviceContext_PSSetShader(context, updates->color, NULL, 0U);
    ID3D11DeviceContext_PSSetConstantBuffers(context, 0U, 1U, &updates->constants);
    ID3D11DeviceContext_RSSetState(context, updates->solid);
    ID3D11DeviceContext_OMSetRenderTargets(context, 1U, &updates->target.view, NULL);
}

static void color_of(unsigned pixel, unsigned round, float color[4]) {
    color[0] = (float)pixel;
    color[1] = (float)round;
    color[2] = (float)(pixel % 7U);
    color[3] = 1.0F;
}

static void draw_pixel(ID3D11DeviceContext *context, unsigned pixel) {
    const unsigned row = pixel / UPDATE_SIDE;
    const D3D11_VIEWPORT viewport = {
        (float)(pixel % UPDATE_SIDE), (float)row, 1.0F, 1.0F, 0.0F, 1.0F,
    };
    ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
    ID3D11DeviceContext_Draw(context, 4U, 0U);
}

// Fills the constant buffer and draws, once for each pixel from first to end.
static void update_and_draw(ID3D11DeviceContext *context, const struct updates *updates,
                            unsigned first, unsigned end, unsigned round) {
    for (unsigned pixel = first; pixel < end; pixel++) {
        float color[4];
        color_of(pixel, round, color);
        ID3D11DeviceContext_UpdateSubresource(context, (ID3D11Resource *)updates->constants, 0U,
                                              NULL, color, 0U, 0U);
        draw_pixel(context, pixel);
    }
}

// Compares the pixels from first to end with what one round of draws gives.
static void expect_pixels(struct rules *rules, const char *part, const float *pixels,
                          unsigned first, unsigned end, unsigned round) {
    for (unsigned pixel = first; pixel < end; pixel++) {
        float wanted[4];
        color_of(pixel, round, wanted);
        expect_floats(rules, part, &pixels[(size_t)pixel * 4U], wanted, 4U, 0.0F);
    }
}

// The pixels of the target, which the caller frees, or NULL.
static float *read_updates(struct rules *rules, const struct updates *updates) {
    float *pixels = calloc(UPDATE_PIXELS, sizeof(float[4]));
    if (pixels != NULL &&
        read_texture(rules, updates->target.texture, sizeof(float[4]), (uint8_t *)pixels)) {
        return pixels;
    }
    free(pixels);
    return NULL;
}

// Three rounds over all pixels, with the work sent between them and nothing waited for, and a read
// of the last. The time is that of the third round: the calls, and until the pixels are there.
static void updates_many(struct rules *rules) {
    struct updates updates;
    if (make_updates(rules, &updates)) {
        LARGE_INTEGER frequency;
        LARGE_INTEGER start;
        LARGE_INTEGER called;
        LARGE_INTEGER end;
        (void)QueryPerformanceFrequency(&frequency);
        bind_updates(rules->gpu.context, &updates);
        update_and_draw(rules->gpu.context, &updates, 0U, UPDATE_PIXELS, 1U);
        ID3D11DeviceContext_Flush(rules->gpu.context);
        update_and_draw(rules->gpu.context, &updates, 0U, UPDATE_PIXELS, 2U);
        ID3D11DeviceContext_Flush(rules->gpu.context);
        (void)QueryPerformanceCounter(&start);
        update_and_draw(rules->gpu.context, &updates, 0U, UPDATE_PIXELS, 3U);
        (void)QueryPerformanceCounter(&called);
        float *pixels = read_updates(rules, &updates);
        (void)QueryPerformanceCounter(&end);
        if (pixels != NULL) {
            const double tick = 1000.0 / (double)frequency.QuadPart;
            pp_test_line(rules->run,
                         "info: rules: %s: %s: %u updates and draws: %.2f ms, %.2f ms to the end",
                         rules->row, rules->step, UPDATE_PIXELS,
                         (double)(called.QuadPart - start.QuadPart) * tick,
                         (double)(end.QuadPart - start.QuadPart) * tick);
            expect_pixels(rules, "the last round", pixels, 0U, UPDATE_PIXELS, 3U);
        }
        free(pixels);
    }
    release_updates(&updates);
}

// A command list of 120 updates and draws runs twice, and the immediate context updates the same
// buffer after each of the two. What it writes after the second must not reach the draws that it
// made after the first, which the GPU may not have begun.
static void updates_list(struct rules *rules) {
    struct updates updates;
    ID3D11DeviceContext *deferred = NULL;
    ID3D11CommandList *list = NULL;
    if (make_updates(rules, &updates) &&
        made(rules, "CreateDeferredContext",
             ID3D11Device_CreateDeferredContext(rules->gpu.device, 0U, &deferred))) {
        bind_updates(deferred, &updates);
        update_and_draw(deferred, &updates, 0U, 120U, 1U);
        if (made(rules, "FinishCommandList",
                 ID3D11DeviceContext_FinishCommandList(deferred, FALSE, &list))) {
            ID3D11DeviceContext *context = rules->gpu.context;
            bind_updates(context, &updates);
            for (unsigned run = 0U; run < 2U; run++) {
                const unsigned first = 120U + (run * 100U);
                ID3D11DeviceContext_ExecuteCommandList(context, list, TRUE);
                // The list leaves its last color in the buffer.
                draw_pixel(context, 400U + run);
                update_and_draw(context, &updates, first, first + 100U, 2U + run);
            }
            float *pixels = read_updates(rules, &updates);
            if (pixels != NULL) {
                float last[4];
                color_of(119U, 1U, last);
                expect_pixels(rules, "the list", pixels, 0U, 120U, 1U);
                expect_pixels(rules, "after the first run", pixels, 120U, 220U, 2U);
                expect_pixels(rules, "after the second run", pixels, 220U, 320U, 3U);
                for (unsigned run = 0U; run < 2U; run++) {
                    expect_floats(rules, "what the list leaves", &pixels[(size_t)(400U + run) * 4U],
                                  last, 4U, 0.0F);
                }
            }
            free(pixels);
        }
    }
    RELEASE(list);
    RELEASE(deferred);
    release_updates(&updates);
}

// After every 30 updates the GPU copies another color into the buffer, which then lies anywhere in
// its memory, and the next draw takes it. Windows leaves out a copy from a buffer of another size,
// so the draw after one still finds that color.
static void updates_copied(struct rules *rules) {
    static const float copied[4] = {0.5F, 0.25F, 0.125F, 1.0F};
    static const float larger[64] = {57.0F, 57.0F, 57.0F, 57.0F};
    const unsigned after = 300U;
    struct updates updates;
    const bool ready = make_updates(rules, &updates);
    ID3D11Buffer *source = plain_buffer(rules, D3D11_BIND_CONSTANT_BUFFER, sizeof copied, copied);
    ID3D11Buffer *other = plain_buffer(rules, D3D11_BIND_CONSTANT_BUFFER, sizeof larger, larger);
    if (ready && source != NULL && other != NULL) {
        ID3D11DeviceContext *context = rules->gpu.context;
        bind_updates(context, &updates);
        for (unsigned turn = 0U; turn < 8U; turn++) {
            update_and_draw(context, &updates, turn * 31U, (turn * 31U) + 30U, 1U);
            ID3D11DeviceContext_CopyResource(context, (ID3D11Resource *)updates.constants,
                                             (ID3D11Resource *)source);
            draw_pixel(context, (turn * 31U) + 30U);
            ID3D11DeviceContext_CopyResource(context, (ID3D11Resource *)updates.constants,
                                             (ID3D11Resource *)other);
            draw_pixel(context, after + turn);
        }
        float *pixels = read_updates(rules, &updates);
        for (unsigned turn = 0U; pixels != NULL && turn < 8U; turn++) {
            const unsigned last = (turn * 31U) + 30U;
            expect_pixels(rules, "updated", pixels, turn * 31U, last, 1U);
            expect_floats(rules, "copied", &pixels[(size_t)last * 4U], copied, 4U, 0.0F);
            expect_floats(rules, "after a copy of another size",
                          &pixels[(size_t)(after + turn) * 4U], copied, 4U, 0.0F);
        }
        free(pixels);
    }
    RELEASE(other);
    RELEASE(source);
    release_updates(&updates);
}

// What the shader finds behind the end is zeros: first for the default buffer, which goes from
// pieces of memory of its own to pages, and then for a dynamic one, which has pages from the start.
static void updates_behind(struct rules *rules) {
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = sizeof(float[4]),
        .Usage = D3D11_USAGE_DYNAMIC,
        .BindFlags = D3D11_BIND_CONSTANT_BUFFER,
        .CPUAccessFlags = D3D11_CPU_ACCESS_WRITE,
    };
    struct updates updates;
    const bool ready = make_updates(rules, &updates);
    ID3D11PixelShader *behind = pixel_shader(rules, behind_hlsl, "ps_behind", false);
    ID3D11Buffer *dynamic = make_buffer(rules, &description, NULL);
    if (ready && behind != NULL && dynamic != NULL) {
        ID3D11DeviceContext *context = rules->gpu.context;
        bind_updates(context, &updates);
        ID3D11DeviceContext_PSSetShader(context, behind, NULL, 0U);
        update_and_draw(context, &updates, 0U, 256U, 1U);
        ID3D11DeviceContext_PSSetConstantBuffers(context, 0U, 1U, &dynamic);
        for (unsigned pixel = 256U; pixel < 512U; pixel++) {
            float color[4];
            color_of(pixel, 2U, color);
            discard(rules, dynamic, color, sizeof color);
            draw_pixel(context, pixel);
        }
        float *pixels = read_updates(rules, &updates);
        if (pixels != NULL) {
            expect_pixels(rules, "the default buffer", pixels, 0U, 256U, 1U);
            expect_pixels(rules, "the dynamic buffer", pixels, 256U, 512U, 2U);
        }
        free(pixels);
    }
    RELEASE(dynamic);
    RELEASE(behind);
    release_updates(&updates);
}

// ---- numbers --------------------------------------------------------------------------------

// What a compiler makes of a subtraction whose sides have different types, and of a value that a
// shader uses with two types. Both sides take the common type first: 1.0 - 2u is -1, where the
// negated unsigned number would give 4294967295. This is the one row that is about the compiler of
// Wine, and the other rows keep away from such a subtraction.
static const char numbers_hlsl[] =
    "cbuffer given : register(b0) {\n"
    "    uint two; int three; float part; uint unused;\n"
    "    uint4 whole;\n"
    "    float4 parts;\n"
    "};\n"
    "RWStructuredBuffer<float> results : register(u0);\n"
    "RWBuffer<float> typed : register(u1);\n"
    "groupshared float kept;\n"
    "void put(uint at, float4 values) {\n"
    "    results[at] = values.x;\n"
    "    results[at + 1] = values.y;\n"
    "    results[at + 2] = values.z;\n"
    "    results[at + 3] = values.w;\n"
    "}\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_subtract() {\n"
    "    put(0, float4(1.0 - two, 1.0 - (two & 2), 1.0 - 2u, part - three));\n"
    "    put(4, parts - whole);\n"
    "    put(8, 1.0 - whole);\n"
    "    put(12, parts - two);\n"
    "    float2x2 cells = float2x2(parts) - uint2x2(whole);\n"
    "    put(16, float4(cells[0], cells[1]));\n"
    "    half small = (half)part;\n"
    "    put(20, float4(three - two, two - 3u, small - two, three - (-three)));\n"
    "}\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_bool() {\n"
    "    put(0, float4(2.0 - (two > 1), three - (two > 1), (two > 9) - (two > 1), part - false));\n"
    "    float one = part;\n"
    "    one -= (two > 1);\n"
    "    int3 whole_ones = int3(1, -2, 3) - (whole.xyz > 1);\n"
    "    put(4, float4(one, whole_ones));\n"
    "}\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_assign() {\n"
    "    float one = part;\n"
    "    one -= two;\n"
    "    int whole_one = three;\n"
    "    whole_one -= two;\n"
    "    uint seven = 7;\n"
    "    seven -= part;\n"
    "    float less = part;\n"
    "    less--;\n"
    "    put(0, float4(one, whole_one, seven, less));\n"
    "    float4 all = parts;\n"
    "    all -= whole;\n"
    "    put(4, all);\n"
    "    float4 some = parts;\n"
    "    some.yw -= whole.xy;\n"
    "    put(8, some);\n"
    "    float2x2 cells = float2x2(parts);\n"
    "    cells -= two;\n"
    "    put(12, float4(cells[0], cells[1]));\n"
    "    float sum = 0.0;\n"
    "    for (uint index = 0; index < whole.z; index++) {\n"
    "        sum += 0.5 - index;\n"
    "    }\n"
    "    results[16] = sum;\n"
    "}\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_two_types() {\n"
    "    bool more = two > 1;\n"
    "    put(0, float4(1.0 - more, 1 - more, 1u - more, 2.0 - more));\n"
    "    put(4, float4(1.0 - two, 1 - (int)two, two - 1, 0.5 - two));\n"
    "    put(8, float4((float)two, (int)two - 3, two * 0.5, two * 2));\n"
    "}\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_negated_bool() {\n"
    "    bool more = two > 1;\n"
    "    put(0, float4(-more * 0.5, -more & 6, -more - more, 3u + -more));\n"
    "    put(4, float4(-more + 2u, abs(-more), -more / 2, -more % 2));\n"
    "}\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_negated() {\n"
    "    results[0] = -part;\n"
    "    results[1] = 0.0 - part;\n"
    "    results[2] = 0.0 - three;\n"
    "    results[3] = asfloat(asuint(-part) & 0xFFFFFFFF);\n"
    "    kept = -parts.x;\n"
    "    GroupMemoryBarrierWithGroupSync();\n"
    "    results[4] = kept;\n"
    "    typed[0] = -part;\n"
    "    typed[1] = 0.0 - parts.x;\n"
    "}\n";

#define NUMBERS_MAX 24U

struct number_constants {
    uint32_t two;
    int32_t three;
    float part;
    uint32_t unused;
    uint32_t whole[4];
    float parts[4];
};

// Runs one entry and compares the numbers that it writes, which are all exact. typed is a view for
// the second slot, or NULL.
static void run_numbers(struct rules *rules, const char *entry, const float *wanted, size_t count,
                        ID3D11UnorderedAccessView *typed) {
    const struct number_constants given = {
        .two = 2U,
        .three = 3,
        .part = 0.5F,
        .whole = {1U, 2U, 3U, 0U},
        .parts = {0.25F, 0.5F, 0.75F, 1.0F},
    };
    ID3D11ComputeShader *shader = compute_shader(rules, numbers_hlsl, entry, false);
    ID3D11Buffer *constants = plain_buffer(rules, D3D11_BIND_CONSTANT_BUFFER, sizeof given, &given);
    struct results results = {NULL, NULL};
    float numbers[NUMBERS_MAX];
    if (shader != NULL && constants != NULL && make_results(rules, &results)) {
        ID3D11DeviceContext_CSSetConstantBuffers(rules->gpu.context, 0U, 1U, &constants);
        set_uav(rules, 0U, results.view);
        set_uav(rules, 1U, typed);
        dispatch(rules, shader, 1U);
        set_uav(rules, 0U, NULL);
        set_uav(rules, 1U, NULL);
        if (read_buffer(rules, results.buffer, numbers, (UINT)(count * sizeof numbers[0]))) {
            expect_floats(rules, entry, numbers, wanted, count, 0.0F);
        }
    }
    release_results(&results);
    RELEASE(constants);
    RELEASE(shader);
}

static void numbers_subtract(struct rules *rules) {
    static const float wanted[24] = {
        -1.0F,  -1.0F, -1.0F,  -2.5F, -0.75F, -1.5F, -2.25F, 1.0F, 0.0F, -1.0F,         -2.0F, 1.0F,
        -1.75F, -1.5F, -1.25F, -1.0F, -0.75F, -1.5F, -2.25F, 1.0F, 1.0F, 4294967296.0F, -1.5F, 6.0F,
    };
    run_numbers(rules, "cs_subtract", wanted, sizeof wanted / sizeof wanted[0], NULL);
}

static void numbers_bool(struct rules *rules) {
    static const float wanted[8] = {1.0F, 2.0F, -1.0F, 0.5F, -0.5F, 1.0F, -3.0F, 2.0F};
    run_numbers(rules, "cs_bool", wanted, sizeof wanted / sizeof wanted[0], NULL);
}

static void numbers_assign(struct rules *rules) {
    static const float wanted[17] = {
        -1.5F, 1.0F,  6.0F,  -0.5F,  -0.75F, -1.5F,  -2.25F, 1.0F,  0.25F,
        -0.5F, 0.75F, -1.0F, -1.75F, -1.5F,  -1.25F, -1.0F,  -1.5F,
    };
    run_numbers(rules, "cs_assign", wanted, sizeof wanted / sizeof wanted[0], NULL);
}

static void numbers_two_types(struct rules *rules) {
    static const float wanted[12] = {
        0.0F, 0.0F, 0.0F, 1.0F, -1.0F, -1.0F, 1.0F, -1.5F, 2.0F, -1.0F, 1.0F, 4.0F,
    };
    run_numbers(rules, "cs_two_types", wanted, sizeof wanted / sizeof wanted[0], NULL);
}

static void numbers_negated(struct rules *rules) {
    static const float wanted[5] = {-0.5F, -0.5F, -3.0F, -0.5F, -0.25F};
    static const float wanted_typed[2] = {-0.5F, -0.25F};
    const D3D11_UNORDERED_ACCESS_VIEW_DESC description = {
        .Format = DXGI_FORMAT_R32_FLOAT,
        .ViewDimension = D3D11_UAV_DIMENSION_BUFFER,
        .Buffer = {.NumElements = 2U},
    };
    float numbers[2];
    ID3D11UnorderedAccessView *view = NULL;
    ID3D11Buffer *buffer =
        plain_buffer(rules, D3D11_BIND_UNORDERED_ACCESS, sizeof wanted_typed, NULL);
    if (buffer != NULL &&
        made(rules, "CreateUnorderedAccessView (typed)",
             ID3D11Device_CreateUnorderedAccessView(rules->gpu.device, (ID3D11Resource *)buffer,
                                                    &description, &view))) {
        run_numbers(rules, "cs_negated", wanted, sizeof wanted / sizeof wanted[0], view);
        if (read_buffer(rules, buffer, numbers, sizeof numbers)) {
            expect_floats(rules, "cs_negated, typed", numbers, wanted_typed, 2U, 0.0F);
        }
    }
    RELEASE(view);
    RELEASE(buffer);
}

// A bool has no negation of its own: it becomes an int first, and -true is -1 everywhere.
static void numbers_negated_bool(struct rules *rules) {
    static const float wanted[8] = {-0.5F, 6.0F, -2.0F, 2.0F, 1.0F, 1.0F, 0.0F, -1.0F};
    run_numbers(rules, "cs_negated_bool", wanted, sizeof wanted / sizeof wanted[0], NULL);
}

// ---- ask: NaN -------------------------------------------------------------------------------

// min and max give the other operand when one is NaN, and saturate(NaN) is 0. The NaN and k come
// from a constant buffer, so that no compiler can work the results out.
static const char nan_hlsl[] =
    "cbuffer given : register(b0) {\n"
    "    float n;\n"
    "    float k;\n"
    "};\n"
    "RWStructuredBuffer<uint> results : register(u0);\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_nan() {\n"
    "    results[0] = asuint(min(n, 2.0));\n"
    "    results[1] = asuint(min(2.0, n));\n"
    "    results[2] = asuint(max(n, 0.0));\n"
    "    results[3] = asuint(max(0.0, n));\n"
    "    results[4] = asuint(max(n, k));\n"
    "    results[5] = asuint(max(k, n));\n"
    "    results[6] = asuint(saturate(n));\n"
    "    results[7] = asuint(saturate(n * k));\n"
    "}\n"
    "float4 vs_covered(uint id : SV_VertexID) : SV_POSITION {\n"
    "    float2 corner = float2((id << 1) & 2, id & 2);\n"
    "    return float4(corner.x * 2.0 - 1.0, 1.0 - corner.y * 2.0, 0.0, 1.0);\n"
    "}\n"
    "struct written {\n"
    "    float4 low : SV_TARGET0;\n"
    "    float4 high : SV_TARGET1;\n"
    "};\n"
    "written ps_nan() {\n"
    "    written result;\n"
    "    result.low = float4(min(n, 2.0), min(2.0, n), max(n, 0.0), max(0.0, n));\n"
    "    result.high = float4(max(n, k), max(k, n), saturate(n), saturate(n * k));\n"
    "    return result;\n"
    "}\n";

// What came out, in one line, so that a log of a run on another GPU holds it.
static void say_floats(struct rules *rules, const char *part, const float *values, size_t count) {
    char text[300] = "";
    size_t used = 0U;
    for (size_t index = 0U; index < count && used < sizeof text; index++) {
        const int length =
            snprintf(text + used, sizeof text - used, " %.7g", (double)values[index]);
        used += length > 0 ? (size_t)length : 0U;
    }
    pp_test_line(rules->run, "info: rules: %s: %s: %s:%s", rules->row, rules->step, part, text);
}

static const float nan_wanted[8] = {2.0F, 2.0F, 0.0F, 0.0F, 5.0F, 5.0F, 0.0F, 0.0F};

static void nan_compute(struct rules *rules, ID3D11Buffer *constants) {
    ID3D11ComputeShader *shader = compute_shader(rules, nan_hlsl, "cs_nan", false);
    struct results results = {NULL, NULL};
    if (shader != NULL && make_results(rules, &results)) {
        ID3D11DeviceContext_CSSetConstantBuffers(rules->gpu.context, 0U, 1U, &constants);
        set_uav(rules, 0U, results.view);
        dispatch(rules, shader, 1U);
        float is[8] = {0.0F};
        if (read_buffer(rules, results.buffer, is, sizeof is)) {
            say_floats(rules, "compute", is, 8U);
            expect_floats(rules, "compute", is, nan_wanted, 8U, 0.0F);
        }
    }
    release_results(&results);
    RELEASE(shader);
}

static void nan_pixel(struct rules *rules, ID3D11Buffer *constants) {
    ID3D11VertexShader *vertices = vertex_shader(rules, nan_hlsl, "vs_covered", NULL);
    ID3D11PixelShader *pixels = pixel_shader(rules, nan_hlsl, "ps_nan", false);
    struct floats_target low = {NULL, NULL};
    struct floats_target high = {NULL, NULL};
    if (vertices != NULL && pixels != NULL && make_floats_target(rules, 1U, &low) &&
        make_floats_target(rules, 1U, &high)) {
        ID3D11RenderTargetView *const targets[2] = {low.view, high.view};
        ID3D11DeviceContext_PSSetConstantBuffers(rules->gpu.context, 0U, 1U, &constants);
        draw_covering(rules, vertices, pixels, 2U, targets, 1U);
        float is[8] = {0.0F};
        if (read_texture(rules, low.texture, 16U, (uint8_t *)is) &&
            read_texture(rules, high.texture, 16U, (uint8_t *)&is[4])) {
            say_floats(rules, "pixel", is, 8U);
            expect_floats(rules, "pixel", is, nan_wanted, 8U, 0.0F);
        }
    }
    release_floats_target(&high);
    release_floats_target(&low);
    RELEASE(pixels);
    RELEASE(vertices);
}

static void ask_nan(struct rules *rules) {
    ID3D11Buffer *constants = four_words(rules, 0x7FC00000U, bits_of(5.0F), 0U, 0U);
    if (constants != NULL) {
        nan_compute(rules, constants);
        nan_pixel(rules, constants);
    }
    RELEASE(constants);
}

// ---- ask: constants past the end ------------------------------------------------------------

static const char constants_hlsl[] = "cbuffer big : register(b0) {\n"
                                     "    float4 a[64];\n"
                                     "};\n"
                                     "cbuffer picked : register(b1) {\n"
                                     "    uint4 picks;\n"
                                     "};\n"
                                     "RWStructuredBuffer<uint> results : register(u0);\n"
                                     "[numthreads(1, 1, 1)]\n"
                                     "void cs_constants() {\n"
                                     "    results[0] = asuint(a[15].x);\n"
                                     "    results[1] = asuint(a[16].x);\n"
                                     "    results[2] = asuint(a[40].x);\n"
                                     "    results[3] = asuint(a[picks.x].x);\n"
                                     "    results[4] = asuint(a[picks.y].x);\n"
                                     "    results[5] = asuint(a[picks.z].x);\n"
                                     "}\n";

// Rows of four floats, of which row r holds r + 1.
static void numbered_rows(float *rows, unsigned count) {
    for (unsigned index = 0U; index < count * 4U; index++) {
        const unsigned row = index / 4U;
        rows[index] = (float)(row + 1U);
    }
}

// Reads a[15], a[16] and a[40] with constant indices, and a[15], a[40] and a row far outside with
// computed ones, from a bound part whose first row holds first. With whole, 16 rows are bound, and
// without it none of these. DXMT keeps zeros in the one row right behind a buffer, so only a row
// that is further away shows a read that nothing stops.
static void read_constants(struct rules *rules, const char *part, ID3D11ComputeShader *shader,
                           float first, bool whole) {
    ID3D11Buffer *picks = four_words(rules, 15U, 40U, 0xFFFFFFFFU, 0U);
    struct results results = {NULL, NULL};
    if (picks != NULL && make_results(rules, &results)) {
        ID3D11DeviceContext_CSSetConstantBuffers(rules->gpu.context, 1U, 1U, &picks);
        set_uav(rules, 0U, results.view);
        dispatch(rules, shader, 1U);
        float is[6] = {0.0F};
        const float last = whole ? first + 15.0F : 0.0F;
        const float wanted[6] = {last, 0.0F, 0.0F, last, 0.0F, 0.0F};
        if (read_buffer(rules, results.buffer, is, sizeof is)) {
            say_floats(rules, part, is, 6U);
            expect_floats(rules, part, is, wanted, 6U, 0.0F);
        }
    }
    release_results(&results);
    RELEASE(picks);
}

static void constants_range(struct rules *rules, ID3D11ComputeShader *shader) {
    float rows[64U * 4U];
    numbered_rows(rows, 64U);
    ID3D11Buffer *buffer = plain_buffer(rules, D3D11_BIND_CONSTANT_BUFFER, sizeof rows, rows);
    ID3D11DeviceContext1 *context1 = NULL;
    if (buffer != NULL &&
        made(rules, "QueryInterface (ID3D11DeviceContext1)",
             ID3D11DeviceContext_QueryInterface(rules->gpu.context, &IID_ID3D11DeviceContext1,
                                                (void **)&context1))) {
        // The buffer stays bound while its range changes: first to 16 rows from another start, then
        // to the same start with more rows and back, and then to a start behind the end.
        static const struct {
            const char *part;
            UINT first;
            UINT count;
            bool whole;
        } ranges[3] = {
            {"range of 16", 16U, 16U, true},
            {"range of 16 again", 16U, 16U, true},
            {"range past the end", 64U, 16U, false},
        };
        for (unsigned index = 0U; index < 3U; index++) {
            const UINT more = 32U;
            ID3D11DeviceContext1_CSSetConstantBuffers1(context1, 0U, 1U, &buffer,
                                                       &ranges[index].first, &more);
            ID3D11DeviceContext1_CSSetConstantBuffers1(context1, 0U, 1U, &buffer,
                                                       &ranges[index].first, &ranges[index].count);
            read_constants(rules, ranges[index].part, shader, 17.0F, ranges[index].whole);
        }
    }
    RELEASE(context1);
    RELEASE(buffer);
}

// What lies behind: the markers of the small buffer and the later rows of the large one.
static void ask_constants_end(struct rules *rules) {
    ID3D11ComputeShader *shader = compute_shader(rules, constants_hlsl, "cs_constants", false);
    float rows[16U * 4U];
    numbered_rows(rows, 16U);
    ID3D11Buffer *buffer =
        shader != NULL ? marked_buffer(rules, D3D11_BIND_CONSTANT_BUFFER, sizeof rows, rows) : NULL;
    if (buffer != NULL) {
        ID3D11DeviceContext_CSSetConstantBuffers(rules->gpu.context, 0U, 1U, &buffer);
        read_constants(rules, "buffer of 16", shader, 1.0F, true);
        constants_range(rules, shader);
    }
    RELEASE(buffer);
    RELEASE(shader);
}

// ---- ask: gather ----------------------------------------------------------------------------

// Texel (x, y) of numbers holds y * 128 + x and that of depths a 16384th of it. The square of
// gathered texels starts at (64, 64) without an offset, so every offset of -32 to 31 stays inside.
// The offsets of the gathers without a number come from a constant buffer. Each comparison is
// against a little more than the texel that comes last in the gathered order, so it gives 1, 1, 1,
// 0 where the offset is right.
static const char gather_hlsl[] =
    "Texture2D<float> numbers : register(t0);\n"
    "Texture2D<float> depths : register(t1);\n"
    "SamplerState nearest : register(s0);\n"
    "SamplerComparisonState less_equal : register(s1);\n"
    "RWStructuredBuffer<uint> results : register(u0);\n"
    "cbuffer given : register(b0) {\n"
    "    int2 offset;\n"
    "};\n"
    "static const float2 at = float2(65.0 / 128.0, 65.0 / 128.0);\n"
    "void put(uint first, float4 values) {\n"
    "    results[first] = asuint(values.x);\n"
    "    results[first + 1] = asuint(values.y);\n"
    "    results[first + 2] = asuint(values.z);\n"
    "    results[first + 3] = asuint(values.w);\n"
    "}\n"
    "float reference(int shift) {\n"
    "    return ((64 + shift) * 129 + 0.5) / 16384.0;\n"
    "}\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_constant() {\n"
    "    put(0, numbers.Gather(nearest, at, int2(-32, -32)));\n"
    "    put(4, numbers.Gather(nearest, at, int2(-9, -9)));\n"
    "    put(8, numbers.Gather(nearest, at, int2(-8, -8)));\n"
    "    put(12, numbers.Gather(nearest, at, int2(7, 7)));\n"
    "    put(16, numbers.Gather(nearest, at, int2(8, 8)));\n"
    "    put(20, numbers.Gather(nearest, at, int2(31, 31)));\n"
    "    put(24, depths.GatherCmp(less_equal, at, reference(-32), int2(-32, -32)));\n"
    "    put(28, depths.GatherCmp(less_equal, at, reference(31), int2(31, 31)));\n"
    "}\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_computed() {\n"
    "    put(0, numbers.Gather(nearest, at, offset));\n"
    "    int shift = offset.x;\n"
    "    put(4, depths.GatherCmp(less_equal, at, reference((shift + 32 & 63) - 32), offset));\n"
    "}\n";

// What a gather gives at an offset: the texels below left, below right, above right and above left.
static void gathered(int offset, float wanted[4]) {
    const float texel = (float)((int)GATHER_AT + offset);
    const float above_left = (texel * (float)GATHER_SIDE) + texel;
    wanted[0] = above_left + (float)GATHER_SIDE;
    wanted[1] = above_left + (float)GATHER_SIDE + 1.0F;
    wanted[2] = above_left + 1.0F;
    wanted[3] = above_left;
}

static void expect_gathered(struct rules *rules, const char *part, const float *is, int offset) {
    float wanted[4];
    gathered(offset, wanted);
    say_floats(rules, part, is, 4U);
    expect_floats(rules, part, is, wanted, 4U, 0.0F);
}

static const float compared[4] = {1.0F, 1.0F, 1.0F, 0.0F};

static void gather_constant(struct rules *rules) {
    static const int offsets[6] = {-32, -9, -8, 7, 8, 31};
    static const char *const parts[6] = {
        "constant -32", "constant -9", "constant -8", "constant 7", "constant 8", "constant 31",
    };
    ID3D11ComputeShader *shader = compute_shader(rules, gather_hlsl, "cs_constant", false);
    struct results results = {NULL, NULL};
    if (shader != NULL && make_results(rules, &results)) {
        set_uav(rules, 0U, results.view);
        dispatch(rules, shader, 1U);
        float is[32] = {0.0F};
        if (read_buffer(rules, results.buffer, is, sizeof is)) {
            for (unsigned index = 0U; index < 6U; index++) {
                expect_gathered(rules, parts[index], &is[(size_t)index * 4U], offsets[index]);
            }
            say_floats(rules, "compare -32 and 31", &is[24], 8U);
            expect_floats(rules, "compare -32", &is[24], compared, 4U, 0.0F);
            expect_floats(rules, "compare 31", &is[28], compared, 4U, 0.0F);
        }
    }
    release_results(&results);
    RELEASE(shader);
}

// An offset of 32 is -32 and one of -33 is 31: Direct3D takes the low six bits.
static void gather_computed(struct rules *rules) {
    static const struct {
        int given;
        int taken;
        const char *part;
    } offsets[5] = {
        {-32, -32, "computed -32"}, {8, 8, "computed 8"},      {31, 31, "computed 31"},
        {32, -32, "computed 32"},   {-33, 31, "computed -33"},
    };
    ID3D11ComputeShader *shader = compute_shader(rules, gather_hlsl, "cs_computed", false);
    for (unsigned index = 0U; index < 5U && shader != NULL; index++) {
        ID3D11Buffer *constants = four_words(rules, (uint32_t)offsets[index].given,
                                             (uint32_t)offsets[index].given, 0U, 0U);
        struct results results = {NULL, NULL};
        if (constants != NULL && make_results(rules, &results)) {
            ID3D11DeviceContext_CSSetConstantBuffers(rules->gpu.context, 0U, 1U, &constants);
            set_uav(rules, 0U, results.view);
            dispatch(rules, shader, 1U);
            float is[8] = {0.0F};
            if (read_buffer(rules, results.buffer, is, sizeof is)) {
                expect_gathered(rules, offsets[index].part, is, offsets[index].taken);
                expect_floats(rules, offsets[index].part, &is[4], compared, 4U, 0.0F);
            }
        }
        release_results(&results);
        RELEASE(constants);
    }
    RELEASE(shader);
}

// A texture of GATHER_SIDE texels of one level from data, with its view in view_format.
static ID3D11ShaderResourceView *gather_texture(struct rules *rules, DXGI_FORMAT format,
                                                DXGI_FORMAT view_format, UINT bind,
                                                const float *data) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = GATHER_SIDE,
        .Height = GATHER_SIDE,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = format,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = bind,
    };
    const D3D11_SUBRESOURCE_DATA initial = {data, GATHER_SIDE * 4U, 0U};
    const D3D11_SHADER_RESOURCE_VIEW_DESC view_description = {
        .Format = view_format,
        .ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2D,
        .Texture2D = {.MostDetailedMip = 0U, .MipLevels = 1U},
    };
    ID3D11Texture2D *texture = NULL;
    if (!made(rules, "CreateTexture2D",
              ID3D11Device_CreateTexture2D(rules->gpu.device, &description, &initial, &texture))) {
        return NULL;
    }
    ID3D11ShaderResourceView *view = make_view(rules, texture, &view_description);
    RELEASE(texture);
    return view;
}

static ID3D11SamplerState *gather_sampler(struct rules *rules, D3D11_FILTER filter,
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
    return make_sampler(rules, &description);
}

static void ask_gather(struct rules *rules) {
    static float data[GATHER_SIDE * GATHER_SIDE];
    for (unsigned index = 0U; index < GATHER_SIDE * GATHER_SIDE; index++) {
        data[index] = (float)index;
    }
    ID3D11ShaderResourceView *views[2] = {NULL, NULL};
    views[0] = gather_texture(rules, DXGI_FORMAT_R32_FLOAT, DXGI_FORMAT_R32_FLOAT,
                              D3D11_BIND_SHADER_RESOURCE, data);
    for (unsigned index = 0U; index < GATHER_SIDE * GATHER_SIDE; index++) {
        data[index] = (float)index / 16384.0F;
    }
    views[1] =
        gather_texture(rules, DXGI_FORMAT_R32_TYPELESS, DXGI_FORMAT_R32_FLOAT,
                       (UINT)D3D11_BIND_SHADER_RESOURCE | (UINT)D3D11_BIND_DEPTH_STENCIL, data);
    ID3D11SamplerState *samplers[2] = {
        gather_sampler(rules, D3D11_FILTER_MIN_MAG_MIP_POINT, D3D11_COMPARISON_NEVER),
        gather_sampler(rules, D3D11_FILTER_COMPARISON_MIN_MAG_MIP_POINT,
                       D3D11_COMPARISON_LESS_EQUAL),
    };
    if (views[0] != NULL && views[1] != NULL && samplers[0] != NULL && samplers[1] != NULL) {
        ID3D11DeviceContext_CSSetShaderResources(rules->gpu.context, 0U, 2U, views);
        ID3D11DeviceContext_CSSetSamplers(rules->gpu.context, 0U, 2U, samplers);
        gather_constant(rules);
        gather_computed(rules);
    }
    RELEASE(samplers[1]);
    RELEASE(samplers[0]);
    RELEASE(views[1]);
    RELEASE(views[0]);
}

// ---- ask: depth bias ------------------------------------------------------------------------

// One quad over the viewport at the depth that the constant buffer gives in its middle, which grows
// by tilt from there to the right edge. With a width of 0 the four corners of a line strip are one
// line from the top to the bottom. The corners are chosen and not computed, because Wine's compiler
// negates an unsigned number before it makes a fraction of it: 1.0 - (id & 2) gives more than four
// billion there in place of -1.
static const char depth_hlsl[] = "cbuffer given : register(b0) {\n"
                                 "    float depth;\n"
                                 "    float tilt;\n"
                                 "    float width;\n"
                                 "};\n"
                                 "float4 vs_depth(uint id : SV_VertexID) : SV_POSITION {\n"
                                 "    float x = (id & 1) != 0 ? 1.0 : -1.0;\n"
                                 "    float y = (id & 2) != 0 ? -1.0 : 1.0;\n"
                                 "    return float4(x * width, y, depth + x * tilt, 1.0);\n"
                                 "}\n";

struct depth_case {
    const char *part;
    INT bias;
    float clamp;
    float slope;
    // How much deeper the quad gets from one pixel to the next.
    float steep;
    // What the viewport makes of a depth of 0 and of 1.
    float nearest;
    float deepest;
    // False for what is only printed.
    bool judged;
    // What the three quads move away, on D24 and on D32.
    float moved_fine[DEPTH_COLUMNS];
    float moved_float[DEPTH_COLUMNS];
};

static const float depth_places[DEPTH_COLUMNS] = {0.75F, 0.3F, 0.05F};

// 100000 units of 2^-24 on D24 at every depth. On D32 a unit is 2^-23 times the power of two of the
// depth: 2^-24 at 0.75, 2^-25 at 0.3 and 2^-28 at 0.05.
#define MOVED_FINE (100000.0F / 16777216.0F)
#define MOVED_HALF (100000.0F / 33554432.0F)
#define MOVED_FAR (100000.0F / 268435456.0F)

// How much deeper a tilted quad gets from one pixel to the next. Its deepest point stays below the
// next power of two, by which the unit on D32 goes.
#define STEEP 0.02F

static const struct depth_case depth_cases[] = {
    {
        "no bias",
        0,
        0.0F,
        0.0F,
        0.0F,
        0.0F,
        1.0F,
        true,
        {0.0F, 0.0F, 0.0F},
        {0.0F, 0.0F, 0.0F},
    },
    {
        "no clamp",
        DEPTH_BIAS,
        0.0F,
        0.0F,
        0.0F,
        0.0F,
        1.0F,
        true,
        {MOVED_FINE, MOVED_FINE, MOVED_FINE},
        {MOVED_FINE, MOVED_HALF, MOVED_FAR},
    },
    {
        "clamp 0.001",
        DEPTH_BIAS,
        0.001F,
        0.0F,
        0.0F,
        0.0F,
        1.0F,
        true,
        {0.001F, 0.001F, 0.001F},
        {0.001F, 0.001F, MOVED_FAR},
    },
    {
        // The depths are 0.375, 0.15 and 0.025 then; the bias is not scaled with them.
        "MaxDepth 0.5",
        DEPTH_BIAS,
        0.0F,
        0.0F,
        0.0F,
        0.0F,
        0.5F,
        true,
        {MOVED_FINE, MOVED_FINE, MOVED_FINE},
        {MOVED_HALF, 100000.0F / 67108864.0F, 100000.0F / 536870912.0F},
    },
    {
        // The clamp has the other sign and so does nothing.
        "nearer, clamp 0.001",
        -DEPTH_BIAS,
        0.001F,
        0.0F,
        0.0F,
        0.0F,
        1.0F,
        true,
        {-MOVED_FINE, -MOVED_FINE, -MOVED_FINE},
        {-MOVED_FINE, -MOVED_HALF, -MOVED_FAR},
    },
    {
        // The quads are flat, so the slope adds nothing. Most shadow maps have a state with both
        // parts.
        "slope 1",
        DEPTH_BIAS,
        0.0F,
        1.0F,
        0.0F,
        0.0F,
        1.0F,
        true,
        {MOVED_FINE, MOVED_FINE, MOVED_FINE},
        {MOVED_FINE, MOVED_HALF, MOVED_FAR},
    },
    {
        // Both parts add up.
        "tilted, slope 1",
        DEPTH_BIAS,
        0.0F,
        1.0F,
        STEEP,
        0.0F,
        1.0F,
        true,
        {STEEP + MOVED_FINE, STEEP + MOVED_FINE, STEEP + MOVED_FINE},
        {STEEP + MOVED_FINE, STEEP + MOVED_HALF, STEEP + MOVED_FAR},
    },
    {
        "tilted, slope 5",
        DEPTH_BIAS,
        0.0F,
        5.0F,
        STEEP,
        0.0F,
        1.0F,
        true,
        {(5.0F * STEEP) + MOVED_FINE, (5.0F * STEEP) + MOVED_FINE, (5.0F * STEEP) + MOVED_FINE},
        {(5.0F * STEEP) + MOVED_FINE, (5.0F * STEEP) + MOVED_HALF, (5.0F * STEEP) + MOVED_FAR},
    },
    {
        "tilted, slope -1, nearer",
        -DEPTH_BIAS,
        0.0F,
        -1.0F,
        STEEP,
        0.0F,
        1.0F,
        true,
        {-STEEP - MOVED_FINE, -STEEP - MOVED_FINE, -STEEP - MOVED_FINE},
        {-STEEP - MOVED_FINE, -STEEP - MOVED_HALF, -STEEP - MOVED_FAR},
    },
    {
        // The two parts have different signs.
        "tilted, slope 1, nearer",
        -DEPTH_BIAS,
        0.0F,
        1.0F,
        STEEP,
        0.0F,
        1.0F,
        true,
        {STEEP - MOVED_FINE, STEEP - MOVED_FINE, STEEP - MOVED_FINE},
        {STEEP - MOVED_FINE, STEEP - MOVED_HALF, STEEP - MOVED_FAR},
    },
    {
        // The clamp limits the sum: the slope alone is beyond it, the bias alone is not.
        "tilted, slope 1, clamp 0.01",
        DEPTH_BIAS,
        0.01F,
        1.0F,
        STEEP,
        0.0F,
        1.0F,
        true,
        {0.01F, 0.01F, 0.01F},
        {0.01F, 0.01F, 0.01F},
    },
    {
        // The sum is within the clamp.
        "tilted, slope 0.1, clamp 0.01",
        DEPTH_BIAS,
        0.01F,
        0.1F,
        STEEP,
        0.0F,
        1.0F,
        true,
        {(0.1F * STEEP) + MOVED_FINE, (0.1F * STEEP) + MOVED_FINE, (0.1F * STEEP) + MOVED_FINE},
        {(0.1F * STEEP) + MOVED_FINE, (0.1F * STEEP) + MOVED_HALF, (0.1F * STEEP) + MOVED_FAR},
    },
    {
        // The bias alone is beyond the clamp on D24.
        "tilted, slope 1, clamp 0.001",
        DEPTH_BIAS,
        0.001F,
        1.0F,
        STEEP,
        0.0F,
        1.0F,
        true,
        {0.001F, 0.001F, 0.001F},
        {0.001F, 0.001F, 0.001F},
    },
    {
        "tilted, slope -1, clamp -0.01",
        -DEPTH_BIAS,
        -0.01F,
        -1.0F,
        STEEP,
        0.0F,
        1.0F,
        true,
        {-0.01F, -0.01F, -0.01F},
        {-0.01F, -0.01F, -0.01F},
    },
    {
        // The clamp has the other sign.
        "tilted, slope 1, clamp -0.01",
        DEPTH_BIAS,
        -0.01F,
        1.0F,
        STEEP,
        0.0F,
        1.0F,
        true,
        {STEEP + MOVED_FINE, STEEP + MOVED_FINE, STEEP + MOVED_FINE},
        {STEEP + MOVED_FINE, STEEP + MOVED_HALF, STEEP + MOVED_FAR},
    },
    {
        // The depths are 0.575, 0.35 and 0.225 and half as steep, and the slope is taken from them.
        "tilted, slope 1, depths 0.2 to 0.7",
        DEPTH_BIAS,
        0.0F,
        1.0F,
        STEEP,
        0.2F,
        0.7F,
        true,
        {(0.5F * STEEP) + MOVED_FINE, (0.5F * STEEP) + MOVED_FINE, (0.5F * STEEP) + MOVED_FINE},
        {
            (0.5F * STEEP) + MOVED_FINE,
            (0.5F * STEEP) + MOVED_HALF,
            (0.5F * STEEP) + (100000.0F / 67108864.0F),
        },
    },
    {
        // Not allowed in Direct3D. Under DXMT it says whether Metal takes depths of a viewport
        // outside 0 to 1, which carry the bias of a state with a slope on D24: 0.85 0.4 0.15 if it
        // does.
        "viewport 0.1 to 1.1, not judged",
        0,
        0.0F,
        0.0F,
        0.0F,
        0.1F,
        1.1F,
        false,
        {0.0F, 0.0F, 0.0F},
        {0.0F, 0.0F, 0.0F},
    },
};

#define DEPTH_CASES (sizeof depth_cases / sizeof depth_cases[0])

struct depth_scene {
    ID3D11VertexShader *vertices;
    ID3D11Buffer *constants;
    ID3D11DepthStencilState *always;
};

// Compares the depths of the three quads and prints them.
static void judge_depths(struct rules *rules, ID3D11Texture2D *texture,
                         const struct depth_case *depth, bool fine) {
    uint32_t words[DEPTH_COLUMNS * DEPTH_ROWS] = {0U};
    if (!read_texture(rules, texture, 4U, (uint8_t *)words)) {
        return;
    }
    const float *moved = fine ? depth->moved_fine : depth->moved_float;
    float is[DEPTH_COLUMNS];
    float wanted[DEPTH_COLUMNS];
    for (unsigned column = 0U; column < DEPTH_COLUMNS; column++) {
        if (fine) {
            is[column] = (float)(words[column] & 0xFFFFFFU) / 16777215.0F;
        } else {
            memcpy(&is[column], &words[column], sizeof is[column]);
        }
        wanted[column] = depth->nearest +
                         (depth_places[column] * (depth->deepest - depth->nearest)) + moved[column];
    }
    char part[64];
    (void)snprintf(part, sizeof part, "%s, %s", fine ? "D24" : "D32", depth->part);
    say_floats(rules, part, is, DEPTH_COLUMNS);
    if (depth->judged) {
        expect_floats(rules, part, is, wanted, DEPTH_COLUMNS, 0.000002F);
    }
}

// Draws the three quads with one case into a depth texture of one format and compares it.
static void draw_depths(struct rules *rules, const struct depth_scene *scene,
                        const struct depth_case *depth, bool fine) {
    ID3D11DeviceContext *context = rules->gpu.context;
    const D3D11_TEXTURE2D_DESC description = {
        .Width = DEPTH_COLUMNS,
        .Height = DEPTH_ROWS,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = fine ? DXGI_FORMAT_R24G8_TYPELESS : DXGI_FORMAT_R32_TYPELESS,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_DEPTH_STENCIL,
    };
    const D3D11_DEPTH_STENCIL_VIEW_DESC view_description = {
        .Format = fine ? DXGI_FORMAT_D24_UNORM_S8_UINT : DXGI_FORMAT_D32_FLOAT,
        .ViewDimension = D3D11_DSV_DIMENSION_TEXTURE2D,
    };
    const D3D11_RASTERIZER_DESC raster = {
        .FillMode = D3D11_FILL_SOLID,
        .CullMode = D3D11_CULL_NONE,
        .DepthBias = depth->bias,
        .DepthBiasClamp = depth->clamp,
        .SlopeScaledDepthBias = depth->slope,
        .DepthClipEnable = TRUE,
    };
    ID3D11Texture2D *texture = NULL;
    ID3D11DepthStencilView *view = NULL;
    ID3D11RasterizerState *biased = NULL;
    if (made(rules, "CreateTexture2D (depth)",
             ID3D11Device_CreateTexture2D(rules->gpu.device, &description, NULL, &texture)) &&
        made(rules, "CreateDepthStencilView",
             ID3D11Device_CreateDepthStencilView(rules->gpu.device, (ID3D11Resource *)texture,
                                                 &view_description, &view)) &&
        made(rules, "CreateRasterizerState",
             ID3D11Device_CreateRasterizerState(rules->gpu.device, &raster, &biased))) {
        ID3D11DeviceContext_ClearDepthStencilView(context, view, D3D11_CLEAR_DEPTH, 1.0F, 0U);
        ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
        ID3D11DeviceContext_VSSetShader(context, scene->vertices, NULL, 0U);
        ID3D11DeviceContext_VSSetConstantBuffers(context, 0U, 1U, &scene->constants);
        ID3D11DeviceContext_RSSetState(context, biased);
        ID3D11DeviceContext_OMSetDepthStencilState(context, scene->always, 0U);
        ID3D11DeviceContext_OMSetRenderTargets(context, 0U, NULL, view);
        for (unsigned column = 0U; column < DEPTH_COLUMNS; column++) {
            const float values[4] = {depth_places[column], 0.5F * depth->steep, 1.0F, 0.0F};
            const D3D11_VIEWPORT viewport = {
                (float)column, 0.0F, 1.0F, (float)DEPTH_ROWS, depth->nearest, depth->deepest,
            };
            ID3D11DeviceContext_UpdateSubresource(context, (ID3D11Resource *)scene->constants, 0U,
                                                  NULL, values, 0U, 0U);
            ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
            ID3D11DeviceContext_Draw(context, 4U, 0U);
        }
        ID3D11DeviceContext_OMSetRenderTargets(context, 0U, NULL, NULL);
        judge_depths(rules, texture, depth, fine);
    }
    RELEASE(biased);
    RELEASE(view);
    RELEASE(texture);
}

// The states and the cells of a D24 texture that one pass draws into. All draws have the viewport
// of the whole texture, so that only the state or the topology changes between them, and the
// scissor picks the cell.
#define CELL_COLUMNS 3U
#define CELL_ROWS 3U
#define CELLS 9U
#define CELL_DEPTH 0.3F

enum cell_state { CELL_PLAIN, CELL_BIASED, CELL_SLOPED, CELL_STATES };

struct cell {
    enum cell_state state;
    // A line has no bias in Direct3D, whatever the state says.
    bool line;
    float moved;
};

static const struct cell cells[CELLS] = {
    {CELL_PLAIN, false, 0.0F},        {CELL_SLOPED, false, MOVED_FINE},
    {CELL_PLAIN, false, 0.0F},        {CELL_BIASED, false, MOVED_FINE},
    {CELL_SLOPED, true, 0.0F},        {CELL_SLOPED, false, MOVED_FINE},
    {CELL_BIASED, false, MOVED_FINE}, {CELL_PLAIN, false, 0.0F},
    {CELL_SLOPED, false, MOVED_FINE},
};

// The constants of a quad and of a line, which is one pixel wide and in the middle column.
static void draw_cells(ID3D11DeviceContext *context, const struct depth_scene *scene,
                       ID3D11Buffer *const shapes[2], ID3D11RasterizerState *const *states,
                       ID3D11DepthStencilView *view) {
    const D3D11_VIEWPORT viewport = {0.0F, 0.0F, (float)CELL_COLUMNS, (float)CELL_ROWS, 0.0F, 1.0F};
    ID3D11DeviceContext_VSSetShader(context, scene->vertices, NULL, 0U);
    ID3D11DeviceContext_OMSetDepthStencilState(context, scene->always, 0U);
    ID3D11DeviceContext_OMSetRenderTargets(context, 0U, NULL, view);
    ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
    for (unsigned index = 0U; index < CELLS; index++) {
        const struct cell *cell = &cells[index];
        const LONG column = (LONG)(index % CELL_COLUMNS);
        const LONG row = (LONG)(index / CELL_COLUMNS);
        const D3D11_RECT scissor = {column, row, column + 1, row + 1};
        ID3D11DeviceContext_VSSetConstantBuffers(context, 0U, 1U, &shapes[cell->line ? 1 : 0]);
        ID3D11DeviceContext_IASetPrimitiveTopology(
            context, cell->line ? D3D11_PRIMITIVE_TOPOLOGY_LINESTRIP
                                : D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
        ID3D11DeviceContext_RSSetState(context, states[cell->state]);
        ID3D11DeviceContext_RSSetScissorRects(context, 1U, &scissor);
        ID3D11DeviceContext_Draw(context, 4U, 0U);
    }
    ID3D11DeviceContext_OMSetRenderTargets(context, 0U, NULL, NULL);
}

static void judge_cells(struct rules *rules, const char *part, ID3D11Texture2D *texture) {
    uint32_t words[CELLS] = {0U};
    if (!read_texture(rules, texture, 4U, (uint8_t *)words)) {
        return;
    }
    float is[CELLS];
    float wanted[CELLS];
    for (unsigned index = 0U; index < CELLS; index++) {
        is[index] = (float)(words[index] & 0xFFFFFFU) / 16777215.0F;
        wanted[index] = CELL_DEPTH + cells[index].moved;
    }
    say_floats(rules, part, is, CELLS);
    expect_floats(rules, part, is, wanted, CELLS, 0.000002F);
}

// Draws the cells on the immediate context, and once more from a command list.
static void draw_passes(struct rules *rules, const struct depth_scene *scene,
                        ID3D11Buffer *const shapes[2], ID3D11RasterizerState *const *states) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = CELL_COLUMNS,
        .Height = CELL_ROWS,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_D24_UNORM_S8_UINT,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_DEPTH_STENCIL,
    };
    ID3D11DeviceContext *context = rules->gpu.context;
    ID3D11DeviceContext *deferred = NULL;
    ID3D11CommandList *list = NULL;
    ID3D11Texture2D *texture = NULL;
    ID3D11DepthStencilView *view = NULL;
    if (made(rules, "CreateTexture2D (cells)",
             ID3D11Device_CreateTexture2D(rules->gpu.device, &description, NULL, &texture)) &&
        made(rules, "CreateDepthStencilView (cells)",
             ID3D11Device_CreateDepthStencilView(rules->gpu.device, (ID3D11Resource *)texture, NULL,
                                                 &view)) &&
        made(rules, "CreateDeferredContext",
             ID3D11Device_CreateDeferredContext(rules->gpu.device, 0U, &deferred))) {
        ID3D11DeviceContext_ClearDepthStencilView(context, view, D3D11_CLEAR_DEPTH, 1.0F, 0U);
        draw_cells(context, scene, shapes, states, view);
        judge_cells(rules, "D24, one pass", texture);
        draw_cells(deferred, scene, shapes, states, view);
        if (made(rules, "FinishCommandList",
                 ID3D11DeviceContext_FinishCommandList(deferred, FALSE, &list))) {
            ID3D11DeviceContext_ClearDepthStencilView(context, view, D3D11_CLEAR_DEPTH, 1.0F, 0U);
            ID3D11DeviceContext_ExecuteCommandList(context, list, FALSE);
            judge_cells(rules, "D24, one pass of a command list", texture);
        }
    }
    RELEASE(list);
    RELEASE(deferred);
    RELEASE(view);
    RELEASE(texture);
}

static void bias_passes(struct rules *rules, const struct depth_scene *scene) {
    const float quad[4] = {CELL_DEPTH, 0.0F, 1.0F, 0.0F};
    const float line[4] = {CELL_DEPTH, 0.0F, 0.0F, 0.0F};
    ID3D11Buffer *shapes[2] = {
        plain_buffer(rules, D3D11_BIND_CONSTANT_BUFFER, sizeof quad, quad),
        plain_buffer(rules, D3D11_BIND_CONSTANT_BUFFER, sizeof line, line),
    };
    ID3D11RasterizerState *states[CELL_STATES] = {NULL, NULL, NULL};
    bool ready = (shapes[0] != NULL && shapes[1] != NULL) != 0;
    for (unsigned state = 0U; state < CELL_STATES; state++) {
        const D3D11_RASTERIZER_DESC raster = {
            .FillMode = D3D11_FILL_SOLID,
            .CullMode = D3D11_CULL_NONE,
            .DepthBias = state == CELL_PLAIN ? 0 : DEPTH_BIAS,
            .SlopeScaledDepthBias = state == CELL_SLOPED ? 1.0F : 0.0F,
            .DepthClipEnable = TRUE,
            .ScissorEnable = TRUE,
        };
        if (!made(rules, "CreateRasterizerState (cells)",
                  ID3D11Device_CreateRasterizerState(rules->gpu.device, &raster, &states[state]))) {
            ready = false;
        }
    }
    if (ready) {
        draw_passes(rules, scene, shapes, states);
    }
    for (unsigned state = 0U; state < CELL_STATES; state++) {
        RELEASE(states[state]);
    }
    RELEASE(shapes[1]);
    RELEASE(shapes[0]);
}

static void ask_bias_depth(struct rules *rules) {
    const D3D11_DEPTH_STENCIL_DESC always = {
        .DepthEnable = TRUE,
        .DepthWriteMask = D3D11_DEPTH_WRITE_MASK_ALL,
        .DepthFunc = D3D11_COMPARISON_ALWAYS,
    };
    struct depth_scene scene = {NULL, NULL, NULL};
    scene.vertices = vertex_shader(rules, depth_hlsl, "vs_depth", NULL);
    scene.constants = four_words(rules, 0U, 0U, 0U, 0U);
    if (scene.vertices != NULL && scene.constants != NULL &&
        made(rules, "CreateDepthStencilState",
             ID3D11Device_CreateDepthStencilState(rules->gpu.device, &always, &scene.always))) {
        for (unsigned index = 0U; index < DEPTH_CASES; index++) {
            draw_depths(rules, &scene, &depth_cases[index], true);
            draw_depths(rules, &scene, &depth_cases[index], false);
        }
        bias_passes(rules, &scene);
    }
    RELEASE(scene.always);
    RELEASE(scene.constants);
    RELEASE(scene.vertices);
}

// ---- ask: far past the end ------------------------------------------------------------------

// Draws far past the end of a vertex buffer, and then an ordinary draw into the same target before
// anything is read back: a GPU that faults on the far read loses both.
static void ask_vertices_far(struct rules *rules) {
    static const struct fetch far_reads[] = {
        {"vertex 100000", FLOAT4, 0U, 16U, 0U, 100000U, 2U, false, false},
        {"base vertex 100000", FLOAT4, 0U, 16U, 0U, 100000U, 2U, false, true},
        {"instance 100000", FLOAT4, 2U, 16U, 0U, 100000U, 2U, false, false},
    };
    // The place of this vertex is 2^32, which is 0 in 32 bits. It is printed and not judged: a GPU
    // gives zeros and Microsoft's software device reads element 0.
    static const struct fetch wrapped = {
        "vertex 2^28, not judged", FLOAT4, 0U, 16U, 0U, 0x10000000U, 2U, false, false,
    };
    static const struct fetch ordinary = {
        "the draw after it", FLOAT4, 0U, 16U, 0U, 1U, 4U, false, false,
    };
    struct points points;
    if (make_points(rules, &points)) {
        ID3D11DeviceContext_IASetPrimitiveTopology(rules->gpu.context,
                                                   D3D11_PRIMITIVE_TOPOLOGY_POINTLIST);
        for (size_t index = 0U; index < sizeof far_reads / sizeof far_reads[0]; index++) {
            float pixels[POINTS * 4U] = {0.0F};
            clear_points(rules, &points);
            // The viewport of the ordinary draw starts at pixel 4.
            if (draw_fetch(rules, &points, &far_reads[index], 0U) &&
                draw_fetch(rules, &points, &ordinary, 4U) && read_points(rules, &points, pixels)) {
                say_floats(rules, far_reads[index].part, pixels, 8U);
                judge_fetch(rules, &points, &far_reads[index], pixels, 0U);
                judge_fetch(rules, &points, &ordinary, pixels, 4U);
            }
        }
        float pixels[POINTS * 4U] = {0.0F};
        clear_points(rules, &points);
        if (draw_fetch(rules, &points, &wrapped, 0U) && read_points(rules, &points, pixels)) {
            say_floats(rules, wrapped.part, pixels, 8U);
        }
    }
    release_points(&points);
}

// Atomics without any view, and with an index of 2^28 on a view of four elements.
static const char unbound_hlsl[] =
    "RWBuffer<uint> typed : register(u0);\n"
    "RWStructuredBuffer<uint> results : register(u1);\n"
    "struct pair {\n"
    "    uint kept;\n"
    "    uint counted;\n"
    "};\n"
    "RWStructuredBuffer<pair> pairs : register(u2);\n"
    "cbuffer given : register(b0) {\n"
    "    uint4 base;\n"
    "};\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_far() {\n"
    "    uint was = 0;\n"
    "    InterlockedAdd(typed[base.x], 5, was);\n"
    "    results[0] = was;\n"
    "    InterlockedCompareExchange(typed[base.x], 0, 77, was);\n"
    "    results[1] = was;\n"
    "    InterlockedAdd(pairs[base.x].counted, 5, was);\n"
    "    results[2] = was;\n"
    "    InterlockedCompareExchange(pairs[base.x].counted, 0, 77, was);\n"
    "    results[3] = was;\n"
    "}\n"
    "[numthreads(64, 1, 1)]\n"
    "void cs_ordinary(uint3 id : SV_DispatchThreadID) {\n"
    "    results[id.x] = id.x * 3 + 1;\n"
    "}\n";

// The atomics of a raw buffer at an address of 2^30 bytes. Microsoft's compiler alone builds it.
static const char raw_far_hlsl[] = "RWByteAddressBuffer raw : register(u3);\n"
                                   "RWStructuredBuffer<uint> results : register(u1);\n"
                                   "cbuffer given : register(b0) {\n"
                                   "    uint4 base;\n"
                                   "};\n"
                                   "[numthreads(1, 1, 1)]\n"
                                   "void cs_raw_far() {\n"
                                   "    uint was = 0;\n"
                                   "    raw.InterlockedAdd(base.x * 4, 5, was);\n"
                                   "    results[0] = was;\n"
                                   "    raw.InterlockedCompareExchange(base.x * 4, 0, 77, was);\n"
                                   "    results[1] = was;\n"
                                   "}\n";

// An append, a consume and two counters without any view. Microsoft's compiler alone builds it.
static const char counters_hlsl[] = "AppendStructuredBuffer<uint> appended : register(u3);\n"
                                    "ConsumeStructuredBuffer<uint> consumed : register(u4);\n"
                                    "RWStructuredBuffer<uint> counted : register(u5);\n"
                                    "RWStructuredBuffer<uint> counted_down : register(u6);\n"
                                    "RWStructuredBuffer<uint> results : register(u1);\n"
                                    "[numthreads(1, 1, 1)]\n"
                                    "void cs_counters() {\n"
                                    "    appended.Append(1);\n"
                                    "    results[0] = consumed.Consume();\n"
                                    "    results[1] = counted.IncrementCounter();\n"
                                    "    results[2] = counted_down.DecrementCounter();\n"
                                    "}\n";

// Runs the shader of the atomics or counters that must not reach any memory, and then an ordinary
// dispatch before anything is read back.
static void far_then_ordinary(struct rules *rules, const char *part, ID3D11ComputeShader *shader,
                              ID3D11ComputeShader *ordinary) {
    struct results first = {NULL, NULL};
    struct results second = {NULL, NULL};
    if (make_results(rules, &first) && make_results(rules, &second)) {
        set_uav(rules, 1U, first.view);
        dispatch(rules, shader, 1U);
        set_uav(rules, 1U, second.view);
        dispatch(rules, ordinary, 1U);
        uint32_t returned[4] = {0U};
        uint32_t is[RESULT_WORDS] = {0U};
        uint32_t wanted[RESULT_WORDS] = {0U};
        for (unsigned index = 0U; index < RESULT_WORDS; index++) {
            wanted[index] = (index * 3U) + 1U;
        }
        if (read_buffer(rules, second.buffer, is, sizeof is)) {
            expect_words(rules, part, is, wanted, RESULT_WORDS);
        }
        if (read_buffer(rules, first.buffer, returned, sizeof returned)) {
            pp_test_line(rules->run, "info: rules: %s: %s: %s: gave 0x%08X 0x%08X 0x%08X 0x%08X",
                         rules->row, rules->step, part, (unsigned)returned[0],
                         (unsigned)returned[1], (unsigned)returned[2], (unsigned)returned[3]);
        }
    }
    release_results(&second);
    release_results(&first);
}

// Atomics far past the end of views that are bound, and their buffers untouched.
static void atomics_far(struct rules *rules, ID3D11ComputeShader *shader,
                        ID3D11ComputeShader *ordinary) {
    struct atomic_target typed = {NULL, NULL, 1U};
    struct atomic_target pairs = {NULL, NULL, 2U};
    if (make_atomic(rules, ATOMIC_TYPED, 0U, &typed) &&
        make_atomic(rules, ATOMIC_STRUCTURED, 0U, &pairs)) {
        set_uav(rules, 0U, typed.view);
        set_uav(rules, 2U, pairs.view);
        far_then_ordinary(rules, "far past a view", shader, ordinary);
        const struct atomic_target *targets[2] = {&typed, &pairs};
        for (unsigned index = 0U; index < 2U; index++) {
            uint32_t is[ATOMIC_ELEMENTS * 2U] = {0U};
            uint32_t wanted[ATOMIC_ELEMENTS * 2U] = {0U};
            const unsigned words = ATOMIC_ELEMENTS * targets[index]->words;
            atomic_words(wanted, targets[index]->words);
            if (read_buffer(rules, targets[index]->buffer, is, words * 4U)) {
                expect_words(rules, "memory after a far atomic", is, wanted, words);
            }
        }
        set_uav(rules, 0U, NULL);
        set_uav(rules, 2U, NULL);
    }
    release_atomic(&pairs);
    release_atomic(&typed);
}

// A part that only Microsoft's compiler builds: under Wine it is left out, and not the step.
static void far_if_built(struct rules *rules, const char *part, const char *source,
                         const char *entry, ID3D11ComputeShader *ordinary) {
    const unsigned lacking = rules->lacking;
    ID3D11ComputeShader *shader = compute_shader(rules, source, entry, true);
    if (shader != NULL) {
        far_then_ordinary(rules, part, shader, ordinary);
    } else {
        pp_test_line(rules->run, "info: rules: %s: %s: %s: left out", rules->row, rules->step,
                     part);
    }
    rules->lacking = lacking;
    RELEASE(shader);
}

static void ask_atomics_unbound(struct rules *rules) {
    ID3D11ComputeShader *shader = compute_shader(rules, unbound_hlsl, "cs_far", false);
    ID3D11ComputeShader *ordinary = compute_shader(rules, unbound_hlsl, "cs_ordinary", false);
    ID3D11Buffer *constants = four_words(rules, 0x10000000U, 0U, 0U, 0U);
    if (shader != NULL && ordinary != NULL && constants != NULL) {
        ID3D11DeviceContext_CSSetConstantBuffers(rules->gpu.context, 0U, 1U, &constants);
        atomics_far(rules, shader, ordinary);
        far_then_ordinary(rules, "without a view", shader, ordinary);
        far_if_built(rules, "raw without a view", raw_far_hlsl, "cs_raw_far", ordinary);
        // Microsoft's software device loses the device on a counter without a view, so it is not
        // asked.
        if (!rules->warp) {
            far_if_built(rules, "counters without a view", counters_hlsl, "cs_counters", ordinary);
        }
    }
    RELEASE(constants);
    RELEASE(ordinary);
    RELEASE(shader);
}

// ---- Steps and rows -------------------------------------------------------------------------

enum row {
    ROW_FLOAT3,
    ROW_VERTICES,
    ROW_ATOMICS,
    ROW_BIAS,
    ROW_CLEAR,
    ROW_UPDATE,
    ROW_NUMBERS,
    ROW_ASK,
    ROW_STAGES,
    ROWS,
};

// The rows before this one run without an argument.
#define DEFAULT_ROWS ROW_ASK

static const char *const row_names[ROWS] = {
    "float3",           "vertices-end", "atomics-end", "bias-lod",        "clear-uav",
    "constants-update", "numbers",      "ask",         "vertices-stages",
};

struct step {
    enum row row;
    const char *name;
    void (*run)(struct rules *rules);
};

static const struct step steps[] = {
    {ROW_FLOAT3, "support", float3_support},
    {ROW_FLOAT3, "float", float3_float},
    {ROW_FLOAT3, "uint", float3_uint},
    {ROW_FLOAT3, "sint", float3_sint},
    {ROW_FLOAT3, "dynamic", float3_dynamic},
    {ROW_FLOAT3, "unbound", float3_unbound},
    {ROW_FLOAT3, "count", float3_count},
    {ROW_VERTICES, "float4", vertices_float4},
    {ROW_VERTICES, "float3", vertices_float3},
    {ROW_VERTICES, "narrow", vertices_narrow},
    {ROW_VERTICES, "offsets", vertices_offsets},
    {ROW_VERTICES, "no-buffer", vertices_no_buffer},
    {ROW_VERTICES, "draws", vertices_draws},
    {ROW_ATOMICS, "typed", atomics_typed},
    {ROW_ATOMICS, "structured", atomics_structured},
    {ROW_ATOMICS, "raw", atomics_raw},
    {ROW_BIAS, "grad", bias_grad},
    {ROW_BIAS, "level", bias_level},
    {ROW_CLEAR, "rgba8", clear_rgba8},
    {ROW_CLEAR, "rgba16f", clear_rgba16f},
    {ROW_CLEAR, "r32f", clear_r32f},
    {ROW_CLEAR, "r11g11b10f", clear_r11g11b10f},
    {ROW_CLEAR, "typed-buffer", clear_typed},
    {ROW_CLEAR, "raw-buffer", clear_raw},
    {ROW_CLEAR, "structured-buffer", clear_structured},
    {ROW_UPDATE, "many", updates_many},
    {ROW_UPDATE, "list", updates_list},
    {ROW_UPDATE, "copied", updates_copied},
    {ROW_UPDATE, "behind", updates_behind},
    {ROW_NUMBERS, "subtract", numbers_subtract},
    {ROW_NUMBERS, "bool", numbers_bool},
    {ROW_NUMBERS, "assign", numbers_assign},
    {ROW_NUMBERS, "two-types", numbers_two_types},
    {ROW_NUMBERS, "negated", numbers_negated},
    {ROW_NUMBERS, "negated-bool", numbers_negated_bool},
    {ROW_ASK, "nan", ask_nan},
    {ROW_ASK, "constants-end", ask_constants_end},
    {ROW_ASK, "gather", ask_gather},
    {ROW_ASK, "bias-depth", ask_bias_depth},
    {ROW_ASK, "vertices-far", ask_vertices_far},
    {ROW_ASK, "atomics-unbound", ask_atomics_unbound},
    {ROW_STAGES, "geometry", stages_geometry},
    {ROW_STAGES, "tessellation", stages_tessellation},
};

#define STEPS (sizeof steps / sizeof steps[0])

struct options {
    bool warp;
    bool wrong_value;
    bool survive;
    // One bit for each step that is to run.
    uint64_t steps;
};

// Runs one step on the device that the rules hold and prints its verdict.
static void run_step(struct rules *rules, const struct step *step) {
    rules->step = step->name;
    rules->wrong = 0U;
    rules->printed = 0U;
    rules->lacking = 0U;
    rules->missing = 0U;
    pp_test_line(rules->run, "rules: %s: %s: drawing", rules->row, step->name);
    step->run(rules);
    ID3D11DeviceContext_ClearState(rules->gpu.context);
    (void)made(rules, "the device", ID3D11Device_GetDeviceRemovedReason(rules->gpu.device));
    const char *word = "pass";
    if (rules->wrong > 0U) {
        word = "wrong";
    } else if (rules->lacking > 0U || rules->missing > 0U) {
        word = "left out";
    }
    // A shader that the compiler cannot build is expected under Wine; a draw that draws nothing is
    // not.
    if (rules->missing > 0U && rules->wrong == 0U && !rules->survive) {
        (void)pp_test_check(rules->run, false, "a draw is missing");
    }
    pp_test_line(rules->run, "rules: %s: %s: %s", rules->row, step->name, word);
}

static void run_on_device(struct rules *rules, const struct step *step) {
    if (pp_quads_create_device(rules->run, &rules->gpu, rules->warp, 0U)) {
        run_step(rules, step);
    }
    pp_quads_release_device(&rules->gpu);
    rules->gpu = (struct pp_quads_gpu){NULL, NULL, D3D_FEATURE_LEVEL_11_0};
}

// The steps of a row share a device, but those of the row ask, which may lose it.
static void run_row(struct rules *rules, enum row row, uint64_t chosen) {
    const unsigned before = rules->run->failures;
    const bool shared = row != ROW_ASK;
    rules->row = row_names[row];
    pp_test_line(rules->run, "rules: %s: drawing", rules->row);
    if (!shared || pp_quads_create_device(rules->run, &rules->gpu, rules->warp, 0U)) {
        for (size_t index = 0U; index < STEPS; index++) {
            if (steps[index].row != row || (chosen & (UINT64_C(1) << index)) == 0U) {
                continue;
            }
            if (shared) {
                run_step(rules, &steps[index]);
            } else {
                run_on_device(rules, &steps[index]);
            }
        }
    }
    if (shared) {
        pp_quads_release_device(&rules->gpu);
        rules->gpu = (struct pp_quads_gpu){NULL, NULL, D3D_FEATURE_LEVEL_11_0};
    }
    pp_test_line(rules->run, "rules: %s: %s", rules->row,
                 pp_test_verdict(rules->run->failures == before));
}

// The steps that a row or a step of the row ask names, or 0 for another word.
static uint64_t named_steps(const char *argument) {
    uint64_t named = 0U;
    for (size_t index = 0U; index < STEPS; index++) {
        const bool alone_possible = steps[index].row == ROW_ASK;
        if ((alone_possible && strcmp(argument, steps[index].name) == 0) ||
            strcmp(argument, row_names[steps[index].row]) == 0) {
            named |= UINT64_C(1) << index;
        }
    }
    return named;
}

// Takes one argument, or gives false for an unknown one.
static bool parse_argument(const char *argument, struct options *options) {
    if (strcmp(argument, "--warp") == 0) {
        options->warp = true;
    } else if (strcmp(argument, "--wrong-value") == 0) {
        options->wrong_value = true;
    } else if (strcmp(argument, "--survive") == 0) {
        options->survive = true;
    } else {
        const uint64_t named = named_steps(argument);
        options->steps |= named;
        return named != 0U;
    }
    return true;
}

static void say_level(struct pp_test_run *run, bool warp) {
    struct pp_quads_gpu gpu = {NULL, NULL, D3D_FEATURE_LEVEL_11_0};
    if (pp_quads_create_device(run, &gpu, warp, 0U)) {
        const unsigned level = (unsigned)gpu.level;
        pp_test_line(run, "info: feature level %u_%u", level >> 12U, (level >> 8U) & 0xFU);
    }
    pp_quads_release_device(&gpu);
}

int main(int argc, char **argv) {
    struct options options = {false, false, false, 0U};
    for (int index = 1; index < argc; index++) {
        if (!parse_argument(argv[index], &options)) {
            (void)fprintf(stderr, "d3d11_rules: unknown argument: %s\n", argv[index]);
            return 2;
        }
    }
    if (options.steps == 0U) {
        for (size_t index = 0U; index < STEPS; index++) {
            if (steps[index].row < DEFAULT_ROWS) {
                options.steps |= UINT64_C(1) << index;
            }
        }
    }
    struct pp_test_run run = {"rules", 0U, false};
    pp_test_line(&run, "rules: an %s build", PP_TEST_ARCHITECTURE);
    static struct rules rules;
    rules.run = &run;
    rules.warp = options.warp;
    rules.wrong_value = options.wrong_value;
    rules.survive = options.survive;
    say_level(&run, options.warp);
    for (unsigned row = 0U; row < ROWS; row++) {
        bool chosen = false;
        for (size_t index = 0U; index < STEPS; index++) {
            if (steps[index].row == (enum row)row &&
                (options.steps & (UINT64_C(1) << index)) != 0U) {
                chosen = true;
            }
        }
        if (chosen) {
            run_row(&rules, (enum row)row, options.steps);
        }
    }
    return pp_test_finish(&run, 0);
}
