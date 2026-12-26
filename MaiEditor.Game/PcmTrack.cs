// 平台解码器分块写入 16 位 PCM，完成后再补 RIFF 长度，避免在内存中保留整条音轨。
using System.Text;
using System.Threading;
using MaiEditor.Collaboration;

namespace MaiEditor;

internal sealed class PcmTrack : IDisposable
{
    const int header = 44;
    readonly FileStream file;
    readonly int frequency, channels;

    public PcmTrack(string path, int frequency, int channels)
    {
        if (frequency is < 8000 or > 192000 || channels is < 1 or > 2)
            throw new FormatException(Ui.Tr("音轨采样率或声道数不受支持"));
        this.frequency = frequency;
        this.channels = channels;
        file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite);
        file.Position = header;
    }

    public void Write(ReadOnlySpan<byte> samples)
    {
        if (file.Position + samples.Length > MediaInfo.MaxBytes(MediaSlot.Music))
            throw new FormatException(Ui.Tr("提取后的音频超过 256 MiB，请缩短视频"));
        file.Write(samples);
    }

    // 解码器报告的总时长可能包含未输出的片头。以实际 PCM 样本数为准，只在需要时反向分块移动。
    public void Complete(double delay = 0, CancellationToken token = default)
    {
        int size = checked((int)file.Position - header);
        if (size <= 0 || size % (channels * 2) != 0) throw new FormatException(Ui.Tr("视频没有可解码的完整音轨"));
        double bytes = Math.Round(delay * frequency) * channels * 2;
        if (!double.IsFinite(bytes) || bytes < 0 || bytes + size + header > MediaInfo.MaxBytes(MediaSlot.Music))
            throw new FormatException(Ui.Tr("加入片头后音频超过 256 MiB，请缩短视频"));
        if (bytes > 0)
        {
            int padding = (int)bytes;
            var buffer = new byte[128 * 1024];
            for (int remaining = size; remaining > 0;)
            {
                token.ThrowIfCancellationRequested();
                int chunk = Math.Min(remaining, buffer.Length);
                remaining -= chunk;
                file.Position = header + remaining;
                file.ReadExactly(buffer.AsSpan(0, chunk));
                file.Position = header + remaining + padding;
                file.Write(buffer, 0, chunk);
            }
            Array.Clear(buffer);
            file.Position = header;
            for (int remaining = padding; remaining > 0; remaining -= buffer.Length)
            {
                token.ThrowIfCancellationRequested();
                file.Write(buffer, 0, Math.Min(remaining, buffer.Length));
            }
            size += padding;
        }
        file.Position = 0;
        using var writer = new BinaryWriter(file, Encoding.ASCII, true);
        writer.Write("RIFF"u8);
        writer.Write(size + header - 8);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)channels);
        writer.Write(frequency);
        writer.Write(frequency * channels * 2);
        writer.Write((short)(channels * 2));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(size);
    }

    public void Dispose() => file.Dispose();
}
