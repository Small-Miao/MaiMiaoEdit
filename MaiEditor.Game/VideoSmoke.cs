using SixLabors.ImageSharp;
namespace MaiEditor;

public partial class Studio
{
    void VideoAudit()
    {
        string root = Path.GetFullPath("MaiEditor.VisualTests/video-" + Path.GetFileName(Path.GetDirectoryName(doc.Path)));
        Directory.CreateDirectory(root);
        var results = new List<string>();
        page = 3;
        cfg.Dim = .15f;
        SetMaster(0);
        void Check(string name, Action next)
        {
            Scheduler.AddDelayed(async () =>
            {
                if (video?.Texture == null)
                    throw new InvalidOperationException("视频无画面");
                double expectedWidth = cfg.FillVideo
                    ? Math.Max(backgroundArea.Width, backgroundArea.Height * video.Texture.DisplayWidth / video.Texture.DisplayHeight)
                    : R * 2 * 1.307925;
                if (Math.Abs(expectedWidth - video.Width) > .1)
                    throw new InvalidOperationException("PV 比例不符");
                double drift = Math.Abs((video?.FrameTime ?? -10000) - Time);
                results.Add($"{name} {Time:0.0} ms  frame={video?.FrameTime:0.0}  drift={drift:0.0}");
                File.WriteAllLines(Path.Combine(root, "video-test.txt"), results);
                using var shot = await Host.TakeScreenshotAsync();
                await shot.SaveAsPngAsync(Path.Combine(root, name + ".png"));
                Scheduler.Add(() =>
                {
                    if (drift > (Playing ? 180 : 90))
                        throw new InvalidOperationException($"视频同步错误 {name} {drift}");
                    next();
                });
            }, 1100);
        }
        void Switch()
        {
            if (Playing)
                Toggle();
            loopA = loopB = -1;
            full = false;
            page = 3;
            if (imagePath == null || moviePath == null)
                throw new InvalidOperationException("未找到背景");
            var decoder = video;
            SetPreview(false, true);
            SetPreview(true, false);
            SyncBackground();
            if (video != decoder || video == null || video.Alpha != 0 || backdrop == null || artwork.Alpha != 1)
                throw new InvalidOperationException("无法在保留视频时显示图片");
            Scheduler.AddDelayed(async () =>
            {
                using var shot = await Host.TakeScreenshotAsync();
                await shot.SaveAsPngAsync(Path.Combine(root, "background.png"));
                Scheduler.Add(Reenable);
            }, 250);
            void Reenable()
            {
                SetPreview(true, true);
                cfg.FillVideo = true;
                Seek(30125);
                Check("reload", () =>
                {
                    if (video != decoder || video!.Alpha != 1 || artwork.Alpha != 0)
                        throw new InvalidOperationException("未复用视频或底图与视频重叠");
                    RemoveBackdrop(true);
                    SyncBackground();
                    if (moviePath != null || video != null || imagePath == null || backdrop == null || artwork.Alpha != 1)
                        throw new InvalidOperationException("移除 PV 后未保留 BG");
                    RemoveBackdrop(false);
                    if (video != null || backdrop != null || imagePath != null)
                        throw new InvalidOperationException("清除背景失败");
                    File.AppendAllText(Path.Combine(root, "video-test.txt"), $"OK Timing={timingChanges.Length}");
                    Exit();
                });
            }
        }
        void LoopTest()
        {
            rate.Value = 1;
            loopA = 20100;
            loopB = 22100;
            Seek(21800);
            Check("loop", () =>
            {
                if (Time < loopA || Time > loopB)
                    throw new InvalidOperationException("循环未生效");
                Switch();
            });
        }
        void PlayTest()
        {
            full = true;
            rate.Value = .5;
            Toggle();
            Check("slow", LoopTest);
        }
        Scheduler.AddDelayed(() =>
        {
            if (Playing)
                Toggle();
            if (video == null || !BackgroundEnabled)
                throw new InvalidOperationException("未载入视频 " + message);
            if (args.Contains("--pv-frame"))
            {
                full = true;
                cfg.Dim = 0;
                Seek(21699.2);
                Check("preview-21699", () =>
                {
                    // 以一比一像素检查视频自身的黑边，不叠加圆盘或统计。
                    ui.Alpha = native.Alpha = 0;
                    cfg.Scale *= video.Texture!.DisplayWidth / (video.Width * stage.Scale.X);
                    Check("frame-21699", Exit);
                });
                return;
            }
            Seek(12375);
            Check("pause", () =>
            {
                double paused = video.FrameTime;
                Check("still", () =>
                {
                    if (paused != video.FrameTime)
                        throw new InvalidOperationException("暂停时视频仍在播放");
                    Seek(12025);
                    Check("back", PlayTest);
                });
            });
        }, 550);
    }
}
