// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3d11_edges.exe: calls of Direct3D 11 that Windows forgives or answers in a way of its own, and
// resources that games make in a way that is easy to get wrong. Everything is read back and
// compared with what Windows gives. It has no window: it draws into textures of its own. Each
// step has a device of its own, because a fault in some of them ends the program or the device.
// The arguments name steps; without one, all but no-vertex-shader run.
//
//   clear-null        clears of a view that is NULL, on the immediate context and in a command list
//   no-wait           Map with D3D11_MAP_FLAG_DO_NOT_WAIT repeated until it succeeds, without any
//                     other call, within 5 seconds, and once a frame as most games poll
//   depth-staging     staging textures of the two depth formats with stencil: copies from and to a
//                     depth texture, and first data
//   constants-offset  the same constant buffer bound with and without an offset
//   slices-clear      clears of one slice of a 3D texture
//   read-only         draws with read-only depth and stencil views and writing left on, and with a
//                     view that is made without a description and writes both
//   texture1d         first data of 1D textures and of a dynamic 2D texture of one row of blocks,
//                     also with a pitch that means nothing
//   padded            first data cut out of a wider picture, which ends where the memory ends
//   shared            textures and a fence that ask to be shared, used on their one device, and a
//                     texture that is released after its device
//   set-event         IDXGIDevice3::EnqueueSetEvent, which must set the event
//   layout-only       draws between which only the input layout changes
//   released-early    devices that go right after they draw, while their shaders are being
//   compiled,
//                     with command lists that were executed and with copies on the way
//   no-vertex-shader  draws with no vertex shader bound, which are left out. Only by name, and on
//                     Windows only with --warp, because a GPU may lose its device there
//
// Each step prints a line before it runs, so that a crash names it, and one with its verdict:
// pass, fail, or left out when a call failed and nothing was wrong, or when it did not run.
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
#include <dxgi1_3.h>

#include "d3d11_quads.h"
#include "test_output.h"

// The side of most targets.
#define SIDE 48U
#define PIXELS ((size_t)SIDE * SIDE)
// How many wrong values of one step are printed. The others only count.
#define PRINTED_MAX 8U
// How long a Map that does not wait, or an event, may take.
#define LIMIT_MS 5000U

static const struct pp_quads_color grey = {60U, 60U, 60U, 255U};
static const struct pp_quads_color red = {200U, 30U, 20U, 255U};
static const struct pp_quads_color green = {20U, 210U, 40U, 255U};
static const struct pp_quads_color blue = {30U, 40U, 220U, 255U};
static const struct pp_quads_color yellow = {230U, 220U, 10U, 255U};
static const struct pp_quads_color white = {255U, 255U, 255U, 255U};
static const struct pp_quads_rect no_texture = {0.0F, 0.0F, 1.0F, 1.0F};

// What a step uses. Its device and the objects for quads are made anew for each step.
struct edges {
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
};

// ---- Outcomes and comparisons ---------------------------------------------------------------

static bool succeeded(struct edges *edges, const char *call, HRESULT result) {
    return pp_quads_succeeded(edges->run, &edges->gpu, call, result);
}

// Counts a wrong value of the step, and prints it while the step has printed only a few.
static void wrong(struct edges *edges, const char *part, const char *what) {
    char text[256];
    (void)snprintf(text, sizeof text, "edges: %s: %s: %s", edges->step, part, what);
    edges->wrong++;
    if (edges->wrong <= PRINTED_MAX) {
        (void)pp_test_check(edges->run, false, text);
    } else {
        edges->run->failures++;
    }
}

// Compares words. With a tolerance, the low 24 bits may differ by it, which is how far a depth of
// 24 bits may be rounded, and the 8 above them must be equal.
static void expect_words(struct edges *edges, const char *part, const uint32_t *is,
                         const uint32_t *wanted, size_t count, uint32_t tolerance) {
    for (size_t at = 0U; at < count; at++) {
        uint32_t value = wanted[at];
        if (edges->wrong_value) {
            edges->wrong_value = false;
            value += tolerance + 1U;
        }
        const uint32_t low = value & 0x00FFFFFFU;
        const uint32_t read = is[at] & 0x00FFFFFFU;
        const uint32_t apart = read > low ? read - low : low - read;
        const bool rounded =
            (tolerance > 0U && (is[at] >> 24U) == (value >> 24U) && apart <= tolerance) != 0;
        if (is[at] != value && !rounded) {
            char what[128];
            (void)snprintf(what, sizeof what, "word %u is 0x%08X, not 0x%08X", (unsigned)at,
                           (unsigned)is[at], (unsigned)value);
            wrong(edges, part, what);
        }
    }
}

static uint32_t pack(struct pp_quads_color color) {
    uint32_t word = 0U;
    memcpy(&word, &color, sizeof word);
    return word;
}

static uint32_t bits_of(float value) {
    uint32_t bits = 0U;
    memcpy(&bits, &value, sizeof bits);
    return bits;
}

static void color_floats(struct pp_quads_color color, float floats[4]) {
    floats[0] = (float)color.red / 255.0F;
    floats[1] = (float)color.green / 255.0F;
    floats[2] = (float)color.blue / 255.0F;
    floats[3] = (float)color.alpha / 255.0F;
}

// ---- Reading back ---------------------------------------------------------------------------

static bool map_read(struct edges *edges, ID3D11Resource *resource, UINT subresource,
                     D3D11_MAPPED_SUBRESOURCE *mapped) {
    return succeeded(edges, "ID3D11DeviceContext::Map",
                     ID3D11DeviceContext_Map(edges->gpu.context, resource, subresource,
                                             D3D11_MAP_READ, 0U, mapped));
}

// Copies rows of row_bytes bytes out of mapped memory into one block with no gap.
static void take_rows(void *out, const D3D11_MAPPED_SUBRESOURCE *mapped, size_t row_bytes,
                      size_t rows) {
    for (size_t row = 0U; row < rows; row++) {
        memcpy((uint8_t *)out + (row * row_bytes),
               (const uint8_t *)mapped->pData + (row * mapped->RowPitch), row_bytes);
    }
}

// Reads a 2D texture of one level and slice, whose texels have texel_bytes bytes, through a staging
// texture. After a failure the bytes are 0.
static void read_texture(struct edges *edges, ID3D11Texture2D *texture, size_t texel_bytes,
                         void *out) {
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(texture, &description);
    const size_t row_bytes = (size_t)description.Width * texel_bytes;
    memset(out, 0, row_bytes * description.Height);
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.MiscFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Texture2D *staging = NULL;
    if (!succeeded(edges, "ID3D11Device::CreateTexture2D (staging)",
                   ID3D11Device_CreateTexture2D(edges->gpu.device, &description, NULL, &staging))) {
        return;
    }
    ID3D11DeviceContext_CopyResource(edges->gpu.context, (ID3D11Resource *)staging,
                                     (ID3D11Resource *)texture);
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (map_read(edges, (ID3D11Resource *)staging, 0U, &mapped)) {
        take_rows(out, &mapped, row_bytes, description.Height);
        ID3D11DeviceContext_Unmap(edges->gpu.context, (ID3D11Resource *)staging, 0U);
    }
    PP_QUADS_RELEASE(staging);
}

// A rectangle of pixels that a picture should hold in one color.
struct painted {
    struct pp_quads_rect place;
    struct pp_quads_color color;
};

// Compares a target of 8 bits a channel, of at most SIDE by SIDE pixels, with a background on
// which the rectangles lie, a later one over an earlier one.
static void expect_picture(struct edges *edges, const char *part, ID3D11Texture2D *texture,
                           struct pp_quads_color background, const struct painted *rects,
                           size_t count) {
    static uint32_t is[PIXELS];
    static uint32_t wanted[PIXELS];
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(texture, &description);
    const size_t pixels = (size_t)description.Width * description.Height;
    for (size_t at = 0U; at < pixels; at++) {
        const float x = (float)(at % description.Width) + 0.5F;
        const size_t line = at / description.Width;
        const float y = (float)line + 0.5F;
        wanted[at] = pack(background);
        for (size_t index = 0U; index < count; index++) {
            const struct pp_quads_rect place = rects[index].place;
            if (x > place.left && x < place.right && y > place.top && y < place.bottom) {
                wanted[at] = pack(rects[index].color);
            }
        }
    }
    read_texture(edges, texture, sizeof is[0], is);
    expect_words(edges, part, is, wanted, pixels, 0U);
}

// ---- Quads ----------------------------------------------------------------------------------

// Makes the shaders and the layout that draw a quad of one color on the step's device.
static bool make_quad_objects(struct edges *edges) {
    ID3D10Blob *code =
        pp_quads_compile(edges->run, &edges->gpu, pp_quads_hlsl(), "vs_quad", "vs_4_0");
    if (code == NULL) {
        return false;
    }
    if (succeeded(edges, "ID3D11Device::CreateVertexShader",
                  ID3D11Device_CreateVertexShader(
                      edges->gpu.device, ID3D10Blob_GetBufferPointer(code),
                      ID3D10Blob_GetBufferSize(code), NULL, &edges->quad_shader))) {
        edges->quad_layout =
            pp_quads_layout(edges->run, &edges->gpu, code, DXGI_FORMAT_R8G8B8A8_UNORM);
    }
    PP_QUADS_RELEASE(code);
    edges->color_shader =
        pp_quads_pixel_shader(edges->run, &edges->gpu, pp_quads_hlsl(), "ps_color");
    return (edges->quad_layout != NULL && edges->color_shader != NULL) != 0;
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
static void bind_quads(const struct edges *edges, ID3D11DeviceContext *context, unsigned width,
                       unsigned height) {
    ID3D11DeviceContext_IASetInputLayout(context, edges->quad_layout);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
    ID3D11DeviceContext_VSSetShader(context, edges->quad_shader, NULL, 0U);
    ID3D11DeviceContext_PSSetShader(context, edges->color_shader, NULL, 0U);
    set_viewport(context, width, height);
}

// A quad as a vertex buffer of its own, so that a draw of it changes no other buffer's contents
// and ends no pass.
static ID3D11Buffer *make_quad(struct edges *edges, unsigned width, unsigned height,
                               struct pp_quads_rect place, float z, struct pp_quads_color color) {
    struct pp_quads_vertex corners[PP_QUADS_STRIP_VERTICES];
    pp_quads_corners(corners, width, height, place, no_texture, z, color);
    return pp_quads_buffer(edges->run, &edges->gpu, D3D11_USAGE_DEFAULT, D3D11_BIND_VERTEX_BUFFER,
                           sizeof corners, corners);
}

static void set_quad(ID3D11DeviceContext *context, ID3D11Buffer *quad) {
    const UINT stride = sizeof(struct pp_quads_vertex);
    const UINT offset = 0U;
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &quad, &stride, &offset);
}

static void draw_quad(ID3D11DeviceContext *context, ID3D11Buffer *quad) {
    set_quad(context, quad);
    ID3D11DeviceContext_Draw(context, PP_QUADS_STRIP_VERTICES, 0U);
}

static void clear_target(ID3D11DeviceContext *context, ID3D11RenderTargetView *target,
                         struct pp_quads_color color) {
    float floats[4];
    color_floats(color, floats);
    ID3D11DeviceContext_ClearRenderTargetView(context, target, floats);
}

// Makes a target of SIDE by SIDE pixels, the objects for quads, and binds both.
static bool start_target(struct edges *edges, struct pp_quads_texture *target) {
    if (!make_quad_objects(edges) ||
        !pp_quads_target(edges->run, &edges->gpu, SIDE, SIDE, DXGI_FORMAT_R8G8B8A8_UNORM, target)) {
        return false;
    }
    ID3D11DeviceContext_OMSetRenderTargets(edges->gpu.context, 1U, &target->target, NULL);
    bind_quads(edges, edges->gpu.context, SIDE, SIDE);
    return true;
}

// ---- clear-null -----------------------------------------------------------------------------

// The four clears of nothing, which Windows ignores.
static void clear_nothing(ID3D11DeviceContext *context) {
    const float floats[4] = {0.0F, 1.0F, 0.0F, 1.0F};
    const UINT words[4] = {1U, 2U, 3U, 4U};
    ID3D11DeviceContext_ClearRenderTargetView(context, NULL, floats);
    ID3D11DeviceContext_ClearDepthStencilView(
        context, NULL, (UINT)D3D11_CLEAR_DEPTH | (UINT)D3D11_CLEAR_STENCIL, 0.5F, 3U);
    ID3D11DeviceContext_ClearUnorderedAccessViewUint(context, NULL, words);
    ID3D11DeviceContext_ClearUnorderedAccessViewFloat(context, NULL, floats);
}

static void clear_null(struct edges *edges) {
    static const struct painted quad = {{8.0F, 8.0F, 40.0F, 40.0F}, {20U, 210U, 40U, 255U}};
    struct pp_quads_texture target = {NULL, NULL, NULL};
    ID3D11Buffer *vertices = NULL;
    ID3D11DeviceContext *deferred = NULL;
    ID3D11CommandList *list = NULL;
    if (start_target(edges, &target)) {
        vertices = make_quad(edges, SIDE, SIDE, quad.place, 0.0F, quad.color);
        clear_target(edges->gpu.context, target.target, red);
        clear_nothing(edges->gpu.context);
        draw_quad(edges->gpu.context, vertices);
        expect_picture(edges, "the immediate context", target.texture, red, &quad, 1U);
        if (succeeded(edges, "ID3D11Device::CreateDeferredContext",
                      ID3D11Device_CreateDeferredContext(edges->gpu.device, 0U, &deferred))) {
            ID3D11DeviceContext_OMSetRenderTargets(deferred, 1U, &target.target, NULL);
            bind_quads(edges, deferred, SIDE, SIDE);
            clear_target(deferred, target.target, blue);
            clear_nothing(deferred);
            draw_quad(deferred, vertices);
            if (succeeded(edges, "ID3D11DeviceContext::FinishCommandList",
                          ID3D11DeviceContext_FinishCommandList(deferred, FALSE, &list))) {
                ID3D11DeviceContext_ExecuteCommandList(edges->gpu.context, list, FALSE);
                expect_picture(edges, "a command list", target.texture, blue, &quad, 1U);
            }
        }
    }
    PP_QUADS_RELEASE(list);
    PP_QUADS_RELEASE(deferred);
    PP_QUADS_RELEASE(vertices);
    pp_quads_release_texture(&target);
}

// ---- no-wait --------------------------------------------------------------------------------

// Maps with DO_NOT_WAIT and nothing else until the call succeeds, for at most the limit.
static bool map_when_ready(struct edges *edges, const char *part, ID3D11Resource *resource,
                           D3D11_MAP type, D3D11_MAPPED_SUBRESOURCE *mapped) {
    const ULONGLONG start = GetTickCount64();
    for (;;) {
        const HRESULT result = ID3D11DeviceContext_Map(edges->gpu.context, resource, 0U, type,
                                                       D3D11_MAP_FLAG_DO_NOT_WAIT, mapped);
        if (result != DXGI_ERROR_WAS_STILL_DRAWING) {
            return succeeded(edges, "ID3D11DeviceContext::Map (do not wait)", result);
        }
        if (GetTickCount64() - start >= LIMIT_MS) {
            wrong(edges, part, "Map still says that the GPU is drawing after 5 seconds");
            return false;
        }
        Sleep(1U);
    }
}

// Compares a staging texture of SIDE by SIDE pixels, which is mapped, with one color.
static void expect_mapped(struct edges *edges, const char *part,
                          const D3D11_MAPPED_SUBRESOURCE *mapped, struct pp_quads_color color) {
    static uint32_t is[PIXELS];
    static uint32_t wanted[PIXELS];
    for (size_t at = 0U; at < PIXELS; at++) {
        wanted[at] = pack(color);
    }
    take_rows(is, mapped, (size_t)SIDE * sizeof is[0], SIDE);
    expect_words(edges, part, is, wanted, PIXELS, 0U);
}

static ID3D11Texture2D *make_staging(struct edges *edges, UINT cpu, const void *data) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = SIDE,
        .Height = SIDE,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_STAGING,
        .CPUAccessFlags = cpu,
    };
    const D3D11_SUBRESOURCE_DATA initial = {data, SIDE * PP_QUADS_PIXEL_BYTES, 0U};
    ID3D11Texture2D *texture = NULL;
    (void)succeeded(edges, "ID3D11Device::CreateTexture2D (staging)",
                    ID3D11Device_CreateTexture2D(edges->gpu.device, &description,
                                                 data != NULL ? &initial : NULL, &texture));
    return texture;
}

// A clear, a copy to staging, and then only Map until it succeeds.
static void poll_texture(struct edges *edges, const struct pp_quads_texture *target) {
    ID3D11Texture2D *staging = make_staging(edges, D3D11_CPU_ACCESS_READ, NULL);
    if (staging != NULL) {
        clear_target(edges->gpu.context, target->target, green);
        ID3D11DeviceContext_CopyResource(edges->gpu.context, (ID3D11Resource *)staging,
                                         (ID3D11Resource *)target->texture);
        D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
        if (map_when_ready(edges, "a texture", (ID3D11Resource *)staging, D3D11_MAP_READ,
                           &mapped)) {
            expect_mapped(edges, "a texture", &mapped, green);
            ID3D11DeviceContext_Unmap(edges->gpu.context, (ID3D11Resource *)staging, 0U);
        }
    }
    PP_QUADS_RELEASE(staging);
}

#define POLLED_WORDS 64U

static void poll_buffer(struct edges *edges) {
    uint32_t wanted[POLLED_WORDS];
    for (unsigned index = 0U; index < POLLED_WORDS; index++) {
        wanted[index] = 0x01010101U * index;
    }
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = sizeof wanted,
        .Usage = D3D11_USAGE_STAGING,
        .CPUAccessFlags = D3D11_CPU_ACCESS_READ,
    };
    ID3D11Buffer *staging = NULL;
    ID3D11Buffer *source = pp_quads_buffer(edges->run, &edges->gpu, D3D11_USAGE_DEFAULT,
                                           D3D11_BIND_VERTEX_BUFFER, sizeof wanted, NULL);
    if (source != NULL &&
        succeeded(edges, "ID3D11Device::CreateBuffer (staging)",
                  ID3D11Device_CreateBuffer(edges->gpu.device, &description, NULL, &staging))) {
        ID3D11DeviceContext_UpdateSubresource(edges->gpu.context, (ID3D11Resource *)source, 0U,
                                              NULL, wanted, 0U, 0U);
        ID3D11DeviceContext_CopyResource(edges->gpu.context, (ID3D11Resource *)staging,
                                         (ID3D11Resource *)source);
        D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
        if (map_when_ready(edges, "a buffer", (ID3D11Resource *)staging, D3D11_MAP_READ, &mapped)) {
            expect_words(edges, "a buffer", (const uint32_t *)mapped.pData, wanted, POLLED_WORDS,
                         0U);
            ID3D11DeviceContext_Unmap(edges->gpu.context, (ID3D11Resource *)staging, 0U);
        }
    }
    PP_QUADS_RELEASE(staging);
    PP_QUADS_RELEASE(source);
}

// A staging texture that the GPU still reads from: the Map for writing must wait for that copy,
// or the write would change what was copied.
static void poll_write(struct edges *edges) {
    static uint32_t first[PIXELS];
    for (size_t at = 0U; at < PIXELS; at++) {
        first[at] = pack(yellow);
    }
    ID3D11Texture2D *staging =
        make_staging(edges, (UINT)D3D11_CPU_ACCESS_WRITE | (UINT)D3D11_CPU_ACCESS_READ, first);
    struct pp_quads_texture copy = {NULL, NULL, NULL};
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (staging != NULL &&
        pp_quads_target(edges->run, &edges->gpu, SIDE, SIDE, DXGI_FORMAT_R8G8B8A8_UNORM, &copy)) {
        ID3D11DeviceContext_CopyResource(edges->gpu.context, (ID3D11Resource *)copy.texture,
                                         (ID3D11Resource *)staging);
        if (map_when_ready(edges, "writing", (ID3D11Resource *)staging, D3D11_MAP_WRITE, &mapped)) {
            for (size_t row = 0U; row < SIDE; row++) {
                memset((uint8_t *)mapped.pData + (row * mapped.RowPitch), 0,
                       (size_t)SIDE * PP_QUADS_PIXEL_BYTES);
            }
            ID3D11DeviceContext_Unmap(edges->gpu.context, (ID3D11Resource *)staging, 0U);
            expect_picture(edges, "writing: what was copied before", copy.texture, yellow, NULL,
                           0U);
        }
    }
    pp_quads_release_texture(&copy);
    PP_QUADS_RELEASE(staging);
}

#define FRAMES 30U
#define RING 3U

// The staging textures of the last frames: the oldest is at next - pending.
struct ring {
    ID3D11Texture2D *staging[RING];
    struct pp_quads_color color[RING];
    unsigned next;
    unsigned pending;
};

// Reads the oldest copy of the ring if it is ready, without waiting. True when it was.
static bool take_oldest(struct edges *edges, struct ring *ring) {
    const unsigned oldest = (ring->next + RING - ring->pending) % RING;
    ID3D11Resource *resource = (ID3D11Resource *)ring->staging[oldest];
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    const HRESULT result = ID3D11DeviceContext_Map(edges->gpu.context, resource, 0U, D3D11_MAP_READ,
                                                   D3D11_MAP_FLAG_DO_NOT_WAIT, &mapped);
    if (result == DXGI_ERROR_WAS_STILL_DRAWING ||
        !succeeded(edges, "ID3D11DeviceContext::Map (do not wait)", result)) {
        return false;
    }
    expect_mapped(edges, "a frame", &mapped, ring->color[oldest]);
    ID3D11DeviceContext_Unmap(edges->gpu.context, resource, 0U);
    ring->pending--;
    return true;
}

// One poll in each frame, as most games read their pictures back. A Flush ends a frame here, as a
// present does in a game.
static void poll_frames(struct edges *edges, const struct pp_quads_texture *target) {
    struct ring ring = {{NULL}, {{0U, 0U, 0U, 0U}}, 0U, 0U};
    bool ready = true;
    for (unsigned index = 0U; index < RING; index++) {
        ring.staging[index] = make_staging(edges, D3D11_CPU_ACCESS_READ, NULL);
        ready = (ready && ring.staging[index] != NULL) != 0;
    }
    ID3D11Buffer *vertices =
        make_quad(edges, SIDE, SIDE, (struct pp_quads_rect){0.0F, 0.0F, 48.0F, 48.0F}, 0.0F, white);
    unsigned taken = 0U;
    // More frames follow while no poll has found a picture, because these short frames do not give
    // the GPU of a busy machine much time.
    const ULONGLONG begun = GetTickCount64();
    for (unsigned frame = 0U;
         ready && (frame < FRAMES || (taken == 0U && GetTickCount64() - begun < LIMIT_MS));
         frame++) {
        const struct pp_quads_color color = {(uint8_t)(8U * frame), 90U, 30U, 255U};
        clear_target(edges->gpu.context, target->target, color);
        // Half of the frames draw over the clear.
        if (frame % 2U == 1U) {
            draw_quad(edges->gpu.context, vertices);
        }
        if (ring.pending < RING) {
            ring.color[ring.next] = frame % 2U == 1U ? white : color;
            ID3D11DeviceContext_CopyResource(edges->gpu.context,
                                             (ID3D11Resource *)ring.staging[ring.next],
                                             (ID3D11Resource *)target->texture);
            ring.next = (ring.next + 1U) % RING;
            ring.pending++;
        }
        taken += take_oldest(edges, &ring) ? 1U : 0U;
        ID3D11DeviceContext_Flush(edges->gpu.context);
        Sleep(2U);
    }
    if (ready && taken == 0U) {
        wrong(edges, "a frame", "no poll in the frames of 5 seconds found a picture");
    }
    const ULONGLONG start = GetTickCount64();
    while (ready && ring.pending > 0U && GetTickCount64() - start < LIMIT_MS) {
        (void)take_oldest(edges, &ring);
        Sleep(1U);
    }
    if (ready && ring.pending > 0U) {
        wrong(edges, "a frame", "a picture is still not there after 5 seconds");
    }
    PP_QUADS_RELEASE(vertices);
    for (unsigned index = 0U; index < RING; index++) {
        PP_QUADS_RELEASE(ring.staging[index]);
    }
}

static void no_wait(struct edges *edges) {
    struct pp_quads_texture target = {NULL, NULL, NULL};
    if (start_target(edges, &target)) {
        poll_texture(edges, &target);
        poll_buffer(edges);
        poll_write(edges);
        poll_frames(edges, &target);
    }
    pp_quads_release_texture(&target);
}

// ---- depth-staging --------------------------------------------------------------------------

#define DEPTH_WIDTH 20U
#define DEPTH_HEIGHT 12U
#define DEPTH_TEXELS ((size_t)DEPTH_WIDTH * DEPTH_HEIGHT)

// A depth format with stencil, typed or typeless for the staging textures. A texel is a word of
// 24 bits of depth and 8 of stencil, or a float and a word whose low byte is the stencil.
struct depth_format {
    const char *name;
    DXGI_FORMAT typed;
    DXGI_FORMAT typeless;
    unsigned words;
};

static const struct depth_format depth_formats[2] = {
    {"D24S8", DXGI_FORMAT_D24_UNORM_S8_UINT, DXGI_FORMAT_R24G8_TYPELESS, 1U},
    {"D32S8", DXGI_FORMAT_D32_FLOAT_S8X24_UINT, DXGI_FORMAT_R32G8X24_TYPELESS, 2U},
};

static ID3D11Texture2D *make_depth_texture(struct edges *edges, DXGI_FORMAT format,
                                           D3D11_USAGE usage, const D3D11_SUBRESOURCE_DATA *data) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = DEPTH_WIDTH,
        .Height = DEPTH_HEIGHT,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = format,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = usage,
        .BindFlags = usage == D3D11_USAGE_STAGING ? 0U : (UINT)D3D11_BIND_DEPTH_STENCIL,
        .CPUAccessFlags = usage == D3D11_USAGE_STAGING ? (UINT)D3D11_CPU_ACCESS_READ : 0U,
    };
    ID3D11Texture2D *texture = NULL;
    (void)succeeded(edges, "ID3D11Device::CreateTexture2D (depth)",
                    ID3D11Device_CreateTexture2D(edges->gpu.device, &description, data, &texture));
    return texture;
}

// Compares a mapped staging texture of the format with texels of its words.
static void expect_depth(struct edges *edges, const char *part, ID3D11Texture2D *staging,
                         const struct depth_format *format, const uint32_t *wanted) {
    static uint32_t is[DEPTH_TEXELS * 2U];
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (!map_read(edges, (ID3D11Resource *)staging, 0U, &mapped)) {
        return;
    }
    take_rows(is, &mapped, (size_t)DEPTH_WIDTH * format->words * sizeof is[0], DEPTH_HEIGHT);
    ID3D11DeviceContext_Unmap(edges->gpu.context, (ID3D11Resource *)staging, 0U);
    // The 24 bits above the stencil of the wider format mean nothing.
    for (size_t at = 1U; format->words == 2U && at < DEPTH_TEXELS * 2U; at += 2U) {
        is[at] &= 0xFFU;
    }
    char name[64];
    (void)snprintf(name, sizeof name, "%s: %s", format->name, part);
    expect_words(edges, name, is, wanted, DEPTH_TEXELS * format->words,
                 format->words == 1U ? 1U : 0U);
}

static void depth_texel(const struct depth_format *format, uint32_t *texel, float depth,
                        uint32_t stencil) {
    if (format->words == 1U) {
        // 24 bits of a half round up and of a quarter too.
        texel[0] = (uint32_t)((depth * 16777215.0F) + 0.5F) | (stencil << 24U);
    } else {
        texel[0] = bits_of(depth);
        texel[1] = stencil;
    }
}

// Clears a depth texture and draws a quad into it, then reads it through staging textures of the
// typed and of the typeless format.
static void depth_drawn(struct edges *edges, const struct depth_format *format,
                        ID3D11Buffer *vertices) {
    static uint32_t wanted[DEPTH_TEXELS * 2U];
    for (size_t at = 0U; at < DEPTH_TEXELS; at++) {
        const size_t x = at % DEPTH_WIDTH;
        const size_t y = at / DEPTH_WIDTH;
        const bool quad = (x >= 4U && x < 12U && y >= 2U && y < 10U) != 0;
        depth_texel(format, &wanted[at * format->words], quad ? 0.25F : 0.5F, quad ? 9U : 7U);
    }
    ID3D11Texture2D *depth = make_depth_texture(edges, format->typed, D3D11_USAGE_DEFAULT, NULL);
    ID3D11Texture2D *typed = make_depth_texture(edges, format->typed, D3D11_USAGE_STAGING, NULL);
    ID3D11Texture2D *typeless =
        make_depth_texture(edges, format->typeless, D3D11_USAGE_STAGING, NULL);
    ID3D11DepthStencilView *view = NULL;
    if (depth != NULL && typed != NULL && typeless != NULL &&
        succeeded(edges, "ID3D11Device::CreateDepthStencilView",
                  ID3D11Device_CreateDepthStencilView(edges->gpu.device, (ID3D11Resource *)depth,
                                                      NULL, &view))) {
        ID3D11DeviceContext *context = edges->gpu.context;
        ID3D11DeviceContext_ClearDepthStencilView(
            context, view, (UINT)D3D11_CLEAR_DEPTH | (UINT)D3D11_CLEAR_STENCIL, 0.5F, 7U);
        ID3D11DeviceContext_OMSetRenderTargets(context, 0U, NULL, view);
        draw_quad(context, vertices);
        ID3D11DeviceContext_CopyResource(context, (ID3D11Resource *)typed, (ID3D11Resource *)depth);
        expect_depth(edges, "a copy", typed, format, wanted);
        ID3D11DeviceContext_CopyResource(context, (ID3D11Resource *)typeless,
                                         (ID3D11Resource *)depth);
        expect_depth(edges, "a copy to the typeless format", typeless, format, wanted);
        ID3D11DeviceContext_OMSetRenderTargets(context, 0U, NULL, NULL);
    }
    PP_QUADS_RELEASE(view);
    PP_QUADS_RELEASE(typeless);
    PP_QUADS_RELEASE(typed);
    PP_QUADS_RELEASE(depth);
}

// A staging texture with first data, read back, copied into a depth texture and out again.
static void depth_first_data(struct edges *edges, const struct depth_format *format) {
    static uint32_t wanted[DEPTH_TEXELS * 2U];
    for (size_t at = 0U; at < DEPTH_TEXELS; at++) {
        depth_texel(format, &wanted[at * format->words], (float)(at + 1U) / 256.0F,
                    (uint32_t)(at & 0xFFU));
    }
    const D3D11_SUBRESOURCE_DATA initial = {
        wanted,
        DEPTH_WIDTH * format->words * (UINT)sizeof wanted[0],
        0U,
    };
    ID3D11Texture2D *filled =
        make_depth_texture(edges, format->typed, D3D11_USAGE_STAGING, &initial);
    ID3D11Texture2D *depth = make_depth_texture(edges, format->typed, D3D11_USAGE_DEFAULT, NULL);
    ID3D11Texture2D *back = make_depth_texture(edges, format->typed, D3D11_USAGE_STAGING, NULL);
    if (filled != NULL && depth != NULL && back != NULL) {
        expect_depth(edges, "first data", filled, format, wanted);
        ID3D11DeviceContext_CopyResource(edges->gpu.context, (ID3D11Resource *)depth,
                                         (ID3D11Resource *)filled);
        ID3D11DeviceContext_CopyResource(edges->gpu.context, (ID3D11Resource *)back,
                                         (ID3D11Resource *)depth);
        expect_depth(edges, "into a depth texture and out", back, format, wanted);
    }
    PP_QUADS_RELEASE(back);
    PP_QUADS_RELEASE(depth);
    PP_QUADS_RELEASE(filled);
}

// A state that writes the depth and the stencil 9 wherever its test passes.
static ID3D11DepthStencilState *make_depth_state(struct edges *edges, D3D11_COMPARISON_FUNC test,
                                                 bool stencil) {
    const D3D11_DEPTH_STENCILOP_DESC face = {
        D3D11_STENCIL_OP_KEEP,
        D3D11_STENCIL_OP_KEEP,
        D3D11_STENCIL_OP_REPLACE,
        D3D11_COMPARISON_ALWAYS,
    };
    const D3D11_DEPTH_STENCIL_DESC description = {
        .DepthEnable = TRUE,
        .DepthWriteMask = D3D11_DEPTH_WRITE_MASK_ALL,
        .DepthFunc = test,
        .StencilEnable = stencil ? TRUE : FALSE,
        .StencilReadMask = 0xFFU,
        .StencilWriteMask = 0xFFU,
        .FrontFace = face,
        .BackFace = face,
    };
    ID3D11DepthStencilState *state = NULL;
    (void)succeeded(edges, "ID3D11Device::CreateDepthStencilState",
                    ID3D11Device_CreateDepthStencilState(edges->gpu.device, &description, &state));
    return state;
}

static void depth_staging(struct edges *edges) {
    ID3D11DepthStencilState *state = make_depth_state(edges, D3D11_COMPARISON_ALWAYS, true);
    ID3D11Buffer *vertices = NULL;
    if (state != NULL && make_quad_objects(edges)) {
        const struct pp_quads_rect place = {4.0F, 2.0F, 12.0F, 10.0F};
        vertices = make_quad(edges, DEPTH_WIDTH, DEPTH_HEIGHT, place, 0.25F, white);
        for (unsigned index = 0U; index < 2U; index++) {
            bind_quads(edges, edges->gpu.context, DEPTH_WIDTH, DEPTH_HEIGHT);
            ID3D11DeviceContext_OMSetDepthStencilState(edges->gpu.context, state, 9U);
            depth_drawn(edges, &depth_formats[index], vertices);
            depth_first_data(edges, &depth_formats[index]);
        }
    }
    PP_QUADS_RELEASE(vertices);
    PP_QUADS_RELEASE(state);
}

// ---- constants-offset -----------------------------------------------------------------------

#define CONSTANTS 128U
#define DISPATCHES 5U

static const char constants_hlsl[] =
    "cbuffer values : register(b0) {\n"
    "    float4 value[16];\n"
    "};\n"
    "RWStructuredBuffer<float4> result : register(u0);\n"
    "[numthreads(1, 1, 1)]\n"
    "void cs_first() {\n"
    "    result[0] = value[0];\n"
    "}\n"
    "struct shaded {\n"
    "    float4 position : SV_POSITION;\n"
    "    float2 texture_at : TEXCOORD0;\n"
    "    float4 color : COLOR0;\n"
    "};\n"
    // The second value of the first constant moves the quad by that many pixels of 48.
    "shaded vs_moved(float3 position : POSITION, float2 texture_at : TEXCOORD0,\n"
    "                float4 color : COLOR0) {\n"
    "    shaded result;\n"
    "    result.position = float4(position.x + value[0].y / 24.0, position.yz, 1.0);\n"
    "    result.texture_at = texture_at;\n"
    "    result.color = color;\n"
    "    return result;\n"
    "}\n"
    "float4 ps_constant(shaded input) : SV_TARGET {\n"
    "    return float4(value[0].x / 255.0, 200.0 / 255.0, 30.0 / 255.0, 1.0);\n"
    "}\n";

// A constant buffer whose constant i holds 4 i and i.
static ID3D11Buffer *make_constants(struct edges *edges) {
    float values[CONSTANTS][4];
    memset(values, 0, sizeof values);
    for (unsigned index = 0U; index < CONSTANTS; index++) {
        values[index][0] = (float)(4U * index);
        values[index][1] = (float)index;
    }
    return pp_quads_buffer(edges->run, &edges->gpu, D3D11_USAGE_DEFAULT, D3D11_BIND_CONSTANT_BUFFER,
                           sizeof values, values);
}

// What CSGetConstantBuffers1 says about the first slot.
static void expect_range(struct edges *edges, ID3D11DeviceContext1 *context, const char *part) {
    ID3D11Buffer *buffer = NULL;
    UINT range[2] = {77U, 77U};
    const UINT wanted[2] = {0U, 4096U};
    ID3D11DeviceContext1_CSGetConstantBuffers1(context, 0U, 1U, &buffer, &range[0], &range[1]);
    expect_words(edges, part, range, wanted, 2U, 0U);
    PP_QUADS_RELEASE(buffer);
}

// Binds the buffer for compute shaders in one of five ways, one before each dispatch.
static void bind_constants(struct edges *edges, ID3D11DeviceContext1 *context, unsigned way,
                           ID3D11Buffer *buffer) {
    const UINT sixteen = 16U;
    // Way 0 binds from constant 16, way 2 from 32 and way 4 from 48.
    const UINT first = 16U + (8U * way);
    if (way == 1U) {
        ID3D11DeviceContext1_CSSetConstantBuffers(context, 0U, 1U, &buffer);
        expect_range(edges, context, "the range after a plain call");
    } else if (way == 3U) {
        ID3D11DeviceContext1_CSSetConstantBuffers1(context, 0U, 1U, &buffer, NULL, NULL);
        expect_range(edges, context, "the range after a call without lists");
    } else {
        ID3D11DeviceContext1_CSSetConstantBuffers1(context, 0U, 1U, &buffer, &first, &sixteen);
    }
}

// Five dispatches that each write the first constant they see into an element of their own.
static void constants_compute(struct edges *edges, ID3D11DeviceContext1 *context,
                              ID3D11Buffer *constants) {
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = DISPATCHES * 16U,
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_UNORDERED_ACCESS,
        .MiscFlags = D3D11_RESOURCE_MISC_BUFFER_STRUCTURED,
        .StructureByteStride = 16U,
    };
    ID3D11Buffer *results = NULL;
    ID3D11ComputeShader *shader = NULL;
    ID3D11UnorderedAccessView *views[DISPATCHES] = {NULL};
    ID3D10Blob *code =
        pp_quads_compile(edges->run, &edges->gpu, constants_hlsl, "cs_first", "cs_5_0");
    bool ready =
        (code != NULL &&
         succeeded(
             edges, "ID3D11Device::CreateComputeShader",
             ID3D11Device_CreateComputeShader(edges->gpu.device, ID3D10Blob_GetBufferPointer(code),
                                              ID3D10Blob_GetBufferSize(code), NULL, &shader)) &&
         succeeded(edges, "ID3D11Device::CreateBuffer (results)",
                   ID3D11Device_CreateBuffer(edges->gpu.device, &description, NULL, &results))) !=
        0;
    for (unsigned index = 0U; ready && index < DISPATCHES; index++) {
        const D3D11_UNORDERED_ACCESS_VIEW_DESC view = {
            .Format = DXGI_FORMAT_UNKNOWN,
            .ViewDimension = D3D11_UAV_DIMENSION_BUFFER,
            .Buffer = {.FirstElement = index, .NumElements = 1U},
        };
        ready = succeeded(edges, "ID3D11Device::CreateUnorderedAccessView",
                          ID3D11Device_CreateUnorderedAccessView(
                              edges->gpu.device, (ID3D11Resource *)results, &view, &views[index]));
    }
    if (ready) {
        ID3D11DeviceContext1_CSSetShader(context, shader, NULL, 0U);
        for (unsigned index = 0U; index < DISPATCHES; index++) {
            ID3D11DeviceContext1_CSSetUnorderedAccessViews(context, 0U, 1U, &views[index], NULL);
            bind_constants(edges, context, index, constants);
            ID3D11DeviceContext1_Dispatch(context, 1U, 1U, 1U);
        }
        D3D11_BUFFER_DESC read = description;
        read.Usage = D3D11_USAGE_STAGING;
        read.BindFlags = 0U;
        read.MiscFlags = 0U;
        read.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        ID3D11Buffer *staging = NULL;
        D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
        if (succeeded(edges, "ID3D11Device::CreateBuffer (staging)",
                      ID3D11Device_CreateBuffer(edges->gpu.device, &read, NULL, &staging))) {
            ID3D11DeviceContext1_CopyResource(context, (ID3D11Resource *)staging,
                                              (ID3D11Resource *)results);
            if (map_read(edges, (ID3D11Resource *)staging, 0U, &mapped)) {
                static const float firsts[DISPATCHES] = {64.0F, 0.0F, 128.0F, 0.0F, 192.0F};
                uint32_t is[DISPATCHES];
                uint32_t wanted[DISPATCHES];
                for (size_t index = 0U; index < DISPATCHES; index++) {
                    memcpy(&is[index], (const uint8_t *)mapped.pData + (index * 16U), 4U);
                    wanted[index] = bits_of(firsts[index]);
                }
                expect_words(edges, "compute", is, wanted, DISPATCHES, 0U);
                ID3D11DeviceContext1_Unmap(context, (ID3D11Resource *)staging, 0U);
            }
        }
        PP_QUADS_RELEASE(staging);
    }
    for (unsigned index = 0U; index < DISPATCHES; index++) {
        PP_QUADS_RELEASE(views[index]);
    }
    PP_QUADS_RELEASE(results);
    PP_QUADS_RELEASE(shader);
    PP_QUADS_RELEASE(code);
}

#define CONSTANT_DRAWS 5U

// Five quads in one pass. Each row says whether the vertex and the pixel stage have the buffer
// with the offset of 16 constants, which moves the quad by 16 pixels and gives it red 64.
static void constants_draws(struct edges *edges, ID3D11DeviceContext1 *context,
                            ID3D11Buffer *constants) {
    static const bool offsets[CONSTANT_DRAWS][2] = {
        {false, false}, {true, true}, {false, false}, {true, false}, {false, true},
    };
    const UINT first = 16U;
    const UINT count = 16U;
    ID3D11Buffer *quads[CONSTANT_DRAWS] = {NULL};
    struct painted wanted[CONSTANT_DRAWS];
    for (unsigned index = 0U; index < CONSTANT_DRAWS; index++) {
        const float top = 2.0F + (9.0F * (float)index);
        const struct pp_quads_rect place = {4.0F, top, 12.0F, top + 6.0F};
        const float moved = offsets[index][0] ? 16.0F : 0.0F;
        quads[index] = make_quad(edges, SIDE, SIDE, place, 0.0F, white);
        wanted[index] = (struct painted){
            {place.left + moved, place.top, place.right + moved, place.bottom},
            {offsets[index][1] ? 64U : 0U, 200U, 30U, 255U},
        };
    }
    for (unsigned index = 0U; index < CONSTANT_DRAWS; index++) {
        if (offsets[index][0]) {
            ID3D11DeviceContext1_VSSetConstantBuffers1(context, 0U, 1U, &constants, &first, &count);
        } else {
            ID3D11DeviceContext1_VSSetConstantBuffers(context, 0U, 1U, &constants);
        }
        if (offsets[index][1]) {
            ID3D11DeviceContext1_PSSetConstantBuffers1(context, 0U, 1U, &constants, &first, &count);
        } else {
            ID3D11DeviceContext1_PSSetConstantBuffers(context, 0U, 1U, &constants);
        }
        draw_quad(edges->gpu.context, quads[index]);
    }
    ID3D11RenderTargetView *target = NULL;
    ID3D11Resource *texture = NULL;
    ID3D11DeviceContext1_OMGetRenderTargets(context, 1U, &target, NULL);
    ID3D11RenderTargetView_GetResource(target, &texture);
    expect_picture(edges, "draws", (ID3D11Texture2D *)texture, grey, wanted, CONSTANT_DRAWS);
    PP_QUADS_RELEASE(texture);
    PP_QUADS_RELEASE(target);
    for (unsigned index = 0U; index < CONSTANT_DRAWS; index++) {
        PP_QUADS_RELEASE(quads[index]);
    }
}

static void constants_offset(struct edges *edges) {
    struct pp_quads_texture target = {NULL, NULL, NULL};
    ID3D11DeviceContext1 *context = NULL;
    ID3D11VertexShader *moved = NULL;
    ID3D11PixelShader *constant = NULL;
    ID3D11Buffer *constants = NULL;
    if (start_target(edges, &target) &&
        succeeded(edges, "ID3D11DeviceContext1",
                  ID3D11DeviceContext_QueryInterface(edges->gpu.context, &IID_ID3D11DeviceContext1,
                                                     (void **)&context))) {
        constants = make_constants(edges);
        constants_compute(edges, context, constants);
        ID3D10Blob *code =
            pp_quads_compile(edges->run, &edges->gpu, constants_hlsl, "vs_moved", "vs_4_0");
        constant = pp_quads_pixel_shader(edges->run, &edges->gpu, constants_hlsl, "ps_constant");
        // The layout of the quads fits this shader too, whose inputs are the same.
        if (code != NULL && constant != NULL &&
            succeeded(edges, "ID3D11Device::CreateVertexShader",
                      ID3D11Device_CreateVertexShader(
                          edges->gpu.device, ID3D10Blob_GetBufferPointer(code),
                          ID3D10Blob_GetBufferSize(code), NULL, &moved))) {
            ID3D11DeviceContext1_VSSetShader(context, moved, NULL, 0U);
            ID3D11DeviceContext1_PSSetShader(context, constant, NULL, 0U);
            clear_target(edges->gpu.context, target.target, grey);
            constants_draws(edges, context, constants);
        }
        PP_QUADS_RELEASE(code);
    }
    PP_QUADS_RELEASE(constants);
    PP_QUADS_RELEASE(constant);
    PP_QUADS_RELEASE(moved);
    PP_QUADS_RELEASE(context);
    pp_quads_release_texture(&target);
}

// ---- slices-clear ---------------------------------------------------------------------------

#define VOLUME_SIDE 16U
#define VOLUME_SLICES 4U
#define SLICE_PIXELS ((size_t)VOLUME_SIDE * VOLUME_SIDE)
#define VOLUME_QUADS 3U

// A volume with a view of each of its slices and one of all, its quads, and what it should hold.
struct volume {
    ID3D11Texture3D *texture;
    ID3D11Texture3D *staging;
    ID3D11RenderTargetView *slice[VOLUME_SLICES];
    ID3D11RenderTargetView *all;
    ID3D11Buffer *quads[VOLUME_QUADS];
    uint32_t wanted[VOLUME_SLICES * SLICE_PIXELS];
};

static const struct painted volume_quads[VOLUME_QUADS] = {
    {{1.0F, 1.0F, 6.0F, 6.0F}, {255U, 255U, 255U, 255U}},
    {{8.0F, 8.0F, 14.0F, 14.0F}, {230U, 220U, 10U, 255U}},
    {{9.0F, 2.0F, 15.0F, 7.0F}, {20U, 210U, 220U, 255U}},
};

// Clears the view, and fills the slices of the expected volume from first for count of them.
static void clear_slices(struct edges *edges, struct volume *volume, ID3D11RenderTargetView *view,
                         unsigned first, unsigned count, struct pp_quads_color color) {
    clear_target(edges->gpu.context, view, color);
    for (size_t at = first * SLICE_PIXELS; at < (first + count) * SLICE_PIXELS; at++) {
        volume->wanted[at] = pack(color);
    }
}

// Draws one of the quads into the slice that is the target, and into the expected volume.
static void draw_into_slice(struct edges *edges, struct volume *volume, unsigned slice,
                            unsigned quad) {
    const struct pp_quads_rect place = volume_quads[quad].place;
    draw_quad(edges->gpu.context, volume->quads[quad]);
    for (size_t at = 0U; at < SLICE_PIXELS; at++) {
        const size_t line = at / VOLUME_SIDE;
        const float x = (float)(at % VOLUME_SIDE) + 0.5F;
        const float y = (float)line + 0.5F;
        if (x > place.left && x < place.right && y > place.top && y < place.bottom) {
            volume->wanted[(slice * SLICE_PIXELS) + at] = pack(volume_quads[quad].color);
        }
    }
}

static void bind_slice(struct edges *edges, const struct volume *volume, unsigned slice) {
    ID3D11DeviceContext_OMSetRenderTargets(edges->gpu.context, 1U, &volume->slice[slice], NULL);
}

static void expect_volume(struct edges *edges, const struct volume *volume, const char *part) {
    static uint32_t is[VOLUME_SLICES * SLICE_PIXELS];
    memset(is, 0, sizeof is);
    ID3D11DeviceContext_CopyResource(edges->gpu.context, (ID3D11Resource *)volume->staging,
                                     (ID3D11Resource *)volume->texture);
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (!map_read(edges, (ID3D11Resource *)volume->staging, 0U, &mapped)) {
        return;
    }
    for (size_t slice = 0U; slice < VOLUME_SLICES; slice++) {
        const D3D11_MAPPED_SUBRESOURCE one = {
            (uint8_t *)mapped.pData + (slice * mapped.DepthPitch),
            mapped.RowPitch,
            0U,
        };
        take_rows(&is[slice * SLICE_PIXELS], &one, (size_t)VOLUME_SIDE * sizeof is[0], VOLUME_SIDE);
    }
    ID3D11DeviceContext_Unmap(edges->gpu.context, (ID3D11Resource *)volume->staging, 0U);
    expect_words(edges, part, is, volume->wanted, VOLUME_SLICES * SLICE_PIXELS, 0U);
}

static bool make_volume(struct edges *edges, struct volume *volume) {
    D3D11_TEXTURE3D_DESC description = {
        .Width = VOLUME_SIDE,
        .Height = VOLUME_SIDE,
        .Depth = VOLUME_SLICES,
        .MipLevels = 1U,
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_RENDER_TARGET,
    };
    bool ready = succeeded(
        edges, "ID3D11Device::CreateTexture3D",
        ID3D11Device_CreateTexture3D(edges->gpu.device, &description, NULL, &volume->texture));
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ready = (ready && succeeded(edges, "ID3D11Device::CreateTexture3D (staging)",
                                ID3D11Device_CreateTexture3D(edges->gpu.device, &description, NULL,
                                                             &volume->staging))) != 0;
    ready = (ready && succeeded(edges, "ID3D11Device::CreateRenderTargetView (volume)",
                                ID3D11Device_CreateRenderTargetView(
                                    edges->gpu.device, (ID3D11Resource *)volume->texture, NULL,
                                    &volume->all))) != 0;
    for (unsigned slice = 0U; ready && slice < VOLUME_SLICES; slice++) {
        const D3D11_RENDER_TARGET_VIEW_DESC view = {
            .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
            .ViewDimension = D3D11_RTV_DIMENSION_TEXTURE3D,
            .Texture3D = {.MipSlice = 0U, .FirstWSlice = slice, .WSize = 1U},
        };
        ready = succeeded(edges, "ID3D11Device::CreateRenderTargetView (slice)",
                          ID3D11Device_CreateRenderTargetView(edges->gpu.device,
                                                              (ID3D11Resource *)volume->texture,
                                                              &view, &volume->slice[slice]));
    }
    for (unsigned quad = 0U; ready && quad < VOLUME_QUADS; quad++) {
        volume->quads[quad] = make_quad(edges, VOLUME_SIDE, VOLUME_SIDE, volume_quads[quad].place,
                                        0.0F, volume_quads[quad].color);
        ready = volume->quads[quad] != NULL;
    }
    return ready;
}

static void release_volume(struct volume *volume) {
    for (unsigned quad = 0U; quad < VOLUME_QUADS; quad++) {
        PP_QUADS_RELEASE(volume->quads[quad]);
    }
    for (unsigned slice = 0U; slice < VOLUME_SLICES; slice++) {
        PP_QUADS_RELEASE(volume->slice[slice]);
    }
    PP_QUADS_RELEASE(volume->all);
    PP_QUADS_RELEASE(volume->staging);
    PP_QUADS_RELEASE(volume->texture);
}

static void clear_and_draw(struct edges *edges, struct volume *volume) {
    const struct pp_quads_color colors[VOLUME_SLICES] = {red, green, blue, yellow};
    clear_slices(edges, volume, volume->all, 0U, VOLUME_SLICES, grey);
    expect_volume(edges, volume, "a clear of all slices");
    for (unsigned slice = 0U; slice < VOLUME_SLICES; slice++) {
        clear_slices(edges, volume, volume->slice[slice], slice, 1U, colors[slice]);
    }
    expect_volume(edges, volume, "a clear of each slice");
    clear_slices(edges, volume, volume->all, 0U, VOLUME_SLICES, grey);
    bind_slice(edges, volume, 0U);
    draw_into_slice(edges, volume, 0U, 0U);
    clear_slices(edges, volume, volume->slice[3], 3U, 1U, red);
    draw_into_slice(edges, volume, 0U, 1U);
    expect_volume(edges, volume, "a clear of slice 3 between two draws into slice 0");
    bind_slice(edges, volume, 1U);
    clear_slices(edges, volume, volume->slice[2], 2U, 1U, blue);
    draw_into_slice(edges, volume, 1U, 2U);
    expect_volume(edges, volume, "a clear of slice 2 while slice 1 is the target");
    clear_slices(edges, volume, volume->slice[1], 1U, 1U, green);
    bind_slice(edges, volume, 2U);
    draw_into_slice(edges, volume, 2U, 0U);
    expect_volume(edges, volume, "a clear of slice 1 before a draw into slice 2");
    for (unsigned slice = 0U; slice < VOLUME_SLICES; slice++) {
        bind_slice(edges, volume, slice);
        clear_slices(edges, volume, volume->slice[slice], slice, 1U, colors[slice]);
        draw_into_slice(edges, volume, slice, slice % VOLUME_QUADS);
    }
    expect_volume(edges, volume, "a clear and a draw, slice by slice");
}

static void slices_clear(struct edges *edges) {
    static struct volume volume;
    memset(&volume, 0, sizeof volume);
    if (make_quad_objects(edges) && make_volume(edges, &volume)) {
        bind_quads(edges, edges->gpu.context, VOLUME_SIDE, VOLUME_SIDE);
        clear_and_draw(edges, &volume);
    }
    release_volume(&volume);
}

// ---- read-only ------------------------------------------------------------------------------

#define TARGET_SIDE 16U
#define TARGET_PIXELS ((size_t)TARGET_SIDE * TARGET_SIDE)

// A color target and a depth texture with a view for each combination of the read-only flags,
// which are the numbers 0 to 3.
struct bound_depth {
    struct pp_quads_texture color;
    ID3D11Texture2D *depth;
    ID3D11DepthStencilView *view[4];
    DXGI_FORMAT format;
};

static void release_bound_depth(struct bound_depth *bound) {
    for (unsigned flags = 0U; flags < 4U; flags++) {
        PP_QUADS_RELEASE(bound->view[flags]);
    }
    PP_QUADS_RELEASE(bound->depth);
    pp_quads_release_texture(&bound->color);
}

// The color target and the depth texture, which has no view yet.
static bool make_bound_textures(struct edges *edges, DXGI_FORMAT format,
                                struct bound_depth *bound) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = TARGET_SIDE,
        .Height = TARGET_SIDE,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = format,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_DEPTH_STENCIL,
    };
    return (pp_quads_target(edges->run, &edges->gpu, TARGET_SIDE, TARGET_SIDE,
                            DXGI_FORMAT_R8G8B8A8_UNORM, &bound->color) &&
            succeeded(edges, "ID3D11Device::CreateTexture2D (depth)",
                      ID3D11Device_CreateTexture2D(edges->gpu.device, &description, NULL,
                                                   &bound->depth))) != 0;
}

// With stencil, D24S8 and all four views; without, D32_FLOAT and the views for flags 0 and 1.
static bool make_bound_depth(struct edges *edges, bool stencil, struct bound_depth *bound) {
    bound->format = stencil ? DXGI_FORMAT_D24_UNORM_S8_UINT : DXGI_FORMAT_D32_FLOAT;
    bool ready = make_bound_textures(
        edges, stencil ? DXGI_FORMAT_R24G8_TYPELESS : DXGI_FORMAT_R32_TYPELESS, bound);
    for (unsigned flags = 0U; ready && flags < (stencil ? 4U : 2U); flags++) {
        const D3D11_DEPTH_STENCIL_VIEW_DESC view = {
            .Format = bound->format,
            .ViewDimension = D3D11_DSV_DIMENSION_TEXTURE2D,
            .Flags = flags,
        };
        ready = succeeded(edges, "ID3D11Device::CreateDepthStencilView",
                          ID3D11Device_CreateDepthStencilView(edges->gpu.device,
                                                              (ID3D11Resource *)bound->depth, &view,
                                                              &bound->view[flags]));
    }
    return ready;
}

// Clears the color, the depth to 0.75 and the stencil to 5 through the writable view.
static void clear_bound(struct edges *edges, const struct bound_depth *bound) {
    const UINT flags = bound->format == DXGI_FORMAT_D32_FLOAT
                           ? (UINT)D3D11_CLEAR_DEPTH
                           : (UINT)D3D11_CLEAR_DEPTH | (UINT)D3D11_CLEAR_STENCIL;
    clear_target(edges->gpu.context, bound->color.target, grey);
    ID3D11DeviceContext_ClearDepthStencilView(edges->gpu.context, bound->view[0], flags, 0.75F, 5U);
}

static void bind_bound(struct edges *edges, const struct bound_depth *bound, unsigned flags) {
    ID3D11DeviceContext_OMSetRenderTargets(edges->gpu.context, 1U, &bound->color.target,
                                           bound->view[flags]);
}

// What one band of columns, from left to right of the target, should hold.
struct band {
    unsigned right;
    bool drawn;
    float depth;
    uint32_t stencil;
};

// Compares the color and the depth texture with bands that cover the width.
static void expect_bands(struct edges *edges, const char *part, const struct bound_depth *bound,
                         const struct band *bands) {
    static uint32_t is[TARGET_PIXELS];
    static uint32_t wanted[TARGET_PIXELS];
    static struct painted rects[4];
    const bool stencil = bound->format != DXGI_FORMAT_D32_FLOAT;
    size_t count = 0U;
    unsigned left = 0U;
    for (unsigned index = 0U; left < TARGET_SIDE; index++) {
        const struct band band = bands[index];
        if (band.drawn) {
            rects[count] =
                (struct painted){{(float)left, 0.0F, (float)band.right, (float)TARGET_SIDE}, white};
            count++;
        }
        for (size_t at = 0U; at < TARGET_PIXELS; at++) {
            const size_t x = at % TARGET_SIDE;
            if (x >= left && x < band.right) {
                wanted[at] =
                    stencil ? (uint32_t)((band.depth * 16777215.0F) + 0.5F) | (band.stencil << 24U)
                            : bits_of(band.depth);
            }
        }
        left = band.right;
    }
    expect_picture(edges, part, bound->color.texture, grey, rects, count);
    read_texture(edges, bound->depth, sizeof is[0], is);
    // A depth of 24 bits may be rounded either way.
    expect_words(edges, part, is, wanted, TARGET_PIXELS, stencil ? 1U : 0U);
}

enum quad_of_band {
    QUAD_ALL,
    QUAD_LEFT,
    QUAD_MIDDLE,
    QUAD_RIGHT,
    QUAD_RIGHT_HALF,
    QUAD_BEHIND,
    QUADS,
};

// The objects of the step read-only: the quads and the states.
struct read_only_objects {
    ID3D11Buffer *quads[QUADS];
    ID3D11DepthStencilState *always;
    ID3D11DepthStencilState *less;
};

static bool make_read_only_objects(struct edges *edges, struct read_only_objects *objects) {
    static const struct {
        float left;
        float right;
        float z;
    } places[QUADS] = {
        {0.0F, 16.0F, 0.25F},  {0.0F, 5.0F, 0.25F},  {5.0F, 11.0F, 0.25F},
        {11.0F, 16.0F, 0.25F}, {8.0F, 16.0F, 0.25F}, {0.0F, 8.0F, 0.9F},
    };
    bool ready = true;
    for (unsigned index = 0U; index < QUADS; index++) {
        const struct pp_quads_rect place = {places[index].left, 0.0F, places[index].right, 16.0F};
        objects->quads[index] =
            make_quad(edges, TARGET_SIDE, TARGET_SIDE, place, places[index].z, white);
        ready = (ready && objects->quads[index] != NULL) != 0;
    }
    objects->always = make_depth_state(edges, D3D11_COMPARISON_ALWAYS, true);
    objects->less = make_depth_state(edges, D3D11_COMPARISON_LESS, false);
    return (ready && objects->always != NULL && objects->less != NULL) != 0;
}

static void read_only_each(struct edges *edges, const struct read_only_objects *objects,
                           const struct bound_depth *bound) {
    static const char *const names[4] = {
        "writable",
        "read-only depth",
        "read-only stencil",
        "both read-only",
    };
    ID3D11DeviceContext_OMSetDepthStencilState(edges->gpu.context, objects->always, 9U);
    for (unsigned flags = 0U; flags < 4U; flags++) {
        const struct band all = {
            TARGET_SIDE,
            true,
            (flags & (unsigned)D3D11_DSV_READ_ONLY_DEPTH) != 0U ? 0.75F : 0.25F,
            (flags & (unsigned)D3D11_DSV_READ_ONLY_STENCIL) != 0U ? 5U : 9U,
        };
        clear_bound(edges, bound);
        bind_bound(edges, bound, flags);
        draw_quad(edges->gpu.context, objects->quads[QUAD_ALL]);
        expect_bands(edges, names[flags], bound, &all);
    }
}

// The same state for draws through a read-only view, a writable one and a read-only one again.
static void read_only_switched(struct edges *edges, const struct read_only_objects *objects,
                               const struct bound_depth *bound) {
    static const struct band bands[3] = {
        {5U, true, 0.75F, 5U},
        {11U, true, 0.25F, 9U},
        {16U, true, 0.75F, 5U},
    };
    clear_bound(edges, bound);
    ID3D11DeviceContext_OMSetDepthStencilState(edges->gpu.context, objects->always, 9U);
    bind_bound(edges, bound, 3U);
    draw_quad(edges->gpu.context, objects->quads[QUAD_LEFT]);
    bind_bound(edges, bound, 0U);
    draw_quad(edges->gpu.context, objects->quads[QUAD_MIDDLE]);
    bind_bound(edges, bound, 3U);
    draw_quad(edges->gpu.context, objects->quads[QUAD_RIGHT]);
    expect_bands(edges, "one view after the other", bound, bands);
}

// The default state writes the depth too, and a test goes on against a read-only view.
static void read_only_tested(struct edges *edges, const struct read_only_objects *objects,
                             const struct bound_depth *bound) {
    static const struct band defaults[2] = {{8U, true, 0.75F, 5U}, {16U, true, 0.25F, 5U}};
    static const struct band tested[2] = {{8U, false, 0.75F, 5U}, {16U, true, 0.75F, 5U}};
    clear_bound(edges, bound);
    ID3D11DeviceContext_OMSetDepthStencilState(edges->gpu.context, NULL, 0U);
    bind_bound(edges, bound, 1U);
    draw_quad(edges->gpu.context, objects->quads[QUAD_ALL]);
    bind_bound(edges, bound, 0U);
    draw_quad(edges->gpu.context, objects->quads[QUAD_RIGHT_HALF]);
    expect_bands(edges, "the default state", bound, defaults);
    clear_bound(edges, bound);
    ID3D11DeviceContext_OMSetDepthStencilState(edges->gpu.context, objects->less, 0U);
    bind_bound(edges, bound, 1U);
    draw_quad(edges->gpu.context, objects->quads[QUAD_BEHIND]);
    draw_quad(edges->gpu.context, objects->quads[QUAD_RIGHT_HALF]);
    expect_bands(edges, "the depth test", bound, tested);
}

// Fills the stack below the caller with ones. A value that the next call forgets to set is then not
// zero by luck.
static __attribute__((noinline)) void fill_stack(void) {
    volatile uint8_t ones[16384];
    for (size_t at = 0U; at < sizeof ones; at++) {
        ones[at] = 0xFFU;
    }
}

// A view that is made without a description shows the whole texture and is not read-only. Most
// games make theirs so.
static void read_only_undescribed(struct edges *edges, const struct read_only_objects *objects) {
    static const char part[] = "a view without a description";
    static const struct band written = {TARGET_SIDE, true, 0.25F, 9U};
    struct bound_depth bound = {
        {NULL, NULL, NULL},
        NULL,
        {NULL},
        DXGI_FORMAT_D24_UNORM_S8_UINT,
    };
    if (make_bound_textures(edges, bound.format, &bound)) {
        fill_stack();
        const HRESULT result = ID3D11Device_CreateDepthStencilView(
            edges->gpu.device, (ID3D11Resource *)bound.depth, NULL, &bound.view[0]);
        if (succeeded(edges, "ID3D11Device::CreateDepthStencilView", result)) {
            D3D11_DEPTH_STENCIL_VIEW_DESC is;
            ID3D11DepthStencilView_GetDesc(bound.view[0], &is);
            if (is.Flags != 0U) {
                wrong(edges, part, "it says that it is read-only");
            }
            clear_bound(edges, &bound);
            ID3D11DeviceContext_OMSetDepthStencilState(edges->gpu.context, objects->always, 9U);
            bind_bound(edges, &bound, 0U);
            draw_quad(edges->gpu.context, objects->quads[QUAD_ALL]);
            expect_bands(edges, part, &bound, &written);
        }
    }
    release_bound_depth(&bound);
}

static void read_only(struct edges *edges) {
    struct read_only_objects objects = {{NULL}, NULL, NULL};
    struct bound_depth bound = {{NULL, NULL, NULL}, NULL, {NULL}, DXGI_FORMAT_UNKNOWN};
    struct bound_depth wide = {{NULL, NULL, NULL}, NULL, {NULL}, DXGI_FORMAT_UNKNOWN};
    if (make_quad_objects(edges) && make_read_only_objects(edges, &objects) &&
        make_bound_depth(edges, true, &bound) && make_bound_depth(edges, false, &wide)) {
        bind_quads(edges, edges->gpu.context, TARGET_SIDE, TARGET_SIDE);
        read_only_each(edges, &objects, &bound);
        read_only_switched(edges, &objects, &bound);
        read_only_tested(edges, &objects, &bound);
        static const struct band kept = {16U, true, 0.75F, 0U};
        clear_bound(edges, &wide);
        ID3D11DeviceContext_OMSetDepthStencilState(edges->gpu.context, objects.always, 9U);
        bind_bound(edges, &wide, 1U);
        draw_quad(edges->gpu.context, objects.quads[QUAD_ALL]);
        expect_bands(edges, "D32_FLOAT, read-only depth", &wide, &kept);
        read_only_undescribed(edges, &objects);
    }
    release_bound_depth(&wide);
    release_bound_depth(&bound);
    for (unsigned index = 0U; index < QUADS; index++) {
        PP_QUADS_RELEASE(objects.quads[index]);
    }
    PP_QUADS_RELEASE(objects.less);
    PP_QUADS_RELEASE(objects.always);
}

// ---- texture1d ------------------------------------------------------------------------------

#define LINE_WIDTH 8U
#define LINE_PARTS 4U
// A pitch that no memory has, as a variable that was never set may hold.
#define NONSENSE_PITCH 0xCDCDCDCDU

// One kind of 1D texture: its usage, mip levels and array size.
struct line {
    const char *name;
    D3D11_USAGE usage;
    UINT levels;
    UINT slices;
};

static const struct line lines[] = {
    {"default", D3D11_USAGE_DEFAULT, 1U, 1U},       {"immutable", D3D11_USAGE_IMMUTABLE, 1U, 1U},
    {"dynamic", D3D11_USAGE_DYNAMIC, 1U, 1U},       {"staging", D3D11_USAGE_STAGING, 1U, 1U},
    {"mip levels", D3D11_USAGE_DEFAULT, 4U, 1U},    {"array", D3D11_USAGE_DEFAULT, 1U, 3U},
    {"staging array", D3D11_USAGE_STAGING, 1U, 3U},
};

// The CPU reads a staging texture and writes a dynamic one.
static UINT line_access(D3D11_USAGE usage) {
    if (usage == D3D11_USAGE_STAGING) {
        return D3D11_CPU_ACCESS_READ;
    }
    return usage == D3D11_USAGE_DYNAMIC ? (UINT)D3D11_CPU_ACCESS_WRITE : 0U;
}

static ID3D11Texture1D *make_line(struct edges *edges, const struct line *line, D3D11_USAGE usage,
                                  const D3D11_SUBRESOURCE_DATA *data) {
    const D3D11_TEXTURE1D_DESC description = {
        .Width = LINE_WIDTH,
        .MipLevels = line->levels,
        .ArraySize = line->slices,
        .Format = DXGI_FORMAT_R32_UINT,
        .Usage = usage,
        .BindFlags = usage == D3D11_USAGE_STAGING ? 0U : (UINT)D3D11_BIND_SHADER_RESOURCE,
        .CPUAccessFlags = line_access(usage),
    };
    ID3D11Texture1D *texture = NULL;
    (void)succeeded(edges, "ID3D11Device::CreateTexture1D",
                    ID3D11Device_CreateTexture1D(edges->gpu.device, &description, data, &texture));
    return texture;
}

// Compares every subresource of a staging 1D texture with words that start at 256 times its number.
static void expect_line(struct edges *edges, const struct line *line, const char *part,
                        ID3D11Texture1D *staging) {
    for (UINT sub = 0U; sub < line->levels * line->slices; sub++) {
        const unsigned width = LINE_WIDTH >> (sub % line->levels);
        uint32_t wanted[LINE_WIDTH];
        for (unsigned x = 0U; x < width; x++) {
            wanted[x] = (256U * sub) + x + 1U;
        }
        D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
        if (map_read(edges, (ID3D11Resource *)staging, sub, &mapped)) {
            expect_words(edges, part, (const uint32_t *)mapped.pData, wanted, width, 0U);
            ID3D11DeviceContext_Unmap(edges->gpu.context, (ID3D11Resource *)staging, sub);
        }
    }
}

// Makes the texture with first data whose pitches are pitch, and compares what it holds. A staging
// texture is compared in place and again after a copy through a default one.
static void check_line(struct edges *edges, const struct line *line, UINT pitch) {
    static uint32_t words[LINE_PARTS][LINE_WIDTH];
    D3D11_SUBRESOURCE_DATA data[LINE_PARTS];
    for (UINT sub = 0U; sub < LINE_PARTS; sub++) {
        for (unsigned x = 0U; x < LINE_WIDTH; x++) {
            words[sub][x] = (256U * sub) + x + 1U;
        }
        data[sub] = (D3D11_SUBRESOURCE_DATA){words[sub], pitch, pitch};
    }
    char part[64];
    (void)snprintf(part, sizeof part, "%s, pitch 0x%X", line->name, (unsigned)pitch);
    ID3D11Texture1D *texture = make_line(edges, line, line->usage, data);
    ID3D11Texture1D *staging = make_line(edges, line, D3D11_USAGE_STAGING, NULL);
    ID3D11Texture1D *between = make_line(edges, line, D3D11_USAGE_DEFAULT, NULL);
    if (texture != NULL && staging != NULL && between != NULL) {
        if (line->usage == D3D11_USAGE_STAGING) {
            expect_line(edges, line, part, texture);
            ID3D11DeviceContext_CopyResource(edges->gpu.context, (ID3D11Resource *)between,
                                             (ID3D11Resource *)texture);
            ID3D11DeviceContext_CopyResource(edges->gpu.context, (ID3D11Resource *)staging,
                                             (ID3D11Resource *)between);
        } else {
            ID3D11DeviceContext_CopyResource(edges->gpu.context, (ID3D11Resource *)staging,
                                             (ID3D11Resource *)texture);
        }
        expect_line(edges, line, part, staging);
    }
    PP_QUADS_RELEASE(between);
    PP_QUADS_RELEASE(staging);
    PP_QUADS_RELEASE(texture);
}

// A dynamic 2D texture of one row of blocks, whose pitch means nothing either. A block format
// cannot be linear, so DXMT takes its first data in another way than that of other textures.
// Windows refuses a pitch of 0 for a 2D texture, so only the nonsense pitch is tried.
static void check_block_row(struct edges *edges) {
    static const uint32_t block[4] = {0x11223344U, 0x55667788U, 0x99AABBCCU, 0xDDEEFF00U};
    D3D11_TEXTURE2D_DESC description = {
        .Width = 4U,
        .Height = 4U,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_BC3_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DYNAMIC,
        .BindFlags = D3D11_BIND_SHADER_RESOURCE,
        .CPUAccessFlags = D3D11_CPU_ACCESS_WRITE,
    };
    const D3D11_SUBRESOURCE_DATA data = {block, NONSENSE_PITCH, 0U};
    ID3D11Texture2D *texture = NULL;
    ID3D11Texture2D *staging = NULL;
    bool made =
        succeeded(edges, "ID3D11Device::CreateTexture2D (blocks)",
                  ID3D11Device_CreateTexture2D(edges->gpu.device, &description, &data, &texture));
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    made = (made && succeeded(edges, "ID3D11Device::CreateTexture2D (blocks, staging)",
                              ID3D11Device_CreateTexture2D(edges->gpu.device, &description, NULL,
                                                           &staging))) != 0;
    if (made) {
        ID3D11DeviceContext_CopyResource(edges->gpu.context, (ID3D11Resource *)staging,
                                         (ID3D11Resource *)texture);
        D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
        if (map_read(edges, (ID3D11Resource *)staging, 0U, &mapped)) {
            expect_words(edges, "a row of blocks", (const uint32_t *)mapped.pData, block, 4U, 0U);
            ID3D11DeviceContext_Unmap(edges->gpu.context, (ID3D11Resource *)staging, 0U);
        }
    }
    PP_QUADS_RELEASE(staging);
    PP_QUADS_RELEASE(texture);
}

static void texture1d(struct edges *edges) {
    // The nonsense pitch comes last, because a layer that believes it may end the program.
    static const UINT pitches[2] = {0U, NONSENSE_PITCH};
    for (unsigned pitch = 0U; pitch < 2U; pitch++) {
        for (unsigned index = 0U; index < sizeof lines / sizeof lines[0]; index++) {
            check_line(edges, &lines[index], pitches[pitch]);
        }
    }
    check_block_row(edges);
}

// ---- padded ---------------------------------------------------------------------------------

#define WIDE_WIDTH 16384U
#define CUT_SIDE 256U
#define WIDE_BYTES ((size_t)WIDE_WIDTH * CUT_SIDE * 4U)
// What is left unmapped behind the wide picture, a page of any host.
#define GUARD_BYTES 0x10000U

// Makes a texture of the usage from the right edge of the wide picture and compares all of it.
static void check_cut(struct edges *edges, const char *part, D3D11_USAGE usage,
                      const uint32_t *wide) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = CUT_SIDE,
        .Height = CUT_SIDE,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = usage,
        .BindFlags = D3D11_BIND_SHADER_RESOURCE,
        .CPUAccessFlags = usage == D3D11_USAGE_DYNAMIC ? (UINT)D3D11_CPU_ACCESS_WRITE : 0U,
    };
    const D3D11_SUBRESOURCE_DATA data = {wide + (WIDE_WIDTH - CUT_SIDE), WIDE_WIDTH * 4U, 0U};
    static uint32_t is[(size_t)CUT_SIDE * CUT_SIDE];
    static uint32_t wanted[(size_t)CUT_SIDE * CUT_SIDE];
    for (size_t at = 0U; at < (size_t)CUT_SIDE * CUT_SIDE; at++) {
        wanted[at] =
            (uint32_t)(((at / CUT_SIDE) << 16U) | ((WIDE_WIDTH - CUT_SIDE) + (at % CUT_SIDE)));
    }
    ID3D11Texture2D *texture = NULL;
    if (succeeded(edges, "ID3D11Device::CreateTexture2D",
                  ID3D11Device_CreateTexture2D(edges->gpu.device, &description, &data, &texture))) {
        read_texture(edges, texture, sizeof is[0], is);
        expect_words(edges, part, is, wanted, (size_t)CUT_SIDE * CUT_SIDE, 0U);
    }
    PP_QUADS_RELEASE(texture);
}

// The picture that is cut out ends where the mapped memory ends, as a frame at the edge of a sheet
// of frames may, so that a read of a whole pitch for the last row faults.
static void padded(struct edges *edges) {
    uint8_t *memory = VirtualAlloc(NULL, WIDE_BYTES + GUARD_BYTES, MEM_RESERVE, PAGE_NOACCESS);
    if (memory == NULL || VirtualAlloc(memory, WIDE_BYTES, MEM_COMMIT, PAGE_READWRITE) == NULL) {
        wrong(edges, "memory", "VirtualAlloc failed");
    } else {
        uint32_t *wide = (uint32_t *)memory;
        for (size_t at = 0U; at < (size_t)WIDE_WIDTH * CUT_SIDE; at++) {
            wide[at] = (uint32_t)(((at / WIDE_WIDTH) << 16U) | (at % WIDE_WIDTH));
        }
        check_cut(edges, "default", D3D11_USAGE_DEFAULT, wide);
        check_cut(edges, "immutable", D3D11_USAGE_IMMUTABLE, wide);
        check_cut(edges, "dynamic", D3D11_USAGE_DYNAMIC, wide);
    }
    if (memory != NULL) {
        (void)VirtualFree(memory, 0U, MEM_RELEASE);
    }
}

// ---- shared ---------------------------------------------------------------------------------

// The objects that sample a shared texture into a plain target.
struct sampling {
    ID3D11PixelShader *shader;
    ID3D11SamplerState *nearest;
    ID3D11Buffer *whole;
    struct pp_quads_texture screen;
};

static bool make_sampling(struct edges *edges, struct sampling *sampling) {
    const D3D11_SAMPLER_DESC description = {
        .Filter = D3D11_FILTER_MIN_MAG_MIP_POINT,
        .AddressU = D3D11_TEXTURE_ADDRESS_CLAMP,
        .AddressV = D3D11_TEXTURE_ADDRESS_CLAMP,
        .AddressW = D3D11_TEXTURE_ADDRESS_CLAMP,
        .ComparisonFunc = D3D11_COMPARISON_NEVER,
        .MaxLOD = D3D11_FLOAT32_MAX,
    };
    sampling->shader =
        pp_quads_pixel_shader(edges->run, &edges->gpu, pp_quads_hlsl(), "ps_textured");
    sampling->whole =
        make_quad(edges, SIDE, SIDE, (struct pp_quads_rect){0.0F, 0.0F, 48.0F, 48.0F}, 0.0F, white);
    return (sampling->shader != NULL && sampling->whole != NULL &&
            succeeded(edges, "ID3D11Device::CreateSamplerState",
                      ID3D11Device_CreateSamplerState(edges->gpu.device, &description,
                                                      &sampling->nearest)) &&
            pp_quads_target(edges->run, &edges->gpu, SIDE, SIDE, DXGI_FORMAT_R8G8B8A8_UNORM,
                            &sampling->screen)) != 0;
}

// Takes or gives back a keyed mutex, if there is one. A timeout is a success code, so only S_OK
// counts.
static void hold(struct edges *edges, IDXGIKeyedMutex *mutex, bool take) {
    if (mutex == NULL) {
        return;
    }
    const HRESULT result = take ? IDXGIKeyedMutex_AcquireSync(mutex, 0U, LIMIT_MS)
                                : IDXGIKeyedMutex_ReleaseSync(mutex, 0U);
    if (result != S_OK) {
        char what[96];
        (void)snprintf(what, sizeof what, "%s gave HRESULT 0x%08lX",
                       take ? "AcquireSync" : "ReleaseSync", (unsigned long)result);
        wrong(edges, "the keyed mutex", what);
    }
}

// Samples the shared texture over the whole plain target and compares it with one color and a
// quad.
static void expect_sampled(struct edges *edges, const char *part, const struct sampling *sampling,
                           ID3D11ShaderResourceView *view, struct pp_quads_color background,
                           const struct painted *quad) {
    ID3D11DeviceContext *context = edges->gpu.context;
    ID3D11ShaderResourceView *none = NULL;
    ID3D11DeviceContext_OMSetRenderTargets(context, 1U, &sampling->screen.target, NULL);
    ID3D11DeviceContext_PSSetShader(context, sampling->shader, NULL, 0U);
    ID3D11DeviceContext_PSSetShaderResources(context, 0U, 1U, &view);
    ID3D11DeviceContext_PSSetSamplers(context, 0U, 1U, &sampling->nearest);
    draw_quad(context, sampling->whole);
    ID3D11DeviceContext_PSSetShaderResources(context, 0U, 1U, &none);
    expect_picture(edges, part, sampling->screen.texture, background, quad, quad != NULL ? 1U : 0U);
}

// A target that a shader can read and that asks to be shared in the way of the flags.
static D3D11_TEXTURE2D_DESC shared_description(UINT flags) {
    return (D3D11_TEXTURE2D_DESC){
        .Width = SIDE,
        .Height = SIDE,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = (UINT)D3D11_BIND_RENDER_TARGET | (UINT)D3D11_BIND_SHADER_RESOURCE,
        .MiscFlags = flags,
    };
}

// Makes a texture that asks to be shared, draws into it and samples it.
static void check_shared_texture(struct edges *edges, const struct sampling *sampling,
                                 const char *part, UINT flags, ID3D11Buffer *vertices,
                                 const struct painted *quad) {
    const D3D11_TEXTURE2D_DESC description = shared_description(flags);
    struct pp_quads_texture shared = {NULL, NULL, NULL};
    IDXGIKeyedMutex *mutex = NULL;
    if (pp_quads_create_texture(edges->run, &edges->gpu, &description, NULL, &shared) &&
        ((flags & (UINT)D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX) == 0U ||
         succeeded(edges, "IDXGIKeyedMutex",
                   ID3D11Texture2D_QueryInterface(shared.texture, &IID_IDXGIKeyedMutex,
                                                  (void **)&mutex)))) {
        hold(edges, mutex, true);
        ID3D11DeviceContext_OMSetRenderTargets(edges->gpu.context, 1U, &shared.target, NULL);
        ID3D11DeviceContext_PSSetShader(edges->gpu.context, edges->color_shader, NULL, 0U);
        clear_target(edges->gpu.context, shared.target, blue);
        draw_quad(edges->gpu.context, vertices);
        hold(edges, mutex, false);
        hold(edges, mutex, true);
        expect_sampled(edges, part, sampling, shared.view, blue, quad);
        hold(edges, mutex, false);
    }
    PP_QUADS_RELEASE(mutex);
    pp_quads_release_texture(&shared);
}

// A shared texture with first data, which is sampled without a draw into it.
static void check_shared_data(struct edges *edges, const struct sampling *sampling) {
    static uint32_t words[PIXELS];
    for (size_t at = 0U; at < PIXELS; at++) {
        words[at] = pack(yellow);
    }
    const D3D11_TEXTURE2D_DESC description = shared_description(D3D11_RESOURCE_MISC_SHARED);
    const D3D11_SUBRESOURCE_DATA data = {words, SIDE * PP_QUADS_PIXEL_BYTES, 0U};
    struct pp_quads_texture shared = {NULL, NULL, NULL};
    if (pp_quads_create_texture(edges->run, &edges->gpu, &description, &data, &shared)) {
        expect_sampled(edges, "first data", sampling, shared.view, yellow, NULL);
    }
    pp_quads_release_texture(&shared);
}

// A texture keeps its device alive, so a program may let go of the device first. What goes wrong
// there ends the program.
static void release_shared_last(struct edges *edges, UINT flags) {
    const D3D11_TEXTURE2D_DESC description = shared_description(flags);
    struct pp_quads_gpu gpu = {NULL, NULL, D3D_FEATURE_LEVEL_11_0};
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    if (pp_quads_create_device(edges->run, &gpu, edges->warp, 0U) &&
        pp_quads_create_texture(edges->run, &gpu, &description, NULL, &texture)) {
        clear_target(gpu.context, texture.target, blue);
    }
    pp_quads_release_device(&gpu);
    pp_quads_release_texture(&texture);
}

// A fence that asks to be shared, signaled by the GPU and waited for on the same device.
static void check_shared_fence(struct edges *edges) {
    ID3D11Device5 *device = NULL;
    ID3D11DeviceContext4 *context = NULL;
    ID3D11Fence *fence = NULL;
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (event != NULL &&
        succeeded(
            edges, "ID3D11Device5",
            ID3D11Device_QueryInterface(edges->gpu.device, &IID_ID3D11Device5, (void **)&device)) &&
        succeeded(edges, "ID3D11DeviceContext4",
                  ID3D11DeviceContext_QueryInterface(edges->gpu.context, &IID_ID3D11DeviceContext4,
                                                     (void **)&context)) &&
        succeeded(edges, "ID3D11Device5::CreateFence",
                  ID3D11Device5_CreateFence(device, 0U, D3D11_FENCE_FLAG_SHARED, &IID_ID3D11Fence,
                                            (void **)&fence)) &&
        succeeded(edges, "ID3D11DeviceContext4::Signal",
                  ID3D11DeviceContext4_Signal(context, fence, 7U)) &&
        succeeded(edges, "ID3D11Fence::SetEventOnCompletion",
                  ID3D11Fence_SetEventOnCompletion(fence, 7U, event))) {
        ID3D11DeviceContext4_Flush(context);
        if (WaitForSingleObject(event, LIMIT_MS) != WAIT_OBJECT_0 ||
            ID3D11Fence_GetCompletedValue(fence) < 7U) {
            wrong(edges, "a fence", "the fence did not reach its value within 5 seconds");
        }
    }
    PP_QUADS_RELEASE(fence);
    PP_QUADS_RELEASE(context);
    PP_QUADS_RELEASE(device);
    if (event != NULL) {
        (void)CloseHandle(event);
    }
}

static void shared(struct edges *edges) {
    static const struct painted quad = {{8.0F, 4.0F, 30.0F, 20.0F}, {200U, 30U, 20U, 255U}};
    static const struct {
        const char *name;
        UINT flags;
    } kinds[3] = {
        {"shared", D3D11_RESOURCE_MISC_SHARED},
        {"keyed mutex", D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX},
        {
            "keyed mutex with an NT handle",
            (UINT)D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX | (UINT)D3D11_RESOURCE_MISC_SHARED_NTHANDLE,
        },
    };
    struct sampling sampling = {NULL, NULL, NULL, {NULL, NULL, NULL}};
    ID3D11Buffer *vertices = NULL;
    if (make_quad_objects(edges) && make_sampling(edges, &sampling)) {
        vertices = make_quad(edges, SIDE, SIDE, quad.place, 0.0F, quad.color);
        bind_quads(edges, edges->gpu.context, SIDE, SIDE);
        for (unsigned index = 0U; index < 3U; index++) {
            check_shared_texture(edges, &sampling, kinds[index].name, kinds[index].flags, vertices,
                                 &quad);
        }
        check_shared_data(edges, &sampling);
        check_shared_fence(edges);
        release_shared_last(edges, D3D11_RESOURCE_MISC_SHARED);
        release_shared_last(edges, D3D11_RESOURCE_MISC_SHARED_KEYEDMUTEX);
    }
    PP_QUADS_RELEASE(vertices);
    PP_QUADS_RELEASE(sampling.whole);
    PP_QUADS_RELEASE(sampling.nearest);
    PP_QUADS_RELEASE(sampling.shader);
    pp_quads_release_texture(&sampling.screen);
}

// ---- set-event ------------------------------------------------------------------------------

// Asks for the event to be set when the work so far is done. The program calls nothing that would
// send the work, so the call itself must.
static bool enqueue(struct edges *edges, IDXGIDevice3 *device, HANDLE event) {
    return succeeded(edges, "IDXGIDevice3::EnqueueSetEvent",
                     IDXGIDevice3_EnqueueSetEvent(device, event));
}

static void expect_set(struct edges *edges, const char *part, HANDLE event) {
    if (WaitForSingleObject(event, LIMIT_MS) != WAIT_OBJECT_0) {
        wrong(edges, part, "the event was not set within 5 seconds");
    }
}

// A clear and a copy, then an event, twice before the first wait.
static void events_after_work(struct edges *edges, IDXGIDevice3 *device,
                              const struct pp_quads_texture *target, const HANDLE events[2]) {
    const struct pp_quads_color colors[2] = {green, yellow};
    ID3D11Texture2D *staging[2] = {NULL, NULL};
    bool set = true;
    for (unsigned index = 0U; index < 2U; index++) {
        staging[index] = make_staging(edges, D3D11_CPU_ACCESS_READ, NULL);
        set = (set && staging[index] != NULL) != 0;
    }
    for (unsigned index = 0U; set && index < 2U; index++) {
        clear_target(edges->gpu.context, target->target, colors[index]);
        ID3D11DeviceContext_CopyResource(edges->gpu.context, (ID3D11Resource *)staging[index],
                                         (ID3D11Resource *)target->texture);
        set = (ResetEvent(events[index]) != 0 && enqueue(edges, device, events[index])) != 0;
    }
    for (unsigned index = 0U; set && index < 2U; index++) {
        D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
        expect_set(edges, "after work", events[index]);
        if (map_read(edges, (ID3D11Resource *)staging[index], 0U, &mapped)) {
            expect_mapped(edges, "after work", &mapped, colors[index]);
            ID3D11DeviceContext_Unmap(edges->gpu.context, (ID3D11Resource *)staging[index], 0U);
        }
    }
    PP_QUADS_RELEASE(staging[1]);
    PP_QUADS_RELEASE(staging[0]);
}

static void set_event(struct edges *edges) {
    struct pp_quads_texture target = {NULL, NULL, NULL};
    IDXGIDevice3 *device = NULL;
    const HANDLE events[2] = {
        CreateEventW(NULL, TRUE, FALSE, NULL),
        CreateEventW(NULL, TRUE, FALSE, NULL),
    };
    if (events[0] != NULL && events[1] != NULL &&
        succeeded(
            edges, "IDXGIDevice3",
            ID3D11Device_QueryInterface(edges->gpu.device, &IID_IDXGIDevice3, (void **)&device)) &&
        pp_quads_target(edges->run, &edges->gpu, SIDE, SIDE, DXGI_FORMAT_R8G8B8A8_UNORM, &target)) {
        if (enqueue(edges, device, events[0])) {
            expect_set(edges, "with no work", events[0]);
        }
        events_after_work(edges, device, &target, events);
    }
    pp_quads_release_texture(&target);
    PP_QUADS_RELEASE(device);
    for (unsigned index = 0U; index < 2U; index++) {
        if (events[index] != NULL) {
            (void)CloseHandle(events[index]);
        }
    }
}

// ---- layout-only ----------------------------------------------------------------------------

#define PLACED_QUADS 4U
#define PLACED_VERTICES (PLACED_QUADS * PP_QUADS_STRIP_VERTICES)

static const char placed_hlsl[] =
    "struct shaded {\n"
    "    float4 position : SV_POSITION;\n"
    "    float2 texture_at : TEXCOORD0;\n"
    "    float4 color : COLOR0;\n"
    "};\n"
    "shaded vs_placed(float2 at : POSITION, float4 color : COLOR0) {\n"
    "    shaded result;\n"
    "    result.position = float4(at, 0.0, 1.0);\n"
    "    result.texture_at = float2(0.0, 0.0);\n"
    "    result.color = color;\n"
    "    return result;\n"
    "}\n";

// Two inputs of one vertex shader: each takes its places and its color from slots of its own.
struct source {
    ID3D11InputLayout *layout;
    ID3D11Buffer *places;
    ID3D11Buffer *color;
};

// The places of a source: quad i of row row is 8 pixels wide and tall in column i.
static void placed_quads(float places[PLACED_VERTICES][2], unsigned row) {
    for (unsigned vertex = 0U; vertex < PLACED_VERTICES; vertex++) {
        const unsigned quad = vertex / PP_QUADS_STRIP_VERTICES;
        const float x = (10.0F * (float)quad) + (vertex % 2U == 0U ? 2.0F : 10.0F);
        const float y = (12.0F * (float)row) + (vertex % 4U < 2U ? 4.0F : 12.0F);
        places[vertex][0] = (x / 24.0F) - 1.0F;
        places[vertex][1] = 1.0F - (y / 24.0F);
    }
}

static bool make_source(struct edges *edges, ID3D10Blob *code, unsigned row,
                        struct pp_quads_color color, struct source *source) {
    const D3D11_INPUT_ELEMENT_DESC elements[2] = {
        {"POSITION", 0U, DXGI_FORMAT_R32G32_FLOAT, 2U * row, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {
            "COLOR",
            0U,
            DXGI_FORMAT_R8G8B8A8_UNORM,
            (2U * row) + 1U,
            0U,
            D3D11_INPUT_PER_INSTANCE_DATA,
            1U,
        },
    };
    float places[PLACED_VERTICES][2];
    placed_quads(places, row);
    source->places = pp_quads_buffer(edges->run, &edges->gpu, D3D11_USAGE_DEFAULT,
                                     D3D11_BIND_VERTEX_BUFFER, sizeof places, places);
    source->color = pp_quads_buffer(edges->run, &edges->gpu, D3D11_USAGE_DEFAULT,
                                    D3D11_BIND_VERTEX_BUFFER, sizeof color, &color);
    return (source->places != NULL && source->color != NULL &&
            succeeded(edges, "ID3D11Device::CreateInputLayout",
                      ID3D11Device_CreateInputLayout(
                          edges->gpu.device, elements, 2U, ID3D10Blob_GetBufferPointer(code),
                          ID3D10Blob_GetBufferSize(code), &source->layout))) != 0;
}

// Binds both sources once, then draws quad 0 to 3, each with the layout of one source and then of
// the other.
static void draw_sources(struct edges *edges, const struct source sources[2]) {
    ID3D11DeviceContext *context = edges->gpu.context;
    ID3D11Buffer *const buffers[4] = {
        sources[0].places,
        sources[0].color,
        sources[1].places,
        sources[1].color,
    };
    const UINT strides[4] = {8U, 4U, 8U, 4U};
    const UINT offsets[4] = {0U, 0U, 0U, 0U};
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 4U, buffers, strides, offsets);
    for (unsigned quad = 0U; quad < PLACED_QUADS; quad++) {
        ID3D11DeviceContext_IASetInputLayout(context, sources[quad % 2U].layout);
        ID3D11DeviceContext_Draw(context, PP_QUADS_STRIP_VERTICES, quad * PP_QUADS_STRIP_VERTICES);
    }
}

static void layout_only(struct edges *edges) {
    struct pp_quads_texture target = {NULL, NULL, NULL};
    struct source sources[2] = {{NULL, NULL, NULL}, {NULL, NULL, NULL}};
    ID3D11VertexShader *shader = NULL;
    ID3D10Blob *code = NULL;
    if (start_target(edges, &target)) {
        code = pp_quads_compile(edges->run, &edges->gpu, placed_hlsl, "vs_placed", "vs_4_0");
    }
    if (code != NULL &&
        succeeded(edges, "ID3D11Device::CreateVertexShader",
                  ID3D11Device_CreateVertexShader(edges->gpu.device,
                                                  ID3D10Blob_GetBufferPointer(code),
                                                  ID3D10Blob_GetBufferSize(code), NULL, &shader)) &&
        make_source(edges, code, 0U, red, &sources[0]) &&
        make_source(edges, code, 1U, green, &sources[1])) {
        struct painted wanted[PLACED_QUADS];
        for (unsigned quad = 0U; quad < PLACED_QUADS; quad++) {
            const float left = (10.0F * (float)quad) + 2.0F;
            const float top = (12.0F * (float)(quad % 2U)) + 4.0F;
            wanted[quad] = (struct painted){
                {left, top, left + 8.0F, top + 8.0F},
                quad % 2U == 0U ? red : green,
            };
        }
        ID3D11DeviceContext_VSSetShader(edges->gpu.context, shader, NULL, 0U);
        clear_target(edges->gpu.context, target.target, grey);
        draw_sources(edges, sources);
        expect_picture(edges, "four draws", target.texture, grey, wanted, PLACED_QUADS);
    }
    for (unsigned index = 0U; index < 2U; index++) {
        PP_QUADS_RELEASE(sources[index].layout);
        PP_QUADS_RELEASE(sources[index].places);
        PP_QUADS_RELEASE(sources[index].color);
    }
    PP_QUADS_RELEASE(shader);
    PP_QUADS_RELEASE(code);
    pp_quads_release_texture(&target);
}

// ---- released-early -------------------------------------------------------------------------

#define EARLY_DEVICES 12U
#define EARLY_DRAWS 3U

// What a device still has to do when it goes.
enum early_work {
    // A draw that was sent.
    EARLY_DRAW,
    // A command list that was executed, and sent or not.
    EARLY_LIST,
    EARLY_LIST_UNSENT,
    // Draws that were sent one by one, each with constants of its own and a copy for the CPU.
    EARLY_COPIES,
    EARLY_WORKS,
};

// One device with its objects.
struct early {
    struct pp_quads_gpu gpu;
    ID3D11VertexShader *vertex;
    ID3D11PixelShader *pixel;
    ID3D11Buffer *constants;
    ID3D11Texture2D *staging;
    struct pp_quads_texture target;
};

// Makes a device whose shaders no other device has, so that they are compiled anew.
static bool make_early(struct edges *edges, unsigned index, struct early *early) {
    const float still[4] = {0.0F, 0.0F, 0.0F, 0.0F};
    const D3D11_TEXTURE2D_DESC description = {
        .Width = SIDE,
        .Height = SIDE,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_STAGING,
        .CPUAccessFlags = D3D11_CPU_ACCESS_READ,
    };
    char source[640];
    (void)snprintf(source, sizeof source,
                   "cbuffer own : register(b0) { float4 moved; };\n"
                   "float4 vs_own(uint id : SV_VertexID) : SV_POSITION {\n"
                   "    float4 corner = float4(-1.0, -1.0, 0.0, 1.0);\n"
                   "    if (id == 1) corner.x = 3.0;\n"
                   "    if (id == 2) corner.y = %u.0;\n"
                   "    return corner + moved;\n"
                   "}\n"
                   "float4 ps_own(float4 at : SV_POSITION) : SV_TARGET {\n"
                   "    return sin(at.x * %u.0) * float4(0.1, 0.2, 0.3, 1.0);\n"
                   "}\n",
                   index + 3U, index + 1U);
    if (!pp_quads_create_device(edges->run, &early->gpu, edges->warp, 0U)) {
        return false;
    }
    early->pixel = pp_quads_pixel_shader(edges->run, &early->gpu, source, "ps_own");
    ID3D10Blob *code = pp_quads_compile(edges->run, &early->gpu, source, "vs_own", "vs_4_0");
    if (code != NULL) {
        (void)succeeded(
            edges, "ID3D11Device::CreateVertexShader",
            ID3D11Device_CreateVertexShader(early->gpu.device, ID3D10Blob_GetBufferPointer(code),
                                            ID3D10Blob_GetBufferSize(code), NULL, &early->vertex));
    }
    PP_QUADS_RELEASE(code);
    early->constants = pp_quads_buffer(edges->run, &early->gpu, D3D11_USAGE_DYNAMIC,
                                       D3D11_BIND_CONSTANT_BUFFER, sizeof still, still);
    (void)succeeded(
        edges, "ID3D11Device::CreateTexture2D (staging)",
        ID3D11Device_CreateTexture2D(early->gpu.device, &description, NULL, &early->staging));
    return (early->pixel != NULL && early->vertex != NULL && early->constants != NULL &&
            early->staging != NULL &&
            pp_quads_target(edges->run, &early->gpu, SIDE, SIDE, DXGI_FORMAT_R8G8B8A8_UNORM,
                            &early->target)) != 0;
}

static void draw_early(const struct early *early, ID3D11DeviceContext *context) {
    ID3D11DeviceContext_OMSetRenderTargets(context, 1U, &early->target.target, NULL);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ID3D11DeviceContext_VSSetShader(context, early->vertex, NULL, 0U);
    ID3D11DeviceContext_VSSetConstantBuffers(context, 0U, 1U, &early->constants);
    ID3D11DeviceContext_PSSetShader(context, early->pixel, NULL, 0U);
    set_viewport(context, SIDE, SIDE);
    ID3D11DeviceContext_Draw(context, 3U, 0U);
}

static void draw_early_list(struct edges *edges, const struct early *early) {
    ID3D11DeviceContext *deferred = NULL;
    ID3D11CommandList *list = NULL;
    if (succeeded(edges, "ID3D11Device::CreateDeferredContext",
                  ID3D11Device_CreateDeferredContext(early->gpu.device, 0U, &deferred))) {
        draw_early(early, deferred);
        if (succeeded(edges, "ID3D11DeviceContext::FinishCommandList",
                      ID3D11DeviceContext_FinishCommandList(deferred, FALSE, &list))) {
            ID3D11DeviceContext_ExecuteCommandList(early->gpu.context, list, FALSE);
        }
    }
    PP_QUADS_RELEASE(list);
    PP_QUADS_RELEASE(deferred);
}

static void draw_early_copies(struct edges *edges, const struct early *early) {
    ID3D11DeviceContext *context = early->gpu.context;
    for (unsigned index = 0U; index < EARLY_DRAWS; index++) {
        const float moved[4] = {0.25F * (float)index, 0.0F, 0.0F, 0.0F};
        D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
        if (succeeded(edges, "ID3D11DeviceContext::Map (discard)",
                      ID3D11DeviceContext_Map(context, (ID3D11Resource *)early->constants, 0U,
                                              D3D11_MAP_WRITE_DISCARD, 0U, &mapped))) {
            memcpy(mapped.pData, moved, sizeof moved);
            ID3D11DeviceContext_Unmap(context, (ID3D11Resource *)early->constants, 0U);
        }
        draw_early(early, context);
        ID3D11DeviceContext_CopyResource(context, (ID3D11Resource *)early->staging,
                                         (ID3D11Resource *)early->target.texture);
        ID3D11DeviceContext_Flush(context);
    }
}

// Gives a device the work and releases it without waiting for it.
static bool draw_and_release(struct edges *edges, unsigned index, enum early_work work) {
    struct early early = {
        .gpu = {NULL, NULL, D3D_FEATURE_LEVEL_11_0},
        .target = {NULL, NULL, NULL},
    };
    const bool ready = make_early(edges, index, &early);
    if (ready) {
        if (work == EARLY_COPIES) {
            draw_early_copies(edges, &early);
        } else if (work == EARLY_DRAW) {
            draw_early(&early, early.gpu.context);
        } else {
            draw_early_list(edges, &early);
        }
    }
    PP_QUADS_RELEASE(early.vertex);
    PP_QUADS_RELEASE(early.pixel);
    PP_QUADS_RELEASE(early.constants);
    PP_QUADS_RELEASE(early.staging);
    pp_quads_release_texture(&early.target);
    if (work == EARLY_LIST_UNSENT) {
        PP_QUADS_RELEASE(early.gpu.context);
        PP_QUADS_RELEASE(early.gpu.device);
    } else {
        // This sends what was drawn.
        pp_quads_release_device(&early.gpu);
    }
    return ready;
}

// The devices end while DXMT compiles their shaders, as those of a game do that ends while it
// loads, or while command lists or the GPU still use what belongs to them. What goes wrong there
// ends the program or stops it, or shows in the draw after it.
static void released_early(struct edges *edges) {
    struct pp_quads_texture target = {NULL, NULL, NULL};
    for (unsigned index = 0U; index < EARLY_DEVICES; index++) {
        if (!draw_and_release(edges, index, (enum early_work)(index % (unsigned)EARLY_WORKS))) {
            return;
        }
    }
    if (start_target(edges, &target)) {
        const struct painted drawn = {{8.0F, 8.0F, 40.0F, 40.0F}, green};
        ID3D11Buffer *quad = make_quad(edges, SIDE, SIDE, drawn.place, 0.0F, drawn.color);
        if (quad != NULL) {
            clear_target(edges->gpu.context, target.target, grey);
            draw_quad(edges->gpu.context, quad);
            expect_picture(edges, "a draw after them", target.texture, grey, &drawn, 1U);
        }
        PP_QUADS_RELEASE(quad);
    }
    pp_quads_release_texture(&target);
}

// ---- no-vertex-shader -----------------------------------------------------------------------

static bool runs_under_wine(void) {
    const HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    return (ntdll != NULL && GetProcAddress(ntdll, "wine_get_version") != NULL) != 0;
}

// The three kinds of draws that a game makes, each of a quad in buffers[first + i].
static void draw_three_ways(struct edges *edges, ID3D11Buffer *const buffers[3],
                            ID3D11Buffer *indices) {
    ID3D11DeviceContext *context = edges->gpu.context;
    draw_quad(context, buffers[0]);
    set_quad(context, buffers[1]);
    ID3D11DeviceContext_DrawInstanced(context, PP_QUADS_STRIP_VERTICES, 1U, 0U, 0U);
    set_quad(context, buffers[2]);
    ID3D11DeviceContext_IASetIndexBuffer(context, indices, DXGI_FORMAT_R16_UINT, 0U);
    ID3D11DeviceContext_DrawIndexed(context, PP_QUADS_STRIP_VERTICES, 0U, 0);
}

static void draw_without_vertex_shader(struct edges *edges, const struct pp_quads_texture *target) {
    static const uint16_t order[PP_QUADS_STRIP_VERTICES] = {0U, 1U, 2U, 3U};
    ID3D11Buffer *quads[5] = {NULL};
    struct painted rects[5];
    for (unsigned index = 0U; index < 5U; index++) {
        const float left = (9.0F * (float)index) + 2.0F;
        rects[index] = (struct painted){{left, 8.0F, left + 7.0F, 40.0F}, white};
        quads[index] = make_quad(edges, SIDE, SIDE, rects[index].place, 0.0F, white);
    }
    ID3D11Buffer *indices = pp_quads_buffer(edges->run, &edges->gpu, D3D11_USAGE_DEFAULT,
                                            D3D11_BIND_INDEX_BUFFER, sizeof order, order);
    ID3D11DeviceContext *context = edges->gpu.context;
    clear_target(context, target->target, grey);
    draw_quad(context, quads[0]);
    ID3D11DeviceContext_VSSetShader(context, NULL, NULL, 0U);
    draw_three_ways(edges, &quads[1], indices);
    ID3D11DeviceContext_VSSetShader(context, edges->quad_shader, NULL, 0U);
    draw_quad(context, quads[4]);
    // The first and the last quad are drawn, the three between are not.
    rects[1] = rects[4];
    expect_picture(edges, "draws", target->texture, grey, rects, 2U);
    PP_QUADS_RELEASE(indices);
    for (unsigned index = 0U; index < 5U; index++) {
        PP_QUADS_RELEASE(quads[index]);
    }
}

static void no_vertex_shader(struct edges *edges) {
    if (!edges->warp && !runs_under_wine()) {
        pp_test_line(edges->run,
                     "edges: %s: not run, a GPU under Windows may lose its device; use --warp",
                     edges->step);
        edges->left_out = true;
        return;
    }
    struct pp_quads_texture target = {NULL, NULL, NULL};
    if (start_target(edges, &target)) {
        draw_without_vertex_shader(edges, &target);
    }
    pp_quads_release_texture(&target);
}

// ---- Steps ----------------------------------------------------------------------------------

struct step {
    const char *name;
    void (*run)(struct edges *edges);
    bool by_default;
};

static const struct step steps[] = {
    {"clear-null", clear_null, true},
    {"no-wait", no_wait, true},
    {"depth-staging", depth_staging, true},
    {"constants-offset", constants_offset, true},
    {"slices-clear", slices_clear, true},
    {"read-only", read_only, true},
    {"texture1d", texture1d, true},
    {"padded", padded, true},
    {"shared", shared, true},
    {"set-event", set_event, true},
    {"layout-only", layout_only, true},
    {"released-early", released_early, true},
    {"no-vertex-shader", no_vertex_shader, false},
};

#define STEPS (sizeof steps / sizeof steps[0])

static void release_step_objects(struct edges *edges) {
    PP_QUADS_RELEASE(edges->color_shader);
    PP_QUADS_RELEASE(edges->quad_layout);
    PP_QUADS_RELEASE(edges->quad_shader);
    pp_quads_release_device(&edges->gpu);
}

static void run_step(struct edges *edges, const struct step *step) {
    const unsigned before = edges->run->failures;
    edges->step = step->name;
    edges->wrong = 0U;
    edges->left_out = false;
    pp_test_line(edges->run, "edges: %s: running", step->name);
    if (pp_quads_create_device(edges->run, &edges->gpu, edges->warp, 0U)) {
        step->run(edges);
        const HRESULT reason = ID3D11Device_GetDeviceRemovedReason(edges->gpu.device);
        if (reason != S_OK) {
            wrong(edges, "the device", "it was removed");
        }
    }
    release_step_objects(edges);
    const char *word = "pass";
    if (edges->wrong > 0U) {
        word = edges->survive ? "wrong" : "fail";
    } else if (edges->left_out || edges->run->failures > before) {
        word = "left out";
    }
    if (edges->survive) {
        edges->run->failures = before;
    }
    pp_test_line(edges->run, "edges: %s: %s", step->name, word);
}

// Takes one argument: a switch or the name of a step, whose bit it sets in chosen.
static bool parse_argument(const char *argument, struct edges *edges, unsigned *chosen) {
    if (strcmp(argument, "--warp") == 0) {
        edges->warp = true;
        return true;
    }
    if (strcmp(argument, "--wrong-value") == 0) {
        edges->wrong_value = true;
        return true;
    }
    if (strcmp(argument, "--survive") == 0) {
        edges->survive = true;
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
    static struct edges edges;
    unsigned chosen = 0U;
    for (int index = 1; index < argc; index++) {
        if (!parse_argument(argv[index], &edges, &chosen)) {
            (void)fprintf(stderr, "d3d11_edges: unknown argument: %s\n", argv[index]);
            return 2;
        }
    }
    struct pp_test_run run = {"edges", 0U, false};
    edges.run = &run;
    pp_test_line(&run, "edges: an %s build", PP_TEST_ARCHITECTURE);
    for (unsigned index = 0U; index < STEPS; index++) {
        const unsigned bit = 1U << index;
        bool runs = steps[index].by_default;
        if (chosen != 0U) {
            runs = (chosen & bit) != 0U;
        }
        if (runs) {
            run_step(&edges, &steps[index]);
        }
    }
    return pp_test_finish(&run, 0);
}
