namespace MaiEditor;

public static class PreviewSpeed
{
    // 对齐 MajdataView 接收的编辑器流速与圆盘世界坐标的换算。
    public static double Units(double rate) => 107.25 / (71.4184491 * Math.Pow(rate + .9975, -.985558604));
    public static double Lead(double speed, bool touch) =>
        touch ? 3209.385682 * Math.Pow(speed, -.9549621752) : 6075 / speed;
}

public readonly record struct Cue(double Time, string Name, double Until = 0);

public static class SoundSchedule
{
    public const string Riser = "touchHold_riser";

    public static List<Cue> Build(Chart chart, int clocks = 0)
    {
        var cues = new List<Cue>();
        for (int i = 0; i < Math.Clamp(clocks, 0, 1024); i++)
            cues.Add(new(i * chart.At(0).Beat, "clock"));

        foreach (var note in chart.Notes)
        {
            double head = note.Time, tail = head + note.Hold;
            bool special = note.Flags.Contains('b'), ex = note.Flags.Contains('x');
            if (note.PlayableHead)
            {
                cues.Add(new(head, "answer"));
                if (note.Touch)
                {
                    cues.Add(new(head, "touch"));
                    if (special)
                    {
                        cues.Add(new(head, "break"));
                        cues.Add(new(head, "judge_break"));
                    }
                    if (ex) cues.Add(new(head, "judge_ex"));
                    if (note.Hold > 0)
                        cues.Add(new(head, Riser, tail));
                    if (note.Flags.Contains('f'))
                        cues.Add(new(tail, "hanabi"));
                }
                else
                {
                    if (special)
                    {
                        cues.Add(new(head, "break"));
                        cues.Add(new(head, "judge_break"));
                    }
                    if (ex)
                        cues.Add(new(head, "judge_ex"));
                    if (!special && !ex)
                        cues.Add(new(head, "judge"));
                }
                if (note.Hold > 0)
                {
                    cues.Add(new(tail, "answer"));
                    if (!note.Touch && !special && !ex)
                        cues.Add(new(tail, "judge"));
                }
            }
            foreach (var slide in note.Slides)
            {
                if (slide.Mine || slide.VisualOnly)
                    continue;
                double start = head + slide.Delay, end = start + slide.Duration;
                cues.Add(new(start, slide.Break ? "break_slide_start" : "slide"));
                if (!slide.Break)
                    continue;
                cues.Add(new(end, "break_slide"));
                cues.Add(new(end, "judge_break_slide"));
            }
        }

        // 同一毫秒内的同类音效只触发一次，同时长押保留最晚的结束点。
        cues.Sort((a, b) => a.Time.CompareTo(b.Time));
        var result = new List<Cue>();
        var latest = new Dictionary<string, int>();
        foreach (var cue in cues)
        {
            if (latest.TryGetValue(cue.Name, out int i) && cue.Time - result[i].Time < 1)
            {
                if (cue.Until > result[i].Until)
                    result[i] = result[i] with
                    {
                        Until = cue.Until
                    };
                continue;
            }
            latest[cue.Name] = result.Count;
            result.Add(cue);
        }
        return result;
    }
}
