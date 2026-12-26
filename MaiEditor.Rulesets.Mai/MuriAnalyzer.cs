// 规则分类与时间窗参考 Team-MiaCode/MiaCode 的 MURI_DETECTION_SPEC，详见知识库。
// 只分析解析完成的谱面。所有结果都留在校验报告中，不写入 Chart.Errors 或原始文本。
using MajdataCore;

namespace MaiEditor;

public sealed partial class MuriAnalyzer
{
    const double tick = 1000d / 180, release = tick * 3, overlap = tick * 6, collision = 200;
    const double epsilon = .00001;
    readonly List<ChartFinding> warnings = [];
    readonly HashSet<(ChartWarning Kind, int Stream, int Position, double Time)> emitted = [];
    readonly HashSet<double> stacked = [];
    readonly List<Trace> traces = [];
    readonly List<Hand> actions = [];
    readonly List<Note>[] heads = Groups<Note>();
    readonly List<Contact>[] contacts = Groups<Contact>();
    readonly List<double>[] starts = Groups<double>();

    static List<T>[] Groups<T>() => Enumerable.Range(0, 33).Select(_ => new List<T>()).ToArray();
    static int Pad(Note n) => NoiseZoneTimeline.SensorIndex(n.Touch ? n.Zone[0] : n.DKey ? 'D' : 'A', n.Lane);
    static int LowerBound<T>(List<T> items, double time, Func<T, double> at)
    {
        int lo = 0, hi = items.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (at(items[mid]) < time) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    MuriAnalyzer() { }

    public static IReadOnlyList<ChartFinding> Check(Chart chart)
    {
        if (chart.Errors.Count != 0 || chart.Notes.Count == 0) return [];
        var review = new MuriAnalyzer();
        review.Index(chart);
        review.CheckPresses();
        review.CheckSlides();
        review.CheckHands();
        return review.warnings.OrderBy(f => f.Note.Time).ThenBy(f => f.Note.Position).ThenBy(f => f.Kind).ToArray();
    }

    void Report(Note note, ChartWarning kind, Note? related = null, int hands = 0)
    {
        if (kind is ChartWarning.Duplicate or ChartWarning.Overlap or ChartWarning.Stacked)
        {
            // 同一瞬间的连叠只保留一条，避免 111 或多流同键产生大量两两组合。
            if (!stacked.Add(Math.Round(note.Time, 5))) return;
        }
        if (emitted.Add((kind, note.Stream, note.Position, note.Time)))
            warnings.Add(new(note, kind, related, hands));
    }

    void Index(Chart chart)
    {
        foreach (var n in chart.Notes)
        {
            if (n.Noise || n.Carrier || n.Mine || !double.IsFinite(n.Time)) continue;
            int pad = Pad(n);
            if (pad < 0) continue;
            if (n.PlayableHead) heads[pad].Add(n);
            if (n.Slides.Count == 0) continue;
            var runs = n.Slides.Count >= 16 ? new SlideRuns(n.Slides) : null;
            for (int i = 0; i < n.Slides.Count; i += runs?.At(i) ?? 1)
            {
                var slide = n.Slides[i];
                if (slide.VisualOnly || slide.Mine || slide.Parts.Count == 0) continue;
                double start = n.Time + slide.Delay, end = start + slide.Duration;
                if (!double.IsFinite(start) || !double.IsFinite(end) || end <= start) continue;
                bool wifi = slide.Parts[^1].Shape == "w";
                bool ring = slide.Parts.All(p => p.Shape is ">" or "<" or "^" && p.Alpha?.start.IsTouch != true);
                var trace = new Trace(n, start, end, wifi, ring);
                for (int branch = wifi ? -1 : 0; branch <= (wifi ? 1 : 0); branch++)
                {
                    var path = new Geometry(slide, branch);
                    var route = Route(trace, path, slide);
                    if (route.Count == 0) continue;
                    trace.Routes.Add(route);
                    foreach (var area in route)
                        contacts[area.Pad].Add(new(area.From, area.Until, n, trace));
                    if (!wifi || branch != 0)
                        actions.Add(new(n, start, end + (wifi ? 0 : release), pad, trace, path));
                }
                if (trace.Routes.Count == 0) continue;
                starts[pad].Add(start);
                traces.Add(trace);
            }
        }
        foreach (var times in starts) times.Sort();
        foreach (var group in contacts) group.Sort((a, b) => a.From.CompareTo(b.From));
    }

    bool TraceStarts(int pad, double time)
    {
        int i = LowerBound(starts[pad], time - tick + epsilon, static t => t);
        return i < starts[pad].Count && starts[pad][i] < time + tick - epsilon;
    }

    bool OnSlide(int pad, double time)
    {
        var list = contacts[pad];
        int i = LowerBound(list, time - 24 * tick - epsilon, static c => c.From);
        return i < list.Count && list[i].From <= time + 24 * tick + epsilon;
    }

    void CheckPresses()
    {
        for (int pad = 0; pad < heads.Length; pad++)
        {
            var list = heads[pad];
            list.Sort((a, b) => a.Time != b.Time ? a.Time.CompareTo(b.Time) : a.Position.CompareTo(b.Position));
            Note? occupied = null;
            double until = double.NegativeInfinity;
            foreach (var n in list)
            {
                if (occupied != null && n.Time <= until + overlap + epsilon)
                {
                    var kind = n.Time <= occupied.Time + epsilon ? ChartWarning.Duplicate :
                        n.Time < until - epsilon ? ChartWarning.Overlap : ChartWarning.Stacked;
                    Report(n, kind, occupied);
                }
                double end = n.Time + n.Hold;
                if (end > until) (occupied, until) = (n, end);

                // 启动拍的点按和极短 Hold 复用滑轨动作。长按保持到松开，触摸点可随滑轨带过。
                bool shortPress = !n.Touch && n.Hold <= release + epsilon;
                bool shared = shortPress && TraceStarts(pad, n.Time) || n.Touch && !n.IsHold && OnSlide(pad, n.Time);
                if (shared) continue;
                double up = shortPress ? n.Time + release :
                    end + (n.Hold > 0 && TraceStarts(pad, end) ? 0 : release);
                actions.Add(new(n, n.Time, up, pad));
            }
        }
    }
}
