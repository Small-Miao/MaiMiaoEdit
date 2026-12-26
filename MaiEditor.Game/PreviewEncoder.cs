// 用本机 FFmpeg 做受限文件解码和 MP4 封装。像素只经过管道，取消时保留已有成片。
#if !ANDROID
using System.Diagnostics;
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
        process = Process.Start(start) ?? throw new IOException(Ui.Tr("无法启动 FFmpeg"));
        registration = token.Register(Stop);
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data)) lastError = e.Data[..Math.Min(240, e.Data.Length)];
        };
        process.BeginErrorReadLine();
    }

    public Stream Input => process.StandardInput.BaseStream;
    public Stream Output => process.StandardOutput.BaseStream;

    public void Finish()
    {
        process.WaitForExit();
        token.ThrowIfCancellationRequested();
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

internal sealed class PreviewEncoder
{
    public const int Width = 1920, Height = 1080, Fps = 60;
    public const int SampleRate = 48000;
    public static int Frames(double milliseconds) => checked((int)Math.Ceiling(milliseconds * Fps / 1000));
    public static double Milliseconds(int frame) => frame * 1000d / Fps;

    // 每次只交出一个未完成的请求。绘制线程交还图像后，编码线程负责释放。
    internal sealed class Request(int index)
    {
        public readonly int Index = index;
        public readonly TaskCompletionSource<Image<Rgba32>> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public volatile Request? Pending;
    public volatile int AudioPercent;
    public volatile int Encoded;
    public volatile string Phase = Ui.Tr("正在准备音频");
    public readonly int Count;
    public readonly string Destination;
    readonly string command;
    readonly PreviewAudio audio;

    public PreviewEncoder(string command, string destination, int count, PreviewAudio audio)
    {
        if (count <= 0) throw new FormatException(Ui.Tr("谱面时长无效"));
        if (!Path.GetExtension(destination).Equals(".mp4", StringComparison.OrdinalIgnoreCase))
            throw new FormatException(Ui.Tr("请选择 MP4 文件"));
        this.command = command;
        Destination = Path.GetFullPath(destination);
        Count = count;
        this.audio = audio;
    }

    public void Run(CancellationToken token)
    {
        string prefix = Path.Combine(Path.GetDirectoryName(Destination)!, ".maieditor-" + Guid.NewGuid().ToString("N"));
        string pcm = prefix + ".pcm", output = prefix + ".mp4";
        try
        {
            bool sound = audio.Mix(command, pcm, (long)Count * (SampleRate / Fps), token, p => AudioPercent = p);
            Phase = Ui.Tr("正在逐帧渲染");
            AudioPercent = 100;
            Encode(output, sound ? pcm : null, token);
            token.ThrowIfCancellationRequested();
            if (new FileInfo(output).Length == 0) throw new IOException(Ui.Tr("FFmpeg 没有生成有效视频"));
            if (File.Exists(Destination))
                File.Replace(output, Destination, Destination + "." + DateTime.Now.ToString("yyyyMMddHHmmssfff") + ".bak");
            else
                File.Move(output, Destination);
        }
        finally
        {
            Pending = null;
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
        args.AddRange(["-c:v", "libx264", "-preset", "veryfast", "-crf", "17", "-pix_fmt", "yuv420p",
            "-movflags", "+faststart", output]);
        using var encoder = new PreviewProcess(command, true, token, [.. args]);
        byte[] buffer = new byte[Width * Height * 4];
        try
        {
            using (var pipe = encoder.Input)
            {
                for (int index = 0; index < Count; index++)
                {
                    token.ThrowIfCancellationRequested();
                    var frame = new Request(index);
                    using var cancel = token.Register(() => frame.Result.TrySetCanceled(token));
                    Pending = frame;
                    using (var image = frame.Result.Task.GetAwaiter().GetResult())
                    {
                        Pending = null;
                        if (image.Width != Width || image.Height != Height)
                            throw new IOException(Ui.F($"渲染画面大小异常  {image.Width} × {image.Height}"));
                        image.CopyPixelDataTo(buffer);
                    }
                    pipe.Write(buffer);
                    Encoded = index + 1;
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
