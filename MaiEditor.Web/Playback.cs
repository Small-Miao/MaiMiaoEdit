using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;

namespace MaiEditor;

public partial class Studio
{
    sealed class TrackState { public bool IsRunning; }
    readonly TrackState track = new();
    double Time, audioLength, rate = 1, zoom = 6000, startZoom = 6000, targetZoom = 6000, zoomClock;
    double loopA = -1, loopB = -1;
    string audioFile = "", bgPath = "";
    string? video, moviePath, imagePath;
    bool fastMetronome;
    bool Playing => track.IsRunning;
    // Chart.End 需要遍历所有物件，切换谱面时计算一次，避免按时间轴中的每个事件重复扫描。
    double chartEnd;
    double Duration => audioLength > 0 ? audioLength : Math.Max(30000, Math.Max(chartEnd, reviewEnd) + 5000);
    string AudioCaption => audioFile.Length > 34 ? audioFile[..20] + "…" + audioFile[^11..] : audioFile;
    double VisualTime => timelineTime - cfg.GlobalOffset + cfg.Offset;
    bool BackgroundEnabled => video != null ? cfg.VideoBackground : cfg.Background;

    void ShowBackground(bool show)
    {
        if (video != null) cfg.VideoBackground = show;
        else cfg.Background = show;
        saveAt = Clock.CurrentTime + 500;
    }
    void Background(string? path)
    {
        bgPath = path ?? "";
        video = path != null && path == moviePath ? path : null;
        if (path == null) moviePath = imagePath = null;
        Signal("background", path == null ? "" : video != null ? "video" : "background");
    }
    [JSExport]
    public static void Media(string music, double ms, string still, string clip, string selected)
    {
        var a = Instance;
        a.audioFile = music;
        a.audioLength = ms;
        a.imagePath = still == "" ? null : still;
        a.moviePath = clip == "" ? null : clip;
        a.Background(selected == "background" ? a.imagePath : a.moviePath ?? a.imagePath);
        if (selected != "") a.ShowBackground(true);
        a.BuildSounds();
    }

    void BuildSounds()
    {
        reviewSoundMap = Reviewing && ShowingOriginal ? review!.Previous : null;
        var origin = reviewSoundMap == null ? doc : new Document(review!.Baseline);
        int.TryParse(origin.Get("clock_count"), out var count);
        var events = SoundSchedule.Build(reviewSoundMap ?? EditMap, count);
        Signal("cues", JsonSerializer.Serialize(new PlaybackCues(events, Duration, cfg.GlobalOffset), WebJson.Default.PlaybackCues));
    }
    void Sound(string name, double until = 0) => Signal("sound", JsonSerializer.Serialize(new SampleRequest(name, until), WebJson.Default.SampleRequest));
    void Toggle()
    {
        track.IsRunning = !Playing;
        if (Playing && Time >= Duration - 1) Seek(0);
        Signal("playing", Playing ? "1" : "0");
    }
    void Seek(double time)
    {
        Time = Math.Clamp(time, 0, Duration);
        Signal("seek", Number(Time));
    }
    void SetRate(double value)
    {
        rate = value;
        Signal("rate", Number(value));
    }
    void ToggleMute()
    {
        if (debugMuted) { Msg("调试期间已静音"); return; }
        cfg.Muted = !cfg.Muted;
        Store();
    }
    void SetZoom(double next)
    {
        startZoom = zoom;
        targetZoom = Math.Clamp(next, 500, 10000);
        zoomClock = Clock.CurrentTime;
    }

    double lastBeat = double.NaN;
    void TickAudio()
    {
        zoom = targetZoom + (startZoom - targetZoom) * Math.Pow(Math.Max(0, 1 - (Clock.CurrentTime - zoomClock) / 200), 5);
        if (!Playing) { alphaStopAt = -1; lastBeat = double.NaN; return; }
        if (alphaStopAt >= 0 && Time >= alphaStopAt)
        {
            Toggle();
            Seek(alphaStopAt);
            alphaStopAt = -1;
        }
        if (snippetEnd < 0 && loopA >= 0 && loopB > loopA && Time >= loopB) Seek(loopA);
        if (page == 2 && !full)
        {
            double now = Time - cfg.GlobalOffset;
            var point = chart.At(now);
            var signature = BeatGrid.MeterAt(chart, point, now, meter);
            int div = fastMetronome ? divisor % 3 == 0 ? 3 : divisor % 2 == 0 ? 2 : 1 : 1;
            double beat = signature.Unit(point.Beat) / div;
            double tick = Math.Floor((now - signature.Origin) / beat);
            if (beat >= 10 && lastBeat != tick) Sound("clock");
            lastBeat = tick;
        }
    }

    sealed class TapControl
    {
        public bool Down;
        public void Press(KeyDownEvent e) { Down = true; Instance.Tap(); }
        public void Release(KeyUpEvent e) => Down = false;
    }
    readonly TapControl tapButton = new();
    readonly List<double> taps = [];
    void Tap()
    {
        if (taps.Count > 0 && Clock.CurrentTime - taps[^1] > 1800) taps.Clear();
        taps.Add(Clock.CurrentTime);
        if (taps.Count > 32) taps.RemoveAt(0);
        if (taps.Count < 8) { Msg($"继续打拍  {taps.Count} / 8"); return; }
        var seconds = (taps[^1] - taps[4]) / (taps.Count - 5);
        SetTempo(Math.Clamp(Math.Round(60000 / Math.Max(1, seconds) / (Playing ? rate : 1)), 1, 1000), 0);
    }
    void AnalyzeBpm() => Signal("bpm", "");
    [JSExport]
    public static void Estimate(byte[] audio)
    {
        var bpm = BpmAnalyzer.Estimate(MemoryMarshal.Cast<byte, BpmAnalyzer.Frame>(audio));
        if (bpm is not { } estimate) { Instance.Msg("没有检测到稳定节拍，请使用打拍"); return; }
        Instance.Confirm("分析 BPM", $"检测结果  {estimate:0.##} BPM    ·    应用到当前控制点？", "应用",
            () => Instance.SetTempo(estimate, 0));
    }

    void DrawTiming()
    {
        float y = extraY / 2;
        float x = W - 477;
        double ratio = (Time - Point.Time) / Point.Beat;
        float tx = x + 45, ty = y + 304;
        float angle = (float)(Math.Sin(ratio * Math.PI) * .42);
        var p = new Vector2(tx, ty);
        var direction = new Vector2(MathF.Sin(angle), -MathF.Cos(angle));
        Line(p, p + direction * 97, 3, cyan);
        Dot(tx, ty, 5, muted);
        Dot(tx + direction.X * 54, ty + direction.Y * 54, 7, cyan);
        Label(Number(Math.Round(Point.Bpm, 2)), tx, ty + 17, 13, bright, true, true);
        for (int i = 0; i < 8; i++)
        {
            float rowY = y + 188 + 22 * i;
            long nearest = (long)Math.Round(ratio);
            var t = Point.Time + (nearest + i - 4) * Point.Beat;
            if (i == 4) Box(W - 367, rowY, 344, 22, muted, .25f);
            Add(Primitive.Wave, W - 367, rowY, 344, 22, cyan, 1).Value = (float)t;
            pool[used - 1].Detail = (float)Point.Beat;
            Label((nearest + i - 3).ToString(), W - 363, rowY + 11, 12);
        }
        tx = W - 252;
        ty = y + 534;
        Ring(tx, ty, 68, muted, 72, tapButton.Down ? .9f : .26f);
        Label("Tap", tx, ty - 11, 23, muted, true, true);
        Label("the beat!", tx, ty + 14, 15, muted, false, true);
        Hit(tx - 68, ty - 68, 136, 136, Tap);
    }
}
