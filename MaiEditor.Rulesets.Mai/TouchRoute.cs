namespace MaiEditor;

// 触摸区与画笔共用渲染模板。A 区留作起点和终点，其余区域按经过顺序匹配。
public sealed class TouchRoute
{
    sealed record Path(Segment Part, Sensor[] Via, double Length);
    readonly record struct Candidate(Path Path, int Next, int Skipped)
    {
        public bool Finishable => Path.Part.Shape != "w" || Next == Path.Via.Length;
        public double Score => !Finishable ? double.PositiveInfinity : Skipped * .34 + Path.Length + (Path.Part.Shape switch
        {
            "v" => .20,
            "w" => .40,
            _ => 0
        });
    }
    static readonly Dictionary<int, Sensor> endpoints = Sensor.All.Where(s => s.Zone == "A").ToDictionary(s => s.Lane);
    static readonly Lazy<ILookup<int, Path>> paths = new(BuildPaths);
    static ILookup<int, Path> BuildPaths()
    {
        var result = new List<Path>();
        foreach (var (part, points, length) in SlideBrush.Templates)
        {
            // 扇形可依次点击盘心与两翼，左右顺序均可。
            if (part.Shape == "w")
            {
                var centre = Sensor.All.Single(s => s.Zone == "C");
                var left = Sensor.All.Single(s => s.Zone == "B" && s.Lane == (part.To + 6) % 8 + 1);
                var right = Sensor.All.Single(s => s.Zone == "B" && s.Lane == part.To % 8 + 1);
                result.Add(new(part, [centre, left, right], length));
                result.Add(new(part, [centre, right, left], length));
                continue;
            }
            var via = new List<Sensor>();
            foreach (var point in points)
            {
                var cell = Sensor.At(point);
                if (cell.Zone != "A" && cell != via.LastOrDefault())
                    via.Add(cell);
            }
            result.Add(new(part, via.ToArray(), length));
        }
        return result.ToLookup(p => p.Part.From);
    }

    readonly Dictionary<Sensor, List<Candidate>> options = [];
    public IReadOnlyList<Sensor> Waypoints
    {
        get;
    }
    public Segment? Preview
    {
        get;
    }
    public TouchRoute? Previous
    {
        get;
    }
    public int From
    {
        get;
    }

    public TouchRoute(int from, bool first) : this(from, paths.Value[from]
        .Where(p => first || p.Part.Shape != "w").Select(p => new Candidate(p, 0, 0)), null, null)
    {
    }

    TouchRoute(int from, IEnumerable<Candidate> matches, TouchRoute? previous, Sensor? selected)
    {
        From = from;
        Previous = previous;
        Waypoints = previous == null ? [] : [.. previous.Waypoints, selected!];
        void Offer(Sensor cell, Candidate candidate)
        {
            if (!options.TryGetValue(cell, out var list))
                options[cell] = list = [];
            list.Add(candidate);
        }
        foreach (var match in matches)
        {
            var path = match.Path;
            if (selected != null && match.Finishable)
                Preview ??= path.Part;
            if ((selected != null || path.Part.To != from) && match.Finishable)
                Offer(endpoints[path.Part.To], match);
            // 可略过一个相邻区。例如 A1 可直接点 C，无需先点 B1。
            int lookAhead = path.Part.Shape == "w" ? 1 : 2;
            for (int i = match.Next; i < Math.Min(match.Next + lookAhead, path.Via.Length); i++)
            {
                var next = path.Via[i];
                if (next != selected)
                    Offer(next, new(path, i + 1, match.Skipped + i - match.Next));
            }
        }
        foreach (var (cell, list) in options)
        {
            list.Sort((a, b) => a.Score.CompareTo(b.Score));
            if (selected == null && cell.Zone == "A")
            {
                int distance = Math.Abs(from - cell.Lane);
                string shape = distance is 1 or 7 ? "^" : "-";
                int index = list.FindIndex(m => m.Path.Part.Shape == shape);
                if (index > 0)
                    (list[0], list[index]) = (list[index], list[0]);
            }
        }
    }

    public Segment? At(Sensor cell) => options.TryGetValue(cell, out var list) ? list[0].Path.Part : null;
    public TouchRoute? Through(Sensor cell) =>
        cell.Zone != "A" && options.TryGetValue(cell, out var list) ? new(From, list, this, cell) : null;
}
