// 归一化圆盘坐标与按弧长插值的轨迹。
using System.Numerics;
namespace MaiEditor;

public interface ISlidePath
{
    Vector2 Point(double progress);
}
public sealed partial class Geometry : ISlidePath
{
    public static Vector2 Polar(double radians, float radius = 1) => new((float)Math.Sin(radians) * radius, -(float)Math.Cos(radians) * radius);
    public static Vector2 Key(int lane, string zone = "") => Polar((lane - (zone is "D" or "E" ? 1 : .5)) * Math.PI / 4, zone switch { "C" => 0, "B" => 2.3f / 4.8f, "E" => 3f / 4.8f, "A" or "D" => 4.1f / 4.8f, _ => 1 });
    public static (float Angle, double Sweep) EachArc(int from, int to)
    {
        int steps = (to - from + 12) % 8 - 4;
        return ((from + Math.Min(0, steps) - .5f) * 45, Math.Abs(steps) / 8d);
    }
    public static IEnumerable<(string zone, int lane)> Sensors()
    {
        yield return ("C", 0);
        foreach (var z in new[] { "A", "B", "D", "E" })
            for (int l = 1; l <= 8; l++)
                yield return (z, l);
    }
    // 数据由 tools/ReadSlideGeometry.ps1 从 MajdataView 的 SlidePrefab 提取。
    static readonly Dictionary<string, float[][]> templates = ReadTemplates();
    static Dictionary<string, float[][]> ReadTemplates()
    {
        using var stream = typeof(Geometry).Assembly.GetManifestResourceStream("SlideGeometry.json")!;
        return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, float[][]>>(stream)!;
    }
    public readonly record struct Bar(Vector2 Position, float Angle, double Progress, int Wifi, int Part = 0);
    public List<Bar> Bars { get; } = [];
    static (string key, bool mirror) Template(Segment s)
    {
        int end = (s.To - s.From + 8) % 8 + 1;
        bool top = s.From is 1 or 2 or 7 or 8;
        bool mirror = s.Shape switch
        {
            "q" or "qq" or "z" => true,
            "V" => (s.Via - s.From + 8) % 8 == 2,
            "^" => end > 5,
            ">" => !top,
            "<" => top,
            _ => false
        };
        if (mirror && end != 1)
            end = 10 - end;
        return (s.Shape switch
        {
            "-" => "line" + end,
            "v" => "v" + end,
            "V" => "l" + end,
            "p" or "q" => "pq" + end,
            "pp" or "qq" => "ppqq" + end,
            "s" or "z" => "s",
            "w" => "wifi",
            _ => "circle" + end
        }, mirror);
    }
    readonly List<Vector2> pts = [];
    readonly List<double> weights = [];
    public double Length
    {
        get; private set;
    }
    public Geometry(Slide slide, int branch = 0)
    {
        var anchors = new List<(int index, float angle, int wifi, int part)>();
        var sampled = new List<(double start, double end, double length, int part)>();
        for (int part = 0; part < slide.Parts.Count; part++)
        {
            var s = slide.Parts[part];
            var a = Key(s.From);
            var b = Key(s.To + branch);
            int start = pts.Count;
            double previous = Length;
            void Add(Vector2 p)
            {
                double d = pts.Count == 0 ? 0 : Vector2.Distance(pts[^1], p);
                if (pts.Count > 0 && d < 1e-6)
                    return;
                Length += d;
                pts.Add(p);
                weights.Add(Length);
            }
            bool custom = s.Alpha is { } data && Custom(data);
            if (custom)
            {
                foreach (Vector2 point in AlphaPath(s.Alpha!, branch))
                    Add(point / world);
            }
            else
            {
                Add(a);
                var (key, mirror) = Template(s);
                if (branch == 0 && templates.TryGetValue(key, out var bars))
                {
                    float rotation = 45 * (s.From - (mirror ? 0 : 1));
                    var matrix = Matrix3x2.CreateRotation(rotation * MathF.PI / 180);
                    for (int j = 0; j < bars.Length; j++)
                    {
                        var row = bars[j];
                        var local = new Vector2(mirror ? -row[0] : row[0], -row[1]) / 4.8f;
                        Add(Vector2.Transform(local, matrix));
                        float angle = rotation + (mirror ? row[2] : -row[2]);
                        anchors.Add((pts.Count - 1, angle, s.Shape == "w" ? j : -1, part));
                    }
                }
                else if (s.Shape == "V")
                    Add(Key(s.Via));
                Add(b);
            }
            if (!slide.Shared)
            {
                double t0 = start == 0 ? 0 : weights[start - 1];
                for (int i = start; i < weights.Count; i++)
                    weights[i] = t0 + s.Duration * (weights[i] - previous) / Math.Max(.000001, Length - previous);
            }
            if (custom && start < pts.Count)
                sampled.Add((start == 0 ? 0 : weights[start - 1], weights[^1], Length - previous, part));
        }
        if (weights.Count == 0 || weights[^1] <= 0) return;
        foreach (var (i, raw, wifi, part) in anchors)
        {
            float angle = raw;
            if (wifi < 0)
            {
                // 贴图的箭头朝左。预制体的欧拉角提示不一定等于实际旋转，直接沿采样轨迹求切线。
                var before = pts[i] - pts[Math.Max(0, i - 1)];
                var after = pts[Math.Min(i + 1, pts.Count - 1)] - pts[i];
                var tangent = before + after;
                if (tangent.LengthSquared() < 1e-9f)
                    tangent = after;
                angle = MathF.Atan2(-tangent.Y, -tangent.X) * 180 / MathF.PI;
            }
            Bars.Add(new(pts[i], angle, weights[i] / weights[^1], wifi, part));
        }
        // 导星按完整折线行走，箭头单独按弧长分布，不会切掉转角。
        foreach (var span in sampled)
        {
            int count = Math.Clamp((int)Math.Round(span.length * 4.8 / .35), 2, 4096);
            for (int j = 1; j < count; j++)
            {
                double progress = (span.start + (span.end - span.start) * j / count) / weights[^1];
                double delta = .25 * (span.end - span.start) / (weights[^1] * count);
                var v = Point(progress + delta) - Point(progress - delta);
                float angle = MathF.Atan2(-v.Y, -v.X) * 180 / MathF.PI;
                Bars.Add(new(Point(progress), angle, progress, -1, span.part));
            }
        }
        if (sampled.Count > 0) Bars.Sort((a, b) => a.Progress.CompareTo(b.Progress));
    }
    public Vector2 Point(double progress)
    {
        if (weights.Count == 0) return Vector2.Zero;
        if (!double.IsFinite(progress) || progress <= 0 || weights[^1] <= 0) return pts[0];
        if (progress >= 1) return pts[^1];
        double at = progress * weights[^1];
        int i = weights.BinarySearch(at);
        if (i >= 0)
            return pts[i];
        i = ~i;
        return Vector2.Lerp(pts[i - 1], pts[i], (float)((at - weights[i - 1]) / (weights[i] - weights[i - 1])));
    }
}
