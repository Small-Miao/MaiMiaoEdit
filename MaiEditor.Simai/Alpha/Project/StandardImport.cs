using System.Text;
using MajdataCore;
using static MaiEditor.PlusSyntax;

namespace MaiEditor;

public static partial class AlphaDecompiler
{
    // 去掉单音流内不会影响其他物件的静态开关。带时间的 V 通道与 SV 保留实际生效位置。
    static string Inline(string body, int start, Note note, IEnumerable<AlphaToken> commands)
    {
        int end = note.Position - start + note.Raw.Length;
        if (end > body.Length || !body.AsSpan(note.Position - start).StartsWith(note.Raw)) return body;
        List<AlphaToken> remove = [];
        List<string> properties = [];
        foreach (var group in commands.Where(c => c.Name is "FAKE" or "COLOR" or "SIZE" or "ANGLE" or "ALPHA")
                     .GroupBy(t => t.Name))
        {
            if (group.Count() != 1) continue;
            var c = group.First();
            if (c.Time > note.Time + .00001 || c.Position >= note.Position) continue;
            string args = c.Raw[(c.Raw.IndexOf('*') + 1)..^1];
            var values = Split(args);
            if (values.Length != 1 || args.Contains(':') || args.Contains("NULL", StringComparison.OrdinalIgnoreCase)) continue;
            if (args.StartsWith('(') && (c.Name != "SIZE" || Split(args[1..^1]).Length != 2)) continue;
            string key = c.Name.ToLowerInvariant();
            int eq = args.IndexOf('=');
            if (eq > 0)
            {
                key += "." + args[..eq];
                args = args[(eq+1)..];
            }
            properties.Add(key == "fake" && args.Equals("True", StringComparison.OrdinalIgnoreCase) ? "fake" : key + "=" + args);
            remove.Add(c);
        }
        if (remove.Count == 0) return body;
        var result = new StringBuilder(body).Insert(end, "{" + string.Join(',', properties) + "}");
        foreach (var c in remove.OrderByDescending(t => t.Position)) result.Remove(c.Position - start, c.Raw.Length);
        return result.ToString();
    }

    public static AlphaBuild Import(string body, double first = 0, bool keepLayers = false, Action<string,int,int>? progress = null, CancellationToken cancel = default)
    {
        cancel.ThrowIfCancellationRequested();
        progress?.Invoke("解析谱面",0,0);
        var map = ScoreNotation.Parse(body, first);
        return Convert(map,body,first,!keepLayers,progress,cancel);
    }

    static AlphaBuild Convert(Chart map, string body, double first, bool compact, Action<string,int,int>? progress, CancellationToken cancel)
    {
        var clock = new ProjectClock(map,first);
        var groups = ScoreNotation.Read(map).ToLookup(e => e.Stream);
        var notes = map.Notes.ToLookup(n => n.Stream);
        var events = map.Alpha!.Tokens.Where(t => t.Name != "叠加流").ToLookup(t => t.Stream);
        var plus = new StringBuilder(body.Length);
        var sprites = new Dictionary<string,string>(StringComparer.Ordinal);
        if (compact)
        {
            var candidates = map.Notes.Select(n => Texture(n.Raw))
                .OfType<string>().Where(ValidSpritePath)
                .GroupBy(p => p,StringComparer.Ordinal).Where(g => g.Count() > 1).OrderBy(g => g.Key,StringComparer.Ordinal);
            foreach (var image in candidates)
            {
                string alias = "img" + (sprites.Count + 1);
                sprites.Add(image.Key,alias);
                plus.Append("@sprite ").Append(alias).Append(" = \"").Append(image.Key).Append("\"\n");
            }
        }
        int cursor = 0;
        int done = 0;
        foreach (var flow in map.Alpha.Streams)
        {
            cancel.ThrowIfCancellationRequested();
            progress?.Invoke(compact ? "分析叠加流" : "保留原流重试", ++done, map.Alpha.Streams.Length);
            int id = flow.Stream;
            plus.Append(body,cursor,flow.Position - cursor);
            cursor = flow.End;
            if (compact && notes[id].Count() == 1 &&
                Single(flow,groups[id].First(e => e.Note),groups[id],clock,sprites) is { } single)
            {
                plus.Append(single);
                continue;
            }
            string name = LayerName(groups[id],id);
            bool block = flow.Raw.StartsWith("@*");
            int prefix = block ? 2 : 1;
            var content = flow.Raw[prefix..(block ? ^2 : ^0)];
            if (notes[id].Count() == 1) content = Inline(content,flow.Position + prefix,notes[id].First(),events[id]);
            plus.Append("@layer \"").Append(name).Append("\" [anchor, group=\"").Append(name[..name.LastIndexOf(' ')])
                .Append("\", syncBpm=false] {").Append(content).Append("\n}");
        }
        plus.Append(body, cursor, body.Length - cursor);
        try
        {
            cancel.ThrowIfCancellationRequested();
            progress?.Invoke("展开图层",0,0);
            var result = AlphaCompiler.Expand(plus.ToString(), first);
            if (sprites.Count > 0 && ShareSprites(result,sprites) is { } shared)
                result = AlphaCompiler.Expand(shared,first);
            cancel.ThrowIfCancellationRequested();
            progress?.Invoke("等价校验",0,0);
            EquivalenceVerifier.Compare(map, result.Chart).Require();
            cancel.ThrowIfCancellationRequested();
            return result with { Verified = true };
        }
        catch (Exception error) when (compact && error is FormatException or InvalidDataException)
        {
            return Convert(map, body, first, false,progress,cancel) with { Notice = "已保留原流和拍点 · " + error.Message };
        }
    }
}

public static partial class AlphaCompiler
{
    public static AlphaBuild Expand(string source, double first = 0, AlphaDifficulty? previous = null,
        IReadOnlyList<EffectPreset>? presets = null) =>
        new AlphaPlus(source, first, presets ?? []).Lower(previous);
}
