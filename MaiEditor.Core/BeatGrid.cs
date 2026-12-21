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
            double limit = i + 1 == chart.Tempos.Count ? end : Math.Min(end, chart.Tempos[i + 1].Time);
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
