// SPDX-License-Identifier: GPL-3.0-only
// 从 Jian04/MajdataViewAlpha 82573f7 的 AlphaGlassMesh.shader 移植到 osu!framework。
#include "sh_Utils.h"
layout(location = 0) in highp vec2 v_Uv;
layout(location = 1) in highp vec3 v_Normal;
layout(location = 2) in highp vec4 v_Edge;
layout(location = 3) in highp vec4 v_Shard;
layout(location = 4) in highp vec3 v_Bevel;
layout(location = 5) in highp vec4 v_Effect;
layout(location = 0) out vec4 o_Colour;

float unit(float x) { return clamp(x, 0.0, 1.0); }

void main()
{
    float seed = v_Shard.z;
    float aspect = v_Effect.z;
    vec3 normal = normalize(v_Normal);
    vec3 incident = normalize(vec3((v_Uv - .5) * .35, -1.0));
    vec3 facing = normal.z < 0.0 ? -normal : normal;
    float roughness = sin(dot(v_Uv, vec2(193, 257)) + seed * 97.0) * .5
        + sin(dot(v_Uv, vec2(617, -439))) * .25;
    float width = max(.0012, fwidth(v_Edge.x) * mix(1.2, 3.2, seed)) * (1.0 + roughness * .4);
    float bevel = 1.0 - smoothstep(0.0, width, v_Edge.x);
    float radius = length((v_Uv - .5) * vec2(aspect, 1.0));
    float cracked = smoothstep(radius, radius + .025, v_Effect.y * 3.6) * unit(v_Effect.x * 5.0);
    vec2 slope = vec2(sin(seed * 51.0), cos(seed * 37.0)) * mix(.025, .16, seed) * cracked;
    facing = normalize(facing + vec3(slope, 0.0) + v_Bevel * bevel * cracked * mix(.7, 2.8, seed));

    if (v_Effect.w < .5)
    {
        vec3 transmitted = refract(incident, facing, 1.0 / 1.52);
        float thickness = v_Edge.w * max(v_Edge.z, cracked * .65);
        vec2 shift = (transmitted.xy / max(.15, abs(transmitted.z)) -
            incident.xy / max(.15, abs(incident.z))) * thickness * vec2(1.0 / aspect, 1.0);
        shift += slope * bevel * thickness * 1.8;
        vec2 code = floor(clamp(v_Uv + shift, 0.0, 1.0) * 65535.0 + .5);
        o_Colour = vec4(floor(code / 256.0), mod(code, 256.0)) / 255.0;
    }
    else
    {
        float fresnel = .04 + .96 * pow(1.0 - unit(dot(-incident, facing)), 5.0);
        vec2 local = v_Uv - .5 - v_Shard.xy;
        vec2 branch = vec2(cos(seed * 32.0), sin(seed * 32.0));
        float distanceToCrack = abs(dot(local, branch) + sin(dot(local, branch.yx) * 91.0 + seed * 17.0) * .0008);
        float fissure = (1.0 - smoothstep(.00015, .0008, distanceToCrack)) *
            unit(1.0 - length(local) / max(.001, v_Shard.w)) * step(.55, seed);
        float glint = pow(unit(dot(reflect(incident, facing), normalize(vec3(-.37, .24, .898)))), 48.0);
        float reflection = unit(cracked * (fresnel + bevel * .12 + fissure * .12) +
            v_Edge.z * (v_Edge.y * .38 + glint * .38));
        float transmission = 1.0 - v_Edge.z * .18 * v_Edge.y - reflection * .07;
        o_Colour = vec4(reflection, transmission, 0.0, 1.0);
    }
}
