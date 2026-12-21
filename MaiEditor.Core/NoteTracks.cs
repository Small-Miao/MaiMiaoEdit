namespace MaiEditor;

// 与 MajdataEdit 的 DrawWave 一致，按起始键分轨，中心触摸归到第 8 轨。
public static class NoteTracks
{
    public readonly record struct Entry(Note Note, double End, float Y, float RowHeight);

    // 同拍同轨的分行只依赖谱面内容，滚动和缩放时无需按可见时间重新配对。
    public static Entry[] Layout(IEnumerable<Note> notes)
    {
        var source = notes as IReadOnlyList<Note> ?? notes.ToArray();
        for (int i = 1; i < source.Count; i++)
            if (source[i].Time < source[i - 1].Time)
            {
                source = source.OrderBy(n => n.Time).ToArray();
                break;
            }

        var result = new Entry[source.Count];
        Span<int> counts = stackalloc int[Count + 1];
        Span<int> starts = stackalloc int[Count + 1];
        Span<int> slots = stackalloc int[Count + 1];
        for (int first = 0; first < source.Count;)
        {
            var head = source[first];
            int end = first + 1;
            while (end < source.Count && source[end].Time == head.Time) end++;
            if (end == first + 1)
                result[first] = new(head, head.End, Y(head), LaneHeight);
            else
            {
                // 同拍各轨按首次出现的顺序输出，轨内保持原始顺序。
                counts.Clear();
                slots.Clear();
                for (int i = first; i < end; i++)
                    counts[Lane(source[i])]++;
                int next = first;
                for (int i = first; i < end; i++)
                {
                    var n = source[i];
                    int lane = Lane(n), slot = slots[lane]++;
                    if (slot == 0)
                    {
                        starts[lane] = next;
                        next += counts[lane];
                    }
                    float height = LaneHeight / (float)counts[lane];
                    float top = Centre(lane) - LaneHeight / 2f;
                    result[starts[lane] + slot] = new(n, n.End, top + (slot + .5f) * height, height);
                }
            }
            first = end;
        }
        return result;
    }

    public static double[] TimingChanges(Chart chart)
    {
        var changes = new List<double>();
        double? previous = null;
        foreach (var group in chart.Tempos.GroupBy(t => t.Time))
        {
            double bpm = group.Last().Bpm;
            if (previous.HasValue && bpm != previous.Value)
                changes.Add(group.Key);
            previous = bpm;
        }
        return changes.ToArray();
    }

    public const int Count = 8;
    public const int MenuHeight = 40;
    public const int RulerHeight = 16;
    public const int LaneHeight = 18;
    public const int Height = RulerHeight + LaneHeight * Count;
    public const int Top = MenuHeight + RulerHeight;
    public const int Bottom = MenuHeight + Height;
    public const int Gutter = 28;
    public static int Lane(Note note) => note.Zone == "C" ? Count : note.Lane;
    public static float Centre(int lane) => Top + (lane - .5f) * LaneHeight;
    public static int At(float y) => y < Top || y >= Bottom ? 0 : 1 + (int)((y - Top) / LaneHeight);
    public static float Y(Note note) => Centre(Lane(note));
}
