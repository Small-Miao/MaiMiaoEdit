using System.Numerics;
using System.Text.RegularExpressions;

namespace MaiEditor;

public sealed record AlphaComparison(bool Equal, int Notes, long Samples, double MaxTimeDelta,
    double MaxValueDelta, string Reason = "", int Source = -1)
{
    internal Note[] PairedNotes { get; init; } = [];
    public int StackedBeats { get; init; }
    public int ConcurrentImages { get; init; }
    public int InvisibleReorders { get; init; }

    public void Require()
    {
        if (!Equal) throw new AlphaSourceException(Source, "编译回读不一致 · " + Reason);
    }
}

public static partial class EquivalenceVerifier
{
    // 同一时刻出现的重复贴图须保持层叠顺序。按稳定原位置匹配同类对象，允许无关类型换轨。
    static readonly Regex timing = new(@"\[(?:(?:[\d.]+##)?(?:[\d.]*#)?[\d.]+(?::[\d.]+)?)\]",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    static string Identity(Note n) => timing.Replace(n.Raw, "[]");
    static IEnumerable<AlphaToken> Shared(Chart chart) => chart.Alpha!.Tokens.Where(t =>
        ScoreNotation.Global(t) || t.Name != "叠加流" && t.Directive.kind != default).OrderBy(t => t.Time);
    static bool EachSensitive(Chart c) => c.Alpha!.Tokens.Any(t => t.Name != "叠加流" && t.Raw.Contains("each", StringComparison.OrdinalIgnoreCase));
    static Dictionary<int,double[]> Boundaries(Chart chart) => chart.Alpha!.Tokens
        .Where(t => t.Name is "ALPHAV" or "ANGLEV" or "SIZEV" or "COLORV" or "SV" or "HS" or "SPAWN" or "DESTROY")
        .GroupBy(t => t.Stream).ToDictionary(t => t.Key, t => t.Select(e => e.Time).Distinct().Order().ToArray());

    public static AlphaComparison Compare(Chart original, Chart compiled, int[]? allocation = null,
        IReadOnlyDictionary<int,int>? moved = null)
    {
        double maxTime = 0, maxValue = 0;
        int count = 0;
        long samples = 0;
        AlphaComparison Fail(string reason, int source = 0) => new(false, count, samples, maxTime, maxValue, reason, source);
        if (original.Errors.Count != 0 || compiled.Errors.Count != 0) return Fail("输入或输出含有语法错误");
        if (original.Alpha == null || compiled.Alpha == null) return Fail("请使用 Alpha 时间轴回读");
        if (original.Notes.Count != compiled.Notes.Count) return Fail($"物件数 {original.Notes.Count} → {compiled.Notes.Count}");
        bool SameTime(double a, double b)
        {
            if (a == b) return true;
            double diff = Math.Abs(a - b);
            if (!double.IsFinite(diff)) return false;
            maxTime = Math.Max(maxTime, diff);
            return diff < .001;
        }
        bool Same(double a, double b)
        {
            if (a == b) return true;
            double diff = Math.Abs(a - b);
            if (!double.IsFinite(diff)) return false;
            maxValue = Math.Max(maxValue, diff);
            return diff < .0001;
        }
        bool Style(AlphaStyle a, AlphaStyle b) =>
            Same(Vector2.Distance(a.Size,b.Size),0) && Same(a.Opacity,b.Opacity) && Same(a.Angle,b.Angle)
            && Same(Vector4.Distance(a.Tint,b.Tint),0) && a.Grayscale == b.Grayscale;
        var oldGlobal = Shared(original).ToArray();
        var newGlobal = Shared(compiled).ToArray();
        if (oldGlobal.Length != newGlobal.Length) return Fail("全局指令数量变化");
        for (int i = 0; i < oldGlobal.Length; i++)
        {
            var a = oldGlobal[i];
            var b = newGlobal[i];
            if (!SameTime(a.Time, b.Time) || ScoreNotation.AtTempo(new(a.Time, AlphaEditing.EventBpm(original,a),
                a.Stream, a.Raw, default, a.Name), AlphaEditing.EventBpm(compiled,b)) != b.Raw)
                return Fail($"全局指令或先后次序发生变化 {a.Raw} @ {a.Time:F6} → {b.Raw} @ {b.Time:F6}", a.Position);
        }
        if (original.Tempos.Count != compiled.Tempos.Count) return Fail("主谱变速点数量变化");
        for (int i = 0; i < original.Tempos.Count; i++)
            if (!SameTime(original.Tempos[i].Time,compiled.Tempos[i].Time) || !Same(original.Tempos[i].Bpm,compiled.Tempos[i].Bpm))
                return Fail("主谱变速点变化",original.Tempos[i].Position);

        var before = new AlphaPlayback(original);
        var after = new AlphaPlayback(compiled);
        var left = Boundaries(original);
        var right = Boundaries(compiled);
        static string Flags(Chart c,Note n) => string.Join(' ', c.Alpha!.Tokens.Where(t => t.Stream == n.Stream &&
            t.Name == "FAKE" && t.Time <= n.Time + .001).TakeLast(4).Select(t => $"{t.Time:F3} {t.Raw}"));
        bool checkEach = EachSensitive(original) || EachSensitive(compiled);
        var pool = compiled.Notes.GroupBy(n => (n.Stream, Key:Identity(n))).ToDictionary(g => g.Key, g => new Queue<Note>(g));
        var times = new List<double>(32);
        var order = new Note[original.Notes.Count];
        foreach (var n in original.Notes)
        {
            int stream = moved?.GetValueOrDefault(n.Position, -1) ?? -1;
            if (stream < 0) stream = allocation == null ? n.Stream : allocation[n.Stream];
            if (!pool.TryGetValue((stream, Identity(n)), out var queue) || !queue.TryDequeue(out var m))
                return Fail("物件缺失或位置变化 " + n.Raw, n.Position);
            if (!SameTime(n.Time,m.Time) || !SameTime(n.Hold,m.Hold) || n.Each != m.Each || checkEach && n.StreamEach != m.StreamEach ||
                n.Noise != m.Noise || n.VisualOnly != m.VisualOnly || n.Carrier != m.Carrier || n.PlayableHead != m.PlayableHead ||
                n.Mine != m.Mine || n.Lane != m.Lane || n.Zone != m.Zone || n.Slides.Count != m.Slides.Count || n.Flags != m.Flags)
                return Fail($"时刻、时长、标记或同押状态变化 {n.Raw} · {n.Stream} → {m.Stream}，{n.Time:F6} → {m.Time:F6} ms · {(n.Each,n.StreamEach,n.VisualOnly,n.Flags)} → {(m.Each,m.StreamEach,m.VisualOnly,m.Flags)} · {Flags(original,n)} → {Flags(compiled,m)}", n.Position);
            order[count] = m;
            double birth = before.Appearance(n);
            double newBirth = after.Appearance(m);
            if (!SameTime(birth,newBirth)) return Fail($"入画时间变化 {n.Raw}，{n.Time:F3} ms", n.Position);
            for (int j = 0; j < n.Slides.Count; j++)
            {
                var a = n.Slides[j]; var b = m.Slides[j];
                if (!SameTime(a.Delay,b.Delay) || !SameTime(a.Duration,b.Duration) || a.Each != b.Each ||
                    a.VisualOnly != b.VisualOnly || a.Parts.Count != b.Parts.Count || !SameTime(before.Appearance(n,a), after.Appearance(m,b)))
                    return Fail("轨迹起点、持续时间或类型不符", n.Position);
                for (int k = 0; k < a.Parts.Count; k++)
                    if (!SameTime(a.Parts[k].Duration,b.Parts[k].Duration)) return Fail("轨迹分段时长变化", n.Position);
            }
            double start = double.IsFinite(birth) ? Math.Min(n.Time,birth) : n.Time - 4000;
            times.Clear();
            times.Add(start - .01);
            times.Add(start + .01);
            for (int i = 0; i <= 6; i++) times.Add(start + (n.Time - start) * i / 6);
            times.Add(n.Time - .01);
            times.Add(n.Time);
            times.Add((n.Time + n.End) * .5);
            times.Add(n.End);
            foreach (var slide in n.Slides)
            {
                times.Add(n.Time + slide.Delay);
                times.Add(n.Time + slide.Delay + slide.Duration * .5);
            }
            void Include(double[]? marks, double shift = 0)
            {
                if (marks == null) return;
                int i = Array.BinarySearch(marks, start - .01 - shift);
                if (i < 0) i = ~i;
                for (; i < marks.Length && marks[i] + shift <= n.End + .01; i++)
                {
                    double t = marks[i] + shift;
                    times.Add(t - .01);
                    times.Add(t);
                    times.Add(t + .01);
                    if (i > 0 && marks[i - 1] >= start) times.Add((t + marks[i - 1] + shift) / 2);
                }
            }
            Include(left.GetValueOrDefault(n.Stream));
            Include(right.GetValueOrDefault(m.Stream), n.Time - m.Time);
            times.Sort();
            double previous = double.NegativeInfinity;
            foreach (double sample in times)
            {
                // 同一数学拍点经累计除法与插值计算时可能相差一个 ULP，双方都取实际边界。
                double t = Math.Abs(sample - n.Time) < .000001 ? n.Time : Math.Abs(sample - n.End) < .000001 ? n.End : sample;
                // Touch 预警起点在 -1（未入画）与 0 间跳变。实测入画时间已单独比较，
                // 此处在左右两侧各采样一次，避开浮点除法产生的正负零差异。
                if (n.Touch && t == birth) t += .00001;
                if (t == previous) continue;
                previous = t;
                // 消除十进制分拍重写后的亚微秒舍入对判定边界的影响。
                double other = t == n.Time ? m.Time : t == n.End ? m.End : t == birth ? newBirth : m.Time + (t - n.Time);
                if (n.Touch && t == birth + .00001) other = newBirth + .00001;
                for (int index = 0; index < n.Slides.Count; index++)
                    if (t == n.Time + n.Slides[index].Delay) other = m.Time + m.Slides[index].Delay;
                samples++;
                var a = before.Position(n,t); var b = after.Position(m,other);
                if (!Same(a.Radius,b.Radius) || !Same(a.Tail,b.Tail) || !Same(a.Scale,b.Scale) ||
                    !Same(a.TouchProgress,b.TouchProgress) || !Same(a.Judge,b.Judge) ||
                    !Style(before.Style(n,t), after.Style(m,other)) || !Same(before.LineOpacity(n,t),after.LineOpacity(m,other)))
                    return Fail($"位置或外观变化 {n.Raw} · {n.Stream} → {m.Stream}，{t:F6} ms，{a} → {b}，{before.Style(n,t)} → {after.Style(m,other)}", n.Position);
                for (int j = 0; j < n.Slides.Count; j++)
                {
                    var oldPath = n.Slides[j]; var newPath = m.Slides[j];
                    if (!SameTime(before.SlideAt(n,oldPath,t).Elapsed, after.SlideAt(m,newPath,other).Elapsed) ||
                        !Same(before.SlideFade(n,oldPath,t),after.SlideFade(m,newPath,other)) ||
                        !Style(before.Style(n,t,oldPath),after.Style(m,other,newPath)) ||
                        !Style(before.Style(n,t,oldPath,true),after.Style(m,other,newPath,true)))
                        return Fail($"滑动、星星或轨迹外观变化 {n.Raw}，流 {n.Stream} → {m.Stream}，{t:F6} ms，" +
                            $"进度 {before.SlideAt(n,oldPath,t).Elapsed:G9} → {after.SlideAt(m,newPath,other).Elapsed:G9}，" +
                            $"淡入 {before.SlideFade(n,oldPath,t)} → {after.SlideFade(m,newPath,other)}，" +
                            $"轨迹 {before.Style(n,t,oldPath)} → {after.Style(m,other,newPath)}，" +
                            $"星星 {before.Style(n,t,oldPath,true)} → {after.Style(m,other,newPath,true)}", n.Position);
                }
            }
            count++;
        }
        return CheckLayers(original,before,compiled,after,order,new(true,count,samples,maxTime,maxValue) { PairedNotes = order });
    }
}
