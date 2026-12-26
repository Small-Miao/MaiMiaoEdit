// 静态片头独立于演出图层，沿用项目 BG、当前难度颜色和编辑器字体。
#if !ANDROID
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.UserInterface;

namespace MaiEditor;

public partial class Studio
{
    Container MovieDifficultyCard()
    {
        const int width = PreviewEncoder.Width, height = PreviewEncoder.Height;
        string tint = colours[doc.Level];
        var frame = new Container { Size = new(width, height), Depth = -2, Masking = true };
        frame.Add(Block(0, 0, width, height, EditorTheme.Input));
        if (backdrop != null)
        {
            frame.Add(new Sprite
            {
                RelativeSizeAxes = Axes.Both, Size = Vector2.One, FillMode = FillMode.Fill, Texture = backdrop,
                Anchor = Anchor.Centre, Origin = Anchor.Centre
            });
            var shade = Block(0, 0, width, height, ink);
            shade.Colour = ColourInfo.GradientVertical(new Color4(8, 12, 19, 15), new Color4(8, 12, 19, 180));
            frame.Add(shade);
        }

        var card = new Container { Position = new(128, backdrop == null ? 340 : 546), Size = new(1664, 400), Masking = true, CornerRadius = 32 };
        frame.Add(card);
        card.Add(Block(0, 0, 1664, 400, "111820", .94f));
        var accent = Block(0, 0, 1000, 400, tint, .26f);
        accent.Colour = ColourInfo.GradientHorizontal(Col(tint), Color4.Transparent);
        card.Add(accent);
        var centre = new Vector2(208, 200);
        void Circle(float diameter, float stroke, float opacity) => card.Add(new CircularProgress
        {
            Origin = Anchor.Centre, Position = centre, Size = new(diameter), Progress = 1,
            Colour = Col(tint), Alpha = opacity, InnerRadius = 2 * stroke / diameter
        });
        Circle(320, 6, 1);
        Circle(344, 2, .35f);
        for (int i = 0; i < 8; i++)
        {
            float a = (i + .5f) * MathF.PI / 4;
            var tick = Block(0, 0, 6, 19, tint);
            tick.Origin = Anchor.Centre;
            tick.Position = centre + new Vector2(MathF.Sin(a), -MathF.Cos(a)) * 172;
            tick.Rotation = 45 * i + 22.5f;
            card.Add(tick);
        }
        void CentreText(string value, float y, int size, string colour, float max)
        {
            var label = UiText(value, centre.X, y, size, colour, true, max);
            label.Origin = Anchor.Centre;
            card.Add(label);
        }
        CentreText(levels[doc.Level], 141, 38, tint, 272);
        CentreText(string.IsNullOrWhiteSpace(level) ? "—" : level, 231, 116, bright, 276);

        string artist = doc.Get("artist").Trim();
        string charter = doc.Get("des_" + doc.Level).Trim();
        if (charter.Length == 0) charter = doc.Get("des").Trim();
        var bpm = chart.Tempos.Where(t => t.Stream == 0).Select(t => t.Bpm).DefaultIfEmpty(chart.At(0).Bpm);
        double low = bpm.Min(), high = bpm.Max();
        string tempo = Math.Abs(high - low) < .005 ? $"{low:0.##}" : $"{low:0.##} – {high:0.##}";
        card.Add(UiText(string.IsNullOrWhiteSpace(title) ? "Untitled" : title, 444, artist.Length == 0 ? 143 : 98,
            80, bright, true, 1150));
        if (artist.Length != 0) card.Add(UiText(artist, 446, 194, 44, "D5E1E5", false, 1150));
        card.Add(Block(446, 250, 1150, 2, bright, .16f));
        card.Add(Block(446, 249, 84, 4, tint));
        void Field(string caption, string value, float x, float max)
        {
            card.Add(UiText(caption, x, 291, 30, "B9CDD6", true, max));
            card.Add(UiText(value, x, 341, 41, bright, true, max));
        }
        Field(Ui.Tr("谱师"), charter.Length == 0 ? "—" : charter, 446, 513);
        Field("BPM", tempo, 1010, 332);
        Field(Ui.Tr("总连击"), previewStats.Total.Total.ToString(), 1390, 206);
        return frame;
    }
}
#endif
