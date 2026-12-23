using System.Globalization;

namespace MaiEditor;

// 绝对拍按四分音符从 0 开始。小节坐标沿用编辑器的拍号与段落规则。
public sealed class ProjectClock
{
    readonly MeasureMap measures;
    readonly (double Ms, double Beat, double Step)[] sections;
    public double First => sections[0].Ms;
    public ProjectClock(Chart chart, double first = 0)
    {
        var timing = new Chart { Alpha = chart.Alpha };
        if (chart.Tempos.Count == 0 || chart.Tempos[0].Time > first + .00001)
            timing.Tempos.Add(new(first, 120, 0, 0));
        timing.Tempos.AddRange(chart.Tempos);
        measures = new(timing, 4);
        sections = new (double, double, double)[timing.Tempos.Count];
        double at = first, beat = 0, step = 500;
        for (int i = 0; i < sections.Length; i++)
        {
            var t = timing.Tempos[i];
            beat += (t.Time - at) / step;
            sections[i] = (at = t.Time, beat, step = t.Beat);
        }
    }
    int Before(double value, bool beat)
    {
        int lo = 0, hi = sections.Length;
        while (lo + 1 < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if ((beat ? sections[mid].Beat : sections[mid].Ms) <= value + 1e-8) lo = mid;
            else hi = mid;
        }
        return lo;
    }
    public double Beat(double time)
    {
        var s = sections[Before(time, false)];
        return s.Beat + (time - s.Ms) / s.Step;
    }
    public double Time(double beat)
    {
        var s = sections[Before(beat, true)];
        return s.Ms + (beat - s.Beat) * s.Step;
    }
    public double Bpm(double time) => 60000 / sections[Before(time, false)].Step;
    public double Parse(string coordinate)
    {
        var text = coordinate.Trim();
        if (text.EndsWith('b') && double.TryParse(text[..^1], NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out double beat) && beat is >= 0 and <= 10000000)
            return Time(beat);
        if (text.Split(':') is [string m, string b] && long.TryParse(m, out long number) &&
            double.TryParse(b, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double part))
            return measures.TimeAt(number, part);
        throw new FormatException("位置应写作 小节:拍 或绝对拍数加 b");
    }
    public string Meter(double time)
    {
        var meter = measures.At(time).Meter;
        return $"{meter.Numerator}/{meter.Denominator}";
    }
    public string Place(double ms)
    {
        double beat = Math.Max(0,Beat(ms));
        // 反编译常见分拍时去掉浮点尾数。与贴图对齐使用同一精度，不能让相邻层跨过同拍边界。
        double shortBeat = Math.Round(beat,8);
        if (Math.Round(Time(shortBeat),7) == Math.Round(ms,7)) beat = shortBeat;
        return Chart.Number(beat) + "b";
    }
}
