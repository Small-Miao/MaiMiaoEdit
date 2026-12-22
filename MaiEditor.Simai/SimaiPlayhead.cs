namespace MaiEditor;

// 行列基于编辑控件的 UTF-16 坐标。默认值表示当前没有可显示的格。
public readonly record struct SimaiHighlight(int Row, int Column, int Length);

public sealed class SimaiPlayhead(Chart chart)
{
    Chart? overlay;

    // 仅在用户点击或从光标试听时按原文查找。叠加流可以比其后的正文更晚播放。
    public (double Time, int Stream, Note? Note)? Locate(int position)
    {
        if (chart.Errors.Count != 0) return null;
        var marker = chart.Alpha?.Streams.FirstOrDefault(t => t.Position <= position && position < t.End);
        int stream = marker?.Stream ?? 0;
        overlay = stream == 0 ? null : AlphaEditing.Stream(chart, stream);
        var cells = (overlay ?? chart).Cells;
        var cell = cells.LastOrDefault(c => c.Position <= position);
        var token = chart.Alpha?.Tokens.Where(t => t.Stream == stream && t.Position <= position).MaxBy(t => t.Position);
        var note = chart.Notes.Where(n => n.Stream == stream && n.Position <= position).MaxBy(n => n.Position);
        if (token != null && token.Position > (note?.Position ?? -1) && token.Position > (cell?.Position ?? -1))
            return (token.Time, stream, null);
        if (cell != null && cell.Position > (note?.Position ?? -1))
            return (cell.Time, stream, null);
        return note == null ? null : (note.Time, stream, note);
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
