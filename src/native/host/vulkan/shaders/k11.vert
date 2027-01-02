// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#version 450

// K11: a rectangle of the scene, placed by push constants.

layout(push_constant) uniform Draw {
    vec4 rect;
    vec4 uv;
    vec4 tint;
    float depth;
} draw;

layout(location = 0) in vec2 corner;
layout(location = 0) out vec2 coords;

void main() {
    coords = draw.uv.xy + corner * draw.uv.zw;
    gl_Position = vec4(draw.rect.xy + corner * draw.rect.zw, draw.depth, 1.0);
}
