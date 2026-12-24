using System.Globalization;
using System.Text;

namespace MaiEditor;

public sealed partial class Codec
{
    // 常用二分、三连音及编辑器内可选的特殊细分，按能用最少空格表达的顺序尝试。
    static readonly int[] divisions = [1, 2, 3, 4, 6, 8, 12, 16, 20, 24, 28, 32, 36, 40, 48, 56, 64, 72, 80, 96, 112, 128, 144, 160, 192];

    internal readonly record struct BeatGrid(string Division, int Count, string? Tail = null, int TailCount = 0)
    {
        public string EndDivision => Tail ?? Division;
        public string Grid => "{" + Division + "}";
        public string Commas => new string(',', Count) + (Tail == null ? "" : "{" + Tail + "}" + new string(',', TailCount));
    }

    internal static BeatGrid BeatGap(double ms, double bpm, string fallback)
    {
        double measure = 240000 / bpm;
        BeatGrid? Match(double duration)
        {
            foreach (int division in divisions)
            {
                double step = measure / division;
                double count = Math.Round(duration / step);
                if (count is >= 1 and <= 128 && Math.Abs(duration - step * count) <= .000001)
                    return new(division.ToString(CultureInfo.InvariantCulture), (int)count);
            }
            return null;
        }

        BeatGrid? best = Match(ms);
        if (best is { Count: <= 16 } simple) return simple;
        // 长休止先写大拍，再补余拍。例如 135/128 小节可拆成一小节和 7 个 128 分格。
        ReadOnlySpan<int> prefixes = [1, 2, 4, 8, 16];
        foreach (int division in prefixes)
        {
            double step = measure / division;
            double count = Math.Floor(ms / step);
            if (count is < 1 or >= 128 || Match(ms - count * step) is not { } tail) continue;
            double total = count + tail.Count;
            if (total > 128 || best is { } old && total >= old.Count + old.TailCount) continue;
            best = new(division.ToString(CultureInfo.InvariantCulture), (int)count, tail.Division, tail.Count);
        }
        return best ?? new(fallback, 1);
    }

    // 一条秒数指令可跨越多个 BPM。逐格看实际生效的 BPM，注释里的逗号和指令不参与转换。
    public static string StandardizeGaps(string source)
    {
        if (!source.Contains("{#", StringComparison.Ordinal)) return source;
        var chart = new Codec().Parse(source);
        if (chart.Errors.Count != 0) return source;
        // 各流拥有独立分拍。跳过嵌入的完整命令、标记和独立流，避免重排它们内部的逗号。
        if (chart.Alpha != null && chart.Cells.Any(c => c.Comma >= source.Length)) return source;
        string masked = comment.Replace(source, m => new string(' ', m.Length));
        // 拍号、特效命令和叠加流可以放在分拍之前。只在查找分拍时跳过它们，写回时保留原文。
        if (chart.Alpha is { Tokens.Count: > 0 } alpha)
        {
            var lookup = masked.ToCharArray();
            foreach (var token in alpha.Tokens)
                lookup.AsSpan(token.Position, token.Raw.Length).Fill(' ');
            masked = new string(lookup);
        }
        var output = new StringBuilder(source.Length);
        int cursor = 0, tempo = 0;
        double bpm = 120;
        string previous = "";
        int extraCells = Math.Max(0, 60000 - chart.Cells.Count);

        // 只读取逗号后的指令，不触碰注释、Hold 或 Slide 内的秒数。没有逗号的相邻指令只取最后生效的一条。
        void CopyWithoutGrid(int end)
        {
            int copy = cursor;
            for (int i = cursor; i < end;)
            {
                if (masked.AsSpan(i, end - i).StartsWith("|*", StringComparison.Ordinal))
                {
                    int close = masked.IndexOf("*|", i + 2, end - i - 2, StringComparison.Ordinal);
                    if (close < 0) break;
                    i = close + 2;
                    continue;
                }
                var token = head.Match(masked, i);
                if (!token.Success) break;
                if (token.Groups["d"].Success)
                {
                    output.Append(source, copy, i - copy);
                    copy = i + token.Length;
                }
                i += token.Length;
            }
            output.Append(source, copy, end - copy);
        }

        foreach (var cell in chart.Cells)
        {
            while (tempo < chart.Tempos.Count && chart.Tempos[tempo].Position <= cell.Position)
                bpm = chart.Tempos[tempo++].Bpm;
            int comma = cell.Comma;
            bool seconds = cell.Division.StartsWith('#');
            if (seconds || masked.AsSpan(cursor, cell.Position - cursor).Contains("{#", StringComparison.Ordinal))
            {
                var gap = seconds ? BeatGap(cell.Step, bpm, cell.Division) : new BeatGrid(cell.Division, 1);
                int added = gap.Count + gap.TailCount - 1;
                if (added > extraCells) gap = new(cell.Division, 1);
                else extraCells -= added;
                CopyWithoutGrid(cell.Position);
                if (gap.Division != previous) output.Append(gap.Grid);
                output.Append(source, cell.Position, comma - cell.Position).Append(gap.Commas);
                previous = gap.EndDivision;
            }
            else
            {
                output.Append(source, cursor, comma + 1 - cursor);
                previous = cell.Division;
            }
            cursor = comma + 1;
        }
        // E 前没有下一格，恢复旧拍格的指令不会再生效。
        if (masked.AsSpan(cursor).Contains("{#", StringComparison.Ordinal)) CopyWithoutGrid(source.Length);
        else output.Append(source, cursor, source.Length - cursor);
        string result = output.ToString();
        if (result == source) return source;

        // 限制整谱累积误差，同时检查变速点、物件与末尾空拍。
        var after = new Codec().Parse(result);
        static bool Same(double a, double b) => Math.Abs(a - b) < .0001;
        static double End(Chart c) => c.Cells.LastOrDefault() is { } last ? last.Time + last.Step : 0;
        if (chart.Alpha != null && (after.Alpha == null ||
            chart.Alpha.Tokens.Count != after.Alpha.Tokens.Count ||
            chart.Alpha.Tokens.Zip(after.Alpha.Tokens).Any(p => p.First.Raw != p.Second.Raw ||
                p.First.Stream != p.Second.Stream || !Same(p.First.Time, p.Second.Time)))) return source;
        if (after.Errors.Count != 0 || !Same(End(chart), End(after)) ||
            chart.Notes.Count != after.Notes.Count || chart.Tempos.Count != after.Tempos.Count ||
            chart.Tempos.Zip(after.Tempos).Any(p => p.First.Bpm != p.Second.Bpm || !Same(p.First.Time, p.Second.Time)) ||
            chart.Notes.Zip(after.Notes).Any(p => p.First.Raw != p.Second.Raw || p.First.Speed != p.Second.Speed ||
                !Same(p.First.Time, p.Second.Time) || !Same(p.First.End, p.Second.End)))
            return source;
        return result;
    }
}
