using System.Globalization;
using System.Text;
using MajdataCore;

namespace MaiEditor;

public sealed record AutomationField(string Label, double Start, double End);
public sealed record AutomationRequest(double Duration, bool AutoClose, AutomationField? Field = null,
    AutomationCurve Curve = default, int? Steps = null);

// 自动化只是一种编辑视图。最终写入的是各自音符流内的普通 Alpha 指令。
public sealed partial class AlphaAutomation
{
    public const int MaxSteps = 64;
    public AlphaToken Anchor { get; }
    public string Target => properties.Target;
    public List<AutomationField> Fields { get; } = [];
    public bool CanClose { get; }
    public AlphaToken? Stop { get; }
    public double Duration { get; }
    public AutomationRun? Run { get; }

    readonly Chart chart;
    readonly AlphaProperties properties;
    readonly AlphaProperties flat;
    readonly double bpm;
    bool IsFake => Anchor.Name == "FAKE";
    bool IsScalar => properties.Command?.scalar != null;

    public AlphaAutomation(Chart chart, AlphaToken anchor, string target = "", AutomationRun? run = null)
    {
        this.chart = chart;
        Anchor = anchor;
        if (run != null && run.Anchor != anchor) throw new FormatException(Ui.Tr("请先选中曲线起点"));
        Run = run;
        bpm = AlphaEditing.EventBpm(chart, anchor);
        properties = new AlphaProperties(anchor.Raw, run?.Target ?? target);
        flat = properties.Transition ? new(properties.SetTransition(false), Target) : properties;
        CanClose = IsOn(properties);
        Stop = run?.Stop;
        if (CanClose && run == null)
        {
            var next = chart.Alpha?.Tokens.Where(t => t.Stream == anchor.Stream && t.Name == anchor.Name &&
                (t.Time > anchor.Time || t.Time == anchor.Time && t.Position > anchor.Position) &&
                (!IsFake || MatchesTarget(t, Target))).MinBy(t => (t.Time, t.Position));
            if (next != null && IsOff(next, Target) && next.Time > anchor.Time) Stop = next;
        }

        Duration = run?.Duration ?? (Stop?.Time - anchor.Time ??
            (properties.Transition ? DurationOf(properties.Fields, bpm, "持续") : 0));
        if (Duration <= 0) Duration = 240000 / bpm;
        if (run is { IsPair: false })
        {
            Fields.Add(new(run.Label, run.Values[0], run.Values[^1]));
            return;
        }
        if (!IsScalar && !(CanClose && properties.Command?.category == AlphaCommandCategory.Filter)
            && anchor.Name is not ("INNERBRIGHTNESS" or "OUTERBRIGHTNESS")) return;

        foreach (var a in flat.Fields)
        {
            if (a.Options.Length != 0 || a.Kind is not (AlphaValueKind.Number or AlphaValueKind.Scale)
                || !Number(a.Value, out double end)) continue;
            double start = end;
            if (properties.Transition)
            {
                var from = properties.Fields.FirstOrDefault(f => f.Label == "起始" + a.Label);
                if (from == null || !Number(from.Value, out start)) continue;
            }
            Fields.Add(new(a.Label, start, end));
        }
    }

    static bool IsOn(AlphaProperties p) => p.Command?.name == "FAKE" ?
        p.TargetValue == "1" || p.TargetValue.Equals("True", StringComparison.OrdinalIgnoreCase) :
        p.CurrentForm == "True" && p.Fields[0].Options.Contains("False");

    static bool IsOff(AlphaToken token, string target)
    {
        var p = new AlphaProperties(token.Raw, target);
        return token.Name == "FAKE" ? p.TargetValue == "0" || p.TargetValue.Equals("False", StringComparison.OrdinalIgnoreCase) :
            p.CurrentForm == "False";
    }

    static bool MatchesTarget(AlphaToken token, string target)
    {
        if (token.Command?.scalar == null && token.Name != "HS") return true;
        var p = new AlphaProperties(token.Raw, target);
        return p.Target == target;
    }

    static bool Number(string s, out double value) => double.TryParse(s, NumberStyles.Float,
        CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    static string Format(double n) => n.ToString("0.#########", CultureInfo.InvariantCulture);
    static bool Near(double left, double right) => Math.Abs(left - right) <= .01;
    // 语法仍由 Alpha 校验。按时间轴使用的双精度换算，避免 0.7s 或三连拍的舍入误差多拆一格。
    static double Milliseconds(string value, double bpm)
    {
        if (!AlphaCommandGrammar.TryParseDuration(value, (float)bpm, out float seconds)
            || !float.IsFinite(seconds) || seconds <= 0) return 0;
        if (Number(value, out double literal)) return literal * 1000;
        int colon = value.IndexOf(':');
        return colon > 0 && Number(value[..colon], out double division) && Number(value[(colon + 1)..], out double count)
            ? 240000 / bpm / division * count : 0;
    }

    static double DurationOf(IEnumerable<AlphaArgument> args, double bpm, string label) =>
        args.FirstOrDefault(a => a.Label == label) is { Implicit: false } arg ? Milliseconds(arg.Value, bpm) : 0;

    public double ParseDuration(string value)
    {
        double duration = Milliseconds(value, bpm);
        if (!double.IsFinite(duration) || duration <= 0)
            throw new FormatException(Ui.Tr("持续时间需为正数，可输入秒数或 4:1 这样的分拍值"));
        return duration;
    }

    string EndCommand()
    {
        if (Stop != null)
        {
            var p = new AlphaProperties(Stop.Raw, Target);
            return p.Targets.Length > 1 ? p.OnlyTarget(Target) : Stop.Raw;
        }
        if (IsFake) return new AlphaProperties(properties.SetTargetValue("False"), Target).OnlyTarget(Target);
        // 结束时停止。开场过渡不应成为关闭之后额外的淡出时长，保留 PV 等作用范围。
        var args = properties.Fields.Where(a => !a.Implicit && a.Label is "移动 PV" or "旋转 PV" or "仅音符")
            .Select(a => a.Value);
        return "<" + Anchor.Name + "*(" + string.Join(",", new[] { "False" }.Concat(args)) + ")>";
    }

    bool Interpolated(AutomationField field) => IsScalar ? flat.ValueSpec!.allowsTransition :
        field.Label is not ("频率" or "方向") && flat.Fields.Any(a => a.Label == "过渡");

    // 预览和实际写入复用同一套分段决策。空白表示自动，手动输入错误不能静默回退。
    public int SegmentCount(AutomationRequest request)
    {
        if (request.Field is not { } field) return 0;
        double duration = request.Duration;
        if (!Fields.Any(a => a.Label == field.Label) || !double.IsFinite(field.Start) || !double.IsFinite(field.End) ||
            !request.Curve.Valid || !double.IsFinite(duration) || duration is < 1 or > 86400000 ||
            request.Steps is < 1 or > MaxSteps)
            throw new FormatException(Ui.Tr("请检查自动化属性、起止值与分段数，每段至少 1 毫秒"));
        if (Format(field.Start) == Format(field.End)) return 1;
        bool smooth = Interpolated(field);
        int steps = request.Steps ?? request.Curve.EstimateSteps(duration, smooth);
        if (duration / steps < 1 || !smooth && steps < 2)
            throw new FormatException(Ui.Tr("请检查自动化属性、起止值与分段数，每段至少 1 毫秒"));
        return steps;
    }

    void CheckChart(double duration)
    {
        if (chart.Errors.Count > 0 || chart.Alpha == null || !chart.Alpha.Tokens.Contains(Anchor))
            throw new FormatException(Ui.Tr("事件已更新，请重新选择"));
        if (!double.IsFinite(duration) || duration <= 0 || duration > 86400000)
            throw new FormatException(Ui.Tr("持续时间必须大于零且不超过 24 小时"));
    }

    // 拖尾只缩放原始时间轴，不从拟合的贝塞尔重新生成数值。跨 BPM 统一用秒表达分段时长。
    public AutomationPlan Retime(double duration)
    {
        CheckChart(duration);
        if (Run == null) throw new FormatException(Ui.Tr("请先选中曲线起点"));
        int steps = Run.IsPair ? 1 : Run.SegmentCount;
        if (duration < steps) throw new FormatException(Ui.Tr("每段至少 1 毫秒，请延长曲线"));
        double step = duration / steps;
        bool scalar = !Run.IsPair && Run.Points.Length == steps;
        bool state = !Run.IsPair && !scalar && Run.Points[1].Time == Anchor.Time;
        List<AlphaToken> output = [];
        for (int i = 0; i < Run.Points.Length; i++)
        {
            var point = Run.Points[i];
            string raw = point.Raw;
            if (scalar || state && i != 0)
            {
                var field = AlphaArgument.Parse(raw).FirstOrDefault(a => a.Label == (scalar ? "持续" : "过渡"))
                    ?? throw new FormatException(Ui.Tr("事件已更新，请重新选择"));
                raw = field.Replace(raw, Format(step / 1000));
            }
            int index = state ? Math.Max(0, i - 1) : i;
            output.Add(point with { Raw = raw, Time = Anchor.Time + (index == steps ? duration : step * index) });
        }
        if (Run.Stop is { } stop) output.Add(stop with { Time = Anchor.Time + duration });
        return BuildPlan(output, duration, replaceSpan: true, confirmOriginal: false);
    }

    public AutomationPlan Prepare(AutomationRequest request)
    {
        double duration = request.Duration;
        CheckChart(duration);
        if (request.AutoClose && !CanClose) throw new FormatException(Ui.Tr("当前指令没有关闭状态"));
        if (request.Field == null && (Run is { IsPair: false } || !CanClose))
            throw new FormatException(Ui.Tr("请选择自动化属性"));
        if (request.Field == null && !request.AutoClose && Stop == null)
            throw new FormatException(Ui.Tr("请选择数值曲线或启用到时关闭"));

        List<AlphaToken> output = [];
        void Add(double time, string raw)
        {
            if (!AlphaCommandGrammar.TryValidate(raw[1..^1], (float)bpm, out var error))
                throw new FormatException(error);
            output.Add(Anchor with { Position = output.Count, Raw = raw, Time = time });
        }

        if (request.Field is { } field)
            AddCurve(request, field, SegmentCount(request), Add);
        else Add(Anchor.Time, properties.Targets.Length > 1 ? properties.OnlyTarget(Target) : Anchor.Raw);
        if (request.AutoClose) Add(Anchor.Time + duration, EndCommand());

        return BuildPlan(output, duration, request.Field != null || request.AutoClose, Run != null || Stop != null);
    }

    AutomationPlan BuildPlan(List<AlphaToken> output, double duration, bool replaceSpan, bool confirmOriginal)
    {
        var original = Run?.Points ?? [Anchor];
        var owned = original.Select(t => t.Position).ToHashSet();
        var changes = new Dictionary<AlphaToken, string>();
        var conflicts = new List<AlphaToken>();
        foreach (var t in chart.Alpha!.Tokens)
        {
            if (t.Stream != Anchor.Stream || t.Name != Anchor.Name) continue;
            bool current = owned.Contains(t.Position) || t == Stop;
            if (!current && (!replaceSpan || t.Time < Anchor.Time - .001 ||
                t.Time > Anchor.Time + duration + .001)) continue;
            if (!MatchesTarget(t, Target)) continue;
            if (!current) conflicts.Add(t);
            // 多对象指令拆出当前对象。其余对象留在原处，不随新曲线一起移动或删除。
            var p = new AlphaProperties(t.Raw, Target);
            changes[t] = p.Targets.Length > 1 ? p.RemoveTarget() : "";
        }
        return new(chart, Anchor, output.ToArray(), changes, conflicts.ToArray(), confirmOriginal);
    }

    void AddCurve(AutomationRequest request, AutomationField field, int count, Action<double, string> add)
    {
        double interval = request.Duration / count;
        string segment = Format(interval / 1000);
        string Value(int i)
        {
            double n = i == count ? field.End : i == 0 ? field.Start :
                field.Start + (field.End - field.Start) * request.Curve.Evaluate((double)i / count);
            if (!float.IsFinite((float)n)) throw new FormatException(Ui.Tr("数值超出范围"));
            return Format(n);
        }

        AlphaArgument arg = flat.Fields.First(a => a.Label == field.Label);
        // 相同起止值没有中间变化，无需写入重复的采样点。
        bool constant = Value(0) == Value(count);
        if (IsScalar)
        {
            string Scalar(int i) => new AlphaProperties(arg.Replace(flat.Raw, Value(i)), Target).TargetValue;
            bool tween = flat.ValueSpec!.allowsTransition;
            for (int i = 0; i < (constant ? 1 : tween ? count : count + 1); i++)
            {
                string value = tween ? $"({Scalar(i)},{Scalar(i + 1)},{segment},linear)" : Scalar(i);
                string raw = flat.SetTargetValue(value);
                if (flat.Targets.Length > 1) raw = new AlphaProperties(raw, Target).OnlyTarget(Target);
                add(Anchor.Time + interval * i, raw);
            }
            return;
        }

        // 状态型滤镜从指令所在时刻开始过渡，先写入瞬时起点；无插值参数按采样点直接切换。
        bool smooth = Interpolated(field);
        for (int i = 0; i <= (constant ? 0 : count); i++)
        {
            string raw = arg.Replace(flat.Raw, Value(i));
            var p = new AlphaProperties(raw);
            if (p.Fields.FirstOrDefault(a => a.Label == "过渡") is { } transition)
            {
                if (smooth && i > 0) raw = transition.Replace(raw, segment);
                else if (!transition.Implicit) raw = transition.Replace(raw, "0");
            }
            add(Anchor.Time + interval * (smooth ? Math.Max(0, i - 1) : i), raw);
        }
    }
}

// 分离计划和应用，让两端在改动任何文本之前展示冲突并请求确认。
public sealed class AutomationPlan
{
    readonly Chart chart;
    readonly AlphaToken anchor;
    readonly Dictionary<AlphaToken, string> changes;
    public AlphaToken[] Output { get; }
    public AlphaToken[] Conflicts { get; }
    public bool NeedsConfirmation { get; }

    internal AutomationPlan(Chart chart, AlphaToken anchor, AlphaToken[] output,
        Dictionary<AlphaToken, string> changes, AlphaToken[] conflicts, bool confirmOriginal)
    {
        this.chart = chart;
        this.anchor = anchor;
        this.changes = changes;
        Output = output;
        Conflicts = conflicts;
        NeedsConfirmation = confirmOriginal || conflicts.Length != 0;
    }

    public string Apply(string source, double first, bool confirmed = false) => Apply(source, first, out _, confirmed);

    // 拖动时直接复用写入校验的解析结果，避免每移动一格就重复解析完整谱面。
    public string Apply(string source, double first, out Chart after, bool confirmed = false) =>
        Apply(source, first, out after, out _, confirmed);

    internal void CheckConfirmation(bool confirmed)
    {
        if (NeedsConfirmation && !confirmed) throw new InvalidOperationException(Ui.Tr("请先确认替换已有事件"));
    }

    internal string Apply(string source, double first, out Chart after, out double lastTime, bool confirmed)
    {
        CheckConfirmation(confirmed);
        int cursor = 0;
        var text = new StringBuilder(source.Length);
        var head = string.Concat(Output.TakeWhile(t => t.Time == anchor.Time).Select(t => t.Raw));
        foreach (var (item, keep) in changes.OrderBy(pair => pair.Key.Position))
        {
            if (item.Position < cursor || item.End > source.Length ||
                !source.AsSpan(item.Position, item.Raw.Length).SequenceEqual(item.Raw))
                throw new FormatException(Ui.Tr("事件已更新，请重新选择"));
            text.Append(source, cursor, item.Position - cursor);
            if (item == anchor) text.Append(head);
            text.Append(keep);
            cursor = item.End;
        }
        string result = text.Append(source, cursor, source.Length - cursor).ToString();
        var codec = new Codec();
        var intermediate = codec.Parse(result, first);
        if (intermediate.Errors.Count != 0) throw new FormatException(intermediate.Errors[0].DisplayMessage);
        result = AlphaEditing.PasteEvents(result, intermediate, first, Output.Where(t => t.Time != anchor.Time).ToArray(), 0, out after);
        if (!AlphaEditing.SameNotes(chart, after))
            throw new FormatException(Ui.Tr("插入后音符或时刻发生变化，已取消写入"));
        int shortCells = AlphaEditing.Stream(after, anchor.Stream).Cells.Count(c => c.Step < Cell.MinimumStepMs);
        if (shortCells > 0 && shortCells > AlphaEditing.Stream(chart, anchor.Stream).Cells.Count(c => c.Step < Cell.MinimumStepMs))
            throw new FormatException(Ui.Tr("曲线会产生过短的拍格，请调整时长或分段数"));
        var written = after.Alpha?.Tokens.Where(t => t.Name == anchor.Name && t.Stream == anchor.Stream)
            .OrderBy(t => t.Time).ThenBy(t => t.Position).ToArray() ?? [];
        lastTime = anchor.Time;
        int at = 0;
        foreach (var item in Output)
        {
            while (at < written.Length && (Math.Abs(item.Time - written[at].Time) > .01 || item.Raw != written[at].Raw)) at++;
            if (at == written.Length) throw new FormatException(Ui.Tr("找不到生成的事件，请调整时长或分段数"));
            lastTime = written[at++].Time;
        }
        return result;
    }
}
