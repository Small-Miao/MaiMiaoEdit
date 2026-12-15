// 修改格内文本或拆分时间格，保留周边注释和节拍细分。
using System.Text.RegularExpressions;
using static MaiEditor.Chart;
namespace MaiEditor;

public static class Edits
{
    public static string Replace(string src, Note n, string raw)
    {
        int a = n.Position, b = a;
        foreach (char ch in n.Raw)
        {
            while (b < src.Length && char.IsWhiteSpace(src[b]))
                b++;
            if (b >= src.Length || src[b++] != ch)
                throw new FormatException("物件已改变，请重新选择");
        }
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
    static string Gap(double ms) => "{#" + Number(ms / 1000) + "}";
    static (string grid, string commas) GapOnBeat(double ms, double bpm)
    {
        var (division, count) = Codec.BeatGap(ms, bpm, "#" + Number(ms / 1000));
        return ("{" + division + "}", new string(',', count));
    }
    public static string Insert(string src, Chart chart, double time, string raw, bool directive = false)
    {
        if (chart.Errors.Count > 0)
            throw new FormatException("请先修复当前谱面");
        if (src.Trim() == "")
            src = "(120){4},E";
        var c = chart.Cells.LastOrDefault(x => x.Time <= time + .00001);
        if (c == null)
        {
            if (chart.Cells.Count > 0)
                throw new FormatException("请先向前调整起始偏移");
            var delay = time - chart.At(time).Time;
            if (delay <= .00001) return "(120){4}" + raw + ",E";
            var lead = GapOnBeat(delay, 120);
            return "(120)" + lead.grid + lead.commas + "{4}" + raw + ",E";
        }
        double dt = time - c.Time;
        if (Math.Abs(dt) < .00001)
        {
            var existing = chart.Tempos.Find(t => t.Length > 0 && Math.Abs(t.Time - time) < .00001);
            if (directive && existing != null)
                return new Patch(existing.Position, existing.Length, raw).Apply(src);
            return src.Insert(c.Position, raw + (directive || c.Length == 0 ? "" : "/"));
        }
        double bpm = chart.Tempos.LastOrDefault(t => t.Position <= c.Position)?.Bpm ?? 120;
        if (dt < c.Step - .00001)
        {
            var left = GapOnBeat(dt, bpm);
            var right = directive && c.Division.StartsWith('#')
                ? (grid: Gap(c.Step - dt), commas: ",")
                : GapOnBeat(c.Step - dt, bpm);
            string rest = right.grid == left.grid ? "" : right.grid;
            if (directive && !c.Division.StartsWith('#') && right.grid.StartsWith("{#", StringComparison.Ordinal))
                rest = "{" + Number(240000 / bpm / (c.Step - dt)) + "}";
            var prefix = left.grid + c.Text + left.commas + (directive ? raw + rest : rest + raw);
            string originalGrid = "{" + c.Division + "}";
            int replace = src.AsSpan(0, c.Position).EndsWith(originalGrid, StringComparison.Ordinal) ? originalGrid.Length : 0;
            var split = new Patch(c.Position - replace, c.Length + replace, prefix).Apply(src);
            var next = split.IndexOf(',', c.Position - replace + prefix.Length);
            if (next < 0)
                throw new FormatException("缺少结束逗号");
            return split.Insert(next + 1, right.commas[1..] + originalGrid);
        }
        int index = src.IndexOf(',', c.Position + c.Length);
        if (index < 0)
            throw new FormatException("缺少结束逗号");
        double extra = dt - c.Step;
        var gap = GapOnBeat(extra, bpm);
        return src.Insert(index + 1, (extra > .00001 ? gap.grid + gap.commas + "{" + c.Division + "}" : "") + raw + ",");
    }
    public static string Timing(string src, Chart chart, Tempo target, double bpm, double offset, bool adjust)
    {
        if (bpm is < 1 or > 10000 || !double.IsFinite(bpm))
            throw new FormatException("BPM 范围 1 至 10000");
        if (chart.Errors.Count > 0)
            throw new FormatException("存在语法错误");
        var next = chart.Tempos.FirstOrDefault(t => t.Time > target.Time);
        double start = target.Time + offset;
        var affected = chart.Cells.Where(c => c.Time >= target.Time && (next == null || c.Time < next.Time)).ToList();
        var edits = new List<Patch> { new(target.Position, target.Length, "(" + Number(bpm) + ")") };
        if (affected.Count == 0)
            return edits[0].Apply(src);
        var prev = chart.Cells.LastOrDefault(c => c.Time < target.Time);
        if (prev != null && offset != 0)
        {
            if (prev.Step + offset <= 0)
                throw new FormatException("偏移超出前一格");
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
                throw new FormatException("保持绝对时间时，不能将控制点移到已有物件之后");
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
                throw new FormatException("控制点与下一段冲突");
            if (!adjust || cell == affected[^1] && next != null)
                edits.Add(new(cell.Position, 0, Gap(step)));
            cursor += step;
        }
        if (next != null)
            edits.Add(new(next.Position, 0, "{" + affected[^1].Division + "}"));
        if (!adjust)
        {
            foreach (var n in chart.Notes.Where(n => n.Time >= target.Time && (next == null || n.Time < next.Time)))
            {
                var raw = Regex.Replace(n.Raw, @"\[(\d+:\d+)\]", "[" + Number(target.Bpm) + "#$1]");
                if (raw != n.Raw)
                    edits.Add(new(n.Position, n.Raw.Length, raw));
            }
        }
        foreach (var p in edits.OrderByDescending(p => p.Start).ThenByDescending(p => p.Count))
            src = p.Apply(src);
        return src;
    }
    public static string Transform(string raw, int rotate, bool mirror)
    {
        string Lane(string s) => (((int.Parse(s) - 1) * (mirror ? -1 : 1) + (mirror ? 7 : 0) + rotate + 16) % 8 + 1).ToString();
        var parts = Regex.Split(raw, @"(\[[^\]]+\])");
        for (int i = 0; i < parts.Length; i += 2)
        {
            if (!parts[i].StartsWith('C'))
                parts[i] = Regex.Replace(parts[i], "[1-8]", m => Lane(m.Value));
            if (mirror)
                parts[i] = new string(parts[i].Select(c => c switch { 'p' => 'q', 'q' => 'p', 's' => 'z', 'z' => 's', '>' => '<', '<' => '>', _ => c }).ToArray());
        }
        return string.Concat(parts);
    }
}
