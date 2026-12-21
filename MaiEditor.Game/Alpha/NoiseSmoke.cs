#if !ANDROID
namespace MaiEditor;

public partial class Studio
{
    // 统一横屏窗口和毫秒时间点。只读谱面文本，排除本机视频解码和音频时钟的偏差。
    void NoiseFrames()
    {
        const string fixture = "&title=Noise\n&inote_5=(120){4},,XC[4:4]/XE1[4:2],XB1[4:1],,,,,,,,E\n";
        var file = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        var song = new Document(file == null ? fixture : File.ReadAllText(file));
        var times = args.FirstOrDefault(x => x.StartsWith("--times=", StringComparison.Ordinal))?[8..]
            .Split(',').Select(int.Parse).Take(48).ToArray() ?? [780, 1220, 1550, 1780, 2900, 3000];
        var w = new WindowChecks(this, file == null ? "noise" : "noise-chart");
        SetMaster(0);
        w.Do(() =>
        {
            StartDocument(song, null, 1);
            full = true;
            var noise = chart.Notes.Where(n => n.Noise).ToArray();
            w.Check(noise.Length > 0, $"notes={chart.Notes.Count} noise={noise.Length} parseErrors={chart.Errors.Count} end={chart.End:F0}ms");
            var duration = noise.Where(n => n.Hold > 250).Take(30).Select(n => $"{n.Time:F2}+{n.Hold:F2}");
            w.Check(true, $"first={noise[0].Time:F3}ms sustained={string.Join(",",duration)}");
        });
        foreach (var ms in times)
        {
            w.Do(() => Seek(ms));
            w.Until($"settle {ms}", () => Math.Abs(Time - ms) < .5);
            w.Do(() => w.Check(true, $"{ms} warning={noiseFrame.Warnings.Length} active={noiseFrame.Active.Length}"));
            w.Shot(ms.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        w.Run();
    }
}
#endif
