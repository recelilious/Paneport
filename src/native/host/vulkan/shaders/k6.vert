// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#version 450

// K6: a near red triangle first, then a far green one over part of it. The corners give the pixel
// counts that vulkan_probe_render.c expects.

layout(location = 0) out vec4 color;

const vec3 corners[6] = vec3[6](
    vec3(-0.8, -0.8, 0.25), vec3(1.2, -0.8, 0.25), vec3(-0.8, 1.2, 0.25),
    vec3(0.8, 0.8, 0.75), vec3(-1.2, 0.8, 0.75), vec3(0.8, -1.2, 0.75));

void main() {
    gl_Position = vec4(corners[gl_VertexIndex], 1.0);
    color = gl_VertexIndex < 3 ? vec4(1.0, 0.0, 0.0, 1.0) : vec4(0.0, 1.0, 0.0, 1.0);
}
