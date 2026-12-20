// SPDX-License-Identifier: GPL-3.0-only
// Jian04/MajdataViewAlpha 82573f7 · AlphaNoiseComposite.shader
// Phira-Pro/Phira-Pro · prpr/src/core/block_{mask,shader}.rs 的遮罩、描边、光晕和噪域合成。
#include "sh_Utils.h"

layout(location = 2) in highp vec2 v_TexCoord;
layout(std140, set = 0, binding = 0) uniform m_Noise
{
    vec4 stageInfo;   // 谱面秒、阶段、第一圈标记、光晕权重
    vec4 dimensions;  // 输出像素、基础遮罩像素
};
layout(set = 1, binding = 0) uniform texture2D sourceFrame;
layout(set = 1, binding = 1) uniform sampler sourceSampler;
layout(set = 2, binding = 0) uniform texture2D fields;
layout(set = 2, binding = 1) uniform sampler fieldsSampler;
layout(set = 3, binding = 0) uniform texture2D masks;
layout(set = 3, binding = 1) uniform sampler masksSampler;
layout(set = 4, binding = 0) uniform texture2D pattern;
layout(set = 4, binding = 1) uniform sampler patternSampler;
layout(location = 0) out vec4 o_Colour;

const vec2 direction = vec2(.70703125);
const vec2 side = vec2(-.70703125, .70703125);

vec4 readSource(vec2 p)
{
    return texture(sampler2D(sourceFrame, sourceSampler), clamp(p, 0.0, 1.0));
}

// 用整数像素坐标读取离散通道，避免驱动基于导数做各向异性过滤而模糊硬边。
vec4 samplePoint(vec2 uv)
{
    ivec2 size = textureSize(sampler2D(pattern, patternSampler), 0);
    return texelFetch(sampler2D(pattern, patternSampler), clamp(ivec2(uv * vec2(size)), ivec2(0), size - 1), 0);
}

vec4 readGrid(ivec2 p)
{
    ivec2 size = textureSize(sampler2D(sourceFrame, sourceSampler), 0);
    return texelFetch(sampler2D(sourceFrame, sourceSampler), clamp(p, ivec2(0), size - 1), 0);
}

float displacement(vec2 p)
{
    vec2 uv = 1.0 - abs(fract(p * .5) * 2.0 - 1.0);
    return samplePoint(uv).r;
}

ivec2 fieldCoord(vec2 uv)
{
    vec2 base = uv * vec2(2.13, 1.02);
    float t = stageInfo.x / 20.0 * 2.59;
    float a = displacement(base + direction * t);
    float b = displacement(base + side * t);
    vec2 p = uv + (direction * (a - .5) + side * (b - .5)) * .1;
    p.y = 1.0 - p.y;
    return ivec2(clamp(floor(p * dimensions.zw), vec2(0.0), dimensions.zw - 1.0));
}

vec4 expandMask(vec2 coord)
{
    ivec2 cell = ivec2(coord * dimensions.zw * 2.0);
    vec4 previous = readGrid(cell);
    float maximum = previous.r;
    for (int y = -1; y <= 1; y++)
    for (int x = -1; x <= 1; x++)
        maximum = max(maximum, readGrid(cell + ivec2(x, y)).r);
    float delta = maximum - previous.r;
    return vec4(maximum, max(previous.g, delta * stageInfo.z), previous.b + delta * stageInfo.w, previous.a);
}

vec3 rgbToHsv(vec3 c)
{
    vec4 k = vec4(0.0, -1.0/3.0, 2.0/3.0, -1.0);
    vec4 p = mix(vec4(c.bg, k.wz), vec4(c.gb, k.xy), step(c.b, c.g));
    vec4 q = mix(vec4(p.xyw, c.r), vec4(c.r, p.yzx), step(p.x, c.r));
    float d = q.x - min(q.w, q.y);
    return vec3(abs(q.z + (q.w - q.y) / (6.0 * d + 1e-10)), d / (q.x + 1e-10), q.x);
}

vec3 hsvToRgb(vec3 c)
{
    vec3 p = abs(fract(c.xxx + vec3(1.0, 2.0/3.0, 1.0/3.0)) * 6.0 - 3.0);
    return c.z * mix(vec3(1.0), clamp(p - 1.0, 0.0, 1.0), c.y);
}

vec3 overlay(vec3 a, vec3 b)
{
    return mix(2.0 * a * b, 1.0 - 2.0 * (1.0 - a) * (1.0 - b), step(.5, a));
}

vec2 snap(vec2 p, vec2 size)
{
    return (floor(p * size) + .5) / size;
}

vec4 composite(vec2 p, vec2 uv)
{
    vec4 scene = readSource(p);
    // 填充和硬边分别取 1/8 和 1/4 网格的像素中心。柔光单独双线性采样。
    float fill = texelFetch(sampler2D(masks, masksSampler), ivec2(p * dimensions.zw) * 2, 0).a;
    float edge = texelFetch(sampler2D(masks, masksSampler), ivec2(p * dimensions.zw * 2.0), 0).g;
    float glow = texture(sampler2D(masks, masksSampler), p).b;
    if (fill + edge + glow < .0001) return scene;
    ivec2 stylePos = fieldCoord(uv) + ivec2(int(dimensions.z), 0);
    vec4 style = texelFetch(sampler2D(fields, fieldsSampler), stylePos, 0);

    float t = stageInfo.x / 20.0 * 1.5;
    vec2 base = uv * vec2(.8, .3);
    vec2 grid = dimensions.xy / 6.0;
    float a = displacement(snap(base + direction * t, grid));
    float b = displacement(snap(base + side * t, grid));
    float average = (a + b) * .5;
    vec2 offset = direction * (a - .5) + side * (b - .5);
    vec2 pos = snap(uv, grid) + offset * .15;
    pos = snap(clamp(pos, 0.0, 1.0), max(vec2(1.0), floor(dimensions.xy / 3.0)));
    vec3 background = readSource(vec2(pos.x, 1.0 - pos.y)).rgb;
    float spark = samplePoint(fract(uv * vec2(3.0, 1.2) + offset * 2.39)).g;
    vec3 sparkColor = spark * mix(style.rgb, vec3(1.0), .28490567) * average * 5.69;
    vec3 hsv = rgbToHsv(background) + sparkColor * .2;
    vec3 mixed = clamp(overlay(hsvToRgb(hsv), sparkColor), 0.0, 1.0);
    vec3 tint = mix(vec3(.23549296), vec3(.7132075), style.rgb) - average * .411;
    vec3 region = mix(tint, mixed, .667) * fill;
    float effectiveGlow = (1.0 - fill - edge) * glow;
    region += mix(style.rgb, vec3(1.0), .33018857) * edge * .8;
    region += mix(style.rgb, vec3(1.0), .17924517) * effectiveGlow * .8;
    float alpha = fill * .667 + edge * .8 + effectiveGlow * .8;
    return vec4(region * style.a + scene.rgb * (1.0 - alpha * style.a), scene.a);
}

void main()
{
    vec2 p = v_TexCoord;
    // Unity 的屏幕坐标原点在左下。纹理读写保持框架的左上原点。
    vec2 uv = vec2(p.x, 1.0 - p.y);
    if (stageInfo.y < .5)
    {
        o_Colour = texelFetch(sampler2D(fields, fieldsSampler), fieldCoord(uv), 0).rrrr;
    }
    else if (stageInfo.y < 1.5)
    {
        float mask = readGrid(ivec2(p * dimensions.zw)).r;
        o_Colour = vec4(mask, 0.0, 0.0, mask);
    }
    else if (stageInfo.y < 2.5) o_Colour = expandMask(p);
    else o_Colour = composite(p, uv);
}
