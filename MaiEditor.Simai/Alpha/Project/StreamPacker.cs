using MajdataCore;
using System.Text;
using static MaiEditor.PlusSyntax;

namespace MaiEditor;

public static partial class AlphaCompiler
{
    public static AlphaBuild Compile(string source, double first = 0, CompileOptions? options = null,
        AlphaDifficulty? previous = null, IReadOnlyList<EffectPreset>? presets = null) =>
        Pack(Expand(source, first, previous, presets), first, options ?? new());

    public static AlphaBuild Pack(AlphaBuild expanded, double first, CompileOptions options,
        IReadOnlySet<int>? selected = null, bool intoMain = false)
    {
        if (!options.PackStreams || expanded.PhysicalStreams == 0)
            return Checked(expanded, expanded, first);
        var packer = new StreamPacker(expanded, first, options, selected, intoMain);
        string reason = "";
        foreach (bool preserve in new[] { false, true })
        {
            if (preserve && intoMain) break;
            try
            {
                var draft = packer.Render(preserve);
                if (intoMain && selected?.Any(id => draft.Allocation[id] != 0) == true)
                    throw new FormatException("选中流与主谱的通道或可见时段冲突");
                if (draft.PhysicalStreams > expanded.PhysicalStreams) continue;
                var result = Checked(expanded, draft, first);
                if (preserve && result.PhysicalStreams == expanded.PhysicalStreams) break;
                return result with { Notice = preserve ? "已保留原主谱与独立演出轨。" + reason : "" };
            }
            catch (Exception e) when (e is InvalidDataException or FormatException)
            {
                if (intoMain) throw;
                if (reason.Length == 0) reason = e.Message;
            }
        }
        // 决不能把校验失败的候选文本交给保存器。保留未合并版本，同时把原因交回界面。
        return Checked(expanded,expanded,first) with { Notice = "已保留原物理流。" + reason };
    }

    static AlphaBuild Checked(AlphaBuild reference, AlphaBuild candidate, double first)
    {
        // Render 已从刚生成的标准文本回读。未经过 Render 的直通或回退路径仍需单独回读。
        var disk = ReferenceEquals(reference,candidate) ? ScoreNotation.Parse(candidate.Text,first) : candidate.Chart;
        var result = EquivalenceVerifier.Compare(reference.Chart,disk,candidate.Allocation);
        if (!result.Equal)
            throw new AlphaSourceException(reference.Map.ToSource(result.Source)?.Source.Start ?? 0, result.Reason);
        return candidate with { Verified = true, Chart = disk, OutputInReferenceOrder = result.PairedNotes };
    }
}

// 物理流是有状态的。先合并确实相同的通道，再按完整可见窗口着色，最后在复用处恢复脏通道。
internal sealed class StreamPacker
{
    readonly AlphaBuild original;
    readonly double first;
    readonly CompileOptions options;
    readonly IReadOnlySet<int>? selected;
    readonly bool intoMain;
    readonly ILookup<int,ScoreEvent> events;
    readonly ILookup<int,Note> notes;
    readonly AlphaPlayback player;
    readonly bool each;
    readonly HashSet<int> stacked;
    readonly Dictionary<int,SourceRange> headers = [];

    public StreamPacker(AlphaBuild build, double first, CompileOptions options, IReadOnlySet<int>? selected, bool intoMain)
    {
        original = build;
        this.first = first;
        this.options = options;
        this.selected = selected;
        this.intoMain = intoMain;
        if (selected?.Any(i => i < 1 || i > build.PhysicalStreams) == true)
            throw new FormatException("所选物理流已不存在");
        events = ScoreNotation.Read(build.Chart,(p,n,i) => build.Map.ToSource(p)?.Source ?? new(p,n,i)).ToLookup(e => e.Stream);
        notes = build.Chart.Notes.ToLookup(n => n.Stream);
        stacked = build.Chart.Notes.Where(n=>AlphaDecompiler.Texture(n.Raw)!=null).GroupBy(n=>Math.Round(n.Time,5))
            .Where(g=>g.Count()>1).SelectMany(g=>g.Select(n=>n.Stream)).ToHashSet();
        player = new AlphaPlayback(build.Chart);
        each = build.Chart.Alpha!.Tokens.Any(t => t.Name != "叠加流" && t.Raw.Contains("each=",StringComparison.OrdinalIgnoreCase));
        foreach (var s in build.Chart.Alpha.Streams)
            headers[s.Stream] = build.Map.ToSource(s.Position)?.Source ?? new(s.Position,s.Raw.Length,s.Stream,"layer");
    }

    sealed class StackOrder(int count)
    {
        public int Remaining=count;
        public int Last;
    }

    sealed class Unit(int id)
    {
        public int Id => id;
        public readonly List<int> Sources = [id];
        public readonly List<ScoreEvent> Items = [];
        public double Left = double.PositiveInfinity, Right = double.NegativeInfinity;
        public bool Negative, Once, Separate;
        public string? Texture;
        public string Signature = "";
        public StackOrder? Order;
        public double? Frame;
    }

    static string TypeOf(Note n) => n.Noise ? "blockarea" : n.Carrier || n.Slides.Count > 0 ? "" :
        n.Touch ? n.IsHold ? "touchhold" : "touch" : n.IsHold ? "hold" : n.Star ? "star" : "tap";

    static string Payload(ScoreEvent e) => e.Raw[(e.Raw.IndexOf('*') + 1)..^1];
    static bool Constant(ScoreEvent e) => e.Name is "FAKE" or "ALPHA" or "ALPHAV" or "COLOR" or "COLORV"
        or "ANGLE" or "ANGLEV" or "SIZE" or "SIZEV" or "HS" or "SPAWN" or "DESTROY" &&
        !e.Raw.Contains('(') && !e.Raw.Contains(',');

    Unit Describe(int id, List<ScoreEvent> content)
    {
        var u = new Unit(id);
        bool hasEach = false;
        foreach (var n in notes[id])
        {
            double birth = player.Appearance(n);
            foreach (var s in n.Slides) birth = Math.Min(birth, player.Appearance(n,s));
            if (!double.IsFinite(birth)) { u.Separate = true; birth = first; }
            u.Left = Math.Min(u.Left, Math.Min(n.Time,birth));
            u.Right = Math.Max(u.Right,n.End);
            hasEach |= n.StreamEach;
            u.Texture ??= AlphaDecompiler.Texture(n.Raw);
        }
        var rules = content.Where(e => !e.Note && !e.Tempo).ToList();
        double visible = double.IsFinite(u.Left) ? Math.Max(first,u.Left - .05) : first;
        bool changesScroll = rules.Any(r => r.Name == "SV");
        var signature = new StringBuilder();
        bool identical = double.IsFinite(visible) && (!each || hasEach) && rules.All(Constant);
        if (stacked.Contains(id) && notes[id].Count()==1)
        {
            u.Frame=Math.Round(notes[id].First().Time,5);
            // 相邻帧在入画前可能已经开关多次。只在纯常量、没有定向透明度时折叠同一通道。
            if (identical && rules.All(r=>r.Name!="ALPHAV" || !Payload(r).Contains('=')))
            {
                var last = rules.LastOrDefault(r=>r.Name=="ALPHAV" && r.Time<=visible);
                if (last!=null) rules.RemoveAll(r=>r.Name=="ALPHAV" && r.Time<=visible && r!=last);
            }
        }
        var seen = new HashSet<string>();
        foreach (var e in rules)
        {
            if (e.Global || e.Directive) u.Separate = true;
            u.Negative |= e.Name == "SV" && e.Raw.Contains('-');
            u.Once |= e.Name == "SPAWNMODE" && e.Raw.Contains("Once",StringComparison.OrdinalIgnoreCase);
            var time = e.Time;
            bool initial = time <= visible && Constant(e);
            if (initial && !changesScroll) time = visible;
            double duration = 0;
            if (e.Raw.Contains('(') || e.Name == "BOUNCE")
                foreach (var field in AlphaArgument.Parse(e.Raw))
                    if (field.Kind == AlphaValueKind.Duration && AlphaCommandGrammar.TryParseDuration(field.Value,(float)e.Bpm,out float sec))
                        duration = Math.Max(duration, sec * 1000);
            if (identical)
            {
                string rule = e.Name + ":" + (Payload(e).Split('=') switch { [var k,_] => k, _ => "" });
                if (!initial || !seen.Add(rule)) signature.Append('@').Append(Chart.Number(e.Time - first));
                signature.Append(e.Raw);
            }
            u.Items.Add(e with { Time = time });
            u.Left = Math.Min(u.Left,time);
            u.Right = Math.Max(u.Right,time + duration);
        }
        foreach (var e in content)
            if (e.Note || e.Tempo && e.Stream == 0) u.Items.Add(e);
        if (identical && !u.Separate && (u.Frame!=null || !stacked.Contains(id)))
            u.Signature = (u.Frame is { } frame ? "frame"+Chart.Number(frame) : "")+"#"+signature;
        if (!double.IsFinite(u.Left)) u.Left = u.Right = first;
        if (u.Negative || u.Once || rules.Any(e => e.Name is "SV" or "BOUNCE"))
            u.Left = Math.Min(u.Left, rules.Select(e => e.Time).DefaultIfEmpty(first).Min());
        return u;
    }

    bool CanLift(Unit u, HashSet<string> taken, string type)
    {
        if (type.Length == 0 || taken.Contains(type)) return false;
        if (!(type == "blockarea" ? options.TypeLiftNoise : options.TypeLiftSingleType) && !intoMain) return false;
        var commands = u.Items.Where(e => !e.Note);
        if (commands.Any(e => !Constant(e) || !AlphaCommandGrammar.TryFind(e.Name,out var cmd) ||
                !cmd!.targets.Contains(type) || Payload(e).Contains('=') && !Payload(e).StartsWith(type + "=",StringComparison.OrdinalIgnoreCase)))
            return false;
        return true;
    }

    static IEnumerable<(string Key,string Reset)> Changes(ScoreEvent e)
    {
        if (e.Note || e.Global || e.Tempo || e.Directive) yield break;
        foreach (string part in Split(Payload(e)))
        {
            int eq = part.IndexOf('=');
            string target = eq > 0 ? part[..(eq+1)] : "";
            string value = part[(eq+1)..].Trim();
            string clear = e.Name switch { "FAKE" => "False", "HS" or "SV" when eq < 0 => "1", _ => "NULL" };
            bool clean = value.Equals(clear,StringComparison.OrdinalIgnoreCase) || value.Equals("NULL",StringComparison.OrdinalIgnoreCase);
            yield return (e.Name + "/" + target,clean ? "" : $"<{e.Name}*{target}{clear}>");
        }
    }

    sealed class Band(int stream)
    {
        public int Index => stream;
        public bool Negative, Available;
        public double End = double.NegativeInfinity;
        public string? Texture;
        public readonly Dictionary<string,(string Raw,ScoreEvent Origin)> Dirty = [];
    }

    static void Place(Band band,Unit u,List<ScoreEvent> packed,int[] allocation)
    {
        foreach (var source in u.Sources) allocation[source] = band.Index;
        if (band.Dirty.Count > 0)
        {
            double point = Math.Min(u.Left,band.End + Math.Min(1,(u.Left - band.End) / 2));
            foreach (var (raw, e) in band.Dirty.Values)
                packed.Add(e with { Raw = raw, Time = point, Stream = band.Index, Offset = -1,
                    Source = e.Source with { Kind = "reset" } });
            band.Dirty.Clear();
        }
        foreach (var e in u.Items.OrderBy(e => e.Time))
        {
            packed.Add(e with { Stream = band.Index });
            foreach (var (key,raw) in Changes(e))
            {
                if (raw.Length == 0) band.Dirty.Remove(key);
                else band.Dirty[key] = (raw,e);
            }
        }
        band.End = u.Right;
        band.Negative |= u.Negative;
        band.Texture = u.Texture;
        band.Available = false;
    }

    public AlphaBuild Render(bool preserve)
    {
        int[] allocation = Enumerable.Repeat(-1,original.PhysicalStreams + 1).ToArray();
        allocation[0] = 0;
        var kept = new HashSet<int>();
        var units = new List<Unit>();
        var shared = new Dictionary<string,Unit>(StringComparer.Ordinal);
        var packed = new List<ScoreEvent>();
        var labels = new Dictionary<int,SourceRange>();
        var taken = notes[0].Select(TypeOf).ToHashSet();
        var lifted = new Dictionary<string,string>();
        if (!preserve) packed.AddRange(events[0]);
        var mainState = events[0].Where(e => !e.Note && !e.Tempo && !e.Global && !e.Directive).ToArray();
        for (int id = 1; id < allocation.Length; id++)
        {
            var rows = events[id].ToList();
            bool skip = selected != null && !selected.Contains(id);
            bool special = rows.Any(e => e.Global || e.Directive);
            if (preserve && (skip || special || !notes[id].Any() || rows.Any(e => !e.Note && !e.Tempo && !Constant(e))))
            {
                kept.Add(id);
                continue;
            }
            if (!skip && !options.KeepGlobalLayerSeparate && !preserve)
            {
                foreach (var item in rows.Where(e => e.Global || e.Directive))
                    packed.Add(item with { Stream = 0 });
                rows.RemoveAll(e => e.Global || e.Directive);
                if (rows.All(e => e.Tempo)) { allocation[id] = 0; continue; }
            }
            var u = Describe(id,rows);
            u.Separate |= skip || options.KeepGlobalLayerSeparate && special;
            if (!u.Separate && !preserve && !stacked.Contains(id))
            {
                string type = notes[id].Select(TypeOf).Distinct().Take(2).ToArray() is [string single] ? single : "";
                bool plain = u.Items.All(e => e.Note) && mainState.Length == 0;
                bool lift = CanLift(u,taken,type);
                string state = string.Concat(u.Items.Where(e => !e.Note).Select(e => e.Raw));
                bool reuseLift = lifted.TryGetValue(type,out var existing) && state == existing;
                if (lift || reuseLift || plain && (type != "blockarea" || options.TypeLiftNoise || intoMain))
                {
                    allocation[id] = 0;
                    foreach (var e in u.Items)
                    {
                        string raw = e.Note || e.Raw.Contains('=') ? e.Raw : $"<{e.Name}*{type}={Payload(e)}>";
                        packed.Add(e with { Stream = 0, Raw = raw });
                    }
                    if (lift) lifted[type] = state;
                    taken.Add(type);
                    continue;
                }
                if (intoMain && !skip)
                {
                    var main = Describe(0,events[0].Where(e => !e.Global && !e.Directive).ToList());
                    if (main.Right + .1 >= u.Left || main.Negative && u.Once || main.Items.Any(e => !e.Tempo && !e.Note))
                        throw new FormatException("可见窗口与主谱重叠或主谱已有独立通道");
                    packed.AddRange(u.Items.Select(e => e with { Stream = 0 }));
                    allocation[id] = 0;
                    continue;
                }
            }
            if (!u.Separate && u.Signature.Length > 0)
            {
                if (shared.TryGetValue(u.Signature, out var other) && (u.Frame==null || other.Sources[^1]==id-1))
                {
                    // 真实相同的状态轨只保留一次。每个物件独立保留，不对叠加的半透明像素去重。
                    other.Sources.Add(id);
                    if (u.Left < other.Left)
                    {
                        other.Items.RemoveAll(e => !e.Note);
                        other.Items.AddRange(u.Items.Where(e => !e.Note));
                    }
                    other.Items.AddRange(u.Items.Where(e => e.Note));
                    other.Left = Math.Min(other.Left,u.Left);
                    other.Right = Math.Max(other.Right,u.Right);
                    continue;
                }
                shared[u.Signature]=u;
            }
            units.Add(u);
        }

        // 帧序列按共同的可见窗口申请有序槽，只有不会挤占同拍后续层的位置才优先沿用同图槽。
        foreach (var group in units.Where(u=>u.Frame!=null)
                     .GroupBy(u=>u.Frame).Where(g=>g.Count()>1))
        {
            var order = new StackOrder(group.Count());
            double start=group.Min(u=>u.Left);
            foreach (var u in group) { u.Left=start; u.Order=order; }
        }
        int count = 0;
        var busy = new PriorityQueue<Band,(double Time,int Index)>();
        var free = new SortedDictionary<int,Band>();
        var reuse = new Dictionary<string,Stack<Band>>();
        foreach (var unit in units.OrderBy(u => u.Left).ThenBy(u => u.Id))
        {
            while (busy.TryPeek(out var old,out var end) && end.Time + .01 < unit.Left)
            {
                busy.Dequeue();
                old.Available = true;
                free.Add(old.Index,old);
                if (old.Texture is { } path)
                {
                    if (!reuse.TryGetValue(path,out var stack)) reuse[path] = stack = [];
                    stack.Push(old);
                }
            }
            Band? slot = null;
            int lower=unit.Order?.Last ?? 0;
            int limit=int.MaxValue;
            if (unit.Order is { } ordered)
            {
                int spare=free.Count-ordered.Remaining;
                if (spare<0) limit=lower;
                else
                {
                    int index=0;
                    foreach (var key in free.Keys)
                    {
                        if (index++>spare) break;
                        limit=key;
                    }
                }
            }
            if (!unit.Separate)
            {
                if (unit.Texture is { } path && reuse.TryGetValue(path,out var stack))
                    while (stack.TryPop(out var candidate))
                        if (candidate.Available && candidate.Texture == path && candidate.Index>lower && candidate.Index<=limit && !(candidate.Negative && unit.Once))
                        { slot = candidate; break; }
                slot ??= free.Values.FirstOrDefault(b => b.Index>lower && !(b.Negative && unit.Once));
            }
            if (slot == null)
            {
                slot = new Band(++count);
                labels[slot.Index] = headers[unit.Id];
            }
            else free.Remove(slot.Index);
            if (unit.Order is { } order) { order.Last=slot.Index; order.Remaining--; }
            Place(slot,unit,packed,allocation);
            // FAKE 的定向 False 是显式覆盖，不是 NULL。复用后会遮住后续的全类型 True。
            bool stickyFake = unit.Items.Any(e => e.Name == "FAKE" && e.Raw.Contains('='));
            if (!unit.Separate && !stickyFake) busy.Enqueue(slot,(slot.End,slot.Index));
        }

        var output = ScoreNotation.Write(packed.OrderBy(e => e.Time).ThenBy(e => e.Offset),first,count,labels);
        if (preserve)
        {
            // 复杂指令、编排注释与独立速度保持原处。只把已验证可移动的物件流提前挂在全曲起点。
            var text = new StringBuilder(output.Body[..^1]);
            var links = output.Map.Entries.ToList();
            int cursor = 0;
            int last = 0;
            var ordered = original.Map.Entries;
            void CopyTo(int end)
            {
                int delta = text.Length - cursor;
                while (last < ordered.Count && ordered[last].Start < end)
                {
                    var link = ordered[last++];
                    if (link.Start >= cursor)
                        links.Add(link with { Start = link.Start + delta, Stream = allocation[link.Stream] });
                }
                text.Append(original.Text,cursor,end - cursor);
                cursor = end;
            }
            foreach (var flow in original.Chart.Alpha!.Streams)
            {
                CopyTo(flow.Position);
                if (kept.Contains(flow.Stream)) allocation[flow.Stream] = ++count;
                else cursor = flow.End;
            }
            CopyTo(original.Text.Length);
            output = new(text.ToString(), new(links));
        }
        return original with { Text = output.Body, Map = output.Map, Allocation = allocation,
            Chart = ScoreNotation.Parse(output.Body,first), Verified = false };
    }
}
