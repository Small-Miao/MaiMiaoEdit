using System.Numerics;
using MajdataCore;

namespace MaiEditor;

public sealed partial class MuriAnalyzer
{
    sealed record Trace(Note Owner, double Start, double End, bool Wifi, bool Ring)
    {
        public readonly List<List<Area>> Routes = [];
    }
    readonly record struct Area(int Pad, double From, double Until);
    readonly record struct Contact(double From, double Until, Note Owner, Trace? Trace);
    static readonly Vector2[] centres = Geometry.Sensors()
        .OrderBy(s => NoiseZoneTimeline.SensorIndex(s.zone[0], s.lane)).Select(s => Geometry.Key(s.lane, s.zone)).ToArray();

    static float Reach(int pad, int hand) => (hand + (pad switch
    {
        < 8 => MuriOptions.PadRadiusA, < 16 => 75, 16 => 105, < 25 => 65, _ => 60
    })) / 480f;

    // 使用预览的路径、分段时间和本地触区。只把贴近轨迹的连续采样合并为一次进入，折返可再次进入同区。
    List<Area> Route(Trace trace, Geometry path, Slide slide)
    {
        bool custom = slide.Alpha?.isTouchSlide == true || slide.Parts.Any(p =>
            p.Alpha is { } part && (part.start.isDZone || part.end.isDZone || part.middle.isDZone));
        int count = custom ? centres.Length : 17;
        int hand = trace.Wifi ? MuriOptions.WifiRadiusPx : options.HandRadiusPx();
        Span<double> entered = stackalloc double[33];
        entered.Fill(double.NaN);
        var result = new List<Area>();
        // 掠过 B 区边缘可接触，但只有中心线穿过该区才需要额外一步。避免直线两端多出必经区。
        float closest = float.MaxValue;
        void FinishArea()
        {
            if (!custom && !trace.Wifi && result.Count > 0 && result[^1].Pad is >= 8 and < 16 &&
                closest > 75f / 480 * (75f / 480))
                result.RemoveAt(result.Count - 1);
        }
        foreach (var (position, progress) in path.PathSamples())
        {
            double time = trace.Start + progress * (trace.End - trace.Start);
            int nearest = -1;
            float distance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                float d = Vector2.DistanceSquared(position, centres[i]);
                float radius = Reach(i, hand);
                if (d > radius * radius)
                {
                    entered[i] = double.NaN;
                    continue;
                }
                if (double.IsNaN(entered[i])) entered[i] = time;
                if (d < distance) (distance, nearest) = (d, i);
            }
            if (nearest < 0) continue;
            if (result.Count != 0 && result[^1].Pad == nearest)
            {
                result[^1] = result[^1] with { Until = time };
                closest = Math.Min(closest, distance);
            }
            else
            {
                FinishArea();
                closest = distance;
                result.Add(new(nearest, entered[nearest], time));
            }
        }
        FinishArea();
        return result;
    }

    void CheckSlides()
    {
        if (traces.Count == 0) return;
        foreach (var trace in traces)
        {
            // 同一条轨迹先检查启动区，再检查途经区与终点。Wi-Fi 两翼和中线共用终点判定时间。
            int start = Pad(trace.Owner);
            double critical = trace.Routes.Max(r => r[^1].From);
            CheckWindow(trace, start, trace.Start, true, false);
            foreach (var route in trace.Routes)
            {
                if (trace.Wifi)
                    CheckWindow(trace, route[^1].Pad, critical, false, true);
                else
                    for (int i = 1; i < route.Count; i++)
                        CheckWindow(trace, route[i].Pad, route[i].From, false, i == route.Count - 1);
            }
        }
        CheckEarlyFinishes();
    }

    void CheckWindow(Trace trace, int pad, double entry, bool head, bool tail)
    {
        if (pad >= 8 && pad is not (>= 17 and < 25)) return;
        double from = Math.Max(trace.Start + tick, entry - options.EarlyMs());
        double to = entry + options.TapOnSlideMs;
        double until = tail ? Math.Max(to, trace.End + options.EarlyMs()) : to;
        var targets = heads[pad];
        for (int i = LowerBound(targets, from - epsilon, static n => n.Time); i < targets.Count; i++)
        {
            var n = targets[i];
            if (n.Time > until + epsilon) break;
            if (n.Touch || ReferenceEquals(n, trace.Owner)) continue;
            if (n.Time > to + epsilon)
                Report(n, ChartWarning.Stacked, trace.Owner);
            else
                Report(trace.Owner, head ? ChartWarning.SlideHeadTap : ChartWarning.TapOnSlide, n);
        }
    }

    // 每个触区按按下时间查找。前缀中持续最久的接触可在滑轨开始判定时仍未抬起。
    sealed class PadHistory(List<Contact> events)
    {
        readonly Contact[] active = new Contact[events.Count];

        public void Index()
        {
            events.Sort((a, b) => a.From.CompareTo(b.From));
            for (int i = 0; i < events.Count; i++)
                active[i] = i > 0 && active[i - 1].Until > events[i].Until ? active[i - 1] : events[i];
        }

        public Contact? Next(double time)
        {
            int i = LowerBound(events, time - epsilon, static e => e.From);
            if (i > 0 && active[i - 1].Until > time + epsilon)
                return active[i - 1] with { From = time };
            return i < events.Count ? events[i] : null;
        }
    }

    void CheckEarlyFinishes()
    {
        // 按键、长按和触摸的手部也可能覆盖相邻触区，参与提前完成判定。每个触区只查一次邻区。
        int hand = options.HandRadiusPx();
        for (int source = 0; source < heads.Length; source++)
        {
            if (heads[source].Count == 0) continue;
            for (int target = 0; target < centres.Length; target++)
            {
                float radius = Reach(target, hand);
                if (Vector2.DistanceSquared(centres[source], centres[target]) > radius * radius) continue;
                foreach (var n in heads[source])
                    contacts[target].Add(new(n.Time, n.Time + Math.Max(n.Hold, release), n, null));
            }
        }
        var history = new PadHistory[heads.Length];
        for (int pad = 0; pad < history.Length; pad++)
        {
            history[pad] = new(contacts[pad]);
            history[pad].Index();
        }
        foreach (var trace in traces)
        {
            double critical = trace.Routes.Max(r => r[^1].From);
            double window = Math.Max(42 * tick + (trace.End - critical) / 4, trace.Wifi ? 0 : 51 * tick);
            double cutoff = critical - window;
            double available = trace.Owner.Time - 15 * tick;
            if (cutoff <= available) continue;
            Contact? finish = null;
            foreach (var route in trace.Routes)
            {
                // 与画笔相同，较长轨迹可跨过一个中间区。不能只凭提前触及尾点就判定整条完成。
                double previous = available, before = double.PositiveInfinity;
                Contact? last = null;
                for (int i = 0; i < route.Count; i++)
                {
                    bool skip = i >= 2 && route.Count > 3 && route[i].Pad != route[i - 2].Pad;
                    double from = skip ? Math.Min(previous, before) : previous;
                    last = from < cutoff ? history[route[i].Pad].Next(from) : null;
                    (before, previous) = (previous, last?.From ?? double.PositiveInfinity);
                    if (Math.Min(before, previous) >= cutoff - epsilon) break;
                }
                if (last == null || previous >= cutoff - epsilon || ReferenceEquals(last.Value.Trace, trace))
                {
                    finish = null;
                    break;
                }
                if (finish == null || previous > finish.Value.From) finish = last;
            }
            if (finish is { } cause && !ReferenceEquals(cause.Owner, trace.Owner))
                Report(trace.Owner, ChartWarning.SlideTooFast, cause.Owner);
        }
    }
}
