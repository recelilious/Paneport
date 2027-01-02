// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#version 450

// K11. The constant only makes the twenty pipelines different from each other: it changes alpha,
// which nothing reads.

layout(constant_id = 0) const uint kSeed = 0u;

layout(push_constant) uniform Draw {
    vec4 rect;
    vec4 uv;
    vec4 tint;
    float depth;
} draw;

layout(set = 0, binding = 0) uniform sampler2D image;

layout(location = 0) in vec2 coords;
layout(location = 0) out vec4 target;

void main() {
    const vec4 texel = texture(image, coords) * draw.tint;
    target = vec4(texel.rgb, texel.a * float(kSeed + 1u) / 32.0);
}
