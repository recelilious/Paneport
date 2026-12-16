// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// smoke.exe: the smoke program of the runtime's L6 stage (S6.0.1). In one run it uses the four
// parts that a small 2D game needs: it shows one borderless window over the primary monitor with
// a rotating Direct3D 11 triangle, plays a 440 Hz tone through WASAPI, reads gamepad slot 0
// through XInput, and prints the memory that Windows reports. The left stick changes how fast the
// triangle turns, and the A button changes its color. The arguments:
//
//   --seconds N        ends after N seconds, from 1 to 3600; the default is 60
//   --tone-seconds N   plays the tone for exactly N seconds, from 1 to 3600, which is N times the
//                      mix format's rate in frames, and then stops the stream. Without it, the tone
//                      plays until the program ends.
//   --hold             keeps the last frame, with the swap chain, until the harness made the file
//                      C:\paneport-tests\read, which says that it read the layer, and for a minute
//                      at most; before that it draws one last frame, reads it back and checks
//                      it, and it holds nothing when the window got WM_CLOSE or a frame failed
//
// Two more options are temporary options of the S6.0.1 image experiment, which leave with it:
//
//   --ps-constants M   M is one of the modes below. The program then uses a legacy shader pair,
//                      whose vertex shader returns only the position. In "shared", "separate",
//                      "null", "initial", "dynamic" and "slot1" the pixel shader reads its color
//                      from a constant buffer. "shared" binds the vertex stage's buffer to pixel
//                      slot 0; "separate" binds a second buffer, which gets the same constants
//                      by UpdateSubresource, to the pixel stage alone; "null" binds nothing to
//                      the pixel stage; "initial" binds an immutable buffer that holds the color
//                      of the held frame; "dynamic" binds a dynamic buffer that Map fills every
//                      frame; "slot1" reads the buffer at b1 and binds the vertex stage's buffer
//                      to pixel slot 1. "texture" returns a texel of a 1x1 texture and reads no
//                      constant buffer, and "fixed-vs" has a vertex shader that reads none.
//                      "decode" and "decode-control" bind immutable sentinel buffers to both
//                      stages and print the center's color as a readout of what each stage read;
//                      "decode-control" binds none to the pixel stage. "vertex-id" and
//                      "vertex-id-control" are that pair again, with a vertex shader that takes
//                      SV_VertexID and has no input layout and no vertex buffer. "vertex-fetch" and
//                      "vertex-fetch-control" take the position from SV_VertexID and the color
//                      from a vertex buffer. "fetch-signed", "fetch-two-slots",
//                      "fetch-three-slots", "fetch-five-slots" and "fetch-after-draw" are variants
//                      of that fetch that change the size and the place of the draw's argument
//                      tables. Every mode also prints a "smoke: scan:" line, a scan of the whole
//                      last frame.
//   --malloc-alignment prints the alignment of malloc(0x400000) on the standard output and exits
//                      with 0 before any window or device is made. "fetch-five-distinct" and
//                      "fetch-two-draws-alpha" are two more modes of --ps-constants.
//   --no-readback      with --hold, draws and presents the last frame without the read-back, so
//                      that no CPU-GPU sync comes before its Present
//
// An unknown or malformed argument prints one line on the standard error and exits with 2.
//
// The program ends its frame loop when the file C:\paneport-tests\input-done exists, which the
// harness makes once it has read what it waited for, when --seconds have passed, or when the
// window gets WM_CLOSE.
//
// The order of the main thread: the greeting, the memory report, the window, the device and the
// swap chain, the XInput library, the first frame, the tone, "input: ready", the frames, the hold,
// the end of the tone, the release of everything and the result line. The tone starts after the
// first frame, because the shader compilation is slow on some hosts and the tone must not wait
// for it with an open stream. From "input: ready" to the end of the frames, the program prints
// only the transcript of the gamepad, which every line starts with "input: ". The tone's thread
// never prints: it stores what it did, and the main thread prints it after the frames.
//
// The transcript of slot 0 has the lines of input.c and, after a changed state, what the program
// made of it: the spin level, from the left stick's x value, and the color, from the A button.
// The triangle turns by 90 + 90 * level degrees per second, counterclockwise when positive, from
// -2 to 2, so it turns at 90 degrees per second before any input.
//
// Geometry. As in d3d11_triangle.c, the triangle is equilateral in pixels, with the center of the
// window as its centroid and a circumradius of 45% of the window's shorter side, so that the
// center pixel is inside it at every angle and no corner point of the window is ever covered.

#include <math.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define COBJMACROS
#include <windows.h>

#include <d3d11.h>
#include <d3dcompiler.h>
#include <dxgi.h>

// The GUIDs of the headers that follow are defined in this file. The headers of Direct3D come
// before it, because dxguid holds their GUIDs.
#include <initguid.h>

#include <audioclient.h>
#include <mmdeviceapi.h>
#include <mmreg.h>

#include "memory_check.h"
#include "test_output.h"

// The clear color, in 8-bit RGB. The clear call gets it as exact UNORM values.
#define CLEAR_RED 20
#define CLEAR_GREEN 40
#define CLEAR_BLUE 90

// The colors of the triangle, in 8-bit RGB, and the one it starts with. The A button moves to the
// next one, and after the last to the first.
#define PALETTE_SIZE 4U
static const unsigned palette[PALETTE_SIZE][3] = {
    {230U, 120U, 20U},
    {40U, 200U, 90U},
    {70U, 110U, 240U},
    {240U, 220U, 60U},
};

#define DEFAULT_SECONDS 60U
#define MAX_SECONDS 3600U

// How the left stick's x value, from -32768 to 32767, gives the spin level, and the level the
// rate: the rate is SPIN_BASE + (SPIN_STEP * level) degrees per second.
#define STICK_FAST 24576
#define STICK_SLOW 8192
#define SPIN_BASE 90
#define SPIN_STEP 90
#define RADIANS_PER_DEGREE 0.017453292519943295

// The gamepad slot that the program reads, and the bit of the A button.
#define PAD_SLOT 0U
#define BUTTON_A 0x1000U

// The circumradius of the triangle as a share of the window's shorter side, and the swap chain's
// buffers.
#define TRIANGLE_RADIUS_SHARE 0.45F
#define BUFFER_COUNT 2U

// How long --hold waits for the harness, and the pause between two looks.
#define HOLD_MILLISECONDS 60000U
#define HOLD_STEP_MILLISECONDS 20U

#define TONE_HZ 440.0
#define TONE_AMPLITUDE 0.25
#define TWO_PI 6.283185307179586

// The buffer that the stream asks for, in units of 100 ns: 100 ms.
#define TONE_BUFFER_DURATION 1000000

// How long a timed tone may take beyond its own length, the wait of the tone's thread for the
// stream's event, the pause after the stream is empty, in which the device plays what it took
// last, the pause between two looks at the stream's padding, and how long the main thread waits
// for the thread after it asked it to stop.
#define EXTRA_MILLISECONDS 120000U
#define EVENT_MILLISECONDS 100U
#define TAIL_MILLISECONDS 100U
#define POLL_MILLISECONDS 5U
#define JOIN_MILLISECONDS 5000U

// Temporary (S6.0.1 image experiment): the shaders used with --ps-constants. The vertex shader
// returns only the position. In this one the pixel shader reads the color of cb0.
static const char legacy_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "float4 vs_main(float2 local : POSITION) : SV_POSITION {\n"
    "    float2 turned = float2(transform.z * local.x - transform.w * local.y,\n"
    "                           transform.w * local.x + transform.z * local.y);\n"
    "    return float4(turned * transform.xy, 0.0, 1.0);\n"
    "}\n"
    "float4 ps_main(float4 position : SV_POSITION) : SV_TARGET {\n"
    "    return color;\n"
    "}\n";

// Temporary: as above, but the pixel shader reads the color from a second constant buffer, at b1.
static const char slot1_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "cbuffer Pixel : register(b1) { float4 pixel_transform; float4 pixel_color; };\n"
    "float4 vs_main(float2 local : POSITION) : SV_POSITION {\n"
    "    float2 turned = float2(transform.z * local.x - transform.w * local.y,\n"
    "                           transform.w * local.x + transform.z * local.y);\n"
    "    return float4(turned * transform.xy, 0.0, 1.0);\n"
    "}\n"
    "float4 ps_main(float4 position : SV_POSITION) : SV_TARGET {\n"
    "    return pixel_color;\n"
    "}\n";

// Temporary: as above, but the pixel shader reads a texel of a texture and no constant buffer.
static const char texture_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "Texture2D<float4> pixel_texture : register(t0);\n"
    "float4 vs_main(float2 local : POSITION) : SV_POSITION {\n"
    "    float2 turned = float2(transform.z * local.x - transform.w * local.y,\n"
    "                           transform.w * local.x + transform.z * local.y);\n"
    "    return float4(turned * transform.xy, 0.0, 1.0);\n"
    "}\n"
    "float4 ps_main(float4 position : SV_POSITION) : SV_TARGET {\n"
    "    return pixel_texture.Load(int3(0, 0, 0));\n"
    "}\n";

// Temporary: as the legacy pair, but the vertex shader reads no constant buffer and does not turn
// the triangle. It still has the POSITION input, because the input layout is made from its code.
static const char fixed_vs_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "float4 vs_main(float2 local : POSITION) : SV_POSITION {\n"
    "    return float4(local * 0.5, 0.0, 1.0);\n"
    "}\n"
    "float4 ps_main(float4 position : SV_POSITION) : SV_TARGET {\n"
    "    return color;\n"
    "}\n";

// Temporary: the decode pair of --ps-constants decode and decode-control. The vertex shader ignores
// the transform and passes the color of its cb0 on, and the pixel shader returns the red and green
// of that color, so that the center pixel tells what the vertex stage read. The blue comes from
// the pixel stage's own read of cb0 ("decode") or is the constant 0.6 ("decode-control").
// The readout key. If everything reads correctly, the center is 204 102 153.
//   R and G are what the vertex shader read as color.rg: 204 102 is its own buffer, 0 128 is the
//   vertex buffer, 77 77 is the pixel stage's buffer, and 0 0 is zeros.
//   B is what the pixel shader read as color.b: 153 is its own buffer, 51 is the vertex stage's
//   buffer, 64 is the vertex buffer, and 0 is zeros. In decode-control, B is the constant 153.
static const char decode_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(float2 local : POSITION) {\n"
    "    vs_output output;\n"
    "    output.position = float4(local * 0.5, 0.0, 1.0);\n"
    "    output.color = color;\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return float4(input.color.r, input.color.g, color.b, 1.0);\n"
    "}\n";

// Temporary: as the decode pair, but the pixel shader reads no constant buffer.
static const char decode_control_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(float2 local : POSITION) {\n"
    "    vs_output output;\n"
    "    output.position = float4(local * 0.5, 0.0, 1.0);\n"
    "    output.color = color;\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return float4(input.color.r, input.color.g, 0.6, 1.0);\n"
    "}\n";

// Temporary: the vertex-id pair of --ps-constants vertex-id and vertex-id-control. As the decode
// pair, but the vertex shader takes its position from SV_VertexID, so that the draw has no input
// layout and no vertex buffer. If everything reads correctly, the center is 204 102 153 here too,
// and there is no vertex buffer for the vertex shader to misread. The triangle is the same.
static const char vertex_id_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(uint id : SV_VertexID) {\n"
    "    vs_output output;\n"
    "    float2 local = float2(-0.5, -0.5);\n"
    "    if (id == 1) { local = float2(0.5, -0.5); }\n"
    "    if (id == 2) { local = float2(0.0, 0.5); }\n"
    "    output.position = float4(local * 0.5, 0.0, 1.0);\n"
    "    output.color = color;\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return float4(input.color.r, input.color.g, color.b, 1.0);\n"
    "}\n";

// Temporary: as the vertex-id pair, but the pixel shader reads no constant buffer.
static const char vertex_id_control_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(uint id : SV_VertexID) {\n"
    "    vs_output output;\n"
    "    float2 local = float2(-0.5, -0.5);\n"
    "    if (id == 1) { local = float2(0.5, -0.5); }\n"
    "    if (id == 2) { local = float2(0.0, 0.5); }\n"
    "    output.position = float4(local * 0.5, 0.0, 1.0);\n"
    "    output.color = color;\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return float4(input.color.r, input.color.g, 0.6, 1.0);\n"
    "}\n";

// Temporary: the vertex-fetch pair of --ps-constants vertex-fetch and vertex-fetch-control. The
// position comes from SV_VertexID, so that the triangle always shows, and the color comes from the
// vertex buffer, whose every vertex is (0.8, 0.4). The vertex shader still reads cb0, for its
// alpha. The readout key. The center is:
//   204 102 153 when the fetch reads the vertex buffer,
//   0 0 153 when the fetch reads zeros,
//   26 26 when the fetch reads a sentinel constant buffer, whose first floats are 0.1.
// B is 153 when the pixel shader reads its own buffer. In vertex-fetch-control it is the constant
// 153. The triangle is the vertex-id one: 16384 pixels in the box (384, 192)-(638, 319).
static const char vertex_fetch_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(float2 value : POSITION, uint id : SV_VertexID) {\n"
    "    vs_output output;\n"
    "    float2 local = float2(-0.5, -0.5);\n"
    "    if (id == 1) { local = float2(0.5, -0.5); }\n"
    "    if (id == 2) { local = float2(0.0, 0.5); }\n"
    "    output.position = float4(local * 0.5, 0.0, 1.0);\n"
    "    output.color = float4(value.x * color.a, value.y * color.a, 0.0, 1.0);\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return float4(input.color.r, input.color.g, color.b, 1.0);\n"
    "}\n";

// Temporary: as the vertex-fetch pair, but the pixel shader reads no constant buffer.
static const char vertex_fetch_control_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(float2 value : POSITION, uint id : SV_VertexID) {\n"
    "    vs_output output;\n"
    "    float2 local = float2(-0.5, -0.5);\n"
    "    if (id == 1) { local = float2(0.5, -0.5); }\n"
    "    if (id == 2) { local = float2(0.0, 0.5); }\n"
    "    output.position = float4(local * 0.5, 0.0, 1.0);\n"
    "    output.color = float4(value.x * color.a, value.y * color.a, 0.0, 1.0);\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return float4(input.color.r, input.color.g, 0.6, 1.0);\n"
    "}\n";

// Temporary: the shaders of the four fetch variants of --ps-constants. Each draw's argument tables
// have 32-byte alignment, in the order vertex buffers (16 bytes per slot), vertex-stage constant
// buffers and pixel-stage constant buffers (8 bytes per buffer). All four bind the vertex sentinel
// to vertex slot 0, and every vertex buffer slot holds fetch_vertices. The readouts:
//   fetch-signed: the tables are 0-16, 32-40 and 64-72, as in vertex-fetch. The center is
//     230 179 153 when the fetch works, 128 128 153 when it reads zeros, below 128 in a channel
//     when it reads a negative value, and 0 in a channel when it reads NaN.
//   fetch-two-slots: no pixel-stage resource; the tables are 0-32 and 32-40. If everything reads
//     correctly, the center is 204 102 153.
//   fetch-three-slots: the tables are 0-48 and 64-72. The center is 204 102 153 when everything
//     reads correctly. A channel at 0 names the slot that read zeros: red is slot 0, green is slot
//     1 and blue is slot 2.
//   fetch-after-draw: a pre-draw of 3 vertices with its own shaders runs before the usual
//     vertex-fetch draw and fills the triangle in the top-left corner with 204 102 51. The
//     tables of the pre-draw are 0-16 and 32-40, and those of the main draw are 64-80, 96-104
//     and 128-136. The center is 204 102 153 when the main fetch works with its tables moved,
//     and 0 0 153 when it reads zeros. The first pixel of the scan lies in the corner triangle.
static const char fetch_signed_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(float2 value : POSITION, uint id : SV_VertexID) {\n"
    "    vs_output output;\n"
    "    float2 local = float2(-0.5, -0.5);\n"
    "    if (id == 1) { local = float2(0.5, -0.5); }\n"
    "    if (id == 2) { local = float2(0.0, 0.5); }\n"
    "    output.position = float4(local * 0.5, 0.0, 1.0);\n"
    "    output.color = float4(value.x * color.a * 0.5 + 0.5, value.y * color.a * 0.5 + 0.5,\n"
    "                          0.0, 1.0);\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return float4(input.color.r, input.color.g, color.b, 1.0);\n"
    "}\n";

// Temporary: the vertex shader reads POSITION0 from slot 0 and POSITION1 from slot 1. The pixel
// shader reads nothing.
static const char fetch_two_slots_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(float2 a : POSITION0, float2 b : POSITION1, uint id : SV_VertexID) {\n"
    "    vs_output output;\n"
    "    float2 local = float2(-0.5, -0.5);\n"
    "    if (id == 1) { local = float2(0.5, -0.5); }\n"
    "    if (id == 2) { local = float2(0.0, 0.5); }\n"
    "    output.position = float4(local * 0.5, 0.0, 1.0);\n"
    "    output.color = float4(a.x * color.a, b.y * color.a, 0.6, 1.0);\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return input.color;\n"
    "}\n";

// Temporary: as the two-slot shader, with POSITION2 from slot 2 for the blue channel.
static const char fetch_three_slots_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(float2 a : POSITION0, float2 b : POSITION1, float2 c : POSITION2,\n"
    "                  uint id : SV_VertexID) {\n"
    "    vs_output output;\n"
    "    float2 local = float2(-0.5, -0.5);\n"
    "    if (id == 1) { local = float2(0.5, -0.5); }\n"
    "    if (id == 2) { local = float2(0.0, 0.5); }\n"
    "    output.position = float4(local * 0.5, 0.0, 1.0);\n"
    "    output.color = float4(a.x * color.a, b.y * color.a, c.x * 0.75 * color.a, 1.0);\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return input.color;\n"
    "}\n";

// Temporary: the shader of "fetch-five-slots". The vertex shader reads POSITION0 to POSITION4 from
// slots 0 to 4 and no constant buffer, and has no cbuffer declared. The pixel shader reads nothing,
// and no pixel resource is bound or created. By DXMT's allocation, the only per-draw table is the
// 80-byte vertex-buffer table at 0-80. The readout key. The center is:
//   204 102 153 when everything reads correctly,
//   0 102 153 when the first 64 bytes of the table are lost even though nothing was written
//     before,
//   0 0 153 when the whole table is lost.
// The triangle is the vertex-id one, 16384 pixels in the box (384, 192)-(638, 319).
static const char fetch_five_slots_shader_source[] =
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(float2 a : POSITION0, float2 b : POSITION1, float2 c : POSITION2,\n"
    "                  float2 d : POSITION3, float2 e : POSITION4, uint id : SV_VertexID) {\n"
    "    vs_output output;\n"
    "    float2 local = float2(-0.5, -0.5);\n"
    "    if (id == 1) { local = float2(0.5, -0.5); }\n"
    "    if (id == 2) { local = float2(0.0, 0.5); }\n"
    "    output.position = float4(local * 0.5, 0.0, 1.0);\n"
    "    output.color = float4(a.x, e.y, 0.6 + ((b.x + c.x + d.x) * 0.0), 1.0);\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return input.color;\n"
    "}\n";

// Temporary: the pre-draw of "fetch-after-draw". It reads the same POSITION and cb0 as the main
// vertex shader, draws the triangle small in the top-left corner, and its pixel shader reads
// nothing. Its color is 204 102 51.
static const char predraw_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(float2 value : POSITION, uint id : SV_VertexID) {\n"
    "    vs_output output;\n"
    "    float2 local = float2(-0.5, -0.5);\n"
    "    if (id == 1) { local = float2(0.5, -0.5); }\n"
    "    if (id == 2) { local = float2(0.0, 0.5); }\n"
    "    output.position = float4(local * 0.2 + float2(-0.7, 0.7), 0.0, 1.0);\n"
    "    output.color = float4(value.x * color.a, value.y * color.a, 0.2, 1.0);\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return input.color;\n"
    "}\n";

// Temporary: the main shader of "fetch-two-draws-alpha". As the pre-draw, it reads POSITION and
// cb0, and no pixel resource is bound or created. The main draw's cb0 is a second vertex sentinel
// whose alpha is 0.5, and the pre-draw's is the first, whose alpha is 1.0. The center is:
//   102 51 153 when the main draw reads its own cb0, and the corner is 204 102 51,
//   204 102 153 in the center and 102 51 51 in the corner when the two alphas are swapped.
static const char fetch_two_draws_alpha_shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(float2 value : POSITION, uint id : SV_VertexID) {\n"
    "    vs_output output;\n"
    "    float2 local = float2(-0.5, -0.5);\n"
    "    if (id == 1) { local = float2(0.5, -0.5); }\n"
    "    if (id == 2) { local = float2(0.0, 0.5); }\n"
    "    output.position = float4(local * 0.5, 0.0, 1.0);\n"
    "    output.color = float4(value.x * color.a, value.y * color.a, 0.6, 1.0);\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return input.color;\n"
    "}\n";

// The vertex shader turns the corner by the angle (z and w of the transform hold its cosine and
// sine), scales the two axes to NDC and passes the color of the constant buffer on. The pixel
// shader binds no resource and returns that color, as the one of d3d11_triangle.c binds none.
static const char shader_source[] =
    "cbuffer Frame : register(b0) { float4 transform; float4 color; };\n"
    "struct vs_output { float4 position : SV_POSITION; float4 color : COLOR; };\n"
    "vs_output vs_main(float2 local : POSITION) {\n"
    "    float2 turned = float2(transform.z * local.x - transform.w * local.y,\n"
    "                           transform.w * local.x + transform.z * local.y);\n"
    "    vs_output output;\n"
    "    output.position = float4(turned * transform.xy, 0.0, 1.0);\n"
    "    output.color = color;\n"
    "    return output;\n"
    "}\n"
    "float4 ps_main(vs_output input) : SV_TARGET {\n"
    "    return input.color;\n"
    "}\n";

// The unit triangle that the vertex shader turns and scales, clockwise as the front face is.
static const float triangle_vertices[3][2] = {
    {0.0F, 1.0F},
    {0.8660254F, -0.5F},
    {-0.8660254F, -0.5F},
};

// Temporary: the vertex data of the decode modes. The draw takes the first three vertices. The
// fourth never draws; it makes bytes 16 to 31 read as (0.0, 0.5, 0.25, 1.0) when a shader reads the
// vertex buffer as its constant buffer.
static const float decode_vertices[4][2] = {
    {-0.5F, -0.5F},
    {0.5F, -0.5F},
    {0.0F, 0.5F},
    {0.25F, 1.0F},
};

// Temporary: the vertex data of the vertex-fetch modes. Every vertex is (0.8, 0.4), the color that
// the vertex sentinel holds in its red and green. The stride is 8 bytes and the draw takes three.
static const float fetch_vertices[4][2] = {
    {0.8F, 0.4F},
    {0.8F, 0.4F},
    {0.8F, 0.4F},
    {0.8F, 0.4F},
};

// What the shaders read from the constant buffer: the transform and the color.
struct frame_constants {
    float scale_x;
    float scale_y;
    float cosine;
    float sine;
    float red;
    float green;
    float blue;
    float alpha;
};

_Static_assert(sizeof(struct frame_constants) == 32U, "the constant buffer has two float4");

// XInput's types, declared here with the layout of the SDK's xinput.h, because that header is not
// part of every toolchain, as input.c does. Only XInputGetState is used.
struct xinput_gamepad {
    WORD buttons;
    BYTE left_trigger;
    BYTE right_trigger;
    SHORT left_x;
    SHORT left_y;
    SHORT right_x;
    SHORT right_y;
};

_Static_assert(sizeof(struct xinput_gamepad) == 12U, "XINPUT_GAMEPAD has 12 bytes");

struct xinput_state {
    DWORD packet;
    struct xinput_gamepad gamepad;
};

typedef DWORD(WINAPI *xinput_get_state_function)(DWORD slot, struct xinput_state *state);

enum sample_kind { SAMPLE_OTHER, SAMPLE_FLOAT32, SAMPLE_INT16 };

static const GUID k_float_subtype = {
    0x00000003,
    0x0000,
    0x0010,
    {0x80, 0x00, 0x00, 0xaa, 0x00, 0x38, 0x9b, 0x71},
};

// Temporary: the vertex data of slot 4 of "fetch-five-distinct". Every vertex is (0.2, 0.6).
static const float fetch_vertices_alt[4][2] = {
    {0.2F, 0.6F},
    {0.2F, 0.6F},
    {0.2F, 0.6F},
    {0.2F, 0.6F},
};

// Temporary (S6.0.1 image experiment): what --ps-constants gives the pixel stage.
enum ps_constants {
    PS_CONSTANTS_OFF,
    PS_CONSTANTS_SHARED,
    PS_CONSTANTS_SEPARATE,
    PS_CONSTANTS_NULL,
    PS_CONSTANTS_INITIAL,
    PS_CONSTANTS_DYNAMIC,
    PS_CONSTANTS_SLOT1,
    PS_CONSTANTS_TEXTURE,
    PS_CONSTANTS_FIXED_VS,
    PS_CONSTANTS_DECODE,
    PS_CONSTANTS_DECODE_CONTROL,
    PS_CONSTANTS_VERTEX_ID,
    PS_CONSTANTS_VERTEX_ID_CONTROL,
    PS_CONSTANTS_VERTEX_FETCH,
    PS_CONSTANTS_VERTEX_FETCH_CONTROL,
    PS_CONSTANTS_FETCH_SIGNED,
    PS_CONSTANTS_FETCH_TWO_SLOTS,
    PS_CONSTANTS_FETCH_THREE_SLOTS,
    PS_CONSTANTS_FETCH_AFTER_DRAW,
    PS_CONSTANTS_FETCH_FIVE_SLOTS,
    PS_CONSTANTS_FETCH_FIVE_DISTINCT,
    PS_CONSTANTS_FETCH_TWO_DRAWS_ALPHA,
};

// The color of the held frame, which is the palette entry that the A press of the input script
// chooses.
#define HELD_COLOR_INDEX 1U

struct options {
    unsigned seconds;
    unsigned tone_seconds;
    bool hold;
    // Temporary (S6.0.1 image experiment).
    bool no_readback;
    enum ps_constants ps_constants;
    bool malloc_alignment;
};

// Everything the program holds apart from the tone, so that one function releases it all. The
// window procedure reaches the struct through the window's user data.
struct app {
    struct pp_test_run *run;
    const struct options *options;
    HWND window;
    bool closed;
    unsigned width;
    unsigned height;
    LONGLONG frequency;
    ID3D11Device *device;
    ID3D11DeviceContext *context;
    IDXGISwapChain *swap_chain;
    ID3D11RenderTargetView *target;
    ID3D11VertexShader *vertex_shader;
    ID3D11PixelShader *pixel_shader;
    // Temporary: the pre-draw's shaders of --ps-constants fetch-after-draw.
    ID3D11VertexShader *predraw_vertex_shader;
    ID3D11PixelShader *predraw_pixel_shader;
    ID3D11InputLayout *input_layout;
    ID3D11Buffer *vertex_buffer;
    ID3D11Buffer *constants;
    // Temporary (S6.0.1 image experiment): the pixel stage's own buffer of --ps-constants
    // separate, initial and dynamic, and the texture and its view of --ps-constants texture.
    ID3D11Buffer *pixel_constants;
    ID3D11Texture2D *pixel_texture;
    ID3D11ShaderResourceView *pixel_view;
    // Temporary: the immutable sentinel buffers of --ps-constants decode and decode-control.
    ID3D11Buffer *vertex_sentinel;
    // Temporary: the second vertex sentinel of "fetch-two-draws-alpha", with alpha 0.5, and the
    // vertex buffer of slot 4 of "fetch-five-distinct".
    ID3D11Buffer *vertex_sentinel_half;
    ID3D11Buffer *vertex_buffer_alt;
    ID3D11Buffer *pixel_sentinel;
    // The CPU-readable copy of the back buffer; made only with --hold and without --no-readback.
    ID3D11Texture2D *staging;
    ID3D11RasterizerState *rasterizer;
    xinput_get_state_function get_state;
    // What the transcript remembers of slot 0.
    bool pad_connected;
    struct xinput_gamepad pad_last;
    // The spin level, from -2 to 2, the angle of the triangle in radians, and the palette index.
    int spin_level;
    double angle;
    unsigned color_index;
};

// The tone: a render stream of the default endpoint in its mix format, and the thread that feeds
// it. The thread writes the fields under "results" and the main thread reads them after it joined
// the thread; the thread prints nothing.
struct tone {
    IAudioClient *client;
    IAudioRenderClient *renderer;
    WAVEFORMATEX *format;
    HANDLE event;
    HANDLE stop;
    HANDLE thread;
    bool com_ready;
    UINT32 frames;
    // The frames to write, which is UINT64_MAX for a tone that plays until it is stopped, and the
    // tick count after which the thread gives up.
    uint64_t total;
    ULONGLONG deadline;
    // Results.
    uint64_t written;
    const char *failure;
};

// ---- Arguments ------------------------------------------------------------------------------

static bool bad_argument(const char *problem, const char *argument) {
    (void)fprintf(stderr, "smoke: %s: %s\n", problem, argument);
    return false;
}

// The number of seconds that text spells, or 0 when it is none from 1 to MAX_SECONDS.
static unsigned seconds_of(const char *text) {
    char *end = NULL;
    const unsigned long value = strtoul(text, &end, 10);
    if (end == text || *end != '\0' || value < 1UL || value > MAX_SECONDS) {
        return 0U;
    }
    return (unsigned)value;
}

// Reads the number after --seconds or --tone-seconds, at argv[*index], and moves the index past
// it.
static bool read_seconds_option(int argc, char *const *argv, int *index, struct options *options) {
    const char *name = argv[*index];
    if (*index + 1 >= argc) {
        return bad_argument("missing number after", name);
    }
    const unsigned seconds = seconds_of(argv[*index + 1]);
    if (seconds == 0U) {
        return bad_argument("not a number from 1 to 3600", argv[*index + 1]);
    }
    if (strcmp(name, "--seconds") == 0) {
        options->seconds = seconds;
    } else {
        options->tone_seconds = seconds;
    }
    (*index)++;
    return true;
}

// Temporary (S6.0.1 image experiment): the modes that --ps-constants takes.
struct ps_mode_name {
    const char *name;
    enum ps_constants mode;
};

static const struct ps_mode_name ps_mode_names[] = {
    {"shared", PS_CONSTANTS_SHARED},
    {"separate", PS_CONSTANTS_SEPARATE},
    {"null", PS_CONSTANTS_NULL},
    {"initial", PS_CONSTANTS_INITIAL},
    {"dynamic", PS_CONSTANTS_DYNAMIC},
    {"slot1", PS_CONSTANTS_SLOT1},
    {"texture", PS_CONSTANTS_TEXTURE},
    {"fixed-vs", PS_CONSTANTS_FIXED_VS},
    {"decode", PS_CONSTANTS_DECODE},
    {"decode-control", PS_CONSTANTS_DECODE_CONTROL},
    {"vertex-id", PS_CONSTANTS_VERTEX_ID},
    {"vertex-id-control", PS_CONSTANTS_VERTEX_ID_CONTROL},
    {"vertex-fetch", PS_CONSTANTS_VERTEX_FETCH},
    {"vertex-fetch-control", PS_CONSTANTS_VERTEX_FETCH_CONTROL},
    {"fetch-signed", PS_CONSTANTS_FETCH_SIGNED},
    {"fetch-two-slots", PS_CONSTANTS_FETCH_TWO_SLOTS},
    {"fetch-three-slots", PS_CONSTANTS_FETCH_THREE_SLOTS},
    {"fetch-after-draw", PS_CONSTANTS_FETCH_AFTER_DRAW},
    {"fetch-five-slots", PS_CONSTANTS_FETCH_FIVE_SLOTS},
    {"fetch-five-distinct", PS_CONSTANTS_FETCH_FIVE_DISTINCT},
    {"fetch-two-draws-alpha", PS_CONSTANTS_FETCH_TWO_DRAWS_ALPHA},
};

// Temporary (S6.0.1 image experiment): reads the mode after --ps-constants, at argv[*index], and
// moves the index past it.
static bool read_ps_constants_option(int argc, char *const *argv, int *index,
                                     struct options *options) {
    if (*index + 1 >= argc) {
        return bad_argument("missing mode after", argv[*index]);
    }
    const char *mode = argv[*index + 1];
    for (size_t entry = 0U; entry < sizeof ps_mode_names / sizeof ps_mode_names[0]; entry++) {
        if (strcmp(mode, ps_mode_names[entry].name) == 0) {
            options->ps_constants = ps_mode_names[entry].mode;
            (*index)++;
            return true;
        }
    }
    return bad_argument("not a mode of --ps-constants", mode);
}

// Fills the options from the arguments. An unknown or malformed argument prints one line on the
// standard error and gives false; main then exits with 2.
static bool parse_options(int argc, char *const *argv, struct options *options) {
    for (int index = 1; index < argc; index++) {
        const char *argument = argv[index];
        if (strcmp(argument, "--seconds") == 0 || strcmp(argument, "--tone-seconds") == 0) {
            if (!read_seconds_option(argc, argv, &index, options)) {
                return false;
            }
        } else if (strcmp(argument, "--hold") == 0) {
            options->hold = true;
        } else if (strcmp(argument, "--no-readback") == 0) {
            options->no_readback = true;
        } else if (strcmp(argument, "--malloc-alignment") == 0) {
            options->malloc_alignment = true;
        } else if (strcmp(argument, "--ps-constants") == 0) {
            if (!read_ps_constants_option(argc, argv, &index, options)) {
                return false;
            }
        } else {
            return bad_argument("unknown argument", argument);
        }
    }
    return true;
}

// ---- Failures and clean-up ------------------------------------------------------------------

// Names the failed call and its HRESULT on the standard error, and the reason that the device
// was removed, if it was. Counts the failure for the result line.
static void report_failure(struct app *app, const char *call, HRESULT result) {
    (void)fprintf(stderr, "smoke: %s failed, HRESULT 0x%08lX\n", call, (unsigned long)result);
    if (app->device != NULL) {
        const HRESULT reason = ID3D11Device_GetDeviceRemovedReason(app->device);
        if (reason != S_OK) {
            (void)fprintf(stderr, "smoke: GetDeviceRemovedReason gives HRESULT 0x%08lX\n",
                          (unsigned long)reason);
        }
    }
    app->run->failures++;
}

// True when the call succeeded; otherwise reports it.
static bool succeeded(struct app *app, const char *call, HRESULT result) {
    if (FAILED(result)) {
        report_failure(app, call, result);
        return false;
    }
    return true;
}

static void release_object(void *object) {
    if (object != NULL) {
        (void)IUnknown_Release((IUnknown *)object);
    }
}

#define RELEASE(pointer)                                                                           \
    do {                                                                                           \
        release_object(pointer);                                                                   \
        (pointer) = NULL;                                                                          \
    } while (0)

// Releases every object, the views and the resources first and the device and the swap chain
// last, and destroys the window.
static void release_all(struct app *app) {
    if (app->context != NULL) {
        ID3D11DeviceContext_ClearState(app->context);
        ID3D11DeviceContext_Flush(app->context);
    }
    RELEASE(app->rasterizer);
    RELEASE(app->staging);
    RELEASE(app->pixel_sentinel);
    RELEASE(app->vertex_buffer_alt);
    RELEASE(app->vertex_sentinel_half);
    RELEASE(app->vertex_sentinel);
    RELEASE(app->pixel_view);
    RELEASE(app->pixel_texture);
    RELEASE(app->pixel_constants);
    RELEASE(app->constants);
    RELEASE(app->vertex_buffer);
    RELEASE(app->input_layout);
    RELEASE(app->predraw_pixel_shader);
    RELEASE(app->predraw_vertex_shader);
    RELEASE(app->pixel_shader);
    RELEASE(app->vertex_shader);
    RELEASE(app->target);
    RELEASE(app->context);
    RELEASE(app->swap_chain);
    RELEASE(app->device);
    if (app->window != NULL) {
        (void)DestroyWindow(app->window);
        app->window = NULL;
    }
}

// ---- Window ---------------------------------------------------------------------------------

static LRESULT CALLBACK window_procedure(HWND window, UINT message, WPARAM wparam, LPARAM lparam) {
    // NOLINTNEXTLINE(performance-no-int-to-ptr): the window keeps main's pointer as a number.
    struct app *app = (struct app *)GetWindowLongPtrW(window, GWLP_USERDATA);
    switch (message) {
    case WM_CREATE: {
        // NOLINTNEXTLINE(performance-no-int-to-ptr): the message carries the pointer.
        const CREATESTRUCTW *create = (const CREATESTRUCTW *)lparam;
        (void)SetWindowLongPtrW(window, GWLP_USERDATA, (LONG_PTR)create->lpCreateParams);
        return 0;
    }
    case WM_CLOSE:
        if (app != NULL) {
            app->closed = true;
        }
        return 0;
    case WM_ERASEBKGND:
        return 1;
    default:
        return DefWindowProcW(window, message, wparam, lparam);
    }
}

static void pump_messages(void) {
    MSG message;
    while (PeekMessageW(&message, NULL, 0U, 0U, PM_REMOVE) != 0) {
        (void)TranslateMessage(&message);
        (void)DispatchMessageW(&message);
    }
}

// Shows one borderless window over the primary monitor and reads the size of its client area.
static bool create_window(struct app *app) {
    const WNDCLASSW window_class = {
        .lpfnWndProc = window_procedure,
        .hInstance = GetModuleHandleW(NULL),
        .lpszClassName = L"PaneportSmoke",
    };
    if (RegisterClassW(&window_class) == 0) {
        report_failure(app, "RegisterClassW", HRESULT_FROM_WIN32(GetLastError()));
        return false;
    }
    app->window =
        CreateWindowExW(0U, window_class.lpszClassName, L"Paneport smoke test",
                        WS_POPUP | WS_VISIBLE, 0, 0, GetSystemMetrics(SM_CXSCREEN),
                        GetSystemMetrics(SM_CYSCREEN), NULL, NULL, window_class.hInstance, app);
    if (app->window == NULL) {
        report_failure(app, "CreateWindowExW", HRESULT_FROM_WIN32(GetLastError()));
        return false;
    }
    pump_messages();
    RECT area = {0, 0, 0, 0};
    if (GetClientRect(app->window, &area) == 0 || area.right <= 0 || area.bottom <= 0) {
        report_failure(app, "GetClientRect", HRESULT_FROM_WIN32(GetLastError()));
        return false;
    }
    app->width = (unsigned)area.right;
    app->height = (unsigned)area.bottom;
    return true;
}

// ---- Direct3D -------------------------------------------------------------------------------

// Creates the device at feature level 11_0 and the flip-model swap chain, and checks the level.
static bool create_device(struct app *app) {
    const D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_0};
    D3D_FEATURE_LEVEL achieved = D3D_FEATURE_LEVEL_11_0;
    const DXGI_SWAP_CHAIN_DESC description = {
        .BufferDesc =
            {
                .Width = app->width,
                .Height = app->height,
                .Format = DXGI_FORMAT_B8G8R8A8_UNORM,
            },
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT,
        .BufferCount = BUFFER_COUNT,
        .OutputWindow = app->window,
        .Windowed = TRUE,
        .SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD,
    };
    if (!succeeded(app, "D3D11CreateDeviceAndSwapChain",
                   D3D11CreateDeviceAndSwapChain(
                       NULL, D3D_DRIVER_TYPE_HARDWARE, NULL, 0U, levels, 1U, D3D11_SDK_VERSION,
                       &description, &app->swap_chain, &app->device, &achieved, &app->context))) {
        return false;
    }
    return pp_test_check(app->run, achieved == D3D_FEATURE_LEVEL_11_0,
                         "the device has feature level 11_0");
}

static bool create_target(struct app *app) {
    ID3D11Texture2D *back_buffer = NULL;
    if (!succeeded(app, "IDXGISwapChain::GetBuffer",
                   IDXGISwapChain_GetBuffer(app->swap_chain, 0U, &IID_ID3D11Texture2D,
                                            (void **)&back_buffer))) {
        return false;
    }
    const bool created =
        succeeded(app, "ID3D11Device::CreateRenderTargetView",
                  ID3D11Device_CreateRenderTargetView(app->device, (ID3D11Resource *)back_buffer,
                                                      NULL, &app->target));
    RELEASE(back_buffer);
    return created;
}

// The shader source of the run: the legacy pair, or a variant of it, with --ps-constants
// (temporary, S6.0.1 image experiment), and the program's own otherwise.
static const char *shader_text(const struct app *app) {
    switch (app->options->ps_constants) {
    case PS_CONSTANTS_OFF:
        return shader_source;
    case PS_CONSTANTS_SLOT1:
        return slot1_shader_source;
    case PS_CONSTANTS_TEXTURE:
        return texture_shader_source;
    case PS_CONSTANTS_FIXED_VS:
        return fixed_vs_shader_source;
    case PS_CONSTANTS_DECODE:
        return decode_shader_source;
    case PS_CONSTANTS_DECODE_CONTROL:
        return decode_control_shader_source;
    case PS_CONSTANTS_VERTEX_ID:
        return vertex_id_shader_source;
    case PS_CONSTANTS_VERTEX_ID_CONTROL:
        return vertex_id_control_shader_source;
    case PS_CONSTANTS_VERTEX_FETCH:
    case PS_CONSTANTS_FETCH_AFTER_DRAW:
        return vertex_fetch_shader_source;
    case PS_CONSTANTS_VERTEX_FETCH_CONTROL:
        return vertex_fetch_control_shader_source;
    case PS_CONSTANTS_FETCH_SIGNED:
        return fetch_signed_shader_source;
    case PS_CONSTANTS_FETCH_TWO_SLOTS:
        return fetch_two_slots_shader_source;
    case PS_CONSTANTS_FETCH_THREE_SLOTS:
        return fetch_three_slots_shader_source;
    case PS_CONSTANTS_FETCH_FIVE_SLOTS:
    case PS_CONSTANTS_FETCH_FIVE_DISTINCT:
        return fetch_five_slots_shader_source;
    case PS_CONSTANTS_FETCH_TWO_DRAWS_ALPHA:
        return fetch_two_draws_alpha_shader_source;
    default:
        return legacy_shader_source;
    }
}

// Compiles one entry point of the shader source. A compiler message goes to the standard error.
static bool compile_shader(struct app *app, const char *source, const char *entry,
                           const char *target, ID3D10Blob **code) {
    ID3D10Blob *messages = NULL;
    const HRESULT result = D3DCompile(source, strlen(source), NULL, NULL, NULL, entry, target,
                                      D3DCOMPILE_ENABLE_STRICTNESS, 0U, code, &messages);
    if (messages != NULL) {
        (void)fprintf(stderr, "%.*s\n", (int)ID3D10Blob_GetBufferSize(messages),
                      (const char *)ID3D10Blob_GetBufferPointer(messages));
        RELEASE(messages);
    }
    return succeeded(app, "D3DCompile", result);
}

// Temporary: true for the two vertex-id modes, which draw with no input layout and no vertex
// buffer.
static bool is_vertex_id_mode(enum ps_constants mode) {
    if (mode == PS_CONSTANTS_VERTEX_ID) {
        return true;
    }
    return mode == PS_CONSTANTS_VERTEX_ID_CONTROL;
}

// Temporary: true for the two modes that read five vertex buffer slots and no constant buffer.
static bool is_five_slot_mode(enum ps_constants mode) {
    if (mode == PS_CONSTANTS_FETCH_FIVE_SLOTS) {
        return true;
    }
    return mode == PS_CONSTANTS_FETCH_FIVE_DISTINCT;
}

// Temporary: true for the two modes that draw a pre-draw first.
static bool has_predraw(enum ps_constants mode) {
    if (mode == PS_CONSTANTS_FETCH_AFTER_DRAW) {
        return true;
    }
    return mode == PS_CONSTANTS_FETCH_TWO_DRAWS_ALPHA;
}

// Temporary: how many vertex buffer slots the mode's vertex shader reads, one POSITION each.
static UINT input_slot_count(enum ps_constants mode) {
    if (mode == PS_CONSTANTS_FETCH_TWO_SLOTS) {
        return 2U;
    }
    if (mode == PS_CONSTANTS_FETCH_THREE_SLOTS) {
        return 3U;
    }
    if (is_five_slot_mode(mode)) {
        return 5U;
    }
    return 1U;
}

// The input layout of the vertex shader's POSITION input. The vertex-id modes have none, because
// their vertex shader has no such input. The multi-slot modes have POSITION0 to POSITION4, from
// slots 0 to 4.
static bool create_input_layout(struct app *app, ID3D10Blob *vertex_code) {
    if (is_vertex_id_mode(app->options->ps_constants)) {
        return true;
    }
    const D3D11_INPUT_ELEMENT_DESC elements[] = {
        {"POSITION", 0U, DXGI_FORMAT_R32G32_FLOAT, 0U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {"POSITION", 1U, DXGI_FORMAT_R32G32_FLOAT, 1U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {"POSITION", 2U, DXGI_FORMAT_R32G32_FLOAT, 2U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {"POSITION", 3U, DXGI_FORMAT_R32G32_FLOAT, 3U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
        {"POSITION", 4U, DXGI_FORMAT_R32G32_FLOAT, 4U, 0U, D3D11_INPUT_PER_VERTEX_DATA, 0U},
    };
    return succeeded(app, "ID3D11Device::CreateInputLayout",
                     ID3D11Device_CreateInputLayout(
                         app->device, elements, input_slot_count(app->options->ps_constants),
                         ID3D10Blob_GetBufferPointer(vertex_code),
                         ID3D10Blob_GetBufferSize(vertex_code), &app->input_layout));
}

// Temporary: makes the pre-draw's two shaders for --ps-constants fetch-after-draw. The other modes
// have none.
static bool create_predraw_shaders(struct app *app) {
    if (!has_predraw(app->options->ps_constants)) {
        return true;
    }
    ID3D10Blob *vertex_code = NULL;
    ID3D10Blob *pixel_code = NULL;
    bool created = compile_shader(app, predraw_shader_source, "vs_main", "vs_4_0", &vertex_code);
    if (created) {
        created = compile_shader(app, predraw_shader_source, "ps_main", "ps_4_0", &pixel_code);
    }
    if (created) {
        created = succeeded(
            app, "ID3D11Device::CreateVertexShader (pre-draw)",
            ID3D11Device_CreateVertexShader(app->device, ID3D10Blob_GetBufferPointer(vertex_code),
                                            ID3D10Blob_GetBufferSize(vertex_code), NULL,
                                            &app->predraw_vertex_shader));
    }
    if (created) {
        created = succeeded(app, "ID3D11Device::CreatePixelShader (pre-draw)",
                            ID3D11Device_CreatePixelShader(app->device,
                                                           ID3D10Blob_GetBufferPointer(pixel_code),
                                                           ID3D10Blob_GetBufferSize(pixel_code),
                                                           NULL, &app->predraw_pixel_shader));
    }
    RELEASE(pixel_code);
    RELEASE(vertex_code);
    return created;
}

// Creates both shaders and the input layout, which needs the bytecode of the vertex shader.
static bool create_shaders(struct app *app) {
    ID3D10Blob *vertex_code = NULL;
    ID3D10Blob *pixel_code = NULL;
    const char *source = shader_text(app);
    bool created = compile_shader(app, source, "vs_main", "vs_4_0", &vertex_code);
    if (created) {
        created = compile_shader(app, source, "ps_main", "ps_4_0", &pixel_code);
    }
    if (created) {
        created = succeeded(app, "ID3D11Device::CreateVertexShader",
                            ID3D11Device_CreateVertexShader(
                                app->device, ID3D10Blob_GetBufferPointer(vertex_code),
                                ID3D10Blob_GetBufferSize(vertex_code), NULL, &app->vertex_shader));
    }
    if (created) {
        created = succeeded(app, "ID3D11Device::CreatePixelShader",
                            ID3D11Device_CreatePixelShader(
                                app->device, ID3D10Blob_GetBufferPointer(pixel_code),
                                ID3D10Blob_GetBufferSize(pixel_code), NULL, &app->pixel_shader));
    }
    if (created) {
        created = create_input_layout(app, vertex_code);
    }
    if (created) {
        created = create_predraw_shaders(app);
    }
    RELEASE(pixel_code);
    RELEASE(vertex_code);
    return created;
}

// Makes one constant buffer of the frame's constants.
static bool create_constant_buffer(struct app *app, const char *call, ID3D11Buffer **buffer) {
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = sizeof(struct frame_constants),
        .Usage = D3D11_USAGE_DEFAULT,
        .BindFlags = D3D11_BIND_CONSTANT_BUFFER,
    };
    return succeeded(app, call, ID3D11Device_CreateBuffer(app->device, &description, NULL, buffer));
}

// Temporary (S6.0.1 image experiment): an immutable constant buffer that holds the color of the
// held frame, for --ps-constants initial.
static bool create_initial_constants(struct app *app) {
    const unsigned *color = palette[HELD_COLOR_INDEX];
    const struct frame_constants initial = {
        .red = (float)color[0] / 255.0F,
        .green = (float)color[1] / 255.0F,
        .blue = (float)color[2] / 255.0F,
        .alpha = 1.0F,
    };
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = sizeof(struct frame_constants),
        .Usage = D3D11_USAGE_IMMUTABLE,
        .BindFlags = D3D11_BIND_CONSTANT_BUFFER,
    };
    const D3D11_SUBRESOURCE_DATA data = {.pSysMem = &initial};
    return succeeded(
        app, "ID3D11Device::CreateBuffer (initial pixel constants)",
        ID3D11Device_CreateBuffer(app->device, &description, &data, &app->pixel_constants));
}

// Temporary (S6.0.1 image experiment): a dynamic constant buffer, for --ps-constants dynamic.
static bool create_dynamic_constants(struct app *app) {
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = sizeof(struct frame_constants),
        .Usage = D3D11_USAGE_DYNAMIC,
        .BindFlags = D3D11_BIND_CONSTANT_BUFFER,
        .CPUAccessFlags = D3D11_CPU_ACCESS_WRITE,
    };
    return succeeded(
        app, "ID3D11Device::CreateBuffer (dynamic pixel constants)",
        ID3D11Device_CreateBuffer(app->device, &description, NULL, &app->pixel_constants));
}

// Temporary (S6.0.1 image experiment): the 1x1 texture of --ps-constants texture, whose one texel
// is the color of the held frame, and its view.
static bool create_pixel_texture(struct app *app) {
    static const uint8_t texel[4] = {40U, 200U, 90U, 255U};
    const D3D11_TEXTURE2D_DESC description = {
        .Width = 1U,
        .Height = 1U,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_R8G8B8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_IMMUTABLE,
        .BindFlags = D3D11_BIND_SHADER_RESOURCE,
    };
    const D3D11_SUBRESOURCE_DATA data = {.pSysMem = texel, .SysMemPitch = sizeof texel};
    if (!succeeded(
            app, "ID3D11Device::CreateTexture2D (pixel texture)",
            ID3D11Device_CreateTexture2D(app->device, &description, &data, &app->pixel_texture))) {
        return false;
    }
    return succeeded(app, "ID3D11Device::CreateShaderResourceView (pixel texture)",
                     ID3D11Device_CreateShaderResourceView(app->device,
                                                           (ID3D11Resource *)app->pixel_texture,
                                                           NULL, &app->pixel_view));
}

// Temporary: one immutable constant buffer that holds the given constants.
static bool create_sentinel_buffer(struct app *app, const char *call,
                                   const struct frame_constants *values, ID3D11Buffer **buffer) {
    const D3D11_BUFFER_DESC description = {
        .ByteWidth = sizeof(struct frame_constants),
        .Usage = D3D11_USAGE_IMMUTABLE,
        .BindFlags = D3D11_BIND_CONSTANT_BUFFER,
    };
    const D3D11_SUBRESOURCE_DATA data = {.pSysMem = values};
    return succeeded(app, call,
                     ID3D11Device_CreateBuffer(app->device, &description, &data, buffer));
}

// Temporary: true for the modes that bind the pixel sentinel: "decode", "vertex-id",
// "vertex-fetch", "fetch-signed" and "fetch-after-draw".
static bool has_pixel_sentinel(enum ps_constants mode) {
    if (mode == PS_CONSTANTS_DECODE) {
        return true;
    }
    if (mode == PS_CONSTANTS_VERTEX_FETCH) {
        return true;
    }
    if (mode == PS_CONSTANTS_FETCH_SIGNED) {
        return true;
    }
    if (mode == PS_CONSTANTS_FETCH_AFTER_DRAW) {
        return true;
    }
    return mode == PS_CONSTANTS_VERTEX_ID;
}

// Temporary: the sentinel buffers of the decode, vertex-id and vertex-fetch modes. The vertex
// sentinel is made in every mode, and the pixel sentinel in "decode", "vertex-id" and
// "vertex-fetch" only.
static bool create_decode_resources(struct app *app) {
    static const struct frame_constants vertex_values = {
        .scale_x = 0.1F,
        .scale_y = 0.1F,
        .cosine = 0.1F,
        .sine = 0.1F,
        .red = 0.8F,
        .green = 0.4F,
        .blue = 0.2F,
        .alpha = 1.0F,
    };
    static const struct frame_constants pixel_values = {
        .scale_x = 0.1F,
        .scale_y = 0.1F,
        .cosine = 0.1F,
        .sine = 0.1F,
        .red = 0.3F,
        .green = 0.3F,
        .blue = 0.6F,
        .alpha = 1.0F,
    };
    if (!create_sentinel_buffer(app, "ID3D11Device::CreateBuffer (vertex sentinel)", &vertex_values,
                                &app->vertex_sentinel)) {
        return false;
    }
    if (app->options->ps_constants == PS_CONSTANTS_FETCH_TWO_DRAWS_ALPHA) {
        struct frame_constants half_values = vertex_values;
        half_values.alpha = 0.5F;
        return create_sentinel_buffer(app, "ID3D11Device::CreateBuffer (second vertex sentinel)",
                                      &half_values, &app->vertex_sentinel_half);
    }
    if (has_pixel_sentinel(app->options->ps_constants)) {
        return create_sentinel_buffer(app, "ID3D11Device::CreateBuffer (pixel sentinel)",
                                      &pixel_values, &app->pixel_sentinel);
    }
    return true;
}

// Temporary: true for the two decode modes.
static bool is_decode_mode(enum ps_constants mode) {
    if (mode == PS_CONSTANTS_DECODE) {
        return true;
    }
    return mode == PS_CONSTANTS_DECODE_CONTROL;
}

// Temporary: true for the two vertex-fetch modes and the four fetch variants. They keep the input
// layout and the vertex buffer, and take the vertex data from fetch_vertices.
static bool is_vertex_fetch_mode(enum ps_constants mode) {
    if (mode == PS_CONSTANTS_VERTEX_FETCH) {
        return true;
    }
    if (mode == PS_CONSTANTS_FETCH_SIGNED) {
        return true;
    }
    if (mode == PS_CONSTANTS_FETCH_TWO_SLOTS) {
        return true;
    }
    if (mode == PS_CONSTANTS_FETCH_THREE_SLOTS) {
        return true;
    }
    if (is_five_slot_mode(mode)) {
        return true;
    }
    if (mode == PS_CONSTANTS_FETCH_AFTER_DRAW) {
        return true;
    }
    if (mode == PS_CONSTANTS_FETCH_TWO_DRAWS_ALPHA) {
        return true;
    }
    return mode == PS_CONSTANTS_VERTEX_FETCH_CONTROL;
}

// Temporary (S6.0.1 image experiment): makes the object that the mode of --ps-constants binds to
// the pixel stage, besides the vertex stage's buffer.
static bool create_pixel_resources(struct app *app) {
    switch (app->options->ps_constants) {
    case PS_CONSTANTS_DECODE:
    case PS_CONSTANTS_DECODE_CONTROL:
    case PS_CONSTANTS_VERTEX_ID:
    case PS_CONSTANTS_VERTEX_ID_CONTROL:
    case PS_CONSTANTS_VERTEX_FETCH:
    case PS_CONSTANTS_VERTEX_FETCH_CONTROL:
    case PS_CONSTANTS_FETCH_SIGNED:
    case PS_CONSTANTS_FETCH_TWO_SLOTS:
    case PS_CONSTANTS_FETCH_THREE_SLOTS:
    case PS_CONSTANTS_FETCH_AFTER_DRAW:
    case PS_CONSTANTS_FETCH_TWO_DRAWS_ALPHA:
        return create_decode_resources(app);
    case PS_CONSTANTS_SEPARATE:
        return create_constant_buffer(app, "ID3D11Device::CreateBuffer (pixel constants)",
                                      &app->pixel_constants);
    case PS_CONSTANTS_INITIAL:
        return create_initial_constants(app);
    case PS_CONSTANTS_DYNAMIC:
        return create_dynamic_constants(app);
    case PS_CONSTANTS_TEXTURE:
        return create_pixel_texture(app);
    default:
        return true;
    }
}

// The vertex buffer, the constant buffer and a rasterizer state that culls nothing.
static bool create_geometry(struct app *app) {
    const void *vertices = triangle_vertices;
    UINT vertices_size = (UINT)sizeof triangle_vertices;
    if (is_decode_mode(app->options->ps_constants)) {
        vertices = decode_vertices;
        vertices_size = (UINT)sizeof decode_vertices;
    }
    if (is_vertex_fetch_mode(app->options->ps_constants)) {
        vertices = fetch_vertices;
        vertices_size = (UINT)sizeof fetch_vertices;
    }
    const D3D11_BUFFER_DESC vertex_description = {
        .ByteWidth = vertices_size,
        .Usage = D3D11_USAGE_IMMUTABLE,
        .BindFlags = D3D11_BIND_VERTEX_BUFFER,
    };
    const D3D11_SUBRESOURCE_DATA vertex_data = {.pSysMem = vertices};
    if (!succeeded(app, "ID3D11Device::CreateBuffer (vertices)",
                   ID3D11Device_CreateBuffer(app->device, &vertex_description, &vertex_data,
                                             &app->vertex_buffer))) {
        return false;
    }
    if (app->options->ps_constants == PS_CONSTANTS_FETCH_FIVE_DISTINCT) {
        const D3D11_SUBRESOURCE_DATA alt_data = {.pSysMem = fetch_vertices_alt};
        if (!succeeded(app, "ID3D11Device::CreateBuffer (slot 4 vertices)",
                       ID3D11Device_CreateBuffer(app->device, &vertex_description, &alt_data,
                                                 &app->vertex_buffer_alt))) {
            return false;
        }
    }
    if (!create_constant_buffer(app, "ID3D11Device::CreateBuffer (constants)", &app->constants)) {
        return false;
    }
    if (!create_pixel_resources(app)) {
        return false;
    }
    const D3D11_RASTERIZER_DESC rasterizer_description = {
        .FillMode = D3D11_FILL_SOLID,
        .CullMode = D3D11_CULL_NONE,
        .DepthClipEnable = TRUE,
    };
    return succeeded(
        app, "ID3D11Device::CreateRasterizerState",
        ID3D11Device_CreateRasterizerState(app->device, &rasterizer_description, &app->rasterizer));
}

// The constants of one frame: the size of the triangle on each axis, the angle's cosine and sine,
// and the color of the palette, as the geometry in the file header describes.
static struct frame_constants make_constants(const struct app *app) {
    const float width = (float)app->width;
    const float height = (float)app->height;
    const float shorter = fminf(width, height);
    const float scale = 2.0F * TRIANGLE_RADIUS_SHARE * shorter;
    const unsigned *color = palette[app->color_index];
    return (struct frame_constants){
        .scale_x = scale / width,
        .scale_y = scale / height,
        .cosine = cosf((float)app->angle),
        .sine = sinf((float)app->angle),
        .red = (float)color[0] / 255.0F,
        .green = (float)color[1] / 255.0F,
        .blue = (float)color[2] / 255.0F,
        .alpha = 1.0F,
    };
}

// Temporary (S6.0.1 image experiment): fills the dynamic buffer of --ps-constants dynamic with
// the frame's constants.
static bool update_dynamic_constants(struct app *app, const struct frame_constants *constants) {
    D3D11_MAPPED_SUBRESOURCE mapped = {0};
    if (!succeeded(app, "ID3D11DeviceContext::Map (pixel constants)",
                   ID3D11DeviceContext_Map(app->context, (ID3D11Resource *)app->pixel_constants, 0U,
                                           D3D11_MAP_WRITE_DISCARD, 0U, &mapped))) {
        return false;
    }
    (void)memcpy(mapped.pData, constants, sizeof *constants);
    ID3D11DeviceContext_Unmap(app->context, (ID3D11Resource *)app->pixel_constants, 0U);
    return true;
}

// Temporary (S6.0.1 image experiment): gives the pixel stage what --ps-constants chose: a buffer
// in slot 0, or in slot 1 for "slot1", or the texture's view for "texture". Without the option,
// and for "null", nothing is bound. False when a call failed.
static bool bind_pixel_constants(struct app *app, const struct frame_constants *constants) {
    ID3D11Buffer *buffer = NULL;
    UINT slot = 0U;
    switch (app->options->ps_constants) {
    case PS_CONSTANTS_SHARED:
    case PS_CONSTANTS_FIXED_VS:
        buffer = app->constants;
        break;
    case PS_CONSTANTS_SLOT1:
        buffer = app->constants;
        slot = 1U;
        break;
    case PS_CONSTANTS_SEPARATE:
        ID3D11DeviceContext_UpdateSubresource(app->context, (ID3D11Resource *)app->pixel_constants,
                                              0U, NULL, constants, 0U, 0U);
        buffer = app->pixel_constants;
        break;
    case PS_CONSTANTS_INITIAL:
        buffer = app->pixel_constants;
        break;
    case PS_CONSTANTS_DYNAMIC:
        if (!update_dynamic_constants(app, constants)) {
            return false;
        }
        buffer = app->pixel_constants;
        break;
    case PS_CONSTANTS_TEXTURE:
        ID3D11DeviceContext_PSSetShaderResources(app->context, 0U, 1U, &app->pixel_view);
        return true;
    case PS_CONSTANTS_DECODE:
    case PS_CONSTANTS_VERTEX_ID:
    case PS_CONSTANTS_VERTEX_FETCH:
    case PS_CONSTANTS_FETCH_SIGNED:
    case PS_CONSTANTS_FETCH_AFTER_DRAW:
        ID3D11DeviceContext_VSSetConstantBuffers(app->context, 0U, 1U, &app->vertex_sentinel);
        buffer = app->pixel_sentinel;
        break;
    case PS_CONSTANTS_FETCH_FIVE_SLOTS:
    case PS_CONSTANTS_FETCH_FIVE_DISTINCT:
    case PS_CONSTANTS_FETCH_TWO_DRAWS_ALPHA:
        return true;
    case PS_CONSTANTS_DECODE_CONTROL:
    case PS_CONSTANTS_VERTEX_ID_CONTROL:
    case PS_CONSTANTS_VERTEX_FETCH_CONTROL:
    case PS_CONSTANTS_FETCH_TWO_SLOTS:
    case PS_CONSTANTS_FETCH_THREE_SLOTS:
        ID3D11DeviceContext_VSSetConstantBuffers(app->context, 0U, 1U, &app->vertex_sentinel);
        return true;
    default:
        return true;
    }
    ID3D11DeviceContext_PSSetConstantBuffers(app->context, slot, 1U, &buffer);
    return true;
}

// Binds the input layout, the topology and the vertex buffer. The vertex-id modes bind a NULL input
// layout and no vertex buffer. The multi-slot modes bind the one buffer to each of their slots.
static void bind_input_assembler(struct app *app) {
    const UINT stride = sizeof triangle_vertices[0];
    const UINT offset = 0U;
    ID3D11Buffer *buffers[5] = {
        app->vertex_buffer, app->vertex_buffer, app->vertex_buffer,
        app->vertex_buffer, app->vertex_buffer,
    };
    const UINT strides[5] = {stride, stride, stride, stride, stride};
    const UINT offsets[5] = {offset, offset, offset, offset, offset};
    if (app->options->ps_constants == PS_CONSTANTS_FETCH_FIVE_DISTINCT) {
        buffers[4] = app->vertex_buffer_alt;
    }
    ID3D11DeviceContext *context = app->context;
    ID3D11DeviceContext_IASetPrimitiveTopology(context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    if (is_vertex_id_mode(app->options->ps_constants)) {
        ID3D11DeviceContext_IASetInputLayout(context, NULL);
        return;
    }
    ID3D11DeviceContext_IASetInputLayout(context, app->input_layout);
    ID3D11DeviceContext_IASetVertexBuffers(
        context, 0U, input_slot_count(app->options->ps_constants), buffers, strides, offsets);
}

// Temporary: the pre-draw of --ps-constants fetch-after-draw, with its own shaders and the bindings
// of the mode. The main draw follows it and restores the main shaders.
static bool draw_predraw(struct app *app, const struct frame_constants *constants) {
    ID3D11DeviceContext *context = app->context;
    ID3D11DeviceContext_VSSetShader(context, app->predraw_vertex_shader, NULL, 0U);
    ID3D11DeviceContext_PSSetShader(context, app->predraw_pixel_shader, NULL, 0U);
    if (app->options->ps_constants == PS_CONSTANTS_FETCH_TWO_DRAWS_ALPHA) {
        ID3D11DeviceContext_VSSetConstantBuffers(context, 0U, 1U, &app->vertex_sentinel);
    }
    if (!bind_pixel_constants(app, constants)) {
        return false;
    }
    ID3D11DeviceContext_Draw(context, 3U, 0U);
    return true;
}

// Temporary: binds the main draw's constant buffer to the vertex stage. The five-slot modes bind
// none, and "fetch-two-draws-alpha" binds its second vertex sentinel.
static void bind_main_vertex_constants(struct app *app) {
    const enum ps_constants mode = app->options->ps_constants;
    if (is_five_slot_mode(mode)) {
        return;
    }
    ID3D11Buffer *buffer = app->constants;
    if (mode == PS_CONSTANTS_FETCH_TWO_DRAWS_ALPHA) {
        buffer = app->vertex_sentinel_half;
    }
    ID3D11DeviceContext_VSSetConstantBuffers(app->context, 0U, 1U, &buffer);
}

static bool draw_triangle(struct app *app) {
    const struct frame_constants constants = make_constants(app);
    const D3D11_VIEWPORT viewport = {
        .Width = (float)app->width,
        .Height = (float)app->height,
        .MaxDepth = 1.0F,
    };
    ID3D11DeviceContext *context = app->context;
    ID3D11DeviceContext_UpdateSubresource(context, (ID3D11Resource *)app->constants, 0U, NULL,
                                          &constants, 0U, 0U);
    bind_input_assembler(app);
    ID3D11DeviceContext_RSSetState(context, app->rasterizer);
    ID3D11DeviceContext_RSSetViewports(context, 1U, &viewport);
    if (app->predraw_vertex_shader != NULL) {
        if (!draw_predraw(app, &constants)) {
            return false;
        }
    }
    ID3D11DeviceContext_VSSetShader(context, app->vertex_shader, NULL, 0U);
    bind_main_vertex_constants(app);
    ID3D11DeviceContext_PSSetShader(context, app->pixel_shader, NULL, 0U);
    if (!bind_pixel_constants(app, &constants)) {
        return false;
    }
    ID3D11DeviceContext_Draw(context, 3U, 0U);
    return true;
}

// A texture that the CPU reads, of the size and format of the back buffer.
static bool create_staging(struct app *app) {
    const D3D11_TEXTURE2D_DESC description = {
        .Width = app->width,
        .Height = app->height,
        .MipLevels = 1U,
        .ArraySize = 1U,
        .Format = DXGI_FORMAT_B8G8R8A8_UNORM,
        .SampleDesc = {.Count = 1U, .Quality = 0U},
        .Usage = D3D11_USAGE_STAGING,
        .CPUAccessFlags = D3D11_CPU_ACCESS_READ,
    };
    return succeeded(app, "ID3D11Device::CreateTexture2D (staging)",
                     ID3D11Device_CreateTexture2D(app->device, &description, NULL, &app->staging));
}

// Compares one pixel of the mapped copy, a B8G8R8A8 row after row, with the expected color. The
// alpha byte is not compared, because the window has no alpha.
static bool pixel_matches(const D3D11_MAPPED_SUBRESOURCE *mapped, unsigned x, unsigned y,
                          const unsigned *expected, const char *name) {
    const uint8_t *pixel =
        (const uint8_t *)mapped->pData + ((size_t)y * mapped->RowPitch) + ((size_t)x * 4U);
    if (pixel[2] == expected[0] && pixel[1] == expected[1] && pixel[0] == expected[2]) {
        return true;
    }
    (void)fprintf(stderr, "smoke: last frame: %s pixel (%u, %u) is %u %u %u, not %u %u %u\n", name,
                  x, y, (unsigned)pixel[2], (unsigned)pixel[1], (unsigned)pixel[0], expected[0],
                  expected[1], expected[2]);
    return false;
}

// Checks the center against the triangle's color and the four corners against the clear color.
static bool check_pixels(const struct app *app, const D3D11_MAPPED_SUBRESOURCE *mapped) {
    static const unsigned clear[3] = {CLEAR_RED, CLEAR_GREEN, CLEAR_BLUE};
    const unsigned right = app->width - 1U;
    const unsigned bottom = app->height - 1U;
    bool passed = pixel_matches(mapped, app->width / 2U, app->height / 2U,
                                palette[app->color_index], "center");
    const unsigned corner_x[4] = {0U, right, 0U, right};
    const unsigned corner_y[4] = {0U, 0U, bottom, bottom};
    for (unsigned index = 0U; index < 4U; index++) {
        if (!pixel_matches(mapped, corner_x[index], corner_y[index], clear, "corner")) {
            passed = false;
        }
    }
    return passed;
}

// Temporary: what the full-frame scan of the experiment modes found.
struct frame_scan {
    unsigned count;
    unsigned x0;
    unsigned y0;
    unsigned x1;
    unsigned y1;
    unsigned first_x;
    unsigned first_y;
    unsigned first[3];
    unsigned center[3];
};

// Temporary: the pixel of the mapped copy at (x, y), as B, G, R, A bytes.
static const uint8_t *pixel_at(const D3D11_MAPPED_SUBRESOURCE *mapped, unsigned x, unsigned y) {
    return (const uint8_t *)mapped->pData + ((size_t)y * mapped->RowPitch) + ((size_t)x * 4U);
}

// Temporary: true when the pixel is not the clear color.
static bool differs_from_clear(const uint8_t *pixel) {
    if (pixel[2] != CLEAR_RED) {
        return true;
    }
    if (pixel[1] != CLEAR_GREEN) {
        return true;
    }
    return pixel[0] != CLEAR_BLUE;
}

// Temporary: counts a differing pixel and widens the box. The scan goes row after row, so the first
// differing pixel is the first one counted, and the rows only grow.
static void note_difference(struct frame_scan *scan, const uint8_t *pixel, unsigned x, unsigned y) {
    if (scan->count == 0U) {
        scan->x0 = x;
        scan->y0 = y;
        scan->x1 = x;
        scan->first_x = x;
        scan->first_y = y;
        scan->first[0] = pixel[2];
        scan->first[1] = pixel[1];
        scan->first[2] = pixel[0];
    } else {
        if (x < scan->x0) {
            scan->x0 = x;
        }
        if (x > scan->x1) {
            scan->x1 = x;
        }
    }
    scan->y1 = y;
    scan->count++;
}

// Temporary: scans every pixel of the mapped copy against the clear color.
static struct frame_scan scan_frame(const struct app *app, const D3D11_MAPPED_SUBRESOURCE *mapped) {
    struct frame_scan scan = {0};
    for (unsigned y = 0U; y < app->height; y++) {
        for (unsigned x = 0U; x < app->width; x++) {
            const uint8_t *pixel = pixel_at(mapped, x, y);
            if (differs_from_clear(pixel)) {
                note_difference(&scan, pixel, x, y);
            }
        }
    }
    const uint8_t *center = pixel_at(mapped, app->width / 2U, app->height / 2U);
    scan.center[0] = center[2];
    scan.center[1] = center[1];
    scan.center[2] = center[0];
    return scan;
}

// Temporary: scans the whole frame and prints one line with what it found. It changes no verdict.
static void report_frame_scan(const struct app *app, const D3D11_MAPPED_SUBRESOURCE *mapped) {
    const struct frame_scan scan = scan_frame(app, mapped);
    if (scan.count == 0U) {
        (void)fprintf(stderr,
                      "smoke: scan: no pixel differs from the clear color, center %u %u %u\n",
                      scan.center[0], scan.center[1], scan.center[2]);
        return;
    }
    (void)fprintf(stderr,
                  "smoke: scan: %u pixels differ from the clear color, box (%u, %u)-(%u, %u), "
                  "center %u %u %u, first %u %u %u at (%u, %u)\n",
                  scan.count, scan.x0, scan.y0, scan.x1, scan.y1, scan.center[0], scan.center[1],
                  scan.center[2], scan.first[0], scan.first[1], scan.first[2], scan.first_x,
                  scan.first_y);
}

// Copies the back buffer, as drawn and not yet presented, to the staging texture, and checks it.
// The frame is read before its Present, like the --self-check of d3d11_triangle.c, so that the
// frame that the harness reads is complete. False only when an API call failed; a mismatch fails a
// check.
static bool read_back_last_frame(struct app *app) {
    ID3D11Texture2D *back_buffer = NULL;
    if (!succeeded(app, "IDXGISwapChain::GetBuffer",
                   IDXGISwapChain_GetBuffer(app->swap_chain, 0U, &IID_ID3D11Texture2D,
                                            (void **)&back_buffer))) {
        return false;
    }
    ID3D11DeviceContext_CopyResource(app->context, (ID3D11Resource *)app->staging,
                                     (ID3D11Resource *)back_buffer);
    RELEASE(back_buffer);
    D3D11_MAPPED_SUBRESOURCE mapped = {0};
    if (!succeeded(app, "ID3D11DeviceContext::Map",
                   ID3D11DeviceContext_Map(app->context, (ID3D11Resource *)app->staging, 0U,
                                           D3D11_MAP_READ, 0U, &mapped))) {
        return false;
    }
    const bool passed = check_pixels(app, &mapped);
    if (app->options->ps_constants != PS_CONSTANTS_OFF) {
        report_frame_scan(app, &mapped);
    }
    ID3D11DeviceContext_Unmap(app->context, (ID3D11Resource *)app->staging, 0U);
    (void)pp_test_check(app->run, passed, "the last frame shows the triangle in its color");
    return true;
}

// Clears, draws and presents one frame with a sync interval of 1. The last frame of --hold is read
// back before its Present, as the --self-check of d3d11_triangle.c does, so that the frame that
// the harness reads is complete; after the Present a flip-model back buffer holds nothing defined.
static bool render_frame(struct app *app, bool last) {
    static const float clear_color[4] = {
        (float)CLEAR_RED / 255.0F,
        (float)CLEAR_GREEN / 255.0F,
        (float)CLEAR_BLUE / 255.0F,
        1.0F,
    };
    ID3D11DeviceContext_OMSetRenderTargets(app->context, 1U, &app->target, NULL);
    ID3D11DeviceContext_ClearRenderTargetView(app->context, app->target, clear_color);
    if (!draw_triangle(app)) {
        return false;
    }
    if (last && !app->options->no_readback && !read_back_last_frame(app)) {
        return false;
    }
    return succeeded(app, "IDXGISwapChain::Present",
                     IDXGISwapChain_Present(app->swap_chain, 1U, 0U));
}

// ---- Gamepad --------------------------------------------------------------------------------

// Loads the library and finds the function. A library that is missing, or lacks the function, is
// a failed check, and the program then runs without a gamepad.
static void load_xinput(struct app *app) {
    HMODULE library = LoadLibraryA("xinput1_4.dll");
    if (!pp_test_check(app->run, library != NULL, "the XInput library loads")) {
        return;
    }
    app->get_state =
        (xinput_get_state_function)(void (*)(void))GetProcAddress(library, "XInputGetState");
    (void)pp_test_check(app->run, app->get_state != NULL, "the library exports XInputGetState");
}

static bool same_state(const struct xinput_gamepad *left, const struct xinput_gamepad *right) {
    if (left->buttons != right->buttons || left->left_trigger != right->left_trigger ||
        left->right_trigger != right->right_trigger) {
        return false;
    }
    if (left->left_x != right->left_x || left->left_y != right->left_y ||
        left->right_x != right->right_x || left->right_y != right->right_y) {
        return false;
    }
    return true;
}

// The spin level of the left stick's x value.
static int spin_level_of(int left_x) {
    if (left_x >= STICK_FAST) {
        return 2;
    }
    if (left_x >= STICK_SLOW) {
        return 1;
    }
    if (left_x > -STICK_SLOW) {
        return 0;
    }
    if (left_x > -STICK_FAST) {
        return -1;
    }
    return -2;
}

// The rate of a level, in degrees per second.
static int spin_rate_of(int level) { return SPIN_BASE + (SPIN_STEP * level); }

// Prints a changed state of the slot, then, in the same poll, a changed spin level and a press of
// the A button with the color that it chose.
static void report_pad_change(struct app *app, const struct xinput_gamepad *pad) {
    struct pp_test_run *run = app->run;
    const bool was_down = (app->pad_last.buttons & BUTTON_A) != 0U;
    const bool is_down = (pad->buttons & BUTTON_A) != 0U;
    app->pad_last = *pad;
    pp_test_line(run, "input: pad %u buttons=%04x lt=%u rt=%u lx=%d ly=%d rx=%d ry=%d", PAD_SLOT,
                 (unsigned)pad->buttons, (unsigned)pad->left_trigger, (unsigned)pad->right_trigger,
                 (int)pad->left_x, (int)pad->left_y, (int)pad->right_x, (int)pad->right_y);
    const int level = spin_level_of((int)pad->left_x);
    if (level != app->spin_level) {
        app->spin_level = level;
        pp_test_line(run, "input: spin %d degrees per second", spin_rate_of(level));
    }
    if (is_down && !was_down) {
        app->color_index = (app->color_index + 1U) % PALETTE_SIZE;
        const unsigned *color = palette[app->color_index];
        pp_test_line(run, "input: color %u = %u %u %u", app->color_index, color[0], color[1],
                     color[2]);
    }
}

// Reads slot 0 and prints what changed since the last poll. A slot that is not connected is read
// too, which is how a connection is noticed. A new connection starts from the neutral state, so
// that its first state prints only when it is not neutral.
static void poll_pad(struct app *app) {
    if (app->get_state == NULL) {
        return;
    }
    struct xinput_state state = {0};
    if (app->get_state(PAD_SLOT, &state) != ERROR_SUCCESS) {
        if (app->pad_connected) {
            app->pad_connected = false;
            app->pad_last = (struct xinput_gamepad){0};
            pp_test_line(app->run, "input: pad %u gone", PAD_SLOT);
        }
        return;
    }
    if (!app->pad_connected) {
        app->pad_connected = true;
        app->pad_last = (struct xinput_gamepad){0};
        pp_test_line(app->run, "input: pad %u connected", PAD_SLOT);
    }
    if (!same_state(&app->pad_last, &state.gamepad)) {
        report_pad_change(app, &state.gamepad);
    }
}

// ---- Frames ---------------------------------------------------------------------------------

static LONGLONG now_ticks(void) {
    LARGE_INTEGER now;
    (void)QueryPerformanceCounter(&now);
    return now.QuadPart;
}

static bool is_done(void) {
    return GetFileAttributesA("C:\\paneport-tests\\input-done") != INVALID_FILE_ATTRIBUTES;
}

// Turns the triangle by the rate of the spin level for the seconds that a frame took.
static void turn_triangle(struct app *app, double seconds) {
    const double degrees = (double)spin_rate_of(app->spin_level) * seconds;
    app->angle = fmod(app->angle + (degrees * RADIANS_PER_DEGREE), TWO_PI);
}

// Draws frames until the file exists, the time is over or the window is closed, or a call failed.
// Each frame polls the gamepad first, so that a state takes effect in the frame after it. Gives
// true when the loop ended by the file or the time, and false after a close or a failed frame.
static bool run_frames(struct app *app) {
    const LONGLONG start = now_ticks();
    const double limit = (double)app->options->seconds;
    const double frequency = (double)app->frequency;
    LONGLONG previous = start;
    for (;;) {
        pump_messages();
        const LONGLONG now = now_ticks();
        if (app->closed) {
            return false;
        }
        if (((double)(now - start) / frequency) >= limit || is_done()) {
            return true;
        }
        poll_pad(app);
        turn_triangle(app, (double)(now - previous) / frequency);
        previous = now;
        if (!render_frame(app, false)) {
            return false;
        }
    }
}

// With --hold, keeps the last frame until the harness read the layer. The harness knows the start
// of the line (tests/runtime/harness/single_child.c).
static void hold_last_frame(struct app *app) {
    if (!app->options->hold) {
        return;
    }
    pp_test_line(app->run, "info: the last frame stays until the harness read the layer");
    for (unsigned waited = 0U; waited < HOLD_MILLISECONDS; waited += HOLD_STEP_MILLISECONDS) {
        pump_messages();
        if (GetFileAttributesA("C:\\paneport-tests\\read") != INVALID_FILE_ATTRIBUTES) {
            return;
        }
        Sleep(HOLD_STEP_MILLISECONDS);
    }
    (void)pp_test_check(app->run, false, "the harness read the layer");
}

// ---- Tone -----------------------------------------------------------------------------------

// What a sample of the mix format is.
static enum sample_kind kind_of(const WAVEFORMATEX *format) {
    bool floating = format->wFormatTag == WAVE_FORMAT_IEEE_FLOAT;
    bool integer = format->wFormatTag == WAVE_FORMAT_PCM;
    if (format->wFormatTag == WAVE_FORMAT_EXTENSIBLE &&
        format->cbSize >= sizeof(WAVEFORMATEXTENSIBLE) - sizeof(WAVEFORMATEX)) {
        const WAVEFORMATEXTENSIBLE *extensible = (const WAVEFORMATEXTENSIBLE *)(const void *)format;
        floating = memcmp(&extensible->SubFormat, &k_float_subtype, sizeof(GUID)) == 0;
        if (floating) {
            integer = false;
        } else {
            integer = true;
        }
    }
    if (floating && format->wBitsPerSample == 32U) {
        return SAMPLE_FLOAT32;
    }
    if (integer && format->wBitsPerSample == 16U) {
        return SAMPLE_INT16;
    }
    return SAMPLE_OTHER;
}

// The tone's value at a frame, from -TONE_AMPLITUDE to TONE_AMPLITUDE.
static double tone_value(uint64_t frame, uint32_t rate) {
    return TONE_AMPLITUDE * sin(TWO_PI * TONE_HZ * (double)frame / (double)rate);
}

// Writes count frames of the tone from frame first on into the buffer, in the format's kind of
// samples.
static void fill(void *buffer, const WAVEFORMATEX *format, uint64_t first, uint32_t count) {
    const uint32_t channels = format->nChannels;
    const enum sample_kind kind = kind_of(format);
    for (uint32_t frame = 0U; frame < count; frame++) {
        const uint64_t position = first + frame;
        for (uint32_t channel = 0U; channel < channels; channel++) {
            const size_t index = ((size_t)frame * channels) + channel;
            if (kind == SAMPLE_FLOAT32) {
                ((float *)buffer)[index] = (float)tone_value(position, format->nSamplesPerSec);
            } else {
                ((int16_t *)buffer)[index] =
                    (int16_t)(tone_value(position, format->nSamplesPerSec) * 32767.0);
            }
        }
    }
}

// Writes as many of the frames from the written ones on as the buffer takes now. False when a
// call failed.
static bool feed(struct tone *tone) {
    UINT32 padding = 0U;
    if (FAILED(IAudioClient_GetCurrentPadding(tone->client, &padding))) {
        return false;
    }
    const uint64_t room = tone->frames - padding;
    const uint64_t left = tone->total - tone->written;
    const UINT32 count = (UINT32)(room < left ? room : left);
    if (count == 0U) {
        return true;
    }
    BYTE *buffer = NULL;
    if (FAILED(IAudioRenderClient_GetBuffer(tone->renderer, count, &buffer))) {
        return false;
    }
    fill(buffer, tone->format, tone->written, count);
    if (FAILED(IAudioRenderClient_ReleaseBuffer(tone->renderer, count, 0U))) {
        return false;
    }
    tone->written += count;
    return true;
}

// Waits until the device took every frame of the stream's buffer.
static bool drain(const struct tone *tone) {
    for (;;) {
        UINT32 padding = 0U;
        if (FAILED(IAudioClient_GetCurrentPadding(tone->client, &padding))) {
            return false;
        }
        if (padding == 0U) {
            return true;
        }
        if (GetTickCount64() >= tone->deadline) {
            return false;
        }
        Sleep(POLL_MILLISECONDS);
    }
}

// Feeds the stream each time that it asks, until every frame is written, the stop event is set or
// the deadline has passed. Gives what failed, or NULL.
static const char *feed_until_done(struct tone *tone) {
    const HANDLE waits[2] = {tone->event, tone->stop};
    while (tone->written < tone->total && GetTickCount64() < tone->deadline) {
        if (WaitForMultipleObjects(2U, waits, FALSE, EVENT_MILLISECONDS) == WAIT_OBJECT_0 + 1U) {
            return NULL;
        }
        if (!feed(tone)) {
            return "the stream takes every write";
        }
    }
    return NULL;
}

// The tone's thread: fills the buffer before the stream starts, so that it starts without a gap,
// feeds the stream, and for a timed tone waits until the device took the last frame.
static DWORD WINAPI tone_thread(LPVOID parameter) {
    struct tone *tone = parameter;
    if (!feed(tone)) {
        tone->failure = "the first frames are written";
        return 0U;
    }
    if (FAILED(IAudioClient_Start(tone->client))) {
        tone->failure = "the stream starts";
        return 0U;
    }
    tone->failure = feed_until_done(tone);
    if (tone->failure == NULL && tone->written >= tone->total) {
        if (drain(tone)) {
            Sleep(TAIL_MILLISECONDS);
        } else {
            tone->failure = "the device takes every frame";
        }
    }
    if (FAILED(IAudioClient_Stop(tone->client)) && tone->failure == NULL) {
        tone->failure = "the stream stops";
    }
    return 0U;
}

// Activates an audio client on the default render endpoint.
static bool activate_client(struct pp_test_run *run, struct tone *tone) {
    IMMDeviceEnumerator *enumerator = NULL;
    IMMDevice *device = NULL;
    bool activated =
        pp_test_check(run,
                      SUCCEEDED(CoCreateInstance(&CLSID_MMDeviceEnumerator, NULL, CLSCTX_ALL,
                                                 &IID_IMMDeviceEnumerator, (void **)&enumerator)),
                      "the device enumerator is created");
    if (activated) {
        activated = pp_test_check(run,
                                  SUCCEEDED(IMMDeviceEnumerator_GetDefaultAudioEndpoint(
                                      enumerator, eRender, eConsole, &device)),
                                  "there is a default render endpoint");
    }
    if (activated) {
        activated =
            pp_test_check(run,
                          SUCCEEDED(IMMDevice_Activate(device, &IID_IAudioClient, CLSCTX_ALL, NULL,
                                                       (void **)&tone->client)),
                          "the endpoint activates an audio client");
    }
    if (device != NULL) {
        (void)IMMDevice_Release(device);
    }
    if (enumerator != NULL) {
        (void)IMMDeviceEnumerator_Release(enumerator);
    }
    return activated;
}

// Prints the mix format and initializes the client, event-driven, in shared mode.
static bool prepare_stream(struct pp_test_run *run, struct tone *tone) {
    if (!pp_test_check(run, SUCCEEDED(IAudioClient_GetMixFormat(tone->client, &tone->format)),
                       "the audio client has a mix format")) {
        return false;
    }
    const enum sample_kind kind = kind_of(tone->format);
    const char *name = kind == SAMPLE_FLOAT32 ? "float" : "integer";
    pp_test_line(run, "audio: mix format = %lu Hz, %u channels, %u-bit %s",
                 (unsigned long)tone->format->nSamplesPerSec, (unsigned)tone->format->nChannels,
                 (unsigned)tone->format->wBitsPerSample, name);
    if (!pp_test_check(run, kind != SAMPLE_OTHER,
                       "the mix format holds the samples of this program") ||
        !pp_test_check(
            run,
            SUCCEEDED(IAudioClient_Initialize(tone->client, AUDCLNT_SHAREMODE_SHARED,
                                              AUDCLNT_STREAMFLAGS_EVENTCALLBACK,
                                              TONE_BUFFER_DURATION, 0, tone->format, NULL)),
            "the shared stream initializes")) {
        return false;
    }
    tone->event = CreateEventW(NULL, FALSE, FALSE, NULL);
    if (!pp_test_check(run, tone->event != NULL, "the stream's event is created") ||
        !pp_test_check(run, SUCCEEDED(IAudioClient_SetEventHandle(tone->client, tone->event)),
                       "the stream takes an event")) {
        return false;
    }
    if (!pp_test_check(run, SUCCEEDED(IAudioClient_GetBufferSize(tone->client, &tone->frames)),
                       "the stream has a buffer")) {
        return false;
    }
    return pp_test_check(run,
                         SUCCEEDED(IAudioClient_GetService(tone->client, &IID_IAudioRenderClient,
                                                           (void **)&tone->renderer)),
                         "the stream has a render client");
}

// Starts COM and opens the stream. False after a failed check, which has printed its line.
static bool open_tone(struct pp_test_run *run, struct tone *tone) {
    tone->stop = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (!pp_test_check(run, tone->stop != NULL, "the tone's stop event is created")) {
        return false;
    }
    tone->com_ready = SUCCEEDED(CoInitializeEx(NULL, COINIT_MULTITHREADED));
    if (!pp_test_check(run, tone->com_ready, "CoInitializeEx works") ||
        !activate_client(run, tone)) {
        return false;
    }
    return prepare_stream(run, tone);
}

// Opens the stream and starts the thread that plays the tone: for the seconds of --tone-seconds,
// or until it is stopped.
static void start_tone(struct app *app, struct tone *tone) {
    struct pp_test_run *run = app->run;
    if (!open_tone(run, tone)) {
        return;
    }
    const uint64_t rate = tone->format->nSamplesPerSec;
    const unsigned seconds = app->options->tone_seconds;
    tone->total = UINT64_MAX;
    tone->deadline = UINT64_MAX;
    if (seconds != 0U) {
        tone->total = rate * seconds;
        tone->deadline = GetTickCount64() + ((ULONGLONG)seconds * 1000U) + EXTRA_MILLISECONDS;
    }
    tone->thread = CreateThread(NULL, 0U, tone_thread, tone, 0U, NULL);
    (void)pp_test_check(run, tone->thread != NULL, "the tone's thread is created");
}

static void close_tone(struct tone *tone) {
    if (tone->renderer != NULL) {
        (void)IAudioRenderClient_Release(tone->renderer);
    }
    if (tone->client != NULL) {
        (void)IAudioClient_Release(tone->client);
    }
    CoTaskMemFree(tone->format);
    if (tone->event != NULL) {
        (void)CloseHandle(tone->event);
    }
    if (tone->stop != NULL) {
        (void)CloseHandle(tone->stop);
    }
    if (tone->thread != NULL) {
        (void)CloseHandle(tone->thread);
    }
}

// Ends the tone: asks a steady one to stop, waits for the thread, prints what it did and
// releases the stream. A thread that does not end is left alone, with its stream, to the end of
// the process. Gives false for such a thread, and true otherwise.
static bool finish_tone(struct app *app, struct tone *tone) {
    struct pp_test_run *run = app->run;
    if (tone->thread == NULL) {
        close_tone(tone);
        return true;
    }
    const unsigned seconds = app->options->tone_seconds;
    DWORD wait = JOIN_MILLISECONDS;
    if (seconds != 0U) {
        wait += (seconds * 1000U) + EXTRA_MILLISECONDS;
    } else {
        (void)SetEvent(tone->stop);
    }
    if (!pp_test_check(run, WaitForSingleObject(tone->thread, wait) == WAIT_OBJECT_0,
                       "the tone's thread ends")) {
        return false;
    }
    if (tone->failure != NULL) {
        (void)pp_test_check(run, false, tone->failure);
    }
    if (seconds != 0U) {
        const uint64_t rate = tone->format->nSamplesPerSec;
        (void)pp_test_check(run, tone->written == rate * seconds,
                            "every frame of the tone is written");
        pp_test_line(run, "audio: wrote %llu frames of the tone",
                     (unsigned long long)tone->written);
    } else {
        pp_test_line(run, "info: wrote %llu frames of the tone", (unsigned long long)tone->written);
    }
    close_tone(tone);
    return true;
}

// ---- The run --------------------------------------------------------------------------------

// Runs the parts that need the window and the device: the first frame, the tone, the frames and
// the hold, and the end of the tone.
static void run_session(struct app *app, struct tone *tone) {
    pp_test_line(app->run, "smoke: window %ux%u, Direct3D feature level 11_0", app->width,
                 app->height);
    load_xinput(app);
    if (render_frame(app, false)) {
        start_tone(app, tone);
        pp_test_line(app->run, "input: ready");
        if (run_frames(app) && app->options->hold && render_frame(app, true)) {
            hold_last_frame(app);
        }
    }
}

static void run_program(struct app *app, struct tone *tone) {
    LARGE_INTEGER frequency;
    (void)QueryPerformanceFrequency(&frequency);
    app->frequency = frequency.QuadPart;
    bool ready = create_window(app);
    if (ready) {
        ready = create_device(app);
    }
    if (ready) {
        ready = create_target(app);
    }
    if (ready && app->options->hold && !app->options->no_readback) {
        ready = create_staging(app);
    }
    if (ready) {
        ready = create_shaders(app);
    }
    if (ready) {
        ready = create_geometry(app);
    }
    if (ready) {
        run_session(app, tone);
    }
    const bool tone_ended = finish_tone(app, tone);
    release_all(app);
    // A thread that did not end may still be inside IAudioClient calls, which need COM.
    if (tone->com_ready && tone_ended) {
        CoUninitialize();
    }
}

// Temporary: prints the alignment of a 4 MiB malloc block, which tells whether its base is a page
// plus 64, on the standard output, and gives the exit code of the option --malloc-alignment.
static int report_malloc_alignment(void) {
    void *block = malloc(0x400000U);
    const uintptr_t address = (uintptr_t)block;
    (void)printf("smoke: malloc(0x400000) & 0x3fff = %u, & 0xfff = %u\n",
                 (unsigned)(address & 0x3fffU), (unsigned)(address & 0xfffU));
    free(block);
    return 0;
}

int main(int argc, char **argv) {
    struct options options = {DEFAULT_SECONDS, 0U, false, false, PS_CONSTANTS_OFF, false};
    if (!parse_options(argc, argv, &options)) {
        return 2;
    }
    if (options.malloc_alignment) {
        return report_malloc_alignment();
    }
    struct pp_test_run run = {"smoke", 0U, false};
    struct app app = {.run = &run, .options = &options};
    struct tone tone = {.client = NULL};
    pp_test_line(&run, "smoke: an %s build", PP_TEST_ARCHITECTURE);
    (void)pp_memory_report(&run, "memory");
    run_program(&app, &tone);
    return pp_test_finish(&run, 0);
}
