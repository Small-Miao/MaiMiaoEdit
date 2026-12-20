using SixLabors.ImageSharp.PixelFormats;
using V2 = System.Numerics.Vector2;
using V3 = System.Numerics.Vector3;

namespace MaiEditor;

// 两种风格共用贴图尺寸、锚点和 Hold 的切片边界。只在首次取用时构造 DX 风格的像素。
internal static class DxNoteSkin
{
    public static bool Supports(string name) =>
        (name.StartsWith("tap", StringComparison.Ordinal) ||
         name.StartsWith("star", StringComparison.Ordinal) ||
         name.StartsWith("hold", StringComparison.Ordinal) ||
         name.StartsWith("slide", StringComparison.Ordinal) ||
         name.StartsWith("wifi_", StringComparison.Ordinal) ||
         name.StartsWith("touch", StringComparison.Ordinal)) &&
         !name.Contains("_ex", StringComparison.Ordinal) && !name.EndsWith("_off", StringComparison.Ordinal);

    public static void Draw(string name, SixLabors.ImageSharp.Image<Rgba32> image)
    {
        string kind = name.Split('_')[0];
        bool mine = name.Contains("_mine", StringComparison.Ordinal);
        bool active = name.EndsWith("_on", StringComparison.Ordinal);
        bool twin = name.Contains("_double", StringComparison.Ordinal);
        bool rail = kind == "slide";
        bool star = kind == "star";
        bool hold = kind == "hold";
        bool ring = kind == "tap";
        var (low, high) = mine ? (new V3(76), new V3(207))
            : name.Contains("_break", StringComparison.Ordinal) ? (new V3(255, 45, 8), new V3(255, 209, 8))
            : name.Contains("_each", StringComparison.Ordinal) ? (new V3(255, 149, 0), new V3(255, 245, 25))
            : star || rail ? (new V3(4, 111, 255), new V3(35, 250, 255))
            : (new V3(239, 6, 113), new V3(255, 119, 206));

        int width = image.Width, height = image.Height;
        image.ProcessPixelRows(accessor =>
        {
            for (int y = 0; y < height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (int x = 0; x < width; x++)
                {
                    var p = new V2(x + .5f - width * .5f, y + .5f - height * .5f);
                    if (!ring && !hold && !star && !rail)
                    {
                        // 触摸片、Wi-Fi 和边框沿用各自的方向与遮罩，避免拼接处出现缝隙。
                        var src = row[x];
                        if (src.A == 0) continue;
                        float band = MathF.Abs((p.Y + p.X * .24f) / height + .16f);
                        var rgb = new V3(src.R, src.G, src.B);
                        float luminance = (src.R + src.G + src.B) / 3f;
                        var rich = V3.Lerp(new V3(luminance), rgb, 1.18f) * (.93f - p.Y / height * .19f);
                        row[x] = Pixel(V3.Lerp(rich, white, .43f * Unit(1 - band * 7)), src.A / 255f);
                        continue;
                    }

                    float ax = MathF.Abs(p.X), ay = MathF.Abs(p.Y);
                    if (rail)
                    {
                        float yEdge = height * .397f;
                        float d = p.X + width * .186f - ay * (.375f * width / yEdge);
                        float edge = MathF.Min(yEdge - ay, width * .184f - MathF.Abs(d));
                        var color = V3.Lerp(low, high, Unit(.86f - d / width * 2.35f));
                        color = V3.Lerp(color, white, .68f * Unit((2.1f - edge) * .75f));
                        row[x] = Pixel(color, Unit(edge + .5f));
                        continue;
                    }

                    float distance = star ? StarDistance(p, width, twin)
                        : hold ? HoldDistance(ax, ay, width, height) : p.Length() - width * .346f;
                    float stroke = width * (star ? .060f : .075f);
                    float edgeDistance = stroke - MathF.Abs(distance);
                    float edgeAlpha = Unit(edgeDistance + .5f);
                    float glow = Unit(1 + edgeDistance / (active ? 8 : 4));
                    if (glow == 0) { row[x] = default; continue; }

                    // 内外双高光和斜向反光带。Hold 使用横向光泽，使中段拉长后仍连续。
                    float level = Unit(.52f - distance / (stroke * 2) - p.X / width * .34f);
                    float sheen = hold ? Unit(1 - MathF.Abs(distance / stroke + .13f) * 3)
                        : Unit(1 - MathF.Abs(p.Y + .32f * p.X + height * .16f) / (height * .085f));
                    var fill = V3.Lerp(low, high, level);
                    fill = V3.Lerp(fill, white, .46f * sheen);
                    fill = V3.Lerp(fill, white, Unit(2.64f - edgeDistance));
                    var border = active ? high : new V3(22, 12, 38);
                    row[x] = Pixel(V3.Lerp(border, fill, edgeAlpha), MathF.Max(edgeAlpha, glow * glow * .8f));
                }
            }
        });
    }

    static readonly V3 white = new(255);
    static float Unit(float n) => Math.Clamp(n, 0f, 1f);
    static Rgba32 Pixel(V3 rgb, float alpha) =>
        new((byte)Math.Clamp(rgb.X, 0, 255), (byte)Math.Clamp(rgb.Y, 0, 255), (byte)Math.Clamp(rgb.Z, 0, 255), (byte)(alpha * 255 + .5f));

    static float Segment(V2 point, V2 start, V2 end)
    {
        V2 step = end - start;
        return (point - start - step * Unit(V2.Dot(point - start, step) / step.LengthSquared())).Length();
    }

    static float StarDistance(V2 p, float width, bool twin)
    {
        float corner = MathF.PI / (twin ? 10 : 5);
        float angle = MathF.Abs(MathF.IEEERemainder(MathF.Atan2(p.X, -p.Y), corner * 2));
        var point = new V2(MathF.Sin(angle), MathF.Cos(angle)) * p.Length();
        return Segment(point, new(0, width * .356f),
            new V2(MathF.Sin(corner), MathF.Cos(corner)) * (width * (twin ? .25f : .206f)));
    }

    static float HoldDistance(float x, float y, int width, int height)
    {
        float side = width * .34f, corner = height * .5f - width * .339f;
        if (y < corner) return x - side;
        float tip = height * .5f - width * .144f;
        float d = Segment(new(x, y), new(side, corner), new(0, tip));
        return y < tip - x * (tip - corner) / side ? -d : d;
    }
}
