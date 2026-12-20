// SPDX-License-Identifier: GPL-3.0-only
// 参考 Jian04/MajdataViewAlpha 82573f7 的 TouchSlideDrop、SelectableOrbitPathGeometry。
// 圆弧与切线在 Y 向上的 4.8 单位坐标系中求解，最后统一映射至编辑器圆盘。
using System.Numerics;
using MajdataCore;

namespace MaiEditor;

public sealed partial class Geometry
{
    public static Vector2 Axis(int lane, bool dZone = false) =>
        Polar((lane - (dZone ? 1 : .5)) * Math.PI / 4);

    public static Vector2 Pad(SlidePositionData position)
    {
        Vector2 p = position.IsKey ? Axis(position.position, position.isDZone) : Key(position.position, position.area.ToString());
        return position.HasCustomRadius && p.LengthSquared() > 0 ? Vector2.Normalize(p) * (position.radius / 4.8f) : p;
    }

    static readonly Vector2 world = new(4.8f, -4.8f);

    static bool Custom(SlidePathSegmentData p) =>
        p.start.IsTouch || p.end.IsTouch || p.start.isDZone || p.end.isDZone ||
        p.start.HasCustomRadius || p.end.HasCustomRadius || p.middle.isDZone || p.middle.IsTouch ||
        p.shape is "P" or "Q" or "rp" or "rq" or "SC" || p.shape.Length > 1 && p.shape[0] is '<' or '>';

    static readonly (int Sensor, Vector2 Center)[] routeSensors = Sensors()
        .Select(s => (NoiseZoneTimeline.SensorIndex(s.zone[0], s.lane), Key(s.lane, s.zone) * world))
        .OrderBy(s => s.Item1).ToArray();

    float[] SensorEntries(Slide slide, float spacing)
    {
        static int Sensor(SlidePositionData p) =>
            NoiseZoneTimeline.SensorIndex(p.IsKey ? p.isDZone ? 'D' : 'A' : p.area, p.position);
        var route = TouchSlideSensorRoute.Build(pts.Select(p => p * world).ToArray(), routeSensors, spacing);
        int first = Sensor(slide.Parts[0].Alpha!.start), last = Sensor(slide.Parts[^1].Alpha!.end);
        if (route.Count == 0 || route[0].Sensor != first) route.Insert(0, new(first, 0));
        if (route[^1].Sensor != last) route.Add(new(last, 1));
        return route.Select(zone => zone.Entry).ToArray();
    }

    // 反向回环从终点借用 pp 或 qq 的原始模板，再倒序行进。
    static Vector2[] TemplatePoints(int from, int to, string shape)
    {
        if (shape is "rp" or "rq")
            return TemplatePoints(to, from, shape == "rp" ? "pp" : "qq").Reverse().ToArray();
        var (key, mirror) = Template(new(shape, from, 0, to, 1));
        var rotation = Matrix3x2.CreateRotation(-(from - (mirror ? 0 : 1)) * MathF.PI / 4);
        var points = new List<Vector2> { Key(from) * world };
        if (templates.TryGetValue(key, out var bars))
            foreach (var row in bars)
                points.Add(Vector2.Transform(new(mirror ? -row[0] : row[0], row[1]), rotation));
        points.Add(Key(to) * world);
        return points.ToArray();
    }

    static IEnumerable<Vector2> AlphaPath(SlidePathSegmentData p, int branch)
    {
        var a = Pad(p.start) * world;
        var b = (branch == 0 ? Pad(p.end) : Axis(p.end.position + branch, p.end.isDZone)) * world;
        int from = p.start.position, to = p.end.position;
        string shape = p.shape;
        switch (shape)
        {
            case "SC":
                var route = new List<Vector2>();
                return SlideCodePathGeometry.TryBuild(p.slideCode, route) ? route : [a, b];
            case "-": return [a, b];
            case "v": return [a, Vector2.Zero, b];
            case "V": return [a, Pad(p.middle) * world, b];
            case "w": return [a, b];
            case "s": case "z":
                return BuildLightningRoute(TemplatePoints(from, (from + 3) % 8 + 1, shape), a, b);
            case "rp": case "rq": case "p": case "q": case "pp": case "qq":
                var template = TemplatePoints(from, to, shape);
                if (Vector2.DistanceSquared(a, template[0]) < .00001f && Vector2.DistanceSquared(b, template[^1]) < .00001f)
                    return template;
                return BuildAdaptiveTangentCircleRoute(template, a, b, shape.Length == 1);
            case "P": case "Q":
                bool left = shape == "P";
                bool numeric = p.middle.source.Length == 1 && char.IsAsciiDigit(p.middle.source[0]);
                int orbit = numeric ? p.middle.source[0] - '0' : p.middle.position;
                if (numeric && orbit is 0 or 9)
                {
                    var points = new List<Vector2>();
                    return SlideCodePathGeometry.AppendSingleOrbit(points, a, b, orbit, left) ? points : [a, b];
                }
                if (p.middle.area == 'C')
                    return BuildAdaptiveTangentCircleRoute(TemplatePoints(from, to, left ? "p" : "q"), a, b, true);
                int start = left ? (orbit + 5) % 8 + 1 : orbit % 8 + 1;
                var side = TemplatePoints(start, (start + 3) % 8 + 1, left ? "pp" : "qq");
                return p.middle.isDZone
                    ? BuildAdaptiveTangentCircleRouteAround(side, a, b, Pad(p.middle) * world)
                    : BuildAdaptiveTangentCircleRoute(side, a, b, false);
            default:
                return Spiral(a, b, from, shape);
        }
    }

    static IEnumerable<Vector2> Spiral(Vector2 a, Vector2 b, int from, string shape)
    {
        int count = Math.Clamp(shape.Length, 1, 64) * 256;
        if (shape.Length == 1 && (a == Vector2.Zero || b == Vector2.Zero))
        {
            Vector2 delta = b - a;
            var handle = (a + b) * .5f + new Vector2(-delta.Y, delta.X) * (shape == "<" ? -.35f : .35f);
            for (int i = 0; i <= count; i++)
            {
                float t = (float)i / count;
                yield return Vector2.Lerp(Vector2.Lerp(a, handle, t), Vector2.Lerp(handle, b, t), t);
            }
            yield break;
        }
        float start = MathF.Atan2(a.Y, a.X);
        double sweep = TouchSlideDirection.Sweep(start, MathF.Atan2(b.Y, b.X), from, shape[0]);
        sweep += Math.Sign(sweep) * Math.Tau * (shape.Length - 1);
        float ra = a.Length(), rb = b.Length();
        for (int i = 0; i <= count; i++)
        {
            float t = (float)i / count;
            double angle = start + t * sweep;
            yield return new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * (ra + t * (rb - ra));
        }
    }
}
