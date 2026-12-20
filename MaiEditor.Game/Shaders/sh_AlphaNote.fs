// SPDX-License-Identifier: GPL-3.0-only
// 按 Jian04/MajdataViewAlpha 82573f7 的 NoteColorTint.shader 移植，保留纹理的明暗、白边和 Break 条纹。
#include "sh_Utils.h"
#include "sh_Masking.h"
#include "sh_TextureWrapping.h"
layout(location = 2) in highp vec2 v_TexCoord;
layout(std140, set = 0, binding = 0) uniform m_AlphaNote
{
    vec4 tint;
    vec4 options;
};
layout(set = 1, binding = 0) uniform lowp texture2D m_Texture;
layout(set = 1, binding = 1) uniform lowp sampler m_Sampler;
layout(location = 0) out vec4 o_Colour;

vec2 valueSat(vec3 c)
{
    float v = max(c.r, max(c.g,c.b));
    return vec2(v, (v - min(c.r, min(c.g, c.b))) / max(0.00001, v));
}

// 用五条对称轴折叠局部坐标。到笔画中心线的距离同时控制圆角、内外白边和阴影。
// 颜色从编辑器现有的星星皮肤读取，自定义贴图保留其原始轮廓。
vec4 drawAlphaStar(vec2 uv)
{
    vec2 range = max(v_TexRect.zw - v_TexRect.xy, vec2(0.000001));
    vec2 p = (uv - v_TexRect.xy) / range - 0.5;
    float sector = abs(mod(atan(p.x, -p.y) + 0.62831853, 1.25663706) - 0.62831853);
    vec2 q = length(p) * vec2(sin(sector), cos(sector)) - vec2(0.0, 0.351);
    vec2 stroke = vec2(0.12637, -0.17706);
    float d = length(q - stroke * clamp(dot(q, stroke) / dot(stroke, stroke), 0.0, 1.0));
    float aa = max(fwidth(d), 0.002);
    float edge = 1.0 - smoothstep(0.066 - aa, 0.066 + aa, d);
    float shadow = (1.0 - smoothstep(0.067, 0.115, d)) * 0.76;
    float rim = smoothstep(0.036 - aa, 0.055 + aa, d);
    vec2 samplePoint = v_TexRect.xy + range * vec2(0.5, 0.16 + 0.03 * p.y);
    vec3 fill = wrappedSampler(samplePoint, v_TexRect, m_Texture, m_Sampler, -0.9).rgb;
    vec3 rgb = mix(fill, vec3(1.0), rim);
    return vec4(rgb * edge, max(edge, shadow));
}

void main(void)
{
    vec2 uv = wrap(v_TexCoord, v_TexRect);
    vec4 tex = wrappedSampler(uv, v_TexRect, m_Texture, m_Sampler, -0.9);
    if (options.y > 0.5)
    {
        // 框架白像素在图集中的 UV 范围小于一个像素。直接用屏幕坐标确定圆盘边界。
        float r = length(v_MaskingPosition - tint.zw);
        float shade = mix(tint.x, tint.y, smoothstep(options.x - 1.0, options.x + 1.0, r));
        o_Colour = getRoundedColor(vec4(0, 0, 0, shade), uv);
        return;
    }
    if (options.z < -0.5) tex = drawAlphaStar(uv);
    if (options.x < -1.5)
    {
        float luma = dot(tex.rgb, vec3(.299,.587,.114));
        // 现有皮肤的青色箭头比参考底色更亮。只对内置箭头和圆角星的底色校正，外部皮肤保留原始明暗。
        if (options.y < -0.5) luma *= 0.95;
        if (options.z < -0.5) luma *= 1.0 + 0.076 * (1.0 - smoothstep(0.62, 0.88, luma));
        tex.rgb = vec3(luma);
    }
    else if (options.z > 0.5)
    {
        // re-poem/MajdataViewX 9c7100c，青山散人的 Hanabi 材质。颜色相位跟随谱面时钟。
        vec2 p = (uv - v_TexRect.xy) / max(v_TexRect.zw - v_TexRect.xy, vec2(0.000001)) - 0.5;
        float r = clamp(dot(p, p) * 4.0, 0.0, 1.0) * tint.x;
        float inner = clamp((r - 0.018) / 0.036, 0.0, 1.0);
        float outer = clamp((0.429 - r) / 0.069, 0.0, 1.0);
        float angle = atan(-p.y, p.x);
        float h = ceil(fract((angle + step(angle, 0.0) * 6.28318) * (3.0 / 6.28) + tint.y) * 5.0) / 5.0;
        vec3 rgb = clamp(abs(mod(h * 6.0 + vec3(0, 4, 2), 6.0) - 3.0) - 1.0, 0.0, 1.0);
        tex.rgb *= mix(vec3(1.0), rgb * rgb * (3.0 - 2.0 * rgb), 0.545);
        tex.a *= tint.x * inner * outer;
    }
    else if (options.x >= 0.0 && tint.w > 0.0)
    {
        vec2 src = valueSat(tex.rgb);
        vec2 dst = valueSat(tint.rgb);
        float lum = dot(tex.rgb, vec3(.299,.587,.114));
        float v = mix(src.x, min(1.0, src.x * (.55 + .5 * lum)), options.x);
        float detail = .35 * (1.0 - dst.x);
        float value = clamp(v * dst.x + detail * (v - .5), 0.0, 1.0);
        vec3 color = mix(vec3(1.0), tint.rgb / max(.00001, dst.x), src.y) * value;
        float guard = smoothstep(.04,.16,src.x) * tint.w;
        color = mix(tex.rgb, color, guard * smoothstep(.05,.25,src.y));
        vec3 gray = mix(tex.rgb, vec3(clamp(lum * dst.x * 2.0 + detail * (lum - .5), 0.0, 1.0)), guard);
        tex.rgb = mix(gray, color, smoothstep(.05,.20,dst.y));
    }
    // ViewX NoteMask 的十二点起点、顺时针进度，避免为每一帧另建一张纹理。
    if (options.w > 0.0 && options.w < 1.0)
    {
        vec2 d = (uv - v_TexRect.xy) / max(v_TexRect.zw - v_TexRect.xy, vec2(0.000001)) - 0.5;
        float turn = fract(atan(d.x, -d.y) / 6.2831853);
        float edge = max(0.00001, fwidth(length(d)) / max(length(d) * 6.2831853, 0.001));
        tex.a *= 1.0 - smoothstep(options.w - edge, options.w + edge, turn);
    }
    o_Colour = getRoundedColor(tex, uv);
}
