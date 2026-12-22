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
        a.audioRevision++;
        a.ResetTiming();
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
        chartClocks = events.Where(e => e.Name == "clock").Select(e => e.Time).ToArray();
        previousPlaybackTime = Time - cfg.GlobalOffset;
        Signal("cues", JsonSerializer.Serialize(new PlaybackCues(events, Duration, cfg.GlobalOffset), WebJson.Default.PlaybackCues));
    }
    void Sound(string name, double until = 0) => Signal("sound", JsonSerializer.Serialize(new SampleRequest(name, until), WebJson.Default.SampleRequest));
    void Toggle()
    {
        track.IsRunning = !Playing;
        if (Playing && Time >= Duration - 1) Seek(0);
        previousPlaybackTime = Time - cfg.GlobalOffset - .01;
        Signal("playing", Playing ? "1" : "0");
    }
    void Seek(double time)
    {
        outsideTrack = null;
        Time = Math.Clamp(time, 0, Duration);
        previousPlaybackTime = Time - cfg.GlobalOffset - .01;
        Signal("seek", Number(Time));
    }
    void SetRate(double value)
    {
        rate = value;
        Signal("rate", Number(value));
    }
    void ToggleMute()
    {
        cfg.Muted = !cfg.Muted;
        Store();
    }
    void SetZoom(double next)
    {
        startZoom = zoom;
        targetZoom = Math.Clamp(next, 500, 10000);
        zoomClock = Clock.CurrentTime;
    }

    int audioRevision;
    double previousPlaybackTime = double.NaN, lastTick = double.NegativeInfinity;
    double[] chartClocks = [];

    void TickAudio()
    {
        if (page == 2 && rate != 1) SetRate(1);
        if (startZoom != targetZoom)
        {
            float progress = Progress(zoomClock, 200);
            zoom = targetZoom + (startZoom - targetZoom) * (1 - OutQuint(progress));
            if (progress == 1) startZoom = targetZoom;
        }
        if (!Playing) { alphaStopAt = -1; previousPlaybackTime = double.NaN; return; }
        if (alphaStopAt >= 0 && Time >= alphaStopAt)
        {
            Toggle();
            Seek(alphaStopAt);
            alphaStopAt = -1;
            return;
        }
        bool loop = snippetEnd < 0 && alphaStopAt < 0 && loopA >= 0 && loopB > loopA && Time >= loopB;
        double now = (loop ? loopB - .001 : Time) - cfg.GlobalOffset;
        double previous = double.IsNaN(previousPlaybackTime) ? now - .01 : previousPlaybackTime;
        if (page == 2 && !full && now > previous)
        {
            var point = chart.At(now);
            var signature = BeatGrid.MeterAt(chart, point, now, meter);
            double beat = signature.Unit(point.Beat) / MetroDivisor;
            double tick = Math.Floor((now - signature.Origin) / beat);
            if (beat >= 10 && tick != Math.Floor((previous - signature.Origin) / beat) &&
                !chartClocks.Any(t => t > previous && t <= now && t >= now - 250))
            {
                lastTick = Clock.CurrentTime;
                Sound(tick % ((long)signature.Numerator * MetroDivisor) == 0 ? "clock-downbeat" : "clock");
            }
        }
        previousPlaybackTime = now;
        if (loop) Seek(loopA);
    }
}
