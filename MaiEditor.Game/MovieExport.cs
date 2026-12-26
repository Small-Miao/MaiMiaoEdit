// 桌面预览导出。渲染期间固定全屏舞台，主音轨停在原位置，窗口仍响应取消。
#if !ANDROID
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using osu.Game.Graphics.Sprites;

namespace MaiEditor;

public partial class Studio
{
    sealed class MovieExport(PreviewEncoder encoder, EditorDialog dialog, OsuSpriteText status,
        OsuSpriteText speed, OsuSpriteText eta, osu.Framework.Graphics.Shapes.Box bar, Note[] selection, osu.Framework.Threading.Scheduler drawScheduler)
    {
        public readonly PreviewEncoder Encoder = encoder;
        public readonly EditorDialog Dialog = dialog;
        public readonly OsuSpriteText Status = status;
        public readonly OsuSpriteText Speed = speed;
        public readonly OsuSpriteText Eta = eta;
        public readonly PreviewEstimate Estimate = new();
        public (double Draw, double Update, double Inactive) Limits;
        public readonly osu.Framework.Graphics.Shapes.Box Bar = bar;
        public readonly Note[] Selection = selection;
        public readonly PreviewSurface Surface = new(drawScheduler) { RelativeSizeAxes = Axes.Both, Depth = -90 };
        public readonly Container Statistics = new() { RelativeSizeAxes = Axes.Both, Depth = -1 };
        public readonly List<OsuSpriteText> Labels = [];
        public MovieCard? Intro;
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
        // 没有音轨、所有物件都在零拍时，也要给首拍判定保留完整的收尾时间。
        if (end > 0 || chart.Notes.Count != 0) end += 1000;
        if (audioFile.Length > 0)
        {
            if (!Ready || track.Length <= 0) throw new InvalidOperationException(Ui.Tr("请等待音乐加载完成"));
            end = Math.Max(end, track.Length);
        }
        if (!double.IsFinite(end) || end <= 0 || end > int.MaxValue * (1000d / PreviewEncoder.Fps))
            throw new FormatException(Ui.Tr("没有可导出的有效时长"));
        return PreviewEncoder.Frames(end);
    }

    const string FFmpegWebsite = "https://ffmpeg.org/download.html";
    static string FFmpegBuilds => OperatingSystem.IsWindows()
        ? "https://www.gyan.dev/ffmpeg/builds/" : "https://github.com/BtbN/FFmpeg-Builds/releases/latest";

    void ShowFFmpegHelp(string reason)
    {
        var d = Popup(Ui.Tr("FFmpeg 下载与安装"), 850, 460);
        d.Caption(reason, 30, 110, 19, gold, true).MaxWidth = 790;
        d.Caption(Ui.Tr("选择包含 libx264 和 AAC 的完整版本，无需单独下载编码库。"), 30, 146, 16).MaxWidth = 790;
        void Link(int y, string title, string url)
        {
            d.Card.Add(Block(30, y, 790, 1, line));
            d.Caption(title, 30, y + 25, 17, bright, true).MaxWidth = 530;
            d.Caption(url, 30, y + 52, 16, cyan).MaxWidth = 530;
            d.Button(Ui.Tr("打开网页"), 574, y + 17, 115, 42, () =>
            {
                // 仅允许本页固定的 HTTPS 地址，不把输入路径或错误详情传给系统。
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    d.Status.Text = Ui.Tr("无法打开浏览器，请复制链接。");
                }
            });
            d.Button(Ui.Tr("复制链接"), 699, y + 17, 121, 42, () =>
            {
                roomClipboard.SetText(url);
                d.Status.Text = Ui.Tr("链接已复制");
            });
        }
        string package = OperatingSystem.IsWindows() ? "ffmpeg-release-essentials.zip" :
            RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "linuxarm64-gpl.tar.xz" : "linux64-gpl.tar.xz";
        Link(170, Ui.Tr("FFmpeg 官方下载"), FFmpegWebsite);
        Link(248, "libx264 + AAC    ·    " + package, FFmpegBuilds);
        d.Card.Add(Block(30, 326, 790, 1, line));
        d.Caption(Ui.Tr("将可执行文件放入 MaiEditor 程序目录，或加入系统 PATH 后重启编辑器。"), 30, 357, 16).MaxWidth = 790;
        d.Button(Ui.Tr("知道了"), 674, 390, 146, 46, d.Close, true);
        d.Submit = d.Close;
    }

    void ExportMovieDialog() => ExportMovieDialog(VideoAudio.FindFFmpeg);

    void ExportMovieDialog(Func<string?> findFFmpeg)
    {
        if (InRoom) throw new InvalidOperationException(Ui.Tr("导出时需要暂停编辑，请先离开协作房间"));
        if (!ReadyToSave()) return;
        if (EditingGesture || full || Reviewing || extensionShelf != null || alphaDesk != null)
            throw new InvalidOperationException(Ui.Tr("请先结束当前操作并返回谱面编辑页"));
        if (findFFmpeg() == null)
        {
            ShowFFmpegHelp(Ui.Tr("找不到 FFmpeg，请检查安装位置"));
            return;
        }
        int count = MovieFrames();
        bool song = audioFile.Length > 0, hits = true;
        bool extra = chart.Alpha?.Media.Any(item => item.enabled && item.kind == "audio") == true;
        bool card = false;
        var wipe = MovieTransition.All.FirstOrDefault(s => s.Name == cfg.MovieWipe) ?? MovieTransition.All[0];
        var d = Popup(Ui.Tr("导出预览视频"), 790, 608);
        string difficulty = levels[doc.Level] + "  " + level + (chart.Alpha != null ? "    ·    Alpha" : "");
        var titleLabel = d.Caption(title, 30, 114, 22, bright, true);
        titleLabel.MaxWidth = 422;
        ((SpriteText)titleLabel).Truncate = true;
        var badge = d.Caption(difficulty, 760, 114, 20, cyan, true);
        badge.Origin = Anchor.CentreRight;
        badge.MaxWidth = 288;
        ((SpriteText)badge).Truncate = true;
        string Format() => $"MP4    ·    1920 × 1080    ·    60 FPS    ·    H.264    ·    {Stamp(PreviewEncoder.Milliseconds(count + (card ? wipe.Total : 0)))}";
        var format = d.Caption(Format(), 30, 154, 17, cyan, true);
        d.Card.Add(Block(30, 186, 730, 1, line));
        d.Caption(Ui.Tr("混入音频"), 30, 222, 18, bright, true);
        d.Check(Ui.Tr("曲目原声"), 30, 250, 212, () => song, v => song = v, song);
        d.Check(Ui.Tr("打击音"), 274, 250, 212, () => hits, v => hits = v);
        d.Check(Ui.Tr("Alpha 附加音轨"), 518, 250, 242, () => extra, v => extra = v, extra);
        d.Caption(Ui.Tr("沿用音乐和各音效的音量。全部关闭可导出无声视频。"), 30, 316, 16);
        d.Card.Add(Block(30, 345, 730, 1, line));
        var choices = new List<(MovieTransition Style, QuietAction Button)>();
        var hint = d.Caption(Ui.Tr("勾选后可选择转场样式"), 267, 386, 17);
        string description = backdrop != null ? Ui.Tr("使用 BG 展示 3 秒难度卡，完整转场结束后开始播放。") :
            Ui.Tr("未设置 BG。使用纯色背景展示 3 秒难度卡，完整转场结束后开始播放。");
        d.Caption(description, 30, 433, 16).MaxWidth = 730;
        void RefreshCard()
        {
            format.Text = Format();
            hint.Alpha = card ? 0 : 1;
            foreach (var (style, button) in choices)
            {
                button.Alpha = card ? 1 : 0;
                string colour = style.Colour;
                button.Framed(style == wipe
                    ? new EditorTheme.Tone(colour, colour, "151C24", colour, "151C24")
                    : new EditorTheme.Tone(ink, line, colour, EditorTheme.Hover));
            }
        }
        d.Check(Ui.Tr("显示难度卡"), 30, 365, 212, () => card, value => { card = value; RefreshCard(); });
        foreach (var style in MovieTransition.All)
        {
            var button = new QuietAction(style.Name, 267 + 168 * choices.Count, 365, 157, 42, () =>
            {
                if (!card) return;
                wipe = style;
                cfg.MovieWipe = style.Name;
                saveAt = Clock.CurrentTime + 500;
                RefreshCard();
            }, centred: true, size: 18);
            choices.Add((style, button));
            d.Card.Add(button);
        }
        RefreshCard();
        d.Caption(Ui.Tr("离线渲染当前难度及统计框。导出时请勿最小化窗口，按 Esc 可取消。"), 30, 480, 16);
        bool checking = false;
        d.Actions(Ui.Tr("选择位置"), () =>
        {
            if (checking) return;
            var command = findFFmpeg();
            if (command == null) { ShowFFmpegHelp(Ui.Tr("找不到 FFmpeg，请检查安装位置")); return; }
            var options = (song, hits, extra, card, wipe);
            checking = true;
            d.Status.Text = Ui.Tr("正在检查 FFmpeg 编码器…");
            var cancel = new CancellationTokenSource();
            d.Closed += cancel.Cancel;
            _ = Task.Run(() =>
            {
                string? problem;
                try { problem = PreviewEncoder.CheckEncoders(command, options.song || options.hits || options.extra, cancel.Token, options.card); }
                catch (Exception ex) { problem = ex.Message; }
                Scheduler.Add(() =>
                {
                    d.Closed -= cancel.Cancel;
                    cancel.Dispose();
                    checking = false;
                    if (!d.Current) return;
                    d.Status.Text = "";
                    if (options != (song, hits, extra, card, wipe)) { d.Submit!(); return; }
                    if (problem != null) { ShowFFmpegHelp(problem); return; }
                    d.Close();
                    Browse(FileModeChoice.ExportMovie, path => Scheduler.Add(() => Safe(() =>
                        StartMovieExport(path, options.song, options.hits, options.extra, options.card ? options.wipe : null))));
                });
            });
        });
    }

    void StartMovieExport(string path, bool song, bool hits, bool extra, MovieTransition? transition = null)
    {
        RequireOffline();
        if (movieExport != null || modal || full) throw new InvalidOperationException(Ui.Tr("请先结束当前操作"));
        string? command = VideoAudio.FindFFmpeg();
        if (command == null) { ShowFFmpegHelp(Ui.Tr("找不到 FFmpeg，请检查安装位置")); return; }
        string target = Path.GetFullPath(path);
        bool SameFile(string? source) => source != null &&
            string.Equals(target, Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase);
        if (MovieTransition.All.Any(t => SameFile(t.FilePath)))
            throw new IOException(Ui.Tr("不能覆盖转场素材，请另选文件名"));
        if (SameFile(moviePath) || chart.Alpha?.Media.Any(m => SameFile(AlphaAssets.Resolve(alphaFolder, m.path, ".mp4"))) == true)
            throw new IOException(Ui.Tr("不能覆盖正在使用的 PV 或 Alpha 视频，请另选文件名"));

        int.TryParse(doc.Get("clock_count"), out int clocks);
        var mix = new PreviewAudio(song ? audioFile : null, (float)music.Value, Path.Combine(AssetRoot, "SFX"),
            hits ? SoundSchedule.Build(chart, clocks) : [], Gain, cfg.GlobalOffset, extra ? chart.Alpha : null, alphaFolder);
        var encoder = new PreviewEncoder(command, target, MovieFrames(), mix, transition);
        var intro = transition != null ? MovieDifficultyCard() : null;
        if (Playing) Toggle();
        StopSounds();
        ReleaseAlphaAudio();
        var d = Popup(null, 842, 136);
        d.Dim.Alpha = 0;
        d.Card.Y = 430;
        d.Card.Add(Block(0, 0, 842, 136, panel, .97f));
        var status = d.Caption(Ui.Tr("正在准备音频"), 28, 31, 20, bright, true);
        status.MaxWidth = 612;
        var speed = d.Caption("", 28, 69, 18, muted, true);
        var eta = d.Caption("", 640, 69, 19, cyan, true);
        eta.Origin = Anchor.CentreRight;
        d.Card.Add(Block(28, 100, 612, 8, line));
        var bar = Block(28, 100, 0, 8, cyan);
        d.Card.Add(bar);
        var job = new MovieExport(encoder, d, status, speed, eta, bar, [.. selected], Host.DrawThread.Scheduler) { Intro = intro };
        d.Back = job.Cancel.Cancel;
        d.Button(Ui.Tr("取消  Esc"), 670, 43, 144, 50, job.Cancel.Cancel);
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
        job.Surface.Add(job.Statistics);
        if (intro != null) job.Surface.Add(intro);
        alphaSurface.ResetHistory();
        // 仅临时提高窗口刷新上限。用户切到其他应用时避免被后台低帧率拖慢。
        job.Limits = (Host.MaximumDrawHz, Host.MaximumUpdateHz, Host.MaximumInactiveHz);
        Host.MaximumDrawHz = RenderLimit(job.Limits.Draw);
        Host.MaximumUpdateHz = RenderLimit(job.Limits.Update);
        Host.MaximumInactiveHz = RenderLimit(job.Limits.Inactive);
        job.Worker = Task.Run(() => encoder.Run(job.Cancel.Token), job.Cancel.Token);
    }

    static double RenderLimit(double hz) => hz > 0 ? Math.Max(hz, 480) : hz;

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
                done >= encoder.Count ? Ui.Tr("正在封装 MP4") :
                Ui.F($"{encoder.Phase}    ·    {done * 100d / encoder.Count:0.0}%    ·    {done} / {encoder.Count} 帧");
            bool rendering = percent == 100 && done < encoder.Count && !job.Cancel.IsCancellationRequested;
            double elapsed = encoder.RenderTime.Elapsed.TotalSeconds;
            int rendered = encoder.Rendered(done);
            job.Speed.Text = rendering && rendered > 0 && elapsed > 0
                ? $"{rendered / elapsed:0.0} FPS    ·    {rendered / elapsed / PreviewEncoder.Fps:0.00}×" : "";
            job.Eta.Text = rendering ? "ETA    " + (job.Estimate.Remaining(rendered, encoder.Rendered(encoder.Count), elapsed) ?? Ui.Tr("估算中…")) : "";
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
            if (request == null && job.Rendering != null) return;
            if (request != null && job.Rendering != request)
            {
                job.Rendering = request;
                job.WaitingSince = Clock.CurrentTime;
                timelineTime = PreviewEncoder.Milliseconds(Math.Max(0, request.Index));
            }
            if (request != null && Clock.CurrentTime - job.WaitingSince > 20000)
                throw new IOException(Ui.Tr("等候视频解码或读取画面超时，请检查 PV 和 Alpha 素材"));
            if (request != null && job.Surface.Queued(request)) return;
            if (job.Intro != null)
            {
                // 片头不驱动谱面时钟或视频解码。第一帧正文才开始推进滤镜历史和统计。
                if (request == null) return;
                if (request.Index < 0)
                {
                    job.Intro.ShowFrame(MovieTransition.CardTime(request.Index));
                    job.Surface.Capture(request);
                    return;
                }
                job.Intro.Alpha = 0;
            }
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
            shiftX = shiftY = 0;
            DrawDiscScene();
            // 卡片背景使用圆盘外的屏幕坐标。文字只写入导出图层，避免把编辑控件一并录入。
            labelCount = 0;
            DrawPreviewStats();
            for (int i = labelCount; i < job.Labels.Count; i++) job.Labels[i].Alpha = 0;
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
        if (Host.MaximumDrawHz == RenderLimit(job.Limits.Draw)) Host.MaximumDrawHz = job.Limits.Draw;
        if (Host.MaximumUpdateHz == RenderLimit(job.Limits.Update)) Host.MaximumUpdateHz = job.Limits.Update;
        if (Host.MaximumInactiveHz == RenderLimit(job.Limits.Inactive)) Host.MaximumInactiveHz = job.Limits.Inactive;
        job.Dialog.Close();
        if (job.Intro != null) job.Surface.Remove(job.Intro, true);
        job.Surface.Remove(job.Statistics, true);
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
        if (error is FFmpegUnavailable)
        {
            ShowFFmpegHelp(error.Message);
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
