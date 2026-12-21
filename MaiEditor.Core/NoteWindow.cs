namespace MaiEditor;

// 每次换谱或修改流速重建。按源顺序分块，长按、反向 HS 和滑轨都可能跨过许多后续物件。
// 逐块检查区间使任意方向的跳转都不依赖上一帧，也不改变同拍绘制和命中次序。
public sealed class NoteWindow
{
    const int blockSize = 64;
    readonly record struct Interval(double Start, double End);
    readonly List<Note> notes;
    readonly Interval[] ranges, blocks;
    readonly Note[] visible;
    int count;
    double lastTime = double.NaN, lastTail;

    public NoteWindow(List<Note> source, Func<Note, double> appearance)
    {
        notes = source;
        ranges = new Interval[notes.Count];
        visible = new Note[notes.Count];
        blocks = new Interval[(notes.Count + blockSize - 1) / blockSize];
        // 同押线还需要当前音符的前一个同拍音符，即使二者使用了不同的流速。
        double next = double.PositiveInfinity;
        for (int i = notes.Count - 1; i >= 0; i--)
        {
            var n = notes[i];
            double start = appearance(n);
            if (i + 1 < notes.Count && Math.Abs(notes[i + 1].Time - n.Time) < .0001)
                start = Math.Min(start, next);
            ranges[i] = new(start, n.End);
            next = start;
        }
        for (int i = 0; i < blocks.Length; i++)
        {
            double first = double.PositiveInfinity, last = double.NegativeInfinity;
            int end = Math.Min((i + 1) * blockSize, notes.Count);
            for (int j = i * blockSize; j < end; j++)
            {
                first = Math.Min(first, ranges[j].Start);
                last = Math.Max(last, ranges[j].End);
            }
            blocks[i] = new(first, last);
        }
    }

    // 返回的片段只在下一次查询前有效。
    public ReadOnlySpan<Note> At(double now, double tail)
    {
        if (now == lastTime && tail == lastTail) return visible.AsSpan(0, count);
        lastTime = now;
        lastTail = tail;
        count = 0;
        double from = now - tail;
        for (int i = 0; i < blocks.Length; i++)
        {
            if (blocks[i].Start > now || blocks[i].End < from) continue;
            int end = Math.Min((i + 1) * blockSize, ranges.Length);
            for (int j = i * blockSize; j < end; j++)
                if (ranges[j].Start <= now && ranges[j].End >= from)
                    visible[count++] = notes[j];
        }
        return visible.AsSpan(0, count);
    }
}
