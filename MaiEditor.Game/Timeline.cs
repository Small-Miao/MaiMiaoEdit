// 概览、可缩放波形时间轴及底部播放栏。参考 ppy osu! Timeline 和 PlaybackControl。
using osu.Game.Screens.Edit.Compose.Components;
namespace MaiEditor;

public partial class Studio
{
    static readonly string[] levels = ["", "EASY", "BASIC", "ADVANCED", "EXPERT", "MASTER", "Re:MASTER", "UTAGE"];
    static readonly string[] pages = ["Setup", "Compose", "Timing", "Design", "Verify"];
    static readonly double[] tempos = [.25, .5, .75, 1];
    static readonly int[] snaps = BeatDivisorPresetCollection.COMMON.Presets.Concat(BeatDivisorPresetCollection.TRIPLETS.Presets).Distinct().Order().ToArray();
    static string Stamp(double t)
    {
        long ms = (long)Math.Clamp(t, 0, 3.6e8);
        return $"{ms / 60000:00}:{ms / 1000 % 60:00}.{ms % 1000:000}";
    }
    // 控制点可以早于音频起点，也可以落在两个整数毫秒之间。播放时钟仍限于可播放区间。
    static string PointStamp(double time)
    {
        long us = (long)Math.Round(Math.Abs(time) * 1_000);
        string sign = time < 0 && us > 0 ? "-" : "";
        return FormattableString.Invariant($"{sign}{us / 60_000_000:00}:{us % 60_000_000 / 1_000_000m:00.000###}");
    }
    readonly List<(double Start, double End)> breaks = [];
    double timelineTime;
    float Tx(double t) => playheadX + (float)((t - timelineTime) / zoom * trackWidth);
    double Ms(float x) => timelineTime + (x - playheadX) * zoom / trackWidth;
    double Snap(double t) => EditStream == 0 ? Snap(t, EditMap) : Math.Max(EditMap.Tempos[0].Time, Snap(t, EditMap));
    double Snap(double t, Chart grid) => Math.Clamp(grid.At(t).Snap(t, divisor), 0, Duration);
    void Step(int dir)
    {
        var t = EditMap.At(Time + dir * .01);
        Seek(t.Snap(Time + dir * t.Beat * .55 / divisor, divisor));
    }
    // 文本指针不改变播放时间。超出视野时保留小节和方向，重合时给播放线留出中心。
    void ScriptCursor(double time)
    {
        float x = Tx(time);
        bool left = x < trackGutter, right = x > timelineW;
        if (measures?.Map != EditMap || measures.Fallback != meter)
            measures = new(EditMap, meter);
        var bar = measures.At(time);
        string title = $"{bar.Number}:{bar.Beat}";
        bool outside = left || right;
        float width = Math.Clamp((outside ? 28 : 12) + title.Length * 8, outside ? 60 : 42, 128);
        float start = Math.Clamp(x - width / 2, trackGutter, timelineW - width);
        const int y = NoteTracks.MenuHeight, height = NoteTracks.RulerHeight;
        bool hot = outside && !modal && popup == null && Over(start, y, width, height);
        Box(start, y, width, height, hot ? bright : violet, 1, 4);
        int direction = left ? -1 : right ? 1 : 0;
        Label(title, start + width / 2 - direction * 6, y + 8, 14, EditorTheme.Canvas, true, true, width - (outside ? 20 : 6));
        if (outside)
        {
            float arrow = left ? start + 7 : start + width - 7;
            Line(new(arrow - 4 * direction, y + 4), new(arrow, y + 8), 2, EditorTheme.Canvas);
            Line(new(arrow, y + 8), new(arrow - 4 * direction, y + 12), 2, EditorTheme.Canvas);
            Hit(start, y, width, height, JumpToScriptCaret);
            if (hot)
            {
                float tip = left ? trackGutter : timelineW - 104;
                Box(tip, NoteTracks.Top + 3, 104, 25, EditorTheme.Canvas, .96f, 5);
                Label(PointStamp(time), tip + 52, NoteTracks.Top + 15, 15, violet, true, true, 98);
            }
            return;
        }
        const int top = NoteTracks.Top;
        bool same = Math.Abs(x - playheadX) < 3;
        if (!same) Box(x - 1, top, 2, NoteTracks.Bottom - top, violet, .92f);
        for (int i = 0; i < 5; i++)
            Box(x - 5 + i, top + i, 10 - i * 2, 1, violet);
        Box(x - 4, NoteTracks.Bottom - 3, 8, 3, violet);
    }

    void JumpToScriptCaret()
    {
        if (page != simaiPage || full || scriptCaretTime is not double time || !double.IsFinite(time)) return;
        // 主动点击标签不受跟随开关或当前分拍吸附限制，不改动选区。
        Seek(time);
        if (!Playing && (time < 0 || time > Duration)) outsideScript = time;
#if WEB
        Signal("script-focus", "");
#else
        simaiPane?.Focus(simaiPane.InitialFocus);
#endif
    }

    string T(string cn, string en, string ja) => cfg.Language switch { 1 => en, 2 => ja, _ => cn };
    void Chrome()
    {
        // 静止长按也要准时切换，不能等下一个 MouseMove 事件。
        if (TrackHoldReady)
            Safe(UpdateObjectDrag);
        ShellFrame();
        rulerMarks.Clear();
        if (chart.Alpha != null) rulerMarks.AddRange(GroupMarkers());
        if (cfg.Ticks)
        {
            int first = Math.Max(0, EditMap.TempoAfter(timelineTime - zoom / 2) - 1);
            for (int i = first; i < EditMap.Tempos.Count; i++)
            {
                var p = EditMap.Tempos[i];
                if (p.Time > timelineTime + zoom / 2) break;
                double from = timelineTime - zoom / 2, to = Math.Min(timelineTime + zoom / 2, i + 1 < EditMap.Tempos.Count ? EditMap.Tempos[i + 1].Time : double.MaxValue);
                double step = p.Beat / divisor;
                int stride = Math.Max(1, (int)Math.Ceiling(zoom / 400 / step));
                for (long j = (long)Math.Max(0, Math.Ceiling((from - p.Time) / step)); p.Time + j * step < to; j += stride)
                {
                    double time = p.Time + j * step;
                    float x = Tx(time);
                    if (x < trackGutter || x > timelineW) continue;
                    var signature = BeatGrid.MeterAt(EditMap, p, time, meter);
                    bool downbeat = signature.Downbeat(time, p.Beat);
                    var style = BeatStyle.At(j, divisor, downbeat);
                    // 各级细分贯穿全部轨道，只有小节首拍延伸到标尺。
                    float top = downbeat ? NoteTracks.MenuHeight + 4 : NoteTracks.Top;
                    Box(x, top, 1.35f * style.Width, NoteTracks.Bottom - top, style.Colour, .48f);
                    if (downbeat && x < timelineW - 32 && (j > 0 || !cfg.Timing))
                        Label((1 + Math.Round((time - signature.Origin) / signature.Unit(p.Beat))).ToString(), RulerTextX(x), 49, 12, muted);
                }
            }
        }
        if (cfg.Timing)
            foreach (var p in EditMap.Tempos)
            {
                float x = Tx(p.Time);
                if (x < trackGutter || x > timelineW)
                    continue;
                Box(x, 40, 2, NoteTracks.Height, pink);
                if (x < timelineW - 50)
                    Label(Number(p.Bpm), RulerTextX(x), 48, 12, pink, true);
            }
        if (cfg.Breaks && page != 3)
            foreach (var gap in breaks)
            {
                var a = Math.Max(trackGutter, Tx(gap.Start));
                var b = Math.Min(timelineW, Tx(gap.End));
                if (b > a)
                    Box(a, 40, b - a, NoteTracks.Height, cyan, .07f);
            }
        AlphaSections();
        if (EditStream > 0)
        {
            float edge = Math.Clamp(Tx(EditMap.Tempos[0].Time), trackGutter, timelineW);
            if (edge > trackGutter)
                Box(trackGutter, NoteTracks.MenuHeight, edge - trackGutter, NoteTracks.Height, EditorTheme.Canvas, .58f);
        }
        if (page == 3) DesignTimeline();
        else TimelineNotes();
        Box(playheadX - 1, 40, 2, NoteTracks.Height, cyan);
        if (page != 3)
        {
            DrawTimelineGhosts();
            DrawExtensionTimeline();
        }
        AlphaMarks();
        if (page == simaiPage && scriptCaretTime is double cursor && double.IsFinite(cursor))
            ScriptCursor(cursor);
        DrawLayers();
    }
}
