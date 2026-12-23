using static MaiEditor.PlusSyntax;

namespace MaiEditor;

public static partial class ProjectEditing
{
    public static string Rename(AlphaDifficulty d, ProjectLayer layer, string label)
    {
        string source=d.Source;
        string name=Name(label);
        List<Patch> edits = [];
        // 忽略注释、媒体路径和字幕内的相同字样。
        for (int i=0;i<source.Length;)
        {
            int end = Trivia(source,i);
            if (end>i) { i=end; continue; }
            if (source[i]!='@' || i+6>=source.Length ||
                source.Substring(i,6) is not ("@layer" or "@curve" or "@event")) { i++; continue; }
            i+=6;
            Spaces(source,ref i);
            if (i>=source.Length || source[i]!='"') continue;
            int start = i+1;
            string value = Take(source,ref i,'"');
            if (value==layer.Name || layer.Role=="main" && value=="主谱")
                edits.Add(new(start,value.Length,name));
        }
        return Replace(source,edits);
    }

    // 时间轴先在标准谱试放，提交时只拆开被编辑的宏实例或区间，保留所有无关定义。
    public static AlphaBuild? RewriteEvents(AlphaBuild prior,Chart edited,double first,IReadOnlyList<EffectPreset> presets)
    {
        if (edited.Errors.Count!=0) return null;
        var d = prior.Difficulty;
        var clock = new ProjectClock(prior.Chart,first);
        var before = prior.Chart.Alpha!.Tokens.Where(AlphaClip.IsDesignEvent).ToArray();
        var after = edited.Alpha?.Tokens.Where(AlphaClip.IsDesignEvent).ToArray() ?? [];
        static (int,long,string) Key(AlphaToken t) => (t.Stream,(long)Math.Round(t.Time*1000),t.Raw);
        var pool = after.GroupBy(Key).ToDictionary(g => g.Key,g => new Queue<AlphaToken>(g));
        var links = before.ToDictionary(t => t.Position,t => prior.Map.ToSource(t.Position)?.Source);
        var matched = new Dictionary<int,int>();
        var changed = new HashSet<SourceRange>();
        foreach (var t in before)
        {
            if (pool.TryGetValue(Key(t),out var batch) && batch.TryDequeue(out var same))
                matched[t.Position] = same.Position;
            else if (links[t.Position] is { } range)
            {
                if (d.Layers[range.Layer].Locked) throw new FormatException("此图层已锁定");
                if (range.Kind is not ("" or "event" or "preset" or "span")) return null;
                changed.Add(range);
            }
            else return null;
        }
        var keep = matched.Where(e => links[e.Key] is not { } span || !changed.Contains(span)).Select(p=>p.Value).ToHashSet();
        List<Patch> edits = [];
        foreach (var r in changed.DistinctBy(r=>r.Start))
        {
            string content = "";
            if (r.Kind=="span")
            {
                int p = r.Start+5;
                Take(d.Source,ref p,'[');
                content = Take(d.Source,ref p,'{');
                if (changed.Any(c => c.Start>r.Start && c.Start<r.End)) return null;
            }
            edits.Add(new(r.Start,r.Length,content));
        }
        var owners = d.Layers.SelectMany(l => l.Streams.Select(i => (i,l))).ToDictionary(e=>e.i,e=>e.l);
        var additions = new List<string>();
        foreach (var t in after.Where(t => !keep.Contains(t.Position)))
        {
            if (!owners.TryGetValue(t.Stream,out var owner) || owner.Streams[0] != t.Stream) return null;
            if (owner.Locked) throw new FormatException("此图层已锁定");
            additions.Add(EffectLibrary.Event(owner.Name,clock.Beat(t.Time),t.Raw));
        }
        if (edits.Count+additions.Count==0) return null;
        try
        {
            string source = Replace(d.Source,edits);
            if (additions.Count>0) source = Append(source,string.Join("\n",additions));
            var output = AlphaCompiler.Expand(source,first,d,presets);
            if (!after.Select(Key).Order().SequenceEqual(output.Chart.Alpha!.Tokens.Where(AlphaClip.IsDesignEvent).Select(Key).Order()))
                return null;
            var check = edited.Alpha == null ? null : EquivalenceVerifier.Compare(edited,output.Chart);
            return check?.Equal == true ? output : null;
        }
        catch (FormatException) { return null; }
    }
}
