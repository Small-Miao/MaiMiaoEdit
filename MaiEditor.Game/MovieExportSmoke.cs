// 桌面离线导出回归。使用合成的非对称色块和左右声道脉冲，始终关闭测试窗口的音频输出。
#if !ANDROID
using System.Runtime.InteropServices;
using osuTK.Input;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace MaiEditor;

public partial class Studio
{
    void MovieExportSmoke()
    {
        master.Value = 0;
        var w = new WindowChecks(this, "movie", 180000);
        string root = Directory.CreateDirectory(Path.GetFullPath("MaiEditor.VisualTests/movie/" + Guid.NewGuid().ToString("N"))).FullName;
        string song = Path.Combine(root, "音乐 01.wav"), extra = Path.Combine(root, "extra.wav");
        string plain = Path.Combine(root, "普通预览.mp4"), alpha = Path.Combine(root, "Alpha.mp4");
        string pv = Path.Combine(root, "pv.mp4"), bg = Path.Combine(root, "bg.png");
        string intro = Path.Combine(root, "intro.mp4");
        string command = VideoAudio.FindFFmpeg() ?? throw new IOException("测试需要 FFmpeg");
        string source = Path.Combine(root, "maidata.txt");
        MovieExport? last = null;
        int count = 0;
        static void Pulse(string path, int channel)
        {
            using var wave = new PcmTrack(path, 48000, 2);
            var data = new short[48000 * 4];
            for (int i = 0; i < 96000; i++)
                if (i % 12000 < 1200) data[i * 2 + channel] = (short)((i / 32 % 2 == 0 ? 1 : -1) * 10000);
            wave.Write(MemoryMarshal.AsBytes(data.AsSpan()));
            wave.Complete();
        }

        void Verify(string path)
        {
            if (last?.Worker.Exception is { } fault) throw fault.GetBaseException();
            if (last?.Error is { } error)
            {
                var frame = last.Rendering;
                throw new IOException($"导出失败，窗口 {Host.Window?.WindowState}，已编码 {last.Encoder.Encoded}，" +
                    $"请求 {frame?.Index}，排队 {frame != null && last.Surface.Queued(frame)}，已提交 {frame?.Submitted}", error);
            }
            w.Check(last != null && last.Encoder.Encoded == count && new FileInfo(path).Length > 4096, "编码帧数正确，完整写入 MP4");
            double seconds = last!.Encoder.RenderTime.Elapsed.TotalSeconds;
            w.Check(last.Limits == (Host.MaximumDrawHz, Host.MaximumUpdateHz, Host.MaximumInactiveHz), "成功后恢复窗口限帧");
            w.Check(seconds > 0, $"{Path.GetFileName(path)}  {count} 帧  {seconds:0.000} 秒  {count / seconds:0.0} FPS");
            w.Check(!full && !Playing && master.Value == 0 && sceneSlot.Count == 4 && notesSlot.Count == 1, "恢复编辑图层，未触发本机播放");
            w.Check(!Directory.EnumerateFiles(root, ".maieditor-*").Any(), "无临时音频或视频残留");
            dialogs.Peek().Close();
        }

        void CheckStatFrames()
        {
            // 解码首尾帧。纯色 BG 上两张卡片外没有其他内容，计数由 0 变为 4。
            const int width = 960, height = 540, frameBytes = width * height * 3;
            var pixels = new byte[frameBytes * 2];
            using var read = new PreviewProcess(command, false, default, "-threads", "1", "-filter_threads", "1", "-i", plain,
                "-vf", $"select='eq(n,0)+eq(n,{count - 1})',scale={width}:{height}:flags=area",
                "-vsync", "0", "-frames:v", "2", "-threads:v", "1", "-pix_fmt", "rgb24", "-f", "rawvideo", "pipe:1");
            read.Output.ReadExactly(pixels);
            read.Finish();
            bool Card(int x, int bottom, int digits)
            {
                int bright = 0, changed = 0;
                for (int row = 380; row < bottom; row++)
                    for (int col = x; col < x + 101; col++)
                    {
                        int index = (row * width + col) * 3;
                        if (pixels[index] > 145 && pixels[index + 1] > 145) bright++;
                        if (col >= digits && Math.Abs(pixels[index] - pixels[index + frameBytes]) > 65) changed++;
                    }
                return bright > 100 && changed >= 5;
            }
            w.Check(Card(18, 485, 98) && Card(840, 524, 904), "解码成片首尾帧，两侧统计框有文字且数字随进度更新");
        }

        byte[] Decode(string path, params string[] options)
        {
            using var reader = new PreviewProcess(command, false, default, ["-threads", "1", "-filter_threads", "1",
                "-i", path, .. options, "pipe:1"]);
            using var buffer = new MemoryStream();
            reader.Output.CopyTo(buffer);
            reader.Finish();
            return buffer.ToArray();
        }

        void CheckCard()
        {
            const int frameSize = 160 * 90 * 3;
            int lead = last!.Encoder.IntroFrames, audioStart = lead * 800 * 2;
            byte[] Frames(string path) => Decode(path, "-an", "-vf", "scale=160:90:flags=area", "-vsync", "0",
                "-threads:v", "1", "-pix_fmt", "rgb24", "-f", "rawvideo");
            var plainVideo = Frames(alpha);
            var cardVideo = Frames(intro);
            w.Check(cardVideo.Length == frameSize * count && cardVideo.Length - plainVideo.Length == frameSize * lead,
                $"解码确认成片多出 {lead} 帧，正文长度不变");
            double Difference(int i, byte[] reference, int j)
            {
                int delta = 0;
                for (int p = 0; p < frameSize; p++)
                    delta += Math.Abs(cardVideo[i * frameSize + p] - reference[j * frameSize + p]);
                return (double)delta / frameSize;
            }
            // BG 上红下蓝，PV 是彩条。出场时切入转场，完全遮挡后等待谱面首帧揭开。
            w.Check(cardVideo[0] > 65 && cardVideo[2] < 50 && cardVideo[frameSize - 1] > cardVideo[frameSize - 3] + 20 &&
                Difference(26, cardVideo, 0) > 8 && Difference(179, cardVideo, 26) < 3 &&
                Difference(9, cardVideo, 26) > 1, "片头独占 BG，卡片入场后保持至三秒");
            w.Check(Difference(200, cardVideo, 179) > 12 && Difference(250, cardVideo, 0) > 55 &&
                Difference(lead - 12, plainVideo, 0) < 6, "完整转场覆盖后静止在正文第 0 帧，无绿幕残留");
            double error = 0;
            for (int i = lead; i < count; i++)
                error = Math.Max(error, Difference(i, plainVideo, i - lead));
            w.Check(error < 6, $"从第 {lead + 1} 帧逐帧比对原始 PV、Alpha 和统计，最大平均色差 {error:0.00}");
            var a = MemoryMarshal.Cast<byte, short>(Decode(alpha, "-vn", "-f", "s16le").AsSpan());
            var b = MemoryMarshal.Cast<byte, short>(Decode(intro, "-vn", "-f", "s16le").AsSpan());
            int length = (count - lead) * 2 * 800;
            w.Check(a.Length >= length && b.Length >= length + audioStart &&
                !b[..(audioStart - 2048)].ContainsAnyExcept((short)0), "片头无声，保留 AAC 边界的一个编码块");
            for (int channel = 0; channel < 2; channel++)
            {
                double energy = 0, delta = 0;
                for (int i = channel; i < length; i += 2)
                {
                    double x = a[i], d = x - b[i + audioStart];
                    energy += x * x;
                    delta += d * d;
                }
                w.Check(energy > 0 && delta / energy < .08, $"声道 {channel + 1} 按 {audioStart / 2} 个采样对齐曲目、打击音和附加音轨");
            }
        }

        void CheckMix()
        {
            string raw = Path.Combine(root, "mix.pcm");
            // 叠加音频从 250 ms 开始，750 ms 结束。额外偏移 13 ms，覆盖不与缓冲块对齐的切点。
            var mix = new PreviewAudio(song, 1, "", [], Gain, 13, chart.Alpha, root);
            mix.Mix(command, raw, 48000, default, _ => { });
            var data = MemoryMarshal.Cast<byte, short>(File.ReadAllBytes(raw).AsSpan());
            int cut = 263 * 48;
            w.Check(data.Length == 96000 && data[0] > 9000 && data[1] == 0 && data[cut * 2 - 1] == 0 &&
                data[cut * 2 + 1] > 9000 && data[(cut + 12000) * 2 + 1] < -9000 && data[(cut + 24000) * 2 + 1] == 0,
                "关闭打击音后，原声与 Alpha 轨按采样点切换并保留全局偏移");
            File.Delete(raw);
        }

        w.Do(() =>
        {
            var estimate = new PreviewEstimate();
            w.Check(estimate.Remaining(0, 120, 0) == null && estimate.Remaining(1, 120, .1) == null &&
                estimate.Remaining(30, 120, .5) == "00:02" && estimate.Remaining(60, 120, 1) == "00:01" &&
                estimate.Remaining(120, 120, 2) == null && new PreviewEstimate().Remaining(1, 90062, 1) == "25:01:01",
                "ETA 先估算、向上取整、跨小时不回绕，完成时隐藏");
            for (int i = 1; i <= 8; i++)
            {
                float scale = i / 8f;
                var ratio = MovieBufferScale(scale);
                w.Check(MathF.Ceiling(1920 * scale * ratio.X) == 1920 && MathF.Ceiling(1080 * scale * ratio.Y) == 1080,
                    $"窗口 {i}/8 缩放下仍输出 1080p");
            }
            Pulse(song, 0);
            Pulse(extra, 1);
            using (var art = new Image<Rgba32>(320, 180, new Rgba32(210, 24, 21)))
            {
                for (int y = 90; y < 180; y++)
                    for (int x = 0; x < 320; x++)
                        art[x, y] = new Rgba32(25, 55, 180);
                w.Check(CoverScale(art) == 1, "无黑边封面不裁切");
                for (int x = 0; x < art.Width; x++) art[x, 0] = new Rgba32(1, 1, 1);
                w.Check(CoverScale(art) == 1, "单侧深色内容不裁切");
                for (int x = 0; x < art.Width; x++) art[x, art.Height - 1] = new Rgba32(1, 1, 1);
                w.Check(Math.Abs(CoverScale(art) - 180f / 176) < .0001f, "仅为片头裁去成对窄黑边及插值留量");
                art.SaveAsPng(bg);
            }
            using (var video = new PreviewProcess(command, true, default, "-f", "lavfi", "-i", "testsrc2=s=320x180:r=30",
                "-t", "2", "-pix_fmt", "yuv420p", "-c:v", "libx264", pv))
                video.Finish();
            cfg.Dim = 0;
            cfg.FillVideo = true;
            StartDocument(new Document("&title=导出验证\n&inote_5=(120){8},1/5,3b,7,E", source), song, 1);
            LoadBackgroundFiles(bg, pv);
            cfg.VideoBackground = false;
            selected.Add(chart.Notes[0]);
            Seek(500);
        });
        w.Until("主音轨及 BG 已就绪", () => Ready && Math.Abs(Time - 500) < 20 && artwork.Alpha == 1);
        w.Do(() =>
        {
            const string video = " V....D libx264              H.264\n";
            const string aac = " A..... aac                  AAC\n";
            w.Check(PreviewEncoder.MissingEncoders(new StringReader(video + aac), true) == null &&
                PreviewEncoder.CheckEncoders(command, true, default) == null, "正确识别本机 FFmpeg 的 libx264 和 AAC");
            w.Check(PreviewEncoder.MissingEncoders(new StringReader(video), false) == null &&
                PreviewEncoder.MissingEncoders(new StringReader(video), true) == "AAC", "仅在混音时要求 AAC");
            w.Check(PreviewEncoder.MissingEncoders(new StringReader(aac), false) == "libx264" &&
                PreviewEncoder.MissingEncoders(new StringReader(" V....D libx264rgb libx264\n A..... libfdk_aac AAC"), true) == "libx264 + AAC",
                "不误识别名称相似的编码器");
            const string videoFilters = " ... settb V->V\n ... setpts V->V\n ... fps V->V\n ... format V->V\n ... overlay VV->V\n";
            const string key = " ... alphamerge VV->V\n", delay = " T.. adelay A->A\n";
            w.Check(PreviewEncoder.MissingCardFilters(new StringReader(videoFilters + key), false) == null &&
                PreviewEncoder.MissingCardFilters(new StringReader(videoFilters + key), true) == "adelay" &&
                PreviewEncoder.MissingCardFilters(new StringReader(videoFilters + delay), true) == "alphamerge" &&
                PreviewEncoder.MissingCardFilters(new StringReader(videoFilters + key + delay), true) == null,
                "难度卡单独检查透明度合成和补帧滤镜，只有混音才检查 adelay");
            w.Check(MovieTransition.All.All(t => File.Exists(t.FilePath) && t.Rendered(t.Total) == MovieTransition.Samples &&
                t.Rendered(t.Encoded(-1)) == MovieTransition.Samples && t.Encoded(0) == t.Total + 1), "三套转场素材齐全，进度按实际帧数换算");
            w.Check(VideoAudio.MissingLibrary("ffmpeg: error while loading shared libraries: libavcodec.so") &&
                !VideoAudio.MissingLibrary("Invalid data found when processing input"), "区分依赖库缺失和素材损坏");
            // 使用独立的缺失结果，不在窗口和解码线程运行时改写整个进程的 PATH。
            ExportMovieDialog(static () => null);
        });
        w.Shot("help");
        w.Do(() =>
        {
            var card = dialogs.Peek().Card;
            var lines = card.Children.OfType<osu.Game.Graphics.Sprites.OsuSpriteText>().Select(t => t.Text.ToString()).ToArray();
            w.Check(lines.Contains(FFmpegWebsite) && lines.Contains(FFmpegBuilds) &&
                card.Children.OfType<StudioButton>().Count() == 5, "下载提示显示两个完整地址及打开和复制按钮");
            dialogs.Peek().Close();
        });
        foreach (int language in new[] { 1, 2 })
        {
            w.Do(() =>
            {
                int previous = Ui.Language;
                try
                {
                    Ui.Language = language;
                    ShowFFmpegHelp(Ui.F($"当前 FFmpeg 缺少编码器 {"libx264 + AAC"}。"));
                }
                finally { Ui.Language = previous; }
            });
            w.Shot("help-" + language);
            w.Do(() => dialogs.Peek().Close());
        }
        w.Do(ExportMovieDialog);
        w.Shot("options");
        w.Do(() => w.InDialog(80, 271));
        w.Do(() => w.InDialog(346, 271));
        w.Do(() =>
        {
            w.Check(dialogs.Peek().Card.Children.OfType<SettingSwitch>().All(s => !s.Read!()), "关闭两条可用音轨");
            dialogs.Peek().Submit!();
        });
        w.Until("默认使用 MP4 文件名", () => dialogs.Peek().Card.Children.OfType<DialogField>().LastOrDefault()?.Text.EndsWith(".mp4") == true);
        w.Do(() =>
        {
            count = MovieFrames();
            dialogs.Peek().Card.Children.OfType<DialogField>().Last().Text = Path.ChangeExtension(plain, null);
            dialogs.Peek().Submit!();
        });
        w.Until("自动补全 .mp4 后开始导出", () => (last = movieExport) != null);
        w.Until("普通谱面首帧", () => last!.Encoder.Encoded > 0 || last.Worker.IsCompleted);
        w.Until("统计框与 ETA 进入渲染进度", () => last!.Labels.Count > 10 && last.Eta.Text.ToString().StartsWith("ETA") || last!.Worker.IsCompleted);
        w.Shot("progress");
        w.Until("普通谱导出完成", () => movieExport == null);
        w.Do(() =>
        {
            Verify(plain);
            CheckStatFrames();
            w.Check(Math.Abs(Time - 500) < 20 && selected.Contains(chart.Notes[0]), "恢复播放位置和选区");
            cfg.VideoBackground = true;
            StartDocument(new Document("&title=星夜航路    Starbound\n&artist=Orbit Ensemble\n&des=Studio\n" +
                "&des_5=Horizon\n&lv_5=14+\n&inote_5=(120){8},<AUDIO*(True,extra.wav)>1," +
                "<PVOVERLAY*(True,pv.mp4)>3b,<AUDIO*(False)><PVOVERLAY*(False)>7,E", source), song, 3);
            LoadBackgroundFiles(bg, pv);
            Seek(1200);
        });
        w.Until("Alpha 和主视频已就绪", () => Ready && Math.Abs(Time - 1200) < 20 && onAlphaSurface && showingVideo);
        w.Do(() =>
        {
            w.Check(chart.Errors.Count == 0, "Alpha 测试谱可解析");
            CheckMix();
            bool protectedPv = false;
            try { StartMovieExport(pv, true, true, true); }
            catch (IOException) { protectedPv = true; }
            w.Check(protectedPv && movieExport == null, "禁止覆盖源视频");
            count = MovieFrames();
            StartMovieExport(alpha, true, true, true);
            last = movieExport;
        });
        w.Until("Alpha 视频导出完成", () => movieExport == null);
        w.Do(() =>
        {
            Verify(alpha);
            ExportMovieDialog();
        });
        w.Do(() => w.InDialog(76, 385));
        w.Do(() => w.InDialog(480, 386));
        w.Until("PRiSM 转场选择生效", () => cfg.MovieWipe == "PRiSM");
        w.Do(() => w.InDialog(310, 386));
        w.Until("切回 CiRCLE", () => cfg.MovieWipe == "CiRCLE");
        w.Shot("card-options");
        w.Do(() =>
        {
            var dialog = dialogs.Peek();
            w.Check(dialog.Card.Children.OfType<SettingSwitch>().Count(s => s.Read!()) == 4 &&
                dialog.Card.Children.OfType<osu.Game.Graphics.Sprites.OsuSpriteText>()
                .Any(t => t.Text.ToString().Contains(Stamp(PreviewEncoder.Milliseconds(count + 329)))),
                "启用难度卡后时长增加 329 帧，三路音轨仍选中");
            dialog.Submit!();
        });
        w.Until("难度卡导出路径", () => dialogs.Peek().Card.Children.OfType<DialogField>().LastOrDefault()?.Text.EndsWith(".mp4") == true);
        w.Do(() =>
        {
            count += 329;
            dialogs.Peek().Card.Children.OfType<DialogField>().Last().Text = intro;
            dialogs.Peek().Submit!();
        });
        w.Until("勾选片头开始导出", () => (last = movieExport) != null);
        w.Until("片头视频完成", () => movieExport == null);
        w.Do(() =>
        {
            Verify(intro);
            w.Check(last!.Encoder.IntroFrames == 329 && last.Encoder.Rendered(count) == count - 329 + MovieTransition.Samples,
                "静止区间无需重复回读，速度和 ETA 使用实际任务量");
            CheckCard();
            count = MovieFrames();
            StartMovieExport(plain, false, false, false);
            last = movieExport;
        });
        w.Until("已开始临时文件编码", () => last!.Encoder.Encoded >= 2 || last.Worker.IsCompleted);
        w.Do(() => w.Press(Key.Escape), 0);
        w.Until("取消后恢复", () => movieExport == null);
        w.Do(() =>
        {
            w.Check(last!.Limits == (Host.MaximumDrawHz, Host.MaximumUpdateHz, Host.MaximumInactiveHz), "取消后恢复窗口限帧");
            w.Check(!modal && !full && last!.Encoder.Encoded < count && File.Exists(plain) &&
                !Directory.EnumerateFiles(root, "*.bak").Any() && !Directory.EnumerateFiles(root, ".maieditor-*").Any(),
                "Esc 取消保留已有文件并清理编码进程");
            w.Check(!Playing && Math.Abs(Time - 1200) < 20, "取消后保持原位置");
        });
        w.Shot("restored");
        w.Do(() =>
        {
            File.WriteAllText(Path.Combine(root, "broken.wav"), "invalid");
            var broken = new Document("&inote_5=(120){4}1,<AUDIO*(True,broken.wav)>2,E", source);
            StartDocument(broken, null, 3);
            StartMovieExport(plain, false, false, true);
            last = movieExport;
        });
        w.Until("损坏音轨导致导出失败并恢复编辑", () => movieExport == null);
        w.Do(() =>
        {
            w.Check(last!.Limits == (Host.MaximumDrawHz, Host.MaximumUpdateHz, Host.MaximumInactiveHz), "失败后恢复窗口限帧");
            w.Check(last.Worker.IsFaulted && !full && modal && File.Exists(plain) &&
                !Directory.EnumerateFiles(root, "*.bak").Any() && !Directory.EnumerateFiles(root, ".maieditor-*").Any(),
                "失败显示错误，旧文件和编辑状态保留");
            dialogs.Peek().Close();
        });
        if (args.Contains("--movie-effects"))
        {
            string silent = Path.Combine(root, "silent.mp4");
            w.Do(() =>
            {
                StartDocument(new Document("&title=无背景谱面\n&des=Studio\n&lv_6=13+\n&inote_6=(128){8}135,E"), null, 1);
                w.Check(backdrop == null && MuriAnalyzer.Check(chart).Count > 0 && ReadyToSave(), "无理警告不阻止导出视频");
                count = MovieFrames() + 330;
                StartMovieExport(silent, false, false, false, MovieTransition.All[1]);
                last = movieExport;
            });
            w.Until("无 BG 和无音轨片头完成", () => movieExport == null);
            w.Do(() =>
            {
                Verify(silent);
                StartMovieExport(Path.Combine(root, "universe.mp4"), false, false, false, MovieTransition.All[2]);
                last = movieExport;
            });
            w.Until("UNiVERSE 无声转场完成", () => movieExport == null);
            w.Do(() => Verify(Path.Combine(root, "universe.mp4")));
            string effects = Path.Combine(root, "effects.mp4");
            w.Do(() =>
            {
                cfg.ComposeEffects = false;
                cfg.DesignStats = false;
                StartDocument(new Document(Document.AlphaDemo), null, 1);
                Seek(1120);
                ExportMovieDialog();
                w.Check(dialogs.Peek().Card.Children.OfType<osu.Game.Graphics.Sprites.OsuSpriteText>()
                    .Any(t => t.Text.ToString().Contains("MASTER") && t.Text.ToString().Contains("Alpha")),
                    "导出前说明当前难度及 Alpha");
            });
            w.Shot("effects-options");
            w.Do(() =>
            {
                dialogs.Peek().Close();
                full = true;
            });
            w.Until("全屏预览已加载镜头、字幕与物件特效", () => onAlphaSurface && Math.Abs(Time - 1120) < 2);
            w.Shot("effects-preview");
            w.Do(() =>
            {
                full = false;
                count = MovieFrames();
                StartMovieExport(effects, false, false, false);
                last = movieExport;
            });
            w.Until("自动估算渲染剩余时间", () => last!.Eta.Text.ToString().Contains(':') || last.Worker.IsCompleted);
            w.Do(() => w.Check(last!.Eta.Text.ToString().Contains(':') && last!.Speed.Text.ToString().Contains("FPS") &&
                last.Labels.Any(label => label.Text.ToString() == "Critical Perfect") &&
                last.Labels.Any(label => label.Text.ToString() == "DELUXE Rate") && onAlphaSurface,
                "关闭编排特效和 Design 侧卡后，导出仍有完整 Alpha 和两侧统计框，进度显示速度与 ETA"), 0);
            w.Shot("effects-progress");
            w.Until("完整 Alpha 演出导出完成", () => movieExport == null);
            w.Do(() => Verify(effects));
        }
        w.Run();
    }
}
#endif
