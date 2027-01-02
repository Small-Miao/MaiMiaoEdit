using MajdataCore;

namespace MaiEditor;

public sealed record AutomationRun(AlphaToken[] Points, string Target, string Label,
    double[] Values, double Duration, AlphaToken? Stop)
{
    public AlphaToken Anchor => Points[0];
    public bool IsPair => Values.Length == 0;
    public int SegmentCount => IsPair ? 0 : Values.Length - 1;
    public int EventCount => Points.Length + (Stop == null ? 0 : 1);
    public IEnumerable<AlphaToken> Members => Stop == null ? Points : Points.Append(Stop);
    internal double SecondsStep { get; init; }
    internal bool IsSampled { get; init; }
}

public sealed partial class AlphaAutomation
{
    enum Encoding { Point, Scalar, State }
    readonly record struct Segment(AlphaToken Token, string Target, string Label, string Rest,
        double From, double To, double Span, Encoding Kind, bool InSeconds);

    // 同一时刻可有不同流、不同作用对象的采样点。每条指令只归属一个可编辑分组。
    public static IReadOnlyList<AutomationRun> Recognize(Chart chart)
    {
        List<AutomationRun> result = [];
        if (chart.Alpha == null || chart.Errors.Count != 0) return result;
        var channels = new Dictionary<(int Stream, string Name, string Target), List<AlphaToken>>();
        foreach (var token in chart.Alpha.Tokens.Where(AlphaClip.IsDesignEvent))
        {
            var cmd = token.Command;
            if (token.Name is not ("HS" or "FAKE" or "INNERBRIGHTNESS" or "OUTERBRIGHTNESS") &&
                cmd?.scalar?.kind is not (AlphaValueKind.Number or AlphaValueKind.Scale) &&
                cmd?.forms.Any(f => f.kind == AlphaArgumentFormKind.StateOff) != true) continue;

            void Append(string target)
            {
                var key = (token.Stream, token.Name, target);
                if (!channels.TryGetValue(key, out var list)) channels.Add(key, list = []);
                list.Add(token);
            }
            if (cmd?.SupportsTargets == true && token.Raw.Contains('='))
            {
                var names = AlphaArgument.Parse(token.Raw).Where(a => a.Label == "作用对象")
                    .Select(a => AlphaCommandGrammar.NormalizeTarget(a.Value));
                // 手写的一条多对象指令在每一条相关通道都形成边界，不能随其中一条曲线被移动或删除。
                foreach (string name in names.Distinct()) Append(name);
            }
            else Append("");
        }

        foreach (var (key, series) in channels)
        {
            if (series.Count < 2) continue;
            var tokens = series.OrderBy(t => t.Time).ThenBy(t => t.Position).ToArray();
            var cache = new List<Segment>?[tokens.Length];
            List<Segment> Read(int index) => cache[index] ??= Segments(chart, tokens[index]);

            for (int i = 0; i + 1 < tokens.Length; i++)
            {
                AutomationRun? longest = null;
                foreach (var start in Read(i))
                {
                    if (start.Kind == Encoding.State) continue;
                    var values = new List<double> { start.From };
                    if (start.Kind == Encoding.Scalar) values.Add(start.To);
                    double step = start.Span;
                    bool fixedStep = start.InSeconds;
                    double minPhase = -Cell.MinimumStepMs, maxPhase = Cell.MinimumStepMs;
                    double minStep = 1, maxStep = double.PositiveInfinity;
                    int direction = Math.Sign(start.To - start.From);
                    Encoding kind = start.Kind;
                    int end = i + 1;
                    while (end < tokens.Length && values.Count <= MaxSteps)
                    {
                        Segment next = default;
                        bool found = false;
                        foreach (var candidate in Read(end))
                        {
                            if (candidate.Label != start.Label ||
                                candidate.Rest != start.Rest || candidate.Target != start.Target) continue;
                            found = true;
                            next = candidate;
                            break;
                        }
                        if (!found) break;
                        if (end == i + 1 && kind == Encoding.Point)
                        {
                            kind = next.Kind;
                            if (kind == Encoding.Scalar) break;
                            step = next.Span;
                            fixedStep = kind == Encoding.State && next.InSeconds && next.Token.Time == start.Token.Time;
                        }
                        if (next.Kind != kind || kind != Encoding.Point && step < 1) break;
                        int offset = kind == Encoding.State ? end - i - 1 : end - i;
                        bool exactSpan = fixedStep && next.InSeconds && next.Span == step;
                        if (kind != Encoding.Point && !Near(next.Span, step) ||
                            kind == Encoding.Scalar && Math.Abs(next.From - values[^1]) > 1e-6) break;
                        int sign = Math.Sign(next.To - values[^1]);
                        if (sign != 0 && direction != 0 && sign != direction) break;
                        if (kind == Encoding.Point
                            ? !FitSample(next.Token.Time - start.Token.Time, offset, ref minStep, ref maxStep)
                            : !FitTime(next.Token.Time, start.Token.Time + step * offset, exactSpan, ref minPhase, ref maxPhase)) break;
                        fixedStep = exactSpan;
                        if (sign != 0) direction = sign;
                        values.Add(next.To);
                        end++;
                    }
                    // 瞬时起点与同拍的状态过渡可精确表示一段直线。普通手写点仍至少需要三个。
                    if (values.Count < (kind == Encoding.State ? 2 : 3) || direction == 0 ||
                        longest != null && longest.Points.Length >= end - i) continue;
                    int steps = values.Count - 1;
                    // Sampled closes share the final point's cell, not just its nominal time.
                    var stop = end < tokens.Length && IsOff(tokens[end], start.Target) &&
                        IsOn(new AlphaProperties(start.Token.Raw, start.Target)) &&
                        (kind == Encoding.Point
                            ? tokens[end].Time == tokens[end - 1].Time
                            : FitTime(tokens[end].Time, start.Token.Time + step * steps, fixedStep, ref minPhase, ref maxPhase))
                        ? tokens[end] : null;
                    double duration = kind == Encoding.Point
                        ? Math.Clamp(tokens[end - 1].Time - start.Token.Time, minStep * steps, maxStep * steps)
                        : step * steps;
                    longest = new(tokens[i..end], start.Target, start.Label, values.ToArray(), duration, stop)
                        { SecondsStep = fixedStep ? step : 0, IsSampled = kind == Encoding.Point };
                }
                if (longest == null)
                {
                    // 独立的开启/关闭也有持续时间。仅配对相邻的同类开关，不跳过中途的手写变化。
                    var on = tokens[i];
                    var off = tokens[i + 1];
                    if (off.Time <= on.Time || on.Name != "FAKE" &&
                        on.Command?.forms.Any(f => f.kind == AlphaArgumentFormKind.StateOff) != true) continue;
                    var p = new AlphaProperties(on.Raw, key.Target);
                    if (p.Targets.Length > 1 || !IsOn(p) || !IsOff(off, key.Target) ||
                        off.Name == "FAKE" && new AlphaProperties(off.Raw).Targets.Length > 1) continue;
                    longest = new([on], key.Target, "", [], off.Time - on.Time, off);
                }
                result.Add(longest);
                i += longest.EventCount - 1;
            }
        }
        return result.OrderBy(r => r.Anchor.Time).ThenBy(r => r.Anchor.Position).ToArray();
    }

    // Intersect the intervals allowed by each sample, keeping the head fixed and
    // every sample within one cell minimum of the same uniform schedule.
    static bool FitSample(double elapsed, int index, ref double minStep, ref double maxStep)
    {
        double lower = Math.Max(minStep, (elapsed - Cell.MinimumStepMs) / index);
        double upper = Math.Min(maxStep, (elapsed + Cell.MinimumStepMs) / index);
        if (lower > upper) return false;
        minStep = lower;
        maxStep = upper;
        return true;
    }

    // A cell boundary can displace even the head. Require one shared phase that puts every
    // timestamp within one cell minimum of its encoded schedule, not a wider per-point tolerance.
    static bool FitTime(double actual, double expected, bool fixedStep, ref double minPhase, ref double maxPhase)
    {
        double error = actual - expected;
        double lower = Math.Max(minPhase, error - Cell.MinimumStepMs);
        double upper = Math.Min(maxPhase, error + Cell.MinimumStepMs);
        if (!fixedStep)
        {
            lower = Math.Max(lower, 0);
            upper = Math.Min(upper, 0);
        }
        if (lower > upper) return false;
        minPhase = lower;
        maxPhase = upper;
        return true;
    }

    static List<Segment> Segments(Chart chart, AlphaToken token)
    {
        var list = new List<Segment>();
        double bpm = AlphaEditing.EventBpm(chart, token);
        if (token.Command?.scalar != null || token.Name == "HS")
        {
            var p = new AlphaProperties(token.Raw);
            if (p.Targets.Length != 1) return list;
            string key = p.Target;
            double length = DurationOf(p.Fields, bpm, "持续");
            bool seconds = p.Transition && p.Fields.Any(a => a.Label == "持续" && Number(a.Value, out _));
            if (p.Transition && (length < 1 || p.Fields.FirstOrDefault(f => f.Label == "缓动")?.Value != "linear"))
                return list;
            foreach (var a in p.Fields)
            {
                if (a.Kind is not (AlphaValueKind.Number or AlphaValueKind.Scale) || !Number(a.Value, out double from))
                    continue;
                if (p.Transition && !a.Label.StartsWith("起始", StringComparison.Ordinal)) continue;
                string label = p.Transition ? a.Label[2..] : a.Label;
                double to = from;
                if (p.Transition)
                {
                    var other = p.Fields.FirstOrDefault(f => f.Label == "结束" + label);
                    if (other == null || !Number(other.Value, out to)) continue;
                }
                string rest = string.Join("|", p.Fields.Where(f => f != a && f.Label != "结束" + label &&
                    f.Label is not ("持续" or "缓动")).Select(f => f.Label + "=" + f.Value));
                list.Add(new(token, key, label, rest, from, to, length,
                    p.Transition ? Encoding.Scalar : Encoding.Point, seconds));
            }
            return list;
        }

        var args = AlphaArgument.Parse(token.Raw);
        if (args.Count == 0 || token.Command?.category == AlphaCommandCategory.Filter &&
            !args[0].Value.Equals("True", StringComparison.OrdinalIgnoreCase)) return list;
        double span = DurationOf(args, bpm, "过渡");
        bool inSeconds = span > 0 && args.Any(a => a.Label == "过渡" && Number(a.Value, out _));
        foreach (var field in args)
        {
            if (field.Kind != AlphaValueKind.Number || field.Options.Length != 0 || !Number(field.Value, out double amount))
                continue;
            string rest = string.Join("|", args.Where(f => f != field && f.Label != "过渡" && f.Value.Length > 0)
                .Select(f => f.Label + "=" + f.Value));
            list.Add(new(token, "", field.Label, rest, amount, amount, span, span > 0 ? Encoding.State : Encoding.Point, inSeconds));
        }
        return list;
    }
}
