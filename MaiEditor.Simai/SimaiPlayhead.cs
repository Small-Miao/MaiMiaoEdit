namespace MaiEditor;

// 行列基于编辑控件的 UTF-16 坐标。默认值表示当前没有可显示的格。
public readonly record struct SimaiHighlight(int Row, int Column, int Length);

public sealed class SimaiPlayhead(Chart chart)
{
    Chart? overlay;

    // 文本是按原文排序的，叠加流和主谱的时间顺序却可能相反。移动光标不改变试听流。
    (double Time, int Stream)? Position(int position)
    {
        if (position < 0) return null;
        int stream = 0;
        var alpha = chart.Alpha;
        if (alpha?.Streams is { Length: > 0 } markers)
        {
            int a = 0, b = markers.Length;
            while (a < b)
            {
                int mid = (a + b) / 2;
                if (markers[mid].Position <= position) a = mid + 1;
                else b = mid;
            }
            if (a > 0)
            {
                var marker = markers[a - 1];
                if (position < marker.End || position == marker.End && !marker.Raw.EndsWith("*@", StringComparison.Ordinal))
                    stream = marker.Stream;
            }
        }

        // 光标停在逗号前仍是本格，越过后立即指向下一拍，包括空格、换行和指令前缀。
        var cells = stream == 0 ? chart.Cells : alpha!.OverlayCells;
        int lo = 0, hi = cells.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (cells[mid].Comma < position) lo = mid + 1;
            else hi = mid;
        }
        if (lo < cells.Count && cells[lo].Stream == stream) return (cells[lo].Time, stream);
        if (alpha != null && alpha.Continuations.TryGetValue(stream, out var next)) return (next.Time, stream);
        if (lo > 0 && cells[lo - 1].Stream == stream)
        {
            var last = cells[lo - 1];
            return (last.Time + last.Step, stream);
        }
        return chart.Tempos.Count == 0 ? null : (chart.Tempos[0].Time, stream);
    }

    public double? CaretTime(int position) => Position(position)?.Time;

    // 只有显式定位或试听才切换播放高亮所在流，并查找需要选中的物件。
    public (double Time, int Stream, Note? Note)? Locate(int position)
    {
        if (chart.Errors.Count != 0 || Position(position) is not { } target) return null;
        var (time, stream) = target;
        overlay = stream == 0 ? null : AlphaEditing.Stream(chart, stream);
        var note = chart.Notes.Where(n => n.Stream == stream && n.Position <= position && Math.Abs(n.Time - time) < .00001)
            .MaxBy(n => n.Position);
        return (time, stream, note);
    }

    static Cell? Current(Chart map, double time)
    {
        int index = map.CellAt(time);
        if (index < 0) return null;
        var cell = map.Cells[index];
        // 中间格以解析器累加的下一格起点为准，避免小数 BPM 在边界处闪烁。
        return index == map.Cells.Count - 1 && time >= cell.Time + cell.Step ? null : cell;
    }

    public SimaiHighlight At(double time, string body, int[] lineStarts)
    {
        if (chart.Errors.Count != 0 || lineStarts.Length == 0 || !double.IsFinite(time)) return default;
        var cell = overlay == null ? null : Current(overlay, time);
        cell ??= Current(chart, time);
        if (cell == null) return default;

        // 空拍只标解析器确定的逗号，注释和 Alpha 指令内的逗号不参与计时。
        int start = cell.Length == 0 ? cell.Comma : cell.Position;
        if ((uint)start >= body.Length || cell.Length == 0 && body[start] is not (',' or '，')) return default;
        int row = Array.BinarySearch(lineStarts, start);
        if (row < 0) row = ~row - 1;
        if (row < 0) return default;
        int end = row + 1 < lineStarts.Length ? lineStarts[row + 1] - 1 : body.Length;
        if (end > body.Length) return default;
        if (end > start && body[end - 1] == '\r') end--;
        int length = Math.Min(end - start, Math.Max(1, cell.Length));
        return length > 0 ? new(row, start - lineStarts[row], length) : default;
    }
}
