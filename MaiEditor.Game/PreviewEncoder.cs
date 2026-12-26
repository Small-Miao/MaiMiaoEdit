// 用本机 FFmpeg 做受限文件解码和 MP4 封装。像素只经过管道，取消时保留已有成片。
#if !ANDROID
using System.Diagnostics;
using System.Runtime.InteropServices;
using SixLabors.ImageSharp.Advanced;
using System.Threading;
using System.Threading.Tasks;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace MaiEditor;

internal sealed class PreviewProcess : IDisposable
{
    readonly Process process;
    readonly CancellationToken token;
    readonly CancellationTokenRegistration registration;
    string? lastError;
    bool missingLibrary;

    public PreviewProcess(string command, bool encode, CancellationToken token, params string[] args)
    {
        this.token = token;
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(command)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true,
            RedirectStandardInput = encode, RedirectStandardOutput = !encode,
            ArgumentList = { "-nostdin", "-hide_banner", "-loglevel", "error", "-n" }
        };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        process = VideoAudio.StartFFmpeg(start);
        registration = token.Register(Stop);
        process.ErrorDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            lastError = e.Data[..Math.Min(240, e.Data.Length)];
            if (VideoAudio.MissingLibrary(e.Data)) missingLibrary = true;
        };
        process.BeginErrorReadLine();
    }

    public Stream Input => process.StandardInput.BaseStream;
    public Stream Output => process.StandardOutput.BaseStream;

    public void Finish()
    {
        process.WaitForExit();
        token.ThrowIfCancellationRequested();
        if (missingLibrary || VideoAudio.MissingDll(process.ExitCode))
            throw new FFmpegUnavailable(Ui.Tr("FFmpeg 依赖库缺失或版本不匹配。"));
        if (process.ExitCode != 0)
            throw new IOException(Ui.Tr("FFmpeg 处理失败  ") + (lastError ?? Ui.F($"退出码 {process.ExitCode}")));
    }

    void Stop()
    {
        try { if (!process.HasExited) process.Kill(true); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    public void Dispose()
    {
        registration.Dispose();
        Stop();
        process.WaitForExit();
        process.Dispose();
    }
}

// 每半秒采样一次写入速度，平滑最近数秒的波动。音频准备与最后的封装不计入帧速。
internal sealed class PreviewEstimate
{
    int previous;
    double sampledAt, rate;

    public string? Remaining(int done, int total, double elapsed)
    {
        if (done <= 0 || done >= total || elapsed < .5) return null;
        double seconds = elapsed - sampledAt;
        if (seconds >= .5)
        {
            double sample = (done - previous) / seconds;
            rate = rate <= 0 ? sample : rate + (sample - rate) * (1 - Math.Exp(-seconds / 4));
            previous = done;
            sampledAt = elapsed;
        }
        if (rate <= 0) return null;
        long left = (long)Math.Ceiling((total - done) / rate);
        return left >= 3600 ? $"{left / 3600:00}:{left / 60 % 60:00}:{left % 60:00}" :
            $"{left / 60:00}:{left % 60:00}";
    }
}

internal sealed class PreviewEncoder
{
    public const int Width = 1920, Height = 1080, Fps = 60;
    public const int SampleRate = 48000;
    public const int CardSeconds = 3, CardFrames = CardSeconds * Fps;
    public static int Frames(double milliseconds) => checked((int)Math.Ceiling(milliseconds * Fps / 1000));
    public static double Milliseconds(int frame) => frame * 1000d / Fps;

    // 等待和回读最多预留两帧。编码线程按序消费，写管道时允许 GPU 处理下一帧。
    const int ahead = 2;
    internal sealed class Request(int index)
    {
        public readonly int Index = index;
        public volatile bool Submitted;
        public readonly TaskCompletionSource<Image<Rgba32>> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    readonly Queue<Request> frames = new(ahead);
    public Request? Pending
    {
        get
        {
            lock (frames)
                foreach (var frame in frames)
                    if (!frame.Submitted) return frame;
            return null;
        }
    }
    public volatile int AudioPercent;
    public volatile int Encoded;
    public readonly Stopwatch RenderTime = new();
    public volatile string Phase = Ui.Tr("正在准备音频");
    public readonly int Count;
    public readonly int IntroFrames;
    // 静态片头在绘制线程只占一帧，其余交给编码器复制。速度及 ETA 按实际回读量估算。
    public int Rendered(int outputFrames) => Math.Max(0, outputFrames - Math.Max(0, IntroFrames - 1));
    public readonly string Destination;
    readonly string command;
    readonly PreviewAudio audio;

    public PreviewEncoder(string command, string destination, int count, PreviewAudio audio, bool card)
    {
        if (count <= 0) throw new FormatException(Ui.Tr("谱面时长无效"));
        if (!Path.GetExtension(destination).Equals(".mp4", StringComparison.OrdinalIgnoreCase))
            throw new FormatException(Ui.Tr("请选择 MP4 文件"));
        this.command = command;
        Destination = Path.GetFullPath(destination);
        IntroFrames = card ? CardFrames : 0;
        Count = checked(count + IntroFrames);
        this.audio = audio;
    }

    // 只查询编码器，不打开用户素材。按编码器标识匹配，不能误把 libx264rgb 或描述中的 AAC 算作支持。
    internal static string? MissingEncoders(TextReader list, bool withAudio)
    {
        bool h264 = false, aac = !withAudio;
        while (list.ReadLine() is { } line)
        {
            var fields = line.Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 2 || fields[0].Length != 6) continue;
            if (fields[0][0] == 'V' && fields[1] == "libx264") h264 = true;
            if (fields[0][0] == 'A' && fields[1] == "aac") aac = true;
        }
        return (h264, aac) switch
        {
            (true, true) => null,
            (false, false) => "libx264 + AAC",
            (false, true) => "libx264",
            _ => "AAC"
        };
    }

    internal static string? MissingCardFilters(TextReader list, bool withAudio)
    {
        bool pad = false, delay = !withAudio;
        while (list.ReadLine() is { } line)
        {
            var fields = line.Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 3) continue;
            if (fields[1] == "tpad") pad = true;
            if (fields[1] == "adelay") delay = true;
        }
        if (pad && delay) return null;
        return pad ? "adelay" : delay ? "tpad" : "tpad + adelay";
    }

    public static string? CheckEncoders(string command, bool withAudio, CancellationToken token, bool card = false)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            using var probe = new PreviewProcess(command, false, timeout.Token, "-encoders");
            using var reader = new StreamReader(probe.Output);
            string? missing = MissingEncoders(reader, withAudio);
            probe.Finish();
            if (missing != null) return Ui.F($"当前 FFmpeg 缺少编码器 {missing}。");
            if (!card) return null;
            using var filters = new PreviewProcess(command, false, timeout.Token, "-filters");
            using var names = new StreamReader(filters.Output);
            string? absent = MissingCardFilters(names, withAudio);
            filters.Finish();
            return absent == null ? null : Ui.F($"当前 FFmpeg 缺少片头滤镜 {absent}，可关闭难度卡后重试。");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return Ui.Tr("检查 FFmpeg 超时，请确认安装的程序可用。");
        }
    }

    public void Run(CancellationToken token)
    {
        string prefix = Path.Combine(Path.GetDirectoryName(Destination)!, ".maieditor-" + Guid.NewGuid().ToString("N"));
        string pcm = prefix + ".pcm", output = prefix + ".mp4";
        try
        {
            bool sound = audio.Mix(command, pcm, (long)(Count - IntroFrames) * (SampleRate / Fps), token, p => AudioPercent = p);
            Phase = Ui.Tr("正在逐帧渲染");
            AudioPercent = 100;
            RenderTime.Start();
            try { Encode(output, sound ? pcm : null, token); }
            finally { RenderTime.Stop(); }
            token.ThrowIfCancellationRequested();
            if (new FileInfo(output).Length == 0) throw new IOException(Ui.Tr("FFmpeg 没有生成有效视频"));
            if (File.Exists(Destination))
                File.Replace(output, Destination, Destination + "." + DateTime.Now.ToString("yyyyMMddHHmmssfff") + ".bak");
            else
                File.Move(output, Destination);
        }
        finally
        {
            lock (frames)
            {
                while (frames.TryDequeue(out var frame))
                {
                    // 若晚到的回读未能交付，绘制线程自行释放。已交付但未写入的图像由这里释放。
                    if (!frame.Result.TrySetCanceled() && frame.Result.Task.IsCompletedSuccessfully)
                        frame.Result.Task.Result.Dispose();
                }
            }
            try { File.Delete(pcm); }
            finally { File.Delete(output); }
        }
    }

    void Encode(string output, string? pcm, CancellationToken token)
    {
        List<string> args = ["-f", "rawvideo", "-pixel_format", "rgba", "-video_size", $"{Width}x{Height}",
            "-framerate", Fps.ToString(), "-i", "pipe:0"];
        if (pcm != null)
            args.AddRange(["-f", "s16le", "-ar", SampleRate.ToString(), "-ac", "2", "-i", pcm,
                "-c:a", "aac", "-b:a", "192k"]);
        if (IntroFrames > 0)
        {
            args.AddRange(["-vf", $"tpad=start={IntroFrames - 1}:start_mode=clone"]);
            if (pcm != null)
                args.AddRange(["-af", $"adelay={CardSeconds * 1000}|{CardSeconds * 1000}"]);
        }
        args.AddRange(["-c:v", "libx264", "-preset", "veryfast", "-crf", "17", "-pix_fmt", "yuv420p",
            "-movflags", "+faststart", output]);
        using var encoder = new PreviewProcess(command, true, token, [.. args]);
        // -1 只用于难度卡。正文的第一帧始终从 0 开始，包括 PV 解码、Alpha 事件和统计。
        int first = IntroFrames > 0 ? -1 : 0, end = Count - IntroFrames;
        lock (frames)
            for (int i = first; i < Math.Min(end, first + ahead); i++) frames.Enqueue(new Request(i));
        try
        {
            using (var pipe = encoder.Input)
            {
                for (int index = first; index < end; index++)
                {
                    token.ThrowIfCancellationRequested();
                    Request frame;
                    lock (frames) frame = frames.Peek();
                    using var image = frame.Result.Task.WaitAsync(token).GetAwaiter().GetResult();
                    lock (frames)
                    {
                        frames.Dequeue();
                        if (index + ahead < end) frames.Enqueue(new Request(index + ahead));
                    }
                    if (image.Width != Width || image.Height != Height)
                        throw new IOException(Ui.F($"渲染画面大小异常  {image.Width} × {image.Height}"));
                    // 直接按 ImageSharp 的连续内存段交给 FFmpeg，避免为每帧再复制约 8 MiB。
                    foreach (var segment in image.GetPixelMemoryGroup())
                        pipe.Write(MemoryMarshal.AsBytes(segment.Span));
                    Encoded = index + 1 + IntroFrames;
                }
            }
        }
        catch (IOException)
        {
            // 管道断开时优先报告编码器的错误，比如本机没有 libx264。
            encoder.Finish();
            throw;
        }
        Phase = Ui.Tr("正在封装 MP4");
        encoder.Finish();
    }
}
#endif
