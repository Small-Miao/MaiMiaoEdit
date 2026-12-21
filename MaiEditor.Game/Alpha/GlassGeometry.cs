// SPDX-License-Identifier: GPL-3.0-only
// 移植自 Jian04/MajdataViewAlpha 82573f7 的 Assets/Scripts/UI/AlphaGlassMesh.cs。
using System.Runtime.InteropServices;
#if !WEB
using osu.Framework.Graphics.Rendering.Vertices;
using osuTK.Graphics.ES30;
#endif
using Point = System.Numerics.Vector2;
using Data = System.Numerics.Vector4;

namespace MaiEditor;

// 把正面、背面和侧面的法线压成平面法线与面朝向，顶点着色器恢复三维法线。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
#if WEB
internal readonly record struct GlassVertex(Data Point, Data Shard, Data Surface);
#else
internal readonly record struct GlassVertex(
    [field: VertexMember(4, VertexAttribPointerType.Float)] Data Point,
    [field: VertexMember(4, VertexAttribPointerType.Float)] Data Shard,
    [field: VertexMember(4, VertexAttribPointerType.Float)] Data Surface) : IVertex;
#endif

internal static class GlassGeometry
{
    public static readonly GlassVertex[] Vertices = Build();

    static GlassVertex[] Build()
    {
        // 同一首谱暂停、回拖以及再次打开时，裂纹拓扑不随帧号或窗口尺寸变化。
        var random = new Random(6173);
        float Next() => (float)random.NextDouble();
        var sites = new List<Point>(66);
        for (int attempt = 0; attempt < 2000 && sites.Count < 66; attempt++)
        {
            float angle = Next() * MathF.Tau;
            float distance = MathF.Pow(Next(), .8f) * .78f;
            var site = new Point(MathF.Cos(angle), MathF.Sin(angle)) * distance;
            if (MathF.Abs(site.X) > .5f || MathF.Abs(site.Y) > .5f) continue;
            float spacing = .022f + distance * .14f;
            if (!sites.Exists(p => Point.DistanceSquared(p, site) < spacing * spacing)) sites.Add(site);
        }

        List<GlassVertex> vertices = [];
        foreach (var site in sites)
        {
            List<Point> cell = [new(-.5f, -.5f), new(.5f, -.5f), new(.5f, .5f), new(-.5f, .5f)];
            foreach (var other in sites)
                if (other != site) cell = Bisect(cell, other - site, (site + other) * .5f);
            if (cell.Count < 3) continue;
            var polygon = ChipEdges(cell);
            Point center = default;
            foreach (var point in polygon) center += point;
            center /= polygon.Count;
            float area = 0;
            for (int i = 0; i < polygon.Count; i++)
                area += Cross(polygon[i] - center, polygon[(i + 1) % polygon.Count] - center) * .5f;
            float radius = MathF.Sqrt(MathF.Max(area, 0));
            var shard = new Data(center, Next(), radius);
            float depth = .012f + .04f * Math.Clamp(radius / .14f, 0, 1);

            for (int i = 0; i < polygon.Count; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Count];
                var edge = b - a;
                float length = edge.Length();
                if (length < .000001f) continue;
                var bevel = new Point(edge.Y, -edge.X) / length;
                float height = Cross(edge, center - a) / length;
                void Vertex(Point p, float z, float distance, float facing) =>
                    vertices.Add(new(new Data(p, z, distance), shard, new Data(bevel, facing, facing == 0 ? 1 : 0)));

                Vertex(center, 0, height, 1);
                Vertex(a, 0, 0, 1);
                Vertex(b, 0, 0, 1);
                Vertex(center, -depth, height, -1);
                Vertex(b, -depth, 0, -1);
                Vertex(a, -depth, 0, -1);
                Vertex(a, 0, 0, 0);
                Vertex(a, -depth, depth, 0);
                Vertex(b, 0, 0, 0);
                Vertex(b, 0, 0, 0);
                Vertex(a, -depth, depth, 0);
                Vertex(b, -depth, depth, 0);
            }
        }
        return vertices.ToArray();
    }

    static float Cross(Point a, Point b) => a.X * b.Y - a.Y * b.X;

    static List<Point> Bisect(List<Point> polygon, Point normal, Point midpoint)
    {
        if (polygon.Count == 0) return polygon;
        var result = new List<Point>(polygon.Count + 1);
        var previous = polygon[^1];
        float d = Point.Dot(previous - midpoint, normal);
        foreach (var point in polygon)
        {
            float next = Point.Dot(point - midpoint, normal);
            if (d <= 0 != (next <= 0)) result.Add(previous + (point - previous) * (d / (d - next)));
            if (next <= 0) result.Add(point);
            previous = point;
            d = next;
        }
        return result;
    }

    static List<Point> ChipEdges(List<Point> cell)
    {
        // 相邻碎片沿着共享边采用同一组折点，未飞散时不会产生缝隙。
        List<Point> polygon = [];
        for (int i = 0; i < cell.Count; i++)
        {
            var a = cell[i];
            var b = cell[(i + 1) % cell.Count];
            polygon.Add(a);
            if (MathF.Abs(a.X) == .5f && a.X == b.X || MathF.Abs(a.Y) == .5f && a.Y == b.Y) continue;
            bool reverse = a.X > b.X || a.X == b.X && a.Y > b.Y;
            var direction = reverse ? a - b : b - a;
            float length = direction.Length();
            int count = Math.Clamp((int)MathF.Ceiling(length / .04f), 1, 6);
            if (count == 1) continue;
            var normal = new Point(-direction.Y, direction.X) / length;
            float seed = MathF.Round((a.X + b.X) * 10000) * .173f + MathF.Round((a.Y + b.Y) * 10000) * .317f;
            for (int part = 1; part < count; part++)
            {
                float t = (float)part / count;
                float u = reverse ? 1 - t : t;
                float chip = MathF.Sin(seed + u * 37) * MathF.Sin(u * MathF.PI) * Math.Min(.003f, length * .035f);
                polygon.Add(a + (b - a) * t + normal * chip);
            }
        }
        return polygon;
    }
}
