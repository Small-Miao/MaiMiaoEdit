using System.Globalization;
using System.Text;

namespace MaiEditor;

public sealed partial class Codec
{
    // 常用二分、三连音及编辑器内可选的特殊细分，按能用最少空格表达的顺序尝试。
    static readonly int[] divisions = [1, 2, 3, 4, 6, 8, 12, 16, 20, 24, 28, 32, 36, 48, 64, 96, 128, 192];
    internal static (string division, int count) BeatGap(double ms, double bpm, string fallback)
    {
        foreach (int division in divisions)
        {
            double step = 240000 / bpm / division;
            double count = Math.Round(ms / step);
            if (count is >= 1 and <= 128 && Math.Abs(ms - step * count) <= .000001)
                return (division.ToString(CultureInfo.InvariantCulture), (int)count);
        }
        return (fallback, 1);
    }

    // 一条秒数指令可跨越多个 BPM。逐格看实际生效的 BPM，注释里的逗号和指令不参与转换。
    public static string StandardizeGaps(string source)
    {
        if (!source.Contains("{#", StringComparison.Ordinal)) return source;
        var chart = new Codec().Parse(source);
        if (chart.Errors.Count != 0) return source;
        string masked = comment.Replace(source, m => new string(' ', m.Length));
        var output = new StringBuilder(source.Length);
        int cursor = 0, tempo = 0;
        double bpm = 120;
        string previous = "";
        foreach (var cell in chart.Cells)
        {
            while (tempo < chart.Tempos.Count && chart.Tempos[tempo].Position <= cell.Position)
                bpm = chart.Tempos[tempo++].Bpm;
            int comma = masked.IndexOf(',', cell.Position + cell.Length);
            if (comma < 0) return source;
            var (division, count) = cell.Division.StartsWith('#')
                ? BeatGap(cell.Step, bpm, cell.Division)
                : (cell.Division, 1);
            if (cell.Division.StartsWith('#') || masked.AsSpan(cursor, cell.Position - cursor).Contains("{#", StringComparison.Ordinal))
            {
                int copy = cursor;
                for (int i = cursor; i < cell.Position;)
                {
                    var token = head.Match(masked, i);
                    if (!token.Success) return source;
                    if (token.Groups["d"].Success)
                    {
                        output.Append(source, copy, i - copy);
                        copy = i + token.Length;
                    }
                    i += token.Length;
                }
                output.Append(source, copy, cell.Position - copy);
                if (division != previous) output.Append('{').Append(division).Append('}');
            }
            else
                output.Append(source, cursor, cell.Position - cursor);
            output.Append(source, cell.Position, comma + 1 - cell.Position).Append(',', count - 1);
            previous = division;
            cursor = comma + 1;
        }
        output.Append(source, cursor, source.Length - cursor);
        string result = output.ToString();
        if (result == source) return source;

        // 限制整谱累积误差，同时检查变速点、物件与末尾空拍。
        var after = new Codec().Parse(result);
        static bool Same(double a, double b) => Math.Abs(a - b) < .0001;
        static double End(Chart c) => c.Cells.LastOrDefault() is { } last ? last.Time + last.Step : 0;
        if (after.Errors.Count != 0 || !Same(End(chart), End(after)) ||
            chart.Notes.Count != after.Notes.Count || chart.Tempos.Count != after.Tempos.Count ||
            chart.Tempos.Zip(after.Tempos).Any(p => p.First.Bpm != p.Second.Bpm || !Same(p.First.Time, p.Second.Time)) ||
            chart.Notes.Zip(after.Notes).Any(p => p.First.Raw != p.Second.Raw || p.First.Speed != p.Second.Speed ||
                !Same(p.First.Time, p.Second.Time) || !Same(p.First.End, p.Second.End)))
            return source;
        return result;
    }
}
