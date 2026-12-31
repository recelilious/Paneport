// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// d3d11_stages.exe: geometry shaders, tessellation and stream output on Direct3D 11, as large 3D
// games use them, with every picture and buffer read back and compared with what Direct3D's rules
// give. It has no window and no swap chain: it draws into textures of its own. The arguments name
// rows and steps; without one the first five rows run.
//
//   geometry      geometry shaders that make quads of points and strips, read textures and buffers,
//                 take every kind of draw call, lines, adjacency and a strip that is cut
//   layers        one draw into several layers: an array, a cube map, depth slices and viewports.
//                 The argument layers-pass runs the one step of a geometry shader that only passes
//                 its triangles on to a layer
//   tessellation  triangle and quad domains with every partitioning, culled patches, factors from a
//                 buffer, displacement, every kind of draw call, patches of one point, and draws
//                 between which only the index format or only the input layout changes
//   stream        stream output of vertex shader code: into buffers that are then drawn from and
//                 fed to itself, with several buffers and layouts, draws that follow each other or
//                 a command list, buffers that are too small, passes without a target, DrawAuto
//                 and the queries that count
//   mixed         normal, geometry and tessellation draws in turn in one pass, with depth, in a
//                 command list and before a stream output draw
//   gaps          what games use and DXMT gets wrong, leaves out or refuses. Not run
//                 unless named. Each step has a device of its own and a name that runs it alone:
//                 gap-wire, gap-cascades, gap-fine, gap-tess-geometry, gap-primitive-id,
//                 gap-instances, gap-large, gap-points, gap-so-geometry, gap-so-strip and
//                 gap-so-loop. gap-short, a patch draw with too few points, runs by its name
//                 alone, because a DXMT before its repair may hang the GPU with it
//
// Each step ends in one of three words. pass: everything judged is right. left out: nothing of the
// step was drawn or written, and the normal draws around it are right. fail, in the row gaps
// wrong: anything else.
//
//   --warp         uses Microsoft's software device
//   --wrong-value  the first comparison of the run that counts expects another value, so that
//                  the run must fail
//   --survive      a step may be left out, and a gap step may be left out or wrong, without
//                  failing the run. The normal draws and the device must be right all the same
//
// Each row and each step prints a line before it draws, so that a crash names it, and one with its
// verdict. A shader that does not compile fails only its step.

#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11.h>

#include "d3d11_quads.h"
#include "test_output.h"

// The side of the targets of the draws, and of one of their cells. The top row of cells holds the
// normal draws of a frame, so the steps draw below it.
#define SIDE 64U
#define CELL 8U
#define CELLS_ACROSS (SIDE / CELL)
#define PIXELS ((size_t)SIDE * SIDE)
#define PICTURE_BYTES (PIXELS * PP_QUADS_PIXEL_BYTES)

// The cells of the normal draws: before a step's draws, after them and in a later frame.
#define CELL_BEFORE 0U
#define CELL_LATER 3U
#define CELL_AFTER 7U

// How many wrong values of one row are printed. The others only count.
#define PRINTED_FAILURES_MAX 12U

// How long a query may take.
#define QUERY_LIMIT_MS 10000U

// What a buffer holds where nothing wrote it.
#define FILL 0xABABABABU

// A pixel counts n draws of one unit of red when it is within this of n times the unit.
#define COUNT_UNIT 40U
#define COUNT_TOLERANCE 2U

#define VALUES 16U
#define TEXT_MAX 16384U

static const struct pp_quads_color background = {20U, 40U, 90U, 255U};
static const struct pp_quads_color nothing = {0U, 0U, 0U, 0U};
static const struct pp_quads_color one_draw = {COUNT_UNIT, 0U, 0U, 0U};
static const struct pp_quads_color before_color = {220U, 120U, 10U, 255U};
static const struct pp_quads_color after_color = {10U, 220U, 150U, 255U};
static const struct pp_quads_color later_color = {150U, 30U, 210U, 255U};

struct options {
    bool warp;
    bool wrong_value;
    bool survive;
    bool pass_only;
    unsigned rows;
    // The steps of the row gaps that run.
    unsigned gaps;
};

// What all rows use, and what the step that runs has come to.
struct stages {
    struct pp_test_run *run;
    struct pp_quads_gpu gpu;
    struct pp_quads_texture screen;
    struct pp_quads_texture counts;
    ID3D11Buffer *constants;
    ID3D11VertexShader *place_shader;
    ID3D11PixelShader *color_shader;
    ID3D11BlendState *additive;
    ID3D11SamplerState *nearest;
    bool warp;
    bool wrong_value;
    bool survive;
    bool pass_only;
    // The step is one of the row gaps.
    bool gap;
    unsigned gaps;
    const char *row;
    const char *step;
    unsigned printed;
    // The parts of the step that drew what they should, that drew nothing and that are wrong.
    unsigned drawn;
    unsigned missing;
    unsigned wrong;
    // The shaders of the step that did not compile and the objects of it that were not made.
    unsigned cannot;
    bool normal_wrong;
    // The failures of the run when the step began.
    unsigned failures_before;
};

// ---- Shaders --------------------------------------------------------------------------------

// What every row's text starts with. vs_place and ps_color draw the normal quads.
static const char base_hlsl[] =
    "cbuffer values : register(b0) {\n"
    "    float4 value[16];\n"
    "};\n"
    "struct shaded {\n"
    "    float4 position : SV_POSITION;\n"
    "    float4 color : COLOR0;\n"
    "};\n"
    "struct pointed {\n"
    "    nointerpolation uint which : WHICH;\n"
    "};\n"
    "float4 to_clip(float2 at, float depth) {\n"
    "    return float4(at.x / 32.0 - 1.0, 1.0 - at.y / 32.0,\n"
    "                  depth, 1.0);\n"
    "}\n"
    "float2 corner_of(uint corner) {\n"
    "    return float2(corner & 1, corner >> 1);\n"
    "}\n"
    "uint list_corner(uint vertex) {\n"
    "    return vertex < 3 ? vertex : (vertex == 5 ? 3 : 5 - vertex);\n"
    "}\n"
    "float2 cell_at(uint cell) {\n"
    "    return float2(cell % 8, cell / 8) * 8.0;\n"
    "}\n"
    "shaded quad_corner(float2 at, float2 size, uint corner,\n"
    "                   float depth, float4 color) {\n"
    "    shaded result;\n"
    "    result.position = to_clip(at + corner_of(corner) * size,\n"
    "                              depth);\n"
    "    result.color = color;\n"
    "    return result;\n"
    "}\n"
    "shaded vs_place(uint vertex : SV_VertexID) {\n"
    "    float2 at = lerp(value[0].xy, value[0].zw, corner_of(vertex));\n"
    "    shaded result;\n"
    "    result.position = to_clip(at, value[2].x);\n"
    "    result.color = value[1];\n"
    "    return result;\n"
    "}\n"
    "pointed vs_point(uint vertex : SV_VertexID) {\n"
    "    pointed result;\n"
    "    result.which = vertex;\n"
    "    return result;\n"
    "}\n"
    "float4 ps_color(shaded input) : SV_TARGET {\n"
    "    return input.color;\n"
    "}\n";

static const char quads_hlsl[] =
    "Texture2D texels : register(t0);\n"
    "StructuredBuffer<uint> places : register(t1);\n"
    "SamplerState nearest : register(s0);\n"
    "[maxvertexcount(4)]\n"
    "void gs_quads(point pointed input[1], uint id : SV_PrimitiveID,\n"
    "              inout TriangleStream<shaded> stream) {\n"
    "    float2 middle = cell_at(input[0].which + 8) + 4.0;\n"
    "    float reach = value[0].x;\n"
    "    float4 color = float4((4 * id + 3) / 255.0, 200.0 / 255.0, 60.0 / 255.0, 1.0);\n"
    "    if (id % 5 != 4) {\n"
    "        [unroll] for (uint c = 0; c < 4; c++) {\n"
    "            stream.Append(quad_corner(middle - reach, reach * 2.0, c, 0.0, color));\n"
    "        }\n"
    "    }\n"
    "}\n"
    "[maxvertexcount(128)]\n"
    "void gs_strips(point pointed input[1], inout TriangleStream<shaded> stream) {\n"
    "    [unroll] for (uint quad = 0; quad < 32; quad++) {\n"
    "        float4 color = float4((7 * quad + 5) / 255.0, 90.0 / 255.0,\n"
    "                              (250 - 7 * quad) / 255.0, 1.0);\n"
    "        [unroll] for (uint c = 0; c < 4; c++) {\n"
    "            stream.Append(quad_corner(cell_at(8 + quad) + 1.0, 6.0, c, 0.0, color));\n"
    "        }\n"
    "        stream.RestartStrip();\n"
    "    }\n"
    "}\n"
    "[maxvertexcount(4)]\n"
    "void gs_reads(point pointed input[1], inout TriangleStream<shaded> stream) {\n"
    "    uint quad = input[0].which + (uint)value[1].x;\n"
    "    uint cell = places[quad];\n"
    "    float4 color;\n"
    "    if (quad < 4) {\n"
    "        color = texels.Load(int3(quad, 0, 0));\n"
    "    } else {\n"
    "        float2 at = float2(((float)quad - 3.5) / 4.0, 0.75);\n"
    "        color = texels.SampleLevel(nearest, at, 0.0);\n"
    "    }\n"
    "    [unroll] for (uint c = 0; c < 4; c++) {\n"
    "        stream.Append(quad_corner(cell_at(cell) + 1.0, 6.0, c, 0.0, color));\n"
    "    }\n"
    "}\n";

static const char calls_hlsl[] =
    "struct numbered {\n"
    "    nointerpolation uint number : NUMBER;\n"
    "    nointerpolation uint offset : OFFSET;\n"
    "    nointerpolation uint mark : MARK;\n"
    "};\n"
    "numbered vs_numbered(uint number : NUMBER, uint2 instance : INSTANCE) {\n"
    "    numbered result;\n"
    "    result.number = number;\n"
    "    result.offset = instance.x;\n"
    "    result.mark = instance.y;\n"
    "    return result;\n"
    "}\n"
    "[maxvertexcount(4)]\n"
    "void gs_calls(point numbered input[1], uint id : SV_PrimitiveID,\n"
    "              inout TriangleStream<shaded> stream) {\n"
    "    uint band = (uint)value[0].x;\n"
    "    uint columns = (uint)value[0].y;\n"
    "    uint place = input[0].number + input[0].offset;\n"
    "    float2 at = float2(place % columns, place / columns) * value[0].z;\n"
    "    at += float2(1.0, 9.0 + 14.0 * band);\n"
    "    float4 color = float4((6 * id + 10) / 255.0, input[0].mark / 255.0,\n"
    "                          (60 * band + 30) / 255.0, 1.0);\n"
    "    [unroll] for (uint c = 0; c < 4; c++) {\n"
    "        stream.Append(quad_corner(at, value[0].w, c, 0.0, color));\n"
    "    }\n"
    "}\n"
    "struct celled {\n"
    "    nointerpolation uint cell : CELL;\n"
    "    nointerpolation uint number : NUMBER;\n"
    "};\n"
    "celled vs_celled(uint cell : CELL, uint number : NUMBER) {\n"
    "    celled result;\n"
    "    result.cell = cell;\n"
    "    result.number = number;\n"
    "    return result;\n"
    "}\n"
    "[maxvertexcount(4)]\n"
    "void gs_ends(line celled input[2], uint id : SV_PrimitiveID,\n"
    "             inout TriangleStream<shaded> stream) {\n"
    "    uint third = value[0].x > 0.5 ? 6 * id + 5 : 77;\n"
    "    float4 color = float4(input[0].number / 255.0, input[1].number / 255.0,\n"
    "                          third / 255.0, 1.0);\n"
    "    [unroll] for (uint c = 0; c < 4; c++) {\n"
    "        stream.Append(quad_corner(cell_at(input[0].cell) + 1.0, 6.0, c, 0.0, color));\n"
    "    }\n"
    "}\n"
    "[maxvertexcount(4)]\n"
    "void gs_neighbors(triangleadj celled input[6], uint id : SV_PrimitiveID,\n"
    "                  inout TriangleStream<shaded> stream) {\n"
    "    float4 color = float4(input[1].number / 255.0, input[3].number / 255.0,\n"
    "                          input[5].number / 255.0, (id + 100) / 255.0);\n"
    "    [unroll] for (uint c = 0; c < 4; c++) {\n"
    "        stream.Append(quad_corner(cell_at(input[0].cell) + 1.0, 6.0, c, 0.0, color));\n"
    "    }\n"
    "}\n";

static const char layers_hlsl[] =
    "struct layered {\n"
    "    float4 position : SV_POSITION;\n"
    "    float4 color : COLOR0;\n"
    "    nointerpolation uint layer : SV_RenderTargetArrayIndex;\n"
    "};\n"
    "struct deep {\n"
    "    float4 position : SV_POSITION;\n"
    "    nointerpolation uint layer : SV_RenderTargetArrayIndex;\n"
    "};\n"
    "struct viewported {\n"
    "    float4 position : SV_POSITION;\n"
    "    float4 color : COLOR0;\n"
    "    nointerpolation uint viewport : SV_ViewportArrayIndex;\n"
    "};\n"
    "struct sliced {\n"
    "    float4 position : SV_POSITION;\n"
    "    float4 color : COLOR0;\n"
    "    nointerpolation uint slice : LAYER;\n"
    "};\n"
    "TextureCube sky : register(t0);\n"
    "SamplerState nearest : register(s0);\n"
    "shaded vs_square(uint vertex : SV_VertexID) {\n"
    "    float2 at = lerp(value[0].xy, value[0].zw, corner_of(list_corner(vertex)));\n"
    "    shaded result;\n"
    "    result.position = to_clip(at, 0.0);\n"
    "    result.color = value[1];\n"
    "    return result;\n"
    "}\n"
    "[maxvertexcount(12)]\n"
    "void gs_array(triangle shaded input[3], inout TriangleStream<layered> stream) {\n"
    "    [unroll] for (uint layer = 0; layer < 4; layer++) {\n"
    "        float shift = layer * 8.0 / 32.0;\n"
    "        [unroll] for (uint v = 0; v < 3; v++) {\n"
    "            layered result;\n"
    "            result.position = input[v].position + float4(shift, -shift, 0.0, 0.0);\n"
    "            result.color = float4(0.0, (200 - 40 * layer) / 255.0, 80.0 / 255.0, 1.0);\n"
    "            result.layer = layer;\n"
    "            stream.Append(result);\n"
    "        }\n"
    "        stream.RestartStrip();\n"
    "    }\n"
    "}\n"
    "float4 ps_layered(layered input) : SV_TARGET {\n"
    "    return float4((60 * input.layer + 20) / 255.0, input.color.g, input.color.b, 1.0);\n"
    "}\n"
    "float4 ps_flat(layered input) : SV_TARGET {\n"
    "    return input.color;\n"
    "}\n"
    "float4 ps_sky(shaded input) : SV_TARGET {\n"
    "    return sky.SampleLevel(nearest, value[3].xyz, 0.0);\n"
    "}\n";

static const char more_layers_hlsl[] =
    "[maxvertexcount(24)]\n"
    "void gs_faces(point pointed input[1], inout TriangleStream<layered> stream) {\n"
    "    [unroll] for (uint face = 0; face < 6; face++) {\n"
    "        float4 color = float4((40 * face + 30) / 255.0, (250 - 40 * face) / 255.0,\n"
    "                              (100 + 20 * face) / 255.0, 1.0);\n"
    "        [unroll] for (uint c = 0; c < 4; c++) {\n"
    "            float2 corner = corner_of(c);\n"
    "            layered result;\n"
    "            result.position = float4(corner.x * 2.0 - 1.0, 1.0 - corner.y * 2.0, 0.0,\n"
    "                                     1.0);\n"
    "            result.color = color;\n"
    "            result.layer = face;\n"
    "            stream.Append(result);\n"
    "        }\n"
    "        stream.RestartStrip();\n"
    "    }\n"
    "}\n"
    "[maxvertexcount(9)]\n"
    "void gs_cascades(triangle shaded input[3], inout TriangleStream<deep> stream) {\n"
    "    [unroll] for (uint layer = 0; layer < 3; layer++) {\n"
    "        [unroll] for (uint v = 0; v < 3; v++) {\n"
    "            deep result;\n"
    "            result.position = float4(input[v].position.xy, value[2][layer], 1.0);\n"
    "            result.layer = layer;\n"
    "            stream.Append(result);\n"
    "        }\n"
    "        stream.RestartStrip();\n"
    "    }\n"
    "}\n"
    "[maxvertexcount(9)]\n"
    "void gs_fixed_cascades(triangle shaded input[3], inout TriangleStream<deep> stream) {\n"
    "    [unroll] for (uint layer = 0; layer < 3; layer++) {\n"
    "        [unroll] for (uint v = 0; v < 3; v++) {\n"
    "            deep result;\n"
    "            result.position = float4(input[v].position.xy, 0.25 * (layer + 1), 1.0);\n"
    "            result.layer = layer;\n"
    "            stream.Append(result);\n"
    "        }\n"
    "        stream.RestartStrip();\n"
    "    }\n"
    "}\n"
    "[maxvertexcount(16)]\n"
    "void gs_viewports(point pointed input[1], inout TriangleStream<viewported> stream) {\n"
    "    [unroll] for (uint part = 0; part < 4; part++) {\n"
    "        [unroll] for (uint c = 0; c < 4; c++) {\n"
    "            float2 corner = corner_of(c);\n"
    "            viewported result;\n"
    "            result.position = float4(corner.x * 2.0 - 1.0, 1.0 - corner.y * 2.0, 0.0,\n"
    "                                     1.0);\n"
    "            result.color = float4((50 * part + 40) / 255.0, 100.0 / 255.0,\n"
    "                                  (220 - 50 * part) / 255.0, 1.0);\n"
    "            result.viewport = part;\n"
    "            stream.Append(result);\n"
    "        }\n"
    "        stream.RestartStrip();\n"
    "    }\n"
    "}\n"
    "float4 ps_viewported(viewported input) : SV_TARGET {\n"
    "    return input.color;\n"
    "}\n"
    "sliced vs_slices(uint vertex : SV_VertexID, uint instance : SV_InstanceID) {\n"
    "    float2 at = float2(8 + 12 * instance, 16 + 8 * instance);\n"
    "    at += corner_of(list_corner(vertex)) * 16.0;\n"
    "    sliced result;\n"
    "    result.position = to_clip(at, 0.0);\n"
    "    result.color = float4((70 * instance + 40) / 255.0, 150.0 / 255.0,\n"
    "                          (200 - 60 * instance) / 255.0, 1.0);\n"
    "    result.slice = instance;\n"
    "    return result;\n"
    "}\n"
    "[maxvertexcount(3)]\n"
    "void gs_forward(triangle sliced input[3], inout TriangleStream<layered> stream) {\n"
    "    [unroll] for (uint v = 0; v < 3; v++) {\n"
    "        layered result;\n"
    "        result.position = input[v].position;\n"
    "        result.color = input[v].color;\n"
    "        result.layer = input[v].slice;\n"
    "        stream.Append(result);\n"
    "    }\n"
    "}\n";

// The control points are places in pixels with a mark that the domain shader turns into green.
static const char tess_hlsl[] =
    "#ifndef PARTITIONING\n"
    "#define PARTITIONING \"integer\"\n"
    "#endif\n"
    "#ifndef TOPOLOGY\n"
    "#define TOPOLOGY \"triangle_cw\"\n"
    "#endif\n"
    "struct control {\n"
    "    float2 at : PLACE;\n"
    "    float mark : MARK;\n"
    "};\n"
    "struct triangle_factors {\n"
    "    float edges[3] : SV_TessFactor;\n"
    "    float inside : SV_InsideTessFactor;\n"
    "};\n"
    "struct quad_factors {\n"
    "    float edges[4] : SV_TessFactor;\n"
    "    float inside[2] : SV_InsideTessFactor;\n"
    "};\n"
    "control vs_control(float2 at : PLACE) {\n"
    "    control result;\n"
    "    result.at = at;\n"
    "    result.mark = 0.0;\n"
    "    return result;\n"
    "}\n"
    "control vs_marked(float2 at : PLACE, float mark : MARK) {\n"
    "    control result;\n"
    "    result.at = at;\n"
    "    result.mark = mark;\n"
    "    return result;\n"
    "}\n"
    "control vs_copies(float2 at : PLACE, float3 instance : INSTANCE) {\n"
    "    control result;\n"
    "    result.at = at + instance.xy;\n"
    "    result.mark = instance.z;\n"
    "    return result;\n"
    "}\n"
    "triangle_factors pc_triangle(InputPatch<control, 3> patch) {\n"
    "    triangle_factors result;\n"
    "    result.edges[0] = value[0].x;\n"
    "    result.edges[1] = value[0].y;\n"
    "    result.edges[2] = value[0].z;\n"
    "    result.inside = value[1].x;\n"
    "    return result;\n"
    "}\n"
    "quad_factors factors_of_quad() {\n"
    "    quad_factors result;\n"
    "    result.edges[0] = value[0].x;\n"
    "    result.edges[1] = value[0].y;\n"
    "    result.edges[2] = value[0].z;\n"
    "    result.edges[3] = value[0].w;\n"
    "    result.inside[0] = value[1].x;\n"
    "    result.inside[1] = value[1].y;\n"
    "    return result;\n"
    "}\n"
    "quad_factors pc_quad(InputPatch<control, 4> patch) {\n"
    "    return factors_of_quad();\n"
    "}\n"
    "shaded domain_point(float2 at, float mark) {\n"
    "    shaded result;\n"
    "    result.position = to_clip(at, 0.0);\n"
    "    result.color = float4(40.0 / 255.0, mark / 255.0, 0.0, 0.0);\n"
    "    return result;\n"
    "}\n";

static const char domains_hlsl[] =
    "[domain(\"tri\")]\n"
    "[partitioning(PARTITIONING)]\n"
    "[outputtopology(TOPOLOGY)]\n"
    "[outputcontrolpoints(3)]\n"
    "[patchconstantfunc(\"pc_triangle\")]\n"
    "control hs_triangle(InputPatch<control, 3> patch, uint id : SV_OutputControlPointID) {\n"
    "    return patch[id];\n"
    "}\n"
    "[domain(\"tri\")]\n"
    "shaded ds_triangle(triangle_factors factors, float3 u : SV_DomainLocation,\n"
    "                   OutputPatch<control, 3> patch) {\n"
    "    float2 at = patch[0].at * u.x + patch[1].at * u.y + patch[2].at * u.z;\n"
    "    return domain_point(at, patch[0].mark);\n"
    "}\n"
    "[domain(\"quad\")]\n"
    "[partitioning(PARTITIONING)]\n"
    "[outputtopology(TOPOLOGY)]\n"
    "[outputcontrolpoints(4)]\n"
    "[patchconstantfunc(\"pc_quad\")]\n"
    "control hs_quad(InputPatch<control, 4> patch, uint id : SV_OutputControlPointID) {\n"
    "    return patch[id];\n"
    "}\n"
    "float2 quad_at(float2 top_left, float2 top_right, float2 bottom_left,\n"
    "               float2 bottom_right, float2 u) {\n"
    "    return lerp(lerp(top_left, top_right, u.x), lerp(bottom_left, bottom_right, u.x),\n"
    "                u.y);\n"
    "}\n"
    "[domain(\"quad\")]\n"
    "shaded ds_quad(quad_factors factors, float2 u : SV_DomainLocation,\n"
    "               OutputPatch<control, 4> patch) {\n"
    "    return domain_point(quad_at(patch[0].at, patch[1].at, patch[2].at,\n"
    "                       patch[3].at, u), patch[0].mark);\n"
    "}\n";

// Factors by patch from a buffer, heights from a texture and patches of one point.
static const char patches_hlsl[] =
    "StructuredBuffer<float> factor_of : register(t0);\n"
    "Texture2D<float> heights : register(t0);\n"
    "SamplerState nearest : register(s0);\n"
    "quad_factors pc_many(InputPatch<control, 4> patch, uint id : SV_PrimitiveID) {\n"
    "    float factor = factor_of[id];\n"
    "    quad_factors result;\n"
    "    result.edges[0] = factor;\n"
    "    result.edges[1] = factor;\n"
    "    result.edges[2] = factor;\n"
    "    result.edges[3] = factor;\n"
    "    result.inside[0] = factor;\n"
    "    result.inside[1] = factor;\n"
    "    return result;\n"
    "}\n"
    "[domain(\"quad\")]\n"
    "[partitioning(\"integer\")]\n"
    "[outputtopology(\"triangle_cw\")]\n"
    "[outputcontrolpoints(4)]\n"
    "[patchconstantfunc(\"pc_many\")]\n"
    "control hs_many(InputPatch<control, 4> patch, uint id : SV_OutputControlPointID) {\n"
    "    return patch[id];\n"
    "}\n"
    "[domain(\"quad\")]\n"
    "shaded ds_many(quad_factors factors, float2 u : SV_DomainLocation,\n"
    "               OutputPatch<control, 4> patch, uint id : SV_PrimitiveID) {\n"
    "    return domain_point(quad_at(patch[0].at, patch[1].at, patch[2].at,\n"
    "                       patch[3].at, u), id + 1.0);\n"
    "}\n"
    "[domain(\"quad\")]\n"
    "shaded ds_raised(quad_factors factors, float2 u : SV_DomainLocation,\n"
    "                 OutputPatch<control, 4> patch) {\n"
    "    float2 at = quad_at(patch[0].at, patch[1].at, patch[2].at,\n"
    "                       patch[3].at, u);\n"
    "    at.y += heights.SampleLevel(nearest, float2(u.x, 0.5), 0.0) * value[2].x;\n"
    "    return domain_point(at, 0.0);\n"
    "}\n"
    "quad_factors pc_one(InputPatch<control, 1> patch) {\n"
    "    return factors_of_quad();\n"
    "}\n"
    "[domain(\"quad\")]\n"
    "[partitioning(\"integer\")]\n"
    "[outputtopology(\"triangle_cw\")]\n"
    "[outputcontrolpoints(4)]\n"
    "[patchconstantfunc(\"pc_one\")]\n"
    "control hs_grow(InputPatch<control, 1> patch, uint id : SV_OutputControlPointID) {\n"
    "    control result;\n"
    "    result.at = patch[0].at + corner_of(id) * 8.0;\n"
    "    result.mark = patch[0].mark;\n"
    "    return result;\n"
    "}\n";

static const char stream_hlsl[] =
    "shaded vs_stream(uint number : NUMBER) {\n"
    "    float2 at = float2(8 + 4 * number, 12 + 4 * number) + 0.5;\n"
    "    shaded result;\n"
    "    result.position = to_clip(at, 0.0);\n"
    "    result.color = float4(40 + 16 * number, 200.0 - 16.0 * number, 0.0, 1.0);\n"
    "    return result;\n"
    "}\n"
    "shaded vs_written(float2 at : POSITION, float2 data : DATA) {\n"
    "    shaded result;\n"
    "    result.position = float4(at, 0.0, 1.0);\n"
    "    result.color = float4(data / 255.0, 128.0 / 255.0, 1.0);\n"
    "    return result;\n"
    "}\n"
    // From the center of a pixel to its corners, so that a quad covers that pixel alone.
    "float2 around(uint corner) {\n"
    "    return (corner_of(corner) - 0.5) * float2(1.0, -1.0) / 32.0;\n"
    "}\n"
    "shaded vs_written_quad(float2 at : POSITION, float2 data : DATA,\n"
    "                       uint corner : SV_VertexID) {\n"
    "    shaded result = vs_written(at, data);\n"
    "    result.position.xy += around(corner);\n"
    "    return result;\n"
    "}\n"
    // Two triangles around each of those pixels.
    "shaded vs_corners(uint vertex : SV_VertexID) {\n"
    "    shaded result = vs_stream(vertex / 6);\n"
    "    result.position.xy += around(list_corner(vertex % 6));\n"
    "    return result;\n"
    "}\n"
    "struct moving {\n"
    "    float2 position : POSITION;\n"
    "    float2 speed : SPEED;\n"
    "};\n"
    // Each output has a register of its own. Two that share one are the step outputs of one
    // register.
    "struct moved {\n"
    "    float4 position : POSITION;\n"
    "    float4 speed : SPEED;\n"
    "};\n"
    "moved vs_move(moving input) {\n"
    "    moved result;\n"
    "    result.position = float4(input.position + input.speed, 0.0, 0.0);\n"
    "    result.speed = float4(input.speed + float2(0.0, 1.0), 0.0, 0.0);\n"
    "    return result;\n"
    "}\n"
    "struct folded {\n"
    "    float2 first : FIRST;\n"
    "    float2 second : SECOND;\n"
    "};\n"
    "folded vs_folded(uint number : NUMBER) {\n"
    "    folded result;\n"
    "    result.first = float2(10 + number, 20 + number);\n"
    "    result.second = float2(100 + number, 200 + number);\n"
    "    return result;\n"
    "}\n"
    "struct marked {\n"
    "    float4 position : SV_POSITION;\n"
    "    float4 color : COLOR0;\n"
    "    float2 data : DATA;\n"
    "};\n"
    "marked vs_marked(uint vertex : NUMBER) {\n"
    "    uint quad = vertex / 6;\n"
    "    float2 at = float2(8 + 4 * quad, 12 + 4 * quad) + corner_of(list_corner(vertex % 6));\n"
    "    marked result;\n"
    "    result.position = to_clip(at, 0.0);\n"
    "    result.data = float2(40 + 16 * quad, 200.0 - 16.0 * quad);\n"
    "    result.color = float4(result.data / 255.0, 128.0 / 255.0, 1.0);\n"
    "    return result;\n"
    "}\n"
    "float4 ps_marked(marked input) : SV_TARGET {\n"
    "    return input.color;\n"
    "}\n";

// Each draw of the mixed row reads its own texture and constants. The shift of b1 is set once.
static const char mixed_hlsl[] =
    "cbuffer every : register(b1) {\n"
    "    float4 shift;\n"
    "};\n"
    "Texture2D own : register(t0);\n"
    "SamplerState nearest : register(s0);\n"
    "shaded vs_shifted(float2 at : PLACE) {\n"
    "    shaded result;\n"
    "    result.position = to_clip(at + shift.xy, 0.0);\n"
    "    result.color = float4(0.0, 0.0, 0.0, 0.0);\n"
    "    return result;\n"
    "}\n"
    "float4 ps_own(shaded input) : SV_TARGET {\n"
    "    return float4(own.Load(int3(0, 0, 0)).rg, value[0].x, 1.0);\n"
    "}\n"
    "control vs_shifted_control(float2 at : PLACE) {\n"
    "    control result;\n"
    "    result.at = at + shift.xy;\n"
    "    result.mark = 0.0;\n"
    "    return result;\n"
    "}\n"
    "[maxvertexcount(4)]\n"
    "void gs_own(point control input[1], inout TriangleStream<shaded> stream) {\n"
    "    float4 color = float4(own.Load(int3(0, 0, 0)).rg, value[0].z, 1.0);\n"
    "    [unroll] for (uint c = 0; c < 4; c++) {\n"
    "        stream.Append(quad_corner(input[0].at, value[0].xy, c, value[0].w, color));\n"
    "    }\n"
    "}\n"
    "[domain(\"quad\")]\n"
    "shaded ds_own(quad_factors factors, float2 u : SV_DomainLocation,\n"
    "              OutputPatch<control, 4> patch) {\n"
    "    shaded result;\n"
    "    result.position = to_clip(quad_at(patch[0].at, patch[1].at, patch[2].at,\n"
    "                       patch[3].at, u), value[2].y);\n"
    "    result.color = float4(own.SampleLevel(nearest, float2(0.5, 0.5), 0.0).rg,\n"
    "                          value[2].x, 1.0);\n"
    "    return result;\n"
    "}\n";

static const char gap_hlsl[] =
    "shaded vs_corner(float2 at : PLACE) {\n"
    "    shaded result;\n"
    "    result.position = to_clip(at, 0.0);\n"
    "    result.color = value[1];\n"
    "    return result;\n"
    "}\n"
    "[maxvertexcount(4)]\n"
    "void gs_wire(triangle shaded input[3], inout LineStream<shaded> stream) {\n"
    "    stream.Append(input[0]);\n"
    "    stream.Append(input[1]);\n"
    "    stream.Append(input[2]);\n"
    "    stream.Append(input[0]);\n"
    "}\n"
    "[maxvertexcount(4)]\n"
    "void gs_dots(point pointed input[1], inout TriangleStream<shaded> stream) {\n"
    "    uint n = input[0].which;\n"
    "    float4 color = float4((n & 255) / 255.0, (n >> 8) / 255.0, 7.0 / 255.0, 1.0);\n"
    "    [unroll] for (uint c = 0; c < 4; c++) {\n"
    "        float2 at = float2(n % 256, n / 256) + corner_of(c);\n"
    "        shaded result;\n"
    "        result.position = float4(at.x / 128.0 - 1.0, 1.0 - at.y / 128.0, 0.0, 1.0);\n"
    "        result.color = color;\n"
    "        stream.Append(result);\n"
    "    }\n"
    "}\n"
    "struct pair {\n"
    "    float2 both : VALUE;\n"
    "};\n"
    "[maxvertexcount(2)]\n"
    "void gs_pairs(point pointed input[1], inout PointStream<pair> stream) {\n"
    "    uint which = input[0].which;\n"
    "    pair result;\n"
    "    result.both = float2(10 * which + 1, 100 + which);\n"
    "    stream.Append(result);\n"
    "    result.both = float2(10 * which + 2, 200 + which);\n"
    "    stream.Append(result);\n"
    "}\n";

// The particles of the Direct3D 10 era: an emitter of kind 1 stays and adds a particle each round.
static const char sparks_hlsl[] =
    "struct spark {\n"
    "    float2 position : POSITION;\n"
    "    float2 speed : SPEED;\n"
    "    nointerpolation uint age : AGE;\n"
    "    nointerpolation uint kind : KIND;\n"
    "};\n"
    "spark vs_spark(spark input) {\n"
    "    return input;\n"
    "}\n"
    "[maxvertexcount(2)]\n"
    "void gs_age(point spark input[1], inout PointStream<spark> stream) {\n"
    "    spark one = input[0];\n"
    "    if (one.kind == 1) {\n"
    "        one.age += 1;\n"
    "        stream.Append(one);\n"
    "        spark child = one;\n"
    "        child.position = one.position + float2(0.0, 8.0 * one.age - 4.0);\n"
    "        child.speed = float2(4.0 * one.age, 0.0);\n"
    "        child.age = 0;\n"
    "        child.kind = 0;\n"
    "        stream.Append(child);\n"
    "    } else if (one.age < 2) {\n"
    "        one.position += one.speed;\n"
    "        one.age += 1;\n"
    "        stream.Append(one);\n"
    "    }\n"
    "}\n"
    "[maxvertexcount(4)]\n"
    "void gs_sparks(point spark input[1], inout TriangleStream<shaded> stream) {\n"
    "    float4 color = float4(0.0, (60 + 60 * input[0].age) / 255.0, 100.0 / 255.0, 1.0);\n"
    "    if (input[0].kind == 1) {\n"
    "        color = float4(200.0 / 255.0, 0.0, 0.0, 1.0);\n"
    "    }\n"
    "    [unroll] for (uint c = 0; c < 4; c++) {\n"
    "        stream.Append(quad_corner(input[0].position - 2.0, 4.0, c, 0.0, color));\n"
    "    }\n"
    "}\n";

static const char gap_tess_hlsl[] =
    "[domain(\"quad\")]\n"
    "shaded ds_stripes(quad_factors factors, float2 u : SV_DomainLocation,\n"
    "                  OutputPatch<control, 4> patch) {\n"
    "    shaded result;\n"
    "    result.position = to_clip(quad_at(patch[0].at, patch[1].at, patch[2].at,\n"
    "                       patch[3].at, u), 0.0);\n"
    "    result.color = float4((uint)round(64.0 * u.x) & 1, 0.0, 0.0, 1.0);\n"
    "    return result;\n"
    "}\n"
    "[maxvertexcount(3)]\n"
    "void gs_shrink(triangle shaded input[3], inout TriangleStream<shaded> stream) {\n"
    "    float4 middle = (input[0].position + input[1].position + input[2].position) / 3.0;\n"
    "    [unroll] for (uint v = 0; v < 3; v++) {\n"
    "        shaded result;\n"
    "        result.position = middle + (input[v].position - middle) * 0.5;\n"
    "        result.color = input[v].color;\n"
    "        stream.Append(result);\n"
    "    }\n"
    "}\n"
    "float4 ps_patch(shaded input, uint id : SV_PrimitiveID) : SV_TARGET {\n"
    "    return float4((100 * id + 50) / 255.0, 90.0 / 255.0, 0.0, 1.0);\n"
    "}\n";

static const char instances_hlsl[] =
    "[instance(4)]\n"
    "[maxvertexcount(4)]\n"
    "void gs_instances(point pointed input[1], uint instance : SV_GSInstanceID,\n"
    "                  inout TriangleStream<shaded> stream) {\n"
    "    uint place = input[0].which * 4 + instance;\n"
    "    float2 at = float2(place % 16, place / 16) * 4.0 + float2(1.0, 9.0);\n"
    "    float4 color = float4((6 * input[0].which + 10) / 255.0, (60 * instance + 40) / 255.0,\n"
    "                          100.0 / 255.0, 1.0);\n"
    "    [unroll] for (uint c = 0; c < 4; c++) {\n"
    "        stream.Append(quad_corner(at, 2.0, c, 0.0, color));\n"
    "    }\n"
    "}\n";

// ---- Outcomes -------------------------------------------------------------------------------

static bool succeeded(struct stages *stages, const char *call, HRESULT result) {
    return pp_quads_succeeded(stages->run, &stages->gpu, call, result);
}

// Whether a wrong value of the step's own counts as a failure: not in a gap step with --survive.
static bool counted(const struct stages *stages) { return (stages->gap && stages->survive) == 0; }

// A line about what the step found. Where it does not count, it goes to the error output, so that
// the standard output holds one line for each step whatever the step comes to.
static void say(struct stages *stages, const char *text) {
    if (counted(stages)) {
        pp_test_line(stages->run, "stages: %s", text);
    } else {
        (void)fprintf(stderr, "stages: %s\n", text);
    }
}

// True when an object of the step was made. Otherwise names the call and its HRESULT, and the step
// cannot run; its verdict counts that.
static bool made(struct stages *stages, const char *call, HRESULT result) {
    if (SUCCEEDED(result)) {
        return true;
    }
    char text[160];
    (void)snprintf(text, sizeof text, "%s failed, HRESULT 0x%08lX", call, (unsigned long)result);
    say(stages, text);
    stages->cannot++;
    return false;
}

// Says what is wrong with the step: a failed check, or only a line where it does not count.
static void report(struct stages *stages, const char *what) {
    if (counted(stages)) {
        (void)pp_test_check(stages->run, false, what);
    } else {
        say(stages, what);
    }
}

// Whether the line of a wrong value is still to be printed. A value beyond the limit only counts.
static bool may_print(struct stages *stages) {
    if (stages->printed < PRINTED_FAILURES_MAX) {
        stages->printed++;
        return true;
    }
    if (counted(stages)) {
        stages->run->failures++;
    }
    return false;
}

static void begin_step(struct stages *stages, const char *name) {
    stages->step = name;
    stages->drawn = 0U;
    stages->missing = 0U;
    stages->wrong = 0U;
    stages->cannot = 0U;
    stages->normal_wrong = false;
    stages->failures_before = stages->run->failures;
    pp_test_line(stages->run, "stages: %s: %s: drawing", stages->row, name);
}

// The words for the outcome of a step, and what each counts. Every step of every row ends here.
static void end_step(struct stages *stages) {
    const bool absent = (stages->missing > 0U || stages->cannot > 0U) != 0;
    const bool partial = (absent && stages->drawn > 0U) != 0;
    // A call that failed, such as one that makes a buffer, counted only as a failure of the
    // run. A step that it stopped must not pass.
    const bool failed = stages->run->failures > stages->failures_before;
    const char *word = "pass";
    char what[160];
    if (stages->normal_wrong || stages->wrong > 0U || partial || (failed && stages->drawn > 0U)) {
        word = stages->gap ? "wrong" : "fail";
    } else if (absent || failed) {
        word = "left out";
    }
    if (partial) {
        (void)snprintf(what, sizeof what, "%s: %s: some draws are missing", stages->row,
                       stages->step);
        report(stages, what);
    }
    if (strcmp(word, "left out") == 0 && !stages->survive) {
        (void)snprintf(what, sizeof what, "%s: %s: the draw is missing", stages->row, stages->step);
        (void)pp_test_check(stages->run, false, what);
    }
    pp_test_line(stages->run, "stages: %s: %s: %s", stages->row, stages->step, word);
}

static void run_step(struct stages *stages, const char *name, void (*step)(struct stages *stages)) {
    begin_step(stages, name);
    step(stages);
    end_step(stages);
}

// ---- Comparing ------------------------------------------------------------------------------

// The picture that a target should have, and the one that it has when the draws under test are
// left out. Both are SIDE pixels across, also for a smaller texture. A skipped pixel is not judged.
struct picture {
    struct pp_quads_color at[PIXELS];
    struct pp_quads_color without[PIXELS];
    bool skipped[PIXELS];
};

// The picture of the step that runs, and the pixels that were read back.
static struct picture picture;
static uint8_t read_pixels[PICTURE_BYTES];

// A rectangle of pixels, without its right column and bottom row.
struct box {
    unsigned left;
    unsigned top;
    unsigned right;
    unsigned bottom;
};

static struct box cell_box(unsigned cell) {
    const unsigned left = (cell % CELLS_ACROSS) * CELL;
    const unsigned top = (cell / CELLS_ACROSS) * CELL;
    return (struct box){left, top, left + CELL, top + CELL};
}

// A cell without its border of one pixel.
static struct box inner_box(unsigned cell) {
    const struct box outer = cell_box(cell);
    return (struct box){outer.left + 1U, outer.top + 1U, outer.right - 1U, outer.bottom - 1U};
}

static void paint(struct pp_quads_color *pixels, struct box box, struct pp_quads_color color) {
    for (unsigned y = box.top; y < box.bottom; y++) {
        for (unsigned x = box.left; x < box.right; x++) {
            pixels[((size_t)y * SIDE) + x] = color;
        }
    }
}

static void picture_start(struct pp_quads_color clear) {
    const struct box all = {0U, 0U, SIDE, SIDE};
    paint(picture.at, all, clear);
    paint(picture.without, all, clear);
    memset(picture.skipped, 0, sizeof picture.skipped);
}

// What the draws under test add.
static void picture_rect(struct box box, struct pp_quads_color color) {
    paint(picture.at, box, color);
}

// What a draw adds that needs none of the stages under test.
static void picture_normal(struct box box, struct pp_quads_color color) {
    paint(picture.at, box, color);
    paint(picture.without, box, color);
}

static void picture_skip(struct box box) {
    for (unsigned y = box.top; y < box.bottom; y++) {
        for (unsigned x = box.left; x < box.right; x++) {
            picture.skipped[((size_t)y * SIDE) + x] = true;
        }
    }
}

// The cleared target of a frame with its normal draws before and after the step's own.
static void picture_frame(struct pp_quads_color clear) {
    picture_start(clear);
    picture_normal(cell_box(CELL_BEFORE), before_color);
    picture_normal(cell_box(CELL_AFTER), after_color);
}

static bool close_color(struct pp_quads_color is, struct pp_quads_color wanted,
                        unsigned red_tolerance) {
    const bool red =
        (is.red <= wanted.red + red_tolerance && wanted.red <= is.red + red_tolerance) != 0;
    return (red && is.green == wanted.green && is.blue == wanted.blue &&
            is.alpha == wanted.alpha) != 0;
}

// One comparison of a picture with what was read back.
struct comparison {
    const uint8_t *pixels;
    unsigned width;
    unsigned height;
    // The first row that the step judges. The rows above it hold normal draws.
    unsigned top;
    unsigned tolerance;
    // For --wrong-value, the pixel that expects another value, or PIXELS.
    size_t planted;
};

static struct pp_quads_color pixel_of(const struct comparison *comparison, unsigned x, unsigned y) {
    struct pp_quads_color color;
    memcpy(&color,
           comparison->pixels + ((((size_t)y * comparison->width) + x) * PP_QUADS_PIXEL_BYTES),
           sizeof color);
    return color;
}

static struct pp_quads_color wanted_at(const struct comparison *comparison, size_t at) {
    struct pp_quads_color wanted = picture.at[at];
    if (at == comparison->planted) {
        wanted.red = (uint8_t)(wanted.red ^ 1U);
    }
    return wanted;
}

static bool pixel_right(const struct comparison *comparison, unsigned x, unsigned y) {
    const size_t at = ((size_t)y * SIDE) + x;
    const unsigned tolerance = at == comparison->planted ? 0U : comparison->tolerance;
    return (picture.skipped[at] ||
            close_color(pixel_of(comparison, x, y), wanted_at(comparison, at), tolerance)) != 0;
}

static void print_pixel(struct stages *stages, const char *part, const char *kind,
                        const struct comparison *comparison, unsigned x, unsigned y) {
    const struct pp_quads_color is = pixel_of(comparison, x, y);
    const struct pp_quads_color wanted = wanted_at(comparison, ((size_t)y * SIDE) + x);
    char what[256];
    (void)snprintf(what, sizeof what, "%s: %s: %s: %s(%u, %u) is %u %u %u %u, not %u %u %u %u",
                   stages->row, stages->step, part, kind, x, y, (unsigned)is.red,
                   (unsigned)is.green, (unsigned)is.blue, (unsigned)is.alpha, (unsigned)wanted.red,
                   (unsigned)wanted.green, (unsigned)wanted.blue, (unsigned)wanted.alpha);
    if (strcmp(kind, "pixel ") == 0) {
        report(stages, what);
    } else {
        (void)pp_test_check(stages->run, false, what);
    }
}

// The rows of the normal draws must be right whatever the step does. One line names the first
// wrong pixel.
static void expect_normal_rows(struct stages *stages, const char *part,
                               const struct comparison *comparison) {
    for (unsigned at = 0U; at < comparison->top * comparison->width; at++) {
        const unsigned x = at % comparison->width;
        const unsigned y = at / comparison->width;
        if (!pixel_right(comparison, x, y)) {
            print_pixel(stages, part, "normal draw, pixel ", comparison, x, y);
            stages->normal_wrong = true;
            return;
        }
    }
}

// Whether the judged rows are as expected, as they are without the draws under test, and whether
// the two pictures differ there at all.
struct verdict {
    bool right;
    bool absent;
    bool empty;
};

static struct verdict judge_pixels(const struct comparison *comparison) {
    struct verdict verdict = {true, true, true};
    for (unsigned at = comparison->top * comparison->width;
         at < comparison->height * comparison->width; at++) {
        const unsigned x = at % comparison->width;
        const unsigned y = at / comparison->width;
        const size_t index = ((size_t)y * SIDE) + x;
        if (picture.skipped[index]) {
            continue;
        }
        verdict.right = (verdict.right && pixel_right(comparison, x, y)) != 0;
        // A planted value is not to pass as a draw that is left out.
        verdict.absent = (verdict.absent && index != comparison->planted &&
                          close_color(pixel_of(comparison, x, y), picture.without[index],
                                      comparison->tolerance)) != 0;
        verdict.empty =
            (verdict.empty && close_color(picture.at[index], picture.without[index], 0U)) != 0;
    }
    return verdict;
}

static void print_wrong_pixels(struct stages *stages, const char *part,
                               const struct comparison *comparison) {
    for (unsigned at = comparison->top * comparison->width;
         at < comparison->height * comparison->width; at++) {
        const unsigned x = at % comparison->width;
        const unsigned y = at / comparison->width;
        if (!pixel_right(comparison, x, y) && may_print(stages)) {
            print_pixel(stages, part, "pixel ", comparison, x, y);
        }
    }
}

// Judges one part of a step: a picture of width by height pixels, rows with no gap. With frame,
// its top row of cells holds normal draws.
static void expect_picture(struct stages *stages, const char *part, const uint8_t *pixels,
                           unsigned width, unsigned height, unsigned tolerance, bool frame) {
    struct comparison comparison = {
        pixels, width, height, frame ? CELL : 0U, tolerance, PIXELS,
    };
    if (stages->wrong_value && counted(stages)) {
        stages->wrong_value = false;
        size_t first = (size_t)comparison.top * SIDE;
        while (first + 1U < PIXELS && picture.skipped[first]) {
            first++;
        }
        comparison.planted = first;
    }
    expect_normal_rows(stages, part, &comparison);
    const struct verdict verdict = judge_pixels(&comparison);
    if (verdict.right) {
        stages->drawn += verdict.empty ? 0U : 1U;
    } else if (verdict.absent && !verdict.empty) {
        stages->missing++;
    } else {
        stages->wrong++;
        print_wrong_pixels(stages, part, &comparison);
    }
}

// Words to judge: what they are, what they should be, and what they are when nothing wrote them.
// With extra, they belong to no stage under test, so being right is no sign that the step draws,
// and anything else is wrong.
struct words {
    const uint32_t *is;
    const uint32_t *wanted;
    unsigned count;
    uint32_t unwritten;
    bool extra;
};

static void expect_words(struct stages *stages, const char *part, struct words words) {
    bool right = true;
    bool absent = true;
    bool empty = true;
    for (unsigned index = 0U; index < words.count; index++) {
        const uint32_t wanted = words.wanted[index];
        right = (right && words.is[index] == wanted) != 0;
        absent = (absent && words.is[index] == words.unwritten) != 0;
        empty = (empty && wanted == words.unwritten) != 0;
    }
    if (right) {
        stages->drawn += (empty || words.extra) ? 0U : 1U;
        return;
    }
    if (absent && !empty && !words.extra) {
        stages->missing++;
        return;
    }
    stages->wrong++;
    for (unsigned index = 0U; index < words.count; index++) {
        const uint32_t wanted = words.wanted[index];
        if (words.is[index] != wanted && may_print(stages)) {
            char what[256];
            (void)snprintf(what, sizeof what, "%s: %s: %s: word %u is 0x%08X, not 0x%08X",
                           stages->row, stages->step, part, index, (unsigned)words.is[index],
                           (unsigned)wanted);
            report(stages, what);
        }
    }
}

// The bits of a float. The values here are all exact, so that they compare as bits.
static uint32_t bits_of(float value) {
    uint32_t bits = 0U;
    memcpy(&bits, &value, sizeof bits);
    return bits;
}

static struct pp_quads_color color_of(unsigned red, unsigned green, unsigned blue, unsigned alpha) {
    return (struct pp_quads_color){(uint8_t)red, (uint8_t)green, (uint8_t)blue, (uint8_t)alpha};
}

// ---- Shaders and objects --------------------------------------------------------------------

// Puts the base text and the row's parts into one text. parts ends with NULL or after three.
static const char *joined(const char *const parts[3]) {
    static char text[TEXT_MAX];
    (void)snprintf(text, sizeof text, "%s%s%s%s", base_hlsl, parts[0] != NULL ? parts[0] : "",
                   parts[1] != NULL ? parts[1] : "", parts[2] != NULL ? parts[2] : "");
    return text;
}

// Compiles one entry point, or gives NULL after the compiler's message. The step cannot run then.
// Every shader of the rows that run by default must compile everywhere.
static ID3D10Blob *compile(struct stages *stages, const char *const parts[3],
                           const D3D_SHADER_MACRO *macros, const char *entry, const char *profile) {
    const char *source = joined(parts);
    ID3D10Blob *code = NULL;
    ID3D10Blob *messages = NULL;
    const HRESULT result = D3DCompile(source, strlen(source), NULL, macros, NULL, entry, profile,
                                      D3DCOMPILE_ENABLE_STRICTNESS, 0U, &code, &messages);
    if (FAILED(result)) {
        if (messages != NULL) {
            say(stages, (const char *)ID3D10Blob_GetBufferPointer(messages));
        }
        (void)made(stages, entry, result);
        if (!stages->gap && stages->survive) {
            (void)pp_test_check(stages->run, false, "a shader of a row does not compile");
        }
        PP_QUADS_RELEASE(code);
    }
    PP_QUADS_RELEASE(messages);
    return code;
}

// The shaders of the five stages and the input layout of one kind of draw.
struct pipeline {
    ID3D11VertexShader *vs;
    ID3D11HullShader *hs;
    ID3D11DomainShader *ds;
    ID3D11GeometryShader *gs;
    ID3D11PixelShader *ps;
    ID3D11InputLayout *layout;
};

// What a pipeline is made of: the row's text, the entry points, with NULL for a stage that is not
// used, and the elements of the input layout, if it has one.
struct recipe {
    const char *parts[3];
    const D3D_SHADER_MACRO *macros;
    const char *vs;
    const char *hs;
    const char *ds;
    const char *gs;
    const char *gs_profile;
    const char *ps;
    const D3D11_INPUT_ELEMENT_DESC *elements;
    UINT element_count;
};

static void release_pipeline(struct pipeline *pipeline) {
    PP_QUADS_RELEASE(pipeline->layout);
    PP_QUADS_RELEASE(pipeline->ps);
    PP_QUADS_RELEASE(pipeline->gs);
    PP_QUADS_RELEASE(pipeline->ds);
    PP_QUADS_RELEASE(pipeline->hs);
    PP_QUADS_RELEASE(pipeline->vs);
}

static void make_vertex_shader(struct stages *stages, const struct recipe *recipe,
                               struct pipeline *pipeline) {
    ID3D10Blob *code = compile(stages, recipe->parts, recipe->macros, recipe->vs, "vs_5_0");
    if (code == NULL) {
        return;
    }
    (void)made(
        stages, "ID3D11Device::CreateVertexShader",
        ID3D11Device_CreateVertexShader(stages->gpu.device, ID3D10Blob_GetBufferPointer(code),
                                        ID3D10Blob_GetBufferSize(code), NULL, &pipeline->vs));
    if (recipe->elements != NULL) {
        (void)made(
            stages, "ID3D11Device::CreateInputLayout",
            ID3D11Device_CreateInputLayout(stages->gpu.device, recipe->elements,
                                           recipe->element_count, ID3D10Blob_GetBufferPointer(code),
                                           ID3D10Blob_GetBufferSize(code), &pipeline->layout));
    }
    PP_QUADS_RELEASE(code);
}

static void make_tessellation_shaders(struct stages *stages, const struct recipe *recipe,
                                      struct pipeline *pipeline) {
    ID3D10Blob *hull = compile(stages, recipe->parts, recipe->macros, recipe->hs, "hs_5_0");
    if (hull != NULL) {
        (void)made(
            stages, "ID3D11Device::CreateHullShader",
            ID3D11Device_CreateHullShader(stages->gpu.device, ID3D10Blob_GetBufferPointer(hull),
                                          ID3D10Blob_GetBufferSize(hull), NULL, &pipeline->hs));
        PP_QUADS_RELEASE(hull);
    }
    ID3D10Blob *domain = compile(stages, recipe->parts, recipe->macros, recipe->ds, "ds_5_0");
    if (domain != NULL) {
        (void)made(
            stages, "ID3D11Device::CreateDomainShader",
            ID3D11Device_CreateDomainShader(stages->gpu.device, ID3D10Blob_GetBufferPointer(domain),
                                            ID3D10Blob_GetBufferSize(domain), NULL, &pipeline->ds));
        PP_QUADS_RELEASE(domain);
    }
}

static void make_geometry_shader(struct stages *stages, const struct recipe *recipe,
                                 struct pipeline *pipeline) {
    ID3D10Blob *code = compile(stages, recipe->parts, recipe->macros, recipe->gs,
                               recipe->gs_profile != NULL ? recipe->gs_profile : "gs_5_0");
    if (code == NULL) {
        return;
    }
    (void)made(
        stages, "ID3D11Device::CreateGeometryShader",
        ID3D11Device_CreateGeometryShader(stages->gpu.device, ID3D10Blob_GetBufferPointer(code),
                                          ID3D10Blob_GetBufferSize(code), NULL, &pipeline->gs));
    PP_QUADS_RELEASE(code);
}

static void make_pixel_shader(struct stages *stages, const struct recipe *recipe,
                              struct pipeline *pipeline) {
    ID3D10Blob *code = compile(stages, recipe->parts, recipe->macros, recipe->ps, "ps_5_0");
    if (code == NULL) {
        return;
    }
    (void)made(stages, "ID3D11Device::CreatePixelShader",
               ID3D11Device_CreatePixelShader(stages->gpu.device, ID3D10Blob_GetBufferPointer(code),
                                              ID3D10Blob_GetBufferSize(code), NULL, &pipeline->ps));
    PP_QUADS_RELEASE(code);
}

// Makes the shaders of the recipe. False when one of them or the layout was not made; then none
// of the pipeline is bound.
static bool make_pipeline(struct stages *stages, const struct recipe *recipe,
                          struct pipeline *pipeline) {
    const unsigned before = stages->cannot;
    *pipeline = (struct pipeline){NULL, NULL, NULL, NULL, NULL, NULL};
    make_vertex_shader(stages, recipe, pipeline);
    if (recipe->hs != NULL) {
        make_tessellation_shaders(stages, recipe, pipeline);
    }
    if (recipe->gs != NULL) {
        make_geometry_shader(stages, recipe, pipeline);
    }
    if (recipe->ps != NULL) {
        make_pixel_shader(stages, recipe, pipeline);
    }
    return stages->cannot == before;
}

// Sets all five stages, also those that the pipeline leaves empty, and its layout.
static void bind_pipeline(ID3D11DeviceContext *context, const struct pipeline *pipeline) {
    ID3D11DeviceContext_IASetInputLayout(context, pipeline->layout);
    ID3D11DeviceContext_VSSetShader(context, pipeline->vs, NULL, 0U);
    ID3D11DeviceContext_HSSetShader(context, pipeline->hs, NULL, 0U);
    ID3D11DeviceContext_DSSetShader(context, pipeline->ds, NULL, 0U);
    ID3D11DeviceContext_GSSetShader(context, pipeline->gs, NULL, 0U);
    ID3D11DeviceContext_PSSetShader(context, pipeline->ps, NULL, 0U);
}

// ---- Resources ------------------------------------------------------------------------------

// A buffer in default memory. With data it holds that, and a failure counts.
static ID3D11Buffer *make_buffer(struct stages *stages, UINT bind, UINT bytes, const void *data) {
    return pp_quads_buffer(stages->run, &stages->gpu, D3D11_USAGE_DEFAULT, bind, bytes, data);
}

// A buffer that holds the fill value everywhere.
static ID3D11Buffer *fill_buffer(struct stages *stages, UINT bind, UINT bytes) {
    static uint32_t filled[1024];
    for (unsigned index = 0U; index < 1024U; index++) {
        filled[index] = FILL;
    }
    return make_buffer(stages, bind, bytes, filled);
}

// The arguments of an indirect draw, after 16 bytes that a draw must not read.
static ID3D11Buffer *make_arguments(struct stages *stages, const UINT arguments[5]) {
    const UINT words[9] = {
        48U, 1U, 0U, 0U, arguments[0], arguments[1], arguments[2], arguments[3], arguments[4],
    };
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = sizeof words,
        .Usage = D3D11_USAGE_DEFAULT,
        .MiscFlags = D3D11_RESOURCE_MISC_DRAWINDIRECT_ARGS,
    };
    const D3D11_SUBRESOURCE_DATA initial = {.pSysMem = words};
    ID3D11Buffer *buffer = NULL;
    (void)succeeded(stages, "ID3D11Device::CreateBuffer (indirect arguments)",
                    ID3D11Device_CreateBuffer(stages->gpu.device, &description, &initial, &buffer));
    return buffer;
}

// A buffer of structures that shaders read, and its view.
static ID3D11ShaderResourceView *make_structured(struct stages *stages, UINT elements, UINT stride,
                                                 const void *data) {
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = elements * stride,
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_SHADER_RESOURCE,
        .MiscFlags = D3D11_RESOURCE_MISC_BUFFER_STRUCTURED,
        .StructureByteStride = stride,
    };
    const D3D11_SUBRESOURCE_DATA initial = {.pSysMem = data};
    ID3D11Buffer *buffer = NULL;
    ID3D11ShaderResourceView *view = NULL;
    if (succeeded(stages, "ID3D11Device::CreateBuffer (structured)",
                  ID3D11Device_CreateBuffer(stages->gpu.device, &description, &initial, &buffer))) {
        (void)succeeded(stages, "ID3D11Device::CreateShaderResourceView (structured)",
                        ID3D11Device_CreateShaderResourceView(
                            stages->gpu.device, (ID3D11Resource *)buffer, NULL, &view));
    }
    // The view holds its buffer.
    PP_QUADS_RELEASE(buffer);
    return view;
}

// Reads the first words of a buffer back through a staging buffer. After a failure they are 0.
static void read_words(struct stages *stages, ID3D11Buffer *buffer, uint32_t *words,
                       unsigned count) {
    memset(words, 0, count * sizeof words[0]);
    D3D11_BUFFER_DESC description;
    ID3D11Buffer_GetDesc(buffer, &description);
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.MiscFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Buffer *staging = NULL;
    if (!succeeded(stages, "ID3D11Device::CreateBuffer (staging)",
                   ID3D11Device_CreateBuffer(stages->gpu.device, &description, NULL, &staging))) {
        return;
    }
    ID3D11DeviceContext_CopyResource(stages->gpu.context, (ID3D11Resource *)staging,
                                     (ID3D11Resource *)buffer);
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (succeeded(stages, "ID3D11DeviceContext::Map (staging buffer)",
                  ID3D11DeviceContext_Map(stages->gpu.context, (ID3D11Resource *)staging, 0U,
                                          D3D11_MAP_READ, 0U, &mapped))) {
        memcpy(words, mapped.pData, count * sizeof words[0]);
        ID3D11DeviceContext_Unmap(stages->gpu.context, (ID3D11Resource *)staging, 0U);
    }
    PP_QUADS_RELEASE(staging);
}

// Reads one slice of a texture of four bytes a texel, row after row with no gap. After a failure
// the pixels are 0.
static void read_slice(struct stages *stages, ID3D11Texture2D *texture, unsigned slice,
                       uint8_t *pixels) {
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(texture, &description);
    const size_t row_bytes = (size_t)description.Width * PP_QUADS_PIXEL_BYTES;
    memset(pixels, 0, row_bytes * description.Height);
    description.MipLevels = 1U;
    description.ArraySize = 1U;
    description.Usage = D3D11_USAGE_STAGING;
    description.BindFlags = 0U;
    description.MiscFlags = 0U;
    description.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ID3D11Texture2D *staging = NULL;
    if (!succeeded(
            stages, "ID3D11Device::CreateTexture2D (staging)",
            ID3D11Device_CreateTexture2D(stages->gpu.device, &description, NULL, &staging))) {
        return;
    }
    ID3D11DeviceContext_CopySubresourceRegion(stages->gpu.context, (ID3D11Resource *)staging, 0U,
                                              0U, 0U, 0U, (ID3D11Resource *)texture, slice, NULL);
    D3D11_MAPPED_SUBRESOURCE mapped = {NULL, 0U, 0U};
    if (succeeded(stages, "ID3D11DeviceContext::Map (staging)",
                  ID3D11DeviceContext_Map(stages->gpu.context, (ID3D11Resource *)staging, 0U,
                                          D3D11_MAP_READ, 0U, &mapped))) {
        for (size_t row = 0U; row < description.Height; row++) {
            memcpy(pixels + (row * row_bytes),
                   (const uint8_t *)mapped.pData + (row * mapped.RowPitch), row_bytes);
        }
        ID3D11DeviceContext_Unmap(stages->gpu.context, (ID3D11Resource *)staging, 0U);
    }
    PP_QUADS_RELEASE(staging);
}

// A texture of slices to draw into, with one view of all of them as targets.
struct layers {
    ID3D11Texture2D *texture;
    ID3D11RenderTargetView *target;
};

static void release_layers(struct layers *layers) {
    PP_QUADS_RELEASE(layers->target);
    PP_QUADS_RELEASE(layers->texture);
}

static bool make_layers(struct stages *stages, unsigned side, unsigned slices, UINT misc,
                        struct layers *layers) {
    *layers = (struct layers){NULL, NULL};
    const D3D11_TEXTURE2D_DESC description = {
        .Width = side,
        .Height = side,
        .MipLevels = 1U,
        .ArraySize = slices,
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = (UINT)D3D11_BIND_RENDER_TARGET | (UINT)D3D11_BIND_SHADER_RESOURCE,
        .MiscFlags = misc,
    };
    const D3D11_RENDER_TARGET_VIEW_DESC view = {
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .ViewDimension = D3D11_RTV_DIMENSION_TEXTURE2DARRAY,
        .Texture2DArray = {.MipSlice = 0U, .FirstArraySlice = 0U, .ArraySize = slices},
    };
    return (succeeded(stages, "ID3D11Device::CreateTexture2D (layers)",
                      ID3D11Device_CreateTexture2D(stages->gpu.device, &description, NULL,
                                                   &layers->texture)) &&
            succeeded(stages, "ID3D11Device::CreateRenderTargetView (layers)",
                      ID3D11Device_CreateRenderTargetView(stages->gpu.device,
                                                          (ID3D11Resource *)layers->texture, &view,
                                                          &layers->target))) != 0;
}

// ---- Frames ---------------------------------------------------------------------------------

static void color_floats(struct pp_quads_color color, float floats[4]) {
    floats[0] = (float)color.red / 255.0F;
    floats[1] = (float)color.green / 255.0F;
    floats[2] = (float)color.blue / 255.0F;
    floats[3] = (float)color.alpha / 255.0F;
}

// Writes the constants and binds them to b0 of every stage.
static void set_values_on(const struct stages *stages, ID3D11DeviceContext *context,
                          const float values[VALUES]) {
    ID3D11DeviceContext_UpdateSubresource(context, (ID3D11Resource *)stages->constants, 0U, NULL,
                                          values, 0U, 0U);
    ID3D11DeviceContext_VSSetConstantBuffers(context, 0U, 1U, &stages->constants);
    ID3D11DeviceContext_HSSetConstantBuffers(context, 0U, 1U, &stages->constants);
    ID3D11DeviceContext_DSSetConstantBuffers(context, 0U, 1U, &stages->constants);
    ID3D11DeviceContext_GSSetConstantBuffers(context, 0U, 1U, &stages->constants);
    ID3D11DeviceContext_PSSetConstantBuffers(context, 0U, 1U, &stages->constants);
}

static void set_values(const struct stages *stages, const float values[VALUES]) {
    set_values_on(stages, stages->gpu.context, values);
}

static void set_viewport(ID3D11DeviceContext *context, unsigned side) {
    const D3D11_VIEWPORT viewport = {
        .Width = (float)side,
        .Height = (float)side,
        .MaxDepth = 1.0F,
    };
    ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
}

// The usual draw of a quad, with all of its state bound again. The target stays as it is.
static void place_quad(struct stages *stages, struct box box, struct pp_quads_color color,
                       float depth) {
    ID3D11DeviceContext *context = stages->gpu.context;
    const struct pipeline pipeline = {
        stages->place_shader, NULL, NULL, NULL, stages->color_shader, NULL,
    };
    float values[VALUES] = {
        (float)box.left,
        (float)box.top,
        (float)box.right,
        (float)box.bottom,
    };
    color_floats(color, &values[4]);
    values[8] = depth;
    bind_pipeline(context, &pipeline);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
    ID3D11DeviceContext_OMSetBlendState(context, NULL, NULL, 0xFFFFFFFFU);
    set_viewport(context, SIDE);
    set_values(stages, values);
    ID3D11DeviceContext_Draw(context, PP_QUADS_STRIP_VERTICES, 0U);
}

static void normal_draw(struct stages *stages, unsigned cell, struct pp_quads_color color) {
    place_quad(stages, cell_box(cell), color, 0.0F);
}

// Starts a frame in a target: nothing bound from before, the target cleared, and a normal draw.
// The step's draws follow in the same pass.
static void start_frame(struct stages *stages, const struct pp_quads_texture *target,
                        struct pp_quads_color clear, ID3D11DepthStencilView *depth) {
    ID3D11DeviceContext *context = stages->gpu.context;
    float floats[4];
    color_floats(clear, floats);
    ID3D11DeviceContext_ClearState(context);
    ID3D11DeviceContext_OMSetRenderTargets(context, 1U, &target->target, depth);
    ID3D11DeviceContext_ClearRenderTargetView(context, target->target, floats);
    if (depth != NULL) {
        ID3D11DeviceContext_ClearDepthStencilView(context, depth, D3D11_CLEAR_DEPTH, 1.0F, 0U);
    }
    normal_draw(stages, CELL_BEFORE, before_color);
}

static void start_screen(struct stages *stages) {
    start_frame(stages, &stages->screen, background, NULL);
}

static void finish_frame(struct stages *stages) { normal_draw(stages, CELL_AFTER, after_color); }

// Draws with a target of the step's own, in the middle of a frame of the screen.
static void use_target(struct stages *stages, ID3D11RenderTargetView *target,
                       ID3D11DepthStencilView *depth, unsigned side) {
    ID3D11DeviceContext *context = stages->gpu.context;
    ID3D11DeviceContext_OMSetRenderTargets(context, target != NULL ? 1U : 0U,
                                           target != NULL ? &target : NULL, depth);
    set_viewport(context, side);
}

static void back_to_screen(struct stages *stages) {
    use_target(stages, stages->screen.target, NULL, SIDE);
}

// Clears an own target to the background and makes it the target.
static void use_cleared(struct stages *stages, ID3D11RenderTargetView *target, unsigned side) {
    float floats[4];
    color_floats(background, floats);
    ID3D11DeviceContext_ClearRenderTargetView(stages->gpu.context, target, floats);
    use_target(stages, target, NULL, side);
}

// Judges what the screen or the target of the counts holds against the picture.
static void judge_target(struct stages *stages, const char *part,
                         const struct pp_quads_texture *target, unsigned tolerance) {
    read_slice(stages, target->texture, 0U, read_pixels);
    expect_picture(stages, part, read_pixels, SIDE, SIDE, tolerance, true);
}

static void judge_screen(struct stages *stages, const char *part) {
    judge_target(stages, part, &stages->screen, 0U);
}

// The screen of a frame whose step draws into a target of its own.
static void judge_untouched_screen(struct stages *stages) {
    picture_frame(background);
    judge_screen(stages, "the screen");
}

// Judges one slice of an array against the picture.
static void judge_slice(struct stages *stages, const char *part, ID3D11Texture2D *texture,
                        unsigned slice) {
    D3D11_TEXTURE2D_DESC description;
    ID3D11Texture2D_GetDesc(texture, &description);
    read_slice(stages, texture, slice, read_pixels);
    expect_picture(stages, part, read_pixels, description.Width, description.Height, 0U, false);
}

// ---- geometry -------------------------------------------------------------------------------

// Draws points that have no vertex buffer with the pipeline.
static void draw_points(struct stages *stages, const struct pipeline *pipeline, UINT count) {
    bind_pipeline(stages->gpu.context, pipeline);
    ID3D11DeviceContext_IASetPrimitiveTopology(stages->gpu.context,
                                               D3D11_PRIMITIVE_TOPOLOGY_POINTLIST);
    ID3D11DeviceContext_Draw(stages->gpu.context, count, 0U);
}

#define POINT_QUADS 56U

static void points_to_quads(struct stages *stages) {
    const struct recipe recipe = {
        .parts = {quads_hlsl},
        .vs = "vs_point",
        .gs = "gs_quads",
        .gs_profile = "gs_4_0",
        .ps = "ps_color",
    };
    struct pipeline pipeline;
    if (make_pipeline(stages, &recipe, &pipeline)) {
        const float values[VALUES] = {3.0F};
        start_screen(stages);
        set_values(stages, values);
        draw_points(stages, &pipeline, POINT_QUADS);
        finish_frame(stages);
        picture_frame(background);
        for (unsigned id = 0U; id < POINT_QUADS; id++) {
            if (id % 5U != 4U) {
                picture_rect(inner_box(id + 8U), color_of((4U * id) + 3U, 200U, 60U, 255U));
            }
        }
        judge_screen(stages, "56 points");
    }
    release_pipeline(&pipeline);
}

#define STRIP_QUADS 32U

static void several_strips(struct stages *stages) {
    const struct recipe recipe = {
        .parts = {quads_hlsl},
        .vs = "vs_point",
        .gs = "gs_strips",
        .ps = "ps_color",
    };
    struct pipeline pipeline;
    if (make_pipeline(stages, &recipe, &pipeline)) {
        start_screen(stages);
        draw_points(stages, &pipeline, 1U);
        finish_frame(stages);
        picture_frame(background);
        for (unsigned quad = 0U; quad < STRIP_QUADS; quad++) {
            picture_rect(inner_box(quad + 8U),
                         color_of((7U * quad) + 5U, 90U, 250U - (7U * quad), 255U));
        }
        judge_screen(stages, "32 quads of one shader");
    }
    release_pipeline(&pipeline);
}

#define READ_QUADS 8U
#define TEXELS_ACROSS 4U

// Two draws of four points in one pass. The constant that changes between them names the first
// quad of each.
static void draw_reads(struct stages *stages, const struct pipeline *pipeline) {
    for (unsigned first = 0U; first < READ_QUADS; first += TEXELS_ACROSS) {
        float values[VALUES] = {0.0F};
        values[4] = (float)first;
        set_values(stages, values);
        draw_points(stages, pipeline, TEXELS_ACROSS);
    }
}

static void what_it_reads(struct stages *stages) {
    static const uint32_t places[READ_QUADS] = {9U, 14U, 18U, 27U, 36U, 45U, 54U, 63U};
    uint8_t texels[READ_QUADS * PP_QUADS_PIXEL_BYTES];
    for (unsigned index = 0U; index < READ_QUADS; index++) {
        const struct pp_quads_color color =
            color_of(25U + (30U * index), 240U - (28U * index), 15U + (17U * index), 255U);
        memcpy(&texels[(size_t)index * PP_QUADS_PIXEL_BYTES], &color, sizeof color);
    }
    const struct recipe recipe = {
        .parts = {quads_hlsl},
        .vs = "vs_point",
        .gs = "gs_reads",
        .ps = "ps_color",
    };
    struct pipeline pipeline;
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    ID3D11ShaderResourceView *buffer =
        make_structured(stages, READ_QUADS, sizeof places[0], places);
    if (make_pipeline(stages, &recipe, &pipeline) && buffer != NULL &&
        pp_quads_texture_from(stages->run, &stages->gpu, TEXELS_ACROSS, 2U,
                              DXGI_FORMAT_R8G8B8A8_UNORM, texels,
                              TEXELS_ACROSS * PP_QUADS_PIXEL_BYTES, &texture)) {
        ID3D11ShaderResourceView *const views[2] = {texture.view, buffer};
        start_screen(stages);
        ID3D11DeviceContext_GSSetShaderResources(stages->gpu.context, 0U, 2U, views);
        ID3D11DeviceContext_GSSetSamplers(stages->gpu.context, 0U, 1U, &stages->nearest);
        draw_reads(stages, &pipeline);
        finish_frame(stages);
        picture_frame(background);
        for (unsigned index = 0U; index < READ_QUADS; index++) {
            struct pp_quads_color color;
            memcpy(&color, &texels[(size_t)index * PP_QUADS_PIXEL_BYTES], sizeof color);
            picture_rect(inner_box(places[index]), color);
        }
        judge_screen(stages, "texels and a buffer");
    }
    pp_quads_release_texture(&texture);
    PP_QUADS_RELEASE(buffer);
    release_pipeline(&pipeline);
}

// The draws of the four bands of the step "all draw calls": indexed, instanced and indexed,
// indirect, and indirect and indexed. Each point draws one small quad.
#define BANDS 4U
#define BAND_NUMBERS 48U
#define INDICES_16 38U
#define INDICES_32 40U
#define INSTANCES 5U

struct calls {
    ID3D11Buffer *numbers;
    ID3D11Buffer *instances;
    ID3D11Buffer *short_indices;
    ID3D11Buffer *long_indices;
    ID3D11Buffer *direct;
    ID3D11Buffer *indexed;
};

static void release_calls(struct calls *calls) {
    PP_QUADS_RELEASE(calls->indexed);
    PP_QUADS_RELEASE(calls->direct);
    PP_QUADS_RELEASE(calls->long_indices);
    PP_QUADS_RELEASE(calls->short_indices);
    PP_QUADS_RELEASE(calls->instances);
    PP_QUADS_RELEASE(calls->numbers);
}

// Vertex v has the number v - 3, so that a base vertex of 3 gives an index its own number. Both
// index buffers name the points backwards, so that SV_PrimitiveID differs from the number. The
// instance data are an offset in places and a mark.
static bool make_calls(struct stages *stages, struct calls *calls) {
    uint32_t numbers[BAND_NUMBERS];
    for (unsigned vertex = 0U; vertex < BAND_NUMBERS; vertex++) {
        numbers[vertex] = vertex < 3U ? 50U : vertex - 3U;
    }
    static const uint32_t instances[INSTANCES][2] = {
        {0U, 77U}, {0U, 111U}, {40U, 222U}, {0U, 150U}, {0U, 200U},
    };
    uint16_t short_indices[INDICES_16] = {40U, 41U};
    for (unsigned index = 2U; index < INDICES_16; index++) {
        short_indices[index] = (uint16_t)(INDICES_16 - 1U - index);
    }
    uint32_t long_indices[INDICES_32];
    for (unsigned index = 0U; index < INDICES_32; index++) {
        long_indices[index] = INDICES_32 - 1U - index;
    }
    static const UINT direct[5] = {36U, 1U, 4U, 3U, 0U};
    static const UINT indexed[5] = {36U, 1U, 2U, 3U, 4U};
    calls->numbers = make_buffer(stages, D3D11_BIND_VERTEX_BUFFER, sizeof numbers, numbers);
    calls->instances = make_buffer(stages, D3D11_BIND_VERTEX_BUFFER, sizeof instances, instances);
    calls->short_indices =
        make_buffer(stages, D3D11_BIND_INDEX_BUFFER, sizeof short_indices, short_indices);
    calls->long_indices =
        make_buffer(stages, D3D11_BIND_INDEX_BUFFER, sizeof long_indices, long_indices);
    calls->direct = make_arguments(stages, direct);
    calls->indexed = make_arguments(stages, indexed);
    return (calls->numbers != NULL && calls->instances != NULL && calls->short_indices != NULL &&
            calls->long_indices != NULL && calls->direct != NULL && calls->indexed != NULL) != 0;
}

// The constants of a band: its number, the places in a row, their distance and the side of a quad.
static void set_band(struct stages *stages, unsigned band) {
    float values[VALUES] = {(float)band, 16.0F, 4.0F, 2.0F};
    if (band == 1U) {
        values[1] = 32.0F;
        values[2] = 2.0F;
        values[3] = 1.0F;
    }
    set_values(stages, values);
}

static void draw_bands(struct stages *stages, const struct calls *calls) {
    ID3D11DeviceContext *context = stages->gpu.context;
    ID3D11Buffer *const buffers[2] = {calls->numbers, calls->instances};
    const UINT strides[2] = {sizeof(uint32_t), 2U * sizeof(uint32_t)};
    const UINT offsets[2] = {0U, 0U};
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 2U, buffers, strides, offsets);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_POINTLIST);
    ID3D11DeviceContext_IASetIndexBuffer(context, calls->short_indices, DXGI_FORMAT_R16_UINT, 0U);
    set_band(stages, 0U);
    ID3D11DeviceContext_DrawIndexed(context, INDICES_16 - 2U, 2U, 3);
    ID3D11DeviceContext_IASetIndexBuffer(context, calls->long_indices, DXGI_FORMAT_R32_UINT, 0U);
    set_band(stages, 1U);
    ID3D11DeviceContext_DrawIndexedInstanced(context, INDICES_32, 2U, 0U, 3, 1U);
    set_band(stages, 2U);
    ID3D11DeviceContext_DrawInstancedIndirect(context, calls->direct, 16U);
    ID3D11DeviceContext_IASetIndexBuffer(context, calls->short_indices, DXGI_FORMAT_R16_UINT, 0U);
    set_band(stages, 3U);
    ID3D11DeviceContext_DrawIndexedInstancedIndirect(context, calls->indexed, 16U);
}

// The quads of one instance of a band, by the primitive number of each point.
static void picture_band(unsigned band, unsigned offset, unsigned mark) {
    const unsigned points = band == 1U ? INDICES_32 : 36U;
    const unsigned columns = band == 1U ? 32U : 16U;
    const unsigned spacing = band == 1U ? 2U : 4U;
    const unsigned size = band == 1U ? 1U : 2U;
    for (unsigned id = 0U; id < points; id++) {
        const unsigned number = band == 2U ? id + 1U : points - 1U - id;
        const unsigned place = number + offset;
        const unsigned left = ((place % columns) * spacing) + 1U;
        const unsigned top = 9U + (14U * band) + ((place / columns) * spacing);
        const struct box box = {left, top, left + size, top + size};
        picture_rect(box, color_of((6U * id) + 10U, mark, (60U * band) + 30U, 255U));
    }
}

static void all_draw_calls(struct stages *stages) {
    const D3D11_INPUT_ELEMENT_DESC elements[2] = {
        {"NUMBER", 0U, DXGI_FORMAT_R32_UINT, 0U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {"INSTANCE", 0U, DXGI_FORMAT_R32G32_UINT, 1U, 0U, D3D11_INPUT_PER_INSTANCE_DATA, 1U},
    };
    const struct recipe recipe = {
        .parts = {calls_hlsl},
        .vs = "vs_numbered",
        .gs = "gs_calls",
        .ps = "ps_color",
        .elements = elements,
        .element_count = 2U,
    };
    struct pipeline pipeline;
    struct calls calls = {NULL, NULL, NULL, NULL, NULL, NULL};
    if (make_pipeline(stages, &recipe, &pipeline) && make_calls(stages, &calls)) {
        start_screen(stages);
        bind_pipeline(stages->gpu.context, &pipeline);
        draw_bands(stages, &calls);
        finish_frame(stages);
        picture_frame(background);
        picture_band(0U, 0U, 77U);
        picture_band(1U, 0U, 111U);
        picture_band(1U, 40U, 222U);
        picture_band(2U, 0U, 150U);
        picture_band(3U, 0U, 200U);
        judge_screen(stages, "four kinds of draw calls");
    }
    release_calls(&calls);
    release_pipeline(&pipeline);
}

// A line strip of 40 vertices, 11 triangles with their neighbors and a strip of 8 vertices with
// a cut after the fourth, one after the other in one vertex buffer.
#define LINE_VERTICES 40U
#define NEIGHBOR_PRIMITIVES 11U
#define NEIGHBOR_VERTICES (6U * NEIGHBOR_PRIMITIVES)
#define CUT_VERTICES 8U
#define CUT_INDICES 9U
#define CELLED_VERTICES (LINE_VERTICES + NEIGHBOR_VERTICES + CUT_VERTICES)

struct celled {
    uint32_t cell;
    uint32_t number;
};

static void fill_celled(struct celled *vertices) {
    // The fourth vertex has the cell of the first, so that a line across the cut would show there.
    static const uint32_t cut_cells[CUT_VERTICES] = {58U, 59U, 60U, 58U, 61U, 62U, 63U, 61U};
    for (unsigned vertex = 0U; vertex < LINE_VERTICES; vertex++) {
        const unsigned cell = vertex < LINE_VERTICES - 1U ? 8U + vertex : 8U;
        vertices[vertex] = (struct celled){cell, (3U * vertex) + 7U};
    }
    for (unsigned vertex = 0U; vertex < NEIGHBOR_VERTICES; vertex++) {
        vertices[LINE_VERTICES + vertex] = (struct celled){47U + (vertex / 6U), (3U * vertex) + 1U};
    }
    for (unsigned vertex = 0U; vertex < CUT_VERTICES; vertex++) {
        vertices[LINE_VERTICES + NEIGHBOR_VERTICES + vertex] =
            (struct celled){cut_cells[vertex], 200U + vertex};
    }
}

struct shapes {
    ID3D11Buffer *vertices;
    ID3D11Buffer *indices;
    struct pipeline lines;
    struct pipeline neighbors;
};

static void draw_shapes(struct stages *stages, const struct shapes *shapes) {
    ID3D11DeviceContext *context = stages->gpu.context;
    const UINT stride = sizeof(struct celled);
    const UINT offset = 0U;
    float values[VALUES] = {1.0F};
    bind_pipeline(context, &shapes->lines);
    set_values(stages, values);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &shapes->vertices, &stride, &offset);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_LINESTRIP);
    ID3D11DeviceContext_Draw(context, LINE_VERTICES, 0U);
    bind_pipeline(context, &shapes->neighbors);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST_ADJ);
    ID3D11DeviceContext_Draw(context, NEIGHBOR_VERTICES, LINE_VERTICES);
    bind_pipeline(context, &shapes->lines);
    values[0] = 0.0F;
    set_values(stages, values);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_LINESTRIP);
    ID3D11DeviceContext_IASetIndexBuffer(context, shapes->indices, DXGI_FORMAT_R16_UINT, 0U);
    ID3D11DeviceContext_DrawIndexed(context, CUT_INDICES, 0U,
                                    (INT)(LINE_VERTICES + NEIGHBOR_VERTICES));
}

static void picture_shapes(const struct celled *vertices) {
    picture_frame(background);
    for (unsigned id = 0U; id < LINE_VERTICES - 1U; id++) {
        picture_rect(inner_box(vertices[id].cell),
                     color_of(vertices[id].number, vertices[id + 1U].number, (6U * id) + 5U, 255U));
    }
    for (unsigned id = 0U; id < NEIGHBOR_PRIMITIVES; id++) {
        const struct celled *six = &vertices[LINE_VERTICES + (6U * id)];
        picture_rect(inner_box(six[0].cell),
                     color_of(six[1].number, six[3].number, six[5].number, 100U + id));
    }
    static const unsigned firsts[6] = {0U, 1U, 2U, 4U, 5U, 6U};
    const struct celled *cut = &vertices[LINE_VERTICES + NEIGHBOR_VERTICES];
    for (unsigned line = 0U; line < 6U; line++) {
        const unsigned first = firsts[line];
        picture_rect(inner_box(cut[first].cell),
                     color_of(cut[first].number, cut[first + 1U].number, 77U, 255U));
    }
}

static void strips_and_neighbors(struct stages *stages) {
    const D3D11_INPUT_ELEMENT_DESC elements[2] = {
        {"CELL", 0U, DXGI_FORMAT_R32_UINT, 0U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {"NUMBER", 0U, DXGI_FORMAT_R32_UINT, 0U, 4U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
    };
    struct recipe recipe = {
        .parts = {calls_hlsl},
        .vs = "vs_celled",
        .gs = "gs_ends",
        .ps = "ps_color",
        .elements = elements,
        .element_count = 2U,
    };
    static const uint16_t indices[CUT_INDICES] = {0U, 1U, 2U, 3U, 0xFFFFU, 4U, 5U, 6U, 7U};
    struct celled vertices[CELLED_VERTICES];
    fill_celled(vertices);
    struct shapes shapes = {0};
    const bool lines = make_pipeline(stages, &recipe, &shapes.lines);
    recipe.gs = "gs_neighbors";
    const bool neighbors = make_pipeline(stages, &recipe, &shapes.neighbors);
    shapes.vertices = make_buffer(stages, D3D11_BIND_VERTEX_BUFFER, sizeof vertices, vertices);
    shapes.indices = make_buffer(stages, D3D11_BIND_INDEX_BUFFER, sizeof indices, indices);
    if (lines && neighbors && shapes.vertices != NULL && shapes.indices != NULL) {
        start_screen(stages);
        draw_shapes(stages, &shapes);
        finish_frame(stages);
        picture_shapes(vertices);
        judge_screen(stages, "lines, neighbors and a cut");
    }
    PP_QUADS_RELEASE(shapes.indices);
    PP_QUADS_RELEASE(shapes.vertices);
    release_pipeline(&shapes.neighbors);
    release_pipeline(&shapes.lines);
}

static void row_geometry(struct stages *stages) {
    run_step(stages, "points to quads", points_to_quads);
    run_step(stages, "several strips", several_strips);
    run_step(stages, "what it reads", what_it_reads);
    run_step(stages, "all draw calls", all_draw_calls);
    run_step(stages, "strips and neighbors", strips_and_neighbors);
}

// ---- layers ---------------------------------------------------------------------------------

#define ARRAY_LAYERS 4U

// The constants that place a quad of six vertices over a box.
static void set_square(struct stages *stages, struct box box) {
    const float values[VALUES] = {
        (float)box.left,
        (float)box.top,
        (float)box.right,
        (float)box.bottom,
    };
    set_values(stages, values);
}

static void draw_square(struct stages *stages, const struct pipeline *pipeline) {
    bind_pipeline(stages->gpu.context, pipeline);
    ID3D11DeviceContext_IASetPrimitiveTopology(stages->gpu.context,
                                               D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ID3D11DeviceContext_Draw(stages->gpu.context, PP_QUADS_LIST_VERTICES, 0U);
}

static void an_array_of_four(struct stages *stages) {
    const struct recipe recipe = {
        .parts = {layers_hlsl, more_layers_hlsl},
        .vs = "vs_square",
        .gs = "gs_array",
        .ps = "ps_layered",
    };
    struct pipeline pipeline;
    struct layers layers = {NULL, NULL};
    if (make_pipeline(stages, &recipe, &pipeline) &&
        make_layers(stages, SIDE, ARRAY_LAYERS, 0U, &layers)) {
        start_screen(stages);
        use_cleared(stages, layers.target, SIDE);
        set_square(stages, (struct box){8U, 8U, 32U, 32U});
        draw_square(stages, &pipeline);
        back_to_screen(stages);
        finish_frame(stages);
        judge_untouched_screen(stages);
        for (unsigned layer = 0U; layer < ARRAY_LAYERS; layer++) {
            const unsigned shift = 8U * layer;
            const struct box box = {8U + shift, 8U + shift, 32U + shift, 32U + shift};
            char part[32];
            (void)snprintf(part, sizeof part, "layer %u", layer);
            picture_start(background);
            picture_rect(box, color_of((60U * layer) + 20U, 200U - (40U * layer), 80U, 255U));
            judge_slice(stages, part, layers.texture, layer);
        }
    }
    release_layers(&layers);
    release_pipeline(&pipeline);
}

#define FACES 6U
#define FACE_SIDE 32U

static struct pp_quads_color face_color(unsigned face) {
    return color_of((40U * face) + 30U, 250U - (40U * face), 100U + (20U * face), 255U);
}

struct cube {
    struct layers layers;
    ID3D11ShaderResourceView *view;
    struct pipeline faces;
    struct pipeline sky;
};

static void release_cube(struct cube *cube) {
    release_pipeline(&cube->sky);
    release_pipeline(&cube->faces);
    PP_QUADS_RELEASE(cube->view);
    release_layers(&cube->layers);
}

static bool make_cube(struct stages *stages, struct cube *cube) {
    struct recipe recipe = {
        .parts = {layers_hlsl, more_layers_hlsl},
        .vs = "vs_point",
        .gs = "gs_faces",
        .ps = "ps_flat",
    };
    const bool faces = make_pipeline(stages, &recipe, &cube->faces);
    recipe.vs = "vs_place";
    recipe.gs = NULL;
    recipe.ps = "ps_sky";
    const bool sky = make_pipeline(stages, &recipe, &cube->sky);
    if (!faces || !sky ||
        !make_layers(stages, FACE_SIDE, FACES, D3D11_RESOURCE_MISC_TEXTURECUBE, &cube->layers)) {
        return false;
    }
    const D3D11_SHADER_RESOURCE_VIEW_DESC description = {
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .ViewDimension = D3D11_SRV_DIMENSION_TEXTURECUBE,
        .TextureCube = {.MostDetailedMip = 0U, .MipLevels = 1U},
    };
    return succeeded(stages, "ID3D11Device::CreateShaderResourceView (cube)",
                     ID3D11Device_CreateShaderResourceView(stages->gpu.device,
                                                           (ID3D11Resource *)cube->layers.texture,
                                                           &description, &cube->view));
}

// Six cells of the screen that sample the middle of each face with a normal draw.
static void sample_cube(struct stages *stages, const struct cube *cube) {
    static const float directions[FACES][3] = {
        {1.0F, 0.0F, 0.0F},  {-1.0F, 0.0F, 0.0F}, {0.0F, 1.0F, 0.0F},
        {0.0F, -1.0F, 0.0F}, {0.0F, 0.0F, 1.0F},  {0.0F, 0.0F, -1.0F},
    };
    ID3D11DeviceContext *context = stages->gpu.context;
    bind_pipeline(context, &cube->sky);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
    ID3D11DeviceContext_PSSetShaderResources(context, 0U, 1U, &cube->view);
    ID3D11DeviceContext_PSSetSamplers(context, 0U, 1U, &stages->nearest);
    for (unsigned face = 0U; face < FACES; face++) {
        const struct box box = cell_box(8U + face);
        float values[VALUES] = {
            (float)box.left,
            (float)box.top,
            (float)box.right,
            (float)box.bottom,
        };
        memcpy(&values[12], directions[face], sizeof directions[face]);
        set_values(stages, values);
        ID3D11DeviceContext_Draw(context, PP_QUADS_STRIP_VERTICES, 0U);
    }
}

static void judge_cube(struct stages *stages, const struct cube *cube) {
    picture_frame(background);
    for (unsigned face = 0U; face < FACES; face++) {
        picture_rect(cell_box(8U + face), face_color(face));
    }
    judge_screen(stages, "six cells that sample the cube");
    for (unsigned face = 0U; face < FACES; face++) {
        char part[32];
        (void)snprintf(part, sizeof part, "face %u", face);
        picture_start(background);
        picture_rect((struct box){0U, 0U, FACE_SIDE, FACE_SIDE}, face_color(face));
        judge_slice(stages, part, cube->layers.texture, face);
    }
}

static void a_cube_map(struct stages *stages) {
    struct cube cube = {0};
    if (make_cube(stages, &cube)) {
        start_screen(stages);
        use_cleared(stages, cube.layers.target, FACE_SIDE);
        draw_points(stages, &cube.faces, 1U);
        back_to_screen(stages);
        sample_cube(stages, &cube);
        finish_frame(stages);
        judge_cube(stages, &cube);
    }
    release_cube(&cube);
}

#define CASCADES 3U

struct depth_layers {
    ID3D11Texture2D *texture;
    ID3D11DepthStencilView *view;
};

static bool make_depth_layers(struct stages *stages, unsigned slices, struct depth_layers *depth) {
    *depth = (struct depth_layers){NULL, NULL};
    const D3D11_TEXTURE2D_DESC description = {
        .Width = SIDE,
        .Height = SIDE,
        .MipLevels = 1U,
        .ArraySize = slices,
        .Format = DXGI_FORMAT_R32_TYPELESS,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_DEPTH_STENCIL,
    };
    const D3D11_DEPTH_STENCIL_VIEW_DESC view = {
        .Format = DXGI_FORMAT_D32_FLOAT,
        .ViewDimension = D3D11_DSV_DIMENSION_TEXTURE2DARRAY,
        .Texture2DArray = {.MipSlice = 0U, .FirstArraySlice = 0U, .ArraySize = slices},
    };
    return (succeeded(stages, "ID3D11Device::CreateTexture2D (depth)",
                      ID3D11Device_CreateTexture2D(stages->gpu.device, &description, NULL,
                                                   &depth->texture)) &&
            succeeded(stages, "ID3D11Device::CreateDepthStencilView",
                      ID3D11Device_CreateDepthStencilView(stages->gpu.device,
                                                          (ID3D11Resource *)depth->texture, &view,
                                                          &depth->view))) != 0;
}

static void release_depth_layers(struct depth_layers *depth) {
    PP_QUADS_RELEASE(depth->view);
    PP_QUADS_RELEASE(depth->texture);
}

// Each slice holds its own depth inside the box, and the depth of the clear outside it.
static void expect_cascades(struct stages *stages, const struct depth_layers *depth,
                            struct box box) {
    static uint32_t is[PIXELS];
    static uint32_t wanted[PIXELS];
    for (unsigned slice = 0U; slice < CASCADES; slice++) {
        for (unsigned at = 0U; at < PIXELS; at++) {
            const unsigned x = at % SIDE;
            const unsigned y = at / SIDE;
            const bool inside =
                (x >= box.left && x < box.right && y >= box.top && y < box.bottom) != 0;
            wanted[at] = bits_of(inside ? 0.25F * (float)(slice + 1U) : 1.0F);
        }
        read_slice(stages, depth->texture, slice, (uint8_t *)is);
        char part[32];
        (void)snprintf(part, sizeof part, "slice %u", slice);
        expect_words(stages, part,
                     (struct words){is, wanted, (unsigned)PIXELS, bits_of(1.0F), false});
    }
}

static void draw_cascades(struct stages *stages, const char *geometry) {
    const struct recipe recipe = {
        .parts = {layers_hlsl, more_layers_hlsl},
        .vs = "vs_square",
        .gs = geometry,
    };
    const struct box box = {8U, 16U, 56U, 48U};
    // The corners of the square and, in value[2], the depth of each slice.
    float values[VALUES] = {
        (float)box.left,
        (float)box.top,
        (float)box.right,
        (float)box.bottom,
    };
    for (unsigned slice = 0U; slice < CASCADES; slice++) {
        values[8U + slice] = 0.25F * (float)(slice + 1U);
    }
    struct pipeline pipeline;
    struct depth_layers depth = {NULL, NULL};
    if (make_pipeline(stages, &recipe, &pipeline) && make_depth_layers(stages, CASCADES, &depth)) {
        start_screen(stages);
        ID3D11DeviceContext_ClearDepthStencilView(stages->gpu.context, depth.view,
                                                  D3D11_CLEAR_DEPTH, 1.0F, 0U);
        use_target(stages, NULL, depth.view, SIDE);
        set_values(stages, values);
        draw_square(stages, &pipeline);
        back_to_screen(stages);
        finish_frame(stages);
        judge_untouched_screen(stages);
        expect_cascades(stages, &depth, box);
    }
    release_depth_layers(&depth);
    release_pipeline(&pipeline);
}

// The geometry shader reads the depth of each slice from the constants, as it reads the matrix
// of each cascade in a game.
static void cascades(struct stages *stages) { draw_cascades(stages, "gs_cascades"); }

#define VIEWPORTS 4U

// The four parts of the screen below the top row.
static struct box viewport_box(unsigned index) {
    const unsigned left = (index % 2U) * 32U;
    const unsigned top = CELL + ((index / 2U) * 28U);
    return (struct box){left, top, left + 32U, top + 28U};
}

static void viewports(struct stages *stages) {
    const struct recipe recipe = {
        .parts = {layers_hlsl, more_layers_hlsl},
        .vs = "vs_point",
        .gs = "gs_viewports",
        .ps = "ps_viewported",
    };
    struct pipeline pipeline;
    if (make_pipeline(stages, &recipe, &pipeline)) {
        D3D11_VIEWPORT areas[VIEWPORTS];
        for (unsigned index = 0U; index < VIEWPORTS; index++) {
            const struct box box = viewport_box(index);
            areas[index] = (D3D11_VIEWPORT){
                (float)box.left, (float)box.top, 32.0F, 28.0F, 0.0F, 1.0F,
            };
        }
        start_screen(stages);
        ID3D11DeviceContext_RSSetViewports(stages->gpu.context, VIEWPORTS, areas);
        draw_points(stages, &pipeline, 1U);
        finish_frame(stages);
        picture_frame(background);
        for (unsigned index = 0U; index < VIEWPORTS; index++) {
            picture_rect(viewport_box(index),
                         color_of((50U * index) + 40U, 100U, 220U - (50U * index), 255U));
        }
        judge_screen(stages, "four viewports");
    }
    release_pipeline(&pipeline);
}

#define PASSED_SLICES 3U

static void pass_through(struct stages *stages) {
    const struct recipe recipe = {
        .parts = {layers_hlsl, more_layers_hlsl},
        .vs = "vs_slices",
        .gs = "gs_forward",
        .ps = "ps_flat",
    };
    struct pipeline pipeline;
    struct layers layers = {NULL, NULL};
    if (make_pipeline(stages, &recipe, &pipeline) &&
        make_layers(stages, SIDE, PASSED_SLICES, 0U, &layers)) {
        start_screen(stages);
        use_cleared(stages, layers.target, SIDE);
        bind_pipeline(stages->gpu.context, &pipeline);
        ID3D11DeviceContext_IASetPrimitiveTopology(stages->gpu.context,
                                                   D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ID3D11DeviceContext_DrawInstanced(stages->gpu.context, PP_QUADS_LIST_VERTICES,
                                          PASSED_SLICES, 0U, 0U);
        back_to_screen(stages);
        finish_frame(stages);
        judge_untouched_screen(stages);
        for (unsigned slice = 0U; slice < PASSED_SLICES; slice++) {
            const unsigned left = 8U + (12U * slice);
            const unsigned top = 16U + (8U * slice);
            char part[32];
            (void)snprintf(part, sizeof part, "slice %u", slice);
            picture_start(background);
            picture_rect((struct box){left, top, left + 16U, top + 16U},
                         color_of((70U * slice) + 40U, 150U, 200U - (60U * slice), 255U));
            judge_slice(stages, part, layers.texture, slice);
        }
    }
    release_layers(&layers);
    release_pipeline(&pipeline);
}

static void row_layers(struct stages *stages) {
    if (!stages->pass_only) {
        run_step(stages, "an array of four", an_array_of_four);
        run_step(stages, "a cube map", a_cube_map);
        run_step(stages, "cascades", cascades);
        run_step(stages, "viewports", viewports);
    }
    run_step(stages, "pass-through", pass_through);
}

// ---- tessellation ---------------------------------------------------------------------------

// A place in pixels, the only attribute of most control points.
struct place {
    float x;
    float y;
};

static const D3D11_INPUT_ELEMENT_DESC place_elements[1] = {
    {"PLACE", 0U, DXGI_FORMAT_R32G32_FLOAT, 0U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
};

// The square that most steps cover, as two triangle patches, both clockwise, and as two quad
// patches beside each other: top left, top right, bottom left, bottom right.
static const struct place square_triangles[6] = {
    {8.0F, 8.0F}, {56.0F, 8.0F}, {56.0F, 56.0F}, {8.0F, 8.0F}, {56.0F, 56.0F}, {8.0F, 56.0F},
};
static const struct place square_quads[8] = {
    {8.0F, 8.0F},  {32.0F, 8.0F}, {8.0F, 56.0F},  {32.0F, 56.0F},
    {32.0F, 8.0F}, {56.0F, 8.0F}, {32.0F, 56.0F}, {56.0F, 56.0F},
};
static const struct box square = {8U, 8U, 56U, 56U};

static void rect_corners(struct place *corners, float left, float top, float right, float bottom) {
    corners[0] = (struct place){left, top};
    corners[1] = (struct place){right, top};
    corners[2] = (struct place){left, bottom};
    corners[3] = (struct place){right, bottom};
}

// The patches of one domain with one partitioning and output winding. Partitioning and winding are
// strings with their quotes.
static bool make_domain(struct stages *stages, bool quads, const char *partitioning,
                        const char *winding, struct pipeline *pipeline) {
    const D3D_SHADER_MACRO macros[3] = {
        {"PARTITIONING", partitioning},
        {"TOPOLOGY", winding},
        {NULL, NULL},
    };
    const struct recipe recipe = {
        .parts = {tess_hlsl, domains_hlsl},
        .macros = macros,
        .vs = "vs_control",
        .hs = quads ? "hs_quad" : "hs_triangle",
        .ds = quads ? "ds_quad" : "ds_triangle",
        .ps = "ps_color",
        .elements = place_elements,
        .element_count = 1U,
    };
    return make_pipeline(stages, &recipe, pipeline);
}

// A buffer of places to draw patches from.
static ID3D11Buffer *make_places(struct stages *stages, const struct place *places, size_t count) {
    return make_buffer(stages, D3D11_BIND_VERTEX_BUFFER, (UINT)(count * sizeof places[0]), places);
}

static void set_factors(struct stages *stages, const float edges[4], const float inside[2]) {
    const float values[VALUES] = {
        edges[0], edges[1], edges[2], edges[3], inside[0], inside[1], 0.0F, 0.0F, 1.0F,
    };
    set_values(stages, values);
}

// Binds patches of points control points for drawing into the counts, one added for each draw.
static void bind_patches(struct stages *stages, const struct pipeline *pipeline,
                         ID3D11Buffer *places, unsigned points) {
    static const D3D11_PRIMITIVE_TOPOLOGY topologies[5] = {
        D3D11_PRIMITIVE_TOPOLOGY_UNDEFINED,
        D3D11_PRIMITIVE_TOPOLOGY_1_CONTROL_POINT_PATCHLIST,
        D3D11_PRIMITIVE_TOPOLOGY_2_CONTROL_POINT_PATCHLIST,
        D3D11_PRIMITIVE_TOPOLOGY_3_CONTROL_POINT_PATCHLIST,
        D3D11_PRIMITIVE_TOPOLOGY_4_CONTROL_POINT_PATCHLIST,
    };
    ID3D11DeviceContext *context = stages->gpu.context;
    const UINT stride = sizeof(struct place);
    const UINT offset = 0U;
    bind_pipeline(context, pipeline);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &places, &stride, &offset);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, topologies[points]);
    ID3D11DeviceContext_OMSetBlendState(context, stages->additive, NULL, 0xFFFFFFFFU);
}

// A frame of the counts with one draw of patches.
struct patch_draw {
    const struct pipeline *pipeline;
    ID3D11Buffer *places;
    unsigned points;
    UINT vertices;
    float edges[4];
    float inside[2];
};

static void draw_patches(struct stages *stages, const struct patch_draw *draw) {
    start_frame(stages, &stages->counts, nothing, NULL);
    set_factors(stages, draw->edges, draw->inside);
    bind_patches(stages, draw->pipeline, draw->places, draw->points);
    ID3D11DeviceContext_Draw(stages->gpu.context, draw->vertices, 0U);
    finish_frame(stages);
}

// Draws the square's patches and judges that each of its pixels counts one draw, or with drawn
// false that no pixel counts any.
static void expect_square(struct stages *stages, const struct patch_draw *draw, bool drawn,
                          const char *part) {
    draw_patches(stages, draw);
    picture_frame(nothing);
    if (drawn) {
        picture_rect(square, one_draw);
    }
    judge_target(stages, part, &stages->counts, COUNT_TOLERANCE);
}

static void triangles(struct stages *stages) {
    static const char *const partitionings[2] = {"\"integer\"", "\"pow2\""};
    static const float factors[5][2] = {
        {4.0F, 4.0F}, {8.0F, 3.0F}, {1.0F, 1.0F}, {4.0F, 7.0F}, {2.0F, 64.0F},
    };
    ID3D11Buffer *places = make_places(stages, square_triangles, 6U);
    for (unsigned index = 0U; index < 2U; index++) {
        struct pipeline pipeline;
        const bool ready =
            make_domain(stages, false, partitionings[index], "\"triangle_cw\"", &pipeline);
        for (unsigned set = 0U; set < 5U && ready && places != NULL; set++) {
            const float outer = factors[set][0];
            const struct patch_draw draw = {
                &pipeline,
                places,
                3U,
                6U,
                {outer, outer, outer, outer},
                {factors[set][1], factors[set][1]},
            };
            char part[64];
            (void)snprintf(part, sizeof part, "%s, factors %u/%u", partitionings[index],
                           (unsigned)outer, (unsigned)factors[set][1]);
            expect_square(stages, &draw, true, part);
        }
        release_pipeline(&pipeline);
    }
    PP_QUADS_RELEASE(places);
}

struct factor_set {
    float edges[4];
    float inside[2];
};

#define QUAD_SETS 6U

static void quad_factor_sets(struct stages *stages, const struct pipeline *pipeline,
                             ID3D11Buffer *places, const char *partitioning) {
    static const struct factor_set sets[QUAD_SETS] = {
        {{4.0F, 4.0F, 4.0F, 4.0F}, {4.0F, 4.0F}},   {{5.0F, 3.0F, 7.0F, 2.0F}, {3.0F, 5.0F}},
        {{2.5F, 3.25F, 4.75F, 6.1F}, {5.5F, 3.3F}}, {{1.0F, 1.0F, 1.0F, 1.0F}, {1.0F, 1.0F}},
        {{1.0F, 1.0F, 1.0F, 1.0F}, {5.0F, 1.0F}},   {{64.0F, 64.0F, 64.0F, 64.0F}, {64.0F, 64.0F}},
    };
    for (unsigned set = 0U; set < QUAD_SETS; set++) {
        struct patch_draw draw = {pipeline, places, 4U, 8U, {0.0F}, {0.0F}};
        memcpy(draw.edges, sets[set].edges, sizeof draw.edges);
        memcpy(draw.inside, sets[set].inside, sizeof draw.inside);
        char part[64];
        (void)snprintf(part, sizeof part, "%s, factor set %u", partitioning, set);
        expect_square(stages, &draw, true, part);
    }
}

static void quads(struct stages *stages) {
    static const char *const partitionings[4] = {
        "\"integer\"",
        "\"fractional_odd\"",
        "\"fractional_even\"",
        "\"pow2\"",
    };
    ID3D11Buffer *places = make_places(stages, square_quads, 8U);
    for (unsigned index = 0U; index < 4U; index++) {
        struct pipeline pipeline;
        if (make_domain(stages, true, partitionings[index], "\"triangle_cw\"", &pipeline) &&
            places != NULL) {
            quad_factor_sets(stages, &pipeline, places, partitionings[index]);
        }
        release_pipeline(&pipeline);
    }
    PP_QUADS_RELEASE(places);
}

// The outer factor that culls, on one edge of each patch: 0, -1 and a NaN. An inside factor of 0
// culls nothing, and of the two windings only the clockwise one shows with the back faces culled.
static void culled_domain(struct stages *stages, bool quads_domain) {
    const char *domain = quads_domain ? "quad" : "triangle";
    const unsigned points = quads_domain ? 4U : 3U;
    const UINT vertices = quads_domain ? 8U : 6U;
    const uint32_t nan_bits = 0x7FC00000U;
    float not_a_number = 0.0F;
    memcpy(&not_a_number, &nan_bits, sizeof not_a_number);
    const float culling[3] = {0.0F, -1.0F, not_a_number};
    static const char *const culling_names[3] = {"0", "-1", "a NaN"};
    struct pipeline clockwise;
    struct pipeline counter;
    const bool first =
        make_domain(stages, quads_domain, "\"integer\"", "\"triangle_cw\"", &clockwise);
    const bool second =
        make_domain(stages, quads_domain, "\"integer\"", "\"triangle_ccw\"", &counter);
    ID3D11Buffer *places =
        make_places(stages, quads_domain ? square_quads : square_triangles, vertices);
    if (first && second && places != NULL) {
        struct patch_draw draw = {
            &clockwise, places, points, vertices, {4.0F, 4.0F, 4.0F, 4.0F}, {4.0F, 4.0F},
        };
        char part[64];
        (void)snprintf(part, sizeof part, "%s domain, clockwise", domain);
        expect_square(stages, &draw, true, part);
        for (unsigned index = 0U; index < 3U; index++) {
            draw.edges[1] = culling[index];
            (void)snprintf(part, sizeof part, "%s domain, an edge factor of %s", domain,
                           culling_names[index]);
            expect_square(stages, &draw, false, part);
        }
        draw.edges[1] = 4.0F;
        draw.inside[0] = 0.0F;
        draw.inside[1] = 0.0F;
        (void)snprintf(part, sizeof part, "%s domain, an inside factor of 0", domain);
        expect_square(stages, &draw, true, part);
        draw.pipeline = &counter;
        draw.inside[0] = 4.0F;
        draw.inside[1] = 4.0F;
        (void)snprintf(part, sizeof part, "%s domain, counterclockwise", domain);
        expect_square(stages, &draw, false, part);
    }
    PP_QUADS_RELEASE(places);
    release_pipeline(&counter);
    release_pipeline(&clockwise);
}

static void culled_patches(struct stages *stages) {
    culled_domain(stages, false);
    culled_domain(stages, true);
}

#define PATCHES_ACROSS 6U
// 6 by 6.
#define MANY_PATCHES 36U

// Every seventh patch is culled, the others have factors from 1 to 8.
static float patch_factor(unsigned patch) {
    return patch % 7U == 6U ? 0.0F : (float)(((patch * 3U) % 8U) + 1U);
}

static struct box patch_box(unsigned patch) {
    const unsigned left = 8U + ((patch % PATCHES_ACROSS) * CELL);
    const unsigned top = 8U + ((patch / PATCHES_ACROSS) * CELL);
    return (struct box){left, top, left + CELL, top + CELL};
}

static void many_patches(struct stages *stages) {
    struct place places[4U * MANY_PATCHES];
    float factors[MANY_PATCHES];
    for (unsigned patch = 0U; patch < MANY_PATCHES; patch++) {
        const struct box box = patch_box(patch);
        rect_corners(&places[(size_t)patch * 4U], (float)box.left, (float)box.top, (float)box.right,
                     (float)box.bottom);
        factors[patch] = patch_factor(patch);
    }
    const struct recipe recipe = {
        .parts = {tess_hlsl, domains_hlsl, patches_hlsl},
        .vs = "vs_control",
        .hs = "hs_many",
        .ds = "ds_many",
        .ps = "ps_color",
        .elements = place_elements,
        .element_count = 1U,
    };
    struct pipeline pipeline;
    ID3D11Buffer *buffer = make_places(stages, places, (size_t)4U * MANY_PATCHES);
    ID3D11ShaderResourceView *view =
        make_structured(stages, MANY_PATCHES, sizeof factors[0], factors);
    if (make_pipeline(stages, &recipe, &pipeline) && buffer != NULL && view != NULL) {
        start_frame(stages, &stages->counts, nothing, NULL);
        ID3D11DeviceContext_HSSetShaderResources(stages->gpu.context, 0U, 1U, &view);
        bind_patches(stages, &pipeline, buffer, 4U);
        ID3D11DeviceContext_Draw(stages->gpu.context, 4U * MANY_PATCHES, 0U);
        finish_frame(stages);
        picture_frame(nothing);
        for (unsigned patch = 0U; patch < MANY_PATCHES; patch++) {
            if (patch_factor(patch) > 0.0F) {
                picture_rect(patch_box(patch), color_of(COUNT_UNIT, patch + 1U, 0U, 0U));
            }
        }
        judge_target(stages, "36 patches", &stages->counts, COUNT_TOLERANCE);
    }
    PP_QUADS_RELEASE(view);
    PP_QUADS_RELEASE(buffer);
    release_pipeline(&pipeline);
}

// The domain shader moves the right half of a patch down by 8 pixels. The height changes between
// the two middle points, so the third of the patch where the surface climbs is not judged.
static void displacement(struct stages *stages) {
    static const float heights[2] = {0.0F, 8.0F};
    const struct recipe recipe = {
        .parts = {tess_hlsl, domains_hlsl, patches_hlsl},
        .vs = "vs_control",
        .hs = "hs_quad",
        .ds = "ds_raised",
        .ps = "ps_color",
        .elements = place_elements,
        .element_count = 1U,
    };
    struct place places[4];
    rect_corners(places, 8.0F, 16.0F, 56.0F, 48.0F);
    struct pipeline pipeline;
    struct pp_quads_texture texture = {NULL, NULL, NULL};
    ID3D11Buffer *buffer = make_places(stages, places, 4U);
    if (make_pipeline(stages, &recipe, &pipeline) && buffer != NULL &&
        pp_quads_texture_from(stages->run, &stages->gpu, 2U, 1U, DXGI_FORMAT_R32_FLOAT, heights,
                              sizeof heights, &texture)) {
        static const float factors[4] = {8.0F, 8.0F, 8.0F, 8.0F};
        start_frame(stages, &stages->counts, nothing, NULL);
        set_factors(stages, factors, factors);
        ID3D11DeviceContext_DSSetShaderResources(stages->gpu.context, 0U, 1U, &texture.view);
        ID3D11DeviceContext_DSSetSamplers(stages->gpu.context, 0U, 1U, &stages->nearest);
        bind_patches(stages, &pipeline, buffer, 4U);
        ID3D11DeviceContext_Draw(stages->gpu.context, 4U, 0U);
        finish_frame(stages);
        picture_frame(nothing);
        picture_rect((struct box){8U, 16U, 26U, 48U}, one_draw);
        picture_rect((struct box){38U, 24U, 56U, 56U}, one_draw);
        picture_skip((struct box){26U, 16U, 38U, 56U});
        judge_target(stages, "a displaced patch", &stages->counts, COUNT_TOLERANCE);
    }
    pp_quads_release_texture(&texture);
    PP_QUADS_RELEASE(buffer);
    release_pipeline(&pipeline);
}

// Nine patches of 8 by 8 pixels, drawn in the four ways with indices and instances. The control
// points have 4 vertices before them that a base vertex skips and 4 after them that only a wrong
// start index reaches. The instance data are an offset in pixels and a mark.
#define GRID_PATCHES 9U
#define GRID_INDICES (4U * GRID_PATCHES)
#define GRID_PLACES (GRID_INDICES + 8U)
#define GRID_DRAWS 4U

struct copies {
    ID3D11Buffer *places;
    ID3D11Buffer *instances;
    ID3D11Buffer *indices;
    ID3D11Buffer *direct;
    ID3D11Buffer *indexed;
    struct pipeline pipeline;
};

static void release_copies(struct copies *copies) {
    release_pipeline(&copies->pipeline);
    PP_QUADS_RELEASE(copies->indexed);
    PP_QUADS_RELEASE(copies->direct);
    PP_QUADS_RELEASE(copies->indices);
    PP_QUADS_RELEASE(copies->instances);
    PP_QUADS_RELEASE(copies->places);
}

static struct box grid_box(unsigned patch, unsigned offset) {
    const unsigned left = 8U + ((patch % 3U) * CELL) + offset;
    const unsigned top = 8U + ((patch / 3U) * CELL);
    return (struct box){left, top, left + CELL, top + CELL};
}

static bool make_grid_buffers(struct stages *stages, struct copies *copies) {
    struct place places[GRID_PLACES];
    rect_corners(places, 8.0F, 40.0F, 16.0F, 48.0F);
    rect_corners(&places[GRID_PLACES - 4U], 48.0F, 48.0F, 56.0F, 56.0F);
    uint32_t indices[GRID_INDICES + 4U] = {36U, 37U, 38U, 39U};
    for (unsigned patch = 0U; patch < GRID_PATCHES; patch++) {
        const struct box box = grid_box(patch, 0U);
        rect_corners(&places[4U + ((size_t)patch * 4U)], (float)box.left, (float)box.top,
                     (float)box.right, (float)box.bottom);
        for (unsigned corner = 0U; corner < 4U; corner++) {
            indices[4U + (patch * 4U) + corner] = ((GRID_PATCHES - 1U - patch) * 4U) + corner;
        }
    }
    static const float instances[3][3] = {
        {0.0F, 0.0F, 10.0F},
        {0.0F, 0.0F, 20.0F},
        {24.0F, 0.0F, 30.0F},
    };
    static const UINT direct[5] = {GRID_INDICES, 1U, 4U, 2U, 0U};
    static const UINT indexed[5] = {GRID_INDICES, 1U, 4U, 4U, 1U};
    copies->places = make_places(stages, places, GRID_PLACES);
    copies->instances = make_buffer(stages, D3D11_BIND_VERTEX_BUFFER, sizeof instances, instances);
    copies->indices = make_buffer(stages, D3D11_BIND_INDEX_BUFFER, sizeof indices, indices);
    copies->direct = make_arguments(stages, direct);
    copies->indexed = make_arguments(stages, indexed);
    return (copies->places != NULL && copies->instances != NULL && copies->indices != NULL &&
            copies->direct != NULL && copies->indexed != NULL) != 0;
}

static bool make_copies(struct stages *stages, struct copies *copies) {
    const D3D11_INPUT_ELEMENT_DESC elements[2] = {
        {"PLACE", 0U, DXGI_FORMAT_R32G32_FLOAT, 0U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {"INSTANCE", 0U, DXGI_FORMAT_R32G32B32_FLOAT, 1U, 0U, D3D11_INPUT_PER_INSTANCE_DATA, 1U},
    };
    const struct recipe recipe = {
        .parts = {tess_hlsl, domains_hlsl},
        .vs = "vs_copies",
        .hs = "hs_quad",
        .ds = "ds_quad",
        .ps = "ps_color",
        .elements = elements,
        .element_count = 2U,
    };
    const bool shaders = make_pipeline(stages, &recipe, &copies->pipeline);
    return (make_grid_buffers(stages, copies) && shaders) != 0;
}

static void draw_copies(struct stages *stages, const struct copies *copies, unsigned draw) {
    static const float factors[4] = {2.0F, 2.0F, 2.0F, 2.0F};
    ID3D11DeviceContext *context = stages->gpu.context;
    ID3D11Buffer *const buffers[2] = {copies->places, copies->instances};
    const UINT strides[2] = {sizeof(struct place), 3U * sizeof(float)};
    const UINT offsets[2] = {0U, 0U};
    start_frame(stages, &stages->counts, nothing, NULL);
    set_factors(stages, factors, factors);
    bind_patches(stages, &copies->pipeline, copies->places, 4U);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 2U, buffers, strides, offsets);
    ID3D11DeviceContext_IASetIndexBuffer(context, copies->indices, DXGI_FORMAT_R32_UINT, 0U);
    if (draw == 0U) {
        ID3D11DeviceContext_DrawIndexed(context, GRID_INDICES, 4U, 4);
    } else if (draw == 1U) {
        ID3D11DeviceContext_DrawIndexedInstanced(context, GRID_INDICES, 2U, 4U, 4, 1U);
    } else if (draw == 2U) {
        ID3D11DeviceContext_DrawInstancedIndirect(context, copies->direct, 16U);
    } else {
        ID3D11DeviceContext_DrawIndexedInstancedIndirect(context, copies->indexed, 16U);
    }
    finish_frame(stages);
}

static void picture_grid(unsigned offset, unsigned mark) {
    for (unsigned patch = 0U; patch < GRID_PATCHES; patch++) {
        picture_rect(grid_box(patch, offset), color_of(COUNT_UNIT, mark, 0U, 0U));
    }
}

static void judge_copies(struct stages *stages, unsigned draw) {
    static const char *const names[GRID_DRAWS] = {
        "DrawIndexed",
        "DrawIndexedInstanced",
        "DrawInstancedIndirect",
        "DrawIndexedInstancedIndirect",
    };
    picture_frame(nothing);
    if (draw == 0U) {
        picture_grid(0U, 10U);
    } else if (draw == 1U) {
        picture_grid(0U, 20U);
        picture_grid(24U, 30U);
    } else if (draw == 2U) {
        picture_grid(24U, 30U);
    } else {
        picture_grid(0U, 20U);
    }
    judge_target(stages, names[draw], &stages->counts, COUNT_TOLERANCE);
}

static void patch_draw_calls(struct stages *stages) {
    struct copies copies = {0};
    if (make_copies(stages, &copies)) {
        for (unsigned draw = 0U; draw < GRID_DRAWS; draw++) {
            draw_copies(stages, &copies, draw);
            judge_copies(stages, draw);
        }
    }
    release_copies(&copies);
}

#define GROWN 20U

static void one_point_becomes_a_patch(struct stages *stages) {
    struct place places[GROWN];
    for (unsigned index = 0U; index < GROWN; index++) {
        const struct box box = cell_box(index + 8U);
        places[index] = (struct place){(float)box.left, (float)box.top};
    }
    const struct recipe recipe = {
        .parts = {tess_hlsl, domains_hlsl, patches_hlsl},
        .vs = "vs_control",
        .hs = "hs_grow",
        .ds = "ds_quad",
        .ps = "ps_color",
        .elements = place_elements,
        .element_count = 1U,
    };
    struct pipeline pipeline;
    ID3D11Buffer *buffer = make_places(stages, places, GROWN);
    if (make_pipeline(stages, &recipe, &pipeline) && buffer != NULL) {
        const struct patch_draw draw = {
            &pipeline, buffer, 1U, GROWN, {4.0F, 4.0F, 4.0F, 4.0F}, {4.0F, 4.0F},
        };
        draw_patches(stages, &draw);
        picture_frame(nothing);
        for (unsigned index = 0U; index < GROWN; index++) {
            picture_rect(cell_box(index + 8U), one_draw);
        }
        judge_target(stages, "20 points", &stages->counts, COUNT_TOLERANCE);
    }
    PP_QUADS_RELEASE(buffer);
    release_pipeline(&pipeline);
}

// A control point with a mark of its own, which turns into the green of its square.
struct marked {
    float x;
    float y;
    float mark;
};

#define SQUARES 3U
#define SQUARE_VERTICES 6U
#define MARKED_VERTICES (SQUARES * SQUARE_VERTICES)

// Where square of the row is. The second row lies below the first.
static struct box marked_box(unsigned row, unsigned square) {
    const unsigned left = 4U + (20U * square);
    const unsigned top = 12U + (24U * row);
    return (struct box){left, top, left + 16U, top + 16U};
}

static unsigned mark_of(unsigned row, unsigned square) {
    return (60U * (square + 1U)) + (20U * row);
}

// Three squares as two triangle patches each, in a row.
static ID3D11Buffer *make_marked(struct stages *stages, unsigned row) {
    struct marked vertices[MARKED_VERTICES];
    for (unsigned vertex = 0U; vertex < MARKED_VERTICES; vertex++) {
        const unsigned square = vertex / SQUARE_VERTICES;
        const struct box box = marked_box(row, square);
        const unsigned corner = vertex % SQUARE_VERTICES;
        const bool right = (corner == 1U || corner == 2U || corner == 4U) != 0;
        const bool bottom = (corner == 2U || corner == 4U || corner == 5U) != 0;
        vertices[vertex] = (struct marked){
            (float)(right ? box.right : box.left),
            (float)(bottom ? box.bottom : box.top),
            (float)mark_of(row, square),
        };
    }
    return make_buffer(stages, D3D11_BIND_VERTEX_BUFFER, sizeof vertices, vertices);
}

// The triangle patches whose places and marks come from the slot.
static bool make_marked_pipeline(struct stages *stages, UINT slot, struct pipeline *pipeline) {
    const D3D11_INPUT_ELEMENT_DESC elements[2] = {
        {"PLACE", 0U, DXGI_FORMAT_R32G32_FLOAT, slot, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {"MARK", 0U, DXGI_FORMAT_R32_FLOAT, slot, 8U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
    };
    const struct recipe recipe = {
        .parts = {tess_hlsl, domains_hlsl},
        .vs = "vs_marked",
        .hs = "hs_triangle",
        .ds = "ds_triangle",
        .ps = "ps_color",
        .elements = elements,
        .element_count = 2U,
    };
    return make_pipeline(stages, &recipe, pipeline);
}

// Starts a frame of the counts for patches of the pipeline with the buffers in slots 0 and 1.
static void start_marked(struct stages *stages, const struct pipeline *pipeline,
                         ID3D11Buffer *const buffers[2]) {
    static const float edges[4] = {4.0F, 4.0F, 4.0F, 4.0F};
    static const float inside[2] = {4.0F, 4.0F};
    const UINT strides[2] = {sizeof(struct marked), sizeof(struct marked)};
    const UINT offsets[2] = {0U, 0U};
    start_frame(stages, &stages->counts, nothing, NULL);
    set_factors(stages, edges, inside);
    bind_patches(stages, pipeline, buffers[0], 3U);
    ID3D11DeviceContext_IASetVertexBuffers(stages->gpu.context, 0U, 2U, buffers, strides, offsets);
}

// The frame holds the three squares, each drawn once, from the row that each names.
static void judge_marked(struct stages *stages, const char *part, const unsigned rows[SQUARES]) {
    finish_frame(stages);
    picture_frame(nothing);
    for (unsigned square = 0U; square < SQUARES; square++) {
        picture_rect(marked_box(rows[square], square),
                     color_of(COUNT_UNIT, mark_of(rows[square], square), 0U, 0U));
    }
    judge_target(stages, part, &stages->counts, COUNT_TOLERANCE);
}

// A layer that keeps the index format of the draw before reads the wrong points: an indexed draw
// of 16 bits, one of 32 bits after nothing but the new buffer, and a draw without indices, and
// the same three the other way round.
static void index_formats(struct stages *stages) {
    static const uint16_t first[SQUARE_VERTICES] = {0U, 1U, 2U, 3U, 4U, 5U};
    static const uint32_t second[SQUARE_VERTICES] = {6U, 7U, 8U, 9U, 10U, 11U};
    static const unsigned rows[SQUARES] = {0U, 0U, 0U};
    struct pipeline pipeline;
    const bool ready = make_marked_pipeline(stages, 0U, &pipeline);
    ID3D11Buffer *const buffers[2] = {make_marked(stages, 0U), NULL};
    ID3D11Buffer *narrow = make_buffer(stages, D3D11_BIND_INDEX_BUFFER, sizeof first, first);
    ID3D11Buffer *wide = make_buffer(stages, D3D11_BIND_INDEX_BUFFER, sizeof second, second);
    if (ready && buffers[0] != NULL && narrow != NULL && wide != NULL) {
        ID3D11DeviceContext *context = stages->gpu.context;
        start_marked(stages, &pipeline, buffers);
        ID3D11DeviceContext_IASetIndexBuffer(context, narrow, DXGI_FORMAT_R16_UINT, 0U);
        ID3D11DeviceContext_DrawIndexed(context, SQUARE_VERTICES, 0U, 0);
        ID3D11DeviceContext_IASetIndexBuffer(context, wide, DXGI_FORMAT_R32_UINT, 0U);
        ID3D11DeviceContext_DrawIndexed(context, SQUARE_VERTICES, 0U, 0);
        ID3D11DeviceContext_Draw(context, SQUARE_VERTICES, 2U * SQUARE_VERTICES);
        judge_marked(stages, "16 bits, 32 bits, none", rows);
        start_marked(stages, &pipeline, buffers);
        ID3D11DeviceContext_Draw(context, SQUARE_VERTICES, 2U * SQUARE_VERTICES);
        ID3D11DeviceContext_IASetIndexBuffer(context, wide, DXGI_FORMAT_R32_UINT, 0U);
        ID3D11DeviceContext_DrawIndexed(context, SQUARE_VERTICES, 0U, 0);
        ID3D11DeviceContext_IASetIndexBuffer(context, narrow, DXGI_FORMAT_R16_UINT, 0U);
        ID3D11DeviceContext_DrawIndexed(context, SQUARE_VERTICES, 0U, 0);
        judge_marked(stages, "none, 32 bits, 16 bits", rows);
    }
    PP_QUADS_RELEASE(wide);
    PP_QUADS_RELEASE(narrow);
    ID3D11Buffer *places = buffers[0];
    PP_QUADS_RELEASE(places);
    release_pipeline(&pipeline);
}

// Both buffers stay bound, and between the three draws only the input layout changes.
static void layouts_only(struct stages *stages) {
    static const unsigned rows[SQUARES] = {0U, 1U, 0U};
    struct pipeline pipelines[2];
    bool ready = make_marked_pipeline(stages, 0U, &pipelines[0]);
    ready = (make_marked_pipeline(stages, 1U, &pipelines[1]) && ready) != 0;
    ID3D11Buffer *buffers[2] = {make_marked(stages, 0U), make_marked(stages, 1U)};
    if (ready && buffers[0] != NULL && buffers[1] != NULL) {
        ID3D11DeviceContext *context = stages->gpu.context;
        start_marked(stages, &pipelines[0], buffers);
        for (unsigned square = 0U; square < SQUARES; square++) {
            ID3D11DeviceContext_IASetInputLayout(context, pipelines[rows[square]].layout);
            ID3D11DeviceContext_Draw(context, SQUARE_VERTICES, square * SQUARE_VERTICES);
        }
        judge_marked(stages, "two slots", rows);
    }
    for (unsigned index = 0U; index < 2U; index++) {
        PP_QUADS_RELEASE(buffers[index]);
        release_pipeline(&pipelines[index]);
    }
}

static void row_tessellation(struct stages *stages) {
    run_step(stages, "triangles", triangles);
    run_step(stages, "quads", quads);
    run_step(stages, "culled patches", culled_patches);
    run_step(stages, "many patches", many_patches);
    run_step(stages, "displacement", displacement);
    run_step(stages, "all draw calls", patch_draw_calls);
    run_step(stages, "one point becomes a patch", one_point_becomes_a_patch);
    run_step(stages, "index formats", index_formats);
    run_step(stages, "only the layout changes", layouts_only);
}

// ---- stream ---------------------------------------------------------------------------------

#define NUMBERS 16U

// The vertex shader of a stream output draw, the geometry shader with stream output that is made
// of the same code, or of another, and the vertex buffer of the numbers 0 to 15.
struct writer {
    struct pipeline pipeline;
    ID3D11Buffer *numbers;
};

// What the stream output of a writer keeps: the entries, the strides and the rasterized stream.
struct output {
    const D3D11_SO_DECLARATION_ENTRY *entries;
    UINT entry_count;
    const UINT *strides;
    UINT stride_count;
    UINT rasterized;
};

static const D3D11_INPUT_ELEMENT_DESC number_elements[1] = {
    {"NUMBER", 0U, DXGI_FORMAT_R32_UINT, 0U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
};

static void release_writer(struct writer *writer) {
    release_pipeline(&writer->pipeline);
    PP_QUADS_RELEASE(writer->numbers);
}

// Makes the geometry shader with stream output from one entry point of the recipe's text.
static bool make_output(struct stages *stages, const struct recipe *recipe, const char *entry,
                        const char *profile, const struct output *output,
                        ID3D11GeometryShader **shader) {
    ID3D10Blob *code = compile(stages, recipe->parts, recipe->macros, entry, profile);
    if (code == NULL) {
        return false;
    }
    const bool done =
        made(stages, "ID3D11Device::CreateGeometryShaderWithStreamOutput",
             ID3D11Device_CreateGeometryShaderWithStreamOutput(
                 stages->gpu.device, ID3D10Blob_GetBufferPointer(code),
                 ID3D10Blob_GetBufferSize(code), output->entries, output->entry_count,
                 output->strides, output->stride_count, output->rasterized, NULL, shader));
    PP_QUADS_RELEASE(code);
    return done;
}

// A writer of the recipe. With a geometry entry point its stream output is of that shader's code,
// without one of the vertex shader's code.
static bool make_writer(struct stages *stages, struct recipe recipe, const char *geometry,
                        const struct output *output, struct writer *writer) {
    *writer = (struct writer){0};
    const bool shaders = make_pipeline(stages, &recipe, &writer->pipeline);
    const bool written =
        make_output(stages, &recipe, geometry != NULL ? geometry : recipe.vs,
                    geometry != NULL ? "gs_5_0" : "vs_5_0", output, &writer->pipeline.gs);
    uint32_t numbers[NUMBERS];
    for (unsigned number = 0U; number < NUMBERS; number++) {
        numbers[number] = number;
    }
    writer->numbers = make_buffer(stages, D3D11_BIND_VERTEX_BUFFER, sizeof numbers, numbers);
    return (shaders && written && writer->numbers != NULL) != 0;
}

// The position and the color of vs_stream, with a word between them and one after them.
#define STREAM_STRIDE 24U
#define STREAM_WORDS 6U

static const D3D11_SO_DECLARATION_ENTRY stream_entries[3] = {
    {0U, "SV_POSITION", 0U, 0U, 2U, 0U},
    {0U, NULL, 0U, 0U, 1U, 0U},
    {0U, "COLOR", 0U, 0U, 2U, 0U},
};
static const UINT stream_stride[1] = {STREAM_STRIDE};
static const struct output stream_output = {
    stream_entries, 3U, stream_stride, 1U, D3D11_SO_NO_RASTERIZED_STREAM,
};
static const struct recipe stream_recipe = {
    .parts = {stream_hlsl},
    .vs = "vs_stream",
    .elements = number_elements,
    .element_count = 1U,
};

static bool make_stream_writer(struct stages *stages, struct writer *writer) {
    return make_writer(stages, stream_recipe, NULL, &stream_output, writer);
}

static ID3D11Buffer *make_stream_buffer(struct stages *stages, UINT bytes) {
    return fill_buffer(stages, (UINT)D3D11_BIND_STREAM_OUTPUT | (UINT)D3D11_BIND_VERTEX_BUFFER,
                       bytes);
}

static void set_target_buffer(struct stages *stages, ID3D11Buffer *buffer, UINT offset) {
    ID3D11DeviceContext_SOSetTargets(stages->gpu.context, 1U, &buffer, &offset);
}

static void no_target_buffer(struct stages *stages) {
    ID3D11DeviceContext_SOSetTargets(stages->gpu.context, 0U, NULL, NULL);
}

// Binds the writer with its numbers, for a draw of points.
static void bind_writer_on(ID3D11DeviceContext *context, const struct writer *writer) {
    const UINT stride = sizeof(uint32_t);
    const UINT offset = 0U;
    bind_pipeline(context, &writer->pipeline);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &writer->numbers, &stride, &offset);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_POINTLIST);
}

static void bind_writer(struct stages *stages, const struct writer *writer) {
    bind_writer_on(stages->gpu.context, writer);
}

// One stream output draw of the vertices first to first + count - 1 into the buffer at offset.
static void write_points(struct stages *stages, const struct writer *writer, ID3D11Buffer *buffer,
                         UINT offset, UINT count, UINT first) {
    bind_writer(stages, writer);
    set_target_buffer(stages, buffer, offset);
    ID3D11DeviceContext_Draw(stages->gpu.context, count, first);
    no_target_buffer(stages);
}

// The place in clip space of the pixel center that vs_stream gives a number.
static float stream_x(unsigned number) {
    return (((float)(8U + (4U * number)) + 0.5F) / 32.0F) - 1.0F;
}

static float stream_y(unsigned number) {
    return 1.0F - (((float)(12U + (4U * number)) + 0.5F) / 32.0F);
}

// What write_points of the stream row leaves in words: the two places and colors of each vertex,
// with gaps between them.
static void expected_stream(uint32_t *words, unsigned first, unsigned count) {
    for (unsigned vertex = 0U; vertex < count; vertex++) {
        const unsigned number = first + vertex;
        uint32_t *record = &words[(size_t)vertex * STREAM_WORDS];
        record[0] = bits_of(stream_x(number));
        record[1] = bits_of(stream_y(number));
        record[3] = bits_of((float)(40U + (16U * number)));
        record[4] = bits_of(200.0F - (16.0F * (float)number));
    }
}

static void fill_words(uint32_t *words, unsigned count) {
    for (unsigned index = 0U; index < count; index++) {
        words[index] = FILL;
    }
}

// Reads the first words of a buffer and judges them.
static void expect_buffer(struct stages *stages, const char *part, ID3D11Buffer *buffer,
                          const uint32_t *wanted, unsigned count, bool extra) {
    static uint32_t is[1024];
    read_words(stages, buffer, is, count);
    expect_words(stages, part, (struct words){is, wanted, count, FILL, extra});
}

// 512 bytes: 8 vertices at 0 and the same at 256.
#define INTO_WORDS 128U

static void into_a_buffer(struct stages *stages) {
    struct writer writer;
    ID3D11Buffer *buffer = make_stream_buffer(stages, INTO_WORDS * sizeof(uint32_t));
    if (make_stream_writer(stages, &writer) && buffer != NULL) {
        start_screen(stages);
        write_points(stages, &writer, buffer, 0U, 8U, 4U);
        write_points(stages, &writer, buffer, 256U, 8U, 4U);
        finish_frame(stages);
        judge_untouched_screen(stages);
        uint32_t wanted[INTO_WORDS];
        fill_words(wanted, INTO_WORDS);
        expected_stream(wanted, 4U, 8U);
        expected_stream(&wanted[INTO_WORDS / 2U], 4U, 8U);
        expect_buffer(stages, "8 vertices at offset 0 and at 256", buffer, wanted, INTO_WORDS,
                      false);
    }
    PP_QUADS_RELEASE(buffer);
    release_writer(&writer);
}

// A pipeline that reads the records of the stream row's buffer: one for each vertex, or one
// for each instance, which it draws as a quad of one pixel.
static bool make_reader(struct stages *stages, D3D11_INPUT_CLASSIFICATION data,
                        struct pipeline *pipeline) {
    const bool instances = data == D3D11_INPUT_PER_INSTANCE_DATA;
    const UINT step = instances ? 1U : 0U;
    const D3D11_INPUT_ELEMENT_DESC elements[2] = {
        {"POSITION", 0U, DXGI_FORMAT_R32G32_FLOAT, 0U, 0U, data, step},
        {"DATA", 0U, DXGI_FORMAT_R32G32_FLOAT, 0U, 12U, data, step},
    };
    const struct recipe recipe = {
        .parts = {stream_hlsl},
        .vs = instances ? "vs_written_quad" : "vs_written",
        .ps = "ps_color",
        .elements = elements,
        .element_count = 2U,
    };
    return make_pipeline(stages, &recipe, pipeline);
}

static void bind_records(struct stages *stages, const struct pipeline *reader, ID3D11Buffer *buffer,
                         D3D11_PRIMITIVE_TOPOLOGY topology) {
    ID3D11DeviceContext *context = stages->gpu.context;
    const UINT stride = STREAM_STRIDE;
    const UINT offset = 0U;
    bind_pipeline(context, reader);
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &buffer, &stride, &offset);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, topology);
}

// The pixels that the records of count numbers from first give, one each.
static void picture_records(unsigned first, unsigned count) {
    for (unsigned vertex = 0U; vertex < count; vertex++) {
        const unsigned number = first + vertex;
        const unsigned x = 8U + (4U * number);
        const unsigned y = 12U + (4U * number);
        picture_rect((struct box){x, y, x + 1U, y + 1U},
                     color_of(40U + (16U * number), 200U - (16U * number), 128U, 255U));
    }
}

// The records are data of instances and each is drawn as a quad, so that the step needs no
// more than stream output. Without targeted, the pass that writes them has no target at all.
static void draw_as_vertices(struct stages *stages, bool targeted) {
    struct writer writer;
    struct pipeline reader;
    ID3D11Buffer *buffer = make_stream_buffer(stages, 512U);
    const bool writes = make_stream_writer(stages, &writer);
    if (make_reader(stages, D3D11_INPUT_PER_INSTANCE_DATA, &reader) && writes && buffer != NULL) {
        start_screen(stages);
        if (!targeted) {
            use_target(stages, NULL, NULL, SIDE);
        }
        write_points(stages, &writer, buffer, 0U, 8U, 4U);
        if (!targeted) {
            back_to_screen(stages);
        }
        bind_records(stages, &reader, buffer, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
        ID3D11DeviceContext_DrawInstanced(stages->gpu.context, PP_QUADS_STRIP_VERTICES, 8U, 0U, 0U);
        finish_frame(stages);
        picture_frame(background);
        picture_records(4U, 8U);
        judge_screen(stages, "8 quads from the buffer");
    }
    PP_QUADS_RELEASE(buffer);
    release_pipeline(&reader);
    release_writer(&writer);
}

static void as_vertices(struct stages *stages) { draw_as_vertices(stages, true); }

#define PARTICLES 32U
#define PARTICLE_WORDS (4U * PARTICLES)
#define ROUNDS 8U

struct moving {
    float position[2];
    float speed[2];
};

// Feeds the particles of one buffer through the vertex shader into the other, round after round.
// With a view to clear, each round starts with a clear of it.
static void run_rounds(struct stages *stages, const struct writer *writer,
                       ID3D11Buffer *const buffers[2], ID3D11RenderTargetView *cleared) {
    ID3D11DeviceContext *context = stages->gpu.context;
    const UINT stride = sizeof(struct moving);
    const UINT offset = 0U;
    bind_pipeline(context, &writer->pipeline);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_POINTLIST);
    for (unsigned round = 0U; round < ROUNDS; round++) {
        if (cleared != NULL) {
            float floats[4];
            color_floats(nothing, floats);
            ID3D11DeviceContext_ClearRenderTargetView(context, cleared, floats);
        }
        no_target_buffer(stages);
        ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &buffers[round % 2U], &stride,
                                               &offset);
        set_target_buffer(stages, buffers[(round + 1U) % 2U], 0U);
        ID3D11DeviceContext_Draw(context, PARTICLES, 0U);
    }
    no_target_buffer(stages);
}

// After an even number of rounds the particles are in the first buffer again. With the second one
// still unwritten, nothing was written.
static void expect_particles(struct stages *stages, ID3D11Buffer *const buffers[2]) {
    uint32_t wanted[PARTICLE_WORDS];
    uint32_t second[PARTICLE_WORDS];
    for (unsigned index = 0U; index < PARTICLES; index++) {
        const float across = (float)(index % 5U) - 2.0F;
        uint32_t *record = &wanted[(size_t)index * 4U];
        record[0] = bits_of((float)index + ((float)ROUNDS * across));
        record[1] = bits_of((float)((2U * index) + ROUNDS + 28U));
        record[2] = bits_of(across);
        record[3] = bits_of((float)(1U + ROUNDS));
    }
    read_words(stages, buffers[1], second, PARTICLE_WORDS);
    bool unwritten = true;
    for (unsigned index = 0U; index < PARTICLE_WORDS; index++) {
        unwritten = (unwritten && second[index] == FILL) != 0;
    }
    if (unwritten) {
        stages->missing++;
        return;
    }
    expect_buffer(stages, "32 particles after 8 rounds", buffers[0], wanted, PARTICLE_WORDS, false);
}

// Without targeted, the passes of the rounds have no target.
static void feed_particles(struct stages *stages, bool targeted) {
    static const D3D11_INPUT_ELEMENT_DESC elements[2] = {
        {"POSITION", 0U, DXGI_FORMAT_R32G32_FLOAT, 0U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {"SPEED", 0U, DXGI_FORMAT_R32G32_FLOAT, 0U, 8U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
    };
    static const D3D11_SO_DECLARATION_ENTRY entries[2] = {
        {0U, "POSITION", 0U, 0U, 2U, 0U},
        {0U, "SPEED", 0U, 0U, 2U, 0U},
    };
    static const UINT stride[1] = {sizeof(struct moving)};
    const struct output output = {entries, 2U, stride, 1U, D3D11_SO_NO_RASTERIZED_STREAM};
    const struct recipe recipe = {
        .parts = {stream_hlsl},
        .vs = "vs_move",
        .elements = elements,
        .element_count = 2U,
    };
    struct moving particles[PARTICLES];
    for (unsigned index = 0U; index < PARTICLES; index++) {
        particles[index] = (struct moving){
            {(float)index, (float)(2U * index)},
            {(float)(index % 5U) - 2.0F, 1.0F},
        };
    }
    struct writer writer;
    ID3D11Buffer *buffers[2] = {
        make_buffer(stages, (UINT)D3D11_BIND_STREAM_OUTPUT | (UINT)D3D11_BIND_VERTEX_BUFFER,
                    sizeof particles, particles),
        make_stream_buffer(stages, sizeof particles),
    };
    if (make_writer(stages, recipe, NULL, &output, &writer) && buffers[0] != NULL &&
        buffers[1] != NULL) {
        start_screen(stages);
        if (!targeted) {
            use_target(stages, NULL, NULL, SIDE);
        }
        run_rounds(stages, &writer, buffers, targeted ? NULL : stages->counts.target);
        if (!targeted) {
            back_to_screen(stages);
        }
        finish_frame(stages);
        judge_untouched_screen(stages);
        expect_particles(stages, buffers);
    }
    PP_QUADS_RELEASE(buffers[1]);
    PP_QUADS_RELEASE(buffers[0]);
    release_writer(&writer);
}

static void feeding_itself(struct stages *stages) { feed_particles(stages, true); }

#define OUTPUT_WORDS 64U
#define OUTPUT_BYTES (OUTPUT_WORDS * 4U)

static const D3D11_SO_DECLARATION_ENTRY position_entries[1] = {
    {0U, "SV_POSITION", 0U, 0U, 2U, 0U},
};
static const UINT position_stride[1] = {8U};
static const struct output position_output = {
    position_entries, 1U, position_stride, 1U, D3D11_SO_NO_RASTERIZED_STREAM,
};

static void expect_positions(uint32_t *wanted, unsigned count, unsigned words) {
    for (unsigned number = 0U; number < count; number++) {
        uint32_t *record = &wanted[(size_t)number * words];
        record[0] = bits_of(stream_x(number));
        record[1] = bits_of(stream_y(number));
    }
}

// What a buffer of positions should hold: those of the numbers, in this order, and the fill value
// behind them.
static void put_positions(uint32_t *wanted, const unsigned *numbers, unsigned count) {
    fill_words(wanted, OUTPUT_WORDS);
    for (unsigned index = 0U; index < count; index++) {
        wanted[(size_t)index * 2U] = bits_of(stream_x(numbers[index]));
        wanted[((size_t)index * 2U) + 1U] = bits_of(stream_y(numbers[index]));
    }
}

static void expect_numbers(struct stages *stages, const char *part, ID3D11Buffer *buffer,
                           const unsigned *numbers, unsigned count, unsigned words) {
    uint32_t wanted[OUTPUT_WORDS];
    put_positions(wanted, numbers, count);
    expect_buffer(stages, part, buffer, wanted, words, false);
}

// A writer of positions and a buffer for them.
struct positions {
    struct writer writer;
    ID3D11Buffer *buffer;
};

static void release_positions(struct positions *positions) {
    PP_QUADS_RELEASE(positions->buffer);
    release_writer(&positions->writer);
}

static bool make_positions(struct stages *stages, struct positions *positions, UINT bytes) {
    positions->buffer = make_stream_buffer(stages, bytes);
    return (make_writer(stages, stream_recipe, NULL, &position_output, &positions->writer) &&
            positions->buffer != NULL) != 0;
}

// Starts a frame with the writer bound for points and the buffer as the target from its start.
static void start_positions(struct stages *stages, const struct positions *positions) {
    start_screen(stages);
    bind_writer(stages, &positions->writer);
    set_target_buffer(stages, positions->buffer, 0U);
}

// Ends that frame. The step draws nothing into the picture.
static void end_positions(struct stages *stages) {
    no_target_buffer(stages);
    finish_frame(stages);
    judge_untouched_screen(stages);
}

// Position and color into a buffer each.
static void into_two_buffers(struct stages *stages) {
    static const D3D11_SO_DECLARATION_ENTRY entries[2] = {
        {0U, "SV_POSITION", 0U, 0U, 4U, 0U},
        {0U, "COLOR", 0U, 0U, 2U, 1U},
    };
    static const UINT strides[2] = {24U, 16U};
    const struct output output = {entries, 2U, strides, 2U, D3D11_SO_NO_RASTERIZED_STREAM};
    struct writer writer;
    ID3D11Buffer *buffers[2] = {
        make_stream_buffer(stages, OUTPUT_BYTES),
        make_stream_buffer(stages, OUTPUT_BYTES),
    };
    if (make_writer(stages, stream_recipe, NULL, &output, &writer) && buffers[0] != NULL &&
        buffers[1] != NULL) {
        static const UINT offsets[2] = {0U, 0U};
        start_screen(stages);
        bind_writer(stages, &writer);
        ID3D11DeviceContext_SOSetTargets(stages->gpu.context, 2U, buffers, offsets);
        ID3D11DeviceContext_Draw(stages->gpu.context, 8U, 0U);
        end_positions(stages);
        uint32_t first[OUTPUT_WORDS];
        uint32_t second[OUTPUT_WORDS];
        fill_words(first, OUTPUT_WORDS);
        fill_words(second, OUTPUT_WORDS);
        expect_positions(first, 8U, 6U);
        for (unsigned number = 0U; number < 8U; number++) {
            uint32_t *position = &first[(size_t)number * 6U];
            uint32_t *color = &second[(size_t)number * 4U];
            position[2] = bits_of(0.0F);
            position[3] = bits_of(1.0F);
            color[0] = bits_of((float)(40U + (16U * number)));
            color[1] = bits_of(200.0F - (16.0F * (float)number));
        }
        expect_buffer(stages, "positions in buffer 0", buffers[0], first, OUTPUT_WORDS, false);
        expect_buffer(stages, "colors in buffer 1", buffers[1], second, OUTPUT_WORDS, false);
    }
    PP_QUADS_RELEASE(buffers[1]);
    PP_QUADS_RELEASE(buffers[0]);
    release_writer(&writer);
}

// A stream output draw of count points from number 0 with a writer, and its words.
static void expect_written(struct stages *stages, struct writer *writer, ID3D11Buffer *buffer,
                           UINT count, const uint32_t *wanted) {
    start_screen(stages);
    write_points(stages, writer, buffer, 0U, count, 0U);
    finish_frame(stages);
    judge_untouched_screen(stages);
    expect_buffer(stages, "the buffer", buffer, wanted, OUTPUT_WORDS, false);
}

// Two outputs that share a register, and an entry of one component from the second on.
static void outputs_of_one_register(struct stages *stages) {
    static const D3D11_SO_DECLARATION_ENTRY entries[2] = {
        {0U, "SECOND", 0U, 0U, 2U, 0U},
        {0U, "FIRST", 0U, 1U, 1U, 0U},
    };
    static const UINT stride[1] = {12U};
    const struct output output = {entries, 2U, stride, 1U, D3D11_SO_NO_RASTERIZED_STREAM};
    const struct recipe recipe = {
        .parts = {stream_hlsl},
        .vs = "vs_folded",
        .elements = number_elements,
        .element_count = 1U,
    };
    struct writer writer;
    ID3D11Buffer *buffer = make_stream_buffer(stages, OUTPUT_BYTES);
    if (make_writer(stages, recipe, NULL, &output, &writer) && buffer != NULL) {
        uint32_t wanted[OUTPUT_WORDS];
        fill_words(wanted, OUTPUT_WORDS);
        for (unsigned number = 0U; number < 8U; number++) {
            uint32_t *record = &wanted[(size_t)number * 3U];
            record[0] = bits_of((float)(100U + number));
            record[1] = bits_of((float)(200U + number));
            record[2] = bits_of((float)(20U + number));
        }
        expect_written(stages, &writer, buffer, 8U, wanted);
    }
    PP_QUADS_RELEASE(buffer);
    release_writer(&writer);
}

// No strides: the entries follow each other.
static void without_strides(struct stages *stages) {
    static const D3D11_SO_DECLARATION_ENTRY entries[2] = {
        {0U, "SV_POSITION", 0U, 0U, 3U, 0U},
        {0U, "COLOR", 0U, 0U, 2U, 0U},
    };
    const struct output output = {entries, 2U, NULL, 0U, D3D11_SO_NO_RASTERIZED_STREAM};
    struct writer writer;
    ID3D11Buffer *buffer = make_stream_buffer(stages, OUTPUT_BYTES);
    if (make_writer(stages, stream_recipe, NULL, &output, &writer) && buffer != NULL) {
        uint32_t wanted[OUTPUT_WORDS];
        fill_words(wanted, OUTPUT_WORDS);
        expect_positions(wanted, 8U, 5U);
        for (unsigned number = 0U; number < 8U; number++) {
            uint32_t *record = &wanted[(size_t)number * 5U];
            record[2] = bits_of(0.0F);
            record[3] = bits_of((float)(40U + (16U * number)));
            record[4] = bits_of(200.0F - (16.0F * (float)number));
        }
        expect_written(stages, &writer, buffer, 8U, wanted);
    }
    PP_QUADS_RELEASE(buffer);
    release_writer(&writer);
}

// A second draw goes on behind the first. The same binding set again starts at its offset again,
// though the buffer was never unbound.
static void two_draws_in_one_binding(struct stages *stages) {
    static const unsigned first[5] = {0U, 1U, 2U, 8U, 9U};
    static const unsigned again[5] = {5U, 1U, 2U, 8U, 9U};
    struct positions positions;
    if (make_positions(stages, &positions, OUTPUT_BYTES)) {
        ID3D11DeviceContext *context = stages->gpu.context;
        start_positions(stages, &positions);
        ID3D11DeviceContext_Draw(context, 3U, 0U);
        ID3D11DeviceContext_Draw(context, 2U, 8U);
        uint32_t before[OUTPUT_WORDS];
        read_words(stages, positions.buffer, before, OUTPUT_WORDS);
        set_target_buffer(stages, positions.buffer, 0U);
        ID3D11DeviceContext_Draw(context, 1U, 5U);
        end_positions(stages);
        uint32_t wanted[OUTPUT_WORDS];
        put_positions(wanted, first, 5U);
        expect_words(stages, "two draws",
                     (struct words){before, wanted, OUTPUT_WORDS, FILL, false});
        expect_numbers(stages, "the same binding set again", positions.buffer, again, 5U,
                       OUTPUT_WORDS);
    }
    release_positions(&positions);
}

// The instances follow each other, each with its whole triangles alone, and the first instance of
// the draw does not move them.
static void instances_behind_each_other(struct stages *stages) {
    static const unsigned numbers[9] = {0U, 1U, 2U, 0U, 1U, 2U, 0U, 1U, 2U};
    struct positions positions;
    if (make_positions(stages, &positions, OUTPUT_BYTES)) {
        start_positions(stages, &positions);
        ID3D11DeviceContext_IASetPrimitiveTopology(stages->gpu.context,
                                                   D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ID3D11DeviceContext_DrawInstanced(stages->gpu.context, 4U, 3U, 0U, 5U);
        end_positions(stages);
        expect_numbers(stages, "3 instances of 4 vertices", positions.buffer, numbers, 9U,
                       OUTPUT_WORDS);
    }
    release_positions(&positions);
}

// The vertices that make no whole triangle are not written, and the next draw goes on behind the
// triangles.
static void an_incomplete_triangle(struct stages *stages) {
    static const unsigned numbers[4] = {0U, 1U, 2U, 9U};
    struct positions positions;
    if (make_positions(stages, &positions, OUTPUT_BYTES)) {
        ID3D11DeviceContext *context = stages->gpu.context;
        start_positions(stages, &positions);
        ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ID3D11DeviceContext_Draw(context, 5U, 0U);
        ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_POINTLIST);
        ID3D11DeviceContext_Draw(context, 1U, 9U);
        end_positions(stages);
        expect_numbers(stages, "5 vertices and a point", positions.buffer, numbers, 4U,
                       OUTPUT_WORDS);
    }
    release_positions(&positions);
}

#define SMALL_WORDS 10U

// Only whole triangles go in, and only records whose whole stride fits: the third record of the
// second buffer would fit, its stride does not. No draw follows in either binding, because Windows'
// devices differ there.
static void a_buffer_too_small(struct stages *stages) {
    static const unsigned triangle[3] = {0U, 1U, 2U};
    static const UINT wide_stride[1] = {16U};
    const struct output wide = {
        position_entries, 1U, wide_stride, 1U, D3D11_SO_NO_RASTERIZED_STREAM,
    };
    struct positions narrow;
    struct writer writer;
    const bool made_narrow = make_positions(stages, &narrow, SMALL_WORDS * 4U);
    const bool made_wide = make_writer(stages, stream_recipe, NULL, &wide, &writer);
    ID3D11Buffer *buffer = make_stream_buffer(stages, SMALL_WORDS * 4U);
    if (made_narrow && made_wide && buffer != NULL) {
        start_positions(stages, &narrow);
        ID3D11DeviceContext_IASetPrimitiveTopology(stages->gpu.context,
                                                   D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ID3D11DeviceContext_Draw(stages->gpu.context, 6U, 0U);
        bind_writer(stages, &writer);
        set_target_buffer(stages, buffer, 0U);
        ID3D11DeviceContext_Draw(stages->gpu.context, 4U, 0U);
        end_positions(stages);
        expect_numbers(stages, "6 vertices of triangles into 40 bytes", narrow.buffer, triangle, 3U,
                       SMALL_WORDS);
        uint32_t wanted[SMALL_WORDS];
        fill_words(wanted, SMALL_WORDS);
        for (unsigned number = 0U; number < 2U; number++) {
            wanted[(size_t)number * 4U] = bits_of(stream_x(number));
            wanted[((size_t)number * 4U) + 1U] = bits_of(stream_y(number));
        }
        expect_buffer(stages, "4 points of stride 16 into 40 bytes", buffer, wanted, SMALL_WORDS,
                      false);
    }
    PP_QUADS_RELEASE(buffer);
    release_writer(&writer);
    release_positions(&narrow);
}

// A primitive is written only when it fits into all buffers, so the buffer with room for more stops
// as well.
static void two_buffers_one_too_small(struct stages *stages) {
    static const D3D11_SO_DECLARATION_ENTRY entries[2] = {
        {0U, "SV_POSITION", 0U, 0U, 2U, 0U},
        {0U, "COLOR", 0U, 0U, 2U, 1U},
    };
    static const UINT strides[2] = {8U, 8U};
    const struct output output = {entries, 2U, strides, 2U, D3D11_SO_NO_RASTERIZED_STREAM};
    struct writer writer;
    ID3D11Buffer *buffers[2] = {
        make_stream_buffer(stages, 8U * 8U),
        make_stream_buffer(stages, 8U),
    };
    if (make_writer(stages, stream_recipe, NULL, &output, &writer) && buffers[0] != NULL &&
        buffers[1] != NULL) {
        static const UINT offsets[2] = {0U, 0U};
        static const unsigned point[1] = {0U};
        start_screen(stages);
        bind_writer(stages, &writer);
        ID3D11DeviceContext_SOSetTargets(stages->gpu.context, 2U, buffers, offsets);
        ID3D11DeviceContext_Draw(stages->gpu.context, 3U, 0U);
        end_positions(stages);
        expect_numbers(stages, "the buffer with room for 8", buffers[0], point, 1U, 16U);
        const uint32_t color[2] = {bits_of(40.0F), bits_of(200.0F)};
        expect_buffer(stages, "the buffer with room for 1", buffers[1], color, 2U, false);
    }
    PP_QUADS_RELEASE(buffers[1]);
    PP_QUADS_RELEASE(buffers[0]);
    release_writer(&writer);
}

// The same vertex shader code with two declarations: each writes what it names.
static void two_layouts_of_one_shader(struct stages *stages) {
    static const D3D11_SO_DECLARATION_ENTRY color_entries[1] = {
        {0U, "COLOR", 0U, 0U, 2U, 0U},
    };
    const struct output colors = {
        color_entries, 1U, position_stride, 1U, D3D11_SO_NO_RASTERIZED_STREAM,
    };
    struct positions positions;
    ID3D11GeometryShader *layout = NULL;
    ID3D11Buffer *buffer = make_stream_buffer(stages, OUTPUT_BYTES);
    if (make_positions(stages, &positions, OUTPUT_BYTES) &&
        make_output(stages, &stream_recipe, stream_recipe.vs, "vs_5_0", &colors, &layout) &&
        buffer != NULL) {
        static const unsigned numbers[8] = {0U, 1U, 2U, 3U, 4U, 5U, 6U, 7U};
        ID3D11DeviceContext *context = stages->gpu.context;
        start_positions(stages, &positions);
        ID3D11DeviceContext_Draw(context, 8U, 0U);
        ID3D11DeviceContext_GSSetShader(context, layout, NULL, 0U);
        set_target_buffer(stages, buffer, 0U);
        ID3D11DeviceContext_Draw(context, 8U, 0U);
        end_positions(stages);
        expect_numbers(stages, "the positions", positions.buffer, numbers, 8U, OUTPUT_WORDS);
        uint32_t wanted[OUTPUT_WORDS];
        fill_words(wanted, OUTPUT_WORDS);
        for (unsigned number = 0U; number < 8U; number++) {
            wanted[(size_t)number * 2U] = bits_of((float)(40U + (16U * number)));
            wanted[((size_t)number * 2U) + 1U] = bits_of(200.0F - (16.0F * (float)number));
        }
        expect_buffer(stages, "the colors", buffer, wanted, OUTPUT_WORDS, false);
    }
    PP_QUADS_RELEASE(buffer);
    PP_QUADS_RELEASE(layout);
    release_positions(&positions);
}

// Two points behind the four that were written before, with the offset -1.
static void behind_the_last_write(struct stages *stages) {
    struct writer writer;
    ID3D11Buffer *buffer = make_stream_buffer(stages, OUTPUT_BYTES);
    if (make_writer(stages, stream_recipe, NULL, &position_output, &writer) && buffer != NULL) {
        start_screen(stages);
        write_points(stages, &writer, buffer, 0U, 4U, 0U);
        write_points(stages, &writer, buffer, ~0U, 2U, 4U);
        finish_frame(stages);
        judge_untouched_screen(stages);
        uint32_t wanted[OUTPUT_WORDS];
        fill_words(wanted, OUTPUT_WORDS);
        expect_positions(wanted, 6U, 2U);
        expect_buffer(stages, "6 points", buffer, wanted, OUTPUT_WORDS, false);
    }
    PP_QUADS_RELEASE(buffer);
    release_writer(&writer);
}

// Records two draws that go on behind what the buffer holds. The list sets all that it needs.
static ID3D11CommandList *record_appending(struct stages *stages,
                                           const struct positions *positions) {
    ID3D11DeviceContext *deferred = NULL;
    ID3D11CommandList *list = NULL;
    if (!made(stages, "ID3D11Device::CreateDeferredContext",
              ID3D11Device_CreateDeferredContext(stages->gpu.device, 0U, &deferred))) {
        return NULL;
    }
    const UINT offset = ~0U;
    ID3D11DeviceContext_OMSetRenderTargets(deferred, 1U, &stages->screen.target, NULL);
    set_viewport(deferred, SIDE);
    bind_writer_on(deferred, &positions->writer);
    ID3D11DeviceContext_SOSetTargets(deferred, 1U, &positions->buffer, &offset);
    ID3D11DeviceContext_Draw(deferred, 2U, 4U);
    ID3D11DeviceContext_Draw(deferred, 1U, 6U);
    (void)made(stages, "ID3D11DeviceContext::FinishCommandList",
               ID3D11DeviceContext_FinishCommandList(deferred, FALSE, &list));
    PP_QUADS_RELEASE(deferred);
    return list;
}

// A list runs twice, with the state of the immediate context kept around it. Each run and the draw
// after them go on where the draw before ended.
static void from_a_command_list(struct stages *stages) {
    static const unsigned numbers[12] = {0U, 1U, 2U, 3U, 4U, 5U, 6U, 4U, 5U, 6U, 8U, 9U};
    struct positions positions;
    ID3D11CommandList *list = NULL;
    if (make_positions(stages, &positions, OUTPUT_BYTES)) {
        list = record_appending(stages, &positions);
    }
    if (list != NULL) {
        ID3D11DeviceContext *context = stages->gpu.context;
        start_positions(stages, &positions);
        ID3D11DeviceContext_Draw(context, 4U, 0U);
        ID3D11DeviceContext_ExecuteCommandList(context, list, TRUE);
        ID3D11DeviceContext_ExecuteCommandList(context, list, TRUE);
        ID3D11DeviceContext_Draw(context, 2U, 8U);
        end_positions(stages);
        expect_numbers(stages, "the draws around and in the list", positions.buffer, numbers, 12U,
                       OUTPUT_WORDS);
    }
    PP_QUADS_RELEASE(list);
    release_positions(&positions);
}

// The stream output of a pass that has no target at all.
static void without_a_target(struct stages *stages) {
    struct writer writer;
    ID3D11Buffer *buffer = make_stream_buffer(stages, OUTPUT_BYTES);
    if (make_stream_writer(stages, &writer) && buffer != NULL) {
        start_screen(stages);
        use_target(stages, NULL, NULL, SIDE);
        write_points(stages, &writer, buffer, 0U, 8U, 0U);
        back_to_screen(stages);
        finish_frame(stages);
        judge_untouched_screen(stages);
        uint32_t wanted[OUTPUT_WORDS];
        fill_words(wanted, OUTPUT_WORDS);
        expected_stream(wanted, 0U, 8U);
        expect_buffer(stages, "8 vertices", buffer, wanted, OUTPUT_WORDS, false);
    }
    PP_QUADS_RELEASE(buffer);
    release_writer(&writer);
}

// Vertices as games skin them: written with no target at all and read as vertex data in the same
// frame.
static void skinned_without_a_target(struct stages *stages) { draw_as_vertices(stages, false); }

// The pass that has no target ends before each round, and the next one reads what this one wrote.
static void feeding_itself_without_a_target(struct stages *stages) {
    feed_particles(stages, false);
}

// Stream output of vertex shader code whose triangles are drawn as well: two quads of one
// pixel.
static void into_a_buffer_and_the_picture(struct stages *stages) {
    static const D3D11_SO_DECLARATION_ENTRY entries[2] = {
        {0U, "SV_POSITION", 0U, 0U, 2U, 0U},
        {0U, "DATA", 0U, 0U, 2U, 0U},
    };
    static const UINT stride[1] = {16U};
    const struct output output = {entries, 2U, stride, 1U, 0U};
    const struct recipe recipe = {
        .parts = {stream_hlsl},
        .vs = "vs_marked",
        .ps = "ps_marked",
        .elements = number_elements,
        .element_count = 1U,
    };
    struct writer writer;
    ID3D11Buffer *buffer = make_stream_buffer(stages, OUTPUT_BYTES);
    if (make_writer(stages, recipe, NULL, &output, &writer) && buffer != NULL) {
        start_screen(stages);
        bind_writer(stages, &writer);
        ID3D11DeviceContext_IASetPrimitiveTopology(stages->gpu.context,
                                                   D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        set_target_buffer(stages, buffer, 0U);
        ID3D11DeviceContext_Draw(stages->gpu.context, 12U, 0U);
        no_target_buffer(stages);
        finish_frame(stages);
        picture_frame(background);
        picture_records(0U, 2U);
        judge_screen(stages, "the drawn triangles");
        static const unsigned corners[6] = {0U, 1U, 2U, 2U, 1U, 3U};
        uint32_t wanted[OUTPUT_WORDS];
        fill_words(wanted, OUTPUT_WORDS);
        for (unsigned vertex = 0U; vertex < 12U; vertex++) {
            const unsigned quad = vertex / 6U;
            const unsigned corner = corners[vertex % 6U];
            uint32_t *record = &wanted[(size_t)vertex * 4U];
            record[0] = bits_of(((float)(8U + (4U * quad) + (corner & 1U)) / 32.0F) - 1.0F);
            record[1] = bits_of(1.0F - ((float)(12U + (4U * quad) + (corner >> 1U)) / 32.0F));
            record[2] = bits_of((float)(40U + (16U * quad)));
            record[3] = bits_of(200.0F - (16.0F * (float)quad));
        }
        expect_buffer(stages, "the buffer", buffer, wanted, OUTPUT_WORDS, false);
    }
    PP_QUADS_RELEASE(buffer);
    release_writer(&writer);
}

// DrawAuto draws as many vertices as the stream output wrote last: 30, which make five quads
// of two triangles. A sixth quad is still in the buffer from the write before.
static void as_many_as_were_written(struct stages *stages) {
    const struct recipe recipe = {.parts = {stream_hlsl}, .vs = "vs_corners"};
    struct writer writer;
    struct pipeline reader;
    ID3D11Buffer *buffer = make_stream_buffer(stages, 36U * STREAM_STRIDE);
    const bool writes = make_writer(stages, recipe, NULL, &stream_output, &writer);
    if (make_reader(stages, D3D11_INPUT_PER_VERTEX_DATA, &reader) && writes && buffer != NULL) {
        start_screen(stages);
        write_points(stages, &writer, buffer, 0U, 36U, 0U);
        write_points(stages, &writer, buffer, 0U, 30U, 0U);
        bind_records(stages, &reader, buffer, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ID3D11DeviceContext_DrawAuto(stages->gpu.context);
        finish_frame(stages);
        picture_frame(background);
        picture_records(0U, 5U);
        judge_screen(stages, "the 5 quads that were written");
    }
    PP_QUADS_RELEASE(buffer);
    release_pipeline(&reader);
    release_writer(&writer);
}

// Waits for a query for no longer than its limit.
static bool query_data(struct stages *stages, void *query, void *data, UINT size) {
    const ULONGLONG start = GetTickCount64();
    HRESULT result = S_FALSE;
    for (;;) {
        result = ID3D11DeviceContext_GetData(stages->gpu.context, (ID3D11Asynchronous *)query, data,
                                             size, 0U);
        if (result != S_FALSE || GetTickCount64() - start >= QUERY_LIMIT_MS) {
            break;
        }
        (void)SwitchToThread();
    }
    if (result == S_FALSE) {
        return pp_test_check(stages->run, false, "a query does not end within 10 seconds");
    }
    return succeeded(stages, "ID3D11DeviceContext::GetData", result);
}

// Four points between Begin and End of a query for the statistics and of a predicate.
static void counted_points(struct stages *stages, const struct writer *writer, ID3D11Buffer *buffer,
                           ID3D11Query *query, ID3D11Predicate *overflow) {
    ID3D11DeviceContext_Begin(stages->gpu.context, (ID3D11Asynchronous *)query);
    ID3D11DeviceContext_Begin(stages->gpu.context, (ID3D11Asynchronous *)overflow);
    write_points(stages, writer, buffer, 0U, 4U, 0U);
    ID3D11DeviceContext_End(stages->gpu.context, (ID3D11Asynchronous *)overflow);
    ID3D11DeviceContext_End(stages->gpu.context, (ID3D11Asynchronous *)query);
}

static void expect_statistics(struct stages *stages, const char *part, ID3D11Query *query,
                              uint32_t written) {
    D3D11_QUERY_DATA_SO_STATISTICS statistics = {0U, 0U};
    if (query_data(stages, query, &statistics, sizeof statistics)) {
        const uint32_t is[2] = {
            (uint32_t)statistics.NumPrimitivesWritten,
            (uint32_t)statistics.PrimitivesStorageNeeded,
        };
        const uint32_t wanted[2] = {written, 4U};
        expect_words(stages, part, (struct words){is, wanted, 2U, FILL, false});
    }
}

static void expect_overflow(struct stages *stages, const char *part, ID3D11Predicate *predicate,
                            uint32_t wanted) {
    BOOL overflowed = FALSE;
    if (query_data(stages, predicate, &overflowed, sizeof overflowed)) {
        const uint32_t is = (uint32_t)overflowed;
        expect_words(stages, part, (struct words){&is, &wanted, 1U, FILL, false});
    }
}

// Makes the queries and predicates of the two draws. A refusal leaves the step out.
static bool make_counters(struct stages *stages, ID3D11Query *queries[2],
                          ID3D11Predicate *predicates[2]) {
    const D3D11_QUERY_DESC statistics = {D3D11_QUERY_SO_STATISTICS, 0U};
    const D3D11_QUERY_DESC overflow = {D3D11_QUERY_SO_OVERFLOW_PREDICATE, 0U};
    for (unsigned index = 0U; index < 2U; index++) {
        if (FAILED(ID3D11Device_CreateQuery(stages->gpu.device, &statistics, &queries[index])) ||
            FAILED(
                ID3D11Device_CreatePredicate(stages->gpu.device, &overflow, &predicates[index]))) {
            say(stages, "the query or the predicate is refused");
            stages->cannot++;
            return false;
        }
    }
    return true;
}

// The statistics and the overflow predicate of 4 points, into a buffer for them and into one for 2.
static void what_a_query_counts(struct stages *stages) {
    ID3D11Query *queries[2] = {NULL, NULL};
    ID3D11Predicate *predicates[2] = {NULL, NULL};
    const bool counters = make_counters(stages, queries, predicates);
    struct writer writer;
    ID3D11Buffer *buffers[2] = {
        make_stream_buffer(stages, 4U * 8U),
        make_stream_buffer(stages, 2U * 8U),
    };
    if (make_writer(stages, stream_recipe, NULL, &position_output, &writer) && counters &&
        buffers[0] != NULL && buffers[1] != NULL) {
        start_screen(stages);
        counted_points(stages, &writer, buffers[0], queries[0], predicates[0]);
        counted_points(stages, &writer, buffers[1], queries[1], predicates[1]);
        finish_frame(stages);
        judge_untouched_screen(stages);
        expect_statistics(stages, "a buffer for all points", queries[0], 4U);
        expect_statistics(stages, "a buffer for two points", queries[1], 2U);
        expect_overflow(stages, "no overflow of the buffer for all points", predicates[0], 0U);
        expect_overflow(stages, "overflow of the buffer for two points", predicates[1], 1U);
    }
    PP_QUADS_RELEASE(buffers[1]);
    PP_QUADS_RELEASE(buffers[0]);
    release_writer(&writer);
    PP_QUADS_RELEASE(predicates[1]);
    PP_QUADS_RELEASE(predicates[0]);
    PP_QUADS_RELEASE(queries[1]);
    PP_QUADS_RELEASE(queries[0]);
}

// The steps whose vertex shader also gives a position, and those that the old DXMT could end the
// program in, come late.
static void row_stream(struct stages *stages) {
    run_step(stages, "into a buffer", into_a_buffer);
    run_step(stages, "as vertices", as_vertices);
    run_step(stages, "feeding itself", feeding_itself);
    run_step(stages, "into two buffers", into_two_buffers);
    run_step(stages, "outputs of one register", outputs_of_one_register);
    run_step(stages, "without strides", without_strides);
    run_step(stages, "two draws in one binding", two_draws_in_one_binding);
    run_step(stages, "instances", instances_behind_each_other);
    run_step(stages, "an incomplete triangle", an_incomplete_triangle);
    run_step(stages, "a buffer that is too small", a_buffer_too_small);
    run_step(stages, "two buffers, one too small", two_buffers_one_too_small);
    run_step(stages, "two layouts of one shader", two_layouts_of_one_shader);
    run_step(stages, "behind the last write", behind_the_last_write);
    run_step(stages, "from a command list", from_a_command_list);
    run_step(stages, "without a target", without_a_target);
    run_step(stages, "skinned without a target", skinned_without_a_target);
    run_step(stages, "feeding itself without a target", feeding_itself_without_a_target);
    run_step(stages, "as many as were written", as_many_as_were_written);
    run_step(stages, "what a query counts", what_a_query_counts);
    run_step(stages, "into a buffer and the picture", into_a_buffer_and_the_picture);
}

// ---- mixed ----------------------------------------------------------------------------------

enum kind { KIND_NONE, KIND_NORMAL, KIND_GEOMETRY, KIND_TESSELLATION };

#define MIXED_DRAWS 7U
// The draws of the pass in the order of their areas: normal, geometry, normal, tessellation,
// geometry with an indirect draw, tessellation with indices, normal.
#define INDIRECT_DRAW 4U
#define INDEXED_DRAW 5U

static const enum kind mixed_kinds[MIXED_DRAWS] = {
    KIND_NORMAL,   KIND_GEOMETRY,     KIND_NORMAL, KIND_TESSELLATION,
    KIND_GEOMETRY, KIND_TESSELLATION, KIND_NORMAL,
};

// What each draw has of its own.
struct own {
    struct pp_quads_texture texture;
    ID3D11Buffer *constants;
    ID3D11Buffer *vertices;
};

struct mixed {
    struct pipeline normal;
    struct pipeline geometry;
    struct pipeline tessellation;
    struct own draws[MIXED_DRAWS];
    // The shift of the vertex shaders, the factors of the hull shader and the draw arguments.
    ID3D11Buffer *shift;
    ID3D11Buffer *factors;
    ID3D11Buffer *arguments;
    ID3D11Buffer *indices;
};

static void release_mixed(struct mixed *mixed) {
    for (unsigned draw = 0U; draw < MIXED_DRAWS; draw++) {
        PP_QUADS_RELEASE(mixed->draws[draw].vertices);
        PP_QUADS_RELEASE(mixed->draws[draw].constants);
        pp_quads_release_texture(&mixed->draws[draw].texture);
    }
    PP_QUADS_RELEASE(mixed->indices);
    PP_QUADS_RELEASE(mixed->arguments);
    PP_QUADS_RELEASE(mixed->factors);
    PP_QUADS_RELEASE(mixed->shift);
    release_pipeline(&mixed->tessellation);
    release_pipeline(&mixed->geometry);
    release_pipeline(&mixed->normal);
}

// The area of a draw: four in one row and three in the next.
static struct box area_box(unsigned draw) {
    const unsigned left = 4U + ((draw % 4U) * 16U);
    const unsigned top = 16U + ((draw / 4U) * 24U);
    return (struct box){left, top, left + 12U, top + 16U};
}

static struct pp_quads_color area_color(unsigned draw) {
    return color_of(30U + (30U * draw), 220U - (25U * draw), 50U + (20U * draw), 255U);
}

// The vertex buffer, texture and constants of one draw over a box at a depth. The vertex shaders
// add the shift of (2, 4) pixels to the places.
static bool make_own(struct stages *stages, enum kind kind, struct box box,
                     struct pp_quads_color color, float depth, struct own *own) {
    struct place places[4];
    rect_corners(places, (float)box.left - 2.0F, (float)box.top - 4.0F, (float)box.right - 2.0F,
                 (float)box.bottom - 4.0F);
    float values[VALUES] = {(float)color.blue / 255.0F};
    if (kind == KIND_GEOMETRY) {
        values[0] = (float)(box.right - box.left);
        values[1] = (float)(box.bottom - box.top);
        values[2] = (float)color.blue / 255.0F;
        values[3] = depth;
    } else if (kind == KIND_TESSELLATION) {
        values[8] = (float)color.blue / 255.0F;
        values[9] = depth;
    }
    own->vertices = make_places(stages, places, 4U);
    own->constants = make_buffer(stages, D3D11_BIND_CONSTANT_BUFFER, sizeof values, values);
    return (pp_quads_texture_from(stages->run, &stages->gpu, 1U, 1U, DXGI_FORMAT_R8G8B8A8_UNORM,
                                  &color, PP_QUADS_PIXEL_BYTES, &own->texture) &&
            own->vertices != NULL && own->constants != NULL) != 0;
}

// The three kinds of draw. The tessellation takes the quad patches of the domain row and a vertex
// and a domain shader of its own.
static bool make_mixed_pipelines(struct stages *stages, struct mixed *mixed) {
    struct recipe recipe = {
        .parts = {tess_hlsl, domains_hlsl, mixed_hlsl},
        .vs = "vs_shifted",
        .ps = "ps_own",
        .elements = place_elements,
        .element_count = 1U,
    };
    bool complete = make_pipeline(stages, &recipe, &mixed->normal);
    recipe.vs = "vs_shifted_control";
    recipe.gs = "gs_own";
    recipe.ps = "ps_color";
    complete = (make_pipeline(stages, &recipe, &mixed->geometry) && complete) != 0;
    recipe.gs = NULL;
    recipe.hs = "hs_quad";
    recipe.ds = "ds_own";
    complete = (make_pipeline(stages, &recipe, &mixed->tessellation) && complete) != 0;
    return complete;
}

static bool make_mixed(struct stages *stages, struct mixed *mixed) {
    static const float shift[4] = {2.0F, 4.0F, 0.0F, 0.0F};
    static const float factors[VALUES] = {4.0F, 4.0F, 4.0F, 4.0F, 4.0F, 4.0F};
    static const UINT arguments[5] = {1U, 1U, 0U, 0U, 0U};
    static const uint32_t indices[4] = {0U, 1U, 2U, 3U};
    bool complete = make_mixed_pipelines(stages, mixed);
    mixed->shift = make_buffer(stages, D3D11_BIND_CONSTANT_BUFFER, sizeof shift, shift);
    mixed->factors = make_buffer(stages, D3D11_BIND_CONSTANT_BUFFER, sizeof factors, factors);
    mixed->arguments = make_arguments(stages, arguments);
    mixed->indices = make_buffer(stages, D3D11_BIND_INDEX_BUFFER, sizeof indices, indices);
    for (unsigned draw = 0U; draw < MIXED_DRAWS; draw++) {
        complete = (make_own(stages, mixed_kinds[draw], area_box(draw), area_color(draw), 0.0F,
                             &mixed->draws[draw]) &&
                    complete) != 0;
    }
    return (complete && mixed->shift != NULL && mixed->factors != NULL &&
            mixed->arguments != NULL && mixed->indices != NULL) != 0;
}

// Sets what a kind of draw needs beyond what each draw has of its own.
static void change_kind(struct stages *stages, ID3D11DeviceContext *context,
                        const struct mixed *mixed, enum kind kind) {
    if (kind == KIND_NORMAL) {
        bind_pipeline(context, &mixed->normal);
        ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
    } else if (kind == KIND_GEOMETRY) {
        bind_pipeline(context, &mixed->geometry);
        ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_POINTLIST);
    } else {
        bind_pipeline(context, &mixed->tessellation);
        ID3D11DeviceContext_IASetPrimitiveTopology(
            context, D3D11_PRIMITIVE_TOPOLOGY_4_CONTROL_POINT_PATCHLIST);
        ID3D11DeviceContext_HSSetConstantBuffers(context, 0U, 1U, &mixed->factors);
        ID3D11DeviceContext_DSSetSamplers(context, 0U, 1U, &stages->nearest);
    }
}

// Binds the texture and the constants of one draw to the stages that read them.
static void bind_own(ID3D11DeviceContext *context, enum kind kind, const struct own *own) {
    const UINT stride = sizeof(struct place);
    const UINT offset = 0U;
    ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &own->vertices, &stride, &offset);
    if (kind == KIND_NORMAL) {
        ID3D11DeviceContext_PSSetShaderResources(context, 0U, 1U, &own->texture.view);
        ID3D11DeviceContext_PSSetConstantBuffers(context, 0U, 1U, &own->constants);
    } else if (kind == KIND_GEOMETRY) {
        ID3D11DeviceContext_GSSetShaderResources(context, 0U, 1U, &own->texture.view);
        ID3D11DeviceContext_GSSetConstantBuffers(context, 0U, 1U, &own->constants);
    } else {
        ID3D11DeviceContext_DSSetShaderResources(context, 0U, 1U, &own->texture.view);
        ID3D11DeviceContext_DSSetConstantBuffers(context, 0U, 1U, &own->constants);
    }
}

static void draw_own(ID3D11DeviceContext *context, const struct mixed *mixed, unsigned draw) {
    if (draw == INDIRECT_DRAW) {
        ID3D11DeviceContext_DrawInstancedIndirect(context, mixed->arguments, 16U);
    } else if (draw == INDEXED_DRAW) {
        ID3D11DeviceContext_IASetIndexBuffer(context, mixed->indices, DXGI_FORMAT_R32_UINT, 0U);
        ID3D11DeviceContext_DrawIndexed(context, 4U, 0U, 0);
    } else {
        ID3D11DeviceContext_Draw(context, mixed_kinds[draw] == KIND_GEOMETRY ? 1U : 4U, 0U);
    }
}

// The seven draws. The shift is set once, and the shaders only where the kind changes.
static void record_draws(struct stages *stages, ID3D11DeviceContext *context,
                         const struct mixed *mixed) {
    enum kind bound = KIND_NONE;
    ID3D11DeviceContext_VSSetConstantBuffers(context, 1U, 1U, &mixed->shift);
    for (unsigned draw = 0U; draw < MIXED_DRAWS; draw++) {
        if (mixed_kinds[draw] != bound) {
            bound = mixed_kinds[draw];
            change_kind(stages, context, mixed, bound);
        }
        bind_own(context, bound, &mixed->draws[draw]);
        draw_own(context, mixed, draw);
    }
}

static void picture_areas(void) {
    picture_frame(background);
    for (unsigned draw = 0U; draw < MIXED_DRAWS; draw++) {
        if (mixed_kinds[draw] == KIND_NORMAL) {
            picture_normal(area_box(draw), area_color(draw));
        } else {
            picture_rect(area_box(draw), area_color(draw));
        }
    }
}

// The second pass: a geometry draw with a stream output buffer bound, which it does not write, and
// right after it a stream output draw with the same buffer.
static void stream_after_geometry(struct stages *stages, const struct mixed *mixed) {
    struct writer writer;
    ID3D11Buffer *buffer = make_stream_buffer(stages, 512U);
    if (make_stream_writer(stages, &writer) && buffer != NULL) {
        start_screen(stages);
        set_target_buffer(stages, buffer, 0U);
        ID3D11DeviceContext_VSSetConstantBuffers(stages->gpu.context, 1U, 1U, &mixed->shift);
        change_kind(stages, stages->gpu.context, mixed, KIND_GEOMETRY);
        bind_own(stages->gpu.context, KIND_GEOMETRY, &mixed->draws[1]);
        draw_own(stages->gpu.context, mixed, 1U);
        bind_writer(stages, &writer);
        ID3D11DeviceContext_Draw(stages->gpu.context, 8U, 4U);
        no_target_buffer(stages);
        finish_frame(stages);
        picture_frame(background);
        picture_rect(area_box(1U), area_color(1U));
        judge_screen(stages, "the geometry draw with a buffer bound");
        uint32_t wanted[64];
        fill_words(wanted, 64U);
        expected_stream(wanted, 4U, 8U);
        expect_buffer(stages, "the stream output draw after it", buffer, wanted, 64U, true);
    }
    PP_QUADS_RELEASE(buffer);
    release_writer(&writer);
}

static void one_pass(struct stages *stages) {
    struct mixed mixed = {0};
    if (make_mixed(stages, &mixed)) {
        start_screen(stages);
        record_draws(stages, stages->gpu.context, &mixed);
        finish_frame(stages);
        picture_areas();
        judge_screen(stages, "seven draws");
        stream_after_geometry(stages, &mixed);
    }
    release_mixed(&mixed);
}

// The quads of the depth step: a near one and a far one that the usual draw places, and between
// them in depth a quad of a geometry shader over the upper half of both and one of tessellation
// over the lower half.
static const struct box near_box = {16U, 16U, 32U, 48U};
static const struct box far_box = {32U, 16U, 48U, 48U};
static const struct box upper_box = {12U, 12U, 52U, 32U};
static const struct box lower_box = {12U, 32U, 52U, 52U};
static const struct pp_quads_color near_color = {240U, 40U, 40U, 255U};
static const struct pp_quads_color far_color = {40U, 240U, 40U, 255U};
static const struct pp_quads_color upper_color = {60U, 90U, 230U, 255U};
static const struct pp_quads_color lower_color = {230U, 210U, 30U, 255U};

struct between {
    struct own upper;
    struct own lower;
};

static void draw_at_depths(struct stages *stages, const struct mixed *mixed,
                           const struct between *between) {
    ID3D11DeviceContext *context = stages->gpu.context;
    place_quad(stages, near_box, near_color, 0.25F);
    ID3D11DeviceContext_VSSetConstantBuffers(context, 1U, 1U, &mixed->shift);
    change_kind(stages, context, mixed, KIND_GEOMETRY);
    bind_own(context, KIND_GEOMETRY, &between->upper);
    ID3D11DeviceContext_Draw(context, 1U, 0U);
    change_kind(stages, context, mixed, KIND_TESSELLATION);
    bind_own(context, KIND_TESSELLATION, &between->lower);
    ID3D11DeviceContext_Draw(context, 4U, 0U);
    place_quad(stages, far_box, far_color, 0.75F);
}

static void judge_depths(struct stages *stages) {
    picture_frame(background);
    picture_rect(upper_box, upper_color);
    picture_rect(lower_box, lower_color);
    picture_rect(near_box, near_color);
    paint(picture.without, near_box, near_color);
    paint(picture.without, far_box, far_color);
    judge_screen(stages, "four quads at three depths");
}

static void with_depth(struct stages *stages) {
    struct mixed mixed = {0};
    struct between between = {0};
    struct depth_layers depth = {NULL, NULL};
    const bool complete = make_mixed(stages, &mixed);
    if (make_own(stages, KIND_GEOMETRY, upper_box, upper_color, 0.5F, &between.upper) &&
        make_own(stages, KIND_TESSELLATION, lower_box, lower_color, 0.5F, &between.lower) &&
        complete && make_depth_layers(stages, 1U, &depth)) {
        start_frame(stages, &stages->screen, background, depth.view);
        draw_at_depths(stages, &mixed, &between);
        finish_frame(stages);
        judge_depths(stages);
    }
    release_depth_layers(&depth);
    PP_QUADS_RELEASE(between.lower.vertices);
    PP_QUADS_RELEASE(between.lower.constants);
    pp_quads_release_texture(&between.lower.texture);
    PP_QUADS_RELEASE(between.upper.vertices);
    PP_QUADS_RELEASE(between.upper.constants);
    pp_quads_release_texture(&between.upper.texture);
    release_mixed(&mixed);
}

// Records the seven draws into a deferred context. The list sets its target itself.
static ID3D11CommandList *record_list(struct stages *stages, const struct mixed *mixed) {
    ID3D11DeviceContext *deferred = NULL;
    ID3D11CommandList *list = NULL;
    if (!made(stages, "ID3D11Device::CreateDeferredContext",
              ID3D11Device_CreateDeferredContext(stages->gpu.device, 0U, &deferred))) {
        return NULL;
    }
    ID3D11DeviceContext_OMSetRenderTargets(deferred, 1U, &stages->screen.target, NULL);
    set_viewport(deferred, SIDE);
    record_draws(stages, deferred, mixed);
    (void)made(stages, "ID3D11DeviceContext::FinishCommandList",
               ID3D11DeviceContext_FinishCommandList(deferred, FALSE, &list));
    PP_QUADS_RELEASE(deferred);
    return list;
}

static void a_command_list(struct stages *stages) {
    struct mixed mixed = {0};
    ID3D11CommandList *list = NULL;
    if (make_mixed(stages, &mixed)) {
        list = record_list(stages, &mixed);
    }
    if (list != NULL) {
        start_screen(stages);
        ID3D11DeviceContext_ExecuteCommandList(stages->gpu.context, list, FALSE);
        back_to_screen(stages);
        finish_frame(stages);
        picture_areas();
        judge_screen(stages, "the seven draws of a list");
    }
    PP_QUADS_RELEASE(list);
    release_mixed(&mixed);
}

static void row_mixed(struct stages *stages) {
    run_step(stages, "one pass", one_pass);
    run_step(stages, "depth", with_depth);
    run_step(stages, "a command list", a_command_list);
}

// ---- gaps -----------------------------------------------------------------------------------

// A triangle shader that makes lines of its input's corners.
static void gap_wire(struct stages *stages) {
    static const struct place corners[3] = {{32.0F, 12.0F}, {56.0F, 48.5F}, {8.0F, 48.5F}};
    const struct recipe recipe = {
        .parts = {gap_hlsl},
        .vs = "vs_corner",
        .gs = "gs_wire",
        .ps = "ps_color",
        .elements = place_elements,
        .element_count = 1U,
    };
    const struct pp_quads_color line = color_of(250U, 250U, 10U, 255U);
    struct pipeline pipeline;
    ID3D11Buffer *buffer = make_places(stages, corners, 3U);
    if (make_pipeline(stages, &recipe, &pipeline) && buffer != NULL) {
        float values[VALUES] = {0.0F};
        const UINT stride = sizeof(struct place);
        const UINT offset = 0U;
        start_screen(stages);
        color_floats(line, &values[4]);
        set_values(stages, values);
        bind_pipeline(stages->gpu.context, &pipeline);
        ID3D11DeviceContext_IASetVertexBuffers(stages->gpu.context, 0U, 1U, &buffer, &stride,
                                               &offset);
        ID3D11DeviceContext_IASetPrimitiveTopology(stages->gpu.context,
                                                   D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ID3D11DeviceContext_Draw(stages->gpu.context, 3U, 0U);
        finish_frame(stages);
        picture_frame(background);
        picture_skip((struct box){0U, CELL, SIDE, SIDE});
        // Judged: the pixels more than 3 pixels inside all edges, and the bottom edge's own.
        for (unsigned at = CELL * SIDE; at < PIXELS; at++) {
            const float x = (float)(at % SIDE) + 0.5F;
            const unsigned line_of = at / SIDE;
            const float y = (float)line_of + 0.5F;
            bool outside = false;
            for (unsigned edge = 0U; edge < 3U; edge++) {
                const struct place from = corners[edge];
                const struct place to = corners[(edge + 1U) % 3U];
                const float dx = to.x - from.x;
                const float dy = to.y - from.y;
                const float cross = (dx * (y - from.y)) - (dy * (x - from.x));
                const float limit = 9.0F * ((dx * dx) + (dy * dy));
                outside = (outside || cross <= 0.0F || cross * cross <= limit) != 0;
            }
            picture.skipped[at] = outside;
        }
        for (unsigned x = 12U; x < 52U; x++) {
            picture.at[(48U * SIDE) + x] = line;
            picture.skipped[(48U * SIDE) + x] = false;
        }
        judge_screen(stages, "lines from a triangle");
    }
    PP_QUADS_RELEASE(buffer);
    release_pipeline(&pipeline);
}

// The three depths of the row layers, written in the shader's own code. A check for a geometry
// shader that only passes its triangles on must not take this one: it has no bindings, only moves
// values and writes into the registers that it reads, but it copies each triangle three times,
// each with a depth of its own. gap-wire shows the same for the lines of a triangle.
static void gap_cascades(struct stages *stages) { draw_cascades(stages, "gs_fixed_cascades"); }

// One quad patch with factors of 64. Each pixel center lies midway between two of its points,
// whose red differs.
static void gap_fine(struct stages *stages) {
    struct place places[4];
    rect_corners(places, 0.0F, 8.0F, 64.0F, 64.0F);
    const struct recipe recipe = {
        .parts = {tess_hlsl, domains_hlsl, gap_tess_hlsl},
        .vs = "vs_control",
        .hs = "hs_quad",
        .ds = "ds_stripes",
        .ps = "ps_color",
        .elements = place_elements,
        .element_count = 1U,
    };
    struct pipeline pipeline;
    ID3D11Buffer *buffer = make_places(stages, places, 4U);
    if (make_pipeline(stages, &recipe, &pipeline) && buffer != NULL) {
        static const float factors[4] = {64.0F, 64.0F, 64.0F, 64.0F};
        start_screen(stages);
        set_factors(stages, factors, factors);
        bind_patches(stages, &pipeline, buffer, 4U);
        ID3D11DeviceContext_OMSetBlendState(stages->gpu.context, NULL, NULL, 0xFFFFFFFFU);
        ID3D11DeviceContext_Draw(stages->gpu.context, 4U, 0U);
        finish_frame(stages);
        picture_frame(background);
        picture_rect((struct box){0U, CELL, SIDE, SIDE}, color_of(128U, 0U, 0U, 255U));
        judge_target(stages, "factors of 64", &stages->screen, 4U);
    }
    PP_QUADS_RELEASE(buffer);
    release_pipeline(&pipeline);
}

// Whether a pixel center is more than 2 pixels inside one of the two shrunk triangles, or more
// than 2 pixels outside both. The triangles are right and isosceles, with legs of 24 pixels.
static bool near_shrunk_edge(float x, float y, bool *inside) {
    const float upper[3] = {y - 16.0F, 48.0F - x, (x - y) - 8.0F};
    const float lower[3] = {x - 16.0F, 48.0F - y, (y - x) - 8.0F};
    const float limits[3] = {2.0F, 2.0F, 2.9F};
    bool in_upper = true;
    bool in_lower = true;
    bool out_upper = false;
    bool out_lower = false;
    for (unsigned edge = 0U; edge < 3U; edge++) {
        in_upper = (in_upper && upper[edge] > limits[edge]) != 0;
        in_lower = (in_lower && lower[edge] > limits[edge]) != 0;
        out_upper = (out_upper || upper[edge] < -limits[edge]) != 0;
        out_lower = (out_lower || lower[edge] < -limits[edge]) != 0;
    }
    *inside = (in_upper || in_lower) != 0;
    return (!*inside && !(out_upper && out_lower)) != 0;
}

static void picture_shrunk(void) {
    picture_frame(nothing);
    for (unsigned at = CELL * SIDE; at < PIXELS; at++) {
        bool inside = false;
        const unsigned column = at % SIDE;
        const unsigned row = at / SIDE;
        picture.skipped[at] = near_shrunk_edge((float)column + 0.5F, (float)row + 0.5F, &inside);
        if (inside) {
            picture.at[at] = one_draw;
        }
    }
}

// Tessellation and a geometry shader that shrinks each triangle.
static void gap_tess_geometry(struct stages *stages) {
    const struct recipe recipe = {
        .parts = {tess_hlsl, domains_hlsl, gap_tess_hlsl},
        .vs = "vs_control",
        .hs = "hs_triangle",
        .ds = "ds_triangle",
        .gs = "gs_shrink",
        .ps = "ps_color",
        .elements = place_elements,
        .element_count = 1U,
    };
    struct pipeline pipeline;
    ID3D11Buffer *buffer = make_places(stages, square_triangles, 6U);
    if (make_pipeline(stages, &recipe, &pipeline) && buffer != NULL) {
        const struct patch_draw draw = {
            &pipeline, buffer, 3U, 6U, {1.0F, 1.0F, 1.0F, 1.0F}, {1.0F, 1.0F},
        };
        draw_patches(stages, &draw);
        picture_shrunk();
        judge_target(stages, "two shrunk triangles", &stages->counts, COUNT_TOLERANCE);
    }
    PP_QUADS_RELEASE(buffer);
    release_pipeline(&pipeline);
}

// SV_PrimitiveID of the pixel shader after tessellation is the number of the patch.
static void gap_primitive_id(struct stages *stages) {
    const struct recipe recipe = {
        .parts = {tess_hlsl, domains_hlsl, gap_tess_hlsl},
        .vs = "vs_control",
        .hs = "hs_quad",
        .ds = "ds_quad",
        .ps = "ps_patch",
        .elements = place_elements,
        .element_count = 1U,
    };
    struct pipeline pipeline;
    ID3D11Buffer *buffer = make_places(stages, square_quads, 8U);
    if (make_pipeline(stages, &recipe, &pipeline) && buffer != NULL) {
        static const float factors[4] = {4.0F, 4.0F, 4.0F, 4.0F};
        start_screen(stages);
        set_factors(stages, factors, factors);
        bind_patches(stages, &pipeline, buffer, 4U);
        ID3D11DeviceContext_OMSetBlendState(stages->gpu.context, NULL, NULL, 0xFFFFFFFFU);
        ID3D11DeviceContext_Draw(stages->gpu.context, 8U, 0U);
        finish_frame(stages);
        picture_frame(background);
        picture_rect((struct box){8U, 8U, 32U, 56U}, color_of(50U, 90U, 0U, 255U));
        picture_rect((struct box){32U, 8U, 56U, 56U}, color_of(150U, 90U, 0U, 255U));
        judge_screen(stages, "two patches");
    }
    PP_QUADS_RELEASE(buffer);
    release_pipeline(&pipeline);
}

#define INSTANCED_POINTS 40U

static void gap_instances(struct stages *stages) {
    const struct recipe recipe = {
        .parts = {instances_hlsl},
        .vs = "vs_point",
        .gs = "gs_instances",
        .ps = "ps_color",
    };
    struct pipeline pipeline;
    if (make_pipeline(stages, &recipe, &pipeline)) {
        start_screen(stages);
        draw_points(stages, &pipeline, INSTANCED_POINTS);
        finish_frame(stages);
        picture_frame(background);
        for (unsigned place = 0U; place < 4U * INSTANCED_POINTS; place++) {
            const unsigned left = ((place % 16U) * 4U) + 1U;
            const unsigned top = ((place / 16U) * 4U) + 9U;
            picture_rect(
                (struct box){left, top, left + 2U, top + 2U},
                color_of((6U * (place / 4U)) + 10U, (60U * (place % 4U)) + 40U, 100U, 255U));
        }
        judge_screen(stages, "4 instances of 40 points");
    }
    release_pipeline(&pipeline);
}

#define LARGE_SIDE 256U
#define LARGE_POINTS (LARGE_SIDE * LARGE_SIDE)

// Every pixel of the large target holds the number of its point, or the background.
static void expect_large(struct stages *stages, ID3D11Texture2D *texture) {
    static uint32_t is[LARGE_POINTS];
    const uint32_t unwritten = (uint32_t)background.red | ((uint32_t)background.green << 8U) |
                               ((uint32_t)background.blue << 16U) |
                               ((uint32_t)background.alpha << 24U);
    read_slice(stages, texture, 0U, (uint8_t *)is);
    unsigned wrong = LARGE_POINTS;
    bool absent = true;
    for (unsigned number = 0U; number < LARGE_POINTS; number++) {
        const uint32_t wanted = 0xFF070000U | number;
        absent = (absent && is[number] == unwritten) != 0;
        if (is[number] != wanted && wrong == LARGE_POINTS) {
            wrong = number;
        }
    }
    if (wrong == LARGE_POINTS) {
        stages->drawn++;
    } else if (absent) {
        stages->missing++;
    } else {
        stages->wrong++;
        char what[192];
        (void)snprintf(what, sizeof what, "%s: %s: pixel (%u, %u) is 0x%08X, not 0x%08X",
                       stages->row, stages->step, wrong % LARGE_SIDE, wrong / LARGE_SIDE,
                       (unsigned)is[wrong], 0xFF070000U | wrong);
        report(stages, what);
    }
}

// A draw of 65,536 points, more than DXMT takes on a GPU without the Apple7 family.
static void gap_large(struct stages *stages) {
    const struct recipe recipe = {
        .parts = {gap_hlsl},
        .vs = "vs_point",
        .gs = "gs_dots",
        .ps = "ps_color",
    };
    struct pipeline pipeline;
    struct pp_quads_texture target = {NULL, NULL, NULL};
    if (make_pipeline(stages, &recipe, &pipeline) &&
        pp_quads_target(stages->run, &stages->gpu, LARGE_SIDE, LARGE_SIDE,
                        DXGI_FORMAT_R8G8B8A8_UNORM, &target)) {
        start_screen(stages);
        use_cleared(stages, target.target, LARGE_SIDE);
        draw_points(stages, &pipeline, LARGE_POINTS);
        back_to_screen(stages);
        finish_frame(stages);
        judge_untouched_screen(stages);
        expect_large(stages, target.texture);
    }
    pp_quads_release_texture(&target);
    release_pipeline(&pipeline);
}

// A list of points from a vertex shader, which Direct3D draws one pixel large. DXMT, by its
// source, gives such a point no size, and Metal then leaves the size open.
static void gap_points(struct stages *stages) {
    uint32_t words[8U * STREAM_WORDS];
    fill_words(words, 8U * STREAM_WORDS);
    expected_stream(words, 4U, 8U);
    struct pipeline reader;
    ID3D11Buffer *buffer = make_buffer(stages, D3D11_BIND_VERTEX_BUFFER, sizeof words, words);
    if (make_reader(stages, D3D11_INPUT_PER_VERTEX_DATA, &reader) && buffer != NULL) {
        start_screen(stages);
        bind_records(stages, &reader, buffer, D3D11_PRIMITIVE_TOPOLOGY_POINTLIST);
        ID3D11DeviceContext_Draw(stages->gpu.context, 8U, 0U);
        finish_frame(stages);
        picture_frame(background);
        picture_records(4U, 8U);
        judge_screen(stages, "8 points");
    }
    PP_QUADS_RELEASE(buffer);
    release_pipeline(&reader);
}

// A geometry shader that writes two points for each point.
static void gap_so_geometry(struct stages *stages) {
    static const D3D11_SO_DECLARATION_ENTRY entries[1] = {{0U, "VALUE", 0U, 0U, 2U, 0U}};
    static const UINT stride[1] = {8U};
    const struct output output = {entries, 1U, stride, 1U, D3D11_SO_NO_RASTERIZED_STREAM};
    const struct recipe recipe = {.parts = {gap_hlsl}, .vs = "vs_point"};
    struct writer writer;
    ID3D11Buffer *buffer = make_stream_buffer(stages, OUTPUT_BYTES);
    if (make_writer(stages, recipe, "gs_pairs", &output, &writer) && buffer != NULL) {
        start_screen(stages);
        write_points(stages, &writer, buffer, 0U, 8U, 0U);
        finish_frame(stages);
        judge_untouched_screen(stages);
        uint32_t wanted[OUTPUT_WORDS];
        fill_words(wanted, OUTPUT_WORDS);
        for (unsigned point = 0U; point < 8U; point++) {
            uint32_t *pair = &wanted[(size_t)point * 4U];
            pair[0] = bits_of((float)((10U * point) + 1U));
            pair[1] = bits_of((float)(100U + point));
            pair[2] = bits_of((float)((10U * point) + 2U));
            pair[3] = bits_of((float)(200U + point));
        }
        expect_buffer(stages, "two points for each point", buffer, wanted, OUTPUT_WORDS, false);
    }
    PP_QUADS_RELEASE(buffer);
    release_writer(&writer);
}

// Records of the position of the numbers 0 to count - 1 in wanted, at a distance of words.
// A triangle strip is written as its triangles, each in the order that keeps its winding. DXMT
// writes each vertex once.
static void gap_so_strip(struct stages *stages) {
    static const unsigned order[6] = {0U, 1U, 2U, 1U, 3U, 2U};
    struct writer writer;
    ID3D11Buffer *buffer = make_stream_buffer(stages, OUTPUT_BYTES);
    if (make_writer(stages, stream_recipe, NULL, &position_output, &writer) && buffer != NULL) {
        start_screen(stages);
        bind_writer(stages, &writer);
        ID3D11DeviceContext_IASetPrimitiveTopology(stages->gpu.context,
                                                   D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
        set_target_buffer(stages, buffer, 0U);
        ID3D11DeviceContext_Draw(stages->gpu.context, 4U, 0U);
        no_target_buffer(stages);
        finish_frame(stages);
        judge_untouched_screen(stages);
        uint32_t wanted[OUTPUT_WORDS];
        fill_words(wanted, OUTPUT_WORDS);
        for (unsigned index = 0U; index < 6U; index++) {
            uint32_t *record = &wanted[(size_t)index * 2U];
            record[0] = bits_of(stream_x(order[index]));
            record[1] = bits_of(stream_y(order[index]));
        }
        expect_buffer(stages, "two triangles", buffer, wanted, OUTPUT_WORDS, false);
    }
    PP_QUADS_RELEASE(buffer);
    release_writer(&writer);
}

// The particle: a place, a speed, an age and a kind, 1 for the emitter.
struct spark {
    float position[2];
    float speed[2];
    uint32_t age;
    uint32_t kind;
};

#define SPARKS 16U
#define SPARK_ROUNDS 6U

struct sparks {
    struct writer writer;
    struct pipeline draw;
    ID3D11Buffer *buffers[2];
};

static void release_sparks(struct sparks *sparks) {
    PP_QUADS_RELEASE(sparks->buffers[1]);
    PP_QUADS_RELEASE(sparks->buffers[0]);
    release_pipeline(&sparks->draw);
    release_writer(&sparks->writer);
}

static bool make_sparks(struct stages *stages, struct sparks *sparks) {
    static const D3D11_INPUT_ELEMENT_DESC elements[4] = {
        {"POSITION", 0U, DXGI_FORMAT_R32G32_FLOAT, 0U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {"SPEED", 0U, DXGI_FORMAT_R32G32_FLOAT, 0U, 8U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {"AGE", 0U, DXGI_FORMAT_R32_UINT, 0U, 16U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {"KIND", 0U, DXGI_FORMAT_R32_UINT, 0U, 20U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
    };
    static const D3D11_SO_DECLARATION_ENTRY entries[4] = {
        {0U, "POSITION", 0U, 0U, 2U, 0U},
        {0U, "SPEED", 0U, 0U, 2U, 0U},
        {0U, "AGE", 0U, 0U, 1U, 0U},
        {0U, "KIND", 0U, 0U, 1U, 0U},
    };
    static const UINT stride[1] = {sizeof(struct spark)};
    const struct output output = {entries, 4U, stride, 1U, D3D11_SO_NO_RASTERIZED_STREAM};
    struct recipe recipe = {
        .parts = {sparks_hlsl},
        .vs = "vs_spark",
        .elements = elements,
        .element_count = 4U,
    };
    const struct spark emitter = {{12.0F, 12.0F}, {0.0F, 0.0F}, 0U, 1U};
    struct spark first[SPARKS] = {0};
    first[0] = emitter;
    const bool writes = make_writer(stages, recipe, "gs_age", &output, &sparks->writer);
    recipe.gs = "gs_sparks";
    recipe.ps = "ps_color";
    const bool draws = make_pipeline(stages, &recipe, &sparks->draw);
    sparks->buffers[0] =
        make_buffer(stages, (UINT)D3D11_BIND_STREAM_OUTPUT | (UINT)D3D11_BIND_VERTEX_BUFFER,
                    sizeof first, first);
    sparks->buffers[1] = make_stream_buffer(stages, sizeof first);
    return (writes && draws && sparks->buffers[0] != NULL && sparks->buffers[1] != NULL) != 0;
}

// The first round draws the one emitter by count, the others what the round before wrote.
static void age_sparks(struct stages *stages, const struct sparks *sparks) {
    ID3D11DeviceContext *context = stages->gpu.context;
    const UINT stride = sizeof(struct spark);
    const UINT offset = 0U;
    bind_pipeline(context, &sparks->writer.pipeline);
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_POINTLIST);
    for (unsigned round = 0U; round < SPARK_ROUNDS; round++) {
        no_target_buffer(stages);
        ID3D11DeviceContext_IASetVertexBuffers(context, 0U, 1U, &sparks->buffers[round % 2U],
                                               &stride, &offset);
        set_target_buffer(stages, sparks->buffers[(round + 1U) % 2U], 0U);
        if (round == 0U) {
            ID3D11DeviceContext_Draw(context, 1U, 0U);
        } else {
            ID3D11DeviceContext_DrawAuto(context);
        }
    }
    no_target_buffer(stages);
}

static void gap_so_loop(struct stages *stages) {
    struct sparks sparks = {0};
    if (make_sparks(stages, &sparks)) {
        const UINT stride = sizeof(struct spark);
        const UINT offset = 0U;
        start_frame(stages, &stages->counts, nothing, NULL);
        age_sparks(stages, &sparks);
        bind_pipeline(stages->gpu.context, &sparks.draw);
        ID3D11DeviceContext_IASetVertexBuffers(
            stages->gpu.context, 0U, 1U, &sparks.buffers[SPARK_ROUNDS % 2U], &stride, &offset);
        ID3D11DeviceContext_OMSetBlendState(stages->gpu.context, stages->additive, NULL,
                                            0xFFFFFFFFU);
        ID3D11DeviceContext_DrawAuto(stages->gpu.context);
        finish_frame(stages);
        // The emitter, and the particles that the rounds 6, 5 and 4 added.
        picture_frame(nothing);
        picture_rect((struct box){10U, 10U, 14U, 14U}, color_of(200U, 0U, 0U, 255U));
        picture_rect((struct box){10U, 54U, 14U, 58U}, color_of(0U, 60U, 100U, 255U));
        picture_rect((struct box){30U, 46U, 34U, 50U}, color_of(0U, 120U, 100U, 255U));
        picture_rect((struct box){42U, 38U, 46U, 42U}, color_of(0U, 180U, 100U, 255U));
        judge_target(stages, "one emitter and three particles", &stages->counts, 0U);
    }
    release_sparks(&sparks);
}

// Three vertices make no patch of four control points, so nothing is drawn.
static void gap_short(struct stages *stages) {
    struct pipeline pipeline;
    ID3D11Buffer *buffer = make_places(stages, square_quads, 8U);
    if (make_domain(stages, true, "\"integer\"", "\"triangle_cw\"", &pipeline) && buffer != NULL) {
        static const float factors[4] = {4.0F, 4.0F, 4.0F, 4.0F};
        start_screen(stages);
        set_factors(stages, factors, factors);
        bind_patches(stages, &pipeline, buffer, 4U);
        ID3D11DeviceContext_DrawInstanced(stages->gpu.context, 3U, 1U, 0U, 0U);
        finish_frame(stages);
        picture_frame(background);
        judge_screen(stages, "3 vertices");
    }
    PP_QUADS_RELEASE(buffer);
    release_pipeline(&pipeline);
}

struct gap {
    // The argument that runs this step, and its name in the output.
    const char *argument;
    void (*try_it)(struct stages *stages);
};

// gap-short comes last and runs by its name alone, because a DXMT before its repair may hang
// the GPU with it.
static const struct gap gaps[] = {
    {"gap-wire", gap_wire},
    {"gap-cascades", gap_cascades},
    {"gap-fine", gap_fine},
    {"gap-tess-geometry", gap_tess_geometry},
    {"gap-primitive-id", gap_primitive_id},
    {"gap-instances", gap_instances},
    {"gap-large", gap_large},
    {"gap-points", gap_points},
    {"gap-so-geometry", gap_so_geometry},
    {"gap-so-strip", gap_so_strip},
    {"gap-so-loop", gap_so_loop},
    {"gap-short", gap_short},
};

#define GAPS (sizeof gaps / sizeof gaps[0])

// ---- What all rows use ----------------------------------------------------------------------

// The shaders of the usual draw, the constants, the blend state that adds, a point sampler and
// the two targets.
static bool create_shared(struct stages *stages) {
    const char *const parts[3] = {NULL, NULL, NULL};
    ID3D10Blob *code = compile(stages, parts, NULL, "vs_place", "vs_5_0");
    if (code != NULL) {
        (void)succeeded(stages, "ID3D11Device::CreateVertexShader",
                        ID3D11Device_CreateVertexShader(
                            stages->gpu.device, ID3D10Blob_GetBufferPointer(code),
                            ID3D10Blob_GetBufferSize(code), NULL, &stages->place_shader));
        PP_QUADS_RELEASE(code);
    }
    stages->color_shader =
        pp_quads_pixel_shader(stages->run, &stages->gpu, joined(parts), "ps_color");
    stages->constants = pp_quads_buffer(stages->run, &stages->gpu, D3D11_USAGE_DEFAULT,
                                        D3D11_BIND_CONSTANT_BUFFER, VALUES * sizeof(float), NULL);
    D3D11_BLEND_DESC blend = {0};
    blend.RenderTarget[0] = (D3D11_RENDER_TARGET_BLEND_DESC){
        TRUE,
        D3D11_BLEND_ONE,
        D3D11_BLEND_ONE,
        D3D11_BLEND_OP_ADD,
        D3D11_BLEND_ONE,
        D3D11_BLEND_ONE,
        D3D11_BLEND_OP_ADD,
        D3D11_COLOR_WRITE_ENABLE_ALL,
    };
    (void)succeeded(stages, "ID3D11Device::CreateBlendState",
                    ID3D11Device_CreateBlendState(stages->gpu.device, &blend, &stages->additive));
    const D3D11_SAMPLER_DESC sampler = {
        .Filter = D3D11_FILTER_MIN_MAG_MIP_POINT,
        .AddressU = D3D11_TEXTURE_ADDRESS_CLAMP,
        .AddressV = D3D11_TEXTURE_ADDRESS_CLAMP,
        .AddressW = D3D11_TEXTURE_ADDRESS_CLAMP,
        .MaxAnisotropy = 1U,
        .ComparisonFunc = D3D11_COMPARISON_NEVER,
        .MaxLOD = D3D11_FLOAT32_MAX,
    };
    (void)succeeded(
        stages, "ID3D11Device::CreateSamplerState",
        ID3D11Device_CreateSamplerState(stages->gpu.device, &sampler, &stages->nearest));
    bool created = pp_quads_target(stages->run, &stages->gpu, SIDE, SIDE,
                                   DXGI_FORMAT_R8G8B8A8_UNORM, &stages->screen);
    created = (pp_quads_target(stages->run, &stages->gpu, SIDE, SIDE, DXGI_FORMAT_R8G8B8A8_UNORM,
                               &stages->counts) &&
               created) != 0;
    return (created && stages->place_shader != NULL && stages->color_shader != NULL &&
            stages->constants != NULL && stages->additive != NULL && stages->nearest != NULL) != 0;
}

static void release_shared(struct stages *stages) {
    if (stages->gpu.context != NULL) {
        ID3D11DeviceContext_ClearState(stages->gpu.context);
    }
    pp_quads_release_texture(&stages->counts);
    pp_quads_release_texture(&stages->screen);
    PP_QUADS_RELEASE(stages->nearest);
    PP_QUADS_RELEASE(stages->additive);
    PP_QUADS_RELEASE(stages->constants);
    PP_QUADS_RELEASE(stages->color_shader);
    PP_QUADS_RELEASE(stages->place_shader);
}

// ---- Gap steps ------------------------------------------------------------------------------

// Sends all that was recorded to the GPU and waits until it is done, so that what comes next is a
// later frame, and checks a normal draw there.
static void later_frame(struct stages *stages) {
    const D3D11_QUERY_DESC description = {D3D11_QUERY_EVENT, 0U};
    ID3D11Query *query = NULL;
    if (!succeeded(stages, "ID3D11Device::CreateQuery",
                   ID3D11Device_CreateQuery(stages->gpu.device, &description, &query))) {
        return;
    }
    ID3D11DeviceContext_End(stages->gpu.context, (ID3D11Asynchronous *)query);
    ID3D11DeviceContext_Flush(stages->gpu.context);
    BOOL done = FALSE;
    if (query_data(stages, query, &done, sizeof done)) {
        float floats[4];
        color_floats(background, floats);
        ID3D11DeviceContext_ClearState(stages->gpu.context);
        ID3D11DeviceContext_OMSetRenderTargets(stages->gpu.context, 1U, &stages->screen.target,
                                               NULL);
        ID3D11DeviceContext_ClearRenderTargetView(stages->gpu.context, stages->screen.target,
                                                  floats);
        normal_draw(stages, CELL_LATER, later_color);
        picture_start(background);
        picture_normal(cell_box(CELL_LATER), later_color);
        read_slice(stages, stages->screen.texture, 0U, read_pixels);
        // A planted value that no comparison of a step took is taken here.
        const struct comparison comparison = {
            read_pixels, SIDE, SIDE, SIDE, 0U, stages->wrong_value ? 0U : PIXELS,
        };
        stages->wrong_value = false;
        expect_normal_rows(stages, "a later frame", &comparison);
    }
    PP_QUADS_RELEASE(query);
}

static void check_device(struct stages *stages) {
    (void)succeeded(stages, "the device", ID3D11Device_GetDeviceRemovedReason(stages->gpu.device));
}

// Every step makes a device of its own and releases it, so that an error of the GPU in one step
// does not follow into the next, as far as Metal allows that.
static void try_gap(struct stages *stages, const struct gap *gap) {
    struct stages step = {
        .run = stages->run,
        .warp = stages->warp,
        .wrong_value = stages->wrong_value,
        .survive = stages->survive,
        .gap = true,
        .row = stages->row,
    };
    begin_step(&step, gap->argument);
    if (pp_quads_create_device(step.run, &step.gpu, step.warp, 0U) && create_shared(&step)) {
        gap->try_it(&step);
        later_frame(&step);
        check_device(&step);
    } else {
        (void)pp_test_check(step.run, false, "the device and resources of a step");
        step.cannot++;
    }
    end_step(&step);
    release_shared(&step);
    pp_quads_release_device(&step.gpu);
    stages->wrong_value = step.wrong_value;
}

static void row_gaps(struct stages *stages) {
    for (unsigned index = 0U; index < GAPS; index++) {
        if ((stages->gaps & (1U << index)) != 0U) {
            try_gap(stages, &gaps[index]);
        }
    }
}

// ---- Rows and arguments ---------------------------------------------------------------------

struct row {
    const char *name;
    void (*draw)(struct stages *stages);
    bool by_default;
};

static const struct row rows[] = {
    {"geometry", row_geometry, true},
    {"layers", row_layers, true},
    {"tessellation", row_tessellation, true},
    {"stream", row_stream, true},
    {"mixed", row_mixed, true},
    {"gaps", row_gaps, false},
};

#define ROWS (sizeof rows / sizeof rows[0])
#define LAYERS_ROW 1U
#define GAPS_ROW 5U

static void run_row(struct stages *stages, const struct row *row) {
    const unsigned before = stages->run->failures;
    stages->row = row->name;
    stages->printed = 0U;
    pp_test_line(stages->run, "stages: %s: drawing", row->name);
    ID3D11DeviceContext_ClearState(stages->gpu.context);
    row->draw(stages);
    check_device(stages);
    pp_test_line(stages->run, "stages: %s: %s", row->name,
                 pp_test_verdict(stages->run->failures == before));
}

// Takes the name of a row or of a step, or gives false for another one. layers-pass runs one step
// of the row layers, unless that row is named as well.
static bool parse_name(const char *argument, struct options *options) {
    for (unsigned index = 0U; index < ROWS; index++) {
        if (strcmp(argument, rows[index].name) == 0) {
            options->rows |= 1U << index;
            if (index == LAYERS_ROW) {
                options->pass_only = false;
            } else if (index == GAPS_ROW) {
                // All steps but the last, gap-short.
                options->gaps |= (1U << (GAPS - 1U)) - 1U;
            }
            return true;
        }
    }
    for (unsigned index = 0U; index < GAPS; index++) {
        if (strcmp(argument, gaps[index].argument) == 0) {
            options->gaps |= 1U << index;
            options->rows |= 1U << GAPS_ROW;
            return true;
        }
    }
    if (strcmp(argument, "layers-pass") == 0) {
        if ((options->rows & (1U << LAYERS_ROW)) == 0U) {
            options->pass_only = true;
            options->rows |= 1U << LAYERS_ROW;
        }
        return true;
    }
    return false;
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
        return parse_name(argument, options);
    }
    return true;
}

static void run_rows(struct stages *stages, const struct options *options) {
    for (unsigned index = 0U; index < ROWS; index++) {
        const bool named = (options->rows & (1U << index)) != 0U;
        bool chosen = named;
        if (options->rows == 0U) {
            chosen = rows[index].by_default;
        }
        if (chosen) {
            run_row(stages, &rows[index]);
        }
    }
}

int main(int argc, char **argv) {
    struct options options = {false, false, false, false, 0U, 0U};
    for (int index = 1; index < argc; index++) {
        if (!parse_argument(argv[index], &options)) {
            (void)fprintf(stderr, "d3d11_stages: unknown argument: %s\n", argv[index]);
            return 2;
        }
    }
    struct pp_test_run run = {"stages", 0U, false};
    pp_test_line(&run, "stages: an %s build", PP_TEST_ARCHITECTURE);
    static struct stages stages;
    stages.run = &run;
    stages.warp = options.warp;
    stages.wrong_value = options.wrong_value;
    stages.survive = options.survive;
    stages.pass_only = options.pass_only;
    stages.gaps = options.gaps;
    stages.row = "shared";
    if (pp_quads_create_device(&run, &stages.gpu, options.warp, 0U)) {
        const unsigned level = (unsigned)stages.gpu.level;
        pp_test_line(&run, "info: feature level %u_%u", level >> 12U, (level >> 8U) & 0xFU);
        if (create_shared(&stages)) {
            run_rows(&stages, &options);
        } else {
            (void)pp_test_check(&run, false, "the shaders and resources of all rows");
        }
        release_shared(&stages);
    }
    pp_quads_release_device(&stages.gpu);
    return pp_test_finish(&run, 0);
}
