// Windows 上优先使用框架已有的 BASS 和系统音频解码器。Linux 和额外编码使用本机 FFmpeg。
#if !ANDROID
using System.Diagnostics;
using System.Threading;
using ManagedBass;

namespace MaiEditor;

internal sealed class FFmpegUnavailable(string message) : IOException(message);

internal static class VideoAudio
{
    public static void Extract(string video, string target, CancellationToken token, Action<double> report)
    {
        token.ThrowIfCancellationRequested();
        int handle = Bass.CreateStream(video, 0, 0, BassFlags.Decode);
        if (handle != 0)
        {
            try
            {
                var info = Bass.ChannelGetInfo(handle);
                if (info.Channels is 1 or 2)
                {
                    long expected = Bass.ChannelGetLength(handle);
                    using var output = new PcmTrack(target, info.Frequency, info.Channels);
                    var buffer = new byte[128 * 1024];
                    long done = 0;
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        int count = Bass.ChannelGetData(handle, buffer, buffer.Length);
                        if (count < 0 && Bass.LastError == Errors.Ended) break;
                        if (count <= 0) throw new FormatException(Ui.Tr("视频音轨解码中断，请检查文件是否完整"));
                        output.Write(buffer.AsSpan(0, count));
                        done += count;
                        if (expected > 0) report(Math.Min(.99, (double)done / expected));
                    }
                    double delay = 0;
                    if (Path.GetExtension(video) is ".mp4" or ".m4v" or ".mov")
                    {
                        using var source = File.OpenRead(video);
                        delay = MovieTiming.AudioDelay(source, done / (2.0 * info.Frequency * info.Channels));
                    }
                    output.Complete(delay, token);
                    report(1);
                    return;
                }
            }
            finally { Bass.StreamFree(handle); }
        }
        DecodeExternal(video, target, token, report);
    }

    internal static string? FindFFmpeg()
    {
        string name = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
        foreach (string dir in dirs.Prepend(AppContext.BaseDirectory))
        {
            string folder = dir.Trim('"');
            if (!Path.IsPathFullyQualified(folder)) continue;
            string path = Path.Combine(folder, name);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    internal static Process StartFFmpeg(ProcessStartInfo start)
    {
        try
        {
            return Process.Start(start) ?? throw new FFmpegUnavailable(Ui.Tr("无法启动 FFmpeg"));
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new FFmpegUnavailable(Ui.Tr("无法启动 FFmpeg，请检查程序、依赖库及执行权限。"));
        }
    }

    internal static bool MissingLibrary(string message) =>
        message.Contains("error while loading shared libraries", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("error loading shared library", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("symbol lookup error", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("library not loaded:", StringComparison.OrdinalIgnoreCase);

    internal static bool MissingDll(int exitCode) => OperatingSystem.IsWindows() &&
        unchecked((uint)exitCode) is 0xc0000135 or 0xc0000139 or 0xc000007b;

    static void DecodeExternal(string video, string target, CancellationToken token, Action<double> report)
    {
        string command = FindFFmpeg() ?? throw new FFmpegUnavailable(Ui.Tr("系统无法提取音轨，找不到可供尝试的 FFmpeg。"));
        string format = Path.GetExtension(video) switch { ".avi" => "avi", ".webm" or ".mkv" => "matroska", _ => "mov" };
        // 限定本地容器和第一条音轨。不经过 shell，也不接受播放列表或网络协议。
        var start = new ProcessStartInfo(command)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { "-nostdin", "-hide_banner", "-loglevel", "error", "-protocol_whitelist", "file,pipe",
                "-f", format, "-i", video, "-map", "0:a:0", "-vn", "-sn", "-dn", "-af", "aresample=async=1:first_pts=0",
                "-ac", "2", "-ar", "48000", "-f", "s16le", "pipe:1",
                // 校验视频流存在，只取一帧交给空输出，不向 PCM 管道混入画面。
                "-map", "0:v:0", "-c:v", "copy", "-frames:v", "1", "-f", "null", "-" }
        };
        using var process = StartFFmpeg(start);
        bool missing = false;
        process.ErrorDataReceived += (_, e) => { if (e.Data != null && MissingLibrary(e.Data)) missing = true; };
        void Stop()
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
        using var registration = token.Register(Stop);
        try
        {
            process.BeginErrorReadLine();
            using var writer = new PcmTrack(target, 48000, 2);
            var pipe = process.StandardOutput.BaseStream;
            var buffer = new byte[128 * 1024];
            for (int n; (n = pipe.Read(buffer)) > 0;)
            {
                token.ThrowIfCancellationRequested();
                writer.Write(buffer.AsSpan(0, n));
            }
            process.WaitForExit();
            token.ThrowIfCancellationRequested();
            if (missing || MissingDll(process.ExitCode))
                throw new FFmpegUnavailable(Ui.Tr("FFmpeg 依赖库缺失或版本不匹配。"));
            if (process.ExitCode != 0) throw new FormatException(Ui.Tr("视频没有可提取的音轨，或文件已损坏"));
            writer.Complete();
            report(1);
        }
        finally { Stop(); }
    }
}
#endif
