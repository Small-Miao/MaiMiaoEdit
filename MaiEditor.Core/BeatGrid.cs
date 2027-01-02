namespace MaiEditor;

public readonly record struct BeatMark(double Time, bool Whole, bool Downbeat, BeatStyle Style);

public readonly record struct BeatMeter(double Origin, int Numerator, int Denominator)
{
    public double Unit(double beat) => beat * 4 / Denominator;

    public bool Downbeat(double time, double beat)
    {
        double length = Unit(beat) * Numerator;
        return Math.Abs(Math.IEEERemainder(time - Origin, length)) < .00001;
    }
}

public static class BeatGrid
{
    // Fractional beats can land a few ulps before the next marker. Emit that tick only once.
    public static double SegmentEnd(Chart map, int index, double end) =>
        index + 1 < map.Tempos.Count ? Math.Min(end, map.Tempos[index + 1].Time - .00001) : end;

    public static double Snap(Chart map, double time, int divisor)
    {
        var tick = map.At(time).Snap(time, divisor);
        int next = map.TempoAfter(time + .00001);
        if (next == map.Tempos.Count) return tick;
        double boundary = map.Tempos[next].Time;
        return tick >= boundary || boundary - time < Math.Abs(tick - time) ? boundary : tick;
    }

    public static double Step(Chart map, double time, int divisor, int direction)
    {
        double probe = time + direction * .00001;
        int next = map.TempoAfter(probe);
        var tempo = next == 0 ? map.At(probe) : map.Tempos[next - 1];
        double step = tempo.Beat / divisor;
        double index = (probe - tempo.Time) / step;
        double tick = tempo.Time + (direction > 0 ? Math.Ceiling(index) : Math.Floor(index)) * step;
        return direction > 0 && next < map.Tempos.Count ? Math.Min(tick, map.Tempos[next].Time) : tick;
    }

    public static AlphaToken? MeterEvent(Chart map, double time)
    {
        if (map.Alpha?.Meters is not { Length: > 0 } entries) return null;
        int lo = 0, hi = entries.Length;
        while (lo < hi)
        {
            int m = lo + (hi - lo) / 2;
            if (entries[m].Time <= time + .00001) lo = m + 1;
            else hi = m;
        }
        return lo == 0 ? null : entries[lo - 1];
    }

    public static BeatMeter MeterAt(Chart map, Tempo tempo, double time, int fallback)
    {
        if (MeterEvent(map, time) is not { } mark) return new(tempo.Time, fallback, 4);
        return new(Math.Max(mark.Time, tempo.Time), mark.Directive.numerator, mark.Directive.denominator);
    }

    public static IEnumerable<BeatMark> Between(Chart chart, double start, double end, int divisor, int meter)
    {
        for (int i = Math.Max(0, chart.TempoAfter(start) - 1); i < chart.Tempos.Count; i++)
        {
            var p = chart.Tempos[i];
            if (p.Time >= end)
                yield break;
            double limit = SegmentEnd(chart, i, end);
            if (limit <= start)
                continue;
            double step = p.Beat / divisor;
            // 在极高细分下保留整拍，避免节奏线完全重合。
            int stride = 1;
            while (step * stride < 10 && stride < divisor)
                stride = divisor % (stride * 2) == 0 ? stride * 2 : divisor;
            if (p.Beat < 12)
                continue;
            long first = (long)Math.Max(0, Math.Ceiling((start - p.Time) / step / stride)) * stride;
            for (long j = first; p.Time + j * step < limit; j += stride)
            {
                double time = p.Time + j * step;
                bool accent = MeterAt(chart, p, time, meter).Downbeat(time, p.Beat);
                yield return new(time, accent || j % divisor == 0, accent, BeatStyle.At(j, divisor, accent));
            }
        }
    }
}
