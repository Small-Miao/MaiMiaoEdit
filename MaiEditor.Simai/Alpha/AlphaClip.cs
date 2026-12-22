using MajdataCore;

namespace MaiEditor;

public enum ClipHandle { Body, Head, Tail, FadeIn, FadeOut }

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
    public bool Resizable => Pattern != null || duration != null || Token.Name == "TEXT" || MediaOn || Paired;
    public bool MediaOn { get; }
    public bool Paired => Stop != null;
    public double FadeIn { get; }
    public double FadeOut { get; }
    public bool CanFadeIn => Paired && TransitionAllowed(Token);
    public bool CanFadeOut => Stop != null && TransitionAllowed(Stop);
    public AlphaToken? Stop { get; }
    readonly AlphaArgument? duration;
    readonly AlphaArgument? content;
    readonly double edges;
    readonly double beat;

    AlphaClip(AlphaToken token, double bpm, AlphaToken? stop, double stopBpm)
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
        if (MediaOn || stop != null && State(token) == true)
        {
            Stop = stop;
            FadeIn = Milliseconds(args.FirstOrDefault(a => a.Label == "过渡"));
            if (stop != null && TransitionOf(stop) is { } end &&
                AlphaCommandGrammar.TryParseDuration(end.Value,(float)stopBpm,out float sec) && float.IsFinite(sec))
                FadeOut = Math.Max(0,sec * 1000d);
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

    public AlphaPattern? Pattern { get; }

    public AlphaClip(AlphaPattern pattern,string name,AlphaToken first,double end)
    {
        Pattern = pattern;
        Caption = name;
        Target = "";
        Token = first;
        Length = Math.Max(0,end-first.Time);
    }

    public static AlphaClip[] Read(Chart map)
    {
        if (map.Alpha == null) return [];
        var result = new List<AlphaClip>();
        Dictionary<(string, int), (AlphaToken? Token,double Bpm)> stops = [];
        foreach (var t in map.Alpha.Tokens.Where(IsDesignEvent).OrderBy(t => t.Time).Reverse())
        {
            var key = (t.Name,t.Stream);
            var state = State(t);
            var (stop,stopBpm) = state == true ? stops.GetValueOrDefault(key) : default;
            double bpm = AlphaEditing.EventBpm(map,t);
            result.Add(new(t,bpm,stop,stopBpm));
            if (state == false) stops[key] = (t,bpm);
            else if (state == true || t.Command!.SupportsDefaultReset && t.Raw.Contains("default",StringComparison.OrdinalIgnoreCase))
                stops.Remove(key);
        }
        result.Reverse();
        return result.ToArray();
    }

    public static bool IsDesignEvent(AlphaToken item) => item.Command != null;

    public static bool? State(AlphaToken token)
    {
        if (token.Command == null || !token.Command.forms.Any(f => f.kind == AlphaArgumentFormKind.StateOn)) return null;
        string body = AlphaCommandGrammar.Unwrap(token.Raw[(token.Raw.IndexOf('*')+1)..^1]);
        int comma = body.IndexOf(',');
        return bool.TryParse(comma < 0 ? body : body[..comma],out bool state) ? state : null;
    }

    static AlphaArgument? TransitionOf(AlphaToken token) =>
        AlphaArgument.Parse(token.Raw).FirstOrDefault(a => a.Label == "过渡");

    static bool TransitionAllowed(AlphaToken token) => token.Command!.forms.Any(f =>
        f.kind == (State(token) == true ? AlphaArgumentFormKind.StateOn : AlphaArgumentFormKind.StateOff) &&
        f.slots.Any(s => s.kind == AlphaValueKind.Duration));

    static string TransitionText(AlphaToken token,string value)
    {
        if (!TransitionAllowed(token)) throw new FormatException("这条指令不支持渐变");
        if (TransitionOf(token) is { } old) return old.Replace(token.Raw,value);
        var args = AlphaArgument.Parse(token.Raw);
        var tail = args[^1];
        if (args.Count > 1 && tail.Kind == AlphaValueKind.Boolean)
            return token.Raw.Insert(tail.Start,value+",");
        if (token.Raw.EndsWith(")>")) return token.Raw.Insert(token.Raw.Length-2,","+value);
        return "<"+token.Name+"*("+token.Raw[(token.Raw.IndexOf('*')+1)..^1]+","+value+")>";
    }

    // 区间保留一对开关，单点则只留下持续设定；瞬时形式把区间长度带回持续参数。
    public string ChangeMode(string source,Chart map,double first,string mode,int divisor)
    {
        if (mode is not ("Span" or "Instant" or "Step")) throw new FormatException("未知状态模式");
        string changed = AlphaModes.Switch(Token.Raw,mode=="Instant" ? "Instant" : "True");
        var field = AlphaArgument.Parse(changed).FirstOrDefault(a=>a.Kind==AlphaValueKind.Duration);
        if (mode=="Instant" && field!=null && Paired) changed=field.Replace(changed,BeatValue(Length,beat,divisor));
        if (mode!="Instant" && field is { Label:"过渡" } && (mode=="Step" || !Paired))
        {
            string plain=changed.Remove(field.Start-1,field.Count+1);
            if (AlphaCommandGrammar.TryValidate(plain[1..^1],(float)(60000/beat),out _)) changed=plain;
        }
        if (Stop!=null && mode!="Span") source=source.Remove(Stop.Position,Stop.Raw.Length);
        source=source.Remove(Token.Position,Token.Raw.Length).Insert(Token.Position,changed);
        if (mode=="Span" && Stop==null)
        {
            double end=Start+Math.Max(Length,beat);
            CheckOverlap(map,Start,end);
            string stop=AlphaModes.Switch(changed,"False");
            source=AlphaEditing.Write(source,new Codec().Parse(source,first),end,Token.Stream,stop);
        }
        return source;
    }

    public string Edit(string source,Chart map,double first,ClipHandle part,double time,double length,int divisor)
    {
        if (part is ClipHandle.FadeIn or ClipHandle.FadeOut)
        {
            var token = part == ClipHandle.FadeIn ? Token : Stop ?? throw new FormatException("没有关闭事件");
            double local = 60000 / AlphaEditing.EventBpm(map,token);
            double ms = Math.Clamp(Math.Round(length*divisor/local)*local/divisor,0,Length);
            string value = ms < .001 ? "0" : BeatValue(ms,local,divisor);
            string changed = TransitionText(token,value);
            return source.Remove(token.Position,token.Raw.Length).Insert(token.Position,changed);
        }
        if (part == ClipHandle.Head && Paired)
        {
            if (time >= End - .001) throw new FormatException("起点必须早于关闭拍");
            CheckOverlap(map,time,End);
            return AlphaEditing.Write(source,map,time,Token.Stream,Token.Raw,Token);
        }
        return Write(source,map,first,time,length,divisor,part == ClipHandle.Tail);
    }

    void CheckOverlap(Chart map,double time,double end)
    {
        if (map.Alpha!.Tokens.Any(t => t.Stream == Token.Stream && t.Name == Token.Name && t != Token && t != Stop &&
            State(t) != null && t.Time >= Math.Min(Start,time)-.00001 && t.Time <= Math.Max(end,End)+.00001))
            throw new FormatException("请勿跨过同轨的开关事件");
    }

    // 拖尾使用物件所在拍的网格。相同的拍值约成最短整数比例。
    public double SnapLength(double length, int divisor)
    {
        double step = beat / divisor;
        double min = Math.Max(1, Math.Ceiling(edges / step - .00001));
        return Math.Max(min, Math.Round(length / step, MidpointRounding.AwayFromZero)) * step;
    }

    public string Resize(double length, int divisor)
    {
        double ms = Math.Max(0, SnapLength(length, divisor) - edges);
        string span = BeatValue(ms, beat, divisor);
        if (duration != null) return duration.Replace(Token.Raw, span);
        if (content != null) return Token.Raw.Insert(content.Start + content.Count, "," + span);
        throw new FormatException("这条事件没有单独的时长");
    }

    public static string BeatValue(double ms, double beat, int divisor)
    {
        double ticks = ms * divisor / beat;
        if (!double.IsFinite(ticks) || ticks < 0 || ticks > int.MaxValue || divisor is < 1 or > 192)
            throw new FormatException("无效的节拍时长");
        if (Math.Abs(ticks - Math.Round(ticks)) > .0001) return Chart.Number(Math.Round(ms / 1000, 9));
        int a = divisor * 4, b = (int)Math.Round(ticks);
        int x = a, y = b;
        while (y > 0) (x, y) = (y, x % y);
        return $"{a / x}:{b / x}";
    }

    public string Write(string source, Chart map, double first, double time, double length, int divisor, bool resize)
    {
        if (!MediaOn && !Paired)
            return AlphaEditing.Write(source, map, time, Token.Stream, resize ? Resize(length, divisor) : Token.Raw, Token);
        double end = resize ? Start + SnapLength(length, divisor) : time + Length;
        CheckOverlap(map,time,end);
        if (!resize && Stop == null) return AlphaEditing.Write(source, map, time, Token.Stream, Token.Raw, Token);
        if (Stop != null)
        {
            source = AlphaEditing.Write(source, map, Stop.Time, Token.Stream, "", Stop);
            map = new Codec().Parse(source, first);
        }
        if (!resize)
        {
            var start = map.Alpha?.Tokens.FirstOrDefault(t => t.Stream == Token.Stream && t.Time == Start && t.Raw == Token.Raw)
                ?? throw new FormatException("未找到片段起点");
            source = AlphaEditing.Write(source, map, time, Token.Stream, Token.Raw, start);
            map = new Codec().Parse(source, first);
        }
        return AlphaEditing.Write(source, map, end, Token.Stream, Stop?.Raw ?? $"<{Token.Name}*(False)>");
    }
}
