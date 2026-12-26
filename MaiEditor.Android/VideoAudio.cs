// 通过 Android 的本地媒体接口读取默认音轨，不创建播放设备。
using Android.Media;
using System.Diagnostics;

namespace MaiEditor;

internal static class VideoAudio
{
    public static void Extract(string video, string target, CancellationToken token, Action<double> report)
    {
        using var source = new MediaExtractor();
        source.SetDataSource(video);
        bool hasVideo = false;
        for (int i = 0; i < source.TrackCount; i++)
        {
            using var track = source.GetTrackFormat(i);
            if (track.GetString(MediaFormat.KeyMime)?.StartsWith("video/", StringComparison.Ordinal) == true)
            {
                hasVideo = true;
                break;
            }
        }
        if (!hasVideo) throw new FormatException(Ui.Tr("所选文件没有视频画面"));
        for (int i = 0; i < source.TrackCount; i++)
        {
            using var format = source.GetTrackFormat(i);
            string? mime = format.GetString(MediaFormat.KeyMime);
            if (mime?.StartsWith("audio/", StringComparison.Ordinal) != true) continue;
            source.SelectTrack(i);
            using var codec = MediaCodec.CreateDecoderByType(mime) ?? throw new FormatException(Ui.Tr("系统不支持此音轨编码"));
            codec.Configure(format, null, null, MediaCodecConfigFlags.None);
            codec.Start();
            try
            {
                long duration = format.ContainsKey(MediaFormat.KeyDuration) ? format.GetLong(MediaFormat.KeyDuration) : 0;
                Decode(source, codec, duration, target, token, report);
            }
            finally { codec.Stop(); }
            return;
        }
        throw new FormatException(Ui.Tr("视频中没有音轨，请选择带有声音的视频"));
    }

    static void Decode(MediaExtractor source, MediaCodec codec, long duration, string target,
        CancellationToken token, Action<double> report)
    {
        bool eof = false;
        PcmTrack? track = null;
        double delay = 0;
        byte[] data = [];
        using var info = new MediaCodec.BufferInfo();
        var idle = Stopwatch.StartNew();
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (idle.Elapsed.TotalSeconds > 20) throw new FormatException(Ui.Tr("解码音轨超时，请检查视频文件"));
                int index = eof ? -1 : codec.DequeueInputBuffer(10000);
                if (index >= 0)
                {
                    using var input = codec.GetInputBuffer(index) ?? throw new IOException(Ui.Tr("无法读取音轨"));
                    int count = source.ReadSampleData(input, 0);
                    eof = count < 0;
                    codec.QueueInputBuffer(index, 0, Math.Max(0, count), eof ? 0 : source.SampleTime,
                        eof ? MediaCodecBufferFlags.EndOfStream : MediaCodecBufferFlags.None);
                    if (!eof) source.Advance();
                    idle.Restart();
                }
                int frame = codec.DequeueOutputBuffer(info, 10000);
                if (frame < 0) continue;
                try
                {
                    idle.Restart();
                    if (info.Size > 0 && (info.Flags & MediaCodecBufferFlags.CodecConfig) == 0)
                    {
                        if (track == null)
                        {
                            using var output = codec.OutputFormat;
                            if (output.ContainsKey(MediaFormat.KeyPcmEncoding) &&
                                output.GetInteger(MediaFormat.KeyPcmEncoding) != (int)Android.Media.Encoding.Pcm16bit)
                                throw new FormatException(Ui.Tr("音轨未输出 16 位 PCM"));
                            track = new PcmTrack(target, output.GetInteger(MediaFormat.KeySampleRate),
                                output.GetInteger(MediaFormat.KeyChannelCount));
                            delay = Math.Max(0, info.PresentationTimeUs) / 1_000_000d;
                        }
                        using var buffer = codec.GetOutputBuffer(frame) ?? throw new IOException(Ui.Tr("无法读取解码结果"));
                        if (info.Size > 4 * 1024 * 1024) throw new FormatException(Ui.Tr("解码数据块过大"));
                        if (data.Length < info.Size) data = new byte[info.Size];
                        buffer.Position(info.Offset);
                        buffer.Get(data, 0, info.Size);
                        track.Write(data.AsSpan(0, info.Size));
                        if (duration > 0) report(Math.Clamp((double)info.PresentationTimeUs / duration, 0, 1));
                    }
                    if ((info.Flags & MediaCodecBufferFlags.EndOfStream) != 0) break;
                }
                finally { codec.ReleaseOutputBuffer(frame, false); }
            }
            if (track == null) throw new FormatException(Ui.Tr("未解码出音轨，请检查视频"));
            track.Complete(delay, token);
        }
        finally { track?.Dispose(); }
    }
}
