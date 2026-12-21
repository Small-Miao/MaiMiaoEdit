namespace MaiEditor;

public enum BeatDisplay
{
    Adaptive, FollowSpeed, Off
}

public static class BeatPreview
{
    // 约提前一拍半，极快或极慢的乐曲仍有稳定的观察时间。
    public static double Travel(Tempo tempo, double speed, BeatDisplay mode) =>
        mode == BeatDisplay.FollowSpeed ? 4800 / PreviewSpeed.Units(speed) : Math.Clamp(tempo.Beat * 1.5, 620, 1150);

    public static int VisibleDivision(double beat, int divisor, double travel)
    {
        double spacing = Math.Max(125, travel / 6);
        for (int d = Math.Min(divisor, 16); d >= 2; d--)
            if (divisor % d == 0 && beat / d >= spacing)
                return d;
        return 1;
    }

    // 将各 BPM 区间内的位移相加，控制点经过播放头时不改变已出现的圆环半径。
    public static double Remaining(Chart chart, double now, double hit, double travel, BeatDisplay mode)
    {
        if (mode != BeatDisplay.Adaptive)
            return (hit - now) / travel;
        double distance = 0;
        for (int i = chart.TempoAfter(now); i < chart.Tempos.Count; i++)
        {
            var point = chart.Tempos[i];
            if (point.Time <= now)
                continue;
            if (point.Time >= hit)
                break;
            distance += (point.Time - now) / travel;
            now = point.Time;
            travel = Travel(point, 1, mode);
        }
        return distance + (hit - now) / travel;
    }

    public static IEnumerable<BeatMark> Visible(Chart chart, double now, double travel, int divisor, int meter, BeatDisplay mode)
    {
        if (mode == BeatDisplay.Off)
            yield break;
        if (mode == BeatDisplay.FollowSpeed)
        {
            foreach (var mark in BeatGrid.Between(chart, now, now + travel, divisor, meter))
                yield return mark;
            yield break;
        }

        // 在变速点两侧独立计算细分。过近时优先保留小节首拍，其次保留整拍。
        BeatMark? previous = null;
        double previousDistance = 0;
        foreach (var mark in BeatGrid.Between(chart, now, now + 1150, divisor, meter))
        {
            var tempo = chart.At(mark.Time);
            int visible = VisibleDivision(tempo.Beat, divisor, Travel(tempo, 1, mode));
            double index = (mark.Time - tempo.Time) / tempo.Beat * visible;
            if (Math.Abs(index - Math.Round(index)) > .00001)
                continue;
            double distance = Remaining(chart, now, mark.Time, travel, mode);
            if (distance >= 1)
                break;
            if (previous is { } last)
            {
                if (distance - previousDistance < 1d / 6 - .000001)
                {
                    if (!mark.Downbeat && (!mark.Whole || last.Whole))
                        continue;
                }
                else
                    yield return last;
            }
            previous = mark;
            previousDistance = distance;
        }
        if (previous is { } final)
            yield return final;
    }
}
