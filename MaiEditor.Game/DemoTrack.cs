// 为初次打开编辑器准备一段和示例谱面同步的原创合成节拍，供校准试听。
namespace MaiEditor;

internal static class DemoTrack
{
    public static string Create(string dir)
    {
        string path = Path.Combine(dir, "Starlight.wav");
        const int sr = 44100, frames = sr * 12;
        if (File.Exists(path) && new FileInfo(path).Length == 44 + frames * 2)
            return path;
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write("RIFF"u8);
        writer.Write(36 + frames * 2);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sr);
        writer.Write(sr * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(frames * 2);
        int[] melody = [0, 7, 12, 14, 16, 14, 7, 12, 5, 9, 12, 16, 19, 16, 12, 7];
        var random = new Random(185);
        for (int i = 0; i < frames; i++)
        {
            double t = (double)i / sr, beat = t < 4.8 ? t * 2.5 : 12 + (t - 4.8) * 3;
            double length = t < 4.8 ? .4 : 1d / 3, b = (beat % 1) * length, dt = (beat % .5) * length;
            double f = 220 * Math.Pow(2, melody[(int)(beat * 2) % melody.Length] / 12d);
            double phase = dt * f * Math.Tau;
            double tone = .25 * (Math.Sin(phase) + .3 * Math.Sin(phase * 2)) * Math.Exp(-16 * dt) * Math.Min(1, dt * 600);
            double kick = .58 * Math.Sin(Math.Tau * (53 * b + 3 * (1 - Math.Exp(-35 * b)))) * Math.Exp(-13 * b);
            double hat = (random.NextDouble() - .5) * .42 * Math.Exp(-93 * dt);
            writer.Write((short)(Math.Clamp(tone + kick + hat, -1, 1) * 28000 * Math.Clamp((11 - t) / 2, 0, 1)));
        }
        return path;
    }
}
