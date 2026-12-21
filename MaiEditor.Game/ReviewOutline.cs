#if !ANDROID
#if WEB
using RectangleF = System.Drawing.RectangleF;
#else
using osu.Framework.Graphics.Primitives;
using SixLabors.ImageSharp.PixelFormats;
#endif
namespace MaiEditor;

public partial class Studio
{
    const string changeColour = "49FF88", removedColour = "FF5466";
    const int borderPixels = 5;
    readonly Dictionary<string, Texture[]> outlinedHolds = [];

    // 对皮肤原图的透明通道做一次圆形膨胀。缓存独立的轮廓纹理，保持缩放、旋转和扇形镜像同步。
    Texture ChangeMask(string name)
    {
        string skin = SkinPath(name);
        string key = "review-edge/" + skin;
        if (cache.TryGetValue(key, out var found)) return found;
#if WEB
        var original = Skin(name);
        return cache[key] = new(key, original.Width + 2 * borderPixels, original.Height + 2 * borderPixels);
#else
        using var image = SixLabors.ImageSharp.Image.Load<Rgba32>(skin);
        int w = image.Width + borderPixels * 2, h = image.Height + borderPixels * 2;
        var pixels = new Rgba32[image.Width * image.Height];
        image.CopyPixelDataTo(pixels);
        var mask = new Rgba32[w * h];
        Array.Fill(mask, new Rgba32(255, 255, 255, 0));
        var kernel = new List<(int Offset, float Coverage)>();
        for (int dy = -borderPixels; dy <= borderPixels; dy++)
        for (int dx = -borderPixels; dx <= borderPixels; dx++)
        {
            float coverage = Math.Min(1, borderPixels + .3f - MathF.Sqrt(dx * dx + dy * dy));
            if (coverage > 0) kernel.Add((dy * w + dx, coverage));
        }
        // 只从边界向外扩，不对半透明 Slide 的内部染色。
        int peak = Math.Max(1, (int)pixels.Max(p => p.A));
        int threshold = Math.Max(1, peak / 2);
        for (int i = 0; i < pixels.Length; i++)
        {
            if (pixels[i].A < threshold) continue;
            int x = i % image.Width, y = i / image.Width;
            if (x > 0 && x + 1 < image.Width && y > 0 && y + 1 < image.Height &&
                pixels[i - 1].A >= threshold && pixels[i + 1].A >= threshold &&
                pixels[i - image.Width].A >= threshold && pixels[i + image.Width].A >= threshold) continue;
            int centrePixel = (y + borderPixels) * w + x + borderPixels;
            foreach (var (offset, coverage) in kernel)
            {
                ref var pixel = ref mask[centrePixel + offset];
                pixel = new Rgba32(255, 255, 255, Math.Max(pixel.A, (byte)(255 * coverage)));
            }
        }
        for (int i = 0; i < pixels.Length; i++)
        {
            int index = (i / image.Width + borderPixels) * w + i % image.Width + borderPixels;
            mask[index].A = (byte)(mask[index].A * (peak - pixels[i].A) / peak);
        }
        var texture = renderer.CreateTexture(w, h);
        texture.SetData(new TextureUpload(SixLabors.ImageSharp.Image.LoadPixelData<Rgba32>(mask, w, h)));
        return cache[key] = texture;
#endif
    }

    partial void ChangeEdge(string name, Vector2 position, float width, float angle, float opacity, bool mirror, string colour)
    {
        var edge = ChangeMask(name);
        float unit = width / Skin(name).Width;
        var sprite = Draw(edge, position.X, position.Y, edge.Width * unit, edge.Height * unit, colour, opacity, angle);
        if (mirror) sprite.Scale = new(-1, 1);
    }

    partial void HoldEdge(string name, Vector2 mid, Vector2 dir, float body, float unit, float angle, float opacity, string colour)
    {
        var edge = ChangeMask(name);
        const int slice = 58 + borderPixels;
        string key = SkinPath(name);
        if (!outlinedHolds.TryGetValue(key, out var parts))
        {
            Texture Crop(float y, float h) => edge.Crop(new RectangleF(0, y, edge.Width, h), Axes.None);
            parts = outlinedHolds[key] = [Crop(0, slice), Crop(slice, edge.Height - 2 * slice), Crop(edge.Height - slice, slice)];
        }
        for (int i = 0; i < 3; i++)
        {
            var p = mid + dir * ((1 - i) * (body + slice * unit) / 2);
            Draw(parts[i], p.X, p.Y, edge.Width * unit, i == 1 ? body + .45f : slice * unit, colour, opacity, angle);
        }
    }
}
#endif
