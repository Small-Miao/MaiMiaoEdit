using MajdataCore;
using System.Text;

namespace MaiEditor;

// 对原文作一次局部替换。拖动预览总是从同一份原文重新计算，不累积取整误差。
public static class AlphaEditing
{
    const double MoveRoundingPadding = .000002;

    // AlphaReader 按流号顺序写入副流，流内按时间升序。二分定位连续区间，避免每个流都扫描全谱。
    static int LowerBound<T>(List<T> source, Func<T, bool> before)
    {
        int lo = 0, hi = source.Count;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (before(source[mid])) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    static double InheritedBpm(Chart chart, AlphaToken start)
    {
        // 主谱可在同一拍的两条叠加流之间改速，按原文位置继承。
        int i = LowerBound(chart.Tempos, t => t.Position <= start.Position);
        return i == 0 ? 120 : chart.Tempos[i - 1].Bpm;
    }

    // Design 只需要生效的 BPM，不为每条流构造编辑网格。与 Chart.At 保持相同的同拍容差。
    internal static double EventBpm(Chart chart, AlphaToken token)
    {
        if (token.Stream == 0) return chart.At(token.Time).Bpm;
        var alpha = chart.Alpha!;
        var tempos = alpha.OverlayTempos;
        int i = LowerBound(tempos, t => t.Stream < token.Stream ||
            t.Stream == token.Stream && t.Time <= token.Time + .00001);
        return i > 0 && tempos[i - 1].Stream == token.Stream ? tempos[i - 1].Bpm
            : InheritedBpm(chart, alpha.Streams[token.Stream - 1]);
    }

    // Inherited BPM times overlay commas. Only an authored BPM takes over the editor ruler.
    public static Chart Ruler(Chart main, Chart stream)
    {
        if (stream == main || stream.Tempos.Count == 0 || stream.Tempos[0].Stream == 0) return main;
        int first = stream.Tempos[0].Length == 0 ? 1 : 0;
        if (first == stream.Tempos.Count) return main;
        double change = stream.Tempos[first].Time;
        var ruler = new Chart { Alpha = main.Alpha };
        ruler.Tempos.AddRange(main.Tempos.TakeWhile(t => t.Time < change - .00001));
        ruler.Tempos.AddRange(stream.Tempos.Skip(first));
        return ruler;
    }

    public static Chart Stream(Chart chart, int stream)
    {
        if (stream == 0) return chart;
        var alpha = chart.Alpha;
        if (alpha == null || stream < 1 || stream > alpha.Streams.Length) throw new FormatException(Ui.Tr("未找到叠加流"));
        var start = alpha.Streams[stream - 1];
        var result = new Chart { Alpha = alpha };
        var tempos = alpha.OverlayTempos;
        for (int i = LowerBound(tempos, t => t.Stream < stream); i < tempos.Count && tempos[i].Stream == stream; i++)
            result.Tempos.Add(tempos[i]);
        if (result.Tempos.Count == 0 || result.Tempos[0].Time > start.Time + .00001)
            result.Tempos.Insert(0, new(start.Time, InheritedBpm(chart, start), start.Position, 0) { Stream = stream });
        var cells = alpha.OverlayCells;
        for (int i = LowerBound(cells, c => c.Stream < stream); i < cells.Count && cells[i].Stream == stream; i++)
            result.Cells.Add(cells[i]);
        result.Errors.AddRange(chart.Errors);
        return result;
    }

    // 复用原始物件实例和绝对位置，房间编号、选中状态和文本替换都仍指向完整谱面。
    public static Chart ForNotes(Chart chart, int stream, Func<int, bool>? visible = null)
    {
        if (stream == 0 && chart.Alpha?.Streams.Length is not > 0 && visible == null) return chart;
        var map = Stream(chart, stream);
        if (ReferenceEquals(map, chart))
        {
            map = new Chart { Alpha = chart.Alpha };
            map.Cells.AddRange(chart.Cells);
            map.Tempos.AddRange(chart.Tempos);
            map.Errors.AddRange(chart.Errors);
        }
        map.Notes.AddRange(chart.Notes.Where(n => visible?.Invoke(n.Stream) ?? n.Stream == stream));
        return map;
    }

    public static string Write(string source, Chart chart, double when, int stream, string raw,
        AlphaToken? token = null, Note? note = null, bool isNote = false)
    {
        if (chart.Errors.Count > 0) throw new FormatException(Ui.Tr("请先在 Simai 文本中修复错误"));
        if (!double.IsFinite(when)) throw new FormatException(Ui.Tr("时间无效"));
        if (token != null)
        {
            if (token.Position < 0 || token.End > source.Length || source[token.Position..token.End] != token.Raw)
                throw new FormatException(Ui.Tr("指令已变化，请重新选择"));
            if (Math.Abs(when - token.Time) >= .00001 && raw.Length > 0)
                raw = FreezeMovedFoldMember(chart, token, stream, when, raw);
            if (Math.Abs(when - token.Time) < .00001 && (stream == token.Stream || token.Name == "叠加流") || raw == "")
                return new Patch(token.Position, token.Raw.Length, raw).Apply(source);
            source = new Patch(token.Position, token.Raw.Length, "").Apply(source);
            chart = new Codec().Parse(source, chart.Cells.FirstOrDefault()?.Time ?? chart.Tempos[0].Time);
        }
        if (note != null)
        {
            if (Math.Abs(when - note.Time) < .00001 && stream == note.Stream || raw == "")
                return Edits.ReplaceGroup(source, [(note, raw)], chart);
            source = Edits.Replace(source, note, "");
            chart = new Codec().Parse(source, chart.Cells.FirstOrDefault()?.Time ?? chart.Tempos[0].Time);
            isNote = true;
        }
        if (raw.Length == 0) return source;
        // 拍号、色段与导出范围必须单独占行；指令在本拍物件前插入，不会覆盖 BPM。
        if (!isNote && raw[0] is '@' or '&')
        {
            if (stream > 0 && raw.StartsWith('@') && raw.Length > 1 && raw[1] is '*' or '{')
                throw new FormatException(Ui.Tr("叠加流不能嵌套"));
            raw = "\n" + raw + "\n";
        }
        return isNote ? Edits.Insert(source, chart, when, raw, stream: stream)
            : Insert(source, chart, when, stream, raw, prefixOnly: true);
    }

    public static string WritePlaced(string source, Chart chart, double first, double when, int stream,
        string raw, AlphaToken token, out AlphaToken placement)
    {
        string intended = Math.Abs(when - token.Time) >= .00001
            ? FreezeMovedFoldMember(chart, token, stream, when, raw) : raw;
        string result = Write(source, chart, when, stream, raw, token);
        var placed = new Codec().Parse(result, first).Alpha?.Tokens
            .Where(t => t.Raw == intended && t.Stream == stream)
            .OrderBy(t => Math.Abs(t.Time - when))
            .FirstOrDefault(t => Math.Abs(t.Time - when) <= Cell.MinimumStepMs)
            ?? throw new FormatException(Ui.Tr("目标位置无法放置事件"));
        placement = placed with { Position = token.Position };
        return result;
    }

    internal static string Insert(string source, Chart chart, double when, int stream, string raw,
        bool directive = false, bool prefixOnly = false)
    {
        var map = Stream(chart, stream);
        if (map.Errors.Count != 0 || !double.IsFinite(when)) throw new FormatException(Ui.Tr("请检查谱面和放置时间"));
        if (stream != 0 && when < map.Tempos[0].Time - .00001)
            throw new FormatException(Ui.Tr("物件不能早于叠加流起点"));
        if (map.Alpha?.Continuations.TryGetValue(stream, out var tail) == true)
        {
            var last = map.Cells.LastOrDefault();
            bool missingComma = last != null && (last.Comma >= source.Length || source[last.Comma] is not (',' or '，'));
            if (when >= tail.Time - .00001)
            {
                // 绕过原文结尾的 *@、E 或行注释；不要把另一个流的第一个音符当成本流的下一格。
                var prefix = missingComma ? "," : "";
                var delay = when - tail.Time;
                if (delay > .00001)
                {
                    var gap = Codec.BeatGap(delay, map.At(tail.Time).Bpm, "#" + Chart.Number(delay / 1000));
                    prefix += (gap.Division == tail.Division ? "" : gap.Grid) + gap.Commas;
                    if (gap.EndDivision != tail.Division) prefix += "{" + tail.Division + "}";
                }
                return source.Insert(tail.Position, prefix + raw + ",");
            }
            if (missingComma && when > last!.Time + .00001)
            {
                // 合法的单行流可以省略末尾逗号。拆分最后一格时在音符后就地补齐。
                int comma = last.Position + last.Length;
                source = source.Insert(comma, ",");
                map.Cells[^1] = last with { Comma = comma };
            }
            if (map.Cells.Count == 0) throw new FormatException(Ui.Tr("请先向前调整起始偏移"));
        }
        return Edits.InsertCore(source, map, when, raw, directive, prefixOnly);
    }

    // 解析器按绝对毫秒排序。拆分拍格后同拍的主谱和叠加流可能因浮点尾差互换前后。
    // 常规路径不分配排序数组，只有次序变化时才改用原文顺序核对每一个物件。
    internal static bool SameNotes(Chart original, Chart next)
    {
        if (original.Notes.Count != next.Notes.Count) return false;
        static bool Same(Note a, Note b) => a.Stream == b.Stream && a.Raw == b.Raw &&
            Math.Abs(a.Time - b.Time) <= .001 && Math.Abs(a.End - b.End) <= .001;
        for (int i = 0; i < original.Notes.Count; i++)
        {
            if (Same(original.Notes[i], next.Notes[i])) continue;
            if (original.Alpha?.Streams.Length is not > 0) return false;
            return original.Notes.OrderBy(n => n.Position).Zip(next.Notes.OrderBy(n => n.Position))
                .All(p => Same(p.First, p.Second));
        }
        return true;
    }

    // 先从后向前移除，再按独立流和节拍合并插入，避免同拍命令顺序反转。
    public static string EditEvents(string source, Chart original, double first, IReadOnlyList<AlphaToken> selected,
        double delta = 0, bool remove = false, bool duplicate = false, int? destinationStream = null) =>
        EditEvents(source, original, first, selected, delta, out _, remove, duplicate, destinationStream);

    // Placements retain source positions for selection matching after the text is rewritten.
    public static string EditEvents(string source, Chart original, double first, IReadOnlyList<AlphaToken> selected,
        double delta, out AlphaToken[] placements, bool remove = false, bool duplicate = false, int? destinationStream = null)
    {
        placements = [];
        if (selected.Count == 0 || !remove && !duplicate && Math.Abs(delta) < .00001 &&
            (destinationStream == null || selected.All(t => t.Stream == destinationStream))) return source;
        var items = selected.DistinctBy(t => t.Position).OrderBy(t => t.Position).ToArray();
        if (items.Any(t => !AlphaClip.IsDesignEvent(t) || t.Position < 0 || t.End > source.Length ||
            !source.AsSpan(t.Position, t.Raw.Length).SequenceEqual(t.Raw)))
            throw new FormatException(Ui.Tr("事件已更新，请重新选择"));
        if (!duplicate)
        {
            var text = new StringBuilder(source.Length);
            int cursor = 0;
            foreach (var item in items)
            {
                text.Append(source, cursor, item.Position - cursor);
                cursor = item.End;
            }
            source = text.Append(source, cursor, source.Length - cursor).ToString();
        }
        if (remove) return source;
        if (!double.IsFinite(delta)) throw new FormatException(Ui.Tr("请选择有效的设计事件"));
        var before = duplicate ? original : new Codec().Parse(source, first);
        var automation = AlphaAutomation.Recognize(original).Where(r =>
            r.Anchor.Command?.category != AlphaCommandCategory.Media).ToArray();
        AutomationRun[] curves = [];
        if (!duplicate && items.Length > 1)
        {
            var positions = items.Select(t => t.Position).ToHashSet();
            curves = automation
                .Where(r => (r.IsSampled || r.SecondsStep != 0) && r.Members.All(t => positions.Contains(t.Position))).ToArray();
        }
        int[] streams = items.Select(t => destinationStream ?? t.Stream).Distinct().ToArray();
        var failed = new HashSet<AutomationRun>();
        var selectedPositions = items.Select(t => t.Position).ToHashSet();
        for (int attempt = 0; attempt < (curves.Length == 0 ? 1 : 2); attempt++)
        {
            var aligned = curves.Length > 0
                ? PlaceCurveCells(before, items, curves, delta, destinationStream, failed) : null;
            var targets = items.Select(t => t with
            {
                Stream = destinationStream ?? t.Stream,
                Time = aligned?.GetValueOrDefault((t.Stream, t.Time), t.Time + delta) ?? t.Time + delta
            }).ToArray();
            string result = PasteEvents(source, before, first, targets, 0, out var after,
                batchTail: aligned != null || automation.Any(r => r.Members.All(t => selectedPositions.Contains(t.Position))));
            var indexedPlacements = after.Alpha == null ? null : IndexPlacements(after.Alpha, targets);
            var targetByPosition = targets.ToDictionary(t => t.Position);
            var freezePositions = new HashSet<int>();
            if (indexedPlacements != null)
            {
                foreach (var run in automation)
                {
                    var members = run.Members.Where(t => selectedPositions.Contains(t.Position)).ToArray();
                    if (members.Length == 0) continue;
                    bool changedBpm = members.Any(t =>
                    {
                        var target = targetByPosition[t.Position];
                        var placed = FindPlacement(indexedPlacements, target);
                        return placed != null && Math.Abs(EventBpm(before, t) - EventBpm(after, placed)) > .000001;
                    });
                    if (changedBpm) freezePositions.UnionWith(members.Select(t => t.Position));
                }
            }
            if (freezePositions.Count > 0)
            {
                targets = targets.Select(t => freezePositions.Contains(t.Position)
                    ? FreezeBeatDuration(t, before, items.Single(i => i.Position == t.Position)) : t).ToArray();
                result = PasteEvents(source, before, first, targets, 0, out after,
                    batchTail: aligned != null || automation.Any(r => r.Members.All(t => selectedPositions.Contains(t.Position))));
                indexedPlacements = after.Alpha == null ? null : IndexPlacements(after.Alpha, targets);
            }
            if (!PlacementsMatch(indexedPlacements, targets)) break;
            bool keepsTiming = KeepsTiming(after);
            if (aligned != null)
            {
                failed.Clear();
                FindBrokenCurves(after, aligned, targets);
                // Export can turn seconds gaps into beat gaps and nudge the curve across its phase limit.
                string standardized = Codec.StandardizeGaps(result);
                if (standardized != result)
                {
                    var exported = new Codec().Parse(standardized, first);
                    if (keepsTiming && failed.Count == 0) keepsTiming = KeepsTiming(exported);
                    FindBrokenCurves(exported, aligned, targets);
                }
                if (failed.Count != 0) continue;
            }
            if (!keepsTiming) break;
            placements = targets;
            return result;
        }
        throw ShortMove();

        bool PlacementsMatch(Dictionary<(int Stream, string Raw), AlphaToken[]>? index, AlphaToken[] intended) =>
            index != null && intended.All(target => FindPlacement(index, target) != null);

        Dictionary<(int Stream, string Raw), AlphaToken[]> IndexPlacements(AlphaTimeline alpha, AlphaToken[] intended)
        {
            var candidates = intended.Select(t => (t.Stream, t.Raw)).Distinct()
                .ToDictionary(key => key, _ => new List<AlphaToken>());
            foreach (var token in alpha.Tokens)
                if (candidates.TryGetValue((token.Stream, token.Raw), out var matching)) matching.Add(token);
            return candidates.ToDictionary(pair => pair.Key, pair => pair.Value.OrderBy(t => t.Time).ToArray());
        }

        static AlphaToken? FindPlacement(Dictionary<(int Stream, string Raw), AlphaToken[]> index, AlphaToken target)
        {
            if (!index.TryGetValue((target.Stream, target.Raw), out var candidates)) return null;
            int lo = 0, hi = candidates.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (candidates[mid].Time < target.Time) lo = mid + 1;
                else hi = mid;
            }
            AlphaToken? closest = lo < candidates.Length ? candidates[lo] : null;
            if (lo > 0 && (closest == null || Math.Abs(candidates[lo - 1].Time - target.Time) <
                Math.Abs(closest.Time - target.Time))) closest = candidates[lo - 1];
            return closest != null && Math.Abs(closest.Time - target.Time) <= Cell.MinimumStepMs ? closest : null;
        }

        bool KeepsTiming(Chart after)
        {
            foreach (int id in streams)
            {
                var oldStream = Stream(before, id);
                var newStream = Stream(after, id);
                if (newStream.Cells.Count(c => c.Step < Cell.MinimumStepMs) > oldStream.Cells.Count(c => c.Step < Cell.MinimumStepMs))
                    return false;
                if (oldStream.Tempos.Count != newStream.Tempos.Count || oldStream.Tempos.Zip(newStream.Tempos).Any(p =>
                    p.First.Bpm != p.Second.Bpm || Math.Abs(p.First.Time - p.Second.Time) > .001))
                    throw new FormatException(Ui.Tr("插入后音符或时刻发生变化，已取消写入"));
            }
            return true;
        }

        void FindBrokenCurves(Chart after, Dictionary<(int Stream, double Time), double> cells,
            AlphaToken[] intended)
        {
            var recognized = AlphaAutomation.Recognize(after).ToLookup(r => (r.Anchor.Stream, r.Anchor.Name, r.Target, r.Label));
            foreach (var curve in curves)
            {
                var key = (destinationStream ?? curve.Anchor.Stream, curve.Anchor.Name, curve.Target, curve.Label);
                var expected = intended.ToDictionary(t => t.Position, t => t.Raw);
                var schedule = curve.Members.Select((point, i) => (Point: point,
                    Raw: expected.GetValueOrDefault(point.Position, point.Raw),
                    Time: curve.IsSampled ? point.Time + delta : EncodedTime(curve, i, delta)));
                if (!recognized[key].Any(r => r.IsSampled == curve.IsSampled &&
                    r.SegmentCount == curve.SegmentCount && r.Points.Length == curve.Points.Length &&
                    (r.Stop == null) == (curve.Stop == null) && r.Members.Zip(schedule).All(p =>
                        p.First.Raw == p.Second.Raw &&
                        Math.Abs(p.First.Time - cells[(p.Second.Point.Stream, p.Second.Point.Time)]) < .001 &&
                         WithinMoveLimit(p.First.Time, p.Second.Time)))) failed.Add(curve);
            }
        }
    }

    static string FreezeMovedFoldMember(Chart chart, AlphaToken token, int stream, double when, string raw)
    {
        if (Math.Abs(EventBpm(chart, token) -
            EventBpm(chart, token with { Stream = stream, Time = when })) < .000001) return raw;
        return FreezeBeatDuration(token with { Raw = raw }, chart, token).Raw;
    }

    static AlphaToken FreezeBeatDuration(AlphaToken token, Chart chart, AlphaToken original)
    {
        double from = EventBpm(chart, original);
        var duration = AlphaArgument.Parse(token.Raw).FirstOrDefault(a => (a.Label is "过渡" or "持续") &&
            a.Kind == AlphaValueKind.Duration && a.Value.Contains(':'));
        if (duration == null || !AlphaCommandGrammar.TryParseDuration(duration.Value, (float)from, out float seconds) ||
            !float.IsFinite(seconds)) return token;
        return token with { Raw = duration.Replace(token.Raw, Chart.Number(seconds)) };
    }

    static double EncodedTime(AutomationRun run, int index, double delta) => run.Anchor.Time + delta +
        Math.Max(0, index + run.SegmentCount - run.Points.Length) * run.SecondsStep;

    static bool WithinMoveLimit(double time, double requested) =>
        time >= requested - Cell.MinimumStepMs && time <= requested + Cell.MinimumStepMs;

    static FormatException ShortMove() => new(Ui.Tr("曲线会产生过短的拍格，请调整时长或分段数"));

    static Dictionary<(int Stream, double Time), double> PlaceCurveCells(Chart destination,
        AlphaToken[] items, AutomationRun[] curves, double delta, int? destinationStream, HashSet<AutomationRun> failed)
    {
        var offsets = new Dictionary<(int Stream, double Time), (double Min, double Max)>();
        var adjustEncoded = failed.Where(r => !r.IsSampled).SelectMany(r => r.Members)
            .Select(t => (t.Stream, t.Time)).ToHashSet();
        var adjustHeads = failed.Where(r => r.IsSampled).Select(r => (r.Anchor.Stream, r.Anchor.Time)).ToHashSet();
        foreach (var run in curves)
        {
            if (run.SecondsStep == 0) continue;
            int index = 0;
            foreach (var point in run.Members)
                Constrain((point.Stream, point.Time), EncodedTime(run, index++, delta));
        }
        // A sampled close shares the final point's cell. Use each sample cell once per run.
        var sampled = curves.Where(r => r.IsSampled).SelectMany(r => r.Points.Select((point, i) =>
            (Key: (point.Stream, point.Time), Head: (r.Anchor.Stream, r.Anchor.Time),
                Offset: i * (r.Duration / r.SegmentCount)))).ToLookup(p => p.Key);
        foreach (var cell in sampled) Constrain(cell.Key, cell.Key.Time + delta);
        var targets = offsets.Keys.Select(k => destinationStream ?? k.Stream).ToHashSet();
        var aligned = new Dictionary<(int Stream, double Time), double>();
        // Group before translating: shared source cells are indivisible, distinct cells stay ordered.
        foreach (var target in items.Select(t => (t.Stream, t.Time)).Distinct()
            .GroupBy(k => destinationStream ?? k.Stream).Where(g => targets.Contains(g.Key)))
        {
            var schedule = target.OrderBy(k => k.Time).Select(k =>
                (Key: k, Span: offsets.GetValueOrDefault(k, (Min: k.Time + delta, Max: k.Time + delta)))).ToArray();
            var map = Stream(destination, target.Key);
            var boundaries = map.Cells.Select(c => c.Time).ToList();
            if (map.Cells.LastOrDefault() is { } last)
                boundaries.Add(map.Alpha?.Continuations.GetValueOrDefault(target.Key)?.Time ?? last.Time + last.Step);
            else boundaries.Add(map.Tempos.FirstOrDefault()?.Time ?? 0);
            var latest = new double[schedule.Length];
            // Only new cells need room for rounding on write and reparse.
            const double minimum = Cell.MinimumStepMs;
            const double gap = minimum + MoveRoundingPadding;
            const double limit = minimum - MoveRoundingPadding;
            // Reserve space right-to-left, then choose the nearest legal placement without
            // collapsing distinct source cells. Each shared cell must fit every encoded schedule.
            double next = double.PositiveInfinity;
            for (int i = schedule.Length - 1; i >= 0; i--)
            {
                var span = schedule[i].Span;
                latest[i] = next = Legal(Math.Min(span.Min + limit, next - gap),
                    Math.Min(span.Min + minimum, next - minimum), forward: false);
            }
            double previous = double.NegativeInfinity;
            for (int i = 0; i < schedule.Length; i++)
            {
                var (key, span) = schedule[i];
                double earliest = Legal(Math.Max(span.Max - limit, previous + gap),
                    Math.Max(span.Max - minimum, previous + minimum), forward: true);
                if (earliest > latest[i])
                    throw ShortMove();
                // Use the full sampled cadence as a preference, not a constraint from
                // the first interval. Translation bounds still apply to every sample.
                bool hasSamples = sampled.Contains(key);
                // A failing encoded run can share a cell with samples whose shifted cadence
                // prefers the opposite boundary. Recenter those cells without flipping the head.
                bool preferCadence = hasSamples && (!adjustEncoded.Contains(key) || sampled[key].Any(p => p.Head == key));
                double ideal = preferCadence
                    ? sampled[key].Average(p => aligned.GetValueOrDefault(p.Head, p.Head.Time + delta) + p.Offset)
                    : (span.Min + span.Max) / 2;
                int at = !hasSamples && !adjustEncoded.Contains(key) ? boundaries.BinarySearch(ideal) : 0;
                if (at < 0)
                {
                    double leftBoundary = Boundary(~at, false), rightBoundary = Boundary(~at, true);
                    double nearest = ideal - leftBoundary < rightBoundary - ideal ? leftBoundary : rightBoundary;
                    if (ideal > nearest - minimum && ideal < nearest + minimum) ideal = nearest;
                }
                ideal = Math.Clamp(ideal, earliest, latest[i]);
                double left = Legal(ideal, ideal, forward: false), right = Legal(ideal, ideal, forward: true);
                bool nearerLeft = ideal - left <= right - ideal;
                // Only a broken sampled run needs the other head; a shared head may already be viable.
                if (adjustHeads.Contains(key)) nearerLeft = !nearerLeft;
                previous = left >= earliest && (right > latest[i] || nearerLeft) ? left : right;
                aligned.Add(key, previous);
            }

            double Legal(double time, double existingLimit, bool forward)
            {
                int i = boundaries.BinarySearch(existingLimit);
                if (i >= 0) return existingLimit;
                double existing = Boundary(~i, forward);
                if (forward ? existing <= time : existing >= time) return existing;

                i = ~boundaries.BinarySearch(time);
                double left = Boundary(i, false), right = Boundary(i, true);
                if (i == 0) return existing;
                double first = left + gap, last = right - gap;
                double candidate = forward ? Math.Max(time, first) : Math.Min(time, last);
                return candidate >= first && candidate <= last ? candidate : existing;
            }

            double Boundary(int i, bool forward) => forward
                ? i < boundaries.Count ? boundaries[i] : double.PositiveInfinity
                : i > 0 ? boundaries[i - 1] : double.NegativeInfinity;
        }
        return aligned;

        void Constrain((int Stream, double Time) key, double time)
        {
            var span = offsets.GetValueOrDefault(key, (Min: time, Max: time));
            offsets[key] = (Math.Min(span.Min, time), Math.Max(span.Max, time));
        }
    }

    // 剪贴板的源位置可能已经失效，例如刚刚剪切或跨难度粘贴。只读取指令及相对时间。
    public static string PasteEvents(string source, Chart original, double first, IReadOnlyList<AlphaToken> items, double delta) =>
        PasteEvents(source, original, first, items, delta, out _);

    internal static string PasteEvents(string source, Chart original, double first, IReadOnlyList<AlphaToken> items, double delta,
        out Chart after, bool batchTail = false)
    {
        after = original;
        if (items.Count == 0) return source;
        if (original.Errors.Count > 0 || !double.IsFinite(delta) || items.Any(t => !AlphaClip.IsDesignEvent(t)))
            throw new FormatException(Ui.Tr("请选择有效的设计事件"));
        var grid = new Dictionary<int, Chart> { [0] = original };
        var cursors = new Dictionary<int, int>();
        var existing = new List<(int Position, string Raw)>();
        var split = new Dictionary<Cell, List<(double Time, string Raw)>>();
        var extra = new List<(int Stream, double Time, string Raw)>();
        var append = new Dictionary<int, List<(double Time, string Raw)>>();
        foreach (var g in items.GroupBy(t => (t.Stream, t.Time)).OrderBy(g => g.Key.Time))
        {
            int stream = g.Key.Stream;
            if (!grid.TryGetValue(stream, out var section)) grid[stream] = section = Stream(original, stream);
            var cells = section.Cells;
            double time = g.Key.Time + delta;
            string raw = string.Concat(g.OrderBy(t => t.Position).Select(t => t.Raw));
            int i = cursors.GetValueOrDefault(stream);
            while (i < cells.Count && cells[i].Time < time) i++;
            cursors[stream] = i;
            // 曲线秒数取整后可能落在格线任意一侧。只吸附会拆出非法短格的点，末格右侧也是格线。
            double left = i > 0 ? time - cells[i - 1].Time : double.PositiveInfinity;
            var last = cells.LastOrDefault();
            var tail = section.Alpha?.Continuations.GetValueOrDefault(stream);
            double end = tail?.Time ?? (batchTail && last != null ? last.Time + last.Step : double.PositiveInfinity);
            double boundary = i < cells.Count ? cells[i].Time : end;
            double right = Math.Abs(boundary - time);
            // 直接比较边界，避免 500.01 - 500 的浮点尾差把合法的 0.01 毫秒误判为短格。
            bool atBoundary = time > boundary - Cell.MinimumStepMs && time < boundary + Cell.MinimumStepMs;
            if (i > 0 && time < cells[i - 1].Time + Cell.MinimumStepMs && left < right)
                existing.Add((cells[i - 1].Position, raw));
            else if (atBoundary && i < cells.Count)
                existing.Add((cells[i].Position, raw));
            else if (batchTail && i == cells.Count && (atBoundary || time >= end))
            {
                if (!append.TryGetValue(stream, out var points)) append.Add(stream, points = []);
                points.Add((atBoundary ? end : time, raw));
            }
            else if (atBoundary)
                extra.Add((stream, boundary, raw));
            else if (i > 0 && cells[i - 1] is { } cell && time < cell.Time + cell.Step &&
                cell.Comma < source.Length && source[cell.Comma] is ',' or '，')
            {
                if (!split.TryGetValue(cell, out var points)) split.Add(cell, points = []);
                points.Add((time, raw));
            }
            else extra.Add((stream, time, raw));
        }
        // 同一拍格的采样点集中拆分。保留原物件、命令、注释以及逗号，按各流当时的 BPM 写入间隔。
        // 后半格必须排在相邻下一格的插入点前面，最后恢复原分拍，不改变后面的音符时间。
        var endings = new List<(int Position, string Raw)>();
        foreach (var (cell, points) in split)
        {
            double bpm = grid[cell.Stream].At(cell.Time).Bpm;
            double start = cell.Time;
            string division = cell.Division;
            var suffix = new StringBuilder();
            for (int i = 0; i <= points.Count; i++)
            {
                double next = i == points.Count ? cell.Time + cell.Step : points[i].Time;
                double ms = next - start;
                var gap = Codec.BeatGap(ms, bpm, "#" + Chart.Number(ms / 1000));
                if (i == 0)
                {
                    if (division != gap.Division) existing.Add((cell.Position, gap.Grid));
                    suffix.Append(gap.Commas.AsSpan(1));
                }
                else
                {
                    if (division != gap.Division) suffix.Append(gap.Grid);
                    suffix.Append(points[i - 1].Raw).Append(gap.Commas);
                }
                division = gap.EndDivision;
                start = next;
            }
            if (division != cell.Division) suffix.Append('{').Append(cell.Division).Append('}');
            endings.Add((cell.Comma + 1, suffix.ToString()));
        }
        // Write the tail as one sequence. Appending each point separately creates temporary
        // cell boundaries that can become short gaps before later points.
        foreach (var (stream, points) in append)
        {
            var section = grid[stream];
            var last = section.Cells.LastOrDefault();
            var tail = section.Alpha?.Continuations.GetValueOrDefault(stream);
            double time = tail?.Time ?? last!.Time + last.Step;
            string restore = tail?.Division ?? section.EndDivision;
            string division = restore;
            double bpm = section.At(time).Bpm;
            var suffix = new StringBuilder();
            if (last != null && (last.Comma >= source.Length || source[last.Comma] is not (',' or '，'))) suffix.Append(',');
            foreach (var g in points.GroupBy(p => p.Time))
            {
                if (g.Key > time)
                {
                    var gap = Codec.BeatGap(g.Key - time, bpm, "#" + Chart.Number((g.Key - time) / 1000));
                    if (gap.Division != division) suffix.Append(gap.Grid);
                    suffix.Append(gap.Commas);
                    division = gap.EndDivision;
                }
                foreach (var point in g) suffix.Append(point.Raw);
                time = g.Key;
            }
            if (division != restore) suffix.Append('{').Append(restore).Append('}');
            int appendAt = tail?.Position ?? original.EndPosition ?? last!.Comma + 1;
            endings.Add((appendAt, suffix.Append(',').ToString()));
        }
        if (existing.Count > 0 || endings.Count > 0)
        {
            var text = new StringBuilder(source.Length);
            int cursor = 0;
            foreach (var (position, raw) in endings.Concat(existing).OrderBy(e => e.Position))
            {
                text.Append(source, cursor, position - cursor).Append(raw);
                cursor = position;
            }
            source = text.Append(source, cursor, source.Length - cursor).ToString();
        }
        // 尚未建立拍格的流尾或省略逗号的单行流继续按原有边界规则追加。
        foreach (var (stream, time, raw) in extra)
            source = Write(source, new Codec().Parse(source, first), time, stream, raw);
        after = new Codec().Parse(source, first);
        if (after.Errors.Count != 0) throw new FormatException(after.Errors[0].DisplayMessage);
        if (!SameNotes(original, after))
            throw new FormatException(Ui.Tr("插入后音符或时刻发生变化，已取消写入"));
        return source;
    }

    public static string MoveGroup(string source, Chart chart, double first, double when, IReadOnlyList<Note> group)
    {
        if (group.Count == 0) return source;
        source = Edits.ReplaceGroup(source, group.Select(n => (n, "")));
        double delta = when - group.Min(n => n.Time);
        foreach (var batch in group.GroupBy(n => n.Stream))
        {
            chart = new Codec().Parse(source, first);
            source = Edits.InsertGroup(source, chart, batch.Min(n => n.Time) + delta, batch.ToArray(), batch.Key);
        }
        return source;
    }
}
