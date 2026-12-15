// 触摸区以同一组边界进行绘制和命中检测，中心两半对应同一 Simai 物件。
using System.Numerics;
namespace MaiEditor;

public record Sensor(string Zone, int Lane, Vector2 Centre, Vector2[] Boundary)
{
    public string Name => Zone + (Lane == 0 ? "" : Lane);
    public static readonly Sensor[] All = Build();
    public static Sensor At(Vector2 point)
    {
        Sensor best = All[0];
        float distance = float.MaxValue;
        foreach (var sensor in All)
        {
            if (sensor.Contains(point))
                return sensor;
            float d = Vector2.DistanceSquared(point, sensor.Centre);
            if (d < distance)
            {
                best = sensor;
                distance = d;
            }
        }
        return best;
    }
    public bool Contains(Vector2 point)
    {
        bool inside = false;
        for (int i = 0, j = Boundary.Length - 1; i < Boundary.Length; j = i++)
        {
            var a = Boundary[i];
            var b = Boundary[j];
            if ((a.Y > point.Y) != (b.Y > point.Y) && point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }
    // 根据用户提供的分区示意图建立八重对称的矢量面板。判定圈半径为 170 个设计单位。
    static Sensor[] Build()
    {
        static Vector2 Rotate(Vector2 v, int step) => Vector2.Transform(v, Matrix3x2.CreateRotation(step * MathF.PI / 4));
        static Vector2[] Sector(float from, float to, params Vector2[] inner)
        {
            var edge = Enumerable.Range(0, 17).Select(i => Geometry.Polar((from + (to - from) * i / 16) * Math.PI / 180, 170));
            return edge.Concat(inner).ToArray();
        }
        var a = Sector(8.5f, 36.5f, new(71, -98), new(49, -98), new(34, -104), new(19, -119));
        var d = Sector(-8.5f, 8.5f, new(19, -119), new(0, -137), new(-19, -119));
        Vector2[] b = [new(2, -80), new(21, -99), new(55, -85), new(55, -67), new(36, -48), new(20, -48), new(2, -66)];
        Vector2[] e = [new(0, -134), new(25, -109), new(0, -84), new(-25, -109)];
        var c = Enumerable.Range(0, 8).SelectMany(i => new[] { Rotate(new(0, -62), i), Rotate(new(19, -45.5f), i) }).ToArray();
        var result = new List<Sensor>();
        foreach (var (zone, lane) in Geometry.Sensors())
        {
            var (polygon, centre) = zone switch
            {
                "A" => (a, new Vector2(55, -134)),
                "B" => (b, new Vector2(30, -72)),
                "D" => (d, new Vector2(0, -159)),
                "E" => (e, new Vector2(0, -109)),
                _ => (c, Vector2.Zero)
            };
            int step = Math.Max(0, lane - 1);
            result.Add(new(zone, lane, Rotate(centre, step) / 170, polygon.Select(p => Rotate(p, step) / 170).ToArray()));
        }
        return result.ToArray();
    }
}
