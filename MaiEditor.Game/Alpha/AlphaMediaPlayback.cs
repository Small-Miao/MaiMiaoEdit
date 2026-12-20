using MajdataEdit;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;

namespace MaiEditor;

public partial class Studio
{
    readonly Container alphaVideoArea = new() { Depth = -5, Masking = true };
    readonly MediaLayer outgoing = new(), incoming = new();
    Track? alphaAudio;
    string? alphaAudioSource;
    double lastAudioSync = double.NegativeInfinity;
    double lastAudioTarget = double.NaN;

    sealed partial class MediaLayer : Container
    {
        public string? Path { get; private set; }
        public ChartVideo? Movie { get; private set; }
        public MediaLayer()
        {
            RelativeSizeAxes = Axes.Both;
        }
        public void Reset()
        {
            Clear();
            Path = null;
            Movie = null;
            Alpha = 0;
        }

        public void Sync(Studio app, MediaChange? change, float opacity)
        {
            if (change == null)
            {
                if (Path != null) Reset();
                return;
            }
            if (Path != change.path)
            {
                Reset();
                Path = change.path;
                if (IsVideo(Path))
                {
                    var path = AlphaAssets.Resolve(app.alphaFolder, Path, ".mp4");
                    try
                    {
                        if (path == null) throw new FileNotFoundException();
                        Add(Movie = new ChartVideo(app.renderer, path));
                    }
                    catch (Exception e) when (e is IOException or InvalidOperationException or NotSupportedException or FormatException or ArgumentException or UnauthorizedAccessException)
                    {
                        app.Msg("无法打开 Alpha 视频  " + Path);
                    }
                }
                else if (app.LocalImage(Path) is { } picture)
                {
                    Add(new Sprite
                    {
                        Texture = picture, Origin = Anchor.Centre, Anchor = Anchor.Centre,
                        FillMode = FillMode.Fill, RelativeSizeAxes = Axes.Both
                    });
                }
            }
            Alpha = opacity;
            if (Movie == null) return;
            if (Movie.Failed)
            {
                Clear();
                Movie = null;
                app.Msg("Alpha 视频解码失败  " + Path);
                return;
            }
            double local = AlphaMediaFrame.LocalTime(change, app.VisualTime);
            if (local >= Movie.Length)
            {
                Alpha = 0;
                return;
            }
            Movie.Sync(local, app.Clock.CurrentTime);
            Movie.Layout(app.R, app.backgroundArea.Size, app.cfg.FillVideo);
        }
    }

    void PrepareMedia()
    {
        alphaBackground.Add(alphaVideoArea);
        alphaVideoArea.Add(outgoing);
        alphaVideoArea.Add(incoming);
    }

    void ClearMedia()
    {
        ReleaseAlphaAudio();
        outgoing.Reset();
        incoming.Reset();
    }

    void ReleaseAlphaAudio()
    {
        alphaAudio?.Stop();
        alphaAudio?.Dispose();
        alphaAudio = null;
        alphaAudioSource = null;
        lastAudioSync = double.NegativeInfinity;
        lastAudioTarget = double.NaN;
    }

    void SyncMedia()
    {
        var frame = chart.Alpha?.Clips?.Sample(PlaybackTime, VisualTime) ?? default;
        SyncAlphaAudio(frame.Audio);
        bool draw = onAlphaSurface;
        alphaVideoArea.Size = backgroundArea.Size;
        alphaVideoArea.Position = backgroundArea.Position;
        alphaVideoArea.Alpha = draw ? 1 : 0;
        outgoing.Sync(this, draw ? frame.Previous : null, 1 - frame.Blend);
        incoming.Sync(this, draw ? frame.Overlay : null, frame.Blend);
    }

    void SyncAlphaAudio(MediaChange? change)
    {
        if (change == null)
        {
            if (alphaAudioSource != null) ReleaseAlphaAudio();
            return;
        }
        if (change.path != alphaAudioSource)
        {
            ReleaseAlphaAudio();
            alphaAudioSource = change.path;
            string? path = AlphaAssets.Resolve(alphaFolder, change.path, ".wav", ".mp3", ".ogg");
            if (path != null)
            {
                try
                {
                    var store = Audio.GetTrackStore(new StorageBackedResourceStore(new NativeStorage(Path.GetDirectoryName(path)!)));
                    alphaAudio = store.Get(Path.GetFileName(path));
                    alphaAudio?.AddAdjustment(AdjustableProperty.Volume, music);
                    alphaAudio?.AddAdjustment(AdjustableProperty.Tempo, rate);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
                {
                    alphaAudio?.Dispose();
                    alphaAudio = null;
                }
            }
            if (alphaAudio == null) Msg("无法打开 Alpha 附加音轨  " + change.path);
        }
        if (alphaAudio is not { IsLoaded: true, Length: > 0 } extra) return;
        double target = AlphaMediaFrame.LocalTime(change, PlaybackTime);
        bool run = Playing && target < extra.Length;
        if (!run && extra.IsRunning) extra.Stop();
        if (target >= extra.Length) { lastAudioTarget = double.NaN; return; }
        bool jump = double.IsNaN(lastAudioTarget) || target < lastAudioTarget - 2 || target > lastAudioTarget + 140;
        bool drift = Math.Abs(target - extra.CurrentTime) > (run ? 65 : 2);
        if (jump || drift && (!run || Clock.CurrentTime - lastAudioSync > 200))
        {
            extra.Seek(target);
            lastAudioSync = Clock.CurrentTime;
        }
        lastAudioTarget = target;
        if (run && !extra.IsRunning) extra.Start();
    }
}
