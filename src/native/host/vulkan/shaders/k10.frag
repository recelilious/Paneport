// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

#version 450

// K10: a fragment shader of the size of a large Direct3D 9 one: about 130 arithmetic operations,
// six texture reads and some uniforms. The constant changes the arithmetic in every pipeline.

layout(constant_id = 0) const uint kSeed = 1u;

layout(set = 0, binding = 0) uniform Values {
    mat4 transform;
    vec4 light;
    vec4 tint[8];
} values;

layout(set = 0, binding = 1) uniform sampler2D base_map;
layout(set = 0, binding = 2) uniform sampler2D detail_map;
layout(set = 0, binding = 3) uniform sampler2D normal_map;
layout(set = 0, binding = 4) uniform sampler2D light_map;
layout(set = 0, binding = 5) uniform sampler2D gloss_map;
layout(set = 0, binding = 6) uniform sampler2D ramp_map;

layout(location = 0) in vec4 color;
layout(location = 1) in vec4 coords0;
layout(location = 2) in vec4 coords1;
layout(location = 3) in vec3 direction;

layout(location = 0) out vec4 target;

void main() {
    float k = 0.5 + float(kSeed % 1000003u) / 1000003.0;
    const vec4 base = texture(base_map, coords0.xy);
    const vec4 detail = texture(detail_map, coords0.zw * k);
    const vec3 bump = texture(normal_map, coords0.xy).xyz * 2.0 - 1.0;
    const vec3 n = normalize(direction + bump * k);
    const vec3 l = normalize(values.light.xyz);
    const vec3 h = normalize(l + vec3(0.0, 0.0, 1.0));
    const float nl = max(dot(n, l), 0.0);
    const float nh = max(dot(n, h), 0.0);
    const vec4 baked = texture(light_map, coords1.xy + bump.xy * 0.01 * k);
    const vec4 gloss = texture(gloss_map, coords1.zw);
    const vec4 ramp = texture(ramp_map, vec2(nl * k, 0.5));

    vec3 lit = base.rgb * detail.rgb * (2.0 * k);
    lit = lit * (ramp.rgb * nl + baked.rgb * values.tint[0].rgb);
    lit += gloss.rgb * pow(nh, 16.0 * k + gloss.a * 32.0) * values.tint[1].rgb;
    const float rim = pow(1.0 - max(n.z, 0.0), 2.0 + k);
    lit += values.tint[2].rgb * rim * k;
    const vec3 wave = sin(lit * (3.0 + k) + values.tint[3].xyz) * 0.05;
    lit = mix(lit + wave, lit * lit, clamp(values.tint[4].x * k, 0.0, 1.0));
    const float grey = dot(lit, vec3(0.299, 0.587, 0.114) * k);
    lit = mix(vec3(grey), lit, values.tint[5].x + k);
    const vec3 shadow = smoothstep(vec3(0.1 * k), vec3(0.9), baked.rgb);
    lit *= mix(values.tint[6].rgb, vec3(1.0), shadow);
    const vec3 mapped = lit / (lit + vec3(k));
    const float fog = clamp(exp2(-abs(direction.z) * values.tint[7].w * k), 0.0, 1.0);
    const vec3 final_color = mix(values.tint[7].rgb, mapped, fog) + color.rgb * k * 0.1;
    target = vec4(sqrt(max(final_color, vec3(0.0))), base.a * color.a * k);
}
