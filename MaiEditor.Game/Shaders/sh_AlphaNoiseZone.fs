// SPDX-License-Identifier: GPL-3.0-only
// Jian04/MajdataViewAlpha 82573f7 · AlphaNoiseZone.shader
// Phira-Pro/Phira-Pro · prpr/src/core/block_shader.rs 的预警调色和双向扰动。
#include "sh_Utils.h"

layout(location = 0) in highp vec2 v_MaskingPosition;
layout(location = 1) in lowp vec4 v_Colour;
layout(location = 2) in highp vec2 v_TexCoord;
layout(std140, set = 0, binding = 0) uniform m_Zone
{
    vec4 viewport;
    vec4 clockInfo;
};
layout(set = 1, binding = 0) uniform texture2D pattern;
layout(set = 1, binding = 1) uniform sampler patternSampler;
layout(location = 0) out vec4 o_Colour;

vec4 samplePoint(vec2 uv)
{
    ivec2 size = textureSize(sampler2D(pattern, patternSampler), 0);
    return texelFetch(sampler2D(pattern, patternSampler), clamp(ivec2(uv * vec2(size)), ivec2(0), size - 1), 0);
}

float displace(vec2 p)
{
    vec2 uv = 1.0 - abs(fract(p * .5) * 2.0 - 1.0);
    return samplePoint(uv).r;
}

void main()
{
    vec3 result = v_Colour.rgb * v_Colour.a;
    if (v_TexCoord.x > .5)
    {
        vec2 uv = (v_MaskingPosition - viewport.xy) / viewport.zw;
        uv.y = 1.0 - uv.y;
        vec2 d = normalize(vec2(1.0));
        vec2 side = vec2(-d.y, d.x);
        float shift = clockInfo.x / 20.0 * .3;
        vec2 base = uv * vec2(.5, .2);
        float a = displace(base + d * shift);
        float b = displace(base + side * shift);
        vec2 coord = uv * vec2(3.0, 1.2) + (d * (a - .5) + side * (b - .5)) * 2.29;
        float spark = samplePoint(fract(coord)).g * (a + b) * .5;
        result *= vec3(.497, .13766898, .13766898) * .4 + vec3(.31132078, .077830195, .077830195) * spark * 3.5;
        result += v_TexCoord.y;
    }
    o_Colour = vec4(result, 0.0);
}
