using System.Text;
using static MaiEditor.PlusSyntax;

namespace MaiEditor;

// 选区操作只改源对象。重复图案、宏调用和轨道保持各自的事务边界。
public static partial class ProjectEditing
{
    public static AlphaBuild Optimize(string standard, double first, IReadOnlySet<int>? selected = null,
        bool intoMain = false, CompileOptions? options = null)
    {
        var input = AlphaCompiler.Expand(standard,first);
        return AlphaCompiler.Pack(input,first,options ?? new(),selected,intoMain);
    }

    public static string Extract(string standard, double first, IReadOnlyCollection<Note> selection)
    {
        if (selection.Count == 0) throw new FormatException("请先选中物件");
        var chart = ScoreNotation.Parse(standard,first);
        var moved = selection.Select(n => n.Position).ToHashSet();
        var selected = chart.Notes.Where(n => moved.Contains(n.Position)).ToArray();
        if (selected.Length != moved.Count) throw new FormatException("选区已改变，请重新选择");
        // 每个来源流独立克隆它的动态和静态通道，避免把实时过渡冻结成某一帧。
        var groups = selected.Select(n => n.Stream).Distinct().Order().Select((id,index) => (id,index))
            .ToDictionary(p => p.id,p => p.index + 1);
        var items = ScoreNotation.Read(chart).Where(e => groups.ContainsKey(e.Stream) && !e.Global && !e.Directive &&
            (!e.Note || moved.Contains(e.Offset))).Select(e => e with { Stream = groups[e.Stream] });
        var extra = ScoreNotation.Write(items,first,groups.Count);
        var next = extra.Body[..^1] + Edits.ReplaceGroup(standard,selected.Select(n => (n,"")));
        var allocation = Enumerable.Range(0,chart.Alpha!.Streams.Length + 1).Select(i => i == 0 ? 0 : i + groups.Count).ToArray();
        var transferred = selected.ToDictionary(n => n.Position,n => groups[n.Stream]);
        EquivalenceVerifier.Compare(chart,ScoreNotation.Parse(next,first),allocation,transferred).Require();
        return next;
    }

    public static string Name(string value)
    {
        var s = value.Trim();
        if (s.Length is 0 or > 96 || s.IndexOfAny(['"','\r','\n','\\']) >= 0)
            throw new FormatException("名称应为 1 至 96 个字，不能含引号或换行");
        return s;
    }
    public static string Append(string source,string fragment) =>
        source.TrimEnd() + "\n\n" + fragment.Trim() + "\n";

    public static string CreateLayer(string source,string name,string body = "",string options = "syncBpm") =>
        Append(source,"@layer \"" + Name(name) + "\" [" + options + "] {\n    " + body + "\n}");

    public static string Replace(string text,IEnumerable<Patch> edits)
    {
        var s = new StringBuilder(text.Length);
        int start = 0;
        foreach (var edit in edits.OrderBy(p => p.Start))
        {
            if (edit.Start < start || edit.Start + edit.Count > text.Length) throw new FormatException("选区范围冲突");
            s.Append(text,start,edit.Start-start).Append(edit.Text);
            start = edit.Start + edit.Count;
        }
        return s.Append(text,start,text.Length-start).ToString();
    }

    public static Dictionary<string,string> Properties(AlphaBuild build, Note note)
    {
        if (build.Map.ToSource(note.Position) is not { Source.Kind: "inline" or "object" } link) return new();
        var raw = build.Difficulty.Source[link.Source.Start..link.Source.End];
        int brace = raw.LastIndexOf('{');
        return brace < 0 ? new() : Options(raw[(brace+1)..^1]);
    }

    public static string Modify(AlphaBuild build,IEnumerable<Note> notes, Action<Dictionary<string,string>>? change = null,
        Func<Note,string>? replace = null,bool duplicate = false)
    {
        var source = build.Difficulty.Source;
        List<(Note,string)> edits = [];
        foreach (var n in notes)
        {
            var link = build.Map.ToSource(n.Position) ?? throw new FormatException("当前物件缺少源码坐标");
            var span = link.Source;
            if (build.Difficulty.Layers[span.Layer].Locked) throw new FormatException("请先解锁所选图层");
            if (span.Kind is not ("" or "object" or "inline")) throw new FormatException("这是图案中的物件，请先解组或编辑宏定义");
            string raw = source[span.Start..span.End];
            bool at = span.Kind == "object";
            var owner = n with { Position = span.Start, Raw = raw };
            if (duplicate)
            {
                edits.Add((owner,raw + (at ? "\n" : "/") + raw));
                continue;
            }
            var replacement = replace?.Invoke(n);
            if (replacement == "") { edits.Add((owner,"")); continue; }
            if (change == null && replacement == n.Raw) continue;
            int brace = span.Kind is "inline" or "object" ? raw.LastIndexOf('{') : -1;
            var properties = Properties(build,n);
            change?.Invoke(properties);
            int prefix = 0;
            if (at)
            {
                prefix = 3;
                Spaces(raw,ref prefix);
                while (prefix < raw.Length && (char.IsAsciiDigit(raw[prefix]) || raw[prefix] is ':' or '.' or 'b')) prefix++;
                Spaces(raw,ref prefix);
                if (prefix >= brace) throw new FormatException("物件坐标有误");
            }
            string name = replacement ?? raw[prefix..(brace < 0 ? raw.Length : brace)];
            // 改 D 键或拖点时保留共享贴图别名，仅更换素材时改写路径。
            if (replace != null && raw.IndexOf("~[$",StringComparison.Ordinal) is int alias && alias >= 0 &&
                AlphaDecompiler.Texture(n.Raw) is { } path && AlphaDecompiler.Texture(name) == path)
            {
                int close = raw.IndexOf(']',alias);
                if (close > alias) name = name.Replace("~["+path+"]",raw[alias..(close+1)],StringComparison.Ordinal);
            }
            string suffix = change == null && brace >= 0 ? raw[brace..] : properties.Count == 0 && !at ? "" : "{" +
                string.Join(',',properties.Select(p => p.Key == "fake" && p.Value.Equals("True",StringComparison.OrdinalIgnoreCase)
                    ? "fake" : p.Key + "=" + p.Value)) + "}";
            edits.Add((owner,raw[..prefix] + name + suffix));
        }
        return Edits.ReplaceGroup(source,edits);
    }

    // 内联覆盖可能将一个音符分配到新的物理流。同拍同图同名时，按源码顺序找回原选区和副本。
    public static List<Note> EditedSelection(AlphaBuild before,AlphaBuild after,IReadOnlyList<Note> notes,
        bool duplicate = false,int removed = 0)
    {
        if (after.Chart.Notes.Count != before.Chart.Notes.Count + (duplicate ? notes.Count : -removed))
            throw new FormatException("物件数与编辑操作不符，请在 Alpha+ 源码中检查");
        if (removed != 0) return [];
        static IEnumerable<Note> Ordered(AlphaBuild build) => build.Chart.Notes
            .OrderBy(n => build.Map.ToSource(n.Position)?.Source.Start ?? int.MaxValue).ThenBy(n=>n.Position);
        var selected = notes.Select(n=>n.Position).ToHashSet();
        var updated = Ordered(after).ToArray();
        List<Note> result = [];
        int index = 0;
        foreach (var note in Ordered(before))
        {
            if (selected.Contains(note.Position))
            {
                if (duplicate) index++;
                var next = updated[index];
                if (Math.Abs(next.Time - note.Time) > .001) throw new FormatException("操作改变了物件时刻，请检查源码");
                result.Add(next);
            }
            index++;
        }
        return result;
    }

    public static string OffsetLayers(AlphaDifficulty difficulty,IEnumerable<string> layers,double delta)
    {
        var patches = new List<Patch>();
        foreach (var id in layers)
        {
            var layer = difficulty.Layers.First(l => l.Id == id);
            if (layer.Locked || layer.Role == "main") throw new FormatException("请仅选择已解锁的附加图层");
            string src = difficulty.Source;
            int p = layer.Source;
            if (!src.AsSpan(p).StartsWith("@layer")) throw new FormatException("匿名流需要先反编译");
            p += 6;
            Take(src,ref p,'"');
            Spaces(src,ref p);
            int start = p;
            var values = src[p] == '[' ? Split(Take(src,ref p,'[')).ToList() : [];
            int at = values.FindIndex(v => v.StartsWith("offset=",StringComparison.OrdinalIgnoreCase));
            if (at >= 0)
            {
                var value = Number(values[at][7..].TrimEnd('b'));
                values[at] = "offset=" + Chart.Number(value + delta) + "b";
            }
            else values.Add("offset=" + Chart.Number(delta) + "b");
            patches.Add(new(start,p-start,"[" + string.Join(", ",values) + "]"));
        }
        return Replace(difficulty.Source,patches);
    }
}
