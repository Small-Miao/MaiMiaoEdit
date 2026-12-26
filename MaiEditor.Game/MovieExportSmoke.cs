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
            if (last?.Error is { } error) throw error;
            w.Check(last != null && last.Encoder.Encoded == count && new FileInfo(path).Length > 4096, "编码帧数正确，完整写入 MP4");
            w.Check(!full && !Playing && master.Value == 0 && sceneSlot.Count == 4 && notesSlot.Count == 1, "恢复编辑图层，未触发本机播放");
            w.Check(!Directory.EnumerateFiles(root, ".maieditor-*").Any(), "无临时音频或视频残留");
            dialogs.Peek().Close();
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
        w.Shot("progress");
        w.Until("普通谱导出完成", () => movieExport == null);
        w.Do(() =>
        {
            Verify(plain);
            w.Check(Math.Abs(Time - 500) < 20 && selected.Contains(chart.Notes[0]), "恢复播放位置和选区");
            cfg.VideoBackground = true;
            StartDocument(new Document("&title=Alpha\n&inote_5=(120){8},<AUDIO*(True,extra.wav)>1," +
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
            StartMovieExport(plain, false, false, false);
            last = movieExport;
        });
        w.Until("已开始临时文件编码", () => last!.Encoder.Encoded >= 2 || last.Worker.IsCompleted);
        w.Do(() => w.Press(Key.Escape), 0);
        w.Until("取消后恢复", () => movieExport == null);
        w.Do(() =>
        {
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
            w.Check(last!.Worker.IsFaulted && !full && modal && File.Exists(plain) &&
                !Directory.EnumerateFiles(root, "*.bak").Any() && !Directory.EnumerateFiles(root, ".maieditor-*").Any(),
                "失败显示错误，旧文件和编辑状态保留");
            dialogs.Peek().Close();
        });
        w.Run();
    }
}
#endif
