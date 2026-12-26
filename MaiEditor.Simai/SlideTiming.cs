using System.Text.RegularExpressions;
using static MaiEditor.Chart;
namespace MaiEditor;

public static class SlideTiming
{
    public static string Span(double duration, double beat, int divisor)
    {
        var count = Math.Round(duration / beat * divisor);
        if (count >= 1 && Math.Abs(count * beat / divisor - duration) < .00001)
            return $"{4 * divisor}:{Number(count)}";
        return "#" + Number(duration / 1000);
    }

    // 共用时长只有末尾一个括号。逐段计时也只改变最后一段。
    public static double SnapTail(Slide slide, double delta, double beat, int divisor)
    {
        double step = beat / divisor;
        double length = slide.Parts[^1].Duration + delta;
        return Math.Max(1, Math.Round(length / step, MidpointRounding.AwayFromZero)) * step;
    }

    public static string ResizeTail(Note note, int branch, double delta, double beat, int divisor)
    {
        var slide = note.Slides[branch];
        double original = slide.Parts[^1].Duration;
        double duration = SnapTail(slide, delta, beat, divisor);
        if (delta == 0 || Math.Abs(duration - original) < .00001)
            return note.Raw;
        return Change(note, branch, slide.Parts.Count - 1, slide.Delay, duration, beat, divisor, true, slide.Break);
    }

    public static double SnapDelay(Slide slide, double delta, double beat, int divisor)
    {
        double step = beat / divisor;
        return Math.Max(0, Math.Round((slide.Delay + delta) / step, MidpointRounding.AwayFromZero)) * step;
    }

    // 只改首个时值的等待前缀。保留独立 BPM、拍值和绝对秒数。
    public static string SetDelay(Note note, int branch, double delay, double beat)
    {
        if (delay < 0 || !double.IsFinite(delay))
            throw new FormatException(Ui.Tr("等待时间无效"));
        if (Math.Abs(note.Slides[branch].Delay - delay) < .00001)
            return note.Raw;
        var paths = note.Raw.Split('*');
        var path = paths[branch];
        var timing = AlphaNodes.Read(path).FirstOrDefault(p => p.Kind == AlphaPart.Duration);
        if (timing.Value == null) throw new FormatException(Ui.Tr("未找到轨迹时长"));
        int start = timing.Start, end = timing.End;
        var duration = path[start..end].Split("##")[^1].TrimStart('#');
        string prefix = Number(delay / 1000) + "##";
        if (Math.Abs(delay - beat) < .00001 && !duration.Contains('#'))
            prefix = duration.Contains(':') ? "" : "#";
        paths[branch] = path[..start] + prefix + duration + path[end..];
        return string.Join("*", paths);
    }

    public static string Change(Note note, int branch, int section, double delay, double duration, double beat, int divisor, bool byBeat, bool br)
    {
        if (delay < 0 || duration <= 0 || !double.IsFinite(delay + duration))
            throw new FormatException(Ui.Tr("等待不能为负，滑动时长必须大于零"));
        var paths = note.Raw.Split('*');
        var slide = note.Slides[branch];
        if (slide.Shared)
            section = 0;
        int index = 0;
        // 第一组时值负责整条分支的等待。更改后续段时保留其他段的原始写法。
        var path = Regex.Replace(paths[branch], @"(?<!~)\[([^\]]+)\]", m =>
        {
            int i = index++;
            bool adjustDelay = i == 0 && Math.Abs(delay - slide.Delay) > .00001;
            string value = m.Groups[1].Value;
            if (i == section)
            {
                if (byBeat)
                    value = Span(duration, beat, divisor);
                else
                    value = "#" + Number(duration / 1000);
            }
            else if (adjustDelay)
                value = value.Split("##")[^1];
            else
                return m.Value;
            if (i == 0 && !adjustDelay && byBeat && i == section && m.Groups[1].Value.Contains("##"))
                value = m.Groups[1].Value.Split("##")[0] + "##" + value.TrimStart('#');
            else if (i == 0 && (Math.Abs(delay - beat) > .00001 || value.IndexOf('#') > 0))
                value = Number(delay / 1000) + "##" + value.TrimStart('#');
            return "[" + value + "]";
        });
        if (br != slide.Break && !Codec.Extended(note.Raw))
            path = br ? path + "b" : Regex.Replace(path, @"(?<=[1-8\]m])b+(?=m*(?:\[|$))", "");
        paths[branch] = path;
        var result = string.Join("*", paths);
        if (br != slide.Break && Codec.Extended(note.Raw)) result = AlphaNodes.PathFlag(result, branch, 'b', br);
        Codec.ParseNote(result, 0, note.Time, beat);
        return result;
    }
}
