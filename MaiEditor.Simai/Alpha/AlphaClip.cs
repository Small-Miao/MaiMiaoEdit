using MajdataCore;

namespace MaiEditor;

// 时间轴与参数面板共用源区间。字幕时长、滤镜包络、状态过渡和媒体关闭命令各自保留原语义。
public sealed class AlphaClip
{
    public AlphaToken Token { get; }
    public string Target { get; }
    public string Caption { get; }
    // 合并同一属性的初始值与实时变化，流号、作用对象和原始命令仍属于独立片段。
    public string Key => Token.Name switch
    {
        "ALPHAV" => "ALPHA", "ANGLEV" => "ANGLE", "COLORV" => "COLOR", "SIZEV" => "SIZE",
        _ => Token.Name
    };
    public double Start => Token.Time;
    public double Length { get; }
    public double End => Start + Length;
    public bool Transition { get; }
    public AutomationRun? Automation { get; }
    public bool Resizable => Automation != null || duration != null || Token.Name == "TEXT" || MediaOn;

    public AlphaClip Fold(AutomationRun group) => new(this, group);
    AlphaClip(AlphaClip first, AutomationRun group)
    {
        Token = first.Token;
        beat = first.beat;
        Target = group.Target;
        Caption = group.IsPair ? Ui.Tr("到时关闭") : Ui.F($"曲线 · {group.SegmentCount} 段");
        Length = group.Duration;
        Automation = group;
    }
    public bool MediaOn { get; }
    public AlphaToken? Stop { get; }
    readonly AlphaArgument? duration;
    readonly AlphaArgument? content;
    readonly double edges;
    readonly double beat;

    AlphaClip(AlphaToken token, double bpm, AlphaToken? stop)
    {
        Token = token;
        beat = 60000 / bpm;
        var args = AlphaArgument.Parse(token.Raw);
        double Milliseconds(AlphaArgument? arg) => arg != null &&
            AlphaCommandGrammar.TryParseDuration(arg.Value, (float)bpm, out float seconds) && float.IsFinite(seconds)
                ? Math.Max(0, seconds * 1000d) : 0;
        content = args.FirstOrDefault(a => a.Label == "内容");
        Target = token.Name == "TEXT" ? args.FirstOrDefault(a => a.Label == "图层")?.Value ?? "0" :
            args.FirstOrDefault(a => a.Label == "作用对象")?.Value ?? "";
        Caption = (content?.Value.Trim('"').Replace("\\\"", "\"").Replace("\\n", " ") ??
            args.FirstOrDefault(a => a.Kind == AlphaValueKind.MediaPath)?.Value ?? "").Replace('\n', ' ').Replace('\r', ' ');
        MediaOn = token.Name is "AUDIO" or "PVOVERLAY" && args.FirstOrDefault()?.Value.Equals("true", StringComparison.OrdinalIgnoreCase) == true;
        if (MediaOn)
        {
            Stop = stop;
            Length = stop == null ? 0 : Math.Max(0, stop.Time - Start);
            return;
        }
        duration = args.FirstOrDefault(a => a.Kind == AlphaValueKind.Duration && a.Label is "持续" or "停留");
        if (duration == null && token.Name != "TEXT")
        {
            duration = args.FirstOrDefault(a => a.Kind == AlphaValueKind.Duration && a.Label == "过渡");
            Transition = duration != null;
        }
        if (duration?.Label == "停留")
            edges = args.Where(a => a.Label is "渐入" or "渐出").Sum(Milliseconds);
        Length = edges + Milliseconds(duration);
    }

    public static AlphaClip[] Read(Chart map)
    {
        if (map.Alpha == null) return [];
        var result = new List<AlphaClip>();
        Dictionary<(string, int), AlphaToken> media = [];
        foreach (var t in map.Alpha.Tokens.Where(IsDesignEvent).OrderBy(t => t.Time).Reverse())
        {
            var key = (t.Name, t.Stream);
            result.Add(new(t, AlphaEditing.EventBpm(map, t), media.GetValueOrDefault(key)));
            if (t.Name is "AUDIO" or "PVOVERLAY")
            {
                if (AlphaArgument.Parse(t.Raw).FirstOrDefault()?.Value.Equals("false", StringComparison.OrdinalIgnoreCase) == true)
                    media[key] = t;
                else media.Remove(key);
            }
        }
        result.Reverse();
        return result.ToArray();
    }

    // 旧式 <H倍率> 也属于 HS，它没有命令描述符。
    public static bool IsDesignEvent(AlphaToken item) => item.Command != null || item.Name == "HS";
    public static bool IsMarker(AlphaToken item) => !IsDesignEvent(item);

    // Native durations use the BPM at the event start and can be expressed as beat ratios.
    public double SnapLength(double length, int divisor)
    {
        double step = beat / divisor;
        double min = Math.Max(1, Math.Ceiling(edges / step - .00001));
        return Math.Max(min, Math.Round(length / step, MidpointRounding.AwayFromZero)) * step;
    }

    double AutomationMinimum => Automation is { } run ? run.IsPair ? 1 : run.SegmentCount : throw new InvalidOperationException();

    // Allow only arithmetic and serialized timing roundoff, not the cell reuse tolerance.
    double ResizeRoundoff(double end)
    {
        double scale = Math.Max(Math.Abs(Start), Math.Abs(end));
        return Math.Max(1e-9, 8 * (Math.BitIncrement(scale) - scale));
    }

    public double SnapAutomationLength(Chart ruler, double end, int divisor)
    {
        double minimum = AutomationMinimum;
        double minEnd = Start + minimum;
        double snappedEnd = BeatGrid.Snap(ruler, Math.Max(end, minEnd), divisor);
        // If the nearest line is too early, use the first line that can fit every segment.
        if (snappedEnd < minEnd - ResizeRoundoff(minEnd)) snappedEnd = BeatGrid.Step(ruler, snappedEnd, divisor, 1);
        double length = snappedEnd - Start;
        return Math.Abs(length - minimum) <= ResizeRoundoff(snappedEnd) ? minimum : length;
    }

    public (string Text, Chart Chart, AutomationPlan Plan, double Length) ResizeAutomation(string source, Chart map,
        double first, Chart ruler, double length, int divisor, bool confirmed = false)
    {
        double minimum = AutomationMinimum;
        var run = Automation!;
        var automation = new AlphaAutomation(map, Token, Target, run);
        while (true)
        {
            var plan = automation.Retime(length);
            string text = plan.Apply(source, first, out var after, out double lastTime, confirmed: true);
            // Cell reuse may move a real end command or final sample slightly earlier. If that
            // makes the written span too short, try the next ruler line against the original text.
            if (run.Stop == null && !run.IsSampled || lastTime >= Start + minimum - ResizeRoundoff(lastTime))
            {
                plan.CheckConfirmation(confirmed);
                return (text, after, plan, length);
            }
            length = BeatGrid.Step(ruler, Start + length, divisor, 1) - Start;
        }
    }

    public string Resize(double length, int divisor)
    {
        double ms = Math.Max(0, SnapLength(length, divisor) - edges);
        string span = BeatValue(ms, beat, divisor);
        if (duration != null) return duration.Replace(Token.Raw, span);
        if (content != null) return Token.Raw.Insert(content.Start + content.Count, "," + span);
        throw new FormatException(Ui.Tr("这条事件没有单独的时长"));
    }

    public static string BeatValue(double ms, double beat, int divisor)
    {
        double ticks = ms * divisor / beat;
        if (!double.IsFinite(ticks) || ticks < 0 || ticks > int.MaxValue || divisor is < 1 or > 192)
            throw new FormatException(Ui.Tr("无效的节拍时长"));
        if (Math.Abs(ticks - Math.Round(ticks)) > .0001) return Chart.Number(Math.Round(ms / 1000, 9));
        int a = divisor * 4, b = (int)Math.Round(ticks);
        int x = a, y = b;
        while (y > 0) (x, y) = (y, x % y);
        return $"{a / x}:{b / x}";
    }

    public string Write(string source, Chart map, double first, double time, double length, int divisor, bool resize)
    {
        if (Automation is { } run)
        {
            if (!resize) return AlphaEditing.EditEvents(source, map, first, run.Members.ToArray(), time - Start);
            var ruler = AlphaEditing.Ruler(map, AlphaEditing.Stream(map, Token.Stream));
            return ResizeAutomation(source, map, first, ruler, SnapAutomationLength(ruler, Start + length, divisor), divisor).Text;
        }
        if (!MediaOn)
            return AlphaEditing.Write(source, map, time, Token.Stream, resize ? Resize(length, divisor) : Token.Raw, Token);
        double end = resize ? Start + SnapLength(length, divisor) : time + Length;
        bool Paired(AlphaToken t) => t.Stream == Token.Stream && t.Name == Token.Name && t != Token && t != Stop;
        if (map.Alpha!.Tokens.Any(t => Paired(t) && t.Time >= Math.Min(Start, time) - .00001 && t.Time <= Math.Max(end, End) + .00001))
            throw new FormatException(Ui.Tr("请勿跨过同轨的媒体事件"));
        if (!resize && Stop == null) return AlphaEditing.Write(source, map, time, Token.Stream, Token.Raw, Token);
        if (Stop != null)
        {
            source = AlphaEditing.Write(source, map, Stop.Time, Token.Stream, "", Stop);
            map = new Codec().Parse(source, first);
        }
        if (!resize)
        {
            var start = map.Alpha?.Tokens.FirstOrDefault(t => t.Stream == Token.Stream && t.Time == Start && t.Raw == Token.Raw)
                ?? throw new FormatException(Ui.Tr("未找到媒体起点"));
            source = AlphaEditing.Write(source, map, time, Token.Stream, Token.Raw, start);
            map = new Codec().Parse(source, first);
        }
        return AlphaEditing.Write(source, map, end, Token.Stream, Stop?.Raw ?? $"<{Token.Name}*(False)>");
    }
}
