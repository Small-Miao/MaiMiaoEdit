// SPDX-License-Identifier: GPL-3.0-only
// 参考 re-poem/MajdataViewX 9c7100c 的 EffectManager、SlideTableNeo、SlideUpdateJob。
// Touch Slide、D 键与自定义半径沿用 MajdataViewAlpha 的扩展几何。
using System.Numerics;
using MajdataCore;

namespace MaiEditor;

// 以判定圈半径为 1，和轨迹使用同一个坐标系，外层缩放、旋转或镜像只应用一次。
public readonly record struct Judgement(string Texture, Vector2 Position, float Angle, float Width)
{
    const float radius = 4.8f;
    public const double Lifetime = 1000d * 16 / 60;

    public const double SlideLifetime = 1000d * 25 / 60;

    public static (float Scale, float Alpha) Animate(double elapsed, bool slide)
    {
        float f = HitAnimation.Frame(elapsed);
        if (f < 0) return (1, 0);
        if (slide)
            return (1, Math.Clamp(Math.Min(f / 2, (25 - f) / 8), 0, 1));
        return (HitAnimation.Curve(f, 0, 4, 1.2f, 1, -3), HitAnimation.Curve(f, 10, 16, 1, 0));
    }

    // Break 文字在普通文字上闪烁，Slide 则直接交替使用两张末端贴图。
    public static bool Flash(double elapsed, bool slide) =>
        ((int)HitAnimation.Frame(elapsed) / 2 & 1) == (slide ? 0 : 1);

    public static int Slot(Note note) => note.Touch
        ? 16 + NoiseZoneTimeline.SensorIndex(note.Zone[0], note.Lane)
        : note.Lane - 1 + (note.DKey ? 8 : 0);

    public static Vector2 Contact(Note note, float judge)
    {
        if (!note.Touch) return Geometry.Axis(note.Lane, note.DKey) * (judge / radius);
        var pad = Geometry.Key(note.Lane, note.Zone);
        return judge > 0 && pad.LengthSquared() > 0 ? Vector2.Normalize(pad) * (judge / radius) : pad;
    }

    public static Judgement Head(Note note, float judge)
    {
        var axis = note.Zone == "C" ? -Vector2.UnitY : Geometry.Axis(note.Lane, note.DKey);
        if (!note.Touch && judge < 0) axis = -axis;
        return new("judge_text_cPerfect", Contact(note, judge) - axis / radius, Rotation(axis), 2.23f / radius);
    }

    static float Rotation(Vector2 normal) => float.RadiansToDegrees(MathF.Atan2(normal.X, -normal.Y));

    public static Judgement Tail(Slide slide, Geometry path)
    {
        var last = slide.Parts[^1];
        Vector2 end = path.Point(1);
        Vector2 tangent = end - path.Point(.998);
        if (tangent.LengthSquared() < 1e-10f)
            tangent = end.LengthSquared() > 0 ? end : Vector2.UnitX;
        tangent = Vector2.Normalize(tangent);
        bool right = end.X >= 0;
        if (last.Alpha != null && !last.Alpha.end.IsTouch)
            SlideShapeResolver.TryGetJustDirection(last.Alpha, out _, out right);

        if (last.Shape == "w")
        {
            bool upper = end.Y < 0;
            return new(upper ? "just_wifi_u" : "just_wifi_d", end * (4.24f / radius),
                Rotation(end) + (upper ? 0 : 180), 6.68f / radius);
        }

        bool arc = last.Shape.StartsWith('>') || last.Shape.StartsWith('<') || last.Shape == "^" ||
            last is { Shape: "P" or "Q", Alpha.middle.source: "9" };
        if (last is { Shape: "SC", Alpha: { } part } &&
            SlideCodeParser.TryParse(part.slideCode, out var code, out _) && code.instructions.Count >= 2)
        {
            var route = code.instructions[^2];
            arc = route.IsOrbit && route.parameter == 9;
        }
        if (arc && end.LengthSquared() > .001f)
        {
            right = end.X * tangent.Y - end.Y * tangent.X >= 0;
            float angle = Rotation(end) + (right ? -22.5f : 22.5f);
            var anchor = Geometry.Polar(float.DegreesToRadians(angle), end.Length() * (4.62f / radius));
            return new(right ? "just_curv_r" : "just_curv_l", anchor, angle, 4.1f / radius);
        }

        // 取末段切线，复合轨迹只在最后一段结算一次。
        var position = end - tangent * (2.05f / radius);
        return new(right ? "just_str_r" : "just_str_l", position,
            float.RadiansToDegrees(MathF.Atan2(tangent.Y, tangent.X)) + (right ? 0 : 180), 4.1f / radius);
    }
}
