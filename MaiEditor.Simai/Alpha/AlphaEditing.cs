using MajdataCore;
using System.Text;

namespace MaiEditor;

// 对原文作一次局部替换。拖动预览总是从同一份原文重新计算，不累积取整误差。
public static class AlphaEditing
{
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

    public static Chart Stream(Chart chart, int stream)
    {
        if (stream == 0) return chart;
        var alpha = chart.Alpha;
        if (alpha == null || stream < 1 || stream > alpha.Streams.Length) throw new FormatException("未找到叠加流");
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
    public static Chart ForNotes(Chart chart, int stream)
    {
        if (stream == 0 && chart.Alpha?.Streams.Length is not > 0) return chart;
        var map = Stream(chart, stream);
        if (ReferenceEquals(map, chart))
        {
            map = new Chart { Alpha = chart.Alpha };
            map.Cells.AddRange(chart.Cells);
            map.Tempos.AddRange(chart.Tempos);
            map.Errors.AddRange(chart.Errors);
        }
        map.Notes.AddRange(chart.Notes.Where(n => n.Stream == stream));
        return map;
    }

    public static string Write(string source, Chart chart, double when, int stream, string raw,
        AlphaToken? token = null, Note? note = null, bool isNote = false)
    {
        if (chart.Errors.Count > 0) throw new FormatException("请先在 Simai 文本中修复错误");
        if (!double.IsFinite(when)) throw new FormatException("时间无效");
        if (token != null)
        {
            if (token.Position < 0 || token.End > source.Length || source[token.Position..token.End] != token.Raw)
                throw new FormatException("指令已变化，请重新选择");
            if (Math.Abs(when - token.Time) < .00001 && (stream == token.Stream || token.Name == "叠加流") || raw == "")
                return new Patch(token.Position, token.Raw.Length, raw).Apply(source);
            source = new Patch(token.Position, token.Raw.Length, "").Apply(source);
            chart = new Codec().Parse(source, chart.Cells.FirstOrDefault()?.Time ?? chart.Tempos[0].Time);
        }
        if (note != null)
        {
            if (Math.Abs(when - note.Time) < .00001 && stream == note.Stream || raw == "")
                return Edits.Replace(source, note, raw);
            source = Edits.Replace(source, note, "");
            chart = new Codec().Parse(source, chart.Cells.FirstOrDefault()?.Time ?? chart.Tempos[0].Time);
            isNote = true;
        }
        if (raw.Length == 0) return source;
        // 拍号、色段与导出范围必须单独占行；指令在本拍物件前插入，不会覆盖 BPM。
        if (!isNote && raw[0] is '@' or '&')
        {
            if (stream > 0 && raw.StartsWith('@') && raw.Length > 1 && raw[1] is '*' or '{')
                throw new FormatException("叠加流不能嵌套");
            raw = "\n" + raw + "\n";
        }
        return Insert(source, chart, when, stream, raw, prefixOnly: !isNote);
    }

    internal static string Insert(string source, Chart chart, double when, int stream, string raw,
        bool directive = false, bool prefixOnly = false)
    {
        var map = Stream(chart, stream);
        if (map.Errors.Count != 0 || !double.IsFinite(when)) throw new FormatException("请检查谱面和放置时间");
        if (stream != 0 && when < map.Tempos[0].Time - .00001)
            throw new FormatException("物件不能早于叠加流起点");
        if (map.Alpha?.Continuations.TryGetValue(stream, out var tail) == true)
        {
            var last = map.Cells.LastOrDefault();
            bool missingComma = last != null && (last.Comma >= source.Length || source[last.Comma] != ',');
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
            if (map.Cells.Count == 0) throw new FormatException("请先向前调整起始偏移");
        }
        return Edits.InsertCore(source, map, when, raw, directive, prefixOnly);
    }

    // 先从后向前移除，再按独立流和节拍合并插入，避免同拍命令顺序反转。
    public static string EditEvents(string source, Chart original, double first, IReadOnlyList<AlphaToken> selected,
        double delta = 0, bool remove = false, bool duplicate = false)
    {
        if (selected.Count == 0 || !remove && !duplicate && Math.Abs(delta) < .00001) return source;
        var items = selected.DistinctBy(t => t.Position).OrderBy(t => t.Position).ToArray();
        if (items.Any(t => !AlphaClip.IsDesignEvent(t) || t.Position < 0 || t.End > source.Length ||
            !source.AsSpan(t.Position, t.Raw.Length).SequenceEqual(t.Raw)))
            throw new FormatException("事件已更新，请重新选择");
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
        return PasteEvents(source, duplicate ? original : new Codec().Parse(source, first), first, items, delta);
    }

    // 剪贴板的源位置可能已经失效，例如刚刚剪切或跨难度粘贴。只读取指令及相对时间。
    public static string PasteEvents(string source, Chart original, double first, IReadOnlyList<AlphaToken> items, double delta)
    {
        if (items.Count == 0) return source;
        if (original.Errors.Count > 0 || !double.IsFinite(delta) || items.Any(t => !AlphaClip.IsDesignEvent(t)))
            throw new FormatException("请选择有效的设计事件");
        var grid = new Dictionary<int, Chart> { [0] = original };
        var cursors = new Dictionary<int, int>();
        var existing = new List<(int Position, string Raw)>();
        var extra = new List<(int Stream, double Time, string Raw)>();
        foreach (var g in items.GroupBy(t => (t.Stream, t.Time)).OrderBy(g => g.Key.Time))
        {
            int stream = g.Key.Stream;
            if (!grid.TryGetValue(stream, out var section)) grid[stream] = section = Stream(original, stream);
            var cells = section.Cells;
            double time = g.Key.Time + delta;
            string raw = string.Concat(g.OrderBy(t => t.Position).Select(t => t.Raw));
            int i = cursors.GetValueOrDefault(stream);
            while (i < cells.Count && cells[i].Time < time - .00001) i++;
            cursors[stream] = i;
            if (i < cells.Count && Math.Abs(cells[i].Time - time) < .00001)
                existing.Add((cells[i].Position, raw));
            else
                extra.Add((stream, time, raw));
        }
        // 已有拍格一次性回写，只有需要拆格时才重新解析变速与分拍。
        if (existing.Count > 0)
        {
            var text = new StringBuilder(source.Length);
            int cursor = 0;
            foreach (var (position, raw) in existing.OrderBy(e => e.Position))
            {
                text.Append(source, cursor, position - cursor).Append(raw);
                cursor = position;
            }
            source = text.Append(source, cursor, source.Length - cursor).ToString();
        }
        foreach (var (stream, time, raw) in extra)
            source = Write(source, new Codec().Parse(source, first), time, stream, raw);
        var after = new Codec().Parse(source, first);
        if (after.Errors.Count != 0) throw new FormatException(after.Errors[0].Message);
        if (after.Notes.Count != original.Notes.Count || after.Notes.Zip(original.Notes)
                .Any(pair => pair.First.Raw != pair.Second.Raw || pair.First.Stream != pair.Second.Stream || Math.Abs(pair.First.Time - pair.Second.Time) > .001))
            throw new FormatException("此位置会改变原谱物件，请换一个拍格");
        return source;
    }

    public static string MoveGroup(string source, Chart chart, double first, double when, IReadOnlyList<Note> group)
    {
        if (group.Count == 0) return source;
        foreach (var n in group.OrderByDescending(x => x.Position))
            source = Edits.Replace(source, n, "");
        double delta = when - group.Min(n => n.Time);
        foreach (var batch in group.GroupBy(n => n.Stream))
        {
            chart = new Codec().Parse(source, first);
            source = Edits.InsertGroup(source, chart, batch.Min(n => n.Time) + delta, batch.ToArray(), batch.Key);
        }
        return source;
    }
}
