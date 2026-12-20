using MajdataCore;
#if LINUX
using SkiaSharp;
#endif

namespace MaiEditor;

public partial class Studio
{
    readonly record struct SubtitleKey(string Font, string Text, float Size);
    readonly Dictionary<SubtitleKey, Texture?> subtitleImages = [];
    readonly HashSet<SubtitleKey> activeCaptions = [];
    long subtitlePixels;

    void ReleaseCaptions()
    {
        foreach (var item in captionText) item.Image.Texture = null;
        foreach (var image in subtitleImages.Values) image?.Dispose();
        subtitleImages.Clear();
        activeCaptions.Clear();
        subtitlePixels = 0;
    }

    // 仅解析当前曲包中的字体，不注册到操作系统。缓存按图层实际用到的文字和字号复用。
    Texture? CaptionImage(string font, string text, float size)
    {
        if (font is "" or "Default" || text.Length > 2048) return null;
        var key = new SubtitleKey(font, text, size);
        if (!activeCaptions.Contains(key) && activeCaptions.Count >= 128) return null;
        activeCaptions.Add(key);
        if (subtitleImages.TryGetValue(key, out var image)) return image;
        if (subtitleImages.Count >= 160 || subtitlePixels >= 8_000_000)
        {
            foreach (var pair in subtitleImages.Where(k => !activeCaptions.Contains(k.Key)).ToArray())
            {
                subtitleImages.Remove(pair.Key);
                if (pair.Value == null) continue;
                subtitlePixels -= pair.Value.Width * pair.Value.Height;
                pair.Value.Dispose();
            }
            if (subtitlePixels >= 8_000_000) return null;
        }
        subtitleImages[key] = null;
        string? family = font switch
        {
            "CascadiaMono" => "Cascadia Mono", "CascadiaCode" => "Cascadia Code",
            "MicrosoftYaHei" => "Microsoft YaHei", "NotoSansSC" => "Noto Sans SC",
            "NotoSerifSC" => "Noto Serif SC", "GlobalMonospace" => "monospace",
            "SimSun" or "DengXian" or "Aileron" or "Allerta" => font, _ => null
        };
        string file = font switch { "NotoSansSC" => "NotoSansSC-VF.ttf", "Allerta" => "Allerta-Regular.ttf", _ => font };
        string? path = FontFiles.IsFontFile(file) ? AlphaAssets.Resolve(alphaFolder, file, ".ttf", ".otf", ".ttc") : null;
        if (family == null && path == null) return null;
        try
        {
            if (path != null && new FileInfo(path).Length is <= 0 or > 64 * 1024 * 1024) return null;
            image = RasterCaption(path, family, text, size);
            if (image != null) subtitlePixels += image.Width * image.Height;
            return subtitleImages[key] = image;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
    }

    Texture? RasterCaption(string? path, string? family, string text, float size)
    {
#if WINDOWS
        using var fonts = new D.Text.PrivateFontCollection();
        if (path != null) fonts.AddFontFile(path);
        using var face = path != null ? fonts.Families.FirstOrDefault() :
            family == "monospace" ? D.FontFamily.GenericMonospace : new D.FontFamily(family!);
        if (face == null) return null;
        using var font = new D.Font(face, size, face.IsStyleAvailable(D.FontStyle.Regular) ?
            D.FontStyle.Regular : D.FontStyle.Bold, D.GraphicsUnit.Pixel);
        using var format = D.StringFormat.GenericTypographic;
        format.FormatFlags |= D.StringFormatFlags.MeasureTrailingSpaces | D.StringFormatFlags.NoWrap;
        using var metric = new D.Bitmap(1, 1);
        using var measure = D.Graphics.FromImage(metric);
        var bounds = measure.MeasureString(text, font, 65536, format);
        int width = (int)Math.Ceiling(bounds.Width) + 4, height = (int)Math.Ceiling(bounds.Height) + 4;
        if (width is <= 4 or > 4096 || height is <= 4 or > 1024) return null;
        using var bmp = new D.Bitmap(width, height);
        using (var graphics = D.Graphics.FromImage(bmp))
        {
            graphics.TextRenderingHint = D.Text.TextRenderingHint.AntiAliasGridFit;
            graphics.DrawString(text, font, D.Brushes.White, 2, 2, format);
        }
        using var png = new MemoryStream();
        bmp.Save(png, D.Imaging.ImageFormat.Png);
        png.Position = 0;
        return Load(png);
#elif LINUX
        using var face = path == null ? SKTypeface.FromFamilyName(family) : SKTypeface.FromFile(path);
        if (face == null || path == null && family != "monospace" && !string.Equals(face.FamilyName, family, StringComparison.OrdinalIgnoreCase))
            return null;
        using var font = new SKFont(face, size);
        var metrics = font.Metrics;
        int width = (int)Math.Ceiling(font.MeasureText(text)) + 4;
        int height = (int)Math.Ceiling(metrics.Descent - metrics.Ascent) + 4;
        if (width is <= 4 or > 4096 || height is <= 4 or > 1024) return null;
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (surface == null) return null;
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.White };
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.DrawText(text, 2, 2 - metrics.Ascent, SKTextAlign.Left, font, paint);
        using var rgba = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        return surface.ReadPixels(rgba.Info, rgba.GetPixels(), rgba.RowBytes, 0, 0) ? UploadPixels(rgba) : null;
#else
        return null;
#endif
    }
}
