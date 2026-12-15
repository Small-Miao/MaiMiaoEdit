namespace MaiEditor;

public readonly record struct BeatMark(double Time, bool Whole, bool Downbeat, BeatStyle Style);

public static class BeatGrid
{
    public static IEnumerable<BeatMark> Between(Chart chart, double start, double end, int divisor, int meter)
    {
        for (int i = 0; i < chart.Tempos.Count; i++)
        {
            var p = chart.Tempos[i];
            double limit = i + 1 == chart.Tempos.Count ? end : Math.Min(end, chart.Tempos[i + 1].Time);
            if (limit <= start || p.Time >= end)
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
                yield return new(p.Time + j * step, j % divisor == 0, j % (divisor * meter) == 0, BeatStyle.At(j, divisor, meter));
        }
    }
}
