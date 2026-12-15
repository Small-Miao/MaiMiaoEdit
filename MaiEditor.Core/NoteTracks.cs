namespace MaiEditor;

// 与 MajdataEdit 的 DrawWave 一致，按起始键分轨，中心触摸归到第 8 轨。
public static class NoteTracks
{
    public readonly record struct Entry(Note Note, double End, float Y, float RowHeight);

    // 同拍同轨的分行只依赖谱面内容，滚动和缩放时无需按可见时间重新配对。
    public static Entry[] Layout(IEnumerable<Note> notes)
    {
        var result = new List<Entry>();
        foreach (var group in notes.OrderBy(n => n.Time).GroupBy(n => (n.Time, Lane: Lane(n))))
        {
            float height = LaneHeight / (float)group.Count();
            float top = Centre(group.Key.Lane) - LaneHeight / 2f;
            int slot = 0;
            foreach (var note in group)
                result.Add(new(note, note.End, top + (slot++ + .5f) * height, height));
        }
        return result.ToArray();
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
