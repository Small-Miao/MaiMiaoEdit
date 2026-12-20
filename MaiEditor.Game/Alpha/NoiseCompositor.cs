// SPDX-License-Identifier: GPL-3.0-only
// 将 Jian04/MajdataViewAlpha 82573f7 的 NoiseZoneImageEffect 适配到 osu!framework 的绘制线程。
using System.Runtime.InteropServices;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Shaders.Types;
using Image = SixLabors.ImageSharp.Image;
using SixLabors.ImageSharp.PixelFormats;
using Matrix = System.Numerics.Matrix3x2;

namespace MaiEditor;

internal sealed class NoiseCompositor : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    record struct Parameters
    {
        public UniformVector4 Stage, Dimensions;
    }

    static readonly float[] weights = GlowWeights();
    readonly IUniformBuffer<Parameters>?[] uniforms = new IUniformBuffer<Parameters>?[weights.Length + 3];
    Texture? fields, pattern;
    NoiseMask? mask;
    IFrameBuffer? composed, ping, pong, output;

    static float[] GlowWeights()
    {
        var rings = Enumerable.Range(1, 6).Reverse().Select(k => MathF.Pow(k, 2.65f)).ToArray();
        float total = rings.Sum();
        return rings.Select(k => k / total).TakeWhile(w => w >= .01f).ToArray();
    }

    const int size = 256;
    Rgba32[]? skinPixels;

    // 只读取应用本地皮肤。谱面、协作房间和网络资源均不能替换这两张全局采样图。
    public void LoadSkin()
    {
        var displacement = AlphaAssets.Resolve(AppContext.BaseDirectory, "Skin/NoiseZone/BlockNoise1.png", ".png");
        var spark = AlphaAssets.Resolve(AppContext.BaseDirectory, "Skin/NoiseZone/PointNoise.png", ".png");
        if (displacement == null || spark == null) return;
        try
        {
            using var first = File.OpenRead(displacement);
            using var second = File.OpenRead(spark);
            skinPixels = ReadPattern(first, second);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or SixLabors.ImageSharp.UnknownImageFormatException or SixLabors.ImageSharp.InvalidImageContentException)
        {
            skinPixels = null;
        }
    }

    internal static Rgba32[]? ReadPattern(Stream displacement, Stream spark)
    {
        var options = new SixLabors.ImageSharp.Formats.DecoderOptions { MaxFrames = 1, SkipMetadata = true };
        var png = SixLabors.ImageSharp.Formats.Png.PngDecoder.Instance;
        bool Matches(Stream file, int side)
        {
            if (file.Length > 1024 * 1024) return false;
            var info = png.Identify(options, file);
            file.Position = 0;
            return info.Width == side && info.Height == side;
        }
        if (!Matches(displacement, size) || !Matches(spark, size / 2)) return null;
        using var block = png.Decode<Rgba32>(options, displacement);
        using var point = png.Decode<Rgba32>(options, spark);
        var pixels = new Rgba32[size * size];
        // Unity 的纹理原点在左下。两张线性纹理均使用最近邻，128 的闪点图每个样本恰好覆盖 2×2。
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
            pixels[y * size + x] = new Rgba32(block[x, size - 1 - y].R, point[x / 2, (size - 1 - y) / 2].R, 0, 255);
        return pixels;
    }

    public Texture Pattern(IRenderer renderer)
    {
        if (pattern != null) return pattern;
        var pixels = skinPixels ?? GeneratePattern();
        skinPixels = null;
        pattern = renderer.CreateTexture(size, size, true, TextureFilteringMode.Nearest);
        pattern.SetData(new TextureUpload(Image.LoadPixelData<Rgba32>(pixels, size, size)));
        return pattern;
    }

    static Rgba32[] GeneratePattern()
    {
        // 两个独立的程序化通道。R 是分层位移噪声，G 是稀疏闪点。不给工程引入游戏原贴图。
        var random = new Random(0x4D4149);
        var values = new float[size * size];
        for (int step = 1; step <= 32; step *= 2)
        {
            int count = size / step;
            float[] samples = new float[count * count];
            for (int i = 0; i < samples.Length; i++) samples[i] = random.NextSingle() - .5f;
            float At(int x, int y) => samples[y % count * count + x % count];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int a = x / step, b = y / step;
                float u = x % step / (float)step, v = y % step / (float)step;
                float left = float.Lerp(At(a, b), At(a, b + 1), v);
                float right = float.Lerp(At(a + 1, b), At(a + 1, b + 1), v);
                values[y * size + x] += float.Lerp(left, right, u) * (step <= 2 ? .06f : step <= 8 ? .22f : .38f);
            }
        }
        var pixels = new Rgba32[values.Length];
        for (int y = 0; y < size; y += 2)
        for (int x = 0; x < size; x += 2)
        {
            float spark = random.NextSingle() < .068f ? .122f + .20f * MathF.Pow(random.NextSingle(), 2) : 0;
            for (int k = 0; k < 4; k++)
            {
                int i = (y + k / 2) * size + x + k % 2;
                pixels[i] = new Rgba32(Math.Clamp(.5f + values[i], 0, 1), spark, 0f, 1f);
            }
        }
        return pixels;
    }

    public IFrameBuffer Composite(IRenderer renderer, IShader shader, IFrameBuffer scene,
                                   NoisePatch[] regions, Matrix projection, double time)
    {
        if (regions.Length == 0) return scene;
        int width = Math.Max(1, (int)scene.Size.X / 8), height = Math.Max(1, (int)scene.Size.Y / 8);
        if (mask == null || mask.Width != width || mask.Height != height)
        {
            fields?.Dispose();
            mask = new(width, height);
            fields = renderer.CreateTexture(width * 2, height, true, TextureFilteringMode.Nearest);
            fields.BypassTextureUploadQueueing = true;
        }
        if (!mask.Fill(regions, projection)) return scene;
        fields!.SetData(new TextureUpload(Image.LoadPixelData<Rgba32>(mask.Data, width * 2, height)));
        var noise = Pattern(renderer);
        composed ??= renderer.CreateFrameBuffer(filteringMode: TextureFilteringMode.Nearest);
        ping ??= renderer.CreateFrameBuffer();
        pong ??= renderer.CreateFrameBuffer();
        output ??= renderer.CreateFrameBuffer();
        var size = new Vector2(width, height);
        int pass = 0;
        renderer.PushScissorState(false);
        try
        {
            renderer.SetBlend(BlendingParameters.None);
            Blit(0, scene, composed, size);
            Blit(1, composed, ping, size * 2);
            // 在像素中心采样以保持硬边，最后一遍只对光晕使用插值。
            for (int i = 0; i < weights.Length; i++)
            {
                Blit(2, ping, pong, size * 2, i == 0 ? 1 : 0, weights[i]);
                (ping, pong) = (pong, ping);
            }
            Blit(3, scene, output, scene.Size, effect: ping);
            return output;
        }
        finally { renderer.PopScissorState(); }

        void Blit(int stage, IFrameBuffer input, IFrameBuffer target, Vector2 targetSize,
                  int first = 0, float weight = 0, IFrameBuffer? effect = null)
        {
            var data = uniforms[pass++] ??= renderer.CreateUniformBuffer<Parameters>();
            data.Data = new()
            {
                Stage = new Vector4((float)time, stage, first, weight),
                Dimensions = new Vector4(scene.Size.X, scene.Size.Y, width, height)
            };
            target.Size = targetSize;
            target.Bind();
            renderer.PushViewport(new RectangleI(0, 0, (int)targetSize.X, (int)targetSize.Y));
            try
            {
                shader.BindUniformBlock("m_Noise", data);
                renderer.BindTexture(fields, 1);
                renderer.BindTexture((effect ?? input).Texture, 2);
                renderer.BindTexture(noise, 3);
                shader.Bind();
                try
                {
                    renderer.DrawFrameBuffer(input, new RectangleF(0, 0, targetSize.X, targetSize.Y),
                        ColourInfo.SingleColour(Color4.White));
                }
                finally { shader.Unbind(); }
            }
            finally
            {
                renderer.PopViewport();
                target.Unbind();
            }
        }
    }

    public void Dispose()
    {
        foreach (var buffer in uniforms) buffer?.Dispose();
        fields?.Dispose();
        pattern?.Dispose();
        composed?.Dispose();
        ping?.Dispose();
        pong?.Dispose();
        output?.Dispose();
    }
}
