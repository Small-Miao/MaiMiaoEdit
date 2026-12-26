using A = Android.Graphics;
using osu.Framework.Graphics.Rendering;
using SixLabors.ImageSharp.Processing;

namespace MaiEditor;

// Android 只在首次使用时栅格化遮罩和图标，后续与桌面版共用纹理缓存。
internal static class MobileRaster
{
    internal class Brush : A.Paint
    {
        public Brush(D.Color colour) : base(A.PaintFlags.AntiAlias)
        {
            Color = new A.Color(colour.ToArgb());
        }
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
            SetStyle(Style.Stroke);
            StrokeWidth = width;
            StrokeJoin = Join.Round;
        }
        public float[] DashPattern
        {
            set
            {
                using var dash = new A.DashPathEffect(value.Select(v => v * StrokeWidth).ToArray(), 0);
                SetPathEffect(dash);
            }
        }
    }
    internal sealed class Graphics(A.Canvas canvas)
    {
        public void TranslateTransform(int x, int y) => canvas.Translate(x, y);
        public void FillEllipse(Brush brush, float x, float y, float w, float h)
            => canvas.DrawOval(x, y, x + w, y + h, brush);
        public void RoundRect(int w, int h, int diameter)
            => canvas.DrawRoundRect(0, 0, w, h, diameter / 2f, diameter / 2f, Brushes.White);
        public void Ring(int size, float width)
        {
            using var pen = new Pen(D.Color.White, width);
            float r = (size - 1) * .5f;
            canvas.DrawCircle(r, r, r - width, pen);
        }
        public void Text(string text, float size, Brush ink, float x, float y)
        {
            using var font = new A.Paint(ink) { TextSize = size, TextAlign = A.Paint.Align.Center };
            font.SetTypeface(A.Typeface.DefaultBold);
            canvas.DrawText(text, x, y - (font.Ascent() + font.Descent()) * .5f, font);
        }
        public void DrawPolygon(Pen pen, D.PointF[] points) => FillPolygon(pen, points);
        public void FillPolygon(Brush brush, D.PointF[] points)
        {
            using var path = new A.Path();
            path.MoveTo(points[0].X, points[0].Y);
            foreach (var p in points.AsSpan(1)) path.LineTo(p.X, p.Y);
            path.Close();
            canvas.DrawPath(path, brush);
        }
        public void Progress(string file, int frame)
        {
            using var src = A.BitmapFactory.DecodeFile(file) ?? throw new IOException(Ui.Tr("无法载入触摸进度贴图"));
            using var sector = new A.Path();
            sector.MoveTo(src.Width / 2f, src.Height / 2f);
            sector.ArcTo(-src.Width / 2f, -src.Height / 2f, src.Width * 1.5f, src.Height * 1.5f, -90, 360f * frame / 96, false);
            sector.Close();
            canvas.ClipPath(sector);
            canvas.DrawBitmap(src, 0, 0, null);
        }
        public void Glyph(string kind)
        {
            if (kind == "tap") canvas.DrawCircle(48, 48, 40, Brushes.White);
            else
            {
                int count = kind switch { "star" => 10, "hold" => 6, _ => 4 };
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
            using var cut = new A.Paint(A.PaintFlags.AntiAlias);
            using var clear = new A.PorterDuffXfermode(A.PorterDuff.Mode.Clear!);
            cut.SetXfermode(clear);
            switch (kind)
            {
                case "tap": canvas.DrawCircle(48, 48, 25, cut); break;
                case "hold": canvas.DrawRect(25, 42, 71, 54, cut); break;
                case "star": canvas.DrawCircle(48, 48, 10, cut); break;
                case "touch": canvas.DrawCircle(48, 48, 15, cut); break;
                default:
                    canvas.DrawRect(17, 43, 79, 53, cut);
                    canvas.DrawRect(43, 17, 53, 79, cut);
                    break;
            }
        }
    }
}

public partial class Studio
{
    Texture Paint(string key, int w, int h, Action<MobileRaster.Graphics> draw)
    {
        if (cache.TryGetValue(key, out var existing)) return existing;
        using var bitmap = A.Bitmap.CreateBitmap(w, h, A.Bitmap.Config.Argb8888!);
        using var canvas = new A.Canvas(bitmap);
        draw(new MobileRaster.Graphics(canvas));
        using var output = new MemoryStream();
        bitmap.Compress(A.Bitmap.CompressFormat.Png!, 100, output);
        output.Position = 0;
        return cache[key] = Load(output);
    }

    Texture MobileBackground(string file)
    {
        var info = SixLabors.ImageSharp.Image.Identify(file);
        if (info.Width > 16384 || info.Height > 16384 || (long)info.Width * info.Height > 32000000)
            throw new FormatException(Ui.Tr("背景图片尺寸过大"));
        var image = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(file);
        if (Math.Max(image.Width, image.Height) > 2048)
            image.Mutate(c => c.Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new(2048, 2048) }));
        CaptureCover(image);
        var texture = renderer.CreateTexture(image.Width, image.Height);
        texture.SetData(new TextureUpload(image));
        return texture;
    }
}
