using MajdataEdit;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.IO.Stores;
using osu.Framework.Platform;

namespace MaiEditor;

public partial class Studio
{
    readonly Container alphaVideoArea = new() { Depth = -5 };
    MediaLayer outgoing = new(), incoming = new();
    Track? alphaAudio;
    string? alphaAudioSource;
    double lastAudioSync = double.NegativeInfinity;
    double lastAudioTarget = double.NaN;

    sealed partial class MediaLayer : Container
    {
        public string? Path { get; private set; }
        public ChartVideo? Movie { get; private set; }
        public Sprite? Picture { get; private set; }
        public bool Ready => Picture != null || Movie is { FrameTime: >= 0 } && !ended;
        public bool Settled => ended || Movie == null || Movie.Settled;
        bool ended;

        public void Layout(float radius, Vector2 area, bool fill)
        {
            Movie?.Layout(radius, area, fill, true);
            if (Picture?.Texture != null) Picture.Size = ChartVideo.FrameSize(Picture.Texture, radius, area, fill, true);
        }
        public MediaLayer()
        {
            RelativeSizeAxes = Axes.Both;
        }
        public void Reset()
        {
            Clear();
            Path = null;
            Movie = null;
            Picture = null;
            ended = false;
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
                        app.Msg(Ui.Tr("无法打开 Alpha 视频  ") + Path);
                    }
                }
                else if (app.LocalImage(Path) is { } picture)
                {
                    Add(Picture = new Sprite { Texture = picture, Origin = Anchor.Centre, Anchor = Anchor.Centre });
                }
            }
            Alpha = opacity;
            if (Movie == null) return;
            if (Movie.Failed)
            {
                Clear();
                Movie = null;
                app.Msg(Ui.Tr("Alpha 视频解码失败  ") + Path);
                return;
            }
            double local = AlphaMediaFrame.LocalTime(change, app.VisualTime);
            ended = local >= Movie.Length;
            if (ended)
            {
                Alpha = 0;
                return;
            }
            Movie.Sync(local, app.Clock.CurrentTime);
        }
    }

    void PrepareMedia()
    {
        alphaBackground.Add(alphaVideoArea);
        outgoing.Depth = 1;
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
        var frame = LayerTimeline?.Clips?.Sample(PlaybackTime, VisualTime) ?? default;
#if !ANDROID
        if (movieExport == null)
#endif
            SyncAlphaAudio(frame.Audio);
        bool draw = onAlphaSurface;
        alphaVideoArea.Size = backgroundArea.Size;
        alphaVideoArea.Position = backgroundArea.Position;
        alphaVideoArea.Alpha = draw ? 1 : 0;
        if (draw && ((incoming.Path != null && incoming.Path == frame.Previous?.path && incoming.Path != frame.Overlay?.path)
            || (outgoing.Path != null && outgoing.Path == frame.Overlay?.path && outgoing.Path != frame.Previous?.path)))
        {
            // 切片和反向定位时沿用上一层的解码器及最后一帧，避免为同一视频反复打开文件。
            (outgoing, incoming) = (incoming, outgoing);
            alphaVideoArea.ChangeChildDepth(outgoing, 1);
            alphaVideoArea.ChangeChildDepth(incoming, 0);
        }
        outgoing.Sync(this, draw ? frame.Previous : null, frame.PreviousOpacity);
        incoming.Sync(this, draw ? frame.Overlay : null, frame.OverlayOpacity);
        if (!draw) return;
        // 未就绪、已结束或丢失的媒体不应遮黑主背景。
        if (frame.Overlay != null && !incoming.Ready && outgoing.Ready) outgoing.Alpha = 1;
        if (incoming.Ready || outgoing.Ready) backgroundArea.Alpha *= 1 - frame.Coverage;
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
            if (alphaAudio == null) Msg(Ui.Tr("无法打开 Alpha 附加音轨  ") + change.path);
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
