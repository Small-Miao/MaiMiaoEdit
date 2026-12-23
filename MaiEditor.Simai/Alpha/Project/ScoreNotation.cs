using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MajdataCore;

namespace MaiEditor;

// 将临时解析坐标和来源坐标分开。重排和复位只改变物理流，不改变所属图层。
internal sealed record ScoreEvent(double Time, double Bpm, int Stream, string Raw, SourceRange Source,
    string Name = "", bool Global = false, int Offset = -1)
{
    public bool Note => Name.Length == 0;
    public bool Tempo => Name == "(";
    public bool Directive => Raw.StartsWith('@') || Raw.StartsWith('&');
}

internal sealed record ScoreText(string Body, AlphaSourceMap Map);

internal static class ScoreNotation
{
    public static readonly ParseLimits Limits = new(250000, 500000, 2000000, 300000);
    public static Chart Parse(string source, double first, Func<int, int>? locate = null)
    {
        if (source.Length > 12_000_000) throw new FormatException("工程展开后的谱面过长");
        var chart = new Codec { Limits = Limits }.ParseAlpha(source, first);
        if (chart.Errors.Count > 0)
        {
            var error = chart.Errors[0];
            throw new AlphaSourceException(locate?.Invoke(error.Position) ?? error.Position, error.Message +
                $"（位置 {error.Position}，{source[Math.Max(0,error.Position - 18)..Math.Min(source.Length,error.Position+42)]}）");
        }
        return chart;
    }

    public static bool Global(AlphaToken token) =>
        token.Command != null && (token.Command.category != AlphaCommandCategory.Note ||
            token.Command.kind == AlphaCommandKind.JudgeLine);

    public static List<ScoreEvent> Read(Chart chart, Func<int, int, int, SourceRange>? locate = null)
    {
        var timeline = chart.Alpha!;
        var events = new List<ScoreEvent>(chart.Notes.Count + timeline.Tokens.Count + chart.Tempos.Count);
        SourceRange Origin(int pos, int len, int stream) => locate?.Invoke(pos, len, stream) ?? new(pos, len, stream);
        foreach (var tempo in chart.Tempos.Concat(timeline.OverlayTempos))
            if (tempo.Length > 0)
                events.Add(new(tempo.Time, tempo.Bpm, tempo.Stream, "(" + Chart.Number(tempo.Bpm) + ")",
                    Origin(tempo.Position, tempo.Length, tempo.Stream), "(", Offset: tempo.Position));
        foreach (var token in timeline.Tokens)
        {
            if (token.Name == "叠加流") continue;
            events.Add(new(token.Time, AlphaEditing.EventBpm(chart, token), token.Stream, token.Raw,
                Origin(token.Position, token.Raw.Length, token.Stream), token.Name, Global(token), token.Position));
        }
        foreach (var n in chart.Notes)
        {
            double bpm = n.Stream == 0 ? chart.At(n.Time).Bpm :
                AlphaEditing.EventBpm(chart, new(n.Position, n.Raw, n.Time, n.Stream, ""));
            events.Add(new(n.Time, bpm, n.Stream, n.Raw, Origin(n.Position, n.Raw.Length, n.Stream), Offset: n.Position));
        }
        events.Sort((a,b) => a.Offset.CompareTo(b.Offset));
        return events;
    }

    public static AlphaSourceMap Identity(Chart chart)
    {
        var events = Read(chart);
        return new(events.Select(e => new SourceLink(e.Source, e.Offset, e.Raw.Length, e.Stream, e.Time))
            .Concat(chart.Alpha!.Streams.Select(s => new SourceLink(new(s.Position, 1, s.Stream, "layer"),
                s.Position, s.Raw.Length, s.Stream, s.Time))));
    }

    public static string Gap(double ms, double bpm)
    {
        if (ms <= .000001) return "";
        if (!double.IsFinite(ms) || ms > 1e12) throw new FormatException("拍点间隔过长");
        var gap = Grid(ms, bpm);
        return gap.Grid + gap.Commas;
    }
    // 同拍贴图若因分段取整相差一个浮点单位，按时间绘制时就会越过相邻层。
    // 模拟标准解析器的十进制累加，仅在最后一格需要校准时使用标准秒数格。
    internal static Codec.BeatGrid AlignedGrid(ref decimal cursor,double time,double bpm,bool align)
    {
        static decimal Step(string value,double bpm)
        {
            bool seconds = value[0]=='#';
            double v=double.Parse(seconds ? value[1..] : value,System.Globalization.CultureInfo.InvariantCulture);
            return (decimal)(seconds ? v*1000 : 240000/bpm/v);
        }
        decimal final = Math.Round((decimal)time,7);
        var step=Grid((double)(final-cursor),bpm);
        decimal next=cursor+step.Count*Step(step.Division,bpm);
        if (step.Tail!=null) next+=step.TailCount*Step(step.Tail,bpm);
        if (align && next!=final)
        {
            string seconds = "#"+((final-cursor)/1000m).ToString("0.#####################",System.Globalization.CultureInfo.InvariantCulture);
            step=new(seconds,1);
            next=cursor+Step(seconds,bpm);
        }
        cursor=next;
        return step;
    }

    static Codec.BeatGrid Grid(double ms, double bpm)
    {
        if (!double.IsFinite(ms) || ms < 0 || !double.IsFinite(bpm) || bpm <= 0) throw new FormatException("无效的拍点或变速");
        string seconds = "#" + Chart.Number(ms / 1000);
        var gap = Codec.BeatGap(ms, bpm, seconds);
        return gap.Count + gap.TailCount > 20 ? new(seconds, 1) : gap;
    }

    // 只重写未指定 BPM 的相对时值。SlideCode、中括号内贴图名、绝对秒值不参与替换。
    static readonly Regex relative = new(@"(?<=\[)\d+(?:\.\d+)?:\d+(?:\.\d+)?(?=\])",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(500));
    public static string AtTempo(ScoreEvent item, double bpm)
    {
        if (Math.Abs(item.Bpm - bpm) < .000001 || item.Tempo || item.Directive) return item.Raw;
        if (item.Note)
            return relative.Replace(item.Raw, m => Chart.Number(item.Bpm) + "#" + m.Value);
        string raw = item.Raw;
        foreach (var a in AlphaArgument.Parse(item.Raw).Where(a => a.Kind == AlphaValueKind.Duration)
            .OrderByDescending(a => a.Start))
            if (a.Value.Contains(':') && AlphaCommandGrammar.TryParseDuration(a.Value, (float)item.Bpm, out var seconds))
                raw = a.Replace(raw, Chart.Number(seconds));
        return raw;
    }

    // 流从同一个起始偏移挂载，长空白采用单个秒数格。末尾有意不为纯状态点增加额外一拍。
    public static ScoreText Write(IEnumerable<ScoreEvent> input, double first, int streamCount,
        IReadOnlyDictionary<int, SourceRange>? starts = null)
    {
        var groups = input.ToLookup(e => e.Stream);
        if (streamCount < 0 || streamCount > 60000) throw new FormatException("工程流数量超出上限");
        var text = new StringBuilder();
        List<SourceLink> links = [];
        void Emit(ScoreEvent e, string raw)
        {
            if (e.Source.Length > 0) links.Add(new(e.Source, text.Length, raw.Length, e.Stream, e.Time));
            text.Append(raw);
        }
        for (int stream = 1; stream <= streamCount; stream++)
        {
            int pos = text.Length;
            text.Append("@*{4}");
            Track(stream);
            text.Append("*@\n");
            if (starts?.TryGetValue(stream, out var span) == true)
                links.Add(new(span, pos, text.Length - pos - 1, stream, first));
        }
        Track(0);
        text.Append('E');
        return new(text.ToString(), new(links));

        void Track(int stream)
        {
            double bpm = 120;
            var points = groups[stream].GroupBy(e => Math.Round(e.Time, 8)).OrderBy(g => g.Key).ToArray();
            if (points.Length == 0) return;
            bool sprites = stream!=0 && groups[stream].Any(e => e.Note && AlphaDecompiler.Texture(e.Raw)!=null);
            decimal actual = (decimal)first;
            // 复用后的贴图流在前置帧上同样校准，避免超长留白把上一帧的尾数带到下一帧。
            Codec.BeatGrid Advance(int index) => AlignedGrid(ref actual,points[index].Key,bpm,true);
            if (sprites && points[0].Key-first>.000001)
            {
                var start = Advance(0);
                text.Append(start.Grid).Append(start.Commas);
            }
            else text.Append(Gap(points[0].Key - first, bpm));
            for (int index = 0; index < points.Length; index++)
            {
                var moment = points[index];
                if (moment.Key < first - .00001) throw new AlphaSourceException(moment.First().Source.Start, "事件早于谱面起点");
                var tempo = moment.LastOrDefault(e => e.Tempo);
                // 物件与事件所依赖的 BPM 可以不同。副流在本拍开始处选择其首个物件的原始 BPM。
                double target = tempo?.Bpm ?? (stream == 0 ? bpm :
                    (moment.FirstOrDefault(e => e.Note) ?? moment.First()).Bpm);
                if (tempo != null) Emit(tempo, tempo.Raw);
                else if (Math.Abs(bpm - target) > .000001) text.Append('(').Append(Chart.Number(target)).Append(')');
                bpm = target;
                foreach (var e in moment)
                {
                    if (e.Note || e.Tempo) continue;
                    if (e.Directive) text.Append('\n');
                    Emit(e, AtTempo(e, bpm));
                    if (e.Directive) text.Append('\n');
                }
                bool last = index + 1 == points.Length;
                var gap = last ? new Codec.BeatGrid("4", 1) : sprites ? Advance(index+1) : Grid(points[index + 1].Key - moment.Key, bpm);
                var notes = moment.Where(e => e.Note).ToArray();
                if (!last || notes.Length > 0) text.Append(gap.Grid);
                if (notes.Length > 0)
                {
                    for (int i = 0; i < notes.Length; i++)
                    {
                        if (i != 0) text.Append('/');
                        Emit(notes[i], AtTempo(notes[i], bpm));
                    }
                }
                if (!last || notes.Length > 0) text.Append(gap.Commas);
                if (index % 16 == 15 && stream == 0) text.Append('\n');
                if (index > 300000 || text.Length > 12_000_000) throw new FormatException("编译结果超出安全长度");
            }
        }
    }
}
