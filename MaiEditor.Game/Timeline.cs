// 概览、可缩放波形时间轴及底部播放栏。参考 ppy osu! Timeline 和 PlaybackControl。
using osu.Game.Screens.Edit.Compose.Components;
namespace MaiEditor;

public partial class Studio
{
    static readonly string[] levels = ["", "EASY", "BASIC", "ADVANCED", "EXPERT", "MASTER", "Re:MASTER", "UTAGE"];
    static readonly string[] pages = ["Setup", "Compose", "Timing", "Design", "Verify"];
    static readonly string[] colours = ["", cyan, "77DA99", gold, "FF7378", "BC90FF", "E8ACFF", pink];
    static readonly double[] tempos = [.25, .5, .75, 1];
    static readonly int[] snaps = BeatDivisorPresetCollection.COMMON.Presets.Concat(BeatDivisorPresetCollection.TRIPLETS.Presets).Distinct().Order().ToArray();
    static string Stamp(double t) => TimeSpan.FromMilliseconds(Math.Clamp(t, 0, 3.6e8)).ToString(@"mm\:ss\.fff");
    double timelineTime;
    float Tx(double t) => playheadX + (float)((t - timelineTime) / zoom * trackWidth);
    double Ms(float x) => timelineTime + (x - playheadX) * zoom / trackWidth;
    double Snap(double t) => Math.Clamp(chart.At(t).Snap(t, divisor), 0, Duration);
    void Step(int dir)
    {
        var t = chart.At(Time + dir * .01);
        Seek(t.Snap(Time + dir * t.Beat * .55 / divisor, divisor));
    }
    string T(string cn, string en, string ja) => cfg.Language switch { 1 => en, 2 => ja, _ => cn };
    void Chrome()
    {
        // 静止长按也要准时切换，不能等下一个 MouseMove 事件。
        if (TrackHoldReady)
            Safe(UpdateObjectDrag);
        ShellFrame();
        if (cfg.Ticks)
        {
            for (int i = 0; i < chart.Tempos.Count; i++)
            {
                var p = chart.Tempos[i];
                double from = timelineTime - zoom / 2, to = Math.Min(timelineTime + zoom / 2, i + 1 < chart.Tempos.Count ? chart.Tempos[i + 1].Time : double.MaxValue);
                double step = p.Beat / divisor;
                int stride = Math.Max(1, (int)Math.Ceiling(zoom / 400 / step));
                for (long j = (long)Math.Max(0, Math.Ceiling((from - p.Time) / step)); p.Time + j * step < to; j += stride)
                {
                    double time = p.Time + j * step;
                    float x = Tx(time);
                    if (x < trackGutter || x > timelineW) continue;
                    var signature = BeatGrid.MeterAt(chart, p, time, meter);
                    bool downbeat = signature.Downbeat(time, p.Beat);
                    var style = BeatStyle.At(j, divisor, downbeat);
                    float h = (NoteTracks.Height - 4) * style.Height;
                    Box(x, NoteTracks.Bottom - h, 1.35f * style.Width, h, style.Colour, .48f);
                    if (downbeat && x < timelineW - 32 && (j > 0 || !cfg.Timing))
                        Label((1 + Math.Round((time - signature.Origin) / signature.Unit(p.Beat))).ToString(), x + 4, 49, 12, muted);
                }
            }
        }
        if (cfg.Timing)
            foreach (var p in chart.Tempos)
            {
                float x = Tx(p.Time);
                if (x < trackGutter || x > timelineW)
                    continue;
                Box(x, 40, 2, NoteTracks.Height, pink);
                if (x < timelineW - 50)
                    Label(Number(p.Bpm), x + 5, 48, 12, pink, true);
            }
        if (cfg.Breaks && page != 3)
            for (int i = 1; i < chart.Notes.Count; i++)
            {
                var prev = chart.Notes[i - 1];
                var cur = chart.Notes[i];
                if (cur.Time - prev.End < 2000)
                    continue;
                var a = Math.Max(NoteTracks.Gutter, Tx(prev.End));
                var b = Math.Min(timelineW, Tx(cur.Time));
                if (b > a)
                    Box(a, 40, b - a, NoteTracks.Height, cyan, .07f);
            }
        AlphaSections();
        if (page == 3) DesignTimeline();
        else TimelineNotes();
        Box(playheadX - 1, 40, 2, NoteTracks.Height, cyan);
        if (page == 3) return;
        DrawTimelineGhosts();
        DrawExtensionTimeline();
        AlphaMarks();
    }
}
