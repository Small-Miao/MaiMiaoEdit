// SPDX-License-Identifier: GPL-3.0-only
// 依照 MajdataViewAlpha 82573f7 的 AlphaScreenEffects.shader 和 AlphaExtraFilters.cginc
// 移植至 osu!framework 的 GLSL 绘制管线。使用曲目时间驱动干扰与折射。
#include "sh_Utils.h"
#include "sh_Masking.h"

layout(location = 2) in highp vec2 v_TexCoord;
layout(std140, set = 0, binding = 0) uniform m_Alpha
{
    vec4 clockInfo;   // 秒、宽高比、波纹时间、碎裂时间
    vec4 optics;      // 高斯、霓虹、残影、闪光
    vec4 tone;        // 亮度、去饱和、对比度、彩虹
    vec4 shiftInfo;   // 屏幕偏移、故障、电视干扰
    vec4 extra;       // 径向模糊、涟漪、像素化、畸变
    vec4 glass;       // 碎裂、分屏、万花筒混合量与角度
    vec4 tint;
    vec4 palette;     // 泛光、反色、色阶、色相
    vec4 viewInfo;    // 暗角、渐变
};
layout(set = 1, binding = 0) uniform texture2D currentFrame;
layout(set = 1, binding = 1) uniform sampler currentSampler;
layout(set = 2, binding = 0) uniform texture2D historyA;
layout(set = 2, binding = 1) uniform sampler samplerA;
layout(set = 3, binding = 0) uniform texture2D historyB;
layout(set = 3, binding = 1) uniform sampler samplerB;
layout(set = 4, binding = 0) uniform texture2D historyC;
layout(set = 4, binding = 1) uniform sampler samplerC;
layout(location = 0) out vec4 o_Colour;

const float tau = 6.28318530718;
const vec3 luma = vec3(.2126, .7152, .0722);
float hash21(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
vec3 sampleImage(vec2 p)
{
    return texture(sampler2D(currentFrame, currentSampler), clamp(p, 0.0, 1.0)).rgb;
}

vec3 afterimage(vec3 current, vec3 old, float amount)
{
    float mask = smoothstep(.04, .32, dot(old - current, luma));
    return mix(current, old, mask * amount);
}

void main()
{
    vec2 uv = v_TexCoord - shiftInfo.xy;
    vec2 px = 1.0 / vec2(textureSize(sampler2D(currentFrame, currentSampler), 0));
    vec2 aspect = vec2(clockInfo.y, 1.0);
    float time = clockInfo.x;
    float tick = floor(time * 24.0);
    float band = hash21(vec2(floor(fract(uv.y + time * .32) * 120.0), tick));
    float row = (band - .5) * step(.72, band);
    uv.x += row * shiftInfo.w * .045;
    if (shiftInfo.z > .0001)
    {
        float gate = hash21(vec2(floor(uv.y * 42.0), tick));
        uv.x += step(.72, gate) * (gate - .82) * shiftInfo.z * .54;
    }
    vec2 p = (uv - .5) * aspect;
    p /= max(.35, 1.0 + extra.w * .9 * dot(p, p));
    float r = length(p);
    if (extra.y > .0001)
    {
        float front = mix(-.1, length(aspect) * .5 + .1, fract(clockInfo.z * .72));
        float u = (r - front) / .105;
        float envelope = max(0.0, 1.0 - abs(u));
        p += p / max(.0001, r) * sin(u * tau) * envelope * envelope * extra.y * smoothstep(0.0, .13, r) * .017;
    }
    if (glass.z > .0001)
    {
        float sector = tau / 6.0;
        float t = atan(p.y, p.x) - glass.w;
        float folded = abs(fract(t / sector + .5) - .5) * sector + glass.w;
        p = mix(p, vec2(cos(folded), sin(folded)) * length(p), glass.z);
    }
    float light = 0.0;
    float shard = 1.0;
    if (glass.x > .0001)
    {
        // 先沿射线与不规则同心裂缝分块。超过 0.3 后将每个切面独立向外移动。
        float turn = atan(p.y, p.x) / tau + .5;
        float spoke = turn * 19.0 + sin(r * 16.0 + turn * 23.0) * .13;
        float ring = sqrt(r) * 6.3 + hash21(vec2(floor(spoke), 2.0)) * .7 + .14 * sin(turn * 56.0);
        vec2 cell = vec2(spoke, ring);
        vec2 edge = abs(fract(cell + .5) - .5);
        float crack = min(edge.x * max(r, .03) * .33, edge.y * .19);
        float seed = hash21(floor(cell));
        float release = smoothstep(.30, 1.0, glass.x);
        float amount = min(1.0, glass.x / .3);
        vec2 normal = vec2(cos(seed * tau), sin(seed * tau));
        light = amount * (1.0 - smoothstep(0.0, max(.001, px.y * 2.0), crack)) * (.32 + seed * .6);
        light += exp2(-r * 31.0 - max(0.0, clockInfo.w) * 57.0) * glass.x * .16;
        shard = smoothstep(release * (.008 + seed * .022), release * (.008 + seed * .022) + .001, crack);
        p -= (p * (.4 + seed * .7) + normal * .04) * release;
        p += normal * (.002 + seed * .012) * amount;
    }
    uv = p / aspect + .5;
    uv.x += (mod(floor(uv.y * 8.0), 2.0) * 2.0 - 1.0) * glass.y * .065;
    if (extra.z > .0001)
    {
        vec2 block = px * (1.0 + extra.z * extra.z * 19.0);
        uv = (floor(uv / block) + .5) * block;
    }
    vec3 rgb = sampleImage(uv);
    if (optics.x > .0001)
    {
        vec2 unit = px * min(8.0, optics.x);
        vec3 blur = rgb * 4.0;
        for (int i = 0; i < 8; i++)
        {
            float a = float(i) * tau * .125;
            blur += sampleImage(uv + vec2(cos(a), sin(a)) * unit) * (i % 2 == 0 ? 2.0 : 1.0);
        }
        rgb = mix(rgb, blur / 16.0, min(1.0, optics.x));
    }
    if (optics.z > .0001)
    {
        rgb = afterimage(rgb, texture(sampler2D(historyC, samplerC), uv).rgb, optics.z * .55);
        rgb = afterimage(rgb, texture(sampler2D(historyB, samplerB), uv).rgb, optics.z * .78);
        rgb = afterimage(rgb, texture(sampler2D(historyA, samplerA), uv).rgb, optics.z * .98);
    }
    if (extra.x > .0001)
    {
        vec3 radial = vec3(0.0);
        for (int i = 0; i < 12; i++)
            radial += sampleImage(.5 + (uv - .5) * (1.0 - extra.x * .2 * float(i) / 11.0));
        rgb = mix(rgb, radial / 12.0, extra.x);
    }
    if (palette.x > .0001)
    {
        vec3 bloom = vec3(0.0);
        for (int i = 0; i < 16; i++)
        {
            float a = float(i % 8) * tau * .125;
            vec2 offset = vec2(cos(a), sin(a)) * px * (i < 8 ? 4.0 : 10.0);
            bloom += max(vec3(0.0), sampleImage(uv + offset) - .55);
        }
        rgb += bloom * (.0875 * palette.x);
    }
    if (optics.y > .0001 || shiftInfo.z > .0001)
    {
        vec2 d = px * (min(optics.y, 3.0) * 12.0 + shiftInfo.z * 7.0);
        vec3 a = sampleImage(uv - vec2(d.x, 0.0));
        vec3 b = sampleImage(uv + vec2(d.x, 0.0));
        vec3 c = sampleImage(uv + vec2(0.0, d.y));
        rgb = mix(rgb, vec3(a.r, rgb.g, b.b), shiftInfo.z);
        vec3 glow = vec3(dot(a, luma), dot(c, luma), dot(b, luma));
        rgb = max(rgb, glow * min(1.0, optics.y) * (1.0 - dot(rgb, luma)));
    }
    float hue = uv.y * .45 + uv.x * .27 + time * .3;
    vec3 rainbow = clamp(abs(fract(hue + vec3(0.0, .6667, .3333)) * 6.0 - 3.0) - 1.0, 0.0, 1.0);
    rgb = mix(rgb, rgb * (rainbow * 1.35 + .25), tone.w);
    rgb = mix(rgb, vec3(dot(rgb, luma)), tone.y);
    rgb *= 1.0 + max(0.0, tone.x);
    rgb = mix(rgb, (rgb - .5) * (1.0 + max(0.0, tone.z)) + .5, clamp(tone.z, 0.0, 1.0));
    rgb += row * shiftInfo.w * .22;
    rgb *= 1.0 - pow(abs(sin((uv.y + time * .32) * 760.0)), 12.0) * shiftInfo.w * .38;
    if (palette.z > .0001)
    {
        float levels = max(2.0, floor(mix(64.0, 3.0, palette.z)));
        rgb = floor(clamp(rgb, 0.0, 1.0) * levels + .5) / levels;
    }
    rgb = mix(rgb, 1.0 - rgb, palette.y) * shard + light * vec3(.80,.91,1.0);
    if (viewInfo.x > .0001)
    {
        float iris = .72 * (1.0 - viewInfo.x);
        float radius = length((v_TexCoord - .5) * aspect);
        rgb *= viewInfo.y > .5 ? (1.0 - smoothstep(iris, iris + .18, radius)) *
            (1.0 - smoothstep(.95, 1.0, viewInfo.x)) : 1.0 - smoothstep(iris - .025, iris, radius);
    }
    vec3 axis = vec3(.57735027);
    rgb = rgb * cos(palette.w) + cross(axis, rgb) * sin(palette.w) + axis * dot(axis, rgb) * (1.0 - cos(palette.w));
    rgb = mix(rgb, vec3(step(0.0, optics.w)), abs(optics.w));
    rgb = mix(rgb, tint.rgb, tint.a);
    if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0)))) rgb = vec3(0.0);
    o_Colour = getRoundedColor(vec4(clamp(rgb, 0.0, 1.0), 1.0), v_TexCoord);
}
