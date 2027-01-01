// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// constant_rows.exe [--warp] [--wrong-value]: what the check of constant reads costs. Direct3D
// gives 0 for a constant past the end of its buffer or of the bound range, and DXMT makes it so
// with a comparison at each read of a row other than the first (docs/design/graphics-dxmt.md
// section 4). DXMT's option d3d11.checkConstantRange=False leaves the comparison out. This program
// draws the same three scenes both ways and prints the times. It judges no time: it fails only
// when a child does not end well or when the pictures differ.
//
// There is an x86-64 build only. The check is work of the graphics chip, and DXMT's converter
// makes the same shader for Metal out of the same bytecode whether the program is 32-bit or
// 64-bit, so one build measures it.
//
// DXMT reads its options once in a process, so each way needs a process of its own. The program
// starts itself six times, one after the other, and sets DXMT_CONFIG for each child: what it was
// before, and then the option. The order is with, without, without, with, with, without, so that a
// graphics chip that gets warm or changes its clock touches both ways alike. A child prints
// nothing and reports through the page that it shares with the parent (checks/child_process.h).
// The first child chooses how often each scene is drawn in a pass, and the others take its numbers.
//
// The scenes, which open no window and draw into textures:
//
//   bones   a vertex shader in which each vertex reads four bones of three rows each, by rows that
//           it computes from indices in the vertex, out of 128 bones. The triangles are very small
//           and the target is small, so that the vertices are most of the work
//   lights  a pixel shader over 1280x720 that loops over the lights of a buffer, whose number it
//           reads from the buffer, and reads three rows for each light by a computed row
//   fixed   a pixel shader over 1280x720 that reads 24 rows by fixed numbers and computes none
//
// Every constant is a whole number, and every sum stays below 2^24, so a float holds it exactly
// and the order of the additions does not change it. No read goes past the end. So both ways must
// give the same pixels, and each pixel depends on the rows that its shader reads. The draws blend
// with "maximum": it leaves the picture the same however often the scene is drawn, and it keeps a
// graphics chip that removes hidden surfaces, as a phone's does, from shading only the last draw.
//
// Each time is the fastest of several passes, and of the three children of one way. There are two.
// The graphics chip's time comes from two timestamp queries around the draws of a pass. DXMT gives
// every timestamp of a Metal command buffer the time at which the graphics chip ended that buffer
// (src/dxmt/dxmt_occlusion_query.hpp), and a frequency of 10^9. So the program draws once before
// the first timestamp and calls Flush after it: the difference is then the time between the end of
// the buffer with that draw and the end of the buffer with the measured ones, which the graphics
// chip can start as soon as it has ended the first. It is not a time for one draw or one shader.
// The other is the clock, from the first draw of a pass until an event query is done. It also holds
// the processor's work and the wait, and it holds the one draw more.
//
// A line before the times says what a read past a bound range gave in each way. On Windows the
// option means nothing and both are 0. With a DXMT that has the option, the read without the check
// gives the row that lies behind, so the line shows that the option reached the shaders. When both
// ways read the same, a line more says that the times compare nothing.
//
// --warp          draws with Windows' software renderer
// --wrong-value   the first comparison of the pictures expects another one, so that the run fails

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11_1.h>
#include <d3dcompiler.h>
#include <dxgi.h>

#include "child_process.h"
#include "test_output.h"

#define PROGRAM "constant_rows"

// DXMT reads an environment variable into MAX_PATH characters, so a longer value is lost whole.
#define CONFIG_NAME "DXMT_CONFIG"
#define CONFIG_OPTION "d3d11.checkConstantRange"
#define CONFIG_BYTES MAX_PATH

#define CHILDREN 6U
#define CHILDREN_OF_A_WAY (CHILDREN / 2U)

// The passes of a scene, the time that the first child aims at for one and the least that it
// accepts, the time by the clock at which it stops drawing more in any case, how much more often it
// draws from one try to the next at most, so that no try keeps the graphics chip busy for long, the
// tries of one step, and the most draws of a pass. Every try of a step must reach the time by the
// clock, so that one stall does not leave a pass that is too short to time.
#define PASSES 7U
#define PASS_AIM_US 35000ULL
#define PASS_LEAST_US 25000ULL
#define PASS_MOST_US 200000ULL
#define GROWTH_MAX 8ULL
#define TRIES 2U
#define DRAWS_MAX 8192U

// How long a wait for the graphics chip may take.
#define WAIT_BOUND_MS 20000U

// The mesh of bones is a grid of cells of 2x2 pixels, each of two triangles.
#define BONES_SIDE 256U
#define CELLS (BONES_SIDE / 2U)
#define CELL_VERTICES 6U
#define MESH_VERTICES (CELLS * CELLS * CELL_VERTICES)
#define BONES 128U
#define BONE_ROWS (BONES * 3U)
#define LIGHTS 16U
#define LIGHT_ROWS (1U + (LIGHTS * 3U))
#define FIXED_ROWS 25U
#define WIDTH 1280U
#define HEIGHT 720U

// The buffer of the read past the end: its rows, how many of them are bound, the row that the
// shader reads, and what that row holds.
#define PROBE_ROWS 32U
#define PROBE_BOUND_ROWS 16U
#define PROBE_ROW 20U
#define PROBE_VALUE 4321.0F

// The value of a pixel that nothing drew. Every scene draws values of 0 and more.
#define UNDRAWN (-1.0F)

enum scene_kind { SCENE_BONES, SCENE_LIGHTS, SCENE_FIXED, SCENES };

static const char *const k_scene_names[SCENES] = {"bones", "lights", "fixed"};

// Whether the child of each place checks the reads.
static const bool k_checked[CHILDREN] = {true, false, false, true, true, false};

// The shaders use no #define: Wine's compiler, which Paneport takes when a program brings none,
// may have no preprocessor.
static const char k_bones_shader[] =
    "cbuffer Bones : register(b0) { float4 rows[384]; };\n"
    "struct Vertex { float2 corner : CORNER; float3 position : POSITION;\n"
    "    uint4 bones : BONES; uint4 weights : WEIGHTS; };\n"
    "struct Pixel { float4 position : SV_Position; float value : VALUE; };\n"
    "float3 moved(float4 position, uint bone) {\n"
    "    uint row = bone * 3u;\n"
    "    return float3(dot(position, rows[row]), dot(position, rows[row + 1u]),\n"
    "                  dot(position, rows[row + 2u]));\n"
    "}\n"
    "Pixel vertex_main(Vertex vertex) {\n"
    "    float4 position = float4(vertex.position, 1.0);\n"
    "    float3 sum = moved(position, vertex.bones.x) * float(vertex.weights.x);\n"
    "    sum += moved(position, vertex.bones.y) * float(vertex.weights.y);\n"
    "    sum += moved(position, vertex.bones.z) * float(vertex.weights.z);\n"
    "    sum += moved(position, vertex.bones.w) * float(vertex.weights.w);\n"
    "    Pixel pixel;\n"
    "    pixel.position = float4(vertex.corner.x * 0.0078125 - 1.0,\n"
    "                            1.0 - vertex.corner.y * 0.0078125, 0.0, 1.0);\n"
    "    pixel.value = dot(sum, float3(1.0, 3.0, 7.0));\n"
    "    return pixel;\n"
    "}\n"
    "float pixel_main(Pixel pixel) : SV_Target { return pixel.value; }\n";

// One triangle over the whole target, for the two scenes of pixel shaders and for the probe.
static const char k_cover_shader[] =
    "float4 vertex_main(uint id : SV_VertexID) : SV_Position {\n"
    "    float2 corner = float2(float((id << 1) & 2u), float(id & 2u));\n"
    "    return float4(corner * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);\n"
    "}\n";

static const char k_lights_shader[] =
    "cbuffer Lights : register(b0) { uint4 light_count; float4 lights[48]; };\n"
    "float pixel_main(float4 position : SV_Position) : SV_Target {\n"
    "    float2 place = floor(position.xy);\n"
    "    float3 sum = float3(0.0, 0.0, 0.0);\n"
    "    [loop] for (uint light = 0u; light < light_count.x; light++) {\n"
    "        float4 where = lights[light * 3u];\n"
    "        float4 color = lights[light * 3u + 1u];\n"
    "        float4 shape = lights[light * 3u + 2u];\n"
    "        float reach = max(0.0, where.w - (abs(place.x - where.x) +\n"
    "                                          abs(place.y - where.y) + where.z));\n"
    "        sum += (color.rgb * reach + color.w) * shape.x + shape.y;\n"
    "    }\n"
    "    return dot(sum, float3(1.0, 2.0, 4.0));\n"
    "}\n";

static const char k_fixed_shader[] =
    "cbuffer Rows : register(b0) { float4 rows[25]; };\n"
    "float term(float2 place, float4 row) {\n"
    "    return (abs(place.x - row.x) + abs(place.y - row.y)) * row.z + row.w;\n"
    "}\n"
    "float pixel_main(float4 position : SV_Position) : SV_Target {\n"
    "    float2 place = floor(position.xy);\n"
    "    float sum = term(place, rows[1]) + term(place, rows[2]) + term(place, rows[3]);\n"
    "    sum += term(place, rows[4]) + term(place, rows[5]) + term(place, rows[6]);\n"
    "    sum += term(place, rows[7]) + term(place, rows[8]) + term(place, rows[9]);\n"
    "    sum += term(place, rows[10]) + term(place, rows[11]) + term(place, rows[12]);\n"
    "    sum += term(place, rows[13]) + term(place, rows[14]) + term(place, rows[15]);\n"
    "    sum += term(place, rows[16]) + term(place, rows[17]) + term(place, rows[18]);\n"
    "    sum += term(place, rows[19]) + term(place, rows[20]) + term(place, rows[21]);\n"
    "    sum += term(place, rows[22]) + term(place, rows[23]) + term(place, rows[24]);\n"
    "    return sum;\n"
    "}\n";

static const char k_probe_shader[] =
    "cbuffer Probe : register(b0) { float4 probe[32]; };\n"
    "float pixel_main(float4 position : SV_Position) : SV_Target {\n"
    "    return probe[uint(position.x) + 20u].x;\n"
    "}\n";

struct vertex {
    float corner[2];
    float position[3];
    uint8_t bones[4];
    uint8_t weights[4];
};

// What a child writes to its page for one scene. A time of the graphics chip is 0 when no pass
// gave one that makes sense.
struct scene_report {
    uint32_t draws;
    uint32_t picture;
    uint32_t drawn;
    uint64_t chip_us;
    uint64_t clock_us;
};

struct report {
    struct scene_report scenes[SCENES];
    float past_the_end;
    char adapter[128];
    char message[512];
};

_Static_assert(sizeof(struct report) <= PP_CHILD_PAGE_BYTES, "the report fits the child's page");

#define RELEASE(object)                                                                            \
    do {                                                                                           \
        if ((object) != NULL) {                                                                    \
            (void)IUnknown_Release((IUnknown *)(object));                                          \
            (object) = NULL;                                                                       \
        }                                                                                          \
    } while (0)

// ---- the child's device and what it draws ----

// A scene, ready to draw: its shaders, its constants, and its target with a copy to read.
struct scene {
    ID3D11VertexShader *vertex_shader;
    ID3D11PixelShader *pixel_shader;
    ID3D11Buffer *constants;
    ID3D11Buffer *vertices;
    ID3D11InputLayout *layout;
    ID3D11Texture2D *target;
    ID3D11Texture2D *copy;
    ID3D11RenderTargetView *view;
    UINT width;
    UINT height;
    UINT vertex_count;
};

// Everything ends with the child's process, so a child releases only what is in its way.
struct graphics {
    ID3D11Device *device;
    ID3D11DeviceContext *context;
    ID3D11BlendState *maximum;
    ID3D11Query *disjoint;
    ID3D11Query *start;
    ID3D11Query *end;
    ID3D11Query *done;
    struct pp_calls calls;
    struct report *report;
};

static bool open_device(struct graphics *graphics, bool warp) {
    const D3D_DRIVER_TYPE type = warp ? D3D_DRIVER_TYPE_WARP : D3D_DRIVER_TYPE_HARDWARE;
    if (!PP_CALL(&graphics->calls, "D3D11CreateDevice",
                 D3D11CreateDevice(NULL, type, NULL, 0U, NULL, 0U, D3D11_SDK_VERSION,
                                   &graphics->device, NULL, &graphics->context))) {
        return false;
    }
    IDXGIDevice *dxgi = NULL;
    IDXGIAdapter *adapter = NULL;
    DXGI_ADAPTER_DESC desc;
    memset(&desc, 0, sizeof desc);
    if (SUCCEEDED(
            ID3D11Device_QueryInterface(graphics->device, &IID_IDXGIDevice, (void **)&dxgi)) &&
        SUCCEEDED(IDXGIDevice_GetAdapter(dxgi, &adapter)) &&
        SUCCEEDED(IDXGIAdapter_GetDesc(adapter, &desc))) {
        // The name is ASCII on every device that this runs on; another character becomes '?'.
        for (size_t index = 0U; index + 1U < sizeof graphics->report->adapter; index++) {
            const WCHAR character = desc.Description[index];
            if (character == 0) {
                break;
            }
            graphics->report->adapter[index] =
                (character >= 32 && character < 127) ? (char)character : '?';
        }
    }
    RELEASE(adapter);
    RELEASE(dxgi);

    D3D11_BLEND_DESC blend;
    memset(&blend, 0, sizeof blend);
    blend.RenderTarget[0] = (D3D11_RENDER_TARGET_BLEND_DESC){
        .BlendEnable = TRUE,
        .SrcBlend = D3D11_BLEND_ONE,
        .DestBlend = D3D11_BLEND_ONE,
        .BlendOp = D3D11_BLEND_OP_MAX,
        .SrcBlendAlpha = D3D11_BLEND_ONE,
        .DestBlendAlpha = D3D11_BLEND_ONE,
        .BlendOpAlpha = D3D11_BLEND_OP_MAX,
        .RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_ALL,
    };
    const D3D11_QUERY_DESC disjoint = {.Query = D3D11_QUERY_TIMESTAMP_DISJOINT};
    const D3D11_QUERY_DESC timestamp = {.Query = D3D11_QUERY_TIMESTAMP};
    const D3D11_QUERY_DESC event = {.Query = D3D11_QUERY_EVENT};
    return PP_CALL(&graphics->calls, "CreateBlendState",
                   ID3D11Device_CreateBlendState(graphics->device, &blend, &graphics->maximum)) &&
           PP_CALL(&graphics->calls, "CreateQuery(disjoint)",
                   ID3D11Device_CreateQuery(graphics->device, &disjoint, &graphics->disjoint)) &&
           PP_CALL(&graphics->calls, "CreateQuery(start)",
                   ID3D11Device_CreateQuery(graphics->device, &timestamp, &graphics->start)) &&
           PP_CALL(&graphics->calls, "CreateQuery(end)",
                   ID3D11Device_CreateQuery(graphics->device, &timestamp, &graphics->end)) &&
           PP_CALL(&graphics->calls, "CreateQuery(done)",
                   ID3D11Device_CreateQuery(graphics->device, &event, &graphics->done));
}

// Compiles one shader. The compiler's own words go into the report, for the parent to print.
static ID3DBlob *compile(struct graphics *graphics, const char *source, const char *entry,
                         const char *target) {
    ID3DBlob *code = NULL;
    ID3DBlob *errors = NULL;
    const bool compiled =
        PP_CALL(&graphics->calls, "D3DCompile",
                D3DCompile(source, strlen(source), NULL, NULL, NULL, entry, target,
                           D3DCOMPILE_OPTIMIZATION_LEVEL3, 0U, &code, &errors));
    if (!compiled && errors != NULL) {
        (void)snprintf(graphics->report->message, sizeof graphics->report->message, "%.*s",
                       (int)ID3D10Blob_GetBufferSize(errors),
                       (const char *)ID3D10Blob_GetBufferPointer(errors));
    }
    RELEASE(errors);
    return code;
}

static bool make_buffer(struct graphics *graphics, UINT bind, const void *data, size_t bytes,
                        ID3D11Buffer **buffer) {
    const D3D11_BUFFER_DESC desc = {
        .ByteWidth = (UINT)bytes,
        .Usage = D3D11_USAGE_IMMUTABLE,
        .BindFlags = bind,
    };
    const D3D11_SUBRESOURCE_DATA initial = {.pSysMem = data};
    return PP_CALL(&graphics->calls, "CreateBuffer",
                   ID3D11Device_CreateBuffer(graphics->device, &desc, &initial, buffer));
}

static bool make_target(struct graphics *graphics, struct scene *scene, UINT width, UINT height) {
    D3D11_TEXTURE2D_DESC desc = {
        .Width = width,
        .Height = height,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R32_FLOAT,
        .SampleDesc = {.Count = 1U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_RENDER_TARGET,
    };
    scene->width = width;
    scene->height = height;
    if (!PP_CALL(&graphics->calls, "CreateTexture2D(target)",
                 ID3D11Device_CreateTexture2D(graphics->device, &desc, NULL, &scene->target)) ||
        !PP_CALL(&graphics->calls, "CreateRenderTargetView",
                 ID3D11Device_CreateRenderTargetView(
                     graphics->device, (ID3D11Resource *)scene->target, NULL, &scene->view))) {
        return false;
    }
    desc.Usage = D3D11_USAGE_STAGING;
    desc.BindFlags = 0U;
    desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    return PP_CALL(&graphics->calls, "CreateTexture2D(copy)",
                   ID3D11Device_CreateTexture2D(graphics->device, &desc, NULL, &scene->copy));
}

// Makes the pixel shader and, with it, the vertex shader that covers the target.
static bool make_cover_shaders(struct graphics *graphics, struct scene *scene,
                               const char *pixel_source) {
    ID3DBlob *vertex = compile(graphics, k_cover_shader, "vertex_main", "vs_4_0");
    ID3DBlob *pixel =
        vertex != NULL ? compile(graphics, pixel_source, "pixel_main", "ps_4_0") : NULL;
    const bool made =
        (pixel != NULL &&
         PP_CALL(&graphics->calls, "CreateVertexShader",
                 ID3D11Device_CreateVertexShader(
                     graphics->device, ID3D10Blob_GetBufferPointer(vertex),
                     ID3D10Blob_GetBufferSize(vertex), NULL, &scene->vertex_shader)) &&
         PP_CALL(&graphics->calls, "CreatePixelShader",
                 ID3D11Device_CreatePixelShader(
                     graphics->device, ID3D10Blob_GetBufferPointer(pixel),
                     ID3D10Blob_GetBufferSize(pixel), NULL, &scene->pixel_shader))) != 0;
    scene->vertex_count = 3U;
    RELEASE(pixel);
    RELEASE(vertex);
    return made;
}

// The next number of a xorshift sequence, so that every run has the same scenes.
static unsigned next_number(unsigned *state, unsigned below) {
    unsigned value = *state;
    value ^= value << 13U;
    value ^= value >> 17U;
    value ^= value << 5U;
    *state = value;
    return value % below;
}

static float next_float(unsigned *state, unsigned below) {
    return (float)next_number(state, below);
}

static bool make_mesh(struct graphics *graphics, struct scene *scene, unsigned *state) {
    // The two triangles of a cell, as pixels from its top left corner, both clockwise on the
    // screen, which Direct3D takes for the front.
    static const float k_corners[CELL_VERTICES][2] = {
        {0.0F, 0.0F}, {2.0F, 0.0F}, {0.0F, 2.0F}, {2.0F, 0.0F}, {2.0F, 2.0F}, {0.0F, 2.0F},
    };
    static struct vertex mesh[MESH_VERTICES];
    for (unsigned index = 0U; index < MESH_VERTICES; index++) {
        const unsigned cell = index / CELL_VERTICES;
        struct vertex *vertex = &mesh[index];
        const float *corner = k_corners[index % CELL_VERTICES];
        const unsigned left_edge = (cell % CELLS) * 2U;
        const unsigned top_edge = (cell / CELLS) * 2U;
        vertex->corner[0] = (float)left_edge + corner[0];
        vertex->corner[1] = (float)top_edge + corner[1];
        for (unsigned axis = 0U; axis < 3U; axis++) {
            vertex->position[axis] = next_float(state, 16U);
        }
        // The weights are whole and add up to 8.
        unsigned left = 8U;
        for (unsigned bone = 0U; bone < 4U; bone++) {
            vertex->bones[bone] = (uint8_t)next_number(state, BONES);
            const unsigned weight = bone == 3U ? left : next_number(state, left + 1U);
            vertex->weights[bone] = (uint8_t)weight;
            left -= weight;
        }
    }
    scene->vertex_count = MESH_VERTICES;
    return make_buffer(graphics, D3D11_BIND_VERTEX_BUFFER, mesh, sizeof mesh, &scene->vertices);
}

static bool make_bones(struct graphics *graphics, struct scene *scene) {
    unsigned state = 0x2b0e5U;
    float rows[BONE_ROWS][4];
    for (unsigned row = 0U; row < BONE_ROWS; row++) {
        // Three factors from -3 to 3, and a shift that keeps every moved coordinate above 0.
        for (unsigned column = 0U; column < 3U; column++) {
            rows[row][column] = next_float(&state, 7U) - 3.0F;
        }
        rows[row][3] = 150.0F + next_float(&state, 100U);
    }
    static const D3D11_INPUT_ELEMENT_DESC k_elements[] = {
        {
            "CORNER",
            0U,
            DXGI_FORMAT_R32G32_FLOAT,
            0U,
            offsetof(struct vertex, corner),
            D3D11_INPUT_PER_VERTEX_DATA,
            0U,
        },
        {
            "POSITION",
            0U,
            DXGI_FORMAT_R32G32B32_FLOAT,
            0U,
            offsetof(struct vertex, position),
            D3D11_INPUT_PER_VERTEX_DATA,
            0U,
        },
        {
            "BONES",
            0U,
            DXGI_FORMAT_R8G8B8A8_UINT,
            0U,
            offsetof(struct vertex, bones),
            D3D11_INPUT_PER_VERTEX_DATA,
            0U,
        },
        {
            "WEIGHTS",
            0U,
            DXGI_FORMAT_R8G8B8A8_UINT,
            0U,
            offsetof(struct vertex, weights),
            D3D11_INPUT_PER_VERTEX_DATA,
            0U,
        },
    };
    ID3DBlob *vertex = compile(graphics, k_bones_shader, "vertex_main", "vs_4_0");
    ID3DBlob *pixel =
        vertex != NULL ? compile(graphics, k_bones_shader, "pixel_main", "ps_4_0") : NULL;
    const bool made =
        (pixel != NULL &&
         PP_CALL(&graphics->calls, "CreateVertexShader",
                 ID3D11Device_CreateVertexShader(
                     graphics->device, ID3D10Blob_GetBufferPointer(vertex),
                     ID3D10Blob_GetBufferSize(vertex), NULL, &scene->vertex_shader)) &&
         PP_CALL(&graphics->calls, "CreatePixelShader",
                 ID3D11Device_CreatePixelShader(
                     graphics->device, ID3D10Blob_GetBufferPointer(pixel),
                     ID3D10Blob_GetBufferSize(pixel), NULL, &scene->pixel_shader)) &&
         PP_CALL(&graphics->calls, "CreateInputLayout",
                 ID3D11Device_CreateInputLayout(
                     graphics->device, k_elements, 4U, ID3D10Blob_GetBufferPointer(vertex),
                     ID3D10Blob_GetBufferSize(vertex), &scene->layout))) != 0;
    RELEASE(pixel);
    RELEASE(vertex);
    return (made && make_mesh(graphics, scene, &state) &&
            make_buffer(graphics, D3D11_BIND_CONSTANT_BUFFER, rows, sizeof rows,
                        &scene->constants) &&
            make_target(graphics, scene, BONES_SIDE, BONES_SIDE)) != 0;
}

static bool make_lights(struct graphics *graphics, struct scene *scene) {
    unsigned state = 0x11947U;
    float rows[LIGHT_ROWS][4];
    memset(rows, 0, sizeof rows);
    // The first row holds the count as a whole number, not as a float.
    const uint32_t count[4] = {LIGHTS, 0U, 0U, 0U};
    memcpy(rows[0], count, sizeof count);
    for (unsigned light = 0U; light < LIGHTS; light++) {
        float *where = rows[1U + (light * 3U)];
        float *color = rows[2U + (light * 3U)];
        float *shape = rows[3U + (light * 3U)];
        // The reach is longer than the way to any pixel, so every light counts in every pixel.
        where[0] = next_float(&state, WIDTH);
        where[1] = next_float(&state, HEIGHT);
        where[2] = next_float(&state, 16U);
        where[3] = 2048.0F;
        for (unsigned channel = 0U; channel < 4U; channel++) {
            color[channel] = 1.0F + next_float(&state, 8U);
        }
        shape[0] = 1.0F + next_float(&state, 4U);
        shape[1] = next_float(&state, 16U);
    }
    return (make_cover_shaders(graphics, scene, k_lights_shader) &&
            make_buffer(graphics, D3D11_BIND_CONSTANT_BUFFER, rows, sizeof rows,
                        &scene->constants) &&
            make_target(graphics, scene, WIDTH, HEIGHT)) != 0;
}

static bool make_fixed(struct graphics *graphics, struct scene *scene) {
    unsigned state = 0x5f1edU;
    float rows[FIXED_ROWS][4];
    for (unsigned row = 0U; row < FIXED_ROWS; row++) {
        rows[row][0] = next_float(&state, WIDTH);
        rows[row][1] = next_float(&state, HEIGHT);
        rows[row][2] = 1.0F + next_float(&state, 7U);
        rows[row][3] = next_float(&state, 256U);
    }
    return (make_cover_shaders(graphics, scene, k_fixed_shader) &&
            make_buffer(graphics, D3D11_BIND_CONSTANT_BUFFER, rows, sizeof rows,
                        &scene->constants) &&
            make_target(graphics, scene, WIDTH, HEIGHT)) != 0;
}

// Binds the scene and clears its target. The draws that follow change no state.
static void bind_scene(struct graphics *graphics, const struct scene *scene) {
    ID3D11DeviceContext *context = graphics->context;
    const float clear[4] = {UNDRAWN, 0.0F, 0.0F, 0.0F};
    const D3D11_VIEWPORT viewport = {
        .Width = (float)scene->width,
        .Height = (float)scene->height,
        .MaxDepth = 1.0F,
    };
    const UINT stride = sizeof(struct vertex);
    const UINT offset = 0U;
    ID3D11DeviceContext_ClearRenderTargetView(context, scene->view, clear);
    ID3D11DeviceContext_OMSetRenderTargets(context, 1U, &scene->view, NULL);
    ID3D11DeviceContext_OMSetBlendState(context, graphics->maximum, NULL, 0xffffffffU);
    ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ID3D11DeviceContext_IASetInputLayout(context, scene->layout);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &scene->vertices, &stride, &offset);
    ID3D11DeviceContext_VSSetShader(context, scene->vertex_shader, NULL, 0U);
    ID3D11DeviceContext_VSSetConstantBuffers(context, 0U, 1U, &scene->constants);
    ID3D11DeviceContext_PSSetShader(context, scene->pixel_shader, NULL, 0U);
    ID3D11DeviceContext_PSSetConstantBuffers(context, 0U, 1U, &scene->constants);
}

// ---- one pass ----

// Waits for what the query has to say.
static bool wait_data(struct graphics *graphics, ID3D11Query *query, void *data, UINT size) {
    const LONGLONG end = pp_ticks_now() + pp_ticks_of_ms(WAIT_BOUND_MS);
    pp_calls_begin(&graphics->calls);
    HRESULT result = S_FALSE;
    while (result == S_FALSE && pp_ticks_now() < end) {
        result = ID3D11DeviceContext_GetData(graphics->context, (ID3D11Asynchronous *)query, data,
                                             size, 0U);
        if (result == S_FALSE) {
            // Giving up the core here can cost a whole time slice, which is as long as a pass.
            YieldProcessor();
        }
    }
    return pp_calls_note(&graphics->calls, "GetData", result == S_FALSE ? E_ABORT : result);
}

// One draw, the first timestamp, the draws, the second one. Gives both times in microseconds; the
// graphics chip's is 0 when its queries make no sense, which the queries of some devices do.
static bool measure(struct graphics *graphics, const struct scene *scene, unsigned draws,
                    uint64_t *chip_us, uint64_t *clock_us) {
    ID3D11DeviceContext *context = graphics->context;
    ID3D11DeviceContext_Begin(context, (ID3D11Asynchronous *)graphics->disjoint);
    const LONGLONG begin = pp_ticks_now();
    ID3D11DeviceContext_Draw(context, scene->vertex_count, 0U);
    ID3D11DeviceContext_End(context, (ID3D11Asynchronous *)graphics->start);
    ID3D11DeviceContext_Flush(context);
    for (unsigned draw = 0U; draw < draws; draw++) {
        ID3D11DeviceContext_Draw(context, scene->vertex_count, 0U);
    }
    ID3D11DeviceContext_End(context, (ID3D11Asynchronous *)graphics->end);
    ID3D11DeviceContext_End(context, (ID3D11Asynchronous *)graphics->disjoint);
    ID3D11DeviceContext_End(context, (ID3D11Asynchronous *)graphics->done);
    ID3D11DeviceContext_Flush(context);
    BOOL done = FALSE;
    if (!wait_data(graphics, graphics->done, &done, sizeof done)) {
        return false;
    }
    *clock_us = pp_ticks_to_us(pp_ticks_now() - begin);

    D3D11_QUERY_DATA_TIMESTAMP_DISJOINT disjoint = {0U, TRUE};
    UINT64 start = 0U;
    UINT64 end = 0U;
    if (!wait_data(graphics, graphics->disjoint, &disjoint, sizeof disjoint) ||
        !wait_data(graphics, graphics->start, &start, sizeof start) ||
        !wait_data(graphics, graphics->end, &end, sizeof end)) {
        return false;
    }
    *chip_us = 0U;
    if (!disjoint.Disjoint && disjoint.Frequency != 0U && end > start) {
        const uint64_t measured =
            (uint64_t)((double)(end - start) * 1000000.0 / (double)disjoint.Frequency);
        // The draws between the timestamps cannot take much longer than the whole pass.
        if (measured <= *clock_us + (*clock_us / 4U) + 1000U) {
            *chip_us = measured;
        }
    }
    return true;
}

// Times a few passes of so many draws. Gives the fastest, by the shorter of its two times, and the
// shortest time by the clock.
static bool try_draws(struct graphics *graphics, const struct scene *scene, unsigned draws,
                      uint64_t *fastest_us, uint64_t *fastest_clock_us) {
    *fastest_us = 0U;
    *fastest_clock_us = 0U;
    for (unsigned attempt = 0U; attempt < TRIES; attempt++) {
        uint64_t chip_us = 0U;
        uint64_t clock_us = 0U;
        if (!measure(graphics, scene, draws, &chip_us, &clock_us)) {
            return false;
        }
        const uint64_t time_us = chip_us != 0U && chip_us < clock_us ? chip_us : clock_us;
        if (attempt == 0U || time_us < *fastest_us) {
            *fastest_us = time_us;
        }
        if (attempt == 0U || clock_us < *fastest_clock_us) {
            *fastest_clock_us = clock_us;
        }
    }
    return true;
}

// The draws to try after so many draws took that long: more, towards PASS_AIM_US.
static unsigned more_draws(unsigned draws, uint64_t time_us) {
    uint64_t next = (uint64_t)draws * PASS_AIM_US / (time_us != 0U ? time_us : 1U);
    if (next > draws * GROWTH_MAX) {
        next = draws * GROWTH_MAX;
    }
    if (next <= draws) {
        next = draws + 1U;
    }
    return next < DRAWS_MAX ? (unsigned)next : DRAWS_MAX;
}

// How often the scene must be drawn for a pass to take about PASS_AIM_US. It goes by the fastest
// of a few tries, so that one slow pass, as the first ones of a software renderer are, does not
// make every later pass much too short.
static bool choose_draws(struct graphics *graphics, const struct scene *scene, unsigned *draws) {
    unsigned count = 1U;
    for (;;) {
        uint64_t time_us = 0U;
        uint64_t fastest_clock_us = 0U;
        if (!try_draws(graphics, scene, count, &time_us, &fastest_clock_us)) {
            return false;
        }
        if (time_us >= PASS_LEAST_US || fastest_clock_us >= PASS_MOST_US || count >= DRAWS_MAX) {
            *draws = count;
            return true;
        }
        count = more_draws(count, time_us);
    }
}

// Reads the target: a checksum (FNV-1a) of its pixels, and whether every one of them was drawn.
static bool read_picture(struct graphics *graphics, const struct scene *scene,
                         struct scene_report *report) {
    ID3D11DeviceContext_CopyResource(graphics->context, (ID3D11Resource *)scene->copy,
                                     (ID3D11Resource *)scene->target);
    D3D11_MAPPED_SUBRESOURCE mapped;
    if (!PP_CALL(&graphics->calls, "Map",
                 ID3D11DeviceContext_Map(graphics->context, (ID3D11Resource *)scene->copy, 0U,
                                         D3D11_MAP_READ, 0U, &mapped))) {
        return false;
    }
    uint32_t sum = 2166136261U;
    bool drawn = true;
    for (UINT row = 0U; row < scene->height; row++) {
        const uint8_t *bytes = (const uint8_t *)mapped.pData + ((size_t)row * mapped.RowPitch);
        for (size_t index = 0U; index < (size_t)scene->width * sizeof(float); index++) {
            sum = (sum ^ bytes[index]) * 16777619U;
        }
        for (UINT column = 0U; column < scene->width; column++) {
            float value = 0.0F;
            memcpy(&value, bytes + ((size_t)column * sizeof value), sizeof value);
            drawn = (drawn && value > UNDRAWN) != 0;
        }
    }
    ID3D11DeviceContext_Unmap(graphics->context, (ID3D11Resource *)scene->copy, 0U);
    report->picture = sum;
    report->drawn = drawn ? 1U : 0U;
    return true;
}

static bool run_scene(struct graphics *graphics, const struct scene *scene,
                      struct scene_report *report, unsigned draws) {
    bind_scene(graphics, scene);
    // The first draw of a process builds the pipeline, which no pass may pay for.
    uint64_t chip_us = 0U;
    uint64_t clock_us = 0U;
    if (!measure(graphics, scene, 1U, &chip_us, &clock_us) ||
        (draws == 0U && !choose_draws(graphics, scene, &draws)) ||
        !measure(graphics, scene, draws, &chip_us, &clock_us)) {
        return false;
    }
    report->draws = draws;
    for (unsigned pass = 0U; pass < PASSES; pass++) {
        if (!measure(graphics, scene, draws, &chip_us, &clock_us)) {
            return false;
        }
        if (chip_us != 0U && (report->chip_us == 0U || chip_us < report->chip_us)) {
            report->chip_us = chip_us;
        }
        if (report->clock_us == 0U || clock_us < report->clock_us) {
            report->clock_us = clock_us;
        }
    }
    return read_picture(graphics, scene, report);
}

// Reads a row past the bound range of a buffer, by a computed row. Gives what the shader got.
static bool probe_past_the_end(struct graphics *graphics, float *got) {
    ID3D11DeviceContext1 *context = NULL;
    if (!PP_CALL(&graphics->calls, "QueryInterface(ID3D11DeviceContext1)",
                 ID3D11DeviceContext_QueryInterface(graphics->context, &IID_ID3D11DeviceContext1,
                                                    (void **)&context))) {
        return false;
    }
    float rows[PROBE_ROWS][4];
    memset(rows, 0, sizeof rows);
    rows[PROBE_ROW][0] = PROBE_VALUE;
    struct scene scene;
    memset(&scene, 0, sizeof scene);
    bool good =
        (make_cover_shaders(graphics, &scene, k_probe_shader) &&
         make_buffer(graphics, D3D11_BIND_CONSTANT_BUFFER, rows, sizeof rows, &scene.constants) &&
         make_target(graphics, &scene, 1U, 1U)) != 0;
    if (good) {
        bind_scene(graphics, &scene);
        const UINT first = 0U;
        const UINT count = PROBE_BOUND_ROWS;
        ID3D11DeviceContext1_PSSetConstantBuffers1(context, 0U, 1U, &scene.constants, &first,
                                                   &count);
        ID3D11DeviceContext_Draw(graphics->context, scene.vertex_count, 0U);
        ID3D11DeviceContext_CopyResource(graphics->context, (ID3D11Resource *)scene.copy,
                                         (ID3D11Resource *)scene.target);
        D3D11_MAPPED_SUBRESOURCE mapped;
        good = PP_CALL(&graphics->calls, "Map(probe)",
                       ID3D11DeviceContext_Map(graphics->context, (ID3D11Resource *)scene.copy, 0U,
                                               D3D11_MAP_READ, 0U, &mapped));
        if (good) {
            memcpy(got, mapped.pData, sizeof *got);
            ID3D11DeviceContext_Unmap(graphics->context, (ID3D11Resource *)scene.copy, 0U);
        }
    }
    RELEASE(context);
    return good;
}

// ---- the child ----

// Reads the option that the parent gave: "c" for the graphics card or "w" for WARP, and the draws
// of the three scenes, each 0 when this child has to choose it.
static bool read_option(const char *option, bool *warp, unsigned draws[SCENES]) {
    if (option[0] != 'c' && option[0] != 'w') {
        return false;
    }
    *warp = option[0] == 'w';
    const char *text = option + 1;
    for (unsigned scene = 0U; scene < SCENES; scene++) {
        if (*text != ':') {
            return false;
        }
        text++;
        unsigned value = 0U;
        while (*text >= '0' && *text <= '9' && value <= DRAWS_MAX) {
            value = (value * 10U) + (unsigned)(*text - '0');
            text++;
        }
        if (value > DRAWS_MAX) {
            return false;
        }
        draws[scene] = value;
    }
    return *text == '\0';
}

static int run_child(int argc, char **argv) {
    struct pp_child_self self;
    bool warp = false;
    unsigned draws[SCENES] = {0U, 0U, 0U};
    if (!pp_child_self_open(&self, PROGRAM, argc, argv) ||
        !read_option(self.option, &warp, draws)) {
        return PP_CHILD_EXIT_SETUP;
    }
    struct graphics graphics;
    memset(&graphics, 0, sizeof graphics);
    graphics.report = self.page;
    struct scene scenes[SCENES];
    memset(scenes, 0, sizeof scenes);
    if (!open_device(&graphics, warp) || !make_bones(&graphics, &scenes[SCENE_BONES]) ||
        !make_lights(&graphics, &scenes[SCENE_LIGHTS]) ||
        !make_fixed(&graphics, &scenes[SCENE_FIXED]) || !pp_child_self_ready(&self)) {
        return pp_child_self_fail(&self, &graphics.calls);
    }
    if (!probe_past_the_end(&graphics, &graphics.report->past_the_end)) {
        return pp_child_self_fail(&self, &graphics.calls);
    }
    for (unsigned scene = 0U; scene < SCENES; scene++) {
        if (!run_scene(&graphics, &scenes[scene], &graphics.report->scenes[scene], draws[scene])) {
            return pp_child_self_fail(&self, &graphics.calls);
        }
    }
    return 0;
}

// ---- the parent ----

// Sets DXMT_CONFIG for the next child: what it was, and then the option.
static bool set_config(struct pp_test_run *run, const char *before, bool checked) {
    char value[CONFIG_BYTES];
    const int length = snprintf(value, sizeof value, "%s;%s=%s", before, CONFIG_OPTION,
                                checked ? "True" : "False");
    return (pp_test_check(run, (length > 0 && (size_t)length < sizeof value) != 0,
                          "DXMT_CONFIG stays short enough for DXMT to read") &&
            pp_test_check(run, SetEnvironmentVariableA(CONFIG_NAME, value) != FALSE,
                          "DXMT_CONFIG is set for the child")) != 0;
}

// Runs the child of one place and takes its report.
static bool run_one(struct pp_test_run *run, unsigned place, bool warp,
                    const unsigned draws[SCENES], struct report *report) {
    char option[64];
    (void)snprintf(option, sizeof option, "%c:%u:%u:%u", warp ? 'w' : 'c', draws[SCENE_BONES],
                   draws[SCENE_LIGHTS], draws[SCENE_FIXED]);
    struct pp_child child;
    if (!pp_child_start(run, &child, "child", place + 1U, option)) {
        return false;
    }
    const bool ended =
        (pp_child_wait_ready(run, &child) && pp_child_ends_with(run, &child, 0U)) != 0;
    memcpy(report, child.page, sizeof *report);
    report->adapter[sizeof report->adapter - 1U] = '\0';
    report->message[sizeof report->message - 1U] = '\0';
    if (!ended && report->message[0] != '\0') {
        pp_test_line(run, PROGRAM ": the compiler said: %s", report->message);
    }
    pp_child_release(&child);
    return ended;
}

// The fastest time of the children of one way, or 0 when none of them has one.
static uint64_t fastest(const struct report reports[CHILDREN], unsigned scene, bool checked,
                        bool chip, uint64_t *slowest) {
    uint64_t best = 0U;
    *slowest = 0U;
    for (unsigned place = 0U; place < CHILDREN; place++) {
        const struct scene_report *one = &reports[place].scenes[scene];
        const uint64_t time = chip ? one->chip_us : one->clock_us;
        if (k_checked[place] != checked || time == 0U) {
            continue;
        }
        if (best == 0U || time < best) {
            best = time;
        }
        if (time > *slowest) {
            *slowest = time;
        }
    }
    return best;
}

// The line of one kind of time of one scene, with the slowest child of each way, which shows how
// much of a difference is noise.
static void print_times(struct pp_test_run *run, const struct report reports[CHILDREN],
                        unsigned scene, bool chip) {
    uint64_t slow_with = 0U;
    uint64_t slow_without = 0U;
    const uint64_t with = fastest(reports, scene, true, chip, &slow_with);
    const uint64_t without = fastest(reports, scene, false, chip, &slow_without);
    const char *kind = chip ? "" : " by the clock";
    if (with == 0U || without == 0U) {
        pp_test_line(run, "info: %s%s: no time from the graphics chip", k_scene_names[scene], kind);
        return;
    }
    const double percent = ((double)with - (double)without) * 100.0 / (double)without;
    pp_test_line(run,
                 "info: %s%s: %.2f ms with the check, %.2f ms without, %.1f %% %s (the slowest of "
                 "%u children: %.2f and %.2f ms)",
                 k_scene_names[scene], kind, (double)with / 1000.0, (double)without / 1000.0,
                 percent < 0.0 ? -percent : percent, percent < 0.0 ? "less" : "more",
                 CHILDREN_OF_A_WAY, (double)slow_with / 1000.0, (double)slow_without / 1000.0);
}

static void judge_pictures(struct pp_test_run *run, const struct report reports[CHILDREN],
                           bool wrong_value) {
    for (unsigned scene = 0U; scene < SCENES; scene++) {
        const uint32_t expected =
            reports[0].scenes[scene].picture ^ (wrong_value && scene == 0U ? 1U : 0U);
        bool same = true;
        for (unsigned place = 0U; place < CHILDREN; place++) {
            const struct scene_report *one = &reports[place].scenes[scene];
            if (one->drawn == 0U || one->picture != expected) {
                same = false;
                pp_test_line(run, PROGRAM ": %s: child %u, %s the check, drew %08x%s, not %08x",
                             k_scene_names[scene], place + 1U,
                             k_checked[place] ? "with" : "without", one->picture,
                             one->drawn != 0U ? "" : " with pixels left out", expected);
            }
        }
        (void)pp_test_check(run, same, "every child draws the same picture");
        pp_test_line(run, PROGRAM ": %s: the same picture with and without the check: %s",
                     k_scene_names[scene], pp_test_verdict(same));
    }
}

static void run_parent(struct pp_test_run *run, bool warp, bool wrong_value) {
    char before[CONFIG_BYTES];
    SetLastError(ERROR_SUCCESS);
    const DWORD length = GetEnvironmentVariableA(CONFIG_NAME, before, sizeof before);
    if (length == 0U) {
        before[0] = '\0';
    }
    if (!pp_test_check(run, length < sizeof before, "DXMT_CONFIG is short enough to add to")) {
        return;
    }
    static struct report reports[CHILDREN];
    unsigned draws[SCENES] = {0U, 0U, 0U};
    unsigned ended = 0U;
    pp_test_line(run, PROGRAM ": %u children, with the check and without it in turn", CHILDREN);
    while (ended < CHILDREN && set_config(run, before, k_checked[ended]) &&
           run_one(run, ended, warp, draws, &reports[ended])) {
        for (unsigned scene = 0U; scene < SCENES; scene++) {
            draws[scene] = reports[0].scenes[scene].draws;
        }
        ended++;
    }
    const bool all = ended == CHILDREN;
    (void)pp_test_check(run, all, "every child ends well");
    pp_test_line(run, PROGRAM ": every child ended well: %s", pp_test_verdict(all));
    if (!all) {
        return;
    }
    judge_pictures(run, reports, wrong_value);
    pp_test_line(run, "info: the device is %s%s", reports[0].adapter, warp ? ", by WARP" : "");
    // The first child checks the reads and the second does not.
    pp_test_line(run, "info: past the bound range: %.0f with the check, %.0f without",
                 (double)reports[0].past_the_end, (double)reports[1].past_the_end);
    if (reports[0].past_the_end == reports[1].past_the_end) {
        pp_test_line(run,
                     "info: the option changed nothing there, so the times below show only noise");
    }
    for (unsigned scene = 0U; scene < SCENES; scene++) {
        pp_test_line(run, "info: %s: %u draws a pass, picture %08x", k_scene_names[scene],
                     draws[scene], reports[0].scenes[scene].picture);
        print_times(run, reports, scene, true);
        print_times(run, reports, scene, false);
    }
}

int main(int argc, char **argv) {
    if (argc > 1 && strcmp(argv[1], "child") == 0) {
        return run_child(argc, argv);
    }
    struct pp_test_run run = {PROGRAM, 0U, false};
    pp_test_line(&run, PROGRAM ": an %s build", PP_TEST_ARCHITECTURE);
    bool warp = false;
    bool wrong_value = false;
    for (int index = 1; index < argc; index++) {
        if (strcmp(argv[index], "--warp") == 0) {
            warp = true;
        } else if (strcmp(argv[index], "--wrong-value") == 0) {
            wrong_value = true;
        } else {
            (void)pp_test_check(&run, false, "the arguments are --warp and --wrong-value");
            return pp_test_finish(&run, 0);
        }
    }
    run_parent(&run, warp, wrong_value);
    return pp_test_finish(&run, 0);
}
