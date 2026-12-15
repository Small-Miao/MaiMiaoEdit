using System.Numerics;

namespace MaiEditor;

// 以判定圈半径为单位。等弧长采样消除鼠标速度和事件频率的影响。
public static class SlideBrush
{
    public readonly record struct Match(Segment Part, double Error);
    const int intervals = 48;
    static readonly Lazy<Dictionary<(int, int), List<(Segment Part, Vector2[] Points, double Length)>>> templates = new(Build);

    static Dictionary<(int, int), List<(Segment, Vector2[], double)>> Build()
    {
        var result = new Dictionary<(int, int), List<(Segment, Vector2[], double)>>();
        for (int from = 1; from <= 8; from++)
            for (int to = 1; to <= 8; to++)
            {
                var options = result[(from, to)] = [];
                void Add(string shape, int via = 0)
                {
                    var part = new Segment(shape, from, via, to, 1);
                    var path = new Geometry(new Slide(0, [part], false, false));
                    if (path.Bars.Count == 0)
                        return;
                    var points = Enumerable.Range(0, intervals + 1).Select(i => path.Point(i / (double)intervals)).ToArray();
                    // 短弧同时可写作 ^ 和 < 或 >。同一路径只展示一次。
                    if (shape is "<" or ">" && options.Any(x => x.Item1.Shape == "^" &&
                        Vector2.DistanceSquared(points[intervals / 2], x.Item2[intervals / 2]) < .001f))
                        return;
                    options.Add((part, points, path.Length));
                }
                int d = (to - from + 8) % 8;
                if (d is >= 2 and <= 6)
                    Add("-");
                if (d is not (0 or 4))
                    Add("^");
                Add("<");
                Add(">");
                if (d == 4)
                {
                    Add("s");
                    Add("z");
                    Add("w");
                }
                else
                    Add("v");
                foreach (var shape in new[] { "p", "q", "pp", "qq" })
                    Add(shape);
                foreach (var via in new[] { (from + 1) % 8 + 1, (from + 5) % 8 + 1 })
                    if (via != to)
                        Add("V", via);
            }
        return result;
    }

    internal static IEnumerable<(Segment Part, Vector2[] Points, double Length)> Templates =>
        templates.Value.Values.SelectMany(set => set);

    public static Match[] Recognize(IReadOnlyList<Vector2> stroke, int from, int to, bool first)
    {
        if (stroke.Count < 2 || !templates.Value.TryGetValue((from, to), out var candidates))
            return [];
        var lengths = new double[stroke.Count];
        for (int i = 1; i < stroke.Count; i++)
            lengths[i] = lengths[i - 1] + Vector2.Distance(stroke[i - 1], stroke[i]);
        double length = lengths[^1];
        if (!double.IsFinite(length) || length < .42 || length > 13)
            return [];
        var points = new Vector2[intervals + 1];
        int edge = 1;
        for (int i = 0; i <= intervals; i++)
        {
            double at = length * i / intervals;
            while (edge < lengths.Length - 1 && lengths[edge] < at)
                edge++;
            points[i] = Vector2.Lerp(stroke[edge - 1], stroke[edge],
                (float)((at - lengths[edge - 1]) / Math.Max(1e-8, lengths[edge] - lengths[edge - 1])));
        }
        // 穿过盘心后扫过扇形两翼，最后在对键收笔。纯直线仍优先匹配直轨。
        bool fan = false;
        if (first && Math.Abs(from - to) == 4 && length is > 3.2 and < 6.8)
        {
            bool crossed = false, left = false, right = false;
            var a = Geometry.Key(to - 1);
            var b = Geometry.Key(to + 1);
            foreach (var p in points)
            {
                if (!crossed)
                {
                    crossed = p.LengthSquared() < .12f;
                    continue;
                }
                left |= Vector2.DistanceSquared(p, a) < .12f;
                right |= Vector2.DistanceSquared(p, b) < .12f;
            }
            fan = left && right;
        }
        var scores = new List<Match>();
        foreach (var (part, reference, distance) in candidates)
        {
            if (!first && part.Shape == "w")
                continue;
            double error = 0;
            for (int i = 0; i <= intervals; i++)
                error += Vector2.DistanceSquared(points[i], reference[i]);
            // 扇形和对径直线的中线重合，优先直线，保留扇形候选。
            double score = Math.Sqrt(error / points.Length) + .045 * Math.Abs(length - distance);
            scores.Add(new(part, part.Shape != "w" ? score : fan ? 0 : score + .06));
        }
        return scores.OrderBy(s => s.Error).ToArray();
    }
}
