// SPDX-License-Identifier: GPL-3.0-only
// 适配 re-poem/MajdataViewX 9c7100c 的 Animation/Effect、Prefab/Effect 和 Animation/Hanabi。
// 感谢 minepig 与 MajdataViewX 团队，烟花来自青山散人。来源和许可见 THIRD-PARTY-NOTICES.txt。
using System.Numerics;

namespace MaiEditor;

// 按谱面时钟求值，变速、暂停和回拖无需重放动画。位置以 ViewX 的世界单位计，素材为每单位 100 像素。
public static class HitAnimation
{
    public const double Lifetime = 1000d * 25 / (60 * .9);
    public const double FireworkLifetime = 1000d * 80 / 60;
    public static float Frame(double elapsed) => (float)(elapsed * .06);

    // Unity AnimationCurve 的切线按秒记录，关键帧按 60 Hz 编号。
    internal static float Curve(float frame, float a, float b, float start, float end, float outgoing = 0, float incoming = 0)
    {
        float t = Math.Clamp((frame - a) / (b - a), 0, 1);
        return float.Lerp(start, end, t * t * (3 - 2 * t)) +
            (outgoing * (1 - t) - incoming * t) * t * (1 - t) * ((b - a) / 60);
    }

    public readonly record struct Burst(float Scale, float Alpha, float Turn, float Frame)
    {
        public (Vector2 Offset, float Scale) Petal(int index, float rotation)
        {
            // 四颗小星作两组反向公转，子节点抵消自转。Unity 的纵轴在这里转为屏幕方向。
            Vector2 start = index switch
            {
                0 => new(.552f, -.5f),
                1 => new(-.431f, .527f),
                2 => new(.473f, .468f),
                _ => new(-.502f, -.492f)
            };
            float collapse = index == 0
                ? Frame <= 15 ? Curve(Frame, 0, 15, 1, .7913698f, 0, -1.472684f)
                              : Curve(Frame, 15, 34, .7913698f, 0, -1.472684f)
                : Frame <= 15 ? Curve(Frame, 0, 15, 1, .7407407f, 0, -2)
                              : Curve(Frame, 15, 30, .7407407f, 0, -2);
            var matrix = Matrix3x2.CreateRotation(float.DegreesToRadians(rotation + (index < 2 ? -Turn : Turn)));
            var centre = Vector2.Transform(new Vector2(0, .002f), Matrix3x2.CreateRotation(float.DegreesToRadians(rotation)));
            return ((Vector2.Transform(start, matrix) * collapse + centre) * Scale,
                Scale * Curve(Frame, 0, 16, .4788f, index < 2 ? .6f : .8f));
        }
    }

    public static Burst Tap(double elapsed, bool isBreak)
    {
        float f = Frame(elapsed) * (isBreak ? .9f : 1);
        if (f < 0 || f >= 25) return default;
        float scale = f < 5 ? Curve(f, 0, 5, 0, .7f, 0, 2.888889f) : Curve(f, 5, 27, .7f, 1.3f, 2.888889f);
        float alpha = f < 14 ? Curve(f, 0, 14, 1, .995328f, 0, -.044851113f) : Curve(f, 14, 25, .995328f, 0, -.044851113f);
        return new(scale, alpha, Curve(f, 0, 28, 0, 180, 0, 385.7143f), f);
    }

    public static (float Circle, float Alpha, float Inner, float Outer) Touch(double elapsed)
    {
        float f = Frame(elapsed);
        if (f < 0 || f >= 19) return default;
        return (Curve(f, 0, 18, .1f, .35f), Curve(f, 0, 19, 1, 0),
            Curve(f, 0, 15, 1, 1.5f), Curve(f, 0, 15, 2, .2f));
    }

    // HoldEffect 预热后每秒发射十个粒子，每个存活 300 毫秒。按年龄从大到小叠加。
    public static (float Diameter, float Alpha) Hold(double elapsed, int particle)
    {
        float t = (float)((elapsed % 100 + particle * 100) / 300);
        float size = t < .43861136f
            ? Curve(t, 0, .43861136f, .22448978f, .8877539f, 1.7448974f * 60, .41887626f * 60)
            : Curve(t, .43861136f, .99853516f, .8877539f, 1, .41887626f * 60);
        ReadOnlySpan<float> times = [0, 6199, 9362, 32894, 39093, 43648, 65535];
        ReadOnlySpan<float> opacity = [.007843138f, .5411765f, .9774867f, 1, .30085242f, .30980393f, 0];
        float time = t * 65535;
        int i = 1;
        while (i < times.Length - 1 && time > times[i]) i++;
        float alpha = float.Lerp(opacity[i - 1], opacity[i], (time - times[i - 1]) / (times[i] - times[i - 1]));
        return (size * 2 * 1.2f, alpha);
    }

    public readonly record struct Hanabi(float Scale, float Angle, float Alpha, float Glow, float GlowAlpha,
        float GlowTint, float Ball, float BallAlpha);

    public static Hanabi Firework(double elapsed)
    {
        float f = Frame(elapsed);
        if (f < 0 || f >= 80) return default;
        float scale = f < 8 ? Curve(f, 6, 8, 0, .6f, 0, 9.375f)
            : f < 14 ? Curve(f, 8, 14, .6f, 1.25f, 9.375f, 2.1666665f)
            : Curve(f, 14, 80, 1.25f, 5, 2.1666665f);
        float angle = f < 73 ? Curve(f, 8, 73, 0, 72, 66.46153f, 66.46153f)
            : Curve(f, 73, 80, 72, 78.85715f, 58.775543f, 102.857155f);
        float glow = f < 10 ? Curve(f, 4, 10, 1, .1f, 0, -.48979604f) : Curve(f, 10, 53, .1f, 0, -.48979604f);
        float tint = f < 4 ? Curve(f, 0, 4, 1, .75f) : Curve(f, 4, 18, .75f, 1);
        float ball = f < 12 ? Curve(f, 6, 12, 1, .1f, 0, -2) : Curve(f, 12, 18, .1f, 0, -2);
        return new(scale, angle, Curve(f, 30, 80, .589f, 0), Curve(f, 0, 18, 1, 1.15f), Math.Clamp(glow, 0, 1), tint,
            Curve(f, 0, 6, .2f, .5f), ball);
    }
}
