namespace MaiEditor;

public readonly record struct MeasurePosition(long Number, int Beat, BeatMeter Meter, double Start, double End);

// 时间轴以变速点和拍号事件重新起拍。在这些边界累计小节，播放中只需二分查找。
public sealed class MeasureMap
{
    readonly record struct Section(double Start, long Number, BeatMeter Meter, double Unit)
    {
        public double Length => Meter.Numerator * Unit;
    }

    readonly List<Section> sections = [];
    public Chart Map { get; }
    public int Fallback { get; }

    public MeasureMap(Chart map, int fallback)
    {
        Map = map;
        Fallback = fallback;
        var first = map.At(double.NegativeInfinity);
        var events = map.Alpha?.Meters ?? [];
        var starts = map.Tempos.Select(t => t.Time).Append(first.Time)
            .Concat(events.Select(e => e.Time).Where(t => t >= first.Time)).Distinct().Order();
        foreach (double time in starts)
        {
            var tempo = map.At(time);
            var meter = BeatGrid.MeterAt(map, tempo, time, fallback);
            long number = 1;
            if (sections.Count > 0)
            {
                var last = sections[^1];
                number = last.Number + (long)Math.Ceiling((time - last.Start - .00001) / last.Length);
            }
            sections.Add(new(time, number, meter, meter.Unit(tempo.Beat)));
        }
    }

    public MeasurePosition At(double time)
    {
        int lo = 0, hi = sections.Count;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (sections[mid].Start <= time + .00001) lo = mid;
            else hi = mid;
        }
        var section = sections[lo];
        var beats = (long)Math.Floor(Math.Max(0, time - section.Start + .00001) / section.Unit);
        long index = beats / section.Meter.Numerator;
        double start = section.Start + index * section.Length;
        double end = start + section.Length;
        if (hi < sections.Count) end = Math.Min(end, sections[hi].Start);
        return new(section.Number + index, (int)(beats % section.Meter.Numerator) + 1, section.Meter, start, end);
    }
}
