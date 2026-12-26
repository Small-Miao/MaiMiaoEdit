// 依据 Osu_Miao 的 EditorClock、Timeline、TapButton 及 WaveformComparisonDisplay 适配。
// Copyright (c) ppy Pty Ltd. MIT 许可见 OSU-LICENCE.txt。
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Audio;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;
namespace MaiEditor;

public partial class Studio : IPreviewClock
{
    readonly BindableDouble rate = new(1);
    readonly BindableDouble music = new(.7);
    readonly Dictionary<string, Sample> sounds = [];
    List<Cue> events = [];
    readonly List<(string Name, SampleChannel Channel, double Until)> channels = [];
    bool restartAudio;
    double auditionUntil;
    int played;
    Track track = null!;
    Waveform? wave;
    internal const float WaveformVisualOffset = 20;
    readonly WaveformGraph trackGraph = new() { RelativeSizeAxes = Axes.Y, BaseColour = new Color4(.4f, .8f, 1f, .2f), LowColour = Col("DDFFFF"), MidColour = Col("44AADD"), HighColour = Col("2299BB") };
    readonly Container waveClip = new() { Masking = true, Position = new(NoteTracks.Gutter, NoteTracks.Top), Height = NoteTracks.LaneHeight * NoteTracks.Count };
    double prevTime, loopA = -1, loopB = -1;
    internal double TrackLength => Duration;
    internal Tempo CurrentTempo => Point;
    internal double NextTempo
    {
        get
        {
            int i = chart.TempoAfter(Point.Time);
            return i < chart.Tempos.Count ? chart.Tempos[i].Time : Duration;
        }
    }
    internal bool Ready => track.IsLoaded;
    internal Waveform? GraphWave => wave;
    internal event Action? TrackChanged;
    readonly osu.Game.Screens.Edit.Timing.TapButton tapButton = new();
    readonly osu.Game.Screens.Edit.Timing.MetronomeDisplay metronome = new();
    internal double PlaybackTime => Time - cfg.GlobalOffset;
    internal Tempo PlaybackPoint => chart.At(PlaybackTime);
    double VisualTime => timelineTime - cfg.GlobalOffset + cfg.Offset;
    internal int MetroDivisor => fastMetronome && page == 2 ? (divisor % 3 == 0 ? 3 : divisor % 2 == 0 ? 2 : 1) : 1;
    bool fastMetronome;
    internal bool MetronomeEnabled => page == 2 && !full && welcome == null;
    int metronomeTicks;
    internal double ClockVolume => Gain("clock");
    readonly Container comparison = new() { Size = new(344, 180), Child = new osu.Game.Screens.Edit.Timing.WaveformComparisonDisplay() };
    double zoom = 6000, targetZoom = 6000, startZoom = 6000, zoomClock;
    string audioFile = "";
    string AudioCaption
    {
        get
        {
            var name = Path.GetFileName(audioFile);
            if (Path.GetFileNameWithoutExtension(name) is { Length: 64 } hash && hash.All(char.IsAsciiHexDigit))
                return (InRoom ? Ui.Tr("房间音乐") : Ui.Tr("审阅音乐")) + "    ·    " + Path.GetExtension(name).TrimStart('.').ToUpperInvariant();
            return name.Length > 34 ? name[..20] + "…" + name[^11..] : name;
        }
    }
    public new double Time =>
#if !ANDROID
        movieExport != null ? timelineTime :
#endif
        track.CurrentTime;
    double Duration => Math.Max(1, track.Length);
    double? deferredSeek;
    public void Seek(double t)
    {
        outsideTrack = null;
        outsideScript = null;
        alphaStopAt = -1;
#if !ANDROID
        snippetEnd = -1;
#endif
        deferredSeek = t;
        FlushSeek();
    }

    // 异步载入的音轨可能晚于首帧才给出长度。只应用当前曲目的最后一次定位。
    void FlushSeek()
    {
        if (deferredSeek is not double t || !track.IsLoaded || track.Length <= 0) return;
        deferredSeek = null;
        StopSounds();
        double target = Math.Clamp(t, 0, Duration);
        prevTime = target - cfg.GlobalOffset;
        track.Seek(target);
        restartAudio = true;
    }
    internal bool Playing => track.IsRunning;
    internal void Toggle()
    {
        if (track.IsRunning)
        {
            track.Stop();
            StopSounds();
        }
        else
        {
            if (Time >= Duration - 1)
                Seek(0);
            prevTime = PlaybackTime;
            restartAudio = true;
            track.Start();
        }
    }
    void InitialisePlayback()
    {
        var store = Audio.GetSampleStore(new StorageBackedResourceStore(new NativeStorage(AssetRoot)));
        foreach (string file in Directory.GetFiles(Path.Combine(AssetRoot, "SFX"), "*.wav"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (store.Get("SFX/" + name + ".wav") is { } s)
                sounds[name] = s;
        }
        waveClip.Add(trackGraph);
        stage.Add(waveClip);
        ChangeTrack(null);
    }
    void ChangeTrack(string? file)
    {
        Track next;
        if (file == null)
        {
            double end = chart.End;
#if !ANDROID
            if (review != null)
                end = Math.Max(end, Math.Max(review.Previous.End, review.Marks.Where(m => m.Level == doc.Level)
                    .Select(m => m.Time).DefaultIfEmpty().Max()));
#endif
            next = Audio.Tracks.GetVirtual(Math.Max(60000, end + 5000));
        }
        else
        {
            var store = Audio.GetTrackStore(new StorageBackedResourceStore(new NativeStorage(Path.GetDirectoryName(file)!)));
            next = store.Get(Path.GetFileName(file)) ?? throw new FormatException(Ui.Tr("音频无法打开"));
            Scheduler.AddDelayed(() =>
            {
                if (track == next && (!next.IsLoaded || next.Length <= 0))
                    Msg(Ui.Tr("音频无法解码"));
            }, 3500);
        }
        var waveform = file == null ? null : new Waveform(File.OpenRead(file));
        StopSounds();
        track?.Stop();
        track?.Dispose();
        deferredSeek = null;
        track = next;
        track.AddAdjustment(AdjustableProperty.Tempo, rate);
        track.AddAdjustment(AdjustableProperty.Volume, music);
        trackGraph.Waveform = waveform;
        wave?.Dispose();
        wave = waveform;
        ReadPeaks(waveform);
        TrackChanged?.Invoke();
        audioFile = file ?? "";
        prevTime = -cfg.GlobalOffset;
        loopA = loopB = -1;
#if !ANDROID
        snippetEnd = -1;
#endif
    }
    void SetZoom(double value)
    {
        startZoom = zoom;
        targetZoom = Math.Clamp(value, 500, 10000);
        zoomClock = Clock.CurrentTime;
    }
    void UpdateWave()
    {
        zoom = targetZoom + (startZoom - targetZoom) * Math.Pow(Math.Max(0, 1 - (Clock.CurrentTime - zoomClock) / 200), 5);
        waveClip.Alpha = full || wave == null ? 0 : 1;
        trackGraph.Alpha = cfg.Wave;
        trackGraph.Width = (float)(Duration / zoom * trackWidth);
        trackGraph.X = (float)((.5 - (timelineTime + WaveformVisualOffset) / zoom) * trackWidth);
        comparison.Position = new(W - 367, 188 + extraY / 2);
        metronome.Position = new(W - 477, 208 + extraY / 2);
        tapButton.Position = new(W - 320, 466 + extraY / 2);
        metronome.Alpha = comparison.Alpha = tapButton.Alpha = page == 2 && alphaDesk == null && !full ? 1 : 0;
    }
    void BuildSounds()
    {
#if !ANDROID
        reviewSoundMap = null;
#endif
        StopSounds();
        int.TryParse(doc.Get("clock_count"), out int count);
        events = SoundSchedule.Build(EditMap, count);
        restartAudio = true;
        prevTime = PlaybackTime;
    }
    void StopSounds()
    {
        foreach (var c in channels)
            c.Channel.Stop();
        channels.Clear();
        auditionUntil = 0;
    }
    double Gain(string name) => Math.Clamp(cfg.Sfx * cfg.Volumes.GetValueOrDefault(name, 1), 0, 1);
    void Sound(string name, double until = 0)
    {
        if (!sounds.TryGetValue(name, out var sample))
            return;
        var ch = sample.GetChannel();
        ch.Volume.Value = Gain(name);
        ch.Play();
        channels.Add((name, ch, until));
        played++;
    }
    void Audition(string name)
    {
        StopSounds();
        Sound(name);
        auditionUntil = Clock.CurrentTime + 2000;
    }
    void TickAudio()
    {
        double now = PlaybackTime;
        if (auditionUntil > 0 && Clock.CurrentTime >= auditionUntil)
            StopSounds();
        for (int i = channels.Count - 1; i >= 0; i--)
        {
            var c = channels[i];
            if (c.Until != 0 && (now >= c.Until || !Playing))
                c.Channel.Stop();
            if (!c.Channel.Playing)
            {
                // 通道列表没有播放顺序语义。逆序遍历时，末项已经处理过。
                channels[i] = channels[^1];
                channels.RemoveAt(channels.Count - 1);
            }
            else
            {
                double gain = Gain(c.Name);
                if (c.Channel.Volume.Value != gain) c.Channel.Volume.Value = gain;
            }
        }
        if (!Playing)
        {
            alphaStopAt = -1;
            return;
        }
        if (alphaStopAt > 0 && Time >= alphaStopAt)
        {
            double stop = alphaStopAt;
            Toggle();
            Seek(stop);
            return;
        }
        if (restartAudio)
        {
            prevTime -= .01;
            restartAudio = false;
            foreach (var e in events)
                if (e.Name == SoundSchedule.Riser && e.Time <= prevTime && e.Until > now)
                    Sound(e.Name, e.Until);
        }
        bool loop = alphaStopAt < 0 && loopA >= 0 && loopB > loopA && Time >= loopB;
#if !ANDROID
        if (snippetEnd >= 0) loop = false;
#endif
        double limit = loop ? loopB - cfg.GlobalOffset - .001 : now;
        if (limit > prevTime)
        {
            int lo = 0, hi = events.Count;
            while (lo < hi)
            {
                int m = (lo + hi) / 2;
                if (events[m].Time <= prevTime)
                    lo = m + 1;
                else
                    hi = m;
            }
            bool clock = false;
            for (int i = lo; i < events.Count && events[i].Time <= limit; i++)
            {
                var e = events[i];
                if (e.Time < limit - 250)
                    continue;
                Sound(e.Name, e.Until);
                clock |= e.Name == "clock";
            }
            var p = chart.At(limit);
            var signature = BeatGrid.MeterAt(chart, p, limit, meter);
            double beat = signature.Unit(p.Beat) / MetroDivisor;
            double index = Math.Floor((limit - signature.Origin) / beat);
            if (MetronomeEnabled && !clock && beat >= 10 && index != Math.Floor((prevTime - signature.Origin) / beat))
            {
                metronomeTicks++;
                if (metronome.HasSamples)
                    metronome.Tick(index % ((long)signature.Numerator * MetroDivisor) == 0, beat, ClockVolume);
                else
                    Sound("clock");
            }
        }
        prevTime = now;
        if (loop)
            Seek(loopA);
    }
    readonly List<double> tapTimings = [];
    void Tap()
    {
        if (tapTimings.Count > 0 && Clock.CurrentTime - tapTimings[^1] > 2000)
            tapTimings.Clear();
        tapTimings.Add(Clock.CurrentTime);
        if (tapTimings.Count > 132)
            tapTimings.RemoveAt(0);
        Sound("clock");
        if (tapTimings.Count < 8)
        {
            Msg(Ui.Tr("继续打拍  ") + tapTimings.Count + " / 8");
            return;
        }
        double averageBeatLength = (tapTimings.Last() - tapTimings.Skip(4).First()) / (tapTimings.Count - 4 - 1);
        SetTempo(Math.Round(60000 / averageBeatLength / (track.IsRunning ? rate.Value : 1)), 0);
    }
}
