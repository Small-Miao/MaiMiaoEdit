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

    // 两种时间轴使用相同的分组规则。叠加流和普通事件各自保留命中区域，
    // 不能让同拍排在前面的字幕、变速等遮住流入口，也不能让缩小时相邻的流消失。
    readonly record struct MarkerGroup(float X, AlphaToken[][] Source, int First, int End,
        AlphaToken? Event, int Events, AlphaToken? Stream, int Streams, bool Selected, bool Active)
    {
        public AlphaToken[] Items(bool streams) => Source[First..End].SelectMany(set => set)
            .Where(t => (t.Name == "叠加流") == streams).ToArray();
    }

    IEnumerable<MarkerGroup> GroupMarkers(bool overview)
    {
        if (chart.Alpha is not { Markers.Length: > 0 } alpha) yield break;
        var marks = alpha.Markers;
        float Position(double time) => overview
            ? Math.Clamp(150 + (float)(summaryW * time / Duration), 154, 150 + summaryW - 4) : Tx(time);
        for (int i = 0; i < marks.Length;)
        {
            double time = marks[i][0].Time;
            float x = Position(time);
            if (overview ? time < 0 : x < trackGutter) { i++; continue; }
            if (overview ? time > Duration : x > timelineW) yield break;
            int first = i, events = 0, streams = 0;
            AlphaToken? ordinary = null, stream = null;
            bool chosen = false, active = false;
            do
            {
                foreach (var token in marks[i++])
                {
                    if (token.Name == "叠加流")
                    {
                        stream ??= token;
                        streams++;
                        active |= page == 1 && composeStream == token.Stream;
                    }
                    else if (overview || page != 3)
                    {
                        ordinary ??= token;
                        events++;
                        chosen |= eventsTab && page == 2 && eventPosition == token.Position;
                    }
                }
            }
            while (i < marks.Length && (!overview || marks[i][0].Time <= Duration) &&
                Position(marks[i][0].Time) - x < (overview ? 10 : streams > 0 && events > 0 ? 28 : 14));
            if (events != 0 || streams != 0)
                yield return new(x, marks, first, i, ordinary, events, stream, streams, chosen, active);
        }
    }

    bool CanPickMarker => !modal && !full && popup == null && alphaDesk == null && !pending.Active &&
        !ObjectDrag && session == null && !DrawingExtension && designDrag == null
#if !ANDROID
        && !Reviewing
#endif
        ;

    void StreamMarker(MarkerGroup group, float y, bool overview)
    {
        float x = group.X;
        bool mixed = group.Events > 0;
        float half = overview ? 5 : 7;
        float top = overview ? (mixed ? H - 37 : H - 50) : NoteTracks.MenuHeight;
        float height = overview ? (mixed ? 10 : 21) : NoteTracks.RulerHeight;
        bool enabled = CanPickMarker && page is 1 or 2 or 3;
        bool hover = enabled && Over(x - half, top, half * 2, height);
        string colour = group.Active ? bright : cyan;
        float side = overview ? 7 : hover || group.Active ? 10 : 8;
        Draw(renderer.WhitePixel, x, y, side + 2, side + 2, ink, 1, 45);
        Draw(renderer.WhitePixel, x, y, side, side, colour, hover || group.Active ? 1 : .86f, 45);
        if (group.Streams > 1) Dot(x, y, 2, ink);
        if (!enabled) return;
        Hit(x - half, top, half * 2, height, () =>
        {
            if (group.Streams == 1) ChooseStream(group.Stream!.Stream, true);
            else OpenStreamBrowser(group.Items(true), new(x, y));
        });
        if (!hover) return;
        string title = group.Streams == 1 ? StreamCaption(group.Stream!.Stream) : $"{group.Streams} 条叠加流";
        float left = overview ? Math.Clamp(x - 70, 6, W - 166) : x + 202 < timelineW ? x + 36 : x - 168;
        float labelY = overview ? H - 88 : NoteTracks.Top + 2;
        Box(left, labelY, 160, 28, ink, .98f, 5);
        Label(title, left + 12, labelY + 14, 15, colour, true, false, 136);
    }

    // 上沿显示事件与流起点。混合标记的上半是事件，下半是流，进度条底部留给拖动。
    void AlphaSummary()
    {
        if (summaryW < 20) return;
        foreach (var mark in GroupMarkers(true))
        {
            float x = mark.X;
            if (mark.Stream != null) StreamMarker(mark, H - (mark.Event == null ? 42 : 32), true);
            if (mark.Event is not { } item) continue;
            float h = mark.Stream == null ? 21 : 13;
            bool hover = CanPickMarker && Over(x - 5, H - 50, 10, h);
            string colour = EventColour(item);
            Box(x - 1, H - 41, 2, mark.Stream == null ? 13 : 4, colour, hover || mark.Selected ? 1 : .65f);
            Dot(x, H - 42, hover || mark.Selected ? 5 : 4, colour);
            if (mark.Events > 1) Dot(x, H - 42, 1.8f, ink);
            if (!CanPickMarker) continue;
            Hit(x - 5, H - 50, 10, h, () => SelectSummaryEvent(mark.Items(false)));
            if (!hover) continue;
            float left = Math.Clamp(x - 125, 150, Math.Max(150, 150 + summaryW - 250));
            string title = AlphaWorkbench.NameOf(item.Name) + (mark.Events > 1 ? $"   +{mark.Events - 1}" : "");
            Box(left, H - 91, 250, 36, panel, .99f, 6);
            Label(title, left + 14, H - 73, 17, colour, true, false, 115);
            Label(Stamp(item.Time), left + 138, H - 73, 16, bright, true, false, 100);
        }
    }

    void SelectSummaryEvent(AlphaToken[] group)
    {
        if (group.Length == 0) return;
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

    readonly List<MarkerGroup> rulerMarks = [];

    // 起点、BPM 和小节号共用 16 像素高的标尺，给同拍的菱形与圆点留出空间。
    float RulerTextX(float x)
    {
        float left = x + 5;
        foreach (var mark in rulerMarks)
        {
            if (mark.X > x + 7) break;
            if (mark.Event == null && mark.Stream == null) continue;
            bool pair = mark.Stream != null && mark.Event != null && mark.X + 21 < timelineW;
            left = Math.Max(left, mark.X + (pair ? 23 : 10));
        }
        return left;
    }

    void AlphaMarks()
    {
        foreach (var mark in rulerMarks)
        {
            float y = NoteTracks.MenuHeight + NoteTracks.RulerHeight / 2f;
            float x = mark.X;
            if (mark.Stream != null)
            {
                StreamMarker(mark, y, false);
                x += x + 21 < timelineW ? 14 : -14;
            }
            if (mark.Event is not { } item) continue;
            string colour = EventColour(item);
            bool enabled = CanPickMarker && page is 1 or 2;
            bool hover = enabled && Over(x - 7, y - 8, 14, 16);
            Box(x - 5, y - 6, 10, 12, ink, .98f, 3);
            Dot(x, y, hover ? 7 : 5, colour);
            if (mark.Events > 1) Dot(x, y, 2.5f, ink);
            if (!enabled) continue;
            Hit(x - 7, y - 8, 14, 16, () => ShowAlpha(item));
            if (!hover) continue;
            var desc = mark.Events > 1 ? $"{item.Name}   +{mark.Events - 1}" : item.Name;
            float left = x + 212 < timelineW ? x + 36 : x - 176;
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
