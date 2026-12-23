using System.Text;
using static MaiEditor.PlusSyntax;

namespace MaiEditor;

// 绝对拍内联物件属于主谱。借助一次只读定时，把在不同拍生效的实时属性恢复到各自的时间点。
internal sealed partial class AlphaPlus
{
    readonly Dictionary<int, (double Time, double Bpm)> anchors = [];
    readonly Dictionary<int, Dictionary<string,string>> objects = [];
    readonly Dictionary<string, string> sprites = new(StringComparer.Ordinal);
    readonly Dictionary<string,SourceRange> spritePaths = new(StringComparer.Ordinal);
    ProjectClock? baseClock;
    readonly MappedSource trailing = new();
    void LinkObject(MappedSource output,Dictionary<string,string> args)
    {
        int position=output.Buffer.Length;
        objects.Add(output==trailing ? ~position : position,args);
    }
    void MountTrailing(MappedSource main)
    {
        int prefix=trailing.Buffer.Length;
        if (prefix==0) return;
        // 源码末尾的绝对拍物件可以回到第一拍。保留原有 @at 在主谱中的变速挂载点。
        main.Prepend(trailing);
        var copy=objects.ToArray();
        objects.Clear();
        foreach (var (k,v) in copy) objects.Add(k<0 ? ~k : k+prefix,v);
        var blocks=anchored.ToArray();
        anchored.Clear();
        foreach (var (k,v) in blocks) anchored.Add(k+prefix,v);
    }

    AlphaBuild TimeObjects(MappedSource main, Chart skeleton, AlphaDifficulty? previous)
    {
        var resolved = new AlphaPlus(source, first, presets) { baseClock = new(skeleton, first) };
        foreach (var flow in skeleton.Alpha!.Streams)
            if (objects.ContainsKey(flow.Position))
                resolved.anchors.Add(main.Origin(flow.Position, 1).Start, (flow.Time, AlphaEditing.EventBpm(skeleton, flow)));
        return resolved.Lower(previous);
    }

    // 只有完整的 $标识符 属于别名，保留标准谱原有的 $logo.png 等合法文件名。
    static bool SpriteName(string text,int start,out int end)
    {
        end = start + 3;
        if (!text.AsSpan(start).StartsWith("~[$")) return false;
        while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end]=='_')) end++;
        return end>start+3 && end<text.Length && text[end]==']';
    }

    string Sprite(string name)
    {
        if (!sprites.TryGetValue(name, out string? path)) throw new FormatException("贴图未定义 " + name);
        return path;
    }

    void ObjectAt(string text, ref int p, MappedSource output, int start)
    {
        p += 3;
        Spaces(text, ref p);
        int at = p;
        while (p < text.Length && (char.IsAsciiDigit(text[p]) || text[p] is ':' or '.' or 'b')) p++;
        string when = text[at..p];
        Spaces(text, ref p);
        int head = p;
        while (p < text.Length && text[p] is not ('{' or '\r' or '\n'))
            p = text[p] == '[' ? Close(text,p) + 1 : p + 1;
        string note = text[head..p].Trim();
        var raw = Take(text, ref p, '{');
        if (note.Length == 0 || note.Contains('*') && note.Contains('<') || note.Contains('@') || note.Contains("||"))
            throw new FormatException("@at 后需要单个物件和属性块");
        var origin = new SourceRange(start, p - start, 0, "object");
        if (baseClock == null)
        {
            LinkObject(output,[]);
            output.Add("@*{4},*@",origin);
            return;
        }
        int texture = note.IndexOf("~[$",StringComparison.Ordinal);
        if (texture >= 0 && SpriteName(note,texture,out int end))
        {
            note = note[..(texture + 2)] + Sprite(note[(texture+3)..end]) + note[end..];
        }
        var (cursor, inherited) = anchors[start];
        double hit = baseClock.Parse(when);
        var args = Options(raw);
        double bpm = args.Remove("bpm", out var value) ? Number(value) : baseClock.Bpm(hit);
        if (bpm is < 1 or > 10000) throw new FormatException("物件 BPM 超出范围");
        LinkObject(output,args);
        var timeline = new List<(double Time,string Cmd)>();
        foreach (var (key, property) in args)
        {
            // 实时通道的初值从此处主谱挂载点开始，后续值以绝对坐标指定。
            if (property.StartsWith('[') && property.EndsWith(']'))
            {
                foreach (var keyframe in Split(property[1..^1]))
                {
                    int index = keyframe.LastIndexOf('@');
                    double time = index < 0 ? cursor : baseClock.Parse(keyframe[(index+1)..]);
                    timeline.Add((time, Attribute(key, index < 0 ? keyframe : keyframe[..index])));
                }
            }
            else timeline.Add((cursor, Attribute(key,property)));
        }
        timeline.Add((hit,""));
        var s = new StringBuilder("@*{4}");
        if (Math.Abs(inherited - bpm) >= .000001) s.Append('(').Append(Chart.Number(bpm)).Append(')');
        bool afterNote = false;
        decimal actual = (decimal)cursor;
        bool sprite = AlphaDecompiler.Texture(note)!=null;
        foreach (var point in timeline.OrderBy(k => k.Time).ThenBy(k => k.Cmd == "").GroupBy(k => Math.Round(k.Time,7)))
        {
            double next = point.First().Time;
            if (next < cursor - .000001)
                throw new FormatException("绝对定位物件或关键帧早于挂载点，请将所在行移到主谱前方");
            string gap;
            if (sprite && next-cursor>.000001)
            {
                var step = ScoreNotation.AlignedGrid(ref actual,next,bpm,point.Any(k=>k.Cmd.Length==0));
                gap=step.Grid+step.Commas;
            }
            else gap=ScoreNotation.Gap(next-cursor,bpm);
            if (afterNote)
            {
                if (gap.Length == 0) throw new FormatException("两个位置过近，请合并关键帧");
                int comma = gap.IndexOf(',');
                s.Insert(s.Length - note.Length, gap[..comma]).Append(gap[comma..]);
            }
            else s.Append(gap);
            cursor = next;
            afterNote = false;
            foreach (var (_,cmd) in point)
            {
                if (cmd.Length > 0) s.Append(cmd);
                else { s.Append(note); afterNote = true; }
            }
        }
        if (afterNote) s.Append(',');
        output.Add(s.Append("*@").ToString(), origin);
    }
}

public static partial class AlphaDecompiler
{
    public static string? Texture(string raw)
    {
        // Touch 半径和借轨也使用 ~[]，从各段中取真实贴图。保留路径原文以便别名往返。
        int start = 0;
        while ((start = raw.IndexOf("~[",start,StringComparison.Ordinal)) >= 0)
        {
            start += 2;
            int end = raw.IndexOf(']',start);
            if (end < 0) break;
            string path = raw[start..end];
            if (!path.Contains('[') && MajdataCore.SlidePathParser.IsSkinPathUsable(path,out _)) return path;
        }
        return null;
    }

    static string? Single(AlphaToken flow, ScoreEvent note, IEnumerable<ScoreEvent> commands,
        ProjectClock clock, Dictionary<string,string> sprites)
    {
        if (flow.Raw.Contains("||") || flow.Raw.Contains("|*") || note.Raw.Contains('@')) return null;
        var props = new Dictionary<string,(bool Live, List<(double Time, string Value)> Values)>();
        foreach (var e in commands)
        {
            if (e.Tempo || e.Note) continue;
            if (e.Name is not ("FAKE" or "COLOR" or "SIZE" or "ANGLE" or "ALPHA" or
                "COLORV" or "SIZEV" or "ANGLEV" or "ALPHAV" or "HS" or "SV" or "SPAWN" or "SPAWNMODE" or "DESTROY")) return null;
            string val = e.Raw[(e.Raw.IndexOf('*')+1)..^1];
            if (Split(val).Length != 1 || val.Contains(':') || val.Contains('@')) return null;
            string key = e.Name.ToLowerInvariant();
            int eq = val.IndexOf('=');
            if (eq > 0)
            {
                key += "." + val[..eq].Trim();
                val = val[(eq+1)..].Trim();
            }
            else val = val.Trim();
            if (val.StartsWith('(') && val.EndsWith(')') && Split(val[1..^1]).Length >= 4) return null;
            if (!props.TryGetValue(key, out var entry)) props[key] = entry = (e.Name.EndsWith('V') || e.Name == "SV", []);
            entry.Values.Add((e.Time, val));
        }
        if (props.Count == 0) return null;
        List<string> fields = [];
        if (note.Raw.Contains(':') && Math.Abs(note.Bpm - clock.Bpm(note.Time)) > .000001)
            fields.Add("bpm=" + Chart.Number(note.Bpm));
        foreach (var (key, (live, rawValues)) in props)
        {
            string value;
            if (!live && rawValues.Count == 1 && rawValues[0].Time <= note.Time + .000001)
                value = rawValues[0].Value;
            else
            {
                var values = rawValues.Select(v => Math.Abs(v.Time - flow.Time) > .000001
                    ? v.Value + "@" + clock.Place(v.Time) : v.Value).ToArray();
                value = values.Length == 1 && !values[0].Contains('@') ? values[0] : "[" + string.Join(',',values) + "]";
            }
            fields.Add(key == "fake" && value.Equals("True",StringComparison.OrdinalIgnoreCase) ? "fake" : key + "=" + value);
        }
        string raw = note.Raw;
        if (Texture(raw) is { } path && sprites.TryGetValue(path, out var sprite))
            raw = raw.Replace("~[" + path + "]", "~[$" + sprite + "]",StringComparison.Ordinal);
        return "@at " + clock.Place(note.Time) + " " + raw + "{" + string.Join(',', fields) + "}";
    }
}
