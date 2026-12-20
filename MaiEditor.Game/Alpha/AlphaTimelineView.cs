using MajdataCore;

namespace MaiEditor;

public partial class Studio
{
    double alphaStopAt = -1;

    void PlayAlphaClip()
    {
        if (chart.Alpha is not { ClipStart: double from, ClipEnd: double to } || to <= from)
            throw new FormatException("请先设置有效的 @start 和 @end");
        if (Playing) Toggle();
        Seek(from + cfg.GlobalOffset);
        alphaStopAt = Math.Min(to + cfg.GlobalOffset, Duration - 1);
        Toggle();
    }

    // 按语法表固定顺序分配色相。相邻事件尽量分开，时间、文档顺序和进程随机种子均不影响颜色。
    static readonly Dictionary<string, string> eventColours = AlphaCommandGrammar.Commands.Select(c => c.name)
        .Concat(["Meter", "ClipStart", "ClipEnd", "SectionReset", "叠加流"])
        .Select((name, i) => (name, color: TrackHue(i))).ToDictionary(x => x.name, x => x.color, StringComparer.OrdinalIgnoreCase);

    static string TrackHue(int index)
    {
        double hue = (index * 137.507764 + 162) % 360 / 60;
        int sector = (int)hue;
        int top = 255, low = index % 3 == 0 ? 102 : index % 3 == 1 ? 139 : 119;
        int mid = (int)Math.Round(low + (top - low) * (1 - Math.Abs(hue % 2 - 1)));
        var (r, g, b) = sector switch
        {
            0 => (top, mid, low), 1 => (mid, top, low), 2 => (low, top, mid),
            3 => (low, mid, top), 4 => (mid, low, top), _ => (top, low, mid)
        };
        return $"{r:X2}{g:X2}{b:X2}";
    }

    static string EventTint(string name) => eventColours.GetValueOrDefault(name, cyan);
    static string EventColour(AlphaToken item) => item.Directive.kind == EditorDirectiveKind.SectionColor
        ? item.Directive.color : EventTint(item.Name);

    // 保留整条 BPM 线。上沿色签合并同像素事件，下半区留给普通拖动。
    void AlphaSummary()
    {
        if (chart.Alpha is not { Markers.Length: > 0 } alpha || summaryW < 20) return;
        var marks = alpha.Markers;
        float Position(double t) => Math.Clamp(150 + (float)(summaryW * t / Duration), 154, 150 + summaryW - 4);
        for (int i = 0; i < marks.Length;)
        {
            if (marks[i][0].Time < 0) { i++; continue; }
            if (marks[i][0].Time > Duration) break;
            int first = i, total = 0;
            float x = Position(marks[i][0].Time);
            bool chosen = false;
            while (i < marks.Length && marks[i][0].Time <= Duration && Position(marks[i][0].Time) - x < 10)
            {
                total += marks[i].Length;
                foreach (var t in marks[i])
                    if (eventsTab && page == 2 && eventPosition == t.Position) chosen = true;
                i++;
            }
            bool hover = !modal && Over(x - 5, H - 50, 10, 21);
            var item = marks[first][0];
            string colour = EventColour(item);
            Box(x - 1, H - 41, 2, 13, colour, hover || chosen ? 1 : .65f);
            Dot(x, H - 42, hover || chosen ? 5 : 4, colour);
            if (total > 1) Dot(x, H - 42, 1.8f, ink);
            if (alphaDesk != null) continue;
#if !ANDROID
            if (Reviewing) continue;
#endif
            int end = i;
            Hit(x - 5, H - 50, 10, 21, () => SelectSummaryEvent(marks, first, end));
            if (!hover) continue;
            float left = Math.Clamp(x - 125, 150, 150 + summaryW - 250);
            string title = AlphaWorkbench.NameOf(item.Name) + (total > 1 ? $"   +{total - 1}" : "");
            Box(left, H - 91, 250, 36, panel, .99f, 6);
            Label(title, left + 14, H - 73, 17, colour, true, false, 115);
            Label(Stamp(item.Time), left + 138, H - 73, 16, bright, true, false, 100);
        }
    }

    void SelectSummaryEvent(AlphaToken[][] marks, int start, int end)
    {
        if (pending.Active || ObjectDrag) return;
        var group = marks[start..end].SelectMany(set => set).ToArray();
        int index = page == 2 && eventsTab ? Array.FindIndex(group, t => t.Position == eventPosition) : -1;
        var target = group[(index + 1) % group.Length];
        if (Playing) Toggle();
        page = 2;
        eventsTab = true;
        eventGroup = 0;
        eventQuery = "";
        FilterEvents();
        eventPosition = target.Position;
        eventScroll = Math.Max(0, Array.IndexOf(filteredEvents, target) - 5);
        Seek(target.Time);
    }

    void AlphaMarks()
    {
        if (chart.Alpha is not { } a) return;
        float lastX = float.NegativeInfinity;
        var events = a.Markers;
        foreach (var mark in events)
        {
            var item = mark[0];
            float x = Tx(item.Time);
            if (x < NoteTracks.Gutter || x > timelineW || x - lastX < 12) continue;
            lastX = x;
            float y = NoteTracks.MenuHeight + 8;
            string colour = EventColour(item);
            bool hover = Over(x - 7, y - 8, 14, 16) && !modal && page is 1 or 2 or 3;
            Box(x - 5, y - 6, 10, 12, ink, .98f, 3);
            Dot(x, y, hover ? 7 : 5, colour);
            if (mark.Length > 1) Dot(x, y, 2.5f, ink);
            if (page is not (1 or 2 or 3) || session != null) continue;
            Hit(x - 7, y - 8, 14, 16, () => ShowAlpha(item));
            if (!hover) continue;
            var desc = mark.Length > 1 ? $"{item.Name}   +{mark.Length - 1}" : item.Name;
            float left = Math.Min(x, timelineW - 170);
            Box(left, 58, 168, 28, ink, .97f, 4);
            Label(desc, left + 10, 72, 14, colour, true, false, 150);
        }
    }

    void AlphaSections()
    {
        if (chart.Alpha is not { } alpha) return;
        for (int i = 0; i < alpha.Sections.Length; i++)
        {
            var token = alpha.Sections[i];
            if (token.Directive.kind != EditorDirectiveKind.SectionColor) continue;
            float x = Math.Max(trackGutter, Tx(token.Time));
            float end = i + 1 == alpha.Sections.Length ? timelineW : Math.Min(timelineW, Tx(alpha.Sections[i + 1].Time));
            if (end > x) Box(x, NoteTracks.Top, end - x, NoteTracks.Bottom - NoteTracks.Top, token.Directive.color, .11f);
        }
    }
}
