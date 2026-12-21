// SPDX-License-Identifier: GPL-3.0-only
// 桌面渲染器与 WebGL 共用位移、闪点和光晕参数，随时间变化的采样留在着色器中。
namespace MaiEditor;

public static class NoisePattern
{
    public static float[] GlowWeights()
    {
        var rings = Enumerable.Range(1, 6).Reverse().Select(k => MathF.Pow(k, 2.65f)).ToArray();
        float total = rings.Sum();
        return rings.Select(k => k / total).TakeWhile(w => w >= .01f).ToArray();
    }

    public const int Size = 256;

    public static byte[] Create()
    {
        // 两个独立的程序化通道。R 是分层位移噪声，G 是稀疏闪点。不给工程引入游戏原贴图。
        var random = new Random(0x4D4149);
        var values = new float[Size * Size];
        for (int step = 1; step <= 32; step *= 2)
        {
            int count = Size / step;
            float[] samples = new float[count * count];
            for (int i = 0; i < samples.Length; i++) samples[i] = random.NextSingle() - .5f;
            float At(int x, int y) => samples[y % count * count + x % count];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int a = x / step, b = y / step;
                float u = x % step / (float)step, v = y % step / (float)step;
                float left = float.Lerp(At(a, b), At(a, b + 1), v);
                float right = float.Lerp(At(a + 1, b), At(a + 1, b + 1), v);
                values[y * Size + x] += float.Lerp(left, right, u) * (step <= 2 ? .06f : step <= 8 ? .22f : .38f);
            }
        }
        var pixels = new byte[values.Length * 4];
        for (int y = 0; y < Size; y += 2)
        for (int x = 0; x < Size; x += 2)
        {
            float spark = random.NextSingle() < .068f ? .122f + .20f * MathF.Pow(random.NextSingle(), 2) : 0;
            for (int k = 0; k < 4; k++)
            {
                int i = (y + k / 2) * Size + x + k % 2;
                pixels[i * 4] = (byte)(Math.Clamp(.5f + values[i], 0, 1) * 255f + .5f);
                pixels[i * 4 + 1] = (byte)(spark * 255f + .5f);
                pixels[i * 4 + 3] = 255;
            }
        }
        return pixels;
    }
}
