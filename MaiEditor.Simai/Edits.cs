// 修改格内文本或拆分时间格，保留周边注释和节拍细分。
using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using static MaiEditor.Chart;
namespace MaiEditor;

public static partial class Edits
{
    public static string Replace(string src, Note n, string raw)
    {
        if (n is Branch branch) (n, raw) = EditBranches(branch.Parent, [(n, raw)]);
        int a = n.Position, b = NoteEnd(src, n);
        bool adjacent(int i) => i >= 0 && i < src.Length && src[i] is >= '1' and <= '8';
        if (raw == "")
        {
            if (b < src.Length && src[b] is '/' or '\u0060')
                b++;
            else if (a > 0 && src[a - 1] is '/' or '\u0060')
                a--;
        }
        else if (n.Raw.Length == 1)
        {
            if (adjacent(a - 1))
                raw = "/" + raw;
            if (adjacent(b))
                raw += "/";
        }
        return new Patch(a, b - a, raw).Apply(src);
    }

    // 从右向左写一次，右邻取已修改的内容，保留连续数字、斜杠和反引号原有的逐个替换语义。
    public static string ReplaceGroup(string src, IEnumerable<(Note Note, string Raw)> edits, Chart? chart = null)
    {
        if (chart != null) edits = SlideMerge.Regroup(chart, edits);
        var ordered = edits.OrderByDescending(e => e.Note.Position).ToArray();
        if (ordered.Any(e => e.Note is Branch))
            ordered = ordered.GroupBy(e => Source(e.Note)).Select(g =>
                g.First().Note is Branch ? EditBranches(g.Key, g) : g.Single()).ToArray();
        if (ordered.Length == 0) return src;
        if (ordered.Length == 1) return Replace(src, ordered[0].Note, ordered[0].Raw);

        int capacity = checked(src.Length + ordered.Sum(e => e.Raw.Length + 2));
        var buffer = ArrayPool<char>.Shared.Rent(capacity);
        try
        {
            int from = src.Length, write = capacity;
            foreach (var (note, raw) in ordered)
            {
                int a = note.Position, b = NoteEnd(src, note);
                if (b > from) throw new FormatException(Ui.Tr("物件位置重叠，请重新选择"));
                write -= from - b;
                src.AsSpan(b, from - b).CopyTo(buffer.AsSpan(write));
                char right = write < capacity ? buffer[write] : '\0';
                char left = a > 0 ? src[a - 1] : '\0';
                if (raw.Length == 0)
                {
                    if (right is '/' or '\u0060') write++;
                    else if (left is '/' or '\u0060') a--;
                }
                else
                {
                    if (note.Raw.Length == 1 && right is >= '1' and <= '8') buffer[--write] = '/';
                    write -= raw.Length;
                    raw.AsSpan().CopyTo(buffer.AsSpan(write));
                    if (note.Raw.Length == 1 && left is >= '1' and <= '8') buffer[--write] = '/';
                }
                from = a;
            }
            write -= from;
            src.AsSpan(0, from).CopyTo(buffer.AsSpan(write));
            return new string(buffer, write, capacity - write);
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    internal static int NoteEnd(string src, Note n)
    {
        int b = n.Position;
        if (src.AsSpan(b).StartsWith(n.Raw, StringComparison.Ordinal)) return b + n.Raw.Length;
        foreach (char ch in n.Raw)
        {
            while (b < src.Length && src[b] != ch)
            {
                if (char.IsWhiteSpace(src[b])) { b++; continue; }
                if (src.AsSpan(b).StartsWith("|*") && src.IndexOf("*|", b + 2, StringComparison.Ordinal) is int end && end >= 0)
                {
                    b = end + 2;
                    continue;
                }
                break;
            }
            if (b >= src.Length || src[b++] != ch)
                throw new FormatException(Ui.Tr("物件已改变，请重新选择"));
        }
        return b;
    }

    static string Gap(double ms) => "{#" + Number(ms / 1000) + "}";
    // 同一批粘贴先一次写入已有拍格，再拆分剩下的非拍格位置，避免逐个复制整张谱面。
    public static string InsertGroup(string src, Chart chart, double when, IReadOnlyList<Note> group, int stream = 0, bool mergeSlides = true)
    {
        if (group.Count == 0)
            return src;
        if (chart.Errors.Count != 0)
            throw new FormatException(Ui.Tr("请先修复当前谱面"));
        var grid = AlphaEditing.Stream(chart, stream);
        double offset = when - group.Min(n => n.Time);
        var pending = new List<(double Time, string Raw)>();
        var output = new StringBuilder(src.Length);
        int cursor = 0, index = 0;
        foreach (var set in group.GroupBy(n => n.Time).OrderBy(g => g.Key))
        {
            double time = set.Key + offset;
            string raw = string.Join("/", set.Select(n => n.Raw));
            if (mergeSlides) raw = SlideMerge.Normalize(raw);
            while (index < grid.Cells.Count && grid.Cells[index].Time < time - .00001)
                index++;
            if (index == grid.Cells.Count || Math.Abs(grid.Cells[index].Time - time) >= .00001)
            {
                pending.Add((time, raw));
                continue;
            }
            var cell = grid.Cells[index++];
            output.Append(src, cursor, cell.Position - cursor);
            if (mergeSlides && cell.Length > 0 && raw.Contains(']'))
            {
                output.Append(SlideMerge.Place(raw, cell.Text));
                cursor = cell.Position + cell.Length;
            }
            else
            {
                output.Append(raw);
                if (cell.Length > 0) output.Append('/');
                cursor = cell.Position;
            }
        }
        string result = output.Append(src, cursor, src.Length - cursor).ToString();
        var codec = new Codec();
        double start = chart.Cells.FirstOrDefault()?.Time ?? chart.Tempos.FirstOrDefault()?.Time ?? 0;
        foreach (var (time, raw) in pending)
            result = AlphaEditing.Insert(result, codec.Parse(result, start), time, stream, raw);
        return chart.Alpha?.Streams.Length > 0 ? result : Codec.StandardizeGaps(result);
    }
    static Codec.BeatGrid GapOnBeat(double ms, double bpm) => Codec.BeatGap(ms, bpm, "#" + Number(ms / 1000));

    public static string Insert(string src, Chart chart, double time, string raw, bool directive = false, int stream = 0)
    {
        if (!directive) raw = SlideMerge.Normalize(raw);
        var result = AlphaEditing.Insert(src, chart, time, stream, raw, directive);
        return chart.Alpha?.Streams.Length > 0 ? result : Codec.StandardizeGaps(result);
    }

    internal static string InsertCore(string src, Chart chart, double time, string raw, bool directive, bool prefixOnly = false)
    {
        if (chart.Errors.Count > 0)
            throw new FormatException(Ui.Tr("请先修复当前谱面"));
        if (src.Trim() == "")
            src = "(120){4},E";
        var c = chart.Cells.LastOrDefault(x => x.Time <= time + .00001);
        if (c == null)
        {
            if (chart.Cells.Count > 0)
                throw new FormatException(Ui.Tr("请先向前调整起始偏移"));
            var delay = time - chart.At(time).Time;
            if (delay <= .00001) return "(120){4}" + raw + ",E";
            var lead = GapOnBeat(delay, 120);
            return "(120)" + lead.Grid + lead.Commas + "{4}" + raw + ",E";
        }
        double dt = time - c.Time;
        if (Math.Abs(dt) < .00001)
        {
            var existing = chart.Tempos.Find(t => t.Length > 0 && Math.Abs(t.Time - time) < .00001);
            if (directive && existing != null)
                return new Patch(existing.Position, existing.Length, raw).Apply(src);
            if (!directive && !prefixOnly && raw.Contains(']') && c.Length > 0)
                return new Patch(c.Position, c.Length, SlideMerge.Place(raw, c.Text)).Apply(src);
            return src.Insert(c.Position, raw + (prefixOnly || directive || c.Length == 0 ? "" : "/"));
        }
        if (c.Comma >= src.Length || src[c.Comma] is not (',' or '，'))
            throw new FormatException(Ui.Tr("缺少结束逗号"));
        double bpm = chart.Tempos.LastOrDefault(t => t.Position <= c.Position)?.Bpm ?? 120;
        if (dt < c.Step - .00001)
        {
            var left = GapOnBeat(dt, bpm);
            var right = directive && c.Division.StartsWith('#')
                ? new Codec.BeatGrid("#" + Number((c.Step - dt) / 1000), 1)
                : GapOnBeat(c.Step - dt, bpm);
            string rest = right.Division == left.EndDivision ? "" : right.Grid;
            if (directive && !c.Division.StartsWith('#') && right.Division.StartsWith('#'))
                rest = "{" + Number(240000 / bpm / (c.Step - dt)) + "}";
            var prefix = left.Grid + c.Text + left.Commas + (directive ? raw + rest : rest + raw);
            string originalGrid = "{" + c.Division + "}";
            int replace = src.AsSpan(0, c.Position).EndsWith(originalGrid, StringComparison.Ordinal) ? originalGrid.Length : 0;
            var restored = src.Insert(c.Comma + 1, right.Commas[1..] + originalGrid);
            return new Patch(c.Position - replace, c.Length + replace, prefix).Apply(restored);
        }
        double extra = dt - c.Step;
        var gap = GapOnBeat(extra, bpm);
        return src.Insert(c.Comma + 1, (extra > .00001 ? gap.Grid + gap.Commas + "{" + c.Division + "}" : "") + raw + ",");
    }
    public static string Timing(string src, Chart chart, Tempo target, double bpm, double offset, bool adjust)
    {
        if (bpm is < 1 or > 10000 || !double.IsFinite(bpm))
            throw new FormatException(Ui.Tr("BPM 范围 1 至 10000"));
        if (chart.Errors.Count > 0)
            throw new FormatException(Ui.Tr("存在语法错误"));
        var next = chart.Tempos.FirstOrDefault(t => t.Time > target.Time);
        double start = target.Time + offset;
        var affected = chart.Cells.Where(c => c.Time >= target.Time && (next == null || c.Time < next.Time)).ToList();
        var edits = new List<Patch> { new(target.Position, target.Length, "(" + Number(bpm) + ")") };
        if (affected.Count == 0)
            return Codec.StandardizeGaps(edits[0].Apply(src));
        var prev = chart.Cells.LastOrDefault(c => c.Time < target.Time);
        if (prev != null && offset != 0)
        {
            if (prev.Step + offset <= 0)
                throw new FormatException(Ui.Tr("偏移超出前一格"));
            edits.Add(new(prev.Position, 0, Gap(prev.Step + offset)));
            edits[0] = edits[0] with
            {
                Text = edits[0].Text + "{" + affected[0].Division + "}"
            };
        }
        double cursor = start;
        if (!adjust && Math.Abs(offset) > 0)
        {
            if (offset > 0)
                throw new FormatException(Ui.Tr("保持绝对时间时，不能将控制点移到已有物件之后"));
            edits[0] = edits[0] with
            {
                Text = edits[0].Text + Gap(-offset) + ","
            };
            cursor = target.Time;
        }
        foreach (var cell in affected)
        {
            var step = adjust && !cell.Division.StartsWith('#') ? cell.Step * target.Bpm / bpm : cell.Step;
            if (cell == affected[^1] && next != null)
                step = next.Time - cursor;
            if (step <= 0)
                throw new FormatException(Ui.Tr("控制点与下一段冲突"));
            if (!adjust || cell == affected[^1] && next != null)
                edits.Add(new(cell.Position, 0, Gap(step)));
            cursor += step;
        }
        if (next != null)
            edits.Add(new(next.Position, 0, "{" + affected[^1].Division + "}"));
        if (!adjust)
        {
            foreach (var n in chart.Notes.Where(n => n.Stream == 0 && n.Time >= target.Time && (next == null || n.Time < next.Time)))
            {
                var raw = Regex.Replace(n.Raw, @"\[(\d+:\d+)\]", "[" + Number(target.Bpm) + "#$1]");
                if (raw != n.Raw)
                    edits.Add(new(n.Position, NoteEnd(src, n) - n.Position, raw));
            }
        }
        // 保持绝对时间时每格都有指令。一次拼接整段，避免为每个补丁复制整张谱面。
        // 同一位置先写入拍格，随后才是已换算时长的物件。
        var output = new StringBuilder(src.Length);
        int from = 0;
        foreach (var p in edits.OrderByDescending(p => p.Start).ThenByDescending(p => p.Count).Reverse())
        {
            output.Append(src, from, p.Start - from).Append(p.Text);
            from = p.Start + p.Count;
        }
        output.Append(src, from, src.Length - from);
        return Codec.StandardizeGaps(output.ToString());
    }
    // 先沿左右轴镜像，再按 45° 的整数倍顺时针旋转。镜像后转四格即上下翻转。
    public static string Transform(string raw, int rotate, bool mirror) => Codec.MapNote(raw, rotate, mirror);
}
