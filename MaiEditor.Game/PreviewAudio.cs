// 离线混音使用与预览相同的打击音计划，按采样点切分 Alpha 附加音轨。
#if !ANDROID
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace MaiEditor;

internal sealed class PreviewAudio
{
    const int rate = PreviewEncoder.SampleRate, block = 4096;
    readonly string? song;
    readonly float volume;
    readonly string samples;
    readonly List<(long Start, long End, string Name, float Gain)> effects = [];
    readonly List<(long Start, long End, string Path, double Offset)> clips = [];

    static long Sample(double ms) => checked((long)Math.Round(ms * rate / 1000));

    public PreviewAudio(string? song, float volume, string samples, IEnumerable<Cue> cues,
        Func<string, double> gain, int offset, AlphaTimeline? alpha, string? folder)
    {
        this.song = song;
        this.volume = volume;
        this.samples = samples;
        foreach (var cue in cues)
        {
            float level = (float)gain(cue.Name);
            if (level > 0) effects.Add((Sample(cue.Time + offset),
                cue.Until > 0 ? Sample(cue.Until + offset) : long.MaxValue, cue.Name, level));
        }
        if (alpha == null) return;
        var changes = alpha.Media.Where(item => item.kind == "audio").ToArray();
        for (int i = 0; i < changes.Length; i++)
        {
            var item = changes[i];
            if (!item.enabled) continue;
            long start = Sample(item.time * 1000 + offset);
            long end = i + 1 < changes.Length ? Sample(changes[i + 1].time * 1000 + offset) : long.MaxValue;
            if (end <= Math.Max(0, start)) continue;
            string path = AlphaAssets.Resolve(folder, item.path, ".wav", ".ogg", ".mp3")
                ?? throw new FormatException(Ui.Tr("找不到 Alpha 附加音轨  ") + item.path);
            clips.Add((Math.Max(0, start), end, path, item.sourceOffset + Math.Max(0, -start) / (double)rate));
        }
    }

    // 曲目和附加音轨各只有一条处于播放状态。切片只读取当前块中实际相交的部分。
    sealed class Decoder : IDisposable
    {
        readonly PreviewProcess process;
        bool ended;

        public Decoder(string command, string file, double offset, CancellationToken token)
        {
            string format = Path.GetExtension(file).ToLowerInvariant() switch
            {
                ".mp3" => "mp3", ".ogg" => "ogg", ".wav" => "wav", ".flac" => "flac",
                _ => throw new FormatException(Ui.Tr("不支持的音频格式  ") + Path.GetFileName(file))
            };
            process = new PreviewProcess(command, false, token, "-protocol_whitelist", "file,pipe", "-f", format,
                "-ss", Math.Max(0, offset).ToString("0.########", CultureInfo.InvariantCulture), "-i", Path.GetFullPath(file),
                "-map", "0:a:0", "-vn", "-sn", "-dn", "-ac", "2", "-ar", rate.ToString(), "-f", "f32le", "pipe:1");
        }

        public int Read(Span<float> buffer)
        {
            if (ended) return 0;
            var bytes = MemoryMarshal.AsBytes(buffer);
            int n = process.Output.ReadAtLeast(bytes, bytes.Length, false);
            if (n < bytes.Length)
            {
                process.Finish();
                ended = true;
                if (n % 8 != 0) throw new IOException(Ui.Tr("音频数据不完整"));
            }
            return n / sizeof(float);
        }

        public void Dispose() => process.Dispose();
    }

    static void Add(Span<float> output, ReadOnlySpan<float> input, float gain)
    {
        for (int i = 0; i < input.Length; i++) output[i] += input[i] * gain;
    }

    public bool Mix(string command, string path, long length, CancellationToken token, Action<int> report)
    {
        if (song == null && effects.Count == 0 && clips.Count == 0) return false;
        var cache = new Dictionary<string, float[]>();
        var buffer = new float[block * 2];
        foreach (string name in effects.Select(e => e.Name).Distinct())
        {
            token.ThrowIfCancellationRequested();
            using var sound = new Decoder(command, Path.Combine(samples, name + ".wav"), 0, token);
            using var decoded = new MemoryStream();
            int count;
            while ((count = sound.Read(buffer)) > 0)
            {
                if (decoded.Length > 32 * 1024 * 1024) throw new FormatException(Ui.Tr("打击音文件过长  ") + name);
                decoded.Write(MemoryMarshal.AsBytes(buffer.AsSpan(0, count)));
            }
            cache[name] = MemoryMarshal.Cast<byte, float>(decoded.GetBuffer().AsSpan(0, (int)decoded.Length)).ToArray();
        }

        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var music = song == null ? null : new Decoder(command, song, 0, token);
        var mixed = new float[block * 2];
        var pcm = new short[block * 2];
        var active = new List<(long Start, long End, float[] Pcm, float Gain)>();
        int cue = 0, clip = 0;
        Decoder? extra = null;
        try
        {
            for (long pos = 0; pos < length; pos += block)
            {
                token.ThrowIfCancellationRequested();
                long next = Math.Min(pos + block, length);
                int count = (int)(next - pos) * 2;
                Array.Clear(mixed);
                if (music != null)
                    Add(mixed, buffer.AsSpan(0, music.Read(buffer.AsSpan(0, count))), volume);
                while (clip < clips.Count && clips[clip].Start < next)
                {
                    var cut = clips[clip];
                    extra ??= new Decoder(command, cut.Path, cut.Offset, token);
                    long start = Math.Max(cut.Start, pos);
                    int take = (int)(Math.Min(cut.End, next) - start) * 2;
                    int read = extra.Read(buffer.AsSpan(0, take));
                    Add(mixed.AsSpan((int)(start - pos) * 2), buffer.AsSpan(0, read), volume);
                    if (cut.End > next) break;
                    extra.Dispose();
                    extra = null;
                    clip++;
                }
                while (cue < effects.Count && effects[cue].Start < next)
                {
                    var sound = effects[cue++];
                    var data = cache[sound.Name];
                    long end = Math.Min(sound.End, sound.Start + data.Length / 2);
                    if (end > pos) active.Add((sound.Start, end, data, sound.Gain));
                }
                for (int i = active.Count - 1; i >= 0; i--)
                {
                    var sound = active[i];
                    long start = Math.Max(sound.Start, pos);
                    int take = (int)(Math.Min(next, sound.End) - start) * 2;
                    if (take > 0)
                        Add(mixed.AsSpan((int)(start - pos) * 2),
                            sound.Pcm.AsSpan((int)(start - sound.Start) * 2, take), sound.Gain);
                    if (sound.End <= next) active.RemoveAt(i);
                }
                for (int i = 0; i < count; i++)
                    pcm[i] = (short)Math.Clamp(mixed[i] * 32768, short.MinValue, short.MaxValue);
                output.Write(MemoryMarshal.AsBytes(pcm.AsSpan(0, count)));
                report((int)(next * 100 / length));
            }
        }
        finally { extra?.Dispose(); }
        return true;
    }
}
#endif
