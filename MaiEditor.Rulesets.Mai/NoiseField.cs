// SPDX-License-Identifier: GPL-3.0-only
// 移植 Jian04/MajdataViewAlpha 82573f7 的 NoiseZoneController。按谱面时间求值，前后拖动不依赖上一帧。
using System.Numerics;
using MajdataCore;

namespace MaiEditor;

public sealed record NoisePatch(int Sensor, Note Note, Vector2[] Points, Vector4 Color, float Flash = 0);
public sealed record NoiseFrame(NoisePatch[] Warnings, NoisePatch[] Borders, NoisePatch[] Active)
{
    public static readonly NoiseFrame Empty = new([], [], []);

    // 两个渲染器使用同一个三角扇和内描边网格。负闪烁值标识不采样噪声的边。
    public void VisitWarnings(Action<NoisePatch, Vector2, Vector2, Vector2, float> triangle)
    {
        foreach (var patch in Warnings)
        {
            var poly = patch.Points;
            var first = poly[0];
            for (int i = 1; i + 1 < poly.Length; i++)
                triangle(patch, first, poly[i], poly[i + 1], patch.Flash);
        }
        foreach (var border in Borders)
        {
            var points = border.Points;
            var previous = Inset(points, points.Length - 1);
            for (int i = 0; i < points.Length; i++)
            {
                var next = Inset(points, i);
                triangle(border, previous.Outer, next.Outer, next.Inner, -1);
                triangle(border, previous.Outer, next.Inner, previous.Inner, -1);
                previous = next;
            }
        }

        (Vector2 Outer, Vector2 Inner) Inset(Vector2[] points, int i)
        {
            var p = points[i];
            var a = p - points[(i + points.Length - 1) % points.Length];
            var b = points[(i + 1) % points.Length] - p;
            if (a.LengthSquared() < 1e-10f || b.LengthSquared() < 1e-10f) return (p, p);
            var n1 = Vector2.Normalize(new Vector2(-a.Y, a.X));
            var n2 = Vector2.Normalize(new Vector2(-b.Y, b.X));
            var sum = n1 + n2;
            var normal = sum.LengthSquared() > .000001f ? Vector2.Normalize(sum) : n2;
            return (p, p + normal * (.022f / Math.Max(.35f, Vector2.Dot(normal, n2))));
        }
    }
}

public sealed class NoiseField
{
    // SampleScene 的 33 个 Sensor 在同一个 RectTransform 内，顺序为 A、B、C、D、E。
    // 物件的落点和感应器的中心有差异。这里采用场景坐标并把 Y 轴转到屏幕方向。
    public const float Radius = 4.8f;
    static readonly Vector2[] centres = Array.ConvertAll<Vector2, Vector2>(
    [
        new(55.06f, -133.32f), new(133.54f, -54.89f), new(133.63f, 54.82f),
        new(54.54f, 133.257f), new(-55.53f, 133.38f), new(-133.55f, 54.89f),
        new(-133.25f, -55.62f), new(-55.94f, -133.65f), new(27.515015f, -66.41601f),
        new(66.416f, -27.515f), new(66.419f, 27.507f), new(27.515f, 66.416f),
        new(-27.507f, 66.419f), new(-66.416f, 27.515f), new(-66.419f, -27.507f),
        new(-27.515f, -66.416f), new(0f, 0.063451f), new(0.000060697f, -149.97f),
        new(106.04f, -106.04f), new(149.97f, 0.000061035156f), new(106.04f, 106.04f),
        new(0.000061035f, 149.97f), new(-106.04f, 106.04f), new(-149.96991f, 0.000061035156f),
        new(-106.04f, -106.04f), new(0.000061035f, -103.99f), new(73.532f, -73.532f),
        new(103.99f, 0.000061035f), new(73.532f, 73.532f), new(0.000061035f, 103.99f),
        new(-73.532f, 73.532f), new(-103.99f, 0.000061035f), new(-73.532f, -73.532f),
    ], p => p * .0295406f);
    static readonly List<Vector2>[] cells = NoiseZoneGeometry.BuildCells(centres, Radius);
    public static Vector2 Centre(int id) => centres[id];

    readonly AlphaPlayback playback;
    readonly NoiseZoneTimeline timeline;
    readonly NoteWindow visible;
    readonly Note?[] selected = new Note?[33];
    readonly bool[] warnings = new bool[33];
    readonly float[] alpha = new float[33], shine = new float[33];
    readonly List<Vector2>[] scaledCells = new List<Vector2>[33];
    readonly (Vector2 Size, Vector4 Color, bool Custom)[] styles = new (Vector2, Vector4, bool)[33];

    public NoiseField(AlphaPlayback playback, int? stream = null)
    {
        this.playback = playback;
        var events = playback.NoiseNotes.Where(n => stream == null || n.Stream == stream)
            .Select(n => (Note: n, Id: NoiseZoneTimeline.SensorIndex(n.Zone[0], n.Lane)))
            .Where(item => item.Id >= 0).ToArray();
        visible = new(events.Select(e => e.Note).ToList(), playback.VisibleFrom);
        timeline = playback.Noise;
        if (stream != null)
        {
            // 单流编辑时，其他流的同位置噪域不能延长当前事件，也不能占用相邻边。
            timeline = new();
            timeline.Configure(events.Select(e => new NoiseZoneEvent(e.Id, e.Note.Time / 1000, e.Note.Hold / 1000, 0)));
        }
    }

    public NoiseFrame Sample(double ms)
    {
        var candidates = visible.At(ms, .001);
        if (candidates.IsEmpty) return NoiseFrame.Empty;
        Array.Clear(selected);
        Array.Clear(alpha);
        Array.Clear(warnings);
        Array.Clear(shine);
        double time = ms / 1000;
        bool any = false;
        foreach (var note in candidates)
        {
            if (time >= note.Time / 1000 + note.Hold / 1000) continue;
            int id = NoiseZoneTimeline.SensorIndex(note.Zone[0], note.Lane);
            bool begun = ms >= note.Time;
            if (!begun)
            {
                float progress = playback.Position(note, ms).TouchProgress;
                if (progress < 0) continue;
                alpha[id] = Math.Max(alpha[id], 1 - .55f * progress);
            }
            // 同区重叠时取最近开始的事件，其次取即将出现的第一个事件。
            var old = selected[id];
            if (old == null || (begun ? old.Time > ms || note.Time >= old.Time : note.Time < old.Time))
                selected[id] = note;
            any = true;
        }
        if (!any) return NoiseFrame.Empty;

        List<NoisePatch> fills = [], edges = [], active = [];
        bool warning = false;
        for (int id = 0; id < 33; id++)
        {
            if (selected[id] is not { } note) continue;
            styles[id] = playback.NoiseStyle(note, ms);
            if (timeline.TryGetVisualSpan(id, time, out double start, out double end))
                FillActive(id, note, time, start, end, active);
            else if (alpha[id] > 0)
            {
                warning = warnings[id] = true;
                shine[id] = (float)(.06 * (1 + .5 * Math.Sin(time * 37.9)));
                var polygon = scaledCells[id] ??= [];
                polygon.Clear();
                foreach (var p in cells[id]) polygon.Add(Scale(p, id));
            }
        }
        if (warning)
        {
            NoiseZoneGeometry.MergeWarningLevels(cells, centres, warnings, Radius, alpha, shine);
            for (int i = 0; i < 33; i++)
            {
                if (!warnings[i]) continue;
                var (_, color, custom) = styles[i];
                var tint = custom ? color : Vector4.One;
                tint.W = alpha[i] * color.W;
                fills.Add(new(i, selected[i]!, scaledCells[i].ToArray(), tint, shine[i] * color.W));
            }
            foreach (var contour in NoiseZoneGeometry.UnionContours(scaledCells, centres, warnings, Radius))
            {
                int i = contour.Sensor;
                var (_, color, custom) = styles[i];
                float flash = .35f * MathF.Pow(Math.Clamp(shine[i] / .09f, 0, 1), 2);
                var tint = Vector4.Lerp(custom ? color : new(1, .33018857f, .33018857f, 1), Vector4.One, flash);
                tint.W = alpha[i] * color.W;
                edges.Add(new(i, selected[i]!, contour.Points.ToArray(), tint));
            }
        }
        return new(fills.ToArray(), edges.ToArray(), active.ToArray());
    }

    Vector2 Scale(Vector2 point, int id) => centres[id] + (point - centres[id]) * styles[id].Size;

    void FillActive(int id, Note note, double time, double start, double end, List<NoisePatch> output)
    {
        void Add(List<Vector2> polygon)
        {
            if (polygon.Count < 3 || styles[id].Size.X == 0 || styles[id].Size.Y == 0) return;
            var points = new Vector2[polygon.Count];
            for (int i = 0; i < points.Length; i++) points[i] = Scale(polygon[i], id);
            output.Add(new(id, note, points, styles[id].Color));
        }

        // 短脉冲完整亮起。较长的区域从先亮的相邻边扩张或收回，孤立区域向自身中心消退。
        var cell = cells[id];
        double transition = end - start <= .25 ? 0 : Math.Min(.24, (end - start) * .3);
        bool entering = time < start + transition, leaving = time > end - transition;
        bool anchored = false;
        if (entering || leaving)
        {
            double boundary = entering ? start : end;
            float progress = (float)((entering ? time - start : end - time) / transition);
            for (int i = 0; i < cell.Count; i++)
            {
                var a = cell[i];
                var b = cell[(i + 1) % cell.Count];
                int neighbour = NoiseZoneGeometry.EdgeNeighbor(id, a, b, centres, Radius);
                if (!timeline.TryGetActiveSpan(neighbour, boundary, out double began, out _) || began >= boundary) continue;
                Add(NoiseZoneGeometry.GrowFromEdge(cell, a, b, progress));
                anchored = true;
            }
        }
        if (!anchored) Add(leaving ? NoiseZoneGeometry.ShrinkToCenter(cell, centres[id], (float)((end - time) / transition)) : cell);
    }
}
