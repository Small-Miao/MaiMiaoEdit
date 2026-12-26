using System.Text;

namespace MaiEditor;

// 只重排解析器确认的格尾与下一格之间的空白。歌词、贴图名和注释内的标点不是分格符。
public static class SimaiFormatter
{
    public static string ByMeasure(string source, int fallback = 4, string? newline = null)
    {
        if (source.Length == 0) return source;
        var map = new Codec().Parse(source);
        if (map.Errors.Count > 0) return source;
        newline ??= source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var edits = new List<Patch>();
        FormatStream(map);
        if (map.Alpha is { } alpha)
            foreach (var stream in alpha.Streams)
                // 单行 @{…} 以行末结束，在内部插入换行会把后半段移入主谱。
                if (stream.Raw.StartsWith("@*", StringComparison.Ordinal))
                    FormatStream(AlphaEditing.Stream(map, stream.Stream));
        if (edits.Count == 0) return source;
        edits.Sort((a, b) => a.Start.CompareTo(b.Start));
        var result = new StringBuilder(source.Length);
        int cursor = 0;
        foreach (var edit in edits)
        {
            result.Append(source, cursor, edit.Start - cursor).Append(edit.Text);
            cursor = edit.Start + edit.Count;
        }
        return result.Append(source, cursor, source.Length - cursor).ToString();

        void FormatStream(Chart stream)
        {
            var cells = stream.Cells;
            if (cells.Count < 2) return;
            // 先有格、后声明第一条 BPM 时，前面的格沿用解析器默认的 120 BPM。
            var initial = new Tempo(cells[0].Time, 120, 0, 0);
            double lastStart = double.NegativeInfinity;
            for (int i = 0; i < cells.Count; i++)
            {
                double time = cells[i].Time;
                var tempo = time < stream.Tempos[0].Time - .00001 ? initial : stream.At(time);
                var meter = BeatGrid.MeterAt(stream, tempo, time, Math.Clamp(fallback, 1, 64));
                double length = meter.Unit(tempo.Beat) * meter.Numerator;
                double start = meter.Origin + Math.Floor((time - meter.Origin + .00001) / length) * length;
                bool next = start > lastStart + .00001;
                lastStart = start;
                if (i == 0) continue;
                int pos = cells[i - 1].Comma + 1;
                int end = pos;
                while (end < source.Length && char.IsWhiteSpace(source[end])) end++;
                if (end >= source.Length || source[end] is '@' or '&' or '|') continue;
                var gap = source.AsSpan(pos, end - pos);
                if (next)
                {
                    if (!gap.SequenceEqual(newline)) edits.Add(new(pos, gap.Length, newline));
                }
                else if (gap.IndexOfAny('\r', '\n') >= 0)
                    edits.Add(new(pos, gap.Length, ""));
            }
        }
    }

    // 按非空白字符的顺序映射光标，选区终点紧贴原来的最后一个字符。
    public static int Position(string before, string after, int offset, bool atEnd = false)
    {
        if (offset <= 0 || before == after) return Math.Clamp(offset, 0, after.Length);
        if (offset >= before.Length) return after.Length;
        int to = 0;
        for (int i = 0; i < offset; i++)
        {
            if (char.IsWhiteSpace(before[i])) continue;
            while (to < after.Length && char.IsWhiteSpace(after[to])) to++;
            if (to == after.Length) return to;
            to++;
        }
        if (!atEnd && !char.IsWhiteSpace(before[offset]))
            while (to < after.Length && char.IsWhiteSpace(after[to])) to++;
        return to;
    }
}
