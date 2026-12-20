// SPDX-License-Identifier: GPL-3.0-only
// 从 Jian04/MajdataViewAlpha 82573f7 的 AlphaGlassMesh.shader 移植到 osu!framework。
#include "sh_Utils.h"

layout(location = 0) in highp vec4 point;
layout(location = 1) in highp vec4 shard;
layout(location = 2) in highp vec4 surface;
layout(std140, set = 0, binding = 0) uniform m_Glass
{
    vec4 frame;   // 宽、高、宽高比和渲染目标
    vec4 effect;  // 强度和起效后的秒数
};

layout(location = 0) out highp vec2 v_Uv;
layout(location = 1) out highp vec3 v_Normal;
layout(location = 2) out highp vec4 v_Edge;
layout(location = 3) out highp vec4 v_Shard;
layout(location = 4) out highp vec3 v_Bevel;
layout(location = 5) out highp vec4 v_Effect;

vec3 turn(vec3 value, vec3 axis, float s, float c)
{
    return value * c + cross(axis, value) * s + axis * dot(axis, value) * (1.0 - c);
}

void main()
{
    float aspect = frame.z;
    vec2 center = shard.xy * vec2(aspect, 1.0);
    float distanceFromImpact = length(center);
    vec2 outward = center / max(distanceFromImpact, .0001);
    float seed = shard.z;
    float scatter = clamp((effect.x - .3) / .7, 0.0, 1.0);
    float since = max(0.0, effect.y - .13 - distanceFromImpact * .26);
    float kick = 1.0 - exp2(-since * 44.0);
    float drift = min(since, 1.0);
    float motion = scatter * (kick * .72 + drift * .28);
    float impulse = mix(.075, .032, clamp(shard.w * 7.0, 0.0, 1.0)) * mix(.76, 1.27, seed);
    float travel = scatter * (impulse * kick + drift * .07) * mix(.55, 2.1, scatter);
    float lift = scatter * (kick * mix(.035, .135, seed) + drift * .035);
    vec2 direction = normalize(outward + (fract(seed * vec2(7.1, 19.3)) - .5) * .48);
    vec3 axis = vec3(normalize(vec2(-direction.y, direction.x) +
        (fract(seed * vec2(23.7, 3.17)) - .5) * .70), 0.0);
    float angle = motion * mix(-.55, .60, fract(seed * 11.7));
    float s = sin(angle);
    float c = cos(angle);
    vec3 position = vec3(point.xy - shard.xy, point.z) * vec3(aspect, 1.0, motion);
    position = turn(position, axis, s, c);
    position.xy += center + direction * travel;
    position.z += lift;

    // 交由框架处理不同后端渲染目标的 Y 方向，保留透视除法与逐像素深度比较。
    float w = 1.0 - position.z * .76;
    vec2 screen = (.5 * w + position.xy * vec2(1.0 / aspect, -1.0)) * frame.xy;
    gl_Position = g_ProjMatrix * vec4(screen, 1.0, w);
    gl_Position.z = .5 * w - position.z;
    v_Uv = point.xy + .5;
    v_Normal = turn(vec3(surface.xy * surface.w, surface.z), axis, s, c);
    v_Bevel = turn(vec3(surface.xy, 0.0), axis, s, c);
    v_Shard = shard;
    v_Edge = vec4(point.w, surface.w, motion, .012 + .040 * clamp(shard.w / .14, 0.0, 1.0));
    v_Effect = vec4(effect.xy, frame.zw);
}
