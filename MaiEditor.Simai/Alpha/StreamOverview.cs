namespace MaiEditor;

// 全曲概览的下半区。区间按物理像素左闭右开，点状事件和空流至少保留一个像素。
public readonly record struct StreamBand(int Stream, int Row, int Left, int Right);

public static class StreamOverview
{
    public const int MaxRows = 4;

    // 可见场景只带筛选后的事件，完整谱面保有各流末拍、长物件与过渡时长。
    public static List<StreamBand> Project(Chart map, AlphaToken[] visible, double duration, int width)
    {
        if (map.Alpha is not { } alpha || visible.Length == 0 || width < 1 || !(duration > 0)) return [];
        double[] ends = new double[alpha.Streams.Length + 1];
        Array.Fill(ends, double.NegativeInfinity);
        void Extend(int id, double ms)
        {
            if (id > 0 && id < ends.Length && ms > ends[id]) ends[id] = ms;
        }
        foreach (var (id, cell) in alpha.Continuations) Extend(id, cell.Time);
        foreach (var note in map.Notes) Extend(note.Stream, note.End);
        foreach (var token in alpha.Tokens) Extend(token.Stream, token.Time);
        foreach (var (change, id) in alpha.SceneStreams)
            Extend(id, 1000 * (change switch
            {
                MajdataEdit.DisplayChange x => x.time + x.duration,
                MajdataEdit.SubtitleChange x => x.time + Math.Max(0, x.duration),
                MajdataEdit.EffectChange x => x.time + Math.Max(x.duration, x.transition),
                MajdataEdit.MediaChange x => x.time + Math.Max(x.duration, x.transition),
                _ => 0
            }));
        foreach (var x in alpha.Scroll) Extend(x.streamIndex, (x.time + (x.transition?.duration ?? 0)) * 1000);
        foreach (var x in alpha.Speeds) Extend(x.streamIndex, (x.time + (x.transition?.duration ?? 0)) * 1000);
        foreach (var x in alpha.Spawns) Extend(x.streamIndex, (x.time + (x.transition?.duration ?? 0)) * 1000);
        foreach (var x in alpha.Destinations) Extend(x.streamIndex, (x.time + (x.transition?.duration ?? 0)) * 1000);
        foreach (var x in alpha.Sizes) Extend(x.streamIndex, (x.time + (x.transition?.duration ?? 0)) * 1000);
        foreach (var x in alpha.Opacities) Extend(x.streamIndex, (x.time + (x.transition?.duration ?? 0)) * 1000);
        foreach (var x in alpha.Angles) Extend(x.streamIndex, (x.time + (x.transition?.duration ?? 0)) * 1000);
        foreach (var x in alpha.Colors) Extend(x.streamIndex, (x.time + (x.transition?.duration ?? x.duration)) * 1000);
        foreach (var x in alpha.Bounces) Extend(x.streamIndex, (x.time + x.duration) * 1000);

        // 叠加流按主谱时间递增。优先复用已结束的行，超过四条同时出现时共用最后一行。
        Span<int> occupied = stackalloc int[MaxRows];
        occupied.Clear();
        var bands = new List<StreamBand>(visible.Length);
        foreach (var stream in visible)
        {
            if (stream.Stream <= 0 || stream.Stream >= ends.Length || stream.Time > duration) continue;
            double end = Math.Max(stream.Time, ends[stream.Stream]);
            if (end < 0) continue;
            int left = Math.Min(width - 1, (int)(Math.Max(0, stream.Time) / duration * width));
            int right = Math.Max(left + 1, (int)Math.Ceiling(Math.Min(end, duration) / duration * width));
            int row = 0;
            while (row < MaxRows - 1 && occupied[row] > left) row++;
            occupied[row] = Math.Max(occupied[row], right);
            bands.Add(new(stream.Stream, row, left, right));
        }
        return bands;
    }
}
