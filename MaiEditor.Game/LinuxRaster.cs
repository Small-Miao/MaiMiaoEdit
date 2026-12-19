#if LINUX
using SkiaSharp;
using SixLabors.ImageSharp;
using Image = SixLabors.ImageSharp.Image;
using SixLabors.ImageSharp.PixelFormats;
using osu.Framework.Graphics.Rendering;

namespace MaiEditor;

// Linux 使用 Skia 绘制静态遮罩。纹理上传和后续逐帧合成仍由 osu!framework 负责。
internal static class LinuxRaster
{
    internal class Brush(D.Color colour) : IDisposable
    {
        public SKPaint Paint { get; } = new() { Color = new SKColor((uint)colour.ToArgb()), IsAntialias = true };
        public void Dispose() => Paint.Dispose();
    }

    internal sealed class SolidBrush(D.Color colour) : Brush(colour);

    internal static class Brushes
    {
        public static readonly Brush White = new(D.Color.White);
    }

    internal sealed class Pen : Brush
    {
        public Pen(D.Color colour, float width) : base(colour)
        {
            Paint.Style = SKPaintStyle.Stroke;
            Paint.StrokeWidth = width;
            Paint.StrokeJoin = SKStrokeJoin.Round;
        }

        public float[] DashPattern
        {
            set
            {
                using var effect = SKPathEffect.CreateDash(value.Select(v => v * Paint.StrokeWidth).ToArray(), 0);
                Paint.PathEffect = effect;
            }
        }
    }

    internal sealed class Graphics(SKCanvas canvas)
    {
        public void TranslateTransform(int x, int y) => canvas.Translate(x, y);
        public void FillEllipse(Brush brush, float x, float y, float w, float h)
            => canvas.DrawOval(SKRect.Create(x, y, w, h), brush.Paint);
        public void RoundRect(int w, int h, int diameter)
            => canvas.DrawRoundRect(SKRect.Create(w, h), diameter / 2f, diameter / 2f, Brushes.White.Paint);

        public void Ring(int size, float width)
        {
            using var pen = new Pen(D.Color.White, width);
            float r = (size - 1) * .5f;
            canvas.DrawCircle(r, r, r - width, pen.Paint);
        }

        public void Text(string text, float size, Brush ink, float x, float y)
        {
            using var face = SKTypeface.FromFamilyName("sans-serif", SKFontStyle.Bold);
            using var font = new SKFont(face, size);
            var metrics = font.Metrics;
            canvas.DrawText(text, x, y - (metrics.Ascent + metrics.Descent) / 2, SKTextAlign.Center, font, ink.Paint);
        }

        public void DrawPolygon(Pen pen, D.PointF[] points) => FillPolygon(pen, points);
        public void FillPolygon(Brush brush, D.PointF[] points)
        {
            using var builder = new SKPathBuilder();
            builder.MoveTo(points[0].X, points[0].Y);
            foreach (var p in points.AsSpan(1)) builder.LineTo(p.X, p.Y);
            builder.Close();
            using var path = builder.Detach();
            canvas.DrawPath(path, brush.Paint);
        }

        public void Progress(string file, int frame)
        {
            using var border = SKBitmap.Decode(file) ?? throw new IOException("无法载入触摸进度贴图");
            if (frame < 96)
            {
                float x = border.Width / 2f, y = border.Height / 2f;
                using var sector = new SKPathBuilder();
                sector.MoveTo(x, y);
                sector.ArcTo(new SKRect(-x, -y, x * 3, y * 3), -90, 360f * frame / 96, false);
                sector.Close();
                using var path = sector.Detach();
                canvas.ClipPath(path, SKClipOperation.Intersect, true);
            }
            canvas.DrawBitmap(border, 0, 0, SKSamplingOptions.Default);
        }

        public void Glyph(string kind)
        {
            if (kind == "tap")
                canvas.DrawCircle(48, 48, 40, Brushes.White.Paint);
            else
            {
                int count = kind == "star" ? 10 : 6;
                var points = new D.PointF[count];
                for (int i = 0; i < count; i++)
                {
                    var p = Geometry.Polar(i * Math.Tau / count, kind == "star" && i % 2 == 1 ? 23 : 40);
                    points[i] = new(48 + p.X, 48 + p.Y);
                }
                using var outline = new Pen(D.Color.White, 7);
                FillPolygon(Brushes.White, points);
                DrawPolygon(outline, points);
            }
            using var cut = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Clear };
            if (kind == "hold")
                canvas.DrawRect(25, 42, 46, 12, cut);
            else
                canvas.DrawCircle(48, 48, kind == "tap" ? 25 : 10, cut);
        }
    }

    // 只读取静态背景的首帧，先限制解码面积。房间与本地预览使用同样的尺寸和像素顺序。
    public static SKBitmap Background(string path)
    {
        using var codec = SKCodec.Create(path) ?? throw new FormatException("无法读取背景图片");
        int w = codec.Info.Width, h = codec.Info.Height;
        if (w is < 1 or > 16384 || h is < 1 or > 16384 || (long)w * h > 64000000)
            throw new FormatException("背景图片尺寸过大");
        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var image = SKBitmap.Decode(codec, info) ?? throw new FormatException("无法解码背景图片");
        if (Math.Max(w, h) <= 4096) return image;
        using (image)
        {
            double scale = 4096d / Math.Max(w, h);
            var target = info.WithSize(Math.Max(1, (int)(w * scale)), Math.Max(1, (int)(h * scale)));
            return image.Resize(target, new SKSamplingOptions(SKFilterMode.Linear)) ?? throw new FormatException("无法缩放背景图片");
        }
    }

    public static void TestImage(string path)
    {
        using var image = new Image<Rgba32>(128, 128, new Rgba32(46, 91, 102));
        image[64, 64] = new Rgba32(255, 127, 80);
        image.SaveAsPng(path);
    }
}

public partial class Studio
{
    Texture Paint(string key, int w, int h, Action<LinuxRaster.Graphics> draw)
    {
        if (cache.TryGetValue(key, out var existing)) return existing;
        using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        draw(new LinuxRaster.Graphics(canvas));
        // osu!framework 要求直通 Alpha，预乘像素直接上传会使抗锯齿边缘变暗。
        using var rgba = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        if (!surface.ReadPixels(rgba.Info, rgba.GetPixels(), rgba.RowBytes, 0, 0))
            throw new InvalidOperationException("无法读取绘制结果");
        return cache[key] = UploadPixels(rgba);
    }

    Texture UploadPixels(SKBitmap rgba)
    {
        var texture = renderer.CreateTexture(rgba.Width, rgba.Height);
        texture.SetData(new TextureUpload(Image.LoadPixelData<Rgba32>(rgba.GetPixelSpan(), rgba.Width, rgba.Height)));
        return texture;
    }
}
#endif
