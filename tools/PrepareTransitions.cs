// 离线准备三套 1080p 绿幕。需要 .NET 10 和包含 libx264 的 FFmpeg。
// dotnet run --file tools/PrepareTransitions.cs -- 素材目录 输出目录
// 输入目录下使用 CiRCLE.mp4、PRiSM.mp4、UNiVERSE.mp4。保留帧数，输出仅含彩色和灰度遮罩两个无声视频轨。
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;

if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException();
if (args.Length != 2) throw new ArgumentException("请指定素材目录和新的输出目录");
Directory.CreateDirectory(args[1]);
Pack("CiRCLE", 149, [new(247, 167, 238), new(240, 65, 186), new(232, 0, 149), new(84, 187, 248), new(194, 255, 46), new(255)]);
Pack("PRiSM", 150, [new(255), new(135, 255, 220), new(57, 213, 220), new(206, 148, 250), new(244, 138, 190), new(221, 255, 164), new(246, 194, 175)]);
Pack("UNiVERSE", 150, [new(213, 255, 252), new(76, 191, 237), new(161, 236, 250), new(244, 140, 180), new(251, 244, 115), new(255)]);

static Process FFmpeg(bool read, params string[] args)
{
    var start = new ProcessStartInfo("ffmpeg")
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = read,
        RedirectStandardInput = !read
    };
    foreach (string part in new[] { "-nostdin", "-v", "error", "-n" }.Concat(args))
        start.ArgumentList.Add(part);
    return Process.Start(start) ?? throw new IOException("无法运行 FFmpeg");
}

// 将色键到实测前景色的混合线投影进查找表，恢复半透明图形的颜色，保留星星、薄荷绿和蓝色部分。
static uint[] MakeTable(Vector3[] palette)
{
    Vector3 key = new(15, 206, 76);
    var table = new uint[1 << 24];
    var lines = palette.Select(c => (colour: c, ray: c - key, scale: 1 / Vector3.DistanceSquared(c, key))).ToArray();
    static uint Byte(float v) => (uint)Math.Clamp(v + .5f, 0, 255);
    Parallel.For(0, 256, new ParallelOptions { MaxDegreeOfParallelism = 6 }, b =>
    {
        for (int g = 0; g < 256; g++)
            for (int r = 0; r < 256; r++)
            {
                var p = new Vector3(r, g, b);
                var diff = p - key;
                if (diff.LengthSquared() < 30 * 30)
                    continue;
                float best = float.MaxValue, alpha = 1;
                var foreground = p;
                foreach (var line in lines)
                {
                    float t = Math.Clamp(Vector3.Dot(diff, line.ray) * line.scale, 0, 1);
                    float residual = Vector3.DistanceSquared(diff, t * line.ray);
                    if (residual >= best)
                        continue;
                    alpha = t;
                    best = residual;
                    foreground = line.colour;
                }
                float weight = Math.Clamp((1 - alpha) * 9, 0, 1);
                // 亮色实心图案之间的叠色不能当作绿幕。平滑过渡，避免量化噪声令遮罩闪动。
                float bright = Math.Clamp((222 - r) / 22f, 0, 1) * Math.Clamp((228 - b) / 16f, 0, 1);
                weight *= 1 - (1 - bright) * Math.Clamp((Math.Max(r, b) - g + 6) / 12f, 0, 1);
                weight *= 1 - Math.Clamp((Math.Max(r, b) - g - 4) / 32f, 0, 1) * Math.Clamp((MathF.Sqrt(best) - 14) / 24f, 0, 1);
                if (weight > 0)
                {
                    p = Vector3.Lerp(p, foreground, weight);
                    alpha = 1 + weight * (alpha - 1);
                    alpha *= Math.Clamp((alpha - .12f) / .23f, 0, 1);
                }
                else
                    alpha = 1;
                table[r | g << 8 | b << 16] = Byte(p.X) | Byte(p.Y) << 8 | Byte(p.Z) << 16 | Byte(alpha * 255) << 24;
            }
    });
    return table;
}

void Pack(string name, int frames, Vector3[] palette)
{
    const int width = 1920, height = 1080, count = width * height;
    string src = Path.Combine(args[0], name + ".mp4"), dst = Path.Combine(args[1], name + ".mp4");
    if (!File.Exists(src) || File.Exists(dst))
        throw new IOException("找不到原素材或目标文件已存在 " + name);
    using var decoder = FFmpeg(true, "-i", src, "-map", "0:v:0", "-an", "-fps_mode", "passthrough", "-pix_fmt", "rgba", "-f", "rawvideo", "pipe:1");
    using var encoder = FFmpeg(false, "-f", "rawvideo", "-pix_fmt", "rgba", "-s", "1920x1080", "-r", "60", "-i", "pipe:0",
        "-filter_complex", "[0:v]split[rgb][a];[rgb]format=yuv420p[color];[a]alphaextract,format=yuv420p[matte]",
        "-map", "[color]", "-map", "[matte]", "-an", "-map_metadata", "-1", "-map_chapters", "-1",
        "-c:v", "libx264", "-threads:v:0", "4", "-threads:v:1", "3", "-preset", "fast", "-crf:v:0", "12", "-crf:v:1", "8",
        "-metadata:s:v:0", "handler_name=Colour", "-metadata:s:v:1", "handler_name=Alpha", "-disposition:v:1", "0", "-movflags", "+faststart", dst);
    var table = MakeTable(palette);
    var data = new uint[count];
    var bytes = MemoryMarshal.AsBytes(data.AsSpan());
    using var input = decoder.StandardOutput.BaseStream;
    using (var output = encoder.StandardInput.BaseStream)
    {
        for (int frame = 0; frame < frames; frame++)
        {
            input.ReadExactly(bytes);
            // 三套素材在这些边界之间全屏遮挡，不需要去绿。
            if (frame < 33 || frame > 102)
            {
                for (int i = 0; i < count; i++)
                    data[i] = table[data[i] & 0xffffff];
                // 沿不透明边界补一圈前景色。4:2:0 在色度采样时不会混入透明黑或原绿幕。
                for (int i = width; i < count - width; i++)
                {
                    if (data[i] >= (1u << 24) || i % width is 0 or (width - 1))
                        continue;
                    uint n = Math.Max(Math.Max(data[i - 1], data[i + 1]), Math.Max(data[i - width], data[i + width]));
                    if (n >= (1u << 24))
                        data[i] = n & 0xffffff;
                }
            }
            output.Write(bytes);
        }
        if (input.ReadByte() >= 0)
            throw new InvalidDataException("素材长度或分辨率不匹配");
    }
    decoder.WaitForExit();
    encoder.WaitForExit();
    if (decoder.ExitCode != 0 || encoder.ExitCode != 0)
        throw new IOException("转场转换失败 " + name);
    Console.WriteLine($"{name}  {frames} 帧  {new FileInfo(dst).Length} 字节");
}
