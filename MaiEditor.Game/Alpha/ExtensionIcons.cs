namespace MaiEditor;

public partial class Studio
{
    readonly Dictionary<AlphaTool, Texture> extensionGlyphs = [];

    Texture ExtensionGlyph(AlphaTool tool)
    {
        if (extensionGlyphs.TryGetValue(tool, out var glyph)) return glyph;
        return extensionGlyphs[tool] = Paint("timeline/alpha/" + tool, 96, 96, g => PaintExtension(g, tool));
    }

    static string ExtensionColour(AlphaTool tool) => tool switch
    {
        AlphaTool.Noise => "FF6580",
        AlphaTool.Borrow => "C79BFF",
        AlphaTool.DTap or AlphaTool.DHold or AlphaTool.DSlide => "68F2DC",
        AlphaTool.TouchSlide => "66D8FF",
        AlphaTool.Code or AlphaTool.Orbit or AlphaTool.Reverse or AlphaTool.Loops => "80BDFF",
        AlphaTool.Radius => "A9E98A",
        AlphaTool.Skin => "FFB995",
        _ => cyan
    };

    // 用 16 × 16 的坐标绘制白色蒙版。大轮廓和负形让同轨分行后仍能区分类型。
    static void PaintExtension(Raster.Graphics g, AlphaTool tool)
    {
        const float scale = 6;
        var white = Raster.Brushes.White;
        void Fill(params D.PointF[] points)
        {
            for (int i = 0; i < points.Length; i++)
                points[i] = new(points[i].X * scale, points[i].Y * scale);
            g.FillPolygon(white, points);
        }

        void Disc(float x, float y, float r) =>
            g.FillEllipse(white, (x - r) * scale, (y - r) * scale, r * 2 * scale, r * 2 * scale);

        void Stroke(float width, params D.PointF[] points)
        {
            float r = width / 2;
            var a = points[0];
            Disc(a.X, a.Y, r);
            foreach (var b in points.AsSpan(1))
            {
                float dx = b.X - a.X, dy = b.Y - a.Y;
                float length = MathF.Sqrt(dx * dx + dy * dy);
                if (length <= 0) continue;
                float x = -dy * r / length, y = dx * r / length;
                Fill(new(a.X + x, a.Y + y), new(b.X + x, b.Y + y),
                    new(b.X - x, b.Y - y), new(a.X - x, a.Y - y));
                Disc(b.X, b.Y, r);
                a = b;
            }
        }

        switch (tool)
        {
            case AlphaTool.DTap:
                Stroke(2.65f, new(8, 1.6f), new(14.4f, 8), new(8, 14.4f), new(1.6f, 8), new(8, 1.6f));
                break;
            case AlphaTool.DHold:
                Fill(new(.65f, 6.85f), new(7.1f, .7f), new(8.9f, .7f), new(15.35f, 6.85f));
                Fill(new(.65f, 9.15f), new(15.35f, 9.15f), new(8.9f, 15.3f), new(7.1f, 15.3f));
                break;
            case AlphaTool.DSlide:
                Fill(new(8, 0), new(10.65f, 5.35f), new(16, 8), new(10.65f, 10.65f),
                    new(8, 16), new(5.35f, 10.65f), new(0, 8), new(5.35f, 5.35f));
                break;
            case AlphaTool.Noise:
                // 八角形中留出一条连续的脉冲波形。
                Fill(new(.65f, 7), new(.65f, 5), new(5, .65f), new(11, .65f), new(15.35f, 5),
                    new(15.35f, 7), new(11.3f, 7), new(9.5f, 9.3f), new(6.5f, 2.8f), new(3.7f, 7));
                Fill(new(.65f, 9), new(4.7f, 9), new(6.3f, 6.8f), new(9.1f, 13.3f), new(12.3f, 9),
                    new(15.35f, 9), new(15.35f, 11), new(11, 15.35f), new(5, 15.35f), new(.65f, 11));
                break;
            case AlphaTool.Borrow:
                // 两个斜向链环共用一根连接线。
                Stroke(2.25f, new(6.6f, 4.8f), new(9.4f, 2), new(11, 1.45f), new(12.7f, 1.9f),
                    new(14.1f, 3.3f), new(14.55f, 5), new(14, 6.6f), new(11.2f, 9.4f));
                Stroke(2.25f, new(9.4f, 11.2f), new(6.6f, 14), new(5, 14.55f), new(3.3f, 14.1f),
                    new(1.9f, 12.7f), new(1.45f, 11), new(2, 9.4f), new(4.8f, 6.6f));
                Stroke(2.35f, new(5.45f, 10.55f), new(10.55f, 5.45f));
                break;
            case AlphaTool.TouchSlide:
                Fill(new(1, 3.5f), new(6.5f, .7f), new(6.5f, 6.3f));
                Fill(new(1, 12.5f), new(6.5f, 9.7f), new(6.5f, 15.3f));
                Stroke(2.5f, new(2, 8), new(14, 8));
                Stroke(2.5f, new(10, 3.8f), new(14.3f, 8), new(10, 12.2f));
                break;
            case AlphaTool.Code:
                Stroke(2.1f, new(4.3f, 4), new(1.1f, 8), new(4.3f, 12));
                Stroke(2.1f, new(11.7f, 4), new(14.9f, 8), new(11.7f, 12));
                Stroke(2.2f, new(6.6f, 14.2f), new(9.4f, 1.8f));
                break;
            case AlphaTool.Orbit:
                Stroke(2, new(8, 2), new(5, 2.8f), new(2.8f, 5), new(2, 8), new(2.8f, 11),
                    new(5, 13.2f), new(8, 14), new(11, 13.2f), new(13.2f, 11), new(14, 8));
                Disc(8, 8, 2.1f);
                Disc(12.5f, 3.5f, 2.35f);
                break;
            case AlphaTool.Reverse:
                Stroke(2.6f, new(12.5f, 13.5f), new(12.5f, 6), new(11.5f, 3.5f),
                    new(9, 2), new(7, 2), new(4.5f, 3.5f), new(3.5f, 6), new(3.5f, 10));
                Fill(new(0, 8), new(8, 8), new(3.5f, 14.7f));
                break;
            case AlphaTool.Loops:
                Stroke(2.9f, new(2, 2.8f), new(7, 8), new(2, 13.2f));
                Stroke(2.9f, new(9, 2.8f), new(14, 8), new(9, 13.2f));
                break;
            case AlphaTool.Radius:
                Stroke(2.2f, new(4.1f, 2.2f), new(2.3f, 4.5f), new(1.4f, 8), new(2.3f, 11.5f), new(4.1f, 13.8f));
                Stroke(2.2f, new(11.9f, 2.2f), new(13.7f, 4.5f), new(14.6f, 8), new(13.7f, 11.5f), new(11.9f, 13.8f));
                Disc(8, 8, 2.6f);
                break;
            case AlphaTool.Skin:
                Stroke(2, new(1.6f, 2.5f), new(14.4f, 2.5f), new(14.4f, 13.5f), new(1.6f, 13.5f), new(1.6f, 2.5f));
                Disc(5.45f, 6.2f, 1.55f);
                Fill(new(2, 13.3f), new(6, 9.3f), new(7.4f, 10.6f), new(11, 6.3f), new(14, 10), new(14, 13.3f));
                break;
        }
    }
}
