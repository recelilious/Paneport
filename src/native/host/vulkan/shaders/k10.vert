// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#version 450

// K10: a vertex shader of the size of an old game's, about 40 operations. The constant is new in
// every pipeline and changes the arithmetic, so that no compiled shader can be taken again.

layout(constant_id = 0) const uint kSeed = 1u;

layout(set = 0, binding = 0) uniform Values {
    mat4 transform;
    vec4 light;
    vec4 tint[8];
} values;

layout(location = 0) in vec3 position;
layout(location = 1) in vec3 normal;
layout(location = 2) in vec2 uv;

layout(location = 0) out vec4 color;
layout(location = 1) out vec4 coords0;
layout(location = 2) out vec4 coords1;
layout(location = 3) out vec3 direction;

void main() {
    float k = 0.5 + float(kSeed % 1000003u) / 1000003.0;
    const vec4 world = values.transform * vec4(position * k, 1.0);
    const vec3 n = normalize(mat3(values.transform) * (normal + vec3(k * 0.01)));
    const vec3 to_light = normalize(values.light.xyz - world.xyz * k);
    const float diffuse = max(dot(n, to_light), 0.0) * k;
    const float specular = pow(max(dot(reflect(-to_light, n), vec3(0.0, 0.0, 1.0)), 0.0), 8.0 + k);
    const float fog = clamp((world.z - k) * 0.25, 0.0, 1.0);
    color = values.tint[0] * diffuse + values.tint[1] * specular + values.tint[2] * fog;
    coords0 = vec4(uv * k, uv.yx + vec2(k, -k));
    coords1 = vec4(uv * 2.0 - k, fract(world.xy * k));
    direction = n * k + to_light;
    gl_Position = world;
}
