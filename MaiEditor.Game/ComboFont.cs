using System.Threading.Tasks;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Text;
using osu.Game.Graphics.Sprites;
#if LINUX
using SkiaSharp;
#endif

namespace MaiEditor;

public partial class Studio
{
    // 只给圆心的两行读数提供字形。普通标签、判定和谱面字幕仍各自使用原来的字库。
    sealed partial class ComboText : OsuSpriteText
    {
        public ComboText() => Shadow = false;
        public ComboGlyphs? Glyphs { get; set; }
        protected override TextBuilder CreateTextBuilder(ITexturedGlyphLookupStore store) =>
            base.CreateTextBuilder(Glyphs ?? store);
    }

    // 参考 ViewX 的 Combo / Combo Header 材质。八个方向共享同一批字形，描边和投影
    // 随字面一起绘制在所有物件下方。使用内置字体回退时同样生效。
    sealed partial class ComboOutline : Container
    {
        readonly ComboText[] strokes = new ComboText[8];
        readonly ComboText shade = new() { Origin = Anchor.Centre, Colour = Color4.Black };
        public ComboOutline()
        {
            Size = Vector2.One;
            Add(shade);
            for (int i = 0; i < strokes.Length; i++)
                Add(strokes[i] = new ComboText { Origin = Anchor.Centre, Colour = Col("DDDDDD") });
        }

        public void Match(ComboText face, bool title)
        {
            Position = face.Position;
            Scale = face.Scale;
            if (shade.Text == face.Text && shade.Font.Equals(face.Font) && shade.Glyphs == face.Glyphs) return;
            float size = face.Font.Size;
            shade.Glyphs = face.Glyphs;
            shade.Font = face.Font;
            shade.Text = face.Text;
            shade.Position = new Vector2(size * (title ? .074f : .052f));
            float radius = Math.Max(.7f, size * (title ? .038f : .024f));
            for (int i = 0; i < strokes.Length; i++)
            {
                var stroke = strokes[i];
                stroke.Glyphs = face.Glyphs;
                stroke.Font = face.Font;
                stroke.Text = face.Text;
                var (sin, cos) = MathF.SinCos(i * MathF.Tau / strokes.Length);
                stroke.Position = new Vector2(cos, sin) * radius;
            }
        }
    }

    const string indicatorCharacters = "0123456789.,%- COMBDXSREAHIVNT";
    // 标题缩小时会采样低分辨率 mip。每格预留透明边距，避免相邻字母在字尾留下细线。
    const int glyphEm = 128, glyphCell = 192, gutter = 20, glyphColumns = 8, glyphBaseline = 132;
    const string comboFamily = "Minimoon";

    sealed class ComboGlyphs : ITexturedGlyphLookupStore, IDisposable
    {
        readonly Dictionary<char, ITexturedCharacterGlyph> letters = [];
        readonly Texture atlas;

        public ComboGlyphs(Texture image, float[] widths)
        {
            atlas = image;
            float digitWidth = widths.Take(10).Max();
            for (int i = 0; i < widths.Length; i++)
            {
                char c = indicatorCharacters[i];
                // Minimoon 的 1 比其余数字窄。固定数字步进，保留小数点、逗号和标题的自然宽度。
                float advance = char.IsAsciiDigit(c) ? digitWidth : widths[i];
                float x = (advance - widths[i]) / 2 - 4 + glyphEm * .045f;
                const float baseline = glyphEm * .97f;
                var cell = new RectangleF(i % glyphColumns * glyphCell + gutter, i / glyphColumns * glyphCell + gutter,
                    MathF.Ceiling(widths[i]) + 8, glyphCell - 2 * gutter);
                letters[c] = new TexturedCharacterGlyph(
                    new CharacterGlyph(c, x, baseline - glyphBaseline, advance, baseline, null),
                    image.Crop(cell), 1f / glyphEm);
            }
        }

        public ITexturedCharacterGlyph? Get(string? fontName, char character) => letters.GetValueOrDefault(character);
        public Task<ITexturedCharacterGlyph?> GetAsync(string fontName, char character) => Task.FromResult(Get(fontName, character));
        public void Dispose() => atlas.Dispose();
    }

    void PrepareComboFont()
    {
        string bundled = Path.Combine(AssetRoot, "Fonts", "Minimoon.ttf");
        string local = Path.Combine(data, "Fonts", "Minimoon.ttf");
        // 窗口回归只验证构建产物，不借用开发者的私人字体或系统安装。
        string?[] sources = smoke ? [bundled] : [bundled, local, null];
        foreach (string? path in sources)
        {
            try
            {
                if (path != null && (!File.Exists(path) || new FileInfo(path).Length is < 12 or > 4_194_304)) continue;
                if (CreateComboGlyphs(path) is not { } glyphs) continue;
                comboNumber.Glyphs = comboCaption.Glyphs = glyphs;
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.ExternalException)
            {
                // 损坏或未安装时继续查找。所有来源都不可用时由 osu! 的原字库显示。
            }
        }
    }

    // 启动时只上传一张图集，连击与达成率变化时由框架复用字形，不逐帧生成文字贴图。
    ComboGlyphs? CreateComboGlyphs(string? path)
    {
#if WINDOWS || LINUX
        int w = glyphColumns * glyphCell, h = (indicatorCharacters.Length + glyphColumns - 1) / glyphColumns * glyphCell;
        var widths = new float[indicatorCharacters.Length];
#if WINDOWS
        using var collection = new D.Text.PrivateFontCollection();
        if (path != null) collection.AddFontFile(path);
        using var face = path == null ? new D.FontFamily(comboFamily) : collection.Families.FirstOrDefault();
        if (face == null || !string.Equals(face.Name, comboFamily, StringComparison.OrdinalIgnoreCase)) return null;
        using var font = new D.Font(face, glyphEm, D.FontStyle.Regular, D.GraphicsUnit.Pixel);
        using var format = D.StringFormat.GenericTypographic;
        format.FormatFlags |= D.StringFormatFlags.MeasureTrailingSpaces | D.StringFormatFlags.NoWrap;
        float ascent = glyphEm * (float)face.GetCellAscent(D.FontStyle.Regular) / face.GetEmHeight(D.FontStyle.Regular);
        using var bitmap = new D.Bitmap(w, h);
        using var graphics = D.Graphics.FromImage(bitmap);
        graphics.TextRenderingHint = D.Text.TextRenderingHint.AntiAliasGridFit;
#else
        using var face = path == null ? SKTypeface.FromFamilyName(comboFamily) : SKTypeface.FromFile(path);
        if (face == null || !string.Equals(face.FamilyName, comboFamily, StringComparison.OrdinalIgnoreCase)) return null;
        using var font = new SKFont(face, glyphEm);
        using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (surface == null) return null;
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.White };
        surface.Canvas.Clear(SKColors.Transparent);
#endif
        for (int i = 0; i < indicatorCharacters.Length; i++)
        {
            string glyph = indicatorCharacters[i].ToString();
            int x = i % glyphColumns * glyphCell + gutter + 4, y = i / glyphColumns * glyphCell + gutter + glyphBaseline;
#if WINDOWS
            widths[i] = graphics.MeasureString(glyph, font, 65536, format).Width;
            graphics.DrawString(glyph, font, D.Brushes.White, x, y - ascent, format);
#else
            widths[i] = font.MeasureText(glyph);
            surface.Canvas.DrawText(glyph, x, y, SKTextAlign.Left, font, paint);
#endif
            if (widths[i] is <= 0 or > glyphCell - 2 * gutter - 8) return null;
        }
#if WINDOWS
        using var png = new MemoryStream();
        bitmap.Save(png, D.Imaging.ImageFormat.Png);
        png.Position = 0;
        return new ComboGlyphs(Load(png), widths);
#else
        using var rgba = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        return surface.ReadPixels(rgba.Info, rgba.GetPixels(), rgba.RowBytes, 0, 0) ? new ComboGlyphs(UploadPixels(rgba), widths) : null;
#endif
#else
        return null;
#endif
    }
}
