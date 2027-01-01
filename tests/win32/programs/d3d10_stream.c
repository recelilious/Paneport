// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3d10_stream.exe: what a game of Direct3D 10 does with stream output, predicates and render
// target views. Direct3D 10 has no way to turn off the picture of a stream output draw: what the
// vertex shader writes into a buffer is drawn as well. It has no window: it draws into a texture of
// its own and reads it and the buffers back. --warp uses Microsoft's software device.

#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d10.h>
#include <d3dcompiler.h>

#include "test_output.h"

// The side of the target, which one triangle of the three vertices covers whole.
#define SIDE 8U
// What a buffer holds where nothing wrote it, and its words.
#define FILL 0xABABABABU
#define WORDS 16U
// Green in the bytes of R8G8B8A8, and the black of the cleared target.
#define GREEN 0xFF00FF00U
#define BLACK 0xFF000000U
// How long a query may take.
#define QUERY_LIMIT_MS 10000U

#define RELEASE(object)                                                                            \
    do {                                                                                           \
        if ((object) != NULL) {                                                                    \
            (void)IUnknown_Release((IUnknown *)(object));                                          \
            (object) = NULL;                                                                       \
        }                                                                                          \
    } while (0)

struct scene {
    struct pp_test_run *run;
    ID3D10Device *device;
    ID3D10Texture2D *target;
    ID3D10Texture2D *readback;
    ID3D10RenderTargetView *view;
    ID3D10VertexShader *vertices;
    ID3D10PixelShader *green;
    ID3D10Blob *code;
};

static const char hlsl[] =
    "struct written {\n"
    "    float4 position : SV_POSITION;\n"
    "    float2 data : DATA;\n"
    "};\n"
    // (-1, -1), (-1, 3) and (3, -1), clockwise, so that no state is needed to keep the triangle.
    "written vs_corners(uint vertex : SV_VertexID) {\n"
    "    float2 corner = float2(vertex & 2, (vertex << 1) & 2);\n"
    "    written result;\n"
    "    result.position = float4(corner * 2.0 - 1.0, 0.0, 1.0);\n"
    "    result.data = float2(10 + vertex, 20 + vertex);\n"
    "    return result;\n"
    "}\n"
    // No position, so nothing can be drawn and only the buffer is written.
    "struct unplaced {\n"
    "    float2 data : DATA;\n"
    "};\n"
    "unplaced vs_unplaced(uint vertex : SV_VertexID) {\n"
    "    unplaced result;\n"
    "    result.data = float2(10 + vertex, 20 + vertex);\n"
    "    return result;\n"
    "}\n"
    "float4 ps_green() : SV_TARGET {\n"
    "    return float4(0.0, 1.0, 0.0, 1.0);\n"
    "}\n";

static bool made(struct scene *scene, const char *call, HRESULT result) {
    if (SUCCEEDED(result)) {
        return true;
    }
    char what[160];
    (void)snprintf(what, sizeof what, "%s failed, HRESULT 0x%08lX", call, (unsigned long)result);
    return pp_test_check(scene->run, false, what);
}

static uint32_t bits_of(float value) {
    uint32_t bits = 0U;
    memcpy(&bits, &value, sizeof bits);
    return bits;
}

static ID3D10Blob *compile(struct scene *scene, const char *entry, const char *profile) {
    ID3D10Blob *code = NULL;
    (void)made(scene, entry,
               D3DCompile(hlsl, sizeof hlsl - 1U, NULL, NULL, NULL, entry, profile,
                          D3DCOMPILE_ENABLE_STRICTNESS, 0U, &code, NULL));
    return code;
}

static bool make_scene(struct scene *scene) {
    ID3D10Device *device = scene->device;
    D3D10_TEXTURE2D_DESC description = {
        .Width = SIDE,
        .Height = SIDE,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .SampleDesc = {1U, 0U},
        .Usage = D3D10_USAGE_DEFAULT,
        .BindFlags = D3D10_BIND_RENDER_TARGET,
    };
    bool complete = made(scene, "CreateTexture2D",
                         ID3D10Device_CreateTexture2D(device, &description, NULL, &scene->target));
    description.Usage = D3D10_USAGE_STAGING;
    description.BindFlags = 0U;
    description.CPUAccessFlags = D3D10_CPU_ACCESS_READ;
    complete = (made(scene, "CreateTexture2D (staging)",
                     ID3D10Device_CreateTexture2D(device, &description, NULL, &scene->readback)) &&
                complete) != 0;
    scene->code = compile(scene, "vs_corners", "vs_4_0");
    ID3D10Blob *pixel = compile(scene, "ps_green", "ps_4_0");
    if (complete && scene->code != NULL && pixel != NULL) {
        complete =
            (made(scene, "CreateRenderTargetView",
                  ID3D10Device_CreateRenderTargetView(device, (ID3D10Resource *)scene->target, NULL,
                                                      &scene->view)) &&
             made(scene, "CreateVertexShader",
                  ID3D10Device_CreateVertexShader(device, ID3D10Blob_GetBufferPointer(scene->code),
                                                  ID3D10Blob_GetBufferSize(scene->code),
                                                  &scene->vertices)) &&
             made(scene, "CreatePixelShader",
                  ID3D10Device_CreatePixelShader(device, ID3D10Blob_GetBufferPointer(pixel),
                                                 ID3D10Blob_GetBufferSize(pixel),
                                                 &scene->green))) != 0;
    } else {
        complete = false;
    }
    RELEASE(pixel);
    return complete;
}

static ID3D10Buffer *make_buffer(struct scene *scene, UINT bytes) {
    uint32_t filled[WORDS];
    for (unsigned index = 0U; index < WORDS; index++) {
        filled[index] = FILL;
    }
    const D3D10_BUFFER_DESC description = {
        .ByteWidth = bytes,
        .Usage = D3D10_USAGE_DEFAULT,
        .BindFlags = D3D10_BIND_STREAM_OUTPUT,
    };
    const D3D10_SUBRESOURCE_DATA initial = {.pSysMem = filled};
    ID3D10Buffer *buffer = NULL;
    (void)made(scene, "CreateBuffer",
               ID3D10Device_CreateBuffer(scene->device, &description, &initial, &buffer));
    return buffer;
}

static void expect_buffer(struct scene *scene, const char *part, ID3D10Buffer *buffer,
                          const uint32_t *wanted, unsigned count) {
    const D3D10_BUFFER_DESC description = {
        .ByteWidth = count * 4U,
        .Usage = D3D10_USAGE_STAGING,
        .CPUAccessFlags = D3D10_CPU_ACCESS_READ,
    };
    ID3D10Buffer *staging = NULL;
    if (!made(scene, "CreateBuffer (staging)",
              ID3D10Device_CreateBuffer(scene->device, &description, NULL, &staging))) {
        return;
    }
    ID3D10Device_CopyResource(scene->device, (ID3D10Resource *)staging, (ID3D10Resource *)buffer);
    void *mapped = NULL;
    if (made(scene, "Map", ID3D10Buffer_Map(staging, D3D10_MAP_READ, 0U, &mapped))) {
        const uint32_t *is = mapped;
        for (unsigned index = 0U; index < count; index++) {
            if (is[index] != wanted[index]) {
                char what[160];
                (void)snprintf(what, sizeof what, "%s: word %u is 0x%08X, not 0x%08X", part, index,
                               (unsigned)is[index], (unsigned)wanted[index]);
                (void)pp_test_check(scene->run, false, what);
                break;
            }
        }
        ID3D10Buffer_Unmap(staging);
    }
    RELEASE(staging);
}

static void expect_pixels(struct scene *scene, const char *part, uint32_t wanted) {
    ID3D10Device_CopyResource(scene->device, (ID3D10Resource *)scene->readback,
                              (ID3D10Resource *)scene->target);
    D3D10_MAPPED_TEXTURE2D mapped = {NULL, 0U};
    if (!made(scene, "Map (texture)",
              ID3D10Texture2D_Map(scene->readback, 0U, D3D10_MAP_READ, 0U, &mapped))) {
        return;
    }
    for (unsigned at = 0U; at < SIDE * SIDE; at++) {
        uint32_t is = 0U;
        const size_t row = at / SIDE;
        memcpy(&is,
               (const uint8_t *)mapped.pData + (row * mapped.RowPitch) + ((size_t)(at % SIDE) * 4U),
               sizeof is);
        if (is != wanted) {
            char what[160];
            (void)snprintf(what, sizeof what, "%s: pixel %u is 0x%08X, not 0x%08X", part, at,
                           (unsigned)is, (unsigned)wanted);
            (void)pp_test_check(scene->run, false, what);
            break;
        }
    }
    ID3D10Texture2D_Unmap(scene->readback, 0U);
}

// Clears the target and binds all that the triangle needs but its stream output.
static void start_triangle(struct scene *scene, ID3D10GeometryShader *layout) {
    static const float black[4] = {0.0F, 0.0F, 0.0F, 1.0F};
    const D3D10_VIEWPORT viewport = {0, 0, SIDE, SIDE, 0.0F, 1.0F};
    ID3D10Device *device = scene->device;
    ID3D10Device_OMSetRenderTargets(device, 1U, &scene->view, NULL);
    ID3D10Device_ClearRenderTargetView(device, scene->view, black);
    ID3D10Device_RSSetViewports(device, 1U, &viewport);
    ID3D10Device_IASetPrimitiveTopology(device, D3D10_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ID3D10Device_VSSetShader(device, scene->vertices);
    ID3D10Device_GSSetShader(device, layout);
    ID3D10Device_PSSetShader(device, scene->green);
}

static void draw_into(struct scene *scene, UINT count, ID3D10Buffer *const *buffers) {
    static const UINT offsets[2] = {0U, 0U};
    ID3D10Device_SOSetTargets(scene->device, count, buffers, offsets);
    ID3D10Device_Draw(scene->device, 3U, 0U);
    ID3D10Device_SOSetTargets(scene->device, 0U, NULL, NULL);
}

static ID3D10GeometryShader *make_layout(struct scene *scene, ID3D10Blob *code,
                                         const D3D10_SO_DECLARATION_ENTRY *entries, UINT count,
                                         UINT stride) {
    ID3D10GeometryShader *layout = NULL;
    (void)made(scene, "CreateGeometryShaderWithStreamOutput",
               ID3D10Device_CreateGeometryShaderWithStreamOutput(
                   scene->device, ID3D10Blob_GetBufferPointer(code), ID3D10Blob_GetBufferSize(code),
                   entries, count, stride, &layout));
    return layout;
}

static const D3D10_SO_DECLARATION_ENTRY data_entries[1] = {{"DATA", 0U, 0U, 2U, 0U}};
#define DATA_STRIDE 12U

// What the triangle leaves with data_entries: the two words of each vertex and one not written.
static void expected_data(uint32_t wanted[WORDS]) {
    for (unsigned index = 0U; index < WORDS; index++) {
        wanted[index] = FILL;
    }
    for (unsigned vertex = 0U; vertex < 3U; vertex++) {
        uint32_t *record = &wanted[(size_t)vertex * (DATA_STRIDE / 4U)];
        record[0] = bits_of((float)(10U + vertex));
        record[1] = bits_of((float)(20U + vertex));
    }
}

// One buffer, with a stride that leaves a gap after each record.
static void one_slot(struct scene *scene) {
    ID3D10GeometryShader *layout = make_layout(scene, scene->code, data_entries, 1U, DATA_STRIDE);
    ID3D10Buffer *buffer = make_buffer(scene, WORDS * 4U);
    if (layout != NULL && buffer != NULL) {
        start_triangle(scene, layout);
        draw_into(scene, 1U, &buffer);
        expect_pixels(scene, "the triangle of one slot", GREEN);
        uint32_t wanted[WORDS];
        expected_data(wanted);
        expect_buffer(scene, "the buffer of one slot", buffer, wanted, WORDS);
    }
    RELEASE(buffer);
    RELEASE(layout);
}

// Two buffers. The one stride of the call must be 0 then, and each slot's entries follow each
// other.
static void two_slots(struct scene *scene) {
    static const D3D10_SO_DECLARATION_ENTRY entries[2] = {
        {"DATA", 0U, 0U, 2U, 0U},
        {"SV_POSITION", 0U, 0U, 2U, 1U},
    };
    static const float positions[6] = {-1.0F, -1.0F, -1.0F, 3.0F, 3.0F, -1.0F};
    ID3D10GeometryShader *layout = make_layout(scene, scene->code, entries, 2U, 0U);
    ID3D10Buffer *buffers[2] = {make_buffer(scene, 32U), make_buffer(scene, 32U)};
    if (layout != NULL && buffers[0] != NULL && buffers[1] != NULL) {
        start_triangle(scene, layout);
        draw_into(scene, 2U, buffers);
        expect_pixels(scene, "the triangle of two slots", GREEN);
        uint32_t data[8] = {0U, 0U, 0U, 0U, 0U, 0U, FILL, FILL};
        uint32_t places[8] = {0U, 0U, 0U, 0U, 0U, 0U, FILL, FILL};
        for (unsigned word = 0U; word < 6U; word++) {
            const unsigned vertex = word / 2U;
            data[word] = bits_of((float)((word % 2U == 0U ? 10U : 20U) + vertex));
            places[word] = bits_of(positions[word]);
        }
        expect_buffer(scene, "the buffer of slot 0", buffers[0], data, 8U);
        expect_buffer(scene, "the buffer of slot 1", buffers[1], places, 8U);
    }
    RELEASE(buffers[1]);
    RELEASE(buffers[0]);
    RELEASE(layout);
}

// A vertex shader without a position, with the target, the pixel shader and the depth test of
// Direct3D's default state all there: the buffer is written and nothing is drawn.
static void without_position(struct scene *scene) {
    ID3D10Blob *code = compile(scene, "vs_unplaced", "vs_4_0");
    if (code == NULL) {
        return;
    }
    ID3D10VertexShader *vertices = NULL;
    ID3D10GeometryShader *layout = make_layout(scene, code, data_entries, 1U, DATA_STRIDE);
    ID3D10Buffer *buffer = make_buffer(scene, WORDS * 4U);
    if (made(scene, "CreateVertexShader (without a position)",
             ID3D10Device_CreateVertexShader(scene->device, ID3D10Blob_GetBufferPointer(code),
                                             ID3D10Blob_GetBufferSize(code), &vertices)) &&
        layout != NULL && buffer != NULL) {
        start_triangle(scene, layout);
        ID3D10Device_VSSetShader(scene->device, vertices);
        draw_into(scene, 1U, &buffer);
        expect_pixels(scene, "no triangle without a position", BLACK);
        uint32_t wanted[WORDS];
        expected_data(wanted);
        expect_buffer(scene, "the buffer without a position", buffer, wanted, WORDS);
    }
    RELEASE(buffer);
    RELEASE(layout);
    RELEASE(vertices);
    RELEASE(code);
}

static void expect_predicate(struct scene *scene, const char *part, ID3D10Predicate *predicate,
                             BOOL wanted) {
    const ULONGLONG start = GetTickCount64();
    BOOL is = FALSE;
    HRESULT result = S_FALSE;
    for (;;) {
        result = ID3D10Asynchronous_GetData((ID3D10Asynchronous *)predicate, &is, sizeof is, 0U);
        if (result != S_FALSE || GetTickCount64() - start >= QUERY_LIMIT_MS) {
            break;
        }
        (void)SwitchToThread();
    }
    if (result != S_OK) {
        (void)pp_test_check(scene->run, false, "a predicate gives no answer");
        return;
    }
    if (is != wanted) {
        char what[160];
        (void)snprintf(what, sizeof what, "%s: the predicate is %d, not %d", part, (int)is,
                       (int)wanted);
        (void)pp_test_check(scene->run, false, what);
    }
}

static ID3D10Predicate *make_predicate(struct scene *scene, D3D10_QUERY kind) {
    const D3D10_QUERY_DESC description = {kind, 0U};
    ID3D10Predicate *predicate = NULL;
    (void)made(scene, "CreatePredicate",
               ID3D10Device_CreatePredicate(scene->device, &description, &predicate));
    return predicate;
}

// A triangle into a buffer of bytes, between Begin and End of a predicate.
static void predicated(struct scene *scene, ID3D10Predicate *predicate, UINT bytes) {
    ID3D10GeometryShader *layout = make_layout(scene, scene->code, data_entries, 1U, DATA_STRIDE);
    ID3D10Buffer *buffer = make_buffer(scene, bytes);
    if (layout != NULL && buffer != NULL && predicate != NULL) {
        start_triangle(scene, layout);
        ID3D10Asynchronous_Begin((ID3D10Asynchronous *)predicate);
        draw_into(scene, 1U, &buffer);
        ID3D10Asynchronous_End((ID3D10Asynchronous *)predicate);
        expect_pixels(scene, "the triangle of a predicate", GREEN);
    }
    RELEASE(buffer);
    RELEASE(layout);
}

// The occlusion predicate and the overflow predicate, and calls without a description, which must
// be refused.
static void predicates(struct scene *scene) {
    ID3D10Predicate *occlusion = make_predicate(scene, D3D10_QUERY_OCCLUSION_PREDICATE);
    ID3D10Predicate *fits = make_predicate(scene, D3D10_QUERY_SO_OVERFLOW_PREDICATE);
    ID3D10Predicate *overflows = make_predicate(scene, D3D10_QUERY_SO_OVERFLOW_PREDICATE);
    predicated(scene, occlusion, WORDS * 4U);
    predicated(scene, fits, WORDS * 4U);
    // Room for one vertex, so no triangle fits.
    predicated(scene, overflows, 16U);
    if (occlusion != NULL && fits != NULL && overflows != NULL) {
        expect_predicate(scene, "pixels drawn", occlusion, TRUE);
        expect_predicate(scene, "a buffer for the triangle", fits, FALSE);
        expect_predicate(scene, "a buffer for one vertex", overflows, TRUE);
    }
    RELEASE(overflows);
    RELEASE(fits);
    RELEASE(occlusion);
    ID3D10Predicate *predicate = NULL;
    ID3D10BlendState *blend = NULL;
    (void)pp_test_check(
        scene->run, ID3D10Device_CreatePredicate(scene->device, NULL, &predicate) == E_INVALIDARG,
        "CreatePredicate without a description is not refused");
    (void)pp_test_check(scene->run,
                        ID3D10Device_CreateBlendState(scene->device, NULL, &blend) == E_INVALIDARG,
                        "CreateBlendState without a description is not refused");
    RELEASE(predicate);
    RELEASE(blend);
}

// The view of the target, which the steps before have drawn with, must be gone with its last
// Release.
static void view_references(struct scene *scene) {
    ID3D10Device_ClearState(scene->device);
    ID3D10Device_Flush(scene->device);
    const ULONG left = ID3D10RenderTargetView_Release(scene->view);
    scene->view = NULL;
    if (left != 0U) {
        char what[96];
        (void)snprintf(what, sizeof what, "the view has %lu references after its last Release",
                       (unsigned long)left);
        (void)pp_test_check(scene->run, false, what);
    }
}

static void run_step(struct scene *scene, const char *name, void (*step)(struct scene *scene)) {
    const unsigned before = scene->run->failures;
    pp_test_line(scene->run, "d3d10: %s: drawing", name);
    step(scene);
    pp_test_line(scene->run, "d3d10: %s: %s", name,
                 pp_test_verdict(scene->run->failures == before));
}

int main(int argc, char **argv) {
    const bool warp = (argc == 2 && strcmp(argv[1], "--warp") == 0) != 0;
    if (argc > 1 && !warp) {
        (void)fprintf(stderr, "d3d10_stream: unknown argument: %s\n", argv[1]);
        return 2;
    }
    struct pp_test_run run = {"d3d10", 0U, false};
    pp_test_line(&run, "d3d10: an %s build", PP_TEST_ARCHITECTURE);
    struct scene scene = {.run = &run};
    if (made(&scene, "D3D10CreateDevice",
             D3D10CreateDevice(NULL, warp ? D3D10_DRIVER_TYPE_WARP : D3D10_DRIVER_TYPE_HARDWARE,
                               NULL, 0U, D3D10_SDK_VERSION, &scene.device)) &&
        make_scene(&scene)) {
        run_step(&scene, "one slot", one_slot);
        run_step(&scene, "two slots", two_slots);
        run_step(&scene, "without a position", without_position);
        run_step(&scene, "predicates", predicates);
        run_step(&scene, "a view's references", view_references);
        (void)made(&scene, "the device", ID3D10Device_GetDeviceRemovedReason(scene.device));
    }
    RELEASE(scene.code);
    RELEASE(scene.green);
    RELEASE(scene.vertices);
    RELEASE(scene.view);
    RELEASE(scene.readback);
    RELEASE(scene.target);
    RELEASE(scene.device);
    return pp_test_finish(&run, 0);
}
