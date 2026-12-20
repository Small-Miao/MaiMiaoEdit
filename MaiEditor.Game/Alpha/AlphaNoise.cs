using MajdataCore;
using Point = System.Numerics.Vector2;

namespace MaiEditor;

public partial class Studio
{
    static readonly Point[] noiseCentres = Geometry.Sensors()
        .OrderBy(p => NoiseZoneTimeline.SensorIndex(p.zone[0], p.lane))
        .Select(p => Geometry.Key(p.lane, p.zone) * 4.8f).ToArray();
    static readonly List<Point>[] noiseCells = NoiseZoneGeometry.BuildCells(noiseCentres, 4.8f);
    readonly Note?[] activeNoise = new Note?[33];
    readonly bool[] noiseFlags = new bool[33];
    readonly float[] noiseAlpha = new float[33], noiseShine = new float[33];

    void DrawNoise(Chart map, AlphaPlayback sampler, double ms)
    {
        Array.Clear(activeNoise);
        Array.Clear(noiseFlags);
        Array.Clear(noiseAlpha);
        Array.Clear(noiseShine);
        bool any = false;
        foreach (var n in map.Notes)
        {
            if (!n.Noise || n.End < ms) continue;
            int id = NoiseZoneTimeline.SensorIndex(n.Zone[0], n.Lane);
            if (id < 0 || noiseFlags[id]) continue;
            float progress = sampler.Position(n, ms).TouchProgress;
            if (progress < 0) continue;
            activeNoise[id] = n;
            any = noiseFlags[id] = true;
            noiseAlpha[id] = Math.Clamp(progress * 3, 0, 1);
            noiseShine[id] = sampler.Noise.WarningShine(id, ms / 1000);
        }
        if (!any) return;
        NoiseZoneGeometry.MergeWarningLevels(noiseCells, noiseCentres, noiseFlags, 4.8f, noiseAlpha, noiseShine);
        for (int id = 0; id < 33; id++)
        {
            if (activeNoise[id] is not { } n) continue;
            var shape = noiseCells[id];
            var pos = OnDisc(noiseCentres[id] / 4.8f);
            var style = sampler.Style(n, ms);
            bool live = sampler.Noise.IsBlocked(id, ms / 1000);
            int start = used;
            float opacity = live ? .43f + .08f * MathF.Sin((float)(ms * .047)) : noiseShine[id];
            const int extent = 720;
            var mask = Paint("alphaNoise" + id, extent, extent, g =>
            {
                var polygon = shape.Select(p => new D.PointF(extent / 2 + p.X * 75, extent / 2 + p.Y * 75)).ToArray();
                g.FillPolygon(Raster.Brushes.White, polygon);
            });
            Draw(mask, centre.X, centre.Y, 2 * R, 2 * R, "FF315A", opacity);
            if (live)
            {
                // 水平扫描线按谱面时间变化，暂停后画面稳定。每条扫描线裁剪在分区多边形内。
                float top = shape.Min(v => v.Y), height = shape.Max(v => v.Y) - top;
                for (int k = 0; k < 11; k++)
                {
                    float y = top + height * ((k * .091f + (float)Math.Abs(ms % 620 / 620)) % 1);
                    float left = 5, right = -5;
                    for (int j = 0; j < shape.Count; j++)
                    {
                        var a = shape[j];
                        var b = shape[(j + 1) % shape.Count];
                        if ((a.Y > y) == (b.Y > y)) continue;
                        float x = a.X + (b.X - a.X) * (y - a.Y) / (b.Y - a.Y);
                        left = Math.Min(left, x);
                        right = Math.Max(right, x);
                    }
                    if (right <= left) continue;
                    Line(OnDisc(new Point(left, y) / 4.8f), OnDisc(new Point(right, y) / 4.8f),
                        k % 4 == 0 ? R * .016f : 1.5f, k % 2 == 0 ? "FF2344" : "FF9AA9", .34f);
                }
            }
            for (int i = 0; i < shape.Count; i++)
            {
                var a = shape[i];
                var b = shape[(i + 1) % shape.Count];
                if (NoiseZoneGeometry.IsUnionBoundary(id, a, b, noiseCentres, noiseFlags, 4.8f))
                    Line(OnDisc(a / 4.8f), OnDisc(b / 4.8f), Math.Max(1.5f, R * .009f), "FF3556", noiseAlpha[id]);
            }
            StyleSprites(start, pos, style, flat: true);
            if (style.Opacity > 0) targets.Add((pos, n));
            if (!full && selected.Contains(n)) Ring(pos.X, pos.Y, R * .12f, bright, 12);
        }
    }
}
