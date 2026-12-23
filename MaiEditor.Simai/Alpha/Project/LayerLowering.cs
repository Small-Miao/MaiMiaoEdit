using static MaiEditor.PlusSyntax;

namespace MaiEditor;

internal sealed partial class AlphaPlus
{
    static readonly string[] palette = ["66FFCC", "88CCFF", "C8ACFF", "FFD880", "FB94BB", "9FE59F"];

    readonly Dictionary<int,double> shifts = [];

    // 未启用扩展写法时，保留原有标准文本的格子、注释和空白。
    public AlphaBuild Lower(AlphaDifficulty? previous)
    {
        if (source.Length > 8_000_000 || Document.ContainsField(source))
            throw new AlphaSourceException(0, "这里只接受单个难度的正文");
        var main = new MappedSource();
        Expand(source, 0, main, new Dictionary<string, double>(), root: true);
        MountTrailing(main);
        string body = main.Buffer.ToString();
        if (string.IsNullOrWhiteSpace(body) && layers.Count + curves.Count + effects.Count > 0) body = "(120){4}E";
        var chart = ScoreNotation.Parse(body, first, i => main.Origin(i, 1).Start);
        if (objects.Count > 0 && baseClock == null) return TimeObjects(main, chart, previous);
        clock = new(chart, first);
        streams = chart.Alpha!.Streams.Length;
        var owners = new int[streams + 1];
        int owner = 0;
        foreach (var mark in chart.Alpha.Streams)
        {
            if (objects.TryGetValue(mark.Position,out var properties))
            {
                inline.Add(mark.Stream,properties);
                headers.Add(mark.Stream,main.Origin(mark.Position,1));
            }
            else owners[mark.Stream] = ++owner;
        }
        var mainEvents = ScoreNotation.Read(chart, (p,n,i) => main.Origin(p,n,owners[i]));
        var byStream = mainEvents.ToLookup(e => e.Stream);
        for (int i = 0; i <= streams; i++)
        {
            var items = byStream[i];
            if (i != 0 && owners[i] == 0)
            {
                if (items.Count(e => e.Note) != 1) throw new AlphaSourceException(headers[i].Start, "每条 @at 记录只接受一个物件");
                continue;
            }
            var label = i == 0 ? "主谱" : AlphaDecompiler.LayerName(items, i);
            SourceRange span = new(0, source.Length);
            if (i > 0)
            {
                var block = chart.Alpha.Streams[i - 1];
                span = main.Origin(block.Position, block.Raw.Length, owners[i]) with { Kind = "layer" };
                headers[i] = span;
            }
            Block? original = null;
            if (i > 0 && anchored.TryGetValue(chart.Alpha.Streams[i - 1].Position, out original))
                label = original.Name;
            var settings = original == null ? null : Options(original.Options);
            string labelColor = settings?.GetValueOrDefault("labelcolor") ?? palette[i % palette.Length];
            if (labelColor.Length != 6 || !labelColor.All(char.IsAsciiHexDigit))
                throw new AlphaSourceException(span.Start,"图层色标应为六位十六进制");
            if (settings != null && settings.TryGetValue("offset",out var delta))
                shifts[logical.Count] = Number(delta.TrimEnd('b'));
            logical.Add(new()
            {
                Id = i == 0 ? "main" : "flow_" + i, Role = i == 0 ? "main" : "overlay",
                Name = label, Color = labelColor, SyncBpm = i == 0,
                Group = settings?.GetValueOrDefault("group","") ?? "",
                Source = span.Start, Length = span.Length, Streams = [i]
            });
        }
        AddNotes(main, mainEvents, true);
        var unique = new HashSet<string>(logical.Select(l => l.Name), StringComparer.Ordinal);
        if (unique.Count != logical.Count) throw new AlphaSourceException(0, "图层名称有重复");
        foreach (var layer in layers)
        {
            if (!unique.Add(layer.Name)) throw new AlphaSourceException(layer.Span.Start, "图层重名 " + layer.Name);
            Layer(layer);
        }
        int priorStreams = streams;
        EmitMotions();
        ReconcileLayers(previous);
        if (logical.DistinctBy(l => l.Name).Count()!=logical.Count)
            throw new AlphaSourceException(0,"图层名称重复");
        foreach (var curve in curves) Curve(curve);
        foreach (var effect in effects) EmitEffect(effect);
        for (int i = 0; i < events.Count && shifts.Count > 0; i++)
        {
            var item = events[i];
            if (shifts.TryGetValue(item.Source.Layer,out double delta))
                events[i] = item with { Time = clock.Time(clock.Beat(item.Time) + delta) };
        }
        ScoreText standard;
        if (shifts.Count + layers.Count + curves.Count + effects.Count == 0 && chart.Alpha.Streams.Length == streams)
        {
            // 单音叠加流的内联覆盖可就地恢复，避免在大型旧谱上重排数十万个分拍。
            List<SourceLink> links = new(events.Count + streams);
            var output = new System.Text.StringBuilder(body.Length);
            int cursor = 0;
            foreach (var e in events)
            {
                links.Add(new(e.Source, e.Offset + output.Length - cursor, e.Raw.Length, e.Stream, e.Time));
                if (e.Note || e.Source.Kind != "inline") continue;
                output.Append(body, cursor, e.Offset - cursor).Append(e.Raw);
                cursor = e.Offset;
            }
            if (output.Length > 0)
            {
                body = output.Append(body, cursor, body.Length - cursor).ToString();
                chart = ScoreNotation.Parse(body, first);
            }
            links.AddRange(chart.Alpha!.Streams.Select(s => new SourceLink(headers[s.Stream], s.Position, s.Raw.Length, s.Stream, s.Time)));
            standard = new(body, new(links));
        }
        else
        {
            standard = ScoreNotation.Write(events, first, streams, headers);
            chart = ScoreNotation.Parse(standard.Body, first, i => standard.Map.ToSource(i)?.Source.Start ?? 0);
        }
        if (streams > priorStreams)
        {
            var ownersByStart = placements.Select((item,index)=>(item.Start,index)).ToDictionary(p=>p.Start,p=>p.index);
            foreach (var n in chart.Notes)
            {
                if (n.Stream<=priorStreams || !headers.TryGetValue(n.Stream,out var header) ||
                    !ownersByStart.TryGetValue(header.Start,out int index)) continue;
                if (!n.VisualOnly || n.Slides.Any(slide=>!slide.VisualOnly))
                    throw new AlphaSourceException(header.Start,"合成片段只能放置视觉物件，请检查 FAKE 开关");
                var instance=placements[index];
                if (clock.Beat(n.End)>instance.TailBeat)
                    placements[index]=instance with {TailBeat=clock.Beat(n.End)};
            }
        }
        var difficulty = AlphaDecompiler.Describe(source, clock, logical, events, inline, automations, calls);
        difficulty = difficulty with { Motions = [..motifs.Values], Instances = [..placements] };
        return new(difficulty, standard.Body, chart, standard.Map, Enumerable.Range(0, streams + 1).ToArray(), streams, false)
        { SpritePaths = spritePaths };
    }

    void AddNotes(MappedSource mapped, List<ScoreEvent> input, bool preserve = false)
    {
        int used = 0;
        if (mapped.Attributes.Count == 0) { events.AddRange(input); return; }
        var singles = preserve ? input.Where(e => e.Note && e.Stream != 0).GroupBy(e => e.Stream)
            .Where(g => g.Count() == 1).Select(g => g.Key).ToHashSet() : [];
        var rules = new Dictionary<(int Stream, string Channel), ScoreEvent>();
        foreach (var e in input)
        {
            if (!e.Note)
            {
                if (!e.Global && !e.Tempo && !e.Directive)
                    rules[(e.Stream, e.Name)] = e;
                events.Add(e);
                continue;
            }
            if (!mapped.Attributes.TryGetValue(e.Offset + e.Raw.Length, out var attr))
            {
                events.Add(e);
                continue;
            }
            used++;
            bool same = singles.Contains(e.Stream);
            int stream = same ? e.Stream : ++streams;
            int layer = e.Source.Layer;
            var target = e.Source with { Length = attr.Span.End - e.Source.Start, Kind = "inline" };
            if (target.Length < 1) throw new AlphaSourceException(e.Source.Start, "无法确定内联属性作用域");
            if (!same) headers[stream] = target;
            inline[stream] = attr.Values;
            // 先继承该拍已生效的本流状态，再应用本物件的覆盖。不能将这些指令泄漏到同押物件。
            if (!same)
                foreach (var rule in rules.Values)
                    if (rule.Stream == e.Stream && !attr.Values.ContainsKey(rule.Name))
                        events.Add(rule with { Stream = stream, Source = target });
            foreach (var (key, value) in attr.Values)
                events.Add(new(e.Time, e.Bpm, stream, Attribute(key, value), attr.Span with { Layer = layer },
                    key.Split('.')[0].ToUpperInvariant(), Offset: e.Offset));
            events.Add(e with { Stream = stream, Source = target });
        }
        if (used != mapped.Attributes.Count)
            throw new AlphaSourceException(mapped.Attributes.Values.First().Span.Start, "内联属性必须紧跟一个完整物件");
    }

    static IEnumerable<(string? At, int Start, string Text)> Chunks(string body)
    {
        int last = 0;
        string? at = null;
        for (int i = 0; i < body.Length; i++)
        {
            int next = Trivia(body, i);
            if (next != i) { i = next - 1; continue; }
            if (body[i] != '@' || !Keyword(body, i, "@at")) continue;
            if (i > last) yield return (at, last, body[last..i]);
            i += 3;
            Spaces(body, ref i);
            int start = i;
            while (i < body.Length && (char.IsAsciiDigit(body[i]) || body[i] is ':' or '.' or 'b')) i++;
            at = body[start..i];
            last = i;
            i--;
        }
        if (last < body.Length) yield return (at, last, body[last..]);
    }

    void Layer(Block block)
    {
        int layer = logical.Count, stream = ++streams;
        var args = Options(block.Options);
        string Get(string name, string or = "") => args.Remove(name, out var v) ? v : or;
        string name = block.Name, group = Get("group"), target = Get("type"), color = Get("labelcolor", palette[layer % palette.Length]);
        bool sync = bool.Parse(Get("syncbpm", "true"));
        if (args.Remove("offset",out var shift)) shifts[layer] = Number(shift.TrimEnd('b'));
        if (color.Length != 6 || !color.All(char.IsAsciiHexDigit)) throw new AlphaSourceException(block.Span.Start, "图层色标应为六位十六进制");
        var origin = block.Span with { Layer = layer };
        headers[stream] = origin;
        logical.Add(new() { Id = "layer_" + layer, Name = name, Color = color,
            Group = group, TypeHint = target, Defaults = args, SyncBpm = sync, Streams = [stream],
            Source = block.Span.Start, Length = block.Span.Length });
        var additions = new List<ScoreEvent>();
        string division = "4";
        double cursor = first, localBpm = clock.Bpm(first);
        foreach (var part in Chunks(block.Body))
        {
            if (part.At != null) cursor = clock.Parse(part.At);
            if (string.IsNullOrWhiteSpace(part.Text)) continue;
            var mapped = new MappedSource();
            double startBeat = clock.Beat(cursor);
            double tempo = sync ? clock.Bpm(cursor) : localBpm;
            string prefix = "(" + Chart.Number(tempo) + "){" + division + "}";
            mapped.Add(prefix, origin);
            Expand(part.Text, block.Offset + part.Start, mapped, new Dictionary<string,double>());
            string fragment = mapped.Buffer + "\n,E";
            var piece = ScoreNotation.Parse(fragment, 0, i => mapped.Origin(i, 1).Start);
            if (piece.Alpha!.Streams.Length != 0) throw new AlphaSourceException(block.Offset + part.Start, "图层内不可再写独立流");
            if (sync && piece.Tempos.Count > 1)
                throw new AlphaSourceException(block.Offset + part.Start, "同步图层沿用主谱 BPM，需要独立变速时设 syncBpm=false");
            var result = ScoreNotation.Read(piece, (p, n, _) => mapped.Origin(p, n, layer));
            List<ScoreEvent> groupEvents = [];
            foreach (var e in result)
            {
                if (e.Offset < prefix.Length) continue;
                double time = sync ? clock.Time(startBeat + e.Time * tempo / 60000) : cursor + e.Time;
                groupEvents.Add(e with { Time = time, Bpm = sync ? clock.Bpm(time) : e.Bpm, Stream = stream });
            }
            AddNotes(mapped, groupEvents);
            additions.AddRange(groupEvents);
            division = piece.Cells.LastOrDefault()?.Division ?? division;
            localBpm = piece.Tempos[^1].Bpm;
        }
        double begin = additions.Count > 0 ? additions.Min(e => e.Time) : first;
        foreach (var (key, value) in args)
        {
            string raw = Attribute(key, value, target);
            events.Add(new(begin, clock.Bpm(begin), stream, raw, origin, key.ToUpperInvariant()));
        }
    }
}
