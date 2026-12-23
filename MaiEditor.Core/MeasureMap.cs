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

    // 与 At 使用同一组变速、拍号边界。小节与拍从 1 开始，末拍可以带小数。
    public double TimeAt(long number, double beat)
    {
        int lo = 0, hi = sections.Count;
        while (lo + 1 < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (sections[mid].Number <= number) lo = mid;
            else hi = mid;
        }
        var section = sections[lo];
        if (number < 1 || number > 10000000 || !double.IsFinite(beat) || beat < 1 || beat >= section.Meter.Numerator + 1)
            throw new FormatException("小节或拍点超出范围");
        double time = section.Start + (number - section.Number) * section.Length + (beat - 1) * section.Unit;
        if (hi < sections.Count && time >= sections[hi].Start - .00001)
            throw new FormatException("当前小节已被变速或拍号变化截断");
        return time;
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
