// 桌面预览导出。渲染期间固定全屏舞台，主音轨停在原位置，窗口仍响应取消。
#if !ANDROID
using System.Threading;
using System.Threading.Tasks;
using osu.Game.Graphics.Sprites;

namespace MaiEditor;

public partial class Studio
{
    sealed class MovieExport(PreviewEncoder encoder, EditorDialog dialog, OsuSpriteText status,
        osu.Framework.Graphics.Shapes.Box bar, Note[] selection)
    {
        public readonly PreviewEncoder Encoder = encoder;
        public readonly EditorDialog Dialog = dialog;
        public readonly OsuSpriteText Status = status;
        public readonly osu.Framework.Graphics.Shapes.Box Bar = bar;
        public readonly Note[] Selection = selection;
        public readonly PreviewSurface Surface = new() { RelativeSizeAxes = Axes.Both, Depth = -90 };
        public readonly CancellationTokenSource Cancel = new();
        public Task Worker = null!;
        public PreviewEncoder.Request? Rendering;
        public double WaitingSince;
        public Exception? Error;
        public int LastPercent = -1;
        public int LastEncoded = -1;
    }

    MovieExport? movieExport;

    int MovieFrames()
    {
        double end = Math.Max(0, chart.End + cfg.GlobalOffset);
        if (end > 0) end += 1000;
        if (audioFile.Length > 0)
        {
            if (!Ready || track.Length <= 0) throw new InvalidOperationException(Ui.Tr("请等待音乐加载完成"));
            end = Math.Max(end, track.Length);
        }
        if (!double.IsFinite(end) || end <= 0 || end > int.MaxValue * (1000d / PreviewEncoder.Fps))
            throw new FormatException(Ui.Tr("没有可导出的有效时长"));
        return PreviewEncoder.Frames(end);
    }

    void ExportMovieDialog()
    {
        if (InRoom) throw new InvalidOperationException(Ui.Tr("导出时需要暂停编辑，请先离开协作房间"));
        if (!ReadyToSave()) return;
        if (EditingGesture || full || Reviewing || extensionShelf != null || alphaDesk != null)
            throw new InvalidOperationException(Ui.Tr("请先结束当前操作并返回谱面编辑页"));
        if (VideoAudio.FindFFmpeg() == null)
        {
            var notice = Popup(Ui.Tr("需要 FFmpeg"), 744, 306);
            notice.Caption(Ui.Tr("请使用支持 libx264 和 AAC 的 FFmpeg。"), 30, 112, 19, bright, true);
            notice.Caption(Ui.Tr("将可执行文件放入 MaiEditor 程序目录，或加入系统 PATH 后重启编辑器。"), 30, 162, 16);
            notice.Button(Ui.Tr("知道了"), 574, 234, 140, 46, notice.Close, true);
            notice.Submit = notice.Close;
            return;
        }
        int count = MovieFrames();
        bool song = audioFile.Length > 0, hits = true;
        bool extra = chart.Alpha?.Media.Any(item => item.enabled && item.kind == "audio") == true;
        var d = Popup(Ui.Tr("导出预览视频"), 790, 506);
        d.Caption(title + "    /    " + levels[doc.Level] + "  " + level, 30, 114, 22, bright, true).MaxWidth = 730;
        d.Caption($"MP4    ·    1920 × 1080    ·    60 FPS    ·    H.264    ·    {Stamp(PreviewEncoder.Milliseconds(count))}",
            30, 154, 17, cyan, true);
        d.Card.Add(Block(30, 186, 730, 1, line));
        d.Caption(Ui.Tr("混入音频"), 30, 222, 18, bright, true);
        d.Check(Ui.Tr("曲目原声"), 30, 250, 212, () => song, v => song = v, song);
        d.Check(Ui.Tr("打击音"), 274, 250, 212, () => hits, v => hits = v);
        d.Check(Ui.Tr("Alpha 附加音轨"), 518, 250, 242, () => extra, v => extra = v, extra);
        d.Caption(Ui.Tr("沿用音乐和各音效的音量。全部关闭可导出无声视频。"), 30, 316, 16);
        d.Card.Add(Block(30, 345, 730, 1, line));
        d.Caption(Ui.Tr("按原速渲染当前难度，不显示编辑控件。导出期间暂停编辑，按 Esc 可取消。"), 30, 382, 16);
        d.Actions(Ui.Tr("选择位置"), () =>
        {
            d.Close();
            Browse(FileModeChoice.ExportMovie, path => Scheduler.Add(() => Safe(() =>
                StartMovieExport(path, song, hits, extra))));
        });
    }

    void StartMovieExport(string path, bool song, bool hits, bool extra)
    {
        RequireOffline();
        if (movieExport != null || modal || full) throw new InvalidOperationException(Ui.Tr("请先结束当前操作"));
        string command = VideoAudio.FindFFmpeg() ?? throw new FileNotFoundException(Ui.Tr("找不到 FFmpeg，请检查安装位置"));
        string target = Path.GetFullPath(path);
        bool SameFile(string? source) => source != null &&
            string.Equals(target, Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase);
        if (SameFile(moviePath) || chart.Alpha?.Media.Any(m => SameFile(AlphaAssets.Resolve(alphaFolder, m.path, ".mp4"))) == true)
            throw new IOException(Ui.Tr("不能覆盖正在使用的 PV 或 Alpha 视频，请另选文件名"));

        int.TryParse(doc.Get("clock_count"), out int clocks);
        var mix = new PreviewAudio(song ? audioFile : null, (float)music.Value, Path.Combine(AssetRoot, "SFX"),
            hits ? SoundSchedule.Build(chart, clocks) : [], Gain, cfg.GlobalOffset, extra ? chart.Alpha : null, alphaFolder);
        var encoder = new PreviewEncoder(command, target, MovieFrames(), mix);
        if (Playing) Toggle();
        StopSounds();
        ReleaseAlphaAudio();
        var d = Popup(null, 842, 124);
        d.Dim.Alpha = 0;
        d.Card.Y = 430;
        d.Card.Add(Block(0, 0, 842, 124, panel, .97f));
        var status = d.Caption(Ui.Tr("正在准备音频"), 28, 40, 20, bright, true);
        d.Card.Add(Block(28, 81, 612, 8, line));
        var bar = Block(28, 81, 0, 8, cyan);
        d.Card.Add(bar);
        var job = new MovieExport(encoder, d, status, bar, [.. selected]);
        d.Back = job.Cancel.Cancel;
        d.Button(Ui.Tr("取消  Esc"), 670, 37, 144, 50, job.Cancel.Cancel);
        selected.Clear();
        full = true;
        movieExport = job;
        timelineTime = 0;
        stage.Add(job.Surface);
        foreach (var layer in sceneSlot.Children.ToArray())
        {
            sceneSlot.Remove(layer, false);
            job.Surface.Add(layer);
        }
        notesSlot.Remove(ui, false);
        job.Surface.Add(ui);
        alphaSurface.ResetHistory();
        job.Worker = Task.Run(() => encoder.Run(job.Cancel.Token), job.Cancel.Token);
    }

    // 框架会向上取整缓冲尺寸。给浮点乘法留出不足一个像素的余量，避免 7/8 缩放得到 1921 像素。
    static Vector2 MovieBufferScale(float scale) => new(
        (PreviewEncoder.Width - .01f) / (PreviewEncoder.Width * scale),
        (PreviewEncoder.Height - .01f) / (PreviewEncoder.Height * scale));

    void UpdateMovieExport(MovieExport job)
    {
        if (job.Worker.IsCompleted)
        {
            FinishMovieExport(job);
            return;
        }
        var encoder = job.Encoder;
        int done = encoder.Encoded;
        int percent = encoder.AudioPercent;
        if (job.LastEncoded != done || job.LastPercent != percent || job.Cancel.IsCancellationRequested)
        {
            job.LastEncoded = done;
            job.LastPercent = percent;
            job.Bar.Width = 612f * (percent < 100 ? percent / 100f : (float)done / encoder.Count);
            job.Status.Text = job.Cancel.IsCancellationRequested ? Ui.Tr("正在取消…") :
                percent < 100 ? Ui.F($"正在混合音频    ·    {percent}%") :
                Ui.F($"{encoder.Phase}    ·    {done * 100d / encoder.Count:0.0}%    ·    {done} / {encoder.Count} 帧");
        }
        if (job.Cancel.IsCancellationRequested) return;
        try
        {
            W = PreviewEncoder.Width;
            H = PreviewEncoder.Height;
            // 让两个缓冲区的屏幕边界落在整数像素上，窗口缩放不改变输出尺寸。
            float scale = Math.Clamp(MathF.Floor(Math.Min(DrawWidth / W, DrawHeight / H) * 8) / 8, .125f, 1);
            stage.Size = new(W, H);
            stage.Scale = new(scale);
            alphaSurface.FrameBufferScale = job.Surface.FrameBufferScale = MovieBufferScale(scale);
            UpdatePointer();
            var request = encoder.Pending;
            if (request == null && job.Rendering != null || request?.Result.Task.IsCompleted == true) return;
            if (request != null && job.Rendering != request)
            {
                job.Rendering = request;
                job.WaitingSince = Clock.CurrentTime;
                timelineTime = PreviewEncoder.Milliseconds(request.Index);
            }
            if (request != null && Clock.CurrentTime - job.WaitingSince > 20000)
                throw new IOException(Ui.Tr("等候视频解码或读取画面超时，请检查 PV 和 Alpha 素材"));
            backgroundArea.Position = discBackdrop.Position = Vector2.Zero;
            backgroundArea.Size = discBackdrop.Size = stage.Size;
            discBackdrop.Alpha = 1;
            discBackdrop.Colour = Color4.Black;
            SyncBackground();
            SyncAlpha();
            SyncMedia();
            if (PreviewMovie && video != null && (chart.Alpha != null || cfg.Dim < 1) && !video.Settled) return;
            if (!incoming.Settled || !outgoing.Settled) return;
            used = 0;
            beatLayer.Alpha = eachLayer.Alpha = 0;
            DrawDiscScene();
            Finish();
            if (request != null) job.Surface.Capture(request);
        }
        catch (Exception ex)
        {
            job.Error = ex;
            job.Cancel.Cancel();
        }
    }

    void FinishMovieExport(MovieExport job)
    {
        job.Dialog.Close();
        job.Surface.Remove(ui, false);
        notesSlot.Add(ui);
        foreach (var layer in job.Surface.Children.ToArray())
        {
            job.Surface.Remove(layer, false);
            sceneSlot.Add(layer);
        }
        stage.Remove(job.Surface, true);
        selected.UnionWith(job.Selection);
        alphaSurface.FrameBufferScale = Vector2.One;
        alphaSurface.ResetHistory();
        movieExport = null;
        full = false;
        timelineTime = track.CurrentTime;
        bool canceled = job.Cancel.IsCancellationRequested;
        job.Cancel.Dispose();
        var error = job.Error ?? job.Worker.Exception?.GetBaseException();
        if (job.Error == null && !job.Worker.IsCompletedSuccessfully && canceled)
        {
            Msg(Ui.Tr("已取消视频导出"));
            return;
        }
        var result = Popup(error == null ? Ui.Tr("预览视频已导出") : Ui.Tr("视频导出失败"), 804, 306);
        var info = result.Caption(error?.Message ?? job.Encoder.Destination, 30, 117, 17, error == null ? cyan : gold, true);
        info.MaxWidth = 744;
        ((SpriteText)info).Truncate = true;
        result.Caption(error == null ? $"MP4    ·    1080p 60 FPS    ·    {Stamp(PreviewEncoder.Milliseconds(job.Encoder.Count))}" :
            Ui.Tr("请检查 FFmpeg 编码支持、素材文件和磁盘空间。"), 30, 167, 16);
        result.Button(error == null ? Ui.Tr("复制文件路径") : Ui.Tr("复制错误信息"), 30, 216, 184, 46, () =>
        {
            roomClipboard.SetText(error?.Message ?? job.Encoder.Destination);
            result.Status.Text = Ui.Tr("已复制");
        });
        result.Button(Ui.Tr("完成"), 634, 216, 140, 46, result.Close, true);
        result.Submit = result.Close;
    }
}
#endif
