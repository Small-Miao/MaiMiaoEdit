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
    vec4 viewInfo;    // 暗角、渐变、全屏镜像轴
};
layout(set = 1, binding = 0) uniform texture2D currentFrame;
layout(set = 1, binding = 1) uniform sampler currentSampler;
layout(set = 2, binding = 0) uniform texture2D historyA;
layout(set = 2, binding = 1) uniform sampler samplerA;
layout(set = 3, binding = 0) uniform texture2D historyB;
layout(set = 3, binding = 1) uniform sampler samplerB;
layout(set = 4, binding = 0) uniform texture2D historyC;
layout(set = 4, binding = 1) uniform sampler samplerC;
layout(set = 5, binding = 0) uniform texture2D glassPositions;
layout(set = 5, binding = 1) uniform sampler positionsSampler;
layout(set = 6, binding = 0) uniform texture2D glassMaterial;
layout(set = 6, binding = 1) uniform sampler materialSampler;
layout(location = 0) out vec4 o_Colour;

const float tau = 6.28318530718;
const vec3 luma = vec3(.2126, .7152, .0722);
float hash21(vec2 p) { return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453); }
float unit(float value) { return clamp(value, 0.0, 1.0); }
float chroma(vec3 c) { return max(c.r, max(c.g, c.b)) - min(c.r, min(c.g, c.b)); }

// 在左下原点的空间中计算扭曲。纹理读取时再转到框架的左上原点。
vec2 texPosition(vec2 p) { return vec2(p.x, 1.0 - p.y); }
vec3 sampleImage(vec2 p)
{
    return texture(sampler2D(currentFrame, currentSampler), clamp(texPosition(p), 0.0, 1.0)).rgb;
}

vec3 afterimages(vec3 rgb, vec3 center, vec2 uv)
{
    vec2 pos = texPosition(uv);
    vec3 a = texture(sampler2D(historyA, samplerA), pos).rgb;
    vec3 b = texture(sampler2D(historyB, samplerB), pos).rgb;
    vec3 c = texture(sampler2D(historyC, samplerC), pos).rgb;
    float light = dot(center, luma);
    float maskA = unit(length(center - a) * 2.2 - .1) * unit((dot(a, luma) - .18) * 2.4 + chroma(a) * 1.5);
    float maskB = unit((dot(b, luma) - light) * 7.0 + length(center - b) * 1.5 - .14);
    float maskC = unit((dot(c, luma) - light) * 6.0 + length(center - c) * 1.3 - .16);
    rgb = mix(rgb, a, maskA * optics.z * .98);
    rgb = mix(rgb, b, maskB * optics.z * .78);
    return mix(rgb, c, maskC * optics.z * .55);
}

float edgeMask(vec3 neighbor, vec3 center, float lum)
{
    return unit(length(neighbor - center) * 3.5) * unit((lum - dot(center, luma)) * 5.0)
        * unit((lum - .2) * 3.0 + chroma(neighbor));
}

vec3 neon(vec3 rgb, vec3 center, vec2 uv, vec2 px)
{
    vec2 d = px * (6.0 + min(optics.y, 3.0) * 10.0);
    vec3 left = sampleImage(uv - d);
    vec3 down = sampleImage(uv + d * vec2(.25, -.75));
    vec3 right = sampleImage(uv + d);
    vec3 lights = vec3(dot(left, luma), dot(down, luma), dot(right, luma));
    vec3 masks = vec3(edgeMask(left, center, lights.r), edgeMask(down, center, lights.g),
                      edgeMask(right, center, lights.b));
    float intensity = unit(optics.y);
    return max(rgb * (1.0 - max(masks.r, max(masks.g, masks.b)) * intensity * .25),
               lights * masks * intensity * 1.25);
}

void main()
{
    vec2 frame = texPosition(v_TexCoord);
    vec2 uv = frame;
    vec2 px = 1.0 / vec2(textureSize(sampler2D(currentFrame, currentSampler), 0));
    vec2 aspect = vec2(clockInfo.y, 1.0);
    float time = clockInfo.x;
    if (dot(viewInfo.zw, viewInfo.zw) > .5)
    {
        vec2 before = (uv - .5) * aspect;
        uv = (2.0 * dot(before, viewInfo.zw) * viewInfo.zw - before) / aspect + .5;
    }
    uv -= shiftInfo.xy;
    float row = 0.0;
    if (shiftInfo.w > .0001)
    {
        float band = hash21(vec2(floor(fract(uv.y + time * .32) * 120.0), floor(time * 24.0)));
        row = (band - .5) * step(.72, band);
        uv.x += row * shiftInfo.w * .045;
    }
    if (shiftInfo.z > .0001)
    {
        float gate = step(.72, fract(floor(uv.y * 42.0) * .173 + time * 5.0));
        uv.x += (sin(uv.y * 91.0 + time * 37.0) * .012 + sin(time * 71.0) * .006) * gate * shiftInfo.z;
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
    vec4 reflection = vec4(0.0);
    if (glass.x > .0001)
    {
        vec2 surface = p / aspect + .5;
        ivec2 size = textureSize(sampler2D(glassPositions, positionsSampler), 0);
        ivec2 cell = clamp(ivec2(texPosition(surface) * vec2(size)), ivec2(0), size - 1);
        vec2 material = texelFetch(sampler2D(glassMaterial, materialSampler), cell, 0).rg;
        shard = material.y;
        if (shard > 0.0)
        {
            vec4 code = texelFetch(sampler2D(glassPositions, positionsSampler), cell, 0);
            vec2 pos = (code.xy * 256.0 + code.zw) / 257.0;
            vec2 bend = pos - surface;
            reflection = vec4(clamp(1.0 - pos + bend * 6.0, 0.0, 1.0), material.x, length(bend));
            p = (pos - .5) * aspect;
            light = pow(material.x, 3.0) * .6;
        }
        light += exp2(-length(p) * 31.0 - max(0.0, clockInfo.w) * 57.0) * glass.x * .16;
    }
    uv = p / aspect + .5;
    uv.x += (mod(floor(uv.y * 8.0), 2.0) * 2.0 - 1.0) * glass.y * .065;
    if (extra.z > .0001)
    {
        vec2 block = px * (1.0 + extra.z * extra.z * 19.0);
        uv = (floor(uv / block) + .5) * block;
    }
    float inside = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
    uv = clamp(uv, 0.0, 1.0);
    vec3 center = sampleImage(uv);
    vec3 rgb = center;
    if (optics.x > .0001)
    {
        vec2 d = px * min(8.0, optics.x);
        vec3 blur = center * .227027 +
            (sampleImage(uv + vec2(d.x, 0.0)) + sampleImage(uv - vec2(d.x, 0.0)) +
             sampleImage(uv + vec2(0.0, d.y)) + sampleImage(uv - vec2(0.0, d.y))) * .1945946;
        rgb = mix(center, blur, unit(optics.x));
    }
    if (optics.z > .0001) rgb = afterimages(rgb, center, uv);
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
    if (reflection.z > .0001)
    {
        vec2 separation = (reflection.xy - .5) * min(.012, reflection.w * .18);
        vec3 reflected = sampleImage(reflection.xy) * .72 + sampleImage(reflection.xy + separation) * .28;
        rgb = mix(rgb, reflected, reflection.z);
    }
    if (optics.y > .0001) rgb = neon(rgb, center, uv, px);
    if (tone.w > .0001)
    {
        float hue = fract(atan(uv.y - .5, uv.x - .5) / tau + .5 + time * .18);
        vec3 rainbow = clamp(abs(fract(hue + vec3(0.0, .6667, .3333)) * 6.0 - 3.0) - 1.0, 0.0, 1.0);
        rainbow *= rainbow * (3.0 - 2.0 * rainbow);
        rgb = mix(rgb, rgb * (rainbow * 1.35 + .25), tone.w);
    }
    rgb = mix(rgb, vec3(dot(rgb, vec3(.2125, .7154, .0721))), tone.y);
    rgb *= 1.0 + max(0.0, tone.x);
    rgb = mix(rgb, (rgb - .5) * (1.0 + max(0.0, tone.z)) + .5, clamp(tone.z, 0.0, 1.0));
    if (shiftInfo.w > .0001)
    {
        float scan = pow(unit(.5 + .5 * sin(fract(frame.y + time * .32) * 760.0)), 12.0);
        rgb += row * shiftInfo.w * .22;
        rgb *= 1.0 - scan * shiftInfo.w * .38;
    }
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
    rgb *= inside;
    o_Colour = getRoundedColor(vec4(clamp(rgb, 0.0, 1.0), 1.0), v_TexCoord);
}
